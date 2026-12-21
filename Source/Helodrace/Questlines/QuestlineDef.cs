using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Questlines
{
    public sealed class QuestlineStepDef
    {
        public string id;
        public string label;
        public string description;
        public QuestScriptDef questScript;
        public bool autoStart = true;

        public string ResolvedLabel => label.NullOrEmpty()
            ? (questScript?.label.NullOrEmpty() == false ? questScript.LabelCap.ToString() : id ?? "?")
            : label;
    }

    public interface IQuestlineCondition
    {
        bool IsMet(out string label, out bool met);
    }

    public sealed class QuestlineDef : Def
    {
        public const string HighContactUnifiedBridge = "__HIGH_CONTACT__";

        public string category = "General";
        [MustTranslate] public string finalRewardLabel;
        [MustTranslate] public string finalRewardDescription;
        public List<QuestlineDef> prerequisites = new List<QuestlineDef>();
        public bool requireAnyPrerequisite;

        // Independent unlock conditions (work both standalone and combined with prerequisites).
        public List<ResearchProjectDef> requiredResearch = new List<ResearchProjectDef>();
        public float minWealth;
        public string requiredFaction;
        public int minFactionGoodwill = int.MinValue;
        public bool requireIntranet;
        public Type customConditionClass;

        // Generic multi-step questline definition.
        public List<QuestlineStepDef> steps = new List<QuestlineStepDef>();

        // Optional live bridge to GameComponent_HighContact ("__ROOT__", "__INTRANET__", or a HighContactRouteDef defName).
        public string highContactRouteDefName;

        // Optional manual layout hints for the DAG UI (-1 = auto).
        public int graphColumn = -1;
        public int graphRow = -1;
        public int order;

        public bool IsHighContactBridge => !highContactRouteDefName.NullOrEmpty();

        public bool IsHighContactUnified => highContactRouteDefName == HighContactUnifiedBridge;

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
