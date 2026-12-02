using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace
{
    public sealed class CrowsWeaponDef : Def
    {
        public ThingDef gunDef;
        public List<ThingDefCountClass> costList = new List<ThingDefCountClass>();
        public float workToInstall = 1800f;
        public float weaponMass;
        public int fuelCapacity = 100;
        public string frameTexPath, barrelTexPath, bodyTexPath, feedTexPath, iconTexPath;
        public bool barrelRecoil;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (gunDef == null) yield return "CROWS weapon requires gunDef";
            if (costList.Count == 0 || costList.Any(c => c.thingDef == null || c.count <= 0)) yield return "CROWS weapon requires positive material costs";
            if (workToInstall <= 0 || fuelCapacity <= 0) yield return "CROWS weapon requires positive work and ammunition capacity";
            if (weaponMass <= 0) yield return "CROWS weapon requires a positive unloaded weapon mass";
            if (new[] { frameTexPath, barrelTexPath, bodyTexPath, feedTexPath, iconTexPath }.Any(string.IsNullOrEmpty)) yield return "CROWS weapon requires all graphic layers";
        }
    }

    /// <summary>
    /// A CROWS II station: a turret building that carries a <see cref="CrowsWeaponMount"/>, is linked to one
    /// <see cref="Building_CrowsComputer"/> and fires only while an operator sits at that computer.
    /// <see cref="Building_CrowsComputer"/>, the installation jobs, the art comp and map generation use this
    /// interface, so another turret class can be a station without deriving from <see cref="Building_Crows"/>.
    /// The implementing class must be a <see cref="Building"/>.
    /// </summary>
    public interface ICrowsStation : IThingHolder
    {
        CrowsWeaponMount Mount { get; }
        /// <summary>Set only by <see cref="Building_CrowsComputer"/> when it links or unlinks.</summary>
        Building_CrowsComputer Computer { get; set; }
        TurretTop CrowsTop { get; }
        /// <summary>Linked, operated, powered and armed; ammunition is the turret's own concern.</summary>
        bool CanFireNow { get; }
        void StopRemoteFire();
        /// <summary>Replaces the internal gun with <paramref name="newGun"/> and destroys the old one.</summary>
        void FitGun(Thing newGun);
        /// <summary>Called after <see cref="FitGun"/>, once <see cref="CrowsWeaponMount.InstalledWeapon"/> is set.</summary>
        void NotifyWeaponInstalled();
        /// <summary>Fills the ammunition feed at once (stations generated with a map).</summary>
        void FillAmmunition();
    }

    /// <summary>
    /// The weapon fitted to a CROWS II station and the pending installation: the selected weapon, the delivered
    /// materials and the construction work. The station owns the gun itself (<see cref="ICrowsStation.FitGun"/>).
    /// </summary>
    public sealed class CrowsWeaponMount
    {
        private readonly ICrowsStation station;
        private CrowsWeaponDef installedWeapon, requestedWeapon;
        private ThingOwner<Thing> mountingMaterials;
        private float mountingWork;

        public CrowsWeaponMount(ICrowsStation station) { this.station = station; }

        private Building Building => (Building)station;
        public CrowsWeaponDef InstalledWeapon => installedWeapon;
        public CrowsWeaponDef RequestedWeapon => requestedWeapon;
        public bool HasWeapon => installedWeapon != null;
        public bool InstallationPending => requestedWeapon != null && !HasWeapon;
        public float InstallationProgress => requestedWeapon == null ? 0f : Math.Clamp(mountingWork / requestedWeapon.workToInstall, 0f, 1f);
        public ThingOwner<Thing> MountingMaterials => mountingMaterials ?? (mountingMaterials = new ThingOwner<Thing>(station));

        public int MissingMaterial(ThingDef material) => !InstallationPending ? 0 : Math.Max(0,
            requestedWeapon.costList.Where(c => c.thingDef == material).Sum(c => c.count) - MountingMaterials.TotalStackCountOfDef(material));
        public bool MaterialsReady => InstallationPending && requestedWeapon.costList.All(c => MissingMaterial(c.thingDef) == 0);

        public bool RequestWeapon(CrowsWeaponDef weapon)
        {
            if (!Building.Spawned || Building.Faction != Faction.OfPlayer || HasWeapon || weapon == null || weapon == requestedWeapon) return false;
            if (!CancelWeaponInstallation()) return false;
            requestedWeapon = weapon;
            station.StopRemoteFire();
            return true;
        }

        public bool CancelWeaponInstallation()
        {
            // Stored materials stay physical items. Never erase them if a map
            // placement fails; the pending operation can be resumed or cancelled.
            if (MountingMaterials.Count > 0 && (!Building.Spawned
                || !MountingMaterials.TryDropAll(Building.Position, Building.Map, ThingPlaceMode.Near))) return false;
            requestedWeapon = null;
            mountingWork = 0f;
            return true;
        }

        public int AcceptMountingMaterial(ThingOwner source, Thing material, int count)
        {
            int accepted = Math.Min(count, Math.Min(material.stackCount, MissingMaterial(material.def)));
            return accepted <= 0 ? 0 : source.TryTransferToContainer(material, MountingMaterials, accepted);
        }

        public bool AddMountingWork(float amount)
        {
            if (!MaterialsReady || amount <= 0f) return false;
            mountingWork = Math.Min(requestedWeapon.workToInstall, mountingWork + amount);
            if (mountingWork < requestedWeapon.workToInstall) return false;
            FinishInstallation();
            return true;
        }

        /// <summary>
        /// Fits <paramref name="weapon"/> at once, without materials or work. For stations other factions already
        /// have when a map is generated (the HIGH contact radio station); the player's stations go through
        /// <see cref="RequestWeapon"/>.
        /// </summary>
        public void InstallWeaponNow(CrowsWeaponDef weapon)
        {
            if (!Building.Spawned || HasWeapon || weapon == null || !CancelWeaponInstallation()) return;
            requestedWeapon = weapon;
            FinishInstallation();
        }

        private void FinishInstallation()
        {
            station.StopRemoteFire();
            // Make the selected gun first; no construction materials are lost
            // if its definition cannot be instantiated.
            station.FitGun(ThingMaker.MakeThing(requestedWeapon.gunDef));
            installedWeapon = requestedWeapon;
            requestedWeapon = null;
            mountingWork = 0f;
            MountingMaterials.ClearAndDestroyContents();
            station.NotifyWeaponInstalled();
        }

        public void ExposeData()
        {
            Scribe_Defs.Look(ref installedWeapon, "installedCrowsWeapon");
            Scribe_Defs.Look(ref requestedWeapon, "requestedCrowsWeapon");
            Scribe_Values.Look(ref mountingWork, "crowsMountingWork", 0f);
            Scribe_Deep.Look(ref mountingMaterials, "crowsMountingMaterials", station);
        }

        public IEnumerable<Gizmo> Gizmos()
        {
            if (HasWeapon) yield break;
            yield return new Command_Action
            {
                defaultLabel = "HD_Crows_SelectWeapon".Translate(),
                defaultDesc = "HD_Crows_SelectWeaponDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get(requestedWeapon?.iconTexPath ?? "UI/Commands/BuildCopy"),
                action = () => Find.WindowStack.Add(new FloatMenu(DefDatabase<CrowsWeaponDef>.AllDefsListForReading
                    .Select(weapon => new FloatMenuOption(weapon.LabelCap + " — " + CostLabel(weapon), () => RequestWeapon(weapon))).ToList()))
            };
            if (InstallationPending) yield return new Command_Action
            {
                defaultLabel = "HD_Crows_CancelInstall".Translate(),
                defaultDesc = "HD_Crows_CancelInstallDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Cancel"),
                action = () => CancelWeaponInstallation()
            };
        }

        private static string CostLabel(CrowsWeaponDef weapon) => string.Join(", ", weapon.costList.Select(c => c.thingDef.LabelCap + " ×" + c.count));

        public string InspectString()
        {
            if (HasWeapon) return "HD_Crows_InstalledWeapon".Translate(installedWeapon.LabelCap);
            if (!InstallationPending) return "HD_Crows_NoWeapon".Translate();
            string needs = string.Join(", ", requestedWeapon.costList.Where(c => MissingMaterial(c.thingDef) > 0)
                .Select(c => c.thingDef.LabelCap + " ×" + MissingMaterial(c.thingDef)));
            return "HD_Crows_Installing".Translate(requestedWeapon.LabelCap, InstallationProgress.ToStringPercent())
                + (needs.Length == 0 ? "" : "\n" + "HD_Crows_MissingMaterials".Translate(needs).ToString());
        }

        /// <summary>Inspect lines shared by every station class: weapon state, then the computer link.</summary>
        public string StationInspectString() => InspectString() + "\n"
            + (station.Computer?.Connected == true ? "HD_Crows_Linked".Translate(station.Computer.LabelShort) + "\n"
                + (station.Computer.Operator != null ? "HD_Crows_Ready".Translate() : "HD_Crows_Unmanned".Translate())
                : "HD_Crows_Unlinked".Translate());

        /// <summary>Weapon, link and disconnect commands shared by every station class (player stations only).</summary>
        public IEnumerable<Gizmo> StationGizmos()
        {
            if (Building.Faction != Faction.OfPlayer) yield break;
            foreach (Gizmo gizmo in Gizmos()) yield return gizmo;
            yield return CrowsControlUtility.LinkCommand(Building);
            if (station.Computer != null) yield return CrowsControlUtility.DisconnectCommand(() => station.Computer?.Disconnect());
        }

        /// <summary>Despawn, capture or faction change: return materials and drop the link.</summary>
        public void Release()
        {
            CancelWeaponInstallation();
            station.Computer?.Disconnect();
        }
    }

    public sealed partial class Building_Crows : IThingHolder
    {
        private CrowsWeaponMount mount;
        public CrowsWeaponMount Mount => mount ?? (mount = new CrowsWeaponMount(this));
        public CrowsWeaponDef InstalledWeapon => Mount.InstalledWeapon;
        public CrowsWeaponDef RequestedWeapon => Mount.RequestedWeapon;
        public bool HasWeapon => Mount.HasWeapon;
        public bool InstallationPending => Mount.InstallationPending;
        public float InstallationProgress => Mount.InstallationProgress;
        public ThingOwner<Thing> MountingMaterials => Mount.MountingMaterials;
        public ThingOwner GetDirectlyHeldThings() => MountingMaterials;
        public void GetChildHolders(List<IThingHolder> outChildren) => ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, MountingMaterials);
        public int MissingMaterial(ThingDef material) => Mount.MissingMaterial(material);
        public bool MaterialsReady => Mount.MaterialsReady;
        public bool RequestWeapon(CrowsWeaponDef weapon) => Mount.RequestWeapon(weapon);
        public bool CancelWeaponInstallation() => Mount.CancelWeaponInstallation();
        public int AcceptMountingMaterial(ThingOwner source, Thing material, int count) => Mount.AcceptMountingMaterial(source, material, count);
        public bool AddMountingWork(float amount) => Mount.AddMountingWork(amount);
        public void InstallWeaponNow(CrowsWeaponDef weapon) => Mount.InstallWeaponNow(weapon);

        public void FitGun(Thing newGun)
        {
            Thing oldGun = gun;
            gun = newGun;
            foreach (Verb verb in GunCompEq.AllVerbs) { verb.caster = this; verb.castCompleteCallback = BurstComplete; }
            oldGun?.Destroy();
            burstCooldownTicksLeft = 0;
        }

        public void NotifyWeaponInstalled()
        {
            GetComp<CompCrowsAmmo>()?.ConfigureWeapon();
            GetComp<CompCrowsGraphic>()?.NotifyWeaponChanged();
        }

        public void FillAmmunition()
        {
            if (GetComp<CompCrowsAmmo>() is { } ammo) ammo.Refuel(ammo.Props.fuelCapacity);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad = false)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            GetComp<CompCrowsAmmo>()?.ConfigureWeapon();
        }
    }

    public sealed class CompProperties_CrowsAmmo : CompProperties_Refuelable
    {
        public CompProperties_CrowsAmmo() { compClass = typeof(CompCrowsAmmo); }
        public CompProperties_CrowsAmmo Copy() => (CompProperties_CrowsAmmo)MemberwiseClone();
    }

    public sealed class CompCrowsAmmo : CompRefuelable
    {
        public override float GetStatOffset(StatDef stat) => base.GetStatOffset(stat)
            + (stat == StatDefOf.Mass ? (parent as Building_Crows)?.InstalledWeapon?.weaponMass ?? 0f : 0f);

        public override void Initialize(CompProperties properties)
        {
            // Refuelable props normally belong to the shared ThingDef. Every
            // station needs its own filter/capacity when a different gun is fitted.
            var own = ((CompProperties_CrowsAmmo)properties).Copy();
            own.fuelFilter = new ThingFilter();
            base.Initialize(own);
        }
        public void ConfigureWeapon()
        {
            var weapon = (parent as Building_Crows)?.InstalledWeapon;
            Props.fuelFilter.SetDisallowAll();
            Props.fuelCapacity = weapon?.fuelCapacity ?? 100;
            if (weapon != null) Props.fuelFilter.SetAllow(ThingDefOf.Steel, true);
        }
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if ((parent as Building_Crows)?.HasWeapon != true) yield break;
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
        }
        public override string CompInspectStringExtra() => (parent as Building_Crows)?.HasWeapon == true ? base.CompInspectStringExtra() : null;
    }
}
