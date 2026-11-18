using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    // Starts Helodrace's own quests and events on demand for testing.
    public static class QuestDebugActions
    {
        private const string Category = "Helodrace quests";

        [DebugAction(Category, "Start Helodrace quest...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void StartQuest()
        {
            List<DebugMenuOption> options = DefDatabase<QuestScriptDef>.AllDefs
                .Where(def => def.defName.StartsWith("HD_") && def.root != null)
                .OrderBy(def => def.defName)
                .Select(def => new DebugMenuOption(
                    CanRunNow(def) ? def.defName : "HD_DebugQuest_CannotRunTag".Translate(def.defName).ToString(),
                    DebugMenuOptionMode.Action, () => GenerateQuest(def)))
                .ToList();
            if (options.Count == 0)
            {
                Messages.Message("HD_DebugQuest_NoQuests".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_DebugQuest_PickQuest".Translate()));
        }

        [DebugAction(Category, "Fire Helod refugees", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void FireHelodRefugees()
        {
            Map map = Find.CurrentMap;
            FireIncident(DefDatabase<IncidentDef>.GetNamedSilentFail("HD_HelodRefugees"), map, null);
        }

        [DebugAction(Category, "Fire outlaw caravan ambush", allowedGameStates = AllowedGameStates.Playing)]
        public static void FireOutlawAmbush()
        {
            IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail("HD_OutlawCaravanAmbush");
            List<Caravan> caravans = Find.WorldObjects.Caravans.Where(caravan => caravan.IsPlayerControlled).ToList();
            if (caravans.Count == 0)
            {
                Messages.Message("HD_DebugQuest_NoCaravan".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            // The gang only comes inside its threat range, so test inside it.
            FloatRange range = HelodOutlawGangDef.Settings?.pointsRange ?? new FloatRange(200f, 1200f);
            if (caravans.Count == 1)
            {
                FireIncident(def, caravans[0], range);
                return;
            }
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(
                caravans.Select(caravan => new DebugMenuOption(caravan.Name, DebugMenuOptionMode.Action,
                    () => FireIncident(def, caravan, range))).ToList(),
                "HD_DebugQuest_PickCaravan".Translate()));
        }

        private static Slate NewSlate(Map map, out float points)
        {
            points = StorytellerUtility.DefaultThreatPointsNow(map);
            Slate slate = new Slate();
            slate.Set("points", points);
            return slate;
        }

        private static bool CanRunNow(QuestScriptDef def)
        {
            Map map = Find.CurrentMap;
            return map != null && def.CanRun(NewSlate(map, out _), map);
        }

        private static void GenerateQuest(QuestScriptDef def)
        {
            Map map = Find.CurrentMap;
            Slate slate = NewSlate(map, out float points);
            if (!def.CanRun(slate, map))
            {
                Messages.Message("HD_DebugQuest_CannotRun".Translate(def.defName, points.ToString("F0")),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            if (!quest.hidden && quest.root.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }
        }

        private static void FireIncident(IncidentDef def, IIncidentTarget target, FloatRange? pointsRange)
        {
            if (def == null || target == null)
            {
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(def.category, target);
            if (pointsRange.HasValue)
            {
                parms.points = System.Math.Clamp(parms.points, pointsRange.Value.min, pointsRange.Value.max);
            }

            if (!def.Worker.CanFireNow(parms) || !def.Worker.TryExecute(parms))
            {
                Messages.Message("HD_DebugQuest_CannotFire".Translate(def.defName, parms.points.ToString("F0")),
                    MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
