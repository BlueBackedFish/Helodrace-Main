using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Waylith.Math;

namespace Helodrace
{
    /// <summary>
    /// Reads a Helod's mood, job and condition and drives AppendageMotion. Render
    /// workers may call this from parallel pre-draw, so the per-pawn state is
    /// locked and the job table is built once.
    /// </summary>
    internal static class HelodAppendageAnimation
    {
        // Signals change slowly; the wave itself advances every tick.
        private const int SignalIntervalTicks = 15;
        private const float PainThreshold = 0.40f;

        private enum JobKind : byte { None, Combat, Social, Focused, Fear }

        private static readonly ConditionalWeakTable<Pawn, AppendageAnimState> States =
            new ConditionalWeakTable<Pawn, AppendageAnimState>();
        private static readonly ConditionalWeakTable<Pawn, AppendageAnimState>.CreateValueCallback CreateState =
            pawn => new AppendageAnimState(pawn.thingIDNumber);
        private static readonly object JobTableLock = new object();
        private static JobKind[] jobKinds;

        public static float AngleFor(Pawn pawn, HelodAppendage renderKind, Rot4 facing, bool portrait)
        {
            bool enabled = RaidSettings.AppendageAnimation;
            if (!enabled || portrait || pawn == null || pawn.Dead) return 0f;
            AppendageAnimState state = States.GetValue(pawn, CreateState);
            int now = Find.TickManager?.TicksGame ?? 0;
            lock (state)
            {
                if (state.LastTick != now)
                {
                    if (now >= state.NextSignalTick || state.LastTick == int.MinValue)
                    {
                        AppendageSignals signals = Gather(pawn);
                        state.Mood = AppendageMotion.Classify(signals);
                        HelodConditions.Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
                        state.Target = ConditionMotion.Apply(
                            AppendageMotion.ProfileFor(state.Mood, signals.SmokingHabit, state.Seed),
                            disease?.appendages, drug?.appendages, ConditionMotion.WeightFor(state.Mood));
                        state.NextSignalTick = now + SignalIntervalTicks;
                    }
                    state.Advance(now, state.Target);
                }
                return AppendageMotion.AngleFor(true, false, false, state,
                    PartFor(renderKind), (AppendageFacing)facing.AsInt);
            }
        }

        /// <summary>For debug output.</summary>
        public static AppendageMood CurrentMood(Pawn pawn) => AppendageMotion.Classify(Gather(pawn));

        public static System.Numerics.Quaternion RotationAboutUp(float angleDegrees)
            => System.Numerics.Quaternion.AngleAxis(angleDegrees, System.Numerics.Vector3.UnitY);

        private static AppendagePart PartFor(HelodAppendage kind)
        {
            return kind == HelodAppendage.Tail ? AppendagePart.Tail
                : kind == HelodAppendage.LeftEar ? AppendagePart.LeftEar : AppendagePart.RightEar;
        }

        private static AppendageSignals Gather(Pawn pawn)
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
            signals.Focused = kind == JobKind.Focused;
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
                    return JobKind.Focused;
            }
            if (AppendageMotion.IsTacticalJob(defName)) return JobKind.Combat;
            if (defName.StartsWith("Play_", System.StringComparison.Ordinal)) return JobKind.Social;
            return JobKind.None;
        }
    }
}
