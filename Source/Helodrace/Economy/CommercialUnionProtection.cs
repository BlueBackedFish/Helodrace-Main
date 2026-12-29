using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Economy;

public sealed class ScenPart_CommercialUnionProtection : ScenPart
{
    public override void PostGameStart()
    {
        base.PostGameStart();
        Current.Game.GetComponent<GameComponent_CommercialUnionProtection>()?.Arm(Find.AnyPlayerHomeMap);
    }

    public override string Summary(Scenario scen) => "HD_UnionProtection_Summary".Translate();
}

public sealed class GameComponent_CommercialUnionProtection : GameComponent
{
    public const string LowFactionDefName = "HD_HelodCivilLowFaction";
    public const string LiaisonKindDefName = "HD_LOW_LiaisonObserver";
    public const string RadioDefName = "HD_Apparel_SCR300_Radio";
    public const string ArtilleryShellDefName = "HD_105mmShell_M1HE";

    public const int ProtectionDurationDays = 60;
    public const float RaidCapMaxWealth = 50000f;
    public const int RaidCapTriggerCount = 5;
    public const int RaidCapMaxRaiders = 4;
    public const int FireSupportCooldownTicks = 3 * GenDate.TicksPerDay;
    public const int SupplyCooldownTicks = 5 * GenDate.TicksPerDay;
    public const int LiaisonArrivalDelayTicks = 250;
    public const float ArtilleryScatterRadius = 8f;

    private bool active;
    private bool initialCaravansEnabled;
    private bool liaisonSpawned;
    private bool liaisonDeparted;
    private bool raidCapDisabledByWealth;
    private int startTick = -1;
    private int expiresTick = -1;
    private int nextCheckTick = -1;
    private int nextFireSupportTick = -1;
    private int nextFoodSupplyTick = -1;
    private int nextBtxSupplyTick = -1;
    private int nextAmphSupplyTick = -1;
    private Pawn liaisonPawn;
    private Map homeMap;
    private List<string> usedInitialCaravanCalls = new List<string>();

    public static GameComponent_CommercialUnionProtection Current =>
        Verse.Current.Game?.GetComponent<GameComponent_CommercialUnionProtection>();

    public GameComponent_CommercialUnionProtection(Game game) { }

    public bool IsProtectionActive =>
        active && Find.TickManager != null && Find.TickManager.TicksGame < expiresTick && GetLowFaction() != null;

    public bool InitialCaravansEnabled => initialCaravansEnabled;

    public int ExpiresTick => expiresTick;

    public bool RaidCapDisabledByWealth => raidCapDisabledByWealth;

