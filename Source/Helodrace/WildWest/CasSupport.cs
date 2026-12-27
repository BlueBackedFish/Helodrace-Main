using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Helodrace
{
    public static class HelodCasCombatBridge
    {
        public delegate bool ProjectileLaunchHandler(ThingDef projectileDef,
            Pawn launcher, Vector3 origin, IntVec3 impact, Map map);
        public delegate bool MunitionImpactHandler(HelodCasFallingBomb munition,
            Map map);

        public static ProjectileLaunchHandler ExternalProjectileLauncher;
        public static MunitionImpactHandler ExternalMunitionImpact;

        public static bool TryLaunchProjectile(ThingDef projectileDef,
            Pawn launcher, Vector3 origin, IntVec3 impact, Map map)
        {
            ProjectileLaunchHandler handler = ExternalProjectileLauncher;
            if (handler == null)
            {
                return false;
            }

            try
            {
                return handler(projectileDef, launcher, origin, impact, map);
            }
            catch (System.Exception exception)
            {
                Log.ErrorOnce("[Helodrace] External CAS projectile handler failed: "
                    + exception, 1976431201);
                return false;
            }
        }

        public static bool TryImpactMunition(HelodCasFallingBomb munition, Map map)
        {
            MunitionImpactHandler handler = ExternalMunitionImpact;
            if (handler == null)
            {
                return false;
            }

            try
            {
                return handler(munition, map);
            }
            catch (System.Exception exception)
            {
                Log.ErrorOnce("[Helodrace] External CAS impact handler failed: "
                    + exception, 1976431202);
                return false;
            }
        }
    }

    public enum HelodCasAttackKind
    {
        Bombing,
        Strafing,
        Hydra70,
        AGR20A,
        Maverick,
        GBU31,
        GBU54,
        Hellfire
    }

    public enum HelodCasAircraftKind
    {
        P47,
        A10C,
        MQ1C,
        MH60M
    }

    public enum HelodCasGuidanceMode
    {
        TalkOn,
        Flare,
        Laser
    }

    public sealed class HelodCasLaserDesignatorExtension : DefModExtension
    {
        public float baseGuidanceChance = 0.90f;
        public float weatherPenaltyFactor = 0.75f;
        public bool adjustsGbu54Scatter = true;
        public bool usesPilotSignalVisual;
        public string guidanceGraphicPath;
        public float guidanceGraphicSize = 0.8f;
        public float guidanceGraphicRotationOffset = -90f;
        public float guidanceGraphicForwardOffset = 0.28f;
        public float guidanceGraphicLateralOffset = 0.16f;
        public bool fixedGuidanceGraphicPosition;
    }

    /// <summary>What an IZLID guiding a CAS pilot shows at the moment (see MapComponent_HelodCasSupport.LaserSignalPhase).</summary>
    public enum HelodCasLaserSignalPhase
    {
        None,
        Sky,
        Pause,
        Target
    }

    public enum HelodCasRunState
    {
        Approaching,
        GoAround,
        Attacking
    }

    public enum HelodCasAircraftPhase
    {
        NotStarted,
        Entry,
        Dive,
        Recovery,
        AbortTurn,
        StrafeApproach,
        Strafing,
        StrafeExit,
        Complete,
        LevelAttack
    }

    public enum HelodCasAircraftTickEvent
    {
        None,
        ReleaseBombPair,
        StrafeBurst,
        Complete
    }

    public static class HelodCasSupportUtility
    {
        public const int EntryEdgeDepth = 5;
        public const float MajorScatterRadius = 8f;
        public const float MinorScatterRadius = 3f;
        public const int AircraftCount = 2;
        public const int BombsPerAircraft = 2;
        public const int P47Playtime = 4;
        public const int A10CPlaytime = 6;
        // The MQ-1C is the HIGH bases' cheap option: one drone with four Hellfires that loiters for a day
        // (12 two-hour blocks), billed once per flight. Attacks do not shorten its time on station.
        public const int MQ1CPlaytime = 12;
        // When the drone is down to its last missile a fully armed relief drone takes over after this long, once.
        public const int MQ1CReliefDelayTicks = 6 * 2500;
        // The MH-60M DAP is the HIGH bases' gunship: one helicopter at half the speed of the aeroplanes. It fires
        // its Hellfires from stand-off and turns away instead of flying over the target.
        public const int MH60MPlaytime = 6;
        public const int MH60MHellfires = 12;
        public const int MH60MSalvoMaximum = 4;
        public const float HelicopterAttackSpeed = 0.50f;
        public const float HelicopterAttackDistance = 70f;
        public const float HelicopterReleaseDistance = 60f;
        public const int HelicopterBreakDelayTicks = 30;
        public const float HelicopterExitMargin = 10f;
        public const int HellfireSalvoIntervalTicks = 20;
        // Two M134s fixed forward in the gunner windows, 3,600 rounds a minute each.
        public const int M134RoundsPerBurst = 8;
        public const float M134TicksPerBurst = 4f;
        public const string M134ProjectileDefName = "HD_Projectile_M134Round";
        public const string M134SoundDefName = "Shot_Minigun";
        public const int PlaytimeDecayTicks = 2 * 2500;
        public const int GuidanceFailuresPerPlaytime = 3;
        public const int ArrivalDelayTicks = 3 * 60;
        public const int GoAroundMinimumTicks = 10 * 60;
        public const int GoAroundMaximumTicks = 14 * 60;
        public const int A10CGoAroundMinimumTicks = 6 * 60;
        public const int A10CGoAroundMaximumTicks = 8 * 60;
        public const int GoAroundTurnTicks = 45;
        public const int GoAroundExitTicks = 180;
        public const float GoAroundTurnRadius = 4f;
        public const float AbortTurnRadius = 14.32f;
        public const float AbortTurnAngleDegrees = 225f;
        public const float GoAroundExitSpeed = 0.60f;
        public const float AircraftAttackSpeed = 1.00f;
        public const float AircraftDiveMinimumSpeed = AircraftAttackSpeed * 0.82f;
        public const float AircraftRecoverySpeed = AircraftAttackSpeed;
        public const int AircraftRecoveryTicks = 4 * 60;
        public const float DiveDistance = 60f;
        public const float BombReleaseDistance = 30f;
        public const float SelfPropelledAttackDistance = 120f;
        public const float SelfPropelledReleaseDistance = 110f;
        public const float StrafeLength = 30f;
        public const float StrafeWidth = 2.5f;
        public const float GroundReferenceRadius = 10f;
        public const float StrafeApproachDistance = 15f;
        public const float A10CStrafeApproachDistance = 80f;
        public const float StrafeSpeedFactor = 0.97f;
        public const float StrafeMinimumScale = 0.96f;
        public const float StrafeTurnRadius = 14.32f;
        public const float StrafeExitTurnAngleDegrees = 210f;
        public const int StrafeRoundsPerBurst = 8;
        public const float StrafeRoundsPerMinute = 750f;
        public const float StrafeTicksPerBurst = 60f * 60f / StrafeRoundsPerMinute;
        public const float StrafeBulletLeadDistance = 15f;
        public const float A10CStrafeBulletLeadDistance = 30f;
        public const float A10CRoundsPerMinute = 4200f;
        public const float A10CRoundsPerTick = A10CRoundsPerMinute / (60f * 60f);
        public const int A10CStrafeRoundCount = 90;
        public const float A10CMuzzleForwardOffset = 3.5f;
        public const string StrafeProjectileDefName = "HD_Bullet_12799M2Ball_Proj";
        public const string StrafeSoundDefName = "HD_M2Fire";
        public const int FollowupEntryIntervalTicks = 12 * 60;
        public const int CancellationLockBeforeReleaseTicks = 60;
        public const int BombFallTicks = 75;
        public const float MunitionDrawScale = 2.5f;
        public const float BombExplosionRadius = 6.2f;
        public const int BombDamage = 180;
        public const float BombArmorPenetration = 0.45f;
        public const float GBU54LaserScatterMultiplier = 0.5f;
        public const int IzlidSkySignalTicks = 60;
        public const int IzlidSignalPauseTicks = 20;
        public const int IzlidTargetSignalTicks = 3 * 60;
        public const float IzlidSkyBeamLength = 42f;
        public const int IzlidSkyBeamSegments = 14;
        public const float TalkOnGoAroundBonus = 0.12f;
        public const float FlareGoAroundBonus = 0.08f;
        public const float TalkOnFlareAssistRadius = 10f;
        public const float SimilarPawnRadius = 8f;
        public const float FlareSnapRadius = 3f;
        public const string AircraftTexturePath = "Effects/CAS/HD_P47_CAS";
        public const string BombTexturePath = "Effects/CAS/Bombs/HD_ANM64_proj";

        public static string AircraftLabel(HelodCasAircraftKind aircraftKind)
        {
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.A10C: return "A-10C";
                case HelodCasAircraftKind.MQ1C: return "MQ-1C";
                case HelodCasAircraftKind.MH60M: return "MH-60M DAP";
                default: return "P-47";
            }
        }

        public static HelodCasAircraftKind AircraftForForwardBase(
            HelodForwardBase forwardBase)
        {
            return AircraftForFaction(forwardBase?.Faction);
        }

        public static HelodCasAircraftKind AircraftForFaction(Faction faction)
        {
            return IsHighProvider(faction)
                ? HelodCasAircraftKind.A10C
                : HelodCasAircraftKind.P47;
        }

        /// <summary>HIGH bases send A-10C pairs, a single MH-60M DAP or, as the cheaper option, a single MQ-1C; the others send P-47 pairs.</summary>
        public static bool IsAircraftAllowed(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind)
        {
            HelodCasAircraftKind primary = AircraftForForwardBase(forwardBase);
            return primary == aircraftKind
                || primary == HelodCasAircraftKind.A10C && (aircraftKind == HelodCasAircraftKind.MQ1C
                    || aircraftKind == HelodCasAircraftKind.MH60M);
        }

        public static bool IsHelicopter(HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.MH60M;
        }

        public static float AttackSpeed(HelodCasAircraftKind aircraftKind)
        {
            return IsHelicopter(aircraftKind) ? HelicopterAttackSpeed : AircraftAttackSpeed;
        }

        /// <summary>
        /// An MQ-1C flight is billed as one CAS use when it is requested, however many Hellfire attacks it then flies;
        /// the other flights are billed one use per attack.
        /// </summary>
        public static bool BilledPerFlight(HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.MQ1C;
        }

        /// <summary>Only time and guidance failures shorten the station; attacks do not (MQ-1C).</summary>
        public static bool TimeOnlyPlaytime(HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.MQ1C;
        }

        /// <summary>A fully armed relief aircraft takes over once when the flight is down to its last round (MQ-1C).</summary>
        public static bool HasRelief(HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.MQ1C;
        }

        public static int ReliefDelayTicks(HelodCasAircraftKind aircraftKind)
        {
            return MQ1CReliefDelayTicks;
        }

        private static bool IsHighProvider(Faction faction)
        {
            return faction?.def?.defName != null
                && faction.def.defName.IndexOf("High", StringComparison.OrdinalIgnoreCase)
                    >= 0;
        }

        public static int Playtime(HelodCasAircraftKind aircraftKind)
        {
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.A10C: return A10CPlaytime;
                case HelodCasAircraftKind.MQ1C: return MQ1CPlaytime;
                case HelodCasAircraftKind.MH60M: return MH60MPlaytime;
                default: return P47Playtime;
            }
        }

        /// <summary>P-47 and A-10C fly as pairs; the MQ-1C and the MH-60M DAP come alone.</summary>
        public static int AircraftCountFor(HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.MQ1C || IsHelicopter(aircraftKind) ? 1 : AircraftCount;
        }

        public static float StrafeApproachDistanceFor(
            HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.A10C
                ? A10CStrafeApproachDistance : StrafeApproachDistance;
        }

        public static float StrafeBulletLeadDistanceFor(
            HelodCasAircraftKind aircraftKind)
        {
            return aircraftKind == HelodCasAircraftKind.A10C
                ? A10CStrafeBulletLeadDistance : StrafeBulletLeadDistance;
        }

        public static string AircraftTexture(HelodCasAircraftKind aircraftKind)
        {
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.A10C: return "Effects/CAS/A10/HD_A10C";
                case HelodCasAircraftKind.MQ1C: return "Weapons/ModernWar/Drones/HD_MQ1_Hellfire4";
                // The whole armed helicopter in one picture, for menus; in flight HelodCasGunshipVisual draws it in parts.
                case HelodCasAircraftKind.MH60M: return HelodCasGunshipVisual.TextureRoot + "UI";
                default: return AircraftTexturePath;
            }
        }

        public static float AircraftDrawSize(HelodCasAircraftKind aircraftKind)
        {
            // MQ-1C: the drone sprite (wingspan 95% of the canvas, 14.66 m model) at the A-10C's CAS scale
            // (2.19 m per cell: 17.5 m span over 97% of 8.25 cells), so 14.66 / 2.19 / 0.95 = 7.0.
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.A10C: return 8.25f;
                case HelodCasAircraftKind.MQ1C: return 7.0f;
                case HelodCasAircraftKind.MH60M: return HelodCasGunshipVisual.DrawSize;
                default: return 6.5f;
            }
        }

        public static bool SupportsAttack(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.P47:
                    return attackKind == HelodCasAttackKind.Bombing
                        || attackKind == HelodCasAttackKind.Strafing;
                case HelodCasAircraftKind.MQ1C:
                    return attackKind == HelodCasAttackKind.Hellfire;
                case HelodCasAircraftKind.MH60M:
                    return attackKind == HelodCasAttackKind.Hellfire
                        || attackKind == HelodCasAttackKind.Strafing;
                default:
                    return attackKind != HelodCasAttackKind.Bombing
                        && attackKind != HelodCasAttackKind.Hellfire;
            }
        }

        public static void ScatterFor(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind, out float major, out float minor)
        {
            major = MajorScatterRadius;
            minor = MinorScatterRadius;
            if (aircraftKind == HelodCasAircraftKind.P47)
            {
                return;
            }
            switch (attackKind)
            {
                case HelodCasAttackKind.Hellfire: major = 1.2f; minor = 0.5f; break;
                case HelodCasAttackKind.Hydra70: major = 5f; minor = 2f; break;
                case HelodCasAttackKind.AGR20A: major = 2f; minor = 0.8f; break;
                case HelodCasAttackKind.Maverick: major = 1.5f; minor = 0.6f; break;
                case HelodCasAttackKind.GBU31: major = 2.5f; minor = 1f; break;
                case HelodCasAttackKind.GBU54: major = 1f; minor = 0.4f; break;
            }
        }

        public static int MunitionCount(HelodCasAttackKind attackKind)
        {
            switch (attackKind)
            {
                case HelodCasAttackKind.Hydra70: return 7;
                case HelodCasAttackKind.AGR20A: return 4;
                case HelodCasAttackKind.Maverick:
                case HelodCasAttackKind.GBU31:
                case HelodCasAttackKind.GBU54:
                case HelodCasAttackKind.Hellfire: return 1;
                default: return BombsPerAircraft;
            }
        }

        /// <summary>The caller picks how many missiles each aircraft launches.</summary>
        public static bool ChoosesLaunchCount(HelodCasAircraftKind aircraftKind, HelodCasAttackKind attackKind)
        {
            return attackKind == HelodCasAttackKind.AGR20A
                || IsHelicopter(aircraftKind) && attackKind == HelodCasAttackKind.Hellfire;
        }

        public static bool UsesSequentialTargets(HelodCasAttackKind attackKind)
        {
            return true;
        }

        public static bool UsesAttackCorridor(HelodCasAttackKind attackKind)
        {
            return attackKind == HelodCasAttackKind.Strafing
                || attackKind == HelodCasAttackKind.Hydra70;
        }

        public static bool UsesAreaFire(HelodCasAttackKind attackKind)
        {
            return attackKind == HelodCasAttackKind.Bombing
                || attackKind == HelodCasAttackKind.Strafing
                || attackKind == HelodCasAttackKind.Hydra70;
        }

        public static bool IsGuidedMissile(HelodCasAttackKind attackKind)
        {
            return attackKind == HelodCasAttackKind.AGR20A
                || attackKind == HelodCasAttackKind.Maverick
                || attackKind == HelodCasAttackKind.Hellfire;
        }

        public static bool IsSelfPropelledMunition(HelodCasAttackKind attackKind)
        {
            return attackKind == HelodCasAttackKind.Hydra70
                || attackKind == HelodCasAttackKind.AGR20A
                || attackKind == HelodCasAttackKind.Maverick
                || attackKind == HelodCasAttackKind.Hellfire;
        }

        /// <summary>The laser spot a laser-guided plan is flown onto, held by the pawn the plan was built on.</summary>
        public static bool TryGetLaserGuidance(HelodCasAttackPlan plan, Map map, out LaserSpot spot)
        {
            spot = default;
            return plan?.GuidanceMode == HelodCasGuidanceMode.Laser
                && LaserDesignation.TryGetSpotOf(plan.LaserDesignator, out spot)
                && spot.Map == map;
        }

        public static float WeatherGuidancePenalty(Map map)
        {
            if (map?.weatherManager == null)
            {
                return 0f;
            }
            float weatherAccuracy = map.weatherManager.curWeather
                ?.accuracyMultiplier ?? 1f;
            float visibilityLoss = Mathf.Clamp01(1f - weatherAccuracy);
            float rain = Mathf.Clamp01(map.weatherManager.RainRate);
            return Mathf.Clamp(visibilityLoss * 0.35f + rain * 0.10f,
                0f, 0.35f);
        }

        public static float AttackApproachDistance(HelodCasAttackKind attackKind)
        {
            return IsSelfPropelledMunition(attackKind)
                ? SelfPropelledAttackDistance : DiveDistance;
        }

        public static float MunitionReleaseDistance(HelodCasAttackKind attackKind)
        {
            return IsSelfPropelledMunition(attackKind)
                ? SelfPropelledReleaseDistance : BombReleaseDistance;
        }

        public static float AttackApproachDistance(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            return IsHelicopter(aircraftKind) ? HelicopterAttackDistance
                : AttackApproachDistance(attackKind);
        }

        public static float MunitionReleaseDistance(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            return IsHelicopter(aircraftKind) ? HelicopterReleaseDistance
                : MunitionReleaseDistance(attackKind);
        }

        public static bool RequiresDive(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            if (aircraftKind == HelodCasAircraftKind.P47)
            {
                return attackKind == HelodCasAttackKind.Bombing;
            }
            if (aircraftKind == HelodCasAircraftKind.MQ1C || IsHelicopter(aircraftKind))
            {
                return false; // launch their Hellfires from level flight
            }
            return attackKind == HelodCasAttackKind.Hydra70
                || attackKind == HelodCasAttackKind.AGR20A
                || attackKind == HelodCasAttackKind.Maverick;
        }

        public static int TargetDesignationCount(HelodCasAttackKind attackKind)
        {
            return 1;
        }

        /// <summary>
        /// Ammunition of the whole flight (every aircraft in it). An attack takes its munition count from each aircraft
        /// (<see cref="AmmoCost"/>); a strafing pass takes one from each. Per-aircraft loads follow the real
        /// hardpoints (Docs/CAS_Loadouts.md).
        /// </summary>
        public static int InitialAmmo(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            return AircraftCountFor(aircraftKind) * AmmoPerAircraft(aircraftKind, attackKind);
        }

        public static int AmmoPerAircraft(HelodCasAircraftKind aircraftKind,
            HelodCasAttackKind attackKind)
        {
            switch (aircraftKind)
            {
                case HelodCasAircraftKind.P47:
                    // Two bombs a run (BombsPerAircraft) for 2 bombing runs, 2 strafing passes each.
                    return attackKind == HelodCasAttackKind.Bombing ? 4
                        : attackKind == HelodCasAttackKind.Strafing ? 2 : 0;
                case HelodCasAircraftKind.MQ1C:
                    // Four underwing hardpoints, one AGM-114 on each.
                    return attackKind == HelodCasAttackKind.Hellfire ? 4 : 0;
                case HelodCasAircraftKind.MH60M:
                    // Stub wings: a four-rail M299 on each inner station, a two-rail M310 on each outer one.
                    return attackKind == HelodCasAttackKind.Hellfire ? MH60MHellfires
                        : attackKind == HelodCasAttackKind.Strafing ? 4 : 0;
            }
            // A-10C, 11 stations: targeting pod and ECM pod on the outer ones, centre station empty, and
            // 1 LAU-131 of Hydra 70, 1 LAU-131 of AGR-20A, 2 AGM-65 on LAU-117 (stations 3 and 9),
            // 1 GBU-31 and 1 GBU-54 on the remaining wing stations; the GAU-8/A for 4 passes.
            switch (attackKind)
            {
                case HelodCasAttackKind.Strafing: return 4;
                case HelodCasAttackKind.Hydra70:
                case HelodCasAttackKind.AGR20A: return 7;
                case HelodCasAttackKind.Maverick: return 2;
                case HelodCasAttackKind.GBU31:
                case HelodCasAttackKind.GBU54: return 1;
                default: return 0;
            }
        }

        public static int AmmoCost(HelodCasAttackKind attackKind,
            int munitionCount, int aircraftCount)
        {
            int perAircraft = attackKind == HelodCasAttackKind.Strafing
                ? 1 : Mathf.Max(1, munitionCount);
            return perAircraft * Mathf.Max(1, aircraftCount);
        }

        public static int MunitionReleaseInterval(HelodCasAttackKind attackKind)
        {
            if (attackKind == HelodCasAttackKind.Hydra70)
            {
                return 2;
            }
            if (attackKind == HelodCasAttackKind.Hellfire)
            {
                return HellfireSalvoIntervalTicks;
            }
            return attackKind == HelodCasAttackKind.AGR20A ? 3 : 0;
        }

        public static string MunitionTexture(HelodCasAttackKind attackKind)
        {
            switch (attackKind)
            {
                case HelodCasAttackKind.Hydra70: return "Effects/CAS/Bombs/HD_Hydra70_proj";
                case HelodCasAttackKind.AGR20A: return "Effects/CAS/Bombs/HD_AGR20A_proj";
                case HelodCasAttackKind.Maverick: return "Effects/CAS/Bombs/HD_Maverick_proj";
                case HelodCasAttackKind.GBU31: return "Effects/CAS/Bombs/HD_GBU31JDAM_proj";
                case HelodCasAttackKind.GBU54: return "Effects/CAS/Bombs/HD_GBU54LJDAM_proj";
                case HelodCasAttackKind.Hellfire: return "Weapons/ModernWar/Projectiles/HD_AGM114K_proj";
                default: return BombTexturePath;
            }
        }

        public static void MunitionDamage(HelodCasAttackKind attackKind,
            out float radius, out int damage, out float armorPenetration)
        {
            radius = BombExplosionRadius;
            damage = BombDamage;
            armorPenetration = BombArmorPenetration;
            switch (attackKind)
            {
                case HelodCasAttackKind.Hydra70: radius = 2.2f; damage = 42; armorPenetration = 0.35f; break;
                case HelodCasAttackKind.AGR20A: radius = 2.4f; damage = 65; armorPenetration = 0.65f; break;
                case HelodCasAttackKind.Maverick: radius = 3.2f; damage = 210; armorPenetration = 3.0f; break;
                case HelodCasAttackKind.GBU31: radius = 7.5f; damage = 360; armorPenetration = 1.1f; break;
                case HelodCasAttackKind.GBU54: radius = 5.5f; damage = 260; armorPenetration = 0.9f; break;
                // AGM-114K: 9 kg shaped-charge warhead, much lighter than the Maverick's 57 kg one.
                case HelodCasAttackKind.Hellfire: radius = 2.2f; damage = 150; armorPenetration = 2.2f; break;
            }
        }

        public static bool IsInRange(Map map, HelodForwardBase forwardBase)
        {
            if (map == null || forwardBase == null || forwardBase.Tile < 0)
            {
                return false;
            }

            int mapTile = map.Tile >= 0 ? map.Tile : map.Parent?.Tile ?? -1;
            return mapTile >= 0 && Find.WorldGrid.ApproxDistanceInTiles(forwardBase.Tile, mapTile)
                <= HelodForwardBaseServiceUtility.SupportRange(HelodForwardBaseService.CloseAirSupport);
        }

        public static bool CanUseBase(Map map, HelodForwardBase forwardBase)
        {
            return IsInRange(map, forwardBase)
                && forwardBase.HasService(HelodForwardBaseService.CloseAirSupport)
                && forwardBase.HasServiceCapacity(HelodForwardBaseService.CloseAirSupport);
        }

        public static void BeginTalkOnTargeting(Map map, HelodForwardBase forwardBase,
            Pawn caller, HelodCasAttackKind attackKind = HelodCasAttackKind.Bombing,
            HelodCasAircraftKind aircraftKind = HelodCasAircraftKind.P47)
        {
            BeginRouteTargeting(map, forwardBase, caller, HelodCasGuidanceMode.TalkOn,
                attackKind, aircraftKind);
        }

        public static void BeginFlareTargeting(Map map, HelodForwardBase forwardBase,
            Pawn caller, HelodCasAttackKind attackKind = HelodCasAttackKind.Bombing,
            HelodCasAircraftKind aircraftKind = HelodCasAircraftKind.P47)
        {
            if (!CasFlareTargetUtility.ActiveFlares(map).Any())
            {
                Messages.Message("HD_CAS_NoActiveFlare".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            BeginRouteTargeting(map, forwardBase, caller, HelodCasGuidanceMode.Flare,
                attackKind, aircraftKind);
        }

        public static void BeginLaserTargeting(Map map, HelodForwardBase forwardBase,
            Pawn caller, HelodCasAttackKind attackKind,
            HelodCasAircraftKind aircraftKind)
        {
            if (!LaserDesignation.AnySpot(map, caller?.Faction))
            {
                Messages.Message("HD_CAS_LaserUnavailable".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }
            BeginRouteTargeting(map, forwardBase, caller, HelodCasGuidanceMode.Laser,
                attackKind, aircraftKind);
        }

        private static void BeginRouteTargeting(Map map, HelodForwardBase forwardBase,
            Pawn caller, HelodCasGuidanceMode guidanceMode, HelodCasAttackKind attackKind,
            HelodCasAircraftKind aircraftKind)
        {
            if (!CanUseBase(map, forwardBase) || caller == null || caller.Map != map
                || SCR300RadioUtility.IsBlackout(map)
                || !IsAircraftAllowed(forwardBase, aircraftKind))
            {
                Messages.Message("HD_CAS_Unavailable".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            if (guidanceMode == HelodCasGuidanceMode.Laser)
            {
                if (!LaserDesignation.AnySpot(map, caller.Faction))
                {
                    Messages.Message("HD_CAS_LaserUnavailable".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
            }

            Find.WorldTargeter.StopTargeting();
            Find.Targeter.StopTargeting();
            Find.World.renderer.wantedMode = WorldRenderMode.None;
            Current.Game.CurrentMap = map;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            CameraJumper.TryJump(new TargetInfo(caller.Position, map));
            map.GetComponent<MapComponent_HelodCasSupport>()
                .BeginRouteTargeting(forwardBase, caller, guidanceMode, attackKind,
                    aircraftKind);
            string prompt = UsesSequentialTargets(attackKind)
                ? "HD_CAS_SequentialEntryPrompt".Translate(EntryEdgeDepth).ToString()
                : attackKind == HelodCasAttackKind.Hydra70
                ? "HD_CAS_HydraRoutePrompt".Translate(EntryEdgeDepth, StrafeLength,
                    StrafeWidth).ToString()
                : UsesAttackCorridor(attackKind)
                ? "HD_CAS_StrafeRoutePrompt".Translate(EntryEdgeDepth, StrafeLength,
                    StrafeWidth).ToString()
                : "HD_CAS_RoutePrompt".Translate(EntryEdgeDepth).ToString();
            Messages.Message(prompt,
                MessageTypeDefOf.NeutralEvent);
        }

        public static bool IsEntryCell(Map map, IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }
            int edgeDistance = Math.Min(Math.Min(cell.x, map.Size.x - 1 - cell.x),
                Math.Min(cell.z, map.Size.z - 1 - cell.z));
            return edgeDistance <= EntryEdgeDepth;
        }

        public static int SocialLevel(Pawn caller)
        {
            return caller?.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;
        }

        public static bool HasNearbyFlare(Map map, IntVec3 target)
        {
            float radiusSquared = TalkOnFlareAssistRadius * TalkOnFlareAssistRadius;
            return CasFlareTargetUtility.ActiveFlares(map)
                .Any(flare => flare.Position.DistanceToSquared(target) <= radiusSquared);
        }

        // A talk-on needs the caller to see the target cell, or for an area attack a
        // ground reference within GroundReferenceRadius of it. A point attack on a pawn
        // (which the pilot then follows) needs the pawn itself in sight.
        public static bool CanUseTalkOnTarget(Pawn caller, Map map, IntVec3 target,
            bool areaFire)
        {
            if (map == null || !target.InBounds(map))
            {
                return false;
            }
            bool exactCellVisible = !target.Fogged(map)
                && SCR300RadioUtility.HasLineOfSight(caller, map, target);
            if (exactCellVisible)
            {
                return true;
            }
            bool targetsPawn = map.thingGrid.ThingsListAtFast(target)
                .OfType<Pawn>().Any(pawn => !pawn.Dead);
            if (targetsPawn && !areaFire)
            {
                return false;
            }
            return GenRadial.RadialCellsAround(target, GroundReferenceRadius, true)
                .Any(cell => cell.InBounds(map) && !cell.Fogged(map)
                    && SCR300RadioUtility.HasLineOfSight(caller, map, cell));
        }

        public static int NearbySimilarPawnCount(Map map, HelodCasAttackPlan plan)
        {
            Pawn targetPawn = plan?.TargetPawn;
            if (map == null || targetPawn == null || targetPawn.Destroyed
                || targetPawn.Map != map)
            {
                return 0;
            }

            return GenRadial.RadialDistinctThingsAround(targetPawn.Position, map,
                    SimilarPawnRadius, true)
                .OfType<Pawn>()
                .Count(pawn => pawn != targetPawn && !pawn.Dead
                    && pawn.kindDef == targetPawn.kindDef && pawn.Faction == targetPawn.Faction);
        }

        public static float GuidanceSuccessChance(HelodCasAttackPlan plan, Pawn caller,
            Map map, int goAroundCount)
        {
            if (plan == null)
            {
                return 0f;
            }

            int social = Mathf.Clamp(SocialLevel(caller), 0, 20);
            float weatherPenalty = WeatherGuidancePenalty(map);
            if (plan.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                if (!TryGetLaserGuidance(plan, map, out LaserSpot spot))
                {
                    return 0f;
                }
                HelodCasLaserDesignatorExtension designator = spot.Props;
                float laserChance = designator.baseGuidanceChance
                    + goAroundCount * 0.06f
                    - weatherPenalty * designator.weatherPenaltyFactor;
                return Mathf.Clamp(laserChance, 0.05f, 0.995f);
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.Flare)
            {
                float flareChance = 0.88f + social * 0.005f
                    + goAroundCount * FlareGoAroundBonus
                    - weatherPenalty * 0.75f;
                return Mathf.Clamp(flareChance, 0.05f, 0.995f);
            }
            if (plan.GuidanceMode != HelodCasGuidanceMode.TalkOn)
            {
                return 0f;
            }

            float socialBonus = social * 0.025f;
            float routeBonus = Mathf.InverseLerp(8f, 80f, plan.RouteLength) * 0.15f;
            float roofPenalty = Mathf.Min(0.30f, plan.MountainRoofCount * 0.02f);
            float flareBonus = HasNearbyFlare(map, plan.TargetCell) ? 0.10f : 0f;
            float similarPawnPenalty = Mathf.Min(0.18f,
                NearbySimilarPawnCount(map, plan) * 0.03f);
            float retryBonus = goAroundCount * TalkOnGoAroundBonus;
            return Mathf.Clamp(0.30f + socialBonus + routeBonus - roofPenalty
                + flareBonus - similarPawnPenalty + retryBonus
                - weatherPenalty * 0.50f, 0.05f, 0.98f);
        }

        public static bool TryCall(Map map, HelodCasAttackPlan plan,
            HelodForwardBase forwardBase, Pawn caller, Thing_M8FlareTarget flareTarget)
        {
            if (SCR300RadioUtility.IsBlackout(map))
            {
                Messages.Message("HD_SCR300_SolarFlare".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (plan == null || !plan.EntryCell.InBounds(map) || !plan.TargetCell.InBounds(map)
                || !IsEntryCell(map, plan.EntryCell) || !CanUseBase(map, forwardBase)
                || !SupportsAttack(plan.AircraftKind, plan.AttackKind)
                || !IsAircraftAllowed(forwardBase, plan.AircraftKind))
            {
                Messages.Message("HD_CAS_Unavailable".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (UsesSequentialTargets(plan.AttackKind)
                && plan.DesignatedTargetCount
                    != TargetDesignationCount(plan.AttackKind))
            {
                Messages.Message("HD_CAS_Unavailable".Translate(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (UsesAttackCorridor(plan.AttackKind)
                && (!plan.StrafeStart.InBounds(map) || !plan.StrafeEnd.InBounds(map)
                    || plan.FlightRouteLength < 8f))
            {
                Messages.Message("HD_CAS_StrafeOutsideMap".Translate(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.TalkOn
                && !CanUseTalkOnTarget(caller, map, plan.TargetCell,
                    UsesAreaFire(plan.AttackKind)))
            {
                Messages.Message("HD_CAS_TargetNoVisibleReference".Translate(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.Flare
                && (flareTarget == null || !flareTarget.IsActiveFlare || flareTarget.Map != map
                    || flareTarget.Position != plan.TargetCell))
            {
                Messages.Message("HD_CAS_NoActiveFlare".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                if (!TryGetLaserGuidance(plan, map, out _))
                {
                    Messages.Message("HD_CAS_LaserUnavailable".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return false;
                }
            }

            MapComponent_HelodCasSupport support = map
                .GetComponent<MapComponent_HelodCasSupport>();
            if (!support.HasPlaytime(forwardBase, plan.AircraftKind))
            {
                Messages.Message("HD_CAS_PlaytimeExhaustedAircraft".Translate(
                    AircraftLabel(plan.AircraftKind)),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (!support.HasAmmoForAttack(forwardBase, plan.AircraftKind,
                plan.AttackKind, plan.MunitionCount, out _))
            {
                Messages.Message("HD_CAS_AmmoExhausted".Translate(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (!BilledPerFlight(plan.AircraftKind)
                && !forwardBase.TryConsumeServiceUse(HelodForwardBaseService.CloseAirSupport,
                    out string failReason))
            {
                Messages.Message(failReason ?? "HD_CAS_Unavailable".Translate().ToString(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!support.TryConsumePlaytime(forwardBase, plan.AircraftKind,
                Find.TickManager.TicksGame, plan.AttackKind, out int aircraftCount, out _))
            {
                Messages.Message("HD_CAS_PlaytimeExhaustedAircraft".Translate(
                    AircraftLabel(plan.AircraftKind)),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            if (!support.TryConsumeAmmo(forwardBase, plan.AircraftKind,
                plan.AttackKind, plan.MunitionCount, aircraftCount))
            {
                Messages.Message("HD_CAS_AmmoExhausted".Translate(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            support.QueueStrike(plan, caller, forwardBase, flareTarget, aircraftCount);
            Messages.Message("HD_CAS_Called".Translate(forwardBase.LabelCap,
                (ArrivalDelayTicks / 60f).ToString("F0"), plan.MountainRoofCount),
                caller, MessageTypeDefOf.PositiveEvent);
            Messages.Message("HD_CAS_AircraftAssigned".Translate(aircraftCount),
                MessageTypeDefOf.NeutralEvent);
            return true;
        }
    }

    [StaticConstructorOnStartup]
    public sealed class MapComponent_HelodCasSupport : MapComponent
    {
        private List<HelodCasStrike> strikes = new List<HelodCasStrike>();
        private List<HelodCasFallingBomb> fallingBombs = new List<HelodCasFallingBomb>();
        private List<HelodCasPlaytimeState> playtimeStates
            = new List<HelodCasPlaytimeState>();
        private List<HelodCasFlyover> flyovers = new List<HelodCasFlyover>();
        private HelodForwardBase routeBase;
        private Pawn routeCaller;
        private Pawn routeLaserDesignator;
        private Thing_M8FlareTarget routeFlareTarget;
        private HelodCasGuidanceMode routeGuidanceMode;
        private HelodCasAttackKind routeAttackKind;
        private HelodCasAircraftKind routeAircraftKind;
        private IntVec3 dragStart = IntVec3.Invalid;
        private IntVec3 dragEnd = IntVec3.Invalid;
        private readonly List<IntVec3> designatedTargets = new List<IntVec3>();
        private readonly List<Thing> designatedTargetThings = new List<Thing>();
        private bool routeTargeting;
        private Sustainer gunshipSound;
        private static readonly Dictionary<HelodCasAircraftKind, Material> aircraftMaterials
            = new Dictionary<HelodCasAircraftKind, Material>();
        private static readonly Dictionary<string, Material> munitionMaterials
            = new Dictionary<string, Material>();
        private static readonly Material[] izlidSkyBeamOuterMaterials
            = CreateSkyFadeMaterials(new Color(0.18f, 1f, 0.42f), 0.20f,
                0.008f);
        private static readonly Material[] izlidSkyBeamCoreMaterials
            = CreateSkyFadeMaterials(new Color(0.58f, 1f, 0.72f), 0.58f,
                0.012f);
        public MapComponent_HelodCasSupport(Map map) : base(map)
        {
        }

        public void BeginRouteTargeting(HelodForwardBase forwardBase, Pawn caller,
            HelodCasGuidanceMode guidanceMode, HelodCasAttackKind attackKind,
            HelodCasAircraftKind aircraftKind)
        {
            routeBase = forwardBase;
            routeCaller = caller;
            routeLaserDesignator = null;
            routeFlareTarget = null;
            routeGuidanceMode = guidanceMode;
            routeAttackKind = attackKind;
            routeAircraftKind = aircraftKind;
            dragStart = IntVec3.Invalid;
            dragEnd = IntVec3.Invalid;
            designatedTargets.Clear();
            designatedTargetThings.Clear();
            routeTargeting = true;
        }

        public void QueueStrike(HelodCasAttackPlan plan, Pawn caller,
            HelodForwardBase forwardBase, Thing_M8FlareTarget flareTarget,
            int aircraftCount)
        {
            HelodCasStrike strike = new HelodCasStrike(plan, caller, forwardBase,
                flareTarget,
                Find.TickManager.TicksGame,
                Find.TickManager.TicksGame + HelodCasSupportUtility.ArrivalDelayTicks,
                aircraftCount);
            strikes.Add(strike);
            map.GetComponent<Helodrace.Tactics.MapComponent_TacticalCommands>()?.NotifySupportRequested(caller, plan.CurrentAimCell(map));
            EnsureStationaryGuidanceJobs(strike);
        }

        // Flights on station over this map, for the on-station readout.
        public IEnumerable<HelodCasPlaytimeState> ActivePlaytimes
        {
            get
            {
                for (int i = 0; i < playtimeStates.Count; i++)
                {
                    HelodCasPlaytimeState state = playtimeStates[i];
                    if (state.IsActive && state.ForwardBase != null && !state.ForwardBase.Destroyed)
                    {
                        yield return state;
                    }
                }
            }
        }

        // A level bombing pass that answers to no radio operator: the aircraft cross
        // the map along the line through the target and release a stick of bombs
        // centred on it. Used when a faction strikes a site on its own account.
        public void QueueBombingRun(IntVec3 target, Vector2 direction,
            HelodCasAircraftKind aircraftKind, int bombCount, float spacing,
            int delayTicks)
        {
            if (!target.InBounds(map) || bombCount <= 0)
            {
                return;
            }
            direction = direction.LengthSquared() > 0.0001f ? direction.normalized
                : new Vector2(0f, 1f);
            Vector3 heading = new Vector3(direction.X, 0f, direction.Y);
            Vector3 center = target.ToVector3Shifted().ToNative();
            float reach = map.Size.x + map.Size.z;
            Vector3 start = center - heading * (reach * 0.5f);
            float speed = HelodCasSupportUtility.AircraftAttackSpeed;
            int startTick = Find.TickManager.TicksGame + Mathf.Max(0, delayTicks);
            int aircraftCount = HelodCasSupportUtility.AircraftCountFor(aircraftKind);
            Vector3 lateral = new Vector3(-direction.Y, 0f, direction.X);
            for (int aircraft = 0; aircraft < aircraftCount; aircraft++)
            {
                float side = (aircraft - (aircraftCount - 1) * 0.5f) * 4f;
                flyovers.Add(new HelodCasFlyover(start + lateral * side, direction, startTick,
                    startTick + Mathf.CeilToInt(reach / speed), aircraftKind));
            }
            float releaseLead = HelodCasSupportUtility.BombReleaseDistance;
            for (int i = 0; i < bombCount; i++)
            {
                float along = (i - (bombCount - 1) * 0.5f) * spacing;
                IntVec3 impact = new IntVec3(
                    Mathf.RoundToInt(center.X + direction.X * along + Rand.Range(-1f, 1f)), 0,
                    Mathf.RoundToInt(center.Z + direction.Y * along + Rand.Range(-1f, 1f)));
                if (!impact.InBounds(map))
                {
                    continue;
                }
                float travelled = reach * 0.5f + along - releaseLead;
                int releaseTick = startTick + Mathf.Max(0, Mathf.RoundToInt(travelled / speed));
                fallingBombs.Add(new HelodCasFallingBomb(center + heading * (along - releaseLead),
                    impact, null, releaseTick, releaseTick + HelodCasSupportUtility.BombFallTicks,
                    direction, HelodCasAttackKind.Bombing));
            }
        }

        public bool HasPlaytime(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind)
        {
            return GetPlaytimeState(forwardBase, aircraftKind, true).IsActive;
        }

        public bool CanRequestFlight(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind)
        {
            if (!HelodCasSupportUtility.IsAircraftAllowed(forwardBase, aircraftKind))
            {
                return false;
            }

            HelodCasPlaytimeState state = GetPlaytimeState(forwardBase, aircraftKind, true);
            return !state.IsActive && !strikes.Any(strike => strike.ForwardBase == forwardBase
                && strike.Plan?.AircraftKind == aircraftKind);
        }

        public bool TryRequestFlight(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, int now)
        {
            if (!CanRequestFlight(forwardBase, aircraftKind))
            {
                return false;
            }
            if (HelodCasSupportUtility.BilledPerFlight(aircraftKind)
                && !forwardBase.TryConsumeServiceUse(HelodForwardBaseService.CloseAirSupport,
                    out string failReason))
            {
                Messages.Message(failReason ?? "HD_CAS_Unavailable".Translate().ToString(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            return GetPlaytimeState(forwardBase, aircraftKind, true).RequestFlight(now);
        }

        public void GetPlaytimeStatus(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind,
            out bool flightRequested, out int remainingPlaytime,
            out int reservedAircraftCount)
        {
            HelodCasPlaytimeState state = GetPlaytimeState(forwardBase, aircraftKind, true);
            flightRequested = state.FlightRequested;
            remainingPlaytime = state.RemainingPlaytime;
            reservedAircraftCount = state.ReservedAircraftCount;
        }

        /// <summary>Time until the flight leaves if nothing else shortens its station.</summary>
        public int PlaytimeTicksRemaining(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, int now)
        {
            return GetPlaytimeState(forwardBase, aircraftKind, true).RemainingTicks(now);
        }

        /// <summary>Time until the relief aircraft takes over, or -1 when none is on its way.</summary>
        public int ReliefTicksRemaining(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, int now)
        {
            HelodCasPlaytimeState state = GetPlaytimeState(forwardBase, aircraftKind, false);
            return state != null && state.IsActive && state.ReliefPending
                ? Math.Max(0, state.ReliefArrivalTick - now) : -1;
        }

        public int GetAmmoRemaining(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, HelodCasAttackKind attackKind)
        {
            return GetPlaytimeState(forwardBase, aircraftKind, true)
                .AmmoRemaining(attackKind);
        }

        public bool HasAmmoForAttack(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, HelodCasAttackKind attackKind,
            int munitionCount, out int required)
        {
            HelodCasPlaytimeState state = GetPlaytimeState(forwardBase,
                aircraftKind, true);
            required = HelodCasSupportUtility.AmmoCost(attackKind, munitionCount,
                state.ExpectedAircraftCount(attackKind));
            return state.HasAmmo(attackKind, required);
        }

        public bool TryConsumeAmmo(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, HelodCasAttackKind attackKind,
            int munitionCount, int aircraftCount)
        {
            int cost = HelodCasSupportUtility.AmmoCost(attackKind, munitionCount,
                aircraftCount);
            return GetPlaytimeState(forwardBase, aircraftKind, true)
                .TryConsumeAmmo(attackKind, cost);
        }

        public bool TryConsumePlaytime(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, int now,
            HelodCasAttackKind attackKind, out int aircraftCount, out int remaining)
        {
            HelodCasPlaytimeState state = GetPlaytimeState(forwardBase, aircraftKind, true);
            bool consumed = state.TryConsumeAction(now, attackKind, out aircraftCount);
            remaining = state.RemainingPlaytime;
            return consumed;
        }

        private HelodCasPlaytimeState GetPlaytimeState(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind, bool create)
        {
            HelodCasPlaytimeState state = playtimeStates.FirstOrDefault(
                item => item.ForwardBase == forwardBase
                    && item.AircraftKind == aircraftKind);
            if (state == null && create)
            {
                state = new HelodCasPlaytimeState(forwardBase, aircraftKind);
                playtimeStates.Add(state);
            }
            return state;
        }

        private void ReserveBombingAircraft(HelodForwardBase forwardBase, int count)
        {
            if (forwardBase != null && count > 0)
            {
                GetPlaytimeState(forwardBase, HelodCasAircraftKind.P47, true)
                    .ReserveAircraft(count);
            }
        }

        private void ConsumeGuidanceFailurePlaytime(HelodCasStrike strike)
        {
            if (strike?.ForwardBase == null
                || strike.GoAroundCount % HelodCasSupportUtility.GuidanceFailuresPerPlaytime
                    != 0)
            {
                return;
            }
            HelodCasPlaytimeState state = GetPlaytimeState(strike.ForwardBase,
                strike.Plan.AircraftKind, true);
            if (state.ConsumePenalty())
            {
                Messages.Message("HD_CAS_PlaytimeGuidancePenaltyAircraft".Translate(
                    strike.ForwardBase.LabelCap,
                    HelodCasSupportUtility.AircraftLabel(strike.Plan.AircraftKind)),
                    MessageTypeDefOf.CautionInput);
            }
        }

        private void TickPlaytime(int now)
        {
            for (int i = 0; i < playtimeStates.Count; i++)
            {
                HelodCasPlaytimeState state = playtimeStates[i];
                int consumed = state.ConsumeElapsedTime(now);
                if (consumed > 0 && state.ForwardBase != null)
                {
                    string aircraft = HelodCasSupportUtility.AircraftLabel(state.AircraftKind);
                    if (!HelodCasSupportUtility.TimeOnlyPlaytime(state.AircraftKind))
                    {
                        Messages.Message("HD_CAS_PlaytimeTimePenaltyAircraft".Translate(
                            state.ForwardBase.LabelCap, aircraft, consumed),
                            MessageTypeDefOf.CautionInput);
                    }
                    else if (!state.IsActive)
                    {
                        // A loitering drone counts its hours quietly and reports only when it leaves.
                        Messages.Message("HD_CAS_StationEnded".Translate(state.ForwardBase.LabelCap, aircraft),
                            MessageTypeDefOf.NeutralEvent);
                    }
                }
                TickRelief(state, now);
            }
        }

        // Relief for flights that have it (MQ-1C): sends a fully armed aircraft once when the flight is
        // down to its last round, swaps it in when it arrives, and sends the flight home once it has
        // nothing left to fire and no relief is coming.
        private void TickRelief(HelodCasPlaytimeState state, int now)
        {
            if (state.ForwardBase == null || !HelodCasSupportUtility.HasRelief(state.AircraftKind))
            {
                return;
            }
            string aircraft = HelodCasSupportUtility.AircraftLabel(state.AircraftKind);
            if (state.TryRelieve(now))
            {
                Messages.Message("HD_CAS_ReliefArrived".Translate(state.ForwardBase.LabelCap, aircraft),
                    MessageTypeDefOf.PositiveEvent);
                return;
            }
            if (state.TryDispatchRelief(now))
            {
                Messages.Message("HD_CAS_ReliefDispatched".Translate(state.ForwardBase.LabelCap, aircraft,
                    HelodCasSupportUtility.ReliefDelayTicks(state.AircraftKind).ToStringTicksToPeriod()),
                    MessageTypeDefOf.NeutralEvent);
                return;
            }
            if (state.IsActive && !state.ReliefPending && state.TotalAmmo() == 0
                && !strikes.Any(strike => strike.ForwardBase == state.ForwardBase
                    && strike.Plan?.AircraftKind == state.AircraftKind))
            {
                state.EndStation();
                Messages.Message("HD_CAS_Expended".Translate(state.ForwardBase.LabelCap, aircraft),
                    MessageTypeDefOf.NeutralEvent);
            }
        }

        public bool HasActiveStrike(Pawn caller)
        {
            return FindStrike(caller) != null;
        }

        public bool RequiresStationaryGuidance(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }
            for (int i = 0; i < strikes.Count; i++)
            {
                HelodCasStrike strike = strikes[i];
                if (!strike.RequiresStationaryGuidance)
                {
                    continue;
                }
                if (strike.Caller == pawn)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Whether <paramref name="pawn"/>'s IZLID is signalling the pilot of a laser-guided strike: first waved at
        /// the sky (<paramref name="skyEnd"/> is the beam's far end), then held on the target, with pauses between.
        /// </summary>
        public HelodCasLaserSignalPhase LaserSignalPhase(Pawn pawn, int now, out Vector3 skyEnd)
        {
            skyEnd = default;
            if (pawn == null)
            {
                return HelodCasLaserSignalPhase.None;
            }
            for (int i = 0; i < strikes.Count; i++)
            {
                HelodCasStrike strike = strikes[i];
                if (!strike.RequiresStationaryGuidance || strike.Plan?.LaserDesignator != pawn
                    || !HelodCasSupportUtility.TryGetLaserGuidance(strike.Plan, map, out LaserSpot spot)
                    || !spot.Props.usesPilotSignalVisual)
                {
                    continue;
                }
                if (strike.IzlidSkySignalActive(now))
                {
                    skyEnd = IzlidSkySignalEnd(strike, pawn, now);
                    return HelodCasLaserSignalPhase.Sky;
                }
                return strike.IzlidTargetSignalActive(now)
                    ? HelodCasLaserSignalPhase.Target : HelodCasLaserSignalPhase.Pause;
            }
            return HelodCasLaserSignalPhase.None;
        }

        private void EnsureStationaryGuidanceJobs(HelodCasStrike strike)
        {
            if (strike == null || !strike.RequiresStationaryGuidance)
            {
                return;
            }
            EnsureStationaryGuidanceJob(strike.Caller);
        }

        private static void EnsureStationaryGuidanceJob(Pawn pawn)
        {
            if (pawn?.jobs == null || !pawn.Spawned || pawn.Dead || pawn.Downed)
            {
                return;
            }
            JobDef guidanceJob = DefDatabase<JobDef>.GetNamedSilentFail(
                "HD_CASStationaryGuidance");
            // A caller who is lasing the target keeps lasing; that job holds them in place too.
            if (guidanceJob == null || pawn.CurJob?.def == guidanceJob
                || pawn.CurJobDef == LaserDesignation.JobDef)
            {
                return;
            }
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(guidanceJob), JobTag.Misc);
        }

        public bool CanCancelStrike(Pawn caller, out string rejection)
        {
            HelodCasStrike strike = FindStrike(caller);
            if (strike == null)
            {
                rejection = "HD_CAS_Cancel_NoActive".Translate().ToString();
                return false;
            }
            return strike.CanCancel(Find.TickManager.TicksGame, out rejection);
        }

        public bool TryCancelStrike(Pawn caller)
        {
            HelodCasStrike strike = FindStrike(caller);
            string rejection = null;
            if (strike == null || !strike.CanCancel(Find.TickManager.TicksGame,
                out rejection))
            {
                Messages.Message(rejection ?? "HD_CAS_Cancel_NoActive".Translate().ToString(),
                    MessageTypeDefOf.RejectInput);
                return false;
            }
            int recallableAircraft = strike.RecallableBombingAircraftCount;
            if (recallableAircraft > 0)
            {
                ReserveBombingAircraft(strike.ForwardBase, recallableAircraft);
            }
            if (!strike.BeginAbort(Find.TickManager.TicksGame, map))
            {
                strikes.Remove(strike);
            }
            Messages.Message("HD_CAS_Cancelled".Translate(), caller,
                MessageTypeDefOf.NeutralEvent);
            return true;
        }

        private HelodCasStrike FindStrike(Pawn caller)
        {
            for (int i = strikes.Count - 1; i >= 0; i--)
            {
                if (strikes[i].Caller == caller)
                {
                    return strikes[i];
                }
            }
            return null;
        }

        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            if (!routeTargeting)
            {
                return;
            }

            Event evt = Event.current;
            IntVec3 mouseCell = UI.MouseCell();
            if ((evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
                || (evt.type == EventType.MouseDown && evt.button == 1))
            {
                CancelRouteTargeting();
                evt.Use();
                return;
            }

            if (HelodCasSupportUtility.UsesSequentialTargets(routeAttackKind))
            {
                HandleSequentialTargeting(evt, mouseCell);
                return;
            }

            if (evt.type == EventType.MouseDown && evt.button == 0)
            {
                if (!HelodCasSupportUtility.IsEntryCell(map, mouseCell))
                {
                    Messages.Message("HD_CAS_InvalidEntry".Translate(
                        HelodCasSupportUtility.EntryEdgeDepth), MessageTypeDefOf.RejectInput);
                    evt.Use();
                    return;
                }
                dragStart = mouseCell;
                dragEnd = mouseCell;
                evt.Use();
            }
            else if (dragStart.IsValid && (evt.type == EventType.MouseDrag
                || evt.type == EventType.MouseMove) && mouseCell.InBounds(map))
            {
                dragEnd = mouseCell;
                if (evt.type == EventType.MouseDrag)
                {
                    evt.Use();
                }
            }
            else if (evt.type == EventType.MouseUp && evt.button == 0 && dragStart.IsValid)
            {
                IntVec3 entry = dragStart;
                IntVec3 target = mouseCell.InBounds(map) ? mouseCell : dragEnd;
                evt.Use();
                TryFinishRoute(entry, target);
            }
        }

        private void HandleSequentialTargeting(Event evt, IntVec3 mouseCell)
        {
            if (evt.type != EventType.MouseDown || evt.button != 0)
            {
                return;
            }
            evt.Use();
            if (!dragStart.IsValid)
            {
                if (!HelodCasSupportUtility.IsEntryCell(map, mouseCell))
                {
                    Messages.Message("HD_CAS_InvalidEntry".Translate(
                        HelodCasSupportUtility.EntryEdgeDepth),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
                dragStart = mouseCell;
                int count = HelodCasSupportUtility.TargetDesignationCount(
                    routeAttackKind);
                string prompt = HelodCasSupportUtility.UsesAreaFire(routeAttackKind)
                    ? "HD_CAS_AreaTargetPrompt".Translate().ToString()
                    : "HD_CAS_SequentialTargetPrompt".Translate(count).ToString();
                Messages.Message(prompt,
                    MessageTypeDefOf.NeutralEvent);
                return;
            }

            LaserSpot laserSpot = default;
            if (routeGuidanceMode == HelodCasGuidanceMode.Flare)
            {
                // The pilot flies onto the flare, so the caller needs no sight of it.
                routeFlareTarget = CasFlareTargetUtility.ActiveFlares(map)
                    .Where(flare => flare.Position.DistanceTo(mouseCell)
                        <= HelodCasSupportUtility.FlareSnapRadius)
                    .OrderBy(flare => flare.Position.DistanceToSquared(mouseCell))
                    .FirstOrDefault();
                if (routeFlareTarget == null)
                {
                    Messages.Message("HD_CAS_RouteMustEndAtFlare".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
                mouseCell = routeFlareTarget.Position;
            }
            else if (routeGuidanceMode == HelodCasGuidanceMode.Laser)
            {
                if (!LaserDesignation.TryGetSpotNear(map, mouseCell, LaserDesignation.SnapRadius,
                    routeCaller?.Faction, out laserSpot))
                {
                    Messages.Message("HD_CAS_TargetMustBeLaserSpot".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
                mouseCell = laserSpot.Cell;
            }
            if (!mouseCell.InBounds(map) || dragStart.DistanceTo(mouseCell) < 8f)
            {
                Messages.Message("HD_CAS_InvalidRoute".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }
            if (routeGuidanceMode == HelodCasGuidanceMode.TalkOn
                && !HelodCasSupportUtility.CanUseTalkOnTarget(routeCaller, map, mouseCell,
                    HelodCasSupportUtility.UsesAreaFire(routeAttackKind)))
            {
                Messages.Message("HD_CAS_TargetNoVisibleReference".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }
            if (HelodCasSupportUtility.UsesAttackCorridor(routeAttackKind)
                && (!HelodCasAttackPlan.StrafeStartCell(dragStart, mouseCell).InBounds(map)
                    || !HelodCasAttackPlan.StrafeEndCell(dragStart, mouseCell).InBounds(map)
                    || dragStart.DistanceTo(mouseCell)
                        - HelodCasSupportUtility.StrafeLength * 0.5f < 8f))
            {
                Messages.Message("HD_CAS_StrafeOutsideMap".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            designatedTargets.Add(mouseCell);
            Thing targetThing;
            if (laserSpot.IsValid)
            {
                // Laser guidance follows the spot: on a person or object it moves with them.
                routeLaserDesignator = laserSpot.Designator;
                targetThing = HelodCasSupportUtility.UsesAreaFire(routeAttackKind)
                    ? null : laserSpot.Target.Thing;
            }
            else
            {
                targetThing = HelodCasSupportUtility.UsesAreaFire(routeAttackKind)
                    ? null : map.thingGrid.ThingsListAtFast(mouseCell)
                        .FirstOrDefault(thing => thing is Pawn
                            || thing.def.category == ThingCategory.Building);
            }
            designatedTargetThings.Add(targetThing);
            int required = HelodCasSupportUtility.TargetDesignationCount(
                routeAttackKind);
            if (designatedTargets.Count < required)
            {
                Messages.Message("HD_CAS_SequentialTargetProgress".Translate(
                    designatedTargets.Count, required), MessageTypeDefOf.NeutralEvent);
                return;
            }
            if (HelodCasSupportUtility.ChoosesLaunchCount(routeAircraftKind, routeAttackKind))
            {
                OpenLaunchCountMenu();
            }
            else
            {
                int munitionCount = routeAttackKind == HelodCasAttackKind.Strafing
                    ? 1 : HelodCasSupportUtility.MunitionCount(routeAttackKind);
                FinishSequentialTargeting(munitionCount);
            }
        }

        private HelodCasAttackPlan CreateSequentialAttackPlan(int munitionCount)
        {
            IntVec3 entry = dragStart;
            IntVec3 primaryTarget = designatedTargets[0];
            HelodCasSupportUtility.ScatterFor(routeAircraftKind, routeAttackKind,
                out float majorScatter, out float minorScatter);
            HelodCasAttackPlan plan = new HelodCasAttackPlan(entry, primaryTarget,
                routeGuidanceMode, map, majorScatter, minorScatter,
                routeAttackKind, routeAircraftKind, designatedTargets,
                designatedTargetThings, munitionCount);
            plan.SetLaserDesignator(routeLaserDesignator);
            return plan;
        }

        private void FinishSequentialTargeting(int munitionCount)
        {
            HelodCasAttackPlan plan = CreateSequentialAttackPlan(munitionCount);
            HelodForwardBase forwardBase = routeBase;
            Pawn caller = routeCaller;
            Thing_M8FlareTarget flareTarget = routeFlareTarget;
            CancelRouteTargeting();
            HelodCasSupportUtility.TryCall(map, plan, forwardBase, caller, flareTarget);
        }

        private void OpenLaunchCountMenu()
        {
            // Each aircraft of the flight fires the chosen number.
            int available = GetAmmoRemaining(routeBase, routeAircraftKind,
                routeAttackKind) / HelodCasSupportUtility.AircraftCountFor(routeAircraftKind);
            bool hellfire = routeAttackKind == HelodCasAttackKind.Hellfire;
            if (hellfire)
            {
                available = Mathf.Min(available, HelodCasSupportUtility.MH60MSalvoMaximum);
            }
            if (available <= 0)
            {
                Messages.Message("HD_CAS_AmmoExhausted".Translate(),
                    MessageTypeDefOf.RejectInput);
                CancelRouteTargeting();
                return;
            }

            HelodForwardBase forwardBase = routeBase;
            Pawn caller = routeCaller;
            Thing_M8FlareTarget flareTarget = routeFlareTarget;
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            for (int count = 1; count <= available; count++)
            {
                int selectedCount = count;
                HelodCasAttackPlan plan = CreateSequentialAttackPlan(selectedCount);
                options.Add(new FloatMenuOption(
                    (hellfire ? "HD_CAS_HellfireLaunchCountOption"
                        : "HD_CAS_AGR20LaunchCountOption").Translate(selectedCount),
                    () => HelodCasSupportUtility.TryCall(map, plan, forwardBase,
                        caller, flareTarget)));
            }
            CancelRouteTargeting();
            Find.WindowStack.Add(new FloatMenu(options));
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            if (routeTargeting)
            {
                DrawRoutePreview();
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            for (int i = 0; i < strikes.Count; i++)
            {
                DrawIzlidSignal(strikes[i], now);
                if (strikes[i].Plan != null
                    && HelodCasSupportUtility.IsHelicopter(strikes[i].Plan.AircraftKind))
                {
                    HelodCasGunshipVisual.Draw(strikes[i], now, LoadedHellfires(strikes[i], now));
                }
                else
                {
                    DrawAircraft(strikes[i], now);
                }
            }
            for (int i = 0; i < fallingBombs.Count; i++)
            {
                DrawFallingBomb(fallingBombs[i], now);
            }
            for (int i = 0; i < flyovers.Count; i++)
            {
                DrawFlyover(flyovers[i], now);
            }
        }

        // Missiles still on the gunship's rails: those of the flight that no attack has taken yet, and those of
        // this attack that have not left.
        private int LoadedHellfires(HelodCasStrike strike, int now)
        {
            HelodCasPlaytimeState state = GetPlaytimeState(strike.ForwardBase, strike.Plan.AircraftKind, false);
            return (state?.AmmoRemaining(HelodCasAttackKind.Hellfire) ?? 0)
                + (strike.Plan.AttackKind == HelodCasAttackKind.Hellfire ? strike.UnreleasedMunitions(now) : 0);
        }

        private void MaintainGunshipSound(int now)
        {
            HelodCasStrike gunship = strikes.FirstOrDefault(strike =>
                HelodCasSupportUtility.IsHelicopter(strike.Plan.AircraftKind) && strike.ShouldDrawAircraft(now));
            if (gunship == null)
            {
                gunshipSound = null; // ends by itself once it is no longer maintained
                return;
            }
            if (gunshipSound == null || gunshipSound.Ended)
            {
                gunshipSound = DefDatabase<SoundDef>.GetNamedSilentFail("HD_HelicopterLoop")?.TrySpawnSustainer(
                    SoundInfo.InMap(new TargetInfo(gunship.Plan.TargetCell, map), MaintenanceType.PerTick));
            }
            gunshipSound?.Maintain();
        }

        private void TryFinishRoute(IntVec3 entry, IntVec3 target)
        {
            Pawn laserDesignator = null;
            if (routeGuidanceMode == HelodCasGuidanceMode.Laser)
            {
                if (!LaserDesignation.TryGetSpotNear(map, target, LaserDesignation.SnapRadius,
                    routeCaller?.Faction, out LaserSpot laserSpot))
                {
                    ResetDrag();
                    Messages.Message("HD_CAS_TargetMustBeLaserSpot".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
                target = laserSpot.Cell;
                laserDesignator = laserSpot.Designator;
            }

            if (!target.IsValid || !target.InBounds(map) || entry.DistanceTo(target) < 8f)
            {
                ResetDrag();
                Messages.Message("HD_CAS_InvalidRoute".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            if (HelodCasSupportUtility.UsesAttackCorridor(routeAttackKind)
                && (!HelodCasAttackPlan.StrafeStartCell(entry, target).InBounds(map)
                    || !HelodCasAttackPlan.StrafeEndCell(entry, target).InBounds(map)
                    || entry.DistanceTo(target)
                        - HelodCasSupportUtility.StrafeLength * 0.5f < 8f))
            {
                ResetDrag();
                Messages.Message("HD_CAS_StrafeOutsideMap".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            Thing_M8FlareTarget flareTarget = null;
            if (routeGuidanceMode == HelodCasGuidanceMode.TalkOn)
            {
                if (!HelodCasSupportUtility.CanUseTalkOnTarget(routeCaller, map, target,
                    HelodCasSupportUtility.UsesAreaFire(routeAttackKind)))
                {
                    ResetDrag();
                    Messages.Message("HD_CAS_TargetNoVisibleReference".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
            }
            else if (routeGuidanceMode == HelodCasGuidanceMode.Flare)
            {
                flareTarget = CasFlareTargetUtility.ActiveFlares(map)
                    .FirstOrDefault(flare => flare.Position == target);
                if (flareTarget == null)
                {
                    ResetDrag();
                    Messages.Message("HD_CAS_RouteMustEndAtFlare".Translate(),
                        MessageTypeDefOf.RejectInput);
                    return;
                }
            }

            HelodCasSupportUtility.ScatterFor(routeAircraftKind, routeAttackKind,
                out float majorScatter, out float minorScatter);
            HelodCasAttackPlan plan = new HelodCasAttackPlan(entry, target,
                routeGuidanceMode, map, majorScatter, minorScatter, routeAttackKind,
                routeAircraftKind);
            plan.SetLaserDesignator(laserDesignator);
            HelodForwardBase forwardBase = routeBase;
            Pawn caller = routeCaller;
            CancelRouteTargeting();
            HelodCasSupportUtility.TryCall(map, plan, forwardBase, caller, flareTarget);
        }

        private void DrawRoutePreview()
        {
            IntVec3 mouseCell = UI.MouseCell();
            if (!dragStart.IsValid)
            {
                if (mouseCell.InBounds(map))
                {
                    GenDraw.DrawRadiusRing(mouseCell, 1f, (HelodCasSupportUtility.IsEntryCell(map, mouseCell)
                            ? Color.green : Color.red).ToGame());
                }
                return;
            }

            if (HelodCasSupportUtility.UsesSequentialTargets(routeAttackKind))
            {
                if (mouseCell.InBounds(map))
                {
                    GenDraw.DrawLineBetween(dragStart.ToVector3Shifted(), mouseCell.ToVector3Shifted(), SimpleColor.White);
                    if (HelodCasSupportUtility.UsesAttackCorridor(routeAttackKind))
                    {
                        DrawStrafeCorridor(dragStart, mouseCell);
                    }
                    else if (HelodCasSupportUtility.UsesAreaFire(routeAttackKind))
                    {
                        HelodCasSupportUtility.ScatterFor(routeAircraftKind,
                            routeAttackKind, out float major, out float minor);
                        DrawScatterEllipse(mouseCell, dragStart, major, minor);
                    }
                }
                foreach (IGrouping<IntVec3, IntVec3> group in designatedTargets
                    .GroupBy(cell => cell))
                {
                    GenDraw.DrawRadiusRing(group.Key, 0.7f + group.Count() * 0.18f, (Color.cyan).ToGame());
                }
                return;
            }

            IntVec3 end = dragEnd.IsValid ? dragEnd : mouseCell;
            if (!end.InBounds(map))
            {
                return;
            }
            GenDraw.DrawLineBetween(dragStart.ToVector3Shifted(), end.ToVector3Shifted(),
                SimpleColor.White);
            if (HelodCasSupportUtility.UsesAttackCorridor(routeAttackKind))
            {
                DrawStrafeCorridor(dragStart, end);
            }
            else
            {
                DrawScatterEllipse(end, dragStart,
                    HelodCasSupportUtility.MajorScatterRadius,
                    HelodCasSupportUtility.MinorScatterRadius);
            }

            List<IntVec3> mountainRoofs = HelodCasAttackPlan.LineCells(dragStart, end)
                .Where(cell => HelodCasAttackPlan.IsMountainRoof(map, cell)).ToList();
            if (mountainRoofs.Count > 0)
            {
                GenDraw.DrawFieldEdges(mountainRoofs, (Color.red).ToGame(), 0.08f);
            }
        }

        private static void DrawScatterEllipse(IntVec3 center, IntVec3 entry,
            float majorRadius, float minorRadius)
        {
            Vector2 direction = new Vector2(center.x - entry.x, center.z - entry.z).normalized;
            if (direction.LengthSquared() < 0.001f)
            {
                return;
            }
            Vector2 lateral = new Vector2(-direction.Y, direction.X);
            Vector3 previous = Vector3.Zero;
            const int segments = 32;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                Vector2 offset = direction * (Mathf.Cos(angle) * majorRadius)
                    + lateral * (Mathf.Sin(angle) * minorRadius);
                Vector3 point = new Vector3(center.x + 0.5f + offset.X,
                    AltitudeLayer.MetaOverlays.AltitudeFor(), center.z + 0.5f + offset.Y);
                if (i > 0)
                {
                    GenDraw.DrawLineBetween(previous.ToGame(), point.ToGame(), SimpleColor.White);
                }
                previous = point;
            }
        }

        private static void DrawStrafeCorridor(IntVec3 entry, IntVec3 center)
        {
            Vector2 direction = new Vector2(center.x - entry.x,
                center.z - entry.z).normalized;
            if (direction.LengthSquared() < 0.001f)
            {
                return;
            }
            Vector2 lateral = new Vector2(-direction.Y, direction.X)
                * (HelodCasSupportUtility.StrafeWidth * 0.5f);
            Vector3 designatedCenter = center.ToVector3Shifted().ToNative();
            Vector3 halfLength = new Vector3(direction.X, 0f, direction.Y)
                * (HelodCasSupportUtility.StrafeLength * 0.5f);
            Vector3 startCenter = designatedCenter - halfLength;
            Vector3 endCenter = designatedCenter + halfLength;
            Vector3 lateral3 = new Vector3(lateral.X, 0f, lateral.Y);
            GenDraw.DrawLineBetween((startCenter - lateral3).ToGame(), (startCenter + lateral3).ToGame(),
                SimpleColor.White);
            GenDraw.DrawLineBetween((startCenter - lateral3).ToGame(), (endCenter - lateral3).ToGame(),
                SimpleColor.White);
            GenDraw.DrawLineBetween((startCenter + lateral3).ToGame(), (endCenter + lateral3).ToGame(),
                SimpleColor.White);
            GenDraw.DrawLineBetween((endCenter - lateral3).ToGame(), (endCenter + lateral3).ToGame(),
                SimpleColor.White);
        }

        private void CancelRouteTargeting()
        {
            routeTargeting = false;
            routeBase = null;
            routeCaller = null;
            routeLaserDesignator = null;
            routeFlareTarget = null;
            designatedTargets.Clear();
            designatedTargetThings.Clear();
            ResetDrag();
        }

        private void ResetDrag()
        {
            dragStart = IntVec3.Invalid;
            dragEnd = IntVec3.Invalid;
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            int now = Find.TickManager.TicksGame;
            TickPlaytime(now);
            for (int i = fallingBombs.Count - 1; i >= 0; i--)
            {
                if (now < fallingBombs[i].ImpactTick)
                {
                    continue;
                }
                ImpactBomb(fallingBombs[i]);
                fallingBombs.RemoveAt(i);
            }
            flyovers.RemoveAll(flyover => now > flyover.EndTick);
            for (int i = strikes.Count - 1; i >= 0; i--)
            {
                HelodCasStrike strike = strikes[i];
                EnsureStationaryGuidanceJobs(strike);
                if (!strike.GuidanceValid(map))
                {
                    strikes.RemoveAt(i);
                    Messages.Message("HD_CAS_GuidanceLost".Translate(),
                        MessageTypeDefOf.NegativeEvent);
                    continue;
                }
                if (strike.NeedsGuidanceAttempt(now) && strike.PreCleared)
                {
                    // A follow-up pass: the pilot already has the target area.
                    strike.BeginClearedRun(now);
                }
                else if (strike.NeedsGuidanceAttempt(now))
                {
                    bool success = strike.TryGuidance(map);
                    if (success)
                    {
                        Messages.Message("HD_CAS_GuidanceSuccess".Translate(
                            (strike.LastGuidanceChance * 100f).ToString("F0"),
                            strike.GuidanceAttempts), MessageTypeDefOf.PositiveEvent);
                    }
                    else
                    {
                        float nextChance = strike.CurrentGuidanceChance(map);
                        Messages.Message("HD_CAS_GoAround".Translate(
                            (strike.LastGuidanceChance * 100f).ToString("F0"),
                            (nextChance * 100f).ToString("F0"), strike.GoAroundCount,
                            strike.TicksUntilGuidanceAttempt(now).ToStringTicksToPeriod()),
                            MessageTypeDefOf.CautionInput);
                        ConsumeGuidanceFailurePlaytime(strike);
                    }
                    continue;
                }

                if (strike.RunState != HelodCasRunState.Attacking)
                {
                    continue;
                }

                HelodCasAircraftTickEvent tickEvent = strike.TickAircraft(now, map);
                if (tickEvent == HelodCasAircraftTickEvent.ReleaseBombPair)
                {
                    ReleaseOrdnance(strike);
                }
                else if (tickEvent == HelodCasAircraftTickEvent.StrafeBurst)
                {
                    FireStrafeBurst(strike, now);
                }
                else if (tickEvent == HelodCasAircraftTickEvent.Complete)
                {
                    strikes.RemoveAt(i);
                    TryContinueEngagement(strike, now);
                }
            }
            MaintainGunshipSound(now);
        }

        // After a pass the flight keeps working the guided target on its own:
        // it picks the next aim point near it and flies another pass, charged like a
        // new request, until the area is clear, friendlies are too close, the
        // ammunition or time on station runs out, or the caller cancels.
        private void TryContinueEngagement(HelodCasStrike strike, int now)
        {
            HelodCasAttackPlan previous = strike.Plan;
            Pawn caller = strike.Caller;
            HelodForwardBase forwardBase = strike.ForwardBase;
            if (strike.Aborting || previous == null || forwardBase == null || caller == null
                || !caller.Spawned || caller.Map != map || caller.Dead || caller.Downed)
            {
                return;
            }
            string aircraft = HelodCasSupportUtility.AircraftLabel(previous.AircraftKind);
            if (!strike.GuidanceValid(map))
            {
                return;
            }
            if (SCR300RadioUtility.IsBlackout(map) || !HelodCasSupportUtility.CanUseBase(map, forwardBase))
            {
                StopEngagement("HD_CAS_Auto_Stopped", aircraft,
                    "HD_CAS_Unavailable".Translate().ToString());
                return;
            }
            if (!HasPlaytime(forwardBase, previous.AircraftKind))
            {
                return;
            }

            IntVec3 anchor = strike.EngagementCenter(map);
            Vector2 direction = previous.ApproachDirection;
            int covered;
            bool dangerClose;
            IntVec3 aim;
            if (previous.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                aim = anchor;
                covered = HelodCasEngagementTargeting.EnemiesNear(map, anchor,
                    HelodCasEngagementTargeting.EngagementRadius).Count;
                dangerClose = false;
                if (covered == 0)
                {
                    aim = IntVec3.Invalid;
                }
            }
            else if (HelodCasSupportUtility.UsesAttackCorridor(previous.AttackKind))
            {
                aim = HelodCasEngagementTargeting.BestStrafeAim(map, anchor,
                    HelodCasEngagementTargeting.EngagementRadius, direction,
                    out covered, out dangerClose);
            }
            else
            {
                HelodCasSupportUtility.MunitionDamage(previous.AttackKind,
                    out float radius, out _, out _);
                aim = HelodCasEngagementTargeting.BestAreaAim(map, anchor,
                    HelodCasEngagementTargeting.EngagementRadius, radius,
                    out covered, out dangerClose);
            }
            if (!aim.IsValid)
            {
                StopEngagement(dangerClose ? "HD_CAS_Auto_DangerClose" : "HD_CAS_Auto_Clear",
                    aircraft, null);
                return;
            }

            int munitionCount = previous.MunitionCount;
            if (!HasAmmoForAttack(forwardBase, previous.AircraftKind, previous.AttackKind,
                munitionCount, out _))
            {
                // A short salvo still flies if that is all that is left.
                while (HelodCasSupportUtility.ChoosesLaunchCount(previous.AircraftKind, previous.AttackKind)
                    && munitionCount > 1
                    && !HasAmmoForAttack(forwardBase, previous.AircraftKind,
                        previous.AttackKind, munitionCount, out _))
                {
                    munitionCount--;
                }
                if (!HasAmmoForAttack(forwardBase, previous.AircraftKind, previous.AttackKind,
                    munitionCount, out _))
                {
                    StopEngagement("HD_CAS_Auto_NoAmmo", aircraft, null);
                    return;
                }
            }

            HelodCasAttackPlan plan = FollowUpPlan(previous, aim, direction, munitionCount)
                ?? FollowUpPlan(previous, aim, previous.EntryCell, munitionCount);
            if (plan == null)
            {
                StopEngagement("HD_CAS_Auto_Stopped", aircraft,
                    "HD_CAS_StrafeOutsideMap".Translate().ToString());
                return;
            }
            if (!HelodCasSupportUtility.BilledPerFlight(plan.AircraftKind)
                && !forwardBase.TryConsumeServiceUse(HelodForwardBaseService.CloseAirSupport,
                    out string failReason))
            {
                StopEngagement("HD_CAS_Auto_Stopped", aircraft,
                    failReason ?? "HD_CAS_Unavailable".Translate().ToString());
                return;
            }
            if (!TryConsumePlaytime(forwardBase, plan.AircraftKind, now, plan.AttackKind,
                    out int aircraftCount, out _)
                || !TryConsumeAmmo(forwardBase, plan.AircraftKind, plan.AttackKind,
                    plan.MunitionCount, aircraftCount))
            {
                StopEngagement("HD_CAS_Auto_NoAmmo", aircraft, null);
                return;
            }
            HelodCasStrike next = new HelodCasStrike(plan, caller, forwardBase,
                strike.FlareTarget, now, now + HelodCasSupportUtility.ArrivalDelayTicks,
                aircraftCount);
            next.ContinueEngagement(strike);
            strikes.Add(next);
            Messages.Message("HD_CAS_Auto_NextPass".Translate(aircraft, next.PassNumber,
                covered), new TargetInfo(aim, map), MessageTypeDefOf.NeutralEvent);
        }

        private HelodCasAttackPlan FollowUpPlan(HelodCasAttackPlan previous, IntVec3 aim,
            Vector2 direction, int munitionCount)
        {
            // Run in on the same heading from the map edge behind the target.
            IntVec3 entry = IntVec3.Invalid;
            for (int step = 1; step < map.Size.x + map.Size.z; step++)
            {
                IntVec3 cell = new IntVec3(Mathf.RoundToInt(aim.x - direction.X * step), 0,
                    Mathf.RoundToInt(aim.z - direction.Y * step));
                if (!cell.InBounds(map))
                {
                    break;
                }
                entry = cell;
            }
            return FollowUpPlan(previous, aim, entry, munitionCount);
        }

        private HelodCasAttackPlan FollowUpPlan(HelodCasAttackPlan previous, IntVec3 aim,
            IntVec3 entry, int munitionCount)
        {
            if (!entry.IsValid || !HelodCasSupportUtility.IsEntryCell(map, entry)
                || entry.DistanceTo(aim) < 8f)
            {
                return null;
            }
            Thing aimThing = HelodCasSupportUtility.UsesAreaFire(previous.AttackKind) ? null
                : map.thingGrid.ThingsListAtFast(aim).OfType<Pawn>()
                    .FirstOrDefault(pawn => HelodCasEngagementTargeting.IsEnemy(pawn, map));
            HelodCasSupportUtility.ScatterFor(previous.AircraftKind, previous.AttackKind,
                out float major, out float minor);
            HelodCasAttackPlan plan = new HelodCasAttackPlan(entry, aim, previous.GuidanceMode,
                map, major, minor, previous.AttackKind, previous.AircraftKind,
                new[] { aim }, new[] { aimThing }, munitionCount);
            plan.SetLaserDesignator(previous.LaserDesignator);
            if (HelodCasSupportUtility.UsesAttackCorridor(plan.AttackKind)
                && (!plan.StrafeStart.InBounds(map) || !plan.StrafeEnd.InBounds(map)
                    || plan.FlightRouteLength < 8f))
            {
                return null;
            }
            return plan;
        }

        private static void StopEngagement(string key, string aircraft, string reason)
        {
            string text = reason == null ? key.Translate(aircraft).ToString()
                : key.Translate(aircraft, reason).ToString();
            Messages.Message(text, MessageTypeDefOf.NeutralEvent);
        }

        private void ReleaseOrdnance(HelodCasStrike strike)
        {
            int now = Find.TickManager.TicksGame;
            Vector3 releasePosition = strike.AircraftDrawPosition(now);
            int count = strike.Plan.MunitionCount;
            bool guidedMissile = HelodCasSupportUtility.IsGuidedMissile(strike.Plan.AttackKind);
            IntVec3 areaAim = guidedMissile ? IntVec3.Invalid : strike.ResolveAreaAim(map);
            // The wingman's guided missiles go after the next enemies, not the leader's.
            int firstTargetIndex = Mathf.Max(0, strike.CurrentAircraftIndex - 1) * count;
            bool gunship = HelodCasSupportUtility.IsHelicopter(strike.Plan.AircraftKind);
            // The first missile of the salvo leaves this very tick, so it no longer counts as loaded.
            int firstRail = gunship
                ? HelodCasSupportUtility.MH60MHellfires - LoadedHellfires(strike, now) - 1 : 0;
            for (int munition = 0; munition < count; munition++)
            {
                Thing guidedTarget = guidedMissile
                    ? strike.GuidedTargetFor(map, firstTargetIndex + munition) : null;
                IntVec3 impact = guidedTarget != null && guidedTarget.Spawned
                    ? guidedTarget.Position
                    : strike.NextImpactCell(map, munition, areaAim);
                if (!impact.InBounds(map))
                {
                    continue;
                }
                int releaseTick = now + munition
                    * HelodCasSupportUtility.MunitionReleaseInterval(
                        strike.Plan.AttackKind);
                Vector3 scheduledReleasePosition = munition == 0 ? releasePosition
                    : strike.AircraftDrawPosition(releaseTick);
                if (gunship)
                {
                    scheduledReleasePosition += HelodCasGunshipVisual.RailOffset(firstRail + munition,
                        strike.AircraftDrawDirection(releaseTick), strike.AircraftDrawScale(releaseTick));
                }
                fallingBombs.Add(new HelodCasFallingBomb(scheduledReleasePosition, impact,
                    strike.Caller, releaseTick,
                    releaseTick + HelodCasSupportUtility.BombFallTicks,
                    strike.Plan.ApproachDirection, strike.Plan.AttackKind,
                    guidedTarget));
            }
        }

        private void FireStrafeBurst(HelodCasStrike strike, int now)
        {
            bool isA10C = strike.Plan.AircraftKind == HelodCasAircraftKind.A10C;
            bool gunship = HelodCasSupportUtility.IsHelicopter(strike.Plan.AircraftKind);
            Vector3 origin = strike.AircraftDrawPosition(now);
            Vector2 direction = strike.Plan.ApproachDirection;
            if (isA10C)
            {
                origin += new Vector3(direction.X, 0f, direction.Y)
                    * HelodCasSupportUtility.A10CMuzzleForwardOffset;
            }
            else if (gunship)
            {
                origin += new Vector3(direction.X, 0f, direction.Y)
                    * HelodCasGunshipVisual.MuzzleForwardOffset;
            }
            IntVec3 originCell = origin.ToGame().ToIntVec3();
            if (!originCell.InBounds(map))
            {
                return;
            }
            SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail(
                gunship ? HelodCasSupportUtility.M134SoundDefName : HelodCasSupportUtility.StrafeSoundDefName);
            if (!isA10C)
            {
                sound?.PlayOneShot(new TargetInfo(originCell, map));
            }
            if (isA10C)
            {
                FleckMaker.ThrowSmoke(origin.ToGame(), map, 0.42f);
            }

            Vector2 lateral = new Vector2(-direction.Y, direction.X);
            float aimDistance = isA10C ? 0f : strike.StrafeAimDistance(now);
            int roundsToFire = strike.ConsumePendingStrafeRounds();
            Vector3 start = strike.Plan.CurrentStrafeStartPosition(map);
            List<HelodCasEngagementTargeting.StrafeCandidate> candidates = roundsToFire > 0
                ? HelodCasEngagementTargeting.StrafeCandidates(map, start, direction)
                : null;
            for (int round = 0; round < roundsToFire; round++)
            {
                int a10CShotIndex = -1;
                string projectileDefName = isA10C
                    ? (strike.NextA10CStrafeRoundIsHighExplosive(out a10CShotIndex)
                        ? "HD_Projectile_PGU13Round"
                        : "HD_Projectile_PGU14Round")
                    : gunship ? HelodCasSupportUtility.M134ProjectileDefName
                    : HelodCasSupportUtility.StrafeProjectileDefName;
                ThingDef projectileDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    projectileDefName);
                if (projectileDef == null)
                {
                    continue;
                }
                float lateralOffset = Rand.Range(
                    -HelodCasSupportUtility.StrafeWidth * 0.5f,
                    HelodCasSupportUtility.StrafeWidth * 0.5f);
                float longitudinalOffset = Rand.Range(-1.25f, 1.25f);
                float baseAimDistance = isA10C
                    ? HelodCasSupportUtility.StrafeLength * a10CShotIndex
                        / (HelodCasSupportUtility.A10CStrafeRoundCount - 1f)
                    : aimDistance;
                float roundAimDistance = Mathf.Clamp(baseAimDistance
                    + longitudinalOffset,
                    0f, HelodCasSupportUtility.StrafeLength);
                IntVec3 impact = new IntVec3(
                    Mathf.RoundToInt(start.X + direction.X
                        * roundAimDistance
                        + lateral.X * lateralOffset), 0,
                    Mathf.RoundToInt(start.Z + direction.Y
                        * roundAimDistance
                        + lateral.Y * lateralOffset));
                // The pilot walks the burst onto an enemy near where it is falling.
                Pawn snapped = HelodCasEngagementTargeting.PickStrafeTarget(candidates,
                    baseAimDistance);
                if (snapped != null)
                {
                    impact = snapped.Position;
                    if (Rand.Chance(0.35f))
                    {
                        impact += GenAdj.AdjacentCells[Rand.Range(0, 8)];
                    }
                }
                if (!impact.InBounds(map))
                {
                    continue;
                }
                // The rounds of a burst alternate between the two door guns.
                Vector3 muzzle = gunship ? origin + new Vector3(lateral.X, 0f, lateral.Y)
                    * (HelodCasGunshipVisual.MuzzleSideOffset * (round % 2 == 0 ? 1f : -1f)) : origin;
                if (!HelodCasCombatBridge.TryLaunchProjectile(projectileDef,
                    strike.Caller, muzzle, impact, map))
                {
                    Projectile projectile = (Projectile)GenSpawn.Spawn(projectileDef,
                        originCell, map);
                    LocalTargetInfo intended = snapped != null && snapped.Position == impact
                        ? new LocalTargetInfo(snapped) : new LocalTargetInfo(impact);
                    projectile.Launch(strike.Caller, muzzle.ToGame(), impact, intended,
                        ProjectileHitFlags.All);
                }
                if (isA10C)
                {
                    sound?.PlayOneShot(new TargetInfo(originCell, map));
                }
            }
        }

        private void ImpactBomb(HelodCasFallingBomb bomb)
        {
            if (bomb == null || !bomb.ImpactCell.InBounds(map))
            {
                return;
            }
            if (HelodCasCombatBridge.TryImpactMunition(bomb, map))
            {
                return;
            }
            FleckMaker.ThrowSmoke(bomb.ImpactCell.ToVector3Shifted(), map, 1.8f);
            HelodCasSupportUtility.MunitionDamage(bomb.AttackKind,
                out float radius, out int damage, out float armorPenetration);
            GenExplosion.DoExplosion(bomb.ImpactCell, map, radius, DamageDefOf.Bomb,
                bomb.Caller, damage, armorPenetration);
        }

        private static Material AircraftMaterial(HelodCasAircraftKind aircraftKind)
        {
            if (aircraftMaterials.TryGetValue(aircraftKind, out Material material))
            {
                return material;
            }
            string texturePath = HelodCasSupportUtility.AircraftTexture(aircraftKind);
            if (ContentFinder<Texture2D>.Get(texturePath, false) == null)
            {
                return null;
            }
            material = MaterialPool.MatFrom(texturePath, ShaderDatabase.Cutout);
            aircraftMaterials[aircraftKind] = material;
            return material;
        }

        private static Material MunitionMaterial(HelodCasAttackKind attackKind)
        {
            string texturePath = HelodCasSupportUtility.MunitionTexture(attackKind);
            if (munitionMaterials.TryGetValue(texturePath, out Material material))
            {
                return material;
            }
            if (ContentFinder<Texture2D>.Get(texturePath, false) == null)
            {
                return null;
            }
            material = MaterialPool.MatFrom(texturePath, ShaderDatabase.Cutout);
            munitionMaterials[texturePath] = material;
            return material;
        }

        /// <summary>
        /// The IZLID's pilot signal for a laser-guided strike: waved at the sky, then blinked on the target. Other
        /// designators' spots, and the designator sprites, are drawn by MapComponent_LaserSpots.
        /// </summary>
        private void DrawIzlidSignal(HelodCasStrike strike, int now)
        {
            if (!strike.RequiresStationaryGuidance
                || !HelodCasSupportUtility.TryGetLaserGuidance(strike.Plan, map, out LaserSpot spot)
                || !spot.Props.usesPilotSignalVisual)
            {
                return;
            }

            if (strike.IzlidSkySignalActive(now))
            {
                DrawIzlidSkySignal(strike, spot.Designator, now);
                return;
            }
            if (strike.IzlidTargetSignalActive(now))
            {
                LaserDrawUtility.DrawBeam(spot.Designator.DrawPos.ToNative(), spot.Center,
                    LaserDrawUtility.BlinkIntensity(now - strike.IzlidTargetSignalStartTick));
                LaserDrawUtility.DrawAimGlow(spot.Cell,
                    LaserDrawUtility.BlinkIntensity(now - strike.IzlidTargetSignalStartTick), 1.05f, 0.35f);
            }
        }

        private static Material[] CreateSkyFadeMaterials(Color color,
            float nearAlpha, float farAlpha)
        {
            int count = Mathf.Max(2, HelodCasSupportUtility.IzlidSkyBeamSegments);
            Material[] materials = new Material[count];
            for (int i = 0; i < count; i++)
            {
                float progress = i / (float)(count - 1);
                float easedProgress = progress * progress;
                materials[i] = SolidColorMaterials.SimpleSolidColorMaterial(
                    new Color(color.r, color.g, color.b,
                        Mathf.Lerp(nearAlpha, farAlpha, easedProgress)).ToGame(), false);
            }
            return materials;
        }

        private static void DrawIzlidSkySignal(HelodCasStrike strike,
            Pawn operatorPawn, int now)
        {
            Vector3 origin = operatorPawn.DrawPos.ToNative();
            Vector3 end = IzlidSkySignalEnd(strike, operatorPawn, now);
            DrawIzlidSkyBeam(origin, end);
        }

        private static Vector3 IzlidSkySignalEnd(HelodCasStrike strike,
            Pawn operatorPawn, int now)
        {
            Vector3 origin = operatorPawn.DrawPos.ToNative();
            Vector2 direction = new Vector2(0f, 1f);
            float waveDegrees = Mathf.Sin(now * 0.06f
                + operatorPawn.thingIDNumber * 0.37f) * 8f;
            float radians = waveDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            Vector2 wavedDirection = new Vector2(
                direction.X * cos - direction.Y * sin,
                direction.X * sin + direction.Y * cos);
            return origin + new Vector3(wavedDirection.X, 0f,
                wavedDirection.Y) * HelodCasSupportUtility.IzlidSkyBeamLength;
        }

        private static void DrawIzlidSkyBeam(Vector3 origin, Vector3 destination)
        {
            origin.Y = destination.Y = AltitudeLayer.MoteOverhead.AltitudeFor()
                + 0.018f;
            int segments = Mathf.Min(izlidSkyBeamOuterMaterials.Length,
                izlidSkyBeamCoreMaterials.Length);
            Vector3 previous = origin;
            for (int i = 0; i < segments; i++)
            {
                float endProgress = (i + 1f) / segments;
                Vector3 current = SpatialMath.Interpolate(origin, destination, endProgress);
                float widthProgress = i / (float)Mathf.Max(1, segments - 1);
                GenDraw.DrawLineBetween(previous.ToGame(), current.ToGame(),
                    izlidSkyBeamOuterMaterials[i],
                    Mathf.Lerp(0.095f, 0.022f, widthProgress));
                GenDraw.DrawLineBetween(previous.ToGame(), current.ToGame(),
                    izlidSkyBeamCoreMaterials[i],
                    Mathf.Lerp(0.030f, 0.005f, widthProgress));
                previous = current;
            }
        }

        private static void DrawAircraft(HelodCasStrike strike, int now)
        {
            Material material = strike?.Plan == null ? null
                : AircraftMaterial(strike.Plan.AircraftKind);
            if (material == null || strike?.Plan == null || !strike.ShouldDrawAircraft(now))
            {
                return;
            }
            Vector3 position = strike.AircraftDrawPosition(now);
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            Vector2 direction = strike.AircraftDrawDirection(now);
            float rotation = Mathf.Atan2(direction.X, direction.Y) * Mathf.Rad2Deg;
            float size = HelodCasSupportUtility.AircraftDrawSize(
                strike.Plan.AircraftKind) * strike.AircraftDrawScale(now);
            var matrix = SpatialMath.CreateTransform(position,
                Quaternion.AngleAxis(rotation, Vector3.UnitY), new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        private static void DrawFlyover(HelodCasFlyover flyover, int now)
        {
            Material material = AircraftMaterial(flyover.AircraftKind);
            if (material == null || now < flyover.StartTick || now > flyover.EndTick)
            {
                return;
            }
            Vector3 position = flyover.Position(now);
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            Vector2 direction = flyover.Direction;
            float rotation = Mathf.Atan2(direction.X, direction.Y) * Mathf.Rad2Deg;
            float size = HelodCasSupportUtility.AircraftDrawSize(flyover.AircraftKind);
            var matrix = SpatialMath.CreateTransform(position,
                Quaternion.AngleAxis(rotation, Vector3.UnitY), new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        private static void DrawFallingBomb(HelodCasFallingBomb bomb, int now)
        {
            Material material = bomb == null ? null
                : MunitionMaterial(bomb.AttackKind);
            if (material == null || bomb == null || now < bomb.ReleaseTick)
            {
                return;
            }
            float progress = bomb.Progress(now);
            float smoothProgress = progress * progress * (3f - 2f * progress);
            Vector3 position = SpatialMath.Interpolate(bomb.ReleasePosition,
                bomb.ImpactCell.ToVector3Shifted().ToNative(), progress);
            position.Y = Mathf.Lerp(AltitudeLayer.MoteOverhead.AltitudeFor(),
                AltitudeLayer.Projectile.AltitudeFor(), smoothProgress);
            float size = Mathf.Lerp(1.05f, 0.5f, smoothProgress)
                * HelodCasSupportUtility.MunitionDrawScale;
            Vector2 drawDirection = bomb.AttackKind == HelodCasAttackKind.Hydra70
                || HelodCasSupportUtility.UsesSequentialTargets(bomb.AttackKind)
                ? bomb.FlightDirection : bomb.ApproachDirection;
            float rotation = Mathf.Atan2(drawDirection.X,
                drawDirection.Y) * Mathf.Rad2Deg;
            var matrix = SpatialMath.CreateTransform(position,
                Quaternion.AngleAxis(rotation, Vector3.UnitY), new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref strikes, "helodCasSupportStrikes", LookMode.Deep);
            Scribe_Collections.Look(ref fallingBombs, "helodCasFallingBombs", LookMode.Deep);
            Scribe_Collections.Look(ref playtimeStates, "helodCasPlaytimeStates",
                LookMode.Deep);
            Scribe_Collections.Look(ref flyovers, "helodCasFlyovers", LookMode.Deep);
            if (strikes == null)
            {
                strikes = new List<HelodCasStrike>();
            }
            if (fallingBombs == null)
            {
                fallingBombs = new List<HelodCasFallingBomb>();
            }
            if (playtimeStates == null)
            {
                playtimeStates = new List<HelodCasPlaytimeState>();
            }
            if (flyovers == null)
            {
                flyovers = new List<HelodCasFlyover>();
            }
        }
    }

    public sealed class JobDriver_CASStationaryGuidance : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil guide = new Toil
            {
                tickAction = delegate
                {
                    MapComponent_HelodCasSupport support = pawn.Map?
                        .GetComponent<MapComponent_HelodCasSupport>();
                    if (support == null || !support.RequiresStationaryGuidance(pawn))
                    {
                        pawn.jobs.EndCurrentJob(JobCondition.Succeeded);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Never
            };
            yield return guide;
        }
    }

    public sealed class HelodCasFallingBomb : IExposable
    {
        private float releaseX;
        private float releaseZ;
        private IntVec3 impactCell;
        private Pawn caller;
        private int releaseTick;
        private int impactTick;
        private float approachX;
        private float approachZ;
        private HelodCasAttackKind attackKind;
        private Thing guidedTarget;

        public Vector3 ReleasePosition => new Vector3(releaseX, 0f, releaseZ);
        public IntVec3 ImpactCell => guidedTarget != null && guidedTarget.Spawned
            && !guidedTarget.Destroyed ? guidedTarget.Position : impactCell;
        public Pawn Caller => caller;
        public Thing GuidedTarget => guidedTarget != null && !guidedTarget.Destroyed
            ? guidedTarget : null;
        public int ReleaseTick => releaseTick;
        public int ImpactTick => impactTick;
        public Vector2 ApproachDirection => new Vector2(approachX, approachZ).normalized;
        public HelodCasAttackKind AttackKind => attackKind;
        public Vector2 FlightDirection
        {
            get
            {
                IntVec3 currentImpact = ImpactCell;
                Vector2 direction = new Vector2(currentImpact.x + 0.5f - releaseX,
                    currentImpact.z + 0.5f - releaseZ);
                return direction.LengthSquared() > 0.0001f
                    ? direction.normalized : ApproachDirection;
            }
        }

        public HelodCasFallingBomb()
        {
        }

        public HelodCasFallingBomb(Vector3 releasePosition, IntVec3 impactCell,
            Pawn caller, int releaseTick, int impactTick, Vector2 approachDirection,
            HelodCasAttackKind attackKind, Thing guidedTarget = null)
        {
            releaseX = releasePosition.X;
            releaseZ = releasePosition.Z;
            this.impactCell = impactCell;
            this.caller = caller;
            this.releaseTick = releaseTick;
            this.impactTick = impactTick;
            approachX = approachDirection.X;
            approachZ = approachDirection.Y;
            this.attackKind = attackKind;
            this.guidedTarget = guidedTarget;
        }

        public float Progress(int now)
        {
            return Mathf.InverseLerp(releaseTick, impactTick, now);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref releaseX, "releaseX", 0f);
            Scribe_Values.Look(ref releaseZ, "releaseZ", 0f);
            Scribe_Values.Look(ref impactCell, "impactCell");
            Scribe_References.Look(ref caller, "caller");
            Scribe_Values.Look(ref releaseTick, "releaseTick", 0);
            Scribe_Values.Look(ref impactTick, "impactTick", 0);
            Scribe_Values.Look(ref approachX, "approachX", 0f);
            Scribe_Values.Look(ref approachZ, "approachZ", 1f);
            Scribe_Values.Look(ref attackKind, "attackKind", HelodCasAttackKind.Bombing);
            Scribe_References.Look(ref guidedTarget, "guidedTarget");
        }
    }

    // An aircraft crossing the map on a straight line; drawn only.
    public sealed class HelodCasFlyover : IExposable
    {
        private float startX;
        private float startZ;
        private float directionX;
        private float directionZ = 1f;
        private int startTick;
        private int endTick;
        private HelodCasAircraftKind aircraftKind;

        public int StartTick => startTick;
        public int EndTick => endTick;
        public HelodCasAircraftKind AircraftKind => aircraftKind;
        public Vector2 Direction => new Vector2(directionX, directionZ);

        public HelodCasFlyover()
        {
        }

        public HelodCasFlyover(Vector3 start, Vector2 direction, int startTick,
            int endTick, HelodCasAircraftKind aircraftKind)
        {
            startX = start.X;
            startZ = start.Z;
            directionX = direction.X;
            directionZ = direction.Y;
            this.startTick = startTick;
            this.endTick = endTick;
            this.aircraftKind = aircraftKind;
        }

        public Vector3 Position(int now)
        {
            float travelled = (now - startTick) * HelodCasSupportUtility.AircraftAttackSpeed;
            return new Vector3(startX + directionX * travelled, 0f,
                startZ + directionZ * travelled);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref startX, "startX", 0f);
            Scribe_Values.Look(ref startZ, "startZ", 0f);
            Scribe_Values.Look(ref directionX, "directionX", 0f);
            Scribe_Values.Look(ref directionZ, "directionZ", 1f);
            Scribe_Values.Look(ref startTick, "startTick", 0);
            Scribe_Values.Look(ref endTick, "endTick", 0);
            Scribe_Values.Look(ref aircraftKind, "aircraftKind", HelodCasAircraftKind.P47);
        }
    }

    public sealed class HelodCasPlaytimeState : IExposable
    {
        private HelodForwardBase forwardBase;
        private int remainingPlaytime;
        private int nextDecayTick;
        private int reservedAircraftCount;
        private bool flightRequested;
        private HelodCasAircraftKind aircraftKind;
        private List<int> ammunition = new List<int>();
        private int reliefArrivalTick;
        private bool reliefUsed;

        public HelodForwardBase ForwardBase => forwardBase;
        public int RemainingPlaytime => remainingPlaytime;
        public int ReservedAircraftCount => reservedAircraftCount;
        public bool FlightRequested => flightRequested;
        public bool IsActive => flightRequested && remainingPlaytime > 0;
        public HelodCasAircraftKind AircraftKind => aircraftKind;
        public bool ReliefPending => reliefArrivalTick > 0;
        public int ReliefArrivalTick => reliefArrivalTick;

        // Time until the flight leaves if it makes no further attack.
        public int RemainingTicks(int now)
        {
            if (!IsActive)
            {
                return 0;
            }
            return Mathf.Max(0, nextDecayTick - now)
                + (remainingPlaytime - 1) * HelodCasSupportUtility.PlaytimeDecayTicks;
        }

        public HelodCasPlaytimeState()
        {
        }

        public HelodCasPlaytimeState(HelodForwardBase forwardBase,
            HelodCasAircraftKind aircraftKind)
        {
            this.forwardBase = forwardBase;
            this.aircraftKind = aircraftKind;
        }

        public bool RequestFlight(int now)
        {
            if (IsActive)
            {
                return false;
            }
            flightRequested = true;
            remainingPlaytime = HelodCasSupportUtility.Playtime(aircraftKind);
            nextDecayTick = now + HelodCasSupportUtility.PlaytimeDecayTicks;
            reservedAircraftCount = 0;
            reliefArrivalTick = 0;
            reliefUsed = false;
            ResetAmmunition();
            return true;
        }

        public int TotalAmmo()
        {
            EnsureAmmunition();
            int total = 0;
            for (int i = 0; i < ammunition.Count; i++)
            {
                total += ammunition[i];
            }
            return total;
        }

        // Sends the relief once, when the flight is down to its last round and the relief can still
        // arrive before the station time runs out.
        public bool TryDispatchRelief(int now)
        {
            if (!IsActive || reliefUsed || reliefArrivalTick > 0
                || TotalAmmo() > HelodCasSupportUtility.AircraftCountFor(aircraftKind))
            {
                return false;
            }
            int delay = HelodCasSupportUtility.ReliefDelayTicks(aircraftKind);
            if (RemainingTicks(now) <= delay)
            {
                return false;
            }
            reliefArrivalTick = now + delay;
            return true;
        }

        // The relief takes over with full ammunition; the station keeps its original end time.
        public bool TryRelieve(int now)
        {
            if (reliefArrivalTick <= 0 || now < reliefArrivalTick)
            {
                return false;
            }
            reliefArrivalTick = 0;
            reliefUsed = true;
            if (!IsActive)
            {
                return false;
            }
            ResetAmmunition();
            return true;
        }

        public void EndStation()
        {
            remainingPlaytime = 0;
            reliefArrivalTick = 0;
        }

        public int AmmoRemaining(HelodCasAttackKind attackKind)
        {
            EnsureAmmunition();
            int index = (int)attackKind;
            return index >= 0 && index < ammunition.Count ? ammunition[index] : 0;
        }

        public int ExpectedAircraftCount(HelodCasAttackKind attackKind)
        {
            return aircraftKind == HelodCasAircraftKind.P47
                && attackKind == HelodCasAttackKind.Bombing
                && reservedAircraftCount > 0
                ? reservedAircraftCount
                : HelodCasSupportUtility.AircraftCountFor(aircraftKind);
        }

        public bool HasAmmo(HelodCasAttackKind attackKind, int amount)
        {
            return amount > 0 && AmmoRemaining(attackKind) >= amount;
        }

        public bool TryConsumeAmmo(HelodCasAttackKind attackKind, int amount)
        {
            if (!HasAmmo(attackKind, amount))
            {
                return false;
            }
            ammunition[(int)attackKind] -= amount;
            return true;
        }

        private void ResetAmmunition()
        {
            ammunition = new List<int>();
            for (int i = 0; i <= (int)HelodCasAttackKind.Hellfire; i++)
            {
                ammunition.Add(HelodCasSupportUtility.InitialAmmo(aircraftKind,
                    (HelodCasAttackKind)i));
            }
        }

        private void EnsureAmmunition()
        {
            if (ammunition == null || ammunition.Count == 0)
            {
                ResetAmmunition();
            }
            while (ammunition.Count <= (int)HelodCasAttackKind.Hellfire)
            {
                ammunition.Add(0);
            }
        }

        public bool TryConsumeAction(int now, HelodCasAttackKind attackKind,
            out int aircraftCount)
        {
            aircraftCount = 0;
            if (!IsActive)
            {
                return false;
            }
            if (!HelodCasSupportUtility.TimeOnlyPlaytime(aircraftKind))
            {
                remainingPlaytime--;
            }
            aircraftCount = aircraftKind == HelodCasAircraftKind.P47
                && attackKind == HelodCasAttackKind.Bombing
                && reservedAircraftCount > 0
                ? reservedAircraftCount
                : HelodCasSupportUtility.AircraftCountFor(aircraftKind);
            if (aircraftKind == HelodCasAircraftKind.P47
                && attackKind == HelodCasAttackKind.Bombing)
            {
                reservedAircraftCount = 0;
            }
            return true;
        }

        public bool ConsumePenalty()
        {
            if (!IsActive)
            {
                return false;
            }
            remainingPlaytime--;
            return true;
        }

        public int ConsumeElapsedTime(int now)
        {
            if (!IsActive || nextDecayTick <= 0 || now < nextDecayTick)
            {
                return 0;
            }
            int elapsedPeriods = 1 + (now - nextDecayTick)
                / HelodCasSupportUtility.PlaytimeDecayTicks;
            int consumed = Mathf.Min(remainingPlaytime, elapsedPeriods);
            remainingPlaytime -= consumed;
            nextDecayTick += elapsedPeriods * HelodCasSupportUtility.PlaytimeDecayTicks;
            return consumed;
        }

        public void ReserveAircraft(int count)
        {
            reservedAircraftCount = Mathf.Clamp(count, 0,
                HelodCasSupportUtility.AircraftCount);
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref forwardBase, "forwardBase");
            Scribe_Values.Look(ref remainingPlaytime, "remainingPlaytime", 0);
            Scribe_Values.Look(ref nextDecayTick, "nextDecayTick", 0);
            Scribe_Values.Look(ref reservedAircraftCount, "reservedAircraftCount", 0);
            Scribe_Values.Look(ref flightRequested, "flightRequested", false);
            Scribe_Values.Look(ref aircraftKind, "aircraftKind",
                HelodCasAircraftKind.P47);
            Scribe_Collections.Look(ref ammunition, "ammunition", LookMode.Value);
            Scribe_Values.Look(ref reliefArrivalTick, "reliefArrivalTick", 0);
            Scribe_Values.Look(ref reliefUsed, "reliefUsed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureAmmunition();
            }
        }
    }

    public sealed class HelodCasAttackPlan : IExposable
    {
        private IntVec3 entryCell;
        private IntVec3 targetCell;
        private float approachX;
        private float approachZ;
        private float majorScatterRadius;
        private float minorScatterRadius;
        private int mountainRoofCount;
        private HelodCasGuidanceMode guidanceMode;
        private float routeLength;
        private Pawn targetPawn;
        private HelodCasAttackKind attackKind;
        private HelodCasAircraftKind aircraftKind;
        private List<IntVec3> designatedTargets = new List<IntVec3>();
        private List<Thing> designatedTargetThings = new List<Thing>();
        private int munitionCount;
        private Pawn laserDesignator;

        public IntVec3 EntryCell => entryCell;
        /// <summary>The pawn whose laser spot a laser-guided plan is flown onto.</summary>
        public Pawn LaserDesignator => laserDesignator;
        public IntVec3 TargetCell => targetCell;
        public Vector2 ApproachDirection => new Vector2(approachX, approachZ).normalized;
        public float MajorScatterRadius => majorScatterRadius;
        public float MinorScatterRadius => minorScatterRadius;
        public int MountainRoofCount => mountainRoofCount;
        public HelodCasGuidanceMode GuidanceMode => guidanceMode;
        public float RouteLength => routeLength;
        public Pawn TargetPawn => targetPawn;
        public HelodCasAttackKind AttackKind => attackKind;
        public HelodCasAircraftKind AircraftKind => aircraftKind;
        public int DesignatedTargetCount => designatedTargets?.Count ?? 0;
        public int MunitionCount => munitionCount > 0 ? munitionCount
            : HelodCasSupportUtility.MunitionCount(attackKind);
        public float FlightRouteLength => HelodCasSupportUtility
            .UsesAttackCorridor(attackKind)
            ? Mathf.Max(0f, routeLength - HelodCasSupportUtility.StrafeLength * 0.5f)
            : routeLength;
        public Vector3 StrafeStartPosition => StrafePoint(-0.5f);
        public Vector3 StrafeEndPosition => StrafePoint(0.5f);
        public IntVec3 StrafeStart => StrafeStartCell(entryCell, targetCell);
        public IntVec3 StrafeEnd => StrafeEndCell(entryCell, targetCell);

        public HelodCasAttackPlan()
        {
        }

        public HelodCasAttackPlan(IntVec3 entryCell, IntVec3 targetCell,
            HelodCasGuidanceMode guidanceMode, Map map, float majorScatterRadius,
            float minorScatterRadius,
            HelodCasAttackKind attackKind = HelodCasAttackKind.Bombing,
            HelodCasAircraftKind aircraftKind = HelodCasAircraftKind.P47,
            IEnumerable<IntVec3> designatedTargets = null,
            IEnumerable<Thing> designatedTargetThings = null,
            int munitionCount = 0)
        {
            this.entryCell = entryCell;
            this.targetCell = targetCell;
            this.guidanceMode = guidanceMode;
            this.majorScatterRadius = majorScatterRadius;
            this.minorScatterRadius = minorScatterRadius;
            this.attackKind = attackKind;
            this.aircraftKind = aircraftKind;
            this.designatedTargets = designatedTargets?.ToList()
                ?? new List<IntVec3>();
            this.designatedTargetThings = designatedTargetThings?.ToList()
                ?? new List<Thing>();
            this.munitionCount = munitionCount > 0 ? munitionCount
                : HelodCasSupportUtility.MunitionCount(attackKind);
            Vector2 direction = new Vector2(targetCell.x - entryCell.x,
                targetCell.z - entryCell.z).normalized;
            approachX = direction.X;
            approachZ = direction.Y;
            routeLength = entryCell.DistanceTo(targetCell);
            mountainRoofCount = LineCells(entryCell, targetCell)
                .Count(cell => IsMountainRoof(map, cell));
            targetPawn = HelodCasSupportUtility.UsesAreaFire(attackKind)
                ? null : map?.thingGrid?.ThingsListAtFast(targetCell)
                    .OfType<Pawn>().FirstOrDefault();
        }

        public static IEnumerable<IntVec3> LineCells(IntVec3 start, IntVec3 end)
        {
            int x0 = start.x;
            int z0 = start.z;
            int x1 = end.x;
            int z1 = end.z;
            int dx = Mathf.Abs(x1 - x0);
            int dz = Mathf.Abs(z1 - z0);
            int sx = x0 < x1 ? 1 : -1;
            int sz = z0 < z1 ? 1 : -1;
            int error = dx - dz;
            while (true)
            {
                yield return new IntVec3(x0, 0, z0);
                if (x0 == x1 && z0 == z1)
                {
                    yield break;
                }
                int doubled = error * 2;
                if (doubled > -dz)
                {
                    error -= dz;
                    x0 += sx;
                }
                if (doubled < dx)
                {
                    error += dx;
                    z0 += sz;
                }
            }
        }

        private Vector3 StrafePoint(float lengthFactor)
        {
            Vector3 center = targetCell.ToVector3Shifted().ToNative();
            Vector2 direction = ApproachDirection;
            return center + new Vector3(direction.X, 0f, direction.Y)
                * (HelodCasSupportUtility.StrafeLength * lengthFactor);
        }

        public void SetLaserDesignator(Pawn designator)
        {
            laserDesignator = guidanceMode == HelodCasGuidanceMode.Laser ? designator : null;
        }

        public IntVec3 CurrentAimCell(Map map)
        {
            if (guidanceMode == HelodCasGuidanceMode.Laser
                && LaserDesignation.TryGetSpotOf(laserDesignator, out LaserSpot spot) && spot.Map == map)
            {
                return spot.Cell;
            }
            if (guidanceMode == HelodCasGuidanceMode.TalkOn && targetPawn != null
                && targetPawn.Spawned && !targetPawn.Dead && targetPawn.Map == map)
            {
                return targetPawn.Position;
            }
            return targetCell;
        }

        public IntVec3 DesignatedTargetCell(int index, Map map)
        {
            if (designatedTargets == null || designatedTargets.Count == 0)
            {
                return CurrentAimCell(map);
            }
            int safeIndex = Mathf.Clamp(index, 0, designatedTargets.Count - 1);
            if (designatedTargetThings != null
                && safeIndex < designatedTargetThings.Count)
            {
                Thing thing = designatedTargetThings[safeIndex];
                if (thing != null && thing.Spawned && !thing.Destroyed && thing.Map == map)
                {
                    return thing.Position;
                }
            }
            return designatedTargets[safeIndex];
        }

        public Thing DesignatedTargetThing(int index)
        {
            if (designatedTargetThings == null || designatedTargetThings.Count == 0)
            {
                return null;
            }
            int safeIndex = Mathf.Clamp(index, 0, designatedTargetThings.Count - 1);
            Thing thing = designatedTargetThings[safeIndex];
            return thing != null && !thing.Destroyed ? thing : null;
        }

        public Vector3 CurrentStrafeStartPosition(Map map)
        {
            IntVec3 centerCell = CurrentAimCell(map);
            Vector3 center = centerCell.ToVector3Shifted().ToNative();
            Vector2 direction = ApproachDirection;
            return center - new Vector3(direction.X, 0f, direction.Y)
                * (HelodCasSupportUtility.StrafeLength * 0.5f);
        }

        public static IntVec3 StrafeStartCell(IntVec3 entry, IntVec3 center)
        {
            return StrafeBoundaryCell(entry, center, -0.5f);
        }

        public static IntVec3 StrafeEndCell(IntVec3 entry, IntVec3 center)
        {
            return StrafeBoundaryCell(entry, center, 0.5f);
        }

        private static IntVec3 StrafeBoundaryCell(IntVec3 entry, IntVec3 center,
            float lengthFactor)
        {
            Vector2 direction = new Vector2(center.x - entry.x, center.z - entry.z).normalized;
            return new IntVec3(
                Mathf.RoundToInt(center.x + direction.X
                    * HelodCasSupportUtility.StrafeLength * lengthFactor),
                0,
                Mathf.RoundToInt(center.z + direction.Y
                    * HelodCasSupportUtility.StrafeLength * lengthFactor));
        }

        public static bool IsMountainRoof(Map map, IntVec3 cell)
        {
            RoofDef roof = map?.roofGrid?.RoofAt(cell);
            return roof != null && roof.isThickRoof;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref entryCell, "entryCell");
            Scribe_Values.Look(ref targetCell, "targetCell");
            Scribe_Values.Look(ref approachX, "approachX", 0f);
            Scribe_Values.Look(ref approachZ, "approachZ", 1f);
            Scribe_Values.Look(ref majorScatterRadius, "majorScatterRadius",
                HelodCasSupportUtility.MajorScatterRadius);
            Scribe_Values.Look(ref minorScatterRadius, "minorScatterRadius",
                HelodCasSupportUtility.MinorScatterRadius);
            Scribe_Values.Look(ref mountainRoofCount, "mountainRoofCount", 0);
            Scribe_Values.Look(ref guidanceMode, "guidanceMode", HelodCasGuidanceMode.TalkOn);
            Scribe_Values.Look(ref routeLength, "routeLength", 0f);
            Scribe_References.Look(ref targetPawn, "targetPawn");
            Scribe_References.Look(ref laserDesignator, "laserDesignator");
            Scribe_Values.Look(ref attackKind, "attackKind", HelodCasAttackKind.Bombing);
            Scribe_Values.Look(ref aircraftKind, "aircraftKind",
                HelodCasAircraftKind.P47);
            Scribe_Collections.Look(ref designatedTargets, "designatedTargets",
                LookMode.Value);
            Scribe_Collections.Look(ref designatedTargetThings,
                "designatedTargetThings", LookMode.Reference);
            Scribe_Values.Look(ref munitionCount, "munitionCount", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                designatedTargets = designatedTargets ?? new List<IntVec3>();
                designatedTargetThings = designatedTargetThings ?? new List<Thing>();
            }
        }
    }

    public sealed class HelodCasStrike : IExposable
    {
        private HelodCasAttackPlan plan;
        private Pawn caller;
        private HelodForwardBase forwardBase;
        private Thing_M8FlareTarget flareTarget;
        private int queuedTick;
        private int nextGuidanceAttemptTick;
        private int guidanceAttempts;
        private int goAroundCount;
        private float lastGuidanceChance;
        private float lastGuidanceRoll;
        private HelodCasRunState runState;
        private HelodCasAircraftPhase aircraftPhase;
        private int currentAircraftIndex;
        private int aircraftCount = HelodCasSupportUtility.AircraftCount;
        private int aircraftEntryTick;
        private int phaseStartTick;
        private int phaseEndTick;
        private int bombReleaseTick;
        private int cancellationLockTick;
        private int nextAircraftEntryTick;
        private bool bombPairReleased;
        private int goAroundStartTick;
        private int goAroundExitTick;
        private int goAroundTurnSign = 1;
        private bool aborting;
        private bool loadRetained;
        private Vector3 abortStartPosition;
        private Vector2 abortStartDirection;
        private int abortTurnSign = 1;
        private float abortSignedAngle;
        private int abortTurnTicks;
        private Vector2 abortExitDirection;
        private Vector3 recoveryStartPosition;
        private float recoveryInitialSpeed;
        private float recoveryStartScale = 0.92f;
        private float nextStrafeBurstTick;
        private float a10CStrafeRoundAccumulator;
        private int pendingStrafeRounds;
        private int a10CStrafeRoundsQueued;
        private int a10CStrafeSequenceIndex;
        private Vector3 strafeExitStartPosition;
        private Vector2 strafeExitStartDirection;
        private Vector2 strafeExitDirection;
        private float strafeExitSignedAngle;
        private int strafeExitTurnTicks;
        private float strafeExitStartScale = HelodCasSupportUtility.StrafeMinimumScale;
        private IntVec3 engagementCenter = IntVec3.Invalid;
        private bool preCleared;
        private int passNumber = 1;

        public HelodCasAttackPlan Plan => plan;
        public Thing_M8FlareTarget FlareTarget => flareTarget;
        public bool Aborting => aborting;
        public bool PreCleared => preCleared;
        public int PassNumber => passNumber;
        public Pawn Caller => caller;
        public HelodForwardBase ForwardBase => forwardBase;
        public HelodCasRunState RunState => runState;
        public HelodCasAircraftPhase AircraftPhase => aircraftPhase;
        public int CurrentAircraftIndex => currentAircraftIndex;
        private float Speed => HelodCasSupportUtility.AttackSpeed(plan.AircraftKind);
        private bool Helicopter => HelodCasSupportUtility.IsHelicopter(plan.AircraftKind);
        // A large helicopter flies on until it is wholly off the map.
        private float ExitMargin => Helicopter ? HelodCasSupportUtility.HelicopterExitMargin : 0f;

        /// <summary>Missiles of this attack that have not left the aircraft; a salvo leaves one by one.</summary>
        public int UnreleasedMunitions(int now)
        {
            int count = plan.MunitionCount;
            if (!bombPairReleased || loadRetained)
            {
                return count;
            }
            int interval = Mathf.Max(1, HelodCasSupportUtility.MunitionReleaseInterval(plan.AttackKind));
            return Mathf.Clamp(count - 1 - (now - bombReleaseTick) / interval, 0, count);
        }
        public int AircraftCount => aircraftCount;
        public int RecallableBombingAircraftCount => plan?.AttackKind
            == HelodCasAttackKind.Bombing && bombPairReleased
            ? Mathf.Max(0, aircraftCount - currentAircraftIndex) : 0;
        public int GuidanceAttempts => guidanceAttempts;
        public int GoAroundCount => goAroundCount;
        public float LastGuidanceChance => lastGuidanceChance;
        public float LastGuidanceRoll => lastGuidanceRoll;
        public int PhaseStartTick => phaseStartTick;
        public int PhaseEndTick => phaseEndTick;
        public int BombReleaseTick => bombReleaseTick;
        public int CancellationLockTick => cancellationLockTick;
        // The caller holds still to talk the pilot on. Follow-up passes need no
        // talk-on, except that a laser has to stay on the spot.
        public bool RequiresStationaryGuidance => !aborting
            && aircraftPhase != HelodCasAircraftPhase.Complete
            && (!preCleared || plan?.GuidanceMode == HelodCasGuidanceMode.Laser);

        public bool IzlidSkySignalActive(int now)
        {
            if (aborting || runState == HelodCasRunState.Attacking)
            {
                return false;
            }
            int approachStart = runState == HelodCasRunState.Approaching
                ? queuedTick : nextGuidanceAttemptTick
                    - HelodCasSupportUtility.ArrivalDelayTicks;
            return now >= approachStart && now < approachStart
                + HelodCasSupportUtility.IzlidSkySignalTicks;
        }

        public bool IzlidTargetSignalActive(int now)
        {
            if (aborting)
            {
                return false;
            }
            int approachStart = runState == HelodCasRunState.Approaching
                ? queuedTick : nextGuidanceAttemptTick
                    - HelodCasSupportUtility.ArrivalDelayTicks;
            int targetStart = approachStart
                    + HelodCasSupportUtility.IzlidSkySignalTicks
                    + HelodCasSupportUtility.IzlidSignalPauseTicks;
            return now >= targetStart && now < targetStart
                + HelodCasSupportUtility.IzlidTargetSignalTicks;
        }

        public int IzlidTargetSignalStartTick => nextGuidanceAttemptTick
            - (HelodCasSupportUtility.ArrivalDelayTicks
                - HelodCasSupportUtility.IzlidSkySignalTicks
                - HelodCasSupportUtility.IzlidSignalPauseTicks);

        public HelodCasStrike()
        {
        }

        public HelodCasStrike(HelodCasAttackPlan plan, Pawn caller,
            HelodForwardBase forwardBase, Thing_M8FlareTarget flareTarget,
            int queuedTick, int firstGuidanceTick, int aircraftCount)
        {
            this.plan = plan;
            this.caller = caller;
            this.forwardBase = forwardBase;
            this.flareTarget = flareTarget;
            this.queuedTick = queuedTick;
            this.aircraftCount = Mathf.Max(1, aircraftCount);
            nextGuidanceAttemptTick = firstGuidanceTick;
            runState = HelodCasRunState.Approaching;
            aircraftPhase = HelodCasAircraftPhase.NotStarted;
            engagementCenter = plan?.TargetCell ?? IntVec3.Invalid;
        }

        // Carries the engagement zone of a finished pass over to the next one.
        public void ContinueEngagement(HelodCasStrike previous)
        {
            preCleared = true;
            passNumber = previous.passNumber + 1;
            engagementCenter = previous.engagementCenter.IsValid
                ? previous.engagementCenter : previous.plan.TargetCell;
            guidanceAttempts = previous.guidanceAttempts;
        }

        public void BeginClearedRun(int now)
        {
            runState = HelodCasRunState.Attacking;
            BeginAircraft(1, now);
        }

        // Where the caller guided the flight: the flare or laser spot while it is
        // there, otherwise the cell the first pass was talked onto.
        public IntVec3 EngagementCenter(Map map)
        {
            if (plan.GuidanceMode == HelodCasGuidanceMode.Flare && flareTarget != null
                && flareTarget.IsActiveFlare && flareTarget.Map == map)
            {
                return flareTarget.Position;
            }
            if (HelodCasSupportUtility.TryGetLaserGuidance(plan, map, out LaserSpot spot))
            {
                return spot.Cell;
            }
            return engagementCenter.IsValid ? engagementCenter : plan.TargetCell;
        }

        // The aim point for unguided ordnance: the densest enemy cluster near the
        // guided target. Invalid keeps the designated cell (laser spot, a building
        // or pawn the plan was aimed at, or no enemies around).
        public IntVec3 ResolveAreaAim(Map map)
        {
            if (plan.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                return IntVec3.Invalid;
            }
            if (!HelodCasSupportUtility.UsesAreaFire(plan.AttackKind))
            {
                Thing designated = plan.DesignatedTargetThing(0);
                if (designated != null && designated.Spawned && designated.Map == map)
                {
                    return IntVec3.Invalid;
                }
            }
            HelodCasSupportUtility.MunitionDamage(plan.AttackKind, out float radius, out _, out _);
            return HelodCasEngagementTargeting.BestAreaAim(map, EngagementCenter(map),
                HelodCasEngagementTargeting.EngagementRadius, radius, out _, out _);
        }

        // Guided missiles of one salvo go to different enemies near the target;
        // laser-guided ones stay on the spot.
        public Thing GuidedTargetFor(Map map, int munitionIndex)
        {
            if (plan.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                return plan.DesignatedTargetThing(munitionIndex);
            }
            return HelodCasEngagementTargeting.GuidedTarget(map, EngagementCenter(map),
                    plan.DesignatedTargetThing(0), munitionIndex)
                ?? plan.DesignatedTargetThing(munitionIndex);
        }

        public bool GuidanceValid(Map map)
        {
            if (aborting)
            {
                return true;
            }
            if (plan == null)
            {
                return false;
            }
            if (caller == null || !caller.Spawned || caller.Map != map
                || caller.Dead || caller.Downed)
            {
                return false;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.TalkOn)
            {
                return true;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.Flare)
            {
                return flareTarget != null && flareTarget.IsActiveFlare && flareTarget.Map == map;
            }
            if (plan.GuidanceMode == HelodCasGuidanceMode.Laser)
            {
                return HelodCasSupportUtility.TryGetLaserGuidance(plan, map, out _);
            }
            return false;
        }

        public bool NeedsGuidanceAttempt(int now)
        {
            return runState != HelodCasRunState.Attacking
                && now >= nextGuidanceAttemptTick;
        }

        public int TicksUntilGuidanceAttempt(int now)
        {
            return Mathf.Max(0, nextGuidanceAttemptTick - now);
        }

        public float CurrentGuidanceChance(Map map)
        {
            return HelodCasSupportUtility.GuidanceSuccessChance(plan, caller, map,
                goAroundCount);
        }

        public bool TryGuidance(Map map)
        {
            lastGuidanceChance = CurrentGuidanceChance(map);
            lastGuidanceRoll = Rand.Value;
            guidanceAttempts++;
            if (lastGuidanceRoll <= lastGuidanceChance)
            {
                runState = HelodCasRunState.Attacking;
                BeginAircraft(1, Find.TickManager.TicksGame);
                return true;
            }

            runState = HelodCasRunState.GoAround;
            aircraftPhase = HelodCasAircraftPhase.NotStarted;
            goAroundCount++;
            goAroundStartTick = Find.TickManager.TicksGame;
            goAroundExitTick = goAroundStartTick + HelodCasSupportUtility.GoAroundExitTicks;
            goAroundTurnSign = Rand.Bool ? 1 : -1;
            int minimumGoAroundTicks = plan.AircraftKind == HelodCasAircraftKind.A10C
                ? HelodCasSupportUtility.A10CGoAroundMinimumTicks
                : HelodCasSupportUtility.GoAroundMinimumTicks;
            int maximumGoAroundTicks = plan.AircraftKind == HelodCasAircraftKind.A10C
                ? HelodCasSupportUtility.A10CGoAroundMaximumTicks
                : HelodCasSupportUtility.GoAroundMaximumTicks;
            nextGuidanceAttemptTick = Find.TickManager.TicksGame
                + Rand.RangeInclusive(minimumGoAroundTicks, maximumGoAroundTicks);
            return false;
        }

        public HelodCasAircraftTickEvent TickAircraft(int now, Map map)
        {
            if (runState != HelodCasRunState.Attacking)
            {
                return HelodCasAircraftTickEvent.None;
            }

            if (plan.AircraftKind == HelodCasAircraftKind.A10C
                && plan.AttackKind == HelodCasAttackKind.Strafing
                && a10CStrafeRoundsQueued >= HelodCasSupportUtility.A10CStrafeRoundCount
                && (aircraftPhase == HelodCasAircraftPhase.StrafeApproach
                    || aircraftPhase == HelodCasAircraftPhase.Strafing))
            {
                BeginStrafeExit(now, map, AircraftDrawPosition(now),
                    AircraftDrawScale(now), false);
            }

            if (aircraftPhase == HelodCasAircraftPhase.Entry && now >= phaseEndTick)
            {
                if (plan.AttackKind == HelodCasAttackKind.Strafing)
                {
                    BeginStrafeApproach(now);
                }
                else if (HelodCasSupportUtility.RequiresDive(plan.AircraftKind,
                    plan.AttackKind))
                {
                    BeginDive(now);
                }
                else
                {
                    BeginLevelAttack(now);
                }
            }

            if (aircraftPhase == HelodCasAircraftPhase.Dive)
            {
                if (!bombPairReleased && now >= bombReleaseTick)
                {
                    bombPairReleased = true;
                    return HelodCasAircraftTickEvent.ReleaseBombPair;
                }
                if (now >= phaseEndTick)
                {
                    BeginRecovery(now, plan.TargetCell.ToVector3Shifted().ToNative(),
                        HelodCasSupportUtility.AircraftDiveMinimumSpeed, 0.92f);
                }
            }

            if (aircraftPhase == HelodCasAircraftPhase.LevelAttack)
            {
                if (!bombPairReleased && now >= bombReleaseTick)
                {
                    bombPairReleased = true;
                    return HelodCasAircraftTickEvent.ReleaseBombPair;
                }
                if (now >= phaseEndTick && Helicopter)
                {
                    BeginStrafeExit(now, map, AircraftDrawPosition(now), 1.15f, false);
                }
                else if (now >= phaseEndTick)
                {
                    BeginRecovery(now, plan.TargetCell.ToVector3Shifted().ToNative(),
                        HelodCasSupportUtility.AircraftAttackSpeed, 1.15f);
                }
            }

            if (aircraftPhase == HelodCasAircraftPhase.Recovery && now >= phaseEndTick)
            {
                if (aborting
                    || currentAircraftIndex >= aircraftCount)
                {
                    aircraftPhase = HelodCasAircraftPhase.Complete;
                    return HelodCasAircraftTickEvent.Complete;
                }
                if (now >= nextAircraftEntryTick)
                {
                    BeginAircraft(currentAircraftIndex + 1, now);
                }
            }
            if (aircraftPhase == HelodCasAircraftPhase.AbortTurn && now >= phaseEndTick)
            {
                aircraftPhase = HelodCasAircraftPhase.Complete;
                return HelodCasAircraftTickEvent.Complete;
            }
            if (aircraftPhase == HelodCasAircraftPhase.StrafeApproach
                && now >= phaseEndTick)
            {
                BeginStrafing(now);
            }
            else if (aircraftPhase == HelodCasAircraftPhase.StrafeApproach
                && TryQueueStrafeFire(now))
            {
                return HelodCasAircraftTickEvent.StrafeBurst;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Strafing)
            {
                if (now < phaseEndTick && TryQueueStrafeFire(now))
                {
                    return HelodCasAircraftTickEvent.StrafeBurst;
                }
                if (now >= phaseEndTick)
                {
                    BeginStrafeExit(now, map, AircraftDrawPosition(now),
                        HelodCasSupportUtility.StrafeMinimumScale, false);
                }
            }
            if (aircraftPhase == HelodCasAircraftPhase.StrafeExit
                && now >= phaseEndTick)
            {
                if (aborting
                    || currentAircraftIndex >= aircraftCount)
                {
                    aircraftPhase = HelodCasAircraftPhase.Complete;
                    return HelodCasAircraftTickEvent.Complete;
                }
                if (now >= nextAircraftEntryTick)
                {
                    BeginAircraft(currentAircraftIndex + 1, now);
                }
            }
            return HelodCasAircraftTickEvent.None;
        }

        private void BeginAircraft(int aircraftIndex, int now)
        {
            currentAircraftIndex = aircraftIndex;
            aircraftPhase = HelodCasAircraftPhase.Entry;
            aircraftEntryTick = now;
            phaseStartTick = now;
            float terminalApproachDistance = plan.AttackKind == HelodCasAttackKind.Strafing
                ? HelodCasSupportUtility.StrafeApproachDistanceFor(plan.AircraftKind)
                : HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind);
            float entryDistance = Mathf.Max(0f,
                plan.FlightRouteLength - terminalApproachDistance);
            phaseEndTick = now + Mathf.Max(1,
                Mathf.CeilToInt(entryDistance / Speed));
            nextAircraftEntryTick = now + HelodCasSupportUtility.FollowupEntryIntervalTicks;
            bombPairReleased = false;
            bombReleaseTick = 0;
            cancellationLockTick = 0;
            nextStrafeBurstTick = 0f;
            a10CStrafeRoundAccumulator = 0f;
            pendingStrafeRounds = 0;
            a10CStrafeRoundsQueued = 0;
            a10CStrafeSequenceIndex = 0;
        }

        private void BeginDive(int now)
        {
            aircraftPhase = HelodCasAircraftPhase.Dive;
            phaseStartTick = now;
            float diveDistance = Mathf.Min(plan.RouteLength,
                HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind));
            float averageDiveSpeed = (HelodCasSupportUtility.AircraftAttackSpeed
                + HelodCasSupportUtility.AircraftDiveMinimumSpeed) * 0.5f;
            int diveTicks = Mathf.Max(1,
                Mathf.RoundToInt(diveDistance / averageDiveSpeed));
            phaseEndTick = now + diveTicks;
            float releaseDistance = HelodCasSupportUtility.MunitionReleaseDistance(plan.AircraftKind,
                plan.AttackKind);
            float distanceBeforeRelease = Mathf.Max(0f, diveDistance
                - Mathf.Min(releaseDistance, diveDistance));
            int releaseOffset = 1;
            while (releaseOffset < diveTicks
                && DiveTravelDistance(releaseOffset, diveTicks, diveDistance)
                    < distanceBeforeRelease)
            {
                releaseOffset++;
            }
            bombReleaseTick = now + releaseOffset;
            cancellationLockTick = bombReleaseTick
                - HelodCasSupportUtility.CancellationLockBeforeReleaseTicks;
        }

        private void BeginLevelAttack(int now)
        {
            aircraftPhase = HelodCasAircraftPhase.LevelAttack;
            phaseStartTick = now;
            float attackDistance = Mathf.Min(plan.RouteLength,
                HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind));
            int attackTicks = Mathf.Max(1, Mathf.RoundToInt(attackDistance
                / Speed));
            phaseEndTick = now + attackTicks;
            float releaseDistance = HelodCasSupportUtility.MunitionReleaseDistance(plan.AircraftKind,
                plan.AttackKind);
            float distanceBeforeRelease = Mathf.Max(0f, attackDistance
                - Mathf.Min(releaseDistance, attackDistance));
            bombReleaseTick = now + Mathf.Clamp(Mathf.RoundToInt(
                distanceBeforeRelease / Speed),
                1, attackTicks);
            cancellationLockTick = bombReleaseTick
                - HelodCasSupportUtility.CancellationLockBeforeReleaseTicks;
            if (Helicopter)
            {
                // Breaks away once the salvo is off, short of the target.
                phaseEndTick = bombReleaseTick + HelodCasSupportUtility.HelicopterBreakDelayTicks
                    + (plan.MunitionCount - 1) * HelodCasSupportUtility.MunitionReleaseInterval(plan.AttackKind);
            }
        }

        private void BeginRecovery(int now, Vector3 startPosition, float startSpeed,
            float startScale)
        {
            aircraftPhase = HelodCasAircraftPhase.Recovery;
            phaseStartTick = now;
            phaseEndTick = now + HelodCasSupportUtility.AircraftRecoveryTicks;
            recoveryStartPosition = startPosition;
            recoveryInitialSpeed = startSpeed;
            recoveryStartScale = startScale;
        }

        private void BeginStrafeApproach(int now)
        {
            aircraftPhase = HelodCasAircraftPhase.StrafeApproach;
            phaseStartTick = now;
            float distance = Mathf.Min(plan.FlightRouteLength,
                HelodCasSupportUtility.StrafeApproachDistanceFor(plan.AircraftKind));
            float strafeSpeed = Speed
                * HelodCasSupportUtility.StrafeSpeedFactor;
            float averageSpeed = (Speed
                + strafeSpeed) * 0.5f;
            phaseEndTick = now + Mathf.Max(1,
                Mathf.RoundToInt(distance / averageSpeed));
            nextStrafeBurstTick = now;
        }

        private bool TryQueueStrafeFire(int now)
        {
            if (now < nextStrafeBurstTick || !CanFireStrafeAt(now))
            {
                return false;
            }
            if (plan.AircraftKind == HelodCasAircraftKind.A10C)
            {
                int remainingRounds = HelodCasSupportUtility.A10CStrafeRoundCount
                    - a10CStrafeRoundsQueued;
                if (remainingRounds <= 0)
                {
                    return false;
                }
                nextStrafeBurstTick = now + 1f;
                a10CStrafeRoundAccumulator += HelodCasSupportUtility.A10CRoundsPerTick;
                pendingStrafeRounds = Mathf.Min(remainingRounds,
                    Mathf.FloorToInt(a10CStrafeRoundAccumulator));
                a10CStrafeRoundAccumulator -= pendingStrafeRounds;
                a10CStrafeRoundsQueued += pendingStrafeRounds;
                return pendingStrafeRounds > 0;
            }

            nextStrafeBurstTick += Helicopter ? HelodCasSupportUtility.M134TicksPerBurst
                : HelodCasSupportUtility.StrafeTicksPerBurst;
            pendingStrafeRounds = Helicopter ? HelodCasSupportUtility.M134RoundsPerBurst
                : HelodCasSupportUtility.StrafeRoundsPerBurst;
            return true;
        }

        public int ConsumePendingStrafeRounds()
        {
            int rounds = pendingStrafeRounds;
            pendingStrafeRounds = 0;
            return rounds;
        }

        public bool NextA10CStrafeRoundIsHighExplosive(out int shotIndex)
        {
            shotIndex = a10CStrafeSequenceIndex;
            bool highExplosive = shotIndex % 5 == 4;
            a10CStrafeSequenceIndex++;
            return highExplosive;
        }

        private void BeginStrafing(int now)
        {
            aircraftPhase = HelodCasAircraftPhase.Strafing;
            phaseStartTick = now;
            float strafeSpeed = Speed
                * HelodCasSupportUtility.StrafeSpeedFactor;
            int strafeTicks = Mathf.Max(1, Mathf.RoundToInt(
                HelodCasSupportUtility.StrafeLength / strafeSpeed));
            if (plan.AircraftKind == HelodCasAircraftKind.A10C)
            {
                int remainingRounds = Mathf.Max(0,
                    HelodCasSupportUtility.A10CStrafeRoundCount
                        - a10CStrafeRoundsQueued);
                int remainingFireTicks = Mathf.CeilToInt(remainingRounds
                    / HelodCasSupportUtility.A10CRoundsPerTick) + 1;
                strafeTicks = Mathf.Max(strafeTicks, remainingFireTicks);
            }
            phaseEndTick = now + strafeTicks;
        }

        private void BeginStrafeExit(int now, Map map, Vector3 startPosition,
            float startScale, bool abortTurn)
        {
            aircraftPhase = HelodCasAircraftPhase.StrafeExit;
            phaseStartTick = now;
            strafeExitStartPosition = startPosition;
            strafeExitStartDirection = plan.ApproachDirection;
            strafeExitStartScale = startScale;
            float turnAngle = (abortTurn
                ? HelodCasSupportUtility.AbortTurnAngleDegrees
                : HelodCasSupportUtility.StrafeExitTurnAngleDegrees)
                * Mathf.Deg2Rad;
            int turnSign = ChooseTurnSign(strafeExitStartPosition,
                strafeExitStartDirection, turnAngle,
                HelodCasSupportUtility.StrafeTurnRadius, map);
            strafeExitSignedAngle = turnAngle * turnSign;
            strafeExitDirection = RotateDirection(strafeExitStartDirection,
                strafeExitSignedAngle);
            float strafeSpeed = Speed
                * HelodCasSupportUtility.StrafeSpeedFactor;
            float averageSpeed = (strafeSpeed
                + Speed) * 0.5f;
            strafeExitTurnTicks = Mathf.Max(1, Mathf.RoundToInt(
                Mathf.Abs(strafeExitSignedAngle)
                    * HelodCasSupportUtility.StrafeTurnRadius / averageSpeed));
            Vector3 turnEnd = StrafeExitTurnPosition(strafeExitTurnTicks);
            float distanceToEdge = DistanceToMapExit(turnEnd, strafeExitDirection, map) + ExitMargin;
            int straightTicks = Mathf.Max(1, Mathf.CeilToInt(distanceToEdge
                / Speed));
            phaseEndTick = now + strafeExitTurnTicks + straightTicks;
        }

        private static float TransitionTravelDistance(float elapsed, float duration,
            float totalDistance, float startSpeed, float endSpeed)
        {
            duration = Mathf.Max(1f, duration);
            float clampedElapsed = Mathf.Clamp(elapsed, 0f, duration);
            float progress = clampedElapsed / duration;
            float unscaledDistance = startSpeed * clampedElapsed
                + (endSpeed - startSpeed) * duration * SmoothStepIntegral(progress);
            float unscaledTotal = (startSpeed + endSpeed) * 0.5f * duration;
            return totalDistance * unscaledDistance / unscaledTotal;
        }

        private static float SmoothStepIntegral(float progress)
        {
            progress = Mathf.Clamp01(progress);
            return progress * progress * progress * (1f - 0.5f * progress);
        }

        private static float DiveTravelDistance(float elapsed, float duration,
            float totalDistance)
        {
            duration = Mathf.Max(1f, duration);
            float clampedElapsed = Mathf.Clamp(elapsed, 0f, duration);
            float progress = clampedElapsed / duration;
            float unscaledDistance = HelodCasSupportUtility.AircraftAttackSpeed
                    * clampedElapsed
                + (HelodCasSupportUtility.AircraftDiveMinimumSpeed
                    - HelodCasSupportUtility.AircraftAttackSpeed)
                    * duration * SmoothStepIntegral(progress);
            float unscaledTotal = (HelodCasSupportUtility.AircraftAttackSpeed
                + HelodCasSupportUtility.AircraftDiveMinimumSpeed) * 0.5f * duration;
            return totalDistance * unscaledDistance / unscaledTotal;
        }

        private static float DiveSpeed(float elapsed, float duration,
            float totalDistance)
        {
            duration = Mathf.Max(1f, duration);
            float progress = Mathf.Clamp01(elapsed / duration);
            float smoothProgress = progress * progress * (3f - 2f * progress);
            float unscaledSpeed = Mathf.Lerp(
                HelodCasSupportUtility.AircraftAttackSpeed,
                HelodCasSupportUtility.AircraftDiveMinimumSpeed, smoothProgress);
            float unscaledTotal = (HelodCasSupportUtility.AircraftAttackSpeed
                + HelodCasSupportUtility.AircraftDiveMinimumSpeed) * 0.5f * duration;
            return unscaledSpeed * totalDistance / unscaledTotal * duration;
        }

        public bool BeginAbort(int now, Map map)
        {
            if (runState != HelodCasRunState.Attacking
                || aircraftPhase == HelodCasAircraftPhase.NotStarted)
            {
                return false;
            }

            aborting = true;
            loadRetained = !bombPairReleased;
            nextAircraftEntryTick = int.MaxValue;
            if (aircraftPhase == HelodCasAircraftPhase.Entry
                || aircraftPhase == HelodCasAircraftPhase.StrafeApproach)
            {
                abortStartPosition = AircraftDrawPosition(now);
                abortStartDirection = AircraftDrawDirection(now);
                float turnAngle = HelodCasSupportUtility.AbortTurnAngleDegrees
                    * Mathf.Deg2Rad;
                abortTurnSign = ChooseTurnSign(abortStartPosition,
                    abortStartDirection, turnAngle,
                    HelodCasSupportUtility.AbortTurnRadius, map);
                abortSignedAngle = turnAngle * abortTurnSign;
                abortExitDirection = RotateDirection(abortStartDirection,
                    abortSignedAngle);
                abortTurnTicks = Mathf.Max(1, Mathf.RoundToInt(turnAngle
                    * HelodCasSupportUtility.AbortTurnRadius
                    / Speed));
                aircraftPhase = HelodCasAircraftPhase.AbortTurn;
                phaseStartTick = now;
                Vector3 turnEnd = TurnArcPosition(abortStartPosition,
                    abortStartDirection, abortSignedAngle,
                    HelodCasSupportUtility.AbortTurnRadius);
                int exitTicks = Mathf.Max(1, Mathf.CeilToInt(
                    (DistanceToMapExit(turnEnd, abortExitDirection, map) + ExitMargin)
                    / Speed));
                phaseEndTick = now + abortTurnTicks + exitTicks;
                return true;
            }
            if (aircraftPhase == HelodCasAircraftPhase.LevelAttack)
            {
                Vector3 startPosition = AircraftDrawPosition(now);
                bombPairReleased = true;
                if (Helicopter)
                {
                    BeginStrafeExit(now, map, startPosition, 1.15f, true);
                    return true;
                }
                BeginRecovery(now, startPosition,
                    HelodCasSupportUtility.AircraftAttackSpeed, 1.15f);
                return true;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Dive)
            {
                Vector3 startPosition = AircraftDrawPosition(now);
                float startScale = AircraftDrawScale(now);
                float diveDistance = Mathf.Min(plan.RouteLength,
                    HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind));
                float startSpeed = DiveSpeed(now - phaseStartTick,
                    phaseEndTick - phaseStartTick, diveDistance);
                bombPairReleased = true;
                BeginRecovery(now, startPosition, startSpeed, startScale);
                return true;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Strafing)
            {
                Vector3 startPosition = AircraftDrawPosition(now);
                float startScale = AircraftDrawScale(now);
                BeginStrafeExit(now, map, startPosition, startScale, true);
                return true;
            }
            return aircraftPhase == HelodCasAircraftPhase.Recovery
                || aircraftPhase == HelodCasAircraftPhase.AbortTurn
                || aircraftPhase == HelodCasAircraftPhase.StrafeExit;
        }

        public bool CanCancel(int now, out string rejection)
        {
            rejection = null;
            if (aborting)
            {
                rejection = "HD_CAS_Cancel_NoActive".Translate().ToString();
                return false;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Complete)
            {
                rejection = "HD_CAS_Cancel_NoActive".Translate().ToString();
                return false;
            }
            if ((aircraftPhase == HelodCasAircraftPhase.Dive
                || aircraftPhase == HelodCasAircraftPhase.LevelAttack)
                && now >= cancellationLockTick)
            {
                rejection = "HD_CAS_Cancel_Locked".Translate().ToString();
                return false;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Recovery
                && currentAircraftIndex >= aircraftCount)
            {
                rejection = "HD_CAS_Cancel_NoFollowup".Translate().ToString();
                return false;
            }
            return true;
        }

        public IntVec3 NextImpactCell(Map map, int munitionIndex, IntVec3 centerOverride)
        {
            Vector2 direction = plan.ApproachDirection;
            Vector2 lateral = new Vector2(-direction.Y, direction.X);
            float angle = Rand.Range(0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(Rand.Value);
            float along = Mathf.Cos(angle) * plan.MajorScatterRadius * radius;
            float across = Mathf.Sin(angle) * plan.MinorScatterRadius * radius;
            if (HelodCasSupportUtility.IsGuidedMissile(plan.AttackKind))
            {
                along = 0f;
                across = 0f;
            }
            else if (plan.AttackKind == HelodCasAttackKind.GBU54
                && HelodCasSupportUtility.TryGetLaserGuidance(plan, map, out LaserSpot laserSpot)
                && laserSpot.Props.adjustsGbu54Scatter)
            {
                along *= HelodCasSupportUtility.GBU54LaserScatterMultiplier;
                across *= HelodCasSupportUtility.GBU54LaserScatterMultiplier;
            }
            IntVec3 center = centerOverride.IsValid ? centerOverride
                : HelodCasSupportUtility.UsesSequentialTargets(
                plan.AttackKind)
                ? plan.DesignatedTargetCell(munitionIndex, map)
                : plan.GuidanceMode == HelodCasGuidanceMode.Flare
                && flareTarget?.IsActiveFlare == true
                ? flareTarget.Position : plan.CurrentAimCell(map);
            if (plan.AttackKind == HelodCasAttackKind.Hydra70)
            {
                int count = plan.MunitionCount;
                float lineProgress = count <= 1 ? 0.5f
                    : (munitionIndex + 0.5f) / count;
                float lineOffset = Mathf.Lerp(-HelodCasSupportUtility.StrafeLength * 0.5f,
                    HelodCasSupportUtility.StrafeLength * 0.5f, lineProgress);
                center = new IntVec3(
                    Mathf.RoundToInt(center.x + direction.X * lineOffset), 0,
                    Mathf.RoundToInt(center.z + direction.Y * lineOffset));
                along = Rand.Range(-1.25f, 1.25f);
                across = Rand.Range(-HelodCasSupportUtility.StrafeWidth * 0.5f,
                    HelodCasSupportUtility.StrafeWidth * 0.5f);
            }
            IntVec3 cell = new IntVec3(
                Mathf.RoundToInt(center.x + direction.X * along + lateral.X * across),
                0,
                Mathf.RoundToInt(center.z + direction.Y * along + lateral.Y * across));
            return new IntVec3(Mathf.Clamp(cell.x, 0, map.Size.x - 1), 0,
                Mathf.Clamp(cell.z, 0, map.Size.z - 1));
        }

        public float StrafeAimDistance(int now)
        {
            Vector3 aircraft = AircraftDrawPosition(now);
            Vector3 start = plan.StrafeStartPosition;
            Vector2 direction = plan.ApproachDirection;
            float aircraftDistance = (aircraft.X - start.X) * direction.X
                + (aircraft.Z - start.Z) * direction.Y;
            float leadDistance = HelodCasSupportUtility.StrafeBulletLeadDistanceFor(
                plan.AircraftKind);
            return Mathf.Clamp(aircraftDistance
                + leadDistance,
                0f, HelodCasSupportUtility.StrafeLength);
        }

        private bool CanFireStrafeAt(int now)
        {
            if (aircraftPhase != HelodCasAircraftPhase.StrafeApproach
                && aircraftPhase != HelodCasAircraftPhase.Strafing)
            {
                return false;
            }
            if (plan.AircraftKind == HelodCasAircraftKind.A10C)
            {
                return a10CStrafeRoundsQueued
                    < HelodCasSupportUtility.A10CStrafeRoundCount;
            }
            Vector3 aircraft = AircraftDrawPosition(now);
            Vector3 start = plan.StrafeStartPosition;
            Vector2 direction = plan.ApproachDirection;
            float aircraftDistance = (aircraft.X - start.X) * direction.X
                + (aircraft.Z - start.Z) * direction.Y;
            float leadDistance = HelodCasSupportUtility.StrafeBulletLeadDistanceFor(
                plan.AircraftKind);
            return aircraftDistance >= -leadDistance
                && aircraftDistance <= HelodCasSupportUtility.StrafeLength
                    - leadDistance;
        }

        public Vector3 AircraftDrawPosition(int now)
        {
            Vector3 entry = plan.EntryCell.ToVector3Shifted().ToNative();
            Vector3 target = plan.TargetCell.ToVector3Shifted().ToNative();
            Vector2 direction = plan.ApproachDirection;
            if (runState == HelodCasRunState.GoAround)
            {
                int retryApproachStart = nextGuidanceAttemptTick
                    - HelodCasSupportUtility.ArrivalDelayTicks;
                if (now >= retryApproachStart)
                {
                    return InboundToEntryPosition(entry, direction,
                        retryApproachStart, nextGuidanceAttemptTick, now);
                }
                return GoAroundPosition(entry, direction, now);
            }
            if (runState != HelodCasRunState.Attacking
                || aircraftPhase == HelodCasAircraftPhase.NotStarted)
            {
                return InboundToEntryPosition(entry, direction, queuedTick,
                    nextGuidanceAttemptTick, now);
            }
            if (aircraftPhase == HelodCasAircraftPhase.Entry)
            {
                float terminalApproachDistance = plan.AttackKind
                    == HelodCasAttackKind.Strafing
                    ? HelodCasSupportUtility.StrafeApproachDistanceFor(
                        plan.AircraftKind)
                    : HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind);
                float entryDistance = Mathf.Max(0f,
                    plan.FlightRouteLength - terminalApproachDistance);
                float runDistance = Mathf.Min(entryDistance,
                    Mathf.Max(0, now - aircraftEntryTick)
                    * Speed);
                return entry + new Vector3(direction.X, 0f, direction.Y) * runDistance;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Dive)
            {
                float diveDistance = Mathf.Min(plan.RouteLength,
                    HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind));
                Vector3 diveStart = target
                    - new Vector3(direction.X, 0f, direction.Y) * diveDistance;
                float runDistance = DiveTravelDistance(now - phaseStartTick,
                    phaseEndTick - phaseStartTick, diveDistance);
                return diveStart
                    + new Vector3(direction.X, 0f, direction.Y) * runDistance;
            }
            if (aircraftPhase == HelodCasAircraftPhase.LevelAttack)
            {
                float attackDistance = Mathf.Min(plan.RouteLength,
                    HelodCasSupportUtility.AttackApproachDistance(plan.AircraftKind,
                        plan.AttackKind));
                Vector3 attackStart = target
                    - new Vector3(direction.X, 0f, direction.Y) * attackDistance;
                if (Helicopter)
                {
                    return attackStart + new Vector3(direction.X, 0f, direction.Y)
                        * (Mathf.Max(0, now - phaseStartTick) * Speed);
                }
                float progress = Mathf.InverseLerp(phaseStartTick, phaseEndTick, now);
                return attackStart + new Vector3(direction.X, 0f, direction.Y)
                    * (attackDistance * progress);
            }
            if (aircraftPhase == HelodCasAircraftPhase.AbortTurn)
            {
                return AbortTurnPosition(now);
            }
            if (aircraftPhase == HelodCasAircraftPhase.StrafeApproach)
            {
                Vector3 strafeStart = plan.StrafeStartPosition;
                float approachDistance = Mathf.Min(plan.FlightRouteLength,
                    HelodCasSupportUtility.StrafeApproachDistanceFor(
                        plan.AircraftKind));
                Vector3 approachStart = strafeStart
                    - new Vector3(direction.X, 0f, direction.Y) * approachDistance;
                float runDistance = TransitionTravelDistance(now - phaseStartTick,
                    phaseEndTick - phaseStartTick, approachDistance,
                    Speed,
                    Speed
                        * HelodCasSupportUtility.StrafeSpeedFactor);
                return approachStart
                    + new Vector3(direction.X, 0f, direction.Y) * runDistance;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Strafing)
            {
                float progress = Mathf.InverseLerp(phaseStartTick, phaseEndTick, now);
                return plan.StrafeStartPosition
                    + new Vector3(direction.X, 0f, direction.Y)
                    * (HelodCasSupportUtility.StrafeLength * progress);
            }
            if (aircraftPhase == HelodCasAircraftPhase.StrafeExit)
            {
                int strafeExitElapsed = Mathf.Max(0, now - phaseStartTick);
                if (strafeExitElapsed <= strafeExitTurnTicks)
                {
                    return StrafeExitTurnPosition(strafeExitElapsed);
                }
                Vector3 turnEnd = StrafeExitTurnPosition(strafeExitTurnTicks);
                return turnEnd + new Vector3(strafeExitDirection.X, 0f,
                    strafeExitDirection.Y) * (strafeExitElapsed - strafeExitTurnTicks)
                    * Speed;
            }
            float elapsed = Mathf.Max(0f, now - phaseStartTick);
            float accelerationTicks = HelodCasSupportUtility.AircraftRecoveryTicks;
            float acceleratedTime = Mathf.Min(elapsed, accelerationTicks);
            float accelerationProgress = acceleratedTime / accelerationTicks;
            float smoothStepIntegral = SmoothStepIntegral(accelerationProgress);
            float recoveryDistance = recoveryInitialSpeed
                    * acceleratedTime
                + (HelodCasSupportUtility.AircraftRecoverySpeed
                    - recoveryInitialSpeed)
                    * accelerationTicks * smoothStepIntegral;
            if (elapsed > accelerationTicks)
            {
                recoveryDistance += (elapsed - accelerationTicks)
                    * HelodCasSupportUtility.AircraftRecoverySpeed;
            }
            return recoveryStartPosition
                + new Vector3(direction.X, 0f, direction.Y) * recoveryDistance;
        }

        public bool ShouldDrawAircraft(int now)
        {
            if (runState == HelodCasRunState.Attacking)
            {
                return aircraftPhase != HelodCasAircraftPhase.Complete;
            }
            if (runState == HelodCasRunState.Approaching)
            {
                return true;
            }
            if (runState == HelodCasRunState.GoAround)
            {
                return now <= goAroundExitTick || now >= nextGuidanceAttemptTick
                    - HelodCasSupportUtility.ArrivalDelayTicks;
            }
            return false;
        }

        public Vector2 AircraftDrawDirection(int now)
        {
            Vector3 current = AircraftDrawPosition(now);
            Vector3 next = AircraftDrawPosition(now + 1);
            Vector3 delta = next - current;
            Vector2 direction = new Vector2(delta.X, delta.Z);
            return direction.LengthSquared() > 0.0001f
                ? direction.normalized : plan.ApproachDirection;
        }

        private Vector3 InboundToEntryPosition(Vector3 entry, Vector2 direction,
            int startTick, int endTick, int now)
        {
            int duration = Mathf.Max(1, endTick - startTick);
            Vector3 outside = entry - new Vector3(direction.X, 0f, direction.Y)
                * (Speed * duration);
            float progress = Mathf.InverseLerp(startTick, endTick, now);
            return SpatialMath.Interpolate(outside, entry, progress);
        }

        private Vector3 GoAroundPosition(Vector3 entry, Vector2 direction, int now)
        {
            Vector2 lateral = new Vector2(-direction.Y, direction.X);
            int elapsed = Mathf.Max(0, now - goAroundStartTick);
            float turnProgress = Mathf.Clamp01(elapsed
                / (float)HelodCasSupportUtility.GoAroundTurnTicks);
            float angle = turnProgress * Mathf.PI * goAroundTurnSign;
            Vector2 initialRadius = -lateral * goAroundTurnSign
                * HelodCasSupportUtility.GoAroundTurnRadius;
            Vector2 rotatedRadius = new Vector2(
                initialRadius.X * Mathf.Cos(angle) - initialRadius.Y * Mathf.Sin(angle),
                initialRadius.X * Mathf.Sin(angle) + initialRadius.Y * Mathf.Cos(angle));
            Vector2 turnCenter = new Vector2(entry.X, entry.Z)
                + lateral * goAroundTurnSign * HelodCasSupportUtility.GoAroundTurnRadius;
            Vector3 turnPosition = new Vector3(turnCenter.X + rotatedRadius.X,
                0f, turnCenter.Y + rotatedRadius.Y);
            if (elapsed <= HelodCasSupportUtility.GoAroundTurnTicks)
            {
                return turnPosition;
            }
            float exitElapsed = elapsed - HelodCasSupportUtility.GoAroundTurnTicks;
            return turnPosition - new Vector3(direction.X, 0f, direction.Y)
                * exitElapsed * HelodCasSupportUtility.GoAroundExitSpeed;
        }

        private Vector3 AbortTurnPosition(int now)
        {
            Vector2 direction = abortStartDirection.LengthSquared() > 0.0001f
                ? abortStartDirection.normalized : plan.ApproachDirection;
            int elapsed = Mathf.Max(0, now - phaseStartTick);
            float turnProgress = Mathf.Clamp01(elapsed
                / (float)Mathf.Max(1, abortTurnTicks));
            Vector3 turnPosition = TurnArcPosition(abortStartPosition, direction,
                abortSignedAngle * turnProgress,
                HelodCasSupportUtility.AbortTurnRadius);
            if (elapsed <= abortTurnTicks)
            {
                return turnPosition;
            }
            float exitElapsed = elapsed - abortTurnTicks;
            return turnPosition + new Vector3(abortExitDirection.X, 0f,
                abortExitDirection.Y)
                * exitElapsed * Speed;
        }

        private Vector3 StrafeExitTurnPosition(float elapsed)
        {
            float turnTicks = Mathf.Max(1f, strafeExitTurnTicks);
            float strafeSpeed = Speed
                * HelodCasSupportUtility.StrafeSpeedFactor;
            float turnDistance = Mathf.Abs(strafeExitSignedAngle)
                * HelodCasSupportUtility.StrafeTurnRadius;
            float travelled = TransitionTravelDistance(elapsed, turnTicks,
                turnDistance, strafeSpeed, Speed);
            float angleProgress = turnDistance > 0.001f
                ? travelled / turnDistance : 1f;
            float angle = strafeExitSignedAngle * angleProgress;
            return TurnArcPosition(strafeExitStartPosition, strafeExitStartDirection,
                angle, HelodCasSupportUtility.StrafeTurnRadius);
        }

        private static float DistanceToMapExit(Vector3 start, Vector2 direction, Map map)
        {
            direction = direction.normalized;
            float xDistance = float.PositiveInfinity;
            float zDistance = float.PositiveInfinity;
            if (direction.X < -0.0001f)
            {
                xDistance = (-1f - start.X) / direction.X;
            }
            else if (direction.X > 0.0001f)
            {
                xDistance = (map.Size.x + 1f - start.X) / direction.X;
            }
            if (direction.Y < -0.0001f)
            {
                zDistance = (-1f - start.Z) / direction.Y;
            }
            else if (direction.Y > 0.0001f)
            {
                zDistance = (map.Size.z + 1f - start.Z) / direction.Y;
            }
            return Mathf.Max(0f, Mathf.Min(xDistance, zDistance));
        }

        private static int ChooseTurnSign(Vector3 start, Vector2 direction,
            float turnAngle, float radius, Map map)
        {
            Vector3 leftEnd = TurnArcPosition(start, direction, turnAngle, radius);
            Vector2 leftDirection = RotateDirection(direction, turnAngle);
            float leftExitDistance = DistanceToMapExit(leftEnd, leftDirection, map);
            Vector3 rightEnd = TurnArcPosition(start, direction, -turnAngle, radius);
            Vector2 rightDirection = RotateDirection(direction, -turnAngle);
            float rightExitDistance = DistanceToMapExit(rightEnd, rightDirection, map);
            return leftExitDistance <= rightExitDistance ? 1 : -1;
        }

        private static Vector2 RotateDirection(Vector2 direction, float angle)
        {
            return new Vector2(
                direction.X * Mathf.Cos(angle) - direction.Y * Mathf.Sin(angle),
                direction.X * Mathf.Sin(angle) + direction.Y * Mathf.Cos(angle))
                .normalized;
        }

        private static Vector3 TurnArcPosition(Vector3 start, Vector2 direction,
            float signedAngle, float radius)
        {
            float sign = signedAngle >= 0f ? 1f : -1f;
            Vector2 lateral = new Vector2(-direction.Y, direction.X);
            Vector2 radiusVector = -lateral * sign * radius;
            Vector2 center = new Vector2(start.X, start.Z) - radiusVector;
            Vector2 rotatedRadius = RotateDirection(radiusVector, signedAngle) * radius;
            return new Vector3(center.X + rotatedRadius.X, start.Y,
                center.Y + rotatedRadius.Y);
        }

        // The engine's SmoothStep takes two edges and x and answers 0 to 1, not a value between the first two.
        private static float SmoothScale(float from, float to, float progress)
        {
            return Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, progress));
        }

        public float AircraftDrawScale(int now)
        {
            if (runState != HelodCasRunState.Attacking)
            {
                return 1.15f;
            }
            if (aircraftPhase == HelodCasAircraftPhase.Dive)
            {
                float progress = Mathf.InverseLerp(phaseStartTick, phaseEndTick, now);
                return SmoothScale(1.15f, 0.92f, progress);
            }
            if (aircraftPhase == HelodCasAircraftPhase.Recovery)
            {
                float progress = Mathf.InverseLerp(phaseStartTick, phaseEndTick, now);
                return SmoothScale(recoveryStartScale, 1.15f, progress);
            }
            if (aircraftPhase == HelodCasAircraftPhase.Strafing)
            {
                float progress = Mathf.InverseLerp(phaseStartTick, phaseEndTick, now);
                return SmoothScale(1.15f, HelodCasSupportUtility.StrafeMinimumScale, progress);
            }
            if (aircraftPhase == HelodCasAircraftPhase.StrafeExit)
            {
                float progress = Mathf.InverseLerp(phaseStartTick,
                    phaseStartTick + Mathf.Max(1, strafeExitTurnTicks), now);
                return SmoothScale(strafeExitStartScale, 1.15f, progress);
            }
            return 1.15f;
        }

        public void ExposeData()
        {
            Scribe_Deep.Look(ref plan, "attackPlan");
            Scribe_References.Look(ref caller, "caller");
            Scribe_References.Look(ref forwardBase, "forwardBase");
            Scribe_References.Look(ref flareTarget, "flareTarget");
            Scribe_Values.Look(ref queuedTick, "queuedTick", 0);
            Scribe_Values.Look(ref nextGuidanceAttemptTick, "nextGuidanceAttemptTick", 0);
            Scribe_Values.Look(ref guidanceAttempts, "guidanceAttempts", 0);
            Scribe_Values.Look(ref goAroundCount, "goAroundCount", 0);
            Scribe_Values.Look(ref lastGuidanceChance, "lastGuidanceChance", 0f);
            Scribe_Values.Look(ref lastGuidanceRoll, "lastGuidanceRoll", 0f);
            Scribe_Values.Look(ref runState, "runState", HelodCasRunState.Approaching);
            Scribe_Values.Look(ref aircraftPhase, "aircraftPhase", HelodCasAircraftPhase.NotStarted);
            Scribe_Values.Look(ref currentAircraftIndex, "currentAircraftIndex", 0);
            Scribe_Values.Look(ref aircraftCount, "aircraftCount",
                HelodCasSupportUtility.AircraftCount);
            Scribe_Values.Look(ref aircraftEntryTick, "aircraftEntryTick", 0);
            Scribe_Values.Look(ref phaseStartTick, "phaseStartTick", 0);
            Scribe_Values.Look(ref phaseEndTick, "phaseEndTick", 0);
            Scribe_Values.Look(ref bombReleaseTick, "bombReleaseTick", 0);
            Scribe_Values.Look(ref cancellationLockTick, "cancellationLockTick", 0);
            Scribe_Values.Look(ref nextAircraftEntryTick, "nextAircraftEntryTick", 0);
            Scribe_Values.Look(ref bombPairReleased, "bombPairReleased", false);
            Scribe_Values.Look(ref goAroundStartTick, "goAroundStartTick", 0);
            Scribe_Values.Look(ref goAroundExitTick, "goAroundExitTick", 0);
            Scribe_Values.Look(ref goAroundTurnSign, "goAroundTurnSign", 1);
            Scribe_Values.Look(ref aborting, "aborting", false);
            Scribe_Values.Look(ref loadRetained, "loadRetained", false);
            NativeVectorScribe.Look(ref abortStartPosition, "abortStartPosition");
            NativeVectorScribe.Look(ref abortStartDirection, "abortStartDirection");
            Scribe_Values.Look(ref abortTurnSign, "abortTurnSign", 1);
            Scribe_Values.Look(ref abortSignedAngle, "abortSignedAngle", 0f);
            Scribe_Values.Look(ref abortTurnTicks, "abortTurnTicks", 0);
            NativeVectorScribe.Look(ref abortExitDirection, "abortExitDirection");
            NativeVectorScribe.Look(ref recoveryStartPosition, "recoveryStartPosition");
            Scribe_Values.Look(ref recoveryInitialSpeed, "recoveryInitialSpeed", 0f);
            Scribe_Values.Look(ref recoveryStartScale, "recoveryStartScale", 0.92f);
            Scribe_Values.Look(ref nextStrafeBurstTick, "nextStrafeBurstTick", 0f);
            Scribe_Values.Look(ref a10CStrafeRoundAccumulator,
                "a10CStrafeRoundAccumulator", 0f);
            Scribe_Values.Look(ref pendingStrafeRounds, "pendingStrafeRounds", 0);
            Scribe_Values.Look(ref a10CStrafeRoundsQueued,
                "a10CStrafeRoundsQueued", 0);
            Scribe_Values.Look(ref a10CStrafeSequenceIndex,
                "a10CStrafeSequenceIndex", 0);
            NativeVectorScribe.Look(ref strafeExitStartPosition, "strafeExitStartPosition");
            NativeVectorScribe.Look(ref strafeExitStartDirection, "strafeExitStartDirection");
            NativeVectorScribe.Look(ref strafeExitDirection, "strafeExitDirection");
            Scribe_Values.Look(ref strafeExitSignedAngle, "strafeExitSignedAngle", 0f);
            Scribe_Values.Look(ref strafeExitTurnTicks, "strafeExitTurnTicks", 0);
            Scribe_Values.Look(ref strafeExitStartScale, "strafeExitStartScale",
                HelodCasSupportUtility.StrafeMinimumScale);
            Scribe_Values.Look(ref engagementCenter, "engagementCenter", IntVec3.Invalid);
            Scribe_Values.Look(ref preCleared, "preCleared", false);
            Scribe_Values.Look(ref passNumber, "passNumber", 1);
        }
    }
}
