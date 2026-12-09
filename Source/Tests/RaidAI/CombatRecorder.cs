using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using Helodrace;
using Helodrace.RaidAI;
using Helodrace.Tactics;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Tests.RaidAI;

/// <summary>
/// Automated combat video + structured movement/action log recorder.
/// Activated ONLY when -hdRaidRecord=&lt;outDir&gt; is passed on the command line.
/// Produces video PNG frames (default 1920x1080 every 5 ticks, -hdRaidRecordWidth/Height/FrameInterval/Zoom),
/// map.json, frames.jsonl (every 10 ticks), events.jsonl (discrete events),
/// report.md (timestamped anomaly summary synced to video mm:ss), ready.txt, and complete.txt.
/// </summary>
[StaticConstructorOnStartup]
public static class CombatRecorderBoot
{
    public static bool Enabled { get; }

    static CombatRecorderBoot()
    {
        Enabled = GenCommandLine.TryGetCommandLineArg("hdRaidRecord", out _);
        if (!Enabled) return;
        var h = new Harmony("helodrace.tests.raidai.recorder");
        foreach (Type nested in typeof(CombatRecorderPatches).GetNestedTypes())
            h.CreateClassProcessor(nested).Patch();
    }
}

public static class CombatRecorderPatches
{
    public static Action<Pawn, Job, Job> OnJobStart;
    public static Action<Pawn, DamageInfo> OnDamage;
    public static Action<Pawn, Verb, LocalTargetInfo> OnVerbCast;
    public static int JobLoopErrors;

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    public static class Patch_StartJob
    {
        public static void Prefix(Pawn ___pawn, Job newJob, out Job __state)
        {
            __state = ___pawn?.CurJob;
        }

        public static void Postfix(Pawn ___pawn, Job newJob, Job __state)
        {
            if (CombatRecorder.Active && ___pawn != null && newJob != null)
                OnJobStart?.Invoke(___pawn, __state, newJob);
        }
    }

    [HarmonyPatch(typeof(Pawn_MindState), nameof(Pawn_MindState.Notify_DamageTaken))]
    public static class Patch_Damage
    {
        public static void Postfix(Pawn_MindState __instance, DamageInfo dinfo)
        {
            if (CombatRecorder.Active && __instance?.pawn != null)
                OnDamage?.Invoke(__instance.pawn, dinfo);
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_VerbCast
    {
        public static void Postfix(Verb __instance, LocalTargetInfo castTarg, bool __result)
        {
            if (CombatRecorder.Active && __result && __instance?.CasterPawn != null)
                OnVerbCast?.Invoke(__instance.CasterPawn, __instance, castTarg);
        }
    }

    /// <summary>
    /// Ultrafast runs several ticks per rendered frame, which would merge video frame requests.
    /// Hold the game tick while a requested frame has not been captured yet so every interval yields exactly one frame.
    /// </summary>
    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
    public static class Patch_HoldForVideoFrame
    {
        public static bool Prefix() => !CombatRecorder.HoldForVideoFrame;
    }

    [HarmonyPatch(typeof(Log), nameof(Log.Error), new[] { typeof(string) })]
    public static class Patch_LogError
    {
        public static void Prefix(string text)
        {
            if (CombatRecorder.Active && text != null && text.Contains("jobs in one tick"))
                JobLoopErrors++;
        }
    }
}

public sealed class CombatRecorder : GameComponent
{
    public static bool Active { get; private set; }
    public static bool HoldForVideoFrame { get; private set; }

    private static bool loadIssued;
    private bool issuer, started, raided, complete;
    private int loadedTick = -1, raidTick = -1, endTick = -1, durationTicks = 3600;
    private string outDir, mode = "marine", saveName;
    private TimeSpeed targetSpeed = TimeSpeed.Fast;
    private bool enableOverlay = true, followCamera = true, captureFrames = true, pendingVideoFrame;
    private int frameIndex;
    private int captureWidth = 1920, captureHeight = 1080, frameInterval = 5;
    private float captureZoom = 24f;
    private string framesDir;
    private RenderTexture captureRt;
    private Texture2D captureTex;
    private readonly Stopwatch wallClock = new Stopwatch();

