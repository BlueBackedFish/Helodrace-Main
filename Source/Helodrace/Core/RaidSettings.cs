using Verse;

namespace Helodrace
{
    public sealed class RaidSettings : ModSettings
    {
        public bool limitToOnePlatoon = true;
        // Selects the rewritten squad AI; vanilla raid AI is the default.
        public bool tacticalAI;
        // Selects the doctrine raid AI; takes precedence over tacticalAI. Restart required.
        public bool doctrineRaidAI;
        // Lets doctrine raids spend support points on high-explosive fire (design 11: off by default).
        public bool raidSupportHeEnabled;
        // Draws the doctrine raid AI's plans, orders and decisions on the map without developer mode.
        public bool raidDebugOverlay;
        public bool bodyVariants;
        // Procedural Helod ear and tail motion; applies immediately.
        public bool appendageAnimation = true;
        // Procedural Helod body motion from illness and drugs; applies immediately.
        public bool bodyAnimation = true;
        // CRT picture (scanlines, dark corners) of the ACM camera feed; the viewfinder marks stay without it. Applies immediately.
        public bool acmCrtEffect = true;
        public bool personalReload;
        public bool unifiedBallistics = true;
        public bool ballisticImpactDebug;
        public bool ballisticSpallDebug;
        public float ballisticDebugSeconds = 6f;
        public string lastSeenUpdateNotice;
        /// <summary>Docking layout of the graph modding window, shared by every graph rifle.</summary>
        public ModernWar.ModularGraph.GraphModdingLayout graphModdingLayout = new ModernWar.ModularGraph.GraphModdingLayout();
        public static bool AppendageAnimation => HelodraceBase.Instance?.RaidOptions?.appendageAnimation ?? true;
        public static bool BodyAnimation => HelodraceBase.Instance?.RaidOptions?.bodyAnimation ?? true;
        public static bool AcmCrtEffect => HelodraceBase.Instance?.RaidOptions?.acmCrtEffect ?? true;
        public static bool BodyVariants => HelodraceBase.Instance?.RaidOptions?.bodyVariants ?? false;
        public static bool LimitToOnePlatoon => HelodraceBase.Instance?.RaidOptions?.limitToOnePlatoon ?? true;
        /// <summary>Lobos Arsenal vehicles depend on the unified ballistic pipeline, so it cannot be turned off there.</summary>
        public const string LobosArsenalPackageId = "Arsenal.Helod.LobosArsenal";
        public static bool UnifiedBallisticsLocked => ModsConfig.IsActive(LobosArsenalPackageId);
        public static bool UnifiedBallistics => UnifiedBallisticsLocked
            || (HelodraceBase.Instance?.RaidOptions?.unifiedBallistics ?? true);
        public static bool DoctrineRaidAI => HelodraceBase.Instance?.RaidOptions?.doctrineRaidAI ?? false;
        public static bool RaidSupportHeEnabled => HelodraceBase.Instance?.RaidOptions?.raidSupportHeEnabled ?? false;
        public static bool RaidDebugOverlay => HelodraceBase.Instance?.RaidOptions?.raidDebugOverlay ?? false;
        public static bool TacticalAI => HelodraceBase.Instance?.RaidOptions?.tacticalAI ?? false;
        public override void ExposeData()
        {
            Scribe_Values.Look(ref limitToOnePlatoon, "limitRaidToOnePlatoon", true);
            Scribe_Values.Look(ref tacticalAI, "tacticalAI", false);
            Scribe_Values.Look(ref doctrineRaidAI, "doctrineRaidAI", false);
            Scribe_Values.Look(ref raidSupportHeEnabled, "raidSupportHeEnabled", false);
            Scribe_Values.Look(ref raidDebugOverlay, "raidDebugOverlay", false);
            Scribe_Values.Look(ref bodyVariants, "bodyVariants", false);
            Scribe_Values.Look(ref appendageAnimation, "appendageAnimation", true);
            Scribe_Values.Look(ref bodyAnimation, "bodyAnimation", true);
            Scribe_Values.Look(ref acmCrtEffect, "acmCrtEffect", true);
            Scribe_Values.Look(ref personalReload, "personalReload", false);
            Scribe_Values.Look(ref unifiedBallistics, "unifiedBallistics", true);
            Scribe_Values.Look(ref ballisticImpactDebug, "ballisticImpactDebug", false);
            Scribe_Values.Look(ref ballisticSpallDebug, "ballisticSpallDebug", false);
            Scribe_Values.Look(ref ballisticDebugSeconds, "ballisticDebugSeconds", 6f);
            Scribe_Values.Look(ref lastSeenUpdateNotice, "lastSeenUpdateNotice");
            Scribe_Deep.Look(ref graphModdingLayout, "graphModdingLayout");
            graphModdingLayout ??= new ModernWar.ModularGraph.GraphModdingLayout();
        }
    }
}
