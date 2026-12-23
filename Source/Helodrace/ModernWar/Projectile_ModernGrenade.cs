using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;

namespace Helodrace.ModernWar
{
    public sealed class ModernGrenadeProjectileExtension : DefModExtension
    {
        public ThingDef clipDef;
        public ThingDef pinDef;
        public float clipTravelDistance = 2.1f;
        public int clipFlightTicks = 30;
        public float clipArcHeight = 0.58f;
        public int pinDropDelayTicks = 8;
        public float projectileSpinDegreesPerTick = 6f;
        public int projectileBounceTicks = 30;
        public float projectileBounceHeight = 0.34f;
        public float projectileBounceTravelDistance = 2f;
        public float projectileVisualArcHeight = 1.6f;
        public int fuseTicks = 270;
        public int fuseVarianceTicks = 30;
        public bool waitForGroundBeforeRelease;
        public bool smokeTrail;
        public bool glowingTrail;
        public int trailIntervalTicks = 4;
        public float trailSmokeScale = 0.30f;
        public float trailGlowScale = 0.28f;
        public HelodGasDef gasDef;
        public int gasReleaseDelayTicks;
        public float gasEmissionRadius = 1.7f;
        public float gasDensity = 0.8f;
        public float gasEdgeDensityFactor = 0.45f;
        public int gasEmissionDurationTicksMin = 1200;
        public int gasEmissionDurationTicksMax = 1800;
        public int gasEmissionIntervalTicks = 60;
        public float gasPulseDensityFactor = 0.12f;
    }

    public class Projectile_ModernGrenade : Projectile_Explosive
    {
        private int age;
        private int fuseDurationTicks;
        private bool fuseTriggeredInFlight;
        private int landedTick = -1;
        private int bounceCount;
        private float startingRotation;
        private bool gasEmitterSpawned;
        private bool trajectoryInitialized;
        private int primaryFlightTicks;
        private int bounceFlightTicks;
        private int lastBounceContact = -1;
        private float bounceRotationDegrees;
        private float bounceSpinDegreesPerTick;
        private bool closeUnderhandThrow;
        private float primaryArcHeight = -1f;
        private float primaryVisualArcHeight = -1f;
        private float bounceArcHeight = -1f;
        private float bounceVisualArcFactor = -1f;
        private Vector2 bounceSurfaceFactors = Vector2.One;
        private Vector3 exactPosition;
        private Vector3 launchOrigin;
        private Vector3 bounceStartPosition;
        private Vector3 finalDestination;

        [Unsaved]
        private Material material;

        private static readonly System.Collections.Generic.Dictionary<ThingDef, ThingDef> itemByProjectile =
            new System.Collections.Generic.Dictionary<ThingDef, ThingDef>();

        /// <summary>The weapon this grenade's damage is attributed to.</summary>
        internal ThingDef WeaponDef => equipmentDef;

        private static ThingDef ItemFor(ThingDef projectile)
        {
            if (!itemByProjectile.TryGetValue(projectile, out ThingDef item))
            {
                item = DefDatabase<ThingDef>.AllDefsListForReading.Find(d => d.projectileWhenLoaded == projectile);
                itemByProjectile[projectile] = item;
            }

            return item;
        }

        private Vector3 NativeExactPosition => trajectoryInitialized ? exactPosition : base.ExactPosition.ToNative();

        public override UnityEngine.Vector3 ExactPosition => NativeExactPosition.ToGame();
        public override UnityEngine.Vector3 DrawPos => ExactPosition;

