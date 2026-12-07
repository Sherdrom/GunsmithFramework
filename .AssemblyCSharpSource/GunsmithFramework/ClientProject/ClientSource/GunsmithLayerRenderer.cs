namespace GunsmithFramework;

// Maps the old canvas into the padded world/icon rectangle before the host positions it.
internal readonly record struct GunsmithLayerFrame(Point Size, Vector2 Origin, Matrix CanvasToFrame)
{
    internal static GunsmithLayerFrame Create(Rectangle bounds, float scale, float degrees, float padding,
        Vector2 offset, Vector2 canvasOrigin)
    {
        scale = Math.Max(scale, 0.01f);
        float angle = MathHelper.ToRadians(degrees);
        Vector2 extent = bounds.Size.ToVector2() * scale;
        float cos = Math.Abs(MathF.Cos(angle)), sin = Math.Abs(MathF.Sin(angle));
        Point size = new(
            Math.Max(1, (int)MathF.Ceiling(extent.X * cos + extent.Y * sin + 2 * (padding + Math.Abs(offset.X)))),
            Math.Max(1, (int)MathF.Ceiling(extent.X * sin + extent.Y * cos + 2 * (padding + Math.Abs(offset.Y)))));
        Vector2 center = bounds.Location.ToVector2() + bounds.Size.ToVector2() * 0.5f;
        Matrix transform = Matrix.CreateTranslation(-center.X, -center.Y, 0) * Matrix.CreateScale(scale)
            * Matrix.CreateRotationZ(angle) * Matrix.CreateTranslation(size.X * 0.5f, size.Y * 0.5f, 0);
        return new(size, Vector2.Transform(canvasOrigin, transform),
            transform * Matrix.CreateTranslation(offset.X, offset.Y, 0));
    }

    internal static Matrix Place(Point size, Vector2 position, Vector2 origin, Vector2 scale, float rotation, SpriteEffects effects)
    {
        bool flipX = effects.HasFlag(SpriteEffects.FlipHorizontally);
        bool flipY = effects.HasFlag(SpriteEffects.FlipVertically);
        return Matrix.CreateScale(flipX ? -1 : 1, flipY ? -1 : 1, 1)
            * Matrix.CreateTranslation((flipX ? size.X : 0) - origin.X, (flipY ? size.Y : 0) - origin.Y, 0)
            * Matrix.CreateScale(scale.X, scale.Y, 1) * Matrix.CreateRotationZ(rotation)
            * Matrix.CreateTranslation(position.X, position.Y, 0);
    }
}

internal sealed class GunsmithLayerRenderer
{
    // Each cached Sprite owns one reference in Barotrauma's path-based texture cache.
    private static readonly Dictionary<(ContentPackage?, string), Sprite> assets = new();
    private static readonly ConditionalWeakTable<GunsmithSpriteState, GunsmithLayerRenderer> renderers = new();
    // The vertex overload skips the immediate-mode flush performed by the game's regular sprite overload.
    internal static readonly Action<SpriteBatch> FlushIfNeeded =
        AccessTools.Method(typeof(SpriteBatch), "FlushIfNeeded").CreateDelegate<Action<SpriteBatch>>();

    private readonly GunsmithSpriteState state;
    private readonly Sprite[] atlases;
    private readonly VertexPositionColorTexture[] quad = new VertexPositionColorTexture[4];
    private readonly Texture2D[] sampledTextures;
    private readonly GunsmithLayerOpacity[] masks;
    private List<GunsmithLayerOpacity.Region>[]? coverage;
    private bool partialAlpha;
    private int maskVersion;
    private readonly Dictionary<(GunsmithLayerFrame Frame, bool Preview, bool Wrap), GunsmithLayerFilter> filters = new();
    private static readonly AccessTools.FieldRef<SpriteBatch, SamplerState> batchSampler =
        AccessTools.FieldRefAccess<SpriteBatch, SamplerState>("_samplerState");
    internal readonly Sprite World, Inventory;

