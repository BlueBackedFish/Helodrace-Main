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

    private static float Shot(Map map, IntVec3 cell, Faction faction, Func<float> call)
    {
        Type context = typeof(TargetAcquisition).Assembly.GetType("Helodrace.Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition");
        AccessTools.Field(context, "shotMap").SetValue(null, map);
        AccessTools.Field(context, "shotCell").SetValue(null, cell);
        AccessTools.Field(context, "shotFaction").SetValue(null, faction);
        try { return call(); }
        finally { AccessTools.Field(context, "shotMap").SetValue(null, null); AccessTools.Field(context, "shotFaction").SetValue(null, null); }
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

        // Target acquisition around the spot.
        Check(Near(TargetAcquisition.ScatterFactor(map, target.Position, Faction.OfPlayer), 0.35f), "Scatter is 35% at the spot");
        Check(Near(TargetAcquisition.ScatterFactor(map, target.Position + new IntVec3(0, 0, 3), Faction.OfPlayer), 0.525f), "Scatter is 52.5% 3 cells from the spot");
        Check(Near(TargetAcquisition.ScatterFactor(map, target.Position + new IntVec3(0, 0, 7), Faction.OfPlayer), 1f), "Scatter is unchanged 7 cells from the spot");
        Check(Near(TargetAcquisition.ScatterFactor(map, target.Position, null), 0.35f) && TargetAcquisition.ScatterFactor(map, target.Position, Faction.OfPlayer) < 1f,
            "Any-faction and own-faction queries see the spot");

        ThingDef mortarDef = Def<ThingDef>("HD_Building_M1_81mmMortar");
        Thing mortar = ThingMaker.MakeThing(mortarDef, GenStuff.DefaultStuffFor(mortarDef));
        VerbProperties verb = mortarDef.building.turretGunDef.Verbs.First();
        caller.skills.GetSkill(SkillDefOf.Shooting).Level = 0;
        float crewFactor = verb.GetForceMissFactorFor(mortar, caller);
        Check(!Near(crewFactor, 1f), "An unskilled crew widens mortar scatter outside acquisition (" + crewFactor.ToString("0.###") + ")");
        Check(Near(Shot(map, target.Position + new IntVec3(30, 0, 0), Faction.OfPlayer, () => verb.GetForceMissFactorFor(mortar, caller)), crewFactor),
            "A shot outside acquisition keeps the crew's factor");
        Check(Near(Shot(map, target.Position + new IntVec3(4, 0, 0), Faction.OfPlayer, () => verb.GetForceMissFactorFor(mortar, caller)), 1f),
            "A shot near the spot ignores the crew's factor");
        IntVec3 far = new IntVec3(30, 0, 0);
        Check(Near(Shot(map, target.Position, Faction.OfPlayer, () => VerbUtility.CalculateAdjustedForcedMiss(10f, far)), 3.5f),
            "Forced-miss radius 10 becomes 3.5 at the spot");
        Faction other = Find.FactionManager.AllFactions.First(f => f != Faction.OfPlayer && !f.Hidden);
        Check(Near(Shot(map, target.Position, other, () => VerbUtility.CalculateAdjustedForcedMiss(10f, far)), 10f),
            "Another faction's fire gains nothing from the spot");
        Check(Enumerable.Range(0, 200).All(_ => LongRangeFireUtility.ScatterCell(target.Position, map, 10f).DistanceTo(target.Position) <= 3.5f + 0.01f),
            "Long-range fire at the spot scatters within 3.5 of 10 cells");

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
        Check(Helodrace.LaserDesignation.TryGetSpotOn(map, ground, Faction.OfPlayer, out spot) && !spot.Target.HasThing
            && Near(TargetAcquisition.ScatterFactor(map, ground, Faction.OfPlayer), 0.35f), "A cell can be lased and is acquired");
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

        // Drawing ran for every frame above.
        Check(Errors.Count == 0, "No errors were logged" + (Errors.Count == 0 ? "" : ": " + string.Join(" | ", Errors.Take(3))));
    }
}