        public override void Launch(
            Thing launcher,
            UnityEngine.Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags,
            bool preventFriendlyFire = false,
            Thing equipment = null,
            ThingDef targetCoverDef = null)
        {
            base.Launch(
                launcher,
                origin,
                usedTarget,
                intendedTarget,
                hitFlags,
                preventFriendlyFire,
                equipment,
                targetCoverDef);
            // A hand grenade leaves no gun behind: its damage names the grenade item itself.
            equipmentDef ??= ItemFor(def);

            startingRotation = Rand.Range(0f, 360f);

            ModernGrenadeProjectileExtension extension =
                def.GetModExtension<ModernGrenadeProjectileExtension>();
            int baseFuseTicks = Mathf.Max(1, extension?.fuseTicks ?? 270);
            int fuseVariance = Mathf.Max(0, extension?.fuseVarianceTicks ?? 30);
            fuseDurationTicks = Mathf.Max(
                1,
                baseFuseTicks + Rand.RangeInclusive(-fuseVariance, fuseVariance));
            Vector3 nativeOrigin = origin.ToNative();
            InitializeTrajectory(nativeOrigin, extension);
            if (Map == null || extension == null)
            {
                return;
            }

            Vector3 direction = finalDestination - nativeOrigin;
            direction.Y = 0f;
            float throwDistance = direction.Length();
            direction = throwDistance > 0.001f ? direction / throwDistance : Vector3.UnitZ;

            SpawnPart(
                extension.clipDef,
                nativeOrigin,
                direction,
                Mathf.Min(extension.clipTravelDistance, throwDistance * 0.45f),
                0,
                Mathf.Max(1, extension.clipFlightTicks),
                Mathf.Max(0f, extension.clipArcHeight),
                -Rand.Range(34f, 48f),
                18,
                0.16f,
                1,
                240);

            Vector3 pinDirection = SpatialMath.RotateAroundY(direction, Rand.Range(-38f, 38f));
            SpawnPart(
                extension.pinDef,
                nativeOrigin,
                pinDirection,
                Rand.Range(0.3f, 0.55f),
                Mathf.Max(0, extension.pinDropDelayTicks),
                11,
                0.18f,
                Rand.Range(12f, 22f),
                0,
                0f,
                0,
                180);
        }

        public void ConfigureInventoryThrow(float distance)
        {
            closeUnderhandThrow = InventoryGrenadeUtility.UnderhandThrow(distance);
            age = 0;
            landedTick = -1;
            InitializeTrajectory(
                launchOrigin,
                def.GetModExtension<ModernGrenadeProjectileExtension>());
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref age, "modernGrenadeAge");
            Scribe_Values.Look(ref fuseDurationTicks, "modernGrenadeFuseDurationTicks");
            Scribe_Values.Look(ref fuseTriggeredInFlight, "modernGrenadeFuseTriggeredInFlight");
            Scribe_Values.Look(ref landedTick, "modernGrenadeLandedTick", -1);
            Scribe_Values.Look(ref bounceCount, "modernGrenadeBounceCount");
            Scribe_Values.Look(ref startingRotation, "modernGrenadeStartingRotation");
            Scribe_Values.Look(ref gasEmitterSpawned, "modernGrenadeGasEmitterSpawned");
            Scribe_Values.Look(ref trajectoryInitialized, "modernGrenadeTrajectoryInitialized");
            Scribe_Values.Look(ref primaryFlightTicks, "modernGrenadePrimaryFlightTicks");
            Scribe_Values.Look(ref bounceFlightTicks, "modernGrenadeBounceFlightTicks");
            Scribe_Values.Look(ref lastBounceContact, "modernGrenadeLastBounceContact", -1);
            Scribe_Values.Look(ref bounceRotationDegrees, "modernGrenadeBounceRotationDegrees");
            Scribe_Values.Look(ref bounceSpinDegreesPerTick, "modernGrenadeBounceSpinDegreesPerTick");
            Scribe_Values.Look(ref closeUnderhandThrow, "modernGrenadeCloseUnderhandThrow");
            Scribe_Values.Look(ref primaryArcHeight, "modernGrenadePrimaryArcHeight", -1f);
            Scribe_Values.Look(ref primaryVisualArcHeight, "modernGrenadePrimaryVisualArcHeight", -1f);
            Scribe_Values.Look(ref bounceArcHeight, "modernGrenadeBounceArcHeight", -1f);
            Scribe_Values.Look(ref bounceVisualArcFactor, "modernGrenadeBounceVisualArcFactor", -1f);
            NativeVectorScribe.Look(ref bounceSurfaceFactors, "modernGrenadeBounceSurfaceFactors", Vector2.One);
            NativeVectorScribe.Look(ref exactPosition, "modernGrenadeExactPosition");
            NativeVectorScribe.Look(ref launchOrigin, "modernGrenadeLaunchOrigin");
            NativeVectorScribe.Look(ref bounceStartPosition, "modernGrenadeBounceStartPosition");
            NativeVectorScribe.Look(ref finalDestination, "modernGrenadeFinalDestination");
        }

