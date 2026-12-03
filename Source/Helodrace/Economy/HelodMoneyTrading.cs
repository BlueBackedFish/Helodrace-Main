using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Economy
{
    internal static class HelodMoneyTrading
    {
        internal static ThingDef MoneyDef => DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");

        internal static bool IsHelodFaction(Faction faction)
        {
            return IsHelodFactionDef(faction?.def);
        }

        internal static bool IsHelodFactionDef(FactionDef faction)
        {
            return FinancialFactionPolicy.Includes(faction?.defName);
        }

        // Other factions carry Sthaler notes only now and then, in small amounts
        // that follow their technology level. Permanent enemies and hidden
        // factions never trade notes.
        internal static bool IsOccasionalMoneyFactionDef(FactionDef faction)
        {
            return faction != null && !faction.isPlayer && !faction.hidden && !faction.permanentEnemy
                && !IsHelodFactionDef(faction) && faction.techLevel >= TechLevel.Medieval
                && OccasionalStock(faction.techLevel, out _, out _, out _);
        }

        internal static bool OccasionalStock(TechLevel level, out float chance, out int min, out int max)
        {
            switch (level)
            {
                case TechLevel.Medieval:
                    chance = 0.12f; min = 15; max = 45; return true;
                case TechLevel.Industrial:
                    chance = 0.22f; min = 30; max = 90; return true;
                case TechLevel.Spacer:
                case TechLevel.Ultra:
                case TechLevel.Archotech:
                    chance = 0.18f; min = 40; max = 120; return true;
                default:
                    chance = 0f; min = 0; max = 0; return false;
            }
        }

        internal static bool TradesMoney(Faction faction)
        {
            return IsHelodFaction(faction) || IsOccasionalMoneyFactionDef(faction?.def);
        }

        internal static bool IsMoneyTrade => TradesMoney(TradeSession.trader?.Faction);

        // Derived generators such as Tomes consult a live storyteller. Startup
        // has no game yet, so only the plain single-def implementation is safe.
        internal static bool ExistingMoneyStock(StockGenerator existing, ThingDef money) =>
            existing is StockGenerator_HelodMoney || existing?.GetType() == typeof(StockGenerator_SingleDef)
                && existing.HandlesThingDef(money);

        internal static void AddMoneyStockToTraderKinds()
        {
            ThingDef money = MoneyDef;
            if (money == null)
            {
                return;
            }

            foreach (TraderKindDef kind in DefDatabase<TraderKindDef>.AllDefsListForReading)
            {
                if (kind.stockGenerators == null)
                {
                    kind.stockGenerators = new List<StockGenerator>();
                }

                if (kind.stockGenerators.Any(existing => ExistingMoneyStock(existing, money)))
                {
                    continue;
                }

                var generator = new StockGenerator_HelodMoney();
                generator.ResolveReferences(kind);
                kind.stockGenerators.Add(generator);
            }
        }
    }

    internal sealed class StockGenerator_HelodMoney : StockGenerator
    {
        public override IEnumerable<Thing> GenerateThings(PlanetTile forTile, Faction faction)
        {
            FactionDef def = faction != null ? faction.def : trader?.faction;
            bool helod = HelodMoneyTrading.IsHelodFactionDef(def);
            if (!helod && !HelodMoneyTrading.IsOccasionalMoneyFactionDef(def))
            {
                yield break;
            }

            ThingDef money = HelodMoneyTrading.MoneyDef;
            if (money == null)
            {
                yield break;
            }

            int count;
            if (helod)
            {
                count = Rand.RangeInclusive(300, 900);
            }
            else
            {
                HelodMoneyTrading.OccasionalStock(def.techLevel, out float chance, out int min, out int max);
                if (!Rand.Chance(chance))
                {
                    yield break;
                }

                count = Rand.RangeInclusive(min, max);
            }

            Thing notes = ThingMaker.MakeThing(money);
            notes.stackCount = count;
            yield return notes;
        }

        // Availability is restricted by the active trader's faction in the WillTrade patch.
        public override bool HandlesThingDef(ThingDef thingDef) => false;
    }

    [HarmonyPatch(typeof(TraderKindDef), nameof(TraderKindDef.WillTrade))]
    internal static class Patch_TraderKindDef_WillTrade_HelodMoney
    {
        private static bool Prefix(TraderKindDef __instance, ThingDef td, ref bool __result)
        {
            ThingDef money = HelodMoneyTrading.MoneyDef;
            if (!HelodMoneyTrading.IsMoneyTrade || TradeSession.trader?.TraderKind != __instance ||
                money == null || td != money)
            {
                return true;
            }

            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Tradeable), nameof(Tradeable.GetPriceFor))]
    internal static class Patch_Tradeable_GetPriceFor_HelodMoney
    {
        private static void Postfix(Tradeable __instance, TradeAction action, ref float __result)
        {
            ThingDef money = HelodMoneyTrading.MoneyDef;
            if (!HelodMoneyTrading.IsMoneyTrade || money == null || __instance.ThingDef != money)
            {
                return;
            }

            if (action == TradeAction.PlayerBuys)
            {
                __result = 5.25f;
            }
            else if (action == TradeAction.PlayerSells)
            {
                __result = 4.75f;
            }
        }
    }
}