    private GunsmithLayerRenderer(GunsmithSpriteState state, ItemPrefab prefab)
    {
        this.state = state;
        atlases = new Sprite[state.Layers.Length];
        for (int i = 0; i < atlases.Length; i++)
        {
            var layer = state.Layers[i];
            var owner = state.Package;
            if (layer.ItemIdentifier.Length > 0 && ItemPrefab.Prefabs.TryGet(layer.ItemIdentifier.ToIdentifier(), out var part))
            {
                owner = part.ContentPackage;
            }
            atlases[i] = GetAsset(layer.TexturePath, owner);
        }
        sampledTextures = new Texture2D[atlases.Length];
        masks = new GunsmithLayerOpacity[atlases.Length];
        var world = state.WorldSettings;
        var inventory = state.InventorySettings;
        var bounds = state.ContentBounds;
        World = new LayerSprite(this, prefab.Sprite, GunsmithLayerFrame.Create(bounds, world.Scale,
            world.RotationDegrees, world.Padding, world.Offset, state.CanvasOrigin));
        Inventory = new LayerSprite(this, prefab.InventoryIcon ?? prefab.Sprite, GunsmithLayerFrame.Create(bounds,
            inventory.Scale, inventory.RotationDegrees, inventory.Padding, Vector2.Zero,
            bounds.Location.ToVector2() + bounds.Size.ToVector2() * 0.5f));
    }

    internal static string AssetStatus(GunsmithSpriteState snapshot)
        => renderers.TryGetValue(snapshot, out _) ? "ready" : failures.TryGetValue(snapshot, out _) ? "unavailable" : "pending";

    internal static Sprite GetAsset(string rawPath, ContentPackage? owner)
    {
        owner ??= GunsmithFramework.Package;
        rawPath = rawPath.Replace('\\', '/');
        string path = ContentPath.FromRaw(owner, rawPath).FullPath;
        var key = (owner, path);
        if (!assets.TryGetValue(key, out Sprite? sprite))
        {
            if (!File.Exists(path))
            {
                // Older definitions could address framework assets with an unqualified %ModDir%.
                if (rawPath.Contains("%ModDir%", StringComparison.OrdinalIgnoreCase) &&
                    GunsmithFramework.Package is { } framework && owner != framework) { return GetAsset(rawPath, framework); }
                throw new FileNotFoundException("Missing Gunsmith layer texture", path);
            }
            sprite = new Sprite(path, sourceRectangle: null);
            if (sprite.Texture == null)
            {
                sprite.Remove();
                throw new IOException($"Could not load {rawPath}");
            }
            assets.Add(key, sprite);
        }
        return sprite;
    }

    internal static void ClearAssets()
    {
        CrossThread.RequestExecutionOnMainThread(() =>
        {
            renderers.Clear();
            failures.Clear();
            GunsmithLayerOpacity.Clear();
            foreach (var sprite in assets.Values) { sprite.Remove(); }
            assets.Clear();
        });
    }

    private sealed class LoadFailure { public long RetryAt; }
    private static readonly ConditionalWeakTable<GunsmithSpriteState, LoadFailure> failures = new();

    internal static GunsmithLayerRenderer? For(GunsmithSpriteState state, Item item)
    {
        if (renderers.TryGetValue(state, out var renderer)) { return renderer; }
        if (failures.TryGetValue(state, out var failure) && Environment.TickCount64 < failure.RetryAt) { return null; }
        try
        {
            renderer = new GunsmithLayerRenderer(state, item.Prefab);
            renderers.Add(state, renderer);
            failures.Remove(state);
            return renderer;
        }
        catch (Exception ex)
        {
            failures.GetOrCreateValue(state).RetryAt = Environment.TickCount64 + 5000;
            LuaCsSetup.PrintCsMessage($"[GunsmithFramework] Cannot draw attachment layers: {ex.Message}");
            return null;
        }
    }

    // Sprite.Draw overloads and PhysicsBody.Draw dispatch to this virtual method after computing host transforms.
    internal sealed class LayerSprite : Sprite
    {
        private readonly GunsmithLayerRenderer renderer;
        private readonly GunsmithLayerFrame frame;
        private GunsmithHighlight? highlight;
        private int highlightVersion;

        internal LayerSprite(GunsmithLayerRenderer renderer, Sprite original, GunsmithLayerFrame frame)
            : base(texture: null, new Rectangle(Point.Zero, frame.Size), original.offset, original.rotation)
        {
            this.renderer = renderer;
            this.frame = frame;
            size = original.size;
            Origin = frame.Origin;
            Depth = original.Depth;
            effects = original.effects;
        }

        public override void Draw(ISpriteBatch spriteBatch, Vector2 pos, Color color, Vector2 origin,
            float rotate, Vector2 scale, SpriteEffects spriteEffect, float? depth)
        {
            var placement = GunsmithLayerFrame.Place(frame.Size, pos + offset, origin, scale, rotation + rotate, spriteEffect);
            if (DrawHighlight(spriteBatch, placement, frame.Size, depth ?? Depth)) { return; }
            if (renderer.DrawFiltered(spriteBatch, frame, new Rectangle(Point.Zero, frame.Size), placement, color, depth ?? Depth)) { return; }
            renderer.Draw(spriteBatch, renderer.state.ContentBounds, frame.CanvasToFrame * placement, color, depth ?? Depth);
        }

