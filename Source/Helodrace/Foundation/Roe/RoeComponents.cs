using System.Collections.Generic;
using Verse;

namespace Helodrace.Foundation.Roe
{
    /// <summary>Operations running now. Every hook looks at the count first, so maps without rules cost one comparison.</summary>
    internal static class RoeTracker
    {
        private static readonly List<RoeOperation> active = new List<RoeOperation>();

        internal static bool AnyActive => active.Count > 0;

        internal static RoeOperation On(Map map)
        {
            if (map == null) return null;
            for (int i = 0; i < active.Count; i++)
                if (active[i].map == map) return active[i];
            return null;
        }

        internal static void Clear() => active.Clear();

        internal static void Add(RoeOperation operation)
        {
            if (!active.Contains(operation)) active.Add(operation);
        }

        internal static void Remove(RoeOperation operation) => active.Remove(operation);
    }

    public sealed class MapComponent_RulesOfEngagement : MapComponent
    {
        private RoeOperation operation;
        // Who called each sniper shot, by target; a shot takes seconds, so this is not saved.
        internal readonly Dictionary<int, Pawn> sniperCallers = new Dictionary<int, Pawn>();

        public MapComponent_RulesOfEngagement(Map map) : base(map) { }

        public RoeOperation Operation => operation;

        internal void Begin(RoeOperation started)
        {
            operation = started;
            operation.map = map;
            RoeTracker.Add(operation);
        }

        internal void Clear()
        {
            if (operation != null) RoeTracker.Remove(operation);
            operation = null;
            sniperCallers.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref operation, "helodRulesOfEngagement");
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            // The rules may have gone with the mod that defined them.
            if (operation?.rules == null) operation = null;
            else Begin(operation);
        }

        // The force left before anyone closed the operation: its report must not be lost with the map.
        public override void MapRemoved()
        {
            base.MapRemoved();
            if (operation != null) RulesOfEngagement.End(this, true);
        }
    }

    public sealed class GameComponent_RoeReports : GameComponent
    {
        private const int Kept = 40;
        internal List<RoeReport> reports = new List<RoeReport>();

        public GameComponent_RoeReports(Game game) => RoeTracker.Clear();

        internal static GameComponent_RoeReports Instance => Current.Game?.GetComponent<GameComponent_RoeReports>();

        internal void Add(RoeReport report)
        {
            reports.Add(report);
            if (reports.Count > Kept) reports.RemoveAt(0);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref reports, "roeReports", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) reports ??= new List<RoeReport>();
        }
    }
}
