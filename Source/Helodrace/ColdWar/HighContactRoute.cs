using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>Which version of the HIGH contact questline a game runs (Docs/HighFaction_Contact.md).</summary>
    public enum HighContactLine
    {
        /// <summary>No <see cref="ScenPart_HighContactLine"/>: Wild West, Great War, vanilla and other scenarios.</summary>
        Common,
        /// <summary>The Helod Caravan scenario: the short line, every route open at once.</summary>
        ColdWar,
        /// <summary>Reserved for a later modern-era scenario. Runs as <see cref="ColdWar"/> until it is designed.</summary>
        Modern
    }

    /// <summary>Hidden scenario part that puts a scenario on a short HIGH contact line. No part means the common line.</summary>
    public sealed class ScenPart_HighContactLine : ScenPart
    {
        public HighContactLine line = HighContactLine.ColdWar;

        public override string Summary(Scenario scen) => null;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref line, "line", HighContactLine.ColdWar);
        }
    }

    public static class HighContactLineUtility
    {
        public static HighContactLine LineOf(Scenario scenario) =>
            scenario?.AllParts.OfType<ScenPart_HighContactLine>().FirstOrDefault()?.line ?? HighContactLine.Common;

        /// <summary>The Cold War line, and the Modern line until it has its own design.</summary>
        public static bool IsShortLine(HighContactLine line) => line != HighContactLine.Common;

        public static string StartQuestFor(HighContactLine line) => IsShortLine(line)
            ? GameComponent_HighContact.ColdWarStartQuest
            : GameComponent_HighContact.CommonStartQuest;
    }

    public enum HighContactRouteState
    {
        /// <summary>Waiting for the common line's entry condition.</summary>
        Locked,
        Active,
        Completed,
        /// <summary>Closed for good (for example the player killed someone the route needs).</summary>
        Sealed,
        /// <summary>No longer needed: another route made contact first.</summary>
        Superseded
    }

    /// <summary>One way into contact with Vesenica. <see cref="routeClass"/> runs it; label and description are shown to the player.</summary>
    public sealed class HighContactRouteDef : Def
    {
        public Type routeClass;
        /// <summary>Order in the start quest's list.</summary>
        public int order;
        /// <summary>Replaces <see cref="Def.description"/> on a short line, whose route starts further along.</summary>
        [MustTranslate] public string shortLineDescription;

        /// <summary>Replaces <see cref="Def.label"/> on a short line, where the route does not go through its usual go-between.</summary>
        [MustTranslate] public string shortLineLabel;

        public string LabelFor(HighContactLine line) =>
            HighContactLineUtility.IsShortLine(line) && !shortLineLabel.NullOrEmpty() ? shortLineLabel : label;

        public string LabelCapFor(HighContactLine line) => LabelFor(line).CapitalizeFirst();

        public string DescriptionFor(HighContactLine line) =>
            HighContactLineUtility.IsShortLine(line) && !shortLineDescription.NullOrEmpty() ? shortLineDescription : description;

        public HighContactRoute MakeRoute()
        {
            HighContactRoute route = (HighContactRoute)Activator.CreateInstance(routeClass);
            route.def = this;
            return route;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (routeClass == null || !typeof(HighContactRoute).IsAssignableFrom(routeClass) || routeClass.IsAbstract)
            {
                yield return "routeClass must be a concrete subclass of Helodrace.HighContactRoute";
            }
        }
    }

    /// <summary>
    /// Base for a HIGH contact route. <see cref="GameComponent_HighContact"/> keeps one per <see cref="HighContactRouteDef"/>,
    /// saves it, opens it (on the common line when <see cref="CommonEntryMet"/> holds, on a short line at once) and calls
    /// <see cref="RouteTick"/> every in-game hour while it is active and not waiting. Steps are short string ids; the
    /// step name shown in the start quest is the Keyed text <c>{defName}_Step_{step}</c>.
    /// </summary>
    public abstract class HighContactRoute : IExposable
    {
        public HighContactRouteDef def;
        private HighContactRouteState state = HighContactRouteState.Locked;
        private string step;
        private int openedTick = -1;
        private int waitUntilTick = -1;
        private Quest stepQuest;

        public HighContactRouteState State => state;
        public string Step => step;
        public int OpenedTick => openedTick;
        public bool IsResolved => state != HighContactRouteState.Locked && state != HighContactRouteState.Active;
        public Quest StepQuest => stepQuest;

        protected static GameComponent_HighContact Contact => GameComponent_HighContact.Instance;
        protected static HighContactLine Line => Contact?.Line ?? HighContactLine.Common;
        protected static bool ShortLine => HighContactLineUtility.IsShortLine(Line);

        // ---- What a route defines ----------------------------------------------------------------------------

        /// <summary>Whether this route exists at all on <paramref name="line"/> (the Empire needs Royalty on the common line).</summary>
        public virtual bool ExistsOn(HighContactLine line) => true;

        /// <summary>The common line's entry condition. Not asked on a short line.</summary>
        public abstract bool CommonEntryMet();

        /// <summary>What the common line still needs, shown while the route is locked.</summary>
        public abstract TaggedString CommonEntryText();

        /// <summary>The step the route starts at on <paramref name="line"/>.</summary>
        public abstract string EntryStep(HighContactLine line);

        /// <summary>Called once the route has opened, before the letter.</summary>
        protected virtual void OnOpened() { }

        /// <summary>Called every in-game hour while active, once any <see cref="Wait"/> has run out.</summary>
        protected virtual void RouteTick() { }

        /// <summary>Called when the quest given by <see cref="GiveStepQuest"/> has ended.</summary>
        protected virtual void OnStepQuestEnded(Quest quest, QuestState outcome) { }

        /// <summary>
        /// Another route has completed and made contact, so this unresolved route is no longer needed. By default it
        /// drops its step quest and closes; a route that still owes the colony something may keep running instead.
        /// </summary>
        public virtual void OnContactMadeElsewhere() => Supersede();

        public virtual TaggedString StepLabel => step == null ? TaggedString.Empty : (def.defName + "_Step_" + step).Translate();

        public virtual IReadOnlyList<string> StepSequence(HighContactLine line) => Array.Empty<string>();

        public TaggedString StepLabelFor(string stepId) => stepId.NullOrEmpty() ? TaggedString.Empty : (def.defName + "_Step_" + stepId).Translate();

        // ---- Helpers for routes ------------------------------------------------------------------------------

        protected void GoToStep(string next)
        {
            step = next;
            waitUntilTick = -1;
        }

        /// <summary>Holds <see cref="RouteTick"/> for <paramref name="ticks"/>.</summary>
        protected void Wait(int ticks) => waitUntilTick = Find.TickManager.TicksGame + ticks;

        protected bool Waiting => waitUntilTick >= 0 && Find.TickManager.TicksGame < waitUntilTick;

        public int RemainingWaitTicks => Waiting && Find.TickManager != null ? Math.Max(0, waitUntilTick - Find.TickManager.TicksGame) : 0;

        /// <summary>Gives a quest for the current step and tracks it; <see cref="OnStepQuestEnded"/> follows when it ends.</summary>
        protected Quest GiveStepQuest(QuestScriptDef questDef, Slate slate)
        {
            stepQuest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
            if (!stepQuest.hidden && stepQuest.root.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(stepQuest);
            }

            return stepQuest;
        }

        /// <summary>
        /// Finishes the route. Its last step passes <paramref name="grantIntranet"/> to connect the colony to the
        /// intranet, which also makes contact: every other unresolved route is then no longer needed.
        /// </summary>
        protected void Complete(bool grantIntranet)
        {
            state = HighContactRouteState.Completed;
            waitUntilTick = -1;
            if (grantIntranet)
            {
                Contact?.GrantIntranet(def);
                Contact?.CloseOtherRoutes(this);
            }
        }

        /// <summary>Drops the step quest and closes the route as no longer needed.</summary>
        protected void Supersede()
        {
            DropStepQuest();
            state = HighContactRouteState.Superseded;
            waitUntilTick = -1;
        }

        /// <summary>Ends the tracked step quest without its outcome counting.</summary>
        protected void DropStepQuest()
        {
            Quest quest = stepQuest;
            stepQuest = null;
            if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted))
            {
                quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            }
        }

        /// <summary>Closes the route for good.</summary>
        protected void Seal()
        {
            state = HighContactRouteState.Sealed;
            waitUntilTick = -1;
        }

        // ---- Driven by the component -------------------------------------------------------------------------

        /// <summary>Opens the route at its entry step. <paramref name="force"/> (debug) restarts it from any state.</summary>
        public void Open(bool sendLetter, bool force = false)
        {
            if (state != HighContactRouteState.Locked && !force)
            {
                return;
            }

            state = HighContactRouteState.Active;
            step = EntryStep(Line);
            openedTick = Find.TickManager.TicksGame;
            waitUntilTick = -1;
            stepQuest = null;
            OnOpened();
            if (sendLetter)
            {
                Find.LetterStack.ReceiveLetter("HD_HighContact_RouteOpenedLabel".Translate(def.LabelCapFor(Line)),
                    "HD_HighContact_RouteOpenedText".Translate(def.DescriptionFor(Line), StepLabel), LetterDefOf.PositiveEvent,
                    null, GameComponent_HighContact.HighFaction, Contact?.LineQuest);
            }
        }

        public void TickIfDue()
        {
            if (stepQuest != null && stepQuest.State != QuestState.Ongoing && stepQuest.State != QuestState.NotYetAccepted)
            {
                Quest ended = stepQuest;
                stepQuest = null;
                OnStepQuestEnded(ended, ended.State);
            }

            if (state == HighContactRouteState.Active && !Waiting)
            {
                RouteTick();
            }
        }

        public void DebugSkipWait() => waitUntilTick = -1;

        /// <summary>One line of the start quest's description.</summary>
        public virtual string StatusLine()
        {
            switch (state)
            {
                case HighContactRouteState.Locked:
                    return "HD_HighContact_RouteLocked".Translate(def.LabelCapFor(Line), CommonEntryText()).Resolve();
                case HighContactRouteState.Active:
                    return "HD_HighContact_RouteActive".Translate(def.LabelCapFor(Line), StepLabel).Resolve();
                case HighContactRouteState.Completed:
                    return "HD_HighContact_RouteCompleted".Translate(def.LabelCapFor(Line)).Resolve();
                case HighContactRouteState.Superseded:
                    return "HD_HighContact_RouteSuperseded".Translate(def.LabelCapFor(Line)).Resolve();
                default:
                    return "HD_HighContact_RouteSealed".Translate(def.LabelCapFor(Line)).Resolve();
            }
        }

        public string Describe() =>
            $"{def.defName}={state}/{step ?? "-"} wait={(Waiting ? waitUntilTick - Find.TickManager.TicksGame : 0)} "
            + $"entry={CommonEntryMet()} quest={stepQuest?.name ?? "none"}";

        public virtual void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref state, "state", HighContactRouteState.Locked);
            Scribe_Values.Look(ref step, "step");
            Scribe_Values.Look(ref openedTick, "openedTick", -1);
            Scribe_Values.Look(ref waitUntilTick, "waitUntilTick", -1);
            Scribe_References.Look(ref stepQuest, "stepQuest");
        }
    }

    /// <summary>
    /// Root of the start quests (<c>HD_Quest_HighContact_Common</c>, <c>HD_Quest_HighContact_ColdWar</c>). Only
    /// <see cref="GameComponent_HighContact.StartLine"/> may run it; the quest holds one <see cref="QuestPart_HighContactLine"/>.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLine : QuestNode
    {
        public const string AllowedFlag = "highContactLineAllowed";

        protected override bool TestRunInt(Slate slate) => slate.Get<bool>(AllowedFlag);

        protected override void RunInt() => QuestGen.quest.AddPart(new QuestPart_HighContactLine());
    }

    /// <summary>Lists every route and where it stands in the start quest's description.</summary>
    public sealed class QuestPart_HighContactLine : QuestPart
    {
        public override string DescriptionPart
        {
            get
            {
                GameComponent_HighContact contact = GameComponent_HighContact.Instance;
                if (contact == null || contact.LineQuest != quest)
                {
                    return null;
                }

                StringBuilder text = new StringBuilder("HD_HighContact_LineRoutes".Translate().Resolve());
                foreach (HighContactRoute route in contact.Routes)
                {
                    text.Append('\n').Append(route.StatusLine());
                }

                if (contact.IntranetAccess)
                {
                    text.Append("\n\n").Append("HD_HighContact_LineIntranet".Translate().Resolve());
                }

                return text.ToString();
            }
        }
    }
}
