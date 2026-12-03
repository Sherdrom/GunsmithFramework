namespace GunsmithFramework;

// The light map samples the whole sprite's alpha, including four neighboring texels for blur.
// Sampling each atlas separately would include unrelated parts and add the same silhouette twice.
internal sealed class GunsmithHighlight(GunsmithLayerFrame frame, GunsmithSpriteState state, GunsmithLayerOpacity[] masks)
{
    private static readonly AccessTools.FieldRef<SpriteBatch, Matrix?> batchTransform =
        AccessTools.FieldRefAccess<SpriteBatch, Matrix?>("_matrix");
    private static readonly AccessTools.FieldRef<SpriteBatch, SpriteBatch.EffectWithParams> batchEffect =
        AccessTools.FieldRefAccess<SpriteBatch, SpriteBatch.EffectWithParams>("_effect");

    private readonly Matrix toCanvas = Matrix.Invert(frame.CanvasToFrame);
    // Neighboring light-map samples reuse texels. Bound the cache independently of canvas size.
    private readonly (Point? Point, float Alpha)[] samples = new (Point?, float)[1024];
    private readonly VertexPositionColorTexture[] quad = new VertexPositionColorTexture[4];

    internal void Draw(SpriteBatch batch, Matrix placement, Point slice, Effect effect, float depth)
    {
        Matrix camera = batchTransform(batch) ?? Matrix.Identity;
        Matrix screen = placement * camera;
        if (screen.Determinant() == 0) { return; }
        Matrix toFrame = Matrix.Invert(screen), toWorld = Matrix.Invert(camera);
        Vector2 a = Vector2.Transform(Vector2.Zero, screen), b = Vector2.Transform(new Vector2(slice.X, 0), screen);
        Vector2 c = Vector2.Transform(new Vector2(0, slice.Y), screen), d = Vector2.Transform(slice.ToVector2(), screen);
        Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)), max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        int left = Math.Max(0, (int)MathF.Floor(min.X)), top = Math.Max(0, (int)MathF.Floor(min.Y));
        int right = Math.Min(GameMain.GraphicsWidth, (int)MathF.Ceiling(max.X));
        int bottom = Math.Min(GameMain.GraphicsHeight, (int)MathF.Ceiling(max.Y));
        Vector4 light = effect.Parameters["color"].GetValueVector4();
        float blur = effect.CurrentTechnique.Name == "SolidColorBlur" ? effect.Parameters["blurDistance"].GetValueSingle() : 0;
        Vector2 tap = frame.Size.ToVector2() * blur, cross = new(tap.X, -tap.Y);
        var original = batchEffect(batch);
        batch.SwapEffect(null);
        try
        {
            for (int y = top; y < bottom; y++)
            {
                Color last = Color.Transparent;
                int start = left;
                for (int x = left; x <= right; x++)
                {
                    Color next = Color.Transparent;
                    Vector2 p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), toFrame);
                    if (x < right && p.X >= 0 && p.Y >= 0 && p.X < slice.X && p.Y < slice.Y)
                    {
                        float alpha = blur == 0 ? Sample(p) :
                            (Sample(p + tap) + Sample(p - tap) + Sample(p + cross) + Sample(p - cross)) * 0.25f;
                        Vector4 value = light * (255 * alpha);
                        next = new Color((int)MathF.Round(value.X), (int)MathF.Round(value.Y),
                            (int)MathF.Round(value.Z), (int)MathF.Round(value.W));
                    }
                    if (next == last) { continue; }
                    if (last.A > 0)
                    {
                        quad[0] = Corner(start, y); quad[1] = Corner(x, y);
                        quad[2] = Corner(start, y + 1); quad[3] = Corner(x, y + 1);
                        batch.Draw(GUI.WhiteTexture, quad, depth);
                    }
                    last = next;
                    start = x;
                }

                VertexPositionColorTexture Corner(int x, int row)
                    => new(new Vector3(Vector2.Transform(new Vector2(x, row), toWorld), depth), last, Vector2.Zero);
            }
            GunsmithLayerRenderer.FlushIfNeeded(batch);
        }
        finally { batch.SwapEffect(original); }
    }

    // The native light map uses LinearWrap on the padded world frame.
    internal float Sample(Vector2 p)
    {
        p -= new Vector2(0.5f);
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
        return MathHelper.Lerp(MathHelper.Lerp(Alpha(x, y), Alpha(x + 1, y), p.X - x),
            MathHelper.Lerp(Alpha(x, y + 1), Alpha(x + 1, y + 1), p.X - x), p.Y - y);
    }

    private float Alpha(int x, int y)
    {
        x = (x % frame.Size.X + frame.Size.X) % frame.Size.X;
        y = (y % frame.Size.Y + frame.Size.Y) % frame.Size.Y;
        ref var cached = ref samples[(x + 37 * y) & (samples.Length - 1)];
        Point key = new(x, y);
        if (cached.Point == key) { return cached.Alpha; }
        Vector2 p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), toCanvas);
        float alpha = 0;
        if (state.ContentBounds.Contains((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y)))
        {
            Vector2 center = new(MathF.Floor(p.X) + 0.5f, MathF.Floor(p.Y) + 0.5f);
            for (int i = 0; i < masks.Length; i++)
            {
                var layer = state.Layers[i];
                Vector2 uv = (center - layer.Offset) / layer.Scale;
                if (uv.X < 0 || uv.X >= layer.SourceRect.Width || uv.Y < 0 || uv.Y >= layer.SourceRect.Height) { continue; }
                byte a = masks[i].At(layer.SourceRect.X + (int)uv.X, layer.SourceRect.Y + (int)uv.Y);
                alpha = MathF.Round(a + alpha * (1 - a / 255f));
            }
        }
        cached = (key, alpha / 255f);
        return cached.Alpha;
    }
}
