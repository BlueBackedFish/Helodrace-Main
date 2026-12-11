using System;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Landing points of cluster bomblets and white-phosphorus wedges (Docs/Cluster_Munitions_and_White_Phosphorus.md).
    /// Map units: cells.
    /// </summary>
    public static class ClusterWarheadModel
    {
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