    public void Arm(Map target)
    {
        if (active || startTick >= 0)
        {
            return;
        }

        int now = Find.TickManager.TicksGame;
        active = true;
        initialCaravansEnabled = true;
        startTick = now;
        expiresTick = now + ProtectionDurationDays * GenDate.TicksPerDay;
        nextCheckTick = now + LiaisonArrivalDelayTicks;
        nextFireSupportTick = now;
        nextFoodSupplyTick = now;
        nextBtxSupplyTick = now;
        nextAmphSupplyTick = now;
        homeMap = target;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref active, "unionProtActive", false);
        Scribe_Values.Look(ref initialCaravansEnabled, "unionProtInitCaravans", false);
        Scribe_Values.Look(ref liaisonSpawned, "unionProtLiaisonSpawned", false);
        Scribe_Values.Look(ref liaisonDeparted, "unionProtLiaisonDeparted", false);
        Scribe_Values.Look(ref raidCapDisabledByWealth, "unionProtRaidCapDisabled", false);
        Scribe_Values.Look(ref startTick, "unionProtStartTick", -1);
        Scribe_Values.Look(ref expiresTick, "unionProtExpiresTick", -1);
        Scribe_Values.Look(ref nextCheckTick, "unionProtNextCheckTick", -1);
        Scribe_Values.Look(ref nextFireSupportTick, "unionProtNextFireSupportTick", -1);
        Scribe_Values.Look(ref nextFoodSupplyTick, "unionProtNextFoodSupplyTick", -1);
        Scribe_Values.Look(ref nextBtxSupplyTick, "unionProtNextBtxSupplyTick", -1);
        Scribe_Values.Look(ref nextAmphSupplyTick, "unionProtNextAmphSupplyTick", -1);
        Scribe_References.Look(ref liaisonPawn, "unionProtLiaisonPawn");
        Scribe_References.Look(ref homeMap, "unionProtHomeMap");
        Scribe_Collections.Look(ref usedInitialCaravanCalls, "unionProtUsedInitCaravans", LookMode.Value);
        if (usedInitialCaravanCalls == null)
        {
            usedInitialCaravanCalls = new List<string>();
        }
    }

    public override void GameComponentTick()
    {
        if (!active || Find.TickManager == null)
        {
            return;
        }

        int now = Find.TickManager.TicksGame;
        if (now < nextCheckTick)
        {
            return;
        }

        nextCheckTick = now + 250;

        if (homeMap == null || !Find.Maps.Contains(homeMap) || !homeMap.IsPlayerHome)
        {
            homeMap = Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
        }

        Faction lowFaction = GetLowFaction();
        if (now >= expiresTick || lowFaction == null)
        {
            active = false;
            DismissLiaison();
            Find.LetterStack?.ReceiveLetter(
                "HD_UnionProtection_EndTitle".Translate(),
                "HD_UnionProtection_EndDesc".Translate(),
                LetterDefOf.NeutralEvent);
            return;
        }

        if (!liaisonSpawned && homeMap != null && now >= startTick + LiaisonArrivalDelayTicks)
        {
            SpawnLiaison(homeMap, lowFaction);
        }

        if (homeMap != null && now % 2500 < 250)
        {
            CheckWealthThreshold(homeMap);
            CheckEmergencySupplies(homeMap, lowFaction, now);
        }
    }

    public bool IsRaidCapActiveFor(PawnGroupMakerParms parms)
    {
        if (!IsProtectionActive || raidCapDisabledByWealth || parms == null)
        {
            return false;
        }

        if (parms.groupKind != PawnGroupKindDefOf.Combat || parms.faction == null || !parms.faction.HostileTo(Faction.OfPlayer))
        {
            return false;
        }

        Map map = homeMap ?? Find.AnyPlayerHomeMap;
        if (map == null)
        {
            return false;
        }

        return map.wealthWatcher.WealthTotal <= RaidCapMaxWealth;
    }

    public bool CanCallFireSupport(Pawn wearer, out string disabledReason)
    {
        disabledReason = null;
        if (!IsProtectionActive)
        {
            disabledReason = "HD_UnionProtection_Inactive".Translate();
            return false;
        }

        if (wearer?.Map == null)
        {
            disabledReason = "HD_SCR300_ServiceUnavailable".Translate();
            return false;
        }

        if (SCR300RadioUtility.IsBlackout(wearer.Map))
        {
            disabledReason = "HD_SCR300_SolarFlare".Translate();
            return false;
        }

        int now = Find.TickManager.TicksGame;
        if (now < nextFireSupportTick)
        {
            int remaining = nextFireSupportTick - now;
            disabledReason = "HD_UnionProtection_FireSupportCooldown".Translate(
                remaining.ToStringTicksToPeriod(allowSeconds: false, shortForm: true, canUseDecimals: true, allowYears: false));
            return false;
        }

        if (DefDatabase<ThingDef>.GetNamedSilentFail(ArtilleryShellDefName) == null)
        {
            disabledReason = "HD_MortarSupport_Unavailable".Translate();
            return false;
        }

        return true;
    }

    public void BeginFireSupportTargeting(Pawn wearer)
    {
        if (!CanCallFireSupport(wearer, out string disabledReason))
        {
            Messages.Message(disabledReason, MessageTypeDefOf.RejectInput);
            return;
        }

        Map map = wearer.Map;
        Find.WorldTargeter.StopTargeting();
        Find.World.renderer.wantedMode = WorldRenderMode.None;
        Verse.Current.Game.CurrentMap = map;
        CameraJumper.TryJump(new TargetInfo(wearer.Position, map));

        Find.Targeter.BeginTargeting(
            new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = true,
                canTargetBuildings = true,
                validator = t => t.IsValid && t.Cell.InBounds(map) && !t.Cell.Fogged(map)
                    && SCR300RadioUtility.HasLineOfSight(wearer, map, t.Cell)
            },
            target => ExecuteFireSupport(wearer, target.Cell),
            target =>
            {
                if (target.Cell.InBounds(map))
                {
                    GenDraw.DrawRadiusRing(target.Cell, ArtilleryScatterRadius);
                }
            });
    }

    private void ExecuteFireSupport(Pawn wearer, IntVec3 cell)
    {
        if (!CanCallFireSupport(wearer, out string disabledReason))
        {
            Messages.Message(disabledReason, MessageTypeDefOf.RejectInput);
            return;
        }

        Map map = wearer.Map;
        ThingDef shellDef = DefDatabase<ThingDef>.GetNamedSilentFail(ArtilleryShellDefName);
        if (shellDef == null)
        {
            return;
        }

        PlanetTile originTile = FindNearestLowSettlementTile(map.Tile);
        map.GetComponent<MapComponent_HelodMortarSupport>()?.QueueBarrage(
            cell,
            shellDef,
            originTile,
            delayTicks: 120,
            volleyCount: 4,
            shellsPerVolley: 6,
            volleyIntervalTicks: 180,
            scatterRadius: ArtilleryScatterRadius);

        nextFireSupportTick = Find.TickManager.TicksGame + FireSupportCooldownTicks;
        Messages.Message(
            "HD_UnionProtection_FireSupportCalled".Translate(),
            new LookTargets(cell, map),
            MessageTypeDefOf.PositiveEvent);
        Questlines.GameComponent_FrontierProgram.NotifyFireSupportCalled(map);
    }

    public bool HasFreeInitialCaravanCall(TelegraphCompany company)
    {
        return initialCaravansEnabled
            && TelegraphCompanies.CaravanCompanies.Contains(company)
            && !usedInitialCaravanCalls.Contains(company.ToString());
    }

    public bool AnyFreeInitialCaravanCallRemaining()
    {
        if (!initialCaravansEnabled)
        {
            return false;
        }

        foreach (TelegraphCompany company in TelegraphCompanies.CaravanCompanies)
        {
            if (HasFreeInitialCaravanCall(company))
            {
                return true;
            }
        }

        return false;
    }

    public void MarkInitialCaravanCallUsed(TelegraphCompany company)
    {
        string key = company.ToString();
        if (!usedInitialCaravanCalls.Contains(key))
        {
            usedInitialCaravanCalls.Add(key);
        }
    }

    public bool TryRequestInitialCaravanViaRadio(Pawn actor, TelegraphCompany company, out string reason)
    {
        reason = null;
        if (!HasFreeInitialCaravanCall(company))
        {
            reason = "HD_UnionProtection_InitialCaravanUsed".Translate();
            return false;
        }

        Map map = actor?.Map;
        if (map == null)
        {
            reason = "HD_SCR300_ServiceUnavailable".Translate();
            return false;
        }

        if (SCR300RadioUtility.IsBlackout(map))
        {
            reason = "HD_SCR300_SolarFlare".Translate();
            return false;
        }

        Faction lowFaction = GetLowFaction();
        if (lowFaction == null || lowFaction.HostileTo(Faction.OfPlayer))
        {
            reason = "HD_Telegraph_Status_ProviderUnavailable".Translate();
            return false;
        }

        if (!lowFaction.def.allowedArrivalTemperatureRange.ExpandedBy(-4f).Includes(map.mapTemperature.OutdoorTemp))
        {
            reason = "BadTemperature".Translate();
            return false;
        }

        TraderKindDef traderDef = DefDatabase<TraderKindDef>.GetNamedSilentFail(TelegraphCompanies.TraderKind(company));
        if (traderDef == null)
        {
            reason = "HD_Company_RequestUnavailable".Translate();
            return false;
        }

        IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentDefOf.TraderCaravanArrival.category, map);
        parms.faction = lowFaction;
        parms.traderKind = traderDef;
        parms.points = Math.Max(120f, parms.points);
        parms.forced = true;

        if (!IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(parms))
        {
            reason = "HD_Company_RequestUnavailable".Translate();
            return false;
        }

        MarkInitialCaravanCallUsed(company);
        Messages.Message(
            "HD_UnionProtection_InitialCaravanCalled".Translate(TelegraphCompanies.Name(company)),
            actor,
            MessageTypeDefOf.PositiveEvent);
        Questlines.GameComponent_FrontierProgram.NotifyCaravanCalled(company);
        return true;
    }

    private void SpawnLiaison(Map map, Faction lowFaction)
    {
        PawnKindDef kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(LiaisonKindDefName);
        if (kindDef == null)
        {
            liaisonSpawned = true;
            return;
        }

        IntVec3 spawnCell = map.Center;
        if (!CellFinder.TryFindRandomCellNear(map.Center, map, 12,
                c => c.Standable(map) && !c.Fogged(map) && !c.Roofed(map), out spawnCell)
            && !RCellFinder.TryFindRandomPawnEntryCell(out spawnCell, map, CellFinder.EdgeRoadChance_Friendly))
        {
            return;
        }

        Pawn pawn = PawnGenerator.GeneratePawn(kindDef, lowFaction);
        if (pawn == null)
        {
            return;
        }

        EnsureRadioWorn(pawn);
        pawn.apparel?.LockAll();
        pawn.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(pawn, spawnCell, map);
        liaisonPawn = pawn;
        liaisonSpawned = true;

        Find.LetterStack?.ReceiveLetter(
            "HD_UnionProtection_StartTitle".Translate(),
            "HD_UnionProtection_StartDesc".Translate(pawn.LabelShortCap, ProtectionDurationDays, RaidCapMaxWealth.ToString("N0")),
            LetterDefOf.PositiveEvent,
            new LookTargets(pawn));
    }

    /// <summary>The observer is alive and on loan to the colony, so its gear stays with it.</summary>
    public bool IsServingLiaison(Pawn pawn) => pawn == liaisonPawn && !liaisonDeparted && !pawn.Dead;

    private static void EnsureRadioWorn(Pawn pawn)
    {
        ThingDef radioDef = DefDatabase<ThingDef>.GetNamedSilentFail(RadioDefName);
        if (radioDef == null || pawn?.apparel == null)
        {
            return;
        }

        if (pawn.apparel.WornApparel.Any(a => a.def == radioDef))
        {
            return;
        }

        if (ThingMaker.MakeThing(radioDef) is Apparel radio)
        {
            pawn.apparel.Wear(radio, dropReplacedApparel: false);
        }
    }

    private void DismissLiaison()
    {
        if (liaisonDeparted || liaisonPawn == null || liaisonPawn.Dead)
        {
            liaisonDeparted = true;
            return;
        }

        Faction lowFaction = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail(LowFactionDefName));
        if (lowFaction != null && !lowFaction.defeated)
        {
            liaisonPawn.SetFaction(lowFaction);
            if (liaisonPawn.Spawned && liaisonPawn.Map != null)
            {
                liaisonPawn.GetLord()?.RemovePawn(liaisonPawn);
                LordMaker.MakeNewLord(
                    lowFaction,
                    new LordJob_ExitMapBest(LocomotionUrgency.Jog, canDig: true, canDefendSelf: true),
                    liaisonPawn.Map,
                    new[] { liaisonPawn });
            }
            else
            {
                Find.WorldPawns?.PassToWorld(liaisonPawn, PawnDiscardDecideMode.Discard);
            }
        }
        else if (liaisonPawn.Spawned && liaisonPawn.Map != null)
        {
            liaisonPawn.DeSpawn();
            Find.WorldPawns?.PassToWorld(liaisonPawn, PawnDiscardDecideMode.Discard);
        }

        liaisonDeparted = true;
    }

    private void CheckWealthThreshold(Map map)
    {
        if (raidCapDisabledByWealth || map.wealthWatcher.WealthTotal <= RaidCapMaxWealth)
        {
            return;
        }

        raidCapDisabledByWealth = true;
        Find.LetterStack?.ReceiveLetter(
            "HD_UnionProtection_RaidCapLiftedTitle".Translate(),
            "HD_UnionProtection_RaidCapLiftedDesc".Translate(RaidCapMaxWealth.ToString("N0")),
            LetterDefOf.NeutralEvent);
    }

    private void CheckEmergencySupplies(Map map, Faction lowFaction, int now)
    {
        if (lowFaction.HostileTo(Faction.OfPlayer))
        {
            return;
        }

        List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
        if (colonists.Count == 0)
        {
            return;
        }

        if (now >= nextFoodSupplyTick && map.resourceCounter.TotalHumanEdibleNutrition < colonists.Count * 1.5f)
        {
            int count = Math.Clamp(colonists.Count * 40, 120, 300);
            DropSupply(map, lowFaction, ThingDefOf.Pemmican, count,
                "HD_UnionProtection_FoodSupply".Translate(count));
            nextFoodSupplyTick = now + SupplyCooldownTicks;
        }

        if (now >= nextBtxSupplyTick)
        {
            int btxDependents = colonists.Count(p => !p.Dead && BTXUtility.HasBTXDependency(p));
            ChemicalDef btxDef = BTXDrugUtility.GetBTXChemical();
            if (btxDependents > 0 && btxDef != null)
            {
                BTXDrugUtility.CountChemicalStockOnMap(map, btxDef, out int carried, out int mapCount);
                if (carried + mapCount < btxDependents * 2)
                {
                    ThingDef chewDef = DefDatabase<ThingDef>.GetNamedSilentFail(BTXDrugUtility.PlainDogChewDefName);
                    if (chewDef != null)
                    {
                        int count = Math.Max(6, btxDependents * 3);
                        DropSupply(map, lowFaction, chewDef, count,
                            "HD_UnionProtection_BtxSupply".Translate(count));
                        nextBtxSupplyTick = now + SupplyCooldownTicks;
                    }
                }
            }
        }

        if (now >= nextAmphSupplyTick)
        {
            ChemicalDef amphDef = BTXDrugUtility.GetAmphetamineChemical();
            ThingDef benzedrineDef = DefDatabase<ThingDef>.GetNamedSilentFail("BD_Benzedrine");
            if (amphDef != null && benzedrineDef != null)
            {
                int amphDependents = colonists.Count(p => !p.Dead && BTXDrugUtility.HasActiveChemicalDependency(p, amphDef, out _));
                if (amphDependents > 0)
                {
                    BTXDrugUtility.CountChemicalStockOnMap(map, amphDef, out int carried, out int mapCount);
                    if (carried + mapCount < amphDependents * 2)
                    {
                        int count = Math.Max(4, amphDependents * 2);
                        DropSupply(map, lowFaction, benzedrineDef, count,
                            "HD_UnionProtection_AmphSupply".Translate(count));
                        nextAmphSupplyTick = now + SupplyCooldownTicks;
                    }
                }
            }
        }
    }

    private static void DropSupply(Map map, Faction lowFaction, ThingDef def, int count, string message)
    {
        if (def == null || count <= 0)
        {
            return;
        }

        Thing item = ThingMaker.MakeThing(def);
        item.stackCount = Math.Min(count, def.stackLimit);
        List<Thing> things = new List<Thing> { item };
        int remaining = count - item.stackCount;
        while (remaining > 0)
        {
            Thing extra = ThingMaker.MakeThing(def);
            extra.stackCount = Math.Min(remaining, def.stackLimit);
            things.Add(extra);
            remaining -= extra.stackCount;
        }

        IntVec3 dropCell = DropCellFinder.TradeDropSpot(map);
        DropPodUtility.DropThingsNear(dropCell, map, things, 110, false, false, true, false, true, lowFaction);
        Messages.Message(message, new LookTargets(dropCell, map), MessageTypeDefOf.PositiveEvent);
    }

    private static Faction GetLowFaction()
    {
        FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(LowFactionDefName);
        if (def == null || Find.FactionManager == null)
        {
            return null;
        }

        return Find.FactionManager.AllFactionsListForReading
            .FirstOrDefault(f => f.def == def && !f.defeated && !f.HostileTo(Faction.OfPlayer));
    }

    private static PlanetTile FindNearestLowSettlementTile(PlanetTile mapTile)
    {
        Faction lowFaction = GetLowFaction();
        if (lowFaction == null || Find.WorldObjects?.Settlements == null)
        {
            return PlanetTile.Invalid;
        }

        PlanetTile best = PlanetTile.Invalid;
        float bestDist = float.MaxValue;
        List<Settlement> settlements = Find.WorldObjects.Settlements;
        for (int i = 0; i < settlements.Count; i++)
        {
            Settlement s = settlements[i];
            if (s == null || s.Faction != lowFaction || !s.Tile.Valid)
            {
                continue;
            }

            if (!mapTile.Valid)
            {
                return s.Tile;
            }

            float dist = Find.WorldGrid.ApproxDistanceInTiles(s.Tile, mapTile);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = s.Tile;
            }
        }

        return best;
    }
}

[HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns))]
public static class Patch_UnionProtection_RaidCap
{
    [HarmonyPostfix]
    public static void Postfix(PawnGroupMakerParms parms, ref IEnumerable<Pawn> __result)
    {
        GameComponent_CommercialUnionProtection protection = GameComponent_CommercialUnionProtection.Current;
        if (protection == null || __result == null || !protection.IsRaidCapActiveFor(parms))
        {
            return;
        }

        List<Pawn> list = __result as List<Pawn> ?? __result.ToList();
        if (list.Count < GameComponent_CommercialUnionProtection.RaidCapTriggerCount)
        {
            __result = list;
            return;
        }

        int originalCount = list.Count;
        List<Pawn> kept = new List<Pawn>(GameComponent_CommercialUnionProtection.RaidCapMaxRaiders);
        for (int i = 0; i < list.Count; i++)
        {
            Pawn p = list[i];
            if (i < GameComponent_CommercialUnionProtection.RaidCapMaxRaiders)
            {
                kept.Add(p);
                continue;
            }

            if (p != null)
            {
                if (!p.Destroyed)
                {
                    p.Destroy();
                }

                Find.WorldPawns?.RemoveAndDiscardPawnViaGC(p);
            }
        }

        __result = kept;
        Messages.Message(
            "HD_UnionProtection_RaidCapped".Translate(originalCount, kept.Count),
            MessageTypeDefOf.PositiveEvent);
    }
}