        protected override void Tick()
        {
            ModernGrenadeProjectileExtension extension =
                def.GetModExtension<ModernGrenadeProjectileExtension>();
            if (!trajectoryInitialized)
            {
                InitializeTrajectory(base.ExactPosition.ToNative(), extension);
            }

            age++;
            if (landedTick >= 0)
            {
                if (FuseExpired(extension))
                {
                    DetonateFromFuse();
                    return;
                }

                base.Tick();
                return;
            }

            if (age > primaryFlightTicks)
            {
                bounceRotationDegrees += bounceSpinDegreesPerTick;
            }

            UpdateTrajectoryPosition();
            ThrowFlightTrail(extension);
            ThrowBounceContactFleck();

            // Vanilla still handles map-cell updates, interception, and the
            // explosive countdown. The custom trajectory decides when the
            // grenade reaches the final impact cell.
            ticksToImpact = 1000000;
            base.Tick();
            if (Destroyed)
            {
                return;
            }

            if (FuseExpired(extension))
            {
                if (extension?.waitForGroundBeforeRelease == true)
                {
                    TriggerFuseInFlight();
                }
                else
                {
                    DetonateFromFuse();
                    return;
                }
            }

            if (age >= primaryFlightTicks + bounceFlightTicks)
            {
                Impact(null, false);
            }
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            ModernGrenadeProjectileExtension extension =
                def.GetModExtension<ModernGrenadeProjectileExtension>();
            TrySpawnGasEmitter();
            base.Impact(hitThing, blockedByShield);
            if (!Destroyed && landedTick < 0)
            {
                landedTick = age;
                exactPosition = Position.ToVector3Shifted().ToNative();
            }

            if (!Destroyed && extension?.waitForGroundBeforeRelease == true)
            {
                Explode();
            }
        }

        protected virtual void PrepareFuseExplosion()
        {
            TrySpawnGasEmitter();
        }

        private bool FuseExpired(ModernGrenadeProjectileExtension extension)
        {
            if (fuseDurationTicks <= 0)
            {
                fuseDurationTicks = Mathf.Max(1, extension?.fuseTicks ?? 270);
            }

            return age >= fuseDurationTicks;
        }

        private void DetonateFromFuse()
        {
            PrepareFuseExplosion();
            Explode();
        }

        private void TriggerFuseInFlight()
        {
            if (fuseTriggeredInFlight)
            {
                return;
            }

            fuseTriggeredInFlight = true;
            if (Map != null)
            {
                def.projectile.soundExplode?.PlayOneShot(
                    new TargetInfo(Position, Map));
            }
        }

        private void ThrowFlightTrail(ModernGrenadeProjectileExtension extension)
        {
            if (extension?.smokeTrail != true
                || Map == null
                || age % Mathf.Max(1, extension.trailIntervalTicks) != 0)
            {
                return;
            }

            Vector3 direction = finalDestination - launchOrigin;
            direction.Y = 0f;
            direction = direction.LengthSquared() > 0.0001f
                ? direction.normalized
                : Vector3.UnitZ;
            Vector3 position = CurrentVisualTrailPosition(extension);
            FleckCreationData smoke = FleckMaker.GetDataStatic(
                position.ToGame(),
                Map,
                FleckDefOf.Smoke,
                Mathf.Max(0.05f, extension.trailSmokeScale) * Rand.Range(0.78f, 1.18f));
            smoke.rotation = Rand.Range(0f, 360f);
            smoke.rotationRate = Rand.Range(-12f, 12f);
            smoke.velocity = (-direction * Rand.Range(0.05f, 0.12f)).ToGame();
            smoke.solidTimeOverride = Rand.Range(0.16f, 0.34f);
            Map.flecks.CreateFleck(smoke);

            if (extension.glowingTrail)
            {
                FleckMaker.ThrowFireGlow(
                    position.ToGame(),
                    Map,
                    Mathf.Max(0.05f, extension.trailGlowScale));
            }
        }

