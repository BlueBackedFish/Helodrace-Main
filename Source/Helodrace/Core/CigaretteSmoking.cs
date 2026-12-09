using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;
using NativeVector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;

namespace Helodrace
{
    /// <summary>
    /// Visual state for HD_Cigarette.  It is deliberately derived from the
    /// pawn id and the current ingest toil, so it remains stable across saves
    /// without adding another pawn component or save entry.
    /// </summary>
    public static partial class CigaretteSmokingUtility
    {
        public const string CigaretteDefName = "HD_Cigarette";

        private static readonly AccessTools.FieldRef<JobDriver, List<Toil>> ToilsRef =
            AccessTools.FieldRefAccess<JobDriver, List<Toil>>("toils");
        private static readonly AccessTools.FieldRef<JobDriver_Ingest, Toil> ChewingToilRef =
            AccessTools.FieldRefAccess<JobDriver_Ingest, Toil>("chewing");
        private static readonly Dictionary<int, int> LastPuffStage = new Dictionary<int, int>();

        public static SmokingHabit HabitFor(Pawn pawn)
        {
            if (pawn == null)
            {
                return SmokingHabit.Neat;
            }

            // Do not use Rand here: the pawn must keep the same habit forever.
            uint mixed = unchecked((uint)pawn.thingIDNumber * 2654435761u);
            mixed ^= mixed >> 16;
            return (SmokingHabit)(mixed % 5u);
        }

        public static bool TryGetSmokingProgress(Thing cigarette, out Pawn pawn,
            out JobDriver_Ingest ingestDriver, out float progress)
        {
            pawn = null;
            ingestDriver = null;
            progress = 0f;

            if (cigarette?.def?.defName != CigaretteDefName
                || !(cigarette.ParentHolder is Pawn_CarryTracker carryTracker))
            {
                return false;
            }

            pawn = carryTracker.pawn;
            return TryGetSmokingProgress(pawn, cigarette, out ingestDriver, out progress);
        }

        public static bool TryGetSmokingProgress(Pawn pawn, Thing cigarette,
            out JobDriver_Ingest ingestDriver, out float progress)
        {
            ingestDriver = null;
            progress = 0f;

            if (pawn == null || cigarette?.def?.defName != CigaretteDefName
                || pawn.carryTracker?.CarriedThing != cigarette)
            {
                return false;
            }

            ingestDriver = pawn?.jobs?.curDriver as JobDriver_Ingest;
            if (ingestDriver == null)
            {
                return false;
            }

            Toil toil = CurrentToil(ingestDriver);
            // GainingNutritionNow is false for non-nutritious ingestibles such
            // as cigarettes, even while their chewing toil is running.
            if (toil == null || toil != ChewingToilRef(ingestDriver))
            {
                return false;
            }

            int duration = toil.defaultDuration;
            if (duration <= 0)
            {
                duration = Mathf.Max(1, cigarette.def.ingestible?.baseIngestTicks ?? 1);
            }
            if (duration <= 0)
            {
                return false;
            }

            progress = Mathf.Clamp01(1f - ingestDriver.ticksLeftThisToil / (float)duration);
            return true;
        }

        /// <summary>Burn units consumed and ash still on the tip; see BurnStateFor in the timeline.</summary>
        public static void BurnStateFor(Pawn pawn, float rawProgress, out float burned, out float ash)
        {
            SmokingHabit habit = HabitFor(pawn);
            int ashOffset = habit == SmokingHabit.QuickPuffs && pawn != null
                ? Mathf.Abs(pawn.thingIDNumber >> 2) % AshCycleFor(habit)
                : 0;
            BurnStateFor(habit, ashOffset, rawProgress, out burned, out ash);
        }

