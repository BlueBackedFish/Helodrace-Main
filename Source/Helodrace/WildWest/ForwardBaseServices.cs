using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Helodrace
{
    public enum HelodForwardBaseService
    {
        InfantryMortarSupport,
        InfantrySniperSupport,
        InfantryDeployment,
        LogisticsFreshFood,
        LogisticsPreservedFood,
        LogisticsMedicalSupplies,
        LogisticsWeapons,
        CloseAirSupport,
        Artillery105mmSupport,
        Artillery155mmSupport,
        W48Support,
        HelicopterQRF,
        HelicopterMedevac,
        /// <summary>M142 HIMARS with GMLRS rockets (M30, M30A2, M31A2).</summary>
        HimarsSupport,
        /// <summary>ATACMS missiles from the HIMARS launchers, contracted on their own.</summary>
        HimarsAtacmsSupport,
        /// <summary>M135 binary chemical rockets from the HIMARS launchers, contracted on their own.</summary>
        HimarsChemicalSupport
    }

    /// <summary>Size of a forward base: patrol base, fire base, combat outpost, forward operating base.</summary>
    public enum HelodForwardBaseKind
    {
        PB,
        FB,
        COP,
        FOB
    }

    public enum HelodForwardBaseCostKind
    {
        FFP,
        CostReimbursement,
    }

    public static class HelodForwardBaseServiceUtility
    {
        public const int ServiceBillingPeriodDays = 30;
        public const int ServiceBillingPeriodTicks = ServiceBillingPeriodDays * GenDate.TicksPerDay;
        public const int DefaultFfpServiceUnitsPerBillingPeriod = 10;
        public const float SthalerSilverValue = 5f;

        public static float SupportRange(HelodForwardBaseService service)
        {
            switch (service)
            {
                case HelodForwardBaseService.InfantrySniperSupport:
                    return 9f;
                case HelodForwardBaseService.InfantryMortarSupport:
                    return 7f;
                case HelodForwardBaseService.InfantryDeployment:
                    return 6f;
                case HelodForwardBaseService.LogisticsFreshFood:
                case HelodForwardBaseService.LogisticsPreservedFood:
                case HelodForwardBaseService.LogisticsMedicalSupplies:
                case HelodForwardBaseService.LogisticsWeapons:
                    return 10f;
                case HelodForwardBaseService.HelicopterQRF:
                case HelodForwardBaseService.HelicopterMedevac:
                case HelodForwardBaseService.CloseAirSupport:
                    return 12f;
                case HelodForwardBaseService.Artillery105mmSupport:
                    return 10f;
                case HelodForwardBaseService.Artillery155mmSupport:
                case HelodForwardBaseService.W48Support:
                    return 12f;
                case HelodForwardBaseService.HimarsSupport:
                case HelodForwardBaseService.HimarsChemicalSupport:
                    return 24f;
                case HelodForwardBaseService.HimarsAtacmsSupport:
                    return 40f;
                default:
                    return 0f;
            }
        }

        /// <summary>Tube artillery fires this many volleys a call; a volley is one round from every gun.</summary>
        public const int ArtilleryVolleys = 4;

        /// <summary>
        /// Guns a base fires with: a fire base (and a forward operating base) a full six-gun battery, a combat outpost
        /// a two-gun section. A combat outpost is a larger base but keeps less artillery than a fire base.
        /// </summary>
        public static int ArtilleryGuns(HelodForwardBaseKind kind) => kind == HelodForwardBaseKind.COP ? 2 : 6;

        /// <summary>HIMARS launchers at the base: a section at a combat outpost, a battery from a fire base up.</summary>
        public static int HimarsLaunchers(HelodForwardBaseKind kind) => kind == HelodForwardBaseKind.COP ? 2 : 6;

        public static bool IsLowFaction(Faction faction) => faction?.def?.defName == "HD_HelodCivilLowFaction";

        public static int ConstructionDaysFor(Faction faction) => IsLowFaction(faction) ? 4 : 7;

        public static float ContractCostMultiplierFor(Faction faction)
            => IsLowFaction(faction) ? 0.75f : 1f;

        /// <summary>Time before the HIMARS launchers of a base can fire again: a day at a combat outpost, an hour from a fire base up.</summary>
        public static int HimarsCooldownTicks(HelodForwardBaseKind kind)
            => kind == HelodForwardBaseKind.COP ? GenDate.TicksPerDay : GenDate.TicksPerHour;

        public static bool IsHimars(HelodForwardBaseService service)
            => service == HelodForwardBaseService.HimarsSupport
                || service == HelodForwardBaseService.HimarsAtacmsSupport
                || service == HelodForwardBaseService.HimarsChemicalSupport;

        /// <summary>Services that fire rounds: their FFP stock is counted in rounds, not calls.</summary>
        public static bool IsAmmunitionSupport(HelodForwardBaseService service)
            => service == HelodForwardBaseService.InfantryMortarSupport
                || service == HelodForwardBaseService.W48Support
                || IsTubeArtillery(service)
                || IsHimars(service);

        /// <summary>
        /// FFP stock offered per 30 days: ten calls for other services; for ammunition services the rounds of ten
        /// missions (a mortar call is 10 bombs, a battery call 24 shells, a HIMARS pod 6 rockets or 1 ATACMS, W48 1 shell).
        /// </summary>
        public static int DefaultFfpUnits(HelodForwardBaseService service)
        {
            switch (service)
            {
                case HelodForwardBaseService.InfantryMortarSupport:
                    return 100;
                case HelodForwardBaseService.Artillery105mmSupport:
                case HelodForwardBaseService.Artillery155mmSupport:
                    return 240;
                case HelodForwardBaseService.HimarsSupport:
                case HelodForwardBaseService.HimarsChemicalSupport:
                    return 60;
                default:
                    return DefaultFfpServiceUnitsPerBillingPeriod;
            }
        }

        public static bool IsTubeArtillery(HelodForwardBaseService service)
            => service == HelodForwardBaseService.Artillery105mmSupport
                || service == HelodForwardBaseService.Artillery155mmSupport;

        public static bool CanSupport(HelodForwardBaseService service, WorldObject target)
        {
            HelodForwardBase forwardBase;
            float distance;
            return TryFindSupportingBase(service, target, out forwardBase, out distance);
        }

        public static bool CanSupport(HelodForwardBaseService service, Map map)
        {
            HelodForwardBase forwardBase;
            float distance;
            return TryFindSupportingBase(service, map, out forwardBase, out distance);
        }

        public static bool CanSupport(HelodForwardBaseService service, Map map, Faction faction)
        {
            HelodForwardBase forwardBase;
            float distance;
            return TryFindSupportingBase(service, map, faction, out forwardBase, out distance);
        }

        public static bool CanSupportAvailable(HelodForwardBaseService service, Map map, Faction faction)
        {
            HelodForwardBase forwardBase;
            float distance;
            return TryFindSupportingBase(service, TargetTile(map), faction, true, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, WorldObject target, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, target?.Tile ?? -1, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, Map map, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, TargetTile(map), out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, Map map, Faction faction, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, TargetTile(map), faction, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, int targetTile, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, targetTile, null, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, int targetTile, Faction faction, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, targetTile, faction, false, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, Map map, Faction faction, bool requireAvailableUse, out HelodForwardBase forwardBase, out float distance)
        {
            return TryFindSupportingBase(service, TargetTile(map), faction, requireAvailableUse, out forwardBase, out distance);
        }

        public static bool TryFindSupportingBase(HelodForwardBaseService service, int targetTile, Faction faction, bool requireAvailableUse, out HelodForwardBase forwardBase, out float distance)
        {
            forwardBase = null;
            distance = float.MaxValue;
            if (targetTile < 0 || Find.WorldObjects?.AllWorldObjects == null || Find.WorldGrid == null)
            {
                return false;
            }

            float range = SupportRange(service);
            for (int i = 0; i < Find.WorldObjects.AllWorldObjects.Count; i++)
            {
                HelodForwardBase candidate = Find.WorldObjects.AllWorldObjects[i] as HelodForwardBase;
                if (candidate == null || !candidate.HasService(service) || candidate.Tile < 0 || (faction != null && candidate.Faction != faction))
                {
                    continue;
                }

                if (requireAvailableUse && !candidate.HasServiceCapacity(service))
                {
                    continue;
                }

                float candidateDistance = Find.WorldGrid.ApproxDistanceInTiles(candidate.Tile, targetTile);
                if (candidateDistance <= range && candidateDistance < distance)
                {
                    forwardBase = candidate;
                    distance = candidateDistance;
                }
            }

            if (forwardBase == null)
            {
                distance = 0f;
                return false;
            }

            return true;
        }

        public static float ServiceBaseCost(HelodForwardBaseService service)
        {
            switch (service)
            {
                case HelodForwardBaseService.HelicopterQRF:
                    return 700f;
                case HelodForwardBaseService.HelicopterMedevac:
                    return 400f;
                case HelodForwardBaseService.InfantryDeployment:
                    return 220f;
                case HelodForwardBaseService.LogisticsFreshFood:
                    return 160f;
                case HelodForwardBaseService.LogisticsPreservedFood:
                    return 220f;
                case HelodForwardBaseService.LogisticsMedicalSupplies:
                    return 320f;
                case HelodForwardBaseService.LogisticsWeapons:
                    return 480f;
                case HelodForwardBaseService.CloseAirSupport:
                    return 950f;
                case HelodForwardBaseService.InfantrySniperSupport:
                    return 160f;
                case HelodForwardBaseService.InfantryMortarSupport:
                    return 120f;
                case HelodForwardBaseService.Artillery105mmSupport:
                    return 420f;
                case HelodForwardBaseService.Artillery155mmSupport:
                    return 780f;
                case HelodForwardBaseService.W48Support:
                    return 1200f;
                case HelodForwardBaseService.HimarsSupport:
                    return 1100f;
                case HelodForwardBaseService.HimarsAtacmsSupport:
                    return 1600f;
                case HelodForwardBaseService.HimarsChemicalSupport:
                    return 1300f;
                default:
                    return 0f;
            }
        }

        public static float ServiceUseCost(HelodForwardBaseService service)
        {
            // Preserve the existing per-call reimbursement rate while allowing
            // unlimited service uses within a billing period.
            return ServiceBaseCost(service) / 10f;
        }

        /// <summary>Rounds a call fires with the guns of <paramref name="forwardBase"/>: volleys and rounds per volley.</summary>
        public static void FirePlan(HelodForwardBaseService service, HelodForwardBase forwardBase,
            out int volleys, out int roundsPerVolley)
        {
            if (IsTubeArtillery(service))
            {
                volleys = ArtilleryVolleys;
                roundsPerVolley = ArtilleryGuns(forwardBase?.BaseKind ?? HelodForwardBaseKind.FB);
                return;
            }
            volleys = HelodMortarSupportUtility.VolleyCount;
            roundsPerVolley = HelodMortarSupportUtility.ShellsPerVolley;
        }

        public static float MortarCallCost(ThingDef shellDef, int shellCount)
        {
            if (shellDef == null || shellCount <= 0) return 0f;
            // Ammo market values are silver-denominated. Convert the full fire mission to
            // Sthaler so every future shell Def automatically gets its own price.
            return Mathf.Max(1f, shellDef.BaseMarketValue * shellCount / SthalerSilverValue);
        }

        public static System.Collections.Generic.List<ThingDef> AvailableMortarShells()
        {
            return AvailableSupportShells(HelodForwardBaseService.InfantryMortarSupport);
        }

        public static System.Collections.Generic.List<ThingDef> AvailableSupportShells(
            HelodForwardBaseService service)
        {
            string categoryDefName;
            switch (service)
            {
                case HelodForwardBaseService.Artillery105mmSupport:
                    categoryDefName = "HD_105mmHowitzerShells";
                    break;
                case HelodForwardBaseService.Artillery155mmSupport:
                    categoryDefName = "HD_155mmHowitzerShells";
                    break;
                default:
                    categoryDefName = "HD_81mmMortarShells";
                    break;
            }

            ThingCategoryDef category = DefDatabase<ThingCategoryDef>.GetNamedSilentFail(categoryDefName);
            var result = new System.Collections.Generic.List<ThingDef>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.projectileWhenLoaded == null || category == null || def.thingCategories == null || !def.thingCategories.Contains(category)) continue;
                if (def.defName == "HD_155mmShell_W48Nuclear") continue;
                result.Add(def);
            }
            result.SortBy(x => x.label);
            return result;
        }

        public static string FormatSthalerValue(float sthalerValue)
        {
            return "HD_TelegraphTable_ForwardBase_SthalerAmount".Translate(sthalerValue.ToString("F0")).ToString();
        }

        private static int TargetTile(Map map)
        {
            if (map == null)
            {
                return -1;
            }

            if (map.Tile >= 0)
            {
                return map.Tile;
            }

            return map.Parent?.Tile ?? -1;
        }
    }
}
