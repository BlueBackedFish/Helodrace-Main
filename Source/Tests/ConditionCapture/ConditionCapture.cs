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
/// Runs only with -hdConditionCapture=&lt;outDir&gt;; -hdConditionCaptureSet=drug films the drugs, and =body the whole
/// body with a rifle on the back, in the hands, aimed, and walking, =work the special jobs (WorkScenes.cs), and
/// =illness and =effect the remaining illnesses, gas, drugs and overlaps. =perf measures instead (PerfScene.cs).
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
            // A drafted pawn would turn south by itself.
            harmony.Patch(AccessTools.Method(typeof(Pawn_RotationTracker), "UpdateRotation"), prefix: new HarmonyMethod(typeof(Boot), nameof(MayTurn)));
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

    public static bool MayTurn() => Recorder.PawnsMayTurn;

    /// <summary>Scaria drives a pawn berserk at once; its calm phase has to be held to be filmed.</summary>
    public static bool AllowMentalState(ref bool __result) => __result = Recorder.MentalStatesAllowed;

    /// <summary>Holds the game tick until the requested frame is on disk, so playback speed is exact.</summary>
    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
    public static class HoldTick
    {
        public static bool Prefix() => !Recorder.Hold;
    }
}

public sealed partial class Recorder : GameComponent
{
    /// <summary>Hours is the age the effect is held at; Need is the BTX level.</summary>
    private sealed record Scene(string Name, string Hediff, float Severity, bool Berserk, string Expected, float Hours = 1f, float Need = 0.9f, Carry Carry = Carry.Slung, string Also = null, float AlsoSeverity = 0f);

