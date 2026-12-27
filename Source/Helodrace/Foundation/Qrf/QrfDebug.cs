using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Foundation.Qrf
{
    public static class QrfDebug
    {
        public const string QuestDefName = "HD_Quest_Qrf";

        [DebugAction("Helodrace/QRF", "Offer request", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Offer() => Offer(StorytellerUtility.DefaultThreatPointsNow(Find.CurrentMap));

        /// <summary>Offers the request without the contact condition. Null when no home, attacker or site is available.</summary>
        public static Quest Offer(float points)
        {
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed(QuestDefName);
            Slate slate = new Slate();
            slate.Set("points", points);
            slate.Set(QuestNode_Root_Qrf.DebugFlag, true);
            if (!def.root.TestRun(slate))
            {
                Log.Warning("[Helodrace] The QRF request cannot run: it needs a home map, a client that is not hostile, and a faction hostile to both.");
                return null;
            }

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            QuestUtility.SendLetterQuestAvailable(quest);
            return quest;
        }

        [DebugAction("Helodrace/QRF", "Extract now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Extract() => QuestPart_QrfOperation.Current?.Extract();
    }
}
