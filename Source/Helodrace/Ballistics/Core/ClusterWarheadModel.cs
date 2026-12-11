using System;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Representative-submunition plan of a cluster warhead (Docs/Cluster_Munitions_and_White_Phosphorus.md). A real
    /// warhead scatters hundreds of bomblets; the game flies a few dozen representatives whose blast radius and damage
    /// stand for the bomblets around them. Map units: cells. Every figure is a game value [game].
    /// </summary>
    public readonly struct ClusterWarheadPlan
    {
        /// <summary>Representatives that are flown and burst.</summary>
        public int Representatives { get; init; }
        /// <summary>Blast radius of one representative, cells.</summary>
        public float RepresentativeRadius { get; init; }
        /// <summary>Blast damage of one representative.</summary>
        public int RepresentativeDamage { get; init; }
        /// <summary>Real bomblets expected to cover one point of the footprint (before the representative cap).</summary>
        public float PointMultiplicity { get; init; }
        /// <summary>Representative overlap actually used: representative blast area over the footprint area.</summary>
        public float RepresentativeOverlap { get; init; }
    }

    public static class ClusterWarheadModel
    {
        /// <summary>
        /// Plans the representatives. A point of the footprint is reached by about <c>N r_b^2 / F^2</c> real bomblets
        /// (uniform pattern). The representatives cover the footprint <paramref name="overlapCap"/> times at most, and
        /// carry the rest of that multiplicity as damage, capped at <paramref name="maxDamageMultiplier"/> bomblets
        /// so that one representative does not delete a target that real fragments would wound.
        /// </summary>
        public static ClusterWarheadPlan Plan(int realCount, int representatives, float footprintRadius,
            float bombletRadius, int bombletDamage, float overlapCap = 1.6f, float maxDamageMultiplier = 3f)
        {
            int count = Math.Clamp(representatives, 1, Math.Max(1, realCount));
            float footprint = Math.Max(0.5f, footprintRadius);
            float bomblet = Math.Max(0.1f, bombletRadius);
            float multiplicity = Math.Max(0, realCount) * bomblet * bomblet / (footprint * footprint);
            float overlap = Math.Clamp(multiplicity, 0.05f, Math.Max(0.05f, overlapCap));
            float radius = Math.Max(bomblet, footprint * MathF.Sqrt(overlap / count));
            float realOverlap = count * radius * radius / (footprint * footprint);
            float multiplier = realOverlap > 0f ? multiplicity / realOverlap : 1f;
            multiplier = Math.Clamp(multiplier, 1f, Math.Max(1f, maxDamageMultiplier));
            return new ClusterWarheadPlan
            {
                Representatives = count,
                RepresentativeRadius = radius,
                RepresentativeDamage = Math.Max(1, (int)MathF.Round(bombletDamage * multiplier)),
                PointMultiplicity = multiplicity,
                RepresentativeOverlap = realOverlap,
            };
        }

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
