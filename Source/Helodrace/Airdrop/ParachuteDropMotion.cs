using System;
using System.Numerics;

namespace Helodrace.Airdrop
{
    // Pure, deterministic parachute descent. Callers save elapsed ticks and the release state and
    // sample this every frame; nothing integrates frame time.
    //
    // Air space used here: X east, Y up (physical height in tiles), Z north. The draw projection
    // shows height as a northward screen shift (ParachuteRig.Project).
    public readonly struct ParachuteMotionSample
    {
        // DriftRemaining: fraction of the release offset still to travel (1 at release, 0 once vertical).
        // DriftDerivative: d(DriftRemaining)/d(progress), negative while drifting.
        public readonly float DriftRemaining, DriftDerivative, Height, Opening, Alpha, Tilt;
        public ParachuteMotionSample(float drift, float derivative, float height, float opening, float alpha, float tilt)
        { DriftRemaining = drift; DriftDerivative = derivative; Height = height; Opening = opening; Alpha = alpha; Tilt = tilt; }
    }

    public static class ParachuteDropMotion
    {
        public const float InitialHeight = 7;
        public const float StraightStart = .55f;
        public const int DescentTicks = 360;
        // Canopies follow the airflow a little late, then swing past vertical and settle.
        public const float RiserLag = .04f;
        private const float SwingStart = .42f, SwingAmplitude = .32f, SwingDecay = 5.5f, SwingFrequency = 26f;

        private static float Clamp(float x) => Math.Max(0, Math.Min(1, x));
        private static float Smooth(float x) { x = Clamp(x); return x * x * (3 - 2 * x); }

        public static ParachuteMotionSample At(float progress)
        {
            float t = Clamp(progress), u = Clamp(t / StraightStart), r = 1 - u;
            float drift = r * r * r, derivative = t < StraightStart ? -3 * r * r / StraightStart : 0;
            float opening = Smooth((t - .035f) / .19f), fade = 1 - Smooth((t - .88f) / .12f);
            return new ParachuteMotionSample(drift, derivative, InitialHeight * (1 - t), opening, opening * fade, 24 * opening * r * r);
        }

        public static float TouchdownYaw(float release, float landing, float progress)
        {
            float delta = (landing - release) % 360; if (delta > 180) delta -= 360; if (delta < -180) delta += 360;
            return release + delta * Smooth((progress - .9f) / .1f);
        }

        // Unit direction from the load to its canopies: opposite the load's motion through the air.
        // releaseOffset is the flat (Y = 0) offset from the landing point to the release point.
        public static Vector3 RiserDirection(Vector3 releaseOffset, float progress)
        {
            float t = Clamp(progress);
            var lagged = At(Math.Max(0, t - RiserLag));
            // Load velocity per unit progress: horizontal toward the landing point, vertical InitialHeight downward.
            Vector3 horizontal = releaseOffset * lagged.DriftDerivative;
            var direction = new Vector3(-horizontal.X, InitialHeight, -horizontal.Z);
            float flat = MathF.Sqrt(releaseOffset.X * releaseOffset.X + releaseOffset.Z * releaseOffset.Z);
            if (t > SwingStart && flat > 1e-4f)
            {
                // Damped pendulum along the flight line: the canopy overshoots ahead of the load once.
                float s = t - SwingStart;
                float swing = SwingAmplitude * InitialHeight * MathF.Exp(-s * SwingDecay) * MathF.Sin(s * SwingFrequency);
                direction -= new Vector3(releaseOffset.X / flat, 0, releaseOffset.Z / flat) * swing;
            }
            return Vector3.Normalize(direction);
        }

        // Ground point of the load (Y = 0) for the given landing ground point and release offset.
        public static Vector3 GroundPosition(Vector3 landing, Vector3 releaseOffset, ParachuteMotionSample sample)
            => landing + releaseOffset * sample.DriftRemaining;
    }
}
