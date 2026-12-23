using System.Collections.Generic;
using FacialAnimation;
using HarmonyLib;
using Helodrace;
using RimWorld;
using Verse;

namespace HelodraceFacial
{
    // Facial Animation cannot select expressions by hediff. This lays the face of the
    // Helod's visible disease or drug phase (HelodConditionDef) over the mapped frame.
    [HarmonyPatch(typeof(FacialAnimationControllerComp), "UpdateAnimation")]
    internal static class ConditionFacialPatch
    {
        // Same limit as HD_FA_HelodPainHigh and the ears: strong pain has its own face.
        private const float PainThreshold = 0.40f;

        // Resolved once per shape name; a missing shape is cached as null.
        private static class Shapes<T> where T : Def
        {
            private static readonly Dictionary<string, T> Cache = new Dictionary<string, T>();

            public static T Get(string name)
            {
                if (name == null) return null;
                lock (Cache)
                {
                    if (!Cache.TryGetValue(name, out T def))
                        Cache[name] = def = DefDatabase<T>.GetNamedSilentFail(name);
                    return def;
                }
            }
        }

        private static readonly AccessTools.FieldRef<ControllerBaseComp<LidTypeDef, LidShapeDef>, LidShapeDef> LidShapeOf =
            AccessTools.FieldRefAccess<ControllerBaseComp<LidTypeDef, LidShapeDef>, LidShapeDef>("Shape");

        // First of the Helod postfixes, so smoking keeps its mouth and sleep its closed lids.
        [HarmonyPriority(Priority.High)]
        private static void Postfix(FacialAnimationControllerComp __instance)
        {
            if (!(__instance.parent is Pawn pawn) || pawn.Dead) return;
            HelodConditionDef condition = HelodConditions.FaceFor(pawn);
            if (condition == null) return;

            HelodConditionFace face = condition.face;
            HelodConditionFace passing = ActiveEvent(condition, pawn);

            // Skin colour stays visible on a sleeping, collapsed or suffering patient.
            HeadShapeDef head = Shapes<HeadShapeDef>.Get(passing?.head ?? face?.head);
            if (head != null) pawn.GetComp<HeadControllerComp>()?.SetShape(head);

            if (!ShowsExpression(pawn)) return;
            BrowShapeDef brow = Shapes<BrowShapeDef>.Get(passing?.brow ?? face?.brow);
            if (brow != null) pawn.GetComp<BrowControllerComp>()?.SetShape(brow);
            EyeballControllerComp eyeballs = pawn.GetComp<EyeballControllerComp>();
            EyeballShapeDef eyeball = Shapes<EyeballShapeDef>.Get(passing?.eyeball ?? face?.eyeball);
            if (eyeball != null) eyeballs?.SetShape(eyeball);
            bool dull = face?.dullEyes == true;
            if (dull) HideHighlights(eyeballs);
            // A passing expression may close the eyes on purpose.
            if (passing?.lid == null && face?.fewBlinks == true
                && HelodConditionFace.HoldsBlink(Find.TickManager?.TicksGame ?? 0, pawn.thingIDNumber))
                HoldEyesOpen(pawn, eyeballs, !dull, !dull && __instance.AnimationParam.enableHighlight);
            SetLid(pawn, Shapes<LidShapeDef>.Get(passing?.lid ?? face?.lid));
            // Chewing keeps the mouth.
            if (pawn.CurJobDef == JobDefOf.Ingest) return;
            MouthShapeDef mouth = Shapes<MouthShapeDef>.Get(passing?.mouth ?? face?.mouth);
            if (mouth != null) pawn.GetComp<MouthControllerComp>()?.SetShape(mouth);
        }

        private static HelodConditionFace ActiveEvent(HelodConditionDef condition, Pawn pawn)
        {
            List<HelodConditionFaceEvent> events = condition.faceEvents;
            if (events == null) return null;
            int now = Find.TickManager?.TicksGame ?? 0;
            for (int i = 0; i < events.Count; i++)
                if (events[i].ActiveAt(now, pawn.thingIDNumber, i)) return events[i].face;
            return null;
        }

        // Situations whose own expression matters more than the illness.
        private static bool ShowsExpression(Pawn pawn)
        {
            if (pawn.Downed || !pawn.Awake()) return false;
            if (pawn.health.hediffSet.PainTotal >= PainThreshold) return false;
            JobDef job = pawn.CurJobDef;
            return job != JobDefOf.Vomit && job != JobDefOf.FleeAndCower
                && job != HelodConfrontationDefOf.HD_HelodConfront
                && job != HelodConfrontationDefOf.HD_HelodMediate;
        }

        // Eyes without a left/right mask, like the Helod's, carry the highlight on the Cover layer.
        private static void HideHighlights(EyeballControllerComp eyeballs)
        {
            eyeballs?.SetVisible(NLFacialAnimationLayerType.Cover, false);
            eyeballs?.SetVisible(NLFacialAnimationLayerType.L_Option, false);
            eyeballs?.SetVisible(NLFacialAnimationLayerType.R_Option, false);
        }

        // Undoes the closed lid of a blink, with the eyeballs the frame hid behind it.
        private static void HoldEyesOpen(Pawn pawn, EyeballControllerComp eyeballs, bool cover, bool option)
        {
            LidControllerComp lid = pawn.GetComp<LidControllerComp>();
            LidShapeDef open = Shapes<LidShapeDef>.Get("normal");
            if (lid == null || open == null || eyeballs == null || LidShapeOf(lid)?.disableEyeball != true) return;
            lid.SetShape(open);
            eyeballs.SetVisible(NLFacialAnimationLayerType.Basic, true);
            eyeballs.SetVisible(NLFacialAnimationLayerType.Cover, cover);
            eyeballs.SetVisible(NLFacialAnimationLayerType.L_Basic, true);
            eyeballs.SetVisible(NLFacialAnimationLayerType.R_Basic, true);
            eyeballs.SetVisible(NLFacialAnimationLayerType.L_Option, option);
            eyeballs.SetVisible(NLFacialAnimationLayerType.R_Option, option);
        }

        private static void SetLid(Pawn pawn, LidShapeDef shape)
        {
            LidControllerComp lid = shape == null ? null : pawn.GetComp<LidControllerComp>();
            if (lid == null) return;
            // The frame already closed the eyes (a blink) and hid the eyeballs with them.
            if (LidShapeOf(lid)?.disableEyeball == true) return;
            lid.SetShape(shape);
            if (shape.disableEyeball) SleepLidPatch.HideEyeballs(pawn.GetComp<EyeballControllerComp>());
        }
    }
}
