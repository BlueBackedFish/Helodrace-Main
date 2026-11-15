using FacialAnimation;
using HarmonyLib;
using Verse;

namespace HelodraceFacial
{
    [HarmonyPatch(typeof(Pawn_AgeTracker), "RecalculateLifeStageIndex")]
    internal static class BabyFacialGrowthRefreshPatch
    {
        private static void Prefix(int ___cachedLifeStageIndex, out int __state)
        {
            __state = ___cachedLifeStageIndex;
        }

        private static void Postfix(
            Pawn ___pawn,
            int ___cachedLifeStageIndex,
            int __state)
        {
            if (___pawn?.def?.defName != "Helod"
                || __state == ___cachedLifeStageIndex)
            {
                return;
            }

            Refresh(___pawn);
        }

        internal static void Refresh(Pawn pawn)
        {
            MarkDirty(pawn.GetComp<HeadControllerComp>());
            MarkDirty(pawn.GetComp<EyeballControllerComp>());
            MarkDirty(pawn.GetComp<LidControllerComp>());
            MarkDirty(pawn.GetComp<MouthControllerComp>());
            MarkDirty(pawn.GetComp<LidOptionControllerComp>());

            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        private static void MarkDirty(IFacialAnimationController controller)
        {
            if (controller == null)
            {
                return;
            }

            controller.SetDirty();
        }
    }

    // Skin genes and ghoul conversion change the blank head's tone.
    [HarmonyPatch(typeof(Helodrace.Gene_HelodSkin), nameof(Helodrace.Gene_HelodSkin.PostAdd))]
    internal static class SkinGeneAddFacialRefreshPatch
    {
        private static void Postfix(Helodrace.Gene_HelodSkin __instance)
        {
            if (__instance.pawn?.def?.defName == "Helod") BabyFacialGrowthRefreshPatch.Refresh(__instance.pawn);
        }
    }

    [HarmonyPatch(typeof(Helodrace.Gene_HelodSkin), nameof(Helodrace.Gene_HelodSkin.PostRemove))]
    internal static class SkinGeneRemoveFacialRefreshPatch
    {
        private static void Postfix(Helodrace.Gene_HelodSkin __instance)
        {
            if (__instance.pawn?.def?.defName == "Helod") BabyFacialGrowthRefreshPatch.Refresh(__instance.pawn);
        }
    }

    [HarmonyPatch(typeof(RimWorld.Pawn_MutantTracker))]
    internal static class MutantFacialRefreshPatch
    {
        [HarmonyPatch(nameof(RimWorld.Pawn_MutantTracker.Turn))]
        [HarmonyPostfix]
        private static void AfterTurn(Pawn ___pawn) => Refresh(___pawn);

        [HarmonyPatch(nameof(RimWorld.Pawn_MutantTracker.Revert))]
        [HarmonyPostfix]
        private static void AfterRevert(Pawn ___pawn) => Refresh(___pawn);

        private static void Refresh(Pawn pawn)
        {
            if (pawn?.def?.defName == "Helod") BabyFacialGrowthRefreshPatch.Refresh(pawn);
        }
    }
}
