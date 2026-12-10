using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// TacticalTerrain (design 3.1, N5): the map in 6x6 sectors with walkable, cover,
    /// concealment, roof and door counts and each sector's best covered cell. Built once a
    /// doctrine raid is on the map, at most <see cref="SectorsPerTick"/> sectors per tick;
    /// afterwards only sectors whose cover changed are queued again, and a sector asked for
    /// before its turn is computed on the spot (36 cells). Nothing runs while the queue is
    /// empty. Not saved: rebuilt on demand after a load.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class MapComponent_RaidTerrain : MapComponent
    {
        public const int SectorSize = 6, SectorsPerTick = 24;
        public const float CoverScoreThreshold = 0.4f, ConcealmentFillPercent = 0.2f;
        public const int SupportScanSectors = 4, ManeuverScanSectors = 2, SupportChecks = 6, ManeuverChecks = 4;
        public const float FlankAngleDegrees = 70f, FlankMinRange = 14f, FlankMaxRange = 24f, FlankMinFromSupport = 10f;
        public const float BoundStep = 12f, BoundMinFromThreat = 14f;

        public struct TerrainSector
        {
            public byte walkableCount, coverCount, concealmentCount, roofedCount, doorCount;
            public IntVec3 bestCoverCell;
            public float bestCoverScore;
            public bool computed;
        }

        private readonly int sizeX, sizeZ;
        public readonly int sectorsX, sectorsZ;
        // Allocated when a doctrine raid first needs the terrain; maps without one pay nothing.
        private TerrainSector[] sectors;
        private bool[] dirtyFlags;
        private readonly Queue<int> dirtyQueue = new Queue<int>();
        private bool fullScanQueued;

        // Candidate buffers for the queries; main thread only, never nested.
        private const int MaxCandidates = SupportChecks;
        private static readonly IntVec3[] candidateCells = new IntVec3[MaxCandidates];
        private static readonly float[] candidateScores = new float[MaxCandidates];
        private static int candidateCount, candidateLimit;

        private static Map cachedMap;
        private static MapComponent_RaidTerrain cachedComponent;

        public MapComponent_RaidTerrain(Map map) : base(map)
        {
            sizeX = map.Size.x;
            sizeZ = map.Size.z;
            sectorsX = (sizeX + SectorSize - 1) / SectorSize;
            sectorsZ = (sizeZ + SectorSize - 1) / SectorSize;
        }

        public static MapComponent_RaidTerrain For(Map map)
        {
            if (map == null) return null;
            if (map == cachedMap) return cachedComponent;
            // Cover registers during map generation, possibly before the components exist: only a found one is cached.
            MapComponent_RaidTerrain component = map.GetComponent<MapComponent_RaidTerrain>();
            if (component != null)
            {
                cachedMap = map;
                cachedComponent = component;
            }
            return component;
        }

        /// <summary>Whether the thing changes the sector picture when it appears or goes: cover, not pawns.</summary>
        public static bool GivesCover(Thing t) => t != null && t.def.Fillage != FillCategory.None && !(t is Pawn);

        public bool FullScanQueued => fullScanQueued;
        public int PendingSectors => dirtyQueue.Count;
        public int SectorCount => sectorsX * sectorsZ;

        private void Allocate()
        {
            if (sectors != null) return;
            sectors = new TerrainSector[sectorsX * sectorsZ];
            dirtyFlags = new bool[sectors.Length];
        }

        /// <summary>Queues the time-sliced scan of every sector, once.</summary>
        public void EnsureInitialized()
        {
            if (fullScanQueued) return;
            fullScanQueued = true;
            Allocate();
            for (int i = 0; i < sectors.Length; i++) Enqueue(i);
        }

        private void Enqueue(int idx)
        {
            if (dirtyFlags[idx]) return;
            dirtyFlags[idx] = true;
            dirtyQueue.Enqueue(idx);
        }

        public override void MapComponentTick()
        {
            if (dirtyQueue.Count == 0) return;
            for (int n = 0; n < SectorsPerTick && dirtyQueue.Count > 0; n++)
            {
                int idx = dirtyQueue.Dequeue();
                dirtyFlags[idx] = false;
                if (!sectors[idx].computed) ComputeSector(idx);
            }
        }

        public bool IsComputed(int sx, int sz) =>
            sectors != null && (uint)sx < (uint)sectorsX && (uint)sz < (uint)sectorsZ && sectors[sz * sectorsX + sx].computed;

        /// <summary>The sector, computed now if it has not been yet. Default outside the map.</summary>
        public TerrainSector GetSector(int sx, int sz)
        {
            if ((uint)sx >= (uint)sectorsX || (uint)sz >= (uint)sectorsZ) return default;
            Allocate();
            int idx = sz * sectorsX + sx;
            if (!sectors[idx].computed) ComputeSector(idx);
            return sectors[idx];
        }

        public TerrainSector SectorAt(IntVec3 c) => GetSector(c.x / SectorSize, c.z / SectorSize);

        /// <summary>Cover at the cell changed: its sector is computed again.</summary>
        public void MarkDirty(IntVec3 c) => MarkDirty(c.x, c.z);

        private void MarkDirty(int x, int z)
        {
            if (sectors == null || (uint)x >= (uint)sizeX || (uint)z >= (uint)sizeZ) return;
            int idx = z / SectorSize * sectorsX + x / SectorSize;
            // Never computed: it is computed fresh when first asked for.
            if (!sectors[idx].computed) return;
            sectors[idx].computed = false;
            Enqueue(idx);
        }

        /// <summary>
        /// A thing's cover changed. Cover also scores the neighbouring cells, so the rect
        /// one cell wider is marked (at most four sectors for anything up to 5x5).
        /// </summary>
        public void MarkDirty(CellRect rect)
        {
            if (sectors == null) return;
            int x0 = Math.Max(0, rect.minX - 1), x1 = Math.Min(sizeX - 1, rect.maxX + 1);
            int z0 = Math.Max(0, rect.minZ - 1), z1 = Math.Min(sizeZ - 1, rect.maxZ + 1);
            for (int sz = z0 / SectorSize; sz <= z1 / SectorSize; sz++)
                for (int sx = x0 / SectorSize; sx <= x1 / SectorSize; sx++)
                    MarkDirty(sx * SectorSize, sz * SectorSize);
        }

        private void ComputeSector(int idx)
        {
            int sx = idx % sectorsX, sz = idx / sectorsX;
            int x0 = sx * SectorSize, z0 = sz * SectorSize;
            int x1 = Math.Min(x0 + SectorSize, sizeX), z1 = Math.Min(z0 + SectorSize, sizeZ);
            int cx2 = x0 + x1, cz2 = z0 + z1;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            RoofGrid roofs = map.roofGrid;
            var sector = new TerrainSector { bestCoverCell = IntVec3.Invalid, bestCoverScore = -1f, computed = true };
            bool bestPassage = true;
            int bestCenterDistance = int.MaxValue;
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (roofs.Roofed(c)) sector.roofedCount++;
                    bool door = c.GetDoor(map) != null;
                    if (door) sector.doorCount++;
                    Plant plant = c.GetPlant(map);
                    if (plant != null && plant.def.fillPercent >= ConcealmentFillPercent) sector.concealmentCount++;
                    if (!c.Standable(map)) continue;
                    sector.walkableCount++;
                    float score = CoverUtility.TotalSurroundingCoverScore(c, map);
                    if (score >= CoverScoreThreshold) sector.coverCount++;
                    // Doors and passages are never a position; another cell of the sector is preferred.
                    bool passage = door || danger != null && danger.IsChoke(c);
                    int centerDistance = Math.Abs(2 * x + 1 - cx2) + Math.Abs(2 * z + 1 - cz2);
                    bool better = bestPassage && !passage
                        || passage == bestPassage && (score > sector.bestCoverScore + 0.001f
                            || score > sector.bestCoverScore - 0.001f && centerDistance < bestCenterDistance);
                    if (!better) continue;
                    sector.bestCoverCell = c;
                    sector.bestCoverScore = score;
                    bestPassage = passage;
                    bestCenterDistance = centerDistance;
                }
            sectors[idx] = sector;
        }

        // ---- Tactical queries: bounded sector scans, then at most a few line-of-sight / reach checks ----

        private static void BeginCandidates(int limit)
        {
            candidateCount = 0;
            candidateLimit = Math.Min(limit, MaxCandidates);
        }

        // Keeps the best candidates in descending score order.
        private static void Offer(IntVec3 cell, float score)
        {
            int pos = candidateCount;
            while (pos > 0 && candidateScores[pos - 1] < score) pos--;
            if (pos >= candidateLimit) return;
            int last = Math.Min(candidateCount, candidateLimit - 1);
            for (int i = last; i > pos; i--)
            {
                candidateCells[i] = candidateCells[i - 1];
                candidateScores[i] = candidateScores[i - 1];
            }
            candidateCells[pos] = cell;
            candidateScores[pos] = score;
            if (candidateCount < candidateLimit) candidateCount++;
        }

        private float ThreatAndDanger(MapComponent_RaidSpatialField field, MapComponent_RaidSpatialField.FactionField factionField,
            MapComponent_RaidDanger danger, IntVec3 c, int tick)
        {
            float penalty = field != null && factionField != null ? field.ThreatPenalty(factionField, c, tick) : 0f;
            if (danger != null) penalty += danger.DangerAt(c) * (1f / 255f);
            return penalty;
        }

        // A sector's best cell when it is usable at all: valid, not in a fatal funnel or a passage.
        private bool Usable(TerrainSector sector, MapComponent_RaidDanger danger, Faction faction)
        {
            IntVec3 cell = sector.bestCoverCell;
            if (sector.walkableCount == 0 || !cell.IsValid) return false;
            return danger == null || !danger.InFunnel(faction, cell) && !danger.IsChoke(cell);
        }

        private bool Reachable(IntVec3 from, IntVec3 cell) =>
            map.reachability.CanReach(from, cell, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly);

        /// <summary>
        /// A support-by-fire position: a covered cell in sight of the threat between
        /// <paramref name="minRange"/> and <paramref name="maxRange"/>, within 4 sectors of
        /// <paramref name="from"/>. Line of sight and reach are checked on the best 6 only.
        /// </summary>
        public IntVec3 FindSupportPosition(IntVec3 from, IntVec3 threat, Faction faction, float minRange = 10f, float maxRange = 28f)
        {
            if (!from.InBounds(map) || !threat.InBounds(map)) return IntVec3.Invalid;
            int tick = GenTicks.TicksGame;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
            MapComponent_RaidSpatialField.FactionField factionField = field?.FieldOf(faction);
            float mid = (minRange + maxRange) * 0.5f, span = MathF.Max(1f, maxRange - minRange);
            float minSq = minRange * minRange, maxSq = maxRange * maxRange;
            int fsx = from.x / SectorSize, fsz = from.z / SectorSize;
            BeginCandidates(SupportChecks);
            for (int sz = fsz - SupportScanSectors; sz <= fsz + SupportScanSectors; sz++)
                for (int sx = fsx - SupportScanSectors; sx <= fsx + SupportScanSectors; sx++)
                {
                    if ((uint)sx >= (uint)sectorsX || (uint)sz >= (uint)sectorsZ) continue;
                    TerrainSector sector = GetSector(sx, sz);
                    if (!Usable(sector, danger, faction)) continue;
                    IntVec3 cell = sector.bestCoverCell;
                    float distSq = cell.DistanceToSquared(threat);
                    if (distSq < minSq || distSq > maxSq) continue;
                    float score = sector.coverCount * (1f / 12f) + sector.bestCoverScore
                        - MathF.Abs(MathF.Sqrt(distSq) - mid) / span
                        - 2f * ThreatAndDanger(field, factionField, danger, cell, tick);
                    Offer(cell, score);
                }
            for (int i = 0; i < candidateCount; i++)
            {
                IntVec3 cell = candidateCells[i];
                if (GenSight.LineOfSight(cell, threat, map) && Reachable(from, cell)) return cell;
            }
            return IntVec3.Invalid;
        }

        /// <summary>
        /// A flank position: around the point 70 degrees off the threat-to-<paramref name="from"/>
        /// line on the <paramref name="sideSign"/> side, 14-24 cells from the threat and at least
        /// 10 from the support base, favouring cover and concealment. Step 19: with
        /// <paramref name="maxFromOrigin"/> (and <paramref name="maxFromSupport"/>) above 0, the
        /// position lies within that many cells of <paramref name="from"/> (and of the support base);
        /// the swing around the threat narrows so its anchor stays inside.
        /// </summary>
        public IntVec3 FindFlankPosition(IntVec3 from, IntVec3 threat, IntVec3 supportBase, Faction faction, int sideSign,
            float maxFromOrigin = 0f, float maxFromSupport = 0f)
        {
            if (!from.InBounds(map) || !threat.InBounds(map)) return IntVec3.Invalid;
            float dx = from.x - threat.x, dz = from.z - threat.z;
            float length = MathF.Sqrt(dx * dx + dz * dz);
            if (length < 1f) return IntVec3.Invalid;
            float range = Math.Clamp(length, FlankMinRange, FlankMaxRange);
            float degrees = FlankAngleDegrees;
            if (maxFromOrigin > 0f)
            {
                // The chord from 'from' to the anchor, 2 r sin(a/2), kept a few cells inside the cap.
                float chord = MathF.Max(4f, maxFromOrigin - FlankCapMargin);
                float half = MathF.Asin(MathF.Min(1f, chord / (2f * range)));
                degrees = MathF.Min(degrees, 2f * half * (180f / MathF.PI));
            }
            float angle = (sideSign >= 0 ? 1f : -1f) * degrees * (MathF.PI / 180f);
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            float rx = (dx * cos - dz * sin) / length, rz = (dx * sin + dz * cos) / length;
            var anchor = new IntVec3(Math.Clamp((int)MathF.Round(threat.x + rx * range), 0, sizeX - 1), 0,
                Math.Clamp((int)MathF.Round(threat.z + rz * range), 0, sizeZ - 1));
            float minSq = (FlankMinRange - 2f) * (FlankMinRange - 2f), maxSq = (FlankMaxRange + 4f) * (FlankMaxRange + 4f);
            return FindManeuver(from, anchor, threat, minSq, maxSq, supportBase, IntVec3.Invalid, faction,
                maxFromOrigin > 0f ? maxFromOrigin * maxFromOrigin : float.MaxValue,
                maxFromSupport > 0f && supportBase.IsValid ? maxFromSupport * maxFromSupport : float.MaxValue);
        }

        // Step 19: the capped flank's anchor is kept this far inside the cap so nearby sectors still qualify.
        public const float FlankCapMargin = 4f;

        /// <summary>
        /// The next bound: around the point 12 cells from <paramref name="from"/> toward
        /// <paramref name="goal"/>, never past the goal nor closer than 14 cells to the threat.
        /// </summary>
        public IntVec3 FindBoundPosition(IntVec3 from, IntVec3 goal, IntVec3 threat, Faction faction)
        {
            if (!from.InBounds(map) || !goal.InBounds(map)) return IntVec3.Invalid;
            float dx = goal.x - from.x, dz = goal.z - from.z;
            float length = MathF.Sqrt(dx * dx + dz * dz);
            if (length < 2f) return IntVec3.Invalid;
            float step = MathF.Min(BoundStep, length);
            IntVec3 anchor = IntVec3.Invalid;
            for (; step >= 4f; step -= 2f)
            {
                anchor = new IntVec3((int)MathF.Round(from.x + dx / length * step), 0, (int)MathF.Round(from.z + dz / length * step));
                if (!threat.IsValid || anchor.DistanceToSquared(threat) >= BoundMinFromThreat * BoundMinFromThreat) break;
                anchor = IntVec3.Invalid;
            }
            if (!anchor.IsValid || !anchor.InBounds(map)) return IntVec3.Invalid;
            float minSq = threat.IsValid ? (BoundMinFromThreat - 2f) * (BoundMinFromThreat - 2f) : 0f;
            return FindManeuver(from, anchor, threat, minSq, float.MaxValue, IntVec3.Invalid, goal, faction);
        }

        // Shared by flank and bound: the best 4 usable sectors within 2 of the anchor, then reach.
        private IntVec3 FindManeuver(IntVec3 from, IntVec3 anchor, IntVec3 threat, float minThreatSq, float maxThreatSq,
            IntVec3 supportBase, IntVec3 goal, Faction faction, float maxFromOriginSq = float.MaxValue, float maxFromSupportSq = float.MaxValue)
        {
            int tick = GenTicks.TicksGame;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
            MapComponent_RaidSpatialField.FactionField factionField = field?.FieldOf(faction);
            float supportSq = FlankMinFromSupport * FlankMinFromSupport;
            int fromGoalSq = goal.IsValid ? from.DistanceToSquared(goal) : 0;
            int asx = anchor.x / SectorSize, asz = anchor.z / SectorSize;
            BeginCandidates(ManeuverChecks);
            for (int sz = asz - ManeuverScanSectors; sz <= asz + ManeuverScanSectors; sz++)
                for (int sx = asx - ManeuverScanSectors; sx <= asx + ManeuverScanSectors; sx++)
                {
                    if ((uint)sx >= (uint)sectorsX || (uint)sz >= (uint)sectorsZ) continue;
                    TerrainSector sector = GetSector(sx, sz);
                    if (!Usable(sector, danger, faction)) continue;
                    IntVec3 cell = sector.bestCoverCell;
                    if (threat.IsValid)
                    {
                        float threatSq = cell.DistanceToSquared(threat);
                        if (threatSq < minThreatSq || threatSq > maxThreatSq) continue;
                    }
                    if (supportBase.IsValid && cell.DistanceToSquared(supportBase) < supportSq) continue;
                    // Step 19: a squad's flank stays within reach of where it starts and of its fire base.
                    if (cell.DistanceToSquared(from) > maxFromOriginSq || supportBase.IsValid && cell.DistanceToSquared(supportBase) > maxFromSupportSq) continue;
                    // A bound makes progress toward the goal.
                    if (goal.IsValid && cell.DistanceToSquared(goal) >= fromGoalSq) continue;
                    float score = sector.coverCount + sector.concealmentCount
                        - 12f * ThreatAndDanger(field, factionField, danger, cell, tick)
                        - MathF.Sqrt(cell.DistanceToSquared(anchor)) * (1f / SectorSize);
                    Offer(cell, score);
                }
            for (int i = 0; i < candidateCount; i++)
                if (Reachable(from, candidateCells[i])) return candidateCells[i];
            return IntVec3.Invalid;
        }
    }

    // Cover changes (walls, sandbags, trees, doors built or removed) queue their sectors again. Every
    // spawned thing passes through these calls; only things that give cover (and are not pawns) count.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(CoverGrid), nameof(CoverGrid.Register))]
    public static class Patch_RaidAI_CoverRegister
    {
        public static void Postfix(Map ___map, Thing t)
        {
            if (MapComponent_RaidTerrain.GivesCover(t)) MapComponent_RaidTerrain.For(___map)?.MarkDirty(t.OccupiedRect());
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(CoverGrid), nameof(CoverGrid.DeRegister))]
    public static class Patch_RaidAI_CoverDeRegister
    {
        public static void Postfix(Map ___map, Thing t)
        {
            if (MapComponent_RaidTerrain.GivesCover(t)) MapComponent_RaidTerrain.For(___map)?.MarkDirty(t.OccupiedRect());
        }
    }
}
