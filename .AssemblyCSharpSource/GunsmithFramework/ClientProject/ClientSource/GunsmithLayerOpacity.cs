namespace GunsmithFramework;

// The host uses non-premultiplied source-over. Fading each overlapping part independently
// would darken drag shadows and show covered parts through a disabled inventory icon.
internal sealed class GunsmithLayerOpacity
{
    private static readonly ConditionalWeakTable<Texture2D, GunsmithLayerOpacity> cache = new();
    private readonly byte[] alpha;
    private readonly int width;
    internal readonly bool HasPartialAlpha;

    internal GunsmithLayerOpacity(int width, byte[] alpha)
    {
        this.width = width;
        this.alpha = alpha;
        HasPartialAlpha = alpha.Any(a => a is > 0 and < 255);
    }

    internal byte At(int x, int y)
        => alpha[Math.Clamp(y, 0, alpha.Length / width - 1) * width + Math.Clamp(x, 0, width - 1)];

    internal static GunsmithLayerOpacity For(Texture2D texture) => cache.GetValue(texture, Read);
    internal static void Clear() => cache.Clear();

    private static GunsmithLayerOpacity Read(Texture2D texture)
    {
        int w = texture.Width, h = texture.Height;
        byte[] alpha = new byte[checked(w * h)];
        if (texture.Format == SurfaceFormat.Dxt5)
        {
            // Barotrauma optionally uses BC3. Its first eight bytes encode sixteen alpha values.
            byte[] blocks = new byte[((w + 3) / 4) * ((h + 3) / 4) * 16];
            texture.GetData(blocks);
            DecodeDxt5(blocks, alpha, w, h);
        }
        else
        {
            var pixels = new Color[alpha.Length];
            texture.GetData(pixels);
            for (int i = 0; i < alpha.Length; i++) { alpha[i] = pixels[i].A; }
        }
        return new(w, alpha);
    }

    internal static void DecodeDxt5(byte[] blocks, byte[] alpha, int width, int height)
    {
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int block = (y / 4 * ((width + 3) / 4) + x / 4) * 16;
            int bit = ((y % 4) * 4 + x % 4) * 3;
            int index = (BitConverter.ToUInt16(blocks, block + 2 + bit / 8) >> (bit % 8)) & 7;
            int a = blocks[block], b = blocks[block + 1];
            alpha[y * width + x] = (byte)(index switch
            {
                0 => a, 1 => b,
                _ when a > b => ((8 - index) * a + (index - 1) * b) / 7,
                6 => 0, 7 => 255,
                _ => ((6 - index) * a + (index - 1) * b) / 5
            });
        }
    }

    internal readonly record struct Region(Rectangle Bounds, float Transmission, float Alpha)
    {
        internal Color Tint(Color color, bool preview)
        {
            float fade = color.A / 255f;
            // Remaining background transmission above this part after fading the assembled image.
            float remaining = 1 - fade + fade * Transmission;
            float a = remaining > 0 ? color.A * Transmission / remaining : 0;
            // Each former offscreen pass multiplied RGB by the composite alpha on sampling.
            float rgb = preview ? Alpha : Alpha * Alpha;
            return new Color((int)MathF.Round(color.R * rgb), (int)MathF.Round(color.G * rgb),
                (int)MathF.Round(color.B * rgb), (int)MathF.Round(a));
        }
    }

    // Store only coverage rectangles, never weapon colors. Sample the same pixel centers
    // as the old point-sampled canvas, and coalesce equal runs across adjacent scanlines.
    internal static List<Region>[] Build(GunsmithSpriteState state, GunsmithLayerOpacity[] masks)
    {
        var layers = state.Layers;
        var regions = new List<Region>[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            var result = regions[i] = new();
            var layer = layers[i];
            Vector2 end = layer.Offset + layer.SourceRect.Size.ToVector2() * layer.Scale;
            int left = Math.Max(0, (int)MathF.Floor(layer.Offset.X)), right = Math.Min(state.Canvas.Right, (int)MathF.Ceiling(end.X));
            int top = Math.Max(0, (int)MathF.Floor(layer.Offset.Y)), bottom = Math.Min(state.Canvas.Bottom, (int)MathF.Ceiling(end.Y));
            Dictionary<(int X, int Width, float Transmission, float Alpha), int> last = new(), row = new();
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right;)
                {
                    var sample = Coverage(x, y, i);
                    int start = x++;
                    while (x < right && Coverage(x, y, i) == sample) { x++; }
                    if (sample.Transmission == 0 || sample.Alpha == 0) { continue; }
                    var key = (start, x - start, sample.Transmission, sample.Alpha);
                    if (last.TryGetValue(key, out int index))
                    {
                        var r = result[index];
                        Rectangle bounds = r.Bounds;
                        bounds.Height++;
                        result[index] = r with { Bounds = bounds };
                    }
                    else
                    {
                        index = result.Count;
                        result.Add(new(new Rectangle(start, y, x - start, 1), sample.Transmission, sample.Alpha));
                    }
                    row.Add(key, index);
                }
                (last, row) = (row, last);
                row.Clear();
            }
        }
        return regions;

        (float Transmission, float Alpha) Coverage(int x, int y, int layerIndex)
        {
            float transmission = 1, above = 1;
            for (int j = layers.Length - 1; j >= 0; j--)
            {
                if (j == layerIndex) { above = transmission; }
                var part = layers[j];
                Vector2 uv = (new Vector2(x + 0.5f, y + 0.5f) - part.Offset) / part.Scale;
                if (uv.X < 0 || uv.Y < 0 || uv.X >= part.SourceRect.Width || uv.Y >= part.SourceRect.Height) { continue; }
                transmission *= 1 - masks[j].At(part.SourceRect.X + (int)uv.X, part.SourceRect.Y + (int)uv.Y) / 255f;
            }
            return (above, 1 - transmission);
        }
    }
}