        private Vector3 CurrentVisualTrailPosition(
            ModernGrenadeProjectileExtension extension)
        {
            Vector3 position = NativeExactPosition;
            if (age <= primaryFlightTicks)
            {
                float progress = Mathf.Clamp01(
                    age / (float)Mathf.Max(1, primaryFlightTicks));
                float visualArcHeight = primaryVisualArcHeight >= 0f
                    ? primaryVisualArcHeight
                    : Mathf.Max(0f, extension?.projectileVisualArcHeight ?? 1.6f);
                position.Z += Mathf.Sin(progress * Mathf.PI) * visualArcHeight;
                return position;
            }

            float bounceProgress = Mathf.Clamp01(
                (age - primaryFlightTicks) / (float)Mathf.Max(1, bounceFlightTicks));
            float bounceHeight = BounceHeightAt(
                bounceProgress,
                bounceArcHeight >= 0f
                    ? bounceArcHeight
                    : Mathf.Max(0f, extension?.projectileBounceHeight ?? 0.34f));
            position.Z += bounceHeight * (bounceVisualArcFactor >= 0f
                ? bounceVisualArcFactor
                : 0.75f);
            return position;
        }

        private void TrySpawnGasEmitter()
        {
            ModernGrenadeProjectileExtension extension =
                def.GetModExtension<ModernGrenadeProjectileExtension>();
            if (gasEmitterSpawned || extension?.gasDef == null || Map == null)
            {
                return;
            }

            gasEmitterSpawned = true;
            CSGasEmitter emitter = ThingMaker.MakeThing(
                DefDatabase<ThingDef>.GetNamed("HD_CSGasEmitter")) as CSGasEmitter;
            emitter?.Initialize(
                extension.gasDef,
                extension.gasReleaseDelayTicks,
                extension.gasEmissionRadius,
                extension.gasDensity,
                extension.gasEdgeDensityFactor,
                extension.gasEmissionDurationTicksMin,
                extension.gasEmissionDurationTicksMax,
                extension.gasEmissionIntervalTicks,
                extension.gasPulseDensityFactor);
            if (emitter != null)
            {
                GenSpawn.Spawn(emitter, Position, Map);
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            ModernGrenadeProjectileExtension extension =
                def.GetModExtension<ModernGrenadeProjectileExtension>();
            float flightSpin = extension?.projectileSpinDegreesPerTick ?? 6f;
            int flightRotationTicks = Mathf.Min(age, primaryFlightTicks);
            float rotation = startingRotation + flightRotationTicks * flightSpin;
            if (age > primaryFlightTicks)
            {
                rotation += bounceRotationDegrees;
            }

            Vector3 position = NativeExactPosition;
            position.Y = AltitudeLayer.Projectile.AltitudeFor();
            if (landedTick < 0 && age <= primaryFlightTicks)
            {
                float flightProgress = Mathf.Clamp01(age / (float)Mathf.Max(1, primaryFlightTicks));
                float throwDistance = Vector3.Distance(launchOrigin, bounceStartPosition);
                float flightArcHeight = primaryArcHeight >= 0f
                    ? primaryArcHeight
                    : Mathf.Clamp(throwDistance * 0.16f, 0.8f, 2.8f);
                float visualArcHeight = primaryVisualArcHeight >= 0f
                    ? primaryVisualArcHeight
                    : Mathf.Max(0f, extension?.projectileVisualArcHeight ?? 1.6f);
                float arcProgress = Mathf.Sin(flightProgress * Mathf.PI);
                position.Y += arcProgress * flightArcHeight;
                position.Z += arcProgress * visualArcHeight;
            }
            else if (landedTick < 0)
            {
                float bounceProgress = Mathf.Clamp01(
                    (age - primaryFlightTicks) / (float)Mathf.Max(1, bounceFlightTicks));
                float bounceHeight = BounceHeightAt(
                    bounceProgress,
                    bounceArcHeight >= 0f
                        ? bounceArcHeight
                        : Mathf.Max(0f, extension?.projectileBounceHeight ?? 0.34f));
                position.Y += bounceHeight;
                position.Z += bounceHeight * (bounceVisualArcFactor >= 0f
                    ? bounceVisualArcFactor
                    : 0.75f);
                rotation += bounceHeight * 110f;
            }

            Vector2 drawSize = def.graphicData?.drawSize.ToNative() ?? new Vector2(0.46f, 0.46f);
            Vector3 scale = new Vector3(drawSize.X, 1f, drawSize.Y);
            material = material ?? MaterialPool.MatFrom(def.graphicData.texPath, ShaderDatabase.Cutout);
            Graphics.DrawMesh(
                MeshPool.plane10,
                SpatialMath.CreateTransform(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation * Mathf.Deg2Rad), scale).ToGame(),
                material,
                0);
        }

