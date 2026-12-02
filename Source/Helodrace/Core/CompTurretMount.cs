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
        /// <summary>Work ticks to lift the legs, trails or baseplate before they start to turn.</summary>
        public int minRelayTicks = 150;
        /// <summary>Work ticks for each degree the lifted mount is carried round.</summary>
        public float relayTicksPerDegree = 3f;
        /// <summary>Colonists who can carry the mount at once; their work adds up.</summary>
        public int maxRelayWorkers = 2;
        /// <summary>Distance from the center to the carrying hands; 0 derives it from the footprint.</summary>
        public float carryRadius;
        /// <summary>Carrying posts in degrees clockwise from the mount heading, filled in order.</summary>
        public List<float> carryAngles = new List<float> { 180f, 140f, 220f, 100f, 260f, 60f, 300f, 0f };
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
    /// The laid direction of a fixed weapon's legs or trails. Colonists lift it
    /// and carry it round to any heading; the traverse arc, the gun and the crew
    /// positions turn with it.
    /// </summary>
    public class CompTurretMount : ThingComp
    {
        public const string RelayJobDefName = "HD_RelayTurretMount";
        /// <summary>Degrees the mount must turn before the map mesh is printed again.</summary>
        private const float ReprintDegrees = 1.5f;

        private float mountAngle = float.NaN;
        private float pendingAngle = float.NaN;
        private float liftWork;
        private float turnedDegrees;
        private bool freeMode;
        private int switchTicksLeft;
        private float printedAngle = float.NaN;
        private readonly List<CrewReturn> returningCrew = new List<CrewReturn>();

        private int crewReturnDeadline = -1;
        private readonly Dictionary<IntVec3, IntVec3> crewCells = new Dictionary<IntVec3, IntVec3>();
        private float crewCellsAngle = float.NaN;
        private int crewCellsTick = -1;

        /// <summary>A crew member to send back to their post once the re-lay is over.</summary>
        private struct CrewReturn
        {
            public Pawn pawn;
            public JobDef def;
            public int role;
        }

        /// <summary>Ticks the crew waits for the last carriers to let go before being sent back anyway.</summary>
        private const int CrewReturnTimeoutTicks = 120;
        /// <summary>Ticks a crew post assignment is reused before standability is checked again.</summary>
        private const int CrewCellsRefreshTicks = 60;
        /// <summary>How far from its laid position a crew post may move to avoid a shared or blocked cell.</summary>
        private const float CrewCellSearchRadius = 2.9f;

        public CompProperties_TurretMount Props => (CompProperties_TurretMount)props;

        public float MountAngle => float.IsNaN(mountAngle) ? parent.Rotation.AsAngle : mountAngle;
        public bool RelayPending => !float.IsNaN(pendingAngle);
        public float PendingAngle => pendingAngle;
        /// <summary>The mount is off the ground and cannot fire.</summary>
        public bool Lifted => RelayPending && liftWork >= Props.minRelayTicks;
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
                freeMode = false;
                switchTicksLeft = 0;
                ClearRelay();
            }

            printedAngle = MountAngle;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (switchTicksLeft > 0)
            {
                switchTicksLeft--;
            }

            if (returningCrew.Count > 0)
            {
                ReturnCrewToPosts();
            }
        }

        /// <summary>Remembers <paramref name="pawn"/>'s crew post to send them back to after the re-lay.</summary>
        private void QueueReturn(Pawn pawn, JobDef def, int role)
        {
            returningCrew.RemoveAll(entry => entry.pawn == pawn);
            returningCrew.Add(new CrewReturn { pawn = pawn, def = def, role = role });
        }

        /// <summary>
        /// Sends the whole crew back to their posts once the re-lay is finished
        /// or cancelled: those who carried the mount, and those who stayed at
        /// the gun or lost their post while it turned.
        /// </summary>
        private void ReturnCrewToPosts()
        {
            if (RelayPending)
            {
                crewReturnDeadline = -1;
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (crewReturnDeadline < 0)
            {
                crewReturnDeadline = now + CrewReturnTimeoutTicks;
            }

            // The carriers' shared reservation on the gun blocks the crew jobs,
            // so wait until the last of them lets go.
            if (now < crewReturnDeadline)
            {
                foreach (Pawn other in parent.Map.mapPawns.AllPawnsSpawned)
                {
                    if (other.jobs?.curDriver is JobDriver_RelayTurretMount driver && driver.Mount == this)
                    {
                        return;
                    }
                }
            }

            CompMultiCrewTurret crew = parent.GetComp<CompMultiCrewTurret>();
            foreach (CrewReturn entry in returningCrew)
            {
                Pawn pawn = entry.pawn;
                if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Map != parent.Map || pawn.jobs == null)
                {
                    continue;
                }

                // A colonist the player sent elsewhere meanwhile stays on that order.
                Job current = pawn.CurJob;
                if (current != null && current.playerForced && current.targetA.Thing != parent)
                {
                    continue;
                }

                Job job = JobMaker.MakeJob(entry.def, parent);
                if (entry.role >= 0)
                {
                    MultiCrewTurretRole role = crew?.RoleAt(entry.role);
                    if (role == null)
                    {
                        continue;
                    }

                    job.targetB = crew.InteractionCell(role);
                    job.count = entry.role;
                }

                if (current != null && current.def == job.def && current.targetA.Thing == parent
                    && current.count == job.count && current.targetB == job.targetB)
                {
                    continue;
                }

                pawn.jobs.TryTakeOrderedJob(job);
            }

            crewReturnDeadline = -1;
            returningCrew.Clear();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mountAngle, "mountAngle", float.NaN);
            Scribe_Values.Look(ref pendingAngle, "pendingMountAngle", float.NaN);
            Scribe_Values.Look(ref liftWork, "relayLiftWork");
            Scribe_Values.Look(ref turnedDegrees, "relayTurnedDegrees");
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
                defaultDesc = "HD_TurretMount_RelayDesc".Translate(Props.maxRelayWorkers),
                icon = parent.def.uiIcon,
                action = BeginRelayTargeting
            };

            if (RelayPending)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_TurretMount_CancelRelay".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Cancel"),
                    action = CancelRelay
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
                lines.Add((Lifted ? "HD_TurretMount_RelayingInspect" : "HD_TurretMount_RelayPendingInspect").Translate(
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
                    OrderCrewToRelay();
                });
        }

        /// <summary>
        /// The crew already at the gun puts it down and carries the mount round
        /// at once, whatever their work settings, then goes back to their posts.
        /// </summary>
        private void OrderCrewToRelay()
        {
            Map map = parent.Map;
            JobDef relayDef = DefDatabase<JobDef>.GetNamedSilentFail(RelayJobDefName);
            if (map == null || relayDef == null)
            {
                return;
            }

            CompMultiCrewTurret crew = parent.GetComp<CompMultiCrewTurret>();
            Pawn manning = parent.TryGetComp<CompMannable>()?.ManningPawn;
            List<Pawn> operators = new List<Pawn>();
            int carriers = 0;
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                Job job = pawn.CurJob;
                if (job == null || job.targetA.Thing != parent)
                {
                    continue;
                }

                if (pawn.jobs.curDriver is JobDriver_RelayTurretMount)
                {
                    carriers++;
                }
                else if (pawn == manning || job.def.defName == CompMultiCrewTurret.OperateJobDefName)
                {
                    // The gunner goes first: their reservation on the gun would
                    // otherwise keep the carriers from taking hold.
                    operators.Insert(pawn == manning ? 0 : operators.Count, pawn);
                }
            }

            foreach (Pawn pawn in operators)
            {
                Job previous = pawn.CurJob;
                int role = previous.def.defName == CompMultiCrewTurret.OperateJobDefName ? previous.count : -1;
                if (role >= 0 && crew?.RoleAt(role) == null)
                {
                    continue;
                }

                // Every crew member goes back to their post afterwards, whether
                // they carry the mount or stand by.
                QueueReturn(pawn, previous.def, role);
                if (carriers < Props.maxRelayWorkers && pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(relayDef, parent)))
                {
                    carriers++;
                }
            }
        }

        /// <summary>
        /// Orders the mount re-laid to <paramref name="heading"/> (0 north, 90 east)
        /// and sends the crew at the gun to carry it, as the re-lay command does.
        /// </summary>
        public void RequestRelay(float heading)
        {
            pendingAngle = TurretTraverseUtility.Normalize(heading);
            OrderCrewToRelay();
        }

        private void CancelRelay()
        {
            ClearRelay();
            Reprint(true);
        }

        private void ClearRelay()
        {
            pendingAngle = float.NaN;
            liftWork = 0f;
            turnedDegrees = 0f;
        }

        /// <summary>
        /// One tick of <paramref name="pawn"/>'s work: lift the mount first, then
        /// carry it toward the new heading a little at a time.
        /// </summary>
        public void DoRelayWork(Pawn pawn)
        {
            if (!RelayPending)
            {
                return;
            }

            float work = WorkRate(pawn);
            if (liftWork < Props.minRelayTicks)
            {
                float lift = Math.Min(work, Props.minRelayTicks - liftWork);
                liftWork += lift;
                work -= lift;
                if (work <= 0f)
                {
                    return;
                }
            }

            float remaining = TurretTraverseUtility.DeltaAngle(MountAngle, pendingAngle);
            float step = work / Math.Max(0.01f, Props.relayTicksPerDegree);
            if (Math.Abs(remaining) <= step)
            {
                TurnBy(remaining);
                CompleteRelay();
            }
            else
            {
                TurnBy(Math.Sign(remaining) * step);
            }
        }

        /// <summary>Turns the mount, and the gun on it, by <paramref name="degrees"/>.</summary>
        private void TurnBy(float degrees)
        {
            if (degrees == 0f)
            {
                return;
            }

            mountAngle = TurretTraverseUtility.Normalize(MountAngle + degrees);
            turnedDegrees += Math.Abs(degrees);
            TurretTop top = AnimatedTurretUtility.Top(parent);
            if (top != null)
            {
                top.CurRotation = TurretTraverseUtility.Normalize(top.CurRotation + degrees);
            }

            Reprint(false);
        }

        private void Reprint(bool force)
        {
            if (parent.Map == null)
            {
                return;
            }

            if (force || float.IsNaN(printedAngle)
                || Math.Abs(TurretTraverseUtility.DeltaAngle(printedAngle, MountAngle)) >= ReprintDegrees)
            {
                printedAngle = MountAngle;
                parent.Map.mapDrawer.MapMeshDirty(parent.Position, MapMeshFlagDefOf.Things);
            }
        }

        private void CompleteRelay()
        {
            ClearRelay();
            Reprint(true);

            // Crew who stayed at the old positions walk to the new ones.
            Pawn manning = parent.TryGetComp<CompMannable>()?.ManningPawn;
            if (manning?.jobs != null && !(manning.jobs.curDriver is JobDriver_RelayTurretMount))
            {
                manning.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        /// <summary>Share of the whole re-lay done so far, lifting included.</summary>
        public float RelayProgress
        {
            get
            {
                float total = Props.minRelayTicks + Props.relayTicksPerDegree * (turnedDegrees + PendingTurnDegrees);
                float done = Math.Min(liftWork, Props.minRelayTicks) + Props.relayTicksPerDegree * turnedDegrees;
                return total <= 0f ? 1f : Math.Clamp(done / total, 0f, 1f);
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

        /// <summary>
        /// The cell a crew member stands in for the post, or Invalid to keep the
        /// vanilla cell. Every post of the weapon gets its own cell: when two
        /// laid posts fall into one cell, or a post's cell is blocked, the later
        /// post takes the nearest free standable cell instead.
        /// </summary>
        public IntVec3 CrewCell(IntVec3 northOffset)
        {
            if (LaidInFacing || parent.Map == null)
            {
                return IntVec3.Invalid;
            }

            int now = Find.TickManager.TicksGame;
            if (crewCellsAngle != MountAngle || now - crewCellsTick >= CrewCellsRefreshTicks || now < crewCellsTick)
            {
                AssignCrewCells();
                crewCellsAngle = MountAngle;
                crewCellsTick = now;
            }

            return crewCells.TryGetValue(northOffset, out IntVec3 cell) ? cell : IntVec3.Invalid;
        }

        private void AssignCrewCells()
        {
            crewCells.Clear();
            List<IntVec3> posts = new List<IntVec3>();
            if (parent.def.hasInteractionCell)
            {
                posts.Add(parent.def.interactionCellOffset);
            }

            CompMultiCrewTurret crew = parent.GetComp<CompMultiCrewTurret>();
            if (crew != null)
            {
                foreach (MultiCrewTurretRole role in crew.Roles)
                {
                    if (role != null && !posts.Contains(role.interactionOffset))
                    {
                        posts.Add(role.interactionOffset);
                    }
                }
            }

            HashSet<IntVec3> taken = new HashSet<IntVec3>();
            foreach (IntVec3 offset in posts)
            {
                Vector3 pos = CrewPosition(offset);
                IntVec3 laid = new IntVec3((int)MathF.Floor(pos.X), 0, (int)MathF.Floor(pos.Z));
                IntVec3 best = IntVec3.Invalid;
                float bestDistance = float.MaxValue;
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(laid, CrewCellSearchRadius, true))
                {
                    if (taken.Contains(cell) || !IsCrewStandable(cell))
                    {
                        continue;
                    }

                    float dx = cell.x + 0.5f - pos.X;
                    float dz = cell.z + 0.5f - pos.Z;
                    float distance = dx * dx + dz * dz;
                    if (distance < bestDistance)
                    {
                        best = cell;
                        bestDistance = distance;
                    }
                }

                if (best.IsValid)
                {
                    taken.Add(best);
                    crewCells[offset] = best;
                }
            }
        }

        private bool IsCrewStandable(IntVec3 cell) =>
            cell.InBounds(parent.Map) && !parent.OccupiedRect().Contains(cell) && cell.Standable(parent.Map);

        /// <summary>Where the hands of the colonist in carrying post <paramref name="slot"/> hold the mount.</summary>
        public Vector3 CarryPosition(int slot)
        {
            List<float> angles = Props.carryAngles;
            float relative = angles == null || angles.Count == 0 ? 180f : angles[Math.Max(0, slot) % angles.Count];
            float radius = Props.carryRadius > 0f
                ? Props.carryRadius
                : Math.Max(parent.def.size.x, parent.def.size.z) * 0.5f + 0.35f;
            return parent.TrueCenter().ToNative() + SpatialMath.RotateAroundY(new Vector3(0f, 0f, radius), MountAngle + relative);
        }

        /// <summary>The cell to stand in for carrying post <paramref name="slot"/>, or Invalid.</summary>
        public IntVec3 CarryCell(int slot) => parent.Map == null ? IntVec3.Invalid : StandableCellAt(CarryPosition(slot));

        private IntVec3 StandableCellAt(Vector3 pos)
        {
            IntVec3 cell = new IntVec3((int)MathF.Floor(pos.X), 0, (int)MathF.Floor(pos.Z));
            return IsCrewStandable(cell) ? cell : IntVec3.Invalid;
        }

        /// <summary>The lowest carrying post no other colonist holds.</summary>
        public int FreeCarrySlot(Pawn pawn)
        {
            HashSet<int> taken = new HashSet<int>();
            foreach (Pawn other in parent.Map.mapPawns.AllPawnsSpawned)
            {
                if (other != pawn && other.jobs?.curDriver is JobDriver_RelayTurretMount driver && driver.Mount == this)
                {
                    taken.Add(driver.Slot);
                }
            }

            int slot = 0;
            while (taken.Contains(slot))
            {
                slot++;
            }

            return slot;
        }

        /// <summary>Degrees the pending re-lay still has to turn the mount.</summary>
        public float PendingTurnDegrees => RelayPending
            ? Math.Abs(TurretTraverseUtility.DeltaAngle(MountAngle, pendingAngle))
            : 0f;

        /// <summary>
        /// Work ticks left for the pending re-lay for one worker at construction
        /// speed 1 and the reference free capacity.
        /// </summary>
        public float BaseRelayWorkTicks =>
            Math.Max(0f, Props.minRelayTicks - liftWork) + Props.relayTicksPerDegree * PendingTurnDegrees;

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
        /// Work <paramref name="pawn"/> adds each tick: construction skill (through
        /// Construction Speed) and free carrying capacity raise it.
        /// </summary>
        public float WorkRate(Pawn pawn) =>
            Math.Max(0.1f, pawn.GetStatValue(StatDefOf.ConstructionSpeed)) * CapacityFactor(pawn);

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
            CompTurretMount mount = CompTurretMount.For(thing);
            return mount?.RelayPending == true
                && thing.Faction == pawn.Faction
                && !thing.IsForbidden(pawn)
                && !thing.IsBurning()
                && pawn.CanReserveAndReach(thing, PathEndMode.Touch, pawn.NormalMaxDanger(), mount.Props.maxRelayWorkers, 0, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            return JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(CompTurretMount.RelayJobDefName), thing);
        }
    }

    /// <summary>
    /// A colonist takes a carrying post on the mount, lifts it with the others
    /// and walks it round to the new heading.
    /// </summary>
    public class JobDriver_RelayTurretMount : JobDriver
    {
        private int slot = -1;
        private bool carrying;

        public CompTurretMount Mount => CompTurretMount.For(TargetThingA);
        public int Slot => slot;
        /// <summary>The colonist is holding the mount at their carrying post.</summary>
        public bool Carrying => carrying;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref slot, "carrySlot", -1);
            Scribe_Values.Look(ref carrying, "carrying");
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, Mount?.Props.maxRelayWorkers ?? 1, 0, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);
            Toil approach = ToilMaker.MakeToil("GotoCarryPost");
            approach.initAction = () =>
            {
                if (slot < 0)
                {
                    slot = Mount.FreeCarrySlot(pawn);
                }

                IntVec3 post = Mount.CarryCell(slot);
                if (post.IsValid && pawn.CanReach(post, PathEndMode.OnCell, pawn.NormalMaxDanger()))
                {
                    pawn.pather.StartPath(post, PathEndMode.OnCell);
                }
                else
                {
                    pawn.pather.StartPath(TargetThingA, PathEndMode.Touch);
                }
            };
            approach.AddPreTickAction(() =>
            {
                if (Mount?.RelayPending != true)
                {
                    pawn.pather.StopDead();
                    EndJobWith(JobCondition.Succeeded);
                }
            });
            approach.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            yield return approach;

            Toil carry = ToilMaker.MakeToil("CarryMount");
            carry.initAction = () => carrying = true;
            carry.tickAction = () =>
            {
                CompTurretMount mount = Mount;
                if (mount?.RelayPending != true)
                {
                    ReadyForNextToil();
                    return;
                }

                mount.DoRelayWork(pawn);
                FollowCarryPost(mount);
                pawn.rotationTracker.FaceCell(TargetThingA.Position);
                if (mount.RelayPending != true)
                {
                    ReadyForNextToil();
                }
            };
            carry.handlingFacing = true;
            carry.defaultCompleteMode = ToilCompleteMode.Never;
            carry.WithProgressBar(TargetIndex.A, () => Mount?.RelayProgress ?? 1f);
            carry.AddFinishAction(() => carrying = false);
            yield return carry;
        }

        /// <summary>Steps into the next cell as the carrying post swings round.</summary>
        private void FollowCarryPost(CompTurretMount mount)
        {
            IntVec3 cell = mount.CarryCell(slot);
            if (cell.IsValid && cell != pawn.Position && cell.AdjacentTo8Way(pawn.Position))
            {
                pawn.Position = cell;
            }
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
        /// <summary>Furthest a carrier is drawn from its cell, so a blocked post never shows it inside a wall.</summary>
        private const float MaxCarryDrawOffset = 1.2f;

        public static void Postfix(Pawn ___pawn, ref UnityEngine.Vector3 __result)
        {
            Job job = ___pawn?.CurJob;
            if (job == null || !job.targetA.HasThing || ___pawn.pather?.Moving == true)
            {
                return;
            }

            CompTurretMount mount = CompTurretMount.For(job.targetA.Thing);
            if (mount == null)
            {
                return;
            }

            if (___pawn.jobs?.curDriver is JobDriver_RelayTurretMount carrier)
            {
                // Carriers are drawn holding their post on the mount as it swings round.
                if (carrier.Carrying)
                {
                    Vector3 hands = mount.CarryPosition(carrier.Slot);
                    float dx = hands.X - (___pawn.Position.x + 0.5f);
                    float dz = hands.Z - (___pawn.Position.z + 0.5f);
                    if (dx * dx + dz * dz <= MaxCarryDrawOffset * MaxCarryDrawOffset)
                    {
                        __result = new UnityEngine.Vector3(hands.X, __result.y, hands.Z);
                    }
                }

                return;
            }

            if (mount.LaidInFacing)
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

            // A post moved to a neighbouring cell to keep clear of another
            // post is drawn in its own cell.
            Vector3 post = mount.CrewPosition(offset);
            if ((int)MathF.Floor(post.X) != ___pawn.Position.x || (int)MathF.Floor(post.Z) != ___pawn.Position.z)
            {
                return;
            }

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
