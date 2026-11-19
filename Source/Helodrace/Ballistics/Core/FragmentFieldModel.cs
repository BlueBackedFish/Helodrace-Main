using System;
using System.Collections.Generic;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// A burst of many fragments resolved per target instead of per fragment (Docs/Virtual_Fragments.md). Map units:
    /// cells. Every fragment leaves the burst point on a uniform azimuth, an elevation uniform in
    /// [0, <see cref="MaxElevationDegrees"/>] and a reach drawn from a two-band distance distribution; it strikes the
    /// first target whose upright cylinder its ray meets within that reach. The expected number of fragments that
    /// strike a target is the burst count times the share of directions and reaches that meet it, less what nearer
    /// targets shadow. [game]
    /// </summary>
    public sealed class FragmentBurstSpec
    {
        public int Count = 300;
        /// <summary>Reach of the main band, cells (uniform between Radius * MinimumRangeFactor and Radius).</summary>
        public float Radius = 8f;
        public float MinimumRangeFactor = 0.55f;
        /// <summary>Share of fragments in the long band (uniform between LongRangeRadius * LongRangeMinimumFactor and LongRangeRadius).</summary>
        public float LongRangeFraction = 0.15f;
        public float LongRangeRadius = 12f;
        public float LongRangeMinimumFactor = 0.7f;
        /// <summary>Fragments leave below this elevation; a ground burst throws most of its mass low.</summary>
        public float MaxElevationDegrees = 25f;
        /// <summary>
        /// True: a body bursting on the ground throws fragments evenly in all directions; the lower half goes into
        /// the ground and the share leaving below elevation e is sin(e) / 2. MaxElevationDegrees is then unused.
        /// Used with measured fragment counts (hand grenades).
        /// </summary>
        public bool Isotropic;
    }

    /// <summary>A target as the burst sees it: bearing and distance from the burst, and its upright cylinder.</summary>
    public struct FragmentTarget
    {
        public float Distance;
        /// <summary>Bearing from the burst, degrees (0 = north, clockwise).</summary>
        public float Bearing;
        public float HalfWidth;
        public float Height;
    }

    public static class FragmentFieldModel
    {
        private const float DegToRad = MathF.PI / 180f;

        /// <summary>Share of fragments whose reach is at least <paramref name="distance"/>.</summary>
        public static float ReachFraction(FragmentBurstSpec spec, float distance)
        {
            float longShare = Math.Clamp(spec.LongRangeFraction, 0f, 1f);
            float main = BandReach(distance, spec.Radius * Math.Clamp(spec.MinimumRangeFactor, 0f, 1f), spec.Radius);
            float longBand = BandReach(distance, spec.LongRangeRadius * Math.Clamp(spec.LongRangeMinimumFactor, 0f, 1f),
                MathF.Max(spec.Radius, spec.LongRangeRadius));
            return (1f - longShare) * main + longShare * longBand;
        }

        private static float BandReach(float distance, float low, float high)
        {
            if (distance <= low) return 1f;
            if (distance >= high || high <= low) return 0f;
            return (high - distance) / (high - low);
        }

        /// <summary>Half the azimuth span the target covers, degrees.</summary>
        public static float HalfAngleDegrees(in FragmentTarget target) =>
            target.Distance <= target.HalfWidth ? 90f : MathF.Asin(target.HalfWidth / target.Distance) / DegToRad;

        /// <summary>Highest elevation, degrees, at which a fragment still meets the target's top.</summary>
        public static float TopElevationDegrees(in FragmentTarget target) =>
            MathF.Atan2(target.Height, MathF.Max(0.05f, target.Distance - target.HalfWidth)) / DegToRad;

        /// <summary>Probability that one fragment strikes the target, ignoring other targets.</summary>
        public static float HitProbability(FragmentBurstSpec spec, in FragmentTarget target)
        {
            float azimuth = 2f * HalfAngleDegrees(target) / 360f;
            return Math.Clamp(azimuth * ElevationShare(spec, TopElevationDegrees(target)) * ReachFraction(spec, target.Distance), 0f, 1f);
        }

        /// <summary>
        /// Per-fragment strike probability of each target with nearer targets shadowing farther ones: the part of a
        /// target's azimuth span covered by a nearer target's span loses the elevations that nearer target blocks.
        /// </summary>
        public static float[] HitProbabilities(FragmentBurstSpec spec, IReadOnlyList<FragmentTarget> targets)
        {
            int n = targets.Count;
            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, (a, b) => targets[a].Distance.CompareTo(targets[b].Distance));
            float[] result = new float[n];
            for (int k = 0; k < n; k++)
            {
                FragmentTarget target = targets[order[k]];
                float half = HalfAngleDegrees(target);
                float top = TopElevationDegrees(target);
                float blocked = 0f;
                for (int j = 0; j < k; j++)
                {
                    FragmentTarget near = targets[order[j]];
                    float overlap = Overlap(target.Bearing, half, near.Bearing, HalfAngleDegrees(near));
                    if (overlap <= 0f) continue;
                    float elevationShare = Math.Clamp(ElevationShare(spec, TopElevationDegrees(near)) / MathF.Max(1e-6f, ElevationShare(spec, top)), 0f, 1f);
                    blocked += overlap / MathF.Max(1e-4f, 2f * half) * elevationShare;
                }

                result[order[k]] = HitProbability(spec, target) * Math.Clamp(1f - blocked, 0f, 1f);
            }

            return result;
        }

        /// <summary>Share of all fragments that leave between the ground and <paramref name="topDegrees"/>.</summary>
        public static float ElevationShare(FragmentBurstSpec spec, float topDegrees)
        {
            if (spec.Isotropic)
            {
                return 0.5f * MathF.Sin(Math.Clamp(topDegrees, 0f, 90f) * DegToRad);
            }

            return Math.Clamp(topDegrees / MathF.Max(1f, spec.MaxElevationDegrees), 0f, 1f);
        }

        /// <summary>Length of the overlap of two azimuth intervals, degrees.</summary>
        public static float Overlap(float bearingA, float halfA, float bearingB, float halfB)
        {
            float delta = MathF.Abs(DeltaAngle(bearingA, bearingB));
            return Math.Clamp(halfA + halfB - delta, 0f, 2f * MathF.Min(halfA, halfB));
        }

        public static float DeltaAngle(float from, float to)
        {
            float delta = (to - from) % 360f;
            if (delta > 180f) delta -= 360f;
            else if (delta <= -180f) delta += 360f;
            return delta;
        }

        /// <summary>
        /// Draws how many of <paramref name="count"/> fragments strike, each with probability <paramref name="p"/>.
        /// Exact inversion of the binomial CDF (cost about count * p steps); a normal approximation for large means.
        /// </summary>
        public static int SampleHits(int count, float p, Func<float> uniform)
        {
            if (count <= 0 || p <= 0f) return 0;
            if (p >= 1f) return count;
            double mean = count * (double)p;
            if (mean > 30.0)
            {
                double u1 = Math.Max(1e-12, uniform()), u2 = uniform();
                double normal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                return (int)Math.Clamp(Math.Round(mean + normal * Math.Sqrt(mean * (1.0 - p))), 0, count);
            }

            double q = 1.0 - p;
            double probability = Math.Pow(q, count);
            double cumulative = probability;
            double u = uniform();
            int k = 0;
            while (u > cumulative && k < count)
            {
                probability *= (count - k) / (double)(k + 1) * (p / q);
                cumulative += probability;
                k++;
            }

            return k;
        }
    }
}
