using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// A fire control sight ranges the target and shows where to hold. The shooter's own accuracy then starts from
    /// <see cref="baseAccuracy"/>, as the gunner's does behind a CROWS (<see cref="HeavyMachineGunAccuracy.Correct"/>).
    /// </summary>
    public sealed class GraphFireControl
    {
        public float baseAccuracy = 0.5f;
        /// <summary>Cells up to which there is nothing to work out: at this distance or closer the sight does not help.</summary>
        public float minDistance = 10f;

        public string Description => "HDG_FireControl_Desc".Translate(minDistance.ToString("0.#"), baseAccuracy.ToStringPercent());

        /// <summary>The fire control that aims this verb's shot, or null.</summary>
        public static GraphFireControl For(Thing caster, Verb verb)
        {
            ThingWithComps gun = verb?.EquipmentSource;
            CompGraphModularWeapon graph = gun?.TryGetComp<CompGraphModularWeapon>();
            // An underbarrel launcher has its own sight, and a gun fired from the hip is not aimed through this one.
            if (graph == null || verb != verb.EquipmentCompSource?.PrimaryVerb || caster is Pawn pawn && HelodAimHeight.FromHip(pawn, gun)) return null;
            foreach (GraphPartNode node in graph.Assembly.Supported)
                if (node.def.fireControl != null) return node.def.fireControl;
            return null;
        }
    }

    // First, so that whatever else changes the shot multiplies the corrected value. Weapon, cover, weather and target
    // size stay separate factors of the report.
    [HarmonyPatch(typeof(ShotReport), nameof(ShotReport.HitReportFor))]
    internal static class Patch_GraphFireControl
    {
        private static readonly FieldInfo ShooterFactor = AccessTools.Field(typeof(ShotReport), "factorFromShooterAndDist");

        [HarmonyPriority(Priority.First)]
        private static void Postfix(Thing caster, Verb verb, LocalTargetInfo target, ref ShotReport __result)
        {
            if (caster == null || ShooterFactor == null) return;
            GraphFireControl control = GraphFireControl.For(caster, verb);
            if (control == null || (target.Cell - caster.Position).LengthHorizontal <= control.minDistance) return;
            object report = __result;
            float original = (float)ShooterFactor.GetValue(report);
            ShooterFactor.SetValue(report, Math.Max(original, HeavyMachineGunAccuracy.Correct(original, control.baseAccuracy)));
            __result = (ShotReport)report;
        }
    }
}
