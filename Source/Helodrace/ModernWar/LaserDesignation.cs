using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;
using Verse;
using Verse.AI;

namespace Helodrace
{
    /// <summary>
    /// A laser spot: a pawn holding a laser designator on a person, an object or a cell. Close air support in laser
    /// guidance, AGM-114K Hellfires and target acquisition all read spots from <see cref="LaserDesignation"/>.
    /// </summary>
    public readonly struct LaserSpot
    {
        public readonly Pawn Designator;
        public readonly LocalTargetInfo Target;
        public readonly Thing Device;
        public readonly HelodCasLaserDesignatorExtension Props;

        public LaserSpot(Pawn designator, LocalTargetInfo target, Thing device, HelodCasLaserDesignatorExtension props)
        {
            Designator = designator;
            Target = target;
            Device = device;
            Props = props;
        }

        public bool IsValid => Designator != null;
        public Map Map => Designator?.Map;
        public Faction Faction => Designator?.Faction;
        /// <summary>The marked cell; on a person or object it moves with them.</summary>
        public IntVec3 Cell => Target.Cell;
        public Vector3 Center => Target.CenterVector3.ToNative();
    }

    /// <summary>
    /// Laser designation: a pawn carrying a laser designator lases a person, object or cell with an ordered job and
    /// keeps the spot on it while it stays in sight. The spot lives exactly as long as that job.
    /// </summary>
    public static class LaserDesignation
    {
        public const string JobDefName = "HD_LaserDesignate";
        /// <summary>Clicking within this many cells of a spot picks that spot (CAS and MQ-1 targeting).</summary>
        public const float SnapRadius = 2.9f;

        private static JobDef jobDef;

        public static JobDef JobDef => jobDef ??= DefDatabase<JobDef>.GetNamed(JobDefName);

        public static List<LaserSpot> Spots(Map map)
        {
            return map?.GetComponent<MapComponent_LaserSpots>()?.Spots ?? new List<LaserSpot>();
        }

