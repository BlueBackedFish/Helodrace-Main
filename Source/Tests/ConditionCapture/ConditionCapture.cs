using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using Helodrace;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.ConditionCapture;

/// <summary>
/// Stages every disease or drug condition on real pawns in the real game and saves one PNG per two ticks.
/// Column 1 is a healthy Helod; columns 2-5 carry the condition and face south, east, north and west.
/// Runs only with -hdConditionCapture=&lt;outDir&gt;; -hdConditionCaptureSet=drug films the drugs.
/// </summary>
[StaticConstructorOnStartup]
public static class Boot
{
    static Boot()
    {
        if (GenCommandLine.TryGetCommandLineArg("hdConditionCapture", out _))
        {
            var harmony = new Harmony("helodrace.tests.conditioncapture");
            harmony.CreateClassProcessor(typeof(HoldTick)).Patch();
            // No speech bubbles in front of the faces.
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(Pawn_InteractionsTracker)).Where(m => m.Name.StartsWith("InteractionsTrackerTick")))
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(Boot), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState)),
                prefix: new HarmonyMethod(typeof(Boot), nameof(AllowMentalState)));
            // Berserk pawns must not fight their neighbours during the shot.
            harmony.Patch(AccessTools.Method(typeof(JobDriver_Wait), "CheckForAutoAttack"), prefix: new HarmonyMethod(typeof(Boot), nameof(Skip)));
        }
    }

    public static bool Skip() => false;

    /// <summary>Scaria drives a pawn berserk at once; its calm phase has to be held to be filmed.</summary>
    public static bool AllowMentalState(ref bool __result) => __result = Recorder.MentalStatesAllowed;

    /// <summary>Holds the game tick until the requested frame is on disk, so playback speed is exact.</summary>
    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
    public static class HoldTick
    {
        public static bool Prefix() => !Recorder.Hold;
    }
}

public sealed class Recorder : GameComponent
{
    /// <summary>Hours is the age the effect is held at; Need is the BTX level.</summary>
    private sealed record Scene(string Name, string Hediff, float Severity, bool Berserk, string Expected, float Hours = 1f, float Need = 0.9f);

    private const string Addiction = "HD_BTXAddiction";
    private static readonly Scene[] Diseases =
    {
        new Scene("FeverMild", "Flu", 0.3f, false, "HD_Condition_FeverMild"),
        new Scene("FeverSevere", "Flu", 0.7f, false, "HD_Condition_FeverSevere"),
        new Scene("FeverExtreme", "Flu", 0.9f, false, "HD_Condition_FeverExtreme"),
        new Scene("Scaria", "Scaria", 0.5f, false, "HD_Condition_Scaria"),
        new Scene("ScariaRage", "Scaria", 0.5f, true, "HD_Condition_ScariaRage"),
        new Scene("SleepingSicknessMild", "SleepingSickness", 0.3f, false, "HD_Condition_SleepingSicknessMild"),
        new Scene("SleepingSicknessSevere", "SleepingSickness", 0.7f, false, "HD_Condition_SleepingSicknessSevere"),
        new Scene("SleepingSicknessExtreme", "SleepingSickness", 0.9f, false, "HD_Condition_SleepingSicknessExtreme"),
    };
    private static readonly Scene[] Drugs =
    {
        new Scene("BTXRelief", "HD_BTXHigh", 1f, false, "HD_Condition_BTXRelief", 0.1f),
        new Scene("BTXCraving", Addiction, 0f, false, "HD_Condition_BTXCraving", 1f, 0.35f),
        new Scene("BTXDeficiencyMinor", "HD_BTXDeficiency", 0.1f, false, "HD_Condition_BTXDeficiencyMinor", 1f, 0.2f),
        new Scene("BTXDeficiencySevere", "HD_BTXDeficiency", 0.4f, false, "HD_Condition_BTXDeficiencySevere", 1f, 0.2f),
        new Scene("BTXDeficiencyCritical", "HD_BTXDeficiency", 0.7f, false, "HD_Condition_BTXDeficiencyCritical", 1f, 0.2f),
        new Scene("StimulantOnset", "BD_DesoxynHigh", 0.9f, false, "HD_Condition_StimulantOnset", 0.1f),
        new Scene("DesoxynPeak", "BD_DesoxynHigh", 0.85f, false, "HD_Condition_DesoxynPeak"),
        new Scene("StimulantPeak", "BD_BenzedrineHigh", 0.85f, false, "HD_Condition_StimulantPeak"),
        new Scene("ModafinilPeak", "BD_ModafinilHigh", 0.85f, false, "HD_Condition_ModafinilPeak"),
        new Scene("StimulantComedown", "BD_DesoxynHigh", 0.45f, false, "HD_Condition_StimulantComedown"),
        new Scene("StimulantCrashHard", "BD_DesoxynCrash", 0.3f, false, "HD_Condition_StimulantCrashHard"),
        new Scene("StimulantCrashLight", "BD_ModafinilCrash", 0.3f, false, "HD_Condition_StimulantCrashLight"),
        new Scene("Opiate", "BD_MorphineHigh", 0.9f, false, "HD_Condition_Opiate"),
        new Scene("Fentanyl", "BD_FentanylHigh", 0.9f, false, "HD_Condition_Fentanyl"),
        new Scene("Ketamine", "BD_KetamineHigh", 0.9f, false, "HD_Condition_Ketamine"),
    };
    private static readonly Scene[] Scenes =
        GenCommandLine.TryGetCommandLineArg("hdConditionCaptureSet", out string set) && set == "drug" ? Drugs : Diseases;
    private static readonly Rot4[] Facings = { Rot4.South, Rot4.South, Rot4.East, Rot4.North, Rot4.West };

