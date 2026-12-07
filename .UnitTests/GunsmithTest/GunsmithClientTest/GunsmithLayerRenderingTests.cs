using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Barotrauma;
using GunsmithFramework;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GunsmithClientTest;

[Collection("Compatibility patches")]
public sealed class GunsmithLayerRenderingTests : IDisposable
{
    private const string Layers = "scope|a|missing.png|16,8,12,6|-1.5,2|8|1.5;body|b|missing.png|3,2,4,3|4,0|0|1";
    private const string World = "scale=1.25,rotation=35,padding=3,offsetX=-4,offsetY=6";
    private const string Icon = "scale=0.8,rotation=-23,padding=2";
    private readonly Harmony patches = new(nameof(GunsmithLayerRenderingTests));
    private static Sprite atlas = null!;
    private static GunsmithLayerOpacity opacity = null!;

    public GunsmithLayerRenderingTests()
    {
        AssemblyLoadContext.Default.Resolving += Resolve;
        GunsmithApi.Initialize();
    }

    public void Dispose()
    {
        patches.UnpatchSelf();
        GunsmithApi.Dispose();
        GunsmithRuntimeStates.Clear();
        AssemblyLoadContext.Default.Resolving -= Resolve;
    }

    [Fact]
    public async Task CallbackPublishesCompleteSnapshotsWithoutLoadingAssets()
    {
        var item = Weapon();
        var old = Apply(item);
        Assert.Same(old, Apply(item));
        Assert.Equal(new[] { "b", "a" }, old.Layers.Select(l => l.PartId));
        Assert.Equal(new Vector2(5, 9), old.CanvasOrigin);
        Assert.True(GunsmithApi.TryCanvasPointToItemLocal(item, old.CanvasOrigin, out var local));
        Assert.Equal(new Vector2(-4, -6), local);
        await Task.WhenAll(Enumerable.Range(0, 16).Select(width => Task.Run(() =>
        {
            int size = 25 + width;
            Assert.True(GunsmithApi.ApplyFromLua(item, "stats", Layers, Icon, World, "Ergonomics=13", "", size, size));
            Assert.True(GunsmithApi.TryGetValidState(item, out var current));
            Assert.Equal(current.Canvas.Width, current.Canvas.Height);
            Assert.EndsWith($"|canvas:{current.Canvas.Width}x{current.Canvas.Width}", current.Signature);
            Assert.Equal(current.Canvas.Width * 0.25f, current.CanvasOrigin.X);
        })));
        Assert.Equal(new Rectangle(0, 0, 20, 12), old.Canvas);
        Assert.True(GunsmithRuntimeStates.TryGet(item, out var runtime));
        Assert.Equal(13, runtime.Stats.Ergonomics);
        Assert.True(GunsmithApi.ApplyFromLua(item, "statsOnly", "", "", "", "Ergonomics=17", "", 0, 0));
        Assert.False(GunsmithApi.TryGetValidState(item, out _));
        Assert.True(GunsmithRuntimeStates.TryGet(item, out runtime));
        Assert.Equal(17, runtime.Stats.Ergonomics);
    }

    [Fact]
    public void ClearRemoveRoundEndAndUnloadReleaseSnapshots()
    {
        var item = Weapon();
        var other = Weapon();
        Apply(item); Apply(other);
        GunsmithApi.ClearFromLua(item);
        Assert.False(GunsmithApi.TryGetValidState(item, out _));
        Assert.True(GunsmithApi.TryGetValidState(other, out _));
        // Run the real cleanup patches with unrelated game teardown skipped in this headless test.
        foreach (var (method, postfix) in new[] {
            (AccessTools.Method(typeof(Item), nameof(Item.Remove)), "RemoveSpriteState"),
            (AccessTools.Method(typeof(GameSession), nameof(GameSession.EndRound)), "ClearRoundSprites") })
        {
            patches.Patch(method, prefix: new HarmonyMethod(GetType(), nameof(Skip)),
                postfix: new HarmonyMethod(typeof(GunsmithSpritePatch), postfix));
        }
        other.Remove();
        Assert.False(GunsmithApi.TryGetValidState(other, out _));
        Apply(item); Apply(other);
        var endRound = AccessTools.Method(typeof(GameSession), nameof(GameSession.EndRound));
        endRound.Invoke(Empty<GameSession>(), endRound.GetParameters()
            .Select(p => p.Position == 0 ? "" : p.DefaultValue).ToArray());
        Assert.False(GunsmithApi.TryGetValidState(item, out _));
        Assert.False(GunsmithApi.TryGetValidState(other, out _));
        Apply(item);
        GunsmithApi.Dispose();
        Assert.False(GunsmithApi.TryGetValidState(item, out _));
        Assert.False(GunsmithApi.ApplyFromLua(item, "late", Layers, Icon, World, "", "", 20, 12));
    }

