namespace GunsmithFramework
{
    public static partial class GunsmithApi
    {
        private static ImmutableArray<GunsmithLayer> ParseLayers(string layerSpec)
        {
            List<GunsmithLayer> layers = new();
            foreach (string layerText in layerSpec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = layerText.Split('|', StringSplitOptions.TrimEntries);
                if (parts.Length < 7) { continue; }
                bool hasItemIdentifier = parts.Length >= 8;
                int texturePathIndex = hasItemIdentifier ? 3 : 2;
                int sourceRectIndex = hasItemIdentifier ? 4 : 3;
                int offsetIndex = hasItemIdentifier ? 5 : 4;
                int orderIndex = hasItemIdentifier ? 6 : 5;
                int scaleIndex = hasItemIdentifier ? 7 : 6;

                if (!TryParseRectangle(parts[sourceRectIndex], out Rectangle sourceRect) || sourceRect.Width <= 0 || sourceRect.Height <= 0) { continue; }
                if (!TryParseVector2(parts[offsetIndex], out Vector2 offset)) { continue; }
                if (!int.TryParse(parts[orderIndex], out int order)) { order = 0; }
                float scale = 1.0f;
                if (!float.TryParse(parts[scaleIndex], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out scale) || !float.IsFinite(scale) || scale <= 0)
                {
                    scale = 1.0f;
                }

                layers.Add(new GunsmithLayer
                {
                    SlotPath = parts[0],
                    PartId = parts[1],
                    ItemIdentifier = hasItemIdentifier ? parts[2] : string.Empty,
                    TexturePath = parts[texturePathIndex],
                    SourceRect = sourceRect,
                    Offset = offset,
                    Scale = scale,
                    Order = order
                });
            }

            return layers.OrderBy(layer => layer.Order).ToImmutableArray();
        }

        private static Rectangle CalculateContentBounds(IReadOnlyList<GunsmithLayer> layers, int canvasWidth, int canvasHeight)
        {
            if (layers.Count == 0)
            {
                return new Rectangle(0, 0, Math.Max(canvasWidth, 1), Math.Max(canvasHeight, 1));
            }

            Rectangle bounds = layers[0].DrawBounds;
            for (int i = 1; i < layers.Count; i++)
            {
                bounds = Rectangle.Union(bounds, layers[i].DrawBounds);
            }

            Rectangle canvas = new(0, 0, Math.Max(canvasWidth, 1), Math.Max(canvasHeight, 1));
            Rectangle clipped = Rectangle.Intersect(bounds, canvas);
            return clipped.Width > 0 && clipped.Height > 0 ? clipped : canvas;
        }

        private static Vector2 Rotate(Vector2 value, float radians)
        {
            float cos = MathF.Cos(radians);
            float sin = MathF.Sin(radians);
            return new Vector2(
                value.X * cos - value.Y * sin,
                value.X * sin + value.Y * cos);
        }

        private static GunsmithInventorySettings ParseInventorySettings(string value)
        {
            GunsmithInventorySettings settings = GunsmithInventorySettings.Default;
            if (string.IsNullOrWhiteSpace(value)) { return settings; }

            foreach (string entry in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) || !float.IsFinite(parsed))
                {
                    continue;
                }

                settings = parts[0] switch
                {
                    "scale" when parsed > 0.0f => settings with { Scale = parsed },
                    "rotation" => settings with { RotationDegrees = parsed },
                    "padding" when parsed >= 0.0f => settings with { Padding = parsed },
                    _ => settings
                };
            }

            return settings;
        }

        private static GunsmithWorldSettings ParseWorldSettings(string value)
        {
            GunsmithWorldSettings settings = GunsmithWorldSettings.Default;
            if (string.IsNullOrWhiteSpace(value)) { return settings; }

            foreach (string entry in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) || !float.IsFinite(parsed))
                {
                    continue;
                }

                settings = parts[0] switch
                {
                    "scale" when parsed > 0.0f => settings with { Scale = parsed },
                    "rotation" => settings with { RotationDegrees = parsed },
                    "padding" when parsed >= 0.0f => settings with { Padding = parsed },
                    "offsetX" => settings with { Offset = new Vector2(parsed, settings.Offset.Y) },
                    "offsetY" => settings with { Offset = new Vector2(settings.Offset.X, parsed) },
                    _ => settings
                };
            }

            return settings;
        }

        private static string BuildSpriteSignature(string layerSpec, string inventorySpec, string worldSpec, int width, int height)
            => string.Concat(layerSpec, "|inventory:", inventorySpec, "|world:", worldSpec, "|canvas:", width, "x", height);

        internal static bool TryParseRectangle(string value, out Rectangle rectangle)
        {
            rectangle = default;
            string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 4) { return false; }
            if (!int.TryParse(parts[0], out int x)) { return false; }
            if (!int.TryParse(parts[1], out int y)) { return false; }
            if (!int.TryParse(parts[2], out int width)) { return false; }
            if (!int.TryParse(parts[3], out int height)) { return false; }
            rectangle = new Rectangle(x, y, width, height);
            return true;
        }

        private static bool TryParseVector2(string value, out Vector2 vector)
        {
            vector = default;
            string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 2) { return false; }
            if (!float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)) { return false; }
            if (!float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)) { return false; }
            if (!float.IsFinite(x) || !float.IsFinite(y)) { return false; }
            vector = new Vector2(x, y);
            return true;
        }
    }
}
