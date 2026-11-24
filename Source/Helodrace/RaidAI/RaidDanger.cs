using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    public enum DangerKind { Hit, Down, Death, Trap, FireLine }

    /// <summary>A place where a doctrine raider was hurt, painted into the avoid grid while it lasts.</summary>
    public sealed class DangerMark : IExposable
    {
        public Faction faction;
        public IntVec3 cell;
        public DangerKind kind;
        public int radius, value, tick, victimId = -1;

        public void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref cell, "cell");
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Values.Look(ref radius, "radius");
            Scribe_Values.Look(ref value, "value");
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Values.Look(ref victimId, "victim", -1);
        }
    }

    /// <summary>An entrance where the faction already lost people: nobody else is sent through it.</summary>
    public sealed class FatalFunnel : IExposable
    {
        public Faction faction;
        public List<IntVec3> cells = new List<IntVec3>();
        // Where the fire came from, for the detour check; Invalid when unknown.
        public IntVec3 threatCell = IntVec3.Invalid;
        public int tick;

        public void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Collections.Look(ref cells, "cells", LookMode.Value);
            Scribe_Values.Look(ref threatCell, "threat", IntVec3.Invalid);
            Scribe_Values.Look(ref tick, "tick");
            cells ??= new List<IntVec3>();
        }
    }

    /// <summary>
    /// DangerMemory (design 3.4): per faction on this map, the cells where its doctrine
    /// raiders were hit, downed, killed or caught by traps, plus fatal funnels. Values fade
    /// over <see cref="LifetimeTicks"/> and are saved. They are added to the vanilla avoid
    /// grid whenever vanilla regenerates it. The avoid grid is one per map, so every
    /// hostile faction that uses it sees the sum.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class MapComponent_RaidDanger : MapComponent
    {
        public const int LifetimeTicks = 6000;
        public const int FunnelWindowTicks = 1200;
        public const float FunnelClusterRadius = 4f;
        public const int FunnelValue = 250;
        private const int RepaintIntervalTicks = 600, MinRepaintGapTicks = 30;

        private List<DangerMark> marks = new List<DangerMark>();
        private List<FatalFunnel> funnels = new List<FatalFunnel>();
        // Rebuilt from funnels; read by the cast-position validator.
        private readonly Dictionary<Faction, HashSet<IntVec3>> funnelCells = new Dictionary<Faction, HashSet<IntVec3>>();
        private bool dirty = true;
        private int lastPaintTick = -99999;

        private static readonly Action<AvoidGrid, IntVec3, int> increment =
            AccessTools.MethodDelegate<Action<AvoidGrid, IntVec3, int>>(AccessTools.Method(typeof(AvoidGrid), "IncrementAvoidGrid"));

        public MapComponent_RaidDanger(Map map) : base(map) { }

        public static MapComponent_RaidDanger For(Map map) => map?.GetComponent<MapComponent_RaidDanger>();
        public IReadOnlyList<DangerMark> Marks => marks;
        public IReadOnlyList<FatalFunnel> Funnels => funnels;

        public HashSet<IntVec3> FunnelCells(Faction faction) =>
            faction != null && funnelCells.TryGetValue(faction, out HashSet<IntVec3> cells) ? cells : null;

        public bool InFunnel(Faction faction, IntVec3 cell) => FunnelCells(faction)?.Contains(cell) == true;

        public static int Faded(int value, int age) => age >= LifetimeTicks ? 0 : (int)(value * (1f - age / (float)LifetimeTicks));

        /// <summary>Records a casualty event. Returns a fatal funnel when this event makes one.</summary>
        public FatalFunnel Record(Faction faction, DangerKind kind, IntVec3 cell, int victimId, float damage, IntVec3 shooterCell, int tick)
        {
            if (faction == null || !cell.InBounds(map)) return null;
            int value = kind == DangerKind.Hit ? 16 + (int)Math.Min(24f, damage)
                : kind == DangerKind.Down ? 40 : kind == DangerKind.Death ? 48 : 64;
            marks.Add(new DangerMark { faction = faction, cell = cell, kind = kind, radius = kind == DangerKind.Trap ? 1 : 2,
                value = value, tick = tick, victimId = victimId });
            // A short piece of the incoming fire line, in front of the victim.
            if (shooterCell.IsValid && shooterCell.InBounds(map) && kind != DangerKind.Trap)
                foreach (IntVec3 c in GenSight.PointsOnLineOfSight(shooterCell, cell))
                {
                    float d = c.DistanceTo(cell);
                    if (d > 2f && d <= 8f)
                        marks.Add(new DangerMark { faction = faction, cell = c, kind = DangerKind.FireLine, radius = 0, value = 8, tick = tick });
                }
            dirty = true;
            if (kind == DangerKind.Trap || kind == DangerKind.FireLine) return null;
            return CheckFunnel(faction, kind, cell, shooterCell, tick);
        }

        private FatalFunnel CheckFunnel(Faction faction, DangerKind kind, IntVec3 cell, IntVec3 shooterCell, int tick)
        {
            FatalFunnel existing = funnels.FirstOrDefault(f => f.faction == faction && f.cells.Contains(cell));
            if (existing != null)
            {
                existing.tick = tick;
                if (shooterCell.IsValid) existing.threatCell = shooterCell;
                return null;
            }
            List<DangerMark> near = marks.Where(m => m.faction == faction && m.victimId >= 0 && tick - m.tick <= FunnelWindowTicks
                && (m.kind == DangerKind.Hit || m.kind == DangerKind.Down || m.kind == DangerKind.Death)
                && m.cell.InHorDistOf(cell, FunnelClusterRadius)).ToList();
            bool choke = IsChoke(cell);
            bool fatal = (kind == DangerKind.Down || kind == DangerKind.Death) && choke
                || near.Select(m => m.victimId).Distinct().Count() >= 2;
            if (!fatal) return null;
            var cells = new HashSet<IntVec3>();
            IntVec3 center = near.Count == 0 ? cell : new IntVec3((int)near.Average(m => m.cell.x), 0, (int)near.Average(m => m.cell.z));
            if (!center.InBounds(map)) center = cell;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, 2f, true))
                if (c.InBounds(map) && c.Walkable(map)) cells.Add(c);
            // A door or 1-wide corridor near the casualties makes the whole passage the funnel.
            foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, 2f, true).Concat(near.Select(m => m.cell)).ToList())
                if (c.InBounds(map) && IsChoke(c)) ExpandPassage(c, cells);
            var funnel = new FatalFunnel { faction = faction, threatCell = shooterCell, tick = tick,
                cells = cells.OrderBy(c => c.x).ThenBy(c => c.z).ToList() };
            funnels.Add(funnel);
            RebuildFunnelCells();
            dirty = true;
            return funnel;
        }

        private bool Blocked(IntVec3 c) => !c.InBounds(map) || !c.Walkable(map);

        /// <summary>A door, or a walkable cell walled in on both sides along one axis.</summary>
        public bool IsChoke(IntVec3 c)
        {
            if (!c.InBounds(map) || !c.Walkable(map)) return false;
            if (c.GetDoor(map) != null) return true;
            return Blocked(c + IntVec3.East) && Blocked(c + IntVec3.West) || Blocked(c + IntVec3.North) && Blocked(c + IntVec3.South);
        }

        private void ExpandPassage(IntVec3 start, HashSet<IntVec3> cells)
        {
            cells.Add(start);
            foreach (IntVec3 dir in new[] { IntVec3.North, IntVec3.South, IntVec3.East, IntVec3.West })
            {
                IntVec3 c = start;
                for (int i = 0; i < 20; i++)
                {
                    c += dir;
                    if (!c.InBounds(map) || !c.Walkable(map)) break;
                    cells.Add(c);
                    if (!IsChoke(c)) break; // the open cell at the passage's mouth is included
                }
            }
        }

        private void RebuildFunnelCells()
        {
            funnelCells.Clear();
            foreach (FatalFunnel funnel in funnels)
            {
                if (funnel.faction == null) continue;
                if (!funnelCells.TryGetValue(funnel.faction, out HashSet<IntVec3> set)) funnelCells[funnel.faction] = set = new HashSet<IntVec3>();
                set.UnionWith(funnel.cells);
            }
        }

        public override void MapComponentTick()
        {
            if (marks.Count == 0 && funnels.Count == 0 && !dirty) return;
            int tick = GenTicks.TicksGame;
            bool periodic = (tick + map.uniqueID) % RepaintIntervalTicks == 0;
            if (periodic)
            {
                int before = marks.Count + funnels.Count;
                marks.RemoveAll(m => tick - m.tick >= LifetimeTicks || m.faction == null);
                funnels.RemoveAll(f => tick - f.tick >= LifetimeTicks || f.faction == null);
                if (marks.Count + funnels.Count != before) RebuildFunnelCells();
            }
            // Faded values and new marks reach the grid through a vanilla regeneration.
            if ((dirty || periodic) && tick - lastPaintTick >= MinRepaintGapTicks)
            {
                dirty = false;
                lastPaintTick = tick;
                map.avoidGrid.Regenerate();
            }
        }

        /// <summary>Adds the remembered danger to a freshly regenerated avoid grid.</summary>
        public void Paint(AvoidGrid grid)
        {
            int tick = GenTicks.TicksGame;
            foreach (DangerMark mark in marks)
            {
                int value = Faded(mark.value, tick - mark.tick);
                if (value <= 0) continue;
                if (mark.radius == 0) { if (mark.cell.InBounds(map)) increment(grid, mark.cell, value); continue; }
                foreach (IntVec3 c in GenRadial.RadialCellsAround(mark.cell, mark.radius, true))
                    if (c.InBounds(map)) increment(grid, c, value);
            }
            foreach (FatalFunnel funnel in funnels)
            {
                int value = Math.Max(Faded(FunnelValue, tick - funnel.tick), 0);
                if (value <= 0) continue;
                foreach (IntVec3 c in funnel.cells) increment(grid, c, value);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref marks, "marks", LookMode.Deep);
            Scribe_Collections.Look(ref funnels, "funnels", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                marks ??= new List<DangerMark>();
                funnels ??= new List<FatalFunnel>();
                marks.RemoveAll(m => m == null || m.faction == null);
                funnels.RemoveAll(f => f == null || f.faction == null);
                RebuildFunnelCells();
                dirty = true;
            }
        }
    }

    // Vanilla rebuilds the avoid grid from turrets; remembered danger is added right after.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(AvoidGrid), nameof(AvoidGrid.Regenerate))]
    public static class Patch_RaidAI_AvoidGridRegenerate
    {
        public static void Postfix(AvoidGrid __instance) => MapComponent_RaidDanger.For(__instance.map)?.Paint(__instance);
    }

    // Vanilla shooting-position search must not pick a cell inside a fatal funnel.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(CastPositionFinder), nameof(CastPositionFinder.TryFindCastPosition))]
    public static class Patch_RaidAI_CastPositionFunnel
    {
        public static void Prefix(ref CastPositionRequest newReq)
        {
            Pawn caster = newReq.caster;
            HashSet<IntVec3> cells = MapComponent_RaidDanger.For(caster?.Map)?.FunnelCells(caster.Faction);
            if (cells == null || cells.Count == 0 || GameComponent_RaidForces.Instance?.MemberOf(caster) == null) return;
            Func<IntVec3, bool> inner = newReq.validator;
            newReq.validator = inner == null ? c => !cells.Contains(c) : c => !cells.Contains(c) && inner(c);
        }
    }
}