    [Theory]
    [InlineData(false, SpriteEffects.None)]
    [InlineData(false, SpriteEffects.FlipHorizontally)]
    [InlineData(false, SpriteEffects.FlipVertically)]
    [InlineData(false, SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically)]
    [InlineData(true, SpriteEffects.FlipHorizontally)]
    public void NativeSpriteOverloadsSubmitOriginalLayerUvsAtBakedCoordinates(bool inventory, SpriteEffects flip)
    {
        var item = Weapon();
        var state = Apply(item);
        var renderer = Renderer(state, item);
        var sprite = inventory ? renderer.Inventory : renderer.World;
        Assert.Equal(item.Prefab.Sprite.size, sprite.size);
        Vector2 position = new(37, 21);
        Vector2 scale = new(1.6f, 0.9f);
        float rotation = 0.67f;
        Color tint = Color.LightBlue;
        var batch = new RecordingBatch();
        // Item.Draw mirrors the origin for item effects, independently of PhysicsBody's facing.
        var origin = Flipped(sprite.Origin, sprite.SourceRect.Size.ToVector2(), flip);
        sprite.Draw(batch, position, tint, origin, rotation, scale, flip, 0.45f);
        Assert.Equal(2, batch.Quads.Count);
        Assert.True(batch.Quads[0][0].Position.Z > batch.Quads[1][0].Position.Z);
        var layer = state.Layers[1];
        var bounds = state.ContentBounds;
        float partScale = inventory ? 0.8f : 1.25f, angle = MathHelper.ToRadians(inventory ? -23 : 35);
        float pad = inventory ? 2 : 3;
        Vector2 offset = inventory ? Vector2.Zero : new(-4, 6);
        Vector2 extent = bounds.Size.ToVector2() * partScale;
        Vector2 size = new(MathF.Ceiling(extent.X * Math.Abs(MathF.Cos(angle)) + extent.Y * Math.Abs(MathF.Sin(angle)) + 2 * (pad + Math.Abs(offset.X))),
            MathF.Ceiling(extent.X * Math.Abs(MathF.Sin(angle)) + extent.Y * Math.Abs(MathF.Cos(angle)) + 2 * (pad + Math.Abs(offset.Y))));
        Assert.Equal(size, sprite.SourceRect.Size.ToVector2());
        var center = bounds.Location.ToVector2() + bounds.Size.ToVector2() / 2;
        var expectedOrigin = size / 2 + (inventory ? Vector2.Zero : Rotate((state.CanvasOrigin - center) * partScale, angle));
        Near(expectedOrigin, sprite.Origin);
        foreach (var v in batch.Quads[1])
        {
            var uv = v.TextureCoordinate * 64;
            Vector2 canvas = (uv - layer.SourceRect.Location.ToVector2()) * layer.Scale + layer.Offset;
            Assert.True(Math.Abs(canvas.X) < 0.001f || Math.Abs(canvas.X - 16f) < 0.001f);
            Assert.True(Math.Abs(canvas.Y - 2) < 0.001f || Math.Abs(canvas.Y - 11) < 0.001f);
            var baked = size / 2 + offset + Rotate((canvas - center) * partScale, angle);
            var point = (Flipped(baked, size, flip) - Flipped(expectedOrigin, size, flip)) * scale;
            Near(position + new Vector2(2, -3) + Rotate(point, rotation + sprite.rotation), new(v.Position.X, v.Position.Y));
            Assert.Equal(tint, v.Color);
        }
    }