    private enum Carry { Slung, Hands, Aimed, Walking, Working }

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
    // The other illnesses and gas, ending with several things at once.
    private static readonly Scene[] Illnesses =
    {
        new Scene("StomachAche", "FoodPoisoning", 0.5f, false, "HD_Condition_StomachAche"),
        new Scene("HypothermiaMild", "Hypothermia", 0.25f, false, "HD_Condition_HypothermiaMild"),
        new Scene("HypothermiaSevere", "Hypothermia", 0.4f, false, "HD_Condition_HypothermiaSevere"),
        new Scene("HeatstrokeMild", "Heatstroke", 0.25f, false, "HD_Condition_HeatstrokeMild"),
        new Scene("HeatstrokeSevere", "Heatstroke", 0.4f, false, "HD_Condition_HeatstrokeSevere"),
        new Scene("Weakness", "BloodLoss", 0.35f, false, "HD_Condition_Weakness"),
        new Scene("WeaknessSevere", "BloodLoss", 0.5f, false, "HD_Condition_WeaknessSevere"),
        new Scene("TearGasMild", "HD_CSGasExposure", 0.1f, false, "HD_Condition_TearGasMild"),
        new Scene("TearGasSevere", "HD_CSGasExposure", 0.4f, false, "HD_Condition_TearGasSevere"),
        new Scene("LungGas", "HD_PhotochlorogenExposure", 0.4f, false, "HD_Condition_LungGas"),
        new Scene("AmberOilEarly", "HD_AmberOilPoisoning", 0.1f, false, "HD_Condition_AmberOilEarly"),
        new Scene("AmberOilTwitching", "HD_AmberOilPoisoning", 0.3f, false, "HD_Condition_AmberOilTwitching"),
        new Scene("SensoryMechanites", "SensoryMechanites", 0.3f, false, "HD_Condition_SensoryMechanites"),
        new Scene("BothFeverStimulant", "Flu", 0.7f, false, "HD_Condition_FeverSevere", Also: "BD_DesoxynHigh", AlsoSeverity: 0.85f),
        new Scene("BothCoughKetamine", "LungRot", 0.7f, false, "HD_Condition_CoughSevere", Also: "BD_KetamineHigh", AlsoSeverity: 0.9f),
        new Scene("BothColdDeficiency", "Hypothermia", 0.25f, false, "HD_Condition_HypothermiaMild", 1f, 0.2f, Also: "HD_BTXDeficiency", AlsoSeverity: 0.4f),
    };
    private static readonly Scene[] Effects =
    {
        new Scene("DogChew", "HD_PlainDogChewHigh", 0.8f, false, "HD_Condition_DogChew"),
        new Scene("Tipsy", "AlcoholHigh", 0.3f, false, "HD_Condition_Tipsy"),
        new Scene("Drunk", "AlcoholHigh", 0.5f, false, "HD_Condition_Drunk"),
        new Scene("Hangover", "Hangover", 0.3f, false, "HD_Condition_Hangover"),
        new Scene("Smokeleaf", "SmokeleafHigh", 0.8f, false, "HD_Condition_Smokeleaf"),
        new Scene("VanillaStimulant", "GoJuiceHigh", 0.8f, false, "HD_Condition_VanillaStimulant"),
        new Scene("Withdrawal", "AlcoholAddiction", 0.5f, false, "HD_Condition_Withdrawal"),
        new Scene("BlancasWithdrawal", "BD_CocaineAddiction", 0.5f, false, "HD_Condition_BlancasWithdrawal"),
        new Scene("StimulantRecovery", "BD_AmphetaminesRecovery", 0.5f, false, "HD_Condition_StimulantRecovery"),
        new Scene("StimulantOverdose", "BD_StimulantStronghold", 0.7f, false, "HD_Condition_StimulantOverdose"),
        new Scene("Sedative", "BD_SonataHigh", 0.8f, false, "HD_Condition_Sedative"),
        new Scene("SedativeStrong", "BD_RestorilHigh", 0.8f, false, "HD_Condition_SedativeStrong"),
    };
    // Walking comes last: it moves the pawns from their places.
    private static readonly Scene[] Bodies =
    {
        new Scene("Cough", "LungRot", 0.7f, false, "HD_Condition_CoughSevere"),
        new Scene("Chill", "Flu", 0.9f, false, "HD_Condition_FeverExtreme"),
        new Scene("NodOff", "SleepingSickness", 0.9f, false, "HD_Condition_SleepingSicknessExtreme"),
        new Scene("Deficiency", "HD_BTXDeficiency", 0.7f, false, "HD_Condition_BTXDeficiencyCritical", 1f, 0.2f),
        new Scene("FentanylNod", "BD_FentanylHigh", 0.9f, false, "HD_Condition_Fentanyl"),
        new Scene("KetamineSway", "BD_KetamineHigh", 0.9f, false, "HD_Condition_Ketamine"),
        new Scene("KetamineHands", "BD_KetamineHigh", 0.9f, false, "HD_Condition_Ketamine", Carry: Carry.Hands),
        new Scene("CoughHands", "LungRot", 0.7f, false, "HD_Condition_CoughSevere", Carry: Carry.Hands),
        new Scene("CoughAimed", "LungRot", 0.7f, false, "HD_Condition_CoughSevere", Carry: Carry.Aimed),
        new Scene("Stagger", "HD_BTXDeficiency", 0.4f, false, "HD_Condition_BTXDeficiencySevere", 1f, 0.2f, Carry.Walking),
    };
    private static readonly Scene[] Scenes = GenCommandLine.TryGetCommandLineArg("hdConditionCaptureOnly", out string only)
        ? Whole.Where(s => only.Split(',').Contains(s.Name)).ToArray() : Whole;
    private static Scene[] Whole =>
        !GenCommandLine.TryGetCommandLineArg("hdConditionCaptureSet", out string set) ? Diseases : set == "drug" ? Drugs : set == "body" ? Bodies : set == "work" ? Works
            : set == "illness" ? Illnesses : set == "effect" ? Effects : Diseases;
    private static readonly Rot4[] Facings = { Rot4.South, Rot4.South, Rot4.East, Rot4.North, Rot4.West };

