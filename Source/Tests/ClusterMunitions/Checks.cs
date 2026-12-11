using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.ClusterMunitions;

// Actual 1.7 check (Docs/Cluster_Munitions_and_White_Phosphorus.md): cluster carriers open over the target and burst
// representative bomblets, duds stay as unexploded ordnance that can be marked, set off, disarmed and blown in place;
// white phosphorus throws burning wedges that stick to people and burn on the ground under its smoke.
public sealed class Checks : GameComponent
{
    private static readonly List<string> Errors = new();
    private bool started, complete;
    private int remaining;
    private string output;
    private Map map;
    private IEnumerator<int> steps;

    public Checks(Game game) { }
    private static T Def<T>(string name) where T : Verse.Def => DefDatabase<T>.GetNamed(name);
    private void Write(string t) => File.AppendAllText(Path.Combine(output, "checks.txt"), t + "\n");
    private void Check(bool ok, string t) { if (!ok) throw new InvalidOperationException(t); Write("PASS: " + t); }

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdClusterMunitions", out output)) return;
        started = true;
        try
        {
            map = Find.CurrentMap; Find.TickManager.Pause();
            DebugSettings.enableStoryteller = false; DebugSettings.enableRandomMentalStates = false;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 cluster munition and white phosphorus checks\n");
            new Harmony("helodrace.tests.clustermunitions").Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(Checks), nameof(RecordError)));
            steps = Run().GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public static void RecordError(string text) => Errors.Add(text);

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

    private Pawn Colonist(IntVec3 cell)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false));
        GenSpawn.Spawn(pawn, cell, map);
        return pawn;
    }

    private void Clear(CellRect rect)
    {
        foreach (IntVec3 c in rect.ClipInsideMap(map))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable && !t.Destroyed) t.Destroy();
            map.fogGrid.Unfog(c);
            map.roofGrid.SetRoof(c, null);
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
        }
    }

    private int Count<T>() where T : Thing => map.listerThings.AllThings.OfType<T>().Count(t => t.Spawned);

    private IEnumerable<int> Run()
    {
        IntVec3 origin = map.Center;
        Clear(CellRect.CenteredOn(origin, 40));
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) if (p.Position.InHorDistOf(origin, 45f)) p.DeSpawn();

        // The new defs load without config errors (those are logged before this check can listen).
        string[] newDefs = { "HD_MGM140A_Proj", "HD_MGM140B_Proj", "HD_M30GMLRS_Proj", "HD_M74_Submunition", "HD_M85_Submunition",
            "HD_M74_Unexploded", "HD_M85_Unexploded", "HD_WhitePhosphorusFragment", "HD_WhitePhosphorusBurningFragment",
            "HD_81mmMortarShell_M57WP_Proj", "HD_Rocket_M10WP_Proj", "HD_155mmShell_M110WP_Proj", "HD_Projectile_M15_Round", "HD_Grenade_M15_Item" };
        List<string> configErrors = newDefs.SelectMany(n => Def<ThingDef>(n).ConfigErrors().Select(e => n + ": " + e)).ToList();
        configErrors.AddRange(Def<HediffDef>("HD_WhitePhosphorusBurn").ConfigErrors());
        Check(configErrors.Count == 0, configErrors.Count == 0 ? "New and changed defs have no config errors" : string.Join(" | ", configErrors));

        // Plans from XML.
        var a = Def<ThingDef>("HD_MGM140A_Proj").GetModExtension<ClusterWarheadExtension>();
        var b = Def<ThingDef>("HD_MGM140B_Proj").GetModExtension<ClusterWarheadExtension>();
        var m30 = Def<ThingDef>("HD_M30GMLRS_Proj").GetModExtension<ClusterWarheadExtension>();
        Check(a.realSubmunitions == 950 && a.Plan.Representatives == 64 && a.Plan.RepresentativeDamage == 48
            && b.realSubmunitions == 300 && m30.realSubmunitions == 404 && a.dudChance == 0.02f && b.dudChance == 0.02f && m30.dudChance == 0.02f,
            $"Warheads: MGM-140A 950 M74 as 64 x {a.Plan.RepresentativeDamage} r{a.Plan.RepresentativeRadius:0.00}, MGM-140B 300 as {b.Plan.Representatives} x {b.Plan.RepresentativeDamage} r{b.Plan.RepresentativeRadius:0.00}, M30 404 as {m30.Plan.Representatives} x {m30.Plan.RepresentativeDamage} r{m30.Plan.RepresentativeRadius:0.00}; duds 2%");

        // A real M30 strike: targets in the footprint, more duds than usual so the pattern leaves some.
        IntVec3 target = origin + new IntVec3(-12, 0, 0);
        var victims = new List<Pawn>();
        for (int i = 0; i < 6; i++) victims.Add(Colonist(target + new IntVec3(-3 + i, 0, (i % 2) * 3 - 1)));
        float savedDud = m30.dudChance;
        m30.dudChance = 0.05f;
        var carrier = (Projectile_ClusterMunition)Projectile_ClusterMunition.LaunchFromMapEdge(Def<ThingDef>("HD_M30GMLRS_Proj"), map, target);
        Check(carrier != null && carrier.Spawned, "The debug launcher fires an M30 from the map edge");
        int maxSubs = 0;
        for (int t = 0; t < 1200 && !carrier.Destroyed; t += 5)
        {
            yield return 5;
        }
        maxSubs = Count<Projectile_Submunition>();
        m30.dudChance = savedDud;
        Check(carrier.Destroyed && maxSubs > m30.Plan.Representatives / 2 && maxSubs <= m30.Plan.Representatives,
            $"The carrier opened before impact and threw {maxSubs} of {m30.Plan.Representatives} bomblets");
        for (int t = 0; t < 900 && Count<Projectile_Submunition>() > 0; t += 10) yield return 10;
        Check(Count<Projectile_Submunition>() == 0, "Every bomblet came down and burst");
        int hurt = victims.Count(p => p.Dead || p.health.hediffSet.hediffs.Any(h => h is Hediff_Injury));
        Check(hurt >= 3, $"The pattern hit people across the footprint ({hurt} of 6 wounded or killed)");
        var duds = map.listerThings.AllThings.OfType<Building_UnexplodedOrdnance>().Where(u => u.Spawned).ToList();
        Check(duds.Count > 0 && duds.All(u => u.def.defName == "HD_M85_Unexploded" && u.Position.InHorDistOf(target, m30.footprintRadius + 4f)),
            $"Duds lie in the footprint as unexploded M85 bomblets ({duds.Count}, expected about {404 * 0.05f:0})");
        foreach (Building_UnexplodedOrdnance u in duds) u.Destroy();
        foreach (Pawn p in victims) if (!p.Destroyed) p.Destroy();

        // An MGM-140A on an empty field: the 64 representatives fly and the strike leaves no error.
        Projectile_ClusterMunition.LaunchFromMapEdge(Def<ThingDef>("HD_MGM140A_Proj"), map, origin + new IntVec3(0, 0, 14));
        int peak = 0;
        for (int t = 0; t < 1500; t += 5)
        {
            yield return 5;
            peak = Math.Max(peak, Count<Projectile_Submunition>());
            if (peak > 0 && Count<Projectile_Submunition>() == 0) break;
        }
        Check(peak > 40 && Count<Projectile_Submunition>() == 0, $"MGM-140A threw {peak} representative M74 and all burst");
        foreach (Building_UnexplodedOrdnance u in map.listerThings.AllThings.OfType<Building_UnexplodedOrdnance>().ToList()) u.Destroy();
        foreach (Thing f in map.listerThings.AllThings.Where(t => t is Fire).ToList()) f.Destroy();
        Clear(CellRect.CenteredOn(origin, 40));

        // Unexploded ordnance: marking, stepping chances and path costs.
        ThingDef uxoDef = Def<ThingDef>("HD_M74_Unexploded");
        IntVec3 uxoCell = origin + new IntVec3(10, 0, -10);
        var uxo = (Building_UnexplodedOrdnance)GenSpawn.Spawn(uxoDef, uxoCell, map);
        Pawn walker = Colonist(uxoCell + new IntVec3(-4, 0, 0));
        var spring = AccessTools.Method(typeof(Building_UnexplodedOrdnance), "SpringChance");
        float unknown = (float)spring.Invoke(uxo, new object[] { walker });
        Check(!uxo.Known && Math.Abs(unknown - 0.5f * Math.Clamp(walker.BodySize, 0.3f, 1f)) < 0.001f && uxo.PathFindCostFor(walker) == 0
            && ((IPathFindCostProvider)uxo).PathFindCostFor(walker) == 0, $"Unmarked: a colonist steps on it unawares ({unknown:0.##}), no path cost");
        Command_Toggle mark = uxo.GetGizmos().OfType<Command_Toggle>().First(c => c.defaultLabel == "HD_UXO_Mark".Translate().ToString());
        mark.toggleAction();
        float known = (float)spring.Invoke(uxo, new object[] { walker });
        Check(uxo.Known && known < 0.03f && ((IPathFindCostProvider)uxo).PathFindCostFor(walker) == 800 && uxo.IsDangerousFor(walker),
            "Marked through the gizmo: colonists path around it and cross with care");
        Check(uxo.GetGizmos().OfType<Command_Toggle>().Count() == 3, "Mark, disarm and blow-in-place gizmos are offered on the factionless bomblet");

        // Damage after it has settled sets it off on the next tick.
        yield return 200;
        int seed = 0;
        while (uxo.Spawned && seed < 20)
        {
            Rand.PushState(seed++);
            try { uxo.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 5f)); } finally { Rand.PopState(); }
            yield return 2;
        }
        Check(!uxo.Spawned, $"A nearby blast set the bomblet off (after {seed} hits)");
        if (!walker.Destroyed) walker.Destroy();

        // Fresh duds ignore the blast that dropped them.
        var fresh = (Building_UnexplodedOrdnance)GenSpawn.Spawn(uxoDef, uxoCell, map);
        for (int i = 0; i < 10; i++) fresh.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 5f));
        yield return 2;
        Check(fresh.Spawned, "A dud that has just landed is not set off by its own pattern");
        fresh.Destroy();

        // Disarming: a master constructor removes it by job.
        var disarm = (Building_UnexplodedOrdnance)GenSpawn.Spawn(uxoDef, uxoCell, map);
        Pawn sapper = Colonist(uxoCell + new IntVec3(-5, 0, 0));
        sapper.skills.GetSkill(SkillDefOf.Construction).Level = 20;
        UnexplodedOrdnanceUtility.SetDesignation(disarm, UnexplodedOrdnanceDefOf.HD_DisposeUXO, true);
        var disposeGiver = (WorkGiver_DisposeUXO)Def<WorkGiverDef>("HD_DisposeUXO").Worker;
        Check(disposeGiver.HasJobOnThing(sapper, disarm), "The disarm work giver offers the designated bomblet");
        sapper.jobs.StartJob(disposeGiver.JobOnThing(sapper, disarm), JobCondition.InterruptForced);
        for (int t = 0; t < 4000 && disarm.Spawned; t += 50) yield return 50;
        Check(!disarm.Spawned && !sapper.Dead, "A skilled constructor disarmed and removed the bomblet");

        // Blowing in place: a charge is laid, the constructor withdraws, the charge fires.
        var blow = (Building_UnexplodedOrdnance)GenSpawn.Spawn(uxoDef, uxoCell, map);
        UnexplodedOrdnanceUtility.SetDesignation(blow, UnexplodedOrdnanceDefOf.HD_DetonateUXO, true);
        var blowGiver = (WorkGiver_DetonateUXO)Def<WorkGiverDef>("HD_DetonateUXO").Worker;
        Check(blowGiver.HasJobOnThing(sapper, blow), "The blow-in-place work giver offers the designated bomblet");
        sapper.jobs.StartJob(blowGiver.JobOnThing(sapper, blow), JobCondition.InterruptForced);
        bool charged = false;
        float distanceAtFire = -1f;
        for (int t = 0; t < 2700 && blow.Spawned; t += 2)
        {
            float distance = sapper.Position.DistanceTo(uxoCell);
            yield return 2;
            charged |= blow.Spawned && blow.ChargePlaced;
            if (!blow.Spawned) distanceAtFire = distance;
        }
        Check(charged && !blow.Spawned, "A charge was laid and blew the bomblet in place");
        Check(sapper.Spawned && !sapper.Downed && distanceAtFire >= 12f,
            $"The constructor was in cover {distanceAtFire:0.0} cells away when it fired");
        sapper.Destroy();

        // Stepping on an unmarked bomblet: a pawn walked across it sets it off at 50%.
        int sprung = 0;
        for (int trial = 0; trial < 6; trial++)
        {
            var trap = (Building_UnexplodedOrdnance)GenSpawn.Spawn(uxoDef, uxoCell, map);
            yield return 200;
            Pawn stepper = Colonist(uxoCell + new IntVec3(-3, 0, 0));
            stepper.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, uxoCell + new IntVec3(3, 0, 0)), JobCondition.InterruptForced);
            for (int t = 0; t < 400 && trap.Spawned && stepper.Position != uxoCell + new IntVec3(3, 0, 0); t += 10) yield return 10;
            if (!trap.Spawned) sprung++;
            else trap.Destroy();
            if (!stepper.Destroyed) stepper.Destroy();
        }
        Check(sprung >= 1, $"Walking across unmarked bomblets set some off ({sprung} of 6)");

        // White phosphorus: a fragment that strikes a person sticks and keeps burning until tended.
        Clear(CellRect.CenteredOn(origin, 40));
        Pawn burnt = Colonist(origin + new IntVec3(6, 0, 0));
        var wedge = (Projectile)GenSpawn.Spawn(Def<ThingDef>("HD_WhitePhosphorusFragment"), origin, map);
        wedge.Launch(null, origin.ToVector3Shifted(), burnt, burnt, ProjectileHitFlags.IntendedTarget);
        for (int t = 0; t < 120 && !wedge.Destroyed; t += 2) yield return 2;
        Hediff wp = burnt.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn);
        Check(wp != null && burnt.health.hediffSet.hediffs.Any(h => h is Hediff_Injury && h.def.defName == "Burn"),
            "A burning wedge that strikes a person burns them and stays stuck");
        int burnsBefore = burnt.health.hediffSet.hediffs.Count(h => h is Hediff_Injury);
        float severityBefore = wp.Severity;
        yield return 400;
        wp = burnt.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn);
        int burnsAfter = burnt.health.hediffSet.hediffs.Count(h => h is Hediff_Injury);
        Check(wp != null && wp.Severity < severityBefore && burnsAfter > burnsBefore,
            $"It keeps burning: severity {severityBefore:0.00} -> {wp?.Severity:0.00}, burns {burnsBefore} -> {burnsAfter}");
        Check(wp.TendableNow(), "The stuck phosphorus is tendable");
        wp.Tended(0.8f, 1f);
        burnt.health.hediffSet.DirtyCache();
        yield return 2;
        Check(burnt.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn) == null,
            "Tending scrapes the phosphorus off");
        burnt.Destroy();

        // A WP mortar bomb: burst, wedges in flight, burning wedges on the ground, white smoke.
        IntVec3 impact = origin + new IntVec3(0, 0, 8);
        var shell = (Projectile)GenSpawn.Spawn(Def<ThingDef>("HD_81mmMortarShell_M57WP_Proj"), impact + new IntVec3(-20, 0, 0), map);
        shell.Launch(null, (impact + new IntVec3(-20, 0, 0)).ToVector3Shifted(), impact, impact, ProjectileHitFlags.IntendedTarget);
        int inFlight = 0;
        for (int t = 0; t < 600 && inFlight == 0; t += 1)
        {
            yield return 1;
            inFlight = Count<Projectile_WhitePhosphorusFragment>();
        }
        Check(shell.Destroyed && inFlight >= 12, $"The M57 burst threw {inFlight} burning wedges");
        yield return 120;
        int onGround = Count<WhitePhosphorusBurningFragment>();
        float smoke = GenRadial.RadialCellsAround(impact, 3f, true).Where(c => c.InBounds(map))
            .Max(c => (float)AccessTools.Method(typeof(HelodGasDef).Assembly.GetType("Helodrace.HelodGasStore"), "DensityPercentAt").Invoke(null, new object[] { c, map, HelodGasDefOf.HD_WhitePhosphorusSmokeGrid }));
        Check(onGround >= 8 && smoke > 0.3f, $"{onGround} wedges burn on the ground under white smoke ({smoke:P0} density near the centre)");
        bool ring = map.listerThings.AllThings.OfType<WhitePhosphorusBurningFragment>().All(f => f.Position.InHorDistOf(impact, 7.5f))
            && map.listerThings.AllThings.OfType<WhitePhosphorusBurningFragment>().Count(f => f.Position.InHorDistOf(impact, 1.4f)) <= 2;
        Check(ring, "Wedges scatter outward around the burst, not on top of it");
        yield return 3600;
        Check(Count<WhitePhosphorusBurningFragment>() == 0, "Ground wedges burn out within a minute");

        // An M15 grenade cooking off in a fire also scatters phosphorus.
        Thing grenade = GenSpawn.Spawn(Def<ThingDef>("HD_Grenade_M15_Item"), origin + new IntVec3(-8, 0, -8), map);
        grenade.TryGetComp<CompExplosive>().StartWick(null);
        int cookOff = 0;
        for (int t = 0; t < 600 && cookOff == 0; t += 1)
        {
            yield return 1;
            cookOff = Count<Projectile_WhitePhosphorusFragment>();
        }
        Check(cookOff >= 8, $"An M15 cooking off throws {cookOff} wedges");
        yield return 300;

        Check(Errors.Count == 0, Errors.Count == 0 ? "No errors logged" : "Errors: " + string.Join(" | ", Errors.Take(5)));
    }
}
