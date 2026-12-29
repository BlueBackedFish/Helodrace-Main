using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Economy;

public sealed class ScenPart_StarterSupplyCaravan : ScenPart
{
    public override void PostGameStart()
    {
        base.PostGameStart();
        Current.Game.GetComponent<GameComponent_StarterSupplyCaravan>().Arm(Find.AnyPlayerHomeMap);
    }

    public override string Summary(Scenario scen) => "HD_StarterSupply_Summary".Translate();
}

public sealed class GameComponent_StarterSupplyCaravan : GameComponent
{
    public const string TraderDefName = "HD_Caravan_StarterSupply";
    public const int EarliestArrivalDays = 2;
    public const float TelegraphReadinessValue = 250f;
    public const float GeneralTradeGoodsValue = 400f;

    private static readonly string[] ByproductDefNames =
    {
        "HD_Asphalt",
        "HD_Diesel",
        "HD_Kerosene",
        "HD_Naphtha",
        "Chemfuel",
        "HD_AromaticBaseOil",
        "HD_Charcoal",
        "HD_PigIron",
        "HD_CarbonSteel"
    };

    private bool armed, delivered;
    private int arrivalTick = -1, nextRetryTick = -1, attempts;
    private Map targetMap;

    public bool Armed => armed;
    public bool Delivered => delivered;
    public int ArrivalTick => arrivalTick;
    public int Attempts => attempts;

    public GameComponent_StarterSupplyCaravan(Game game) { }

    public void Arm(Map target)
    {
        if (armed || delivered) return;
        armed = true;
        targetMap = target;
        arrivalTick = Find.TickManager.TicksGame + EarliestArrivalDays * GenDate.TicksPerDay;
        nextRetryTick = arrivalTick;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref armed, "starterSupplyArmed", false);
        Scribe_Values.Look(ref delivered, "starterSupplyDelivered", false);
        Scribe_Values.Look(ref arrivalTick, "starterSupplyArrival", -1);
        Scribe_Values.Look(ref nextRetryTick, "starterSupplyNextRetry", -1);
        Scribe_Values.Look(ref attempts, "starterSupplyAttempts", 0);
        Scribe_References.Look(ref targetMap, "starterSupplyMap");
    }

    public static bool HasTradeReadinessCondition(Map map)
    {
        if (map == null) return false;

        ThingDef moneyDef = DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");
        float liquidCurrency = map.resourceCounter.GetCount(ThingDefOf.Silver)
            + (moneyDef != null ? map.resourceCounter.GetCount(moneyDef) * moneyDef.BaseMarketValue : 0f);

        float byproductValue = 0f;
        for (int i = 0; i < ByproductDefNames.Length; i++)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(ByproductDefNames[i]);
            if (def == null) continue;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int j = 0; j < things.Count; j++)
            {
                Thing t = things[j];
                if (t == null || t.Destroyed || !t.Spawned || t.IsForbidden(Faction.OfPlayer)) continue;
                byproductValue += t.stackCount * def.BaseMarketValue;
            }
        }

        if (liquidCurrency + byproductValue >= TelegraphReadinessValue)
        {
            return true;
        }

        return liquidCurrency + byproductValue + TradeGoodsValue(map, storedOnly: false) >= GeneralTradeGoodsValue;
    }

    /// <summary>Market value of the leather, drugs and art on the map, which the supply caravan buys.</summary>
    public static float TradeGoodsValue(Map map, bool storedOnly)
    {
        float sellableValue = 0f;
        List<Thing> haulables = map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
        for (int i = 0; i < haulables.Count; i++)
        {
            Thing t = haulables[i];
            if (t == null || t.Destroyed || !t.Spawned || t.IsForbidden(Faction.OfPlayer)) continue;
            if (IsSellableTradeGood(t.def) && (!storedOnly || t.IsInAnyStorage()))
            {
                sellableValue += t.MarketValue * t.stackCount;
            }
        }

        return sellableValue;
    }

    private static bool IsSellableTradeGood(ThingDef def)
    {
        if (def == null) return false;
        if (def.tradeTags != null && def.tradeTags.Contains("Art")) return true;
        if (def.thingCategories == null) return false;
        for (int i = 0; i < def.thingCategories.Count; i++)
        {
            ThingCategoryDef c = def.thingCategories[i];
            if (c == ThingCategoryDefOf.Leathers
                || c.defName == "Drugs"
                || c.defName == "BuildingsArt")
            {
                return true;
            }
        }
        return false;
    }

    public override void GameComponentTick()
    {
        if (!armed || delivered || Find.TickManager.TicksGame < nextRetryTick) return;
        int now = Find.TickManager.TicksGame;
        nextRetryTick = now + 2500;
        if (targetMap == null || !Find.Maps.Contains(targetMap) || !targetMap.IsPlayerHome)
            targetMap = Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
        if (targetMap == null || now < arrivalTick || !HasTradeReadinessCondition(targetMap))
            return;

        Faction provider = Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f =>
            f.def.defName == HelodCommercialCaravan.FactionName && !f.defeated && !f.HostileTo(Faction.OfPlayer));
        if (provider != null
            && provider.def.allowedArrivalTemperatureRange.ExpandedBy(-4f).Includes(targetMap.mapTemperature.OutdoorTemp))
        {
            var parms = StorytellerUtility.DefaultParmsNow(IncidentDefOf.TraderCaravanArrival.category, targetMap);
            parms.faction = provider;
            parms.traderKind = DefDatabase<TraderKindDef>.GetNamed(TraderDefName);
            parms.points = System.Math.Max(120f, parms.points);
            parms.forced = true;
            attempts++;
            if (IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(parms))
            {
                delivered = true;
                Messages.Message("HD_StarterSupply_Arrived".Translate(), MessageTypeDefOf.PositiveEvent);
                return;
            }
        }
    }
}
