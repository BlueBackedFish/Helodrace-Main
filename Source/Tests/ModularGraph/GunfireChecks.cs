using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;
using Verse.Sound;

namespace Helodrace.Tests.ModularGraph;

// Procedural gunfire on the mod's ordinary guns and turret guns: every covered gun carries
// real-world settings, its vanilla sound and flash are off, guns sharing a setting share a
// clip, and live shots from pawns and a turret play the report, the crack and the effects.
public sealed partial class Checks
{
    static readonly string[] CoveredGuns =
    {
        "HD_Gun_Glock19Gen5_Weapon", "HD_Gun_M1A1Harrington_Weapon", "HD_Gun_M3A1_Weapon", "HD_Gun_M1A1Carbine_Weapon",
        "HD_Gun_M2Carbine_Weapon", "HD_Gun_M1Garand_Weapon", "HD_Gun_M1D_Weapon", "HD_Gun_M1918A2HAR_Weapon",
        "HD_Gun_M1919A6LMG_Weapon", "HD_Gun_M60E3_Weapon", "HD_Gun_SprMThree_Weapon", "HD_Gun_M1903A4_Weapon",
        "HD_Gun_M1903Pedersen_Weapon", "HD_Gun_KragJorgensen_Weapon", "HD_Gun_WinMNinetyFive_Weapon", "HD_Gun_M1897_Weapon",
        "HD_Gun_WinM1887_Weapon", "HD_Gun_ColtSAA_Weapon", "HD_Gun_ColtArmyModel1860_Weapon", "HD_Gun_SWModelThree_Weapon",
        "HD_Gun_Henry_Weapon", "HD_Gun_SprMOne_Weapon", "HD_Gun_SprMThreeHigh_Weapon", "HD_Gun_M1917HMG_TurretGun",
        "HD_Gun_M2HB_TurretGun", "HD_Gun_CrowsII", "HD_Gun_CrowsII_M240B", "HD_Gun_CrowsII_M249Weapon", "HD_Gun_M167VADS_TurretGun",
    };

    // Tree-modded modular weapons keep their own sound path (the AR-15 rifles are graph rifles and make their own).
    static readonly string[] ModularGuns = { "HD_Gun_M249_Weapon", "HD_Gun_M1911_Weapon", "HD_Gun_M14_Weapon" };

    static ProceduralGunfireExtension Gunfire(string gun) => Def<ThingDef>(gun).GetModExtension<ProceduralGunfireExtension>();

