using System.Collections.Generic;
using Helodrace.Foundation.Qrf;
using Helodrace.Foundation.Roe;
using Helodrace.Foundation.Suspects;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Joins the separate operation systems: a QRF engagement runs under rules of engagement, and those rules protect
    /// suspects who have given up. The report is shown only; no reward or goodwill depends on it.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class FoundationLinks
    {
        /// <summary>A QRF is open fighting with no bystanders expected.</summary>
        private const string QrfRules = "HD_ROE_Standard";

        static FoundationLinks()
        {
            RulesOfEngagement.RegisterPersonStatus(pawn => SuspectRegistry.HasSurrendered(pawn) ? RoePersonStatus.Protected : (RoePersonStatus?)null);
            QrfEvents.TeamLanded += BeginRules;
            QrfEvents.Finished += EndRules;
        }

        internal static string OperationId(Quest quest) => "qrf-" + quest.id;

        private static void BeginRules(Quest quest, Map map, IntVec3 landingZone, IReadOnlyList<Pawn> team)
            => RulesOfEngagement.TryBegin(map, DefDatabase<RulesOfEngagementDef>.GetNamed(QrfRules), quest.name, OperationId(quest));

        // Without a map the operation was already closed when the map went.
        private static void EndRules(Quest quest, Map map, QrfOutcome outcome, IReadOnlyList<Pawn> team)
        {
            if (RulesOfEngagement.OperationOn(map)?.id == OperationId(quest))
            {
                RulesOfEngagement.End(map);
            }
        }
    }
}
