using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace.Ballistics;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.M47Dragon;

// Actual-game guided missile trace (Docs/Guided_Missile_Flight.md, Docs/Explosive_Warhead_Delivery.md):
// - the M47 fires at still and moving targets; a missile that misses must come down on the ground, never burst in the air;
// - a missile whose wire is cut flies on and falls;
// - test-only dive and overfly missiles strike the target from above;
// - a direct hit that kills keeps the following blast off the corpse, and a standing direct target takes only its blast share.
public sealed class Trace : GameComponent
{
    private const string DiveDef = "HDTest_DiveMissile";
    private const string OverflyDef = "HDTest_OverflyMissile";
    private static readonly string[] Scenarios =
    {
        "still30", "crossing30", "fleeing25", "approaching40", "sandbagTarget", "long44", "autoFire", "wireCut",
        "dive35", "overfly30", "javelin30", "tow2b30", "killedCorpse", "survivorShare",
    };
    private static readonly HashSet<string> MustHit = new HashSet<string> { "still30", "sandbagTarget", "long44", "dive35", "overfly30", "javelin30", "tow2b30" };

    internal static Trace Active;
    internal readonly List<(Projectile projectile, Thing hit, float descent, float altitude)> impacts = new();
    internal readonly List<(Thing victim, DamageDef def, float amount)> damage = new();
    internal static Func<Projectile, Thing, bool> DirectOverride;

    private bool started, complete;
    private int step, deadline, shot, flightTicks, cutTick;
    private string output;
    private Map map;
    private Pawn gunner, enemy, bystander;
    private ThingWithComps weapon, javelin;
    private Building_TurretGun towLauncher;
    private CompRecoillessWeapon comp;
    private ThingDef projectileDef;
    private Projectile_GuidedMissile missile;
    private Faction hostile;
    private LocalTargetInfo target;
    private readonly List<Thing> scenery = new();
    private readonly List<string> failures = new();
    private float peakAltitude, cutAltitude, lowestBeforeFuze = float.MaxValue;
    private UnityEngine.Vector3 cutPosition, lastPosition;
    private float lastAltitude;
    private bool altitudeFellAfterCut = true;

    public Trace(Game game) { }
    private void Write(string text) => File.AppendAllText(Path.Combine(output, "trace.txt"), text + "\n");
    private static void Body(Pawn p) { if (p.story != null && p.story.bodyType == null) p.story.bodyType = p.gender == Gender.Female ? BodyTypeDefOf.Female : BodyTypeDefOf.Male; }
    private static string V(UnityEngine.Vector3 v) => $"({v.x:F2},{v.z:F2})";
    private string Name => Scenarios[shot];
    private void Expect(bool ok, string text) { Write((ok ? "PASS: " : "FAIL: ") + Name + ": " + text); if (!ok) failures.Add(Name + ": " + text); }

    public override void GameComponentTick()
    {
        if (complete || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdM47Trace", out output)) return;
        try
        {
            if (!started) { started = true; Setup(); return; }
            Advance();
        }
        catch (Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
    }

    private void Setup()
    {
        map = Find.CurrentMap; DebugSettings.enableStoryteller = false; Active = this;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "trace.txt"), "Guided missile trace\n");
        var harmony = new Harmony("hd.tests.guidedmissiletrace");
        harmony.Patch(AccessTools.Method(typeof(Projectile_Explosive), "Impact"), prefix: new HarmonyMethod(typeof(Trace), nameof(RecordImpact)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)), prefix: new HarmonyMethod(typeof(Trace), nameof(RecordDamage)) { priority = Priority.Last });
        WarheadDelivery.DirectHitHandlers.Insert(0, (p, t) => DirectOverride != null && DirectOverride(p, t));