        private void InitializeTrajectory(
            Vector3 origin,
            ModernGrenadeProjectileExtension extension)
        {
            launchOrigin = origin;
            launchOrigin.Y = 0f;
            finalDestination = destination.ToNative();
            finalDestination.Y = 0f;

            Vector3 direction = finalDestination - launchOrigin;
            float throwDistance = direction.Length();
            direction = throwDistance > 0.001f ? direction / throwDistance : Vector3.UnitZ;

            float baseBounceDistance = Mathf.Max(
                0.2f,
                extension?.projectileBounceTravelDistance ?? 2f);
            float requestedBounceDistance = closeUnderhandThrow
                ? baseBounceDistance * 0.38f
                : baseBounceDistance;
            float bounceDistance = Mathf.Min(
                requestedBounceDistance,
                throwDistance * (closeUnderhandThrow ? 0.18f : 0.35f));
            bounceStartPosition = finalDestination - direction * bounceDistance;
            exactPosition = launchOrigin;
            primaryFlightTicks = Mathf.Max(1, ticksToImpact);
            int baseBounceTicks = extension?.projectileBounceTicks ?? 30;
            bounceFlightTicks = closeUnderhandThrow
                ? Mathf.Max(8, Mathf.RoundToInt(baseBounceTicks * 0.55f))
                : Mathf.Max(8, baseBounceTicks);
            bounceCount = closeUnderhandThrow ? 1 : Rand.RangeInclusive(1, 2);

            float primaryDistance = Vector3.Distance(launchOrigin, bounceStartPosition);
            float baseVisualArcHeight = Mathf.Max(
                0f,
                extension?.projectileVisualArcHeight ?? 1.6f);
            float baseBounceHeight = Mathf.Max(
                0f,
                extension?.projectileBounceHeight ?? 0.34f);
            primaryArcHeight = closeUnderhandThrow
                ? Mathf.Clamp(primaryDistance * 0.075f, 0.22f, 0.65f)
                : Mathf.Clamp(primaryDistance * 0.16f, 0.8f, 2.8f);
            primaryVisualArcHeight = closeUnderhandThrow
                ? Mathf.Min(0.45f, baseVisualArcHeight * 0.28f)
                : baseVisualArcHeight;
            bounceArcHeight = closeUnderhandThrow
                ? baseBounceHeight * 0.45f
                : baseBounceHeight;
            bounceVisualArcFactor = closeUnderhandThrow ? 0.35f : 0.75f;
            bounceSpinDegreesPerTick = extension?.projectileSpinDegreesPerTick ?? 6f;
            bounceSurfaceFactors = Vector2.One;
            lastBounceContact = -1;
            bounceRotationDegrees = 0f;
            trajectoryInitialized = true;
        }

        private void UpdateTrajectoryPosition()
        {
            if (age <= primaryFlightTicks)
            {
                float progress = Mathf.Clamp01(age / (float)Mathf.Max(1, primaryFlightTicks));
                exactPosition = SpatialMath.Interpolate(launchOrigin, bounceStartPosition, progress);
                return;
            }

            float bounceProgress = Mathf.Clamp01(
                (age - primaryFlightTicks) / (float)Mathf.Max(1, bounceFlightTicks));
            exactPosition = SpatialMath.Interpolate(bounceStartPosition, finalDestination, bounceProgress);
        }

