using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Questlines
{
    public sealed class QuestlineStepDef
    {
        public string id;
        public string label;
        public string description;
        [MustTranslate] public string rewardSummary;
        public QuestScriptDef questScript;
        public bool autoStart = true;
        /// <summary>Companies that must be open before this step starts.</summary>
        public List<TelegraphCompany> requiredCompanies = new List<TelegraphCompany>();
        /// <summary>A letter sent with the step's quest, such as the introduction of the person who gives it.</summary>
        [MustTranslate] public string introLabel;
        [MustTranslate] public string introText;

        public IEnumerable<TelegraphCompany> MissingCompanies => requiredCompanies.Where(c => Economy.GameComponent_CompanyRelations.Current?.IsUnlocked(c) != true);

        public string ResolvedLabel => label.NullOrEmpty()
            ? (questScript?.label.NullOrEmpty() == false ? questScript.LabelCap.ToString() : id ?? "?")
            : label;
    }

    public interface IQuestlineCondition
    {
        bool IsMet(out string label, out bool met);
    }

    public sealed class QuestlineCompanyTrustRequirement
    {
        public TelegraphCompany company;
        public float minTrust = -1f;
        public float minBaseTrust = -1f;
        public float minActivityTrust = -999f;
    }

    /// <summary>
    /// Marks a step of this questline as one that is played in another questline. Both steps show the link; the link by
    /// itself does not start or complete anything.
    /// </summary>
    public sealed class QuestlineStepLink
    {
        public string step;
        public QuestlineDef questline;
        public string linkedStep;
    }

    public sealed class QuestlineStepRequirement
    {
        public QuestlineDef questline;
        public string step;
    }

    public sealed class QuestlineSubLineDef
    {
        public string id;
        [MustTranslate] public string label;
        [MustTranslate] public string shortLabel;
        public List<QuestlineStepDef> steps = new List<QuestlineStepDef>();

        public string ResolvedLabel => label.NullOrEmpty() ? (id ?? "?") : label;
        public string ResolvedShortLabel => shortLabel.NullOrEmpty() ? ResolvedLabel : shortLabel;
    }

    public sealed class QuestlineDef : Def
    {
        public const string HighContactUnifiedBridge = "__HIGH_CONTACT__";
        public const string FrontierProgramBridge = "__FRONTIER_PROGRAM__";

        public string category = "General";
        [MustTranslate] public string finalRewardLabel;
        [MustTranslate] public string finalRewardDescription;
        public List<QuestlineDef> prerequisites = new List<QuestlineDef>();
        public bool requireAnyPrerequisite;

        // Independent unlock conditions (work both standalone and combined with prerequisites).
        public List<ResearchProjectDef> requiredResearch = new List<ResearchProjectDef>();
        public float minWealth;
        public float minDaysPassed;
        public bool requireProtectionEnded;
        public string requiredFaction;
        public int minFactionGoodwill = int.MinValue;
        public bool requireIntranet;
        /// <summary>Steps are given over the telegraph or radio, so each one starts only while the settlement can be reached.</summary>
        public bool needsCommLink;
        public List<TelegraphCompany> requiredUnlockedCompanies = new List<TelegraphCompany>();
        public List<QuestlineCompanyTrustRequirement> requiredCompanyTrust = new List<QuestlineCompanyTrustRequirement>();
        public List<QuestlineStepRequirement> requiredCompletedSteps = new List<QuestlineStepRequirement>();
        public Type customConditionClass;

        // Generic multi-step questline definition.
        public List<QuestlineStepDef> steps = new List<QuestlineStepDef>();

        // Optional independent parallel sub-lines (e.g. one line per company contact).
        public List<QuestlineSubLineDef> subLines = new List<QuestlineSubLineDef>();

        /// <summary>Steps that lead into another questline. Works for bridged questlines too, by the id of their step.</summary>
        public List<QuestlineStepLink> stepLinks = new List<QuestlineStepLink>();

        // Optional live bridge to a dedicated questline GameComponent ("__HIGH_CONTACT__", "__FRONTIER_PROGRAM__", etc.).
        public string bridgeId;

        // Optional manual layout hints for the DAG UI (-1 = auto).
        public int graphColumn = -1;
        public int graphRow = -1;
        public int order;

        public bool IsBridge => !bridgeId.NullOrEmpty();

        public bool HasSubLines => subLines != null && subLines.Count > 0;

        public QuestlineStepDef FindStepDef(string stepId) =>
            steps?.Find(s => s.id == stepId) ?? subLines?.SelectMany(l => l.steps).FirstOrDefault(s => s.id == stepId);

        public bool IsHighContactUnified => bridgeId == HighContactUnifiedBridge;

        public bool IsFrontierProgram => bridgeId == FrontierProgramBridge;

        /// <summary>The name and description as shown: the program goes by others for a group that has its own.</summary>
        public string Title => (IsFrontierProgram ? FrontierProgramStep.VariantText("HD_Questline_FP_Title") : null) ?? LabelCap.Resolve();

        public string Summary => (IsFrontierProgram ? FrontierProgramStep.VariantText("HD_Questline_FP_Summary") : null) ?? description ?? string.Empty;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (HasPrerequisiteCycle(this, new HashSet<QuestlineDef>(), new HashSet<QuestlineDef>()))
            {
                yield return $"QuestlineDef '{defName}' is part of a prerequisite cycle (DAG required).";
            }

            if (steps != null && steps.Count > 0)
            {
                HashSet<string> seen = new HashSet<string>();
                for (int i = 0; i < steps.Count; i++)
                {
                    QuestlineStepDef step = steps[i];
                    if (step == null)
                    {
                        continue;
                    }

                    if (step.id.NullOrEmpty())
                    {
                        yield return $"QuestlineDef '{defName}' has a step at index {i} with an empty id.";
                    }
                    else if (!seen.Add(step.id))
                    {
                        yield return $"QuestlineDef '{defName}' has duplicate step id '{step.id}'.";
                    }
                }
            }

            foreach (QuestlineStepLink link in stepLinks)
            {
                if (link.questline == null || link.questline == this)
                {
                    yield return $"QuestlineDef '{defName}' links step '{link.step}' to no other questline.";
                }
                else if (!link.questline.IsBridge && link.questline.FindStepDef(link.linkedStep) == null)
                {
                    yield return $"QuestlineDef '{defName}' links step '{link.step}' to '{link.linkedStep}', which '{link.questline.defName}' does not have.";
                }

                if (!IsBridge && !steps.Any(s => s.id == link.step) && !subLines.SelectMany(l => l.steps).Any(s => s.id == link.step))
                {
                    yield return $"QuestlineDef '{defName}' links its step '{link.step}', which does not exist.";
                }
            }

            if (customConditionClass != null && !typeof(IQuestlineCondition).IsAssignableFrom(customConditionClass))
            {
                yield return $"QuestlineDef '{defName}' customConditionClass '{customConditionClass.FullName}' does not implement IQuestlineCondition.";
            }
        }

        private static bool HasPrerequisiteCycle(
            QuestlineDef node,
            HashSet<QuestlineDef> visiting,
            HashSet<QuestlineDef> visited)
        {
            if (node == null || visited.Contains(node))
            {
                return false;
            }

            if (!visiting.Add(node))
            {
                return true;
            }

            if (node.prerequisites != null)
            {
                for (int i = 0; i < node.prerequisites.Count; i++)
                {
                    if (HasPrerequisiteCycle(node.prerequisites[i], visiting, visited))
                    {
                        return true;
                    }
                }
            }

            visiting.Remove(node);
            visited.Add(node);
            return false;
        }
    }
}
