using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>Where a gun stands while its owner sits, works or sleeps: the butt on the floor, the muzzle against something.</summary>
    public sealed class GraphLeanSpot
    {
        public IntVec3 cell;
        /// <summary>What it leans on: a neighbour of <see cref="cell"/>, or the cell itself for the owner's chair.</summary>
        public IntVec3 against;
        /// <summary>Place of the butt within the cell, from its centre.</summary>
        public Vector2 foot;
        /// <summary>Which way up the muzzle tips on screen, in degrees from upright; positive to the east.</summary>
        public float tilt;
    }

    /// <summary>
    /// Finds places to stand a gun. A pawn keeps its place while it stays where it is, and two pawns never share one.
    /// </summary>
    public static class GraphWeaponLean
    {
        /// <summary>Ticks a pawn works in one place before it puts the gun down.</summary>
        public const int SettleTicks = 45;
        private const int RecheckTicks = 250;
        private const float WorkRadius = 1.5f, SleepRadius = 2.9f;

        private sealed class State
        {
            public Map map;
            public IntVec3 position;
            public int since, checkedAt = -RecheckTicks;
            public bool asleep, sitting;
            public GraphLeanSpot spot;
        }

        private static readonly ConditionalWeakTable<Pawn, State> states = new ConditionalWeakTable<Pawn, State>();
        private static readonly Dictionary<(int map, IntVec3 cell, float x), System.WeakReference<Pawn>> taken = new Dictionary<(int, IntVec3, float), System.WeakReference<Pawn>>();

        /// <summary>The place for this pawn's gun now, or null when it keeps the gun on it or finds nowhere.</summary>
        public static GraphLeanSpot For(Pawn pawn, bool asleep)
        {
            if (!pawn.Spawned) return null;
            State state = states.GetOrCreateValue(pawn);
            int now = Find.TickManager.TicksGame;
            if (state.map != pawn.Map || state.position != pawn.Position || state.asleep != asleep || pawn.pather?.MovingNow == true || state.since > now)
            {
                state.map = pawn.Map;
                state.position = pawn.Position;
                state.asleep = asleep;
                state.since = now;
                state.checkedAt = now - RecheckTicks;
                state.spot = null;
            }
            if (pawn.pather?.MovingNow == true) return null;
            bool sitting = !asleep && Sitting(pawn);
            if (!asleep && !sitting && !Working(pawn)) return state.spot = null;
            if (!asleep && now - state.since < SettleTicks) return null;
            if (state.sitting != sitting || now - state.checkedAt >= RecheckTicks)
            {
                state.checkedAt = now;
                if (state.spot == null || state.sitting != sitting || !Leans(state.spot, pawn.Map)) state.spot = Search(pawn, asleep, sitting);
                state.sitting = sitting;
            }
            return state.spot;
        }

        public static bool Sitting(Pawn pawn) => pawn.Position.GetEdifice(pawn.Map)?.def.building?.isSittable == true;

        /// <summary>Busy at a work job in one place. Hunting and other work done with the gun does not count.</summary>
        private static bool Working(Pawn pawn)
        {
            Job job = pawn.CurJob;
            if (job == null || job.def == JobDefOf.Hunt || job.def.alwaysShowWeapon || pawn.stances?.curStance is Stance_Busy busy && busy.verb != null) return false;
            return job.workGiverDef != null || job.bill != null;
        }

        private static bool Leans(GraphLeanSpot spot, Map map)
            => spot.against == spot.cell ? spot.cell.GetEdifice(map)?.def.building?.isSittable == true : Holds(spot.against, map);

        /// <summary>Something tall enough to lean a gun on.</summary>
        private static bool Holds(IntVec3 cell, Map map)
        {
            if (!cell.InBounds(map)) return false;
            Building building = cell.GetEdifice(map);
            if (building == null || building is Building_Door || building is Building_Bed || building.def.building?.isSittable == true) return false;
            return building.def.passability == Traversability.Impassable || building.def.fillPercent >= 0.4f;
        }

        private static GraphLeanSpot Search(Pawn pawn, bool asleep, bool sitting)
        {
            Map map = pawn.Map;
            Building_Bed bed = asleep ? pawn.CurrentBed() : null;
            GraphLeanSpot best = null;
            float bestScore = float.MaxValue;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, asleep ? SleepRadius : WorkRadius, true))
            {
                bool own = cell == pawn.Position;
                // A sleeper covers its own cell, and its bed the rest.
                if (!cell.InBounds(map) || cell.Fogged(map) || own && asleep) continue;
                if (!own && (!cell.Standable(map) || cell.GetEdifice(map) != null || !GenSight.LineOfSight(pawn.Position, cell, map))) continue;
                if (bed != null && bed.OccupiedRect().Contains(cell)) continue;
                float distance = (cell - pawn.Position).LengthHorizontal;
                // A wall to the north shows its face, one to the side its edge; to the south it would stand in front of the gun.
                if (Holds(cell + IntVec3.North, map))
                    for (int i = 0; i < 3; i++)
                    {
                        // In its own cell the pawn stands in the middle.
                        float x = own ? (i == 0 ? 0.38f : -0.38f) : (i - 1) * 0.3f;
                        if (own && i == 2) break;
                        Consider(cell, IntVec3.North, new Vector2(x, own ? -0.05f : 0.12f), x > 0f ? -7f : 7f, distance + 0.1f * i);
                    }
                if (Holds(cell + IntVec3.East, map)) Consider(cell, IntVec3.East, new Vector2(own ? 0.3f : 0.12f, -0.3f), 17f, distance + 0.4f);
                if (Holds(cell + IntVec3.West, map)) Consider(cell, IntVec3.West, new Vector2(own ? -0.3f : -0.12f, -0.3f), -17f, distance + 0.4f);
            }
            if (best == null && sitting)
            {
                float side = (pawn.thingIDNumber & 1) == 0 ? 1f : -1f;
                best = new GraphLeanSpot { cell = pawn.Position, against = pawn.Position, foot = new Vector2(0.42f * side, -0.35f), tilt = -10f * side };
            }
            if (best != null) taken[(map.uniqueID, best.cell, best.foot.X)] = new System.WeakReference<Pawn>(pawn);
            return best;

            void Consider(IntVec3 cell, IntVec3 toward, Vector2 foot, float tilt, float score)
            {
                if (score >= bestScore || Taken(map, cell, foot.X, pawn)) return;
                bestScore = score;
                best = new GraphLeanSpot { cell = cell, against = cell + toward, foot = foot, tilt = tilt };
            }
        }

        private static bool Taken(Map map, IntVec3 cell, float x, Pawn by)
        {
            var key = (map.uniqueID, cell, x);
            if (!taken.TryGetValue(key, out System.WeakReference<Pawn> reference)) return false;
            if (reference.TryGetTarget(out Pawn owner) && owner != by && owner.Spawned && owner.Map == map && owner.pather?.MovingNow != true
                && states.TryGetValue(owner, out State state) && state.position == owner.Position && state.spot?.cell == cell && state.spot.foot.X == x) return true;
            taken.Remove(key);
            return false;
        }

        /// <summary>Middle of a gun standing at the spot.</summary>
        /// <param name="butt">From the middle of the gun back to its butt, in cells.</param>
        public static Vector3 Centre(GraphLeanSpot spot, float butt, out float angle, out bool flipped)
        {
            // The sights face the way it tips, so the gun rests on its top.
            flipped = spot.tilt > 0f;
            angle = flipped ? 90f + spot.tilt : -90f + spot.tilt;
            float radians = spot.tilt * (MathF.PI / 180f);
            UnityEngine.Vector3 centre = spot.cell.ToVector3Shifted();
            return new Vector3(centre.x + spot.foot.X + MathF.Sin(radians) * butt, AltitudeLayer.Item.AltitudeFor(),
                centre.z + spot.foot.Y + MathF.Cos(radians) * butt);
        }
    }
}