        private float BounceHeightAt(float progress, float firstBounceHeight)
        {
            int bounces = Mathf.Max(1, bounceCount);
            float scaledProgress = Mathf.Clamp01(progress) * bounces;
            int bounceIndex = Mathf.Min(Mathf.FloorToInt(scaledProgress), bounces - 1);
            float localProgress = scaledProgress - bounceIndex;
            if (progress >= 1f)
            {
                localProgress = 1f;
            }

            float surfaceFactor = bounceIndex == 0
                ? bounceSurfaceFactors.X
                : bounceSurfaceFactors.Y;
            float height = firstBounceHeight
                * Mathf.Pow(0.58f, bounceIndex)
                * surfaceFactor;
            return 4f * height * localProgress * (1f - localProgress);
        }

        private void ThrowBounceContactFleck()
        {
            int bounceAge = age - primaryFlightTicks;
            if (Map == null || bounceAge < 0 || bounceAge >= bounceFlightTicks)
            {
                return;
            }

            int contact = Mathf.FloorToInt(
                bounceAge * Mathf.Max(1, bounceCount) / (float)Mathf.Max(1, bounceFlightTicks));
            if (contact <= lastBounceContact)
            {
                return;
            }

            lastBounceContact = contact;
            bool hardSurface = IsHardSurface(exactPosition.ToGame().ToIntVec3());
            SetBounceSurfaceFactor(contact, hardSurface ? 1.15f : 0.52f);

            if (hardSurface)
            {
                float spinDirection = Rand.Bool ? -1f : 1f;
                bounceRotationDegrees += spinDirection * Rand.Range(48f, 96f);
                bounceSpinDegreesPerTick = spinDirection * Rand.Range(15f, 25f);
            }
            else
            {
                bounceSpinDegreesPerTick *= 0.48f;
            }

            FleckMaker.ThrowDustPuff(
                exactPosition.ToGame(),
                Map,
                hardSurface ? Rand.Range(0.42f, 0.62f) : Rand.Range(0.68f, 0.95f));
        }

        private bool IsHardSurface(IntVec3 cell)
        {
            if (!cell.InBounds(Map))
            {
                return false;
            }

            TerrainDef terrain = cell.GetTerrain(Map);
            if (terrain?.smoothedTerrain != null ||
                terrain?.defName.EndsWith("_Rough") == true ||
                terrain?.defName.EndsWith("_RoughHewn") == true)
            {
                return true;
            }

            int terrainPathCost = Mathf.Max(0, terrain?.pathCost ?? 0);
            float movementSpeedFactor = 13f / (13f + terrainPathCost);
            return movementSpeedFactor >= 0.99f;
        }

        private void SetBounceSurfaceFactor(int bounceIndex, float factor)
        {
            if (bounceIndex <= 0)
            {
                bounceSurfaceFactors.X = factor;
            }
            else
            {
                bounceSurfaceFactors.Y = factor;
            }
        }

