using System;
using System.Linq;
using System.Xml.Linq;
using Helodrace;
using Helodrace.Economy;
using RimWorld;
using Verse;
using Verse.AI.Group;

internal static partial class Program
{
    private const int Day = 60000;

    private static void Loans()
    {
        // The shipped Def must carry the same numbers as the class defaults used below.
        var shipped = XDocument.Load("Defs/Finance/LoanTerms.xml").Root.Elements().Single();
        var defaults = new LoanTermsDef();
        foreach (var field in typeof(LoanTermsDef).GetFields().Where(f => f.DeclaringType == typeof(LoanTermsDef)))
        {
            var element = shipped.Element(field.Name);
            Check(element != null && Convert.ChangeType(element.Value, field.FieldType, System.Globalization.CultureInfo.InvariantCulture)
                .Equals(field.GetValue(defaults)), "HD_LoanTerms matches the documented default: " + field.Name);
        }
        var terms = defaults;
        DefDatabase<LoanTermsDef>.Value = terms;

        Check(LoanRules.CreditLimit(terms, 0f) == 400 && LoanRules.CreditLimit(terms, -50f) == 400,
            "A colony without financial standing still has the 400 Sthaler base credit");
        Check(LoanRules.CreditLimit(terms, 40f) == 1200 && LoanRules.CreditLimit(terms, 0.05f) == 401
            && LoanRules.CreditLimit(terms, 100f) == 2400, "Each financial goodwill point widens credit by 20 Sthaler up to 2400");
        Check(LoanRules.CreditLimit(terms, float.NaN) == 0, "Non-finite standing grants no credit");
        Check(LoanRules.CanBorrow(terms, 20, 0f, 400, 15), "A new colony at the default starting goodwill can borrow the base credit");
        Check(!LoanRules.CanBorrow(terms, 20, 0f, 401, 15), "Principal above the credit limit is rejected");
        Check(!LoanRules.CanBorrow(terms, -10, 5f, 100, 15), "Combined goodwill below zero is rejected");
        Check(LoanRules.CanBorrow(terms, -30, 100f, 2400, 60), "Hostile diplomacy can still borrow on strong financial standing");
        foreach (int amount in new[] { -1, 0, 2401, int.MaxValue })
            Check(!LoanRules.CanBorrow(terms, 100, 100f, amount, 15), "Invalid amounts are rejected: " + amount);
        foreach (int days in new[] { -1, 0, 61, int.MaxValue })
            Check(!LoanRules.CanBorrow(terms, 100, 100f, 20, days), "Invalid repayment terms are rejected: " + days);
        Check(!LoanRules.CanBorrow(terms, 100, float.NaN, 20, 15) && !LoanRules.CanBorrow(terms, 100, float.PositiveInfinity, 20, 15),
            "Non-finite credit cannot authorize a loan");
        Check(LoanRules.InterestAtTerm(terms, 800, 5) == 20 && LoanRules.InterestAtTerm(terms, 400, 15) == 30
            && LoanRules.InterestAtTerm(terms, 1200, 60) == 360 && LoanRules.InterestAtTerm(terms, 1, 1) == 1,
            "Simple interest at the due date is 0.5% per day, rounded up to whole notes");
        Interest(terms);

        var setup = LoanSettlement();
        var loans = setup.loans; var ledger = setup.ledger; var terminal = setup.terminal;
        var actor = setup.actor; var lender = setup.lender; var map = setup.map;
        int now = Find.TickManager.TicksGame;
        terminal.Cells = 0;
        Check(!loans.TryBorrow(actor, terminal, 800, 5, out _) && loans.OpenContract(lender) == null,
            "A failed transmission cannot schedule delivery");
        terminal.Cells = 10;
        actor.Downed = true;
        Check(!loans.TryBorrow(actor, terminal, 800, 5, out _) && terminal.Cells == 10, "An unavailable operator cannot sign");
        actor.Downed = false;
        Check(loans.BorrowFailure(lender, 1201, 5) != null, "The production component enforces the credit limit");
        Check(loans.TryBorrow(actor, terminal, 800, 5, out _), "An eligible loan signs through the production component");
        var contract = loans.OpenContract(lender);
        Check(ledger.Get(lender) == 40f && terminal.Cells == 9 && Balance(map) == 0, "Signing consumes one cell and no goodwill, without minting immediate cash");
        Check(contract.DispatchTick == now + 60000 && contract.Account.FundedTick == -1, "Delivery is scheduled independently of the repayment clock");
        Check(!loans.TryBorrow(actor, terminal, 1, 1, out _) && terminal.Cells == 9, "A second open contract with the same lender is rejected");
        Check(!loans.TryRepay(actor, terminal, contract, 1, out _), "Undelivered cash cannot be repaid");

        loans = ReloadLoans(loans);
        contract = loans.OpenContract(lender);
        Check(contract.Lender == lender && contract.Destination == map && contract.Account.ApprovedAmount == 800
            && contract.Account.DurationDays == 5, "Saving pending delivery preserves faction, map, amount and term");
        IncidentDefOf.TraderCaravanArrival.Worker.Execute = parms =>
        {
            Check(FinancialCaravanScope.Current == lender && parms.faction == lender
                && parms.traderKind == DefDatabase<TraderKindDef>.Value, "Delivery requests the financial caravan with scoped safe conduct");
            var courier = new Pawn { Map = map, Faction = lender, trader = new Pawn_TraderTracker { traderKind = parms.traderKind },
                Lord = new Lord { LordJob = new LordJob_FinancialCaravan(), CurLordToil = new LordToil() } };
            map.mapPawns.AllPawnsSpawned.Add(courier);
            return true;
        };
        Find.TickManager.TicksGame = contract.DispatchTick - 250; loans.GameComponentTick();
        Check(IncidentDefOf.TraderCaravanArrival.Worker.Attempts == 0 && Balance(map) == 0, "No caravan or cash appears prematurely");
        Find.TickManager.TicksGame += 250; loans.GameComponentTick();
        Check(contract.Dispatched && contract.Courier != null && Balance(map) == 0 && FinancialCaravanScope.Current == null,
            "The real incident path binds its merchant and clears the temporary generation scope");
        loans = ReloadLoans(loans); contract = loans.OpenContract(lender);
        Check(contract.Dispatched && contract.Courier == map.mapPawns.AllPawnsSpawned[0], "In-transit courier references survive saving");
        Find.TickManager.TicksGame += 250; loans.GameComponentTick();
        Check(Balance(map) == 0, "The courier must reach its meeting spot before cash is dropped");
        contract.Courier.Lord.CurLordToil = new LordToil_DefendTraderCaravan();
        GenPlace.PlacesBeforeFailure = 2;
        GenPlace.PartialPlacement = 33;
        Find.TickManager.TicksGame += 250; loans.GameComponentTick();
        Check(Balance(map) == 33 && contract.Account.Disbursed == 33 && !contract.Account.DeliveryFinished,
            "A failed placement that partially merged into an existing stack records only the actual amount");
        Check(contract.Account.Interest == 0d, "No interest accrues before delivery is complete");
        loans = ReloadLoans(loans); contract = loans.OpenContract(lender);
        GenPlace.PlacesBeforeFailure = int.MaxValue;
        Find.TickManager.TicksGame += 250; loans.GameComponentTick();
        int funded = Find.TickManager.TicksGame;
        Check(Balance(map) == 800 && contract.Account.Disbursed == 800 && contract.Account.DeliveryFinished,
            "Resuming a partial delivery after reload never duplicates money");
        Check(contract.Account.DueTick == funded + 5 * Day, "Repayment clock begins at completed cash delivery");
        loans.GameComponentTick();
        Check(Balance(map) == 800 && IncidentDefOf.TraderCaravanArrival.Worker.Attempts == 1, "Completed delivery cannot respawn cash or a second caravan");
        Check(!loans.TryRepay(actor, terminal, contract, 801, out _) && Balance(map) == 800,
            "Overpayment is rejected before consuming cash");

        for (int i = 0; i < Day / 250; i++) { Find.TickManager.TicksGame += 250; loans.GameComponentTick(); }
        Check(Math.Abs(contract.Account.Interest - 4d) < 1e-6 && contract.Account.Owed == 804,
            "One day of scheduled accrual on 800 Sthaler adds exactly 4 Sthaler of interest");
        lender.PlayerGoodwill = -80; lender.Hostile = true;
        Check(loans.TryRepay(actor, terminal, contract, 204, out _) && Balance(map) == 596
            && contract.Account.InterestPaid == 4 && contract.Account.Principal == 600 && ledger.Get(lender) == 40.2f,
            "Partial repayment settles interest first and credits the interest as a paid service, without an eligibility recheck");
        Check(lender.PlayerGoodwill == -80 && terminal.Cells == 9, "Repayment does not alter diplomacy or consume a second transmission cell");
        foreach (Thing note in map.listerThings.AllThings.Where(t => t.def == DefDatabase<ThingDef>.Value)) note.Forbidden = true;
        Check(!loans.TryRepay(actor, terminal, contract, 1, out _) && contract.Account.Principal == 600,
            "Unavailable cash cannot reduce the loan");
        foreach (Thing note in map.listerThings.AllThings) note.Forbidden = false;
        loans = ReloadLoans(loans); contract = loans.OpenContract(lender);
        Check(contract.Account.Repaid == 200 && contract.Account.InterestPaid == 4 && contract.Account.AccruedTick == funded + Day,
            "Partial repayments and the accrual clock survive save/load");

        int letters = Find.LetterStack.Count;
        lender.PlayerGoodwill = 20;
        Find.TickManager.TicksGame = contract.Account.DueTick; loans.GameComponentTick(); loans.GameComponentTick();
        Check(Find.LetterStack.Count == letters + 1 && contract.OverdueNotified, "The due boundary sends exactly one overdue letter");
        Check(contract.Account.Owed == 612, "Four more days at 0.5% on the remaining 600 principal leave 612 owed at the due date");
        var losses = GameComponent_CaravanLosses.Current;
        var overdueEntry = losses.Entries(lender).Single(e => e.Kind == CaravanLossKind.LoanOverdue);
        Check(overdueEntry.Count == 612 && overdueEntry.Value == 3060d && overdueEntry.GoodwillPenalty == 30,
            "The amount owed at default is recorded, converted from Sthaler to silver");
        Check(lender.PlayerGoodwill == -10 && ledger.Get(lender) == 20.2f && overdueEntry.FinancialPenalty.ToString("0.##") == "20",
            "Loan default deducts 30 diplomacy and half a point per 20 Sthaler delivered, once");
        var otherLender = new Faction { def = lender.def, PlayerGoodwill = 100 };
        ledger.TrySet(otherLender, 100f);
        Check(loans.BorrowFailure(otherLender, 20, 15) == "HD_Loan_OverdueBlock", "An overdue loan prevents new borrowing across lenders");
        loans = ReloadLoans(loans); contract = loans.OpenContract(lender); loans.GameComponentTick();
        Check(Find.LetterStack.Count == letters + 1 && losses.Entries(lender).Count() == 1 && ledger.Get(lender) == 20.2f,
            "Reloading cannot duplicate an overdue notice, loss record or penalty");
        Check(contract.Account.OwedAt(contract.Account.DueTick + Day, terms) == 624, "Overdue principal accrues 2% per day");

        Check(contract.NextCollectionTick == contract.Account.DueTick + 3 * Day, "Collectors are scheduled three days after default");
        Find.TickManager.TicksGame = contract.NextCollectionTick - 250; loans.GameComponentTick();
        Check(Balance(map) == 596 && Find.LetterStack.Count == letters + 1, "Collectors do not arrive early");
        Notes(map, 50).Position.IsFogged = true;
        Find.TickManager.TicksGame += 250; loans.GameComponentTick();
        Check(Balance(map) == 50 && contract.Account.Owed == 52 && contract.Account.Principal == 52,
            "Collectors take visible Sthaler toward interest then principal, leaving fogged cash");
        Check(lender.PlayerGoodwill == -20 && Find.LetterStack.Count == letters + 2 && ledger.Get(lender) == 20.2f,
            "A shortfall costs 10 diplomacy and seized interest earns no financial goodwill");
        Check(contract.NextCollectionTick == Find.TickManager.TicksGame + 3 * Day, "Collectors return three days later while debt remains");
        loans = ReloadLoans(loans); contract = loans.OpenContract(lender);
        Check(contract.NextCollectionTick == Find.TickManager.TicksGame + 3 * Day, "The collection schedule survives save/load");
        foreach (Thing note in map.listerThings.AllThings) note.Position.IsFogged = false;
        Notes(map, 10);
        Check(loans.TryRepay(actor, terminal, contract, 52, out _) && contract.Account.Closed && Balance(map) == 8,
            "Full overdue repayment closes the debt and keeps the default penalty");
        Check(loans.OpenContract(lender) == null && loans.BorrowFailure(otherLender, 20, 15) == null,
            "Clearing the overdue debt removes the global borrowing restriction");
        Find.TickManager.TicksGame += 3 * Day; loans.GameComponentTick();
        Check(Balance(map) == 8 && Find.LetterStack.Count == letters + 2, "Collectors stop once the debt is closed");
        Check(!loans.TryRepay(actor, terminal, contract, 1, out _), "Closed contracts cannot take more payments");
        Check(losses.Total(lender, CaravanLossKind.LoanOverdue) == 3060d, "Repaying arrears does not erase their historical loss record");

        DeliveryFailures();
        var english = XDocument.Load("Languages/English/Keyed/Loans.xml").Root.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);
        var korean = XDocument.Load("Languages/Korean (한국어)/Keyed/Loans.xml").Root.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);
        Check(english.Keys.OrderBy(k => k).SequenceEqual(korean.Keys.OrderBy(k => k)), "Loan contract and notification keys match between languages");
        foreach (string key in english.Keys)
            Check(System.Text.RegularExpressions.Regex.Matches(english[key], @"\{\d+\}").Select(m => m.Value).OrderBy(v => v)
                .SequenceEqual(System.Text.RegularExpressions.Regex.Matches(korean[key], @"\{\d+\}").Select(m => m.Value).OrderBy(v => v)),
                "Loan translation placeholders match: " + key);
        Current.Game = null;
    }

    private static void Interest(LoanTermsDef terms)
    {
        var account = new LoanAccount { ApprovedAmount = 800, DurationDays = 5 };
        account.TryDisburse(800); account.FinishDelivery(0);
        Check(account.OwedAt(Day, terms) == 804 && account.OwedAt(5 * Day, terms) == 820 && account.OwedAt(6 * Day, terms) == 836,
            "Interest is 0.5% per day until the due date and 2% per day after it");
        Check(account.OwedAt(5 * Day + 1, terms) == 821, "Any part of a note of interest is owed as a whole note");
        account.Accrue(3 * Day, terms); account.Accrue(7 * Day, terms);
        Check(Math.Abs(account.Interest - 52d) < 1e-6, "An accrual spanning the due date splits normal and overdue days");
        Check(account.TryRepay(30, out int part) && part == 30 && account.Principal == 800 && account.Owed == 822,
            "A payment smaller than the interest goes to interest only");
        Check(account.TryRepay(822, out part) && part == 22 && account.Closed, "Paying the total owed closes the account");
        var small = new LoanAccount { ApprovedAmount = 10, DurationDays = 1 };
        small.TryDisburse(10); small.FinishDelivery(0); small.Accrue(Day / 2, terms);
        Check(small.InterestDue == 1 && small.TryRepay(1, out part) && part == 1 && small.Interest == 0d && small.Owed == 10,
            "A fractional interest balance is settled by one note");
        Check(!small.TryRepay(11, out _) && !small.TryRepay(0, out _), "Payments above the total or of zero are rejected");
        var cancelled = new LoanAccount { ApprovedAmount = 100, DurationDays = 1 };
        cancelled.FinishDelivery(0);
        Check(cancelled.Closed && cancelled.OwedAt(10 * Day, terms) == 0, "An undelivered loan never accrues interest");
    }

    private static void DeliveryFailures()
    {
        var s = LoanSettlement();
        Check(s.loans.TryBorrow(s.actor, s.terminal, 800, 1, out _), "A new settlement can request a loan");
        var contract = s.loans.OpenContract(s.lender);
        IncidentDefOf.TraderCaravanArrival.Worker.Execute = _ => false;
        Find.TickManager.TicksGame = contract.DispatchTick; s.loans.GameComponentTick();
        Check(!contract.Dispatched && !contract.Account.DeliveryFinished, "Unavailable caravan entry retries");
        Check(contract.DispatchTick == Find.TickManager.TicksGame + 2500, "An unsuccessful caravan arrival retries after one hour");
        Find.TickManager.TicksGame = contract.ExpiryTick; s.loans.GameComponentTick(); s.loans.GameComponentTick();
        Check(contract.Account.Closed && Balance(s.map) == 0 && s.ledger.Get(s.lender) == 40f,
            "Expired undelivered loans close with nothing owed");

        Check(s.loans.TryBorrow(s.actor, s.terminal, 800, 1, out _), "A cancelled delivery does not block a later contract");
        contract = s.loans.OpenContract(s.lender);
        contract.Dispatched = true;
        contract.Account.TryDisburse(200); Notes(s.map, 200);
        // A missing saved courier must cancel, never generate a replacement convoy or more cash.
        int attempts = IncidentDefOf.TraderCaravanArrival.Worker.Attempts;
        Find.TickManager.TicksGame += 250; s.loans.GameComponentTick();
        Check(contract.Account.DeliveryFinished && contract.Account.Owed == 200
            && IncidentDefOf.TraderCaravanArrival.Worker.Attempts == attempts,
            "A lost courier ends delivery and retains debt only for cash already handed over");
        Check(s.loans.TryRepay(s.actor, s.terminal, contract, 200, out _) && contract.Account.Closed,
            "A partially cancelled delivery can be repaid at once without interest");
        Check(s.loans.TryBorrow(s.actor, s.terminal, 800, 1, out _), "Further borrowing is allowed after full repayment");
        Find.Maps.Clear(); Find.TickManager.TicksGame += 250; s.loans.GameComponentTick();
        Check(s.loans.OpenContract(s.lender) == null, "Removing the destination cancels an unfunded loan");
    }

    private static GameComponent_Loans ReloadLoans(GameComponent_Loans loans)
    {
        Scribe.Values.Clear(); Scribe.Loading = false; loans.ExposeData();
        var loaded = new GameComponent_Loans(Current.Game);
        Scribe.Loading = true; loaded.ExposeData(); Scribe.Loading = false;
        Current.Game.Components[typeof(GameComponent_Loans)] = loaded;
        return loaded;
    }

    private static (Map map, Faction lender, Pawn actor, CompTelegraphTable terminal, GameComponent_Loans loans, GameComponent_FinancialGoodwill ledger) LoanSettlement()
    {
        var game = new Game(); Current.Game = game;
        var ledger = new GameComponent_FinancialGoodwill(game);
        var loans = new GameComponent_Loans(game);
        game.Components[typeof(GameComponent_FinancialGoodwill)] = ledger;
        game.Components[typeof(GameComponent_Loans)] = loans;
        game.Components[typeof(GameComponent_CaravanLosses)] = new GameComponent_CaravanLosses(game);
        Find.TickManager.TicksGame = 1000; GenDate.LocalHour = 12; Rand.UseMaximum = false;
        DefDatabase<ThingDef>.Value = new ThingDef { defName = "HD_Money" };
        DefDatabase<TraderKindDef>.Value = new TraderKindDef();
        DefDatabase<LoanTermsDef>.Value = new LoanTermsDef();
        var s = Settlement(); Notes(s.map, 250);
        Check(s.network.TryRequestInstallation(s.trader, s.actor, out _), "Loan fixture has an installed telegraph");
        Check(ledger.Get(s.trader.Faction) == 12.5f, "Successful installation records its actual 250-note service payment");
        Find.TickManager.TicksGame += 120000;
        Find.Maps.Clear(); Find.Maps.Add(s.map);
        s.trader.Faction.PlayerGoodwill = 30; ledger.TrySet(s.trader.Faction, 40f);
        var terminal = new CompTelegraphTable { parent = s.map.listerThings.AllThings[0], Network = s.network };
        terminal.parent.Comp = terminal;
        IncidentDefOf.TraderCaravanArrival.Worker.Attempts = 0;
        GenPlace.PlacesBeforeFailure = int.MaxValue;
        GenPlace.PartialPlacement = 0;
        return (s.map, s.trader.Faction, s.actor, terminal, loans, ledger);
    }
}
