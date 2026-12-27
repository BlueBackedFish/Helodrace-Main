using System;
using Helodrace.SquadAI;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.ControlRound
{
    public sealed class ThinkNode_ConditionalControlRound : ThinkNode_Conditional
    {
        protected override bool Satisfied(Pawn pawn) => ControlRounds.IsControlled(pawn);
    }

    /// <summary>
    /// The game's defend-point AI around the spot of the hit. Targets come from the pawn's own hostility, and
    /// the lord duty of a raider is left alone, so it simply continues afterwards.
    /// </summary>
    public sealed class JobGiver_ControlRoundDefend : JobGiver_AIDefendPoint
    {
        private const int RethinkTicks = 120;

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!ControlRounds.IsControlled(pawn)) return null;
            // The base class refuses colonists who are set to flee or ignore enemies.
            Pawn_PlayerSettings settings = pawn.IsColonist ? pawn.playerSettings : null;
            HostilityResponseMode chosen = settings?.hostilityResponse ?? HostilityResponseMode.Attack;
            Job job;
            try
            {
                if (settings != null) settings.hostilityResponse = HostilityResponseMode.Attack;
                job = base.TryGiveJob(pawn);
            }
            finally
            {
                if (settings != null) settings.hostilityResponse = chosen;
            }
            if (job == null) return null;
            job.expiryInterval = job.expiryInterval > 0 ? Math.Min(job.expiryInterval, RethinkTicks) : RethinkTicks;
            job.checkOverrideOnExpire = true;
            return job;
        }

        protected override bool ExtraTargetValidator(Pawn pawn, Thing target)
        {
            if (!base.ExtraTargetValidator(pawn, target)) return false;
            Hediff_ControlRound round = ControlRounds.EmbeddedIn(pawn);
            // A shooter answers anything in range from its post; a fighter must not run across the map.
            return round == null || pawn.CurrentEffectiveVerb?.IsMeleeAttack != true
                || target.Position.InHorDistOf(round.Anchor, round.Settings.guardRadius);
        }

        protected override bool TryFindShootingPosition(Pawn pawn, out IntVec3 dest, Verb verbToUse = null)
        {
            dest = IntVec3.Invalid;
            Hediff_ControlRound round = ControlRounds.EmbeddedIn(pawn);
            Thing target = pawn.mindState.enemyTarget;
            Verb verb = verbToUse ?? pawn.TryGetAttackVerb(target, !pawn.IsColonist);
            if (round == null || verb == null) return false;
            return CastPositionFinder.TryFindCastPosition(new CastPositionRequest
            {
                caster = pawn,
                target = target,
                verb = verb,
                maxRangeFromTarget = 9999f,
                locus = round.Anchor,
                maxRangeFromLocus = round.Settings.guardRadius,
                wantCoverFromTarget = verb.EffectiveRange > 7f
            }, out dest);
        }
    }

    /// <summary>Nothing to engage: back to the post, then ready there.</summary>
    public sealed class JobGiver_ControlRoundHold : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Hediff_ControlRound round = ControlRounds.EmbeddedIn(pawn);
            if (round == null) return null;
            if (!pawn.Position.InHorDistOf(round.Anchor, round.Settings.guardRadius))
            {
                Job back = SquadJobs.Goto(pawn, round.Anchor, LocomotionUrgency.Jog);
                if (back != null) return back;
            }
            Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat);
            wait.expiryInterval = 60;
            wait.checkOverrideOnExpire = true;
            return wait;
        }
    }
}
