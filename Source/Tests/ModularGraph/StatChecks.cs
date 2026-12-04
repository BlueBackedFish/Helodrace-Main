using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;

namespace Helodrace.Tests.ModularGraph;

// Installed parts change the rifle's combat stats and its burst; the factory build keeps the weapon def's own.
public sealed partial class Checks
{
    static int VerbValue(Thing weapon, string property)
        => (int)AccessTools.Property(typeof(Verb), property).GetValue(weapon.TryGetComp<CompEquippable>().PrimaryVerb);

    void StatChecks()
    {
        Thing m4 = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var comp = m4.TryGetComp<CompGraphModularWeapon>();
        float Stat(StatDef stat) => m4.GetStatValue(stat);
        Check(Math.Abs(Stat(StatDefOf.RangedWeapon_RangeMultiplier) - 1f) < 0.001f && Math.Abs(Stat(StatDefOf.RangedWeapon_WarmupMultiplier) - 1f) < 0.001f
              && Math.Abs(Stat(StatDefOf.Mass) - comp.Stats.MassKg) < 0.001f,
            $"Factory parts keep the def's stats; mass is the parts' sum ({Stat(StatDefOf.Mass):0.00} kg)");
        float rpm = comp.Performance.RoundsPerMinute;
        Check(VerbValue(m4, "TicksBetweenBurstShots") == (int)Math.Ceiling(3600f / rpm) && VerbValue(m4, "BurstShotCount") == 6,
            $"Bursts follow the gas cycle ({rpm:0} rpm, {VerbValue(m4, "TicksBetweenBurstShots")} ticks) and the automatic trigger");

        float range = Stat(StatDefOf.RangedWeapon_RangeMultiplier), warmup = Stat(StatDefOf.RangedWeapon_WarmupMultiplier);
        float far = Stat(StatDefOf.AccuracyLong), cooldown = Stat(StatDefOf.RangedWeapon_Cooldown), mass = Stat(StatDefOf.Mass);
        List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasTube_Rifle"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_A2"), out _, out _);
        comp.SetParts(next);
        Check(Stat(StatDefOf.RangedWeapon_RangeMultiplier) > range * 1.05f && Stat(StatDefOf.RangedWeapon_WarmupMultiplier) > warmup
              && Stat(StatDefOf.Mass) > mass + 0.2f,
            $"A rifle barrel reaches further ({Stat(StatDefOf.RangedWeapon_RangeMultiplier):0.000}x range) and is slower to aim ({Stat(StatDefOf.RangedWeapon_WarmupMultiplier):0.000}x)");

        comp.ResetToFactory();
        next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Muzzle_SF4F"), out _, out _);
        comp.SetParts(next);
        cooldown = Stat(StatDefOf.RangedWeapon_Cooldown);
        warmup = Stat(StatDefOf.RangedWeapon_WarmupMultiplier);
        next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Suppressor_RC2"), out _, out _);
        Check(next != null, "A suppressor fits on the four-prong flash hider");
        comp.SetParts(next);
        Check(Stat(StatDefOf.RangedWeapon_Cooldown) < cooldown && Stat(StatDefOf.RangedWeapon_WarmupMultiplier) > warmup,
            $"A suppressor shortens recovery ({Stat(StatDefOf.RangedWeapon_Cooldown):0.000} s) and slows aiming ({Stat(StatDefOf.RangedWeapon_WarmupMultiplier):0.000}x)");

        comp.ResetToFactory();
        warmup = Stat(StatDefOf.RangedWeapon_WarmupMultiplier);
        next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Optic_EXPS3"), out _, out _);
        comp.SetParts(next);
        Check(Stat(StatDefOf.RangedWeapon_WarmupMultiplier) < warmup, "A holographic sight comes onto the target faster");

        comp.ResetToFactory();
        next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Trigger_Burst"), out _, out _);
        comp.SetParts(next);
        Check(VerbValue(m4, "BurstShotCount") == 3, "A burst trigger group fires three-round bursts");
        next = GraphWeaponAssembly.Remove(comp.Parts.ToList(), Part("HDG_AR15_GasTube_Carbine"), out _);
        comp.SetParts(next);
        Check(VerbValue(m4, "BurstShotCount") == 1, "Without a gas tube the rifle fires single shots");
        comp.ResetToFactory();
        Check(Math.Abs(Stat(StatDefOf.AccuracyLong) - far) < 0.0001f, "Resetting to factory parts restores the stats");
    }
}