        private bool DrawHighlight(ISpriteBatch batch, Matrix placement, Point slice, float depth)
        {
            if (batch is not SpriteBatch host || host.GetCurrentEffect() is not { } effect ||
                effect != GameMain.LightManager?.SolidColorEffect ||
                effect.CurrentTechnique.Name is not ("SolidColor" or "SolidColorBlur")) { return false; }
            renderer.RefreshMasks();
            if (highlight == null || highlightVersion != renderer.maskVersion)
            {
                highlight = new GunsmithHighlight(frame, renderer.state, renderer.masks);
                highlightVersion = renderer.maskVersion;
            }
            highlight.Draw(host, placement, slice, effect, depth);
            return true;
        }

        internal void DrawTile(ISpriteBatch batch, Vector2 pos, Vector2 target, Color color, Vector2 scale, float depth)
        {
            Vector2 step = frame.Size.ToVector2() * scale;
            if (step.X <= 0 || step.Y <= 0) { return; }
            bool flipX = effects.HasFlag(SpriteEffects.FlipHorizontally), flipY = effects.HasFlag(SpriteEffects.FlipVertically);
            float angle = flipX != flipY ? -rotation : rotation;
            var orient = Matrix.CreateRotationZ(angle) * Matrix.CreateTranslation(pos.X, pos.Y, 0);
            for (int y = 0; y < MathF.Ceiling(target.Y / step.Y); y++)
            for (int x = 0; x < MathF.Ceiling(target.X / step.X); x++)
            {
                Vector2 start = new(x * step.X, y * step.Y);
                Point slice = new(Math.Min(frame.Size.X, (int)MathF.Ceiling((target.X - start.X) / scale.X)),
                    Math.Min(frame.Size.Y, (int)MathF.Ceiling((target.Y - start.Y) / scale.Y)));
                if (flipX) { start.X = target.X - start.X - slice.X * scale.X; }
                if (flipY) { start.Y = target.Y - start.Y - slice.Y * scale.Y; }
                var placement = GunsmithLayerFrame.Place(slice, start, Vector2.Zero, scale, 0, effects) * orient;
                if (DrawHighlight(batch, placement, slice, depth)) { continue; }
                if (renderer.DrawFiltered(batch, frame, new Rectangle(Point.Zero, slice), placement, color, depth)) { continue; }
                renderer.Draw(batch, renderer.state.ContentBounds, frame.CanvasToFrame * placement, color, depth,
                    slice == frame.Size ? null : new Rectangle(Point.Zero, slice), frame.CanvasToFrame);
            }
        }
    }

    internal void DrawPreview(ISpriteBatch batch, Rectangle source, Rectangle destination)
    {
        var transform = Matrix.CreateTranslation(-source.X, -source.Y, 0)
            * Matrix.CreateScale(destination.Width / (float)source.Width, destination.Height / (float)source.Height, 1)
            * Matrix.CreateTranslation(destination.X, destination.Y, 0);
        if (DrawFiltered(batch, new(state.Canvas.Size, Vector2.Zero, Matrix.Identity), source, transform, Color.White, 0, preview: true)) { return; }
        Draw(batch, source, transform, Color.White, 0, preview: true);
    }

    private bool DrawFiltered(ISpriteBatch batch, GunsmithLayerFrame frame, Rectangle crop, Matrix placement,
        Color tint, float depth, bool preview = false)
    {
        if (batch is not SpriteBatch host) { return false; }
        var sampler = batchSampler(host);
        if (sampler.Filter == TextureFilter.Point) { return false; }
        if (tint.A == 0) { return true; }
        RefreshMasks();
        bool wrap = sampler.AddressU == TextureAddressMode.Wrap && sampler.AddressV == TextureAddressMode.Wrap;
        var key = (frame, preview, wrap);
        if (!filters.TryGetValue(key, out var filter))
        {
            filters.Add(key, filter = new GunsmithLayerFilter(state, frame, preview, wrap, masks));
        }
        filter.Draw(host, sampledTextures, crop, placement, tint, depth);
        return true;
    }

    private void RefreshMasks()
    {
        bool changed = false;
        for (int i = 0; i < atlases.Length; i++)
        {
            if (ReferenceEquals(sampledTextures[i], atlases[i].Texture)) { continue; }
            var texture = atlases[i].Texture;
            masks[i] = GunsmithLayerOpacity.For(texture);
            sampledTextures[i] = texture;
            changed = true;
        }
        if (changed)
        {
            partialAlpha = masks.Any(mask => mask.HasPartialAlpha);
            coverage = null;
            filters.Clear();
            maskVersion++;
        }
    }