        public static NativeColor EmberColorFor(Pawn pawn, float rawProgress)
        {
            if (rawProgress < LightingFraction)
            {
                return NativeColor.clear;
            }

            SmokingHabit habit = HabitFor(pawn);
            float inhaleStrength;
            if (habit == SmokingHabit.ContinuousDrag)
            {
                inhaleStrength = Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(LightingFraction,
                        LightingFraction + 0.06f, rawProgress));
            }
            else
            {
                BurnTimelineFor(pawn, rawProgress, out int _, out float stagePhase);
                float inhaleEnd = InhaleEndPhaseFor(habit);
                float rise = Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(InhaleStartPhase, 0.20f, stagePhase));
                float fall = 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(inhaleEnd - 0.15f, inhaleEnd, stagePhase));
                inhaleStrength = Mathf.Min(rise, fall);
            }

            // Quantize the smooth curve to 16 reusable materials. This remains
            // visually gradual without creating a new cached material per tick.
            float level = Mathf.Round(inhaleStrength * 16f) / 16f;
            return new NativeColor(
                Mathf.Lerp(0.42f, 1f, level),
                Mathf.Lerp(0.20f, 0.94f, level),
                Mathf.Lerp(0.07f, 0.72f, level),
                Mathf.Lerp(0.20f, 1f, level));
        }

        private static void BurnTimelineFor(Pawn pawn, float rawProgress,
            out int stage, out float stagePhase)
            => BurnTimelineFor(HabitFor(pawn), rawProgress, out stage, out stagePhase);

        /// <summary>
        /// Smoking habit and facial phase for Helodrace Facial, as plain ints so the
        /// Facial assembly can bind it as a delegate. False when the pawn is not
        /// smoking an HD_Cigarette.
        /// </summary>
        public static bool TryGetSmokingFacialState(Pawn pawn, out int habitCode, out int phaseCode)
        {
            habitCode = 0;
            phaseCode = (int)SmokingFacialPhase.None;
            if (!TryGetSmokingProgress(pawn, pawn?.carryTracker?.CarriedThing,
                    out JobDriver_Ingest driver, out float progress))
            {
                return false;
            }
            Toil toil = CurrentToil(driver);
            int elapsed = toil == null ? 0 : Mathf.Max(0, toil.defaultDuration - driver.ticksLeftThisToil);
            SmokingHabit habit = HabitFor(pawn);
            habitCode = (int)habit;
            phaseCode = (int)FacialPhaseFor(habit, progress, elapsed);
            return true;
        }

        public static void TickEffects(JobDriver_Ingest driver)
        {
            Pawn pawn = driver?.pawn;
            Thing cigarette = pawn?.carryTracker?.CarriedThing;
            if (!TryGetSmokingProgress(pawn, cigarette,
                    out JobDriver_Ingest _, out float progress))
            {
                return;
            }

            Pawn smokingPawn = pawn;

            Toil toil = CurrentToil(driver);
            if (toil == null)
            {
                return;
            }
            int elapsed = Mathf.Max(0, toil.defaultDuration - driver.ticksLeftThisToil);
            SmokingHabit habit = HabitFor(smokingPawn);
            bool shouldExhale = false;
            if (habit == SmokingHabit.ContinuousDrag)
            {
                shouldExhale = progress >= LightingFraction
                    && elapsed % ContinuousDragCycleTicks == ContinuousDragPuffTick;
            }
            else if (progress >= LightingFraction)
            {
                BurnTimelineFor(smokingPawn, progress, out int stage, out float stagePhase);
                int pawnId = smokingPawn.thingIDNumber;
                if (PuffDue(habit, stagePhase)
                    && (!LastPuffStage.TryGetValue(pawnId, out int lastStage)
                        || lastStage != stage))
                {
                    LastPuffStage[pawnId] = stage;
                    shouldExhale = true;
                }
            }

            if (shouldExhale)
            {
                float size = habit == SmokingHabit.DeepDrags ? 0.32f
                    : habit == SmokingHabit.ContinuousDrag ? 0.22f
                    : habit == SmokingHabit.QuickPuffs ? 0.20f
                    : habit == SmokingHabit.LongAsh ? 0.24f
                    : 0.16f;
                ThrowDirectionalSmoke(smokingPawn, size);
            }
        }

        private static void ThrowDirectionalSmoke(Pawn pawn, float size)
        {
            NativeVector3 direction = pawn.Rotation.FacingCell.ToVector3().ToNative();
            NativeVector3 spawnPosition = EffectPosition(pawn, 0.24f);
            FleckCreationData data = new FleckCreationData
            {
                def = FleckDefOf.Smoke,
                spawnPosition = spawnPosition.ToGame(),
                scale = size,
                rotation = Rand.Range(0f, 360f),
                rotationRate = Rand.Range(-18f, 18f),
                velocity = (direction * Rand.Range(0.28f, 0.42f)).ToGame()
            };
            pawn.Map.flecks.CreateFleck(data);
        }

        private static Toil CurrentToil(JobDriver driver)
        {
            List<Toil> toils = ToilsRef(driver);
            int index = driver.CurToilIndex;
            return toils != null && index >= 0 && index < toils.Count ? toils[index] : null;
        }

        private static NativeVector3 EffectPosition(Pawn pawn, float forwardDistance)
        {
            NativeVector3 position = pawn.DrawPos.ToNative();
            switch (pawn.Rotation.AsInt)
            {
                case 0: position.Z += forwardDistance; break; // north
                case 1: position.X += forwardDistance; break; // east
                case 2: position.Z -= forwardDistance * 0.35f; break; // south
                case 3: position.X -= forwardDistance; break; // west
            }
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            return position;
        }
    }

    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawCarriedThing))]
    public static class Patch_CigaretteCarriedDrawing
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn pawn, ref Vector3 drawLoc, Thing carriedThing)
        {
            if (!CigaretteSmokingUtility.TryGetSmokingProgress(pawn, carriedThing,
                    out JobDriver_Ingest _, out float progress))
            {
                return true;
            }

            PawnRenderUtility.CalculateCarriedDrawPos(pawn, carriedThing, ref drawLoc, out bool flip);
            Vector2 drawSize = carriedThing.def.graphicData?.drawSize ?? new Vector2(0.385f, 0.385f);
            Rot4 rotation = flip ? carriedThing.Rotation.Opposite : carriedThing.Rotation;
            bool lit = progress >= CigaretteSmokingUtility.LightingFraction;
            CigaretteSmokingUtility.BurnStateFor(pawn, progress, out float burned, out float ash);
            CigaretteRenderer.Draw(drawLoc.ToNative(), rotation.AsAngle, drawSize.ToNative(), lit,
                burned, ash, CigaretteSmokingUtility.EmberColorFor(pawn, progress));
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver), nameof(JobDriver.DriverTick))]
    public static class Patch_CigaretteSmokingEffects
    {
        [HarmonyPostfix]
        public static void Postfix(JobDriver __instance)
        {
            if (__instance is JobDriver_Ingest ingestDriver)
            {
                CigaretteSmokingUtility.TickEffects(ingestDriver);
            }
        }
    }
}
