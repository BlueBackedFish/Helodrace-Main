using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// The single Job supply point of the soldier brain. Patched into the Humanlike
    /// ThinkTree right above the raid Lord's high-priority duty, so the constant tree
    /// (explosion avoidance), downed, burning, mental states and queued (player-forced)
    /// jobs stay above it. Returns nothing for pawns outside a doctrine raid force, under
    /// another engine, or when the brain has nothing to do: the Lord duty then runs.
    /// </summary>
    public sealed class JobGiver_DoctrineSoldier : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(pawn);
            if (member == null || !SoldierBrainDriver.CanCommand(pawn)) return null;
            SoldierBrain brain = member.Brain;
            int tick = GenTicks.TicksGame;
            if (!brain.AllowGiveThisTick(tick)) return null;
            // A finished action (arrived, reloaded), or a brain that has not decided yet
            // (after a load), decides now.
            if (brain.LastDecisionTick < 0 || brain.DueForDecision(tick)
                || !brain.CurrentValid() && brain.LastDecisionTick != tick)
                brain.Decide(tick);
            return brain.CurrentValid() ? brain.MakeJob() : null;
        }
    }

    /// <summary>Runs soldier brain decisions and makes a changed decision take effect.</summary>
    public static class SoldierBrainDriver
    {
        /// <summary>The brain may replace the pawn's job: nothing of higher priority owns the pawn.</summary>
        public static bool CanCommand(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.InMentalState || pawn.Drafted
                || pawn.IsPrisoner || pawn.IsCarryingPawn()) return false;
            Job job = pawn.CurJob;
            return job == null || !job.playerForced && job.jobGiverThinkTree != pawn.thinker.ConstantThinkTree;
        }

        public static bool FromBrain(Job job) => job?.jobGiver is JobGiver_DoctrineSoldier;

        public static void Tick(RaidMember member, int tick)
        {
            Pawn pawn = member.pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed) return;
            SoldierBrain brain = member.Brain;
            if (!brain.DueForDecision(tick)) return;
            brain.Decide(tick);
            Apply(pawn, brain);
        }

        /// <summary>
        /// Brings the pawn's job in line with the brain. The brain's own job is ended so
        /// the ThinkTree asks the brain again; any other main-tree job is re-checked
        /// through the vanilla override check, which still respects higher nodes.
        /// </summary>
        public static void Apply(Pawn pawn, SoldierBrain brain)
        {
            if (!CanCommand(pawn)) return;
            Job job = pawn.CurJob;
            bool ours = FromBrain(job);
            if (brain.Current.kind == SoldierActionKind.FollowDuty)
            {
                if (ours) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            if (ours && brain.JobMatches(job)) return;
            if (ours) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            else pawn.jobs.CheckForJobOverride();
        }
    }

    // Being hit is the strongest contact cue; the shooter's position is the direction.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Pawn_MindState), nameof(Pawn_MindState.Notify_DamageTaken))]
    public static class Patch_RaidAI_FiredOnByDamage
    {
        public static void Postfix(Pawn_MindState __instance, DamageInfo dinfo)
        {
            Pawn pawn = __instance.pawn;
            Thing shooter = dinfo.Instigator;
            if (shooter == null || pawn == null || !pawn.Spawned || !shooter.HostileTo(pawn)) return;
            GameComponent_RaidForces.Instance?.MemberOf(pawn)?.Brain.NotifyFiredOn(shooter, GenTicks.TicksGame);
        }
    }

    // A near miss is also being fired on.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_BulletImpactNearby))]
    public static class Patch_RaidAI_FiredOnByNearMiss
    {
        public static void Postfix(Pawn __instance, BulletImpactData impactData)
        {
            Thing shooter = impactData.bullet?.Launcher;
            if (shooter == null || !__instance.Spawned || !shooter.HostileTo(__instance)) return;
            GameComponent_RaidForces.Instance?.MemberOf(__instance)?.Brain.NotifyFiredOn(shooter, GenTicks.TicksGame);
        }
    }
}
