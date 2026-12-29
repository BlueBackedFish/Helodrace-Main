using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Unity.Collections;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Questlines
{
    /// <summary>What counts as dangerous to people who come to the settlement for a quest.</summary>
    internal static class QuestVisitorSafety
    {
        private const float SeenRadius = 24f;
        private const float NearRadius = 10f;
        internal const float MaxTurretRadius = 45f;

        /// <summary>
        /// Enemies on the move somewhere on the map. Those that keep to a place, such as a mechanoid cluster, a hive or a
        /// sleeping group, do not count, since the way in leads around them.
        /// </summary>
        internal static bool ThreatOn(Map map) => new[] { Faction.OfPlayer, GameComponent_HighContact.LowFaction }.Any(faction => faction != null
            && map.attackTargetsCache.TargetsHostileToFaction(faction).Any(t => t.Thing is Pawn pawn && !KeepsToPlace(pawn) && GenHostility.IsActiveThreatTo(t, faction)));

        private static bool KeepsToPlace(Pawn pawn) => pawn.GetLord()?.CurLordToil is LordToil_DefendPoint or LordToil_DefendBase or LordToil_HiveRelated or LordToil_Sleep;

        /// <summary>Whether something hostile has come close enough to run from, or holds the pawn under a turret.</summary>
        internal static bool Threatened(Pawn pawn) => pawn.Map.attackTargetsCache.TargetsHostileToFaction(pawn.Faction)
            .Any(t => GenHostility.IsActiveThreatTo(t, pawn.Faction) && Reaches(t.Thing, pawn));

        private static bool Reaches(Thing threat, Pawn pawn)
        {
            float distance = threat.Position.DistanceTo(pawn.Position);
            return threat is Pawn && distance <= NearRadius
                || distance <= (threat is Building_Turret turret ? TurretRadius(turret) : SeenRadius)
                    && GenSight.LineOfSight(threat.Position, pawn.Position, pawn.Map, skipFirstCell: true);
        }

        internal static float TurretRadius(Building_Turret turret) => turret.AttackVerb is { verbProps: { } verb } && !turret.def.building.IsMortar
            ? Math.Min(verb.range, MaxTurretRadius) : 0f;
    }

    public sealed class Trigger_VisitorThreatened : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal) => signal.type == TriggerSignalType.Tick
            && Find.TickManager.TicksGame % 30 == 0 && lord.ownedPawns.Any(p => p.Spawned && QuestVisitorSafety.Threatened(p));
    }

    /// <summary>
    /// Extra path cost around everything hostile to the visitors, asleep or not. The path finder takes it as a native array,
    /// which is why this type holds one.
    /// </summary>
    public sealed class QuestVisitorDanger : PathRequest.IPathGridCustomizer, IDisposable
    {
        private const ushort Cost = 2000;
        private const float PawnRadius = 28f;
        private const int RefreshTicks = 600;
        private readonly Map map;
        private NativeArray<ushort> grid;
        private int refreshed = -1;

        public QuestVisitorDanger(Map map) => this.map = map;

        public bool At(IntVec3 cell) => grid.IsCreated && cell.InBounds(map) && grid[map.cellIndices.CellToIndex(cell)] > 0;

        public NativeArray<ushort> GetOffsetGrid()
        {
            Refresh();
            return grid;
        }

        public void Refresh(bool force = false)
        {
            int now = Find.TickManager.TicksGame;
            if (!force && refreshed >= 0 && now < refreshed + RefreshTicks)
            {
                return;
            }

            refreshed = now;
            ushort[] costs = new ushort[map.cellIndices.NumGridCells];
            Faction faction = GameComponent_HighContact.LowFaction;
            List<(IntVec3 cell, float radius)> painted = new List<(IntVec3, float)>();
            foreach (IAttackTarget target in faction == null ? Enumerable.Empty<IAttackTarget>() : map.attackTargetsCache.TargetsHostileToFaction(faction))
            {
                Thing thing = target.Thing;
                if (!thing.Spawned || thing is Pawn { Downed: true })
                {
                    continue;
                }

                float radius = thing is Building_Turret turret ? QuestVisitorSafety.TurretRadius(turret) + 4f : PawnRadius;
                // Clusters stand close together; one circle covers those next to each other.
                if (painted.Any(p => p.radius >= radius && p.cell.InHorDistOf(thing.Position, 3f)))
                {
                    continue;
                }

                painted.Add((thing.Position, radius));
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(thing.Position, radius, useCenter: true))
                {
                    if (cell.InBounds(map) && costs[map.cellIndices.CellToIndex(cell)] == 0
                        && GenSight.LineOfSight(thing.Position, cell, map, skipFirstCell: true))
                    {
                        costs[map.cellIndices.CellToIndex(cell)] = Cost;
                    }
                }
            }

            if (!grid.IsCreated)
            {
                grid = new NativeArray<ushort>(costs.Length, Allocator.Persistent);
            }

            grid.CopyFrom(costs);
        }

        public void Dispose()
        {
            if (grid.IsCreated)
            {
                grid.Dispose();
            }
        }
    }

    /// <summary>Holds goods that could not be delivered because of a threat, and sends them once it has passed.</summary>
    public sealed class MapComponent_QuestVisitors : MapComponent, IThingHolder, IDisposable
    {
        private const int CheckTicks = 250;
        private const int RetryTicks = GenDate.TicksPerHour * 3;
        private ThingOwner<Thing> waiting;
        private int retryTick;

        public MapComponent_QuestVisitors(Map map) : base(map)
        {
            waiting = new ThingOwner<Thing>(this);
            Danger = new QuestVisitorDanger(map);
        }

        public QuestVisitorDanger Danger { get; }

        public IThingHolder ParentHolder => map;

        public ThingOwner GetDirectlyHeldThings() => waiting;

        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, waiting);

        public void Hold(List<Thing> things)
        {
            foreach (Thing thing in things)
            {
                waiting.TryAddOrTransfer(thing, canMergeWithExistingStacks: false);
            }

            retryTick = Find.TickManager.TicksGame + RetryTicks;
        }

        public override void MapComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (!waiting.Any || now % CheckTicks != 0 || now < retryTick || QuestVisitorSafety.ThreatOn(map))
            {
                return;
            }

            List<Thing> things = waiting.ToList();
            waiting.Clear();
            QuestCourier.Send(map, things);
        }

        public void Dispose() => Danger.Dispose();

        public override void ExposeData()
        {
            Scribe_Deep.Look(ref waiting, "waiting", this);
            Scribe_Values.Look(ref retryTick, "retryTick");
            waiting ??= new ThingOwner<Thing>(this);
        }
    }

    [HarmonyPatch(typeof(PathFinder), nameof(PathFinder.CreateRequest), typeof(IntVec3), typeof(LocalTargetInfo), typeof(IntVec3?), typeof(Pawn),
        typeof(PathFinderCostTuning?), typeof(PathEndMode), typeof(PathRequest.IPathGridCustomizer))]
    internal static class Patch_QuestVisitorPath
    {
        private static void Postfix(Pawn pawn, PathRequest __result)
        {
            if (__result.customizer == null && pawn?.lord?.LordJob is LordJob_QuestVisitor)
            {
                __result.customizer = pawn.Map.GetComponent<MapComponent_QuestVisitors>().Danger;
            }
        }
    }
}
