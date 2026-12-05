using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Barotrauma;
using GunsmithFramework;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;
using File = System.IO.File;

namespace GunsmithClientTest;

// Standalone because SDL requires the process main thread. Run the built client test DLL with
// the game directory, optionally the Deep-Diving-Armory directory and --bc3. dotnet test runs the headless suite.
internal sealed class GunsmithSeamGpu : Game
{
    private readonly GraphicsDeviceManager manager;
    private readonly string? dda;
    private readonly bool compressed;
    private SpriteBatch batch = null!;
    private static string Fixtures => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    private GunsmithSeamGpu(string? dda, bool compressed)
    {
        this.dda = dda;
        this.compressed = compressed;
        manager = new(this) { PreferredBackBufferWidth = 128, PreferredBackBufferHeight = 64 };
    }

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: dotnet GunsmithClientTest.dll GAME_DIRECTORY [DDA_DIRECTORY] [--bc3]");
            return 2;
        }
        string game = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (ctx, name) => {
            string path = Path.Combine(game, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
        using var test = new GunsmithSeamGpu(args.Skip(1).FirstOrDefault(arg => arg != "--bc3"), args.Contains("--bc3"));
        test.Run();
        return 0;
    }

    protected override void LoadContent()
    {
        AccessTools.Field(typeof(GameMain), "<MainThread>k__BackingField")?.SetValue(null, Thread.CurrentThread);
        TextureLoader.Init(GraphicsDevice);
        var config = GameSettings.CurrentConfig;
        config.Graphics.CompressTextures = compressed;
        AccessTools.Field(typeof(GameSettings), "currentConfig").SetValue(null, config);
        using var sprites = new SpriteBatch(GraphicsDevice);
        batch = sprites;
        using var white = new Texture2D(GraphicsDevice, 1, 1);
        white.SetData(new[] { Color.White });
        AccessTools.Field(typeof(GUI), "solidWhiteTexture").SetValue(null, white);
        GunsmithApi.Initialize();
        string atlas = Path.Combine(Fixtures, "SeamAtlas.png");
        Compare("atlas", $"base|base|{atlas}|1,1,22,12|1,3|1|1;top|top|{atlas}|29,1,13,7|8,5|2|1", 25, 18, "", "");
        if (dda != null)
        {
            string spec = string.Join(";", File.ReadAllLines(Path.Combine(Fixtures, "HK416.layers")))
                .Replace("%DDA%", Path.GetFullPath(dda));
            Compare("HK416", spec, 700, 260, "scale=0.35,rotation=45,padding=6", "offsetX=50,offsetY=-7");
        }
        GunsmithApi.Dispose();
        Exit();
    }

    private void Compare(string name, string spec, int width, int height, string inventory, string world)
    {
        var item = Empty<Item>();
        var prefab = Empty<ItemPrefab>();
        var sprite = new Sprite(texture: null, new Rectangle(0, 0, width, height), Vector2.Zero) { RelativeOrigin = new(0.5f) };
        AccessTools.Field(typeof(ItemPrefab), "sprite").SetValue(prefab, sprite);
        AccessTools.Field(typeof(MapEntity), "Prefab").SetValue(item, prefab);
        Assert.True(GunsmithApi.ApplyFromLua(item, name, spec, inventory, world, "", "", width, height));
        Assert.True(GunsmithApi.TryGetValidState(item, out var state));
        if (compressed)
        {
            foreach (string path in state.Layers.Select(p => p.TexturePath).Distinct()) { Sprite.LoadTexture(path, compress: true); }
        }
        var renderer = Assert.IsType<GunsmithLayerRenderer>(GunsmithLayerRenderer.For(state, item));
        using var canvas = Target(width, height);
        Render(canvas, SamplerState.PointClamp, Color.Transparent, () => {
            foreach (var part in state.Layers)
            {
                var atlas = GunsmithLayerRenderer.GetAsset(part.TexturePath, null).Texture;
                Assert.Equal(compressed ? SurfaceFormat.Dxt5 : SurfaceFormat.Color, atlas.Format);
                batch.Draw(atlas, part.Offset, part.SourceRect, Color.White, 0, Vector2.Zero, part.Scale, SpriteEffects.None, 0);
            }
        });
        var bounds = state.ContentBounds;
        var ws = state.WorldSettings;
        var icon = state.InventorySettings;
        using var worldFrame = Frame(renderer.World, ws.Scale, ws.RotationDegrees, ws.Offset);
        using var iconFrame = Frame(renderer.Inventory, icon.Scale, icon.RotationDegrees, Vector2.Zero);
        RenderTarget2D Frame(Sprite proxy, float scale, float degrees, Vector2 offset)
        {
            var size = proxy.SourceRect.Size;
            var frame = Target(size.X, size.Y);
            Render(frame, SamplerState.PointClamp, Color.Transparent, () => batch.Draw(canvas, size.ToVector2() / 2 + offset,
                bounds, Color.White, MathHelper.ToRadians(degrees), bounds.Size.ToVector2() / 2, scale, SpriteEffects.None, 0));
            return frame;
        }

        // Isolate the old intermediate nearest-neighbor pass from final linear filtering.
        // GPU rasterization may select the adjacent texel at a rotated sampling boundary.
        using var idealIcon = icon.RotationDegrees == 0 ? null : Target(iconFrame.Width, iconFrame.Height);
        if (idealIcon != null)
        {
            float angle = -MathHelper.ToRadians(icon.RotationDegrees);
            Vector2 center = bounds.Location.ToVector2() + bounds.Size.ToVector2() / 2;
            Render(idealIcon, SamplerState.PointClamp, Color.Transparent, () => {
                for (int y = 0; y < idealIcon.Height; y++)
                for (int x = 0; x < idealIcon.Width; x++)
                {
                    Vector2 delta = (new Vector2(x + 0.5f, y + 0.5f) - idealIcon.Bounds.Size.ToVector2() / 2) / icon.Scale;
                    var p = center + new Vector2(delta.X * MathF.Cos(angle) - delta.Y * MathF.Sin(angle),
                        delta.X * MathF.Sin(angle) + delta.Y * MathF.Cos(angle));
                    var texel = new Point((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
                    if (bounds.Contains(texel))
                    {
                        batch.Draw(canvas, new Rectangle(x, y, 1, 1), new Rectangle(texel, new Point(1, 1)), Color.White);
                    }
                }
            });
        }
        foreach (string channel in new[] { "quick", "panel", "world", "held", "slot", "drag" })
        {
            bool preview = channel is "quick" or "panel", inInventory = channel is "slot" or "drag";
            var proxy = inInventory ? renderer.Inventory : renderer.World;
            var reference = preview ? canvas : inInventory ? iconFrame : worldFrame;
            Rectangle crop = preview ? bounds : reference.Bounds;
            if (channel == "quick") { crop = new(bounds.X + 3, bounds.Y + 1, bounds.Width - 9, bounds.Height - 2); }
            float scale = channel switch { "quick" => 1.73f, "panel" => 1.37f, "slot" or "drag" => 1.51f, _ => 1.17f };
            Rectangle dest = new(8, 6, (int)(crop.Width * scale), (int)(crop.Height * scale));
            var tint = channel == "slot" ? new Color(172, 148, 158, 128) : Color.White;
            var effects = channel == "held" ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            float angle = channel == "held" ? -0.19f : 0;
            using var target = Target((int)(Math.Max(width, height) * 2.3f) + 32, (int)(Math.Max(width, height) * 1.4f) + 32);
            Vector2 position = new(target.Width / 2 + 0.27f, target.Height / 2 + 0.43f);
            var expected = Pixels(reference);
            var actual = Pixels(null);
            var pointCenters = inInventory && idealIcon != null ? Pixels(idealIcon) : expected;
            int over = 0, brightAtJoint = 0, worst = 0, centerError = 0;
            for (int i = 0; i < actual.Length; i++)
            {
                var a = actual[i]; var e = expected[i];
                if (Math.Min(a.R - e.R, Math.Min(a.G - e.G, a.B - e.B)) > 12)
                {
                    over++;
                    if (name == "HK416" && inInventory)
                    {
                        Vector2 p = (new Vector2(i % target.Width + 0.5f, i / target.Width + 0.5f) - position) / (scale * icon.Scale);
                        p = Vector2.Transform(p, Matrix.CreateRotationZ(-MathHelper.ToRadians(icon.RotationDegrees)))
                            + bounds.Location.ToVector2() + bounds.Size.ToVector2() / 2;
                        if (HkJoints.Any(joint => joint.Contains(p.ToPoint()))) { brightAtJoint++; }
                    }
                }
                worst = Math.Max(worst, Distance(a, e));
                centerError = Math.Max(centerError, Distance(a, pointCenters[i]));
            }
            Console.WriteLine($"{name} {channel}: native max {worst}, bright pixels >12 {over}, texel-center max {centerError}");
            Assert.InRange(centerError, 0, 3);
            Assert.Equal(0, brightAtJoint);
            Color[] Pixels(Texture2D? source)
            {
                Render(target, SamplerState.LinearClamp, new Color(112, 121, 127), () => {
                    if (preview)
                    {
                        if (source != null) { batch.Draw(source, dest, crop, tint); }
                        else { renderer.DrawPreview(batch, crop, dest); }
                        return;
                    }
                    if (inInventory) { Draw(position + new Vector2(2), Color.Black * 0.6f); }
                    Draw(position, tint);
                    void Draw(Vector2 pos, Color color)
                    {
                        if (source != null) { batch.Draw(source, pos, null, color, angle, proxy.Origin, scale, effects, 0.4f); }
                        else { proxy.Draw(batch, pos, color, proxy.Origin, angle, new Vector2(scale), effects, 0.4f); }
                    }
                });
                var pixels = new Color[target.Width * target.Height];
                target.GetData(pixels);
                return pixels;
            }
        }
    }

    // Two-canvas-pixel bands along the handguard left/lower edges, stock right edge and rear sight base.
    private static readonly Rectangle[] HkJoints = [new(305, 85, 2, 42), new(306, 127, 152, 2),
        new(171, 98, 2, 76), new(209, 88, 31, 2)];

    private static int Distance(Color a, Color b)
        => Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)),
            Math.Max(Math.Abs(a.B - b.B), Math.Abs(a.A - b.A)));

    private RenderTarget2D Target(int w, int h) => new(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.None);
    private void Render(RenderTarget2D target, SamplerState sampler, Color clear, Action draw)
    {
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(clear);
        batch.Begin(SpriteSortMode.Deferred, null, sampler);
        draw();
        batch.End();
        GraphicsDevice.SetRenderTarget(null);
    }

    private static T Empty<T>() where T : class
    {
        var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        GC.SuppressFinalize(value);
        return value;
    }
}
