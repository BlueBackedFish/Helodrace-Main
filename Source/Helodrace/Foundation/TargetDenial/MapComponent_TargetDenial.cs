using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Drops attack orders already given against a pawn once its device is running. The attackers then go back to
    /// choosing targets for themselves and may well keep firing at the same pawn.
    /// </summary>
    public sealed class MapComponent_TargetDenial : MapComponent
    {
        private const int CheckIntervalTicks = 15;

        public MapComponent_TargetDenial(Map map) : base(map)
        {
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (Find.TickManager.TicksGame % CheckIntervalTicks != 0 || !AnyProtected())
            {
                return;
            }
            HashSet<Thing> released = new HashSet<Thing>();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToList())
            {
                if (pawn.jobs != null && (pawn.Faction?.IsPlayer == true || pawn.IsPlayerControlled))
                {
                    ReleaseOrders(pawn, released);
                }
            }
            foreach (Building_Turret turret in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial)
                .OfType<Building_Turret>().Where(turret => TargetDenial.Blocks(turret, turret.ForcedTarget)).ToList())
            {
                released.Add(turret.ForcedTarget.Thing);
                if (!TurretTraverseUtility.ResetTargets(turret))
                {
                    turret.OrderAttack(LocalTargetInfo.Invalid);
                }
            }
            foreach (Thing target in released)
            {
                Messages.Message("HD_TargetDenial_Released".Translate(target.LabelShort, target), target,
                    MessageTypeDefOf.NeutralEvent, false);
            }
        }

        private bool AnyProtected()
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (TargetDenial.IsProtected(pawns[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static void ReleaseOrders(Pawn pawn, HashSet<Thing> released)
        {
            // Queued orders first, so ending the current one does not start another that has to be dropped as well.
            foreach (Job queued in pawn.jobs.jobQueue.Select(entry => entry.job).ToList())
            {
                Release(pawn, queued, released);
            }
            Release(pawn, pawn.CurJob, released);
        }

        private static void Release(Pawn pawn, Job job, HashSet<Thing> released)
        {
            if (job?.playerForced != true || !TargetDenial.BlocksJob(pawn, job))
            {
                return;
            }
            released.Add(TargetDenial.Blocks(pawn, job.targetA) ? job.targetA.Thing : job.targetB.Thing);
            pawn.jobs.EndCurrentOrQueuedJob(job, JobCondition.InterruptForced);
        }
    }
}
