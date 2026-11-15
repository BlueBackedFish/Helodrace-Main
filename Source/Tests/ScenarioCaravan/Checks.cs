using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Helodrace.Economy;
using Helodrace.ModernWar;
using RimWorld;
using Verse;

namespace Helodrace.Tests.ScenarioCaravan;

// Applies the Helod Caravan scenario parts to a real 1.7 quicktest colony and checks
// relations, financial goodwill, the funded loan and the starting items.
public sealed class Checks : GameComponent
{
    private bool started, complete;
    private string output;
    public Checks(Game game) { }
    private void Write(string text) => File.AppendAllText(Path.Combine(output, "checks.txt"), text + "\n");
    private void Check(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); Write("PASS: " + text); }

    private static IEnumerable<Thing> Tree(Thing thing)
    {
        yield return thing;
        CompModularWeaponNode node = thing.TryGetComp<CompModularWeaponNode>();
        if (node == null) yield break;
        for (int i = 0; i < node.ChildCount; i++)
            foreach (Thing child in Tree(node.ChildAt(i))) yield return child;
    }

    public override void GameComponentTick()
    {
        if (started || complete || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdScenarioCaravan", out output)) return;
        started = true;
        try
        {
            Find.TickManager.Pause();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 Helod Caravan scenario audit\n");
            Scenario scen = DefDatabase<ScenarioDef>.GetNamed("HD_Scenario_Caravan").scenario;
            Check(!scen.ConfigErrors().Any(), "Scenario has no config errors");
            Faction player = Faction.OfPlayer;
            Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(ScenPart_HelodStartingRelations.LowFaction));
            Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(ScenPart_HelodStartingRelations.HighFaction));
            var relations = scen.AllParts.OfType<ScenPart_HelodStartingRelations>().Single();
            relations.Apply(Find.FactionManager);
            Check(low.PlayerGoodwill == 40 && low.PlayerRelationKind == FactionRelationKind.Neutral, "LOW starts neutral at 40 goodwill");
            Check(high.PlayerGoodwill == 20 && high.PlayerRelationKind == FactionRelationKind.Neutral, "HIGH starts neutral at 20 goodwill");
            Check(low.RelationKindWith(high) == FactionRelationKind.Neutral, "LOW and HIGH stay neutral to each other");
            var ledger = GameComponent_FinancialGoodwill.Current;
            Check(ledger.Get(low) == 30f && ledger.Get(high) == 30f, "Both lenders start at 30 financial goodwill");

            List<Thing> things = scen.AllParts.SelectMany(p => p.PlayerStartingThings()).ToList();
            int Count(string def) => things.Where(t => t.def.defName == def).Sum(t => t.stackCount);
            Check(Count("HD_Money") == 450 + 1200, "Starting cash is 450 plus the 1200 loan");
            Check(Count("HD_SandwichPanel") == 46 && Count("HD_Gun_M1911_Weapon") == 1 && Count("HD_Gun_M1A1Carbine_Weapon") == 2,
                "46 sandwich panels, one M1911 and two M1A1 carbines");
            Check(Count("HD_FLAM") > 0 && Count("HD_Hardtack") > 0 && Count("MealSimple") > 0 && Count("MedicineIndustrial") > 0 && Count("WoodLog") > 0,
                "FLAM, hardtack, simple meals, medicine and wood are included");
            Check(Count("HD_PlainDogChew") == 16, "16 BTX dog chews cover the Helod BTX dependency");
            Thing rifle = things.Single(t => t.def.defName == "HD_Gun_M16A1_Weapon");
            List<string> parts = Tree(rifle).Select(t => t.def.defName).ToList();
            Write("M16A1 parts: " + string.Join(", ", parts));
            Check(parts.Contains("HD_ModularPart_Scope_LumiconTA11_Part"), "M16A1 carries the TA11 scope");
            Check(parts.Contains("HD_ModularPart_Magazine_STANAG") && !parts.Contains("HD_ModularPart_Magazine_STANAG20_Part"), "M16A1 has the 30-round STANAG magazine");

            int now = Find.TickManager.TicksGame;
            scen.AllParts.OfType<ScenPart_StartingLoan>().Single().PostGameStart();
            LoanContract contract = GameComponent_Loans.Current.OpenContract(low);
            Check(contract != null && contract.Account.Outstanding == 1200 && contract.Account.DeliveryFinished
                && contract.Account.DueTick == now + 60 * 60000, "A funded 1200 Sthaler LOW loan is due in 60 days");
            Check(ledger.Get(low) == 0f && ledger.Get(high) == 30f, "Loan collateral takes LOW financial goodwill to 0 and leaves HIGH at 30");

            foreach (ScenPart part in scen.AllParts.Where(p => p is ScenPart_HelodStartingRelations || p is ScenPart_StartingLoan || p is ScenPart_StartingModularWeapon))
            {
                string summary = part.Summary(scen) + string.Join("", part.GetSummaryListEntries(ScenPart_StartingThing_Defined.PlayerStartWithTag));
                Write("SUMMARY " + part.GetType().Name + ": " + summary);
                Check(!summary.Contains("HD_"), part.GetType().Name + " summary is translated");
            }
            complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0);
        }
        catch (Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
    }
}
