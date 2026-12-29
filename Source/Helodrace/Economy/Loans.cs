using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Economy
{
    public sealed class LoanContract : IExposable
    {
        public string ContractId = System.Guid.NewGuid().ToString("N");
        public LoanAccount Account = new LoanAccount();
        public Faction Lender;
        public Map Destination;
        public Pawn Courier;
        public bool Dispatched;
        public int DispatchTick;
        public int ExpiryTick;
        public bool OverdueNotified;
        public int NextCollectionTick = -1;
        public int SignedTick;
        public string SignerName;
        // The settlement debt of the Overseas Settlement Incentive Program: cancelled when the program is completed.
        public bool Program;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ContractId, "contractId");
            Scribe_References.Look(ref Lender, "lender");
            Scribe_References.Look(ref Destination, "destination");
            Scribe_References.Look(ref Courier, "courier");
            Scribe_Values.Look(ref Dispatched, "dispatched");
            Scribe_Values.Look(ref DispatchTick, "dispatchTick");
            Scribe_Values.Look(ref ExpiryTick, "expiryTick");
            Scribe_Values.Look(ref OverdueNotified, "overdueNotified");
            Scribe_Values.Look(ref NextCollectionTick, "nextCollectionTick", -1);
            Scribe_Values.Look(ref SignedTick, "signedTick");
            Scribe_Values.Look(ref SignerName, "signerName");
            Scribe_Values.Look(ref Program, "program");
            Scribe_Values.Look(ref Account.InterestFree, "interestFree");
            Scribe_Values.Look(ref Account.ApprovedAmount, "approvedAmount");
            Scribe_Values.Look(ref Account.DurationDays, "durationDays");
            Scribe_Values.Look(ref Account.Disbursed, "disbursed");
            Scribe_Values.Look(ref Account.Repaid, "repaid");
            Scribe_Values.Look(ref Account.Interest, "interest");
            Scribe_Values.Look(ref Account.InterestPaid, "interestPaid");
            Scribe_Values.Look(ref Account.AccruedTick, "accruedTick", -1);
            Scribe_Values.Look(ref Account.FundedTick, "fundedTick", -1);
            Scribe_Values.Look(ref Account.DeliveryFinished, "deliveryFinished");
        }
    }

    public sealed class GameComponent_Loans : GameComponent
    {
        private static readonly System.Type SettledCaravanToil = typeof(LordJob_TradeWithColony).Assembly.GetType("RimWorld.LordToil_DefendTraderCaravan", true);
        private static readonly System.Reflection.FieldInfo MeetingSpot = HarmonyLib.AccessTools.Field(typeof(LordJob_TradeWithColony), "chillSpot");
        private List<LoanContract> contracts = new List<LoanContract>();
        public GameComponent_Loans(Game game) { }
        public static GameComponent_Loans Current => Verse.Current.Game?.GetComponent<GameComponent_Loans>();
        // The program debt leaves room for an ordinary loan. Once overdue it is collected and repaid like one.
        public LoanContract OpenContract(Faction lender)
            => contracts.FirstOrDefault(c => c.Lender == lender && !c.Program && !c.Account.Closed)
                ?? contracts.FirstOrDefault(c => c.Lender == lender && c.Program && c.Account.Overdue(Find.TickManager.TicksGame));

        public LoanContract ProgramDebt => contracts.FirstOrDefault(c => c.Program && !c.Account.Closed);

        // Returns the amount written off. Nothing counts as repaid, so no credit or trust is earned.
        public int CancelProgramDebt()
        {
            LoanContract debt = ProgramDebt;
            if (debt == null) return 0;
            contracts.Remove(debt);
            return debt.Account.OwedAt(Find.TickManager.TicksGame, LoanRules.Terms);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref contracts, "loans", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && contracts == null) contracts = new List<LoanContract>();
        }

        private static string ConnectionFailure(Pawn actor, CompTelegraphTable terminal)
        {
            string failure = terminal?.TransmissionFailure(terminal.Provider, true);
            if (terminal == null) return "HD_Telegraph_Status_ProviderUnavailable".Translate();
            if (failure != null) return failure;
            if (actor == null || !actor.Spawned || actor.Map != terminal.parent.Map || actor.Dead || actor.Downed
                || actor.Faction != Faction.OfPlayer || !actor.health.capacities.CapableOf(PawnCapacityDefOf.Talking)
                || actor.skills == null || actor.skills.GetSkill(SkillDefOf.Social).TotallyDisabled)
                return "HD_Telegraph_OperatorUnavailable".Translate();
            return null;
        }

        public string BorrowFailure(Faction lender, int amount, int days)
        {
            if (lender == null || lender.defeated || !TelegraphNetworkRules.IsProvider(lender.def.defName))
                return "HD_Telegraph_Status_ProviderUnavailable".Translate();
            if (GameComponent_CompanyRelations.Current?.IsUnlocked(TelegraphCompany.NationalIndustrialCredit) != true)
                return "HD_Company_Locked".Translate(TelegraphCompanies.Name(TelegraphCompany.NationalIndustrialCredit));
            if (contracts.Any(c => c.Account.Overdue(Find.TickManager.TicksGame))) return "HD_Loan_OverdueBlock".Translate();
            if (OpenContract(lender) != null) return "HD_Loan_AlreadyOpen".Translate();
            LoanTermsDef terms = LoanRules.Terms;
            float financial = CreditStanding(lender);
            if (lender.PlayerGoodwill + financial < terms.requiredCombinedGoodwill)
                return "HD_Loan_NeedsCombined".Translate(terms.requiredCombinedGoodwill);
            if (!LoanRules.CanBorrow(terms, lender.PlayerGoodwill, financial, amount, days))
                return "HD_Loan_InvalidTerms".Translate(terms.minimumDays, terms.maximumDays, LoanRules.CreditLimit(terms, financial));
            return null;
        }

        public static float CreditStanding(Faction lender) => GameComponent_FinancialGoodwill.Current?.Get(lender) ?? 0f;

        public bool TryBorrow(Pawn actor, CompTelegraphTable terminal, int amount, int days, out string reason)
        {
            reason = ConnectionFailure(actor, terminal) ?? BorrowFailure(terminal.Provider, amount, days);
            if (reason != null) return false;
            Faction lender = terminal.Provider;
            if (!terminal.TryTransmit())
            {
                reason = "HD_Company_NeedsCells".Translate(1);
                return false;
            }
            int now = Find.TickManager.TicksGame;
            contracts.Add(new LoanContract
            {
                Lender = lender, Destination = terminal.parent.Map, SignedTick = now, SignerName = actor?.LabelShort,
                DispatchTick = now + Rand.RangeInclusive(60000, 120000), ExpiryTick = now + 240000,
                Account = new LoanAccount { ApprovedAmount = amount, DurationDays = days }
            });
            Messages.Message("HD_Loan_Signed".Translate(amount, days, LoanRules.InterestAtTerm(LoanRules.Terms, amount, days)),
                actor, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        // A loan already paid out before the colony lands, as a scenario start.
        public LoanContract AddFundedLoan(Faction lender, Map destination, int amount, int days, string signer, bool program = false)
        {
            int now = Find.TickManager.TicksGame;
            var account = new LoanAccount { ApprovedAmount = amount, DurationDays = days, InterestFree = program };
            account.TryDisburse(amount);
            account.FinishDelivery(now);
            var contract = new LoanContract
            {
                Lender = lender, Destination = destination, SignedTick = now, SignerName = signer,
                Dispatched = true, DispatchTick = now, ExpiryTick = now, Account = account, Program = program
            };
            contracts.Add(contract);
            return contract;
        }

        public bool TryRepay(Pawn actor, CompTelegraphTable terminal, LoanContract contract, int amount, out string reason)
        {
            reason = ConnectionFailure(actor, terminal);
            if (reason != null) return false;
            int now = Find.TickManager.TicksGame;
            if (contract == null || !contracts.Contains(contract) || contract.Lender != terminal.Provider
                || !contract.Account.DeliveryFinished || amount <= 0 || amount > contract.Account.OwedAt(now, LoanRules.Terms))
            {
                reason = "HD_Loan_InvalidRepayment".Translate();
                return false;
            }
            contract.Account.Accrue(now, LoanRules.Terms);
            ProcessOverdue(contract, now);
            if (!terminal.Network.TryPay(actor, amount, out reason)) return false;
            contract.Account.TryRepay(amount, out int interest);
            // Interest is the lender's fee, so it builds credit like a paid service.
            if (interest > 0)
            {
                GameComponent_FinancialGoodwill.Current?.RecordServicePayment(contract.Lender, interest);
                GameComponent_CompanyRelations.Current?.RecordPaymentTrust(TelegraphCompany.NationalIndustrialCredit, interest);
            }
            Messages.Message("HD_Loan_Repaid".Translate(amount, interest, amount - interest, contract.Account.Owed),
                actor, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 250 != 0) return;
            LoanTermsDef terms = LoanRules.Terms;
            foreach (LoanContract contract in contracts)
            {
                if (!contract.Account.DeliveryFinished) TickDelivery(contract, now);
                contract.Account.Accrue(now, terms);
                ProcessOverdue(contract, now);
                ProcessCollection(contract, now, terms);
            }
        }

        private static void ProcessOverdue(LoanContract contract, int now)
        {
            if (contract.OverdueNotified || !contract.Account.Overdue(now)) return;
            LoanTermsDef terms = LoanRules.Terms;
            contract.OverdueNotified = true;
            contract.NextCollectionTick = contract.Account.DueTick + terms.collectionIntervalDays * 60000;
            // The financial charge is based on the delivered principal, not the current balance.
            ContractArrears.Process(contract.Lender, CaravanLossKind.LoanOverdue, "Loan_" + contract.ContractId,
                TelegraphCompanies.Name(TelegraphCompany.NationalIndustrialCredit), contract.Destination?.Parent.LabelCap,
                contract.Account.Owed, LoanRules.CreditFor(contract.Account.Disbursed));
            Find.LetterStack.ReceiveLetter("HD_Loan_OverdueTitle".Translate(),
                "HD_Loan_Overdue".Translate(contract.Lender?.Name ?? "?", contract.Account.Owed,
                    (terms.overdueDailyInterest * 100f).ToString("0.##"), terms.collectionIntervalDays)
                    + (contract.Program ? "\n\n" + "HD_ProgramDebt_OverdueNote".Translate() : TaggedString.Empty), LetterDefOf.NegativeEvent);
        }

        // Collectors visit the settlement at a fixed interval while the debt is overdue,
        // take whatever Sthaler they find there, and cut goodwill if it falls short.
        private static void ProcessCollection(LoanContract contract, int now, LoanTermsDef terms)
        {
            if (!contract.OverdueNotified || contract.NextCollectionTick < 0 || now < contract.NextCollectionTick
                || !contract.Account.Overdue(now)) return;
            contract.NextCollectionTick = now + terms.collectionIntervalDays * 60000;
            int seized = 0;
            Map map = contract.Destination;
            ThingDef moneyDef = HelodMoneyTrading.MoneyDef;
            if (map != null && Find.Maps.Contains(map) && moneyDef != null)
                foreach (Thing note in map.listerThings.ThingsOfDef(moneyDef).Where(t => !t.Position.Fogged(map)).ToList())
                {
                    int count = System.Math.Min(contract.Account.Owed - seized, note.stackCount);
                    if (count <= 0) break;
                    note.SplitOff(count).Destroy();
                    seized += count;
                }
            if (seized > 0) contract.Account.TryRepay(seized, out _);
            int penalty = 0;
            if (contract.Account.Owed > 0 && contract.Lender != null)
            {
                int before = contract.Lender.PlayerGoodwill;
                contract.Lender.TryAffectGoodwillWith(Faction.OfPlayer, -terms.shortfallGoodwillPenalty);
                penalty = System.Math.Max(0, before - contract.Lender.PlayerGoodwill);
            }
            Find.LetterStack.ReceiveLetter("HD_Loan_CollectionTitle".Translate(),
                (contract.Account.Owed > 0 ? "HD_Loan_CollectionShort" : "HD_Loan_CollectionSettled")
                    .Translate(contract.Lender?.Name ?? "?", seized, contract.Account.Owed, penalty, terms.collectionIntervalDays),
                LetterDefOf.NegativeEvent);
        }

        private void TickDelivery(LoanContract contract, int now)
        {
            Map map = contract.Destination;
            if (map == null || !Find.Maps.Contains(map) || contract.Lender == null || contract.Lender.defeated || now >= contract.ExpiryTick)
            {
                FinishDelivery(contract, now);
                return;
            }
            if (!contract.Dispatched)
            {
                if (now < contract.DispatchTick) return;
                contract.DispatchTick = now + 2500;
                var existing = new HashSet<Pawn>(map.mapPawns.AllPawnsSpawned);
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentDefOf.TraderCaravanArrival.category, map);
                parms.faction = contract.Lender;
                parms.traderKind = DefDatabase<TraderKindDef>.GetNamed(TelegraphCompanies.FinancialTrader);
                parms.forced = true;
                bool arrived;
                using (FinancialCaravanScope.Enter(contract.Lender))
                    arrived = IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(parms);
                if (!arrived) return;
                contract.Dispatched = true;
                contract.Courier = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => !existing.Contains(p)
                    && p.Faction == contract.Lender && p.trader?.traderKind == parms.traderKind);
                if (contract.Courier == null) FinishDelivery(contract, now);
                return;
            }
            Pawn courier = contract.Courier;
            Lord lord = courier?.Spawned == true ? courier.GetLord() : null;
            if (courier == null || courier.Dead || !courier.Spawned || courier.Map != map
                || !(lord?.LordJob is LordJob_FinancialCaravan job) || !job.Protected
                || lord.CurLordToil is LordToil_ExitMap || lord.CurLordToil is LordToil_ExitMapAndEscortCarriers)
            {
                FinishDelivery(contract, now);
                return;
            }
            // The native caravan travels to its meeting spot before defending/trading there.
            if (courier.Downed || courier.InMentalState || !SettledCaravanToil.IsInstanceOfType(lord.CurLordToil)
                || courier.Position.DistanceTo((IntVec3)MeetingSpot.GetValue(job)) > 8f) return;
            ThingDef moneyDef = HelodMoneyTrading.MoneyDef;
            while (contract.Account.Undelivered > 0)
            {
                Thing notes = ThingMaker.MakeThing(moneyDef);
                notes.stackCount = System.Math.Min(moneyDef.stackLimit, contract.Account.Undelivered);
                if (!GenPlace.TryPlaceThing(notes, courier.Position, map, ThingPlaceMode.Near,
                    (placed, count) => contract.Account.TryDisburse(count)))
                {
                    if (!notes.Destroyed) notes.Destroy();
                    return;
                }
            }
            FinishDelivery(contract, now);
        }

        private static void FinishDelivery(LoanContract contract, int now)
        {
            contract.Account.FinishDelivery(now);
            Messages.Message((contract.Account.Disbursed > 0 ? "HD_Loan_Delivered" : "HD_Loan_DeliveryCancelled")
                .Translate(contract.Account.Disbursed, contract.Account.DurationDays),
                MessageTypeDefOf.NeutralEvent);
        }
    }
}