    private const int SettleTicks = 90, FrameTicks = 2, Width = 1920, Height = 1080;
    private static readonly int SceneTicks = Scenes == Drugs ? 360 : 480;
    private const float ViewHalfHeight = 1.55f;

    public static bool Hold { get; private set; }
    public static bool MentalStatesAllowed { get; private set; } = true;

    private readonly List<Pawn> pawns = new List<Pawn>();
    private readonly List<IntVec3> cells = new List<IntVec3>();
    private readonly StringBuilder report = new StringBuilder(), index = new StringBuilder();
    private string outDir;
    private Map map;
    private int scene = -1, sceneStart, frame, sceneFrame, failures;
    private bool pending, done;
    private RenderTexture target;
    private Texture2D texture;

    public Recorder(Game game) { }

    private static bool Requested(out string dir) => GenCommandLine.TryGetCommandLineArg("hdConditionCapture", out dir);

    public override void GameComponentUpdate()
    {
        if (done || !Requested(out outDir) || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting) return;
        foreach (Window window in Find.WindowStack.Windows.Where(w => w.forcePause).ToList()) window.Close(false);
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
        if (!pending) return;
        pending = false;
        try { Capture(); }
        catch (Exception e) { Stop("FAIL: capture " + e); }
        Hold = false;
    }

    public override void GameComponentTick()
    {
        if (done || !Requested(out outDir) || Find.CurrentMap == null) return;
        try { Step(GenTicks.TicksGame); }
        catch (Exception e) { Stop("FAIL: " + e); }
    }

    private void Step(int now)
    {
        if (map == null)
        {
            Prepare();
            StartScene(0);
            return;
        }
        for (int i = 0; i < pawns.Count; i++) HoldPose(i);
        int elapsed = now - sceneStart;
        // Facial Animation leaves a face static when its render tree was built before the pawn's first tick,
        // as happens for pawns spawned here. Any later rebuild starts it; ordinary play causes one soon.
        if (scene == 0 && elapsed == 30)
            foreach (Pawn pawn in pawns) pawn.Drawer.renderer.SetAllGraphicsDirty();
        if (elapsed < SettleTicks) return;
        if (elapsed == SettleTicks) CheckScene();
        if (elapsed >= SettleTicks + SceneTicks)
        {
            index.AppendLine(Scenes[scene].Name + "|" + sceneFrame + "|" + (frame - sceneFrame));
            if (scene + 1 < Scenes.Length) StartScene(scene + 1);
            else Stop(failures == 0 ? "COMPLETE" : "FAIL: " + failures + " wrong conditions");
            return;
        }
        if (elapsed % FrameTicks == 0) pending = Hold = true;
    }

    private void Prepare()
    {
        map = Find.CurrentMap;
        Directory.CreateDirectory(Path.Combine(outDir, "frames"));
        DebugSettings.enableStoryteller = false;
        // Noon and clear sky, so the faces are lit.
        int hours = (12 - GenLocalDate.HourOfDay(map) + 24) % 24;
        Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + hours * GenDate.TicksPerHour);
        map.weatherManager.curWeather = map.weatherManager.lastWeather = WeatherDefOf.Clear;

