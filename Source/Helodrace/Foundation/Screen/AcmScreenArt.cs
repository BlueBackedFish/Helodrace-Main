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
    /// GUI always clamps textures at their edge, so the scanlines are one tall texture laid tile under tile.
    /// </summary>
    internal static class AcmScreenArt
    {
        internal const float ScanTile = 512f;
        internal const int DigitalSize = 512;
        /// <summary>Height of one line of the digital static, and length of its shortest dash.</summary>
        internal const int Pixel = 4;

        private static Texture2D scanlines;
        private static Texture2D vignette;
        private static Texture2D ring;
        private static Texture2D digital;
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

        /// <summary>The lens ring of the viewfinder: an arc on the left and one on the right, with ticks on the inside.</summary>
        internal static Texture2D Ring => ring ??= Make(1024, 1024, (x, y) =>
        {
            float dx = MathF.Abs(x - 511.5f), dy = y - 511.5f;
            float radius = MathF.Sqrt(dx * dx + dy * dy);
            float angle = MathF.Abs(MathF.Atan2(dy, dx)) * 180f / MathF.PI;
            if (angle > 38.4f || radius > 511f || radius < 470f) return new Color32(255, 255, 255, 0);
            float line = Math.Clamp(2f - MathF.Abs(radius - 507f), 0f, 1f);
            // A tick every 4 degrees, longer every 12.
            float nearest = MathF.Round(angle / 4f) * 4f;
            float length = nearest % 12f == 0f ? 26f : 13f;
            float tick = radius < 507f && radius > 507f - length
                ? Math.Clamp(1.8f - MathF.Abs(angle - nearest) * MathF.PI / 180f * radius, 0f, 1f) : 0f;
            return new Color32(255, 255, 255, (byte)(MathF.Max(line, tick) * 255f));
        });

        internal static Texture2D Dot => dot ??= Make(32, 32, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 15.5f;
            return new Color32(255, 255, 255, (byte)(Math.Clamp(15.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f) * 255f));
        });

        /// <summary>
        /// Digital static: lines of dashes, mostly black, some grey and a few bright. It has no transparent part, so it hides
        /// what is below by itself.
        /// </summary>
        internal static Texture2D Digital => digital ??= MakeDigital();

        private static Texture2D MakeDigital()
        {
            const int side = DigitalSize / Pixel;
            var tones = new byte[side * side];
            for (int row = 0; row < side; row++)
            {
                // Some lines are nearly quiet and others full of dashes, which reads as interference.
                uint busy = Hash(row, 0, 53) % 100;
                for (int column = 0; column < side;)
                {
                    uint hash = Hash(column, row, 59);
                    int length = 1 + (int)(hash >> 8 & 7) * (busy < 25 ? 1 : 2);
                    uint roll = hash % 100;
                    byte tone = roll >= (busy < 25 ? 60u : 16u) ? (byte)(hash >> 16 & 7)
                        : roll % 8 == 0 ? (byte)(105 + (hash >> 16 & 63)) : (byte)(22 + (hash >> 16 & 31));
                    for (int end = Math.Min(side, column + length); column < end; column++) tones[row * side + column] = tone;
                }
            }
            return Make(DigitalSize, DigitalSize, (x, y) =>
            {
                byte tone = tones[y / Pixel * side + x / Pixel];
                return new Color32(tone, tone, tone, 255);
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

        /// <summary>Draws a part of a texture, given in fractions of it.</summary>
        internal static void Draw(Rect rect, Texture2D texture, Rect part, Color color)
        {
            GUI.color = color.ToGame();
            GUI.DrawTextureWithTexCoords(rect.ToGame(), texture, part.ToGame());
        }
    }
}