    private Map map;
    private Faction raidFaction;
    private readonly List<Pawn> raiders = new List<Pawn>();
    private readonly List<Pawn> colonists = new List<Pawn>();
    private readonly List<RaidForce> forces = new List<RaidForce>();
    private readonly HashSet<int> raiderIds = new HashSet<int>();
    private readonly HashSet<int> colonistIds = new HashSet<int>();

    private StreamWriter framesWriter;
    private StreamWriter eventsWriter;

    // Anomaly & state trackers
    private sealed class PawnState
    {
        public Pawn pawn;
        public IntVec3 lastCell = IntVec3.Invalid;
        public int stillSince = -1;
        public float stillCoverSum;
        public int stillSamples;
        public int lastShotTick = -99999;
        public int lastHitTick = -99999;
        public bool hitReacted;
        public RaidOrder lastOrder;
        public IntVec3 lastOrderFocus = IntVec3.Invalid;
        public bool lastFunnelHold, lastBreacherHold;
        public bool dead, downed;
        public readonly Queue<int> recentJobTicks = new Queue<int>();
        public int lastThrashFlagTick = -99999;
        public int lastStragglerFlagTick = -99999;
        public int lastWallBashFlagTick = -99999;
        public bool inFunnelFlagged;
    }

    private readonly Dictionary<int, PawnState> states = new Dictionary<int, PawnState>();
    private readonly Dictionary<RaidUnit, string> lastDecision = new Dictionary<RaidUnit, string>();
    private readonly Dictionary<RaidUnit, StackUpStage> lastStackStage = new Dictionary<RaidUnit, StackUpStage>();
    private readonly List<string> anomalies = new List<string>();
    private int breachToolStarts, meleeWallStarts, mineWallStarts, stackForming, stackPrep, stackExecute, stackBreached, reflexCount, ordnanceCount, totalHits, raiderDowns, raiderDeaths, colonistDowns, colonistDeaths;
    private IntVec3 lastCamFocus = IntVec3.Invalid;

    public CombatRecorder(Game game) { }

    private static GameComponent_RaidForces Registry => GameComponent_RaidForces.Instance;
    private double WallSec => wallClock.IsRunning ? wallClock.Elapsed.TotalSeconds : 0.0;

    private static string FmtTime(double sec)
    {
        int total = Math.Max(0, (int)Math.Floor(sec));
        return $"{total / 60:00}:{total % 60:00}";
    }

    private static string Esc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
    }

    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public override void GameComponentUpdate()
    {
        if (complete || !CombatRecorderBoot.Enabled || !GenCommandLine.TryGetCommandLineArg("hdRaidRecord", out outDir)) return;

        if (!loadIssued)
        {
            if (Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting) return;
            loadIssued = true;
            Directory.CreateDirectory(outDir);
            if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordSave", out saveName) && !string.IsNullOrEmpty(saveName))
            {
                issuer = true;
                GameDataSaveLoader.LoadGame(saveName);
                return;
            }
        }

        if (issuer || !started) return;

        // Close force-pausing windows (letter dialogs etc.) and keep target speed running.
        var pausers = Find.WindowStack.Windows.Where(w => w.forcePause).ToList();
        for (int i = 0; i < pausers.Count; i++) pausers[i].Close(false);
        if (Find.TickManager.CurTimeSpeed != targetSpeed)
            Find.TickManager.CurTimeSpeed = targetSpeed;

        // Capture AFTER Map.MapUpdate() has submitted pawn, building, and debug overlay meshes.
        if (pendingVideoFrame && captureFrames && Active)
        {
            pendingVideoFrame = false;
            CaptureVideoFrame();
        }
        HoldForVideoFrame = false;
    }

    public override void GameComponentTick()
    {
        if (complete || issuer || !loadIssued || !CombatRecorderBoot.Enabled || !GenCommandLine.TryGetCommandLineArg("hdRaidRecord", out outDir)) return;

        int tick = GenTicks.TicksGame;
        if (!started)
        {
            map = Find.CurrentMap;
            if (map == null) return;
            ParseArgs();
            started = true;
            loadedTick = tick;
            DebugSettings.enableStoryteller = false;
            if (enableOverlay)
            {
                Prefs.DevMode = true;
                TacticalPlanOverlaySettings.drawTacticalPlanNodes = true;
            }
            Find.TickManager.CurTimeSpeed = targetSpeed;
            return;
        }

        if (!raided)
        {
            if (tick - loadedTick < 30) return;
            raided = true;
            BeginCapture(tick);
            return;
        }

        if (tick % 10 == 0) SampleFrame(tick);
        // Video cadence is decoupled from the JSONL sample cadence so the video stays smooth while logs stay compact.
        bool videoTick = captureFrames && tick % frameInterval == 0;
        TrackUnitsAndAnomalies(tick);
        if (followCamera && tick % 20 == 0) UpdateCamera();

        if (tick >= endTick) { Finish(tick); return; }
        if (videoTick)
        {
            pendingVideoFrame = true;
            HoldForVideoFrame = true;
        }
    }

