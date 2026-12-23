using System.Runtime.CompilerServices;
using FacialAnimation;
using HarmonyLib;
using Helodrace;
using Verse;

namespace HelodraceFacial
{
    // Facial Animation picks expressions by job name only, so a Helod smoking an
    // HD_Cigarette (an Ingest job) would chew it like food. While the cigarette is
    // lit this replaces the chewing face with one that follows the pawn's smoking
    // habit and the lighting/inhale/exhale/rest phase from Helodrace.
    [HarmonyPatch(typeof(FacialAnimationControllerComp), "UpdateAnimation")]
    internal static class SmokingFacialPatch
    {
        private const string HelodRaceDefName = "Helod";
        // Deep drags let the smoke out slowly and end the exhale with a contented smile.
        private const int DeepDragSmileDelayTicks = 20;

        private sealed class Shape<T> where T : Def
        {
            private readonly string name;
            private T def;
            private bool resolved;

            public Shape(string name) { this.name = name; }

            public T Def
            {
                get
                {
                    if (!resolved)
                    {
                        def = DefDatabase<T>.GetNamedSilentFail(name);
                        resolved = true;
                    }
                    return def;
                }
            }
        }

        private sealed class PhaseTrack
        {
            public int Phase = -1;
            public int StartTick;
        }

        private static Shape<BrowShapeDef> Brow(string name) => new Shape<BrowShapeDef>(name);
        private static Shape<LidShapeDef> Lid(string name) => new Shape<LidShapeDef>(name);
        private static Shape<MouthShapeDef> Mouth(string name) => new Shape<MouthShapeDef>(name);

        private static readonly Shape<BrowShapeDef> BrowNormal = Brow("normal");
        private static readonly Shape<BrowShapeDef> BrowFlat = Brow("flat");
        private static readonly Shape<BrowShapeDef> BrowAngled = Brow("angled");
        private static readonly Shape<LidShapeDef> LidNormal = Lid("normal");
        private static readonly Shape<LidShapeDef> LidHalf = Lid("half");
        private static readonly Shape<LidShapeDef> LidClose = Lid("close");
        private static readonly Shape<MouthShapeDef> MouthNormal = Mouth("normal");
        private static readonly Shape<MouthShapeDef> MouthTight = Mouth("tight");
        private static readonly Shape<MouthShapeDef> MouthOpen = Mouth("open");
        private static readonly Shape<MouthShapeDef> MouthSmile = Mouth("smile");
        private static readonly Shape<MouthShapeDef> MouthPuzzle = Mouth("puzzle");

        private static readonly ConditionalWeakTable<Pawn, PhaseTrack> Tracks =
            new ConditionalWeakTable<Pawn, PhaseTrack>();
        private static readonly ConditionalWeakTable<Pawn, PhaseTrack>.CreateValueCallback NewTrack =
            _ => new PhaseTrack();

        // Runs after UpdateAnimation has mapped the current frame onto the controllers,
        // so these shapes replace HD_FA_HelodIngest for this draw. ConditionFacialPatch runs
        // before this and SleepLidPatch after it.
        [HarmonyPriority(Priority.Normal)]
        private static void Postfix(FacialAnimationControllerComp __instance)
        {
            if (!(__instance.parent is Pawn pawn)
                || pawn.Dead
                || pawn.def?.defName != HelodRaceDefName
                || !CigaretteSmokingUtility.TryGetSmokingFacialState(pawn, out int habit, out int phaseCode))
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            PhaseTrack track = Tracks.GetValue(pawn, NewTrack);
            if (track.Phase != phaseCode)
            {
                track.Phase = phaseCode;
                track.StartTick = now;
            }

            Select((CigaretteSmokingUtility.SmokingHabit)habit, (SmokingFacialPhase)phaseCode,
                now - track.StartTick, track.StartTick + pawn.thingIDNumber,
                out Shape<BrowShapeDef> brow, out Shape<LidShapeDef> lid, out Shape<MouthShapeDef> mouth);

            // A null brow or lid keeps whatever the frame mapped (blinks, mood), so a
            // resting smoker still blinks. The mouth is always set to stop the chewing.
            if (brow?.Def != null) pawn.GetComp<BrowControllerComp>()?.SetShape(brow.Def);
            if (lid?.Def != null) pawn.GetComp<LidControllerComp>()?.SetShape(lid.Def);
            if (mouth.Def != null) pawn.GetComp<MouthControllerComp>()?.SetShape(mouth.Def);
            // Cancel the chewing head bob. Game boundary: SetLerpOffset takes the engine vector.
            pawn.GetComp<HeadControllerComp>()?.SetLerpOffset(default(UnityEngine.Vector3));
        }

        private static void Select(CigaretteSmokingUtility.SmokingHabit habit, SmokingFacialPhase phase,
            int phaseTicks, int variationSeed,
            out Shape<BrowShapeDef> brow, out Shape<LidShapeDef> lid, out Shape<MouthShapeDef> mouth)
        {
            brow = null;
            lid = null;
            mouth = MouthNormal;
            if (phase == SmokingFacialPhase.Lighting)
            {
                // Focused on the flame.
                brow = BrowFlat;
                lid = LidHalf;
                mouth = MouthTight;
                return;
            }

            switch (habit)
            {
                case CigaretteSmokingUtility.SmokingHabit.DeepDrags:
                    if (phase == SmokingFacialPhase.Inhaling)
                    {
                        brow = BrowFlat; lid = LidClose; mouth = MouthTight;
                    }
                    else if (phase == SmokingFacialPhase.Exhaling)
                    {
                        brow = BrowFlat; lid = LidHalf;
                        mouth = phaseTicks < DeepDragSmileDelayTicks ? MouthOpen : MouthSmile;
                    }
                    else
                    {
                        lid = LidHalf;
                    }
                    break;

                case CigaretteSmokingUtility.SmokingHabit.LongAsh:
                    // Unhurried throughout: lids and brows stay relaxed.
                    brow = BrowFlat;
                    lid = LidHalf;
                    mouth = phase == SmokingFacialPhase.Inhaling ? MouthTight
                        : phase == SmokingFacialPhase.Exhaling ? MouthOpen
                        : (variationSeed & 1) == 0 ? MouthPuzzle : MouthNormal;
                    break;

                case CigaretteSmokingUtility.SmokingHabit.QuickPuffs:
                    lid = LidNormal;
                    if (phase == SmokingFacialPhase.Inhaling)
                    {
                        brow = BrowAngled; mouth = MouthTight;
                    }
                    else if (phase == SmokingFacialPhase.Exhaling)
                    {
                        brow = BrowNormal; mouth = MouthOpen;
                    }
                    break;

                case CigaretteSmokingUtility.SmokingHabit.ContinuousDrag:
                    if (phase == SmokingFacialPhase.Exhaling)
                    {
                        brow = BrowFlat; lid = LidClose; mouth = MouthOpen;
                    }
                    else
                    {
                        brow = BrowAngled; lid = LidHalf; mouth = MouthTight;
                    }
                    break;

                default: // Neat
                    if (phase == SmokingFacialPhase.Inhaling)
                    {
                        brow = BrowNormal; lid = LidHalf; mouth = MouthTight;
                    }
                    else if (phase == SmokingFacialPhase.Exhaling)
                    {
                        brow = BrowFlat; lid = LidNormal; mouth = MouthOpen;
                    }
                    break;
            }
        }
    }
}