        private void SpawnPart(
            ThingDef partDef,
            Vector3 start,
            Vector3 direction,
            float travelDistance,
            int delayTicks,
            int flightTicks,
            float arcHeight,
            float spinDegreesPerTick,
            int bounceTicks,
            float bounceHeight,
            int bounceCount,
            int settledTicks)
        {
            if (partDef == null)
            {
                return;
            }

            ModernGrenadePart part = ThingMaker.MakeThing(partDef) as ModernGrenadePart;
            if (part == null)
            {
                Log.ErrorOnce(
                    $"{partDef.defName} must use {nameof(ModernGrenadePart)}.",
                    partDef.shortHash);
                return;
            }

            part.Initialize(
                start,
                direction,
                travelDistance,
                delayTicks,
                flightTicks,
                arcHeight,
                spinDegreesPerTick,
                bounceTicks,
                bounceHeight,
                bounceCount,
                settledTicks);
            GenSpawn.Spawn(part, start.ToGame().ToIntVec3(), Map);
        }
    }

    public sealed class CSGasEmitter : Thing
    {
        private HelodGasDef gasDef;
        private int delayTicks;
        private float radius;
        private float density;
        private float edgeDensityFactor;
        private int remainingEmissionTicks;
        private int emissionIntervalTicks;
        private int ticksUntilNextPulse;
        private float pulseDensityFactor;

        public void Initialize(
            HelodGasDef gas,
            int delay,
            float emissionRadius,
            float centerDensity,
            float edgeFactor,
            int durationTicksMin,
            int durationTicksMax,
            int intervalTicks,
            float pulseFactor)
        {
            gasDef = gas;
            delayTicks = Mathf.Max(0, delay);
            radius = Mathf.Max(0.1f, emissionRadius);
            density = Mathf.Clamp01(centerDensity);
            edgeDensityFactor = Mathf.Clamp01(edgeFactor);
            int minimumDuration = Mathf.Max(1, durationTicksMin);
            int maximumDuration = Mathf.Max(minimumDuration, durationTicksMax);
            remainingEmissionTicks = Rand.RangeInclusive(minimumDuration, maximumDuration);
            emissionIntervalTicks = Mathf.Max(1, intervalTicks);
            ticksUntilNextPulse = 0;
            pulseDensityFactor = Mathf.Max(0.01f, pulseFactor);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref gasDef, "gasDef");
            Scribe_Values.Look(ref delayTicks, "delayTicks");
            Scribe_Values.Look(ref radius, "radius", 1.7f);
            Scribe_Values.Look(ref density, "density", 0.8f);
            Scribe_Values.Look(ref edgeDensityFactor, "edgeDensityFactor", 0.45f);
            Scribe_Values.Look(ref remainingEmissionTicks, "remainingEmissionTicks", 1200);
            Scribe_Values.Look(ref emissionIntervalTicks, "emissionIntervalTicks", 60);
            Scribe_Values.Look(ref ticksUntilNextPulse, "ticksUntilNextPulse");
            Scribe_Values.Look(ref pulseDensityFactor, "pulseDensityFactor", 0.12f);
        }

        protected override void Tick()
        {
            base.Tick();
            if (delayTicks > 0)
            {
                delayTicks--;
                return;
            }

            if (remainingEmissionTicks <= 0)
            {
                Destroy(DestroyMode.Vanish);
                return;
            }

            if (ticksUntilNextPulse <= 0)
            {
                ReleaseGasPulse();
                ticksUntilNextPulse = emissionIntervalTicks;
            }

            ticksUntilNextPulse--;
            remainingEmissionTicks--;
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (delayTicks > 0)
            {
                return;
            }

            base.DrawAt(drawLoc, flip);
        }

        private void ReleaseGasPulse()
        {
            if (Map == null || gasDef == null)
            {
                return;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, radius, true))
            {
                if (!cell.InBounds(Map))
                {
                    continue;
                }

                float distanceFactor = Mathf.InverseLerp(radius, 0f, Position.DistanceTo(cell));
                HelodGasStore.AddGas(
                    cell,
                    Map,
                    gasDef,
                    density
                        * pulseDensityFactor
                        * Mathf.Lerp(edgeDensityFactor, 1f, distanceFactor));
            }

            Vector3 smokePosition = Position.ToVector3Shifted().ToNative();
            smokePosition.X += Rand.Range(-0.12f, 0.12f);
            smokePosition.Z += Rand.Range(-0.12f, 0.12f);
            FleckMaker.ThrowSmoke(smokePosition.ToGame(), Map, Rand.Range(0.65f, 0.9f));
        }
    }

    public sealed class ModernGrenadePart : Thing
    {
        private Vector3 start;
        private Vector3 direction;
        private Vector3 exactPosition;
        private float travelDistance;
        private float arcHeight;
        private float spinDegreesPerTick;
        private float bounceHeight;
        private float startingAngle;
        private int delayTicks;
        private int flightTicks;
        private int bounceTicks;
        private int bounceCount;
        private int settledTicks;
        private int age;

        [Unsaved]
        private Material material;

        public override UnityEngine.Vector3 DrawPos => exactPosition.ToGame();

        public void Initialize(
            Vector3 startPosition,
            Vector3 flightDirection,
            float distance,
            int delay,
            int duration,
            float height,
            float spin,
            int bounceDuration,
            float bounceArcHeight,
            int bounces,
            int remainTicks)
        {
            start = startPosition;
            direction = flightDirection.normalized;
            exactPosition = startPosition;
            travelDistance = Mathf.Max(0f, distance);
            delayTicks = Mathf.Max(0, delay);
            flightTicks = Mathf.Max(1, duration);
            arcHeight = Mathf.Max(0f, height);
            spinDegreesPerTick = spin;
            bounceTicks = Mathf.Max(0, bounceDuration);
            bounceHeight = Mathf.Max(0f, bounceArcHeight);
            bounceCount = Mathf.Max(0, bounces);
            settledTicks = Mathf.Max(1, remainTicks);
            startingAngle = Rand.Range(0f, 360f);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            NativeVectorScribe.Look(ref start, "start");
            NativeVectorScribe.Look(ref direction, "direction");
            NativeVectorScribe.Look(ref exactPosition, "exactPosition");
            Scribe_Values.Look(ref travelDistance, "travelDistance");
            Scribe_Values.Look(ref arcHeight, "arcHeight");
            Scribe_Values.Look(ref spinDegreesPerTick, "spinDegreesPerTick");
            Scribe_Values.Look(ref bounceHeight, "bounceHeight");
            Scribe_Values.Look(ref startingAngle, "startingAngle");
            Scribe_Values.Look(ref delayTicks, "delayTicks");
            Scribe_Values.Look(ref flightTicks, "flightTicks", 1);
            Scribe_Values.Look(ref bounceTicks, "bounceTicks");
            Scribe_Values.Look(ref bounceCount, "bounceCount");
            Scribe_Values.Look(ref settledTicks, "settledTicks", 1);
            Scribe_Values.Look(ref age, "age");
        }

        protected override void Tick()
        {
            base.Tick();
            age++;

            int flightAge = age - delayTicks;
            if (flightAge >= 0)
            {
                float progress = Mathf.Clamp01(flightAge / (float)flightTicks);
                exactPosition = start + direction * (travelDistance * progress);
                exactPosition.Y = AltitudeLayer.MoteOverhead.AltitudeFor()
                    + Mathf.Sin(progress * Mathf.PI) * arcHeight;

                int bounceAge = flightAge - flightTicks;
                if (bounceAge >= 0 && bounceTicks > 0 && bounceCount > 0)
                {
                    float bounceProgress = Mathf.Clamp01(bounceAge / (float)bounceTicks);
                    float envelope = 1f - bounceProgress;
                    exactPosition.Y += Mathf.Abs(
                        Mathf.Sin(bounceProgress * Mathf.PI * bounceCount))
                        * bounceHeight
                        * envelope;
                }
            }

            if (age >= delayTicks + flightTicks + bounceTicks + settledTicks)
            {
                Destroy(DestroyMode.Vanish);
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (age < delayTicks)
            {
                return;
            }

            int flightAge = age - delayTicks;
            int movingAge = Mathf.Min(flightAge, flightTicks + bounceTicks);
            float rotation = startingAngle
                + spinDegreesPerTick * Mathf.Min(flightAge, flightTicks)
                + spinDegreesPerTick * 0.35f * Mathf.Max(0, movingAge - flightTicks);
            Vector2 drawSize = def.graphicData?.drawSize.ToNative() ?? new Vector2(0.3f, 0.3f);
            Vector3 scale = new Vector3(drawSize.X, 1f, drawSize.Y);
            material = material ?? MaterialPool.MatFrom(def.graphicData.texPath, ShaderDatabase.Cutout);
            Graphics.DrawMesh(
                MeshPool.plane10,
                SpatialMath.CreateTransform(exactPosition, Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation * Mathf.Deg2Rad), scale).ToGame(),
                material,
                0);
        }
    }
}
