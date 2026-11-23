using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.LaserDesignation;

// Actual 1.7 check: laser spots on a person, an object and a cell; target acquisition for indirect fire; CAS laser
// guidance and AGM-114K homing on a ground spot.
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
    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdLaserDesignation", out output)) return;
        started = true;
        try
        {
            map = Find.CurrentMap; Find.TickManager.Pause();
            DebugSettings.enableStoryteller = false; DebugSettings.enableRandomMentalStates = false;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 laser designation checks\n");
            new Harmony("helodrace.tests.laserdesignation").Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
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
        pawn.drafter.Drafted = true;
        return pawn;
    }

    private void Clear(CellRect rect)
    {
        foreach (IntVec3 c in rect.ClipInsideMap(map))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t is not Pawn && t.def.destroyable) t.Destroy();
            map.fogGrid.Unfog(c);
            map.roofGrid.SetRoof(c, null);
        }
    }

    private IEnumerable<int> Acquisition(Pawn other, IntVec3 origin)
    {
        // A controlled operator: generated colonists can have Shooting disabled or poor eyes.
        Pawn op = null;
        for (int i = 0; i < 50 && (op == null || op.skills.GetSkill(SkillDefOf.Shooting).TotallyDisabled); i++)
        {
            op = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false));
        }
        GenSpawn.Spawn(op, origin + new IntVec3(-4, 0, -2), map);
        op.drafter.Drafted = true;
        // Device figures from XML.
        float Q(string def) => Def<ThingDef>(def).GetModExtension<TargetAcquisitionDeviceExtension>()?.quality ?? -1f;
        float R(string def) => Def<ThingDef>(def).GetModExtension<TargetAcquisitionDeviceExtension>()?.range ?? -1f;
        Check(Near(Q("HD_Apparel_LaserRangefinder"), 0.9f) && Near(R("HD_Apparel_LaserRangefinder"), 0f)
            && Near(Q("HD_Apparel_ANPEQ1C"), 0.95f) && Q("HD_Apparel_IZLIDUltra") < 0f
            && Near(R("HD_FPVModule_TargetAcquisition"), 60f) && Near(R("HD_RQ11Raven"), 100f) && Near(R("HD_MQ1Predator"), 0f),
            "Devices: rangefinder 90%, AN/PEQ-1C 95%, IZLID none; FPV 60, RQ-11 100, MQ-1 unlimited");

        op.health.RemoveAllHediffs();
        Thing rangefinder = ThingMaker.MakeThing(Def<ThingDef>("HD_Apparel_LaserRangefinder"));
        op.inventory.innerContainer.TryAdd(rangefinder);
        Check(op.GetGizmos().OfType<Command_Action>().Any(c => c.defaultLabel == "HD_Acquire_Label".Translate().ToString()),
            "A colonist carrying a rangefinder has the Acquire target gizmo");
        op.skills.GetSkill(SkillDefOf.Shooting).Level = 20;
        float best = TargetAcquisition.Quality(op, rangefinder);
        op.skills.GetSkill(SkillDefOf.Shooting).Level = 0;
        float worst = TargetAcquisition.Quality(op, rangefinder);
        Check(Near(best, 0.9f) && Near(worst, 0.54f), "Quality follows the operator: " + best.ToString("0.###") + " at Shooting 20, " + worst.ToString("0.###") + " at 0");

        // A measurement by job; the true position lies within the error radius of the chosen point.
        op.skills.GetSkill(SkillDefOf.Shooting).Level = 20;
        IntVec3 point = origin + new IntVec3(-12, 0, -10); // west of the wall built above
        Check(TargetAcquisition.CanAcquire(op, rangefinder, point, map, out _), "The rangefinder can measure a point in sight");
        TargetAcquisition.Order(op, rangefinder, point, map);
        Check(op.CurJobDef == TargetAcquisition.JobDef, "Acquisition runs as an ordered job");
        yield return TargetAcquisition.WorkTicks - 20;
        Check(TargetAcquisition.Points(map).Count == 0, "Nothing is acquired before the work is done");
        yield return 40;
        AcquiredTarget measured = TargetAcquisition.Points(map).SingleOrDefault();
        Check(measured != null && measured.designated == point && Near(measured.quality, 0.9f) && measured.faction == Faction.OfPlayer
            && measured.Offset.LengthHorizontal <= TargetAcquisition.ErrorRadius(0.9f) + 0.71f,
            "Acquired after the work, quality 90%, true position " + measured?.Offset + " within " + TargetAcquisition.ErrorRadius(0.9f) + " cells");

        // Low quality: one random offset per measurement, up to 20 cells x the loss.
        List<float> offsets = new();
        for (int i = 0; i < 40; i++)
        {
            IntVec3 cell = origin + new IntVec3(-20 + (i % 8) * 9, 0, 20 + (i / 8) * 9);
            AcquiredTarget sample = TargetAcquisition.Register(map, cell, 0.5f, Faction.OfPlayer);
            offsets.Add(sample.Offset.LengthHorizontal);
        }
        Check(offsets.All(d => d <= 10f + 0.71f) && offsets.Max() > 4f && offsets.Distinct().Count() > 5,
            "Quality 50% puts the true position up to 10 cells off, at random (max " + offsets.Max().ToString("0.0") + ")");
        TargetAcquisition.Register(map, point + new IntVec3(2, 0, 0), 0.9f, Faction.OfPlayer);
        Check(TargetAcquisition.Points(map).Count(t => t.designated.InHorDistOf(point, TargetAcquisition.Radius)) == 1,
            "A new measurement replaces the faction's old point within 8 cells");
        TargetAcquisition.Points(map).Clear();

        // A real mortar's shot aimed near a point is laid on the true position.
        AcquiredTarget fixedPoint = new AcquiredTarget { designated = point, actual = point + new IntVec3(5, 0, 0), quality = 0.75f, faction = Faction.OfPlayer, acquiredTick = Find.TickManager.TicksGame };
        TargetAcquisition.Points(map).Add(fixedPoint);
        ThingDef mortarDef = Def<ThingDef>("HD_Building_M1_81mmMortar");
        IntVec3 gunCell = origin + new IntVec3(-25, 0, 12);
        Clear(CellRect.CenteredOn(gunCell, 2));
        var mortar = (Building_TurretGun)GenSpawn.Spawn(ThingMaker.MakeThing(mortarDef, GenStuff.DefaultStuffFor(mortarDef)), gunCell, map);
        mortar.SetFaction(Faction.OfPlayer);
        var verb = (Verb_LaunchProjectile)mortar.AttackVerb;
        Pawn crew = op;
        crew.skills.GetSkill(SkillDefOf.Shooting).Level = 0;
        float crewFactor = verb.verbProps.GetForceMissFactorFor(mortar, crew);
        var context = typeof(Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition);
        var forcedMissTarget = AccessTools.Method(typeof(Verb_LaunchProjectile), "GetForcedMissTarget");
        void Aim(IntVec3 cell)
        {
            AccessTools.Field(typeof(Verb), "currentTarget").SetValue(verb, new LocalTargetInfo(cell));
            Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.Prefix(verb);
        }
        try
        {
            Aim(point + new IntVec3(0, 0, 3));
            Check(AccessTools.Field(context, "shotPoint").GetValue(null) == fixedPoint, "A mortar aimed 3 cells from the point uses it");
            Check(Near(verb.verbProps.GetForceMissFactorFor(mortar, crew), 1f) && !Near(crewFactor, 1f),
                "The unskilled crew's factor " + crewFactor.ToString("0.###") + " is ignored");
            float radius = VerbUtility.CalculateAdjustedForcedMiss(10f, new IntVec3(30, 0, 0));
            Check(Near(radius, 10f * (0.35f + 0.35f * 3f / 8f)), "Forced miss 10 becomes " + radius.ToString("0.###") + " 3 cells from the point");
            IntVec3 trueAim = point + new IntVec3(0, 0, 3) + fixedPoint.Offset;
            List<IntVec3> impacts = Enumerable.Range(0, 120).Select(_ => (IntVec3)forcedMissTarget.Invoke(verb, new object[] { radius })).ToList();
            Check(impacts.All(c => c.DistanceTo(trueAim) <= radius + 0.01f) && impacts.Average(c => c.x) > point.x + 3f,
                "Shells fall around the aim moved 5 cells east by the acquisition error");
        }
        finally { Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.Finalizer(); }
        try
        {
            Aim(point + new IntVec3(0, 0, 9));
            Check(AccessTools.Field(context, "shotPoint").GetValue(null) == null && Near(verb.verbProps.GetForceMissFactorFor(mortar, crew), crewFactor),
                "Aimed 9 cells away, the shot is not acquired and keeps the crew's factor");
        }
        finally { Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.Finalizer(); }
        mortar.SetFaction(Find.FactionManager.AllFactions.First(f => f != Faction.OfPlayer && !f.Hidden && f.def.humanlikeFaction));
        try
        {
            Aim(point);
            Check(AccessTools.Field(context, "shotPoint").GetValue(null) == null, "Another faction's gun gains nothing from the point");
        }
        finally { Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.Finalizer(); }
        Check(Enumerable.Range(0, 200).All(_ => LongRangeFireUtility.ScatterCell(point, map, 10f).DistanceTo(fixedPoint.actual) <= 3.5f + 0.01f),
            "Long-range fire at the point scatters within 3.5 of 10 cells around the true position");
        mortar.Destroy();
        TargetAcquisition.Points(map).Clear();

        // RQ-11: the tablet operator measures within 100 cells of the drone.
        Thing ravenItem = ThingMaker.MakeThing(Def<ThingDef>(RavenUav.ItemDefName));
        var raven = (RavenUav)GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>(RavenUav.FlyingDefName)), op.Position, map);
        raven.Launch(ravenItem, op, null, op.Position);
        yield return 5;
        IntVec3 near = raven.Position + new IntVec3(0, 0, 90), farCell = raven.Position + new IntVec3(0, 0, 110);
        map.fogGrid.Unfog(near); map.fogGrid.Unfog(farCell);
        Check(near.InBounds(map) && farCell.InBounds(map) && TargetAcquisition.CanAcquire(op, raven, near, map, out _)
            && !TargetAcquisition.CanAcquire(op, raven, farCell, map, out _) && !TargetAcquisition.CanAcquire(other, raven, near, map, out _),
            "RQ-11: its operator measures 90 cells out, not 110; another colonist cannot");
        Check(Near(TargetAcquisition.Quality(op, raven), 0.75f * TargetAcquisition.OperatorFactor(op)), "RQ-11 quality is 75% times the operator's");
        raven.Destroy();

        // FPV with the acquisition module: 60 cells from the hovering drone, any colonist on the map.
        var ground = (Building_FpvDrone)ThingMaker.MakeThing(Def<ThingDef>("HD_FPVDrone"));
        ground.SetFaction(Faction.OfPlayer);
        AccessTools.Field(typeof(Building_FpvDrone), "module").SetValue(ground, FpvModule.TargetAcquisition);
        var fpv = (FpvDrone)GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>(FpvDrone.FlyingDefName)), origin, map);
        fpv.Launch(ground, origin);
        yield return 40;
        IntVec3 fpvNear = fpv.Position + new IntVec3(55, 0, 0), fpvFar = fpv.Position + new IntVec3(0, 0, -65);
        map.fogGrid.Unfog(fpvNear); map.fogGrid.Unfog(fpvFar);
        Check(fpv.IsSpotting && TargetAcquisition.CanAcquire(other, fpv, fpvNear, map, out _) && !TargetAcquisition.CanAcquire(other, fpv, fpvFar, map, out _),
            "FPV: measures 55 cells out, not 65");
        fpv.Destroy();

        // MQ-1: a colonist walks to the powered ground station and measures a point anywhere under the aircraft.
        ThingDef stationDef = Def<ThingDef>("HD_CrowsComputer");
        Thing station = GenSpawn.Spawn(ThingMaker.MakeThing(stationDef, GenStuff.DefaultStuffFor(stationDef)), origin + new IntVec3(-20, 0, 20), map);
        station.SetFaction(Faction.OfPlayer);
        station.TryGetComp<CompPowerTrader>().PowerOn = true;
        ThingDef mq1Def = Def<ThingDef>(Building_Mq1.DefName);
        IntVec3 pad = origin + new IntVec3(-26, 0, -26);
        var parked = (Building_Mq1)GenSpawn.Spawn(ThingMaker.MakeThing(mq1Def, GenStuff.DefaultStuffFor(mq1Def)), pad, map, Rot4.East);
        parked.SetFaction(Faction.OfPlayer);
        parked.Fuel.Refuel(parked.Fuel.Props.fuelCapacity);
        parked.TakeOff(origin);
        PredatorUav uav = null;
        for (int i = 0; i < 60 && uav?.CanTakeCommands != true; i++)
        {
            yield return 100;
            uav = map.listerThings.ThingsOfDef(Def<ThingDef>(PredatorUav.FlyingDefName)).OfType<PredatorUav>().FirstOrDefault();
        }
        Check(uav != null && uav.CanTakeCommands && TargetAcquisition.StationAircraft(station) == uav, "The MQ-1 is airborne and flown from the station");
        IntVec3 corner = new IntVec3(12, 0, 12);
        map.fogGrid.Unfog(corner);
        bool canAcquire = TargetAcquisition.CanAcquire(op, station, corner, map, out string why);
        Check(!corner.InHorDistOf(uav.Position, 100f) && canAcquire,
            "MQ-1 measures a point " + corner.DistanceTo(uav.Position).ToString("0") + " cells from the aircraft" + (why == null ? "" : ": " + why));
        Check(Near(TargetAcquisition.Quality(op, station), 0.95f * TargetAcquisition.OperatorFactor(op)), "MQ-1 quality is 95% times the operator's");
        TargetAcquisition.Order(op, station, corner, map);
        string last = "";
        for (int i = 0; i < 40 && !TargetAcquisition.Points(map).Any(t => t.designated == corner); i++)
        {
            yield return 100;
            TargetAcquisition.CanAcquire(op, station, corner, map, out string r);
            last = " (job " + op.CurJobDef?.defName + " at " + op.Position + ", station " + station.InteractionCell + ", " + (r ?? "can acquire") + ")";
        }
        Check(TargetAcquisition.Points(map).Any(t => t.designated == corner) && op.Position.DistanceTo(station.Position) < 4f,
            "The operator walked to the station and acquired the far point" + last);
    }

    private IEnumerable<int> Run()
    {
        IntVec3 origin = map.Center;
        Clear(CellRect.CenteredOn(origin, 30));
        Pawn lasing = Colonist(origin);
        Pawn caller = Colonist(origin + new IntVec3(-2, 0, 0));
        Pawn target = Colonist(origin + new IntVec3(14, 0, 0));
        target.drafter.Drafted = false;
        // Test colonists are not Helod and cannot wear the belt kit; a designator in the inventory counts too.
        Thing soflam = ThingMaker.MakeThing(Def<ThingDef>("HD_Apparel_ANPEQ1C"));
        lasing.inventory.innerContainer.TryAdd(soflam);

        // Gizmo and ordering.
        Check(lasing.GetGizmos().OfType<Command_Action>().Any(c => c.defaultLabel == "HD_Laser_Designate_Label".Translate().ToString()),
            "A colonist carrying a designator has the Lase target gizmo");
        Check(!caller.GetGizmos().OfType<Command_Action>().Any(c => c.defaultLabel == "HD_Laser_Designate_Label".Translate().ToString()),
            "A colonist without a designator has no Lase target gizmo");
        Check(Helodrace.LaserDesignation.CanLase(lasing, target) && !Helodrace.LaserDesignation.CanLase(caller, target),
            "Only the colonist holding a designator can lase");
        Helodrace.LaserDesignation.OrderLase(lasing, target);
        Check(lasing.CurJobDef == Helodrace.LaserDesignation.JobDef, "Lasing runs as an ordered job");
        Check(Helodrace.LaserDesignation.AnySpot(map, Faction.OfPlayer), "A spot shows at once while the game is paused");
        yield return 60;
        Check(Helodrace.LaserDesignation.TryGetSpotOf(lasing, out LaserSpot spot) && spot.Target.Thing == target && spot.Device == soflam
            && Near(spot.Props.baseGuidanceChance, 0.97f), "The spot holds on the person after 60 ticks, with the AN/PEQ-1C's figures");
        Check(lasing.Position == origin, "The lasing colonist stays in place");

        Check(!TargetAcquisition.TryGetPoint(map, target.Position, Faction.OfPlayer, out _, out _),
            "A laser spot alone is not an acquired target");

        // The spot follows the person.
        target.Position = target.Position + new IntVec3(0, 0, 2);
        target.Notify_Teleported();
        yield return 2;
        Check(Helodrace.LaserDesignation.TryGetSpotOf(lasing, out spot) && spot.Cell == target.Position, "The spot follows the person who moved");

        // CAS laser guidance from a caller who is not lasing.
        var plan = new HelodCasAttackPlan(new IntVec3(1, 0, target.Position.z), target.Position, HelodCasGuidanceMode.Laser, map, 8f, 3f,
            HelodCasAttackKind.GBU54, HelodCasAircraftKind.A10C);
        plan.SetLaserDesignator(lasing);
        Check(HelodCasSupportUtility.TryGetLaserGuidance(plan, map, out LaserSpot guided) && guided.Designator == lasing,
            "CAS laser guidance finds the spot of the plan's designator");
        float chance = HelodCasSupportUtility.GuidanceSuccessChance(plan, caller, map, 0);
        Check(chance > 0.9f && chance <= 0.97f, "CAS guidance chance comes from the lasing colonist's designator (" + chance.ToString("0.###") + ")");
        Check(Helodrace.LaserDesignation.TryGetSpotNear(map, target.Position + new IntVec3(2, 0, 1), Helodrace.LaserDesignation.SnapRadius, Faction.OfPlayer, out LaserSpot snapped)
            && snapped.Designator == lasing && !Helodrace.LaserDesignation.TryGetSpotNear(map, target.Position + new IntVec3(4, 0, 0), Helodrace.LaserDesignation.SnapRadius, Faction.OfPlayer, out _),
            "Clicking next to a spot picks it; 4 cells away does not");
        target.Position = target.Position + new IntVec3(0, 0, -2);
        target.Notify_Teleported();
        yield return 1;
        Check(plan.CurrentAimCell(map) == target.Position, "CAS aims where the spot is now");
        var cas = map.GetComponent<MapComponent_HelodCasSupport>();
        Check(cas.LaserSignalPhase(lasing, Find.TickManager.TicksGame, out _) == HelodCasLaserSignalPhase.None, "No IZLID pilot signal without a strike");

        // AGM-114K fired at the spot rides the ground laser.
        ThingDef missileDef = Def<ThingDef>("HD_AGM114K_Missile").projectileWhenLoaded;
        IntVec3 launch = target.Position + new IntVec3(0, 0, -45);
        Clear(CellRect.CenteredOn(launch, 2));
        var missile = (Projectile_Hellfire)GenSpawn.Spawn(missileDef, launch, map);
        missile.Launch(caller, launch.ToVector3Shifted(), target, target, ProjectileHitFlags.IntendedTarget, false);
        Check(AccessTools.Field(typeof(Projectile_Hellfire), "laserDesignator").GetValue(missile) == lasing, "AGM-114K fired at the spot takes the ground designator");
        caller.DeSpawn();
        yield return 3;
        Check(!missile.Destroyed && missile.GuidanceActive, "AGM-114K keeps homing on the spot after the launcher is gone");
        lasing.jobs.EndCurrentJob(JobCondition.InterruptForced);
        yield return 2;
        Check(!missile.Destroyed && !missile.GuidanceActive, "AGM-114K loses guidance when the spot goes out");
        Check(!HelodCasSupportUtility.TryGetLaserGuidance(plan, map, out _) && Near(HelodCasSupportUtility.GuidanceSuccessChance(plan, caller, map, 0), 0f),
            "CAS laser guidance fails without the spot");
        if (!missile.Destroyed) missile.Destroy();
        GenSpawn.Spawn(caller, origin + new IntVec3(-2, 0, 0), map);

        // A cell, then an object, then losing sight.
        IntVec3 ground = origin + new IntVec3(10, 0, 6);
        Helodrace.LaserDesignation.OrderLase(lasing, ground);
        yield return 10;
        Check(Helodrace.LaserDesignation.TryGetSpotOn(map, ground, Faction.OfPlayer, out spot) && !spot.Target.HasThing, "A cell can be lased");
        ThingDef wallDef = ThingDefOf.Wall;
        Thing crate = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Steel), origin + new IntVec3(8, 0, -4), map);
        Helodrace.LaserDesignation.OrderLase(lasing, crate);
        yield return 10;
        Check(Helodrace.LaserDesignation.TryGetSpotOn(map, crate, Faction.OfPlayer, out spot) && spot.Target.Thing == crate, "An object can be lased");
        foreach (int dz in new[] { -2, -1, 0, 1, 2, 3, 4, 5, 6 })
        {
            Thing piece = ThingMaker.MakeThing(wallDef, GenStuff.DefaultStuffFor(wallDef));
            GenSpawn.Spawn(piece, origin + new IntVec3(4, 0, -dz), map);
        }
        yield return 5;
        Check(lasing.CurJobDef != Helodrace.LaserDesignation.JobDef && !Helodrace.LaserDesignation.AnySpot(map, null),
            "Lasing stops when a wall blocks the line of sight");
        Check(!Helodrace.LaserDesignation.CanLase(lasing, crate), "A target behind a wall cannot be lased");

        foreach (int ticks in Acquisition(lasing, origin)) yield return ticks;

        // Drawing ran for every frame above.
        Check(Errors.Count == 0, "No errors were logged" + (Errors.Count == 0 ? "" : ": " + string.Join(" | ", Errors.Take(3))));
    }
}
