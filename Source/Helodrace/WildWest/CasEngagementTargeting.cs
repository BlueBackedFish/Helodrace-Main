using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    // How a CAS pilot picks aim points inside the engagement zone a caller guided
    // the flight onto: the densest cluster of visible enemies that is not danger
    // close to friendly troops, distinct enemies for each guided missile, and
    // enemies inside the gun line for strafing rounds.
    public static class HelodCasEngagementTargeting
    {
        public const float EngagementRadius = 12f;
        public const float DangerCloseMargin = 2f;
        public const float StrafeGuidanceLateral = 3f;
        public const float StrafeGuidanceWindow = 5f;
        public const float StrafeDangerCloseRadius = 2.5f;

        private static readonly List<Pawn> hostiles = new List<Pawn>();
        private static readonly List<Pawn> friendlies = new List<Pawn>();

        public static bool IsEnemy(Pawn pawn, Map map)
        {
            return pawn != null && pawn.Spawned && pawn.Map == map && !pawn.Dead
                && !pawn.Downed && pawn.HostileTo(Faction.OfPlayer)
                && !pawn.Position.Fogged(map);
        }

        public static bool IsFriendly(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned)
            {
                return false;
            }
            if (pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony)
            {
                return true;
            }
            return pawn.Faction != null && pawn.RaceProps.Humanlike
                && !pawn.HostileTo(Faction.OfPlayer);
        }

        public static List<Pawn> EnemiesNear(Map map, IntVec3 center, float radius)
        {
            List<Pawn> result = new List<Pawn>();
            if (map == null || !center.IsValid)
            {
                return result;
            }
            float radiusSquared = radius * radius;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (IsEnemy(pawn, map) && pawn.Position.DistanceToSquared(center) <= radiusSquared)
                {
                    result.Add(pawn);
                }
            }
            return result;
        }

        // The enemy position that puts the most enemies inside effectRadius without
        // a friendly inside effectRadius + DangerCloseMargin. Invalid when there is
        // no such position; dangerClose tells whether friendlies were the reason.
        public static IntVec3 BestAreaAim(Map map, IntVec3 anchor, float zoneRadius,
            float effectRadius, out int enemiesCovered, out bool dangerClose)
        {
            enemiesCovered = 0;
            dangerClose = false;
            Collect(map, anchor, zoneRadius + effectRadius);
            if (hostiles.Count == 0)
            {
                return IntVec3.Invalid;
            }
            float zoneSquared = zoneRadius * zoneRadius;
            float effectSquared = effectRadius * effectRadius;
            float safety = effectRadius + DangerCloseMargin;
            float safetySquared = safety * safety;
            IntVec3 best = IntVec3.Invalid;
            int bestCount = 0;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < hostiles.Count; i++)
            {
                IntVec3 candidate = hostiles[i].Position;
                if (candidate.DistanceToSquared(anchor) > zoneSquared)
                {
                    continue;
                }
                if (AnyFriendlyWithin(candidate, safetySquared))
                {
                    dangerClose = true;
                    continue;
                }
                int count = 0;
                for (int j = 0; j < hostiles.Count; j++)
                {
                    if (hostiles[j].Position.DistanceToSquared(candidate) <= effectSquared)
                    {
                        count++;
                    }
                }
                int distance = candidate.DistanceToSquared(anchor);
                if (count > bestCount || (count == bestCount && distance < bestDistance))
                {
                    best = candidate;
                    bestCount = count;
                    bestDistance = distance;
                }
            }
            enemiesCovered = bestCount;
            if (best.IsValid)
            {
                dangerClose = false;
            }
            return best;
        }

        // The enemy position whose gun line along direction covers the most enemies,
        // with no friendly on the line.
        public static IntVec3 BestStrafeAim(Map map, IntVec3 anchor, float zoneRadius,
            Vector2 direction, out int enemiesCovered, out bool dangerClose)
        {
            enemiesCovered = 0;
            dangerClose = false;
            float halfLength = HelodCasSupportUtility.StrafeLength * 0.5f;
            Collect(map, anchor, zoneRadius + halfLength);
            if (hostiles.Count == 0)
            {
                return IntVec3.Invalid;
            }
            float zoneSquared = zoneRadius * zoneRadius;
            float lateralLimit = HelodCasSupportUtility.StrafeWidth * 0.5f + StrafeGuidanceLateral;
            IntVec3 best = IntVec3.Invalid;
            int bestCount = 0;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < hostiles.Count; i++)
            {
                IntVec3 candidate = hostiles[i].Position;
                if (candidate.DistanceToSquared(anchor) > zoneSquared)
                {
                    continue;
                }
                bool blocked = false;
                for (int j = 0; j < friendlies.Count && !blocked; j++)
                {
                    LineOffset(candidate, direction, friendlies[j].Position,
                        out float along, out float across);
                    blocked = Math.Abs(along) <= halfLength + DangerCloseMargin
                        && Math.Abs(across) <= lateralLimit + DangerCloseMargin;
                }
                if (blocked)
                {
                    dangerClose = true;
                    continue;
                }
                int count = 0;
                for (int j = 0; j < hostiles.Count; j++)
                {
                    LineOffset(candidate, direction, hostiles[j].Position,
                        out float along, out float across);
                    if (Math.Abs(along) <= halfLength && Math.Abs(across) <= lateralLimit)
                    {
                        count++;
                    }
                }
                int distance = candidate.DistanceToSquared(anchor);
                if (count > bestCount || (count == bestCount && distance < bestDistance))
                {
                    best = candidate;
                    bestCount = count;
                    bestDistance = distance;
                }
            }
            enemiesCovered = bestCount;
            if (best.IsValid)
            {
                dangerClose = false;
            }
            return best;
        }

        // Distinct enemies for a salvo of guided missiles: the designated target
        // first while it still fights, then the nearest enemies to the anchor.
        public static Thing GuidedTarget(Map map, IntVec3 anchor, Thing designated,
            int munitionIndex)
        {
            List<Pawn> enemies = EnemiesNear(map, anchor, EngagementRadius);
            enemies.RemoveAll(pawn => AnyFriendlyNear(map, pawn.Position, 3f));
            List<Thing> order = new List<Thing>();
            bool designatedValid = designated != null && designated.Spawned
                && !designated.Destroyed && designated.Map == map
                && !(designated is Pawn designatedPawn && (designatedPawn.Dead || designatedPawn.Downed));
            if (designatedValid)
            {
                order.Add(designated);
            }
            IntVec3 from = designatedValid ? designated.Position : anchor;
            enemies.Sort((a, b) => a.Position.DistanceToSquared(from)
                .CompareTo(b.Position.DistanceToSquared(from)));
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] != designated)
                {
                    order.Add(enemies[i]);
                }
            }
            return order.Count == 0 ? null : order[munitionIndex % order.Count];
        }

        public struct StrafeCandidate
        {
            public Pawn Pawn;
            public float Along;
        }

        // Enemies a strafing pass can walk its rounds onto: inside the widened gun
        // line and not tangled up with friendly troops.
        public static List<StrafeCandidate> StrafeCandidates(Map map, Vector3 lineStart,
            Vector2 direction)
        {
            List<StrafeCandidate> result = new List<StrafeCandidate>();
            if (map == null)
            {
                return result;
            }
            float lateralLimit = HelodCasSupportUtility.StrafeWidth * 0.5f + StrafeGuidanceLateral;
            float length = HelodCasSupportUtility.StrafeLength;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!IsEnemy(pawn, map))
                {
                    continue;
                }
                float dx = pawn.Position.x + 0.5f - lineStart.X;
                float dz = pawn.Position.z + 0.5f - lineStart.Z;
                float along = dx * direction.X + dz * direction.Y;
                float across = -dx * direction.Y + dz * direction.X;
                if (along < -StrafeGuidanceWindow || along > length + StrafeGuidanceWindow
                    || Math.Abs(across) > lateralLimit
                    || AnyFriendlyNear(map, pawn.Position, StrafeDangerCloseRadius))
                {
                    continue;
                }
                result.Add(new StrafeCandidate { Pawn = pawn, Along = along });
            }
            return result;
        }

        // A candidate near the point the rounds are falling at, nearer ones likelier.
        public static Pawn PickStrafeTarget(List<StrafeCandidate> candidates, float aimDistance)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }
            float total = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                float gap = Math.Abs(candidates[i].Along - aimDistance);
                if (gap <= StrafeGuidanceWindow)
                {
                    total += StrafeGuidanceWindow + 1f - gap;
                }
            }
            if (total <= 0f)
            {
                return null;
            }
            float roll = Rand.Value * total;
            for (int i = 0; i < candidates.Count; i++)
            {
                float gap = Math.Abs(candidates[i].Along - aimDistance);
                if (gap > StrafeGuidanceWindow)
                {
                    continue;
                }
                roll -= StrafeGuidanceWindow + 1f - gap;
                if (roll <= 0f)
                {
                    return candidates[i].Pawn;
                }
            }
            return null;
        }

        private static bool AnyFriendlyNear(Map map, IntVec3 cell, float radius)
        {
            float radiusSquared = radius * radius;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (IsFriendly(pawns[i]) && pawns[i].Position.DistanceToSquared(cell) <= radiusSquared)
                {
                    return true;
                }
            }
            return false;
        }

        private static void Collect(Map map, IntVec3 anchor, float radius)
        {
            hostiles.Clear();
            friendlies.Clear();
            if (map == null || !anchor.IsValid)
            {
                return;
            }
            float radiusSquared = (radius + DangerCloseMargin + 8f) * (radius + DangerCloseMargin + 8f);
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (pawn.Position.DistanceToSquared(anchor) > radiusSquared)
                {
                    continue;
                }
                if (IsEnemy(pawn, map))
                {
                    hostiles.Add(pawn);
                }
                else if (IsFriendly(pawn))
                {
                    friendlies.Add(pawn);
                }
            }
        }

        private static bool AnyFriendlyWithin(IntVec3 cell, float radiusSquared)
        {
            for (int i = 0; i < friendlies.Count; i++)
            {
                if (friendlies[i].Position.DistanceToSquared(cell) <= radiusSquared)
                {
                    return true;
                }
            }
            return false;
        }

        private static void LineOffset(IntVec3 center, Vector2 direction, IntVec3 cell,
            out float along, out float across)
        {
            float dx = cell.x - center.x;
            float dz = cell.z - center.z;
            along = dx * direction.X + dz * direction.Y;
            across = -dx * direction.Y + dz * direction.X;
        }
    }
}
