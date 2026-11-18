using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Economy;

// The colony starts owing a Helod lender for money spent before landing: only the
// debt arrives. The contract is funded from the first tick, so its due date and
// interest count from the game start.
public sealed class ScenPart_StartingLoan : ScenPart
{
    public FactionDef lender;
    public int amount = 1000;
    public int days = 60;

    public override string Summary(Scenario scen)
        => "HD_StartingLoan_Summary".Translate(ScenPart_HelodStartingRelations.FactionName(lender), amount, days,
            (LoanRules.Terms.dailyInterest * 100f).ToString("0.##"), LoanRules.InterestAtTerm(LoanRules.Terms, amount, days));

    public override void PostGameStart()
    {
        base.PostGameStart();
        Faction faction = Find.FactionManager.FirstFactionOfDef(lender);
        Map map = Find.AnyPlayerHomeMap;
        if (faction == null || map == null || GameComponent_Loans.Current == null) return;
        string signer = map.mapPawns.FreeColonists.FirstOrDefault()?.LabelShort;
        GameComponent_Loans.Current.AddFundedLoan(faction, map, amount, days, signer);
    }

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;
        if (lender == null || !FinancialFactionPolicy.Includes(lender.defName)) yield return "lender is not a Helod financial faction";
        LoanTermsDef terms = LoanRules.Terms;
        if (amount <= 0 || amount > terms.maximumAmount) yield return "amount is outside the loan limits";
        if (days < terms.minimumDays || days > terms.maximumDays) yield return "days is outside the loan limits";
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref lender, "lender");
        Scribe_Values.Look(ref amount, "amount", 1000);
        Scribe_Values.Look(ref days, "days", 60);
    }
}
