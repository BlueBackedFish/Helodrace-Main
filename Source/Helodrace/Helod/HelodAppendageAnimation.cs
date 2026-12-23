using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Waylith.Math;

namespace Helodrace
{
    /// <summary>
    /// Reads a Helod's mood, job and condition and drives AppendageMotion and BodyMotion. Render
    /// workers may call this from parallel pre-draw, so the per-pawn state is
    /// locked and the job table is built once.
    /// </summary>
    internal static class HelodAppendageAnimation
    {
        // Signals change slowly; the wave itself advances every tick.
        private const int SignalIntervalTicks = 15;
        private const float PainThreshold = 0.40f;

        private enum JobKind : byte { None, Combat, Social, Focused, Fear }

        private sealed class Motion
        {
            public readonly AppendageAnimState Appendages;
            public readonly BodyAnimState Body;
            /// <summary>Sets the passing moments; null when none may show.</summary>
            public HelodConditionDef Leading;
            public HelodWorkMotionDef Work;
            public float WorkWeight;
            public bool ListeningRight, Listening;

            public Motion(int seed)
            {
                Appendages = new AppendageAnimState(seed);
                Body = new BodyAnimState(seed);
            }
        }

        private static readonly ConditionalWeakTable<Pawn, Motion> States = new ConditionalWeakTable<Pawn, Motion>();
        private static readonly ConditionalWeakTable<Pawn, Motion>.CreateValueCallback CreateState =
            pawn => new Motion(pawn.thingIDNumber);
        private static readonly object JobTableLock = new object();
        private static JobKind[] jobKinds;

        public static float AngleFor(Pawn pawn, HelodAppendage renderKind, Rot4 facing, bool portrait)
        {
            bool enabled = RaidSettings.AppendageAnimation;
            if (!enabled || portrait || pawn == null || pawn.Dead) return 0f;
            Motion motion = States.GetValue(pawn, CreateState);
            lock (motion)
            {
                Update(pawn, motion);
                return AppendageMotion.AngleFor(true, false, false, motion.Appendages,
                    PartFor(renderKind), (AppendageFacing)facing.AsInt);
            }
        }

        /// <summary>How the standing body is moved this tick.</summary>
        public static BodyPose BodyPoseFor(Pawn pawn, Rot4 facing)
        {
            if (!RaidSettings.BodyAnimation || pawn.Dead) return BodyPose.Still;
            Motion motion = States.GetValue(pawn, CreateState);
            lock (motion)
            {
                Update(pawn, motion);
                return motion.Body.Pose((AppendageFacing)facing.AsInt);
            }
        }

        private static void Update(Pawn pawn, Motion motion)
        {
            AppendageAnimState state = motion.Appendages;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (state.LastTick == now) return;
            if (now >= state.NextSignalTick || state.LastTick == int.MinValue)
            {
                AppendageSignals signals = Gather(pawn, out motion.Work);
                state.Mood = AppendageMotion.Classify(signals);
                HelodConditions.Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
                float weight = ConditionMotion.WeightFor(state.Mood);
                AppendageProfile working = ConditionMotion.Apply(
                    AppendageMotion.ProfileFor(state.Mood, signals.SmokingHabit, state.Seed), motion.Work?.appendages, null, weight);
                state.Target = ConditionMotion.Apply(working, disease?.appendages, drug?.appendages, weight);
                motion.Leading = weight > 0f ? HelodConditions.Leading(disease, drug) : null;
                // The gun is aimed at a target, not carried by the body.
                bool aiming = HelodAimHeight.Aiming(pawn) || Tactical.TacticalAimUtility.IsAiming(pawn);
                motion.Body.Target = BodyMotion.Combine(disease?.body, drug?.body, signals.Moving, aiming ? 0f : weight, motion.Work?.body);
                motion.Body.Weight = aiming ? 0f : weight;
                motion.WorkWeight = weight;
                state.NextSignalTick = now + SignalIntervalTicks;
            }
            state.Advance(now, state.Target);
            float progress = 0f;
            HelodConditionFaceEvent moment = motion.Leading?.ActiveEvent(now, state.Seed, out progress);
            float beat = moment == null ? 0f : moment.BeatAt(progress);
            // A blow lands whatever the illness, so the two add up. Severe pain hides both.
            HelodWorkMotions.Moment(pawn, motion.Work, now, out float workBend, out float workEars, out bool oneEar, out _);
            if (oneEar && !motion.Listening) motion.ListeningRight = !motion.ListeningRight;
            motion.Listening = oneEar;
            float ears = beat == 0f ? 0f : beat * moment.ears;
            workEars *= motion.WorkWeight;
            state.LeftEarBeat = oneEar && motion.ListeningRight ? ears : ears + workEars;
            state.RightEarBeat = oneEar && !motion.ListeningRight ? ears : ears + workEars;
            motion.Body.Advance(now, state.SpasmStrength(), workBend + (beat == 0f ? 0f : beat * moment.bend));
        }

