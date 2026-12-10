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
    private string outDir, mode = "marine", saveName, scenario = "default";
    // Step 22: the raid strategy, -hdRaidRecordStrategy=ImmediateAttack|ImmediateAttackSappers|ImmediateAttackBreaching.
    private string strategyName = "ImmediateAttack", strategyUsed = "none", lordToil = "none";
    // Scenario setup notes for report.md, the chosen raid entry cell and the colonists' skirmish cells.
    private readonly List<string> scenarioNotes = new List<string>();
    private IntVec3 spawnCell = IntVec3.Invalid;
    private readonly List<IntVec3> skirmishCells = new List<IntVec3>();
    public const float TrapClearance = 25f, SkirmishMin = 26f, SkirmishMax = 30f, SkirmishSpacing = 3f, SkirmishCoverRadius = 5f, EncounterMinColonyDist = 50f;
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
        // Step 19: positions at the last two 50-tick marks, for sharp reversals.
        public IntVec3 mark0 = IntVec3.Invalid, mark1 = IntVec3.Invalid;
        public int lastUTurnTick = -99999;
    }

    // Step 19: squad cohesion (spread), reversals and squads splitting over several walls.
    public const int UTurnWindowTicks = 50, UTurnDedupTicks = 120, WallSplitCheckTicks = 30, WallSplitDedupTicks = 300;
    public const float UTurnMinLeg = 5f, UTurnMaxDot = -0.5f, WallSplitDistance = 6f;
    private double spreadSum;
    private int spreadSamples, uTurns, wallSplits, approachStacks, approachMarches, peakSpreadTick = -1, peakSpreadSquad = -1;
    private float peakSpread;
    private readonly Dictionary<RaidUnit, int> lastWallSplitTick = new Dictionary<RaidUnit, int>();

    // Step 21: standing raiders sharing one tile, sampled every 10 ticks. A pile on one cell for
    // PileHoldTicks or more counts once as a held pile.
    public const int PileHoldTicks = 60, TileStackDedupTicks = 120;
    private int stationaryStackFrames, peakSameTile, stackedPairs, heldPiles, peakSameTileTick = -1, lastTileStackAnomalyTick = -99999;
    private IntVec3 peakSameTileCell = IntVec3.Invalid;
    private readonly Dictionary<IntVec3, List<Pawn>> tileOccupants = new Dictionary<IntVec3, List<Pawn>>();
    private readonly Dictionary<IntVec3, int> pileSince = new Dictionary<IntVec3, int>();
    private readonly HashSet<IntVec3> pileCounted = new HashSet<IntVec3>();
    private readonly List<IntVec3> pileScratch = new List<IntVec3>();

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
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordScenario", out string sc) && !string.IsNullOrEmpty(sc))
        {
            sc = sc.ToLowerInvariant();
            scenario = sc == "notrap" || sc == "encounter" ? sc : "default";
        }
        if (GenCommandLine.TryGetCommandLineArg("hdRaidRecordStrategy", out string st) && !string.IsNullOrEmpty(st))
            strategyName = st.Equals("ImmediateAttackSappers", StringComparison.OrdinalIgnoreCase) ? "ImmediateAttackSappers"
                : st.Equals("ImmediateAttackBreaching", StringComparison.OrdinalIgnoreCase) ? "ImmediateAttackBreaching" : "ImmediateAttack";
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
            raidStrategy = strategyName == "ImmediateAttack" ? RaidStrategyDefOf.ImmediateAttack
                : DefDatabase<RaidStrategyDef>.GetNamedSilentFail(strategyName) ?? RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn
        };
        if (scenario != "default")
        {
            spawnCell = PickScenarioEdge(scenario == "encounter");
            if (spawnCell.IsValid) parms.spawnCenter = spawnCell;
            else scenarioNotes.Add("- No suitable edge cell found; the raid used the vanilla entry cell.");
        }
        IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        strategyUsed = parms.raidStrategy?.defName ?? "none";
        if (scenario == "encounter" && spawnCell.IsValid) DeploySkirmishLine();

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
        File.WriteAllText(Path.Combine(outDir, "ready.txt"), $"RAID_READY tick={tick} mode={mode} scenario={scenario} raiders={raiders.Count} wallUtc={DateTime.UtcNow:o}\n");
        lordToil = raiders.Select(r => r.GetLord()?.CurLordToil?.GetType().Name).FirstOrDefault(n => n != null) ?? "none";
        WriteEvent(tick, "RaidStart", $"\"mode\":\"{Esc(mode)}\",\"scenario\":\"{Esc(scenario)}\",\"strategy\":\"{Esc(strategyUsed)}\",\"toil\":\"{Esc(lordToil)}\",\"raiders\":{raiders.Count},\"colonists\":{colonists.Count},\"points\":{Num(points)}");
        SampleFrame(tick);
    }

    // ---- Scenarios ----

    private List<IntVec3> TrapCells() =>
        map.listerBuildings.allBuildingsColonist.Where(b => b is Building_Trap).Select(b => b.Position).ToList();

    // The mean position of the player's buildings other than traps (the colonists' when there are none).
    private IntVec3 ColonyCenter()
    {
        List<IntVec3> cells = map.listerBuildings.allBuildingsColonist.Where(b => !(b is Building_Trap)).Select(b => b.Position).ToList();
        if (cells.Count == 0) cells = map.mapPawns.FreeColonistsSpawned.Select(p => p.Position).ToList();
        if (cells.Count == 0) return map.Center;
        long sx = 0, sz = 0;
        foreach (IntVec3 c in cells) { sx += c.x; sz += c.z; }
        return new IntVec3((int)(sx / cells.Count), 0, (int)(sz / cells.Count));
    }

    private static float SegmentDistance(IntVec3 p, IntVec3 a, IntVec3 b)
    {
        double abx = b.x - a.x, abz = b.z - a.z, apx = p.x - a.x, apz = p.z - a.z;
        double len2 = abx * abx + abz * abz;
        double t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, (apx * abx + apz * abz) / len2));
        double dx = apx - abx * t, dz = apz - abz * t;
        return (float)Math.Sqrt(dx * dx + dz * dz);
    }

    private static string EdgeName(IntVec3 c, Map map) =>
        c.z == 0 ? "south" : c.z == map.Size.z - 1 ? "north" : c.x == 0 ? "west" : c.x == map.Size.x - 1 ? "east" : "inner";

    /// <summary>
    /// A standable map-edge cell from which raiders reach the colony (breaking through what they must) with no
    /// player trap within <see cref="TrapClearance"/> cells of the straight approach line. notrap: the one nearest
    /// the colony; encounter: the nearest at least <see cref="EncounterMinColonyDist"/> cells out, so the skirmish
    /// line stands in the open between edge and colony. Without a trap-free line the one farthest from the traps.
    /// </summary>
    private IntVec3 PickScenarioEdge(bool encounter)
    {
        List<IntVec3> traps = TrapCells();
        IntVec3 colony = ColonyCenter();
        IntVec3 target = colony.Standable(map) ? colony : CellFinder.StandableCellNear(colony, map, 12);
        if (!target.IsValid) target = colony;
        int maxX = map.Size.x - 1, maxZ = map.Size.z - 1;
        // The approach line ends at the colony's edge, not its center: traps inside or beside the base itself
        // would otherwise rule out every line. Colony radius = 75th percentile building distance, 8..30 cells.
        List<float> radii = map.listerBuildings.allBuildingsColonist.Where(b => !(b is Building_Trap))
            .Select(b => b.Position.DistanceTo(colony)).OrderBy(d => d).ToList();
        float colonyRadius = radii.Count == 0 ? 8f : Math.Max(8f, Math.Min(30f, radii[(int)(radii.Count * 0.75f)]));
        IntVec3 LineEnd(IntVec3 from)
        {
            double ex = from.x - colony.x, ez = from.z - colony.z, el = Math.Sqrt(ex * ex + ez * ez);
            if (el <= colonyRadius) return colony;
            return new IntVec3((int)Math.Round(colony.x + ex / el * colonyRadius), 0, (int)Math.Round(colony.z + ez / el * colonyRadius));
        }
        var candidates = new List<(IntVec3 cell, float trap, float colony)>();
        for (int i = 2; i < Math.Max(map.Size.x, map.Size.z) - 2; i += 3)
            foreach (IntVec3 c in new[] { new IntVec3(i, 0, 0), new IntVec3(i, 0, maxZ), new IntVec3(0, 0, i), new IntVec3(maxX, 0, i) })
            {
                if (!c.InBounds(map) || !c.Standable(map) || c.Roofed(map) || c.GetTerrain(map).IsWater) continue;
                IntVec3 end = LineEnd(c);
                float trapD = traps.Count == 0 ? float.MaxValue : traps.Min(t => SegmentDistance(t, c, end));
                candidates.Add((c, trapD, c.DistanceTo(colony)));
            }
        IEnumerable<(IntVec3 cell, float trap, float colony)> ordered;
        List<(IntVec3 cell, float trap, float colony)> clean = candidates.Where(c => c.trap >= TrapClearance).ToList();
        // No trap-free line: the clearest one, the nearer of equally clear ones (not a far map corner).
        if (clean.Count == 0) ordered = candidates.OrderByDescending(c => Math.Floor(c.trap / 5f)).ThenBy(c => c.colony);
        else if (!encounter) ordered = clean.OrderBy(c => c.colony);
        else ordered = clean.Where(c => c.colony >= EncounterMinColonyDist).OrderBy(c => c.colony)
            .Concat(clean.Where(c => c.colony < EncounterMinColonyDist).OrderByDescending(c => c.colony));
        var traverse = TraverseParms.For(TraverseMode.PassAllDestroyableThings, Verse.Danger.Deadly);
        foreach (var c in ordered)
        {
            if (!map.reachability.CanReach(c.cell, target, PathEndMode.OnCell, traverse)) continue;
            string trapText = traps.Count == 0 ? "no player traps on the map" : $"nearest of {traps.Count} traps {c.trap:0.0} cells from the approach line";
            scenarioNotes.Add($"- **Raid entry**: {EdgeName(c.cell, map)} edge {c.cell} ({trapText}{(clean.Count == 0 ? "; no trap-free line, farthest chosen" : "")})");
            scenarioNotes.Add($"- **Colony center**: {colony} (radius {colonyRadius:0.0}; approach line measured to {LineEnd(c.cell)}), {c.colony:0.0} cells from the entry; reachable (breaking through) to {target}");
            if (traps.Count > 0)
                scenarioNotes.Add($"- **Traps**: mean {new IntVec3((int)traps.Average(t => t.x), 0, (int)traps.Average(t => t.z))}, x {traps.Min(t => t.x)}..{traps.Max(t => t.x)}, z {traps.Min(t => t.z)}..{traps.Max(t => t.z)}");
            return c.cell;
        }
        return IntVec3.Invalid;
    }

    /// <summary>
    /// encounter: the colonists able to fight, armed ones first, drafted on a skirmish line across the approach
    /// <see cref="SkirmishMin"/>–<see cref="SkirmishMax"/> cells in from the raid's entry, each on the best-covered
    /// free cell within <see cref="SkirmishCoverRadius"/> of its slot, slots <see cref="SkirmishSpacing"/> apart.
    /// </summary>
    private void DeploySkirmishLine()
    {
        IntVec3 colony = ColonyCenter();
        double dx = colony.x - spawnCell.x, dz = colony.z - spawnCell.z, len = Math.Sqrt(dx * dx + dz * dz);
        if (len < 1) { scenarioNotes.Add("- Skirmish line skipped: entry at the colony center."); return; }
        dx /= len; dz /= len;
        double along = Math.Min(len * 0.6, (SkirmishMin + SkirmishMax) / 2);
        var line = new IntVec3((int)Math.Round(spawnCell.x + dx * along), 0, (int)Math.Round(spawnCell.z + dz * along));
        List<Pawn> fighters = map.mapPawns.FreeColonistsSpawned
            .Where(c => !c.Downed && !c.WorkTagIsDisabled(WorkTags.Violent) && c.drafter != null)
            .OrderByDescending(c => c.equipment?.Primary != null && c.equipment.Primary.def.IsRangedWeapon).ToList();
        var used = new HashSet<IntVec3>();
        for (int i = 0; i < fighters.Count; i++)
        {
            // Slots 0, +1, -1, +2, -2 ... across the approach.
            int k = (i + 1) / 2 * (i % 2 == 1 ? 1 : -1);
            var slot = new IntVec3((int)Math.Round(line.x - dz * k * SkirmishSpacing), 0, (int)Math.Round(line.z + dx * k * SkirmishSpacing));
            slot = slot.ClampInsideMap(map);
            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MinValue;
            int cells = GenRadial.NumCellsInRadius(SkirmishCoverRadius);
            for (int r = 0; r < cells; r++)
            {
                IntVec3 c = slot + GenRadial.RadialPattern[r];
                if (!c.InBounds(map) || !c.Standable(map) || used.Contains(c) || c.GetFirstPawn(map) != null) continue;
                float score = CoverUtility.TotalSurroundingCoverScore(c, map) - 0.03f * c.DistanceTo(slot);
                if (score > bestScore) { bestScore = score; best = c; }
            }
            if (!best.IsValid) best = CellFinder.StandableCellNear(slot, map, 8);
            if (!best.IsValid) continue;
            used.Add(best);
            Pawn p = fighters[i];
            p.jobs.StopAll();
            p.Position = best;
            p.Notify_Teleported();
            p.drafter.Drafted = true;
            p.drafter.FireAtWill = true;
            skirmishCells.Add(best);
            scenarioNotes.Add($"- **Skirmish**: `{p.LabelShort}` ({p.equipment?.Primary?.def.defName ?? "unarmed"}) at {best}, {best.DistanceTo(spawnCell):0.0} cells from the entry, cover {CoverUtility.TotalSurroundingCoverScore(best, map):0.00}");
        }
        if (fighters.Count == 0) scenarioNotes.Add("- Skirmish line skipped: no colonist able to fight.");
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
        sb.Append($"{{\"width\":{map.Size.x},\"height\":{map.Size.z},\"mode\":\"{Esc(mode)}\",\"scenario\":\"{Esc(scenario)}\",\"raidTick\":{raidTick},\"durationTicks\":{durationTicks},");
        sb.Append($"\"spawn\":{(spawnCell.IsValid ? $"[{spawnCell.x},{spawnCell.z}]" : "null")},");
        AppendCells(sb, "traps", TrapCells()); sb.Append(',');
        AppendCells(sb, "skirmish", skirmishCells); sb.Append(',');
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

        // Detect job thrashing (>=6 job starts within 120 ticks). Wait_Combat renewing itself is a hold, not thrashing.
        bool waitRenewal = defName == "Wait_Combat" && oldName == "Wait_Combat";
        if (!waitRenewal && states.TryGetValue(pawn.thingIDNumber, out PawnState st))
        {
            st.recentJobTicks.Enqueue(tick);
            while (st.recentJobTicks.Count > 0 && tick - st.recentJobTicks.Peek() > 120) st.recentJobTicks.Dequeue();
            if (st.recentJobTicks.Count >= 6 && tick - st.lastThrashFlagTick >= 180)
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
                        if (dec.StartsWith("Approach: stack up")) approachStacks++;
                        else if (dec == "Approach: cohesive march") approachMarches++;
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
                    // An operator flying his drone stands at his launch spot by design.
                    if (avgCov < 0.25f && !fired && (m == null || !RaidDrones.IsOperatorPost(m)))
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

            // Sharp reversal: two consecutive 50-tick legs of 5+ cells pointing back on each other.
            if (tick % UTurnWindowTicks == 0)
            {
                IntVec3 now = p.Position;
                if (st.mark0.IsValid && st.mark1.IsValid)
                {
                    float ax = st.mark1.x - st.mark0.x, az = st.mark1.z - st.mark0.z, bx = now.x - st.mark1.x, bz = now.z - st.mark1.z;
                    float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz);
                    if (la >= UTurnMinLeg && lb >= UTurnMinLeg && (ax * bx + az * bz) / (la * lb) < UTurnMaxDot && tick - st.lastUTurnTick >= UTurnDedupTicks)
                    {
                        st.lastUTurnTick = tick;
                        uTurns++;
                        anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Sharp U-turn**: `{p.LabelShort}` #{p.thingIDNumber} {st.mark0} -> {st.mark1} -> {now} (order={m?.order}, job={p.CurJobDef?.defName})");
                        WriteEvent(tick, "UTurn", $"\"id\":{p.thingIDNumber},\"pawn\":\"{Esc(p.LabelShort)}\",\"x\":{now.x},\"z\":{now.z}");
                    }
                }
                st.mark0 = st.mark1;
                st.mark1 = now;
            }
        }

        if (tick % 10 == 0) SampleSpread(tick);
        if (tick % 10 == 0) SampleSameTile(tick);
        if (tick % WallSplitCheckTicks == 0) CheckWallSplits(tick);

        // Colonist casualties
        foreach (Pawn c in colonists)
        {
            if (c.Dead && colonistIds.Remove(c.thingIDNumber)) { colonistDeaths++; WriteEvent(tick, "Dead", $"\"pawn\":\"{Esc(c.LabelShort)}\",\"isRaider\":false"); }
            else if (c.Downed && c.Spawned && tick % 30 == 0) { /* tracked in frames */ }
        }
    }

    private static bool Standing(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

    /// <summary>Per squad: the largest distance between two standing members, drone operators on their post left out.</summary>
    private void SampleSpread(int tick)
    {
        var cells = new List<IntVec3>(16);
        foreach (RaidForce f in forces)
            foreach (RaidUnit u in f.Units)
            {
                if (u.def.echelon != Echelon.Squad) continue;
                cells.Clear();
                foreach (RaidMember m in u.AllMembers)
                    if (Standing(m) && m.pawn.Map == map && !RaidDrones.IsOperatorPost(m)) cells.Add(m.pawn.Position);
                if (cells.Count < 2) continue;
                float max = 0f;
                for (int i = 0; i < cells.Count; i++)
                    for (int j = i + 1; j < cells.Count; j++)
                        max = Math.Max(max, cells[i].DistanceTo(cells[j]));
                spreadSum += max;
                spreadSamples++;
                if (max > peakSpread) { peakSpread = max; peakSpreadTick = tick; peakSpreadSquad = u.number; }
            }
    }

    /// <summary>
    /// Step 21: standing, not moving raiders that share one cell. Counts frames with any such pile, the
    /// most on one cell, pairs, and piles held <see cref="PileHoldTicks"/>+; three on a cell, or two of a
    /// squad that is stacking up, is an anomaly.
    /// </summary>
    private void SampleSameTile(int tick)
    {
        foreach (List<Pawn> list in tileOccupants.Values) list.Clear();
        foreach (Pawn p in raiders)
        {
            if (!p.Spawned || p.Dead || p.Downed || p.Map != map || p.pather?.Moving == true) continue;
            if (!tileOccupants.TryGetValue(p.Position, out List<Pawn> list)) tileOccupants[p.Position] = list = new List<Pawn>(2);
            list.Add(p);
        }
        bool any = false;
        foreach (KeyValuePair<IntVec3, List<Pawn>> kv in tileOccupants)
        {
            int n = kv.Value.Count;
            if (n < 2) continue;
            any = true;
            stackedPairs += n * (n - 1) / 2;
            if (n > peakSameTile) { peakSameTile = n; peakSameTileTick = tick; peakSameTileCell = kv.Key; }
            if (!pileSince.ContainsKey(kv.Key)) pileSince[kv.Key] = tick;
            else if (tick - pileSince[kv.Key] >= PileHoldTicks && pileCounted.Add(kv.Key)) heldPiles++;
            bool stacking = false;
            foreach (Pawn p in kv.Value)
            {
                RaidMember m = Registry?.MemberOf(p);
                if (m != null && RaidSquadBrain.SquadOf(m).HasActiveStackUp) stacking = true;
            }
            if ((n >= 3 || stacking) && tick - lastTileStackAnomalyTick >= TileStackDedupTicks)
            {
                lastTileStackAnomalyTick = tick;
                string who = string.Join(", ", kv.Value.Select(p => $"`{p.LabelShort}` #{p.thingIDNumber} ({Registry?.MemberOf(p)?.order}, {p.CurJobDef?.defName})"));
                anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Same-tile stack ({n}{(stacking ? ", stack-up" : "")})**: {who} at {kv.Key}");
                WriteEvent(tick, "SameTile", $"\"x\":{kv.Key.x},\"z\":{kv.Key.z},\"n\":{n},\"stackUp\":{(stacking ? "true" : "false")}");
            }
        }
        if (any) stationaryStackFrames++;
        // Piles that broke up start over.
        pileScratch.Clear();
        foreach (IntVec3 c in pileSince.Keys)
            if (!tileOccupants.TryGetValue(c, out List<Pawn> list) || list.Count < 2) pileScratch.Add(c);
        foreach (IntVec3 c in pileScratch) { pileSince.Remove(c); pileCounted.Remove(c); }
    }

    /// <summary>Two members of one squad breaking walls or doors more than <see cref="WallSplitDistance"/> cells apart at once.</summary>
    private void CheckWallSplits(int tick)
    {
        JobDef breach = RaidStackUp.SledgehammerJob;
        foreach (RaidForce f in forces)
            foreach (RaidUnit u in f.Units)
            {
                if (u.def.echelon != Echelon.Squad) continue;
                Building first = null;
                Pawn firstPawn = null;
                foreach (RaidMember m in u.AllMembers)
                {
                    if (!Standing(m)) continue;
                    Job job = m.pawn.CurJob;
                    if (job == null || job.def != JobDefOf.AttackMelee && job.def != JobDefOf.Mine && (breach == null || job.def != breach)) continue;
                    if (!(job.targetA.Thing is Building b) || !(b.def.IsWall || b is Building_Door || b.def.passability == Traversability.Impassable)) continue;
                    if (first == null) { first = b; firstPawn = m.pawn; continue; }
                    if (b.Position.InHorDistOf(first.Position, WallSplitDistance)) continue;
                    if (lastWallSplitTick.TryGetValue(u, out int last) && tick - last < WallSplitDedupTicks) break;
                    lastWallSplitTick[u] = tick;
                    wallSplits++;
                    anomalies.Add($"- **[{FmtTime(WallSec)} | t+{tick - raidTick}] Multi-wall split**: squad #{u.number} breaks `{first.def.defName}`@{first.Position} (`{firstPawn.LabelShort}`) and `{b.def.defName}`@{b.Position} (`{m.pawn.LabelShort}`) {first.Position.DistanceTo(b.Position):0.0} cells apart");
                    WriteEvent(tick, "WallSplit", $"\"unit\":\"{Esc(u.def.defName)}#{u.number}\",\"ax\":{first.Position.x},\"az\":{first.Position.z},\"bx\":{b.Position.x},\"bz\":{b.Position.z}");
                    break;
                }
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
        sb.AppendLine($"# Combat Capture Report (`{scenario}` / `{mode}` | {durationTicks} ticks | {WallSec:0.1}s video)");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine($"- **Scenario**: `{scenario}`");
        sb.AppendLine($"- **Strategy**: requested `{strategyName}`, used `{strategyUsed}` (first Lord toil `{lordToil}`)");
        sb.AppendLine($"- **Mode / Save**: `{mode}` / `{saveName ?? "quicktest"}` (speed: `{targetSpeed}`, overlay: `{enableOverlay}`)");
        sb.AppendLine(captureFrames
            ? $"- **Video**: {captureWidth}x{captureHeight}, every {frameInterval}t, zoom {Num(captureZoom)} ({frameIndex} frames)"
            : "- **Video**: disabled");
        sb.AppendLine($"- **Raiders**: {raiders.Count} spawned, {raiderDowns} downed, {raiderDeaths} killed");
        sb.AppendLine($"- **Colonists**: {colonists.Count} spawned, {colonistDowns} downed, {colonistDeaths} killed");
        sb.AppendLine($"- **Breach & Stack-Up**: `HD_SledgehammerBreach` starts = **{breachToolStarts}**, `AttackMelee` wall = {meleeWallStarts}, `Mine` wall = {mineWallStarts} | StackUp Forming={stackForming}, Prep={stackPrep}, Execute={stackExecute}, Breached={stackBreached}");
        sb.AppendLine($"- **Reflexes & Ordnance**: Reflex decisions = **{reflexCount}**, Grenade throws = **{ordnanceCount}**, Total hits = {totalHits}, Job-loop errors = **{CombatRecorderPatches.JobLoopErrors}**");
        double avgSpread = spreadSamples > 0 ? spreadSum / spreadSamples : 0.0;
        sb.AppendLine($"- **Cohesion**: AvgSpread = **{Num(avgSpread)}**, PeakSpread = **{Num(peakSpread)}** (squad #{peakSpreadSquad} at t+{(peakSpreadTick < 0 ? 0 : peakSpreadTick - raidTick)}), U-Turns = **{uTurns}**, Multi-wall splits = **{wallSplits}**, Approach stack-ups = **{approachStacks}**, Approach march decisions = {approachMarches}");
        sb.AppendLine($"- **Same-Tile Stack (frames / peak)**: **{stationaryStackFrames}** / **{peakSameTile}** (peak at {peakSameTileCell} t+{(peakSameTileTick < 0 ? 0 : peakSameTileTick - raidTick)}), stacked pairs = {stackedPairs}, piles held {PileHoldTicks}t+ = **{heldPiles}**");
        if (scenarioNotes.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Scenario Setup");
            foreach (string n in scenarioNotes) sb.AppendLine(n);
        }
        sb.AppendLine();
        sb.AppendLine($"## Detected Anomalies ({anomalies.Count})");
        if (anomalies.Count == 0) sb.AppendLine("- None detected.");
        else foreach (string a in anomalies.Take(80)) sb.AppendLine(a);

        File.WriteAllText(Path.Combine(outDir, "report.md"), sb.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "complete.txt"), "COMPLETE\n");
        Waylith.EngineApplication.Instance.Quit(0);
    }
}
