using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.ControlRound
{
    public sealed class FloatMenuOptionProvider_RemoveControlRound : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn actor = context.FirstSelectedPawn;
            if (actor == null || clickedPawn == actor || ControlRounds.EmbeddedIn(clickedPawn) == null) return null;
            if (clickedPawn.HostileTo(actor) && !clickedPawn.Downed) return null;
            string label = "HD_ControlRound_PullOut".Translate(clickedPawn.Named("PAWN"));
            if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () => actor.jobs.TryTakeOrderedJob(
                JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_RemoveControlRound"), clickedPawn), JobTag.Misc)), actor, clickedPawn);
        }
    }

    public sealed class JobDriver_RemoveControlRound : JobDriver
    {
        private Pawn Target => job.targetA.Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => ControlRounds.EmbeddedIn(Target) == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            // Holds the target still, as tending does.
            yield return Toils_General.WaitWith(TargetIndex.A, ControlRounds.EmbeddedIn(Target)?.Settings.removeTicks ?? 150,
                useProgressBar: true, maintainPosture: true, face: TargetIndex.A);
            yield return Toils_General.Do(() => ControlRounds.Remove(Target));
        }
    }
}
