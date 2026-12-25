using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace
{
    // Gene extension for a lineage's frame. Lineages follow the climate they come from: the colder it is, the smaller
    // the ears and tail (Allen) and the larger the body (Bergmann), except in the Arctic, where scarce food keeps it small.
    public sealed class HelodBodyScaleExtension : DefModExtension
    {
        public float bodySizeFactor = 1f;
        // Follows the square root of the body size.
        public float drawScaleFactor = 1f;
        // Size of the ears and tail relative to the drawn body.
        public float appendageScaleFactor = 1f;
        // Applied on top of the body size increase, which already enlarges the stomach.
        public float foodCapacityFactor = 1f;
    }

    // Redraws the pawn when a frame gene is added or removed so the mesh size follows.
    public sealed class Gene_HelodBodyScale : Gene
    {
        private HelodBodyScaleExtension extension;
        public HelodBodyScaleExtension Extension => extension ??= def.GetModExtension<HelodBodyScaleExtension>();

        public override void PostAdd()
        {
            base.PostAdd();
            pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void PostRemove()
        {
            base.PostRemove();
            pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    public static class HelodBodyScale
    {
        // Frame genes exclude one another, so at most one is active. Read on every body size query and draw.
        private static HelodBodyScaleExtension ActiveExtension(Pawn pawn)
        {
            if (pawn?.genes == null) return null;
            List<Gene> genes = pawn.genes.GenesListForReading;
            for (int i = 0; i < genes.Count; i++)
                if (genes[i] is Gene_HelodBodyScale frame && frame.Active)
                    return frame.Extension;
            return null;
        }

        public static float BodySizeFactor(Pawn pawn) => ActiveExtension(pawn)?.bodySizeFactor ?? 1f;
        public static float DrawScaleFactor(Pawn pawn) => ActiveExtension(pawn)?.drawScaleFactor ?? 1f;
        public static float AppendageScaleFactor(Pawn pawn) => ActiveExtension(pawn)?.appendageScaleFactor ?? 1f;
        public static float FoodCapacityFactor(Pawn pawn) => ActiveExtension(pawn)?.foodCapacityFactor ?? 1f;
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.BodySize), MethodType.Getter)]
    public static class Patch_HelodBodySize
    {
        public static void Postfix(Pawn __instance, ref float __result)
        {
            if (HelodRace.IsHelod(__instance))
                __result *= HelodBodyScale.BodySizeFactor(__instance);
        }
    }

    [HarmonyPatch(typeof(Need_Food), nameof(Need_Food.MaxLevel), MethodType.Getter)]
    public static class Patch_HelodFoodCapacity
    {
        public static void Postfix(Pawn ___pawn, ref float __result)
        {
            if (HelodRace.IsHelod(___pawn))
                __result *= HelodBodyScale.FoodCapacityFactor(___pawn);
        }
    }

    // The sharpshooter gene is archite but shared by every Helod lineage; vanilla never inherits archite endogenes.
    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.GetInheritedGenes),
        new[] { typeof(Pawn), typeof(Pawn), typeof(bool) }, new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    public static class Patch_HelodArchiteInheritance
    {
        public const string SharpshooterGene = "HD_Gene_Sharpshooter";

        public static void Postfix(Pawn father, Pawn mother, bool success, List<GeneDef> __result)
        {
            if (!success || __result == null) return;
            GeneDef gene = DefDatabase<GeneDef>.GetNamedSilentFail(SharpshooterGene);
            if (gene == null || __result.Contains(gene)) return;
            if (HasEndogene(father, gene) || HasEndogene(mother, gene))
                __result.Add(gene);
        }

        private static bool HasEndogene(Pawn pawn, GeneDef gene)
        {
            if (pawn?.genes == null) return false;
            foreach (Gene g in pawn.genes.Endogenes)
                if (g.def == gene) return true;
            return false;
        }
    }
}
