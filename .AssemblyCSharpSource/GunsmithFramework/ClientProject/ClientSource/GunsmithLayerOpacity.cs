namespace GunsmithFramework;

// The host uses non-premultiplied source-over. Fading each overlapping part independently
// would darken drag shadows and show covered parts through a disabled inventory icon.
internal sealed class GunsmithLayerOpacity
{
    private static readonly ConditionalWeakTable<Texture2D, GunsmithLayerOpacity> cache = new();
    private readonly Color[] pixels;
    private readonly int width;
    internal readonly bool HasPartialAlpha;

    internal GunsmithLayerOpacity(int width, Color[] pixels)
    {
        this.width = width;
        this.pixels = pixels;
        HasPartialAlpha = pixels.Any(p => p.A is > 0 and < 255);
    }

    internal int Width => width;
    internal int Index(int x, int y) => Math.Clamp(y, 0, pixels.Length / width - 1) * width + Math.Clamp(x, 0, width - 1);
    internal Color Pixel(int index) => pixels[index];

    internal byte At(int x, int y) => Pixel(Index(x, y)).A;

    internal static GunsmithLayerOpacity For(Texture2D texture) => cache.GetValue(texture, Read);
    internal static void Clear() => cache.Clear();

    private static GunsmithLayerOpacity Read(Texture2D texture)
    {
        int w = texture.Width, h = texture.Height;
        if (texture.Format == SurfaceFormat.Dxt5)
        {
            byte[] blocks = new byte[((w + 3) / 4) * ((h + 3) / 4) * 16];
            texture.GetData(blocks);
            return new(w, DecodeDxt5(blocks, w, h));
        }
        var pixels = new Color[checked(w * h)];
        texture.GetData(pixels);
        return new(w, pixels);
    }

    internal static Color[] DecodeDxt5(byte[] blocks, int width, int height)
    {
        byte[] rgba = decodeBlocks(blocks, width, height);
        return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Color>(rgba).ToArray();
    }

    // Use the same BC3 decoder as the game's MonoGame content reader.
    private static readonly Func<byte[], int, int, byte[]> decodeBlocks =
        AccessTools.Method(typeof(Texture2D).Assembly.GetType("Microsoft.Xna.Framework.Graphics.DxtUtil"),
            "DecompressDxt5", [typeof(byte[]), typeof(int), typeof(int)]).CreateDelegate<Func<byte[], int, int, byte[]>>();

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
