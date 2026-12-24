using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;
using UnityEngine;
using Verse;

namespace Helodrace.ResearchUI
{
    public sealed class HelodResearchSectionDef : Def
    {
        public int order;
        public Color color = new Color(0.3f, 0.6f, 0.7f);
        public List<ResearchProjectDef> projects = new List<ResearchProjectDef>();
        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (projects == null || projects.Any(p => p == null)) yield return "Section projects must resolve";
        }
    }

    public static class ResearchWorkspaceData
    {
        public static HelodResearchSectionDef SectionFor(ResearchProjectDef project) =>
            DefDatabase<HelodResearchSectionDef>.AllDefsListForReading.FirstOrDefault(d => d.projects?.Contains(project) == true);
        private static Dictionary<ResearchProjectDef, List<Def>> parts;
        private static IEnumerable<ResearchLinkDef> ValidLinks => DefDatabase<ResearchLinkDef>.AllDefsListForReading
            .Where(link => link.leftProjects != null && link.rightProjects != null
                && link.leftProjects.All(p => p != null) && link.rightProjects.All(p => p != null));
        public static IEnumerable<ResearchProjectDef> Prerequisites(ResearchProjectDef project) => ResearchQueue.Prerequisites(project);
        public static bool IsHelod(ResearchProjectDef project) => project?.tab?.defName == "HelodTechTab";
        public static List<ResearchLinkDef> LinksFor(ResearchProjectDef project) =>
            ValidLinks.Where(link =>
                link.leftProjects.Contains(project) || link.rightProjects.Contains(project)).ToList();

        public static HashSet<ResearchProjectDef> Predict(ResearchProjectDef project)
        {
            return ResearchPlan.Predict(project,
                DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => p.IsFinished),
                ValidLinks.Select(link =>
                    System.Tuple.Create((IList<ResearchProjectDef>)link.leftProjects, (IList<ResearchProjectDef>)link.rightProjects)),
                p => p.prerequisites ?? Enumerable.Empty<ResearchProjectDef>());
        }

        /// <summary>Parts and cartridges of the modifiable modular weapons that need this research.</summary>
        public static List<Def> PartsFor(ResearchProjectDef project)
        {
            if (parts == null)
            {
                parts = new Dictionary<ResearchProjectDef, List<Def>>();
                var frames = DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading.Where(frame => frame.moddable).ToList();
                var used = DefDatabase<GraphWeaponPartDef>.AllDefsListForReading
                    .Where(part => frames.Any(frame => part.FitsFamily(frame.family))).Cast<Def>()
                    .Concat(frames.SelectMany(frame => frame.ammunition).Select(option => option.ammo).Where(ammo => ammo != null).Distinct());
                foreach (Def part in used)
                    foreach (ResearchProjectDef requirement in RequirementsFor(part).Where(p => p != null).Distinct())
                    {
                        if (!parts.TryGetValue(requirement, out var list)) parts[requirement] = list = new List<Def>();
                        list.Add(part);
                    }
                foreach (var list in parts.Values) list.Sort((a, b) => string.Compare(a.label, b.label, System.StringComparison.CurrentCulture));
            }
            return project != null && parts.TryGetValue(project, out var result) ? result : EmptyParts;
        }
        private static readonly List<Def> EmptyParts = new List<Def>();
        public static List<ResearchProjectDef> RequirementsFor(Def part) =>
            (part is GraphWeaponPartDef graphPart ? graphPart.requiredResearch
                : (part as ThingDef)?.GetCompProperties<CompProperties_ModularAmmunition>()?.requiredResearch) ?? new List<ResearchProjectDef>();
    }
}