    private void Draw(ISpriteBatch batch, Rectangle crop, Matrix transform, Color color, float depth,
        Rectangle? tile = null, Matrix canvasToTile = default, bool preview = false)
    {
        if (color.A == 0) { return; }
        RefreshMasks();
        bool maskOverlap = partialAlpha || (color.A < 255 && atlases.Length > 1);
        if (maskOverlap) { coverage ??= GunsmithLayerOpacity.Build(state, masks); }
        // Adjacent representable depths keep the parts ordered in the world's back-to-front batch.
        float layerDepth = depth;
        for (int i = 1; i < atlases.Length; i++) { layerDepth = MathF.BitIncrement(layerDepth); }
        for (int i = 0; i < atlases.Length; i++, layerDepth = MathF.BitDecrement(layerDepth))
        {
            var layer = state.Layers[i];
            var texture = sampledTextures[i];
            if (maskOverlap)
            {
                foreach (var region in coverage![i])
                {
                    DrawRegion(Rectangle.Intersect(region.Bounds, crop), region.Tint(color, preview));
                }
            }
            else { DrawRegion(crop, color); }

            void DrawRegion(Rectangle bounds, Color tint)
            {
                if (tint.A == 0 || bounds.IsEmpty) { return; }
                Vector2 min = Vector2.Max(layer.Offset, bounds.Location.ToVector2());
                Vector2 max = Vector2.Min(layer.Offset + layer.SourceRect.Size.ToVector2() * layer.Scale,
                    new Vector2(bounds.Right, bounds.Bottom));
                if (min.X >= max.X || min.Y >= max.Y) { return; }
                bool mirror = transform.M11 * transform.M22 - transform.M12 * transform.M21 < 0;
                float left = mirror ? max.X : min.X, right = mirror ? min.X : max.X;
                quad[0] = Corner(new(left, min.Y));
                quad[1] = Corner(new(right, min.Y));
                quad[2] = Corner(new(left, max.Y));
                quad[3] = Corner(new(right, max.Y));
                if (tile is { } clip)
                {
                    DrawClippedTile(batch, texture, quad, layerDepth, clip, Matrix.Invert(transform) * canvasToTile);
                }
                else { batch.Draw(texture, quad, layerDepth); }

                VertexPositionColorTexture Corner(Vector2 canvas)
                {
                    Vector2 uv = (layer.SourceRect.Location.ToVector2() + (canvas - layer.Offset) / layer.Scale)
                        / new Vector2(texture.Width, texture.Height);
                    return new(new Vector3(Vector2.Transform(canvas, transform), layerDepth), tint, uv);
                }
            }
        }
        if (batch is SpriteBatch host) { FlushIfNeeded(host); }
    }

    // Only the last row/column of a resized static item can cut through a rotated part.
    internal static void DrawClippedTile(ISpriteBatch batch, Texture2D texture, VertexPositionColorTexture[] quad,
        float depth, Rectangle clip, Matrix toTile)
    {
        Span<VertexPositionColorTexture> polygon = stackalloc VertexPositionColorTexture[8];
        Span<VertexPositionColorTexture> output = stackalloc VertexPositionColorTexture[8];
        polygon[0] = quad[0]; polygon[1] = quad[1]; polygon[2] = quad[3]; polygon[3] = quad[2];
        int count = 4;
        for (int edge = 0; edge < 4 && count > 0; edge++)
        {
            int n = 0;
            var previous = polygon[count - 1];
            float d0 = Distance(previous);
            for (int j = 0; j < count; j++)
            {
                var current = polygon[j];
                float d1 = Distance(current);
                if ((d0 < 0 && d1 > 0) || (d0 > 0 && d1 < 0))
                {
                    float t = d0 / (d0 - d1);
                    output[n++] = new(Vector3.Lerp(previous.Position, current.Position, t), current.Color,
                        Vector2.Lerp(previous.TextureCoordinate, current.TextureCoordinate, t));
                }
                if (d1 >= 0) { output[n++] = current; }
                previous = current;
                d0 = d1;
            }
            output[..n].CopyTo(polygon);
            count = n;

            float Distance(VertexPositionColorTexture v)
            {
                var p = Vector3.Transform(v.Position, toTile);
                return edge switch { 0 => p.X, 1 => clip.Width - p.X, 2 => p.Y, _ => clip.Height - p.Y };
            }
        }
        for (int i = 2; i < count; i++)
        {
            quad[0] = polygon[0]; quad[1] = polygon[i - 1]; quad[2] = quad[3] = polygon[i];
            batch.Draw(texture, quad, depth);
        }
    }
}