    private void ParseArgs()
    {
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordSave", out string sv) && !string.IsNullOrEmpty(sv))
            saveName = sv;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordMode", out string m) && !string.IsNullOrEmpty(m))
            mode = m.ToLowerInvariant();
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordTicks", out string ts) && int.TryParse(ts, out int t) && t > 0)
            durationTicks = t;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordSpeed", out string sp) && Enum.TryParse(sp, true, out TimeSpeed parsed))
            targetSpeed = parsed;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordOverlay", out string ov) && bool.TryParse(ov, out bool bov))
            enableOverlay = bov;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordFollow", out string fl) && bool.TryParse(fl, out bool bfl))
            followCamera = bfl;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordFrames", out string cf) && bool.TryParse(cf, out bool bcf))
            captureFrames = bcf;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordWidth", out string ws) && int.TryParse(ws, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w > 0)
            captureWidth = w;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordHeight", out string hs) && int.TryParse(hs, NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) && h > 0)
            captureHeight = h;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordFrameInterval", out string fis) && int.TryParse(fis, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fi))
            frameInterval = Math.Max(1, fi);
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordZoom", out string zs) && float.TryParse(zs, NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && z > 0f)
            captureZoom = z;
    }

    private Faction EnsureHostile(string defName)
    {
        FactionDef def = DefDatabase<FactionDef>.GetNamed(defName);
        Faction f = Find.FactionManager.FirstFactionOfDef(def);
        if (f == null)
        {
            f = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
            Find.FactionManager.Add(f);
        }
        if (!f.HostileTo(Faction.OfPlayer))
        {
            f.TryAffectGoodwillWith(Faction.OfPlayer, -200, false, false);
            f.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false);
        }
        return f;
    }

    private void BeginCapture(int tick)
    {
        bool marine = mode == "marine";
        raidFaction = EnsureHostile(marine ? "HD_HelodCivilHighFaction" : "HD_HelodCivilLowFaction");
        float points = marine ? 2200f : 1500f;
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordPoints", out string ps) && float.TryParse(ps, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPts))
            points = parsedPts;

        colonists.AddRange(map.mapPawns.FreeColonistsSpawned);
        foreach (Pawn c in colonists) colonistIds.Add(c.thingIDNumber);

        var parms = new IncidentParms
        {
            target = map,
            faction = raidFaction,
            points = points,
            forced = true,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn
        };
        IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);

        raidTick = tick;
        endTick = tick + durationTicks;
        raiders.AddRange(map.mapPawns.SpawnedPawnsInFaction(raidFaction).Where(p => p.RaceProps.Humanlike));
        foreach (Pawn r in raiders)
        {
            raiderIds.Add(r.thingIDNumber);
            states[r.thingIDNumber] = new PawnState { pawn = r, lastCell = r.Position, stillSince = tick };
        }
        if (Registry != null)
            forces.AddRange(Registry.Forces.Where(f => f.faction == raidFaction && f.createdTick >= loadedTick));

