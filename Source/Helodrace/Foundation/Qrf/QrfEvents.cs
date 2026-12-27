using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Qrf
{
    public enum QrfOutcome
    {
        /// <summary>The attackers are beaten and part of the detachment lives.</summary>
        Held,
        /// <summary>The detachment is gone.</summary>
        DetachmentLost,
        /// <summary>Nobody of the team is left to fight.</summary>
        TeamLost,
        /// <summary>The team left before the area was secure.</summary>
        Withdrawn,
        /// <summary>No team boarded in time.</summary>
        NotSent,
        /// <summary>The operation could not be set up. Nobody is blamed.</summary>
        Cancelled
    }

    /// <summary>Connection points for scenes and assessments. A failing listener does not stop the operation.</summary>
    public static class QrfEvents
    {
        /// <summary>The team is chosen and still at home; the map does not exist yet.</summary>
        public static event Action<Quest, IReadOnlyList<Pawn>> TeamDeparting;
        /// <summary>The team stands at the landing zone and the focused engagement runs.</summary>
        public static event Action<Quest, Map, IntVec3, IReadOnlyList<Pawn>> TeamLanded;
        /// <summary>The operation is over and whoever was carried home is there. The map is null when it is gone.</summary>
        public static event Action<Quest, Map, QrfOutcome, IReadOnlyList<Pawn>> Finished;

        internal static void RaiseDeparting(Quest quest, IReadOnlyList<Pawn> team) => Guard(() => TeamDeparting?.Invoke(quest, team));
        internal static void RaiseLanded(Quest quest, Map map, IntVec3 zone, IReadOnlyList<Pawn> team) => Guard(() => TeamLanded?.Invoke(quest, map, zone, team));
        internal static void RaiseFinished(Quest quest, Map map, QrfOutcome outcome, IReadOnlyList<Pawn> team) => Guard(() => Finished?.Invoke(quest, map, outcome, team));

        private static void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Error("[Helodrace] QRF listener failed: " + e);
            }
        }
    }
}