        foreach (Pawn other in map.mapPawns.AllPawnsSpawned.ToList())
            other.Destroy();
        IntVec3 center = map.Center + new IntVec3(0, 0, 45);
        CellRect room = CellRect.CenteredOn(center, 10);
        foreach (IntVec3 cell in room)
        {
            foreach (Thing thing in cell.GetThingList(map).ToList())
                if (!(thing is Pawn) && thing.def.destroyable) thing.Destroy();
            map.roofGrid.SetRoof(cell, null);
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
            map.snowGrid.SetDepth(cell, 0f);
        }
        PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("HD_WW_HelodColonist");
        for (int i = 0; i < Facings.Length; i++)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer,
                forceGenerateNewPawn: true, fixedBiologicalAge: 25f, fixedChronologicalAge: 25f));
            pawn.equipment?.DestroyAllEquipment();
            foreach (Apparel worn in pawn.apparel.WornApparel.ToList())
                if (worn.def.apparel.bodyPartGroups.Any(g => g == BodyPartGroupDefOf.FullHead || g == BodyPartGroupDefOf.UpperHead
                    || g == BodyPartGroupDefOf.Eyes)) pawn.apparel.Remove(worn);
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.ToList())
                if (hediff.def.isBad) pawn.health.RemoveHediff(hediff);
            IntVec3 cell = center + new IntVec3(i - 2, 0, 0);
            GenSpawn.Spawn(pawn, cell, map, Facings[i]);
            pawns.Add(pawn);
            cells.Add(cell);
        }
        Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
        target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
        texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
    }

    private void HoldPose(int i)
    {
        Pawn pawn = pawns[i];
        if (pawn.CurJobDef != JobDefOf.Wait && !pawn.Downed && !pawn.Dead)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Wait);
            job.expiryInterval = 1000000;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
        if (pawn.Position != cells[i]) pawn.Position = cells[i];
        pawn.Rotation = Facings[i];
        if (pawn.needs == null) return;
        foreach (Need need in pawn.needs.AllNeeds) need.CurLevelPercentage = need is Need_Mood ? 0.5f : 0.9f;
        if (i == 0 || scene < 0) return;
        Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(Scenes[scene].Hediff));
        if (hediff != null && Scenes[scene].Hediff != Addiction)
        {
            hediff.Severity = Scenes[scene].Severity;
            hediff.ageTicks = (int)(Scenes[scene].Hours * GenDate.TicksPerHour);
        }
        Need btx = pawn.needs.AllNeeds.FirstOrDefault(n => n.def.defName == "Chemical_BTX");
        if (btx != null) btx.CurLevelPercentage = Scenes[scene].Need;
    }

    private void StartScene(int next)
    {
        MentalStatesAllowed = Scenes[next].Berserk;
        for (int i = 1; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            pawn.mindState.mentalStateHandler.CurState?.RecoverFromState();
            // Ending a drug can leave a recovery effect behind, so clear everything the last scene brought.
            for (int pass = 0; pass < 3; pass++)
                foreach (Hediff old in pawn.health.hediffSet.hediffs.ToList())
                    if (old.def.defName.StartsWith("BD_") || old.def.defName == "HD_BTXHigh" || old.def.defName == "HD_BTXDeficiency"
                        || (scene >= 0 && old.def.defName == Scenes[scene].Hediff && old.def.defName != Addiction))
                        pawn.health.RemoveHediff(old);
            if (Scenes[next].Hediff != Addiction)
                pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed(Scenes[next].Hediff)).Severity = Scenes[next].Severity;
            if (Scenes[next].Berserk) pawn.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.Berserk, null, true);
        }
        scene = next;
        sceneStart = GenTicks.TicksGame;
        sceneFrame = frame;
        for (int i = 0; i < pawns.Count; i++) HoldPose(i);
    }

    private void CheckScene()
    {
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            HelodConditions.Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
            string expected = i == 0 ? "none" : Scenes[scene].Expected, actual = (Scenes == Drugs ? drug : disease)?.defName ?? "none";
            bool ok = expected == actual && !pawn.Downed && !pawn.Dead;
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + Scenes[scene].Name + " pawn " + i + ": " + actual + ", job " + pawn.CurJobDef?.defName
                + ", mental " + (pawn.MentalStateDef?.defName ?? "none") + ", pain " + pawn.health.hediffSet.PainTotal.ToString("0.00")
                + ", stage " + (pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(Scenes[scene].Hediff))?.CurStageIndex ?? -1)
                + ", downed " + pawn.Downed + ", awake " + pawn.Awake());
        }
    }

    private void Capture()
    {
        Camera camera = Find.Camera;
        RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active;
        float oldSize = camera.orthographicSize;
        // The camera driver cannot zoom in this far.
        camera.orthographicSize = ViewHalfHeight;
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        texture.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0, false);
        texture.Apply(false, false);
        camera.targetTexture = oldTarget;
        camera.orthographicSize = oldSize;
        RenderTexture.active = oldActive;
        File.WriteAllBytes(Path.Combine(outDir, "frames", $"f_{frame:00000}.png"), texture.EncodeToPNG());
        frame++;
    }

    private void Stop(string result)
    {
        done = true;
        Hold = false;
        File.WriteAllText(Path.Combine(outDir, "scenes.txt"), index.ToString());
        File.WriteAllText(Path.Combine(outDir, "checks.txt"), report + result + "\n");
        Root.Shutdown();
    }
}
