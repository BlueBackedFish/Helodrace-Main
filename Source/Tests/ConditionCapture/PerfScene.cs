using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using Helodrace;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.ConditionCapture;

/// <summary>
/// The perf set: 100 Helods in view, most of them ill or drugged, one game tick per frame. Times the tick and the
/// drawing of dynamic things in alternating blocks with all Helod motion on, and with it switched off and unpatched.
/// </summary>
public sealed partial class Recorder
{
    private const int Crowd = 100, BlockFrames = 300, WarmupFrames = 60;
    private static readonly bool Perf = GenCommandLine.TryGetCommandLineArg("hdConditionCaptureSet", out string kind) && kind == "perf";
    private static readonly bool[] Blocks = { true, false, true, false, false, true, true, false, false, true };
    // The first of each kind only warms up: code is compiled and faces are loaded.
    private const int WarmupBlocks = 2;
    private static readonly string[][] Ailments =
    {
        new string[0], new[] { "Flu" }, new[] { "BD_KetamineHigh" }, new[] { "LungRot", "BD_DesoxynHigh" }, new[] { "Hypothermia", "HD_BTXDeficiency" },
    };

    private static readonly Stopwatch Drawing = new Stopwatch();
    private readonly List<double>[] drawTimes = Blocks.Select(_ => new List<double>()).ToArray(), tickTimes = Blocks.Select(_ => new List<double>()).ToArray();
    private readonly Harmony switcher = new Harmony("helodrace.tests.perf");
    private int perfFrame = -1;
    private bool motionOn = true;

    private static void DrawStart() => Drawing.Restart();
    private static void DrawEnd() => Drawing.Stop();

    private void PerfUpdate()
    {
        Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
        if (map == null) { PreparePerf(); return; }
        int block = perfFrame / BlockFrames, within = perfFrame % BlockFrames;
        // The drawing measured now belongs to the previous frame.
        if (within > WarmupFrames) drawTimes[block].Add(Drawing.Elapsed.TotalMilliseconds);
        if (block >= Blocks.Length) { PerfReport(); return; }
        if (within == 0) SwitchMotion(Blocks[block]);

        foreach (Pawn other in map.mapPawns.AllPawnsSpawned.ToList())
            if (!pawns.Contains(other)) other.Destroy();
        for (int i = 0; i < pawns.Count; i++) HoldCrowd(i);
        long start = Stopwatch.GetTimestamp();
        Find.TickManager.DoSingleTick();
        double tick = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (within > WarmupFrames) tickTimes[block].Add(tick);
        perfFrame++;
    }

    private void PreparePerf()
    {
        Prepare();
        PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("HD_WW_HelodColonist");
        IntVec3 center = cells[2];
        while (pawns.Count < Crowd)
            pawns.Add((Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer, forceGenerateNewPawn: true,
                fixedBiologicalAge: 25f, fixedChronologicalAge: 25f)), center, map));
        cells.Clear();
        for (int i = 0; i < Crowd; i++)
        {
            cells.Add(center + new IntVec3(i % 10 - 5, 0, i / 10 - 5));
            pawns[i].Position = cells[i];
            pawns[i].Notify_Teleported();
            foreach (string ailment in Ailments[i % Ailments.Length]) pawns[i].health.AddHediff(DefDatabase<HediffDef>.GetNamed(ailment));
        }
        PawnsMayTurn = false;
        switcher.Patch(AccessTools.Method(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings)),
            prefix: new HarmonyMethod(typeof(Recorder), nameof(DrawStart)), postfix: new HarmonyMethod(typeof(Recorder), nameof(DrawEnd)));
        foreach (Pawn pawn in pawns) pawn.Drawer.renderer.SetAllGraphicsDirty();
        perfFrame = 0;
    }

    private void HoldCrowd(int i)
    {
        Pawn pawn = pawns[i];
        if (pawn.CurJobDef != JobDefOf.Wait && !pawn.Downed)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Wait);
            job.expiryInterval = 1000000;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
        pawn.Rotation = Facings[1 + i % 4];
        foreach (string ailment in Ailments[i % Ailments.Length])
        {
            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(ailment));
            if (hediff != null) hediff.Severity = ailment.StartsWith("BD_") ? 0.85f : ailment == "LungRot" || ailment == "Flu" ? 0.7f : 0.4f;
        }
    }

    // The two Harmony patches run even with the settings off, so the baseline goes without them.
    private void SwitchMotion(bool on)
    {
        RaidSettings settings = LoadedModManager.GetMod<HelodraceBase>().GetSettings<RaidSettings>();
        settings.appendageAnimation = settings.bodyAnimation = on;
        if (on == motionOn) return;
        motionOn = on;
        Toggle(AccessTools.Method(typeof(PawnRenderer), "GetDrawParms"), AccessTools.Method(typeof(Patch_PawnRenderer_GetDrawParms_HelodBody), "Postfix"), Priority.Normal);
        Toggle(AccessTools.Method(AccessTools.TypeByName("FacialAnimation.FacialAnimationControllerComp"), "UpdateAnimation"),
            AccessTools.Method(AccessTools.TypeByName("HelodraceFacial.ConditionFacialPatch"), "Postfix"), Priority.High);

        void Toggle(System.Reflection.MethodInfo original, System.Reflection.MethodInfo postfix, int priority)
        {
            if (on) switcher.Patch(original, postfix: new HarmonyMethod(postfix) { priority = priority });
            else switcher.Unpatch(original, postfix);
        }
    }

    private void PerfReport()
    {
        int visible = pawns.Count(p => Find.CameraDriver.CurrentViewRect.Contains(p.Position));
        report.AppendLine(pawns.Count + " Helods, " + visible + " in view, zoom " + Find.CameraDriver.CurrentZoom + ", downed " + pawns.Count(p => p.Downed)
            + ", showing a condition " + pawns.Count(p => HelodConditions.FaceFor(p) != null));
        for (int i = 0; i < Blocks.Length; i++)
            report.AppendLine((i < WarmupBlocks ? "warm-up " : "block ") + i + (Blocks[i] ? " on:  " : " off: ") + "draw " + Describe(drawTimes[i]) + "; tick " + Describe(tickTimes[i]));
        foreach (bool on in new[] { true, false })
            report.AppendLine((on ? "on:  " : "off: ") + "draw " + Describe(All(drawTimes, on)) + "; tick " + Describe(All(tickTimes, on)));
        Stop("COMPLETE");

        static List<double> All(List<double>[] times, bool on)
            => Enumerable.Range(WarmupBlocks, Blocks.Length - WarmupBlocks).Where(i => Blocks[i] == on).SelectMany(i => times[i]).ToList();

        static string Describe(List<double> times)
        {
            times.Sort();
            return "median " + times[times.Count / 2].ToString("0.000") + " ms, mean " + times.Average().ToString("0.000") + ", p95 "
                + times[times.Count * 95 / 100].ToString("0.000") + " (" + times.Count + " frames)";
        }
    }
}
