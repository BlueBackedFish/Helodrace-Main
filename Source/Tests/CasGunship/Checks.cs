using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.Tests.CasGunship;

// Actual 1.7 check: the MH-60M DAP as close air support. Missiles leave their rails one by one, the helicopter turns
// away short of the target, the door guns fire, and a cancelled attack keeps its missiles.
public sealed class Checks : GameComponent
{
    private const HelodCasAircraftKind Dap = HelodCasAircraftKind.MH60M;
    private const HelodCasAttackKind Missiles = HelodCasAttackKind.Hellfire;
    private static readonly List<string> Errors = new();
    private static int rounds;
    private bool started, complete;
    private int remaining;
    private string output;
    private Map map;
    private MapComponent_HelodCasSupport cas;
    private IEnumerator<int> steps;

    public Checks(Game game) { }
    private static T Def<T>(string name) where T : Verse.Def => DefDatabase<T>.GetNamed(name);
    private void Write(string t) => File.AppendAllText(Path.Combine(output, "checks.txt"), t + "\n");
    private void Check(bool ok, string t) { if (!ok) throw new InvalidOperationException(t); Write("PASS: " + t); }
    private static int Now => Find.TickManager.TicksGame;

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdCasGunship", out output)) return;
        started = true;
        try
        {
            map = Find.CurrentMap; Find.TickManager.Pause(); cas = map.GetComponent<MapComponent_HelodCasSupport>();
            DebugSettings.enableStoryteller = false; DebugSettings.enableRandomMentalStates = false;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 CAS gunship checks\n");
            var harmony = new Harmony("helodrace.tests.casgunship");
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(Checks), nameof(RecordError)));
            harmony.Patch(AccessTools.Method(typeof(HelodCasCombatBridge), nameof(HelodCasCombatBridge.TryLaunchProjectile)),
                prefix: new HarmonyMethod(typeof(Checks), nameof(CountRound)));
            steps = Run().GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public static void RecordError(string text) => Errors.Add(text);
    public static void CountRound(ThingDef projectileDef) { if (projectileDef.defName == "HD_Projectile_M134Round") rounds++; }

    public override void GameComponentUpdate()
    {
        if (complete || steps == null) return;
        Find.TickManager.Pause();
        try
        {
            if (remaining == 0)
            {
                if (!steps.MoveNext()) { complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); return; }
                remaining = steps.Current;
            }
            int n = Math.Min(remaining, 200);
            for (int i = 0; i < n; i++) Find.TickManager.DoSingleTick();
            remaining -= n;
        }
        catch (Exception e) { Fail(e); }
    }

    private void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Warning(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }

    private HelodCasStrike Strike => ((IList)AccessTools.Field(typeof(MapComponent_HelodCasSupport), "strikes").GetValue(cas)).Cast<HelodCasStrike>().LastOrDefault();
    private List<HelodCasFallingBomb> Bombs => ((IList)AccessTools.Field(typeof(MapComponent_HelodCasSupport), "fallingBombs").GetValue(cas)).Cast<HelodCasFallingBomb>().ToList();
    private int Loaded(HelodCasStrike strike) => (int)AccessTools.Method(typeof(MapComponent_HelodCasSupport), "LoadedHellfires").Invoke(cas, new object[] { strike, Now });

    private Pawn Spawn(PawnKindDef kind, Faction faction, IntVec3 cell)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, canGeneratePawnRelations: false));
        GenSpawn.Spawn(pawn, cell, map);
        if (faction == Faction.OfPlayer) pawn.drafter.Drafted = true;
        return pawn;
    }

    private IEnumerable<int> Shot(string name, Vector3 at, float size)
    {
        Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log)); Find.UIRoot.screenshotMode.Active = true;
        Find.CameraDriver.SetRootPosAndSize(new UnityEngine.Vector3(at.X, 0f, at.Z), size);
        yield return 0; yield return 0; yield return 0;
        UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return 0; yield return 0;
    }

    private static float smallest = 99f, largest;
    private static void Scale(HelodCasStrike strike)
    {
        if (!strike.ShouldDrawAircraft(Now)) return;
        float scale = strike.AircraftDrawScale(Now); smallest = Math.Min(smallest, scale); largest = Math.Max(largest, scale);
    }

    private HelodCasStrike Call(HelodForwardBase from, Pawn caller, IntVec3 entry, IntVec3 target, HelodCasAttackKind attack, int count, HelodCasAircraftKind kind = Dap)
    {
        var plan = new HelodCasAttackPlan(entry, target, HelodCasGuidanceMode.TalkOn, map, 1f, 1f, attack, kind, new[] { target }, new Thing[] { null }, count);
        Check(HelodCasSupportUtility.TryCall(map, plan, from, caller, null), attack + " x" + count + " is accepted");
        HelodCasStrike strike = Strike;
        AccessTools.Field(typeof(HelodCasStrike), "preCleared").SetValue(strike, true); // no dice for the talk-on
        return strike;
    }

    private IEnumerable<int> Run()
    {
        IntVec3 target = map.Center, west = new IntVec3(2, 0, target.z), south = new IntVec3(target.x, 0, 2);
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) p.Destroy();
        foreach (IntVec3 c in map.AllCells)
        {
            if (Math.Abs(c.x - target.x) > 40 || Math.Abs(c.z - target.z) > 40) continue;
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable) t.Destroy();
            map.roofGrid.SetRoof(c, null); map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
        }
        map.fogGrid.ClearAllFog();
        FactionDef high = Def<FactionDef>("HD_HelodCivilHighFaction");
        Faction faction = Find.FactionManager.FirstFactionOfDef(high);
        if (faction == null) { faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(high)); Find.FactionManager.Add(faction); }
        var from = (HelodForwardBase)WorldObjectMaker.MakeWorldObject(Def<WorldObjectDef>("HD_ForwardBase"));
        from.Tile = map.Tile; from.SetFaction(faction);
        from.SetContractServices(new[] { HelodForwardBaseService.CloseAirSupport }, new[] { 20 });
        from.ConfigureContract(HelodForwardBaseCostKind.FFP, 30); Find.WorldObjects.Add(from);
        Pawn caller = Spawn(PawnKindDefOf.Colonist, Faction.OfPlayer, target + new IntVec3(0, 0, -22));

        Check(new[] { HelodCasAircraftKind.A10C, HelodCasAircraftKind.MQ1C, Dap }.All(k => HelodCasSupportUtility.IsAircraftAllowed(from, k))
            && !HelodCasSupportUtility.IsAircraftAllowed(from, HelodCasAircraftKind.P47), "A HIGH base offers the A-10C, the MQ-1C and the MH-60M DAP");
        Check(cas.TryRequestFlight(from, Dap, Now) && cas.GetAmmoRemaining(from, Dap, Missiles) == 12
            && cas.GetAmmoRemaining(from, Dap, HelodCasAttackKind.Strafing) == 4, "The flight comes with 12 Hellfires and 4 gun runs");
        foreach (string key in new[] { "HD_CAS_Desc_MH60M_Hellfire", "HD_CAS_Desc_MH60M_Strafing", "HD_CAS_HellfireLaunchCountOption" })
            Check(key.CanTranslate(), key + " has text");
        foreach (string part in new[] { "UI", "Outline", "Body", "MissileOutline", "EastOutline", "EastBody", "EastNear", "WestOutline", "WestBody", "WestNear", "Rotor1", "Rotor2", "Rotor3", "Rotor4", "TailRotor1", "TailRotor2", "TailRotor3", "TailRotor4" })
            Check(ContentFinder<UnityEngine.Texture2D>.Get(HelodCasGunshipVisual.TextureRoot + part, false) != null, "Texture " + part + " loads");
        bool Side(double degrees) => HelodCasGunshipVisual.IsSideView(new Vector2((float)Math.Sin(degrees * Math.PI / 180), (float)Math.Cos(degrees * Math.PI / 180)));
        Check(new[] { 61.0, 90, 119, 241, 270, 299 }.All(Side) && !new[] { 0.0, 45, 59, 121, 180, 239, 301 }.Any(Side), "The side sprites are used within 30 degrees of east and west");

        // --- a dive broken off: the aeroplane flies on from the speed it had. The caller cannot do this today (a
        // cancel is refused from the start of the dive), so the strike is told directly.
        var low = (HelodForwardBase)WorldObjectMaker.MakeWorldObject(Def<WorldObjectDef>("HD_ForwardBase"));
        low.Tile = map.Tile; low.SetFaction(Faction.OfPlayer);
        low.SetContractServices(new[] { HelodForwardBaseService.CloseAirSupport }, new[] { 20 });
        low.ConfigureContract(HelodForwardBaseCostKind.FFP, 30); Find.WorldObjects.Add(low);
        foreach (var (place, kind, attack) in new[] { (from, HelodCasAircraftKind.A10C, HelodCasAttackKind.AGR20A), (low, HelodCasAircraftKind.P47, HelodCasAttackKind.Bombing) })
        {
            Check(cas.TryRequestFlight(place, kind, Now), "A " + kind + " flight comes");
            HelodCasStrike dive = Call(place, caller, west, target, attack, 1, kind);
            for (int i = 0; i < 2000 && dive.AircraftPhase != HelodCasAircraftPhase.Dive; i++) yield return 1;
            yield return 15;
            Check(dive.AircraftPhase == HelodCasAircraftPhase.Dive, kind + " is diving");
            float before = Vector3.Distance(dive.AircraftDrawPosition(Now), dive.AircraftDrawPosition(Now + 1));
            Check(!cas.CanCancelStrike(caller, out _) && dive.BeginAbort(Now, map) && dive.AircraftPhase == HelodCasAircraftPhase.Recovery, kind + " breaks off its dive");
            float after = Vector3.Distance(dive.AircraftDrawPosition(Now), dive.AircraftDrawPosition(Now + 1)), most = 0f;
            Vector3 was = dive.AircraftDrawPosition(Now);
            while (Strike == dive) { Vector3 at = dive.AircraftDrawPosition(Now); most = Math.Max(most, Vector3.Distance(at, was)); was = at; yield return 1; }
            Check(Math.Abs(after - before) < .02f && most < 1.02f, kind + " keeps its speed: " + before.ToString("0.00") + " before, " + after.ToString("0.00")
                + " after, at most " + most.ToString("0.00") + " cells a tick");
        }

        // --- a salvo of four, nobody around, so the flight does not come back by itself
        HelodCasStrike strike = Call(from, caller, west, target, Missiles, 4);
        var seen = new List<int>(); Vector3 last = strike.AircraftDrawPosition(Now); float fastest = 0f, nearest = 999f; int released = 0, shots = 0; bool fullShot = false, railsMatch = true;
        while (Strike == strike)
        {
            Scale(strike); Vector3 at = strike.AircraftDrawPosition(Now); fastest = Math.Max(fastest, Vector3.Distance(at, last)); last = at;
            nearest = Math.Min(nearest, Vector3.Distance(at, new Vector3(target.x + .5f, 0f, target.z + .5f)));
            int loaded = Loaded(strike); if (seen.Count == 0 || seen[^1] != loaded) seen.Add(loaded);
            List<HelodCasFallingBomb> flying = Bombs.Where(b => Now >= b.ReleaseTick).ToList();
            if (flying.Count > released)
            {
                HelodCasFallingBomb bomb = flying.OrderBy(b => b.ReleaseTick).Last(); released = flying.Count;
                Vector3 rail = at + HelodCasGunshipVisual.RailOffset(released - 1, strike.AircraftDrawDirection(Now), strike.AircraftDrawScale(Now));
                railsMatch &= Math.Abs(rail.X - bomb.ReleasePosition.X) < .02f && Math.Abs(rail.Z - bomb.ReleasePosition.Z) < .02f && loaded == 12 - released;
            }
            if (!fullShot && at.X > 20f) { fullShot = true; foreach (int wait in Shot("1-full", at, 14f)) yield return wait; }
            if (released > shots) { shots = released; foreach (int wait in Shot("2-fired-" + released, at, 14f)) yield return wait; }
            if (seen.Count == 5 && strike.AircraftPhase == HelodCasAircraftPhase.StrafeExit && Now - strike.PhaseStartTick == 40) { foreach (int wait in Shot("3-turning-away", at, 20f)) yield return wait; }
            yield return 1;
        }
        Check(seen.SequenceEqual(new[] { 12, 11, 10, 9, 8 }), "Missiles leave the rails one by one: " + string.Join(", ", seen));
        Check(railsMatch, "Each missile starts from the rail it hung on");
        Check(fastest < .52f, "The helicopter moves without jumps (at most " + fastest.ToString("0.000") + " cells a tick)");
        Check(nearest > 5f, "It turns away short of the target (nearest " + nearest.ToString("0.0") + " cells)");
        Check(last.X < 0 || last.Z < 0 || last.X > map.Size.x || last.Z > map.Size.z, "It is off the map when the attack ends");

        // --- cancelled on the way in
        strike = Call(from, caller, south, target, Missiles, 2);
        while (strike.RunState != HelodCasRunState.Attacking) yield return 1;
        foreach (int wait in Shot("6-heading-north", strike.AircraftDrawPosition(Now), 14f)) yield return wait;
        yield return 5;
        Check(cas.TryCancelStrike(caller) && Loaded(strike) == 8, "A cancelled attack keeps its missiles on the rails");
        Check(Scribe.saver.DebugOutputFor(strike).Contains("<loadRetained>True</loadRetained>"), "That is saved");
        while (Strike == strike) { if (Loaded(strike) != 8) throw new InvalidOperationException("Missiles vanished during the break-off."); yield return 1; }

        // --- enemies: a gun run, seen from the north-east
        Faction enemy = Find.FactionManager.AllFactions.First(f => f.HostileTo(Faction.OfPlayer) && f.def.humanlikeFaction && !f.defeated);
        for (int i = 0; i < 5; i++) { Pawn p = Spawn(PawnKindDefOf.Drifter, enemy, target + new IntVec3(i * 3 - 6, 0, i % 2 * 2)); p.stances.stunner.StunFor(100000, null, false); }
        strike = Call(from, caller, new IntVec3(map.Size.x - 3, 0, map.Size.z - 3), target, HelodCasAttackKind.Strafing, 1);
        bool gunShot = false;
        while (Strike == strike)
        {
            Scale(strike);
            if (!gunShot && rounds > 30) { gunShot = true; foreach (int wait in Shot("4-guns", strike.AircraftDrawPosition(Now), 22f)) yield return wait; }
            yield return 1;
        }
        Check(rounds >= 90 && rounds <= 200, "The door guns fire " + rounds + " rounds in a run");

        // --- a gun run seen from the side
        while (Strike != null) yield return 1;
        if (!cas.HasPlaytime(from, Dap)) Check(cas.TryRequestFlight(from, Dap, Now), "A new flight can be called once the first has used its time");
        strike = Call(from, caller, west, target, HelodCasAttackKind.Strafing, 1);
        int before30 = rounds + 30; gunShot = false;
        while (Strike == strike)
        {
            if (!gunShot && rounds > before30) { gunShot = true; foreach (int wait in Shot("7-guns-heading-east", strike.AircraftDrawPosition(Now), 14f)) yield return wait; }
            yield return 1;
        }

        // --- the aeroplanes share the flight phases: a gun run and a dive by the A-10C
        if (!cas.HasPlaytime(from, HelodCasAircraftKind.A10C)) Check(cas.TryRequestFlight(from, HelodCasAircraftKind.A10C, Now), "An A-10C flight comes to the same base");
        foreach (HelodCasAttackKind attack in new[] { HelodCasAttackKind.Strafing, HelodCasAttackKind.AGR20A })
        {
            while (Strike != null) yield return 1;
            strike = Call(from, caller, west, target, attack, 1, HelodCasAircraftKind.A10C);
            while (Strike == strike) { Scale(strike); yield return 1; }
        }
        Check(smallest > .9f && largest < 1.16f, "Aircraft keep their size through every phase (" + smallest.ToString("0.00") + " to " + largest.ToString("0.00") + ")");

        // --- the rest of the missiles, called back by itself while enemies are left
        for (int i = 0; i < 6; i++) { Pawn p = Spawn(PawnKindDefOf.Drifter, enemy, target + new IntVec3(i * 3 - 8, 0, 6)); p.stances.stunner.StunFor(100000, null, false); }
        while (Strike != null) yield return 1;
        if (!cas.HasPlaytime(from, Dap)) Check(cas.TryRequestFlight(from, Dap, Now), "A new flight can be called once the first has used its time");
        int left = cas.GetAmmoRemaining(from, Dap, Missiles);
        strike = Call(from, caller, new IntVec3(map.Size.x - 3, 0, target.z + 12), target, Missiles, Math.Min(4, left));
        int guard = 0, firedWest = 0; bool lowShot = false;
        while (Strike != null && guard++ < 9000)
        {
            if (Strike == strike && firedWest < 2 && Loaded(strike) == left - 2 * firedWest && strike.AircraftDrawPosition(Now).X < map.Size.x - 20f)
            { foreach (int wait in Shot("8-heading-west-" + Loaded(strike), strike.AircraftDrawPosition(Now), 14f)) yield return wait; firedWest++; }
            if (!lowShot && Strike.PassNumber > 1 && Strike.RunState == HelodCasRunState.Attacking && Loaded(Strike) <= left - 4)
            { lowShot = true; foreach (int wait in Shot("5-next-pass-" + Loaded(Strike), Strike.AircraftDrawPosition(Now), 14f)) yield return wait; }
            yield return 1;
        }
        Check(cas.GetAmmoRemaining(from, Dap, Missiles) < left, "Hellfires are spent on the enemies (" + left + " -> " + cas.GetAmmoRemaining(from, Dap, Missiles) + ")");
        yield return 120;
        Check(Errors.Count == 0, "No errors were logged" + (Errors.Count == 0 ? "" : ": " + Errors[0]));
    }
}
