using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Helodrace
{
    /// <summary>
    /// Placement shared by the HIGH contact quest sites: site tiles away from mountains, and a spot on the map where a
    /// compound stands on open ground instead of inside rock, water or a cave, reachable from the map edge.
    /// </summary>
    public static class HighContactSiteLayout
    {
        /// <summary>Share of the area that may be rock, water or impassable ground before a spot is refused.</summary>
        public const float MaxBlockedShare = 0.04f;
        private const int SearchStep = 3;

        /// <summary>A new site tile near <paramref name="near"/> that is flat or gently hilly (no mountains).</summary>
        public static bool TryFindOpenSiteTile(PlanetTile near, IntRange distance, out PlanetTile tile) =>
            TileFinder.TryFindNewSiteTile(out tile, near, distance.min, distance.max, validator: OpenTile)
            || TileFinder.TryFindNewSiteTile(out tile, near, distance.min, distance.max,
                validator: t => Find.WorldGrid[t].hilliness != Hilliness.Mountainous && Find.WorldGrid[t].hilliness != Hilliness.Impassable);

        public static bool OpenTile(PlanetTile tile)
        {
            Hilliness hills = Find.WorldGrid[tile].hilliness;
            return hills == Hilliness.Flat || hills == Hilliness.SmallHills;
        }

        private static bool Blocked(IntVec3 cell, Map map)
        {
            TerrainDef terrain = cell.GetTerrain(map);
            return terrain.IsWater || terrain.passability == Traversability.Impassable
                || cell.GetEdifice(map) is { def.building.isNaturalRock: true } || cell.GetRoof(map) is { isThickRoof: true };
        }

        private static int BlockedCount(Map map, CellRect area)
        {
            int blocked = 0;
            foreach (IntVec3 cell in area)
            {
                if (!cell.InBounds(map) || Blocked(cell, map))
                {
                    blocked++;
                }
            }

            return blocked;
        }

        /// <summary>
        /// The center for a compound whose footprint around a center is <paramref name="footprint"/>: the nearest spot to
        /// the map center where the footprint plus <paramref name="margin"/> cells is open ground and the margin ring
        /// reaches the map edge. Failing that, the least blocked spot; <see cref="Clear"/> then digs it out.
        /// </summary>
        public static IntVec3 FindSpot(Map map, Func<IntVec3, CellRect> footprint, int margin, int edgeGap = 4)
        {
            CellRect bounds = new CellRect(0, 0, map.Size.x, map.Size.z).ContractedBy(edgeGap);
            IntVec3 center = map.Center;
            List<IntVec3> candidates = new List<IntVec3>();
            for (int x = bounds.minX; x <= bounds.maxX; x += SearchStep)
            {
                for (int z = bounds.minZ; z <= bounds.maxZ; z += SearchStep)
                {
                    IntVec3 c = new IntVec3(x, 0, z);
                    if (footprint(c).ExpandedBy(margin).FullyContainedWithin(bounds))
                    {
                        candidates.Add(c);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return center;
            }

            IntVec3 best = center;
            int bestBlocked = int.MaxValue;
            foreach (IntVec3 c in candidates.OrderBy(c => c.DistanceToSquared(center) + Rand.Range(0, 200)))
            {
                CellRect area = footprint(c).ExpandedBy(margin);
                int blocked = BlockedCount(map, area);
                if (blocked <= area.Area * MaxBlockedShare && ReachesEdge(map, area))
                {
                    return c;
                }

                if (blocked < bestBlocked)
                {
                    bestBlocked = blocked;
                    best = c;
                }
            }

            return best;
        }

        private static bool ReachesEdge(Map map, CellRect area)
        {
            foreach (IntVec3 cell in area.EdgeCells)
            {
                if (cell.InBounds(map) && cell.Standable(map))
                {
                    return map.reachability.CanReachMapEdge(cell, TraverseParms.For(TraverseMode.PassDoors));
                }
            }

            return false;
        }

        /// <summary>
        /// Clears <paramref name="area"/> for building: things other than pawns go, every roof (rock included) comes
        /// off, and water or impassable ground becomes <paramref name="ground"/> (soil by default).
        /// </summary>
        public static void Clear(Map map, CellRect area, TerrainDef ground = null)
        {
            foreach (IntVec3 cell in area.ClipInsideMap(map))
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                {
                    if (thing is not Pawn && thing.def.destroyable)
                    {
                        thing.Destroy();
                    }
                }

                map.roofGrid.SetRoof(cell, null);
                TerrainDef terrain = cell.GetTerrain(map);
                if (terrain.IsWater || terrain.passability == Traversability.Impassable)
                {
                    map.terrainGrid.SetTerrain(cell, ground ?? TerrainDefOf.Soil);
                }
            }
        }

        public static Thing Spawn(Map map, ThingDef def, IntVec3 cell, Rot4 rot, Faction faction = null, ThingDef stuff = null)
        {
            if (def == null || !cell.InBounds(map))
            {
                return null;
            }

            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
            if (faction != null && def.CanHaveFaction)
            {
                thing.SetFaction(faction);
            }

            return GenSpawn.Spawn(thing, cell, map, rot);
        }

        /// <summary>
        /// Spawns <paramref name="def"/> at or near <paramref name="at"/> (within <paramref name="radius"/>) where its whole
        /// footprint, and its interaction cell, lies inside <paramref name="within"/> on free ground. A bed or table
        /// that would reach into a wall is moved instead of replacing the wall. Returns null when it does not fit.
        /// </summary>
        public static Thing Fit(Map map, ThingDef def, IntVec3 at, Rot4 rot, CellRect within, Faction faction = null, ThingDef stuff = null,
            float radius = 2.9f)
        {
            if (def == null)
            {
                return null;
            }

            foreach (IntVec3 c in GenRadial.RadialCellsAround(at, radius, true))
            {
                CellRect footprint = GenAdj.OccupiedRect(c, rot, def.size);
                if (!footprint.FullyContainedWithin(within) || footprint.Cells.Any(x => !x.Standable(map) || x.GetEdifice(map) != null))
                {
                    continue;
                }

                if (def.hasInteractionCell)
                {
                    IntVec3 interaction = ThingUtility.InteractionCellWhenAt(def, c, rot, map);
                    if (!within.Contains(interaction) || !interaction.Standable(map))
                    {
                        continue;
                    }
                }

                return Spawn(map, def, c, rot, faction, stuff);
            }

            return null;
        }

        /// <summary>Walls round <paramref name="walls"/> with a door at each of <paramref name="doors"/> and a roof over the inside.</summary>
        public static void BuildRoom(Map map, CellRect walls, IEnumerable<IntVec3> doors, ThingDef stuff, Faction faction = null,
            ThingDef doorDef = null, TerrainDef floor = null)
        {
            HashSet<IntVec3> doorCells = new HashSet<IntVec3>(doors);
            foreach (IntVec3 cell in walls.EdgeCells)
            {
                if (doorCells.Contains(cell))
                {
                    Spawn(map, doorDef ?? ThingDefOf.Door, cell, Rot4.North, null, stuff);
                }
                else
                {
                    Spawn(map, ThingDefOf.Wall, cell, Rot4.North, faction, stuff);
                }
            }

            foreach (IntVec3 cell in walls.ContractedBy(1))
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                if (floor != null)
                {
                    map.terrainGrid.SetTerrain(cell, floor);
                }
            }
        }

        /// <summary>The middle cell of the wall of <paramref name="walls"/> on side <paramref name="side"/>.</summary>
        public static IntVec3 WallMiddle(CellRect walls, Rot4 side)
        {
            IntVec3 c = walls.CenterCell;
            if (side == Rot4.North) return new IntVec3(c.x, 0, walls.maxZ);
            if (side == Rot4.South) return new IntVec3(c.x, 0, walls.minZ);
            if (side == Rot4.East) return new IntVec3(walls.maxX, 0, c.z);
            return new IntVec3(walls.minX, 0, c.z);
        }
    }
}
