using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Foundation.Qrf
{
    /// <summary>Lays out the held position on a generated map and puts the fighting sides on it.</summary>
    public static class QrfBattlefield
    {
        private const int HalfWidth = 7, HalfHeight = 5, EdgeGap = 8;

        // Explicit bounds: in 1.7 CellRect.CenteredOn(center, x, z) takes the full width and height.
        private static CellRect RectAt(IntVec3 c) => new CellRect(c.x - HalfWidth, c.z - HalfHeight, HalfWidth * 2 + 1, HalfHeight * 2 + 1);

        /// <summary>Clears the ground and rings it with sandbags, open at the middle of each side.</summary>
        public static IntVec3 BuildPosition(Map map)
        {
            IntVec3 center = HighContactSiteLayout.FindSpot(map, RectAt, 2);
            CellRect rect = RectAt(center).ClipInsideMap(map);
            HighContactSiteLayout.Clear(map, rect.ExpandedBy(2));
            foreach (IntVec3 cell in rect.EdgeCells)
            {
                if (Math.Abs(cell.x - center.x) > 1 && Math.Abs(cell.z - center.z) > 1)
                {
                    HighContactSiteLayout.Spawn(map, ThingDefOf.Sandbags, cell, Rot4.North, null, ThingDefOf.Cloth);
                }
            }

            return center;
        }

        /// <summary>Open ground at a distance from the position, near a direction, from which the position can be reached.</summary>
        public static IntVec3 Approach(Map map, IntVec3 center, float angle, int min, int max)
        {
            for (int i = 0; i < 600; i++)
            {
                // The arc widens until it is a full circle, the distance shrinks on small or blocked maps.
                float spread = 0.35f + i / 600f * MathF.PI;
                float a = angle + Rand.Range(-spread, spread);
                float distance = Rand.Range(min, max) * (i < 300 ? 1f : 0.7f);
                IntVec3 cell = new IntVec3(center.x + (int)(MathF.Cos(a) * distance), 0, center.z + (int)(MathF.Sin(a) * distance));
                if (cell.InBounds(map) && cell.DistanceToEdge(map) >= EdgeGap && Open(cell, map, center))
                {
                    return cell;
                }
            }

            return CellFinder.RandomClosewalkCellNear(center, map, min);
        }

        /// <summary>A cell on the map edge from which the position can be reached, on the side of <paramref name="from"/> if possible.</summary>
        public static IntVec3 Edge(Map map, IntVec3 center, IntVec3 from)
        {
            bool SameSide(IntVec3 c) => (long)(c.x - center.x) * (from.x - center.x) + (long)(c.z - center.z) * (from.z - center.z) > 0;
            return CellFinder.TryFindRandomEdgeCellWith(c => SameSide(c) && Open(c, map, center), map, 0f, out IntVec3 cell)
                || CellFinder.TryFindRandomEdgeCellWith(c => Open(c, map, center), map, 0f, out cell) ? cell : from;
        }

        private static bool Open(IntVec3 cell, Map map, IntVec3 center) => cell.Standable(map) && !cell.Roofed(map)
            && map.reachability.CanReach(cell, center, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors));

        public static List<Pawn> SpawnDefenders(Map map, Faction faction, IntVec3 center, int count)
        {
            PawnGenOption option = faction.def.pawnGroupMakers.Where(m => m.kindDef == PawnGroupKindDefOf.Combat).SelectMany(m => m.options)
                .OrderBy(o => o.Cost).FirstOrDefault();
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(option?.kind ?? faction.RandomPawnKind(), faction,
                    PawnGenerationContext.NonPlayer, map.Tile, mustBeCapableOfViolence: true));
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(center, map, HalfHeight - 1), map);
                pawns.Add(pawn);
            }

            LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(center, 4f, 24f), map, pawns);
            return pawns;
        }

        /// <summary>Attackers fight to the end of their nerve: no kidnapping, no theft and no going home on a timer.</summary>
        public static List<Pawn> SpawnAttackers(Map map, Faction faction, IntVec3 from, float points)
        {
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat, faction = faction, tile = map.Tile, generateFightersOnly = true,
                points = Math.Max(points, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) * 1.05f)
            }).ToList();
            foreach (Pawn pawn in pawns)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(from, map, 8), map);
            }

            if (pawns.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction, canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, pawns);
            }

            return pawns;
        }

        public static int Fighting(Map map, Faction faction)
        {
            int count = 0;
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(faction))
            {
                if (!pawn.Downed && GenHostility.IsActiveThreatToPlayer(pawn, canBeFogged: true))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Marks the landing zone while an operation runs on the map.</summary>
    public sealed class MapComponent_QrfLandingZone : MapComponent
    {
        public const float Radius = 11.9f;
        private IntVec3 zone = IntVec3.Invalid;

        public MapComponent_QrfLandingZone(Map map) : base(map) { }

        public void Set(IntVec3 cell) => zone = cell;

        public override void MapComponentUpdate()
        {
            if (zone.IsValid && Find.CurrentMap == map)
            {
                GenDraw.DrawRadiusRing(zone, Radius);
            }
        }

        public override void ExposeData() => Scribe_Values.Look(ref zone, "zone", IntVec3.Invalid);
    }
}