        public static bool AnySpot(Map map, Faction faction)
        {
            List<LaserSpot> spots = Spots(map);
            for (int i = 0; i < spots.Count; i++)
            {
                if (faction == null || spots[i].Faction == faction)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The spot <paramref name="pawn"/> is holding right now, checked live.</summary>
        public static bool TryGetSpotOf(Pawn pawn, out LaserSpot spot)
        {
            spot = default;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.CurJobDef != JobDef)
            {
                return false;
            }

            LocalTargetInfo target = pawn.CurJob.targetA;
            if (!IsLasable(pawn.Map, target) || !HasSight(pawn, target)
                || !TryGetBestLaserDesignatorThing(pawn, out Thing device, out HelodCasLaserDesignatorExtension props))
            {
                return false;
            }

            spot = new LaserSpot(pawn, target, device, props);
            return true;
        }

        /// <summary>The nearest spot within <paramref name="radius"/> of <paramref name="cell"/>.</summary>
        public static bool TryGetSpotNear(Map map, IntVec3 cell, float radius, Faction faction, out LaserSpot spot)
        {
            spot = default;
            float best = radius * radius;
            foreach (LaserSpot candidate in Spots(map))
            {
                if (faction != null && candidate.Faction != faction)
                {
                    continue;
                }
                float distance = candidate.Cell.DistanceToSquared(cell);
                if (distance <= best)
                {
                    best = distance;
                    spot = candidate;
                }
            }
            return spot.IsValid;
        }

        /// <summary>A spot held on <paramref name="target"/>: the same person or object, or the same cell.</summary>
        public static bool TryGetSpotOn(Map map, LocalTargetInfo target, Faction faction, out LaserSpot spot)
        {
            spot = default;
            if (!target.IsValid)
            {
                return false;
            }
            foreach (LaserSpot candidate in Spots(map))
            {
                if (faction != null && candidate.Faction != faction)
                {
                    continue;
                }
                if (target.HasThing ? candidate.Target.Thing == target.Thing
                    : !candidate.Target.HasThing && candidate.Cell == target.Cell)
                {
                    spot = candidate;
                    return true;
                }
            }
            return false;
        }

        public static bool IsLasable(Map map, LocalTargetInfo target)
        {
            if (map == null || !target.IsValid)
            {
                return false;
            }
            if (target.HasThing)
            {
                Thing thing = target.Thing;
                return !thing.Destroyed && thing.Spawned && thing.Map == map && !thing.Position.Fogged(map);
            }
            return target.Cell.InBounds(map) && !target.Cell.Fogged(map);
        }

        public static bool HasSight(Pawn pawn, LocalTargetInfo target)
        {
            Map map = pawn?.Map;
            if (map == null)
            {
                return false;
            }
            return target.HasThing
                ? GenSight.LineOfSightToThing(pawn.Position, target.Thing, map, true)
                : GenSight.LineOfSight(pawn.Position, target.Cell, map, true);
        }

        public static bool CanLase(Pawn pawn, LocalTargetInfo target)
        {
            return pawn != null && pawn.Spawned && !pawn.Downed && target.Thing != pawn
                && TryGetBestLaserDesignatorThing(pawn, out _, out _)
                && IsLasable(pawn.Map, target) && HasSight(pawn, target);
        }

        public static void OrderLase(Pawn pawn, LocalTargetInfo target)
        {
            Job job = JobMaker.MakeJob(JobDef, target);
            job.playerForced = true;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        /// <summary>The best laser designator the pawn holds, worn, equipped, in its inventory or carried.</summary>
        public static bool TryGetBestLaserDesignatorThing(Pawn pawn, out Thing designatorThing,
            out HelodCasLaserDesignatorExtension designator)
        {
            designatorThing = null;
            designator = null;
            if (pawn == null)
            {
                return false;
            }

            IEnumerable<Thing> equipment = pawn.equipment?.AllEquipmentListForReading ?? Enumerable.Empty<ThingWithComps>();
            IEnumerable<Thing> apparel = pawn.apparel?.WornApparel ?? Enumerable.Empty<Apparel>();
            IEnumerable<Thing> inventory = pawn.inventory?.innerContainer ?? Enumerable.Empty<Thing>();
            IEnumerable<Thing> carried = pawn.carryTracker?.CarriedThing != null
                ? new[] { pawn.carryTracker.CarriedThing }
                : Enumerable.Empty<Thing>();
            foreach (Thing thing in equipment.Concat(apparel).Concat(inventory).Concat(carried))
            {
                HelodCasLaserDesignatorExtension candidate = thing?.def?.GetModExtension<HelodCasLaserDesignatorExtension>();
                if (candidate != null && (designator == null || candidate.baseGuidanceChance > designator.baseGuidanceChance))
                {
                    designatorThing = thing;
                    designator = candidate;
                }
            }
            return designatorThing != null;
        }

        public static IEnumerable<Gizmo> Gizmos(Pawn pawn, Thing device)
        {
            bool lasing = TryGetSpotOf(pawn, out _);
            yield return new Command_Action
            {
                defaultLabel = "HD_Laser_Designate_Label".Translate().ToString(),
                defaultDesc = "HD_Laser_Designate_Desc".Translate().ToString(),
                icon = device.def.uiIcon ?? BaseContent.BadTex,
                action = () => BeginTargeting(pawn)
            };

            if (lasing)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Laser_Stop_Label".Translate().ToString(),
                    defaultDesc = "HD_Laser_Stop_Desc".Translate().ToString(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                    action = () =>
                    {
                        foreach (Pawn selected in SelectedDesignators(pawn))
                        {
                            if (selected.CurJobDef == JobDef)
                            {
                                selected.jobs.EndCurrentJob(JobCondition.InterruptForced);
                            }
                        }
                    }
                };
            }
        }

        /// <summary>Every selected colonist holding a designator, so one click orders a group.</summary>
        private static List<Pawn> SelectedDesignators(Pawn clicked)
        {
            List<Pawn> pawns = Find.Selector.SelectedPawns
                .Where(pawn => pawn.IsColonistPlayerControlled && TryGetBestLaserDesignatorThing(pawn, out _, out _))
                .ToList();
            if (!pawns.Contains(clicked))
            {
                pawns.Add(clicked);
            }
            return pawns;
        }

        private static void BeginTargeting(Pawn clicked)
        {
            List<Pawn> pawns = SelectedDesignators(clicked);
            Map map = clicked.Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = true,
                canTargetBuildings = true,
                canTargetItems = true,
                canTargetPlants = true,
                validator = info =>
                {
                    LocalTargetInfo target = info.HasThing ? new LocalTargetInfo(info.Thing) : new LocalTargetInfo(info.Cell);
                    return IsLasable(map, target) && pawns.Any(pawn => CanLase(pawn, target));
                }
            }, target =>
            {
                int ordered = 0;
                foreach (Pawn pawn in pawns)
                {
                    if (CanLase(pawn, target))
                    {
                        OrderLase(pawn, target);
                        ordered++;
                    }
                }
                if (ordered == 0)
                {
                    Messages.Message("HD_Laser_NoSight".Translate(), MessageTypeDefOf.RejectInput, false);
                }
            });
        }
    }

    /// <summary>Holds the laser on its target until it is lost from sight or the pawn is given other orders.</summary>
    public sealed class JobDriver_LaserDesignate : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil lase = new Toil
            {
                initAction = () => pawn.pather?.StopDead(),
                tickAction = () =>
                {
                    if (!LaserDesignation.TryGetSpotOf(pawn, out LaserSpot spot))
                    {
                        Messages.Message("HD_Laser_Lost".Translate(pawn.LabelShort, pawn), pawn, MessageTypeDefOf.NeutralEvent, false);
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }

                    MapComponent_HelodCasSupport cas = pawn.Map.GetComponent<MapComponent_HelodCasSupport>();
                    if (cas != null && cas.LaserSignalPhase(pawn, Find.TickManager.TicksGame, out Vector3 skyEnd)
                        == HelodCasLaserSignalPhase.Sky)
                    {
                        pawn.rotationTracker.FaceCell(skyEnd.ToGame().ToIntVec3());
                    }
                    else
                    {
                        pawn.rotationTracker.FaceTarget(spot.Target);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Never,
                handlingFacing = true,
                socialMode = RandomSocialMode.Off
            };
            yield return lase;
        }
    }

    /// <summary>The map's live laser spots and their drawing.</summary>
    public sealed class MapComponent_LaserSpots : MapComponent
    {
        private readonly Dictionary<int, Vector3> fixedDevicePositions = new Dictionary<int, Vector3>();

        public MapComponent_LaserSpots(Map map) : base(map)
        {
        }

        /// <summary>
        /// Live spots, scanned on every call: orders given while paused must show at once, so nothing is cached by
        /// tick.
        /// </summary>
        public List<LaserSpot> Spots
        {
            get
            {
                List<LaserSpot> spots = new List<LaserSpot>();
                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    if (pawns[i].CurJobDef == LaserDesignation.JobDef && LaserDesignation.TryGetSpotOf(pawns[i], out LaserSpot spot))
                    {
                        spots.Add(spot);
                    }
                }
                return spots;
            }
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            if (Find.CurrentMap != map)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            MapComponent_HelodCasSupport cas = map.GetComponent<MapComponent_HelodCasSupport>();
            List<LaserSpot> current = Spots;
            for (int i = 0; i < current.Count; i++)
            {
                LaserSpot spot = current[i];
                Vector3 skyEnd = default;
                HelodCasLaserSignalPhase phase = cas == null ? HelodCasLaserSignalPhase.None
                    : cas.LaserSignalPhase(spot.Designator, now, out skyEnd);
                Vector3 aim = phase == HelodCasLaserSignalPhase.Sky ? skyEnd : spot.Center;
                DrawDevice(spot, aim);
                if (phase != HelodCasLaserSignalPhase.None)
                {
                    // An IZLID signalling a CAS pilot: the strike draws the signal itself.
                    continue;
                }
                if (spot.Props.usesPilotSignalVisual)
                {
                    LaserDrawUtility.DrawBeam(spot.Designator.DrawPos.ToNative(), spot.Center);
                    LaserDrawUtility.DrawAimGlow(spot.Cell, 0.6f, 1.05f, 0.35f);
                }
                else
                {
                    LaserDrawUtility.DrawAimGlow(spot.Cell, LaserDrawUtility.BlinkIntensity(now), 1.25f, 0.45f);
                }
            }

            if (fixedDevicePositions.Count > current.Count)
            {
                HashSet<int> live = new HashSet<int>(current.Select(spot => spot.Designator.CurJob.loadID));
                foreach (int key in fixedDevicePositions.Keys.Where(key => !live.Contains(key)).ToList())
                {
                    fixedDevicePositions.Remove(key);
                }
            }
        }

        /// <summary>The designator held toward the aim; a tripod set (fixedGuidanceGraphicPosition) stays where it was set up.</summary>
        private void DrawDevice(LaserSpot spot, Vector3 aim)
        {
            HelodCasLaserDesignatorExtension props = spot.Props;
            Material material = LaserDrawUtility.DeviceMaterial(props.guidanceGraphicPath);
            if (material == null)
            {
                return;
            }

            Pawn pawn = spot.Designator;
            Vector3 pawnPosition = pawn.DrawPos.ToNative();
            Vector3 position;
            if (props.fixedGuidanceGraphicPosition)
            {
                int key = pawn.CurJob.loadID;
                if (!fixedDevicePositions.TryGetValue(key, out position))
                {
                    Vector3 forward = pawn.Rotation.FacingCell.ToVector3().ToNative();
                    Vector3 side = new Vector3(forward.Z, 0f, -forward.X);
                    position = pawnPosition + forward * props.guidanceGraphicForwardOffset + side * props.guidanceGraphicLateralOffset;
                    fixedDevicePositions[key] = position;
                }
            }
            else
            {
                Vector3 toward = Flat(aim - pawnPosition, pawn);
                Vector3 side = new Vector3(toward.Z, 0f, -toward.X);
                position = pawnPosition + toward * props.guidanceGraphicForwardOffset + side * props.guidanceGraphicLateralOffset;
            }

            Vector3 direction = Flat(aim - position, pawn);
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor() + 0.04f;
            float rotation = SpatialMath.FlatAngle(direction) + props.guidanceGraphicRotationOffset;
            float size = Mathf.Max(0.1f, props.guidanceGraphicSize);
            var matrix = SpatialMath.CreateTransform(position, Quaternion.AngleAxis(rotation, Vector3.UnitY), new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        private static Vector3 Flat(Vector3 direction, Pawn pawn)
        {
            direction.Y = 0f;
            if (direction.LengthSquared() < 0.001f)
            {
                direction = pawn.Rotation.FacingCell.ToVector3().ToNative();
            }
            return direction.normalized;
        }
    }

    /// <summary>Laser beams, aim glows and designator sprites shared by laser spots and CAS signals.</summary>
    [StaticConstructorOnStartup]
    public static class LaserDrawUtility
    {
        public const int BlinkIntervalTicks = 30;

        private static readonly Dictionary<string, Material> deviceMaterials = new Dictionary<string, Material>();
        private static readonly Material beamOuterMaterial
            = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.18f, 1f, 0.42f, 0.16f).ToGame(), false);
        private static readonly Material beamCoreMaterial
            = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.58f, 1f, 0.72f, 0.52f).ToGame(), false);
        private static readonly Material[] pulsingBeamOuterMaterials = PulsingSolidMaterials(new Color(0.18f, 1f, 0.42f), 0f, 0.16f);
        private static readonly Material[] pulsingBeamCoreMaterials = PulsingSolidMaterials(new Color(0.58f, 1f, 0.72f), 0f, 0.52f);
        private static readonly Material[] aimGlowMaterials = PulsingGlowMaterials();

        public static Material DeviceMaterial(string texturePath)
        {
            if (texturePath.NullOrEmpty())
            {
                return null;
            }
            if (deviceMaterials.TryGetValue(texturePath, out Material material))
            {
                return material;
            }
            material = ContentFinder<Texture2D>.Get(texturePath, false) == null
                ? null
                : MaterialPool.MatFrom(texturePath, ShaderDatabase.Cutout);
            deviceMaterials[texturePath] = material;
            return material;
        }

        public static float BlinkIntensity(int elapsedTicks)
        {
            return Mathf.FloorToInt(Mathf.Max(0, elapsedTicks) / (float)BlinkIntervalTicks) % 2 == 0 ? 1f : 0f;
        }

        private static int PulseIndex(float intensity)
        {
            return Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(intensity) * (aimGlowMaterials.Length - 1)), 0,
                aimGlowMaterials.Length - 1);
        }

        /// <summary>A green beam; a negative <paramref name="intensity"/> draws it steady.</summary>
        public static void DrawBeam(Vector3 origin, Vector3 destination, float intensity = -1f)
        {
            origin.Y = destination.Y = AltitudeLayer.MoteOverhead.AltitudeFor() + 0.018f;
            Material outer = beamOuterMaterial;
            Material core = beamCoreMaterial;
            if (intensity >= 0f)
            {
                int index = PulseIndex(intensity);
                outer = pulsingBeamOuterMaterials[index];
                core = pulsingBeamCoreMaterials[index];
            }
            GenDraw.DrawLineBetween(origin.ToGame(), destination.ToGame(), outer, 0.075f);
            GenDraw.DrawLineBetween(origin.ToGame(), destination.ToGame(), core, 0.022f);
        }

        public static void DrawAimGlow(IntVec3 target, float intensity, float baseSize, float pulseAmount)
        {
            Vector3 position = target.ToVector3Shifted().ToNative();
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor() + 0.02f;
            float size = baseSize + Mathf.Clamp01(intensity) * pulseAmount;
            var matrix = SpatialMath.CreateTransform(position, Quaternion.Identity, new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), aimGlowMaterials[PulseIndex(intensity)], 0);
        }

        private static Material[] PulsingSolidMaterials(Color color, float minimumAlpha, float maximumAlpha)
        {
            Material[] materials = new Material[16];
            for (int i = 0; i < materials.Length; i++)
            {
                float progress = i / (float)(materials.Length - 1);
                materials[i] = SolidColorMaterials.SimpleSolidColorMaterial(
                    new Color(color.r, color.g, color.b, Mathf.Lerp(minimumAlpha, maximumAlpha, progress)).ToGame(), false);
            }
            return materials;
        }

        private static Material[] PulsingGlowMaterials()
        {
            Material[] materials = new Material[16];
            for (int i = 0; i < materials.Length; i++)
            {
                float progress = i / (float)(materials.Length - 1);
                materials[i] = MaterialPool.MatFrom("Things/Mote/FireGlow", ShaderDatabase.MoteGlow,
                    new Color(0.20f, 1f, 0.40f, Mathf.Lerp(0f, 0.65f, progress)).ToGame());
            }
            return materials;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos_LaserDesignation
    {
        public static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance != null && __instance.IsColonistPlayerControlled
                && LaserDesignation.TryGetBestLaserDesignatorThing(__instance, out Thing device, out _))
            {
                __result = __result.Concat(LaserDesignation.Gizmos(__instance, device));
            }
        }
    }
}