    [Fact]
    public void PreviewClipsFractionalUvsAndRetainsRoundedDestination()
    {
        var item = Weapon();
        var renderer = Renderer(Apply(item), item);
        var batch = new RecordingBatch();
        renderer.DrawPreview(batch, new(1, 3, 7, 5), new(31, 41, 16, 11));
        var quad = Assert.Single(batch.Quads);
        Near(new(31, 41), new(quad[0].Position.X, quad[0].Position.Y));
        Near(new(47, 52), new(quad[3].Position.X, quad[3].Position.Y));
        Near(new Vector2(16, 8) + new Vector2(2.5f, 1) / 1.5f, quad[0].TextureCoordinate * 64);
        Near(new Vector2(16, 8) + new Vector2(9.5f, 6) / 1.5f, quad[3].TextureCoordinate * 64);
    }

    [Theory]
    [InlineData(SpriteEffects.None)]
    [InlineData(SpriteEffects.FlipHorizontally | SpriteEffects.FlipVertically)]
    public void ResizedStaticWorldClipsRotatedPartsInsideTheFinalTile(SpriteEffects effects)
    {
        var item = Weapon();
        var renderer = Renderer(Apply(item), item);
        var sprite = Assert.IsType<GunsmithLayerRenderer.LayerSprite>(renderer.World);
        sprite.rotation = 0;
        sprite.effects = effects;
        var batch = new RecordingBatch();
        var start = new Vector2(13, 19);
        var size = sprite.SourceRect.Size.ToVector2() + new Vector2(8, 11);
        sprite.DrawTile(batch, start, size, Color.White, Vector2.One, 0.4f);
        Assert.True(batch.Quads.Count > 2);
        foreach (var v in batch.Quads.SelectMany(q => q))
        {
            Assert.InRange(v.Position.X, start.X - 0.001f, start.X + size.X + 0.001f);
            Assert.InRange(v.Position.Y, start.Y - 0.001f, start.Y + size.Y + 0.001f);
        }
    }

    [Fact]
    public void ShadowAndIconKeepTheSelectedSpriteAcrossAConcurrentClear()
    {
        var item = Weapon();
        var state = Apply(item);
        var renderer = Renderer(state, item);
        var icon = GunsmithSpritePatch.InventorySprite(item);
        Assert.Same(renderer.Inventory, icon);
        GunsmithApi.ClearFromLua(item);
        Assert.Null(GunsmithSpritePatch.InventorySprite(item));
        var batch = new RecordingBatch();
        icon!.Draw(batch, Vector2.One, Color.Black * 0.6f);
        int shadowQuads = batch.Quads.Count;
        Assert.True(shadowQuads > 0);
        icon.Draw(batch, Vector2.Zero, Color.White);
        Assert.Equal(shadowQuads + 2, batch.Quads.Count);
    }

    [Theory]
    [InlineData(255, 255, 128, false)]
    [InlineData(127, 90, 128, false)]
    [InlineData(127, 90, 255, true)]
    [InlineData(0, 90, 153, false)]
    public void LayerBlendMatchesFadingTheComposedImage(byte bottom, byte top, byte fade, bool preview)
    {
        var item = Weapon();
        var state = Apply(item) with {
            Layers = [new() { SourceRect = new(0, 0, 1, 1) }, new() { SourceRect = new(0, 0, 1, 1) }]
        };
        var regions = GunsmithLayerOpacity.Build(state, [Mask(bottom), Mask(top)]);
        var tint = new Color(200, 160, 130, (int)fade);
        float b = bottom / 255f, t = top / 255f, f = fade / 255f;
        float groupAlpha = b * (1 - t) + t;
        float background = 0.25f;
        float expected = (0.8f * b * (1 - t) + 0.3f * t) * (preview ? groupAlpha : groupAlpha * groupAlpha)
            * tint.R / 255f * f + background * (1 - f * groupAlpha);
        float actual = background, alpha = 0;
        for (int i = 0; i < 2; i++)
        {
            foreach (var r in regions[i])
            {
                Assert.Equal(new Rectangle(0, 0, 1, 1), r.Bounds);
                var c = r.Tint(tint, preview);
                float a = c.A / 255f * (i == 0 ? b : t);
                actual = actual * (1 - a) + a * c.R / 255f * (i == 0 ? 0.8f : 0.3f);
                alpha = alpha * (1 - a) + a;
            }
        }
        Assert.InRange(Math.Abs(expected - actual), 0, 1 / 255f);
        Assert.InRange(Math.Abs(groupAlpha * f - alpha), 0, 1 / 255f);
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(128, 55)]
    [InlineData(255, 70)]
    public void LinearFootprintFiltersVisibleTexelsAcrossTheJoint(int alpha, int expected)
    {
        var state = Apply(Weapon()) with {
            ContentBounds = new(0, 0, 3, 2),
            Layers = [new() { SourceRect = new(0, 0, 3, 2) },
                new() { Offset = Vector2.UnitX, SourceRect = new(1, 0, 1, 2) }]
        };
        var body = new Color(40, 40, 40);
        var top = alpha == 0 ? new Color(255, 255, 255, 0) : new Color(100, 100, 100, alpha);
        Color[] row = [Color.White, top, new Color(255, 255, 255, 0)];
        var filter = new GunsmithLayerFilter(state, new(new Point(3, 2), Vector2.Zero, Matrix.Identity), true, false,
            [new(3, Enumerable.Repeat(body, 6).ToArray()), new(3, [..row, ..row])]);
        var sample = filter.Sample(new Vector2(1f, 1f));
        if (alpha == 0)
        {
            // All four contributors are original, adjacent body texels: the host samples this atlas directly.
            Assert.Equal(1, sample.Layer);
            Assert.Equal(Vector2.Zero, sample.Offset);
        }
        else
        {
            Assert.Equal(new Color(expected, expected, expected), sample.Color);
        }
    }

