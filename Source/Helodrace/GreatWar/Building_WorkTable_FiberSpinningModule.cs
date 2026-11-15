using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace;

public sealed class Building_WorkTable_FiberSpinningModule : Building_WorkTable
{
    private static FacilityLevel[] feedRequirements;

    // A linked, running reactor (polymer melt) or induction furnace (mineral melt)
    // feeds the spinneret. Each recipe names the feed it needs and drives that
    // facility's work load through its facility requirement.
    public Building_WorkTable FeedSource
    {
        get
        {
            feedRequirements ??= new[]
            {
                new FacilityLevel { field = DefDatabase<FacilityFieldDef>.GetNamed("HD_ChemicalReaction"), level = 1 },
                new FacilityLevel { field = DefDatabase<FacilityFieldDef>.GetNamed("HD_InductionMelting"), level = 1 }
            };
            foreach (FacilityLevel requirement in feedRequirements)
                if (LinkedFacilityRecipes.SatisfyingFacility(requirement, this) is Building_WorkTable source && source.Faction == Faction)
                    return source;
            return null;
        }
    }

    public override string GetInspectString()
        => base.GetInspectString() + "\n" + (FeedSource is { } source
            ? "HD_FiberSpinner_Linked".Translate(source.LabelShort).Resolve()
            : "HD_FiberSpinner_NeedsFeed".Translate().Resolve());
}

[HarmonyPatch(typeof(Building_WorkTable), nameof(Building_WorkTable.UsableForBillsAfterFueling))]
internal static class FiberSpinningModuleUsability
{
    private static void Postfix(Building_WorkTable __instance, ref bool __result)
    {
        if (__result && __instance is Building_WorkTable_FiberSpinningModule module)
            __result = module.FeedSource != null;
    }
}
