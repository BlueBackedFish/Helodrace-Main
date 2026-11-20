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
    // Once set, the crews man the guns with real jobs instead of the stand-in.
    private bool realCrew;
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
                foreach (var (gun, crew) in realCrew ? new List<(CompMannable, Pawn)>() : manning)
                {
                    gun.ManForATick(crew);
                    // Stand-in for the relay job's carrying toil.
                    CompTurretMount mount = CompTurretMount.For(gun.parent);
                    if (mount?.RelayPending == true) mount.DoRelayWork(crew);
                }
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

    private CompLongRangeFire Gun(string defName, int x, Rot4 rot)
    {
        ThingDef def = Def<ThingDef>(defName);
        var turret = (Building_TurretGun)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        turret.SetFaction(Faction.OfPlayer);
        IntVec3 cell = home.Center + new IntVec3(x, 0, 0);
        foreach (IntVec3 c in CellRect.CenteredOn(cell, 2)) foreach (Thing t in c.GetThingList(home).ToList()) if (t.def.destroyable && t is not Pawn) t.Destroy();
        GenSpawn.Spawn(turret, cell, home, rot);
        var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false);
        Pawn crew = PawnGenerator.GeneratePawn(request);
        GenSpawn.Spawn(crew, turret.InteractionCell, home);
        crew.drafter.Drafted = true;
        manning.Add((turret.GetComp<CompMannable>(), crew));
        return turret.GetComp<CompLongRangeFire>();
    }

    private Thing Stock(IntVec3 cell, string shell, int count)
    {
        foreach (Thing t in cell.GetThingList(home).ToList()) if (t.def.category == ThingCategory.Item) t.Destroy();
        Thing stack = ThingMaker.MakeThing(Def<ThingDef>(shell));
        stack.stackCount = count;
        GenSpawn.Spawn(stack, cell, home);
        stack.SetForbidden(false, false);
        return stack;
    }

    private int StockCount(string shell) =>
        home.listerThings.ThingsOfDef(Def<ThingDef>(shell)).Where(t => t.Spawned).Sum(t => t.stackCount);

    private static void Load(CompLongRangeFire gun, string shell) =>
        gun.Turret.gun.TryGetComp<CompChangeableProjectile>().LoadShell(Def<ThingDef>(shell), 1);

    private static bool Loaded(CompLongRangeFire gun) => gun.Turret.gun.TryGetComp<CompChangeableProjectile>().Loaded;

    private IEnumerable<int> Run()
    {
        foreach (string name in new[] { "HD_Building_3InchHawkinsMortar", "HD_Building_M1_81mmMortar", "HD_Building_M2A2LightHowitzer", "HD_Building_M114Howitzer" })
        {
            var props = Def<ThingDef>(name).GetCompProperties<CompProperties_LongRangeFire>();
            Check(props != null && props.mrsiRangeTiles < props.rangeTiles && props.errorMultiplier == 2f && props.mrsiMaxRounds >= 2, name + " has long-range fire with a shorter MRSI range");
        }
        float[] ranges = new[] { "HD_Building_3InchHawkinsMortar", "HD_Building_M1_81mmMortar", "HD_Building_M2A2LightHowitzer", "HD_Building_M114Howitzer" }
            .Select(n => Def<ThingDef>(n).GetCompProperties<CompProperties_LongRangeFire>().rangeTiles).ToArray();
        Check(ranges.Zip(ranges.Skip(1), (a, b) => a < b).All(x => x), "Range grows from 3-inch mortar to M114");

        Map near = MakeSite(0.8f, 1.15f);
        Map far = MakeSite(1.8f, 2.5f);
        yield return 1;

        // The bearing to the site on the home map points the opposite way to
        // the edge the shells come in from on the site map.
        float bearing = LongRangeFireUtility.BearingDegrees(home, near);
        float back = LongRangeFireUtility.BearingDegrees(near, home);
        IntVec3 edgeCell = LongRangeFireUtility.IncomingEdgeCell(near, home);
        float edgeHeading = TurretTraverseUtility.Normalize(TurretTraverseUtility.Heading(new System.Numerics.Vector3(edgeCell.x - near.Center.x, 0f, edgeCell.z - near.Center.z)));
        Write("bearing home->site " + bearing.ToString("0.0") + ", site->home " + back.ToString("0.0") + ", incoming edge " + edgeHeading.ToString("0.0"));
        Check(Math.Abs(TurretTraverseUtility.DeltaAngle(bearing + 180f, back)) < 5f, "Bearings between the two maps are opposite");
        Check(Math.Abs(TurretTraverseUtility.DeltaAngle(back, edgeHeading)) < 15f, "Shells enter the site map from the side facing the gun");

        // Place the guns facing away from the site so the mount must be re-laid.
        Rot4 away = Rot4.FromAngleFlat(TurretTraverseUtility.Normalize(bearing + 180f));
        CompLongRangeFire a = Gun("HD_Building_M1_81mmMortar", -6, away);
        CompLongRangeFire b = Gun("HD_Building_M1_81mmMortar", 0, away);
        CompLongRangeFire c = Gun("HD_Building_3InchHawkinsMortar", 6, away);
        yield return 2;
        Check(Math.Abs(TurretTraverseUtility.DeltaAngle(CompTurretMount.For(a.parent).MountAngle, bearing)) > 90f, "Gun starts laid away from the site");

        Check(LongRangeFireUtility.TargetMaps(home).Contains(near) && !LongRangeFireUtility.TargetMaps(home).Contains(home), "Loaded site maps are targets; home is not");
        Check(a.InRange(near, LongRangeFireMode.Continuous) && a.InRange(near, LongRangeFireMode.TimeOnTarget) && a.InRange(near, LongRangeFireMode.Mrsi), "81mm reaches the near site in every mode");
        Check(a.InRange(far, LongRangeFireMode.Continuous) && a.InRange(far, LongRangeFireMode.TimeOnTarget) && !a.InRange(far, LongRangeFireMode.Mrsi), "81mm reaches the far site for fire and ToT but not MRSI");
        Check(Math.Abs(a.ScatterRadius - 2f * a.Turret.AttackVerb.verbProps.ForcedMissRadius) < 0.01f, "Long-range scatter is twice the gun's forced-miss radius (" + a.ScatterRadius + ")");
        Check(a.NotReadyReason() != null, "Unloaded gun is not ready: " + a.NotReadyReason());
        Check(a.CompGetGizmosExtra().OfType<Command_HDLongRangeFire>().Count(g => !g.Disabled) == 3, "Fire, ToT and MRSI commands are enabled with a site in range");
        foreach (CompLongRangeFire gun in new[] { a, c })
        {
            int expected = Math.Min(gun.Props.mrsiMaxRounds, 1 + gun.Props.mrsiWindowTicks / gun.CooldownTicks());
            Check(gun.MrsiRoundsByRate() == expected && expected >= 2, gun.parent.LabelShort + " MRSI rounds follow its rate of fire: " + expected + " (one per " + gun.CooldownTicks() + " ticks)");
        }

        int maxDist = 0;
        for (int i = 0; i < 2000; i++) maxDist = Math.Max(maxDist, (int)(LongRangeFireUtility.ScatterCell(near.Center, near, a.ScatterRadius) - near.Center).LengthHorizontal);
        Check(maxDist <= Math.Ceiling(a.ScatterRadius) && maxDist > a.Turret.AttackVerb.verbProps.ForcedMissRadius, "Scatter samples spread past the normal radius up to " + maxDist + " cells");

        // Continuous fire.
        Load(a, "HD_81mmMortarShell_M43HE");
        IntVec3 target = near.Center;
        Impacts.Clear();
        int ordered = Find.TickManager.TicksGame;
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, near, target, LongRangeFireMode.Continuous);
        Check(a.HasMission, "Continuous order starts a mission");
        CompTurretMount mountA = CompTurretMount.For(a.parent);
        yield return 1;
        Check(mountA.RelayPending && Math.Abs(TurretTraverseUtility.DeltaAngle(mountA.PendingAngle, bearing)) < 0.01f,
            "Order re-lays the mount toward the target world tile (" + mountA.PendingAngle.ToString("0.0") + " deg)");
        Write("inspect: " + a.CompInspectStringExtra());
        int fired = -1, laidTick = -1, aimedTick = -1;
        float topAtFire = float.NaN;
        for (int i = 0; i < 6000 && fired < 0; i++)
        {
            float topBefore = a.Turret.Top.CurRotation;
            yield return 1;
            int now = Find.TickManager.TicksGame;
            if (laidTick < 0 && a.Laid) { laidTick = now; Write("inspect: " + a.CompInspectStringExtra()); }
            if (aimedTick < 0 && a.Laid && a.Aimed) aimedTick = now;
            if (!Loaded(a)) { fired = now; topAtFire = topBefore; }
        }
        Write("ordered=" + ordered + " laid=" + laidTick + " aimed=" + aimedTick + " fired=" + fired);
        Check(laidTick > ordered, "Mount is laid on the target bearing first (" + (laidTick - ordered) + " ticks)");
        Check(Math.Abs(TurretTraverseUtility.DeltaAngle(mountA.MountAngle, bearing)) <= 0.5f, "Mount points at the target world tile (" + mountA.MountAngle.ToString("0.0") + " deg)");
        Check(aimedTick >= laidTick, "Barrel is traversed after the mount (" + (aimedTick - laidTick) + " ticks)");
        Check(fired > aimedTick && fired - aimedTick >= a.WarmupTicks(), "Gun fires after the barrel is on the bearing and warmup (" + (fired - aimedTick) + " ticks)");
        Check(Math.Abs(TurretTraverseUtility.DeltaAngle(topAtFire, bearing)) <= 0.1f, "Barrel is on the bearing when it fires (" + topAtFire.ToString("0.0") + " deg)");
        for (int i = 0; i < 4000 && Impacts.Count == 0; i++) yield return 1;
        Check(Impacts.Count == 1 && Impacts[0].map == near, "Shell lands on the site map");
        Check((Impacts[0].cell - target).LengthHorizontal <= a.ScatterRadius + 1.5f, "Impact within long-range scatter (" + (Impacts[0].cell - target).LengthHorizontal.ToString("0.0") + " cells)");
        Check(Impacts[0].tick - fired >= a.FlightTicks(near), "Inter-map flight time applied (" + (Impacts[0].tick - fired) + " ticks)");
        Check(!mountA.RelayPending && a.Aimed, "Second round needs no new re-lay");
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
        var battery = new List<CompLongRangeFire> { a, b, c }.Where(g => g.InRange(near, LongRangeFireMode.TimeOnTarget)).ToList();
        Write("ToT battery: " + battery.Count + " guns");
        Check(battery.Count >= 2, "At least two guns can join ToT");
        Impacts.Clear();
        Current.Game.CurrentMap = near; // the player watches the target map; background maps tick in batches
        LongRangeFireUtility.Order(battery, near, target, LongRangeFireMode.TimeOnTarget);
        Check(battery.All(g => g.HasMission), "ToT plan set on every ready gun");
        Check(!battery.Any(g => g.TotPlanned), "ToT times wait while guns are still being laid");
        var fireTicks = new Dictionary<CompLongRangeFire, int>();
        int plannedTick = -1;
        bool plannedEarly = false;
        for (int i = 0; i < 9000 && Impacts.Count(x => x.map == near && shells.Contains(x.def)) < battery.Count; i++)
        {
            yield return 1;
            if (plannedTick < 0 && battery.Any(g => g.TotPlanned))
            {
                plannedTick = Find.TickManager.TicksGame;
                plannedEarly = battery.Any(g => !g.Laid || !g.Aimed);
            }
            foreach (CompLongRangeFire gun in battery) if (!fireTicks.ContainsKey(gun) && !Loaded(gun)) fireTicks[gun] = Find.TickManager.TicksGame;
        }
        Write("ToT planned at " + plannedTick);
        Check(plannedTick > 0 && !plannedEarly, "ToT times are fixed only once every gun is laid and aimed");
        Check(battery.All(g => Math.Abs(TurretTraverseUtility.DeltaAngle(CompTurretMount.For(g.parent).MountAngle, bearing)) <= 0.5f), "Every ToT gun was re-laid onto the bearing");
        var tot = Impacts.Where(x => x.map == near && shells.Contains(x.def)).ToList();
        Write("ToT impacts at ticks " + string.Join(", ", tot.Select(x => x.tick)) + "; fire ticks " + string.Join(", ", fireTicks.Values));
        Check(tot.Count == battery.Count, "Every ToT round landed (" + tot.Count + ")");
        int spread = tot.Max(x => x.tick) - tot.Min(x => x.tick);
        Check(spread <= 2, "ToT rounds land together (spread " + spread + " ticks)");
        Current.Game.CurrentMap = home;
        if (battery.Contains(c)) Check(fireTicks[c] != fireTicks[a], "Guns with different flight times fire at different ticks (" + string.Join(", ", fireTicks.Values) + ")");
        Check(battery.All(g => !g.HasMission), "ToT missions end after one round");

        // MRSI: several rounds per gun on different arcs, all landing together.
        // The crews man the guns for real so one of them can bring rounds up.
        yield return 2500;
        foreach (CompLongRangeFire gun in new[] { a, b }) Load(gun, "HD_81mmMortarShell_M43HE");
        Load(c, "HD_3InchMortarShell_HE");
        realCrew = true;
        foreach (var (gun, crew) in manning)
        {
            crew.drafter.Drafted = false;
            crew.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.ManTurret, gun.parent));
        }
        yield return 300;
        Check(new[] { a, b, c }.All(g => g.parent.TryGetComp<CompMannable>().MannedNow), "Crews man the guns with real jobs");
        // Rounds stacked right beside a gun are not loaded for MRSI any more.
        Stock(a.parent.Position + new IntVec3(0, 0, 2), "HD_81mmMortarShell_M43HE", 3);
        Check(a.ReadyRoundCount == 0, "Rounds lying beside the gun are not ready rounds");
        foreach (Thing t in home.listerThings.ThingsOfDef(Def<ThingDef>("HD_81mmMortarShell_M43HE")).ToList()) t.Destroy();
        IntVec3 depot = home.Center + new IntVec3(0, 0, -14);
        Stock(depot, "HD_81mmMortarShell_M43HE", 10);
        Stock(depot + new IntVec3(2, 0, 0), "HD_3InchMortarShell_HE", 10);
        int stock81 = StockCount("HD_81mmMortarShell_M43HE"), stock3 = StockCount("HD_3InchMortarShell_HE");
        var mrsiBattery = new List<CompLongRangeFire> { a, b, c }.Where(g => g.InRange(near, LongRangeFireMode.Mrsi)).ToList();
        var byRate = mrsiBattery.ToDictionary(g => g, g => g.MrsiRoundsByRate());
        Impacts.Clear();
        Current.Game.CurrentMap = near;
        LongRangeFireUtility.Order(mrsiBattery, near, target, LongRangeFireMode.Mrsi);
        Check(mrsiBattery.All(g => g.IsMrsi && g.SalvoRounds == byRate[g]), "MRSI salvo sized by rate of fire: " + string.Join(", ", mrsiBattery.Select(g => g.SalvoRounds)));
        int expectedRounds = mrsiBattery.Sum(g => byRate[g]);
        var roundTicks = mrsiBattery.ToDictionary(g => g, g => new List<int>());
        var seen = mrsiBattery.ToDictionary(g => g, g => g.LastFireTick);
        bool sawFetch = false, plannedShort = false;
        int mrsiPlannedTick = -1, took81 = -1, took3 = -1;
        var heldAtPlan = new Dictionary<CompLongRangeFire, int>();
        for (int i = 0; i < 20000 && Impacts.Count(x => x.map == near && shells.Contains(x.def)) < expectedRounds; i++)
        {
            yield return 1;
            if (!sawFetch && home.mapPawns.FreeColonistsSpawned.Any(p => p.CurJob?.def?.defName == CompLongRangeFire.FetchJobDefName))
            {
                sawFetch = true;
            }
            if (i % 500 == 0 && mrsiPlannedTick < 0) Write("t" + i + " " + string.Join(" | ", mrsiBattery.Select(g => "held=" + g.MrsiRoundsHeld + " ready=" + g.ReadyForTot + " laid=" + g.Laid + " aimed=" + g.Aimed + " why=" + g.NotReadyReason() + " mount=" + CompTurretMount.For(g.parent).MountAngle.ToString("0.0") + " pend=" + CompTurretMount.For(g.parent).RelayPending + "/" + CompTurretMount.For(g.parent).PendingAngle.ToString("0.0") + " aim=" + g.AimHeading.ToString("0.0") + " crew=" + string.Join(",", manning.Where(m => m.gun.parent == g.parent).Select(m => m.crew.CurJob?.def?.defName)))));
            if (mrsiPlannedTick < 0 && mrsiBattery.Any(g => g.TotPlanned))
            {
                mrsiPlannedTick = Find.TickManager.TicksGame;
                foreach (CompLongRangeFire g in mrsiBattery) heldAtPlan[g] = g.MrsiRoundsHeld;
                took81 = stock81 - StockCount("HD_81mmMortarShell_M43HE");
                took3 = stock3 - StockCount("HD_3InchMortarShell_HE");
                plannedShort = mrsiBattery.Any(g => g.MrsiRoundsHeld < g.SalvoRounds);
            }
            foreach (CompLongRangeFire g in mrsiBattery)
            {
                if (g.LastFireTick != seen[g]) { seen[g] = g.LastFireTick; roundTicks[g].Add(g.LastFireTick); }
            }
        }
        Write("MRSI planned at " + mrsiPlannedTick + " with rounds held " + string.Join(", ", heldAtPlan.Values));
        Check(sawFetch, "A crew member went to fetch rounds");
        Check(mrsiPlannedTick > 0 && !plannedShort, "MRSI fire times are fixed only once every gun holds its rounds");
        int used81 = mrsiBattery.Where(g => g != c).Sum(g => byRate[g] - 1), used3 = mrsiBattery.Contains(c) ? byRate[c] - 1 : 0;
        Check(took81 == used81 && took3 == used3,
            "Exactly the extra rounds were brought up from the depot (" + used81 + " 81mm, " + used3 + " 3-inch; took " + took81 + ", " + took3 + ")");
        var mrsiImpacts = Impacts.Where(x => x.map == near && shells.Contains(x.def)).ToList();
        Write("MRSI round ticks " + string.Join(" | ", roundTicks.Select(kv => string.Join(",", kv.Value))) + "; impacts " + string.Join(", ", mrsiImpacts.Select(x => x.tick)));
        Check(mrsiImpacts.Count == expectedRounds, "Every MRSI round landed (" + mrsiImpacts.Count + "/" + expectedRounds + ")");
        int mrsiSpread = mrsiImpacts.Max(x => x.tick) - mrsiImpacts.Min(x => x.tick);
        Check(mrsiSpread <= 2, "MRSI rounds land together (spread " + mrsiSpread + " ticks)");
        foreach (CompLongRangeFire g in mrsiBattery)
        {
            List<int> ticks = roundTicks[g];
            Check(ticks.Count == byRate[g] && ticks.Zip(ticks.Skip(1), (x, y) => y - x).All(d => Math.Abs(d - g.CooldownTicks()) <= 1),
                g.parent.LabelShort + " rounds leave one rate-of-fire interval apart (" + string.Join(",", ticks) + ")");
            Check(g.ReadyRoundCount == 0, g.parent.LabelShort + " used every ready round it was brought");
        }
        Current.Game.CurrentMap = home;
        Check(mrsiBattery.All(g => !g.HasMission), "MRSI missions end after the salvo");
        yield return 600;
        Check(mrsiBattery.All(g => g.parent.TryGetComp<CompMannable>().MannedNow), "The fetching crew went back to the gun");

        // With nothing left to bring up, MRSI is cancelled instead of waiting forever.
        foreach (Thing t in home.listerThings.AllThings.Where(t => t.def.projectileWhenLoaded != null).ToList()) t.Destroy();
        Load(a, "HD_81mmMortarShell_M43HE");
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, near, target, LongRangeFireMode.Mrsi);
        Check(a.IsMrsi, "MRSI order accepted with only the loaded shell");
        for (int i = 0; i < 6000 && a.HasMission; i++) yield return 1;
        Check(!a.HasMission, "MRSI is cancelled when no rounds can be brought up");
        realCrew = false;
        foreach (var (gun, crew) in manning) crew.drafter.Drafted = true;

        // MRSI refuses a target beyond its shorter range; ToT keeps the full range.
        Load(a, "HD_81mmMortarShell_M43HE");
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, far, far.Center, LongRangeFireMode.Mrsi);
        Check(!a.HasMission, "MRSI order beyond MRSI range is ignored");
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, far, far.Center, LongRangeFireMode.TimeOnTarget);
        Check(a.HasMission && a.TotBatteryId > 0, "ToT order to the far site is accepted");
        a.ClearMission();
        LongRangeFireUtility.Order(new List<CompLongRangeFire> { a }, far, far.Center, LongRangeFireMode.Continuous);
        Check(a.HasMission, "Continuous order to the far site is accepted");
        a.ClearMission();
    }
}
