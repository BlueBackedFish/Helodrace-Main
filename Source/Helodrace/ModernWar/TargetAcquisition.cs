using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Verse;
using Verse.AI;

namespace Helodrace
{
    /// <summary>
    /// What a target acquisition device measures with. <see cref="quality"/> is the device's best accuracy (0-1);
    /// the operator's eye and skill scale it. <see cref="range"/> limits the distance from the device to the point
    /// (0: no limit; devices held by a pawn also need sight of the point).
    /// </summary>
    public sealed class TargetAcquisitionDeviceExtension : DefModExtension
    {
        public float quality = 0.9f;
        public float range;
    }

    /// <summary>
    /// An acquired target: the point the operator chose and the true position the measurement actually fixed. The
    /// gap between them comes from the acquisition quality and is drawn once, at acquisition.
    /// </summary>
    public sealed class AcquiredTarget : IExposable
    {
        public IntVec3 designated = IntVec3.Invalid;
        public IntVec3 actual = IntVec3.Invalid;
        public float quality;
        public Faction faction;
        public int acquiredTick;

        public IntVec3 Offset => actual - designated;

        public void ExposeData()
        {
            Scribe_Values.Look(ref designated, "designated", IntVec3.Invalid);
            Scribe_Values.Look(ref actual, "actual", IntVec3.Invalid);
            Scribe_Values.Look(ref quality, "quality");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref acquiredTick, "acquiredTick");
        }
    }

    /// <summary>
    /// Target acquisition: an operator with a device measures a chosen point. Indirect fire (mortars and artillery,
    /// and long-range fire) aimed within <see cref="Radius"/> of an acquired point of its own faction ignores the
    /// gun crew's own aim, scatters less (<see cref="CenterScatterFactor"/> at the point to
    /// <see cref="EdgeScatterFactor"/> at the edge) and is laid on the true acquired position: shells land around
    /// the aim point moved by the acquisition's error.
    /// </summary>
    public static class TargetAcquisition
    {
        public const string JobDefName = "HD_AcquireTarget";
        public const float Radius = 8f;
        public const float CenterScatterFactor = 0.35f;
        public const float EdgeScatterFactor = 0.7f;
        /// <summary>Error radius of a measurement with quality 0; it shrinks linearly to 0 at quality 1.</summary>
        public const float ErrorCellsAtZeroQuality = 20f;
        public const int WorkTicks = 240;
        public const int DurationTicks = GenDate.TicksPerDay;
        public const float OperatorFactorAtSkillZero = 0.6f;

        private static JobDef jobDef;

        public static JobDef JobDef => jobDef ??= DefDatabase<JobDef>.GetNamed(JobDefName);

        public static float ErrorRadius(float quality) => (1f - Mathf.Clamp01(quality)) * ErrorCellsAtZeroQuality;

        /// <summary>The operator's share of the quality: Shooting skill (0.6 at skill 0 to 1 at skill 20) and sight.</summary>
        public static float OperatorFactor(Pawn pawn)
        {
            if (pawn == null)
            {
                return 0f;
            }
            int skill = pawn.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0;
            float sight = pawn.health?.capacities?.GetLevel(PawnCapacityDefOf.Sight) ?? 1f;
            float aim = OperatorFactorAtSkillZero + (1f - OperatorFactorAtSkillZero) * Mathf.Clamp01(skill / 20f);
            return aim * Mathf.Clamp01(sight);
        }

        public static float Quality(Pawn pawn, Thing device)
        {
            TargetAcquisitionDeviceExtension props = DeviceProps(device);
            return props == null ? 0f : Mathf.Clamp(props.quality * OperatorFactor(pawn), 0.05f, 1f);
        }

        public static List<AcquiredTarget> Points(Map map) =>
            map?.GetComponent<MapComponent_TargetAcquisition>()?.Points ?? new List<AcquiredTarget>();

        /// <summary>Records a measurement of <paramref name="designated"/>; the true position is fixed here, at random within the error radius.</summary>
        public static AcquiredTarget Register(Map map, IntVec3 designated, float quality, Faction faction)
        {
            MapComponent_TargetAcquisition store = map?.GetComponent<MapComponent_TargetAcquisition>();
            if (store == null || !designated.InBounds(map))
            {
                return null;
            }

            float error = ErrorRadius(quality) * Mathf.Sqrt(Rand.Value);
            float angle = Rand.Range(0f, Mathf.PI * 2f);
            IntVec3 actual = new IntVec3(designated.x + Mathf.RoundToInt(Mathf.Cos(angle) * error), 0,
                designated.z + Mathf.RoundToInt(Mathf.Sin(angle) * error)).ClampInsideMap(map);
            store.Points.RemoveAll(point => point.faction == faction && point.designated.InHorDistOf(designated, Radius));
            AcquiredTarget target = new AcquiredTarget
            {
                designated = designated,
                actual = actual,
                quality = quality,
                faction = faction,
                acquiredTick = Find.TickManager.TicksGame
            };
            store.Points.Add(target);
            return target;
        }

        /// <summary>The faction's acquired point nearest <paramref name="aim"/> within <see cref="Radius"/>, and the scatter factor there.</summary>
        public static bool TryGetPoint(Map map, IntVec3 aim, Faction faction, out AcquiredTarget point, out float scatterFactor)
        {
            point = null;
            scatterFactor = 1f;
            if (map == null || !aim.IsValid)
            {
                return false;
            }

            float best = Radius * Radius;
            foreach (AcquiredTarget candidate in Points(map))
            {
                if (faction != null && candidate.faction != faction)
                {
                    continue;
                }
                float distance = candidate.designated.DistanceToSquared(aim);
                if (distance <= best)
                {
                    best = distance;
                    point = candidate;
                }
            }
            if (point == null)
            {
                return false;
            }
            scatterFactor = CenterScatterFactor + (EdgeScatterFactor - CenterScatterFactor) * Mathf.Clamp01(Mathf.Sqrt(best) / Radius);
            return true;
        }

        // ---- Devices -------------------------------------------------------------------------------------------

        /// <summary>
        /// The device figures for a held device, a flying FPV with the acquisition module, a flying RQ-11, or a
        /// computer that flies the MQ-1, or the MQ-1 itself (null: not an acquisition device).
        /// </summary>
        public static TargetAcquisitionDeviceExtension DeviceProps(Thing device)
        {
            switch (device)
            {
                case null:
                    return null;
                case FpvDrone fpv:
                    return fpv.Module == FpvModule.TargetAcquisition
                        ? FpvModules.ItemDef(FpvModule.TargetAcquisition)?.GetModExtension<TargetAcquisitionDeviceExtension>()
                        : null;
                case RavenUav _:
                    return DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.ItemDefName)?.GetModExtension<TargetAcquisitionDeviceExtension>();
            }
            if (device is PredatorUav || device.TryGetComp<CompMq1GroundStation>() != null)
            {
                return DefDatabase<ThingDef>.GetNamedSilentFail(Building_Mq1.DefName)?.GetModExtension<TargetAcquisitionDeviceExtension>();
            }
            return device.def.GetModExtension<TargetAcquisitionDeviceExtension>();
        }

        /// <summary>The flying MQ-1 a ground station on its home map controls, wherever it is.</summary>
        public static PredatorUav StationAircraft(Thing station)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (station?.Map == null || flyingDef == null)
            {
                return null;
            }
            foreach (Map map in Find.Maps)
            {
                foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
                {
                    if (thing is PredatorUav uav && uav.Spawned && uav.OwnerFaction == station.Faction && uav.HomeMap == station.Map)
                    {
                        return uav;
                    }
                }
            }
            return null;
        }

        /// <summary>A powered ground station of the faction on the map, for an operator to work the MQ-1 from.</summary>
        public static Thing GroundStation(Map map, Faction faction)
        {
            if (map == null)
            {
                return null;
            }
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building.Faction == faction && building.TryGetComp<CompMq1GroundStation>() != null
                    && building.TryGetComp<CompPowerTrader>()?.PowerOn != false)
                {
                    return building;
                }
            }
            return null;
        }

        /// <summary>The map the device looks at: the MQ-1's map for a ground station, else the device's own.</summary>
        public static Map PointMap(Thing device)
        {
            if (device != null && device.TryGetComp<CompMq1GroundStation>() != null)
            {
                return StationAircraft(device)?.Map;
            }
            return device?.MapHeld;
        }

        public static bool HoldsDevice(Pawn pawn, Thing device)
        {
            if (pawn == null || device == null)
            {
                return false;
            }
            return device.ParentHolder switch
            {
                Pawn_ApparelTracker apparel => apparel.pawn == pawn,
                Pawn_EquipmentTracker equipment => equipment.pawn == pawn,
                Pawn_InventoryTracker inventory => inventory.pawn == pawn,
                _ => false
            };
        }

        /// <summary>The best acquisition device the pawn holds.</summary>
        public static Thing HeldDevice(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }
            IEnumerable<Thing> held = (pawn.apparel?.WornApparel ?? Enumerable.Empty<Apparel>()).Cast<Thing>()
                .Concat(pawn.equipment?.AllEquipmentListForReading ?? Enumerable.Empty<ThingWithComps>())
                .Concat(pawn.inventory?.innerContainer ?? Enumerable.Empty<Thing>());
            return held.Where(thing => thing.def.GetModExtension<TargetAcquisitionDeviceExtension>() != null)
                .OrderByDescending(thing => thing.def.GetModExtension<TargetAcquisitionDeviceExtension>().quality)
                .FirstOrDefault();
        }

        /// <summary>Whether <paramref name="pawn"/> can measure <paramref name="point"/> on <paramref name="map"/> with <paramref name="device"/> now.</summary>
        public static bool CanAcquire(Pawn pawn, Thing device, IntVec3 point, Map map, out string reason)
        {
            reason = null;
            TargetAcquisitionDeviceExtension props = DeviceProps(device);
            if (pawn == null || !pawn.Spawned || pawn.Downed || pawn.InMentalState || props == null)
            {
                reason = "HD_Acquire_NoDevice".Translate().ToString();
                return false;
            }
            if (map == null || !point.InBounds(map) || point.Fogged(map))
            {
                reason = "HD_Acquire_Unseen".Translate().ToString();
                return false;
            }

            IntVec3 from;
            switch (device)
            {
                case FpvDrone fpv:
                    if (!fpv.Spawned || fpv.Map != map || !fpv.IsSpotting || pawn.Map != map)
                    {
                        reason = "HD_Acquire_DroneNotReady".Translate().ToString();
                        return false;
                    }
                    from = fpv.Position;
                    break;
                case RavenUav raven:
                    if (!raven.Spawned || raven.Map != map || !raven.CanTakeCommands || raven.Operator != pawn)
                    {
                        reason = "HD_Acquire_DroneNotReady".Translate().ToString();
                        return false;
                    }
                    from = raven.Position;
                    break;
                default:
                    if (device.TryGetComp<CompMq1GroundStation>() != null)
                    {
                        PredatorUav uav = StationAircraft(device);
                        if (uav == null || uav.Map != map || !uav.CanTakeCommands || device.TryGetComp<CompPowerTrader>()?.PowerOn == false)
                        {
                            reason = "HD_Acquire_DroneNotReady".Translate().ToString();
                            return false;
                        }
                        if (pawn.Map != device.Map || !pawn.CanReach(device, device.def.hasInteractionCell ? PathEndMode.InteractionCell : PathEndMode.Touch, Danger.Deadly))
                        {
                            reason = "HD_Acquire_CannotReachStation".Translate().ToString();
                            return false;
                        }
                        from = uav.Position;
                        break;
                    }
                    if (!HoldsDevice(pawn, device) || pawn.Map != map || !GenSight.LineOfSight(pawn.Position, point, map, true))
                    {
                        reason = "HD_Acquire_NoSight".Translate().ToString();
                        return false;
                    }
                    from = pawn.Position;
                    break;
            }

            if (props.range > 0f && !from.InHorDistOf(point, props.range))
            {
                reason = "HD_Acquire_OutOfRange".Translate(props.range.ToString("0")).ToString();
                return false;
            }
            return true;
        }

        public static void Order(Pawn pawn, Thing device, IntVec3 point, Map map)
        {
            Job job = JobMaker.MakeJob(JobDef, device);
            job.globalTarget = new GlobalTargetInfo(point, map);
            job.playerForced = true;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        // ---- Commands ------------------------------------------------------------------------------------------

        /// <summary>
        /// Set by an integration whose artillery does not read acquired points (another mod's indirect-fire model owns
        /// the scatter): returns why the measurement is off. While it returns text the command is shown disabled.
        /// </summary>
        public static Func<string> DisabledReason;

        public static Command_Action Command(Thing device, Action action)
        {
            string disabled = DisabledReason?.Invoke();
            if (!disabled.NullOrEmpty())
            {
                Command_Action off = new Command_Action
                {
                    defaultLabel = "HD_Acquire_Label".Translate().ToString(),
                    defaultDesc = disabled,
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                    action = action
                };
                off.Disable(disabled);
                return off;
            }
            TargetAcquisitionDeviceExtension props = DeviceProps(device);
            string range = props == null || props.range <= 0f
                ? "HD_Acquire_RangeUnlimited".Translate().ToString()
                : "HD_Acquire_RangeCells".Translate(props.range.ToString("0")).ToString();
            return new Command_Action
            {
                defaultLabel = "HD_Acquire_Label".Translate().ToString(),
                defaultDesc = "HD_Acquire_Desc".Translate(range, Radius.ToString("0"), (props?.quality ?? 0f).ToStringPercent(),
                    ErrorCellsAtZeroQuality.ToString("0")).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                action = action
            };
        }

        /// <summary>Picks a point; <paramref name="chosen"/> then orders an operator.</summary>
        public static void BeginTargeting(Map map, IntVec3 rangeCenter, float range, Action<IntVec3> chosen)
        {
            if (map == null)
            {
                return;
            }
            if (Find.CurrentMap != map)
            {
                Current.Game.CurrentMap = map;
            }
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = true,
                canTargetBuildings = true,
                canTargetItems = true,
                validator = target => target.Cell.InBounds(map) && !target.Cell.Fogged(map)
                    && (range <= 0f || !rangeCenter.IsValid || target.Cell.InHorDistOf(rangeCenter, range))
            }, target => chosen(target.Cell), target =>
            {
                if (range > 0f && rangeCenter.IsValid)
                {
                    GenDraw.DrawRadiusRing(rangeCenter, range);
                }
            });
        }

        /// <summary>A float menu of colonists to work a remote device, each with the quality they would get.</summary>
        public static void ChooseOperator(Map operatorMap, Thing device, IntVec3 point, Map pointMap)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (Pawn pawn in operatorMap.mapPawns.FreeColonistsSpawned.OrderByDescending(pawn => Quality(pawn, device)))
            {
                Pawn local = pawn;
                string label = "HD_Acquire_OperatorOption".Translate(pawn.LabelShort, Quality(pawn, device).ToStringPercent()).ToString();
                options.Add(CanAcquire(pawn, device, point, pointMap, out string reason)
                    ? new FloatMenuOption(label, () => Order(local, device, point, pointMap))
                    : new FloatMenuOption(label + " (" + reason + ")", null));
            }
            if (options.Count == 0)
            {
                Messages.Message("HD_Acquire_NoOperator".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        /// <summary>Command on a colonist holding a rangefinder or a laser designator with one.</summary>
        public static IEnumerable<Gizmo> HeldGizmos(Pawn pawn, Thing device)
        {
            yield return Command(device, () =>
            {
                Map map = pawn.Map;
                BeginTargeting(map, IntVec3.Invalid, 0f, point =>
                {
                    // Of the selected colonists who can see the point, the one who would measure it best.
                    Pawn best = Find.Selector.SelectedPawns.Append(pawn).Distinct()
                        .Select(candidate => (candidate, device: HeldDevice(candidate)))
                        .Where(pair => pair.device != null && CanAcquire(pair.candidate, pair.device, point, map, out _))
                        .OrderByDescending(pair => Quality(pair.candidate, pair.device))
                        .Select(pair => pair.candidate).FirstOrDefault();
                    if (best == null)
                    {
                        CanAcquire(pawn, device, point, map, out string reason);
                        Messages.Message(reason ?? "HD_Acquire_NoSight".Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    Order(best, HeldDevice(best), point, map);
                });
            });
        }
    }

    /// <summary>Measures the point for <see cref="TargetAcquisition.WorkTicks"/> and registers it.</summary>
    public sealed class JobDriver_AcquireTarget : JobDriver
    {
        private Thing Device => job.targetA.Thing;
        private IntVec3 Point => job.globalTarget.Cell;
        private Map PointMap => job.globalTarget.Map;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Thing station = Device != null && Device.TryGetComp<CompMq1GroundStation>() != null ? Device : null;
            if (station != null)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.A, station.def.hasInteractionCell ? PathEndMode.InteractionCell : PathEndMode.Touch);
            }

            Toil measure = new Toil
            {
                initAction = () => pawn.pather?.StopDead(),
                tickAction = () =>
                {
                    if (!TargetAcquisition.CanAcquire(pawn, Device, Point, PointMap, out string reason))
                    {
                        Messages.Message("HD_Acquire_Failed".Translate(pawn.LabelShort, reason, pawn), pawn, MessageTypeDefOf.RejectInput, false);
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }
                    if (station != null)
                    {
                        pawn.rotationTracker.FaceTarget(station);
                    }
                    else if (PointMap == pawn.Map)
                    {
                        pawn.rotationTracker.FaceCell(Point);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Delay,
                defaultDuration = TargetAcquisition.WorkTicks,
                handlingFacing = true,
                socialMode = RandomSocialMode.Off
            };
            measure.WithProgressBarToilDelay(station != null ? TargetIndex.A : TargetIndex.None);
            yield return measure;

            yield return new Toil
            {
                initAction = () =>
                {
                    float quality = TargetAcquisition.Quality(pawn, Device);
                    if (TargetAcquisition.Register(PointMap, Point, quality, pawn.Faction) != null)
                    {
                        Messages.Message("HD_Acquire_Done".Translate(pawn.LabelShort, quality.ToStringPercent(), pawn),
                            new TargetInfo(Point, PointMap), MessageTypeDefOf.PositiveEvent, false);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }
    }

    /// <summary>The map's acquired points: saved, expired after a day, drawn for the player.</summary>
    public sealed class MapComponent_TargetAcquisition : MapComponent
    {
        private List<AcquiredTarget> points = new List<AcquiredTarget>();

        public MapComponent_TargetAcquisition(Map map) : base(map)
        {
        }

        public List<AcquiredTarget> Points => points;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref points, "acquiredTargets", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                points ??= new List<AcquiredTarget>();
                points.RemoveAll(point => point == null || !point.designated.IsValid);
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            int now = Find.TickManager.TicksGame;
            if (now % 250 == 0)
            {
                points.RemoveAll(point => now - point.acquiredTick > TargetAcquisition.DurationTicks);
            }
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            if (Find.CurrentMap != map)
            {
                return;
            }
            bool showRadius = Find.Targeter.IsTargeting || Find.Selector.SingleSelectedThing is Building_Turret turret && turret.def.building.IsMortar;
            foreach (AcquiredTarget point in points)
            {
                if (point.faction != Faction.OfPlayer)
                {
                    continue;
                }
                // The player sees the point they chose, not where the measurement really landed.
                GenDraw.DrawTargetHighlight(point.designated);
                if (showRadius)
                {
                    GenDraw.DrawRadiusRing(point.designated, TargetAcquisition.Radius);
                }
            }
        }
    }

    /// <summary>Remembers the indirect-fire shot being cast and the acquired point it is aimed at.</summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition
    {
        [ThreadStatic] internal static Map shotMap;
        [ThreadStatic] internal static AcquiredTarget shotPoint;
        [ThreadStatic] internal static float shotFactor;

        public static void Prefix(Verb_LaunchProjectile __instance)
        {
            shotMap = null;
            shotPoint = null;
            shotFactor = 1f;
            Thing caster = __instance?.Caster;
            // Only guns firing indirectly (mortars and artillery); grenades and direct fire are unaffected.
            if (caster is not Building_Turret || caster.def.building?.IsMortar != true || caster.Map == null)
            {
                return;
            }
            if (TargetAcquisition.TryGetPoint(caster.Map, __instance.CurrentTarget.Cell, caster.Faction, out AcquiredTarget point, out float factor))
            {
                shotMap = caster.Map;
                shotPoint = point;
                shotFactor = factor;
            }
        }

        public static void Finalizer()
        {
            shotMap = null;
            shotPoint = null;
            shotFactor = 1f;
        }
    }

    /// <summary>On an acquired point the gunner's own aim (MortarMissRadiusFactor) no longer widens or narrows the scatter.</summary>
    [HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.GetForceMissFactorFor))]
    public static class Patch_VerbProperties_GetForceMissFactorFor_TargetAcquisition
    {
        public static void Postfix(ref float __result)
        {
            if (Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotPoint != null)
            {
                __result = 1f;
            }
        }
    }

    [HarmonyPatch(typeof(VerbUtility), nameof(VerbUtility.CalculateAdjustedForcedMiss))]
    public static class Patch_VerbUtility_CalculateAdjustedForcedMiss_TargetAcquisition
    {
        public static void Postfix(ref float __result)
        {
            if (Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotPoint != null)
            {
                __result *= Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotFactor;
            }
        }
    }

    /// <summary>The shell's scatter is laid around the true acquired position: the aim moved by the acquisition error.</summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "GetForcedMissTarget")]
    public static class Patch_VerbLaunchProjectile_GetForcedMissTarget_TargetAcquisition
    {
        public static void Postfix(ref IntVec3 __result)
        {
            AcquiredTarget point = Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotPoint;
            Map map = Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotMap;
            if (point != null && map != null)
            {
                __result = (__result + point.Offset).ClampInsideMap(map);
            }
        }
    }

    [HarmonyPatch(typeof(LongRangeFireUtility), nameof(LongRangeFireUtility.ScatterCell))]
    public static class Patch_LongRangeFire_ScatterCell_TargetAcquisition
    {
        public static void Prefix(ref IntVec3 center, Map map, ref float radius)
        {
            if (TargetAcquisition.TryGetPoint(map, center, null, out AcquiredTarget point, out float factor))
            {
                center = (center + point.Offset).ClampInsideMap(map);
                radius *= factor;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos_TargetAcquisition
    {
        public static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance != null && __instance.IsColonistPlayerControlled && TargetAcquisition.HeldDevice(__instance) is Thing device)
            {
                __result = __result.Concat(TargetAcquisition.HeldGizmos(__instance, device));
            }
        }
    }
}
