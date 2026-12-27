using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Roe
{
    /// <summary>
    /// Rules of engagement: begin an operation on a map, end it, and read the damage report. Quests decide what a
    /// report costs; nothing here takes money or goodwill.
    /// </summary>
    public static class RulesOfEngagement
    {
        /// <summary>Raised once for each new violation (later shots of the same burst only add to it).</summary>
        public static event Action<RoeOperation, RoeViolation> ViolationRecorded;
        /// <summary>Raised with the finished report, before its window opens.</summary>
        public static event Action<RoeReport> OperationEnded;

        public static bool IsActive(Map map) => RoeTracker.On(map) != null;

        public static RoeOperation OperationOn(Map map) => RoeTracker.On(map);

        /// <summary>Puts a map under rules. False when it already is, or when map or rules are missing.</summary>
        /// <param name="operationId">The caller's own id, to find the report later with <see cref="ReportFor"/>.</param>
        /// <param name="announce">Send the player a letter that states the rules.</param>
        public static bool TryBegin(Map map, RulesOfEngagementDef rules, string operationLabel, string operationId = null, bool announce = true)
        {
            MapComponent_RulesOfEngagement component = map?.GetComponent<MapComponent_RulesOfEngagement>();
            if (component == null || rules == null || component.Operation != null) return false;
            component.Begin(new RoeOperation
            {
                id = operationId ?? "",
                label = operationLabel.NullOrEmpty() ? map.Parent?.LabelCap ?? "" : operationLabel,
                rules = rules,
                startTick = GenTicks.TicksGame,
                realTime = FocusMap.ActiveMap == map
            });
            if (announce)
                Find.LetterStack.ReceiveLetter("HD_Roe_BeginLabel".Translate(rules.LabelCap),
                    "HD_Roe_BeginText".Translate(component.Operation.label, RoeText.Summary(rules)), LetterDefOf.NeutralEvent);
            return true;
        }

        /// <summary>Ends the operation and returns its report; null when the map has none.</summary>
        public static RoeReport End(Map map, bool showReport = true)
        {
            MapComponent_RulesOfEngagement component = map?.GetComponent<MapComponent_RulesOfEngagement>();
            return component?.Operation == null ? null : End(component, showReport);
        }

        internal static RoeReport End(MapComponent_RulesOfEngagement component, bool showReport)
        {
            RoeReport report = component.Operation.Finish();
            component.Clear();
            GameComponent_RoeReports.Instance?.Add(report);
            Raise(() => OperationEnded?.Invoke(report));
            if (showReport) ShowReport(report);
            return report;
        }

        /// <summary>Lifts the rules without a report.</summary>
        public static void Cancel(Map map) => map?.GetComponent<MapComponent_RulesOfEngagement>()?.Clear();

        /// <summary>The assessment as it stands, without ending the operation; null when the map has none.</summary>
        public static RoeAssessment AssessNow(Map map)
        {
            RoeOperation operation = RoeTracker.On(map);
            return operation == null ? null
                : RoeAssessor.Assess(operation.violations, operation.casualties, operation.property, operation.rules.tariff);
        }

        /// <summary>Finished reports, oldest first. Only the latest are kept: a quest that needs one for long saves it itself.</summary>
        public static IReadOnlyList<RoeReport> Reports => GameComponent_RoeReports.Instance?.reports ?? (IReadOnlyList<RoeReport>)Array.Empty<RoeReport>();

        public static RoeReport ReportFor(string operationId)
            => operationId.NullOrEmpty() ? null : GameComponent_RoeReports.Instance?.reports.FindLast(r => r.operationId == operationId);

        public static void ShowReport(RoeReport report)
        {
            if (report != null) Find.WindowStack.Add(new Dialog_RoeReport(report));
        }

        /// <summary>
        /// Lets another system say what a person is (a suspect who gave up, a hostage). Return null to leave it to the
        /// next provider and then to the game state. Register once at startup.
        /// </summary>
        public static void RegisterPersonStatus(Func<Pawn, RoePersonStatus?> provider)
        {
            if (provider != null && !RoePeople.Providers.Contains(provider)) RoePeople.Providers.Add(provider);
        }

        /// <summary>Maps a weapon or vehicle that acts for someone to who answers for it; return null for anything else. Register once at startup.</summary>
        public static void RegisterResponsible(Func<Thing, Thing> provider)
        {
            if (provider != null && !RoeCulprit.Providers.Contains(provider)) RoeCulprit.Providers.Add(provider);
        }

        /// <summary>
        /// Names who answers for damage and blasts that carry no instigator, until disposed. For support fire:
        /// <c>using (RulesOfEngagement.Attribute(caller, target)) { ... }</c>.
        /// </summary>
        public static IDisposable Attribute(Thing responsible, Thing intendedTarget = null)
            => RoeTracker.AnyActive ? new RoeScope(RoeCulprit.Of(responsible), intendedTarget) : null;

        /// <summary>Records a violation another system saw. False when the map has no rules.</summary>
        public static bool ReportViolation(Map map, RoeViolationKind kind, Thing responsible, string weaponLabel, Pawn victim = null)
        {
            RoeOperation operation = RoeTracker.On(map);
            if (operation == null || responsible == null) return false;
            operation.Record(kind, RoeCulprit.Of(responsible), weaponLabel, 1, victims: victim == null ? Array.Empty<Thing>() : new Thing[] { victim });
            return true;
        }

        internal static void Notify(RoeOperation operation, RoeViolation violation)
            => Raise(() => ViolationRecorded?.Invoke(operation, violation));

        // A listener's fault must not break the shot or the end of the operation.
        private static void Raise(Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Error("[Helodrace] Rules of engagement listener failed: " + e); }
        }
    }
}
