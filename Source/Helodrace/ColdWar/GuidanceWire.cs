using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Pair of command wires paid out behind a wire-guided missile. The path lags behind the straight line from
    /// launcher to missile (more near the launcher, where the wire already lies), so a turning missile drags a curve
    /// that can snag on trees and roof supports.
    /// </summary>
    public sealed class GuidanceWire
    {
        private const int PointCount = 19;
        private const float FollowNearLauncher = 0.18f;
        private const float FollowNearMissile = 0.07f;
        private const float CollisionSampleSpacing = 0.35f;

        private readonly float width;
        private readonly float separation;
        private readonly Material material;
        private List<Vector3> path;

        public GuidanceWire(float width, float separation, Material material)
        {
            this.width = width;
            this.separation = separation;
            this.material = material;
        }

        public List<Vector3> Path => path;

        public void ExposeData(string label) => NativeVectorScribe.Look(ref path, label);

        public void Update(Vector3 launcherPoint, Vector3 missilePoint)
        {
            Ensure(launcherPoint, missilePoint);
            path[0] = launcherPoint;
            path[path.Count - 1] = missilePoint;
            for (int i = 1; i < path.Count - 1; i++)
            {
                float t = i / (float)(path.Count - 1);
                Vector3 straight = Vector3.Lerp(launcherPoint, missilePoint, t);
                path[i] = Vector3.Lerp(path[i], straight, FollowNearLauncher + (FollowNearMissile - FollowNearLauncher) * t);
            }
        }

        public void Draw(Vector3 launcherPoint, Vector3 missilePoint, float altitude)
        {
            Ensure(launcherPoint, missilePoint);
            DrawSide(-1f, altitude);
            DrawSide(1f, altitude);
        }

        /// <summary>First tree or roof support lying across either wire, ignoring <paramref name="ignore"/>.</summary>
        public bool Snagged(Map map, Vector3 launcherPoint, Vector3 missilePoint, Func<Thing, bool> ignore, out Thing obstruction)
        {
            obstruction = null;
            Ensure(launcherPoint, missilePoint);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                for (int i = 0; i < path.Count - 1; i++)
                {
                    Vector3 a = Offset(i, side), b = Offset(i + 1, side);
                    int samples = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(a, b) / CollisionSampleSpacing));
                    for (int k = 0; k <= samples; k++)
                    {
                        IntVec3 cell = Vector3.Lerp(a, b, k / (float)samples).ToGame().ToIntVec3();
                        if (!cell.InBounds(map)) continue;
                        foreach (Thing thing in cell.GetThingList(map))
                        {
                            if (ignore(thing)) continue;
                            if (thing.def?.plant?.IsTree == true || thing.def?.holdsRoof == true)
                            {
                                obstruction = thing;
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        private void Ensure(Vector3 launcherPoint, Vector3 missilePoint)
        {
            if (path != null && path.Count == PointCount) return;
            path = new List<Vector3>(PointCount);
            for (int i = 0; i < PointCount; i++) path.Add(Vector3.Lerp(launcherPoint, missilePoint, i / (float)(PointCount - 1)));
        }

        private void DrawSide(float side, float altitude)
        {
            if (path == null || path.Count < 2) return;
            Vector3 previous = Offset(0, side) with { Y = altitude };
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 current = Offset(i, side) with { Y = altitude };
                GenDraw.DrawLineBetween(previous.ToGame(), current.ToGame(), material, width);
                previous = current;
            }
        }

        private Vector3 Offset(int index, float side)
        {
            Vector3 tangent = path[Math.Min(path.Count - 1, index + 1)] - path[Math.Max(0, index - 1)];
            tangent.Y = 0f;
            Vector3 normal = tangent.LengthSquared() > 0.001f ? Vector3.Normalize(new Vector3(-tangent.Z, 0f, tangent.X)) : Vector3.UnitX;
            return path[index] + normal * side * separation;
        }
    }
}
