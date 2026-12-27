using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using Verse;

namespace Helodrace.Foundation.Roe
{
    internal static class RoeDebugActions
    {
        [DebugAction("Helodrace", "ROE: begin operation...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Begin()
        {
            var options = new List<DebugMenuOption>();
            foreach (RulesOfEngagementDef rules in DefDatabase<RulesOfEngagementDef>.AllDefsListForReading)
                options.Add(new DebugMenuOption(rules.defName, DebugMenuOptionMode.Action, () =>
                {
                    if (!RulesOfEngagement.TryBegin(Find.CurrentMap, rules, null, "debug")) Log.Warning("[Helodrace] This map is already under rules of engagement.");
                }));
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options));
        }

        [DebugAction("Helodrace", "ROE: end operation", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void End()
        {
            if (RulesOfEngagement.End(Find.CurrentMap) == null) Log.Warning("[Helodrace] This map is not under rules of engagement.");
        }

        [DebugAction("Helodrace", "ROE: cancel operation", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Cancel() => RulesOfEngagement.Cancel(Find.CurrentMap);

        [DebugAction("Helodrace", "ROE: show last report", allowedGameStates = AllowedGameStates.Playing)]
        private static void ShowLast() => RulesOfEngagement.ShowReport(RulesOfEngagement.Reports.LastOrDefault());

        [DebugAction("Helodrace", "ROE: log person status", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LogStatus(Pawn pawn)
            => Log.Message("[Helodrace] " + pawn.LabelShortCap + ": " + (RoePeople.StatusOf(pawn)?.ToString() ?? "not a person"));

        [DebugAction("Helodrace", "ROE: log current operation", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LogCurrent()
        {
            RoeOperation operation = RulesOfEngagement.OperationOn(Find.CurrentMap);
            if (operation == null)
            {
                Log.Message("[Helodrace] No rules of engagement on this map.");
                return;
            }
            RoeAssessment now = RulesOfEngagement.AssessNow(Find.CurrentMap);
            Log.Message("[Helodrace] ROE " + operation.rules.defName + ": " + now.grade + ", points " + now.points + ", cost " + now.TotalCost + "\n"
                + string.Join("\n", operation.violations.Select(v => v.kind + " " + v.detailKey + " by " + v.culpritLabel + " with " + v.weaponLabel
                    + ", rounds " + v.rounds + ", victims " + v.victimLabels.ToCommaList() + ", harm " + v.harm)));
        }
    }
}
