using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// LOW route through the Mercantile Association (Docs/HighFaction_Contact.md, "LOW 루트"). Common line: steps 1-5,
    /// opened at goodwill 50 or more with the Association. Short line: 1C, 2C, 3C, open at once. Every step is a quest
    /// (Defs/ColdWar/HighContact_Low.xml); the route gives it, waits for it to end and moves on.
    /// </summary>
    public class HighContactRoute_Low : HighContactRoute
    {
        public const int CommonEntryGoodwill = 50;
        /// <summary>Slate flag without which the LOW step quest roots refuse to run.</summary>
        public const string AllowedFlag = "highContactLowAllowed";
        public static readonly IntRange InformantDelayDays = new IntRange(3, 5);
        public const int RetryTicks = 5 * GenDate.TicksPerDay;
        public const int DeathRetryTicks = GenDate.TicksPerYear;
        /// <summary>Wait before offering a step again when it could not be given or ended without an outcome.</summary>
        public const int ShortRetryTicks = GenDate.TicksPerDay;

        private Quest ignoredQuest;

        public override bool CommonEntryMet()
        {
            Faction low = GameComponent_HighContact.LowFaction;
            return low != null && low.PlayerGoodwill >= CommonEntryGoodwill;
        }

        public override TaggedString CommonEntryText() =>
            "HD_HighContactRoute_Low_Entry".Translate(GameComponent_HighContact.LowFaction?.Name ?? "?", CommonEntryGoodwill);

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "1C" : "1";

        public static string QuestDefFor(string step)
        {
            switch (step)
            {
                case "1": return "HD_Quest_HighContactLow_KnowSomeone";
                case "1C": return "HD_Quest_HighContactLow_OldContacts";
                case "2": return "HD_Quest_HighContactLow_PriceOfInformation";
                case "3": return "HD_Quest_HighContactLow_CrudeMarket";
                case "4":
                case "2C": return "HD_Quest_HighContactLow_MissingPerson";
                case "5":
                case "3C": return "HD_Quest_HighContactLow_BusinessAsUsual";
                default: return null;
            }
        }

        private static string NextStep(string step)
        {
            switch (step)
            {
                case "1": return "2";
                case "2": return "3";
                case "3": return "4";
                case "4": return "5";
                case "1C": return "2C";
                case "2C": return "3C";
                default: return null;
            }
        }

        private static bool IsRescueStep(string step) => step == "4" || step == "2C";

        private static bool IsLastStep(string step) => step == "5" || step == "3C";

        public static Slate StepSlate()
        {
            Slate slate = new Slate();
            slate.Set(AllowedFlag, true);
            slate.Set("highFaction", GameComponent_HighContact.HighFaction);
            slate.Set("lowFaction", GameComponent_HighContact.LowFaction);
            slate.Set("company", TelegraphCompanies.Name(TelegraphCompany.ContinentalPetroleum));
            return slate;
        }

        protected override void RouteTick()
        {
            if (StepQuest != null)
            {
                return;
            }

            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefFor(Step) ?? "");
            Map target = Find.AnyPlayerHomeMap;
            Slate slate = StepSlate();
            if (def == null || target == null || !def.CanRun(slate, target))
            {
                Wait(ShortRetryTicks);
                return;
            }

            GiveStepQuest(def, slate);
        }

        protected override void OnStepQuestEnded(Quest quest, QuestState outcome)
        {
            if (quest == ignoredQuest)
            {
                ignoredQuest = null;
                return;
            }

            if (IsRescueStep(Step))
            {
                HighContactLowRescueResult result = quest.PartsListForReading.OfType<QuestPart_HighContactLowRescue>()
                    .FirstOrDefault()?.result ?? HighContactLowRescueResult.Pending;
                if (result == HighContactLowRescueResult.Pending && outcome == QuestState.EndedSuccess)
                {
                    result = HighContactLowRescueResult.Rescued;
                }

                FinishRescue(result, quest.PartsListForReading.OfType<QuestPart_HighContactLowRescue>().FirstOrDefault()?.contact);
                return;
            }

            if (outcome == QuestState.EndedSuccess)
            {
                Advance();
            }
            else if (Step == "3")
            {
                Messages.Message("HD_HighContactLow_CrudeFailed".Translate(RetryTicks.ToStringTicksToPeriod()),
                    MessageTypeDefOf.NegativeEvent, false);
                Wait(RetryTicks);
            }
            else
            {
                Wait(ShortRetryTicks);
            }
        }

        /// <summary>The current step is done: tells the player what was learned and moves on.</summary>
        private void Advance()
        {
            string step = Step;
            Faction high = GameComponent_HighContact.HighFaction;
            Faction low = GameComponent_HighContact.LowFaction;
            string company = TelegraphCompanies.Name(TelegraphCompany.ContinentalPetroleum);
            string highName = high?.Name ?? "?";
            string lowName = low?.Name ?? "?";
            if (IsLastStep(step))
            {
                Complete(grantIntranet: true);
                Letter("HD_HighContactLow_ConnectedLabel", "HD_HighContactLow_ConnectedText".Translate(highName, lowName), LetterDefOf.PositiveEvent);
                return;
            }

            switch (step)
            {
                case "1":
                    Letter("HD_HighContactLow_AskedLabel", "HD_HighContactLow_AskedText".Translate(lowName), LetterDefOf.NeutralEvent);
                    GoToStep(NextStep(step));
                    Wait(InformantDelayDays.RandomInRange * GenDate.TicksPerDay);
                    return;
                case "1C":
                    Letter("HD_HighContactLow_OldContactsLabel", "HD_HighContactLow_OldContactsText".Translate(highName, lowName), LetterDefOf.NeutralEvent);
                    break;
                case "2":
                    Letter("HD_HighContactLow_InformationLabel", "HD_HighContactLow_InformationText".Translate(highName, company), LetterDefOf.NeutralEvent);
                    break;
                case "3":
                    Letter("HD_HighContactLow_CrudeDoneLabel", "HD_HighContactLow_CrudeDoneText".Translate(highName, company), LetterDefOf.NeutralEvent);
                    break;
            }

            GoToStep(NextStep(step));
        }

        private void FinishRescue(HighContactLowRescueResult result, Pawn contact)
        {
            string name = contact?.LabelShort ?? "HD_HighContactLow_TheContact".Translate().Resolve();
            switch (result)
            {
                case HighContactLowRescueResult.Rescued:
                    Letter("HD_HighContactLow_RescuedLabel", "HD_HighContactLow_RescuedText".Translate(name, GameComponent_HighContact.HighFaction?.Name ?? "?"),
                        LetterDefOf.PositiveEvent);
                    GoToStep(NextStep(Step));
                    break;
                case HighContactLowRescueResult.Killed:
                    Seal();
                    Letter("HD_HighContactLow_SealedLabel", "HD_HighContactLow_SealedText".Translate(name, GameComponent_HighContact.HighFaction?.Name ?? "?"),
                        LetterDefOf.NegativeEvent);
                    break;
                case HighContactLowRescueResult.Died:
                    Letter("HD_HighContactLow_DiedLabel", "HD_HighContactLow_DiedText".Translate(name, DeathRetryTicks.ToStringTicksToPeriod()),
                        LetterDefOf.NegativeEvent);
                    Wait(DeathRetryTicks);
                    break;
                default:
                    Letter("HD_HighContactLow_RescueFailedLabel", "HD_HighContactLow_RescueFailedText".Translate(name, RetryTicks.ToStringTicksToPeriod()),
                        LetterDefOf.NegativeEvent);
                    Wait(RetryTicks);
                    break;
            }
        }

        private void Letter(string labelKey, TaggedString text, LetterDef def) =>
            Find.LetterStack.ReceiveLetter(labelKey.Translate(), text, def, null, GameComponent_HighContact.HighFaction, Contact?.LineQuest);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref ignoredQuest, "ignoredQuest");
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        /// <summary>Ends the tracked step quest without its outcome counting.</summary>
        private void DropStepQuest()
        {
            Quest quest = StepQuest;
            if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted))
            {
                ignoredQuest = quest;
                quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            }
        }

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
            if (IsRescueStep(Step))
            {
                FinishRescue(HighContactLowRescueResult.Rescued, null);
            }
            else
            {
                Advance();
            }
        }

        private static HighContactRoute_Low DebugRoute()
        {
            GameComponent_HighContact contact = GameComponent_HighContact.Instance;
            if (contact.Stage != HighContactStage.LineStarted)
            {
                contact.StartLine(HighContactLineUtility.LineOf(Find.Scenario));
            }

            HighContactRoute_Low route = contact.Route<HighContactRoute_Low>();
            if (route == null)
            {
                Log.Warning("[Helodrace] HIGH contact has no LOW route: " + contact.DescribeFor(Find.CurrentMap));
            }

            return route;
        }

        [DebugAction("Helodrace/HIGH contact", "LOW route: jump to step...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugJumpToStep()
        {
            HighContactRoute_Low route = DebugRoute();
            if (route == null)
            {
                return;
            }

            List<DebugMenuOption> options = new[] { "1", "2", "3", "4", "5", "1C", "2C", "3C" }
                .Select(step => new DebugMenuOption(step + " " + ("HD_HighContactRoute_Low_Step_" + step).Translate(), DebugMenuOptionMode.Action,
                    () => route.DebugJumpTo(step)))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_HighContactLow_DebugPickStep".Translate()));
        }

        [DebugAction("Helodrace/HIGH contact", "LOW route: succeed current step", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugSucceedCurrentStep()
        {
            HighContactRoute_Low route = DebugRoute();
            if (route != null && route.State == HighContactRouteState.Active)
            {
                route.DebugSucceedStep();
            }
        }
    }
}
