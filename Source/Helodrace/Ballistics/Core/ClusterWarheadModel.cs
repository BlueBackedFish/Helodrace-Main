using System;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Cluster warhead footprint model (Docs/Cluster_Munitions_and_White_Phosphorus.md). A real warhead scatters
    /// hundreds of bomblets; the game flies and draws a few dozen of them at single-bomblet strength and resolves the
    /// rest as a virtual field: each target in the footprint draws its hits from a Poisson law. Map units: cells.
    /// </summary>
    public static class ClusterWarheadModel
    {
        /// <summary>
        /// Chance that one bomblet, landing uniformly in a footprint disc of radius <paramref name="footprintRadius"/>,
        /// lands within <paramref name="bombletRadius"/> of a point <paramref name="distance"/> from the aim point:
        /// the lens area of the two discs over the footprint area. Inside the footprint this is <c>r_b^2 / F^2</c>;
        /// it falls to zero at <c>F + r_b</c>.
        /// </summary>
        public static float HitProbability(float distance, float footprintRadius, float bombletRadius)
        {
            float big = Math.Max(0.5f, footprintRadius);
            float small = Math.Max(0.05f, bombletRadius);
            float d = Math.Max(0f, distance);
            float footprintArea = MathF.PI * big * big;
            if (d >= big + small) return 0f;
            if (d <= Math.Abs(big - small))
            {
                float inner = Math.Min(big, small);
                return Math.Min(1f, MathF.PI * inner * inner / footprintArea);
            }

            float r2 = small * small, R2 = big * big, d2 = d * d;
            float alpha = MathF.Acos(Math.Clamp((d2 + r2 - R2) / (2f * d * small), -1f, 1f));
            float beta = MathF.Acos(Math.Clamp((d2 + R2 - r2) / (2f * d * big), -1f, 1f));
            float kite = 0.5f * MathF.Sqrt(Math.Max(0f, (-d + small + big) * (d + small - big) * (d - small + big) * (d + small + big)));
            float lens = r2 * alpha + R2 * beta - kite;
            return Math.Clamp(lens / footprintArea, 0f, 1f);
        }

        /// <summary>
        /// Bomblets left for the virtual field: the real warhead minus the bomblets flown and drawn, minus the duds.
        /// </summary>
        public static int VirtualCount(int realCount, int visibleCount, int dudCount) =>
            Math.Max(0, realCount - Math.Max(0, visibleCount) - Math.Max(0, dudCount));

        /// <summary>
        /// Poisson draw with mean <paramref name="lambda"/>: the number of the <c>N</c> virtual bomblets that reach a
        /// target each with chance <c>p</c> (<c>lambda = N p</c>, N large, p small).
        /// </summary>
        public static int SamplePoisson(float lambda, Func<float> uniform01)
        {
            if (lambda <= 0f) return 0;
            if (lambda > 30f)
            {
                // Normal approximation keeps the loop short for very dense patterns.
                float u1 = Math.Max(1e-6f, uniform01()), u2 = uniform01();
                float gauss = MathF.Sqrt(-2f * MathF.Log(u1)) * MathF.Cos(2f * MathF.PI * u2);
                return Math.Max(0, (int)MathF.Round(lambda + MathF.Sqrt(lambda) * gauss));
            }

            float limit = MathF.Exp(-lambda), product = 1f;
            int k = -1;
            do
            {
                k++;
                product *= uniform01();
            } while (product > limit && k < 200);
            return k;
        }

        /// <summary>Spread of the duds around a drawn bomblet: the share of the footprint one drawn bomblet stands for.</summary>
        public static float DudSpread(float footprintRadius, int visibleCount) =>
            Math.Max(1f, Math.Max(0.5f, footprintRadius) / MathF.Sqrt(Math.Max(1, visibleCount)));

        /// <summary>Duds among <paramref name="realCount"/> bomblets, each failing with <paramref name="dudChance"/>.</summary>
        public static int CountDuds(int realCount, float dudChance, Func<float> uniform01)
        {
            if (realCount <= 0 || dudChance <= 0f) return 0;
            if (dudChance >= 1f) return realCount;
            int duds = 0;
            for (int i = 0; i < realCount; i++)
                if (uniform01() < dudChance) duds++;
            return duds;
        }

        /// <summary>Uniform point in a disc of <paramref name="radius"/> from two uniform draws; X/Y are the map X/Z.</summary>
        public static Vector2 ScatterPoint(float radius, float u1, float u2)
        {
            float r = Math.Max(0f, radius) * MathF.Sqrt(Math.Clamp(u1, 0f, 1f));
            float angle = Math.Clamp(u2, 0f, 1f) * MathF.PI * 2f;
            return new Vector2(r * MathF.Cos(angle), r * MathF.Sin(angle));
        }

        /// <summary>
        /// Landing point of a burning fragment thrown by a white-phosphorus burst: the wedges leave in all directions
        /// and most land in the outer part of the burst (a ring, not a filled disc).
        /// </summary>
        public static Vector2 RingPoint(float innerRadius, float outerRadius, float u1, float u2)
        {
            float inner = Math.Max(0f, innerRadius), outer = Math.Max(inner, outerRadius);
            float r = MathF.Sqrt(inner * inner + Math.Clamp(u1, 0f, 1f) * (outer * outer - inner * inner));
            float angle = Math.Clamp(u2, 0f, 1f) * MathF.PI * 2f;
            return new Vector2(r * MathF.Cos(angle), r * MathF.Sin(angle));
        }
    }
}
