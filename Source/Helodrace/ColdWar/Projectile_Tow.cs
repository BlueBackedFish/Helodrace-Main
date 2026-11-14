using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Ballistics;
using UnityEngine;
using Verse;
using Verse.Sound;
using Vector3 = System.Numerics.Vector3;
using Color = Waylith.Math.Color;

namespace Helodrace
{
    /// <summary>
    /// TOW guidance and appearance. The airframe, motor and attack profile are the projectile's
    /// <see cref="GuidedMissileExtension"/>. Combat Extended's TOW (Projectile_TowCE) still flies on its own trajectory
    /// and reads the motor, coast and turn fields here; the vanilla missile does not.
    /// </summary>
    public class TowProjectileExtension : DefModExtension
    {
        public string normalTexPath;
        public string ignitionTexPath;
        public int ignitionDelayTicks = 3;
        public int thrustTicks = 96;
        public int decelerationTicks = 120;
        public float coastSpeedFactor = 0.58f;
        public float turnDegreesPerTick = 2.5f;
        public float oscillationDegrees = 0.45f;
        public float oscillationCyclesPerSecond = 1.15f;
        public float terminalGuidanceDistance = 12f;
        public float terminalOscillationFactor = 0.15f;
        /// <summary>Tracker field of view around the launch line; a missile outside it can no longer be guided.</summary>
        public float maximumLaunchDeviationDegrees = 55f;
        public float textureRotationOffsetDegrees;
    }

    /// <summary>
    /// SACLOS wire-guided TOW: the gunner holds the sight on the target and the launcher steers the missile onto that
    /// line every tick. Guidance ends when the wire is cut, the launcher is lost, smoke hides the target or the missile
    /// leaves the tracker's field of view; the missile then flies on and falls (Docs/Guided_Missile_Flight.md).
    /// </summary>
    [StaticConstructorOnStartup]
    public class Projectile_Tow : Projectile_GuidedMissile
    {
        private const int SmokeCheckInterval = 6;
        private const float SmokeDriftMin = 2f;
        private const float SmokeDriftMax = 3f;
        private const float SmokeDriftTotalMin = 20f;
        private const float SmokeDriftTotalMax = 40f;
        private const int LauncherGraceTicks = 10;

        private float driftDegreesPerTick;
        private float driftDegreesLeft;
        private Vector3 initialGuidanceDirection;
        private ThingWithComps launcherPlatform;
        private bool ignitionSoundStarted;
        private bool ignitionSoundEnded;
        private GuidanceWire wire;

        private Material normalMaterial;
        private Material ignitionMaterial;
        private static Material wireMaterial;
        private Sustainer ignitionSustainer;

        private TowProjectileExtension Extension => def.GetModExtension<TowProjectileExtension>();

        public ThingWithComps LauncherPlatform => launcherPlatform;
        public List<Vector3> WirePath => Wire.Path;
        private GuidanceWire Wire => wire ??= new GuidanceWire(0.045f, 0.09f, WireMaterial);
        private ITowGuidanceSource GuidanceSource => launcherPlatform?.AllComps.OfType<ITowGuidanceSource>().FirstOrDefault();
        private bool LauncherAvailable => launcherPlatform != null && !launcherPlatform.Destroyed &&
            launcherPlatform.Map == Map && (GuidanceSource?.CanGuideTow ?? true);

