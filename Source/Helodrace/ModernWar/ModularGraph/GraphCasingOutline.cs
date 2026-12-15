using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// The map outline of an ejected case: the rifle outline's style (<see cref="GraphWeaponOutline"/>: the image's alpha at
    /// 1024 px per cell, grown and filled black, drawn just under the image), but thinner. A case is far smaller than a
    /// rifle, and the rifle's 16 px edge would swallow it; its edge is instead about 1.2 times the dark edge of Combat
    /// Extended's thrown rifle casing (Fleck_BulletCasing: about 1.5 px on a 128 px image drawn at 0.3 to 0.5 of a cell,
    /// about 0.0047 cells), so cases read alike with and without CE. One texture is cached per case image.
    /// </summary>
    public static class GraphCasingOutline
    {
        /// <summary>Outline width in outline pixels (1024 per cell): 1.2 x 0.0047 cells.</summary>
        public const float Radius = 5.8f;

        public sealed class Silhouette
        {
            public Material material;
            /// <summary>Size in map cells, centred on the case image.</summary>
            public Vector2 sizeCells;
        }

        private static readonly Dictionary<string, Silhouette> cache = new Dictionary<string, Silhouette>();

        /// <summary>The outline of the case image <paramref name="texPath"/> of <paramref name="pixels"/> canvas pixels, or null.</summary>
        public static Silhouette For(string texPath, Vector2 pixels, GraphRect sourceRect = null)
        {
            string key = sourceRect == null
                ? texPath
                : $"{texPath}|{sourceRect.x:F1},{sourceRect.y:F1},{sourceRect.w:F1},{sourceRect.h:F1}";
            if (cache.TryGetValue(key, out Silhouette result)) return result;
            result = Build(texPath, pixels, sourceRect);
            cache[key] = result;
            return result;
        }

        private static Silhouette Build(string texPath, Vector2 pixels, GraphRect sourceRect)
        {
            int pad = (int)MathF.Ceiling(Radius) + 2;
            int w = Math.Max(1, (int)MathF.Round(pixels.X * GraphWeaponOutline.Scale));
            int h = Math.Max(1, (int)MathF.Round(pixels.Y * GraphWeaponOutline.Scale));
            byte[] alpha = GraphWeaponOutline.LayerAlpha(texPath, w, h, sourceRect);
            if (alpha == null) return null;
            int width = w + pad * 2, height = h + pad * 2;
            // Solid pixels of the case (rows bottom-up, as read back and as the texture is written).
            var solid = new List<(int x, int y)>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (alpha[y * w + x] >= 128) solid.Add((x + pad, y + pad));
            var pixelsOut = new UnityEngine.Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    // Exact distance to the nearest solid pixel: a case image is small enough to search directly.
                    float best = float.MaxValue;
                    foreach ((int sx, int sy) in solid)
                    {
                        float dx = sx - x, dy = sy - y, d = dx * dx + dy * dy;
                        if (d < best) best = d;
                    }
                    byte a = (byte)(Math.Clamp(Radius + 0.5f - MathF.Sqrt(best), 0f, 1f) * 255f);
                    pixelsOut[y * width + x] = new Color32(0, 0, 0, a).ToGame();
                }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "HDG_GraphCasingOutline",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixelsOut);
            texture.Apply(true, true);
            // The case part is w x h outline pixels for pixels.X x pixels.Y canvas pixels; scale so it covers the case exactly.
            Vector2 cellsPerOutlinePixel = pixels * GraphWeaponWorldRenderer.CellsPerPixel / new Vector2(w, h);
            return new Silhouette
            {
                material = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderDatabase.Transparent)),
                sizeCells = new Vector2(width, height) * cellsPerOutlinePixel,
            };
        }
    }
}
