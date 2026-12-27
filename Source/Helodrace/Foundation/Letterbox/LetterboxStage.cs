using System;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>How the canvas lies on the screen. All results are in interface units, so the interface scale is already in them.</summary>
    internal readonly struct LetterboxStage
    {
        /// <summary>Size of the canvas in pixels.</summary>
        internal const float ArtWidth = 2400f, ArtHeight = 880f;
        /// <summary>The middle of the canvas that every screen shows. The rest is for wide screens and for shaking.</summary>
        internal const float SafeWidth = 1920f, SafeHeight = 800f;
        /// <summary>Sideways room kept for shaking on a screen that shows the whole canvas.</summary>
        private const float SwayMargin = 30f;
        /// <summary>Each bar takes at least this share of the screen height.</summary>
        private const float LeastBar = 0.1f;

        /// <summary>Interface units of one map cell.</summary>
        internal readonly float Cell;
        /// <summary>The picture between the bars.</summary>
        internal readonly Rect View;

        internal LetterboxStage(float width, float height, float cellSize)
        {
            float scale = Math.Min(width / SafeWidth, height * (1f - 2f * LeastBar) / SafeHeight);
            float viewWidth = Math.Min(width, (ArtWidth - 2f * SwayMargin) * scale), viewHeight = SafeHeight * scale;
            Cell = cellSize * scale;
            View = new Rect((width - viewWidth) * 0.5f, (height - viewHeight) * 0.5f, viewWidth, viewHeight);
        }

        internal float Bar => View.y;

        /// <summary>A point in cells from the middle, y to the north, as a place inside the view.</summary>
        internal Vector2 Point(Vector2 cells) => new Vector2(View.width * 0.5f + cells.X * Cell, View.height * 0.5f - cells.Y * Cell);

        /// <summary>The square of the given width around a point.</summary>
        internal Rect Square(Vector2 middle, float cells) => Box(middle, new Vector2(cells, cells));

        internal Rect Box(Vector2 middle, Vector2 cells)
        {
            Vector2 at = Point(middle), size = cells * Cell;
            return new Rect(at.X - size.X * 0.5f, at.Y - size.Y * 0.5f, size.X, size.Y);
        }
    }

    internal static class LetterboxMotion
    {
        internal static float Ease(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Progress of the part of <paramref name="t"/> between two moments, eased.</summary>
        internal static float Between(float t, float from, float to) => Ease((t - from) / (to - from));

        /// <summary>Displacement of what shakes, in cells.</summary>
        internal static Vector2 Shake(LetterboxSceneDef def, float time)
        {
            Vector2 sum = Vector2.Zero;
            for (int i = 0; i < def.shakes.Count; i++)
            {
                LetterboxShake shake = def.shakes[i];
                sum += shake.amplitude.ToNative() * new Vector2(Tremor(time / shake.period, i * 2), Tremor(time / shake.period, i * 2 + 1));
            }
            for (int i = 0; i < def.jolts.Count; i++)
            {
                LetterboxJolt jolt = def.jolts[i];
                float beat = MathF.Floor(time / jolt.interval);
                // The bump falls somewhere in its beat, but always dies away inside it.
                float room = Math.Max(0f, jolt.interval - jolt.seconds);
                float into = (time - beat * jolt.interval - Scatter(beat, i) * room) / jolt.seconds;
                if (into <= 0f || into >= 1f) continue;
                float strength = 0.55f + 0.45f * Scatter(beat, i + 31);
                sum += jolt.amplitude.ToNative() * (strength * MathF.Exp(-3.2f * into) * (1f - into) * MathF.Sin(into * MathF.Tau * 2f));
            }
            return sum;
        }

        // Two waves whose lengths never line up, so that the tremor does not visibly repeat.
        private static float Tremor(float turns, int seed)
            => 0.62f * MathF.Sin(MathF.Tau * turns + seed * 2.1f) + 0.38f * MathF.Sin(MathF.Tau * turns * 1.618f + seed * 4.3f);

        /// <summary>An even spread over 0..1 that is the same every time.</summary>
        internal static float Scatter(float beat, int seed)
        {
            float value = MathF.Sin(beat * 12.9898f + seed * 78.233f) * 43758.547f;
            return value - MathF.Floor(value);
        }
    }
}
