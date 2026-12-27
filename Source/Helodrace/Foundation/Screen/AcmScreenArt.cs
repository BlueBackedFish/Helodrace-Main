using System;
using UnityEngine;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Color32 = Waylith.Math.Color32;
using Rect = Waylith.Math.Rect;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Textures of the ACM screen effects, made the first time they are drawn, and the quads that place them. The engine's
    /// GUI always clamps textures at their edge, so patterns repeat by laying large tiles side by side.
    /// </summary>
    internal static class AcmScreenArt
    {
        internal const float Cell = 32f;
        internal const float GridTile = 512f;
        internal const float ScanTile = 512f;
        internal const float NoiseTile = 512f;
        private const int GridLevels = 4;

        private static readonly Texture2D[] grids = new Texture2D[GridLevels];
        private static Texture2D scanlines;
        private static Texture2D vignette;
        private static Texture2D noise;
        private static Texture2D dot;

        internal static Texture2D Scanlines => scanlines ??= Make(1, (int)ScanTile,
            (x, y) => new Color32(0, 0, 0, (byte)((y & 3) switch { 0 => 90, 1 => 46, _ => 0 })));

        /// <summary>Clear in the middle, dark towards the corners.</summary>
        internal static Texture2D Vignette => vignette ??= Make(128, 128, (x, y) =>
        {
            float u = (x + 0.5f) / 64f - 1f;
            float v = (y + 0.5f) / 64f - 1f;
            float edge = Math.Clamp((u * u + v * v + u * u * v * v - 0.55f) / 1.6f, 0f, 1f);
            return new Color32(0, 0, 0, (byte)(edge * edge * (3f - 2f * edge) * 125f));
        });

        internal static Texture2D Noise => noise ??= Make(256, 256, (x, y) =>
        {
            uint hash = Hash(x, y, 11);
            byte tone = (byte)(hash >> 8);
            return new Color32(tone, tone, tone, (byte)(hash & 255));
        });

        internal static Texture2D Dot => dot ??= Make(32, 32, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 15.5f;
            return new Color32(255, 255, 255, (byte)(Math.Clamp(15.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f) * 255f));
        });

        /// <summary>The broken grid for a strength: at 1 every cell is black, below that some are missing.</summary>
        internal static Texture2D Grid(float strength)
        {
            int level = Math.Clamp((int)MathF.Ceiling(strength * GridLevels), 1, GridLevels) - 1;
            return grids[level] ??= MakeGrid((level + 1f) / GridLevels);
        }

        private static Texture2D MakeGrid(float coverage)
        {
            const int cell = (int)Cell;
            return Make((int)GridTile, (int)GridTile, (x, y) =>
            {
                uint hash = Hash(x / cell, y / cell, 3);
                if ((hash & 1023) >= coverage * 1024f) return new Color32(0, 0, 0, 0);
                bool line = x % cell == 0 || y % cell == 0;
                int tone = (int)(hash >> 10 & 15);
                // A few cells hold torn rows, as if a line of the picture had frozen there.
                if ((hash >> 14 & 7) == 0 && (Hash(x / cell, y / 3, 5) & 3) == 0) tone += 26;
                if (line) tone = 44;
                return new Color32((byte)tone, (byte)(tone + 1), (byte)(tone + 2), 255);
            });
        }

        private static Texture2D Make(int width, int height, Func<int, int, Color32> pixel)
        {
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = pixel(x, y);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.CoreTexture.SetPixels32(pixels);
            texture.CoreTexture.Apply(false, true);
            return texture;
        }

        internal static uint Hash(int x, int y, int seed)
        {
            uint hash = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
            hash = (hash ^ hash >> 13) * 1274126177u;
            hash = (hash ^ hash >> 16) * 2654435761u;
            return hash ^ hash >> 15;
        }

        internal static void Fill(Rect rect, Color color) => Draw(rect, Verse.BaseContent.WhiteTex, color);

        internal static void Draw(Rect rect, Texture2D texture, Color color)
        {
            GUI.color = color.ToGame();
            GUI.DrawTexture(rect.ToGame(), texture);
        }

        /// <summary>Covers the area with square tiles; the offset, from 0 up to one tile, moves the pattern left and up.</summary>
        internal static void Tile(Rect area, Texture2D texture, float tile, float offsetX, float offsetY, Color color)
        {
            GUI.color = color.ToGame();
            for (float top = area.y - offsetY; top < area.yMax; top += tile)
            {
                float y0 = MathF.Max(top, area.y), y1 = MathF.Min(top + tile, area.yMax);
                if (y1 <= y0) continue;
                for (float left = area.x - offsetX; left < area.xMax; left += tile)
                {
                    float x0 = MathF.Max(left, area.x), x1 = MathF.Min(left + tile, area.xMax);
                    if (x1 <= x0) continue;
                    // GUI texture coordinates start at the bottom.
                    var uv = new Rect((x0 - left) / tile, 1f - (y1 - top) / tile, (x1 - x0) / tile, (y1 - y0) / tile);
                    GUI.DrawTextureWithTexCoords(new Rect(x0, y0, x1 - x0, y1 - y0).ToGame(), texture, uv.ToGame());
                }
            }
        }
    }
}
