using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;

namespace Helodrace
{
    /// <summary>
    /// Magazine of a fixed-configuration personal firearm: rounds held and the time to reload it.
    /// Tree- and graph-modding rifles take the capacity from their installed magazine part instead.
    /// Combat Extended integrations may read the same values for their own magazines.
    /// </summary>
    public sealed class PersonalMagazineExtension : DefModExtension
    {
        public int capacity;
        public float reloadSeconds = 3f;
        /// <summary>Rounds go in one by one (tube, loading gate, cylinder); <see cref="reloadSeconds"/> is the time from empty.</summary>
        public bool loadOneAtATime;
        /// <summary>A revolver: its reload time follows <see cref="RevolverReloadTraitExtension"/> of the shooter's traits.</summary>
        public bool revolver;

        // Handling while reloading is tracked (see PersonalReloadBalance). The stock stats fold part of the
        // reload into the cooldown, so with a real reload the cooldown shrinks to the time the action itself needs.
        /// <summary>Seconds to work the action (bolt, lever, pump, hammer) after a shot or burst. Negative keeps the stock cooldown.</summary>
        public float cycleSeconds = -1f;
        /// <summary>The same in sharpshooter mode. Fanning and double taps leave almost none. Negative uses <see cref="cycleSeconds"/>.</summary>
        public float altCycleSeconds = -1f;
        /// <summary>Multiplier on the aiming time (warmup) of every firing verb; carries the balance the cooldown used to.</summary>
        public float warmupFactor = 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (capacity < 1) yield return "personal magazine capacity must be positive";
            if (reloadSeconds <= 0f) yield return "personal magazine reloadSeconds must be positive";
            if (warmupFactor <= 0f) yield return "personal magazine warmupFactor must be positive";
        }
    }

    /// <summary>
    /// On a trait: with personal reloading on the holder reloads revolvers in <see cref="reloadTimeFactor"/> of the
    /// time; with it off the holder's ranged cooldown is multiplied by <see cref="cooldownFactorWithoutReload"/>.
    /// </summary>
    public sealed class RevolverReloadTraitExtension : DefModExtension
    {
        public float reloadTimeFactor = 1f;
        public float cooldownFactorWithoutReload = 1f;
        /// <summary>With reloading off, the holder's fanning-mode (HD_SharpshooterMode_Fanning) recovery is multiplied by this.</summary>
        public float fanningCooldownFactorWithoutReload = 1f;
        /// <summary>Cells added to the range of the holder's pistol sharpshooter mode, whatever the reload setting.</summary>
        public float pistolModeRangeBonus;

        /// <summary>Product of the holder's trait reload-time factors (1 without such a trait).</summary>
        public static float ReloadTimeFactor(Pawn pawn)
        {
            List<Trait> traits = pawn?.story?.traits?.allTraits;
            float factor = 1f;
            if (traits == null) return factor;
            for (int i = 0; i < traits.Count; i++)
                factor *= traits[i].def.GetModExtension<RevolverReloadTraitExtension>()?.reloadTimeFactor ?? 1f;
            return factor;
        }

        public static float PistolModeRangeBonus(Pawn pawn)
        {
            List<Trait> traits = pawn?.story?.traits?.allTraits;
            float bonus = 0f;
            if (traits == null) return bonus;
            for (int i = 0; i < traits.Count; i++)
                bonus += traits[i].def.GetModExtension<RevolverReloadTraitExtension>()?.pistolModeRangeBonus ?? 0f;
            return bonus;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (reloadTimeFactor <= 0f || cooldownFactorWithoutReload <= 0f || fanningCooldownFactorWithoutReload <= 0f) yield return "trait factors must be positive";
        }
    }

    public sealed class CompProperties_PersonalMagazine : CompProperties
    {
        public CompProperties_PersonalMagazine() => compClass = typeof(CompPersonalMagazine);
    }

    /// <summary>
    /// Rounds left in a personal firearm and the order of a mixed magazine. No ammunition item is used:
    /// a reload only takes time. Reloading is the experimental setting <see cref="PersonalReload.Enabled"/>;
    /// mixed magazines work without it. Both stand down while an integration owns ammunition (Combat Extended).
    /// </summary>
    public sealed class CompPersonalMagazine : ThingComp, IMixedAmmoHolder
    {
        private int rounds = -1;
        private int fired;
        private List<ThingDef> mixed;
        // Reloading is a clock on the weapon, not a job: the holder keeps moving.
        private int reloadLeft = -1;
        private int reloadStartRounds;
        private bool reloadInterruptible;

        private PersonalMagazineExtension Extension => parent.def.GetModExtension<PersonalMagazineExtension>();
        private CompGraphModularWeapon Graph => parent.TryGetComp<CompGraphModularWeapon>();
        private CompModularWeaponNode TreeRoot
        {
            get
            {
                CompModularWeaponNode node = parent.TryGetComp<CompModularWeaponNode>();
                return node?.Props.isAssemblyRoot == true ? node : null;
            }
        }

        public Pawn Holder => (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;

        public int Capacity
        {
            get
            {
                CompGraphModularWeapon graph = Graph;
                if (graph != null) return graph.Performance?.Capacity ?? 0;
                CompModularWeaponNode root = TreeRoot;
                if (root != null) return root.MagazineCapacity;
                return Extension?.capacity ?? 0;
            }
        }

        public float ReloadSeconds
        {
            get
            {
                PersonalMagazineExtension extension = Extension;
                if (extension != null) return extension.reloadSeconds;
                int capacity = Capacity;
                // Modular rifles: box magazines change quickly, belts need the cover opened and the belt laid.
                return capacity >= 50 ? 7f : capacity <= 17 ? 2f : 2.5f;
            }
        }

        /// <summary>Cooldown after a shot or burst while reloading is tracked, or null to keep the weapon's own value.</summary>
        public float? TrackedCooldownSeconds(bool sharpshooterMode)
        {
            PersonalMagazineExtension extension = Extension;
            if (!UsesReload || extension == null || extension.cycleSeconds < 0f) return null;
            return sharpshooterMode && extension.altCycleSeconds >= 0f ? extension.altCycleSeconds : extension.cycleSeconds;
        }

        public float TrackedWarmupFactor => UsesReload ? Extension?.warmupFactor ?? 1f : 1f;

        /// <summary>Fanning-mode recovery factor of the holder's traits while reloading is not tracked (the gunslinger's bonus).</summary>
        public static float FanningCooldownFactor(Pawn pawn)
        {
            List<Trait> traits = pawn?.story?.traits?.allTraits;
            float factor = 1f;
            if (traits == null || PersonalReload.Enabled || PersonalReload.ExternalAmmunitionOwner) return factor;
            for (int i = 0; i < traits.Count; i++)
                factor *= traits[i].def.GetModExtension<RevolverReloadTraitExtension>()?.fanningCooldownFactorWithoutReload ?? 1f;
            return factor;
        }

        /// <summary>Reload time from empty for the current holder, with their revolver-reloading traits applied.</summary>
        public float HolderReloadSeconds
        {
            get
            {
                float seconds = ReloadSeconds;
                if (Extension?.revolver != true) return seconds;
                List<Trait> traits = Holder?.story?.traits?.allTraits;
                if (traits == null) return seconds;
                for (int i = 0; i < traits.Count; i++)
                {
                    RevolverReloadTraitExtension trait = traits[i].def.GetModExtension<RevolverReloadTraitExtension>();
                    if (trait != null) seconds *= trait.reloadTimeFactor;
                }
                return seconds;
            }
        }

        public bool UsesReload => PersonalReload.Enabled && Capacity > 0;
        public int Rounds => !UsesReload ? Capacity : rounds < 0 ? Capacity : Math.Min(rounds, Capacity);
        public bool Empty => UsesReload && Rounds <= 0;
        public bool Full => !UsesReload || Rounds >= Capacity;

        public bool LoadsOneAtATime => Extension?.loadOneAtATime == true && Capacity > 1;
        public bool Reloading => reloadLeft >= 0;
        /// <summary>Rounds that were in the weapon when the current reload started.</summary>
        public int ReloadStartRounds => reloadStartRounds;

        /// <summary>Ticks to load the next round, or to load the whole magazine.</summary>
        private int StepTicks => Math.Max(1, LoadsOneAtATime
            ? (HolderReloadSeconds / Capacity).SecondsToTicks() : HolderReloadSeconds.SecondsToTicks());

        public float ReloadProgress
        {
            get
            {
                if (!Reloading) return 0f;
                float step = 1f - Math.Min(reloadLeft, StepTicks) / (float)StepTicks;
                return LoadsOneAtATime ? Math.Min(1f, (Rounds + step) / Capacity) : step;
            }
        }

        /// <summary>The weapon cannot start a shot: it is mid-reload, unless a one-at-a-time load may be cut short.</summary>
        public bool BlocksFiring => Reloading && !(reloadInterruptible && LoadsOneAtATime && Rounds > 0);

        public void StartReload(bool interruptible, bool restart)
        {
            if (!UsesReload || Reloading || (Full && !restart)) return;
            if (restart && LoadsOneAtATime) { rounds = 0; SyncGraphMagazine(); }
            reloadInterruptible = interruptible;
            reloadStartRounds = Rounds;
            reloadLeft = StepTicks;
        }

        public void CancelReload() { reloadLeft = -1; reloadInterruptible = false; }

        /// <summary>Called every tick by the holder's equipment tracker (weapons themselves are not ticked).</summary>
        public void TickReload()
        {
            if (reloadLeft < 0) return;
            Pawn pawn = Holder;
            if (!UsesReload || pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.equipment?.Primary != parent)
            {
                CancelReload();
                return;
            }
            if (--reloadLeft > 0) return;
            if (LoadsOneAtATime && Rounds + 1 < Capacity)
            {
                rounds = Rounds + 1;
                SyncGraphMagazine();
                reloadLeft = StepTicks;
                return;
            }
            CancelReload();
            Refill();
        }

        public void NotifyShotFired()
        {
            // Firing from a one-at-a-time load stops the loading.
            if (Reloading && reloadInterruptible) CancelReload();
            fired++;
            if (UsesReload) rounds = Math.Max(0, Rounds - 1);
            SyncGraphMagazine();
        }

        public void Refill()
        {
            rounds = Capacity;
            // A magazine is loaded from the start of its pattern.
            fired = 0;
            SyncGraphMagazine();
        }

        private void SyncGraphMagazine()
        {
            CompGraphModularWeapon graph = Graph;
            if (graph != null) graph.MagazineRounds = UsesReload ? Rounds : (int?)null;
        }

        // ---- Mixed magazine ----

        public bool MixedAvailable => !PersonalReload.ExternalAmmunitionOwner && Options.Count >= 2;

        /// <summary>Round to fire next when a mixed order is set and still fits the loaded calibre, else null.</summary>
        public ThingDef MixedProjectile
        {
            get
            {
                if (mixed.NullOrEmpty() || PersonalReload.ExternalAmmunitionOwner) return null;
                IReadOnlyList<MixedRoundOption> options = Options;
                for (int i = 0; i < mixed.Count; i++)
                    if (options.Option(mixed[i]) == null) return null;
                return MixedAmmoUtility.At(mixed, fired);
            }
        }

        /// <summary>Round <paramref name="ahead"/> places after the next one in the mixed order (0 = next).</summary>
        public ThingDef ProjectileAt(int ahead) => MixedAmmoUtility.At(mixed, fired + ahead);

        /// <summary>Round options of the loaded calibre (graph frame list, or tree parts of the chambered calibre).</summary>
        public IReadOnlyList<MixedRoundOption> Options
        {
            get
            {
                CompGraphModularWeapon graph = Graph;
                if (graph?.Frame != null)
                {
                    float magBore = GraphAmmo.MagazineBoreMm(graph.Assembly);
                    return PersonalMixedOptions.ForFrame(graph.Frame, magBore > 0f ? magBore : graph.ActiveBoreMm);
                }
                CompModularWeaponNode root = TreeRoot;
                if (root != null) return PersonalMixedOptions.ForProjectile(root.ProjectileOverride);
                return Array.Empty<MixedRoundOption>();
            }
        }

        public string EditorTitle => "HD_MixedAmmo_TitleWeapon".Translate(parent.LabelShortCap);
        public MixedAmmoStyle Style
        {
            get
            {
                if (Graph?.IsBigBore == true) return MixedAmmoStyle.PistolMagazine;
                int capacity = Capacity;
                return capacity >= 50 ? MixedAmmoStyle.BeltBox
                    : capacity > 0 && capacity <= 17 ? MixedAmmoStyle.PistolMagazine
                    : MixedAmmoStyle.BoxMagazine;
            }
        }
        public int MaxSlots => Math.Max(2, Math.Min(10, Capacity > 0 ? Capacity : 10));
        public List<ThingDef> DefaultSequence
        {
            get
            {
                ThingDef loaded = Graph?.ProjectileOverride ?? TreeRoot?.ProjectileOverride;
                return loaded != null ? new List<ThingDef> { loaded } : new List<ThingDef>();
            }
        }
        public List<ThingDef> CurrentSequence => MixedProjectile != null ? mixed : DefaultSequence;
        public int NextIndex => fired;

        public void ApplySequence(List<ThingDef> sequence)
        {
            bool single = sequence == null || sequence.Count == 0 || sequence.All(p => p == sequence[0]);
            ThingDef loaded = Graph?.ProjectileOverride ?? TreeRoot?.ProjectileOverride;
            mixed = single && (sequence == null || sequence.Count == 0 || sequence[0] == loaded) ? null : new List<ThingDef>(sequence);
            fired = 0;
            Pawn pawn = Holder;
            // Loading a new order is a reload when magazines are tracked.
            if (UsesReload && pawn != null && pawn.Spawned) PersonalReload.RequestReload(pawn, parent, restart: true);
            else if (!UsesReload) SyncGraphMagazine();
        }

        // ---- Gizmos and display ----

        /// <summary>Commands shown on the pawn holding the weapon (see <see cref="Patch_Pawn_GetGizmos_PersonalMagazine"/>).</summary>
        public IEnumerable<Gizmo> EquippedGizmos(Pawn pawn)
        {
            if (pawn == null || pawn.Faction != Faction.OfPlayer) yield break;
            if (UsesReload)
            {
                Command_Action reload = new Command_Action
                {
                    defaultLabel = "HD_PersonalReload_Command".Translate(Rounds, Capacity),
                    defaultDesc = "HD_PersonalReload_CommandDesc".Translate(HolderReloadSeconds.ToString("0.#")),
                    icon = parent.def.uiIcon,
                    action = () => PersonalReload.RequestReload(pawn, parent, interruptible: true),
                };
                if (Full) reload.Disable("HD_PersonalReload_Full".Translate());
                else if (Reloading) reload.Disable("HD_PersonalReload_InProgress".Translate());
                yield return reload;
            }
            if (MixedAvailable)
                yield return MixedAmmoUtility.EditCommand(this,
                    "HD_MixedAmmo_CommandMagazine".Translate(), "HD_MixedAmmo_CommandMagazineDesc".Translate());
        }

        public override string CompInspectStringExtra()
        {
            List<string> lines = new List<string>();
            if (UsesReload) lines.Add("HD_PersonalReload_Inspect".Translate(Rounds, Capacity));
            if (MixedProjectile != null) lines.Add("HD_MixedAmmo_Inspect".Translate(MixedAmmoUtility.Describe(Options, mixed)));
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "magazineRounds", -1);
            Scribe_Values.Look(ref fired, "magazineFired");
            Scribe_Collections.Look(ref mixed, "mixedMagazine", LookMode.Def);
            Scribe_Values.Look(ref reloadLeft, "reloadLeft", -1);
            Scribe_Values.Look(ref reloadInterruptible, "reloadInterruptible");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                mixed?.RemoveAll(p => p == null);
                SyncGraphMagazine();
            }
        }
    }

    /// <summary>Round options of personal rifles, cached per calibre.</summary>
    public static class PersonalMixedOptions
    {
        private static readonly Dictionary<(GraphWeaponFrameDef, int), List<MixedRoundOption>> byFrame =
            new Dictionary<(GraphWeaponFrameDef, int), List<MixedRoundOption>>();
        private static readonly Dictionary<string, List<MixedRoundOption>> byCaliber =
            new Dictionary<string, List<MixedRoundOption>>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<ThingDef, string> caliberOfProjectile;

        public static IReadOnlyList<MixedRoundOption> ForFrame(GraphWeaponFrameDef frame, float boreMm = 5.56f)
        {
            var key = (frame, (int)Math.Round(boreMm * 100f));
            if (byFrame.TryGetValue(key, out List<MixedRoundOption> options)) return options;
            options = new List<MixedRoundOption>();
            foreach (GraphAmmoOption ammo in frame.ammunition)
            {
                if (Math.Abs(ammo.boreMm - boreMm) >= 0.5f) continue;
                MixedRoundOption option = MixedRoundOption.FromAmmunitionPart(ammo.ammo);
                if (option != null && options.All(o => o.projectile != option.projectile)) options.Add(option);
            }
            byFrame[key] = options;
            return options;
        }

        public static IReadOnlyList<MixedRoundOption> ForProjectile(ThingDef projectile)
        {
            string caliber = CaliberOf(projectile);
            if (caliber == null) return Array.Empty<MixedRoundOption>();
            if (byCaliber.TryGetValue(caliber, out List<MixedRoundOption> options)) return options;
            options = new List<MixedRoundOption>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                CompProperties_ModularWeaponNode props = def.GetCompProperties<CompProperties_ModularWeaponNode>();
                if (props?.projectileOverride == null || !string.Equals(props.ammunitionCaliber, caliber, StringComparison.OrdinalIgnoreCase)) continue;
                MixedRoundOption option = MixedRoundOption.FromAmmunitionPart(def);
                if (option != null && options.All(o => o.projectile != option.projectile)) options.Add(option);
            }
            byCaliber[caliber] = options;
            return options;
        }

        private static string CaliberOf(ThingDef projectile)
        {
            if (projectile == null) return null;
            if (caliberOfProjectile == null)
            {
                caliberOfProjectile = new Dictionary<ThingDef, string>();
                foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
                {
                    CompProperties_ModularWeaponNode props = def.GetCompProperties<CompProperties_ModularWeaponNode>();
                    if (props?.projectileOverride != null && !props.ammunitionCaliber.NullOrEmpty())
                        caliberOfProjectile[props.projectileOverride] = props.ammunitionCaliber;
                }
            }
            return caliberOfProjectile.TryGetValue(projectile, out string caliber) ? caliber : null;
        }
    }
}