    [Theory]
    [InlineData(true, 50)]
    [InlineData(false, 25)]
    public void LinearFootprintDropsHiddenWhiteBeforeInterpolatingAlpha(bool preview, int red)
    {
        var state = Apply(Weapon()) with {
            ContentBounds = new(0, 0, 2, 1),
            Layers = [new() { SourceRect = new(0, 0, 2, 1) }]
        };
        var filter = new GunsmithLayerFilter(state, new(new Point(2, 1), Vector2.Zero, Matrix.Identity), preview, false,
            [new(2, [new Color(200, 100, 40, 128), new Color(255, 255, 255, 0)])]);
        var sample = filter.Sample(new Vector2(1, 0.5f));
        Assert.Equal(red, sample.Color.R);
        Assert.Equal(64, sample.Color.A);
    }

    [Fact]
    public void DistantTexelsInALargeFrameRetainTheirOwnAtlasColors()
    {
        var state = Apply(Weapon()) with {
            ContentBounds = new(0, 0, 200000, 1),
            Layers = [new() { SourceRect = new(0, 0, 1, 1) },
                new() { Offset = new Vector2(131072, 0), SourceRect = new(0, 0, 1, 1) }]
        };
        var filter = new GunsmithLayerFilter(state, new(state.ContentBounds.Size, Vector2.Zero, Matrix.Identity), true, false,
            [new(1, [Color.Red]), new(1, [Color.Blue])]);
        Assert.Equal(Color.Red, filter.Sample(new(0.5f, 0.5f)).Color);
        Assert.Equal(Color.Blue, filter.Sample(new(131072.5f, 0.5f)).Color);
        Assert.Equal(Color.Red, filter.Sample(new(0.5f, 0.5f)).Color);
    }

    [Fact]
    public void HighlightFiltersTheSilhouetteAcrossLayersAndWrapsAtTheWorldFrame()
    {
        var item = Weapon();
        var state = Apply(item) with {
            ContentBounds = new(0, 0, 3, 1),
            Layers = [new() { SourceRect = new(0, 0, 2, 1) },
                new() { Offset = Vector2.UnitX, SourceRect = new(0, 0, 2, 1) }]
        };
        var frame = GunsmithLayerFrame.Create(state.ContentBounds, 1, 0, 0, Vector2.Zero, Vector2.Zero);
        var highlight = new GunsmithHighlight(frame, state, [Mask(255, 128), Mask(128, 0)]);
        Assert.Equal(1f, highlight.Sample(new(0.5f, 0.5f)));
        Assert.Equal(192 / 255f, highlight.Sample(new(1.5f, 0.5f)), 5);
        Assert.Equal(96 / 255f, highlight.Sample(new(2, 0.5f)), 5);
        Assert.Equal(0.5f, highlight.Sample(new(3, 0.5f)), 5);
    }

