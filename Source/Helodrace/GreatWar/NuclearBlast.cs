using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// W48 blast: the vanilla cells plus everything the shock reaches through
    /// weak structures. A full-fill structure at or below <see cref="WeakStructureHitPoints"/>
    /// lets the blast through (one layer of depth); up to <see cref="MaxPenetratedLayers"/>
    /// layers can be crossed. Stronger structures are hit but stop the blast.
    /// </summary>
    public class DamageWorker_NuclearBlast : DamageWorker_AddInjury
    {
        public const int WeakStructureHitPoints = 600;
        public const int MaxPenetratedLayers = 10;

        public override IEnumerable<IntVec3> ExplosionCellsToHit(
            IntVec3 center,
            Map map,
            float radius,
            IntVec3? needLOSToCell1 = null,
            IntVec3? needLOSToCell2 = null,
            FloatRange? affectedAngle = null)
        {
            List<IntVec3> vanillaCells = base.ExplosionCellsToHit(
                    center, map, radius, needLOSToCell1, needLOSToCell2, affectedAngle)
                .ToList();
            if (map == null || !center.InBounds(map))
                return vanillaCells;

            HashSet<IntVec3> cells = new HashSet<IntVec3>(vanillaCells);
            cells.UnionWith(PenetratingCells(center, map, radius, IsFullBlocker, WeakEnough));
            return cells;
        }

        /// <summary>
        /// 0-1 breadth-first search from the centre: open cells cost nothing, a weak
        /// blocker costs one layer, a strong blocker is reached but not passed.
        /// </summary>
        public static List<IntVec3> PenetratingCells(
            IntVec3 center,
            Map map,
            float radius,
            Func<IntVec3, Map, bool> isBlocker,
            Func<IntVec3, Map, bool> isPassable)
        {
            float radiusSquared = radius * radius;
            Dictionary<IntVec3, int> depth = new Dictionary<IntVec3, int>();
            LinkedList<IntVec3> frontier = new LinkedList<IntVec3>();
            List<IntVec3> result = new List<IntVec3>();

            depth[center] = 0;
            frontier.AddFirst(center);
            while (frontier.Count > 0)
            {
                IntVec3 cell = frontier.First.Value;
                frontier.RemoveFirst();
                int cellDepth = depth[cell];
                result.Add(cell);

                // A blocker that stops the blast is hit but spreads nothing further.
                if (cell != center && isBlocker(cell, map) && !isPassable(cell, map))
                    continue;

                for (int i = 0; i < 8; i++)
                {
                    IntVec3 next = cell + GenAdj.AdjacentCells[i];
                    if (!next.InBounds(map) || next.DistanceToSquared(center) > radiusSquared)
                        continue;

                    bool blocker = isBlocker(next, map);
                    int nextDepth = cellDepth + (blocker ? 1 : 0);
                    if (nextDepth > MaxPenetratedLayers)
                        continue;
                    if (depth.TryGetValue(next, out int known) && known <= nextDepth)
                        continue;

                    depth[next] = nextDepth;
                    if (blocker)
                        frontier.AddLast(next);
                    else
                        frontier.AddFirst(next);
                }
            }

            return result.Distinct().ToList();
        }

        private static bool IsFullBlocker(IntVec3 cell, Map map)
        {
            Building building = cell.GetEdifice(map);
            if (building == null || building.def.Fillage != FillCategory.Full)
                return false;

            return !(building is Building_Door door) || !door.Open;
        }

        private static bool WeakEnough(IntVec3 cell, Map map)
        {
            Building building = cell.GetEdifice(map);
            return building == null
                || !building.def.useHitPoints
                || building.HitPoints <= WeakStructureHitPoints;
        }
    }

    /// <summary>
    /// Heat and EMP that spread from the burst point as a ring instead of landing
    /// on every cell at once. Each tick the ring advances and the newly reached
    /// cells are processed once.
    /// </summary>
    public class NuclearAftermathWave : IExposable
    {
        public IntVec3 center;
        public float maxRadius;
        public float cellsPerTick;
        public int ticksElapsed;
        public int nextOffsetIndex;
        public int empDamage;
        public float fireChanceAtCenter;
        public Thing instigator;

        public void ExposeData()
        {
            Scribe_Values.Look(ref center, "center");
            Scribe_Values.Look(ref maxRadius, "maxRadius");
            Scribe_Values.Look(ref cellsPerTick, "cellsPerTick");
            Scribe_Values.Look(ref ticksElapsed, "ticksElapsed");
            Scribe_Values.Look(ref nextOffsetIndex, "nextOffsetIndex");
            Scribe_Values.Look(ref empDamage, "empDamage");
            Scribe_Values.Look(ref fireChanceAtCenter, "fireChanceAtCenter");
            Scribe_References.Look(ref instigator, "instigator");
        }

        public float CurrentRadius => MathF.Min(maxRadius, ticksElapsed * cellsPerTick);

        public bool Finished => CurrentRadius >= maxRadius
            && (nextOffsetIndex >= NuclearWaveOffsets.Count
                || NuclearWaveOffsets.DistanceSquared(nextOffsetIndex) > maxRadius * maxRadius);
    }

    /// <summary>Cell offsets out to 90+ tiles sorted by distance (GenRadial stops near 80).</summary>
    public static class NuclearWaveOffsets
    {
        public const int MaxRadius = 96;

        private static readonly IntVec3[] Offsets;
        private static readonly int[] SquaredDistances;

        static NuclearWaveOffsets()
        {
            List<IntVec3> offsets = new List<IntVec3>();
            int limit = MaxRadius * MaxRadius;
            for (int x = -MaxRadius; x <= MaxRadius; x++)
            {
                for (int z = -MaxRadius; z <= MaxRadius; z++)
                {
                    if (x * x + z * z <= limit)
                        offsets.Add(new IntVec3(x, 0, z));
                }
            }

            offsets.Sort((a, b) => (a.x * a.x + a.z * a.z).CompareTo(b.x * b.x + b.z * b.z));
            Offsets = offsets.ToArray();
            SquaredDistances = Offsets.Select(o => o.x * o.x + o.z * o.z).ToArray();
        }

        public static int Count => Offsets.Length;

        public static IntVec3 Get(int index) => Offsets[index];

        public static int DistanceSquared(int index) => SquaredDistances[index];
    }

    public class MapComponent_NuclearAftermath : MapComponent
    {
        private const int VisualInterval = 3;

        private List<NuclearAftermathWave> waves = new List<NuclearAftermathWave>();

        public MapComponent_NuclearAftermath(Map map) : base(map)
        {
        }

        public IReadOnlyList<NuclearAftermathWave> Waves => waves;

        public static void Start(Map map, NuclearAftermathWave wave)
        {
            if (map == null || wave == null)
                return;

            wave.maxRadius = MathF.Min(wave.maxRadius, NuclearWaveOffsets.MaxRadius);
            MapComponent_NuclearAftermath component = map.GetComponent<MapComponent_NuclearAftermath>();
            if (component == null)
            {
                component = new MapComponent_NuclearAftermath(map);
                map.components.Add(component);
            }

            component.waves.Add(wave);
        }

        public override void MapComponentTick()
        {
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                NuclearAftermathWave wave = waves[i];
                wave.ticksElapsed++;
                Advance(wave);
                if (wave.Finished)
                    waves.RemoveAt(i);
            }
        }

        private void Advance(NuclearAftermathWave wave)
        {
            float radius = wave.CurrentRadius;
            float radiusSquared = radius * radius;
            while (wave.nextOffsetIndex < NuclearWaveOffsets.Count
                && NuclearWaveOffsets.DistanceSquared(wave.nextOffsetIndex) <= radiusSquared)
            {
                IntVec3 cell = wave.center + NuclearWaveOffsets.Get(wave.nextOffsetIndex);
                wave.nextOffsetIndex++;
                if (cell.InBounds(map))
                    AffectCell(wave, cell);
            }

            if (wave.ticksElapsed % VisualInterval == 0 && radius > 2f)
                ThrowRingVisuals(wave, radius);
        }

        private void AffectCell(NuclearAftermathWave wave, IntVec3 cell)
        {
            float distanceFactor = 1f - MathF.Min(1f, wave.center.DistanceTo(cell) / wave.maxRadius);

            if (wave.empDamage > 0)
            {
                List<Thing> things = cell.GetThingList(map);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    Thing thing = things[i];
                    if (!(thing is Pawn) && !(thing is Building))
                        continue;
                    if (thing.Destroyed)
                        continue;

                    thing.TakeDamage(new DamageInfo(
                        DamageDefOf.EMP,
                        wave.empDamage,
                        0f,
                        -1f,
                        wave.instigator));
                }
            }

            if (cell.Standable(map)
                && Rand.Chance(wave.fireChanceAtCenter * distanceFactor))
            {
                float size = 0.2f + 0.7f * distanceFactor;
                FireUtility.TryStartFireIn(cell, map, size, wave.instigator);
            }
        }

        private void ThrowRingVisuals(NuclearAftermathWave wave, float radius)
        {
            int count = Math.Min(36, Math.Max(8, (int)(radius * 0.4f)));
            float start = Rand.Range(0f, MathF.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = start + i * MathF.PI * 2f / count;
                IntVec3 cell = wave.center + new IntVec3(
                    (int)MathF.Round(MathF.Cos(angle) * radius),
                    0,
                    (int)MathF.Round(MathF.Sin(angle) * radius));
                if (!cell.InBounds(map) || !cell.ShouldSpawnMotesAt(map))
                    continue;

                FleckMaker.ThrowFireGlow(cell.ToVector3Shifted(), map, Rand.Range(1.6f, 2.6f));
                if (Rand.Chance(0.35f))
                    FleckMaker.ThrowMicroSparks(cell.ToVector3Shifted(), map);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref waves, "waves", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && waves == null)
                waves = new List<NuclearAftermathWave>();
        }
    }
}
