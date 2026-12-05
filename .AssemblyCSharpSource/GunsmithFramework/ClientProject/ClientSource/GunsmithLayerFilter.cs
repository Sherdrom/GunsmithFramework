namespace GunsmithFramework;

// A linear sample can cross a part boundary. Resolve the four contributing canvas texels
// first, then interpolate once. Opaque spans within a part still sample its original atlas.
internal sealed class GunsmithLayerFilter
{
    private readonly record struct Texel(int Layer, uint Value);
    private readonly Point size;
    private readonly Rectangle bounds;
    private readonly (long Key, Texel Sample)[] texels;
    private readonly GunsmithSpriteState state;
    private readonly Matrix toCanvas;
    private readonly bool preview;
    private readonly GunsmithLayerOpacity[] atlases;
    private readonly bool wrap;
    private const int Transparent = 0, Mixed = -1;
    private const int TexelCacheSize = 1 << 17;
    private readonly record struct DrawSpan(int First, int End, int Y, Vector2 UvOffset, Color Color, bool Clip);

    private readonly List<DrawSpan>[] spans;
    private readonly VertexPositionColorTexture[] edgeQuad = new VertexPositionColorTexture[4];
    private Matrix lastTransform;
    private Rectangle lastCrop;
    private Rectangle lastClip;
    private readonly VertexPositionColorTexture[] vertices = new VertexPositionColorTexture[512];
    private static readonly AccessTools.FieldRef<SpriteBatch, Matrix?> cameraMatrix =
        AccessTools.FieldRefAccess<SpriteBatch, Matrix?>("_matrix");

    internal GunsmithLayerFilter(GunsmithSpriteState state, GunsmithLayerFrame frame, bool preview,
        bool wrap, GunsmithLayerOpacity[] masks)
    {
        this.state = state;
        this.preview = preview;
        toCanvas = Matrix.Invert(frame.CanvasToFrame);
        size = frame.Size;
        this.wrap = wrap;
        atlases = masks;
        spans = Enumerable.Range(0, masks.Length + 1).Select(_ => new List<DrawSpan>()).ToArray();
        bounds = Rectangle.Intersect(new Rectangle(Point.Zero, size), TransformBounds(state.ContentBounds, frame.CanvasToFrame));
        // Cache only sampled texels; large world scales must not allocate an entire virtual frame.
        texels = new (long, Texel)[Math.Min((long)bounds.Width * bounds.Height, TexelCacheSize)];
    }

