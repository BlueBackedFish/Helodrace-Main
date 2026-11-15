using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Economy;

// The colony lands carrying banknotes already lent by a Helod lender. The contract is
// funded from the first tick, so its due date counts from the game start.
public sealed class ScenPart_StartingLoan : ScenPart
{
    public FactionDef lender;
    public int amount = 1000;
    public int days = LoanRules.MaximumDays;

    public override string Summary(Scenario scen)
        => "HD_StartingLoan_Summary".Translate(lender?.label ?? "?", amount, days, LoanRules.CreditFor(amount).ToString("0.##"));

    public override IEnumerable<Thing> PlayerStartingThings()
    {
        ThingDef moneyDef = HelodMoneyTrading.MoneyDef;
        for (int left = amount; left > 0;)
        {
            Thing notes = ThingMaker.MakeThing(moneyDef);
            notes.stackCount = System.Math.Min(moneyDef.stackLimit, left);
            left -= notes.stackCount;
            yield return notes;
        }
    }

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
        if (amount <= 0 || amount > LoanRules.MaximumAmount) yield return "amount is outside the loan limits";
        if (days < LoanRules.MinimumDays || days > LoanRules.MaximumDays) yield return "days is outside the loan limits";
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref lender, "lender");
        Scribe_Values.Look(ref amount, "amount", 1000);
        Scribe_Values.Look(ref days, "days", LoanRules.MaximumDays);
    }
}
