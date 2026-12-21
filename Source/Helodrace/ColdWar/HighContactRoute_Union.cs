using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy.ProductionContracts;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Outlander union route (Docs/HighFaction_Contact.md, "외지인 연합 루트"). Common line: steps 1-5, needs an alliance
    /// with a vanilla OutlanderCivil faction. Short line: 2C (Investor), then 4 and 5, open at once; the Helods already
    /// know the state's commercial band, so the wiretap (3) is skipped.
    /// 1 and 5 are radio calls, 2 / 2C invest goods in the union's joint venture over the radio, 3 plants analysis
    /// equipment at a Vesenica radio station unseen, 4 installs relays at three world points by caravan, and 5 returns
    /// the investment with a share and connects the colony to the intranet (Defs/ColdWar/HighContact_Union.xml).
    /// </summary>
    public class HighContactRoute_Union : HighContactRoute
    {
        /// <summary>Slate flag without which the union step quest roots refuse to run.</summary>
        public const string AllowedFlag = "highContactUnionAllowed";
        /// <summary>Wait before offering a step again when it could not be given or ended without an outcome.</summary>
        public const int ShortRetryTicks = GenDate.TicksPerDay;
        /// <summary>Wait after a failed wiretap before the union sends new equipment.</summary>
        public const int WiretapRetryTicks = 5 * GenDate.TicksPerDay;
        /// <summary>Days between the first call and the news of the joint venture.</summary>
        public static readonly IntRange VentureWaitDays = new IntRange(5, 8);
        /// <summary>Days between the last relay and the union's call (default).</summary>
        public static readonly IntRange PartnershipWaitDays = new IntRange(1, 3);
        /// <summary>Step after another route made contact while the colony's investment was in: the share is paid out.</summary>
        public const string PayoutStep = "Payout";
        /// <summary>Days between contact by another route and the payout of the colony's share.</summary>
        public static readonly IntRange PayoutWaitDays = new IntRange(2, 4);
        /// <summary>The investment comes back as principal × this.</summary>
        public const float ReturnFactor = 1.2f;
        /// <summary>Principal assumed when a debug action skips the investment.</summary>
        public const int DebugInvestment = 1500;

        private Faction union;
        private int investedValue;

        public int InvestedValue => investedValue;
        public int ReturnValue => (int)Math.Ceiling(investedValue * ReturnFactor - 0.0001f);

        public override bool CommonEntryMet() => GameComponent_HighContact.UnionAlly() != null;

        public override TaggedString CommonEntryText() => "HD_HighContactRoute_Union_Entry".Translate();

        private static readonly string[] CommonSteps = { "1", "2", "3", "4", "5" };
        private static readonly string[] ShortSteps = { "2C", "4", "5" };

        public static IReadOnlyList<string> StepsForLine(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? ShortSteps : CommonSteps;

        public override IReadOnlyList<string> StepSequence(HighContactLine line) => StepsForLine(line);

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "2C" : "1";

        public static string QuestDefFor(string step)
        {
            switch (step)
            {
                case "1": return "HD_Quest_HighContactUnion_Contact";
                case "2": return "HD_Quest_HighContactUnion_JointVenture";
                case "2C": return "HD_Quest_HighContactUnion_Investor";
                case "3": return "HD_Quest_HighContactUnion_Wiretap";
                case "4": return "HD_Quest_HighContactUnion_RelayNetwork";
                case "5": return "HD_Quest_HighContactUnion_TradePartnership";
                default: return null;
            }
        }

        /// <summary>
        /// The outlander union the route deals with: an allied union first (the common line's entry), else the one with
        /// the best goodwill (the short line needs no alliance). Once chosen it stays the route's partner while it
        /// exists, even if the alliance later breaks, since an opened route does not close (default).
        /// </summary>
        public Faction Union
        {
            get
            {
                if (union is { defeated: false })
                {
                    return union;
                }

                union = GameComponent_HighContact.UnionAlly();
                if (union == null)
                {
                    FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(GameComponent_HighContact.UnionFactionDefName);
                    union = Find.FactionManager.AllFactionsListForReading
                        .Where(f => f.def == def && !f.defeated && !f.IsPlayer)
                        .OrderByDescending(f => f.PlayerGoodwill)
                        .FirstOrDefault();
                }

                return union;
            }
        }

        // ---- Steps -------------------------------------------------------------------------------------------

        public Slate StepSlate()
        {
            Slate slate = new Slate();
            slate.Set(AllowedFlag, true);
            slate.Set("highFaction", GameComponent_HighContact.HighFaction);
            slate.Set("unionFaction", Union);
            slate.Set("investedValue", investedValue.ToString("N0"));
            slate.Set("returnValue", ReturnValue.ToString("N0"));
            return slate;
        }

        /// <summary>Whether the colony's goods are in the joint venture: the investment step (2 or 2C) is behind the route.</summary>
        public bool HasInvested => Step == "3" || Step == "4" || Step == "5" || Step == PayoutStep;

        /// <summary>
        /// Contact came through another route. Without an investment the route simply closes. With one, the union keeps
        /// the colony's share: the remaining steps are dropped and the share is paid out after <see cref="PayoutWaitDays"/>.
        /// </summary>
        public override void OnContactMadeElsewhere()
        {
            if (!HasInvested)
            {
                Supersede();
                return;
            }

            DropStepQuest();
            GoToStep(PayoutStep);
            Wait(PayoutWaitDays.RandomInRange * GenDate.TicksPerDay);
            Letter("HD_HighContactUnion_PayoutPendingLabel",
                "HD_HighContactUnion_PayoutPendingText".Translate(Union?.Name ?? "?", GameComponent_HighContact.HighFaction?.Name ?? "?"),
                LetterDefOf.NeutralEvent);
        }

        protected override void RouteTick()
        {
            if (Step == PayoutStep)
            {
                PayOut();
                return;
            }

            if (StepQuest != null)
            {
                return;
            }

            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefFor(Step) ?? "");
            Map target = HighContactRoute_Empire.HomeMap() ?? Find.AnyPlayerHomeMap;
            Slate slate = StepSlate();
            if (def == null || target == null || Union == null || GameComponent_HighContact.HighFaction == null || !def.CanRun(slate, target))
            {
                Wait(ShortRetryTicks);
                return;
            }

            GiveStepQuest(def, slate);
        }

        protected override void OnStepQuestEnded(Quest quest, QuestState outcome)
        {
            if (outcome == QuestState.EndedSuccess)
            {
                QuestPart_HighContactUnionRadio radio = quest.PartsListForReading.OfType<QuestPart_HighContactUnionRadio>().FirstOrDefault();
                if (radio != null && radio.paidValue > 0)
                {
                    investedValue = radio.paidValue;
                }

                Advance();
            }
            else
            {
                Wait(Step == "3" ? WiretapRetryTicks : ShortRetryTicks);
            }
        }

        /// <summary>The current step is done: tells the player what was learned and moves on.</summary>
        private void Advance()
        {
            string highName = GameComponent_HighContact.HighFaction?.Name ?? "?";
            string unionName = Union?.Name ?? "?";
            switch (Step)
            {
                case "1":
                    Letter("HD_HighContactUnion_ContactLabel", "HD_HighContactUnion_ContactText".Translate(unionName, highName),
                        LetterDefOf.NeutralEvent);
                    GoToStep("2");
                    Wait(VentureWaitDays.RandomInRange * GenDate.TicksPerDay);
                    return;
                case "2":
                    EnsureInvestment();
                    Letter("HD_HighContactUnion_VentureLabel",
                        "HD_HighContactUnion_VentureText".Translate(unionName, highName, investedValue.ToString("N0")), LetterDefOf.NeutralEvent);
                    GoToStep("3");
                    return;
                case "2C":
                    EnsureInvestment();
                    Letter("HD_HighContactUnion_InvestorLabel",
                        "HD_HighContactUnion_InvestorText".Translate(unionName, highName, investedValue.ToString("N0")), LetterDefOf.NeutralEvent);
                    GoToStep("4");
                    return;
                case "3":
                    Letter("HD_HighContactUnion_WiretapDoneLabel", "HD_HighContactUnion_WiretapDoneText".Translate(unionName, highName),
                        LetterDefOf.PositiveEvent);
                    GoToStep("4");
                    return;
                case "4":
                    Letter("HD_HighContactUnion_RelaysDoneLabel", "HD_HighContactUnion_RelaysDoneText".Translate(unionName, highName),
                        LetterDefOf.PositiveEvent);
                    GoToStep("5");
                    Wait(PartnershipWaitDays.RandomInRange * GenDate.TicksPerDay);
                    return;
                case "5":
                    FinishPartnership();
                    return;
                case PayoutStep:
                    PayOut();
                    return;
            }
        }

        private void EnsureInvestment()
        {
            if (investedValue <= 0)
            {
                investedValue = DebugInvestment;
            }
        }

        /// <summary>Step 5: the investment returns as principal × <see cref="ReturnFactor"/> in silver by drop pod.</summary>
        private void FinishPartnership()
        {
            LookTargets look = DropReturn(out int silver);
            Complete(grantIntranet: true);
            Find.LetterStack.ReceiveLetter("HD_HighContactUnion_PartnershipLabel".Translate(),
                "HD_HighContactUnion_PartnershipText".Translate(Union?.Name ?? "?", GameComponent_HighContact.HighFaction?.Name ?? "?",
                    investedValue.ToString("N0"), silver.ToString("N0")),
                LetterDefOf.PositiveEvent, look, GameComponent_HighContact.HighFaction, Contact?.LineQuest);
        }

        /// <summary>Contact came another way: the share returns the same, and the route ends without granting anything more.</summary>
        private void PayOut()
        {
            LookTargets look = DropReturn(out int silver);
            Complete(grantIntranet: false);
            Find.LetterStack.ReceiveLetter("HD_HighContactUnion_PayoutLabel".Translate(),
                "HD_HighContactUnion_PayoutText".Translate(Union?.Name ?? "?", GameComponent_HighContact.HighFaction?.Name ?? "?",
                    investedValue.ToString("N0"), silver.ToString("N0")),
                LetterDefOf.PositiveEvent, look, Union, Contact?.LineQuest);
        }

        private LookTargets DropReturn(out int silver)
        {
            EnsureInvestment();
            silver = ReturnValue;
            Map map = HighContactRoute_Empire.HomeMap() ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return null;
            }

            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, ContractMoney.Make(ThingDefOf.Silver, silver), forbid: false);
            return new LookTargets(spot, map);
        }

        private void Letter(string labelKey, TaggedString text, LetterDef def) =>
            Find.LetterStack.ReceiveLetter(labelKey.Translate(), text, def, null, Union, Contact?.LineQuest);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref union, "union");
            Scribe_Values.Look(ref investedValue, "investedValue");
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        private void DebugJumpTo(string step)
        {
            if (State == HighContactRouteState.Locked)
            {
                Open(sendLetter: false);
            }

            DropStepQuest();
            GoToStep(step);
        }

        private void DebugSucceedStep()
        {
            DropStepQuest();
            Advance();
        }

        private static HighContactRoute_Union DebugRoute()
        {
            GameComponent_HighContact contact = GameComponent_HighContact.Instance;
            if (contact.Stage != HighContactStage.LineStarted)
            {
                contact.StartLine(HighContactLineUtility.LineOf(Find.Scenario));
            }

            HighContactRoute_Union route = contact.Route<HighContactRoute_Union>();
            if (route == null)
            {
                Log.Warning("[Helodrace] HIGH contact has no outlander union route: " + contact.DescribeFor(Find.CurrentMap));
            }

            return route;
        }

        [DebugAction("Helodrace/HIGH contact", "Union route: jump to step...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugJumpToStep()
        {
            HighContactRoute_Union route = DebugRoute();
            if (route == null)
            {
                return;
            }

            List<DebugMenuOption> options = new[] { "1", "2", "2C", "3", "4", "5" }
                .Select(step => new DebugMenuOption(step + " " + ("HD_HighContactRoute_Union_Step_" + step).Translate(), DebugMenuOptionMode.Action,
                    () => route.DebugJumpTo(step)))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_HighContactUnion_DebugPickStep".Translate()));
        }

        [DebugAction("Helodrace/HIGH contact", "Union route: succeed current step", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugSucceedCurrentStep()
        {
            HighContactRoute_Union route = DebugRoute();
            if (route != null && route.State == HighContactRouteState.Active)
            {
                route.DebugSucceedStep();
            }
        }

        [DebugAction("Helodrace/HIGH contact", "Union route: log state", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLogState()
        {
            HighContactRoute_Union route = DebugRoute();
            if (route != null)
            {
                Log.Message($"[Helodrace] Union route {route.Describe()} union={route.Union?.Name ?? "none"} "
                    + $"invested={route.InvestedValue} return={route.ReturnValue} relayPlan={QuestNode_Root_HighContactUnionRelays.DescribePlan()}");
            }
        }
    }
}
