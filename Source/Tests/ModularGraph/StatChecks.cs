using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;

namespace Helodrace.Tests.ModularGraph;

// Installed parts change the rifle's combat stats and its burst; the factory build keeps the weapon def's own.
public sealed partial class Checks
{
    static int VerbValue(Thing weapon, string property)
        => (int)AccessTools.Property(typeof(Verb), property).GetValue(weapon.TryGetComp<CompEquippable>().PrimaryVerb);

    // The research screen lists what a project unlocks for modular weapons, and every parts box on the bench is a plain item.
    void ResearchPartChecks()
    {
        List<Def> rifle = ResearchUI.ResearchWorkspaceData.PartsFor(Def<ResearchProjectDef>("HelodHighAutomaticRifle"));
        List<Def> advanced = ResearchUI.ResearchWorkspaceData.PartsFor(Def<ResearchProjectDef>("HelodAdvancedAmmunition"));
        Check(rifle.Contains(Part("HDG_AR15_Underbarrel_M203")) && advanced.Contains(Def<ThingDef>("HD_Ammunition_556M855A1_Ammo")),
            $"The research screen lists graph parts ({rifle.Count}) and cartridges ({advanced.Count})");
        Check(rifle.Concat(advanced).Distinct().All(d => !d.label.NullOrEmpty() && ResearchUI.ResearchWorkspaceData.RequirementsFor(d).Count > 0),
            "Every listed part has a name and its research requirements");
        Check(DefDatabase<ThingDef>.GetNamedSilentFail("HD_ModularP320FluxPartsBox") == null
              && Def<ThingDef>("HD_ModularWeaponPartsBox").HasComp(typeof(CompModularWeaponPartsBox)), "One weapon-parts box remains");
    }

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
        GasAdjustChecks();
    }

    /// <summary>Swaps in the adjustable sentry gas block so the gas setting can be changed.</summary>
    void FitAdjustableGasBlock(CompGraphModularWeapon comp)
    {
        List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_GasBlock_SLRSentry"), out _, out _);
        Check(next != null, comp.parent.def.defName + " takes the sentry gas block");
        comp.SetParts(next);
        Check(comp.GasAdjustable && comp.Assembly.nodes.All(n => n.supported), comp.parent.def.defName + " can set its gas with the sentry gas block");
    }

    // Only an adjustable gas block lets the gas setting leave the factory setting.
    void GasAdjustChecks()
    {
        Thing m4 = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var comp = m4.TryGetComp<CompGraphModularWeapon>();
        Check(Part("HDG_AR15_GasBlock_SLRSentry").adjustableGas && !Part("HDG_AR15_FrontSightBlock").adjustableGas
              && !Part("HDG_AR15_GasBlock_LowProfile").adjustableGas, "Only the sentry gas block is adjustable");
        comp.GasSetting = 1.3f;
        Check(!comp.GasAdjustable && comp.GasSetting == 1f, "The factory front sight block keeps the gas at the factory setting");
        List<GraphWeaponPartDef> factory = comp.Parts.ToList();
        FitAdjustableGasBlock(comp);
        comp.GasSetting = 1.3f;
        float rpm = comp.Performance.RoundsPerMinute;
        Check(Math.Abs(comp.GasSetting - 1.3f) < 0.001f, "The sentry gas block takes a gas setting of 130%");
        GraphWeaponPerformance fixedBlock = GraphWeaponPerformance.Evaluate(comp.Frame, GraphWeaponAssembly.Solve(factory), comp.GasSetting);
        Check(fixedBlock.RoundsPerMinute < rpm, $"A fixed gas block evaluated with that setting runs at the factory rate ({fixedBlock.RoundsPerMinute:0} rpm, sentry {rpm:0})");
        comp.SetParts(factory);
        Check(comp.GasSetting == 1f && comp.Performance.RoundsPerMinute == fixedBlock.RoundsPerMinute,
            "Going back to the fixed front sight block returns the gas to the factory setting");
    }

}