        foreach (Corpse c in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()) Body(c.InnerPawn);
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) { Body(p); p.Destroy(DestroyMode.Vanish); }
        foreach (IntVec3 c in CellRect.CenteredOn(map.Center, 50))
        {
            if (!c.InBounds(map)) continue;
            foreach (Thing t in c.GetThingList(map).ToList()) if (t is not Pawn && t.Spawned && t.def.destroyable) t.Destroy(DestroyMode.Vanish);
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null);
            map.fogGrid.Unfog(c);
        }
        projectileDef = DefDatabase<ThingDef>.GetNamed("HD_M222_Proj");
        weapon = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("HD_Gun_M47_Dragon"));
        comp = weapon.TryGetComp<CompRecoillessWeapon>();
        gunner = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer)); Body(gunner);
        GenSpawn.Spawn(gunner, map.Center, map);
        gunner.equipment.DestroyAllEquipment();
        gunner.inventory.innerContainer.ClearAndDestroyContents();
        gunner.equipment.AddEquipment(weapon);
        gunner.skills.GetSkill(SkillDefOf.Shooting).Level = 10;
        gunner.drafter.Drafted = true;
        javelin = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("HD_Gun_FGM148_Javelin"));
        hostile = Find.FactionManager.RandomEnemyFaction(false, false, true);
        Write($"gunner={gunner.Position} accuracy={gunner.GetStatValue(StatDefOf.ShootingAccuracyPawn):F2}");
        NextShot();
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
    }

    private static void RecordImpact(Projectile_Explosive __instance, Thing hitThing)
    {
        if (Active == null || !(__instance is Projectile_GuidedMissile m)) return;
        Active.impacts.Add((__instance, hitThing, m.FlightDescentDegrees, m.Altitude));
    }

    private static void RecordDamage(Thing __instance, DamageInfo dinfo)
    {
        if (Active == null || dinfo.Def == null) return;
        Active.damage.Add((__instance, dinfo.Def, dinfo.Amount));
    }

    private Pawn Enemy(IntVec3 cell, bool stun, PawnKindDef kind = null)
    {
        Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind ?? PawnKindDefOf.Villager, hostile)); Body(p);
        GenSpawn.Spawn(p, cell, map); p.equipment?.DestroyAllEquipment(); scenery.Add(p);
        if (stun) p.stances.stunner.StunFor(6000, null, false, false);
        return p;
    }

    private void Build(ThingDef def, IntVec3 cell)
    {
        Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? ThingDefOf.Steel : null); t.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(t, cell, map); scenery.Add(t);
    }

    private void Walk(Pawn p, IntVec3 to)
    {
        Job go = JobMaker.MakeJob(JobDefOf.Goto, to); go.locomotionUrgency = LocomotionUrgency.Sprint; go.expiryInterval = -1;
        p.jobs.StartJob(go, JobCondition.InterruptForced);
    }

    private CompRecoillessWeapon CurrentLauncher => gunner.equipment.Primary.TryGetComp<CompRecoillessWeapon>();

    private void Equip(ThingWithComps w)
    {
        if (gunner.equipment.Primary == w) return;
        if (gunner.equipment.Primary != null) gunner.equipment.Remove(gunner.equipment.Primary);
        gunner.equipment.AddEquipment(w);
        gunner.drafter.Drafted = true;
    }

    private void Launch(string defName, IntVec3 from)
    {
        var p = (Projectile)GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed(defName), from, map);
        p.Launch(gunner, from.ToVector3Shifted(), target, target, ProjectileHitFlags.IntendedTarget, false);
    }

    private void Reset()
    {
        foreach (Thing t in scenery) if (!t.Destroyed) t.Destroy(DestroyMode.Vanish);
        foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).ToList()) t.Destroy();
        scenery.Clear();
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) if (p != gunner) p.Destroy(DestroyMode.Vanish);
        impacts.Clear(); damage.Clear(); DirectOverride = null;
        peakAltitude = 0f; lowestBeforeFuze = float.MaxValue; cutTick = -1; altitudeFellAfterCut = true; bystander = null;
        foreach (Hediff h in gunner.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) gunner.health.RemoveHediff(h);
        gunner.jobs.EndCurrentJob(JobCondition.InterruptForced);
        gunner.Position = map.Center; gunner.Notify_Teleported();
        gunner.drafter.Drafted = true;
    }

    private void NextShot()
    {
        Reset();
        if (shot >= Scenarios.Length)
        {
            complete = true;
            if (failures.Count > 0) { Write("FAIL: " + string.Join("; ", failures)); Waylith.EngineApplication.Instance.Quit(1); return; }
            Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); return;
        }
        IntVec3 c0 = map.Center;
        enemy = null;
        bool fireM47 = true;
        switch (Name)
        {
            case "still30": enemy = Enemy(c0 + new IntVec3(0, 0, 30), true); break;
            case "crossing30": enemy = Enemy(c0 + new IntVec3(-15, 0, 30), false); Walk(enemy, c0 + new IntVec3(25, 0, 30)); break;
            case "fleeing25": enemy = Enemy(c0 + new IntVec3(0, 0, 25), false); Walk(enemy, c0 + new IntVec3(0, 0, 44)); break;
            case "approaching40": enemy = Enemy(c0 + new IntVec3(0, 0, 40), false); Walk(enemy, c0 + new IntVec3(0, 0, 8)); break;
            case "sandbagTarget":
                foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(new TargetInfo(c0 + new IntVec3(0, 0, 30), map))) if (c.z < c0.z + 30) Build(ThingDefOf.Sandbags, c);
                enemy = Enemy(c0 + new IntVec3(0, 0, 30), true); break;
            case "long44": enemy = Enemy(c0 + new IntVec3(0, 0, 44), true); break;
            case "autoFire": enemy = Enemy(c0 + new IntVec3(10, 0, 30), false); Walk(enemy, c0 + new IntVec3(-10, 0, 35)); break;
            case "wireCut": enemy = Enemy(c0 + new IntVec3(0, 0, 44), true); break;
            case "dive35": enemy = Enemy(c0 + new IntVec3(0, 0, 35), true); fireM47 = false; break;
            case "overfly30": enemy = Enemy(c0 + new IntVec3(0, 0, 30), true); fireM47 = false; break;
            case "javelin30": enemy = Enemy(c0 + new IntVec3(0, 0, 30), true); Equip(javelin); break;
            case "tow2b30":
                enemy = Enemy(c0 + new IntVec3(0, 0, 30), true); fireM47 = false;
                towLauncher = (Building_TurretGun)ThingMaker.MakeThing(ThingDef.Named("HD_Building_M220TOW"));
                towLauncher.SetFaction(Faction.OfPlayer); GenSpawn.Spawn(towLauncher, c0 + new IntVec3(-4, 0, 0), map); scenery.Add(towLauncher);
                break;
            case "killedCorpse":
            case "survivorShare":
                enemy = Enemy(c0 + new IntVec3(0, 0, 12), true);
                bystander = Enemy(c0 + new IntVec3(1, 0, 12), true);
                fireM47 = false; break;
        }
        target = new LocalTargetInfo(enemy);
        Write($"--- shot {shot} {Name} enemy={enemy.Position} dist={enemy.Position.DistanceTo(gunner.Position):F1}");
        missile = null; flightTicks = 0; step = 1; deadline = GenTicks.TicksGame + 1200;
        if (Name == "killedCorpse" || Name == "survivorShare") { Deliver(); step = 4; deadline = GenTicks.TicksGame + 60; return; }
        if (Name == "tow2b30")
        {
            // The M220 accepts the TOW 2B round and fires its missile; launched from the building so the wire has a source.
            var round = DefDatabase<ThingDef>.GetNamed("HD_BGM71F_Round");
            Expect(towLauncher.gun.def.building.fixedStorageSettings.filter.Allows(round), "the M220 accepts the TOW 2B round");
            var p = (Projectile)GenSpawn.Spawn(round.projectileWhenLoaded, towLauncher.Position, map);
            p.Launch(towLauncher, towLauncher.DrawPos, target, target, ProjectileHitFlags.IntendedTarget, false);
            return;
        }
        if (!fireM47) { Launch(Name == "dive35" ? DiveDef : OverflyDef, c0); return; }
        if (Name != "javelin30") Equip(weapon);
        CurrentLauncher.Load();
        if (Name != "autoFire")
        {
            Job attack = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
            attack.endIfCantShootTargetFromCurPos = false;
            gunner.jobs.TryTakeOrderedJob(attack, JobTag.Misc);
        }
    }

    // Warhead delivery on its own: an M222 bursts against the target in its cell, with the direct strike replaced by a
    // deterministic one (kill, or nothing) so the following blast is what is measured.
    private void Deliver()
    {
        bool kill = Name == "killedCorpse";
        DirectOverride = (p, t) => { if (t == enemy && kill) enemy.Kill(null); return t == enemy; };
        var p = (Projectile)GenSpawn.Spawn(projectileDef, enemy.Position, map);
        p.Launch(gunner, enemy.Position.ToVector3Shifted(), target, target, ProjectileHitFlags.IntendedTarget, false);
        AccessTools.Method(typeof(Projectile_Explosive), "Impact").Invoke(p, new object[] { enemy, false });
        DirectOverride = null;
    }

    // The explosion spreads over several ticks; measured once it has finished.
    private void EvaluateDelivery()
    {
        bool kill = Name == "killedCorpse";
        float Blast(Thing victim) => damage.Where(d => d.victim == victim && d.def == DamageDefOf.Bomb).Sum(d => d.amount);
        float onBystander = Blast(bystander);
        Expect(onBystander > 0f, "the blast struck a bystander beside the target (" + onBystander.ToString("F1") + ")");
        if (kill)
        {
            Corpse corpse = enemy.Corpse;
            Expect(enemy.Dead && corpse != null && corpse.Spawned, "the direct hit killed the target and left its corpse");
            Expect(corpse != null && Blast(corpse) == 0f && corpse.HitPoints == corpse.MaxHitPoints,
                "the following blast did not touch the corpse (" + (corpse == null ? "none" : Blast(corpse) + " dmg, " + corpse.HitPoints + "/" + corpse.MaxHitPoints) + ")");
        }
        else
        {
            float onTarget = Blast(enemy);
            float share = projectileDef.GetModExtension<WarheadDeliveryExtension>().directTargetBlastShare;
            Expect(onTarget > 0f && Math.Abs(onTarget - onBystander * share) <= onBystander * 0.05f + 0.5f,
                $"the standing direct target took only its blast share ({onTarget:F1} vs bystander {onBystander:F1} x {share:F2})");
        }
    }

    private void Advance()
    {
        if (step == 1)
        {
            missile = map.listerThings.AllThings.OfType<Projectile_GuidedMissile>().FirstOrDefault();
            if (missile != null) { Write($"launch alt={missile.Altitude:F2} speed={missile.Speed:F2}"); step = 2; }
            else if (GenTicks.TicksGame > deadline) { Expect(false, $"no launch; job={gunner.CurJobDef} stance={gunner.stances.curStance} loaded={comp.Loaded}"); shot++; step = 3; deadline = GenTicks.TicksGame + 10; }
            return;
        }
        if (step == 2)
        {
            if (missile.Destroyed) { Ended(); return; }
            lastPosition = missile.ExactPosition; lastAltitude = missile.Altitude;
            peakAltitude = Math.Max(peakAltitude, lastAltitude);
            if (Name == "overfly30" && (lastPosition - enemy.DrawPos).MagnitudeHorizontal() < 6f) lowestBeforeFuze = Math.Min(lowestBeforeFuze, lastAltitude);
            if (Name == "wireCut" && flightTicks == 25 && missile is Projectile_M47Dragon dragon)
            {
                dragon.SeverGuidanceWire();
                cutTick = flightTicks; cutAltitude = missile.Altitude; cutPosition = lastPosition;
            }
            if (cutTick >= 0 && flightTicks > cutTick + 30 && lastAltitude > cutAltitude + 0.05f) altitudeFellAfterCut = false;
            if (flightTicks < 20 || flightTicks % 10 == 0)
                Write($"  t={flightTicks} pos={V(lastPosition)} alt={lastAltitude:F2} speed={missile.Speed:F2} heading={missile.FlightHeadingDegrees:F0} descent={missile.FlightDescentDegrees:F0} guided={missile.GuidanceActive} enemy={V(enemy.DrawPos)}");
            flightTicks++;
            return;
        }
        if (step == 4 && GenTicks.TicksGame > deadline) { EvaluateDelivery(); shot++; NextShot(); return; }
        if (step == 3 && GenTicks.TicksGame > deadline) NextShot();
    }

    private void Ended()
    {
        var impact = impacts.LastOrDefault(i => i.projectile == missile);
        float miss = (lastPosition - enemy.DrawPos).MagnitudeHorizontal();
        Write($"END after {flightTicks} ticks near {V(lastPosition)} alt={impact.altitude:F2} descent={impact.descent:F0} hit={impact.hit?.def.defName ?? "ground"} peak={peakAltitude:F2}, from target {miss:F1}");
        Expect(impacts.Any(i => i.projectile == missile), "the missile burst (impact recorded)");
        bool onTarget = impact.hit == enemy || miss <= 2f;
        Expect(onTarget || impact.hit != null || impact.altitude <= 0.05f, "a missile that misses comes down on the ground or an obstacle, not in the air");
        if (MustHit.Contains(Name)) Expect(onTarget, "struck the target");
        switch (Name)
        {
            case "wireCut":
                float flown = (lastPosition - cutPosition).MagnitudeHorizontal();
                Expect(!onTarget && impact.hit == null && impact.altitude <= 0.05f, "after the wire was cut the missile fell to the ground short of the target");
                Expect(flown >= 3f && flown < 30f, "it flew on " + flown.ToString("F1") + " cells before landing");
                Expect(altitudeFellAfterCut, "it sank without its steering pulses");
                break;
            case "dive35":
                Expect(peakAltitude > 6f, "the dive missile lofted first (peak " + peakAltitude.ToString("F1") + ")");
                Expect(impact.hit == enemy && impact.descent >= 30f, "it struck the target steeply from above (" + impact.descent.ToString("F0") + " deg)");
                break;
            case "javelin30":
                Expect(missile.def.defName == "HD_FGM148_Proj", "the Javelin fired its FGM-148");
                Expect(peakAltitude > 6f, "the Javelin lofted first (peak " + peakAltitude.ToString("F1") + ")");
                Expect(impact.hit == enemy && impact.descent >= 30f, "the Javelin struck the target from above (" + impact.descent.ToString("F0") + " deg)");
                break;
            case "tow2b30":
                Expect(missile.def.defName == "HD_BGM71F_Proj" && missile.GuidanceActive, "the TOW 2B flew under wire guidance from the M220");
                Expect(impact.hit == enemy && impact.descent >= 89f, "the TOW 2B fired straight down into the target (" + impact.descent.ToString("F0") + " deg)");
                break;
            case "overfly30":
                Expect(impact.hit == enemy && impact.descent >= 89f, "the overfly warhead fired straight down into the target (" + impact.descent.ToString("F0") + " deg)");
                Expect(lowestBeforeFuze > Projectile_GuidedMissile.TargetTop(enemy), "it passed above the target's top (" + lowestBeforeFuze.ToString("F2") + ")");
                break;
        }
        gunner.jobs.EndCurrentJob(JobCondition.InterruptForced);
        shot++; step = 3; deadline = GenTicks.TicksGame + 200;
    }
}