    private Texel Resolve(int x, int y)
    {
        Vector2 p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), toCanvas);
        int cx = (int)MathF.Floor(p.X), cy = (int)MathF.Floor(p.Y);
        if (!state.ContentBounds.Contains(cx, cy)) { return default; }
        Vector2 center = new(cx + 0.5f, cy + 0.5f);
        Texel sample = default;
        for (int i = 0; i < atlases.Length; i++)
        {
            var part = state.Layers[i];
            Vector2 uv = (center - part.Offset) / part.Scale;
            if (uv.X < 0 || uv.Y < 0 || uv.X >= part.SourceRect.Width || uv.Y >= part.SourceRect.Height) { continue; }
            int index = atlases[i].Index(part.SourceRect.X + (int)uv.X, part.SourceRect.Y + (int)uv.Y);
            var pixel = atlases[i].Pixel(index);
            if (pixel.A == 255) { sample = new(i + 1, (uint)index); }
            else if (pixel.A > 0)
            {
                Color under = Read(sample);
                sample = new(Mixed, new Color(Over(pixel.R, under.R), Over(pixel.G, under.G),
                    Over(pixel.B, under.B), Over(255, under.A)).PackedValue);
                int Over(int src, int dst) => (src * pixel.A + dst * (255 - pixel.A) + 127) / 255;
            }
        }
        if (!preview && sample.Layer == Mixed)
        {
            var composite = new Color(sample.Value);
            sample = new(Mixed, new Color((composite.R * composite.A + 127) / 255, (composite.G * composite.A + 127) / 255,
                (composite.B * composite.A + 127) / 255, (int)composite.A).PackedValue);
        }
        return sample;
    }

    private Color Read(Texel s) => s.Layer > 0 ? atlases[s.Layer - 1].Pixel((int)s.Value) : new Color(s.Value);

    private Texel At(int x, int y)
    {
        if ((uint)x >= size.X) { x = wrap ? (x < 0 ? size.X - 1 : 0) : Math.Clamp(x, 0, size.X - 1); }
        if ((uint)y >= size.Y) { y = wrap ? (y < 0 ? size.Y - 1 : 0) : Math.Clamp(y, 0, size.Y - 1); }
        if (!bounds.Contains(x, y)) { return default; }
        long index = (long)(y - bounds.Y) * bounds.Width + x - bounds.X;
        ref var entry = ref texels[(int)(index & (TexelCacheSize - 1))];
        if (entry.Key != index + 1) { entry = (index + 1, Resolve(x, y)); }
        return entry.Sample;
    }

    // Return the atlas and affine UV offset for native filtering, or the color of a mixed footprint.
    internal (int Layer, Vector2 Offset, Color Color) Sample(Vector2 p)
    {
        float fx = p.X - 0.5f, fy = p.Y - 0.5f;
        int x = (int)MathF.Floor(fx), y = (int)MathF.Floor(fy);
        Texel a = At(x, y), b = At(x + 1, y), c = At(x, y + 1), d = At(x + 1, y + 1);
        if (a.Layer == b.Layer && a.Layer == c.Layer && a.Layer == d.Layer)
        {
            if (a.Layer == Transparent) { return default; }
            if (a.Layer > 0)
            {
                int width = atlases[a.Layer - 1].Width;
                if (b.Value == a.Value + 1 && c.Value == a.Value + width && d.Value == c.Value + 1 &&
                    a.Value % width != width - 1)
                {
                    return (a.Layer, new Vector2((int)a.Value % width - x, (int)a.Value / width - y), Color.White);
                }
            }
        }
        float tx = fx - x, ty = fy - y;
        Vector4 color = Vector4.Lerp(Vector4.Lerp(Read(a).ToVector4(), Read(b).ToVector4(), tx),
            Vector4.Lerp(Read(c).ToVector4(), Read(d).ToVector4(), tx), ty);
        Color result = new((int)MathF.Round(color.X * 255), (int)MathF.Round(color.Y * 255),
            (int)MathF.Round(color.Z * 255), (int)MathF.Round(color.W * 255));
        return result.A == 0 ? default : (Mixed, Vector2.Zero, result);
    }

    internal void Draw(SpriteBatch batch, Texture2D[] textures, Rectangle crop, Matrix placement, Color tint, float depth)
    {
        Matrix camera = cameraMatrix(batch) ?? Matrix.Identity, screen = placement * camera;
        if (screen.Determinant() == 0) { return; }
        // Shadows, tinted icons and integer camera motion share the same coverage.
        Vector2 offset = new(MathF.Floor(screen.M41), MathF.Floor(screen.M42));
        screen.M41 -= offset.X; screen.M42 -= offset.Y;
        Matrix toFrame = Matrix.Invert(screen), toWorld = Matrix.CreateTranslation(offset.X, offset.Y, 0) * Matrix.Invert(camera);
        Rectangle visible = bounds;
        visible.Inflate(1, 1);
        visible = wrap ? crop : Rectangle.Intersect(visible, crop);
        Rectangle clip = TransformBounds(visible, screen);
        if (GameMain.GraphicsWidth > 0 && GameMain.GraphicsHeight > 0)
        {
            clip = Rectangle.Intersect(clip, new Rectangle(-(int)offset.X, -(int)offset.Y, GameMain.GraphicsWidth, GameMain.GraphicsHeight));
        }
        if (screen != lastTransform || crop != lastCrop || clip != lastClip)
        {
            foreach (var group in spans) { group.Clear(); }
            Vector2 radius = new((Math.Abs(toFrame.M11) + Math.Abs(toFrame.M21)) / 2,
                (Math.Abs(toFrame.M12) + Math.Abs(toFrame.M22)) / 2);
            for (int y = clip.Top; y < clip.Bottom; y++)
            {
                int start = clip.Left;
                (int Layer, Vector2 Offset, Color Color) last = default;
                bool lastEdge = false;
                for (int x = start; x <= clip.Right; x++)
                {
                    var p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), toFrame);
                    bool outside = x == clip.Right || p.X + radius.X <= crop.Left || p.X - radius.X >= crop.Right
                        || p.Y + radius.Y <= crop.Top || p.Y - radius.Y >= crop.Bottom;
                    var sample = outside ? default : Sample(p);
                    bool edge = sample.Layer != Transparent && (p.X - radius.X < crop.Left || p.X + radius.X > crop.Right
                        || p.Y - radius.Y < crop.Top || p.Y + radius.Y > crop.Bottom);
                    if (sample == last && edge == lastEdge) { continue; }
                    if (last.Layer != Transparent)
                    {
                        spans[Math.Max(0, last.Layer)].Add(new(start, x, y, last.Offset, last.Color, lastEdge));
                    }
                    start = x;
                    last = sample;
                    lastEdge = edge;
                }
            }
            lastTransform = screen; lastCrop = crop; lastClip = clip;
        }
        Matrix toCrop = Matrix.Invert(placement) * Matrix.CreateTranslation(-crop.X, -crop.Y, 0);
        for (int group = 0; group < spans.Length; group++)
        {
            if (spans[group].Count == 0) { continue; }
            var texture = group == 0 ? GUI.WhiteTexture : textures[group - 1];
            int n = 0;
            foreach (var span in spans[group])
            {
                Color color = group == 0 ? Modulate(span.Color, tint) : tint;
                // Let the same rasterizer as the native sprite decide coverage at rotated crop edges.
                var target = span.Clip ? edgeQuad : vertices;
                int k = span.Clip ? 0 : n;
                target[k++] = Corner(span.First, span.Y);
                target[k++] = Corner(span.End, span.Y);
                target[k++] = Corner(span.First, span.Y + 1);
                target[k++] = Corner(span.End, span.Y + 1);
                if (span.Clip)
                {
                    GunsmithLayerRenderer.DrawClippedTile(batch, texture, edgeQuad, depth, new Rectangle(Point.Zero, crop.Size), toCrop);
                }
                else { n = k; }
                if (n == vertices.Length) { batch.Draw(texture, vertices, depth, n / 4); n = 0; }
                VertexPositionColorTexture Corner(int x, int y)
                {
                    var s = new Vector2(x, y);
                    Vector2 uv = group == 0 ? Vector2.Zero : (Vector2.Transform(s, toFrame) + span.UvOffset) / new Vector2(texture.Width, texture.Height);
                    return new(new Vector3(Vector2.Transform(s, toWorld), depth), color, uv);
                }
            }
            if (n > 0) { batch.Draw(texture, vertices, depth, n / 4); }
        }
        GunsmithLayerRenderer.FlushIfNeeded(batch);
    }

    private static Rectangle TransformBounds(Rectangle area, Matrix transform)
    {
        Vector2 a = Project(area.Left, area.Top), b = Project(area.Right, area.Top);
        Vector2 c = Project(area.Left, area.Bottom), d = Project(area.Right, area.Bottom);
        Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        int left = (int)MathF.Floor(min.X), top = (int)MathF.Floor(min.Y);
        return new(left, top, (int)MathF.Ceiling(max.X) - left, (int)MathF.Ceiling(max.Y) - top);
        Vector2 Project(int x, int y) => Vector2.Transform(new Vector2(x, y), transform);
    }

    private static Color Modulate(Color c, Color tint) => tint == Color.White ? c :
        new Color((c.R * tint.R + 127) / 255, (c.G * tint.G + 127) / 255,
            (c.B * tint.B + 127) / 255, (c.A * tint.A + 127) / 255);
}
