using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Economy;

// Helod scenarios set the colony's opening standing with the Mercantile Association
// (LOW) and, optionally, the Providence State (HIGH), plus each lender's financial
// goodwill. LOW and HIGH are always neutral toward each other. Runs once after world
// generation, before the colony lands.
public sealed class ScenPart_HelodStartingRelations : ScenPart
{
    public const string LowFaction = "HD_HelodCivilLowFaction";
    public const string HighFaction = "HD_HelodCivilHighFaction";
    public const string EmpireFaction = "Empire";
    public int lowGoodwill = 20;
    public FactionRelationKind lowKind = FactionRelationKind.Ally;
    public bool setHighRelation;
    public int highGoodwill;
    public FactionRelationKind highKind = FactionRelationKind.Neutral;
    public bool setEmpireRelation = true;
    public int empireGoodwill = -80;
    public FactionRelationKind empireKind = FactionRelationKind.Hostile;
    public float lowFinancialGoodwill;
    public float highFinancialGoodwill;

    public override string Summary(Scenario scen)
    {
        var lines = new List<string> { Line(LowFaction, lowKind, lowGoodwill) };
        if (setHighRelation) lines.Add(Line(HighFaction, highKind, highGoodwill));
        if (setEmpireRelation && DefDatabase<FactionDef>.GetNamedSilentFail(EmpireFaction) != null)
            lines.Add(Line(EmpireFaction, empireKind, empireGoodwill));
        if (lowFinancialGoodwill != 0f) lines.Add(FinancialLine(LowFaction, lowFinancialGoodwill));
        if (highFinancialGoodwill != 0f) lines.Add(FinancialLine(HighFaction, highFinancialGoodwill));
        return string.Join("\n", lines);
    }

    // The faction's own name (e.g. Providence State), not its kind label (Vesenica State).
    public static string FactionName(FactionDef def)
        => def == null ? "?" : def.fixedName.NullOrEmpty() ? def.label : def.fixedName;

    private static string FactionLabel(string defName) => FactionName(DefDatabase<FactionDef>.GetNamedSilentFail(defName));

    private static string Line(string faction, FactionRelationKind kind, int goodwill)
        => "HD_StartingRelations_Summary".Translate(FactionLabel(faction), kind.GetLabel(), goodwill);

    private static string FinancialLine(string faction, float goodwill)
        => "HD_StartingRelations_FinancialSummary".Translate(FactionLabel(faction), goodwill.ToString("0.##"));

    public override void PostWorldGenerate()
    {
        base.PostWorldGenerate();
        Apply(Find.FactionManager);
    }

    public void Apply(FactionManager manager)
    {
        Faction player = manager.OfPlayer;
        Faction low = manager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail(LowFaction));
        Faction high = manager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail(HighFaction));
        Faction empire = manager.OfEmpire;
        if (player != null && low != null) Set(player, low, lowKind, lowGoodwill);
        if (player != null && high != null && setHighRelation) Set(player, high, highKind, highGoodwill);
        if (player != null && empire != null && setEmpireRelation) Set(player, empire, empireKind, empireGoodwill);
        if (low != null && high != null) Set(low, high, FactionRelationKind.Neutral, 0);
        var ledger = GameComponent_FinancialGoodwill.Current;
        if (ledger == null) return;
        if (low != null && lowFinancialGoodwill != 0f) ledger.TrySet(low, lowFinancialGoodwill);
        if (high != null && highFinancialGoodwill != 0f) ledger.TrySet(high, highFinancialGoodwill);
    }

    private static void Set(Faction a, Faction b, FactionRelationKind kind, int goodwill)
    {
        a.SetRelation(new FactionRelation(b, kind) { baseGoodwill = goodwill });
        // SetRelation mirrors only the kind; keep goodwill symmetrical as world generation does.
        b.RelationWith(a).baseGoodwill = goodwill;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lowGoodwill, "lowGoodwill", 20);
        Scribe_Values.Look(ref lowKind, "lowKind", FactionRelationKind.Ally);
        Scribe_Values.Look(ref setHighRelation, "setHighRelation");
        Scribe_Values.Look(ref highGoodwill, "highGoodwill");
        Scribe_Values.Look(ref highKind, "highKind", FactionRelationKind.Neutral);
        Scribe_Values.Look(ref setEmpireRelation, "setEmpireRelation", true);
        Scribe_Values.Look(ref empireGoodwill, "empireGoodwill", -80);
        Scribe_Values.Look(ref empireKind, "empireKind", FactionRelationKind.Hostile);
        Scribe_Values.Look(ref lowFinancialGoodwill, "lowFinancialGoodwill");
        Scribe_Values.Look(ref highFinancialGoodwill, "highFinancialGoodwill");
    }
}
