using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Questlines
{
    public class Building_QuestlineDesk : Building
    {
        public const string UseJobDefName = "HD_UseQuestlineDesk";

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (Faction != Faction.OfPlayer || selPawn == null)
            {
                yield break;
            }

            string label = "HD_QuestlineDesk_Use".Translate();
            if (!selPawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "CannotReach".Translate(), null);
                yield break;
            }

            if (!selPawn.CanReserve(this))
            {
                yield return new FloatMenuOption(label + ": " + "Reserved".Translate(), null);
                yield break;
            }

            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption(label, () =>
                {
                    JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(UseJobDefName);
                    if (jobDef == null)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(jobDef, this);
                    selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                }),
                selPawn,
                this);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_QuestlineDesk_Open_Label".Translate(),
                defaultDesc = "HD_QuestlineDesk_Open_Desc".Translate(),
                icon = def.uiIcon,
                action = () => Find.WindowStack.Add(new Dialog_QuestlineGraph())
            };
        }
    }

    public class JobDriver_UseQuestlineDesk : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil open = ToilMaker.MakeToil("OpenQuestlineGraph");
            open.initAction = () =>
            {
                pawn.pather?.StopDead();
                pawn.rotationTracker?.FaceTarget(TargetA);
                if (Find.TickManager != null)
                {
                    Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                }

                Find.WindowStack.Add(new Dialog_QuestlineGraph());
            };
            open.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return open;
        }
    }
}
