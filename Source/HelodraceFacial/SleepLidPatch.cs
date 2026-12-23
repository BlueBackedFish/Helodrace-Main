using FacialAnimation;
using HarmonyLib;
using RimWorld;
using Verse;

namespace HelodraceFacial
{
    // Facial Animation picks expressions by job name only, and Helod has no LayDown
    // expression, so a sleeping Helod kept its eyes open. LayDown also covers pawns
    // resting awake in bed, so instead of a job-keyed expression this closes the lids
    // whenever the game itself treats the pawn as not awake.
    //
    // RestUtility.Awake() (1.7) is false when:
    // - consciousness is below 0.3 or the pawn is deactivated (unconscious, anesthetic), or
    // - the current job driver has asleep set (LayDown in a bed or on the ground, deathrest).
    // A downed but conscious pawn stays awake and keeps its normal face.
    [HarmonyPatch(typeof(FacialAnimationControllerComp), "UpdateAnimation")]
    internal static class SleepLidPatch
    {
        private const string HelodRaceDefName = "Helod";
        private const string ClosedLidShapeDefName = "close";

        private static LidShapeDef closedLidShape;

        // UpdateAnimation runs from the master node's PreDraw and ends by mapping the
        // current frame onto every controller. Overriding after it keeps the blink's
        // closed lid until the pawn wakes; the next awake frame restores the normal mapping.
        // Runs last: a sleeping pawn's lids stay closed whatever the other patches set.
        [HarmonyPriority(Priority.Low)]
        private static void Postfix(FacialAnimationControllerComp __instance)
        {
            if (!(__instance.parent is Pawn pawn)
                || pawn.Dead
                || pawn.def?.defName != HelodRaceDefName
                || pawn.health?.capacities == null
                || pawn.Awake())
            {
                return;
            }

            LidControllerComp lid = pawn.GetComp<LidControllerComp>();
            if (lid == null)
            {
                return;
            }

            if (closedLidShape == null)
            {
                closedLidShape = DefDatabase<LidShapeDef>.GetNamedSilentFail(ClosedLidShapeDefName);
                if (closedLidShape == null)
                {
                    return;
                }
            }

            lid.SetShape(closedLidShape);
            if (closedLidShape.disableEyeball)
            {
                HideEyeballs(pawn.GetComp<EyeballControllerComp>());
            }
        }

        internal static void HideEyeballs(EyeballControllerComp eyeballs)
        {
            if (eyeballs == null)
            {
                return;
            }

            eyeballs.SetVisible(NLFacialAnimationLayerType.Basic, false);
            eyeballs.SetVisible(NLFacialAnimationLayerType.Cover, false);
            eyeballs.SetVisible(NLFacialAnimationLayerType.L_Basic, false);
            eyeballs.SetVisible(NLFacialAnimationLayerType.L_Option, false);
            eyeballs.SetVisible(NLFacialAnimationLayerType.R_Basic, false);
            eyeballs.SetVisible(NLFacialAnimationLayerType.R_Option, false);
        }
    }
}