        /// <summary>For debug output.</summary>
        public static AppendageMood CurrentMood(Pawn pawn) => AppendageMotion.Classify(Gather(pawn, out _));

        public static System.Numerics.Quaternion RotationAboutUp(float angleDegrees)
            => System.Numerics.Quaternion.AngleAxis(angleDegrees, System.Numerics.Vector3.UnitY);

        private static AppendagePart PartFor(HelodAppendage kind)
        {
            return kind == HelodAppendage.Tail ? AppendagePart.Tail
                : kind == HelodAppendage.LeftEar ? AppendagePart.LeftEar : AppendagePart.RightEar;
        }

        private static AppendageSignals Gather(Pawn pawn, out HelodWorkMotionDef work)
        {
            var signals = new AppendageSignals { Mood = 0.5f };
            JobDef job = pawn.CurJobDef;
            JobKind kind = KindOf(job);
            MentalStateDef mental = pawn.MentalStateDef;

            signals.PainOrFear = pawn.Downed || kind == JobKind.Fear
                || (pawn.health?.hediffSet != null && pawn.health.hediffSet.PainTotal >= PainThreshold);
            signals.Confronting = job == HelodConfrontationDefOf.HD_HelodConfront
                || (mental != null && mental == HelodConfrontationDefOf.HD_HelodConfrontation);
            signals.Mediating = job == HelodConfrontationDefOf.HD_HelodMediate;
            signals.Sleeping = !pawn.Awake();
            signals.Combat = pawn.Drafted || kind == JobKind.Combat
                || (mental != null && mental == MentalStateDefOf.SocialFighting);
            if (CigaretteSmokingUtility.TryGetSmokingProgress(pawn, pawn.carryTracker?.CarriedThing,
                    out _, out _))
            {
                signals.Smoking = true;
                signals.SmokingHabit = (int)CigaretteSmokingUtility.HabitFor(pawn);
            }
            Need_Mood mood = pawn.needs?.mood;
            if (mood != null) signals.Mood = mood.CurLevelPercentage;
            signals.Social = kind == JobKind.Social;
            work = HelodWorkMotions.For(pawn);
            signals.Focused = kind == JobKind.Focused || work != null;
            signals.Moving = pawn.pather != null && pawn.pather.MovingNow;
            return signals;
        }

        private static JobKind KindOf(JobDef job)
        {
            if (job == null) return JobKind.None;
            JobKind[] table = jobKinds ?? BuildJobTable();
            return job.index < table.Length ? table[job.index] : JobKind.None;
        }

        private static JobKind[] BuildJobTable()
        {
            lock (JobTableLock)
            {
                if (jobKinds != null) return jobKinds;
                List<JobDef> defs = DefDatabase<JobDef>.AllDefsListForReading;
                int size = 0;
                for (int i = 0; i < defs.Count; i++)
                    if (defs[i].index >= size) size = defs[i].index + 1;
                var table = new JobKind[size];
                for (int i = 0; i < defs.Count; i++)
                    table[defs[i].index] = Classify(defs[i].defName);
                jobKinds = table;
                return table;
            }
        }

        private static JobKind Classify(string defName)
        {
            switch (defName)
            {
                case "FleeAndCower":
                case "Wait_Downed":
                    return JobKind.Fear;
                case "AttackStatic":
                case "AttackMelee":
                case "Wait_Combat":
                case "SocialFight":
                    return JobKind.Combat;
                case "SocialRelax":
                case "StandAndBeSociallyActive":
                case "Lovin":
                case "HD_ChatOnRadio":
                case "HD_ListenRadio":
                    return JobKind.Social;
                case "Research":
                case "Reading":
                case "DoBill":
                case "TendPatient":
                case "HD_TCCC_Treat":
                case "HD_MedibagHemostasis":
                case "HD_MedibagPlasmaTransfusion":
                case "HD_AdministerRequiredDrug":
                    return JobKind.Focused;
            }
            if (AppendageMotion.IsTacticalJob(defName)) return JobKind.Combat;
            if (defName.StartsWith("Play_", System.StringComparison.Ordinal)) return JobKind.Social;
            return JobKind.None;
        }
    }
}
