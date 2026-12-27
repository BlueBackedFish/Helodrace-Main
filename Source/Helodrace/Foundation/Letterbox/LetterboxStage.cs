using System;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>How the art canvas lies on the screen. All results are in interface units, so the interface scale is already in them.</summary>
    internal readonly struct LetterboxStage
    {
        /// <summary>Size of the art canvas.</summary>
        internal const float ArtWidth = 2400f, ArtHeight = 880f;
        /// <summary>The middle of the canvas that every screen shows. The rest is for wide screens and for shaking.</summary>
        internal const float SafeWidth = 1920f, SafeHeight = 800f;
        /// <summary>Sideways room kept for shaking on a screen that shows the whole canvas.</summary>
        private const float SwayMargin = 30f;
        /// <summary>Each bar takes at least this share of the screen height.</summary>
        private const float LeastBar = 0.1f;

        internal readonly float Scale;
        /// <summary>The picture between the bars.</summary>
        internal readonly Rect View;

        internal LetterboxStage(float width, float height)
        {
            Scale = Math.Min(width / SafeWidth, height * (1f - 2f * LeastBar) / SafeHeight);
            float viewWidth = Math.Min(width, (ArtWidth - 2f * SwayMargin) * Scale), viewHeight = SafeHeight * Scale;
            View = new Rect((width - viewWidth) * 0.5f, (height - viewHeight) * 0.5f, viewWidth, viewHeight);
        }

        internal float Bar => View.y;

        /// <summary>A canvas point inside the view.</summary>
        internal Vector2 Point(Vector2 art) => new Vector2(
            View.width * 0.5f + (art.X - ArtWidth * 0.5f) * Scale,
            View.height * 0.5f + (art.Y - ArtHeight * 0.5f) * Scale);

        internal Rect Area(Rect art, Vector2 shift)
        {
            Vector2 corner = Point(new Vector2(art.x, art.y) + shift);
            return new Rect(corner.X, corner.Y, art.width * Scale, art.height * Scale);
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

        /// <summary>Displacement of the cabin in canvas pixels.</summary>
        internal static Vector2 Cabin(LetterboxSceneDef def, float time)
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

        /// <summary>Slow movement of one layer, or a pawn's breathing.</summary>
        internal static Vector2 Drift(Vector2 amount, float period, float time, int seed)
            => amount == Vector2.Zero || period <= 0f ? Vector2.Zero
                : amount * new Vector2(MathF.Sin(MathF.Tau * time / period + seed), MathF.Sin(MathF.Tau * time / period * 0.83f + seed * 1.7f));

        // Two waves whose lengths never line up, so that the tremor does not visibly repeat.
        private static float Tremor(float turns, int seed)
            => 0.62f * MathF.Sin(MathF.Tau * turns + seed * 2.1f) + 0.38f * MathF.Sin(MathF.Tau * turns * 1.618f + seed * 4.3f);

        private static float Scatter(float beat, int seed)
        {
            float value = MathF.Sin(beat * 12.9898f + seed * 78.233f) * 43758.547f;
            return value - MathF.Floor(value);
        }
    }
}
