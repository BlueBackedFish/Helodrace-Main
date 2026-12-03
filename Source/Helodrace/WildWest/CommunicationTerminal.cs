using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace
{
    public class CompProperties_TelegraphTable : CompProperties
    {
        public bool wireless;
        // Vesenica intranet computer: powered like the radio, but reaches only Vesenica companies.
        public bool intranet;

        public CompProperties_TelegraphTable()
        {
            compClass = typeof(CompTelegraphTable);
        }
    }

    public class CompTelegraphTable : ThingComp
    {
        private const string UseJobDefName = "HD_UseTelegraphTable";
        private SupportRequest lastSupportRequest;

        private CompRefuelable Refuelable => parent.TryGetComp<CompRefuelable>();

        public bool IsIntranet => ((CompProperties_TelegraphTable)props).intranet;
        // Radio and intranet run on power instead of primary cells and a wired installation.
        public bool IsWireless => ((CompProperties_TelegraphTable)props).wireless || IsIntranet;
        public int StoredPrimaryCells => Mathf.FloorToInt(Refuelable?.Fuel ?? 0f);
        public MapComponent_TelegraphNetwork Network => parent.Map?.GetComponent<MapComponent_TelegraphNetwork>();
        public Faction Provider => IsIntranet ? HighProvider : IsWireless
            ? Find.FactionManager.AllFactionsVisibleInViewOrder.FirstOrDefault(f => !f.defeated
                && TelegraphNetworkRules.IsProvider(f.def?.defName))
            : Network?.Provider;

        // Vesenica, once intranet access is open. The radio reaches it as well as the intranet.
        public Faction HighProvider => IsWireless && GameComponent_HighContact.Instance?.IntranetAccess == true
            ? GameComponent_HighContact.HighFaction : null;

        // The faction shown first on the status line.
        public Faction PrimaryProvider => Provider ?? HighProvider;

        public bool Serves(Faction faction) => faction != null && (faction == Provider || faction == HighProvider);

        public bool HasTransmissionCapacity(int count = 1) => IsWireless || StoredPrimaryCells >= count;
        public string TransmissionCostLabel => (IsWireless ? "HD_Radio_TransmissionCost" : "HD_Company_TransmissionCost").Translate();

        private bool PoweredNow => parent.Spawned && parent.Faction == Faction.OfPlayer
            && parent.TryGetComp<CompPowerTrader>()?.PowerOn == true
            && !parent.Map.gameConditionManager.ElectricityDisabled(parent.Map);

        public string ConnectionFailure
        {
            get
            {
                if (IsIntranet)
                {
                    if (!PoweredNow) return "HD_Intranet_NoPower".Translate();
                    if (GameComponent_HighContact.Instance?.IntranetAccess != true) return "HD_Intranet_NoAccess".Translate();
                    return HighProvider == null ? "HD_Intranet_NoProvider".Translate().ToString() : null;
                }
                if (IsWireless)
                {
                    if (!PoweredNow) return "HD_Radio_NoPower".Translate();
                    return PrimaryProvider == null ? "HD_Radio_NoCompanyFrequency".Translate().ToString() : null;
                }
                if (!parent.Spawned || parent.Faction != Faction.OfPlayer || Network == null)
                    return "HD_Telegraph_Status_ProviderUnavailable".Translate();
                TelegraphConnectionStatus status = Network.Status(HasTransmissionCapacity());
                return status == TelegraphConnectionStatus.Online ? null : Network.StatusText(status);
            }
        }

        public string TransmissionFailure(Faction target, bool allowHostileTrade = false)
        {
            string reason = ConnectionFailure;
            if (reason != null) return reason;
            if (!allowHostileTrade && target?.HostileTo(Faction.OfPlayer) == true)
                return "HD_Company_HostileServiceUnavailable".Translate();
            return !Serves(target) ? (IsIntranet ? "HD_Intranet_WrongProvider" : IsWireless ? "HD_Radio_WrongProvider" : "HD_Telegraph_WrongProvider").Translate().ToString() : null;
        }

        public void RememberSupportRequest(SupportRequest request) => lastSupportRequest = request;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref lastSupportRequest, "lastSupportRequest");
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            foreach (Gizmo gizmo in SupportRadioMenu.Gizmos(new SupportRadioSource(this),
                parent.def.uiIcon, lastSupportRequest, RememberSupportRequest))
            {
                yield return gizmo;
            }
        }

        public override string CompInspectStringExtra()
        {
            return ConnectionFailure ?? (IsIntranet ? "HD_Intranet_Online" : IsWireless ? "HD_Radio_Online" : "HD_Telegraph_Status_Online").Translate().ToString();
        }

        public bool TryTransmit()
        {
            if (IsWireless) return ConnectionFailure == null;
            CompRefuelable refuelable = Refuelable;
            if (ConnectionFailure != null || refuelable == null || refuelable.Fuel < 1f)
            {
                return false;
            }

            refuelable.ConsumeFuel(1f);
            return true;
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (selPawn == null || selPawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            string label = (IsIntranet ? "HD_Intranet_Use" : IsWireless ? "HD_Radio_Use" : "HD_TelegraphTable_Use_Label").Translate(parent.LabelShort);
            if (IsWireless ? ConnectionFailure != null
                : Network?.InstallationRequested != true || Network.Status() == TelegraphConnectionStatus.Installing)
            {
                yield return new FloatMenuOption(label + ": " + ConnectionFailure, null);
                yield break;
            }
            if (!selPawn.CanReach(parent, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                yield break;
            }

            if (!selPawn.CanReserve(parent))
            {
                yield return new FloatMenuOption(label + ": " + "Reserved".Translate(), null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(UseJobDefName);
                if (jobDef == null)
                {
                    Log.ErrorOnce("Helodrace: HD_UseTelegraphTable JobDef is missing.", 72851041);
                    return;
                }

                Job job = JobMaker.MakeJob(jobDef, parent);
                selPawn.jobs.TryTakeOrderedJob(job);
            });
        }
    }

}
