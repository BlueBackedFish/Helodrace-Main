using System.Collections.Generic;
using Verse;

namespace Helodrace.ModernWar
{
    /// <summary>
    /// A cartridge modular weapons and mixed belts can load: the bullet it fires, its names, its image
    /// and the research it needs. The research is kept here because ThingDef.researchPrerequisites
    /// would list every cartridge separately on the vanilla research screen.
    /// </summary>
    public sealed class CompProperties_ModularAmmunition : CompProperties
    {
        public List<ResearchProjectDef> requiredResearch = new List<ResearchProjectDef>();
        public ThingDef projectileOverride;
        public string ammunitionType;
        /// <summary>Machine-readable calibre; cartridges of one calibre can be mixed.</summary>
        public string ammunitionCaliber;
        public string feedingRoundTexPath;
        public ModularWeaponInternalStats internalStats;

        public CompProperties_ModularAmmunition() => compClass = typeof(CompModularAmmunition);

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (projectileOverride == null) yield return parentDef.defName + " has no projectile.";
            if (ammunitionType.NullOrEmpty()) yield return parentDef.defName + " has no ammunitionType.";
            if (ammunitionCaliber.NullOrEmpty()) yield return parentDef.defName + " has no ammunitionCaliber.";
            if (internalStats == null) yield break;
            if (internalStats.ammunitionPrecisionFactor != 0f
                && (internalStats.ammunitionPrecisionFactor < 0.5f || internalStats.ammunitionPrecisionFactor > 1.35f))
                yield return parentDef.defName + " needs an ammunition precision factor in 0.5..1.35.";
            if (internalStats.mechanicalPrecision != 0f)
                yield return parentDef.defName + " must author cartridge precision with ammunitionPrecisionFactor, not mechanicalPrecision.";
        }
    }

    /// <summary>
    /// Carries nothing itself; the data is in the properties. A comp the engine can create has to exist, because
    /// an item whose comp list ends up empty throws in ThingWithComps.GetComp while it is being made.
    /// </summary>
    public sealed class CompModularAmmunition : ThingComp
    {
    }
}