        private static Material WireMaterial => wireMaterial ??=
            SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.58f, 0.48f, 0.32f).ToGame());

        public override void Launch(Thing launcher, UnityEngine.Vector3 origin, LocalTargetInfo usedTarget, LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags, bool preventFriendlyFire, Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            launcherPlatform = ResolveLauncherPlatform(launcher, equipment);
            RegisterWithLauncher();
        }

        protected override void OnFlightInitialized(Vector3 launchDirection)
        {
            if (initialGuidanceDirection.LengthSquared() < 0.001f) initialGuidanceDirection = launchDirection;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref driftDegreesPerTick, "towDriftDegreesPerTick");
            Scribe_Values.Look(ref driftDegreesLeft, "towDriftDegreesLeft");
            NativeVectorScribe.Look(ref initialGuidanceDirection, "towInitialGuidanceDirection");
            Scribe_References.Look(ref launcherPlatform, "towLauncherPlatform");
            Wire.ExposeData("towWirePath");
            Scribe_Values.Look(ref ignitionSoundStarted, "towIgnitionSoundStarted");
            Scribe_Values.Look(ref ignitionSoundEnded, "towIgnitionSoundEnded");
        }

        protected override void BeforeGuidance()
        {
            RegisterWithLauncher();
            // Unusual turret verbs can expose the manning pawn or held gun first; give equipment/holder resolution a
            // few flight ticks to find the source.
            if (guidanceActive && !LauncherAvailable && FlightTicks >= LauncherGraceTicks) SeverGuidanceWire();
            // Start or maintain audio before movement so an impact on this tick still ends the motor sound.
            MaintainIgnitionSound();
        }

        protected override bool TryGetAimPoint(out Vector3 aim)
        {
            aim = default;
            if (!LauncherAvailable) return false;
            aim = intendedTarget.CenterVector3.ToNative();
            aim.Y = 0f;
            Vector3 velocity = TrackTargetVelocity(aim, 0.55f);
            float ticks = Vector3.Distance(GroundPosition, aim) / Math.Max(0.05f, Speed);
            aim += velocity * Math.Min(ticks, 30f);
            return true;
        }

        /// <summary>The gunner's small tracking weave, settling as the missile closes.</summary>
        protected override Vector3 ShapeDesiredDirection(Vector3 desired, float range)
        {
            TowProjectileExtension extension = Extension;
            float terminal = 1f - Math.Clamp(range / Math.Max(0.1f, extension?.terminalGuidanceDistance ?? 12f), 0f, 1f);
            terminal = terminal * terminal * (3f - 2f * terminal);
            float scale = 1f + (Math.Clamp(extension?.terminalOscillationFactor ?? 0.15f, 0f, 1f) - 1f) * terminal;
            float cyclesPerTick = Math.Max(0f, extension?.oscillationCyclesPerSecond ?? 1.15f) / 60f;
            float phase = thingIDNumber * 0.173f + FlightTicks * cyclesPerTick * MathF.PI * 2f;
            float weave = MathF.Sin(phase) * Math.Max(0f, extension?.oscillationDegrees ?? 0.45f) * scale;
            return SpatialMath.RotateAroundY(desired, weave);
        }

        /// <summary>The launcher's tracker only sees the missile within its field of view around the launch line.</summary>
        protected override bool WithinGuidanceField(Vector3 aim, Vector3 desired) => launcherPlatform == null ||
            InsideTrackerField(launcherPlatform.DrawPos.ToNative(), initialGuidanceDirection, Extension?.maximumLaunchDeviationDegrees ?? 55f);

        /// <summary>Without the gunner's corrections after losing sight, the missile wanders off its line before it settles.</summary>
        protected override Vector3? UnguidedCommand()
        {
            if (driftDegreesLeft <= 0f) return null;
            float turn = Math.Min(Math.Abs(driftDegreesPerTick), driftDegreesLeft);
            driftDegreesLeft -= turn;
            Vector3 desired = SpatialMath.RotateAroundY(FlightDirection, turn * Math.Sign(driftDegreesPerTick));
            return MissileFlightModel.SteerToward(state, desired, 1f);
        }

        protected override void AfterFlightTick()
        {
            if (guidanceActive && TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint))
            {
                Wire.Update(launcherPoint, missilePoint);
                if (Wire.Snagged(Map, launcherPoint, missilePoint, IgnoresWireContact, out Thing tree)) SeverGuidanceWire(tree);
                else if (FlightTicks % SmokeCheckInterval == 0 && SightObscuredBySmoke()) LoseSightInSmoke();
            }
            EmitMotorEffects();
        }

        protected override bool IgnoresObstacle(Thing thing) => thing == launcherPlatform || thing == Launcher;

        private bool IgnoresWireContact(Thing thing) => thing == launcherPlatform || thing == Launcher || thing == equipment || thing == this;

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EndIgnitionSound();
            base.Destroy(mode);
        }

        protected override float TextureRotationOffsetDegrees => Extension?.textureRotationOffsetDegrees ?? 0f;

        protected override Material BodyMaterial => MotorBurning ? IgnitionMaterial : NormalMaterial;

        protected override void DrawExtras()
        {
            if (guidanceActive && TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint))
                Wire.Draw(launcherPoint, missilePoint, AltitudeLayer.MoteOverhead.AltitudeFor() + 0.02f);
        }

        public bool TryChangeTarget(LocalTargetInfo newTarget)
        {
            if (!guidanceActive || Map == null || !newTarget.IsValid || !newTarget.Cell.InBounds(Map)) return false;
            intendedTarget = newTarget;
            usedTarget = newTarget;
            destination = newTarget.CenterVector3;
            ResetTargetTrack();
            return true;
        }

        private void RegisterWithLauncher()
        {
            launcherPlatform ??= ResolveLauncherPlatform(Launcher, equipment);
            CompTowLauncher launcherComp = launcherPlatform?.TryGetComp<CompTowLauncher>();
            if (launcherComp != null && launcherComp.ActiveMissile != this) launcherComp.SetActiveMissile(this);
        }

        private ThingWithComps ResolveLauncherPlatform(Thing launcher, Thing equipmentThing)
        {
            if (launcher is ThingWithComps directLauncher && directLauncher.TryGetComp<CompTowLauncher>() != null) return directLauncher;

            IThingHolder holder = equipmentThing?.ParentHolder;
            for (int depth = 0; holder != null && depth < 5; depth++)
            {
                if (holder is ThingWithComps turret && turret.TryGetComp<CompTowLauncher>() != null) return turret;
                if (holder is ThingOwner owner) holder = owner.Owner;
                else if (holder is Thing thing) holder = thing.ParentHolder;
                else break;
            }

            // Turret verbs can identify the manning pawn as the launcher on some firing paths. Recover the physical TOW
            // from its gun or its mannable comp so retargeting never depends on that distinction.
            if (Map == null) return null;
            Building_TurretGun nearestTow = null;
            float nearestDistanceSquared = float.MaxValue;
            foreach (Thing thing in Map.listerThings.AllThings)
            {
                if (!(thing is Building_TurretGun turret) || turret.TryGetComp<CompTowLauncher>() == null) continue;
                bool ownsGun = equipmentThing != null && turret.GunCompEq?.parent == equipmentThing;
                bool hasLauncherPawn = launcher is Pawn pawn && turret.TryGetComp<CompMannable>()?.ManningPawn == pawn;
                if (ownsGun || hasLauncherPawn) return turret;
                float distanceSquared = (turret.DrawPos.ToNative() - GroundPosition).LengthSquared();
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestTow = turret;
                    nearestDistanceSquared = distanceSquared;
                }
            }

            // The projectile originates inside its launcher, so a short distance fallback is unambiguous even for
            // unmanned test fire.
            return nearestTow != null && nearestDistanceSquared <= 4f ? nearestTow : null;
        }

        private Material NormalMaterial => normalMaterial ??= MaterialPool.MatFrom(Extension?.normalTexPath ?? def.graphicData.texPath, ShaderDatabase.Cutout);

        private Material IgnitionMaterial => ignitionMaterial ??= MaterialPool.MatFrom(Extension?.ignitionTexPath ?? def.graphicData.texPath, ShaderDatabase.Cutout);

        private void EmitMotorEffects()
        {
            if (!MotorBurning || Map == null || FlightTicks % 2 != 0) return;
            FleckMaker.ThrowFireGlow(EffectPosition, Map, 0.35f);
            FleckMaker.ThrowSmoke(EffectPosition, Map, 0.18f);
        }

        private void MaintainIgnitionSound()
        {
            if (!MotorBurning)
            {
                if (ignitionSoundStarted) EndIgnitionSound();
                return;
            }

            ignitionSoundStarted = true;
            if (ignitionSoundEnded || Map == null) return;
            if (ignitionSustainer == null || ignitionSustainer.Ended)
            {
                SoundDef soundDef = DefDatabase<SoundDef>.GetNamedSilentFail("HD_TOWMissile");
                if (soundDef != null)
                    ignitionSustainer = SoundStarter.TrySpawnSustainer(soundDef, SoundInfo.InMap(new TargetInfo(this), MaintenanceType.PerTick));
            }
            ignitionSustainer?.Maintain();
        }

        private void EndIgnitionSound()
        {
            if (!ignitionSoundStarted || ignitionSoundEnded) return;
            ignitionSoundEnded = true;
            if (ignitionSustainer != null && !ignitionSustainer.Ended)
            {
                // HD_TOWMissile uses HD_TOWMissileEnd as its sustainStopSound.
                ignitionSustainer.End();
            }
            else if (Map != null)
            {
                // Covers loading a save during ignition before the sustainer has been recreated on the next tick.
                DefDatabase<SoundDef>.GetNamedSilentFail("HD_TOWMissileEnd")?.PlayOneShot(new TargetInfo(Position, Map));
            }
            ignitionSustainer = null;
        }

        // SACLOS: the gunner must see both the missile and the target. A covering smoke screen on either sight line
        // ends guidance.
        private bool SightObscuredBySmoke()
        {
            if (launcherPlatform == null || Map == null) return false;
            IntVec3 launcher = launcherPlatform.Position;
            IntVec3 target = intendedTarget.Cell;
            return LineSmoked(launcher, Position) || (target.IsValid && LineSmoked(launcher, target));
        }

        private bool LineSmoked(IntVec3 from, IntVec3 to)
        {
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(from, to))
                if (RaidSmokeUtility.CoveringSmokeAt(Map, cell)) return true;
            return false;
        }

        private void LoseSightInSmoke()
        {
            LoseGuidance();
            // A steady random turn of 20-40 degrees in all, then the missile flies on and falls.
            driftDegreesPerTick = Rand.Range(SmokeDriftMin, SmokeDriftMax) * (Rand.Bool ? 1f : -1f);
            driftDegreesLeft = Rand.Range(SmokeDriftTotalMin, SmokeDriftTotalMax);
            if (Map != null && launcherPlatform?.Faction == Faction.OfPlayer)
                Messages.Message("HD_TOW_GuidanceLostSmoke".Translate(), this, MessageTypeDefOf.NegativeEvent, false);
        }

        private void SeverGuidanceWire(Thing obstruction = null)
        {
            if (!guidanceActive) return;
            LoseGuidance();
            if (Map != null && launcherPlatform?.Faction == Faction.OfPlayer)
            {
                string reason = obstruction == null
                    ? "HD_TOW_WireSevered".Translate().ToString()
                    : "HD_TOW_WireSnagged".Translate(obstruction.LabelNoCount).ToString();
                Messages.Message(reason, this, MessageTypeDefOf.NegativeEvent, false);
            }
        }

        private bool TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint)
        {
            launcherPoint = default;
            missilePoint = default;
            if (Map == null || !LauncherAvailable) return false;
            ITowGuidanceSource source = GuidanceSource;
            if (source != null)
            {
                launcherPoint = source.TowWireOrigin;
            }
            else
            {
                launcherPoint = launcherPlatform.DrawPos.ToNative();
                if (launcherPlatform is Building_TurretGun building && building.Top != null)
                    launcherPoint += SpatialMath.RotateAroundY(Vector3.UnitZ, building.Top.CurRotation) * 0.25f;
            }
            missilePoint = DrawPos.ToNative();
            launcherPoint.Y = 0f;
            missilePoint.Y = 0f;
            return true;
        }
    }
}
