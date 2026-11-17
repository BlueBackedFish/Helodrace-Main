using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    public class CompProperties_TurretMount : CompProperties
    {
        /// <summary>Work ticks for any re-lay, however small the turn.</summary>
        public int minRelayTicks = 150;
        /// <summary>Extra work ticks per degree turned.</summary>
        public float relayTicksPerDegree = 3f;
        /// <summary>Free carrying capacity (kg) at which the worker's capacity factor is 1.</summary>
        public float referenceFreeCapacity = 35f;
        public float minCapacityFactor = 0.5f;
        public float maxCapacityFactor = 1.5f;
        /// <summary>The mount can release its traversing mechanism and swing freely through 360 degrees.</summary>
        public bool freeTraverse;
        public float freeTraverseAccuracyFactor = 0.9f;
        public int modeSwitchTicks = 90;

        public CompProperties_TurretMount()
        {
            compClass = typeof(CompTurretMount);
        }
    }

    /// <summary>
    /// The laid direction of a fixed weapon's legs or trails. It can be re-laid
    /// to any heading, and moves the traverse arc and the crew positions with it.
    /// </summary>
    public class CompTurretMount : ThingComp
    {
        public const string RelayJobDefName = "HD_RelayTurretMount";

        private float mountAngle = float.NaN;
        private float pendingAngle = float.NaN;
        private bool freeMode;
        private int switchTicksLeft;

        public CompProperties_TurretMount Props => (CompProperties_TurretMount)props;

        public float MountAngle => float.IsNaN(mountAngle) ? parent.Rotation.AsAngle : mountAngle;
        public bool RelayPending => !float.IsNaN(pendingAngle);
        public float PendingAngle => pendingAngle;
        public bool Switching => switchTicksLeft > 0;
        public bool FreeTraverse => Props.freeTraverse && freeMode && !Switching;
        public float AccuracyFactor => FreeTraverse ? Props.freeTraverseAccuracyFactor : 1f;

        /// <summary>True while the mount is laid in the building's own facing.</summary>
        public bool LaidInFacing => Math.Abs(TurretTraverseUtility.DeltaAngle(parent.Rotation.AsAngle, MountAngle)) < 0.01f;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                // A newly built or reinstalled weapon is laid in its placement facing.
                mountAngle = parent.Rotation.AsAngle;
                pendingAngle = float.NaN;
                freeMode = false;
                switchTicksLeft = 0;
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (switchTicksLeft > 0)
            {
                switchTicksLeft--;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mountAngle, "mountAngle", float.NaN);
            Scribe_Values.Look(ref pendingAngle, "pendingMountAngle", float.NaN);
            Scribe_Values.Look(ref freeMode, "freeTraverse");
            Scribe_Values.Look(ref switchTicksLeft, "traverseSwitchTicksLeft");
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

            yield return new Command_Action
            {
                defaultLabel = "HD_TurretMount_Relay".Translate(),
                defaultDesc = "HD_TurretMount_RelayDesc".Translate(),
                icon = parent.def.uiIcon,
                action = BeginRelayTargeting
            };

            if (RelayPending)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_TurretMount_CancelRelay".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Cancel"),
                    action = () => pendingAngle = float.NaN
                };
            }

            if (Props.freeTraverse)
            {
                Command_Toggle toggle = new Command_Toggle
                {
                    defaultLabel = "HD_TurretMount_FreeTraverse".Translate(),
                    defaultDesc = "HD_TurretMount_FreeTraverseDesc".Translate(
                        Props.freeTraverseAccuracyFactor.ToStringPercent(),
                        Props.modeSwitchTicks.ToStringSecondsFromTicks()),
                    icon = TexCommand.Attack,
                    isActive = () => freeMode,
                    toggleAction = () =>
                    {
                        freeMode = !freeMode;
                        switchTicksLeft = Props.modeSwitchTicks;
                    }
                };
                if (Switching)
                {
                    toggle.Disable("HD_TurretMount_Switching".Translate());
                }

                yield return toggle;
            }
        }

        public override string CompInspectStringExtra()
        {
            List<string> lines = new List<string>();
            if (Props.freeTraverse)
            {
                lines.Add(Switching
                    ? "HD_TurretMount_Switching".Translate().ToString()
                    : (freeMode ? "HD_TurretMount_ModeFree" : "HD_TurretMount_ModeFixed").Translate().ToString());
            }

            if (RelayPending)
            {
                lines.Add("HD_TurretMount_RelayPendingInspect".Translate(
                    PendingTurnDegrees.ToString("0"),
                    ((int)BaseRelayWorkTicks).ToStringSecondsFromTicks()).ToString());
            }

            return lines.Count == 0 ? null : string.Join("\n", lines);
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            if (RelayPending)
            {
                TurretTraverseUtility.DrawHeading(parent.TrueCenter().ToNative(), pendingAngle, 3f, SimpleColor.Yellow);
            }
        }

        private void BeginRelayTargeting()
        {
            Find.Targeter.BeginTargeting(
                new TargetingParameters
                {
                    canTargetLocations = true,
                    canTargetPawns = false,
                    canTargetBuildings = false,
                    canTargetItems = false
                },
                target =>
                {
                    Vector3 offset = target.Cell.ToVector3Shifted().ToNative() - parent.TrueCenter().ToNative();
                    if (offset.X * offset.X + offset.Z * offset.Z < 0.25f)
                    {
                        return;
                    }

                    pendingAngle = TurretTraverseUtility.Normalize(TurretTraverseUtility.Heading(offset));
                });
        }

        public void CompleteRelay()
        {
            if (!RelayPending)
            {
                return;
            }

            mountAngle = pendingAngle;
            pendingAngle = float.NaN;
            parent.Map?.mapDrawer.MapMeshDirty(parent.Position, MapMeshFlagDefOf.Things);
            if (parent is Building_TurretGun turret && turret.Top != null)
            {
                turret.Top.CurRotation = mountAngle;
            }

            // Crew still standing at the old positions walk to the new ones.
            CompMannable mannable = parent.TryGetComp<CompMannable>();
            if (mannable?.ManningPawn?.jobs != null)
            {
                mannable.ManningPawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        /// <summary>
        /// Continuous map position of a crew post given as a cell offset in the
        /// north-facing frame, turned with the mount.
        /// </summary>
        public Vector3 CrewPosition(IntVec3 northOffset)
        {
            Vector3 northCenter = GenThing.TrueCenter(IntVec3.Zero, Rot4.North, parent.def.Size, 0f).ToNative();
            Vector3 local = new Vector3(northOffset.x + 0.5f, 0f, northOffset.z + 0.5f) - northCenter;
            return parent.TrueCenter().ToNative() + SpatialMath.RotateAroundY(local, MountAngle);
        }

        /// <summary>The cell a crew member stands in for the post, or Invalid to keep the vanilla cell.</summary>
        public IntVec3 CrewCell(IntVec3 northOffset)
        {
            if (LaidInFacing || parent.Map == null)
            {
                return IntVec3.Invalid;
            }

            Vector3 pos = CrewPosition(northOffset);
            IntVec3 cell = new IntVec3((int)MathF.Floor(pos.X), 0, (int)MathF.Floor(pos.Z));
            return cell.InBounds(parent.Map) && !parent.OccupiedRect().Contains(cell) && cell.Standable(parent.Map)
                ? cell
                : IntVec3.Invalid;
        }

        /// <summary>Degrees the pending re-lay turns the mount.</summary>
        public float PendingTurnDegrees => RelayPending
            ? Math.Abs(TurretTraverseUtility.DeltaAngle(MountAngle, pendingAngle))
            : 0f;

        /// <summary>
        /// Work ticks for the pending re-lay at construction speed 1 and the
        /// reference free capacity: a fixed minimum plus time for each degree.
        /// </summary>
        public float BaseRelayWorkTicks => Props.minRelayTicks + Props.relayTicksPerDegree * PendingTurnDegrees;

        /// <summary>
        /// The worker's carrying capacity left after the apparel and weapon they
        /// wear: more free capacity means more strength to spare for the mount.
        /// </summary>
        public float CapacityFactor(Pawn pawn)
        {
            float free = Math.Max(0f, MassUtility.Capacity(pawn) - MassUtility.GearMass(pawn));
            float factor = 0.5f + 0.5f * free / Math.Max(1f, Props.referenceFreeCapacity);
            return Math.Clamp(factor, Props.minCapacityFactor, Props.maxCapacityFactor);
        }

        /// <summary>
        /// Work ticks for <paramref name="pawn"/>: construction skill (through
        /// Construction Speed) and free carrying capacity shorten it.
        /// </summary>
        public int RelayWorkTicks(Pawn pawn)
        {
            float speed = Math.Max(0.1f, pawn.GetStatValue(StatDefOf.ConstructionSpeed)) * CapacityFactor(pawn);
            return Math.Max(1, (int)Math.Ceiling(BaseRelayWorkTicks / speed));
        }

        public static CompTurretMount For(Thing thing) => (thing as ThingWithComps)?.GetComp<CompTurretMount>();
    }

    public class WorkGiver_RelayTurretMount : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            foreach (Building building in pawn.Map.listerBuildings.allBuildingsColonist)
            {
                if (CompTurretMount.For(building)?.RelayPending == true)
                {
                    yield return building;
                }
            }
        }

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            foreach (Building building in pawn.Map.listerBuildings.allBuildingsColonist)
            {
                if (CompTurretMount.For(building)?.RelayPending == true)
                {
                    return false;
                }
            }

            return true;
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            return CompTurretMount.For(thing)?.RelayPending == true
                && thing.Faction == pawn.Faction
                && !thing.IsForbidden(pawn)
                && !thing.IsBurning()
                && pawn.CanReserveAndReach(thing, PathEndMode.Touch, pawn.NormalMaxDanger(), 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            return JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(CompTurretMount.RelayJobDefName), thing);
        }
    }

    public class JobDriver_RelayTurretMount : JobDriver
    {
        private CompTurretMount Mount => CompTurretMount.For(TargetThingA);

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);
            this.FailOn(() => Mount?.RelayPending != true);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil relay = Toils_General.Wait(Mount.RelayWorkTicks(pawn), TargetIndex.A);
            relay.WithProgressBarToilDelay(TargetIndex.A);
            relay.FailOn(() => Mount?.RelayPending != true);
            yield return relay;
            yield return Toils_General.Do(() => Mount?.CompleteRelay());
        }
    }

    /// <summary>Moves the main crew post (vanilla interaction cell) around a re-laid mount.</summary>
    [HarmonyPatch(typeof(Thing), "get_InteractionCell")]
    public static class Patch_Thing_InteractionCell_TurretMount
    {
        public static void Postfix(Thing __instance, ref IntVec3 __result)
        {
            CompTurretMount mount = CompTurretMount.For(__instance);
            if (mount == null)
            {
                return;
            }

            IntVec3 cell = mount.CrewCell(__instance.def.interactionCellOffset);
            if (cell.IsValid)
            {
                __result = cell;
            }
        }
    }

    /// <summary>
    /// Draws crew standing at a re-laid mount at their exact post instead of the
    /// center of the nearest cell, so the crew follows the mount continuously.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_DrawTracker), "get_DrawPos")]
    public static class Patch_PawnDrawTracker_DrawPos_TurretMount
    {
        public static void Postfix(Pawn ___pawn, ref UnityEngine.Vector3 __result)
        {
            Job job = ___pawn?.CurJob;
            if (job == null || !job.targetA.HasThing || ___pawn.pather?.Moving == true)
            {
                return;
            }

            CompTurretMount mount = CompTurretMount.For(job.targetA.Thing);
            if (mount == null || mount.LaidInFacing)
            {
                return;
            }

            IntVec3 offset;
            if (job.def == JobDefOf.ManTurret)
            {
                offset = mount.parent.def.interactionCellOffset;
            }
            else if (job.def.defName == CompMultiCrewTurret.OperateJobDefName
                && mount.parent.GetComp<CompMultiCrewTurret>()?.RoleAt(job.count) is MultiCrewTurretRole role)
            {
                offset = role.interactionOffset;
            }
            else
            {
                return;
            }

            if (___pawn.Position != mount.CrewCell(offset))
            {
                return;
            }

            Vector3 post = mount.CrewPosition(offset);
            __result = new UnityEngine.Vector3(post.X, __result.y, post.Z);
        }
    }

    /// <summary>Prints map-mesh building graphics (such as tripods) at the laid mount angle.</summary>
    [HarmonyPatch(typeof(Graphic), nameof(Graphic.Print))]
    public static class Patch_Graphic_Print_TurretMount
    {
        public static void Prefix(Thing thing, ref float extraRotation)
        {
            CompTurretMount mount = CompTurretMount.For(thing);
            if (mount != null)
            {
                extraRotation += TurretTraverseUtility.DeltaAngle(thing.Rotation.AsAngle, mount.MountAngle);
            }
        }
    }
}