    [Fact]
    public void CompressedAtlasAlphaHandlesBothBc3PalettesAndPartialBlocks()
    {
        // Each block contains indices 0 through 7 twice, packed into six bytes.
        byte[] blocks = new byte[32];
        byte[] indices = [0x88, 0xc6, 0xfa, 0x88, 0xc6, 0xfa];
        blocks[0] = 210; blocks[1] = 70;
        blocks[16] = 10; blocks[17] = 110;
        indices.CopyTo(blocks, 2); indices.CopyTo(blocks, 18);
        var alpha = GunsmithLayerOpacity.DecodeDxt5(blocks, 8, 3).Select(p => p.A).ToArray();
        Assert.Equal(new byte[] {
            210, 70, 190, 170,  10, 110, 30, 50,
            150, 130, 110, 90,  70, 90, 0, 255,
            210, 70, 190, 170,  10, 110, 30, 50 }, alpha);
    }

    private static GunsmithLayerOpacity Mask(params byte[] values)
        => new(values.Length, values.Select(a => new Color(16, 16, 16, (int)a)).ToArray());

    private static bool Skip() => false;
    private static bool LoadOpacity(ref GunsmithLayerOpacity __result) { __result = opacity; return false; }
    private static bool LoadAtlas(ref Sprite __result) { __result = atlas; return false; }

    private GunsmithLayerRenderer Renderer(GunsmithSpriteState state, Item item)
    {
        var texture = Empty<Texture2D>();
        AccessTools.Field(typeof(Texture2D), "width").SetValue(texture, 64);
        AccessTools.Field(typeof(Texture2D), "height").SetValue(texture, 64);
        atlas = Empty<Sprite>();
        AccessTools.PropertySetter(typeof(Sprite), "texture").Invoke(atlas, [texture]);
        opacity = new(64, Enumerable.Repeat(Color.White, 64 * 64).ToArray());
        patches.Patch(AccessTools.Method(typeof(GunsmithLayerOpacity), "Read"),
            prefix: new HarmonyMethod(GetType(), nameof(LoadOpacity)));
        patches.Patch(AccessTools.Method(typeof(GunsmithLayerRenderer), "GetAsset"),
            prefix: new HarmonyMethod(GetType(), nameof(LoadAtlas)));
        return Assert.IsType<GunsmithLayerRenderer>(GunsmithLayerRenderer.For(state, item));
    }

    private static GunsmithSpriteState Apply(Item item)
    {
        Assert.True(GunsmithApi.ApplyFromLua(item, "stats", Layers, Icon, World, "", "", 20, 12));
        Assert.True(GunsmithApi.TryGetValidState(item, out var state));
        return state;
    }

    private static Item Weapon()
    {
        var item = Empty<Item>();
        var prefab = Empty<ItemPrefab>();
        var sprite = new Sprite(texture: null, new Rectangle(5, 4, 40, 10), new Vector2(2, -3), -0.25f);
        sprite.size = new(18, 6);
        sprite.RelativeOrigin = new(0.25f, 0.75f);
        AccessTools.Field(typeof(ItemPrefab), "sprite").SetValue(prefab, sprite);
        AccessTools.Field(typeof(MapEntity), "Prefab").SetValue(item, prefab);
        AccessTools.Field(typeof(Item), "activeSprite").SetValue(item, sprite);
        return item;
    }

    private sealed class RecordingBatch : ISpriteBatch
    {
        internal readonly List<VertexPositionColorTexture[]> Quads = new();
        public void Draw(Texture2D texture, VertexPositionColorTexture[] vertices, float layerDepth, int? count = null)
            => Quads.Add(vertices.ToArray());
        public void Draw(Texture2D texture, Vector2 position, Rectangle? sourceRectangle, Color color,
            float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, float layerDepth)
            => throw new InvalidOperationException("Unexpected native single sprite");
    }
    private static Vector2 Flipped(Vector2 p, Vector2 size, SpriteEffects flip)
        => new(flip.HasFlag(SpriteEffects.FlipHorizontally) ? size.X - p.X : p.X,
            flip.HasFlag(SpriteEffects.FlipVertically) ? size.Y - p.Y : p.Y);
    private static Vector2 Rotate(Vector2 p, float a)
        => new(p.X * MathF.Cos(a) - p.Y * MathF.Sin(a), p.X * MathF.Sin(a) + p.Y * MathF.Cos(a));
    private static void Near(Vector2 a, Vector2 b) => Assert.InRange(Vector2.Distance(a, b), 0, 0.0001f);
    private static T Empty<T>() where T : class
    {
        var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        GC.SuppressFinalize(value);
        return value;
    }
    private static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }
}
