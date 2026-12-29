using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>A quest part that can meet its own goals, with the rewards that go with them.</summary>
    public interface IForceCompletable
    {
        void ForceComplete();
    }

    /// <summary>Debug completion of quests and questline steps, along the same way a player's success takes.</summary>
    public static class QuestForceCompletion
    {
        public static bool Completable(Quest quest) =>
            quest is { Historical: false } && quest.root?.defName.StartsWith("HD_") == true;

        /// <summary>Accepts the quest if need be, meets its goals and leaves it ended in success.</summary>
        public static void Complete(Quest quest)
        {
            if (!Completable(quest))
            {
                return;
            }

            if (quest.State == QuestState.NotYetAccepted)
            {
                quest.Accept(null);
            }

            foreach (IForceCompletable part in quest.PartsListForReading.OfType<IForceCompletable>().ToList())
            {
                if (!quest.Historical)
                {
                    part.ForceComplete();
                }
            }

            // Other quests pay out on the signal that ends them in success.
            QuestPart_QuestEnd success = quest.Historical ? null
                : quest.PartsListForReading.OfType<QuestPart_QuestEnd>().FirstOrDefault(p => p.outcome == QuestEndOutcome.Success && !p.inSignal.NullOrEmpty());
            if (success != null)
            {
                Find.SignalManager.SendSignal(new Signal(success.inSignal));
            }

            if (!quest.Historical)
            {
                quest.End(QuestEndOutcome.Success);
            }
        }

        [DebugAction("Helodrace quests", "Complete quest...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void PickQuest() => Pick("HD_DebugQuest_PickCompletion", "HD_DebugQuest_NothingToComplete",
            Find.QuestManager.QuestsListForReading.Where(q => Completable(q) && !q.hidden)
                .Select(q => new DebugMenuOption(q.name + " (" + q.root.defName + ")", DebugMenuOptionMode.Action, () => Complete(q))));

        [DebugAction("Helodrace quests", "Complete questline step...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void PickStep() => Pick("HD_DebugQuest_PickStep", "HD_DebugQuest_NothingToComplete",
            DefDatabase<QuestlineDef>.AllDefsListForReading.OrderBy(d => d.order)
                .Select(d => (def: d, step: GameComponent_Questlines.Current.CurrentStepLabel(d))).Where(x => x.step != null)
                .Select(x => new DebugMenuOption(x.def.Title + ": " + x.step, DebugMenuOptionMode.Action,
                    () => GameComponent_Questlines.Current.ForceCompleteStep(x.def))));

        private static void Pick(string title, string none, IEnumerable<DebugMenuOption> choices)
        {
            List<DebugMenuOption> options = choices.ToList();
            if (options.Count == 0)
            {
                Messages.Message(none.Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, title.Translate()));
        }
    }
}