        WriteMapJson();
        if (captureFrames)
        {
            framesDir = Path.Combine(outDir, "frames");
            Directory.CreateDirectory(framesDir);
            captureRt = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32);
            captureTex = new Texture2D(captureWidth, captureHeight, TextureFormat.RGB24, false);
        }
        framesWriter = new StreamWriter(Path.Combine(outDir, "frames.jsonl"), false, Encoding.UTF8) { AutoFlush = false };
        eventsWriter = new StreamWriter(Path.Combine(outDir, "events.jsonl"), false, Encoding.UTF8) { AutoFlush = true };

        CombatRecorderPatches.JobLoopErrors = 0;
        CombatRecorderPatches.OnJobStart = HandleJobStart;
        CombatRecorderPatches.OnDamage = HandleDamage;
        CombatRecorderPatches.OnVerbCast = HandleVerbCast;
        Active = true;
        wallClock.Restart();

        UpdateCamera();
        // Signal external video recorder to start capturing right now.
        File.WriteAllText(Path.Combine(outDir, "ready.txt"), $"RAID_READY tick={tick} mode={mode} raiders={raiders.Count} wallUtc={DateTime.UtcNow:o}\n");
        WriteEvent(tick, "RaidStart", $"\"mode\":\"{Esc(mode)}\",\"raiders\":{raiders.Count},\"colonists\":{colonists.Count},\"points\":{Num(points)}");
        SampleFrame(tick);
    }

    private void WriteMapJson()
    {
        var walls = new List<IntVec3>();
        var doors = new List<IntVec3>();
        var turrets = new List<IntVec3>();
        var cover = new List<IntVec3>();
        foreach (Building b in map.listerBuildings.allBuildingsColonist)
        {
            if (b is Building_Door) doors.Add(b.Position);
            else if (b is Building_Turret) turrets.Add(b.Position);
            else if (b.def.IsWall || b.def.passability == Traversability.Impassable) walls.Add(b.Position);
            else if (b.def.fillPercent >= 0.35f) cover.Add(b.Position);
        }
        var sb = new StringBuilder(16384);
        sb.Append($"{{\"width\":{map.Size.x},\"height\":{map.Size.z},\"mode\":\"{Esc(mode)}\",\"raidTick\":{raidTick},\"durationTicks\":{durationTicks},");
        AppendCells(sb, "walls", walls); sb.Append(',');
        AppendCells(sb, "doors", doors); sb.Append(',');
        AppendCells(sb, "turrets", turrets); sb.Append(',');
        AppendCells(sb, "cover", cover);
        sb.Append('}');
        File.WriteAllText(Path.Combine(outDir, "map.json"), sb.ToString(), Encoding.UTF8);
    }

    private static void AppendCells(StringBuilder sb, string key, List<IntVec3> cells)
    {
        sb.Append('"').Append(key).Append("\":[");
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('[').Append(cells[i].x).Append(',').Append(cells[i].z).Append(']');
        }
        sb.Append(']');
    }

    private void WriteEvent(int tick, string kind, string extraJson)
    {
        if (eventsWriter == null) return;
        eventsWriter.WriteLine($"{{\"tick\":{tick},\"rel\":{tick - raidTick},\"t\":{Num(WallSec)},\"type\":\"{kind}\",{extraJson}}}");
    }

    private void HandleJobStart(Pawn pawn, Job oldJob, Job newJob)
    {
        if (!raiderIds.Contains(pawn.thingIDNumber)) return;
        int tick = GenTicks.TicksGame;
        string defName = newJob.def?.defName ?? "-";
        string oldName = oldJob?.def?.defName ?? "-";
        string targetName = newJob.targetA.Thing?.def?.defName ?? (newJob.targetA.IsValid ? $"{newJob.targetA.Cell.x},{newJob.targetA.Cell.z}" : "-");
        string giver = newJob.jobGiver?.GetType().Name ?? "-";
        RaidMember m = Registry?.MemberOf(pawn);
        string order = m == null ? "-" : m.order.ToString();

        if (defName == CompSledgehammerBreach.JobDefName) breachToolStarts++;
        if (defName == InventoryGrenadeUtility.ThrowJobName) ordnanceCount++;
        if ((defName == "AttackMelee" || defName == "Mine") && newJob.targetA.Thing is Building b && (b.def.IsWall || b is Building_Door))
        {
            if (defName == "AttackMelee") meleeWallStarts++; else mineWallStarts++;
            if (m != null && states.TryGetValue(pawn.thingIDNumber, out PawnState ps) && tick - ps.lastWallBashFlagTick >= 180)
            {
                RaidUnit sq = RaidSquadBrain.SquadOf(m);
                bool hasBreacher = sq.AllMembers.Any(x => x.pawn != null && !x.pawn.Dead && !x.pawn.Downed && CompSledgehammerBreach.WornBy(x.pawn) != null);
                if (hasBreacher && (!sq.HasActiveStackUp || sq.StackUp.stage != StackUpStage.Prep))
                {
                    ps.lastWallBashFlagTick = tick;
                    anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Non-tool wall bash**: `{pawn.LabelShort}` ({m.Role.defName}) started `{defName}` on `{b.def.defName}`@{b.Position} while squad has a live breacher (order={order}, stack={sq.StackUp.stage})");
                }
            }
        }

        // Detect job thrashing (>=4 job starts within 120 ticks)
        if (states.TryGetValue(pawn.thingIDNumber, out PawnState st))
        {
            st.recentJobTicks.Enqueue(tick);
            while (st.recentJobTicks.Count > 0 && tick - st.recentJobTicks.Peek() > 120) st.recentJobTicks.Dequeue();
            if (st.recentJobTicks.Count >= 5 && tick - st.lastThrashFlagTick >= 180)
            {
                st.lastThrashFlagTick = tick;
                anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Job thrashing**: `{pawn.LabelShort}` started {st.recentJobTicks.Count} jobs in 120t (latest: `{oldName}` -> `{defName}`, order={order})");
            }
        }

        WriteEvent(tick, "Job", $"\"id\":{pawn.thingIDNumber},\"pawn\":\"{Esc(pawn.LabelShort)}\",\"old\":\"{Esc(oldName)}\",\"job\":\"{Esc(defName)}\",\"target\":\"{Esc(targetName)}\",\"giver\":\"{Esc(giver)}\",\"order\":\"{Esc(order)}\",\"x\":{pawn.Position.x},\"z\":{pawn.Position.z}");
    }

    private void HandleDamage(Pawn victim, DamageInfo dinfo)
    {
        if (!raiderIds.Contains(victim.thingIDNumber) && !colonistIds.Contains(victim.thingIDNumber)) return;
        int tick = GenTicks.TicksGame;
        totalHits++;
        float cov = victim.Spawned ? CoverUtility.TotalSurroundingCoverScore(victim.Position, map) : 0f;
        float dist = dinfo.Instigator != null && dinfo.Instigator.Spawned && victim.Spawned ? victim.Position.DistanceTo(dinfo.Instigator.Position) : -1f;
        if (states.TryGetValue(victim.thingIDNumber, out PawnState st))
        {
            st.lastHitTick = tick;
            st.hitReacted = false;
        }
        WriteEvent(tick, "Hit", $"\"victim\":\"{Esc(victim.LabelShort)}\",\"isRaider\":{(raiderIds.Contains(victim.thingIDNumber) ? "true" : "false")},\"instigator\":\"{Esc(dinfo.Instigator?.LabelShort ?? "-")}\",\"dmg\":{Num(dinfo.Amount)},\"cover\":{Num(cov)},\"dist\":{Num(dist)},\"x\":{victim.PositionHeld.x},\"z\":{victim.PositionHeld.z}");
    }

    private void HandleVerbCast(Pawn caster, Verb verb, LocalTargetInfo target)
    {
        if (!raiderIds.Contains(caster.thingIDNumber)) return;
        int tick = GenTicks.TicksGame;
        if (states.TryGetValue(caster.thingIDNumber, out PawnState st))
        {
            st.lastShotTick = tick;
            st.hitReacted = true;
        }
        WriteEvent(tick, "Shot", $"\"id\":{caster.thingIDNumber},\"pawn\":\"{Esc(caster.LabelShort)}\",\"verb\":\"{Esc(verb.GetType().Name)}\",\"tx\":{target.Cell.x},\"tz\":{target.Cell.z}");
    }

    private void SampleFrame(int tick)
    {
        if (framesWriter == null) return;
        MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
        var sb = new StringBuilder(4096);
        sb.Append($"{{\"tick\":{tick},\"rel\":{tick - raidTick},\"t\":{Num(WallSec)},\"raiders\":[");
        for (int i = 0; i < raiders.Count; i++)
        {
            if (i > 0) sb.Append(',');
            Pawn p = raiders[i];
            RaidMember m = Registry?.MemberOf(p);
            bool alive = p.Spawned && !p.Dead;
            float cov = alive ? CoverUtility.TotalSurroundingCoverScore(p.Position, map) : 0f;
            float supp = alive ? SuppressionService.Level(p) : 0f;
            bool inFunnel = alive && danger != null && danger.InFunnel(raidFaction, p.Position);
            bool moving = alive && p.pather?.Moving == true;
            IntVec3 dest = moving ? p.pather.Destination.Cell : IntVec3.Invalid;
            string stance = alive && p.stances?.curStance != null ? p.stances.curStance.GetType().Name : "-";
            sb.Append($"{{\"id\":{p.thingIDNumber},\"n\":\"{Esc(p.LabelShort)}\",\"r\":\"{Esc(m?.Role.defName ?? "-")}\",\"sq\":{(m != null ? RaidSquadBrain.SquadOf(m).number : -1)},\"tm\":{(m != null && m.unit.def.echelon == Echelon.Team ? m.unit.number : -1)},\"x\":{p.PositionHeld.x},\"z\":{p.PositionHeld.z},\"alive\":{(alive ? "true" : "false")},\"down\":{(p.Downed ? "true" : "false")},\"ord\":\"{(m != null ? m.order.ToString() : "-")}\",\"fx\":{(m != null && m.orderFocus.IsValid ? m.orderFocus.x : -1)},\"fz\":{(m != null && m.orderFocus.IsValid ? m.orderFocus.z : -1)},\"job\":\"{Esc(p.CurJobDef?.defName ?? "-")}\",\"mv\":{(moving ? "true" : "false")},\"dx\":{(dest.IsValid ? dest.x : -1)},\"dz\":{(dest.IsValid ? dest.z : -1)},\"cov\":{Num(cov)},\"sup\":{Num(supp)},\"fun\":{(inFunnel ? "true" : "false")},\"st\":\"{Esc(stance)}\"}}");
        }
        sb.Append("],\"colonists\":[");
        for (int i = 0; i < colonists.Count; i++)
        {
            if (i > 0) sb.Append(',');
            Pawn c = colonists[i];
            bool alive = c.Spawned && !c.Dead;
            sb.Append($"{{\"id\":{c.thingIDNumber},\"n\":\"{Esc(c.LabelShort)}\",\"x\":{c.PositionHeld.x},\"z\":{c.PositionHeld.z},\"alive\":{(alive ? "true" : "false")},\"down\":{(c.Downed ? "true" : "false")},\"job\":\"{Esc(c.CurJobDef?.defName ?? "-")}\"}}");
        }
        sb.Append("],\"stackUps\":[");
        bool firstStack = true;
        foreach (RaidForce f in forces)
            foreach (RaidUnit u in f.Units)
            {
                if (!u.HasActiveStackUp) continue;
                if (!firstStack) sb.Append(',');
                firstStack = false;
                StackUpState su = u.StackUp;
                sb.Append($"{{\"sq\":{u.number},\"st\":\"{su.stage}\",\"bx\":{su.breachCell.x},\"bz\":{su.breachCell.z},\"slots\":[");
                for (int s = 0; s < su.slots.Count; s++)
                {
                    if (s > 0) sb.Append(',');
                    sb.Append('[').Append(su.slots[s].x).Append(',').Append(su.slots[s].z).Append(']');
                }
                sb.Append("]}");
            }
        sb.Append("]}");
        framesWriter.WriteLine(sb.ToString());
    }

    private void CaptureVideoFrame()
    {
        try
        {
            Camera cam = Find.Camera;
            if (cam == null || captureRt == null || captureTex == null) return;
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = captureRt;
            cam.Render();
            RenderTexture.active = captureRt;
            captureTex.ReadPixels(new Rect(0f, 0f, captureRt.width, captureRt.height), 0, 0, false);
            captureTex.Apply(false, false);
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            byte[] png = captureTex.EncodeToPNG();
            if (png != null && png.Length > 0)
            {
                File.WriteAllBytes(Path.Combine(framesDir, $"f_{frameIndex:00000}.png"), png);
                frameIndex++;
            }
        }
        catch { }
    }

    private void TrackUnitsAndAnomalies(int tick)
    {
        MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);

        // Unit decisions & StackUp transitions
        foreach (RaidForce f in forces)
            foreach (RaidUnit u in f.Units)
            {
                string dec = u.lastDecision ?? "";
                if (!lastDecision.TryGetValue(u, out string prev) || prev != dec)
                {
                    lastDecision[u] = dec;
                    if (!string.IsNullOrEmpty(dec))
                    {
                        if (dec.StartsWith("Reflex:")) reflexCount++;
                        WriteEvent(tick, "Decision", $"\"unit\":\"{Esc(u.def.defName)}#{u.number}\",\"decision\":\"{Esc(dec)}\"");
                    }
                }
                StackUpStage stg = u.HasActiveStackUp ? u.StackUp.stage : StackUpStage.None;
                if (!lastStackStage.TryGetValue(u, out StackUpStage prevStg) || prevStg != stg)
                {
                    lastStackStage[u] = stg;
                    if (stg == StackUpStage.Forming) stackForming++;
                    else if (stg == StackUpStage.Prep) stackPrep++;
                    else if (stg == StackUpStage.Execute) stackExecute++;
                    if (dec == "StackUp:Breached") stackBreached++;
                    WriteEvent(tick, "StackUp", $"\"unit\":\"{Esc(u.def.defName)}#{u.number}\",\"stage\":\"{stg}\",\"bx\":{(u.HasActiveStackUp ? u.StackUp.breachCell.x : -1)},\"bz\":{(u.HasActiveStackUp ? u.StackUp.breachCell.z : -1)},\"decision\":\"{Esc(dec)}\"");
                }
            }

        // Per-raider order changes & anomaly tracking
        foreach (PawnState st in states.Values)
        {
            Pawn p = st.pawn;
            if (p.Dead || p.Destroyed)
            {
                if (!st.dead) { st.dead = true; raiderDeaths++; WriteEvent(tick, "Dead", $"\"pawn\":\"{Esc(p.LabelShort)}\",\"isRaider\":true"); }
                continue;
            }
            if (p.Downed)
            {
                if (!st.downed) { st.downed = true; raiderDowns++; WriteEvent(tick, "Down", $"\"pawn\":\"{Esc(p.LabelShort)}\",\"isRaider\":true"); }
                continue;
            }
            if (!p.Spawned) continue;

            RaidMember m = Registry?.MemberOf(p);
            if (m != null && (m.order != st.lastOrder || m.orderFocus != st.lastOrderFocus || m.funnelHold != st.lastFunnelHold || m.breacherHold != st.lastBreacherHold))
            {
                WriteEvent(tick, "Order", $"\"id\":{p.thingIDNumber},\"pawn\":\"{Esc(p.LabelShort)}\",\"old\":\"{st.lastOrder}\",\"order\":\"{m.order}\",\"fx\":{m.orderFocus.x},\"fz\":{m.orderFocus.z},\"fh\":{(m.funnelHold ? "true" : "false")},\"bh\":{(m.breacherHold ? "true" : "false")}");
                st.lastOrder = m.order;
                st.lastOrderFocus = m.orderFocus;
                st.lastFunnelHold = m.funnelHold;
                st.lastBreacherHold = m.breacherHold;
            }

            // Movement / exposed stationary streak
            if (p.Position != st.lastCell)
            {
                if (st.stillSince >= 0 && tick - st.stillSince >= 150 && st.stillSamples > 0)
                {
                    float avgCov = st.stillCoverSum / st.stillSamples;
                    bool fired = st.lastShotTick >= st.stillSince;
                    if (avgCov < 0.25f && !fired)
                        anomalies.Add($"- **[{FmtTime(WallSec)} | t+{st.stillSince - raidTick}..{tick - raidTick}] Exposed stationary ({tick - st.stillSince}t)**: `{p.LabelShort}` stood in open (avgCover={avgCov:0.00}) at {st.lastCell} without firing (order={m?.order}, job={p.CurJobDef?.defName})");
                }
                st.lastCell = p.Position;
                st.stillSince = tick;
                st.stillCoverSum = 0f;
                st.stillSamples = 0;
                st.hitReacted = true;
            }
            else if (tick % 10 == 0)
            {
                st.stillCoverSum += CoverUtility.TotalSurroundingCoverScore(p.Position, map);
                st.stillSamples++;
            }

            // Funnel entry anomaly
            bool inFunnel = danger != null && danger.InFunnel(raidFaction, p.Position);
            if (inFunnel && !st.inFunnelFlagged)
            {
                st.inFunnelFlagged = true;
                anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Funnel entry**: `{p.LabelShort}` entered marked funnel at {p.Position} (order={m?.order}, job={p.CurJobDef?.defName})");
            }
            else if (!inFunnel) st.inFunnelFlagged = false;
        }

        // Colonist casualties
        foreach (Pawn c in colonists)
        {
            if (c.Dead && colonistIds.Remove(c.thingIDNumber)) { colonistDeaths++; WriteEvent(tick, "Dead", $"\"pawn\":\"{Esc(c.LabelShort)}\",\"isRaider\":false"); }
            else if (c.Downed && c.Spawned && tick % 30 == 0) { /* tracked in frames */ }
        }
    }

    private void UpdateCamera()
    {
        // Focus on the active fighting / lead squad centroid so the video always shows the action!
        List<Pawn> active = null;
        foreach (RaidForce f in forces)
            foreach (RaidUnit u in f.Units)
            {
                if (u.def.echelon != Echelon.Squad) continue;
                if (u.HasActiveStackUp || u.InContact(GenTicks.TicksGame))
                {
                    var present = u.AllMembers.Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed).Select(m => m.pawn).ToList();
                    if (present.Count > 0) { active = present; break; }
                }
            }
        if (active == null)
            active = raiders.Where(p => p.Spawned && !p.Dead && !p.Downed).ToList();
        if (active.Count == 0) return;

        int sx = 0, sz = 0;
        for (int i = 0; i < active.Count; i++) { sx += active[i].Position.x; sz += active[i].Position.z; }
        var center = new IntVec3(sx / active.Count, 0, sz / active.Count);
        if (!lastCamFocus.IsValid || center.DistanceTo(lastCamFocus) >= 2.5f)
        {
            lastCamFocus = center;
            Find.CameraDriver?.SetRootPosAndSize(center.ToVector3Shifted(), captureZoom);
        }
    }

    private void Finish(int tick)
    {
        complete = true;
        Active = false;
        HoldForVideoFrame = false;
        CombatRecorderPatches.OnJobStart = null;
        CombatRecorderPatches.OnDamage = null;
        CombatRecorderPatches.OnVerbCast = null;

        SampleFrame(tick);
        WriteEvent(tick, "RaidEnd", $"\"raiderDowns\":{raiderDowns},\"raiderDeaths\":{raiderDeaths},\"colonistDeaths\":{colonistDeaths}");
        framesWriter?.Flush(); framesWriter?.Dispose(); framesWriter = null;
        eventsWriter?.Flush(); eventsWriter?.Dispose(); eventsWriter = null;
        if (captureRt != null) { captureRt.Release(); captureRt = null; }
        captureTex = null;

        colonistDowns = colonists.Count(c => c.Downed && !c.Dead);
        var sb = new StringBuilder();
        sb.AppendLine($"# Combat Capture Report (`{mode}` | {durationTicks} ticks | {WallSec:0.1}s video)");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine($"- **Mode / Save**: `{mode}` / `{saveName ?? "quicktest"}` (speed: `{targetSpeed}`, overlay: `{enableOverlay}`)");
        sb.AppendLine(captureFrames
            ? $"- **Video**: {captureWidth}x{captureHeight}, every {frameInterval}t, zoom {Num(captureZoom)} ({frameIndex} frames)"
            : "- **Video**: disabled");
        sb.AppendLine($"- **Raiders**: {raiders.Count} spawned, {raiderDowns} downed, {raiderDeaths} killed");
        sb.AppendLine($"- **Colonists**: {colonists.Count} spawned, {colonistDowns} downed, {colonistDeaths} killed");
        sb.AppendLine($"- **Breach & Stack-Up**: `HD_SledgehammerBreach` starts = **{breachToolStarts}**, `AttackMelee` wall = {meleeWallStarts}, `Mine` wall = {mineWallStarts} | StackUp Forming={stackForming}, Prep={stackPrep}, Execute={stackExecute}, Breached={stackBreached}");
        sb.AppendLine($"- **Reflexes & Ordnance**: Reflex decisions = **{reflexCount}**, Grenade throws = **{ordnanceCount}**, Total hits = {totalHits}, Job-loop errors = **{CombatRecorderPatches.JobLoopErrors}**");
        sb.AppendLine();
        sb.AppendLine($"## Detected Anomalies ({anomalies.Count})");
        if (anomalies.Count == 0) sb.AppendLine("- None detected.");
        else foreach (string a in anomalies.Take(80)) sb.AppendLine(a);

        File.WriteAllText(Path.Combine(outDir, "report.md"), sb.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "complete.txt"), "COMPLETE\n");
        Waylith.EngineApplication.Instance.Quit(0);
    }
}
