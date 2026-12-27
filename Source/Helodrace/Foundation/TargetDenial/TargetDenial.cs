using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation
{
    /// <summary>Jobs, beyond the game's own attack, verb and ability jobs, that single out a pawn for an attack.</summary>
    public sealed class TargetDenialRulesDef : Def
    {
        public List<JobDef> attackJobs = new List<JobDef>();
    }

    /// <summary>
    /// The one place that decides who may be singled out by a player order. Every blocked route asks
    /// <see cref="Blocks"/>, so a different reading of the device (such as "nobody within a radius of it can
    /// designate anything") only has to change that method. AI, automatic fire and turret acquisition never ask.
    /// </summary>
    public static class TargetDenial
    {
        // Parameters made by TargetingParameters.ForAttackAny. A callback-only targeter carries no other sign that it
        // is choosing something to attack.
        private static readonly ConditionalWeakTable<TargetingParameters, object> attackParameters =
            new ConditionalWeakTable<TargetingParameters, object>();
        private static readonly object marker = new object();

        private static HashSet<JobDef> listedAttackJobs;

        /// <summary>True while <paramref name="actor"/> may not be ordered to single out <paramref name="target"/>.</summary>
        public static bool Blocks(Thing actor, LocalTargetInfo target)
        {
            return target.Thing is Pawn pawn && pawn != actor && IsProtected(pawn);
        }

        /// <summary>Whether the pawn wears a running device.</summary>
        public static bool IsProtected(Pawn pawn)
        {
            List<Apparel> worn = pawn?.apparel?.WornApparel;
            if (worn == null)
            {
                return false;
            }
            for (int i = 0; i < worn.Count; i++)
            {
                if (worn[i].GetComp<CompTargetDenial>()?.Running == true)
                {
                    return true;
                }
            }
            return false;
        }

        public static void MarkAttack(TargetingParameters parameters)
        {
            if (parameters != null)
            {
                attackParameters.AddOrUpdate(parameters, marker);
            }
        }

        /// <summary>
        /// Whether the open targeter picks something to attack. Tending, dressing, choosing a crew member and the like
        /// stay available for a friendly wearer.
        /// </summary>
        public static bool IsAttackTargeting(ITargetingSource source, TargetingParameters parameters, Pawn candidate)
        {
            if (source != null)
            {
                return source is Verb || source is CompTargetable || source is CompAbilityEffect_WithDest;
            }
            return candidate.HostileTo(Faction.OfPlayer)
                || parameters != null && attackParameters.TryGetValue(parameters, out _);
        }

        /// <summary>Whether the job is an attack, ability or targeted item use aimed at a protected pawn.</summary>
        public static bool BlocksJob(Pawn actor, Job job)
        {
            return job != null && (Blocks(actor, job.targetA) || Blocks(actor, job.targetB)) && SinglesOutTarget(job);
        }

        private static bool SinglesOutTarget(Job job)
        {
            if (job.def == JobDefOf.AttackMelee || job.def == JobDefOf.AttackStatic
                || job.verbToUse != null || job.ability != null
                || job.targetA.Thing?.TryGetComp<CompTargetable>() != null)
            {
                return true;
            }
            listedAttackJobs ??= new HashSet<JobDef>(
                DefDatabase<TargetDenialRulesDef>.AllDefsListForReading.SelectMany(rules => rules.attackJobs));
            return listedAttackJobs.Contains(job.def);
        }

        public static void NotifyBlocked(Thing target)
        {
            Messages.Message("HD_TargetDenial_Blocked".Translate(target.LabelShort, target), target,
                MessageTypeDefOf.RejectInput, false);
            TargetDenialGlitch.Play(target);
        }
    }
}
