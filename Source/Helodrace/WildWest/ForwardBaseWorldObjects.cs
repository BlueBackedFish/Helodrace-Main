using System;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Helodrace
{
    public class HelodForwardBaseConstruction : WorldObject
    {
        private int completeTick;
        private string contractInfo;
        private List<HelodForwardBaseService> contractServices = new List<HelodForwardBaseService>();
        private List<int> contractServiceUnitCounts = new List<int>();
        private HelodForwardBaseCostKind contractCostKind = HelodForwardBaseCostKind.FFP;
        private int contractDurationDays = HelodForwardBaseServiceUtility.ServiceBillingPeriodDays;
        private float contractMilitaryCredit;
        private int contractStartTick;
        private HelodForwardBaseKind baseKind = HelodForwardBaseKind.FB;

        public int CompleteTick => completeTick;
        public HelodForwardBaseKind BaseKind => baseKind;

        public void SetBaseKind(HelodForwardBaseKind kind) => baseKind = kind;
        public string ContractInfo => contractInfo;
        public List<HelodForwardBaseService> ContractServices => contractServices;

        public HelodForwardBaseCostKind ContractCostKind => contractCostKind;
        public int ContractDurationDays => contractDurationDays;
        public float ContractMilitaryCredit => contractMilitaryCredit;

        public void StartConstruction(int durationTicks)
        {
            completeTick = Find.TickManager.TicksGame + durationTicks;
        }

        public void SetContractInfo(string info)
        {
            contractInfo = info;
        }

        public void SetContractServices(IEnumerable<HelodForwardBaseService> services, IEnumerable<int> serviceUnitCounts = null)
        {
            contractServices = services == null ? new List<HelodForwardBaseService>() : new List<HelodForwardBaseService>(services);
            contractServiceUnitCounts = serviceUnitCounts == null
                ? new List<int>()
                : new List<int>(serviceUnitCounts);
            NormalizeContractServiceUnitCounts();
        }

        public void ConfigureContract(HelodForwardBaseCostKind costKind, int durationDays, float militaryCredit = 0f)
        {
            contractCostKind = NormalizeContractCostKind(costKind);
            contractDurationDays = durationDays;
            contractMilitaryCredit = militaryCredit;
            contractStartTick = Find.TickManager?.TicksGame ?? 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref completeTick, "completeTick", 0);
            Scribe_Values.Look(ref baseKind, "baseKind", HelodForwardBaseKind.FB);
            Scribe_Values.Look(ref contractInfo, "contractInfo");
            Scribe_Collections.Look(ref contractServices, "contractServices", LookMode.Value);
            Scribe_Collections.Look(ref contractServiceUnitCounts, "contractServiceUnitCounts", LookMode.Value);
            Scribe_Values.Look(ref contractCostKind, "contractCostKind", HelodForwardBaseCostKind.FFP);
            Scribe_Values.Look(ref contractDurationDays, "contractDurationDays", HelodForwardBaseServiceUtility.ServiceBillingPeriodDays);
            Scribe_Values.Look(ref contractMilitaryCredit, "contractMilitaryCredit", 0f);
            Scribe_Values.Look(ref contractStartTick, "contractStartTick", 0);
            if (contractServices == null)
            {
                contractServices = new List<HelodForwardBaseService>();
            }
            NormalizeContractServiceUnitCounts();

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                contractCostKind = NormalizeContractCostKind(contractCostKind);
            }
        }

        private static HelodForwardBaseCostKind NormalizeContractCostKind(HelodForwardBaseCostKind kind)
        {
            return kind == HelodForwardBaseCostKind.CostReimbursement
                ? HelodForwardBaseCostKind.CostReimbursement
                : HelodForwardBaseCostKind.FFP;
        }

        private void NormalizeContractServiceUnitCounts()
        {
            if (contractServiceUnitCounts == null)
            {
                contractServiceUnitCounts = new List<int>();
            }

            while (contractServiceUnitCounts.Count < contractServices.Count)
            {
                contractServiceUnitCounts.Add(HelodForwardBaseServiceUtility.DefaultFfpUnits(contractServices[contractServiceUnitCounts.Count]));
            }

            while (contractServiceUnitCounts.Count > contractServices.Count)
            {
                contractServiceUnitCounts.RemoveAt(contractServiceUnitCounts.Count - 1);
            }

            for (int i = 0; i < contractServiceUnitCounts.Count; i++)
            {
                contractServiceUnitCounts[i] = Mathf.Clamp(
                    contractServiceUnitCounts[i],
                    1,
                    999999);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (completeTick > 0 && Find.TickManager.TicksGame >= completeTick)
            {
                CompleteConstruction();
            }
        }

        public override string GetInspectString()
        {
            string inspect = base.GetInspectString();
            if (completeTick > Find.TickManager.TicksGame)
            {
                string timeLeft = (completeTick - Find.TickManager.TicksGame).ToStringTicksToPeriod();
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += "HD_ForwardBaseConstruction_TimeLeft".Translate(timeLeft);
            }

            if (!contractInfo.NullOrEmpty())
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += contractInfo;
            }

            return inspect;
        }

        private void CompleteConstruction()
        {
            WorldObjectDef completeDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("HD_ForwardBase");
            if (completeDef == null)
            {
                Log.ErrorOnce("Helodrace: HD_ForwardBase WorldObjectDef is missing.", 72851061);
                return;
            }

            int targetTile = Tile;
            Faction targetFaction = Faction;
            Destroy();

            WorldObject complete = WorldObjectMaker.MakeWorldObject(completeDef);
            complete.Tile = targetTile;
            complete.SetFaction(targetFaction);
            HelodForwardBase forwardBase = complete as HelodForwardBase;
            if (forwardBase != null)
            {
                forwardBase.SetContractInfo(contractInfo);
                forwardBase.SetBaseKind(baseKind);
                forwardBase.SetContractServices(contractServices, contractServiceUnitCounts);
                forwardBase.ConfigureContract(contractCostKind, contractDurationDays, contractMilitaryCredit, contractStartTick);
            }
            Find.WorldObjects.Add(complete);
            Messages.Message("HD_ForwardBaseConstruction_Completed".Translate(), complete, MessageTypeDefOf.PositiveEvent);
        }
    }

    public partial class HelodForwardBase : WorldObject
    {
        public const int W48DeliveryHours = 5;
        public const int W48AuthorizationHours = 5;

        private string contractInfo;
        private List<HelodForwardBaseService> contractServices = new List<HelodForwardBaseService>();
        private List<int> contractServiceUnitCounts = new List<int>();
        private HelodForwardBaseCostKind contractCostKind = HelodForwardBaseCostKind.FFP;
        private int contractDurationDays = HelodForwardBaseServiceUtility.ServiceBillingPeriodDays;
        private float contractMilitaryCredit;
        private int contractStartTick;
        private int usagePeriodStartTick;
        private List<HelodForwardBaseService> usageServices = new List<HelodForwardBaseService>();
        private List<int> usageCounts = new List<int>();
        private List<int> totalUsageCounts = new List<int>();
        private float mortarUsageCost;
        private bool w48OrderPending;
        private bool w48ReadyNotified;
        private int w48TargetMapId = -1;
        private IntVec3 w48TargetCell = IntVec3.Invalid;
        private int w48DeliveryTick;
        private int w48AuthorizationExpiryTick;
        private HelodForwardBaseKind baseKind = HelodForwardBaseKind.FB;
        /// <summary>Tick each HIMARS launcher of the base is loaded again; 0 or past means loaded.</summary>
        private List<int> himarsLauncherReadyTicks = new List<int>();
        private const int WithdrawalTicks = 3 * GenDate.TicksPerDay;
        private const int ContractCompleteGoodwillBonus = 6;

        public string ContractInfo => contractInfo;
        public List<HelodForwardBaseService> ContractServices => contractServices;
        public HelodForwardBaseCostKind ContractCostKind => contractCostKind;
        public int ContractDurationDays => contractDurationDays;
        public float ContractMilitaryCredit => contractMilitaryCredit;
        public bool HasPendingW48Order => w48OrderPending;
        public bool W48AwaitingAuthorization => w48OrderPending
            && Find.TickManager.TicksGame >= w48DeliveryTick
            && Find.TickManager.TicksGame <= w48AuthorizationExpiryTick;
        public int W48DeliveryTick => w48DeliveryTick;
        public int W48AuthorizationExpiryTick => w48AuthorizationExpiryTick;
        public HelodForwardBaseKind BaseKind => baseKind;

        public void SetBaseKind(HelodForwardBaseKind kind) => baseKind = kind;

        private void NormalizeHimarsLaunchers()
        {
            if (himarsLauncherReadyTicks == null) himarsLauncherReadyTicks = new List<int>();
            int launchers = HelodForwardBaseServiceUtility.HimarsLaunchers(baseKind);
            while (himarsLauncherReadyTicks.Count < launchers) himarsLauncherReadyTicks.Add(0);
            while (himarsLauncherReadyTicks.Count > launchers) himarsLauncherReadyTicks.RemoveAt(himarsLauncherReadyTicks.Count - 1);
        }

        /// <summary>HIMARS launchers loaded and ready to fire. Each launcher reloads on its own after it fires.</summary>
        public int HimarsLaunchersReady
        {
            get
            {
                NormalizeHimarsLaunchers();
                int now = Find.TickManager?.TicksGame ?? 0;
                return himarsLauncherReadyTicks.Count(tick => tick <= now);
            }
        }

        /// <summary>Ticks until the next reloading HIMARS launcher is loaded; 0 when none is reloading.</summary>
        public int HimarsNextReloadTicks
        {
            get
            {
                NormalizeHimarsLaunchers();
                int now = Find.TickManager?.TicksGame ?? 0;
                int next = int.MaxValue;
                foreach (int tick in himarsLauncherReadyTicks)
                    if (tick > now) next = Math.Min(next, tick - now);
                return next == int.MaxValue ? 0 : next;
            }
        }

        /// <summary>
        /// <paramref name="launchers"/> loaded launchers fired: each reloads for the base's HIMARS cooldown while the rest
        /// stay ready for another call.
        /// </summary>
        public void StartHimarsReload(int launchers)
        {
            NormalizeHimarsLaunchers();
            int now = Find.TickManager.TicksGame;
            int ready = now + HelodForwardBaseServiceUtility.HimarsCooldownTicks(baseKind);
            for (int i = 0; i < himarsLauncherReadyTicks.Count && launchers > 0; i++)
            {
                if (himarsLauncherReadyTicks[i] > now) continue;
                himarsLauncherReadyTicks[i] = ready;
                launchers--;
            }
        }

        public void SetContractInfo(string info)
        {
            contractInfo = info;
        }

        public void SetContractServices(IEnumerable<HelodForwardBaseService> services, IEnumerable<int> serviceUnitCounts = null)
        {
            contractServices = services == null ? new List<HelodForwardBaseService>() : new List<HelodForwardBaseService>(services);
            contractServiceUnitCounts = serviceUnitCounts == null
                ? new List<int>()
                : new List<int>(serviceUnitCounts);
            NormalizeContractServiceUnitCounts();
        }

        public bool HasService(HelodForwardBaseService service)
        {
            return HelodHelicopterSupport.ProviderAllows(Faction, service)
                && contractServices != null && contractServices.Contains(service);
        }

        public void ConfigureContract(HelodForwardBaseCostKind costKind, int durationDays, float militaryCredit = 0f, int startTick = 0)
        {
            contractCostKind = NormalizeContractCostKind(costKind);
            contractDurationDays = durationDays;
            contractMilitaryCredit = militaryCredit;
            contractStartTick = startTick > 0 ? startTick : Find.TickManager?.TicksGame ?? 0;
            EnsureUsagePeriod();
        }

        private static HelodForwardBaseCostKind NormalizeContractCostKind(HelodForwardBaseCostKind kind)
        {
            return kind == HelodForwardBaseCostKind.CostReimbursement
                ? HelodForwardBaseCostKind.CostReimbursement
                : HelodForwardBaseCostKind.FFP;
        }

        private void NormalizeContractServiceUnitCounts()
        {
            if (contractServiceUnitCounts == null)
            {
                contractServiceUnitCounts = new List<int>();
            }

            while (contractServiceUnitCounts.Count < contractServices.Count)
            {
                contractServiceUnitCounts.Add(HelodForwardBaseServiceUtility.DefaultFfpUnits(contractServices[contractServiceUnitCounts.Count]));
            }

            while (contractServiceUnitCounts.Count > contractServices.Count)
            {
                contractServiceUnitCounts.RemoveAt(contractServiceUnitCounts.Count - 1);
            }

            for (int i = 0; i < contractServiceUnitCounts.Count; i++)
            {
                contractServiceUnitCounts[i] = Mathf.Clamp(contractServiceUnitCounts[i], 1, 999999);
            }
        }

        public bool HasServiceCapacity(HelodForwardBaseService service)
        {
            if (!HasService(service))
            {
                return false;
            }

            EnsureUsagePeriod();
            if (UsesFixedPriceUsageCost && CurrentUsageCount(service) >= ServiceUnitCapacity(service))
            {
                return false;
            }

            return true;
        }

        public bool ShouldRecordServiceUseOnCall(HelodForwardBaseService service)
        {
            return HasService(service) && UsesFixedPriceUsageCost;
        }

        public bool ShouldRecordServiceUseOnExecution(HelodForwardBaseService service)
        {
            return HasService(service) && UsesReimbursableUsageCost;
        }

        // Short billing line for radio menus: uses left this period, or the
        // reimbursed price of one call.
        public string ServiceUseSummary(HelodForwardBaseService service, float callCost)
        {
            EnsureUsagePeriod();
            if (UsesFixedPriceUsageCost)
            {
                int capacity = ServiceUnitCapacity(service);
                return (HelodForwardBaseServiceUtility.IsAmmunitionSupport(service) ? "HD_SupportRadio_RoundsLeft" : "HD_SupportRadio_UsesLeft").Translate(
                    Mathf.Max(0, capacity - CurrentUsageCount(service)), capacity).ToString();
            }
            return HelodForwardBaseServiceUtility.FormatSthalerValue(callCost * EffectiveCostMultiplier);
        }

        public bool TryConsumeServiceUse(HelodForwardBaseService service, out string failReason)
        {
            failReason = null;
            if (!HasService(service))
            {
                failReason = "HD_ForwardBase_ServiceUnavailable".Translate().ToString();
                return false;
            }

            EnsureUsagePeriod();
            if (UsesFixedPriceUsageCost && CurrentUsageCount(service) >= ServiceUnitCapacity(service))
            {
                failReason = "HD_ForwardBase_ServiceStockExhausted".Translate(
                    ServiceLabel(service),
                    ServiceUnitCapacity(service),
                    HelodForwardBaseServiceUtility.ServiceBillingPeriodDays,
                    UsageUnitLabel(service)).ToString();
                return false;
            }

            int index = UsageIndex(service);
            usageCounts[index]++;
            totalUsageCounts[index]++;
            return true;
        }

        public bool TryConsumeAmmunitionSupport(
            HelodForwardBaseService service,
            ThingDef shellDef,
            int shellCount,
            out string failReason)
        {
            return TryConsumeAmmunitionSupport(service,
                HelodForwardBaseServiceUtility.MortarCallCost(shellDef, shellCount), shellCount, out failReason);
        }

        /// <summary>
        /// Rounds of an ammunition service still in this period's FFP stock (FFP stock is counted in rounds);
        /// unlimited on a reimbursed contract.
        /// </summary>
        public int RoundsLeft(HelodForwardBaseService service)
        {
            EnsureUsagePeriod();
            return UsesFixedPriceUsageCost ? Mathf.Max(0, ServiceUnitCapacity(service) - CurrentUsageCount(service)) : int.MaxValue;
        }

        /// <summary>
        /// Records a fire mission of <paramref name="rounds"/> rounds. FFP stock is counted in rounds and must cover the
        /// whole mission; a reimbursed contract bills <paramref name="callCost"/> (Sthaler).
        /// </summary>
        public bool TryConsumeAmmunitionSupport(
            HelodForwardBaseService service,
            float callCost,
            int rounds,
            out string failReason)
        {
            rounds = Mathf.Max(1, rounds);
            failReason = null;
            if (!HasService(service))
            {
                failReason = "HD_ForwardBase_ServiceUnavailable".Translate().ToString();
                return false;
            }

            EnsureUsagePeriod();
            if (UsesFixedPriceUsageCost && CurrentUsageCount(service) + rounds > ServiceUnitCapacity(service))
            {
                int left = Mathf.Max(0, ServiceUnitCapacity(service) - CurrentUsageCount(service));
                failReason = left > 0
                    ? "HD_ForwardBase_RoundStockShort".Translate(ServiceLabel(service), left, rounds).ToString()
                    : "HD_ForwardBase_ServiceStockExhausted".Translate(
                        ServiceLabel(service),
                        ServiceUnitCapacity(service),
                        HelodForwardBaseServiceUtility.ServiceBillingPeriodDays,
                        UsageUnitLabel(service)).ToString();
                return false;
            }

            int index = UsageIndex(service);
            usageCounts[index] += rounds;
            totalUsageCounts[index] += rounds;
            if (UsesReimbursableUsageCost)
            {
                mortarUsageCost += callCost * EffectiveCostMultiplier;
            }
            return true;
        }

        public bool TryRequestW48(Map targetMap, IntVec3 targetCell, out string failReason)
        {
            failReason = null;
            if (!HasService(HelodForwardBaseService.W48Support)
                || !HasService(HelodForwardBaseService.Artillery155mmSupport))
            {
                failReason = "HD_ForwardBase_ServiceUnavailable".Translate().ToString();
                return false;
            }
            if (w48OrderPending)
            {
                failReason = "HD_W48_AlreadyPending".Translate().ToString();
                return false;
            }

            ThingDef shell = DefDatabase<ThingDef>.GetNamedSilentFail("HD_155mmShell_W48Nuclear");
            if (targetMap == null || shell?.projectileWhenLoaded == null || !targetCell.InBounds(targetMap))
            {
                failReason = "HD_W48_Unavailable".Translate().ToString();
                return false;
            }

            if (!TryConsumeAmmunitionSupport(
                HelodForwardBaseService.W48Support,
                shell,
                1,
                out failReason))
            {
                return false;
            }

            int now = Find.TickManager.TicksGame;
            w48OrderPending = true;
            w48ReadyNotified = false;
            w48TargetMapId = targetMap.uniqueID;
            w48TargetCell = targetCell;
            w48DeliveryTick = now + W48DeliveryHours * GenDate.TicksPerHour;
            w48AuthorizationExpiryTick = w48DeliveryTick + W48AuthorizationHours * GenDate.TicksPerHour;
            return true;
        }

        public bool TryAuthorizeW48(out string failReason)
        {
            failReason = null;
            int now = Find.TickManager.TicksGame;
            if (!w48OrderPending || now < w48DeliveryTick)
            {
                failReason = "HD_W48_NotReady".Translate().ToString();
                return false;
            }
            if (now > w48AuthorizationExpiryTick)
            {
                ClearW48Order();
                failReason = "HD_W48_AuthorizationExpired".Translate().ToString();
                return false;
            }

            Map targetMap = Find.Maps.FirstOrDefault(x => x.uniqueID == w48TargetMapId);
            ThingDef shell = DefDatabase<ThingDef>.GetNamedSilentFail("HD_155mmShell_W48Nuclear");
            if (targetMap == null || shell?.projectileWhenLoaded == null || !w48TargetCell.InBounds(targetMap))
            {
                ClearW48Order();
                failReason = "HD_W48_TargetUnavailable".Translate().ToString();
                return false;
            }

            targetMap.GetComponent<MapComponent_HelodMortarSupport>().QueueStrike(
                w48TargetCell,
                w48TargetCell,
                shell,
                this,
                null,
                1,
                1,
                120,
                2f);
            ClearW48Order();
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref contractInfo, "contractInfo");
            Scribe_Collections.Look(ref contractServices, "contractServices", LookMode.Value);
            Scribe_Collections.Look(ref contractServiceUnitCounts, "contractServiceUnitCounts", LookMode.Value);
            Scribe_Values.Look(ref contractCostKind, "contractCostKind", HelodForwardBaseCostKind.FFP);
            Scribe_Values.Look(ref contractDurationDays, "contractDurationDays", HelodForwardBaseServiceUtility.ServiceBillingPeriodDays);
            Scribe_Values.Look(ref contractMilitaryCredit, "contractMilitaryCredit", 0f);
            Scribe_Values.Look(ref contractStartTick, "contractStartTick", 0);
            Scribe_Values.Look(ref usagePeriodStartTick, "usagePeriodStartTick", 0);
            Scribe_Collections.Look(ref usageServices, "usageServices", LookMode.Value);
            Scribe_Collections.Look(ref usageCounts, "usageCounts", LookMode.Value);
            Scribe_Collections.Look(ref totalUsageCounts, "totalUsageCounts", LookMode.Value);
            Scribe_Values.Look(ref mortarUsageCost, "mortarUsageCost", 0f);
            ExposePaymentDefaultState();
            Scribe_Values.Look(ref w48OrderPending, "w48OrderPending", false);
            Scribe_Values.Look(ref w48ReadyNotified, "w48ReadyNotified", false);
            Scribe_Values.Look(ref w48TargetMapId, "w48TargetMapId", -1);
            Scribe_Values.Look(ref w48TargetCell, "w48TargetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref w48DeliveryTick, "w48DeliveryTick", 0);
            Scribe_Values.Look(ref w48AuthorizationExpiryTick, "w48AuthorizationExpiryTick", 0);
            Scribe_Values.Look(ref baseKind, "baseKind", HelodForwardBaseKind.FB);
            Scribe_Collections.Look(ref himarsLauncherReadyTicks, "himarsLauncherReadyTicks", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit
                && w48OrderPending
                && w48AuthorizationExpiryTick - w48DeliveryTick == 2 * GenDate.TicksPerHour)
            {
                w48DeliveryTick -= 3 * GenDate.TicksPerHour;
                w48AuthorizationExpiryTick = w48DeliveryTick
                    + W48AuthorizationHours * GenDate.TicksPerHour;
            }
            if (contractServices == null)
            {
                contractServices = new List<HelodForwardBaseService>();
            }
            NormalizeContractServiceUnitCounts();
            if (usageServices == null)
            {
                usageServices = new List<HelodForwardBaseService>();
            }
            if (usageCounts == null)
            {
                usageCounts = new List<int>();
            }
            if (totalUsageCounts == null)
            {
                totalUsageCounts = new List<int>();
            }
            NormalizeUsageLists();
            if (contractStartTick <= 0)
            {
                contractStartTick = usagePeriodStartTick > 0 ? usagePeriodStartTick : Find.TickManager?.TicksGame ?? 0;
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                contractCostKind = NormalizeContractCostKind(contractCostKind);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            EnsureUsagePeriod();
            if (Destroyed) return;
            CheckContractEnd();
            if (Destroyed) return;
            TickW48Order();
        }

        public override string GetInspectString()
        {
            string inspect = base.GetInspectString();
            if (!contractInfo.NullOrEmpty())
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += contractInfo;
            }

            string usageInfo = UsageInspectString();
            if (!usageInfo.NullOrEmpty())
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += usageInfo;
            }

            if (w48OrderPending)
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                int currentTick = Find.TickManager?.TicksGame ?? 0;
                inspect += currentTick < w48DeliveryTick
                    ? "HD_W48_Status_Delivering".Translate((w48DeliveryTick - currentTick).ToStringTicksToPeriod())
                    : "HD_W48_Status_AwaitingAuthorization".Translate(Mathf.Max(0, w48AuthorizationExpiryTick - currentTick).ToStringTicksToPeriod());
            }

            if (HimarsNextReloadTicks > 0)
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += "HD_Himars_LaunchersReady".Translate(HimarsLaunchersReady,
                    HelodForwardBaseServiceUtility.HimarsLaunchers(baseKind), HimarsNextReloadTicks.ToStringTicksToPeriod());
            }

            int ticksLeft = ContractEndTick - (Find.TickManager?.TicksGame ?? 0);
            if (ticksLeft > 0)
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += "HD_ForwardBase_ContractTimeLeft".Translate(ticksLeft.ToStringTicksToPeriod());
            }

            return inspect;
        }

        public int ContractEndTick => contractStartTick + contractDurationDays * GenDate.TicksPerDay;

        private bool UsesFixedPriceUsageCost => contractCostKind == HelodForwardBaseCostKind.FFP;

        private bool UsesReimbursableUsageCost => contractCostKind == HelodForwardBaseCostKind.CostReimbursement;

        private bool UsesPeriodSettlement => UsesFixedPriceUsageCost || UsesReimbursableUsageCost;

        private void EnsureUsagePeriod()
        {
            NormalizeUsageLists();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (usagePeriodStartTick <= 0)
            {
                usagePeriodStartTick = now;
            }

            while (now >= usagePeriodStartTick + HelodForwardBaseServiceUtility.ServiceBillingPeriodTicks)
            {
                if (!TrySettleUsagePeriod())
                {
                    return;
                }

                usagePeriodStartTick += HelodForwardBaseServiceUtility.ServiceBillingPeriodTicks;
                for (int i = 0; i < usageCounts.Count; i++)
                {
                    usageCounts[i] = 0;
                }
                mortarUsageCost = 0f;
            }
        }

        private int UsageIndex(HelodForwardBaseService service)
        {
            NormalizeUsageLists();
            int index = usageServices.IndexOf(service);
            if (index >= 0)
            {
                return index;
            }

            usageServices.Add(service);
            usageCounts.Add(0);
            totalUsageCounts.Add(0);
            return usageServices.Count - 1;
        }

        private int CurrentUsageCount(HelodForwardBaseService service)
        {
            int index = UsageIndex(service);
            return index >= 0 && index < usageCounts.Count ? usageCounts[index] : 0;
        }

        private int ServiceUnitCapacity(HelodForwardBaseService service)
        {
            int index = contractServices == null ? -1 : contractServices.IndexOf(service);
            int baseCount = (index < 0 || contractServiceUnitCounts == null || index >= contractServiceUnitCounts.Count)
                ? HelodForwardBaseServiceUtility.DefaultFfpUnits(service)
                : Mathf.Max(1, contractServiceUnitCounts[index]);
            return Mathf.Max(1, Mathf.RoundToInt(baseCount * StockCapacityMultiplier));
        }

        private int TotalUsageCount(HelodForwardBaseService service)
        {
            int index = UsageIndex(service);
            return index >= 0 && index < totalUsageCounts.Count ? totalUsageCounts[index] : 0;
        }

        private string UsageInspectString()
        {
            if (contractServices == null || contractServices.Count == 0)
            {
                return null;
            }

            EnsureUsagePeriod();
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("HD_ForwardBase_ServiceUsageHeader".Translate(HelodForwardBaseServiceUtility.ServiceBillingPeriodDays).ToString());
            float reimbursableTotal = 0f;
            for (int i = 0; i < contractServices.Count; i++)
            {
                HelodForwardBaseService service = contractServices[i];
                int current = CurrentUsageCount(service);
                int total = TotalUsageCount(service);
                if (UsesFixedPriceUsageCost)
                {
                    int capacity = ServiceUnitCapacity(service);
                    int stock = Mathf.Max(0, capacity - current);
                    builder.AppendLine("HD_ForwardBase_ServiceUsageLineStock".Translate(
                        ServiceLabel(service),
                        stock,
                        capacity,
                        UsageUnitLabel(service),
                        total).ToString());
                }
                else
                {
                    builder.AppendLine("HD_ForwardBase_ServiceUsageLineUnlimited".Translate(ServiceLabel(service), current, total, UsageUnitLabel(service)).ToString());
                }
                if (UsesReimbursableUsageCost && !IsAmmunitionSupport(service))
                {
                    reimbursableTotal += current * HelodForwardBaseServiceUtility.ServiceUseCost(service) * EffectiveCostMultiplier;
                }
            }

            if (UsesReimbursableUsageCost)
            {
                builder.Append("HD_ForwardBase_ServiceUsageReimbursable".Translate(HelodForwardBaseServiceUtility.FormatSthalerValue(reimbursableTotal)).ToString());
            }
            if (mortarUsageCost > 0f)
            {
                builder.AppendLine();
                builder.Append("HD_ForwardBase_MortarAmmoCharges".Translate(HelodForwardBaseServiceUtility.FormatSthalerValue(mortarUsageCost)).ToString());
            }

            return builder.ToString().TrimEndNewlines();
        }

        private float PeriodUsageCost()
        {
            float cost = mortarUsageCost;
            if (usageServices == null || usageCounts == null)
            {
                return cost;
            }

            for (int i = 0; i < usageServices.Count && i < usageCounts.Count; i++)
            {
                if (!IsAmmunitionSupport(usageServices[i]))
                {
                    cost += usageCounts[i] * HelodForwardBaseServiceUtility.ServiceUseCost(usageServices[i]) * EffectiveCostMultiplier;
                }
            }

            return cost;
        }

        private bool TrySettleUsagePeriod()
        {
            if (paymentDefaultProcessed) return false;
            if (!UsesPeriodSettlement)
            {
                return true;
            }

            string failReason;
            if (!TryCollectPeriodPayment(null, out failReason))
            {
                HandlePaymentFailure();
                return false;
            }

            return true;
        }

        private void CheckContractEnd()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (contractStartTick <= 0 || contractDurationDays <= 0 || now < ContractEndTick)
            {
                return;
            }

            if (!TrySettleUsagePeriod())
            {
                return;
            }

            AwardContractCompletionGoodwill();
            Messages.Message("HD_ForwardBase_ContractCompleted".Translate(), this, MessageTypeDefOf.PositiveEvent);
            BeginWithdrawal();
        }

        private bool TryCollectPeriodPayment(Map preferredMap, out string failReason)
        {
            failReason = null;
            int moneyNeeded = Mathf.CeilToInt(PeriodUsageCost());
            ThingDef moneyDef = DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");
            if (moneyNeeded <= 0)
            {
                return true;
            }

            if (moneyDef == null)
            {
                failReason = "HD_ForwardBase_PeriodPaymentFailed".Translate(moneyNeeded).ToString();
                return false;
            }

            if (CountAvailableThing(preferredMap, moneyDef) < moneyNeeded)
            {
                failReason = "HD_ForwardBase_PeriodPaymentFailed".Translate(moneyNeeded).ToString();
                return false;
            }

            if (!ConsumeAvailableThing(preferredMap, moneyDef, moneyNeeded))
            {
                failReason = "HD_ForwardBase_PeriodPaymentFailed".Translate(moneyNeeded).ToString();
                return false;
            }
            Economy.GameComponent_FinancialGoodwill.Current?.RecordServicePayment(Faction, moneyNeeded);
            Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(
                TelegraphCompanies.ForwardBaseCompany(Faction?.def?.defName), moneyNeeded);
            return true;
        }

        private void AwardContractCompletionGoodwill()
        {
            if (Faction != null && Faction != Faction.OfPlayer)
            {
                Faction.TryAffectGoodwillWith(Faction.OfPlayer, IsLowBase ? LowContractCompletionGoodwillBonus : ContractCompleteGoodwillBonus);
            }
        }

        private void BeginWithdrawal()
        {
            if (Destroyed) return;
            WorldObjectDef withdrawalDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("HD_ForwardBaseWithdrawal");
            if (withdrawalDef == null)
            {
                Destroy();
                return;
            }

            int targetTile = Tile;
            Faction targetFaction = Faction;
            string info = contractInfo;
            Destroy();

            HelodForwardBaseWithdrawal withdrawal = WorldObjectMaker.MakeWorldObject(withdrawalDef) as HelodForwardBaseWithdrawal;
            if (withdrawal == null)
            {
                return;
            }

            withdrawal.Tile = targetTile;
            withdrawal.SetFaction(targetFaction);
            withdrawal.StartWithdrawal(WithdrawalTicks, info);
            Find.WorldObjects.Add(withdrawal);
        }

        internal static int CountAvailableThing(Map preferredMap, ThingDef def)
        {
            int count = CountThing(preferredMap, def);
            if (Find.Maps == null)
            {
                return count;
            }

            for (int i = 0; i < Find.Maps.Count; i++)
            {
                Map map = Find.Maps[i];
                if (map == preferredMap || !map.IsPlayerHome)
                {
                    continue;
                }

                count += CountThing(map, def);
            }

            return count;
        }

        internal static bool ConsumeAvailableThing(Map preferredMap, ThingDef def, int count)
        {
            int remaining = count;
            remaining -= ConsumeThing(preferredMap, def, remaining);
            if (remaining <= 0 || Find.Maps == null)
            {
                return remaining <= 0;
            }

            for (int i = 0; i < Find.Maps.Count && remaining > 0; i++)
            {
                Map map = Find.Maps[i];
                if (map == preferredMap || !map.IsPlayerHome)
                {
                    continue;
                }

                remaining -= ConsumeThing(map, def, remaining);
            }

            return remaining <= 0;
        }

        private static int CountThing(Map map, ThingDef def)
        {
            if (map == null || def == null)
            {
                return 0;
            }

            int count = 0;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (!thing.Destroyed && !thing.Position.Fogged(map))
                {
                    count += thing.stackCount;
                }
            }

            return count;
        }

        private static int ConsumeThing(Map map, ThingDef def, int count)
        {
            if (map == null || def == null || count <= 0)
            {
                return 0;
            }

            int consumed = 0;
            List<Thing> things = new List<Thing>(map.listerThings.ThingsOfDef(def));
            for (int i = 0; i < things.Count && consumed < count; i++)
            {
                Thing thing = things[i];
                if (thing.Destroyed || thing.Position.Fogged(map))
                {
                    continue;
                }

                int taken = Mathf.Min(count - consumed, thing.stackCount);
                consumed += taken;
                if (taken >= thing.stackCount)
                {
                    thing.Destroy(DestroyMode.Vanish);
                }
                else
                {
                    thing.stackCount -= taken;
                }
            }

            return consumed;
        }

        private void NormalizeUsageLists()
        {
            if (usageServices == null)
            {
                usageServices = new List<HelodForwardBaseService>();
            }
            if (usageCounts == null)
            {
                usageCounts = new List<int>();
            }
            if (totalUsageCounts == null)
            {
                totalUsageCounts = new List<int>();
            }

            while (usageCounts.Count < usageServices.Count)
            {
                usageCounts.Add(0);
            }
            while (totalUsageCounts.Count < usageServices.Count)
            {
                totalUsageCounts.Add(0);
            }
            while (usageCounts.Count > usageServices.Count)
            {
                usageCounts.RemoveAt(usageCounts.Count - 1);
            }
            while (totalUsageCounts.Count > usageServices.Count)
            {
                totalUsageCounts.RemoveAt(totalUsageCounts.Count - 1);
            }
        }

        internal static string ServiceLabel(HelodForwardBaseService service)
        {
            return ("HD_TelegraphTable_ForwardBase_Service_" + service).Translate().ToString();
        }

        private static bool IsAmmunitionSupport(HelodForwardBaseService service)
            => HelodForwardBaseServiceUtility.IsAmmunitionSupport(service);

        private void TickW48Order()
        {
            if (!w48OrderPending)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (now > w48AuthorizationExpiryTick)
            {
                ClearW48Order();
                Messages.Message("HD_W48_AuthorizationExpired".Translate(), this, MessageTypeDefOf.NegativeEvent);
                return;
            }

            if (!w48ReadyNotified && now >= w48DeliveryTick)
            {
                w48ReadyNotified = true;
                Messages.Message(
                    "HD_W48_ReadyAlarm".Translate(W48AuthorizationHours),
                    this,
                    MessageTypeDefOf.NeutralEvent);
                Find.LetterStack.ReceiveLetter(
                    "HD_W48_ReadyLetterLabel".Translate(),
                    "HD_W48_ReadyLetterText".Translate(W48AuthorizationHours),
                    LetterDefOf.NeutralEvent,
                    this);
            }
        }

        private void ClearW48Order()
        {
            w48OrderPending = false;
            w48ReadyNotified = false;
            w48TargetMapId = -1;
            w48TargetCell = IntVec3.Invalid;
            w48DeliveryTick = 0;
            w48AuthorizationExpiryTick = 0;
        }

        private string UsageUnitLabel(HelodForwardBaseService service)
        {
            if (IsAmmunitionSupport(service) || ShouldRecordServiceUseOnExecution(service))
            {
                return "HD_ForwardBase_ServiceUsageUnit_Shot".Translate().ToString();
            }

            return "HD_ForwardBase_ServiceUsageUnit_Call".Translate().ToString();
        }
    }

    public class HelodForwardBaseWithdrawal : WorldObject
    {
        private int withdrawTick;
        private string contractInfo;

        public void StartWithdrawal(int durationTicks, string info)
        {
            withdrawTick = Find.TickManager.TicksGame + durationTicks;
            contractInfo = info;
        }

        protected override void Tick()
        {
            base.Tick();
            if (withdrawTick > 0 && Find.TickManager.TicksGame >= withdrawTick)
            {
                Messages.Message("HD_ForwardBase_WithdrawalCompleted".Translate(), this, MessageTypeDefOf.NeutralEvent);
                Destroy();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref withdrawTick, "withdrawTick", 0);
            Scribe_Values.Look(ref contractInfo, "contractInfo");
        }

        public override string GetInspectString()
        {
            string inspect = base.GetInspectString();
            if (withdrawTick > Find.TickManager.TicksGame)
            {
                string timeLeft = (withdrawTick - Find.TickManager.TicksGame).ToStringTicksToPeriod();
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += "HD_ForwardBase_WithdrawalTimeLeft".Translate(timeLeft);
            }

            if (!contractInfo.NullOrEmpty())
            {
                if (!inspect.NullOrEmpty())
                {
                    inspect += "\n";
                }

                inspect += contractInfo;
            }

            return inspect;
        }
    }
}
