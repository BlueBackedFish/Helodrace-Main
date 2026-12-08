using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.RaidAI
{
    /// <summary>Normalized suppression state, whatever system supplies it (design 10.1).</summary>
    public enum SuppressionState { Normal, Pressed, Pinned }

    /// <summary>
    /// One source of suppression (design 10.2): CE, another integrated mod, or the built-in
    /// fallback. Only the highest-priority available provider is read; they never stack.
    /// </summary>
    public interface ISuppressionProvider
    {
        string Id { get; }
        int Priority { get; }
        // The provider's mod runs its own suppression reaction (cover move, crouch).
        bool ExternalBehavior { get; }
        bool IsAvailable();
        float Level(Pawn pawn);
        SuppressionState State(Pawn pawn);
        // The provider's own reaction Job is running; doctrine Duty nodes give no Job meanwhile.
        bool IsReacting(Pawn pawn);
    }

    [DefOf]
    public static class RaidSuppressionDefOf
    {
        public static HediffDef HD_RaidSuppression;
        static RaidSuppressionDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(RaidSuppressionDefOf)); }
    }

    /// <summary>
    /// The only suppression view the raid AI reads (design 10). The CE adapter lives in its
    /// own compatibility assembly and registers here with a higher priority; this assembly
    /// never references CE.
    /// </summary>
    public static class SuppressionService
    {
        public const string CEPackageId = "CETeam.CombatExtended";
        public const float PressedLevel = 0.30f, PinnedLevel = 0.70f;

        private static readonly List<ISuppressionProvider> providers = new List<ISuppressionProvider>();
        private static ISuppressionProvider active;
        private static bool resolved;
        private static bool? ceActive;

        public static bool IsCEActive => ceActive ??= ModLister.GetActiveModWithIdentifier(CEPackageId, ignorePostfix: true) != null;

        public static void Register(ISuppressionProvider provider)
        {
            if (provider == null) return;
            providers.RemoveAll(p => p.Id == provider.Id);
            providers.Add(provider);
            resolved = false;
        }

        public static void Unregister(string id)
        {
            if (providers.RemoveAll(p => p.Id == id) > 0) resolved = false;
        }

        /// <summary>Drops every provider but the built-in one (checks register a mock CE provider).</summary>
        public static void ClearOverrideForTests()
        {
            providers.RemoveAll(p => !(p is BuiltInSuppressionProvider));
            resolved = false;
        }

        /// <summary>The highest-priority available provider, or null. Chosen once; the mod list does not change in a session.</summary>
        public static ISuppressionProvider ActiveProvider
        {
            get
            {
                if (resolved) return active;
                active = null;
                for (int i = 0; i < providers.Count; i++)
                    if ((active == null || providers[i].Priority > active.Priority) && providers[i].IsAvailable()) active = providers[i];
                resolved = true;
                return active;
            }
        }

        public static bool HasExternalBehavior => ActiveProvider?.ExternalBehavior ?? false;
        public static float Level(Pawn pawn) => pawn == null ? 0f : ActiveProvider?.Level(pawn) ?? 0f;
        public static SuppressionState State(Pawn pawn) => pawn == null ? SuppressionState.Normal : ActiveProvider?.State(pawn) ?? SuppressionState.Normal;
        public static bool IsReacting(Pawn pawn) => pawn != null && (ActiveProvider?.IsReacting(pawn) ?? false);

        public static SuppressionState StateOf(float level) =>
            level >= PinnedLevel ? SuppressionState.Pinned : level >= PressedLevel ? SuppressionState.Pressed : SuppressionState.Normal;
    }

    /// <summary>The built-in suppression (design 10.4), only with the doctrine engine and without CE.</summary>
    public sealed class BuiltInSuppressionProvider : ISuppressionProvider
    {
        public const string ProviderId = "Helodrace.BuiltIn";

        public string Id => ProviderId;
        public int Priority => 10;
        public bool ExternalBehavior => false;
        public bool IsAvailable() => TacticalEngineSelection.Kind == TacticalEngineKind.Doctrine && !SuppressionService.IsCEActive;
        public float Level(Pawn pawn) => GameComponent_RaidSuppression.Instance?.LevelOf(pawn) ?? 0f;
        public SuppressionState State(Pawn pawn) => SuppressionService.StateOf(Level(pawn));
        public bool IsReacting(Pawn pawn) => false;
    }

    /// <summary>
    /// Built-in suppression levels. Event-driven: near misses and hits raise a pawn's level;
    /// only pawns currently suppressed are tracked and decayed every
    /// <see cref="DecayIntervalTicks"/>, so nothing runs while nobody is suppressed. Applies
    /// to every humanlike pawn, player included (design 10.4). Not saved: the hediff carries
    /// the level and is read back after a load.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class GameComponent_RaidSuppression : GameComponent
    {
        public const int DecayIntervalTicks = 30;
        public const float DecayPerInterval = 0.04f, CoverDecayFactor = 2f, LeaderDecayFactor = 1.25f, LeaderRadius = 8f;
        public const float CoverScoreThreshold = 0.25f, NearMissAmount = 0.10f;

        private readonly Dictionary<Pawn, float> levels = new Dictionary<Pawn, float>();
        private readonly List<Pawn> activeList = new List<Pawn>();
        private readonly Game game;
        private static GameComponent_RaidSuppression cached;

        public GameComponent_RaidSuppression(Game game)
        {
            this.game = game;
            if (TacticalEngineSelection.Kind == TacticalEngineKind.Doctrine && !SuppressionService.IsCEActive)
                SuppressionService.Register(new BuiltInSuppressionProvider());
        }

        public static GameComponent_RaidSuppression Instance
        {
            get
            {
                Game current = Current.Game;
                if (cached == null || cached.game != current) cached = current?.GetComponent<GameComponent_RaidSuppression>();
                return cached;
            }
        }

        public int ActiveCount => activeList.Count;

        public float LevelOf(Pawn pawn) => pawn != null && levels.TryGetValue(pawn, out float level) ? level : 0f;

        public static float HitAmount(float damage) => MathF.Min(0.45f, 0.15f + damage * 0.015f);

        private static bool InCover(Pawn pawn) => CoverUtility.TotalSurroundingCoverScore(pawn.Position, pawn.Map) > CoverScoreThreshold;

        public void AddSuppression(Pawn pawn, float amount)
        {
            if (pawn == null || amount <= 0f || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.RaceProps?.Humanlike != true) return;
            if (!(SuppressionService.ActiveProvider is BuiltInSuppressionProvider)) return;
            if (InCover(pawn)) amount *= 0.5f;
            bool tracked = levels.TryGetValue(pawn, out float level);
            level = MathF.Min(1f, MathF.Max(0f, level + amount));
            levels[pawn] = level;
            if (!tracked) activeList.Add(pawn);
            SyncHediff(pawn, level);
        }

        public override void GameComponentTick()
        {
            if (activeList.Count == 0 || GenTicks.TicksGame % DecayIntervalTicks != 0) return;
            Decay();
        }

        /// <summary>One decay step over the tracked pawns.</summary>
        public void Decay()
        {
            GameComponent_RaidForces forces = null;
            for (int i = activeList.Count - 1; i >= 0; i--)
            {
                Pawn pawn = activeList[i];
                if (pawn == null || pawn.Dead || !pawn.Spawned || !levels.TryGetValue(pawn, out float level))
                {
                    Drop(i, pawn);
                    continue;
                }
                float decay = DecayPerInterval;
                if (InCover(pawn)) decay *= CoverDecayFactor;
                forces ??= GameComponent_RaidForces.Instance;
                if (LeaderNear(forces?.MemberOf(pawn), pawn)) decay *= LeaderDecayFactor;
                level -= decay;
                if (level <= 0f)
                {
                    Drop(i, pawn);
                    continue;
                }
                levels[pawn] = level;
                SyncHediff(pawn, level);
            }
        }

        private static bool LeaderNear(RaidMember member, Pawn pawn)
        {
            Pawn leader = member?.unit?.leader;
            return leader != null && leader != pawn && leader.Spawned && !leader.Dead && !leader.Downed && leader.Map == pawn.Map
                && leader.Position.InHorDistOf(pawn.Position, LeaderRadius);
        }

        private void Drop(int index, Pawn pawn)
        {
            activeList.RemoveAt(index);
            if (pawn == null) return;
            levels.Remove(pawn);
            RemoveHediff(pawn);
        }

        private static void SyncHediff(Pawn pawn, float level)
        {
            HediffSet set = pawn.health?.hediffSet;
            if (set == null) return;
            Hediff hediff = set.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression);
            if (hediff == null)
            {
                if (level < SuppressionService.PressedLevel) return;
                hediff = pawn.health.AddHediff(RaidSuppressionDefOf.HD_RaidSuppression);
            }
            hediff.Severity = level;
        }

        public static bool RemoveHediff(Pawn pawn)
        {
            Hediff hediff = pawn?.health?.hediffSet?.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression);
            if (hediff == null) return false;
            pawn.health.RemoveHediff(hediff);
            return true;
        }

        // Levels are not saved: a loaded hediff gives its pawn back its level so it decays again.
        public override void LoadedGame()
        {
            levels.Clear();
            activeList.Clear();
            foreach (Map map in Find.Maps)
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    Hediff hediff = pawn.health?.hediffSet?.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression);
                    if (hediff == null) continue;
                    levels[pawn] = hediff.Severity;
                    activeList.Add(pawn);
                }
        }
    }

    /// <summary>
    /// With the doctrine engine off, a game saved with it on may still hold suppression
    /// hediffs; they are removed once when the map loads (design 10.4).
    /// </summary>
    public sealed class MapComponent_RaidSuppressionCleanup : MapComponent
    {
        public MapComponent_RaidSuppressionCleanup(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            if (TacticalEngineSelection.Kind != TacticalEngineKind.Doctrine) RemoveLeftovers(map);
        }

        /// <summary>Removes every suppression hediff on the map's pawns. Returns how many were removed.</summary>
        public static int RemoveLeftovers(Map map)
        {
            int removed = 0;
            foreach (Pawn pawn in map.mapPawns.AllPawns)
                if (GameComponent_RaidSuppression.RemoveHediff(pawn)) removed++;
            return removed;
        }
    }
}
