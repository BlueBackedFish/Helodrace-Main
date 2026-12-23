using System;
using System.Linq;
using Helodrace;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.ConditionCapture;

/// <summary>The work set: a Helod does the real job on a real target, next to an idle one.</summary>
public sealed partial class Recorder
{
    // Made on first use: the order of static fields across two files is not defined.
    private static Scene[] works;
    private static Scene[] Works => works ??= new[]
    {
        Work("Rig", "HD_Work_HeavyRepair"),
        Work("Repair", "HD_Work_HeavyRepair"),
        Work("Refuel", "HD_Work_Refuel"),
        Work("Sledgehammer", "HD_Work_Sledgehammer"),
        Work("PowerCutter", "HD_Work_PowerCutter"),
        Work("Disarm", "HD_Work_Explosives"),
        Work("SledgehammerIll", "HD_Work_Sledgehammer"),
        Work("GunCrew", "HD_Work_GunCrew"),
        Work("CrewAssembly", "HD_Work_CrewAssembly"),
        Work("FineAssembly", "HD_Work_FineAssembly"),
        Work("Watching", "HD_Work_Watching"),
    };

    private static Scene Work(string name, string expected) => new Scene(name, "", 0f, false, expected, Carry: Carry.Working);

    private const int WorkerIndex = 1;
    private Thing workTarget;
    private Apparel hammer;
    private float lastHitPoints, turnAtHit;
    private int hits, workTicks, jobStarts;

    private Pawn Worker => pawns[WorkerIndex];
    private IntVec3 WorkCell => cells[2];

