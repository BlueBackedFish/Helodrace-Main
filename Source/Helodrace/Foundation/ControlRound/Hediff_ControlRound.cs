using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.ControlRound
{
    /// <summary>
    /// A control round stuck in a pawn. While it controls the pawn, a colonist is kept drafted, so needs, work
    /// and the flee response stay out of the way, and the HD_ControlRoundGuard think tree picks the jobs.
    /// </summary>
    public sealed class Hediff_ControlRound : HediffWithComps
    {
        private static readonly ControlRoundExtension defaults = new ControlRoundExtension();

        private bool engaged;
        private bool wasDrafted;
        private bool wasFireAtWill = true;
        private IntVec3 anchor = IntVec3.Invalid;
        private int anchorMap = -1;

        public ControlRoundExtension Settings => def.GetModExtension<ControlRoundExtension>() ?? defaults;
        /// <summary>The spot the pawn guards: where it stood when the round took over.</summary>
        public IntVec3 Anchor => anchor.IsValid && anchorMap == pawn.Map?.uniqueID ? anchor : pawn.Position;
        public bool Controlling => pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed && !pawn.InMentalState;
        private bool Draftable => pawn.drafter != null && pawn.IsColonist;

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            ControlRounds.Register(this);
            if (pawn.Spawned && pawn.IsColonist)
                Messages.Message("HD_ControlRound_Started".Translate(pawn.Named("PAWN")).CapitalizeFirst(), pawn, MessageTypeDefOf.NegativeEvent, false);
        }

        // Taking over waits for the pawn's own tick: the hit itself is still being resolved in PostAdd.
        public override void PostTickInterval(int delta)
        {
            base.PostTickInterval(delta);
            ControlRounds.Register(this);
            if (!Controlling) Suspend();
            else if (!engaged || anchorMap != pawn.Map.uniqueID) Engage();
            else if (Draftable) HoldDraft();
        }

        private void Engage()
        {
            if (!engaged)
            {
                wasDrafted = pawn.Drafted;
                wasFireAtWill = pawn.drafter?.FireAtWill ?? true;
            }
            engaged = true;
            anchor = pawn.Position;
            anchorMap = pawn.Map.uniqueID;
            if (Draftable) HoldDraft();
            pawn.jobs.ClearQueuedJobs();
            if (pawn.jobs.curJob != null && !OwnJob) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private void HoldDraft()
        {
            if (!pawn.drafter.Drafted) pawn.drafter.Drafted = true;
            if (!pawn.drafter.FireAtWill) pawn.drafter.FireAtWill = true;
        }

        private bool OwnJob => pawn.jobs?.curJob?.jobGiver is JobGiver_ControlRoundDefend
            || pawn.jobs?.curJob?.jobGiver is JobGiver_ControlRoundHold;

        // Downed, in a mental state or off the map: the game has its own rules for the draft there. If the
        // round is still live afterwards it takes over again from whatever state the pawn is then in.
        private void Suspend()
        {
            if (!engaged) return;
            engaged = false;
            if (!wasDrafted && pawn.drafter != null && pawn.Drafted) pawn.drafter.Drafted = false;
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            // Unregister first, so the jobs picked below are the pawn's normal ones.
            ControlRounds.Unregister(this);
            if (!Controlling) { Suspend(); return; }
            if (!engaged) return;
            engaged = false;
            if (Draftable)
            {
                pawn.mindState.enemyTarget = null;
                if (!wasDrafted) pawn.drafter.Drafted = false;
                else if (pawn.drafter.Drafted) pawn.drafter.FireAtWill = wasFireAtWill;
                Messages.Message("HD_ControlRound_Ended".Translate(pawn.Named("PAWN")).CapitalizeFirst(), pawn, MessageTypeDefOf.PositiveEvent, false);
            }
            if (OwnJob) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            engaged = false;
            ControlRounds.Unregister(this);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref engaged, "controlEngaged");
            Scribe_Values.Look(ref wasDrafted, "controlWasDrafted");
            Scribe_Values.Look(ref wasFireAtWill, "controlWasFireAtWill", true);
            Scribe_Values.Look(ref anchor, "controlAnchor", IntVec3.Invalid);
            Scribe_Values.Look(ref anchorMap, "controlAnchorMap", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && pawn != null && !pawn.Dead) ControlRounds.Register(this);
        }
    }
}
