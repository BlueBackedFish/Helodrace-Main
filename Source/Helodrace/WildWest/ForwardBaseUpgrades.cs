using System.Collections.Generic;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Tracks quest-unlocked services for LOW faction forward bases (e.g. future MLRS / rocket quest rewards).
    /// </summary>
    public sealed class GameComponent_LowForwardBaseUpgrades : GameComponent
    {
        private List<HelodForwardBaseService> unlockedLowServicesList = new List<HelodForwardBaseService>();
        private readonly HashSet<HelodForwardBaseService> unlockedLowServices = new HashSet<HelodForwardBaseService>();

        public static GameComponent_LowForwardBaseUpgrades Current
            => Verse.Current.Game?.GetComponent<GameComponent_LowForwardBaseUpgrades>();

        public GameComponent_LowForwardBaseUpgrades(Game game) { }

        public void UnlockService(HelodForwardBaseService service)
        {
            unlockedLowServices.Add(service);
        }

        public bool IsServiceUnlocked(HelodForwardBaseService service) => unlockedLowServices.Contains(service);

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
                unlockedLowServicesList = new List<HelodForwardBaseService>(unlockedLowServices);
            Scribe_Collections.Look(ref unlockedLowServicesList, "unlockedLowForwardBaseServices", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                unlockedLowServices.Clear();
                if (unlockedLowServicesList != null)
                    for (int i = 0; i < unlockedLowServicesList.Count; i++)
                        unlockedLowServices.Add(unlockedLowServicesList[i]);
            }
        }
    }

    public partial class HelodForwardBase
    {
        private const int LowContractCompletionGoodwillBonus = 10;

        public bool IsLowBase => HelodForwardBaseServiceUtility.IsLowFaction(Faction);

        public float StockCapacityMultiplier => IsLowBase ? 1.20f : 1f;

        public float EffectiveCostMultiplier => IsLowBase ? 0.75f : 1f;
    }
}
