using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace
{
    public sealed class CompProperties_M79Launcher : CompProperties
    {
        public List<ThingDef> allowedAmmoDefs = new List<ThingDef>();
        /// <summary>Rounds the launcher holds: one breech, or the chambers of a revolving launcher.</summary>
        public int capacity = 1;
        /// <summary>Time of a reload besides <see cref="roundTicks"/>: opening and closing the launcher.</summary>
        public int reloadTicks = 90;
        /// <summary>Time each round takes to load. Zero loads the round as the launcher closes.</summary>
        public int roundTicks;
        /// <summary>Ticks after a shot before the wielder starts the reload by itself.</summary>
        public int autoReloadDelayTicks = 42;
        public ThingDef casingMoteDef;
        public float buckshotAccuracyTouch = -1f;
        public float buckshotAccuracyShort = -1f;
        public float buckshotAccuracyMedium = -1f;
        public float buckshotAccuracyLong = -1f;

        public CompProperties_M79Launcher()
        {
            compClass = typeof(CompM79Launcher);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (capacity < 1) yield return "launcher capacity must be positive";
            if (reloadTicks < 1 || roundTicks < 0) yield return "launcher reload times must be positive";
            if (capacity > 1 && roundTicks < 1) yield return "a launcher holding several rounds needs roundTicks";
        }
    }

    public sealed class CompM79Launcher : ThingComp
    {
        private static readonly HashSet<CompM79Launcher> pendingDelayedEffects = new HashSet<CompM79Launcher>();
        private static readonly List<CompM79Launcher> pendingDelayedEffectsSnapshot = new List<CompM79Launcher>();

        private int rounds;
        private ThingDef selectedAmmoDef;
        private int spentCases;
        private int reloadRequestDueTick = -1;
        private int lastNoAmmoMessageTick = -9999;

        public CompProperties_M79Launcher Props => (CompProperties_M79Launcher)props;
        public int Rounds => rounds;
        public bool Loaded => rounds > 0;
        public bool Full => rounds >= Props.capacity;
        public ThingDef SelectedAmmoDef => selectedAmmoDef ?? Props.allowedAmmoDefs.FirstOrDefault();
        public ThingDef SelectedProjectileDef => SelectedAmmoDef?.projectileWhenLoaded;
        public bool BuckshotSelected => SelectedAmmoDef?.defName == "HD_40mmM576MP_Round";

        public bool TryGetBuckshotAccuracy(StatDef stat, out float accuracy)
        {
            accuracy = -1f;
            if (!BuckshotSelected)
            {
                return false;
            }

            if (stat == StatDefOf.AccuracyTouch)
            {
                accuracy = Props.buckshotAccuracyTouch;
            }
            else if (stat == StatDefOf.AccuracyShort)
            {
                accuracy = Props.buckshotAccuracyShort;
            }
            else if (stat == StatDefOf.AccuracyMedium)
            {
                accuracy = Props.buckshotAccuracyMedium;
            }
            else if (stat == StatDefOf.AccuracyLong)
            {
                accuracy = Props.buckshotAccuracyLong;
            }

            return accuracy >= 0f;
        }

        public Pawn Wielder => (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "rounds", 0);
            Scribe_Defs.Look(ref selectedAmmoDef, "selectedAmmoDef");
            Scribe_Values.Look(ref spentCases, "spentCases", 0);
            Scribe_Values.Look(ref reloadRequestDueTick, "reloadRequestDueTick", -1);
            Scribe_Values.Look(ref lastNoAmmoMessageTick, "lastNoAmmoMessageTick", -9999);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && !Props.allowedAmmoDefs.Contains(SelectedAmmoDef))
            {
                selectedAmmoDef = Props.allowedAmmoDefs.FirstOrDefault();
            }

            if (Scribe.mode == LoadSaveMode.PostLoadInit && reloadRequestDueTick >= 0)
            {
                pendingDelayedEffects.Add(this);
            }

        }

        public override string CompInspectStringExtra()
        {
            return "HD_M79_Inspect".Translate(
                SelectedAmmoDef?.LabelCap ?? "None".Translate(),
                StatusText);
        }

        private string StatusText => Props.capacity > 1 ? "HD_M79_Rounds".Translate(rounds, Props.capacity).ToString()
            : Loaded ? "HD_M79_Loaded".Translate().ToString() : "HD_M79_Unloaded".Translate().ToString();

        /// <summary>Rounds a reload started now would load.</summary>
        public int RoundsToLoad(Pawn pawn)
            => Math.Min(Props.capacity - rounds, InventoryAmmoUtility.Count(pawn, SelectedAmmoDef));

        public bool HasSelectedAmmo(Pawn pawn)
        {
            return InventoryAmmoUtility.Count(pawn, SelectedAmmoDef) > 0;
        }

        private List<ThingDef> AvailableAmmoDefs(Pawn pawn)
        {
            return Props.allowedAmmoDefs
                .Where(ammoDef => InventoryAmmoUtility.Count(pawn, ammoDef) > 0)
                .ToList();
        }

        public void RequestReloadAfterBlockedShot(Pawn pawn)
        {
            if (Loaded || pawn?.Map == null)
            {
                return;
            }

            if (!HasSelectedAmmo(pawn))
            {
                TryStartReloadJob(pawn, true);
                return;
            }

            if (reloadRequestDueTick < 0)
            {
                reloadRequestDueTick = Find.TickManager.TicksGame + 1;
                pendingDelayedEffects.Add(this);
            }
        }

        public bool TryStartReloadJob(Pawn pawn, bool showMessage = true)
        {
            if (Full || pawn?.Map == null || SelectedAmmoDef == null)
            {
                return false;
            }

            if (!HasSelectedAmmo(pawn))
            {
                if (showMessage && pawn.Faction == Faction.OfPlayer)
                {
                    int tick = Find.TickManager.TicksGame;
                    if (tick - lastNoAmmoMessageTick > 120)
                    {
                        lastNoAmmoMessageTick = tick;
                        Messages.Message("HD_M79_NoAmmo".Translate(SelectedAmmoDef.LabelCap), parent,
                            MessageTypeDefOf.RejectInput, false);
                    }
                }
                return false;
            }

            JobDef reloadDef = DefDatabase<JobDef>.GetNamedSilentFail("HD_ReloadM79FromInventory");
            if (reloadDef == null || pawn.CurJobDef == reloadDef)
            {
                return false;
            }

            Job job = JobMaker.MakeJob(reloadDef, parent);
            return pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        /// <summary>Puts one round from the inventory into the launcher.</summary>
        public bool TryLoadRound(Pawn pawn)
        {
            if (Full || !InventoryAmmoUtility.TryConsume(pawn, SelectedAmmoDef))
            {
                return false;
            }

            rounds++;
            return true;
        }

        // The reload job in progress, for the clip that shows it (GraphWeaponAnimPlayer). The job sets it every tick,
        // so it needs no saving; it lapses by itself when the job ends.
        private int reloadTick = -1;
        private int reloadCount;
        private float reloadElapsed;

        public bool Reloading => reloadTick >= 0 && Find.TickManager.TicksGame - reloadTick <= 1;
        /// <summary>Round being loaded: 0 for the first, or while the launcher opens.</summary>
        public int ReloadStep => Props.roundTicks <= 0 ? 0
            : Math.Clamp((int)((reloadElapsed - Props.reloadTicks * 0.5f) / Props.roundTicks), 0, Math.Max(0, reloadCount - 1));

        /// <summary>Length in ticks of a reload of <paramref name="count"/> rounds.</summary>
        public int ReloadDuration(int count) => Props.reloadTicks + count * Props.roundTicks;

        /// <summary>Ticks into a reload at which round <paramref name="index"/> (from 0) is in.</summary>
        public float RoundLoadedAt(int index, int count) => Props.roundTicks <= 0 ? ReloadDuration(count)
            : Props.reloadTicks * 0.5f + (index + 1) * Props.roundTicks;

        public void NotifyReloadProgress(int elapsed, int count)
        {
            reloadTick = Find.TickManager.TicksGame;
            reloadElapsed = elapsed;
            reloadCount = count;
        }

        /// <summary>
        /// Time in a reload clip of the reload in progress. A round-by-round clip opens over half of the fixed time, plays its
        /// loop once per round and closes over the other half; any other clip is stretched over the whole reload.
        /// </summary>
        public float ReloadClipTime(GraphWeaponAnimDef clip)
        {
            float total = ReloadDuration(reloadCount);
            if (!clip.perRound || Props.roundTicks <= 0) return Math.Min(1f, reloadElapsed / total) * clip.length;
            float half = Props.reloadTicks * 0.5f;
            float loopEnd = clip.loopEnd > clip.loopStart ? clip.loopEnd : clip.length;
            if (reloadElapsed < half) return reloadElapsed / half * clip.loopStart;
            float loading = reloadElapsed - half;
            if (loading < reloadCount * Props.roundTicks)
                return clip.loopStart + (loading / Props.roundTicks - ReloadStep) * (loopEnd - clip.loopStart);
            return Math.Min(clip.length, loopEnd + (reloadElapsed - (total - half)) / half * (clip.length - loopEnd));
        }

        public void NotifyShotFired(Verb verb)
        {
            // The empty case stays in the chamber until the reload opens the launcher.
            rounds = Math.Max(0, rounds - 1);
            spentCases = Math.Min(Props.capacity, spentCases + 1);
            if (Wielder == null || Loaded)
            {
                return;
            }

            reloadRequestDueTick = Find.TickManager.TicksGame + Mathf.Max(1, Props.autoReloadDelayTicks);
            pendingDelayedEffects.Add(this);
        }

        /// <summary>Reload progress (share of the reload time) at which the barrel is open and the empty case drops.</summary>
        public const float OpenProgress = 0.25f;

        /// <summary>Opening the launcher lets the spent cases fall; does nothing when it holds none.</summary>
        public void EjectSpentCases()
        {
            for (; spentCases > 0; spentCases--)
                GrenadeCaseUtility.Drop(Wielder, Props.casingMoteDef, Wielder?.DrawPos.ToNative());
        }

        /// <summary>Takes one spent case out of the launcher, thrown by the reload clip; false when none is left.</summary>
        public bool TakeSpentCase()
        {
            if (spentCases <= 0) return false;
            spentCases--;
            return true;
        }

        /// <summary>The reload clip drops the cases itself, from the drawn breech.</summary>
        public bool ClipEjectsCases
            => parent.TryGetComp<CompGraphModularWeapon>() is CompGraphModularWeapon graph
               && GraphWeaponAnimPlayer.Playing(graph)?.events.Any(e => e.name == "Eject") == true;

        public static void TickPendingDelayedEffects()
        {
            if (pendingDelayedEffects.Count == 0)
            {
                return;
            }

            pendingDelayedEffectsSnapshot.Clear();
            pendingDelayedEffectsSnapshot.AddRange(pendingDelayedEffects);
            foreach (CompM79Launcher launcher in pendingDelayedEffectsSnapshot)
            {
                if (launcher?.parent == null)
                {
                    pendingDelayedEffects.Remove(launcher);
                    continue;
                }

                launcher.TickDelayedEffects();
                if (launcher.reloadRequestDueTick < 0)
                {
                    pendingDelayedEffects.Remove(launcher);
                }
            }
            pendingDelayedEffectsSnapshot.Clear();
        }

        public void TickDelayedEffects()
        {
            if (reloadRequestDueTick >= 0 && Find.TickManager.TicksGame >= reloadRequestDueTick)
            {
                reloadRequestDueTick = -1;
                TryStartReloadJob(Wielder, false);
            }

        }

        public void SetSelectedAmmo(ThingDef ammoDef)
        {
            if (ammoDef != null && Props.allowedAmmoDefs.Contains(ammoDef) && ammoDef != SelectedAmmoDef)
            {
                if (Loaded && SelectedAmmoDef != null && Wielder?.inventory != null)
                {
                    Thing unloadedRound = ThingMaker.MakeThing(SelectedAmmoDef);
                    unloadedRound.stackCount = rounds;
                    if (!Wielder.inventory.innerContainer.TryAdd(unloadedRound))
                    {
                        unloadedRound.Destroy(DestroyMode.Vanish);
                    }
                }

                selectedAmmoDef = ammoDef;
                rounds = 0;
            }
        }

        private void ShowAmmoMenu()
        {
            List<FloatMenuOption> options = AvailableAmmoDefs(Wielder).Select(ammoDef =>
                new FloatMenuOption(
                    ammoDef == SelectedAmmoDef
                        ? "HD_M79_AmmoSelected".Translate(ammoDef.LabelCap)
                        : "HD_M79_SelectAmmo".Translate(ammoDef.LabelCap),
                    () => SetSelectedAmmo(ammoDef))).ToList();
            Find.WindowStack.Add(new FloatMenu(options));
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Pawn wielder = Wielder;
            if (wielder == null || wielder.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = Props.capacity > 1 ? "HD_M79_ReloadRounds".Translate(rounds, Props.capacity).ToString()
                    : Loaded ? "HD_M79_Loaded".Translate().ToString() : "HD_M79_Reload".Translate().ToString(),
                defaultDesc = (Props.capacity > 1 ? "HD_M79_ReloadRoundsDesc" : "HD_M79_ReloadDesc")
                    .Translate(SelectedAmmoDef?.LabelCap ?? "None".Translate()).ToString(),
                icon = SelectedAmmoDef?.uiIcon ?? BaseContent.BadTex,
                Disabled = Full,
                disabledReason = "HD_M79_AlreadyLoaded".Translate().ToString(),
                action = () => TryStartReloadJob(wielder)
            };

            List<ThingDef> availableAmmoDefs = AvailableAmmoDefs(wielder);
            if (availableAmmoDefs.Count == 0)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_M79_AmmoLabel".Translate(SelectedAmmoDef?.LabelCap ?? "None".Translate()).ToString(),
                defaultDesc = "HD_M79_AmmoDesc".Translate().ToString(),
                icon = SelectedAmmoDef?.uiIcon ?? BaseContent.BadTex,
                action = ShowAmmoMenu
            };
        }
    }

    public sealed class Verb_ShootM79 : Verb_ShootShotgun
    {
        private CompM79Launcher Launcher => EquipmentSource?.TryGetComp<CompM79Launcher>();

        public override ThingDef Projectile => Launcher?.SelectedProjectileDef ?? base.Projectile;

        protected override int PelletCount => Launcher?.BuckshotSelected == true ? 20 : 1;

        protected override bool TryCastShot()
        {
            bool fired = base.TryCastShot();

            if (fired)
            {
                Launcher?.NotifyShotFired(this);
            }
            return fired;
        }
    }

    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValue))]
    public static class Patch_StatExtension_GetStatValue_M79Buckshot
    {
        public static void Postfix(Thing thing, StatDef stat, ref float __result)
        {
            // GetStatValue is one of the hottest calls in the game; reject other stats
            // before the comp lookup.
            if (stat != StatDefOf.AccuracyTouch && stat != StatDefOf.AccuracyShort
                && stat != StatDefOf.AccuracyMedium && stat != StatDefOf.AccuracyLong)
            {
                return;
            }

            CompM79Launcher launcher = thing?.TryGetComp<CompM79Launcher>();
            if (launcher == null || !launcher.TryGetBuckshotAccuracy(stat, out float configuredAccuracy))
            {
                return;
            }

            // Scale the final value instead of replacing it so weapon quality
            // and any other stat modifiers continue to affect accuracy.
            float baseAccuracy = thing.def.GetStatValueAbstract(stat);
            __result = baseAccuracy > 0f
                ? Mathf.Clamp01(__result * configuredAccuracy / baseAccuracy)
                : Mathf.Clamp01(configuredAccuracy);
        }
    }

    public sealed class JobDriver_ReloadM79FromInventory : JobDriver
    {
        private const TargetIndex WeaponInd = TargetIndex.A;
        private Thing Weapon => job.GetTarget(WeaponInd).Thing;
        private CompM79Launcher Launcher => Weapon?.TryGetComp<CompM79Launcher>();
        private int count;
        private int loaded;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref count, "count", 0);
            Scribe_Values.Look(ref loaded, "loaded", 0);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => Launcher == null || Launcher.Wielder != pawn);
            // Rounds already in stay in when the inventory runs out or the job is broken off.
            this.FailOn(() => loaded < count && !Launcher.HasSelectedAmmo(pawn));

            if (count == 0) count = Launcher.RoundsToLoad(pawn);
            if (count <= 0) yield break;
            int duration = Launcher.ReloadDuration(count);
            Toil reload = Toils_General.Wait(duration);
            reload.tickAction = () =>
            {
                CompM79Launcher launcher = Launcher;
                int elapsed = duration - ticksLeftThisToil;
                launcher.NotifyReloadProgress(elapsed, count);
                if (elapsed >= launcher.Props.reloadTicks * CompM79Launcher.OpenProgress && !launcher.ClipEjectsCases)
                    launcher.EjectSpentCases();
                if (launcher.Props.roundTicks > 0 && loaded < count && elapsed >= launcher.RoundLoadedAt(loaded, count)
                    && launcher.TryLoadRound(pawn))
                    loaded++;
            };
            reload.WithProgressBarToilDelay(WeaponInd);
            yield return reload;

            yield return new Toil
            {
                initAction = () =>
                {
                    while (loaded < count && Launcher.TryLoadRound(pawn)) loaded++;
                    // Cases a clip did not throw (the pawn was off screen) are gone all the same.
                    Launcher.EjectSpentCases();
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }
    }

    public static class M79VerbUtility
    {
        public static bool Prefix(Verb instance, ref bool result)
        {
            CompM79Launcher launcher = instance?.EquipmentSource?.TryGetComp<CompM79Launcher>();
            if (launcher == null || launcher.Loaded)
            {
                return true;
            }

            launcher.RequestReloadAfterBlockedShot(instance.CasterPawn);
            result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_Verb_TryStartCastOn_M79_Primary
    {
        public static bool Prefix(Verb __instance, ref bool __result) => M79VerbUtility.Prefix(__instance, ref __result);
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_Verb_TryStartCastOn_M79_Destination
    {
        public static bool Prefix(Verb __instance, ref bool __result) => M79VerbUtility.Prefix(__instance, ref __result);
    }
}

namespace Helodrace
{
    /// <summary>The empty 40mm case a break-open or sliding-barrel launcher drops when its breech opens.</summary>
    public static class GrenadeCaseUtility
    {
        /// <summary>Throws the case out of the pawn's launcher; <paramref name="origin"/> is the breech (the pawn's position without one).</summary>
        public static void Drop(Pawn pawn, ThingDef moteDef, System.Numerics.Vector3? origin)
        {
            if (pawn?.Map == null)
            {
                return;
            }

            System.Numerics.Vector3 at = origin ?? pawn.DrawPos.ToNative();
            var fx = pawn.Map.GetComponent<Helodrace.ModernWar.ModularGraph.MapComponent_GraphWeaponEffects>();
            if (fx != null)
            {
                bool flipped = pawn.Rotation == Rot4.West;
                float angle = pawn.Rotation.AsAngle;
                string texPath = moteDef?.graphicData?.texPath;
                if (texPath.NullOrEmpty()) texPath = "Weapons/ColdWar/Projectiles/40mmLow/HD_40MMLow_cartridge";
                fx.DropGrenadeCase(at, angle, flipped, texPath);
                return;
            }

            if (moteDef == null)
            {
                return;
            }

            MoteThrown casing = ThingMaker.MakeThing(moteDef) as MoteThrown;
            if (casing == null)
            {
                return;
            }

            casing.exactPosition = (at + new System.Numerics.Vector3(0f, 0f, 0.1f)).ToGame();
            casing.exactRotation = Rand.Range(0f, 360f);
            casing.rotationRate = Rand.Range(-540f, 540f);
            casing.Scale = 0.8f;
            casing.SetVelocity(pawn.Rotation.AsAngle + 90f + Rand.Range(-25f, 25f), Rand.Range(0.9f, 1.6f));
            GenSpawn.Spawn(casing, at.ToGame().ToIntVec3(), pawn.Map);
            Helodrace.ModernWar.ModularGraph.GunCasings.CountThrown();
        }
    }
}
