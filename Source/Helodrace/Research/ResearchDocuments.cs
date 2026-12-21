using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Helodrace.ResearchUI;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace
{
    public sealed class CompProperties_ResearchDocument : CompProperties
    {
        public List<string> sectionDefNames = new List<string>();
        public float baseResearchAmount = 350f;
        public int studyDurationTicks = 240;

        public CompProperties_ResearchDocument()
        {
            compClass = typeof(CompResearchDocument);
        }
    }

    public sealed class CompResearchDocument : ThingComp
    {
        public const string StudyJobDefName = "HD_StudyResearchDocument";

        public CompProperties_ResearchDocument Props => (CompProperties_ResearchDocument)props;

        public List<ResearchProjectDef> GetMatchingProjects()
        {
            List<ResearchProjectDef> result = new List<ResearchProjectDef>();
            if (Props?.sectionDefNames == null)
            {
                return result;
            }

            HashSet<ResearchProjectDef> seen = new HashSet<ResearchProjectDef>();
            for (int i = 0; i < Props.sectionDefNames.Count; i++)
            {
                HelodResearchSectionDef section = DefDatabase<HelodResearchSectionDef>.GetNamedSilentFail(Props.sectionDefNames[i]);
                if (section?.projects == null)
                {
                    continue;
                }

                for (int j = 0; j < section.projects.Count; j++)
                {
                    ResearchProjectDef proj = section.projects[j];
                    if (proj != null && seen.Add(proj))
                    {
                        result.Add(proj);
                    }
                }
            }

            return result;
        }

        public List<ResearchProjectDef> GetAvailableProjects()
        {
            List<ResearchProjectDef> all = GetMatchingProjects();
            List<ResearchProjectDef> available = new List<ResearchProjectDef>();
            for (int i = 0; i < all.Count; i++)
            {
                ResearchProjectDef proj = all[i];
                if (!proj.IsFinished && proj.CanStartNow)
                {
                    available.Add(proj);
                }
            }

            return available;
        }

        public ResearchProjectDef ResolveDefaultTarget()
        {
            List<ResearchProjectDef> available = GetAvailableProjects();
            if (available.Count == 0)
            {
                return null;
            }

            ResearchManager rm = Find.ResearchManager;
            if (rm != null)
            {
                for (int i = 0; i < available.Count; i++)
                {
                    if (rm.IsCurrentProject(available[i]))
                    {
                        return available[i];
                    }
                }
            }

            ResearchProjectDef best = available[0];
            float bestProgress = best.ProgressPercent;
            for (int i = 1; i < available.Count; i++)
            {
                float progress = available[i].ProgressPercent;
                if (progress > bestProgress)
                {
                    best = available[i];
                    bestProgress = progress;
                }
            }

            return best;
        }

        public float ComputeResearchGain(Pawn actor)
        {
            int intellectual = actor?.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
            return Props.baseResearchAmount * (1f + intellectual * 0.05f);
        }

        public bool ApplyResearch(Pawn actor, ResearchProjectDef target)
        {
            ResearchProjectDef project = target;
            if (project == null || project.IsFinished || !project.CanStartNow)
            {
                project = ResolveDefaultTarget();
            }

            if (project == null || Find.ResearchManager == null)
            {
                return false;
            }

            float gain = ComputeResearchGain(actor);
            Find.ResearchManager.AddProgress(project, gain, actor);

            int gainRounded = (int)MathF.Round(gain);
            Messages.Message(
                "HD_ResearchDoc_Used".Translate(actor.LabelShortCap, project.LabelCap, gainRounded.ToString()),
                actor,
                MessageTypeDefOf.PositiveEvent);

            if (parent != null && !parent.Destroyed)
            {
                if (parent.stackCount > 1)
                {
                    parent.SplitOff(1).Destroy();
                }
                else
                {
                    parent.Destroy();
                }
            }

            return true;
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (selPawn == null || selPawn.Dead || selPawn.Downed || selPawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            if (selPawn.skills?.GetSkill(SkillDefOf.Intellectual)?.TotallyDisabled == true)
            {
                yield return new FloatMenuOption(
                    "HD_ResearchDoc_DisabledIntellectual".Translate(parent.LabelCap),
                    null);
                yield break;
            }

            if (!selPawn.CanReach(parent, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                yield return new FloatMenuOption(
                    parent.LabelCap + ": " + "CannotReach".Translate(),
                    null);
                yield break;
            }

            if (!selPawn.CanReserve(parent))
            {
                yield return new FloatMenuOption(
                    parent.LabelCap + ": " + "Reserved".Translate(),
                    null);
                yield break;
            }

            List<ResearchProjectDef> available = GetAvailableProjects();
            if (available.Count == 0)
            {
                yield return new FloatMenuOption(
                    "HD_ResearchDoc_NoAvailableProject".Translate(parent.LabelCap),
                    null);
                yield break;
            }

            ResearchProjectDef defaultTarget = ResolveDefaultTarget();
            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption(
                    "HD_ResearchDoc_StudyFor".Translate(parent.LabelCap, defaultTarget.LabelCap),
                    () => OrderStudy(selPawn, defaultTarget)),
                selPawn,
                parent);

            if (available.Count > 1)
            {
                yield return new FloatMenuOption(
                    "HD_ResearchDoc_StudyChoose".Translate(parent.LabelCap),
                    () =>
                    {
                        List<FloatMenuOption> choices = new List<FloatMenuOption>();
                        for (int i = 0; i < available.Count; i++)
                        {
                            ResearchProjectDef chosen = available[i];
                            string pct = chosen.ProgressPercent.ToStringPercent();
                            choices.Add(new FloatMenuOption(
                                $"{chosen.LabelCap} ({pct})",
                                () => OrderStudy(selPawn, chosen)));
                        }

                        Find.WindowStack.Add(new FloatMenu(choices));
                    });
            }
        }

        private void OrderStudy(Pawn actor, ResearchProjectDef target)
        {
            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(StudyJobDefName);
            if (jobDef == null || actor?.jobs == null)
            {
                return;
            }

            Job job = JobMaker.MakeJob(jobDef, parent);
            job.count = 1;
            JobDriver_StudyResearchDocument.SetTargetProject(job, target);
            actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        public override string CompInspectStringExtra()
        {
            List<ResearchProjectDef> all = GetMatchingProjects();
            if (all.Count == 0)
            {
                return null;
            }

            int finished = 0;
            int available = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].IsFinished) finished++;
                else if (all[i].CanStartNow) available++;
            }

            if (finished >= all.Count)
            {
                return "HD_ResearchDoc_InspectAllDone".Translate().ToString();
            }

            return "HD_ResearchDoc_InspectStatus".Translate(available, finished, all.Count).ToString();
        }
    }

    public sealed class JobDriver_StudyResearchDocument : JobDriver
    {
        private static readonly ConditionalWeakTable<Job, ResearchProjectDef> TargetProjects =
            new ConditionalWeakTable<Job, ResearchProjectDef>();

        public static void SetTargetProject(Job job, ResearchProjectDef project)
        {
            if (job == null || project == null)
            {
                return;
            }

            TargetProjects.Remove(job);
            TargetProjects.Add(job, project);
        }

        private static ResearchProjectDef GetTargetProject(Job job)
        {
            return job != null && TargetProjects.TryGetValue(job, out ResearchProjectDef proj) ? proj : null;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);

            CompResearchDocument comp = job.targetA.Thing?.TryGetComp<CompResearchDocument>();
            int duration = comp?.Props?.studyDurationTicks ?? 240;
            yield return Toils_General.WaitWith(TargetIndex.A, duration, useProgressBar: true);

            Toil apply = ToilMaker.MakeToil("ApplyResearchDocument");
            apply.initAction = () =>
            {
                CompResearchDocument doc = job.targetA.Thing?.TryGetComp<CompResearchDocument>();
                if (doc == null)
                {
                    return;
                }

                ResearchProjectDef chosen = GetTargetProject(job);
                if (!doc.ApplyResearch(pawn, chosen))
                {
                    Messages.Message(
                        "HD_ResearchDoc_NoAvailableProject".Translate(job.targetA.Thing.LabelCap),
                        MessageTypeDefOf.RejectInput);
                }
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
