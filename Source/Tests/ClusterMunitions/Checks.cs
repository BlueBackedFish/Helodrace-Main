using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Helodrace.Ballistics;

namespace Helodrace.Tests.ClusterMunitions;

// Actual 1.7 check (Docs/Cluster_Munitions_and_White_Phosphorus.md): cluster carriers open over the target, draw a few
// dozen bomblets and resolve the rest as a virtual field; duds stay as unexploded ordnance that can be marked, set off,
// disarmed and blown in place; white phosphorus shells burst in the air and their burning wedges fall, skip and burn
// under the smoke; the W48 blast passes weak walls and its heat and EMP spread as a wave.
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
            new Harmony("helodrace.tests.clustermunitions.damage").Patch(AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
                prefix: new HarmonyMethod(typeof(Checks), nameof(RecordDamage)));
            steps = Run().GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public static void RecordError(string text) => Errors.Add(text);

    private static readonly List<(Thing target, float amount, float penetration)> JetHits = new();

    public static void RecordDamage(Thing __instance, DamageInfo dinfo)
    {
        if (dinfo.Weapon?.defName == "HD_M85_Submunition") JetHits.Add((__instance, dinfo.Amount, dinfo.ArmorPenetrationInt));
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
        Clear(CellRect.CenteredOn(origin, 55));
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) if (p.Position.InHorDistOf(origin, 60f)) p.DeSpawn();

        // The new defs load without config errors (those are logged before this check can listen).
        string[] newDefs = { "HD_MGM140A_Proj", "HD_MGM140B_Proj", "HD_M30GMLRS_Proj", "HD_M74_Submunition", "HD_M85_Submunition",
            "HD_M74_Unexploded", "HD_M85_Unexploded", "HD_WhitePhosphorusFragment", "HD_WhitePhosphorusStreamer", "HD_WhitePhosphorusBurningFragment",
            "HD_81mmMortarShell_M57WP_Proj", "HD_Rocket_M10WP_Proj", "HD_155mmShell_M110WP_Proj", "HD_Projectile_M15_Round", "HD_Grenade_M15_Item", "HD_155mmShell_W48_Proj" };
        List<string> configErrors = newDefs.SelectMany(n => Def<ThingDef>(n).ConfigErrors().Select(e => n + ": " + e)).ToList();
        configErrors.AddRange(Def<HediffDef>("HD_WhitePhosphorusBurn").ConfigErrors());
        configErrors.AddRange(Def<DamageDef>("HD_NuclearBlast").ConfigErrors());
        Check(configErrors.Count == 0, configErrors.Count == 0 ? "New and changed defs have no config errors" : string.Join(" | ", configErrors));

        // Warheads from XML, on the W48 scale.
        var a = Def<ThingDef>("HD_MGM140A_Proj").GetModExtension<ClusterWarheadExtension>();
        var b = Def<ThingDef>("HD_MGM140B_Proj").GetModExtension<ClusterWarheadExtension>();
        var m30 = Def<ThingDef>("HD_M30GMLRS_Proj").GetModExtension<ClusterWarheadExtension>();
        ThingDef m74 = Def<ThingDef>("HD_M74_Submunition"), m85 = Def<ThingDef>("HD_M85_Submunition");
        Check(a.realSubmunitions == 950 && a.footprintRadius == 33f && b.realSubmunitions == 300 && b.footprintRadius == 19f
            && m30.realSubmunitions == 404 && m30.footprintRadius == 21f && a.dudChance == 0.02f && b.dudChance == 0.02f && m30.dudChance == 0.02f
            && m74.projectile.explosionRadius == 1.6f && m85.projectile.explosionRadius == 1.3f
            && m74.GetModExtension<Helodrace.ModernWar.FragmentationGrenadeExtension>()?.virtualFragmentCount == 20
            && m74.HasModExtension<SubmunitionIncendiaryExtension>() && m85.HasModExtension<SubmunitionShapedChargeExtension>(),
            "Warheads: MGM-140A 950 M74 r33, MGM-140B 300 M74 r19, M30 404 M85 r21, all bursting with 20-fragment fields; M74 incendiary, M85 shaped charge; duds 2%");

        // A real M30 strike: people across the footprint, one under a thick roof; more duds than usual.
        IntVec3 target = origin + new IntVec3(-12, 0, 0);
        var victims = new List<Pawn>();
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4f, r = 4f + (i % 3) * 5f;
            victims.Add(Colonist(target + new IntVec3((int)MathF.Round(MathF.Cos(angle) * r), 0, (int)MathF.Round(MathF.Sin(angle) * r))));
        }
        IntVec3 shelter = target;
        CellRect shelterRoof = CellRect.CenteredOn(shelter, 2);
        foreach (IntVec3 c in shelterRoof) map.roofGrid.SetRoof(c, RoofDefOf.RoofRockThick);
        BuildRoom(shelter, Def<ThingDef>("Plasteel"), -1);
        Pawn sheltered = Colonist(shelter);
        foreach (Pawn p in victims.Append(sheltered)) p.drafter.Drafted = true;
        float savedDud = m30.dudChance;
        m30.dudChance = 0.05f;
        var field = map.GetComponent<Helodrace.ModernWar.MapComponent_VirtualFragments>();
        var carrier = (Projectile_ClusterMunition)Projectile_ClusterMunition.LaunchFromMapEdge(Def<ThingDef>("HD_M30GMLRS_Proj"), map, target);
        Check(carrier != null && carrier.Spawned, "The debug launcher fires an M30 from the map edge");
        int pendingBefore = field.PendingCount;
        for (int t = 0; t < 1200 && !carrier.Destroyed; t += 1)
        {
            yield return 1;
        }
        int maxSubs = Count<Projectile_Submunition>();
        int dudsInFlight = map.listerThings.AllThings.OfType<Projectile_Submunition>().Count(x => x.Spawned && x.IsDud);
        m30.dudChance = savedDud;
        Check(carrier.Destroyed && maxSubs >= 400 && maxSubs <= 404,
            $"The carrier opened before impact and threw every bomblet ({maxSubs} of 404, {dudsInFlight} of them duds)");
        int maxPending = 0;
        for (int t = 0; t < 900 && (Count<Projectile_Submunition>() > 0 || field.PendingCount > pendingBefore); t += 2)
        {
            yield return 2;
            maxPending = Math.Max(maxPending, field.PendingCount - pendingBefore);
        }
        Check(Count<Projectile_Submunition>() == 0 && field.PendingCount <= pendingBefore && maxPending > 0,
            $"Every bomblet burst and its fragment field landed ({maxPending} fragment strikes pending at most)");
        int hurt = victims.Count(p => p.Dead || p.health.hediffSet.hediffs.Any(h => h is Hediff_Injury injury && !injury.IsPermanent()));
        Check(hurt >= 4, $"The pattern hit people across the footprint ({hurt} of 8 wounded or killed)");
        Check(!sheltered.Dead && !sheltered.health.hediffSet.hediffs.Any(h => h is Hediff_Injury injury && !injury.IsPermanent()), $"Nobody is hit under a thick roof (at {sheltered.Position}, {string.Join(", ", sheltered.health.hediffSet.hediffs.Select(h => h.Label))})");
        var duds = map.listerThings.AllThings.OfType<Building_UnexplodedOrdnance>().Where(u => u.Spawned).ToList();
        Check(duds.Count > 0 && duds.Count <= dudsInFlight && duds.All(u => u.def.defName == "HD_M85_Unexploded" && u.Position.InHorDistOf(target, m30.footprintRadius + 2f)),
            $"Duds lie where they fell in the footprint as unexploded M85 bomblets ({duds.Count} of {dudsInFlight}, expected about {404 * 0.05f:0})");
        foreach (Building_UnexplodedOrdnance u in duds) u.Destroy();
        foreach (Pawn p in victims) if (!p.Destroyed) p.Destroy();
        sheltered.Destroy();
        foreach (IntVec3 c in shelterRoof) map.roofGrid.SetRoof(c, null);
        Clear(CellRect.CenteredOn(origin, 55));

        // M85 shaped charge: a bomblet landing on a building strikes it with the jet.
        IntVec3 jetCell = origin + new IntVec3(10, 0, -10);
        Thing plate = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, Def<ThingDef>("Plasteel")), jetCell, map);
        JetHits.Clear();
        var jetBomblet = (Projectile)GenSpawn.Spawn(m85, jetCell + new IntVec3(-4, 0, 0), map);
        jetBomblet.Launch(null, (jetCell + new IntVec3(-4, 0, 0)).ToVector3Shifted(), jetCell, jetCell, ProjectileHitFlags.IntendedTarget);
        for (int t = 0; t < 300 && !jetBomblet.Destroyed; t += 2) yield return 2;
        yield return 10;
        Check(JetHits.Any(h => h.target == plate && h.amount == 60f && h.penetration == 1.5f),
            $"An M85 landing on a building strikes it with the jet (60, AP 1.5); {plate.HitPoints} of {plate.MaxHitPoints} HP left");
        if (!plate.Destroyed) plate.Destroy();

        // M74 zirconium sparks start fires around the burst (the blast itself starts none).
        IntVec3 sparkCell = origin + new IntVec3(-10, 0, -10);
        foreach (IntVec3 c in CellRect.CenteredOn(sparkCell, 2).Cells)
            if (c != sparkCell) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.WoodLog), c, map).stackCount = 10;
        for (int i = 0; i < 8; i++)
        {
            var spark = (Projectile)GenSpawn.Spawn(m74, sparkCell + new IntVec3(-5, 0, i - 4), map);
            spark.Launch(null, (sparkCell + new IntVec3(-5, 0, i - 4)).ToVector3Shifted(), sparkCell, sparkCell, ProjectileHitFlags.IntendedTarget);
        }
        for (int t = 0; t < 300 && Count<Projectile_Submunition>() > 0; t += 2) yield return 2;
        yield return 5;
        int sparkFires = map.listerThings.AllThings.OfType<Fire>().Count(f => f.Spawned && f.Position.InHorDistOf(sparkCell, 3.5f))
            + map.listerThings.AllThings.Count(x => x.Spawned && x.IsBurning() && !(x is Fire) && x.Position.InHorDistOf(sparkCell, 3.5f));
        Check(sparkFires > 0 && m74.projectile.explosionChanceToStartFire == 0f,
            $"Eight M74 bursts on one cell set {sparkFires} fires among the logs around it with their zirconium sparks");
        Clear(CellRect.CenteredOn(origin, 55));

        // An MGM-140A on an empty field: all 950 M74 fly and burst, and the strike leaves no error.
        Projectile_ClusterMunition.LaunchFromMapEdge(Def<ThingDef>("HD_MGM140A_Proj"), map, origin + new IntVec3(0, 0, 14));
        int peak = 0, strikeTicks = 0;
        var watch = new System.Diagnostics.Stopwatch();
        for (int t = 0; t < 1500; t += 1)
        {
            watch.Start();
            yield return 1;
            watch.Stop();
            int flying = Count<Projectile_Submunition>();
            if (peak > 0 || flying > 0) strikeTicks++;
            else watch.Reset();
            peak = Math.Max(peak, flying);
            if (peak > 0 && flying == 0) break;
        }
        Check(peak > 900 && peak <= 950 && Count<Projectile_Submunition>() == 0,
            $"MGM-140A threw {peak} M74 and all burst over {strikeTicks} ticks ({watch.Elapsed.TotalMilliseconds / Math.Max(1, strikeTicks):0.00} ms per tick, frame included)");
        foreach (Building_UnexplodedOrdnance u in map.listerThings.AllThings.OfType<Building_UnexplodedOrdnance>().ToList()) u.Destroy();
        foreach (Thing f in map.listerThings.AllThings.Where(t => t is Fire).ToList()) f.Destroy();
        Clear(CellRect.CenteredOn(origin, 55));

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
        burnt.drafter.Drafted = true;
        Hediff wp = null;
        for (int attempt = 0; attempt < 3 && wp == null; attempt++)
        {
            var wedge = (Projectile)GenSpawn.Spawn(Def<ThingDef>("HD_WhitePhosphorusFragment"), origin, map);
            wedge.Launch(null, origin.ToVector3Shifted(), burnt, burnt, ProjectileHitFlags.IntendedTarget);
            for (int t = 0; t < 120 && !wedge.Destroyed; t += 2) yield return 2;
            wp = burnt.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn);
        }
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

        // Wedges coming down one cell beside a man catch him often.
        Pawn beside = Colonist(origin + new IntVec3(25, 0, -25));
        beside.drafter.Drafted = true;
        int caught = 0;
        for (int i = 0; i < 10; i++)
        {
            float before = beside.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn)?.Severity ?? 0f;
            IntVec3 land = beside.Position + new IntVec3(1, 0, 0);
            var streamer = (Projectile_WhitePhosphorusFragment)GenSpawn.Spawn(Def<ThingDef>("HD_WhitePhosphorusStreamer"), land, map);
            streamer.SetFall(2f);
            streamer.Launch(null, (land + new IntVec3(0, 0, 3)).ToVector3Shifted(), land, land, ProjectileHitFlags.All);
            for (int t = 0; t < 120 && !streamer.Destroyed; t += 2) yield return 2;
            float after = beside.health.hediffSet.GetFirstHediffOfDef(WhitePhosphorusDefOf.HD_WhitePhosphorusBurn)?.Severity ?? 0f;
            if (after > before + 0.3f) caught++;
            if (beside.Dead || beside.Downed) break;
        }
        Check(caught >= 3, $"Wedges landing one cell away caught the man {caught} times in 10 (direct-hit radius 1.5, chance 0.6)");
        if (!beside.Destroyed) beside.Destroy();
        foreach (Thing f in map.listerThings.AllThings.Where(t => t is WhitePhosphorusBurningFragment || t is Fire || t is Projectile_WhitePhosphorusFragment).ToList()) f.Destroy();

        // A WP mortar bomb bursts in the air: streamers fall from height, skip along the ground and burn under white smoke.
        IntVec3 impact = origin + new IntVec3(0, 0, 8);
        var shell = (Projectile)GenSpawn.Spawn(Def<ThingDef>("HD_81mmMortarShell_M57WP_Proj"), impact + new IntVec3(-20, 0, 0), map);
        shell.Launch(null, (impact + new IntVec3(-20, 0, 0)).ToVector3Shifted(), impact, impact, ProjectileHitFlags.IntendedTarget);
        int inFlight = 0;
        float startHeight = 0f;
        for (int t = 0; t < 600 && inFlight == 0; t += 1)
        {
            yield return 1;
            var falling = map.listerThings.AllThings.OfType<Projectile_WhitePhosphorusFragment>().Where(f => f.Spawned).ToList();
            inFlight = falling.Count;
            if (inFlight > 0) startHeight = falling.Max(f => f.Height);
        }
        float burstSmoke = GenRadial.RadialCellsAround(impact, 9f, true).Where(c => c.InBounds(map)).Max(c => WpSmoke(c));
        Check(burstSmoke < 0.05f, $"The burst itself makes no smoke screen ({burstSmoke:P0} at the burst)");
        Check(shell.Destroyed && inFlight >= 12 && Count<WhitePhosphorusBurningFragment>() == 0,
            $"The M57 burst in the air and threw {inFlight} streamers");
        Check(startHeight > 2f, $"The streamers start {startHeight:0.0} cells above the ground");
        var seen = new HashSet<int>();
        bool hopped = false;
        float airSmoke = 0f;
        for (int t = 0; t < 240; t += 2)
        {
            yield return 2;
            if (Count<WhitePhosphorusBurningFragment>() == 0)
                airSmoke = Math.Max(airSmoke, GenRadial.RadialCellsAround(impact, 9f, true).Where(c => c.InBounds(map)).Max(c => WpSmoke(c)));
            foreach (var f in map.listerThings.AllThings.OfType<Projectile_WhitePhosphorusFragment>())
                if (f.Spawned && seen.Add(f.thingIDNumber) && seen.Count > inFlight) hopped = true;
        }
        Check(hopped, $"Wedges skipped along the ground after landing ({seen.Count} flights for {inFlight} streamers)");
        Check(airSmoke > 0f, $"The falling wedges shed smoke under them before any lands ({airSmoke:P0} at most)");
        yield return 60;
        int onGround = Count<WhitePhosphorusBurningFragment>();
        float smoke = GenRadial.RadialCellsAround(impact, 3f, true).Where(c => c.InBounds(map)).Max(c => WpSmoke(c));
        int screened = GenRadial.RadialCellsAround(impact, 6f, true).Count(c => c.InBounds(map) && WpSmoke(c) > 0.2f);
        Check(onGround >= 8 && smoke > 0.3f, $"{onGround} wedges burn on the ground and their smoke spread fast ({smoke:P0} near the centre, {screened} cells over 20% within 6, 5 s after the burst)");
        var burning = map.listerThings.AllThings.OfType<WhitePhosphorusBurningFragment>().ToList();
        Check(burning.All(f => f.Position.InHorDistOf(impact, 11f)) && burning.Select(f => f.Position).Distinct().Count() >= 6,
            "The wedges spread over the target area");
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
        foreach (Thing f in map.listerThings.AllThings.Where(t => t is Fire || t is WhitePhosphorusBurningFragment).ToList()) f.Destroy();

        // W48: the blast passes walls of 600 HP or less and stops at stronger ones.
        IntVec3 ground = origin;
        DamageWorker nuclear = Def<DamageDef>("HD_NuclearBlast").Worker;
        IntVec3 weakRoom = ground + new IntVec3(20, 0, 0), strongRoom = ground + new IntVec3(-20, 0, 0);
        BuildRoom(weakRoom, Def<ThingDef>("WoodLog"), 400);
        BuildRoom(strongRoom, Def<ThingDef>("Plasteel"), -1);
        var hit = new HashSet<IntVec3>(nuclear.ExplosionCellsToHit(ground, map, 60f));
        Thing strongWall = (strongRoom + new IntVec3(1, 0, 0)).GetEdifice(map);
        Check(hit.Contains(weakRoom) && hit.Contains(weakRoom + new IntVec3(1, 0, 0)),
            "The W48 blast reaches inside a room walled at 600 HP or less");
        Check(strongWall != null && strongWall.HitPoints > 600 && hit.Contains(strongRoom + new IntVec3(1, 0, 0)) && !hit.Contains(strongRoom),
            $"A {strongWall?.HitPoints} HP wall takes the blast and shields the room behind it");

        // W48 heat and EMP spread from the burst as a wave out to 90 cells.
        var w48 = (Projectile)GenSpawn.Spawn(Def<ThingDef>("HD_155mmShell_W48_Proj"), ground + new IntVec3(-30, 0, 0), map);
        w48.Launch(null, (ground + new IntVec3(-30, 0, 0)).ToVector3Shifted(), ground, ground, ProjectileHitFlags.IntendedTarget);
        var aftermath = map.GetComponent<MapComponent_NuclearAftermath>();
        for (int t = 0; t < 600 && (aftermath == null || aftermath.Waves.Count == 0); t += 1)
        {
            yield return 1;
            aftermath ??= map.GetComponent<MapComponent_NuclearAftermath>();
        }
        Check(w48.Destroyed && aftermath != null && aftermath.Waves.Count == 1 && aftermath.Waves[0].maxRadius == 90f,
            "The W48 started a 90-cell heat and EMP wave");
        yield return 30;
        float early = FireReach(ground);
        Check(early > 0f && early <= aftermath.Waves[0].CurrentRadius + 1f && early < 40f, $"After 30 ticks the fires reach only {early:0.0} cells");
        for (int t = 0; t < 300 && aftermath.Waves.Count > 0; t += 5) yield return 5;
        float late = FireReach(ground);
        Check(aftermath.Waves.Count == 0 && late > 60f && late <= 91f, $"The wave finished with fires out to {late:0.0} cells");

        Check(Errors.Count == 0, Errors.Count == 0 ? "No errors logged" : "Errors: " + string.Join(" | ", Errors.Take(5)));
    }

    private float WpSmoke(IntVec3 c) => (float)AccessTools.Method(typeof(HelodGasDef).Assembly.GetType("Helodrace.HelodGasStore"), "DensityPercentAt")
        .Invoke(null, new object[] { c, map, HelodGasDefOf.HD_WhitePhosphorusSmokeGrid });

    private float FireReach(IntVec3 center) =>
        map.listerThings.AllThings.OfType<Fire>().Where(f => f.Spawned).Select(f => f.Position.DistanceTo(center)).DefaultIfEmpty(0f).Max();

    // A 3x3 room: walls of the given stuff around one open cell; hitPoints > 0 sets every wall to it.
    private void BuildRoom(IntVec3 center, ThingDef stuff, int hitPoints)
    {
        foreach (IntVec3 c in CellRect.CenteredOn(center, 1).EdgeCells)
        {
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, stuff), c, map);
            if (hitPoints > 0) wall.HitPoints = Math.Min(hitPoints, wall.MaxHitPoints);
        }
    }
}
