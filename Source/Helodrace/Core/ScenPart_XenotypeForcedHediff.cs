using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace;

// The native forced health condition, limited to pawns of the listed xenotypes.
public sealed class ScenPart_XenotypeForcedHediff : ScenPart_ForcedHediff
{
    private static readonly AccessTools.FieldRef<ScenPart_PawnModifier, float> Chance =
        AccessTools.FieldRefAccess<ScenPart_PawnModifier, float>("chance");
    private static readonly AccessTools.FieldRef<ScenPart_ForcedHediff, HediffDef> Hediff =
        AccessTools.FieldRefAccess<ScenPart_ForcedHediff, HediffDef>("hediff");

    public List<XenotypeDef> xenotypes = new List<XenotypeDef>();

    private bool Allows(Pawn pawn) => pawn.genes?.Xenotype != null && xenotypes.Contains(pawn.genes.Xenotype);

    public override string Summary(Scenario scen)
        => "HD_XenotypeForcedHediff_Summary".Translate(
            xenotypes.Select(x => x.label).ToCommaList(true), Chance(this).ToStringPercent(), Hediff(this)?.label ?? "?");

    // The native hook runs mid-generation; wait until the xenotype is final.
    protected override void ModifyNewPawn(Pawn p) { }

    protected override void ModifyPawnPostGenerate(Pawn p, bool redressed)
    {
        if (!redressed && Allows(p)) base.ModifyNewPawn(p);
    }

    protected override void ModifyHideOffMapStartingPawnPostMapGenerate(Pawn p)
    {
        if (Allows(p)) base.ModifyHideOffMapStartingPawnPostMapGenerate(p);
    }

    // Keep separate parts for separate xenotype lists instead of merging into one condition.
    public override bool TryMerge(ScenPart other) => false;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref xenotypes, "xenotypes", LookMode.Def);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && xenotypes == null) xenotypes = new List<XenotypeDef>();
    }
}
