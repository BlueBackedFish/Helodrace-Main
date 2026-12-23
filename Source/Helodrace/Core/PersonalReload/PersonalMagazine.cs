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
    public enum PersonalMagazineStyle
    {
        Auto = 0,
        Revolver = 1,
        Tube = 2,
        FixedBox = 3,
        Box = 4,
        Belt = 5,
    }

    /// <summary>Whether a firearm holds a round in the chamber on top of a full magazine.</summary>
    public enum PersonalChamberMode
    {
        /// <summary>Closed-bolt guns with a detachable box or a tube do; revolvers, single-shots, open bolts and top-loaded internal boxes do not.</summary>
        Auto = 0,
        /// <summary>Never: the capacity already counts the chamber, or the action must stand open to load.</summary>
        None = 1,
    }

    public sealed class PersonalMagazineExtension : DefModExtension
    {
        public int capacity;
        public float reloadSeconds = 3f;
        /// <summary>Rounds go in one by one (tube, loading gate, cylinder); <see cref="reloadSeconds"/> is the time from empty.</summary>
        public bool loadOneAtATime;
        /// <summary>A fixed magazine topped up from stripper clips: a reload leaves the rounds in it. Other magazines come out first.</summary>
        public bool clipLoaded;
        /// <summary>A revolver: its reload time follows <see cref="RevolverReloadTraitExtension"/> of the shooter's traits.</summary>
        public bool revolver;
        /// <summary>Optional explicit feed style for the reload gizmo; Auto infers from revolver/capacity/weapon type.</summary>
        public PersonalMagazineStyle magazineStyle = PersonalMagazineStyle.Auto;
        /// <summary>Whether a loaded chamber adds one round to a full magazine.</summary>
        public PersonalChamberMode chamber = PersonalChamberMode.Auto;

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

    public enum RevolverChamberState : byte
    {
        Empty = 0,
        Live = 1,
        Spent = 2,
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
        private RevolverChamberState[] chambers;
        private int cylinderIndex;
        // Reloading is a clock on the weapon, not a job: the holder keeps moving.
        private int reloadLeft = -1;
        private bool reloadInterruptible;
        /// <summary>The job the holder had when the reload started; only an attack ordered after it cuts the loading short.</summary>
        private int reloadJobId = -1;
        private int reloadStartRounds;
        private int reloadStepIndex;
        private bool roundAddedInStep;
        private bool ejectedInStep;
        private bool reloadFromEmptyRevolver;
        /// <summary>Rounds the weapon holds when the current reload is done: a kept chambered round adds one.</summary>
        private int reloadTarget;
        // A chambered round that is not the next of the magazine: a shotgun's secondary shell, or the round a
        // mixed magazine change left in the chamber. Null while the chamber holds what the magazine feeds.
        private ThingDef chamberRound;
        private bool loadingSecondary;
        private bool secondaryChamberCleared;
        private ThingDef firedProjectile;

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

        /// <summary>True when a modular speedloader part is installed on this revolver.</summary>
        public bool HasSpeedloader
        {
            get
            {
                GraphWeaponAssembly asm = Graph?.Assembly;
                if (asm == null) return false;
                foreach (GraphPartNode node in asm.Supported)
                    if (node.def.speedloader) return true;
                return false;
            }
        }

        /// <summary>Reload time from empty for the current holder, with revolver traits and installed speedloader/part factors applied.</summary>
        public float HolderReloadSeconds
        {
            get
            {
                float seconds = ReloadSeconds;
                GraphWeaponAssembly asm = Graph?.Assembly;
                if (asm != null)
                {
                    foreach (GraphPartNode node in asm.Supported)
                    {
                        float f = node.def.reloadTimeFactor;
                        if (f > 0f && f != 1f) seconds *= f;
                    }
                }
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
        public bool IsRevolver => Extension?.revolver == true && Capacity > 1;
        public PersonalMagazineStyle MagazineStyle
        {
            get
            {
                PersonalMagazineExtension ext = Extension;
                if (ext != null && ext.magazineStyle != PersonalMagazineStyle.Auto) return ext.magazineStyle;
                if (IsRevolver) return PersonalMagazineStyle.Revolver;
                int cap = Capacity;
                if (cap >= 50) return PersonalMagazineStyle.Belt;
                string name = parent?.def?.defName ?? "";
                if (name.IndexOf("M1014", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("M1897", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("M1887", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Henry", StringComparison.OrdinalIgnoreCase) >= 0)
                    return PersonalMagazineStyle.Tube;
                if (name.IndexOf("SprMThree", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("M1903", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("WinMNinetyFive", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Krag", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("M1Garand", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("M1D", StringComparison.OrdinalIgnoreCase) >= 0)
                    return PersonalMagazineStyle.FixedBox;
                return PersonalMagazineStyle.Box;
            }
        }

        /// <summary>The gun can hold a round in the chamber besides a full magazine.</summary>
        public bool SeparateChamber
        {
            get
            {
                if (Capacity <= 1 || IsRevolver || Extension?.chamber == PersonalChamberMode.None) return false;
                CompGraphModularWeapon graph = Graph;
                if (graph?.Performance?.OpenBolt == true) return false;
                PersonalMagazineStyle style = MagazineStyle;
                // Of the high-capacity guns only the graph ones say whether they fire from an open bolt.
                return style != PersonalMagazineStyle.FixedBox && (style != PersonalMagazineStyle.Belt || graph != null);
            }
        }

        /// <summary>Most rounds the gun holds: the magazine, and one more in the chamber.</summary>
        public int MaxRounds => Capacity + (SeparateChamber ? 1 : 0);
        /// <summary>Live rounds in the gun, the chambered one included.</summary>
        public int Rounds => !UsesReload ? Capacity : rounds < 0 ? Capacity : Math.Min(rounds, MaxRounds);
        public bool Empty => UsesReload && Rounds <= 0;
        public bool Full => !UsesReload || Rounds >= MaxRounds;

        /// <summary>
        /// A round is in the chamber. The action feeds one whenever the gun holds any, except while a reload fills a
        /// gun that was empty (it is worked at the end) and while the chamber is cleared for a secondary shell.
        /// </summary>
        public bool ChamberLoaded => SeparateChamber && Rounds > 0
            && !(loadingSecondary ? secondaryChamberCleared : Reloading && reloadTarget <= Capacity);

        /// <summary>Rounds left in the magazine itself.</summary>
        public int RoundsInMagazine => UsesReload && ChamberLoaded ? Rounds - 1 : Rounds;

        private void EnsureChambers()
        {
            if (!IsRevolver) return;
            int cap = Capacity;
            if (chambers != null && chambers.Length == cap) return;
            chambers = new RevolverChamberState[cap];
            int live = Rounds;
            for (int i = 0; i < cap; i++)
                chambers[i] = i < live ? RevolverChamberState.Live : RevolverChamberState.Spent;
            cylinderIndex = ((cap - live) % cap + cap) % cap;
        }

        public int CylinderIndex
        {
            get { EnsureChambers(); return chambers == null || chambers.Length == 0 ? 0 : ((cylinderIndex % chambers.Length) + chambers.Length) % chambers.Length; }
        }

        public RevolverChamberState ChamberAt(int slot)
        {
            EnsureChambers();
            if (chambers == null || chambers.Length == 0) return RevolverChamberState.Empty;
            int idx = ((slot % chambers.Length) + chambers.Length) % chambers.Length;
            return chambers[idx];
        }

        public int SpentCount
        {
            get
            {
                EnsureChambers();
                if (chambers == null) return 0;
                int c = 0;
                for (int i = 0; i < chambers.Length; i++) if (chambers[i] == RevolverChamberState.Spent) c++;
                return c;
            }
        }

        public int EmptyCount
        {
            get
            {
                EnsureChambers();
                if (chambers == null) return 0;
                int c = 0;
                for (int i = 0; i < chambers.Length; i++) if (chambers[i] == RevolverChamberState.Empty) c++;
                return c;
            }
        }

        /// <summary>
        /// Called by a reload animation's <c>Eject</c> event to clear one chamber.
        /// Single-gate revolvers eject only spent casings; simultaneous top-break revolvers (Schofield)
        /// cannot distinguish live from spent rounds and eject both. Returns the state that was ejected.
        /// </summary>
        public RevolverChamberState NotifyChamberEjected()
        {
            if (!IsRevolver) return RevolverChamberState.Empty;
            EnsureChambers();
            int cap = chambers.Length;
            bool ejectLiveToo = !LoadsOneAtATime;
            for (int offset = 0; offset < cap; offset++)
            {
                int idx = (cylinderIndex + offset) % cap;
                RevolverChamberState st = chambers[idx];
                if (st == RevolverChamberState.Spent || (ejectLiveToo && st == RevolverChamberState.Live))
                {
                    chambers[idx] = RevolverChamberState.Empty;
                    if (st == RevolverChamberState.Live)
                    {
                        rounds = Math.Max(0, Rounds - 1);
                        SyncGraphMagazine();
                    }
                    ejectedInStep = true;
                    return st;
                }
            }
            return RevolverChamberState.Empty;
        }

        private void EjectAllSpentChambers()
        {
            if (!IsRevolver) return;
            EnsureChambers();
            bool ejectLiveToo = !LoadsOneAtATime;
            for (int i = 0; i < chambers.Length; i++)
            {
                if (chambers[i] == RevolverChamberState.Spent || (ejectLiveToo && chambers[i] == RevolverChamberState.Live))
                    chambers[i] = RevolverChamberState.Empty;
            }
            if (ejectLiveToo) { rounds = 0; SyncGraphMagazine(); }
        }

        private void LoadOneRevolverChamber()
        {
            if (!IsRevolver) return;
            EnsureChambers();
            int cap = chambers.Length;
            // Prefer already-ejected empty chambers first, then any remaining spent chamber.
            for (int offset = 0; offset < cap; offset++)
            {
                int idx = (cylinderIndex + offset) % cap;
                if (chambers[idx] == RevolverChamberState.Empty)
                {
                    chambers[idx] = RevolverChamberState.Live;
                    return;
                }
            }
            for (int offset = 0; offset < cap; offset++)
            {
                int idx = (cylinderIndex + offset) % cap;
                if (chambers[idx] == RevolverChamberState.Spent)
                {
                    chambers[idx] = RevolverChamberState.Live;
                    return;
                }
            }
        }

        public bool LoadsOneAtATime => Extension?.loadOneAtATime == true && Capacity > 1;
        public bool Reloading => reloadLeft >= 0;

        /// <summary>Ticks to load the next round, or to load the whole magazine.</summary>
        private int StepTicks => loadingSecondary ? Math.Max(1, SecondaryLoadSeconds.SecondsToTicks()) : Math.Max(1, LoadsOneAtATime && !reloadFromEmptyRevolver
            ? (HolderReloadSeconds / Capacity).SecondsToTicks() : HolderReloadSeconds.SecondsToTicks());

        /// <summary>Progress (0..1) of the current single round (for one-at-a-time reloads) or whole reload.</summary>
        public float StepReloadProgress => !Reloading ? 0f : 1f - Math.Min(reloadLeft, StepTicks) / (float)StepTicks;

        /// <summary>Rounds that were in the weapon when the current reload started.</summary>
        public int ReloadStartRounds => reloadStartRounds;

        /// <summary>How many rounds the current reload puts in.</summary>
        public int ReloadMissingAtStart => Math.Max(1, reloadTarget - reloadStartRounds);

        /// <summary>Zero-based index of the current round being loaded in a one-at-a-time reload.</summary>
        public int ReloadStepIndex => reloadStepIndex;

        public bool IsFirstReloadStep => reloadStepIndex == 0;
        public bool IsLastReloadStep => !LoadsOneAtATime || (roundAddedInStep ? Rounds >= reloadTarget : Rounds + 1 >= reloadTarget);

        public float ReloadProgress
        {
            get
            {
                if (!Reloading) return 0f;
                float step = StepReloadProgress;
                if (loadingSecondary || !LoadsOneAtATime || reloadFromEmptyRevolver) return step;
                int completed = Math.Max(0, RoundsInMagazine - (roundAddedInStep ? 1 : 0));
                return Math.Min(1f, (completed + step) / Capacity);
            }
        }

        /// <summary>The weapon cannot start a shot: it is mid-reload, unless a new attack order cuts a one-at-a-time load short.</summary>
        public bool BlocksFiring => Reloading && (loadingSecondary || !(reloadInterruptible && LoadsOneAtATime && Rounds > 0 && AttackOrderedSinceReload));

        private bool AttackOrderedSinceReload
        {
            get
            {
                Job job = Holder?.CurJob;
                return job != null && job.playerForced && job.def == JobDefOf.AttackStatic && job.loadID != reloadJobId;
            }
        }

        /// <summary>
        /// The old magazine, belt or en-bloc clip comes out before the new one goes in, so its rounds are gone as soon
        /// as the reload starts. Tubes, cylinders and clip-loaded fixed magazines keep theirs.
        /// </summary>
        public bool ReloadRemovesMagazine => !LoadsOneAtATime && !IsRevolver && Extension?.clipLoaded != true;

        /// <summary>Rounds in the magazine being taken out by the current reload, or null when none is.</summary>
        public int? RemovedMagazineRounds => Reloading && !loadingSecondary && ReloadRemovesMagazine
            ? Math.Max(0, reloadStartRounds - (reloadTarget > Capacity ? 1 : 0)) : (int?)null;

        /// <summary>Aiming or a burst with this weapon ends when its holder starts loading it.</summary>
        private void InterruptFiring()
        {
            Pawn pawn = Holder;
            if (pawn?.stances?.curStance is Stance_Warmup warmup && PersonalReload.MagazineOf(warmup.verb) == this)
                pawn.stances.CancelBusyStanceSoft();
            List<Verb> verbs = parent.GetComp<CompEquippable>()?.AllVerbs;
            if (verbs == null) return;
            for (int i = 0; i < verbs.Count; i++)
                if (verbs[i].Bursting && PersonalReload.MagazineOf(verbs[i]) == this) verbs[i].Reset();
        }

        public void StartReload(bool interruptible, bool restart)
        {
            if (!UsesReload || Reloading || (Full && !restart)) return;
            InterruptFiring();
            reloadJobId = Holder?.CurJob?.loadID ?? -1;
            EnsureChambers();
            // A round still in the chamber stays there while the magazine is filled or changed.
            reloadTarget = SeparateChamber && Rounds > 0 && !restart ? Capacity + 1 : Capacity;
            if (restart) chamberRound = null;
            if (restart && LoadsOneAtATime)
            {
                rounds = 0;
                if (chambers != null)
                    for (int i = 0; i < chambers.Length; i++) chambers[i] = RevolverChamberState.Empty;
                SyncGraphMagazine();
            }
            reloadStartRounds = Rounds;
            if (ReloadRemovesMagazine) rounds = reloadTarget > Capacity ? 1 : 0;
            reloadFromEmptyRevolver = IsRevolver && LoadsOneAtATime && reloadStartRounds == 0 && Graph != null;
            reloadStepIndex = 0;
            roundAddedInStep = false;
            ejectedInStep = false;
            reloadInterruptible = interruptible;
            reloadLeft = StepTicks;
            SyncGraphMagazine();
        }

        public void CancelReload()
        {
            loadingSecondary = false;
            secondaryChamberCleared = false;
            reloadLeft = -1;
            reloadInterruptible = false;
            roundAddedInStep = false;
            ejectedInStep = false;
            reloadFromEmptyRevolver = false;
            reloadStepIndex = 0;
            SyncGraphMagazine();
        }

        /// <summary>Called by the reload animation's <c>RoundIn</c> event to increment ammo right as each round enters.</summary>
        public void NotifyRoundInserted()
        {
            if (!Reloading || loadingSecondary) return;
            bool batchRevolver = reloadFromEmptyRevolver || (IsRevolver && !LoadsOneAtATime && !HasSpeedloader);
            if (!LoadsOneAtATime && !batchRevolver) return;
            if (!batchRevolver && roundAddedInStep) return;
            if (!batchRevolver) roundAddedInStep = true;
            if (Rounds < reloadTarget)
            {
                rounds = Rounds + 1;
                LoadOneRevolverChamber();
                SyncGraphMagazine();
            }
        }

        /// <summary>Called by a speedloader reload clip's <c>Refill</c> event to seat all chambers simultaneously.</summary>
        public void NotifySpeedloaderRefill()
        {
            if (!Reloading || !HasSpeedloader) return;
            Refill();
        }

        /// <summary>Called every tick by the holder's equipment tracker (weapons themselves are not ticked).</summary>
        public void TickReload()
        {
            if (reloadLeft < 0) return;
            Pawn pawn = Holder;
            if ((!UsesReload && !loadingSecondary) || pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.equipment?.Primary != parent)
            {
                CancelReload();
                return;
            }
            if (loadingSecondary)
            {
                TickSecondaryLoad(pawn);
                return;
            }
            // Fallback ejection timing for non-graph revolvers without per-case animation Eject events.
            if (IsRevolver && Graph == null && !ejectedInStep)
            {
                if (LoadsOneAtATime && StepReloadProgress >= 0.45f)
                    NotifyChamberEjected();
                else if (!LoadsOneAtATime && ReloadProgress >= 0.30f)
                {
                    EjectAllSpentChambers();
                    ejectedInStep = true;
                }
            }
            if (--reloadLeft > 0) return;
            if (LoadsOneAtATime && !reloadFromEmptyRevolver)
            {
                if (!roundAddedInStep && Rounds < reloadTarget)
                {
                    rounds = Rounds + 1;
                    LoadOneRevolverChamber();
                    SyncGraphMagazine();
                }
                roundAddedInStep = false;
                ejectedInStep = false;
                reloadStepIndex++;
                if (Rounds < reloadTarget)
                {
                    reloadLeft = StepTicks;
                    return;
                }
                CancelReload();
                fired = 0;
                SyncGraphMagazine();
                return;
            }
            // The round in the chamber came from the old magazine; the new one starts its order after it.
            if (reloadTarget > Capacity && chamberRound == null) chamberRound = MixedProjectile;
            int filled = reloadTarget;
            CancelReload();
            Refill(filled);
        }

        public void NotifyShotFired()
        {
            firedProjectile = NextProjectile;
            // Firing from a one-at-a-time load stops the loading.
            if (Reloading && (reloadInterruptible || loadingSecondary)) CancelReload();
            // A round put into the chamber by hand is not one of the magazine's order.
            if (chamberRound != null) chamberRound = null;
            else fired++;
            if (UsesReload)
            {
                rounds = Math.Max(0, Rounds - 1);
                if (IsRevolver)
                {
                    EnsureChambers();
                    int cap = chambers.Length;
                    int idx = ((cylinderIndex % cap) + cap) % cap;
                    if (chambers[idx] != RevolverChamberState.Live)
                    {
                        for (int offset = 1; offset < cap; offset++)
                        {
                            int probe = (idx + offset) % cap;
                            if (chambers[probe] == RevolverChamberState.Live) { idx = probe; break; }
                        }
                    }
                    chambers[idx] = RevolverChamberState.Spent;
                    cylinderIndex = (idx + 1) % cap;
                }
            }
            SyncGraphMagazine();
        }

        public void Refill() => Refill(Capacity);

        private void Refill(int count)
        {
            rounds = count;
            // A magazine is loaded from the start of its pattern.
            fired = 0;
            if (IsRevolver)
            {
                EnsureChambers();
                for (int i = 0; i < chambers.Length; i++) chambers[i] = RevolverChamberState.Live;
                cylinderIndex = 0;
            }
            SyncGraphMagazine();
        }

        private void SyncGraphMagazine()
        {
            CompGraphModularWeapon graph = Graph;
            if (graph == null) return;
            graph.MagazineRounds = UsesReload ? RoundsInMagazine : (int?)null;
            graph.ChamberLoaded = UsesReload && ChamberLoaded;
        }

        // ---- Secondary shell of a shotgun ----

        /// <summary>A shotgun: its magazine holds one kind of shell, and another kind is put straight into the chamber.</summary>
        public bool IsShotgun => VerbProperties_Shotgun.IsShotgun(parent.def);

        /// <summary>The gun can chamber a second kind of shell by hand (whether or not one is picked).</summary>
        public bool SecondaryAvailable => IsShotgun && Graph != null && SeparateChamber
            && !PersonalReload.ExternalAmmunitionOwner && Options.Count >= 2;

        /// <summary>Bullet of the secondary shell picked in the modding window, or null.</summary>
        public ThingDef SecondaryProjectile => SecondaryAvailable ? GraphAmmo.ProjectileOf(Graph.SecondaryAmmo) : null;

        public bool SecondaryChambered => SecondaryProjectile != null && ChamberedSpecial == SecondaryProjectile;
        public bool LoadingSecondary => loadingSecondary;

        /// <summary>Time to open the action, clear the chamber, put one shell in and close it: a shell and a stroke.</summary>
        public float SecondaryLoadSeconds => (LoadsOneAtATime ? HolderReloadSeconds / Capacity : 1f) + Math.Max(0.4f, Extension?.cycleSeconds ?? 0.6f);

        /// <summary>Share of the load after which the action is back and the chambered round is out (the clips throw it here).</summary>
        private const float SecondaryClearAt = 0.3f;

        public void StartSecondaryLoad()
        {
            Pawn pawn = Holder;
            if (Reloading || SecondaryProjectile == null || SecondaryChambered) return;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.equipment?.Primary != parent) return;
            InterruptFiring();
            loadingSecondary = true;
            secondaryChamberCleared = false;
            reloadInterruptible = false;
            reloadStartRounds = Rounds;
            reloadStepIndex = 0;
            reloadLeft = StepTicks;
            SyncGraphMagazine();
        }

        private void TickSecondaryLoad(Pawn pawn)
        {
            ThingDef secondary = SecondaryProjectile;
            if (secondary == null)
            {
                CancelReload();
                return;
            }
            reloadLeft--;
            if (!secondaryChamberCleared && StepReloadProgress >= SecondaryClearAt)
            {
                bool live = Rounds > 0;
                if (live && UsesReload) rounds = Rounds - 1;
                if (live) Graph.NotifyEject(pawn, liveRound: true);
                chamberRound = null;
                secondaryChamberCleared = true;
                SyncGraphMagazine();
            }
            if (reloadLeft > 0) return;
            if (UsesReload) rounds = Math.Min(MaxRounds, Rounds + 1);
            chamberRound = secondary;
            CancelReload();
        }

        // ---- Mixed magazine ----

        public bool MixedAvailable => !IsShotgun && !PersonalReload.ExternalAmmunitionOwner && Options.Count >= 2;

        /// <summary>The hand-loaded round in the chamber while it still fits the gun, else null.</summary>
        private ThingDef ChamberedSpecial => chamberRound != null && SeparateChamber && !PersonalReload.ExternalAmmunitionOwner
            && Options.Option(chamberRound) != null ? chamberRound : null;

        /// <summary>Round to fire next when it is not the loaded ammunition: the chambered one, else the mixed order's.</summary>
        public ThingDef NextProjectile => ChamberedSpecial ?? MixedProjectile;

        /// <summary>What <see cref="NextProjectile"/> was at the last shot, for its casing and action.</summary>
        public ThingDef FiredProjectile => firedProjectile;

        /// <summary>Round in the hand of a loading clip when it is not the loaded ammunition.</summary>
        public ThingDef HandProjectile => loadingSecondary ? SecondaryProjectile : MixedProjectile;

        /// <summary>Next round of the mixed order when one is set and still fits the loaded calibre, else null.</summary>
        public ThingDef MixedProjectile
        {
            get
            {
                if (mixed.NullOrEmpty() || IsShotgun || PersonalReload.ExternalAmmunitionOwner) return null;
                IReadOnlyList<MixedRoundOption> options = Options;
                for (int i = 0; i < mixed.Count; i++)
                    if (options.Option(mixed[i]) == null) return null;
                return MixedAmmoUtility.At(mixed, fired);
            }
        }

        /// <summary>Round <paramref name="ahead"/> places after the next one to fire (0 = next); null for the loaded ammunition.</summary>
        public ThingDef ProjectileAt(int ahead)
        {
            ThingDef special = ChamberedSpecial;
            if (special != null && ahead-- == 0) return special;
            return MixedProjectile == null ? null : MixedAmmoUtility.At(mixed, fired + ahead);
        }

        /// <summary>Round <paramref name="index"/> places down from the top of the magazine; null for the loaded ammunition.</summary>
        public ThingDef MagazineProjectileAt(int index) => ProjectileAt(index + (ChamberLoaded ? 1 : 0));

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
                PersonalMagazineStyle style = MagazineStyle;
                Command_Action reload = style == PersonalMagazineStyle.Revolver
                    ? (Command_Action)new Command_RevolverReload(pawn, this)
                    : new Command_MagazineReload(pawn, this, style);
                if (Full) reload.Disable("HD_PersonalReload_Full".Translate());
                else if (Reloading) reload.Disable("HD_PersonalReload_InProgress".Translate());
                yield return reload;
            }
            if (MixedAvailable)
                yield return MixedAmmoUtility.EditCommand(this,
                    "HD_MixedAmmo_CommandMagazine".Translate(), "HD_MixedAmmo_CommandMagazineDesc".Translate());
            if (SecondaryAvailable) yield return SecondaryCommand();
        }

        private Command_Action SecondaryCommand()
        {
            MixedRoundOption option = Options.Option(SecondaryProjectile);
            Command_Action command = new Command_Action
            {
                defaultLabel = "HD_SecondaryRound_Command".Translate(),
                defaultDesc = "HD_SecondaryRound_CommandDesc".Translate(SecondaryLoadSeconds.ToString("0.#")).ToString()
                    + (option == null ? "" : "\n\n" + "HD_SecondaryRound_Selected".Translate(Graph.SecondaryAmmo.LabelCap).ToString()),
                icon = option?.Texture ?? (Options.Option(Graph.ProjectileOverride) ?? Options[0]).Texture ?? BaseContent.BadTex,
                iconDrawScale = Math.Min(1.6f, 0.95f / Math.Max(0.3f, (option ?? Options[0]).Fill)),
                action = StartSecondaryLoad,
            };
            if (option == null) command.Disable("HD_SecondaryRound_None".Translate());
            else if (SecondaryChambered) command.Disable("HD_SecondaryRound_Chambered".Translate());
            else if (Reloading) command.Disable("HD_PersonalReload_InProgress".Translate());
            return command;
        }

        /// <summary>Rounds held, with the chamber told apart from the magazine on guns that have one of their own.</summary>
        public string RoundsText
        {
            get
            {
                if (!SeparateChamber) return "HD_PersonalReload_Inspect".Translate(Rounds, Capacity);
                ThingDef special = ChamberedSpecial;
                string chamber = !ChamberLoaded ? "HD_PersonalReload_ChamberEmpty".Translate().ToString()
                    : special != null ? Options.Option(special).Code : "HD_PersonalReload_ChamberLoaded".Translate().ToString();
                return "HD_PersonalReload_InspectChamber".Translate(RoundsInMagazine, Capacity, chamber);
            }
        }

        public override string CompInspectStringExtra()
        {
            List<string> lines = new List<string>();
            if (UsesReload) lines.Add(RoundsText);
            else if (ChamberedSpecial != null) lines.Add("HD_SecondaryRound_Inspect".Translate(Options.Option(chamberRound).Code));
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
            Scribe_Values.Look(ref reloadJobId, "reloadJobId", -1);
            Scribe_Values.Look(ref reloadStartRounds, "reloadStartRounds");
            Scribe_Values.Look(ref reloadTarget, "reloadTarget");
            Scribe_Defs.Look(ref chamberRound, "chamberRound");
            Scribe_Values.Look(ref loadingSecondary, "loadingSecondary");
            Scribe_Values.Look(ref secondaryChamberCleared, "secondaryChamberCleared");
            Scribe_Values.Look(ref cylinderIndex, "revolverCylinderIndex");
            string chamberCode = EncodeChambers();
            Scribe_Values.Look(ref chamberCode, "revolverChambers");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                DecodeChambers(chamberCode);
                mixed?.RemoveAll(p => p == null);
                SyncGraphMagazine();
            }
        }

        private string EncodeChambers()
        {
            if (chambers == null || chambers.Length == 0) return null;
            char[] buf = new char[chambers.Length];
            for (int i = 0; i < chambers.Length; i++)
                buf[i] = chambers[i] == RevolverChamberState.Live ? 'L' : chambers[i] == RevolverChamberState.Spent ? 'S' : 'E';
            return new string(buf);
        }

        private void DecodeChambers(string code)
        {
            if (code.NullOrEmpty() || !IsRevolver || code.Length != Capacity) { chambers = null; return; }
            chambers = new RevolverChamberState[code.Length];
            for (int i = 0; i < code.Length; i++)
                chambers[i] = code[i] == 'L' ? RevolverChamberState.Live : code[i] == 'S' ? RevolverChamberState.Spent : RevolverChamberState.Empty;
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
