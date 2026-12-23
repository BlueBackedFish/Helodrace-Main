using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// A real cartridge as the procedural report, crack and flash see it. Values are the
    /// published service-load figures from <see cref="referenceBarrelInches"/>.
    /// </summary>
    public sealed class GunCartridgeDef : Def
    {
        /// <summary>5.56mm M855 from a 20-inch barrel (4.02 g at 948 m/s): the energy unit of the synth.</summary>
        public const float ReferenceJoules = 1806f;

        public float boreMm = 5.56f;
        public float muzzleEnergyJoules = ReferenceJoules;
        public float velocityMs = 948f;
        /// <summary>Barrel the velocity and energy were measured from.</summary>
        public float referenceBarrelInches = 20f;
        public float bulletLengthMm = 23f;
        /// <summary>Pellet diameter for shot; 0 = the bore.</summary>
        public float crackDiameterMm;
        public bool blackPowder;

        /// <summary>The synth's cartridge: energy against M855 and velocity carried back to a 20-inch barrel.</summary>
        public GraphCartridge ToGraph() => new GraphCartridge
        {
            boreMm = boreMm,
            energy = muzzleEnergyJoules / ReferenceJoules,
            velocityMs = velocityMs / GraphCartridge.BarrelFactor(referenceBarrelInches),
            bulletLengthMm = bulletLengthMm,
            crackDiameterMm = crackDiameterMm,
            blackPowder = blackPowder,
        };

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (boreMm <= 0f || muzzleEnergyJoules <= 0f || velocityMs <= 0f || bulletLengthMm <= 0f || referenceBarrelInches <= 0f)
                yield return "cartridge needs a positive bore, energy, velocity, bullet length and reference barrel";
        }
    }

    /// <summary>A real muzzle device (flash hider, brake, suppressor) shared by several guns.</summary>
    public sealed class GunMuzzleDeviceDef : Def
    {
        public GraphMuzzleDevice device = new GraphMuzzleDevice();
    }

    /// <summary>When a gun throws its empty case.</summary>
    public enum GunCaseEjection
    {
        /// <summary>At the shot: self-loading actions (semi-automatics, automatics, machine guns).</summary>
        Shot,
        /// <summary>When the shooter works the action after the shot: bolt, lever and pump guns.</summary>
        Operation,
    }

    /// <summary>
    /// Real-world gunfire settings of an ordinary gun or turret gun. A gun with this extension
    /// plays the synthesized report, the supersonic crack and the generated flash and smoke;
    /// its vanilla cast sounds and flash are switched off at startup.
    /// </summary>
    public sealed class ProceduralGunfireExtension : DefModExtension
    {
        public GunCartridgeDef cartridge;
        public float barrelInches;
        /// <summary>Null for a bare muzzle.</summary>
        public GunMuzzleDeviceDef muzzleDevice;
        /// <summary>Cyclic rate; for semi-automatics, the rate the action can cycle at.</summary>
        public float roundsPerMinute = 600f;
        /// <summary>False for manual and externally powered actions: no bolt impacts follow the shot.</summary>
        public bool selfLoading = true;
        /// <summary>Cells from the shooter's (or turret top's) centre to the muzzle; negative = from the graphic.</summary>
        public float muzzleDistance = -1f;
        /// <summary>Mote of the empty case the gun throws; null for a gun without a matching case picture.</summary>
        public ThingDef casingMoteDef;
        public GunCaseEjection ejection = GunCaseEjection.Shot;
        /// <summary>Ticks from the shot to working the action, for <see cref="GunCaseEjection.Operation"/>.</summary>
        public int operationDelayTicks = 24;

        private GraphGunshotSettings gunshot;
        private string gunshotKey;
        private GraphMuzzleSettings muzzle;
        private GraphMuzzleFx.Set muzzleSet;

        private GraphMuzzleDevice Device => muzzleDevice?.device ?? GraphMuzzleDevice.Bare;

        public GraphGunshotSettings Gunshot => gunshot ??= new GraphGunshotSettings
        {
            barrelInches = barrelInches,
            cartridge = cartridge.ToGraph(),
            device = Device,
            gasBalance = selfLoading ? 1f : 0f,
            roundsPerMinute = roundsPerMinute,
        };

        public string GunshotKey => gunshotKey ??= Gunshot.Key;

        public GraphMuzzleSettings Muzzle => muzzle ??= new GraphMuzzleSettings
        {
            barrelInches = barrelInches,
            energy = Gunshot.cartridge.energy,
            device = Device,
            blackPowder = cartridge.blackPowder,
        };

        public GraphMuzzleFx.Set MuzzleSet => muzzleSet ??= GraphMuzzleFx.For(Muzzle);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (cartridge == null) yield return "procedural gunfire needs a cartridge";
            if (casingMoteDef != null && (casingMoteDef.thingClass == null || !typeof(MoteThrown).IsAssignableFrom(casingMoteDef.thingClass)))
                yield return "casingMoteDef must be a MoteThrown";
            if (barrelInches <= 0f) yield return "procedural gunfire needs a barrel length";
            if (selfLoading && roundsPerMinute <= 0f) yield return "a self-loading gun needs a cycle rate";
        }
    }

    /// <summary>One shot of an ordinary gun or turret: report, crack, flash and smoke.</summary>
    [StaticConstructorOnStartup]
    public static class ProceduralGunfire
    {
        public static int Shots { get; private set; }
        public static int DisabledVerbs { get; private set; }

        /// <summary>The procedural report replaces the vanilla cast sounds and flash of every gun that has settings.</summary>
        static ProceduralGunfire()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!def.HasModExtension<ProceduralGunfireExtension>() || def.Verbs == null) continue;
                foreach (VerbProperties verb in def.Verbs)
                {
                    verb.soundCast = null;
                    verb.soundCastTail = null;
                    verb.muzzleFlashScale = 0f;
                    DisabledVerbs++;
                }
            }
        }

        public static void NotifyShot(Verb verb, ProceduralGunfireExtension gunfire)
        {
            Thing caster = verb.caster;
            Map map = caster?.MapHeld;
            if (map == null || !caster.Spawned) return;
            Vector3 origin = caster.DrawPos.ToNative();
            BuildingProperties building = caster.def.building;
            // Any turret building: an integration may draw turrets with its own Building_Turret class.
            bool turret = caster is Building_Turret && building != null;
            if (turret) origin += new Vector3(building.turretTopOffset.x, 0f, building.turretTopOffset.y);
            bool aimed = verb.CurrentTarget.IsValid;
            Vector3 target = aimed ? verb.CurrentTarget.CenterVector3.ToNative() : origin;
            float aimAngle = AngleFlat(target - origin, caster.Rotation.AsAngle);

            Vector3 direction = new Vector3(MathF.Sin(aimAngle * MathF.PI / 180f), 0f, MathF.Cos(aimAngle * MathF.PI / 180f));
            Vector3 muzzle = origin + direction * MuzzleDistance(gunfire, verb.EquipmentSource?.def, building, turret)
                + HelodAimHeight.Offset(caster as Pawn, verb.EquipmentSource, aimAngle);
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.Muzzle(gunfire.MuzzleSet, muzzle, Pose(muzzle, aimAngle));
            GraphGunshotAudio.PlayShot(gunfire.Gunshot, gunfire.GunshotKey, SoundInfo.InMap(new TargetInfo(caster.Position, map)));
            if (aimed) GraphBulletCrack.PlayAlong(gunfire.Gunshot, muzzle, target, map);
            if (gunfire.casingMoteDef != null)
                map.GetComponent<MapComponent_GraphWeaponEffects>()?.ThrowCase(gunfire.casingMoteDef, origin + direction * 0.2f, aimAngle + 90f,
                    gunfire.ejection == GunCaseEjection.Operation ? Math.Max(1, gunfire.operationDelayTicks) : 0);
            (caster as ThingWithComps)?.GetComp<CompFeedStripTurret>()?.NotifyShotFired();
            Shots++;
        }

        /// <summary>
        /// A turret's barrel reaches the edge of its top graphic; a carried gun is drawn 0.4
        /// cells ahead of the pawn and its muzzle sits near the front of its graphic.
        /// </summary>
        private static float MuzzleDistance(ProceduralGunfireExtension gunfire, ThingDef gun, BuildingProperties building, bool turret)
        {
            if (gunfire.muzzleDistance >= 0f) return gunfire.muzzleDistance;
            if (turret) return 0.5f * building.turretTopDrawSize;
            float length = gun?.graphicData != null ? gun.graphicData.drawSize.x : 1f;
            return 0.4f + (gun?.equippedDistanceOffset ?? 0f) + 0.45f * length;
        }

        /// <summary>The vanilla aiming convention: the side view points along the aim, mirrored when aiming west.</summary>
        private static GraphAimPose Pose(Vector3 muzzle, float aimAngle)
        {
            bool flipped = aimAngle > 200f && aimAngle < 340f;
            return new GraphAimPose { origin = muzzle, bodyAngle = aimAngle - (flipped ? 270f : 90f), flipped = flipped, frame = Waylith.Time.FrameCount };
        }

        /// <summary>Compass angle of a flat direction (0 = north, 90 = east).</summary>
        private static float AngleFlat(Vector3 v, float fallback)
        {
            if (MathF.Abs(v.X) < 1e-4f && MathF.Abs(v.Z) < 1e-4f) return fallback;
            float angle = MathF.Atan2(v.X, v.Z) * 180f / MathF.PI;
            return angle < 0f ? angle + 360f : angle;
        }
    }
}