    IEnumerable<int> GunfireChecks(Map map, IntVec3 spot)
    {
        List<string> covered = DefDatabase<ThingDef>.AllDefs.Where(d => d.HasModExtension<ProceduralGunfireExtension>()).Select(d => d.defName).OrderBy(n => n).ToList();
        Check(covered.SequenceEqual(CoveredGuns.OrderBy(n => n)), $"{covered.Count} ordinary and turret guns carry real-world gunfire settings");
        Check(CoveredGuns.All(g => !Gunfire(g).ConfigErrors().Any())
              && DefDatabase<GunCartridgeDef>.AllDefs.All(c => !c.ConfigErrors().Any()) && DefDatabase<GunMuzzleDeviceDef>.AllDefs.Any(),
            $"Gunfire settings have no config errors ({DefDatabase<GunCartridgeDef>.DefCount} cartridges, {DefDatabase<GunMuzzleDeviceDef>.DefCount} muzzle devices)");
        int verbs = CoveredGuns.Sum(g => Def<ThingDef>(g).Verbs.Count);
        Check(CoveredGuns.Where(g => Gunfire(g).casingMoteDef != null).Count() == 11
              && Gunfire("HD_Gun_M1903A4_Weapon").ejection == GunCaseEjection.Operation && Gunfire("HD_Gun_M1Garand_Weapon").ejection == GunCaseEjection.Shot,
            "Guns with a matching case picture throw it: self-loading ones at the shot, bolt guns when the action is worked");
        Check(CoveredGuns.All(g => Def<ThingDef>(g).Verbs.All(v => v.soundCast == null && v.soundCastTail == null && v.muzzleFlashScale == 0f))
              && ProceduralGunfire.DisabledVerbs == verbs,
            $"Vanilla cast sounds and muzzle flash are off on all {verbs} verbs of the covered guns");
        Check(ModularGuns.All(g => !Def<ThingDef>(g).HasModExtension<ProceduralGunfireExtension>() && Def<ThingDef>(g).Verbs.Any(v => v.soundCast != null))
              && DefDatabase<ThingDef>.AllDefs.Where(d => d.HasComp(typeof(CompGraphModularWeapon))).All(d => !d.HasModExtension<ProceduralGunfireExtension>()),
            "Tree-modded modular weapons keep their vanilla sound; graph rifles keep their own settings");

        // Every gun's report: shared settings share one clip.
        var keys = CoveredGuns.Select(g => Gunfire(g).GunshotKey).Distinct().ToList();
        int cachedBefore = GraphGunshotAudio.CachedSettings, generatedBefore = GraphGunshotAudio.Generated;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (string gun in CoveredGuns) GraphGunshotAudio.Clip(Gunfire(gun).Gunshot, Gunfire(gun).GunshotKey, 0);
        watch.Stop();
        Check(GraphGunshotAudio.Generated - generatedBefore == keys.Count && GraphGunshotAudio.CachedSettings - cachedBefore == keys.Count,
            $"{CoveredGuns.Length} guns generate {keys.Count} distinct report settings ({watch.Elapsed.TotalMilliseconds:0} ms for one variant each)");
        foreach (var group in CoveredGuns.GroupBy(g => Gunfire(g).GunshotKey).Where(g => g.Count() > 1))
            Write("  shared report: " + string.Join(", ", group));
        Check(Gunfire("HD_Gun_M1Garand_Weapon").GunshotKey == Gunfire("HD_Gun_M1D_Weapon").GunshotKey
              && Gunfire("HD_Gun_M1Garand_Weapon").Muzzle.Key != Gunfire("HD_Gun_M1D_Weapon").Muzzle.Key,
            "The M1D shares the M1's report but its conical hider changes the flash");

        var measures = new Dictionary<string, GunshotReview.Measure>();
        var rows = new List<(string, float[])>();
        foreach (string gun in CoveredGuns)
        {
            ProceduralGunfireExtension g = Gunfire(gun);
            float[] pcm = GraphGunshotSynth.Render(g.Gunshot, 0);
            var m = GunshotReview.Analyze(gun, pcm, 0f, 60f / Math.Max(300f, g.roundsPerMinute) * 0.85f);
            measures[gun] = m;
            Write($"  gun {gun}: {g.cartridge.defName} {g.barrelInches:0.#}in {g.muzzleDevice?.defName ?? "bare"}, {g.Gunshot.MuzzleVelocity:0} m/s{(g.Gunshot.Supersonic ? " supersonic" : "")}, "
                  + $"report {m.earlyRmsDb:0.0} dB peak {m.peakDb:0.0} dBFS centroid {m.centroidHz:0} Hz, flash {g.Muzzle.Intensity:0.00} smoke {g.Muzzle.Smoke:0.00}");
            if (new[] { "HD_Gun_Glock19Gen5_Weapon", "HD_Gun_M1A1Harrington_Weapon", "HD_Gun_M1Garand_Weapon", "HD_Gun_M1919A6LMG_Weapon", "HD_Gun_M1897_Weapon",
                    "HD_Gun_ColtSAA_Weapon", "HD_Gun_SprMOne_Weapon", "HD_Gun_M2HB_TurretGun", "HD_Gun_M167VADS_TurretGun" }.Contains(gun))
            {
                rows.Add((gun, pcm));
                GunshotReview.WriteWav(Path.Combine(output, "gunfire-" + gun + ".wav"), pcm);
            }
        }
        GunshotReview.WriteSheet(Path.Combine(output, "gunfire-spectrograms.png"), rows);
        Write("SHEET: gunfire-spectrograms.png (rows: " + string.Join(", ", rows.Select(r => r.Item1)) + ")");
        GunshotReview.Measure M(string gun) => measures[gun];
        Check(CoveredGuns.All(g => M(g).peakDb < -0.5f), "No gun's report clips");
        Check(M("HD_Gun_M2HB_TurretGun").earlyRmsDb > M("HD_Gun_M1Garand_Weapon").earlyRmsDb && M("HD_Gun_M1Garand_Weapon").earlyRmsDb > M("HD_Gun_M1A1Carbine_Weapon").earlyRmsDb
              && M("HD_Gun_M1A1Carbine_Weapon").earlyRmsDb > M("HD_Gun_M1903Pedersen_Weapon").earlyRmsDb,
            $"Reports follow muzzle energy: M2HB {M("HD_Gun_M2HB_TurretGun").earlyRmsDb:0.0}, M1 {M("HD_Gun_M1Garand_Weapon").earlyRmsDb:0.0}, M1A1 carbine {M("HD_Gun_M1A1Carbine_Weapon").earlyRmsDb:0.0}, Pedersen {M("HD_Gun_M1903Pedersen_Weapon").earlyRmsDb:0.0} dB");
        Check(M("HD_Gun_M2HB_TurretGun").centroidHz < M("HD_Gun_M1Garand_Weapon").centroidHz && M("HD_Gun_M1Garand_Weapon").centroidHz < M("HD_Gun_CrowsII_M249Weapon").centroidHz,
            $"Wider bores report deeper: 12.7mm {M("HD_Gun_M2HB_TurretGun").centroidHz:0}, .30 {M("HD_Gun_M1Garand_Weapon").centroidHz:0}, 5.56mm {M("HD_Gun_CrowsII_M249Weapon").centroidHz:0} Hz");
        string[] subsonic = { "HD_Gun_M1A1Harrington_Weapon", "HD_Gun_M3A1_Weapon", "HD_Gun_ColtSAA_Weapon", "HD_Gun_ColtArmyModel1860_Weapon", "HD_Gun_SWModelThree_Weapon", "HD_Gun_Henry_Weapon", "HD_Gun_SprMOne_Weapon" };
        Check(CoveredGuns.All(g => Gunfire(g).Gunshot.Supersonic != subsonic.Contains(g)),
            "Only the .45 ACP guns and the black powder revolvers, Henry and musket are subsonic; every other gun cracks");
        Check(Gunfire("HD_Gun_SprMOne_Weapon").Muzzle.Smoke > Gunfire("HD_Gun_M1Garand_Weapon").Muzzle.Smoke * 2f
              && Gunfire("HD_Gun_M1897_Weapon").Muzzle.Smoke < Gunfire("HD_Gun_WinM1887_Weapon").Muzzle.Smoke,
            $"Black powder makes a thick cloud: M1861 smoke {Gunfire("HD_Gun_SprMOne_Weapon").Muzzle.Smoke:0.00} vs M1 {Gunfire("HD_Gun_M1Garand_Weapon").Muzzle.Smoke:0.00}");
        Check(Math.Abs(Gunfire("HD_Gun_M2HB_TurretGun").Gunshot.MuzzleVelocity - 887f) < 2f && Math.Abs(Gunfire("HD_Gun_Glock19Gen5_Weapon").Gunshot.MuzzleVelocity - 381f) < 2f,
            "Muzzle velocity comes back as published from each gun's barrel (M2HB 887, Glock 19 381 m/s)");

        // Live fire: representative guns from pawns, then an M2HB turret.
        var effects = map.GetComponent<MapComponent_GraphWeaponEffects>();
        var live = new[]
        {
            ("HD_Gun_M1Garand_Weapon", "rifle"), ("HD_Gun_M1903A4_Weapon", "sniper"), ("HD_Gun_Glock19Gen5_Weapon", "pistol"),
            ("HD_Gun_M1A1Harrington_Weapon", "smg"), ("HD_Gun_M1919A6LMG_Weapon", "lmg"), ("HD_Gun_SprMOne_Weapon", "musket"),
        };
        foreach ((string gun, string tag) in live)
        {
            var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(gun)));
            GenSpawn.Spawn(pawn, spot + new IntVec3(-3, 0, 0), map, Rot4.East);
            pawn.drafter.Drafted = true;
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.BlocksGranite), pawn.Position + new IntVec3(6, 0, 0), map);
            Find.CameraDriver.SetRootPosAndSize((pawn.Position + new IntVec3(1, 0, 0)).ToVector3Shifted(), 4.5f);
            yield return 20;
            Verb verb = pawn.equipment.PrimaryEq.PrimaryVerb;
            Check(verb.TryStartCastOn(new LocalTargetInfo(wall)), $"{tag}: the {gun} starts firing at a wall");
            foreach (int wait in LiveFire(gun, tag, effects, null)) yield return wait;
            pawn.Destroy();
            if (!wall.Destroyed) wall.Destroy();
            yield return 5;
        }

        Thing turret = ThingMaker.MakeThing(Def<ThingDef>("HD_Building_M2HB"));
        turret.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(turret, spot + new IntVec3(0, 0, -4), map, Rot4.North);
        Thing target = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.BlocksGranite), turret.Position + new IntVec3(0, 0, 7), map);
        Find.CameraDriver.SetRootPosAndSize((turret.Position + new IntVec3(0, 0, 2)).ToVector3Shifted(), 5f);
        yield return 20;
        Verb turretVerb = ((Building_TurretGun)turret).AttackVerb;
        Check(turretVerb.EquipmentSource?.def.defName == "HD_Gun_M2HB_TurretGun" && turretVerb.TryStartCastOn(new LocalTargetInfo(target)),
            "turret: the M2HB starts firing at a wall");
        // Nobody mans the gun, so its verb is ticked here; the shots go through the same TryCastShot.
        foreach (int wait in LiveFire("HD_Gun_M2HB_TurretGun", "turret", effects, turretVerb)) yield return wait;
        turret.Destroy();
        if (!target.Destroyed) target.Destroy();
        Write($"  report clips cached: {GraphGunshotAudio.CachedSettings} settings, {GraphGunshotAudio.Generated} clips generated in total");
    }

    IEnumerable<int> LiveFire(string gun, string tag, MapComponent_GraphWeaponEffects effects, Verb tickedVerb)
    {
        ProceduralGunfireExtension gunfire = Gunfire(gun);
        int shots = ProceduralGunfire.Shots, cracks = GraphBulletCrack.Played, quiet = 0;
        bool flash = false, smoke = false, heard = false;
        int maxCases = 0, casesBefore = GunCasings.Thrown;
        // Screenshots show the map, not a log window an unrelated warning opened.
        Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), false);
        Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
        for (int frame = 0; frame < 900 && !smoke; frame++)
        {
            yield return 0;
            tickedVerb?.VerbTick();
            if (gunfire.casingMoteDef != null) maxCases = GunCasings.Thrown - casesBefore;
            if (Find.SoundRoot.oneShotManager.PlayingOneShots.Any(o => o.subDef?.parentDef?.defName == "HDG_GraphGunshot")) heard = true;
            if (!flash && effects.ActiveFlashes > 0) { Shot($"gunfire-{tag}-flash.png"); flash = true; }
            else if (flash && effects.ActiveFlashes == 0 && ++quiet == 20) { Shot($"gunfire-{tag}-smoke.png"); smoke = true; }
        }
        // A bolt gun throws its case when the action is worked, a moment after the shot.
        for (int frame = 0; frame < 90 && gunfire.casingMoteDef != null; frame++)
        {
            yield return 0;
            tickedVerb?.VerbTick();
            maxCases = GunCasings.Thrown - casesBefore;
        }
        Find.TickManager.Pause();
        Check(gunfire.casingMoteDef == null || maxCases > 0, $"{tag}: the {gun} throws its empty {gunfire.casingMoteDef?.label} ({gunfire.ejection})");
        Check(ProceduralGunfire.Shots > shots && heard && GraphGunshotAudio.IsCached(gunfire.GunshotKey),
            $"{tag}: {ProceduralGunfire.Shots - shots} shots of the {gun} play its cached report");
        Check(flash && effects.ActiveSmoke > 0, $"{tag}: generated flash and smoke play at the muzzle");
        Check(gunfire.Gunshot.Supersonic ? GraphBulletCrack.Played > cracks : GraphBulletCrack.Played == cracks,
            gunfire.Gunshot.Supersonic ? $"{tag}: the supersonic bullet cracks along its path ({GraphBulletCrack.Played - cracks} cracks)" : $"{tag}: the subsonic bullet makes no crack");
    }
}
