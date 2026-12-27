using System;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>
    /// The public view of suspects for every other system. Only pawns designated here are ever
    /// affected; everyone else keeps their own AI. Reads are cheap and safe to call from hot paths.
    /// </summary>
    public static class SuspectRegistry
    {
        /// <summary>Raised after a suspect's state changes: pawn, old state, new state.</summary>
        public static event Action<Pawn, SuspectState, SuspectState> StateChanged;

        private static SuspectRecord Record(Pawn pawn) => GameComponent_Suspects.Instance?.RecordOf(pawn);

        public static bool IsSuspect(Pawn pawn) => Record(pawn) != null;
        public static SuspectState StateOf(Pawn pawn) => Record(pawn)?.Status.State ?? SuspectState.None;
        /// <summary>0..1, how close the suspect is to giving in.</summary>
        public static float PressureOn(Pawn pawn) => Record(pawn)?.Status.Pressure ?? 0f;
        /// <summary>How hard this suspect is to talk into surrender, 0..1.</summary>
        public static float ResistanceOf(Pawn pawn) => Record(pawn)?.Resistance ?? 0f;

        /// <summary>Visibly given up: hands raised, prone or bound. A false surrender looks the same.</summary>
        public static bool HasSurrendered(Pawn pawn) => StateOf(pawn) is SuspectState.Surrendered or SuspectState.Restrained;
        /// <summary>The surrender is a trick. For AI and debugging; do not reveal it to the player.</summary>
        public static bool IsFeigning(Pawn pawn) => Record(pawn)?.Status.Feigned == true;
        /// <summary>Has a weapon in hand. Works for any pawn, suspect or not.</summary>
        public static bool IsArmed(Pawn pawn) => pawn?.equipment?.Primary != null;

        /// <summary>A standing suspect who lets someone tie their hands.</summary>
        public static bool CanRestrain(Pawn pawn) => StateOf(pawn) == SuspectState.Surrendered;

        public static bool CanDesignate(Pawn pawn) => pawn != null && !pawn.Dead && pawn.RaceProps.Humanlike
            && pawn.Faction != Faction.OfPlayer && !pawn.IsPrisoner && !pawn.IsSlave;

        /// <summary>Marks a pawn as a suspect. Without a resistance the pawn gets its own fixed one.</summary>
        public static bool Designate(Pawn pawn, float? resistance = null)
        {
            if (!CanDesignate(pawn) || GameComponent_Suspects.Instance == null) return false;
            GameComponent_Suspects.Instance.Add(pawn, resistance);
            return true;
        }

        public static void Clear(Pawn pawn) => GameComponent_Suspects.Instance?.Remove(pawn);

        public static bool CanCommand(Pawn commander, Pawn suspect) => commander != null && suspect != null && commander != suspect
            && commander.Spawned && suspect.Spawned && commander.Map == suspect.Map
            && !commander.Downed && !commander.InMentalState && commander.RaceProps.Humanlike
            && commander.health.capacities.CapableOf(PawnCapacityDefOf.Talking)
            && !suspect.Downed && !suspect.InMentalState && IsSuspect(suspect);

        /// <summary>
        /// Sends the commander to order the suspect to give up. The order stands until the suspect
        /// is bound, attacks or is gone, or the commander is given something else to do.
        /// </summary>
        public static bool OrderSurrender(Pawn commander, Pawn suspect, bool aimWeapon, bool playerOrder = false)
        {
            if (!CanCommand(commander, suspect)) return false;
            Job job = JobMaker.MakeJob(SuspectDefOf.HD_SuspectCommand, suspect);
            job.count = aimWeapon ? 1 : 0;
            if (playerOrder) return commander.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            commander.jobs.StartJob(job, JobCondition.InterruptForced);
            return true;
        }

        /// <summary>What the suspect makes of this commander, or null if the pawn is no suspect.</summary>
        public static SuspectAssessment Assess(Pawn suspect, Pawn commander, bool aimWeapon)
        {
            SuspectRecord record = Record(suspect);
            return record == null || !suspect.Spawned ? null : SuspectCompliance.Assess(
                SuspectReader.Read(suspect, commander, aimWeapon, true, record.Resistance, record.Committed),
                SuspectComplianceDef.Current.weights);
        }

        internal static void Raise(Pawn pawn, SuspectState before, SuspectState after)
        {
            try { StateChanged?.Invoke(pawn, before, after); }
            catch (Exception e) { Log.Error("[Helodrace] Suspect state listener failed: " + e); }
        }
    }

    [DefOf]
    public static class SuspectDefOf
    {
        public static JobDef HD_SuspectCommand, HD_SuspectHesitate, HD_SuspectHandsUp, HD_SuspectProne;
        static SuspectDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(SuspectDefOf));
    }
}