    private const int SettleTicks = 90, FrameTicks = 2, Width = 1920, Height = 1080;
    private static readonly int SceneTicks = Whole == Diseases ? 480 : Whole == Illnesses || Whole == Effects ? 240 : 360;
    private const float ViewHalfHeight = 1.55f;

    public static bool Hold { get; private set; }
    public static bool MentalStatesAllowed { get; private set; } = true;
    public static bool PawnsMayTurn { get; private set; } = true;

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
        if (Perf)
        {
            try { PerfUpdate(); }
            catch (Exception e) { Stop("FAIL: " + e); }
            return;
        }
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
        if (!pending) return;
        pending = false;
        try { Capture(); }
        catch (Exception e) { Stop("FAIL: capture " + e); }
        Hold = false;
    }

    public override void GameComponentTick()
    {
        if (done || Perf || !Requested(out outDir) || Find.CurrentMap == null) return;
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
        // Whatever hatches, burrows or wanders in would attack the pawns or cover them.
        foreach (Pawn other in map.mapPawns.AllPawnsSpawned.ToList())
            if (!pawns.Contains(other)) other.Destroy();
        for (int i = 0; i < pawns.Count; i++) HoldPose(i);
        if (Whole == Bodies || Whole == Illnesses) MeasureBodies(now - sceneStart >= SettleTicks);
        if (Whole == Works) MeasureWork(now - sceneStart);
        int elapsed = now - sceneStart;
        // Facial Animation leaves a face static when its render tree was built before the pawn's first tick,
        // as happens for pawns spawned here. Any later rebuild starts it; ordinary play causes one soon.
        if (scene == 0 && elapsed == 30)
            foreach (Pawn pawn in pawns) pawn.Drawer.renderer.SetAllGraphicsDirty();
        if (elapsed < SettleTicks) return;
        if (elapsed == SettleTicks) CheckScene();
        if (elapsed >= SettleTicks + SceneTicks)
        {
            if (Whole == Bodies) CheckBodies();
            if (Whole == Works) CheckWork();
            if (Whole == Illnesses) CheckLimits();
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
            if (Whole == Bodies) pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("HD_Gun_M1Garand_Weapon")));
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
        Carry hold = scene < 0 ? Carry.Slung : Scenes[scene].Carry;
        if (hold == Carry.Walking) Walk(i);
        else if (hold == Carry.Working && i == WorkerIndex) WorkOn();
        else if (hold == Carry.Working) IdleBeside(i);
        else HoldStill(i, hold);
        HoldHealth(i);
    }

    /// <summary>The healthy pawn walks the upper lane and one ill pawn the lower; the others wait out of sight.</summary>
    private void Walk(int i)
    {
        Pawn pawn = pawns[i];
        if (pawn.Drafted) pawn.drafter.Drafted = false;
        if (pawn.CurJobDef == JobDefOf.Goto && pawn.pather.Moving) return;
        IntVec3 lane = cells[2] + new IntVec3(0, 0, i == 0 ? 1 : i == 1 ? -1 : 6 + i);
        if (pawn.Position.z != lane.z)
        {
            pawn.jobs.StopAll();
            pawn.Position = lane + new IntVec3(-2, 0, 0);
            pawn.Notify_Teleported();
        }
        if (i > 1) return;
        Job job = JobMaker.MakeJob(JobDefOf.Goto, lane + new IntVec3(pawn.Position.x < lane.x ? 2 : -2, 0, 0));
        job.locomotionUrgency = LocomotionUrgency.Walk;
        pawn.jobs.StartJob(job, JobCondition.InterruptForced);
    }

    private void IdleBeside(int i)
    {
        if (pawns[i].CurJobDef == JobDefOf.Wait) return;
        Job job = JobMaker.MakeJob(JobDefOf.Wait);
        job.expiryInterval = 1000000;
        pawns[i].jobs.StartJob(job, JobCondition.InterruptForced);
    }

    private void HoldStill(int i, Carry hold)
    {
        Pawn pawn = pawns[i];
        bool drafted = hold != Carry.Slung;
        if (pawn.Drafted != drafted) pawn.drafter.Drafted = drafted;
        if (hold == Carry.Aimed && !(pawn.stances.curStance is Stance_Warmup))
            pawn.stances.SetStance(new Stance_Warmup(100000, cells[i] + Facings[i].FacingCell * 6, pawn.equipment.PrimaryEq.PrimaryVerb));
        if (hold != Carry.Aimed && pawn.stances.curStance is Stance_Warmup) pawn.stances.CancelBusyStanceHard();
        if (pawn.CurJobDef != JobDefOf.Wait && pawn.CurJobDef != JobDefOf.Wait_Combat && !pawn.Downed && !pawn.Dead)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Wait);
            job.expiryInterval = 1000000;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
        if (pawn.Position != cells[i]) pawn.Position = cells[i];
        pawn.Rotation = Facings[i];
    }

    private void HoldHealth(int i)
    {
        Pawn pawn = pawns[i];
        if (pawn.needs == null) return;
        // An addiction shows its withdrawal once its need is empty; the other needs are kept content.
        NeedDef empty = i > 0 && scene >= 0 && Whole == Effects ? DefDatabase<HediffDef>.GetNamed(Scenes[scene].Hediff).chemicalNeed : null;
        foreach (Need need in pawn.needs.AllNeeds)
        {
            float level = need.def == empty ? 0f : need is Need_Mood ? 0.5f : 0.9f;
            // A chemical need outlives its addiction by a moment and cannot change then.
            if (need is Need_Chemical && !pawn.health.hediffSet.hediffs.Any(h => h.def.chemicalNeed == need.def)) continue;
            need.CurLevelPercentage = level;
        }
        if (i == 0 || scene < 0 || Whole == Works) return;
        Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(Scenes[scene].Hediff));
        if (hediff != null && Scenes[scene].Hediff != Addiction)
        {
            hediff.Severity = Scenes[scene].Severity;
            hediff.ageTicks = (int)(Scenes[scene].Hours * GenDate.TicksPerHour);
        }
        if (Scenes[scene].Also != null && pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(Scenes[scene].Also)) is { } also)
        {
            also.Severity = Scenes[scene].AlsoSeverity;
            also.ageTicks = GenDate.TicksPerHour;
        }
        if (pawn.Dead) throw new InvalidOperationException(Scenes[scene].Name + ": the pawn died of " + Scenes[scene].Hediff);
        Need btx = pawn.needs.AllNeeds.FirstOrDefault(n => n.def.defName == "Chemical_BTX");
        if (btx != null) btx.CurLevelPercentage = Scenes[scene].Need;
    }

    private void StartScene(int next)
    {
        MentalStatesAllowed = Scenes[next].Berserk;
        PawnsMayTurn = Scenes[next].Carry is Carry.Walking or Carry.Working;
        for (int i = 1; i < pawns.Count && Whole != Works; i++)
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
            if (Scenes[next].Also != null) pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed(Scenes[next].Also)).Severity = Scenes[next].AlsoSeverity;
            if (Scenes[next].Berserk) pawn.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.Berserk, null, true);
        }
        scene = next;
        if (Whole == Works)
        {
            StageWork();
            // A mild fever takes the skin colour and leaves the rest of the face to the work.
            if (Scenes[next].Name == "SledgehammerIll") Worker.health.AddHediff(DefDatabase<HediffDef>.GetNamed("Flu")).Severity = 0.3f;
        }
        sceneStart = GenTicks.TicksGame;
        sceneFrame = frame;
        for (int i = 0; i < pawns.Count; i++) HoldPose(i);
    }

    private void CheckScene()
    {
        if (Whole == Works) return;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            HelodConditions.Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
            string expected = i == 0 ? "none" : Scenes[scene].Expected, actual = (disease ?? drug)?.defName ?? "none";
            bool ok = expected == actual && !pawn.Downed && !pawn.Dead;
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + Scenes[scene].Name + " pawn " + i + ": " + actual + ", job " + pawn.CurJobDef?.defName
                + ", mental " + (pawn.MentalStateDef?.defName ?? "none") + ", pain " + pawn.health.hediffSet.PainTotal.ToString("0.00")
                + ", stage " + (pawn.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamed(Scenes[scene].Hediff))?.CurStageIndex ?? -1)
                + ", downed " + pawn.Downed + ", awake " + pawn.Awake());
        }
    }

    private static readonly System.Reflection.MethodInfo DrawParms = AccessTools.Method(typeof(PawnRenderer), "GetDrawParms");
    private readonly float[] widestTurn = new float[5], widestMove = new float[5];
    private bool stillPicturesMoved;

    /// <summary>Reads the transform the game would draw each pawn with, next to the one it draws pictures with.</summary>
    private void MeasureBodies(bool settled)
    {
        for (int i = 0; settled && i < pawns.Count; i++)
        {
            Vector3 at = pawns[i].DrawPos;
            Matrix4x4 drawn = Transform(PawnRenderFlags.Clothes | PawnRenderFlags.Headgear);
            foreach (PawnRenderFlags picture in new[] { PawnRenderFlags.Portrait, PawnRenderFlags.Cache, PawnRenderFlags.Statue })
                stillPicturesMoved |= Transform(picture) != Matrix4x4.TRS(at, Quaternion.identity, Vector3.one);
            widestTurn[i] = Math.Max(widestTurn[i], Math.Abs((float)(Math.Atan2(drawn.m02, drawn.m22) * 180 / Math.PI)));
            // The rifle takes the position but not the turn. This is how far the shoulder it hangs from moves away from it.
            Vector3 shoulder = new Vector3(0.1f, 0f, 0.2f), worn = drawn.MultiplyPoint3x4(shoulder), carried = drawn.MultiplyPoint3x4(Vector3.zero) + shoulder;
            widestMove[i] = Math.Max(widestMove[i], (worn - carried).magnitude);

            Matrix4x4 Transform(PawnRenderFlags flags)
                => ((PawnDrawParms)DrawParms.Invoke(pawns[i].Drawer.renderer, new object[] { at, 0f, pawns[i].Rotation, RotDrawMode.Fresh, flags })).matrix;
        }
    }

    private void CheckLimits()
    {
        float widest = widestTurn.Max();
        Verdict(widestTurn[0] == 0f && widest <= 3.01f, "the healthy pawn is still, the others turn up to " + widest.ToString("0.00") + " degrees");
        Array.Clear(widestTurn, 0, widestTurn.Length);
        Array.Clear(widestMove, 0, widestMove.Length);
    }

    private void CheckBodies()
    {
        for (int i = 0; i < pawns.Count; i++)
        {
            Carry hold = Scenes[scene].Carry;
            bool still = i == 0 || hold == Carry.Aimed, watched = hold != Carry.Walking || i < 2;
            bool ok = !watched || (still ? widestTurn[i] == 0f && widestMove[i] == 0f : widestTurn[i] <= 3.01f && widestMove[i] > 0f && widestMove[i] < 0.02f);
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + Scenes[scene].Name + " body " + i + ": turned up to " + widestTurn[i].ToString("0.00")
                + " degrees, rifle off the shoulder by up to " + widestMove[i].ToString("0.0000") + " cells");
            widestTurn[i] = widestMove[i] = 0f;
        }
        if (stillPicturesMoved) failures++;
        report.AppendLine((stillPicturesMoved ? "FAIL " : "PASS ") + Scenes[scene].Name + " portraits and cached pictures stand still");
    }

    private void Capture()
    {
        Camera camera = Find.Camera;
        RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active;
        float oldSize = camera.orthographicSize;
        // The camera driver cannot zoom in this far.
        camera.orthographicSize = Scenes[scene].Carry is Carry.Walking or Carry.Working ? 2.1f : ViewHalfHeight;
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
