using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>Weapon held on the suspect without the intent to fire.</summary>
    public sealed class Stance_SuspectAim : Stance_Busy
    {
        public Stance_SuspectAim() { }
        public Stance_SuspectAim(int ticks, LocalTargetInfo target, Verb verb) : base(ticks, target, verb) { }
    }

    /// <summary>
    /// Closes to speaking distance and keeps ordering the suspect to give up. The job only marks
    /// who is commanding whom; <see cref="GameComponent_Suspects"/> works out the effect.
    /// job.count 1 = weapon aimed, 0 = weapon lowered.
    /// </summary>
    public sealed class JobDriver_SuspectCommand : JobDriver
    {
        private const int CheckInterval = 15, AimTicks = 20;
        private bool inPosition;

        private Pawn Suspect => job.targetA.Thing as Pawn;

        public static bool IsCommanding(Pawn pawn, Pawn suspect) =>
            pawn.jobs?.curDriver is JobDriver_SuspectCommand driver && driver.inPosition && driver.Suspect == suspect;

        // Several people may cover the same suspect.
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inPosition, "inPosition");
        }

        private bool Within(float range) => pawn.Position.InHorDistOf(Suspect.Position, range)
            && GenSight.LineOfSight(pawn.Position, Suspect.Position, pawn.Map);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => !SuspectRegistry.CanCommand(pawn, Suspect)
                || SuspectRegistry.StateOf(Suspect) is SuspectState.Attacking or SuspectState.Restrained);
            Toil approach = ToilMaker.MakeToil("SuspectApproach");
            approach.initAction = () =>
            {
                inPosition = false;
                if (Within(SuspectComplianceDef.Current.approachRange)) ReadyForNextToil();
                else pawn.pather.StartPath(Suspect, PathEndMode.Touch);
            };
            approach.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(CheckInterval) && Within(SuspectComplianceDef.Current.approachRange)) ReadyForNextToil();
            };
            approach.AddFinishAction(() => pawn.pather.StopDead());
            approach.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            yield return approach;

            Toil command = ToilMaker.MakeToil("SuspectCommand");
            command.handlingFacing = true;
            command.initAction = () => { pawn.pather.StopDead(); inPosition = true; };
            command.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(Suspect);
                if (!pawn.IsHashIntervalTick(CheckInterval)) return;
                if (!Within(SuspectComplianceDef.Current.commandRange)) { JumpToToil(approach); return; }
                Verb verb = pawn.equipment?.PrimaryEq?.PrimaryVerb;
                if (job.count == 1 && verb != null && (!pawn.stances.FullBodyBusy || pawn.stances.curStance is Stance_SuspectAim))
                    pawn.stances.SetStance(new Stance_SuspectAim(AimTicks, Suspect, verb));
            };
            command.AddFinishAction(() =>
            {
                inPosition = false;
                if (pawn.stances?.curStance is Stance_SuspectAim) pawn.stances.SetStance(new Stance_Mobile());
            });
            command.defaultCompleteMode = ToilCompleteMode.Never;
            yield return command;
        }
    }

    /// <summary>Stands still, hands raised or face down until the suspect's state changes.</summary>
    public sealed class JobDriver_SuspectHold : JobDriver
    {
        private bool Prone => job.def == SuspectDefOf.HD_SuspectProne;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        public override void SetInitialPosture()
        {
            base.SetInitialPosture();
            if (Prone) pawn.jobs.posture = PawnPosture.LayingOnGroundNormal;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !SuspectRegistry.IsSuspect(pawn));
            Toil hold = ToilMaker.MakeToil("SuspectHold");
            hold.handlingFacing = true;
            hold.initAction = () => pawn.pather.StopDead();
            hold.tickAction = () =>
            {
                if (!Prone && job.targetA.Thing is Pawn { Spawned: true } opponent && opponent.Map == pawn.Map)
                    pawn.rotationTracker.FaceTarget(opponent);
            };
            hold.defaultCompleteMode = ToilCompleteMode.Never;
            yield return hold;
        }
    }
}
