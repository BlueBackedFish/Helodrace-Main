using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Tests.LongRangeFire;

// Actual 1.7 check: off-map fire from home-map mortars onto a loaded site
// map, continuous fire, doubled scatter, and time-on-target simultaneity.
public sealed class Checks : GameComponent
{
    internal static readonly List<(Map map, IntVec3 cell, int tick, ThingDef def)> Impacts = new();
    private bool started, complete;
    private int remaining;
    private string output;
    private Map home;
    private readonly List<(CompMannable gun, Pawn crew)> manning = new();
    private IEnumerator<int> steps;

    public Checks(Game game) { }
    private static T Def<T>(string name) where T : Verse.Def => DefDatabase<T>.GetNamed(name);
    private void Write(string t) => File.AppendAllText(Path.Combine(output, "checks.txt"), t + "\n");
    private void Check(bool ok, string t) { if (!ok) throw new InvalidOperationException(t); Write("PASS: " + t); }

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdLongRangeFire", out output)) return;
        started = true;
        try
        {
            home = Find.CurrentMap; Find.TickManager.Pause();
            DebugSettings.enableStoryteller = false; DebugSettings.enableRandomMentalStates = false;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 long-range fire checks\n");
            new Harmony("helodrace.tests.longrangefire").Patch(AccessTools.Method(typeof(Projectile), "ImpactSomething"),
                prefix: new HarmonyMethod(typeof(Checks), nameof(RecordImpact)));
            steps = Run().GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public static void RecordImpact(Projectile __instance)
    {
        if (__instance.Map != null) Impacts.Add((__instance.Map, __instance.Position, Find.TickManager.TicksGame, __instance.def));
    }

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
            for (int i = 0; i < n; i++)
            {
                foreach (var (gun, crew) in manning) gun.ManForATick(crew);
                Find.TickManager.DoSingleTick();
            }
            remaining -= n;
        }
        catch (Exception e) { Fail(e); }
    }

    private void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }

    private Map MakeSite(float min, float max)
    {
        Check(TileFinder.TryFindPassableTileWithTraversalDistance(home.Tile, 1, 5, out PlanetTile tile,
            t => !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldGrid.ApproxDistanceInTiles(home.Tile, t) is float d && d >= min && d <= max),
            "Found a site tile " + min + "-" + max + " tiles from home");
        SitePartDef part = DefDatabase<SitePartDef>.GetNamedSilentFail("PreciousLump")
            ?? DefDatabase<SitePartDef>.AllDefs.First(d => !d.wantsThreatPoints);
        Site site = SiteMaker.MakeSite(part, tile, null, true, null, null);
        Find.WorldObjects.Add(site);
        Map map = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(100, 1, 100), null, null, false);
        foreach (IntVec3 c in CellRect.CenteredOn(map.Center, 15)) map.fogGrid.Unfog(c);
        // A colonist keeps the encounter map loaded, as in real play.
        Pawn spotter = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false));
        GenSpawn.Spawn(spotter, CellFinder.RandomClosewalkCellNear(new IntVec3(5, 0, 5), map, 4), map);
        spotter.drafter.Drafted = true;
        Current.Game.CurrentMap = home;
        Write("Site map at " + LongRangeFireUtility.DistanceTiles(home, map).ToString("0.00") + " tiles");
        return map;
    }

    private CompLongRangeFire Gun(string defName, int x)
    {
        ThingDef def = Def<ThingDef>(defName);
        var turret = (Building_TurretGun)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        turret.SetFaction(Faction.OfPlayer);
        IntVec3 cell = home.Center + new IntVec3(x, 0, 0);
        foreach (IntVec3 c in CellRect.CenteredOn(cell, 2)) foreach (Thing t in c.GetThingList(home).ToList()) if (t.def.destroyable && t is not Pawn) t.Destroy();
        GenSpawn.Spawn(turret, cell, home, Rot4.North);
        var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false);
        Pawn crew = PawnGenerator.GeneratePawn(request);
        GenSpawn.Spawn(crew, turret.InteractionCell, home);
        crew.drafter.Drafted = true;
        manning.Add((turret.GetComp<CompMannable>(), crew));
        return turret.GetComp<CompLongRangeFire>();
    }

    private static void Load(CompLongRangeFire gun, string shell) =>
        gun.Turret.gun.TryGetComp<CompChangeableProjectile>().LoadShell(Def<ThingDef>(shell), 1);

    private static bool Loaded(CompLongRangeFire gun) => gun.Turret.gun.TryGetComp<CompChangeableProjectile>().Loaded;

    private IEnumerable<int> Run()
    {
        foreach (string name in new[] { "HD_Building_3InchHawkinsMortar", "HD_Building_M1_81mmMortar", "HD_Building_M2A2LightHowitzer", "HD_Building_M114Howitzer" })
        {
            var props = Def<ThingDef>(name).GetCompProperties<CompProperties_LongRangeFire>();
            Check(props != null && props.totRangeTiles < props.rangeTiles && props.errorMultiplier == 2f, name + " has long-range fire with a shorter ToT range");
        }
        float[] ranges = new[] { "HD_Building_3InchHawkinsMortar", "HD_Building_M1_81mmMortar", "HD_Building_M2A2LightHowitzer", "HD_Building_M114Howitzer" }
            .Select(n => Def<ThingDef>(n).GetCompProperties<CompProperties_LongRangeFire>().rangeTiles).ToArray();
        Check(ranges.Zip(ranges.Skip(1), (a, b) => a < b).All(x => x), "Range grows from 3-inch mortar to M114");

        Map near = MakeSite(0.8f, 1.15f);
        Map far = MakeSite(1.8f, 2.5f);
        yield return 1;

        CompLongRangeFire a = Gun("HD_Building_M1_81mmMortar", -6);
        CompLongRangeFire b = Gun("HD_Building_M1_81mmMortar", 0);
        CompLongRangeFire c = Gun("HD_Building_3InchHawkinsMortar", 6);
        yield return 2;

        Check(LongRangeFireUtility.TargetMaps(home).Contains(near) && !LongRangeFireUtility.TargetMaps(home).Contains(home), "Loaded site maps are targets; home is not");
        Check(a.InRange(near, false) && a.InRange(near, true), "81mm reaches the near site in both modes");
        Check(a.InRange(far, false) && !a.InRange(far, true), "81mm reaches the far site but not for ToT");
        Check(Math.Abs(a.ScatterRadius - 2f * a.Turret.AttackVerb.verbProps.ForcedMissRadius) < 0.01f, "Long-range scatter is twice the gun's forced-miss radius (" + a.ScatterRadius + ")");
        Check(a.NotReadyReason() != null, "Unloaded gun is not ready: " + a.NotReadyReason());
        Check(a.CompGetGizmosExtra().OfType<Command_HDLongRangeFire>().Count(g => !g.Disabled) == 2, "Both fire commands are enabled with a site in range");

        int maxDist = 0;
        for (int i = 0; i < 2000; i++) maxDist = Math.Max(maxDist, (int)(LongRangeFireUtility.ScatterCell(near.Center, near, a.ScatterRadius) - near.Center).LengthHorizontal);
        Check(maxDist <= Math.Ceiling(a.ScatterRadius) && maxDist > a.Turret.AttackVerb.verbProps.ForcedMissRadius, "Scatter samples spread past the normal radius up to " + maxDist + " cells");

        // Continuous fire.
        Load(a, "HD_81mmMortarShell_M43HE");
        IntVec3 target = near.Center;
        Impacts.Clear();
        int ordered = Find.TickManager.TicksGame;
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, near, target, false);
        Check(a.HasMission, "Continuous order starts a mission");
        Write("ordered=" + ordered + " loaded=" + Loaded(a) + " ready=" + (a.NotReadyReason() ?? "yes"));
        int fired = -1;
        for (int i = 0; i < 400 && fired < 0; i++) { yield return 1; if (!Loaded(a)) fired = Find.TickManager.TicksGame; }
        Write("fired=" + fired + " now=" + Find.TickManager.TicksGame + " reason=" + (a.NotReadyReason() ?? "none") + " inspect=" + a.CompInspectStringExtra());
        Check(fired > ordered && fired - ordered >= a.WarmupTicks(), "Gun fires its loaded shell after warmup (" + (fired - ordered) + " ticks)");
        for (int i = 0; i < 4000 && Impacts.Count == 0; i++) yield return 1;
        Check(Impacts.Count == 1 && Impacts[0].map == near, "Shell lands on the site map");
        Check((Impacts[0].cell - target).LengthHorizontal <= a.ScatterRadius + 1.5f, "Impact within long-range scatter (" + (Impacts[0].cell - target).LengthHorizontal.ToString("0.0") + " cells)");
        Check(Impacts[0].tick - fired >= a.FlightTicks(near), "Inter-map flight time applied (" + (Impacts[0].tick - fired) + " ticks)");
        Check(home.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Count == 0, "No shell spawned on the home map");
        Load(a, "HD_81mmMortarShell_M43HE");
        for (int i = 0; i < 2000 && Loaded(a); i++) yield return 1;
        Check(!Loaded(a), "Gun keeps firing after reload");
        a.ClearMission();
        Check(!a.HasMission, "Mission cancelled");
        yield return 2500; // let the last continuous round land

        var shells = new HashSet<ThingDef> { Def<ThingDef>("HD_81mmMortarShell_M43HE").projectileWhenLoaded, Def<ThingDef>("HD_3InchMortarShell_HE").projectileWhenLoaded };

        // Time on target with mixed guns at the near site.
        foreach (CompLongRangeFire gun in new[] { a, b }) Load(gun, "HD_81mmMortarShell_M43HE");
        Load(c, "HD_3InchMortarShell_HE");
        yield return 2;
        var battery = new List<CompLongRangeFire> { a, b, c }.Where(g => g.InRange(near, true)).ToList();
        Write("ToT battery: " + battery.Count + " guns");
        Check(battery.Count >= 2, "At least two guns can join ToT");
        Impacts.Clear();
        Current.Game.CurrentMap = near; // the player watches the target map; background maps tick in batches
        LongRangeFireUtility.Order(battery, near, target, true);
        Check(battery.All(g => g.HasMission), "ToT plan set on every ready gun");
        var fireTicks = new Dictionary<CompLongRangeFire, int>();
        for (int i = 0; i < 6000 && Impacts.Count(x => x.map == near && shells.Contains(x.def)) < battery.Count; i++)
        {
            yield return 1;
            foreach (CompLongRangeFire gun in battery) if (!fireTicks.ContainsKey(gun) && !Loaded(gun)) fireTicks[gun] = Find.TickManager.TicksGame;
        }
        var tot = Impacts.Where(x => x.map == near && shells.Contains(x.def)).ToList();
        Write("ToT impacts at ticks " + string.Join(", ", tot.Select(x => x.tick)) + "; fire ticks " + string.Join(", ", fireTicks.Values));
        Check(tot.Count == battery.Count, "Every ToT round landed (" + tot.Count + ")");
        int spread = tot.Max(x => x.tick) - tot.Min(x => x.tick);
        Check(spread <= 2, "ToT rounds land together (spread " + spread + " ticks)");
        Current.Game.CurrentMap = home;
        if (battery.Contains(c)) Check(fireTicks[c] != fireTicks[a], "Guns with different flight times fire at different ticks (" + string.Join(", ", fireTicks.Values) + ")");
        Check(battery.All(g => !g.HasMission), "ToT missions end after one round");

        // ToT refuses a gun out of ToT range.
        Load(a, "HD_81mmMortarShell_M43HE");
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, far, far.Center, true);
        Check(!a.HasMission, "ToT order beyond ToT range is ignored");
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, far, far.Center, false);
        Check(a.HasMission, "Continuous order to the far site is accepted");
        a.ClearMission();
    }
}