    private void StageWork()
    {
        Pawn pawn = Worker;
        pawn.jobs.StopAll();
        if (workTarget?.Destroyed == false) workTarget.Destroy();
        workTarget = null;
        foreach (Thing thing in map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item && t.Position.InHorDistOf(WorkCell, 9f)).ToList())
            thing.Destroy();
        pawn.equipment.DestroyAllEquipment();
        if (hammer != null) { pawn.apparel.Remove(hammer); hammer = null; }
        for (int i = 0; i < pawns.Count; i++)
        {
            pawns[i].Position = i == 0 ? WorkCell + new IntVec3(-2, 0, 0) : i == WorkerIndex ? WorkCell : WorkCell + new IntVec3(i, 0, 8);
            pawns[i].Notify_Teleported();
        }
        hits = workTicks = jobStarts = 0;
        turnAtHit = float.MaxValue;
        Find.CameraDriver.SetRootPosAndSize(WorkCell.ToVector3Shifted() + new Vector3(0.6f, 0f, 0.2f), 11f);
    }

    private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

    private Building Place(ThingDef def, IntVec3 cell, Rot4 rot, Faction owner, ThingDef stuff = null)
    {
        Thing thing = ThingMaker.MakeThing(def, stuff);
        if (owner != null) thing.SetFactionDirect(owner);
        return (Building)(workTarget = GenSpawn.Spawn(thing, cell, map, rot));
    }

    private void WorkOn()
    {
        Pawn pawn = Worker;
        if (pawn.CurJobDef != null && HelodWorkJob(pawn.CurJobDef)) return;
        IntVec3 beside = WorkCell + IntVec3.East;
        bool missing = workTarget == null || workTarget.Destroyed;
        Job job;
        switch (Scenes[scene].Name)
        {
            case "Rig":
                if (missing)
                {
                    ThingDef rig = Def("HD_RotaryDrill");
                    IntVec3 offset = ThingUtility.InteractionCellWhenAt(rig, WorkCell, Rot4.East, map) - WorkCell;
                    Place(rig, WorkCell - offset, Rot4.East, Faction.OfPlayer).GetComp<CompRefuelable>().Refuel(40f);
                    workTarget.TryGetComp<CompOilFieldDevelopment>().needsMaintenance = true;
                }
                job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_DevelopOilField"), workTarget);
                break;
            case "Repair":
                if (missing) Place(Def("WoodFiredGenerator"), beside, Rot4.North, Faction.OfPlayer).HitPoints = 40;
                job = JobMaker.MakeJob(JobDefOf.Repair, workTarget);
                break;
            case "Refuel":
                if (missing) Place(Def("WoodFiredGenerator"), beside, Rot4.North, Faction.OfPlayer);
                workTarget.TryGetComp<CompRefuelable>().ConsumeFuel(1000f);
                Thing wood = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                wood.stackCount = 40;
                GenPlace.TryPlaceThing(wood, WorkCell, map, ThingPlaceMode.Direct, out wood);
                job = JobMaker.MakeJob(JobDefOf.Refuel, workTarget, wood);
                job.count = 40;
                break;
            case "Sledgehammer":
            case "SledgehammerIll":
                if (missing) Place(ThingDefOf.Wall, beside, Rot4.North, null, ThingDefOf.Steel).HitPoints = 299;
                if (hammer == null) pawn.apparel.Wear(hammer = (Apparel)ThingMaker.MakeThing(Def("HD_Apparel_GW_Sledgehammer")), false);
                job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_SledgehammerBreach"), workTarget, WorkCell, hammer);
                break;
            case "PowerCutter":
                if (missing) Place(ThingDefOf.Wall, beside, Rot4.North, null, ThingDefOf.Steel);
                if (pawn.equipment.Primary == null) pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("HD_PowerCutter")));
                job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_PowerCutterBreach"), workTarget, WorkCell);
                break;
            case "GunCrew":
                if (missing)
                {
                    ThingDef gun = Def("HD_Building_M1917HMG");
                    IntVec3 offset = ThingUtility.InteractionCellWhenAt(gun, WorkCell, Rot4.East, map) - WorkCell;
                    Place(gun, WorkCell - offset, Rot4.East, Faction.OfPlayer);
                }
                job = JobMaker.MakeJob(JobDefOf.ManTurret, workTarget);
                break;
            case "CrewAssembly":
                if (missing) Place(Def("HD_Building_M1_81mmMortar"), beside, Rot4.North, Faction.OfPlayer);
                job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_DisassembleM1Mortar"), workTarget);
                break;
            case "FineAssembly":
                if (missing) workTarget = GenSpawn.Spawn(ThingMaker.MakeThing(Def("HD_ResearchDoc_Mechanical")), beside, map);
                job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_StudyResearchDocument"), workTarget);
                job.count = 1;
                break;
            case "Watching":
                // Every watching job needs a linked device, so a plain wait stands in for the driver here.
                if (missing) Place(ThingDefOf.Wall, beside + new IntVec3(3, 0, 0), Rot4.North, null, ThingDefOf.Steel);
                JobDef watch = DefDatabase<JobDef>.GetNamed("HD_LaserDesignate");
                watch.driverClass = typeof(JobDriver_Wait);
                job = JobMaker.MakeJob(watch, workTarget);
                break;
            default:
                if (missing)
                    Place(DefDatabase<ThingDef>.AllDefs.First(d => typeof(Building_UnexplodedOrdnance).IsAssignableFrom(d.thingClass)), beside, Rot4.North, null);
                UnexplodedOrdnanceUtility.SetDesignation(workTarget, UnexplodedOrdnanceDefOf.HD_DisposeUXO, true);
                job = JobMaker.MakeJob(UnexplodedOrdnanceDefOf.HD_DisposeUXO_Job, workTarget);
                break;
        }
        lastHitPoints = workTarget.HitPoints;
        jobStarts++;
        pawn.jobs.StartJob(job, JobCondition.InterruptForced);
    }

    private static bool HelodWorkJob(JobDef job)
        => DefDatabase<HelodWorkMotionDef>.AllDefsListForReading.Any(w => w.jobs.Contains(job));

    /// <summary>Counts the ticks the work shows, and reads the body on the very tick the wall takes damage.</summary>
    private void MeasureWork(int elapsed)
    {
        if (Scenes[scene].Name == "Watching") Worker.Rotation = Rot4.East;
        if (Scenes[scene].Name == "GunCrew" && workTarget is Building_TurretGun gun) MeasureShots(gun);
        if (elapsed >= SettleTicks && HelodWorkMotions.For(Worker)?.defName == Scenes[scene].Expected) workTicks++;
        if (workTarget == null || workTarget.Destroyed) return;
        if (workTarget.HitPoints < lastHitPoints)
        {
            hits++;
            Matrix4x4 drawn = ((PawnDrawParms)DrawParms.Invoke(Worker.Drawer.renderer,
                new object[] { Worker.DrawPos, 0f, Worker.Rotation, RotDrawMode.Fresh, PawnRenderFlags.Clothes })).matrix;
            turnAtHit = Math.Min(turnAtHit, (float)(Math.Atan2(drawn.m02, drawn.m22) * 180 / Math.PI));
        }
        lastHitPoints = workTarget.HitPoints;
        if (Scenes[scene].Name != "Rig") return;

        // The last ticks of the scene: cancelling must leave the rig waiting, finishing must not.
        int left = SettleTicks + SceneTicks - elapsed;
        var comp = workTarget.TryGetComp<CompOilFieldDevelopment>();
        if (left == 30)
        {
            Verdict(Worker.jobs.curDriver.ticksLeftThisToil > 60 && comp.needsMaintenance, "rig waits while it is serviced");
            Worker.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Verdict(comp.needsMaintenance, "a cancelled service leaves the rig waiting");
            comp.needsMaintenance = true;
        }
        else if (left == 10) Worker.jobs.curDriver.ticksLeftThisToil = 1;
        else if (left == 2) Verdict(!comp.needsMaintenance, "a finished service releases the rig");
    }

    /// <summary>Has the gun shoot at a point down range and reads the body right after each burst starts.</summary>
    private void MeasureShots(Building_TurretGun gun)
    {
        int now = Find.TickManager.TicksGame, since = now - gun.AttackVerb.LastShotTick;
        if (gun.TryGetComp<CompMannable>().MannedNow && !gun.CurrentTarget.IsValid) gun.OrderAttack(new LocalTargetInfo(gun.Position + new IntVec3(20, 0, 0)));
        gunState = "manned " + gun.TryGetComp<CompMannable>().MannedNow + ", available " + gun.AttackVerb.Available() + ", target " + gun.CurrentTarget
            + ", fuel " + gun.TryGetComp<CompRefuelable>().Fuel + ", facing " + gun.Rotation.ToStringHuman() + ", range " + gun.AttackVerb.EffectiveRange;
        if (since < 0 || since > 3) return;
        shots++;
        Matrix4x4 drawn = ((PawnDrawParms)DrawParms.Invoke(Worker.Drawer.renderer,
            new object[] { Worker.DrawPos, 0f, Worker.Rotation, RotDrawMode.Fresh, PawnRenderFlags.Clothes })).matrix;
        kick = Math.Min(kick, (float)(Math.Atan2(drawn.m02, drawn.m22) * 180 / Math.PI));
    }

    private int shots;
    private string gunState;
    private float kick;

    private void CheckWork()
    {
        if (Scenes[scene].Name == "GunCrew") Verdict(shots > 0 && kick < -1f, shots + " ticks right after a shot, body kicked back to " + kick.ToString("0.00") + " degrees; " + gunState);
        Verdict(workTicks > SceneTicks / 2, "worked " + workTicks + " of " + SceneTicks + " ticks in " + jobStarts + " jobs");
        // A document is read standing on its own cell.
        if (Scenes[scene].Name != "FineAssembly") Verdict(Worker.Rotation == Rot4.East, "faces the target");
        if (Scenes[scene].Name.StartsWith("Sledgehammer"))
            Verdict(hits >= 4 && turnAtHit > 2.5f, hits + " hits, body bent at least " + turnAtHit.ToString("0.00") + " degrees on the tick of each");
    }

    private void Verdict(bool ok, string text)
    {
        if (!ok) failures++;
        report.AppendLine((ok ? "PASS " : "FAIL ") + Scenes[scene].Name + ": " + text);
    }
}
