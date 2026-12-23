using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Verse;
using Verse.Sound;

namespace Helodrace.ModernWar
{
    /// <summary>
    /// Virtual fragment field (Docs/Virtual_Fragments.md): a burst of hundreds of fragments resolved per target, with
    /// no flying fragment Things. <see cref="FragmentFieldModel"/> gives each pawn in reach its share of the burst
    /// (azimuth, elevation, reach, shadowing by nearer pawns); a binomial draw gives the fragments that strike it.
    /// A full wall on the line takes them instead, partial cover takes the share the shot report gives it, and each
    /// striking fragment lands on its arrival tick through the same steps as a vanilla bullet impact (battle log,
    /// TakeDamage with the fragment's damage, clamor). A handful of sampled misses kick up ground puffs.
    /// </summary>
    public static class VirtualFragmentField
    {
        private const int GroundPuffs = 24;
        private const int GroundSounds = 2;

        public static FragmentBurstSpec Spec(FragmentationGrenadeExtension extension) => new FragmentBurstSpec
        {
            Count = extension.virtualFragmentCount,
            Radius = Mathf.Max(0.5f, extension.radius),
            MinimumRangeFactor = extension.minimumRangeFactor,
            LongRangeFraction = extension.longRangeFragmentFraction,
            LongRangeRadius = Mathf.Max(extension.radius, extension.longRangeRadius),
            LongRangeMinimumFactor = extension.longRangeMinimumFactor,
            MaxElevationDegrees = extension.maxElevationDegrees,
            Isotropic = extension.isotropicFragments
        };

        /// <summary>Upright cylinder a pawn presents to fragments, cells.</summary>
        public static void PawnProfile(Pawn pawn, out float halfWidth, out float height)
        {
            float size = Mathf.Sqrt(Mathf.Max(0.05f, pawn.BodySize));
            halfWidth = Mathf.Clamp(0.3f * size, 0.12f, 1.2f);
            height = pawn.Downed || pawn.GetPosture() != PawnPosture.Standing ? 0.3f * size : 1.0f * size;
        }

        public static void Burst(IntVec3 center, Map map, FragmentationGrenadeExtension extension, Thing instigator, Thing shotCaster)
        {
            ThingDef fragmentDef = extension?.fragmentProjectile;
            if (map == null || fragmentDef?.projectile == null || !center.InBounds(map) || extension.virtualFragmentCount <= 0)
            {
                return;
            }

            MapComponent_VirtualFragments field = map.GetComponent<MapComponent_VirtualFragments>();
            if (field == null)
            {
                return;
            }

            instigator ??= shotCaster;
            ThingDef weaponDef = (shotCaster as Projectile_ModernGrenade)?.WeaponDef;
            FragmentBurstSpec spec = Spec(extension);
            float reach = Mathf.Max(spec.Radius, spec.LongRangeRadius);
            Vector3 origin = center.ToVector3Shifted().ToNative();
            float speed = Mathf.Max(0.05f, fragmentDef.projectile.SpeedTilesPerTick);
            int now = Find.TickManager.TicksGame;
            // One id per burst: its fragments' wounds on a pawn merge like the pellets of one shotgun shell.
            int burstId = Find.UniqueIDsManager.GetNextThingID();

            List<Pawn> pawns = new List<Pawn>();
            List<FragmentTarget> targets = new List<FragmentTarget>();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == null || pawn.Dead || pawn.health == null)
                {
                    continue;
                }

                Vector3 offset = pawn.DrawPos.ToNative() - origin;
                offset.Y = 0f;
                float distance = offset.Length();
                if (distance > reach)
                {
                    continue;
                }

                PawnProfile(pawn, out float halfWidth, out float height);
                pawns.Add(pawn);
                targets.Add(new FragmentTarget
                {
                    Distance = distance,
                    Bearing = distance > 1e-3f ? SpatialMath.FlatAngle(offset) : 0f,
                    HalfWidth = halfWidth,
                    Height = height
                });
            }

            float[] probabilities = FragmentFieldModel.HitProbabilities(spec, targets);
            Verb_GrenadeFragmentShot verb = null;
            if (shotCaster != null && shotCaster.Spawned)
            {
                verb = new Verb_GrenadeFragmentShot();
                verb.Initialize(shotCaster, fragmentDef, reach);
            }

            for (int i = 0; i < pawns.Count; i++)
            {
                int hits = FragmentFieldModel.SampleHits(spec.Count, probabilities[i], () => Rand.Value);
                if (hits <= 0)
                {
                    continue;
                }

                Pawn pawn = pawns[i];
                int arrival = now + Mathf.Max(1, Mathf.CeilToInt(targets[i].Distance / speed));
                float heading = targets[i].Bearing;
                Thing wall = GrenadeExplosionEffectUtility.BlockingEdificeOnLine(center, pawn.Position, map);
                if (wall != null)
                {
                    field.Schedule(new VirtualFragmentHit(arrival, wall, pawn, instigator, fragmentDef, wall.def, hits, heading, burstId) { weaponDef = weaponDef });
                    continue;
                }

                int coverHits = 0;
                Thing cover = null;
                if (verb != null && verb.CanHitTargetFrom(center, new LocalTargetInfo(pawn)))
                {
                    ShotReport report = ShotReport.HitReportFor(shotCaster, verb, new LocalTargetInfo(pawn));
                    cover = report.GetRandomCoverToMissInto();
                    if (cover != null)
                    {
                        coverHits = FragmentFieldModel.SampleHits(hits, 1f - report.PassCoverChance, () => Rand.Value);
                    }
                }

                if (coverHits > 0)
                {
                    field.Schedule(new VirtualFragmentHit(arrival, cover, pawn, instigator, fragmentDef, cover.def, coverHits, heading, burstId) { weaponDef = weaponDef });
                }

                if (hits - coverHits > 0)
                {
                    field.Schedule(new VirtualFragmentHit(arrival, pawn, pawn, instigator, fragmentDef, cover?.def, hits - coverHits, heading, burstId) { weaponDef = weaponDef });
                }
            }

            // Sampled misses: ground puffs where some fragments come down, spread round the burst.
            int puffs = Math.Min(GroundPuffs, spec.Count);
            for (int i = 0; i < puffs; i++)
            {
                float angle = (i + Rand.Range(0.1f, 0.9f)) * 360f / puffs;
                bool longBand = Rand.Chance(spec.LongRangeFraction);
                float low = longBand ? spec.LongRangeRadius * spec.LongRangeMinimumFactor : spec.Radius * spec.MinimumRangeFactor;
                float high = longBand ? Mathf.Max(spec.Radius, spec.LongRangeRadius) : spec.Radius;
                float distance = Rand.Range(low, high);
                Vector3 landing = origin + SpatialMath.RotateAroundY(Vector3.UnitZ, angle) * distance;
                IntVec3 cell = landing.ToGame().ToIntVec3();
                if (!cell.InBounds(map))
                {
                    continue;
                }

                Thing wall = GrenadeExplosionEffectUtility.BlockingEdificeOnLine(center, cell, map);
                if (wall != null)
                {
                    landing = wall.Position.ToVector3Shifted().ToNative();
                }

                field.Schedule(VirtualFragmentHit.Ground(now + Mathf.Max(1, Mathf.CeilToInt(distance / speed)), landing, i < GroundSounds));
            }
        }
    }

    /// <summary>Fragments that arrive at one thing (or one ground point) on one tick.</summary>
    public sealed class VirtualFragmentHit : IExposable
    {
        public int tick;
        public Thing target;
        public Thing intended;
        public Thing instigator;
        public ThingDef fragmentDef;
        public ThingDef coverDef;
        /// <summary>The grenade item the fragments came from, named as the weapon of their damage.</summary>
        public ThingDef weaponDef;
        public int count;
        public float heading;
        public Vector3 groundPoint;
        public bool ground;
        public bool sound;
        public int burstId = -1;
        [ThreadStatic] private static int fragmentSerial;

        public VirtualFragmentHit() { }

        public VirtualFragmentHit(int tick, Thing target, Thing intended, Thing instigator, ThingDef fragmentDef, ThingDef coverDef, int count, float heading,
            int burstId)
        {
            this.burstId = burstId;
            this.tick = tick;
            this.target = target;
            this.intended = intended;
            this.instigator = instigator;
            this.fragmentDef = fragmentDef;
            this.coverDef = coverDef;
            this.count = count;
            this.heading = heading;
        }

        public static VirtualFragmentHit Ground(int tick, Vector3 point, bool sound) =>
            new VirtualFragmentHit { tick = tick, ground = true, groundPoint = point, sound = sound, count = 1 };

        public void ExposeData()
        {
            Scribe_Values.Look(ref tick, "tick");
            Scribe_References.Look(ref target, "target");
            Scribe_References.Look(ref intended, "intended");
            Scribe_References.Look(ref instigator, "instigator");
            Scribe_Defs.Look(ref fragmentDef, "fragmentDef");
            Scribe_Defs.Look(ref coverDef, "coverDef");
            Scribe_Defs.Look(ref weaponDef, "weaponDef");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref heading, "heading");
            NativeVectorScribe.Look(ref groundPoint, "groundPoint");
            Scribe_Values.Look(ref ground, "ground");
            Scribe_Values.Look(ref sound, "sound");
            Scribe_Values.Look(ref burstId, "burstId", -1);
        }

        /// <summary>The vanilla Bullet.Impact steps for each fragment, without a flying projectile.</summary>
        public void Apply(Map map)
        {
            if (ground || target == null || target.Destroyed || !target.Spawned || target.Map != map || fragmentDef?.projectile == null)
            {
                if (!ground && target != null && target.Spawned && target.Map == map)
                {
                    return;
                }

                Vector3 point = ground ? groundPoint : intended?.Position.ToVector3Shifted().ToNative() ?? groundPoint;
                IntVec3 cell = point.ToGame().ToIntVec3();
                if (!cell.InBounds(map))
                {
                    return;
                }

                if (cell.GetTerrain(map).takeSplashes)
                {
                    FleckMaker.WaterSplash(point.ToGame(), map, 0.8f, 3f);
                }
                else
                {
                    FleckMaker.Static(point.ToGame(), map, FleckDefOf.ShotHit_Dirt);
                }

                if (sound)
                {
                    SoundDefOf.BulletImpact_Ground.PlayOneShot(new TargetInfo(cell, map));
                }

                return;
            }

            ProjectileProperties projectile = fragmentDef.projectile;
            GenClamor.DoClamor(instigator ?? target, target.Position, 2.1f, ClamorDefOf.Impact);
            BattleLogEntry_RangedImpact log = instigator != null
                ? new BattleLogEntry_RangedImpact(instigator, target, intended, null, fragmentDef, coverDef)
                : null;
            if (log != null)
            {
                Find.BattleLog.Add(log);
            }

            Pawn pawn = target as Pawn;
            FragmentWoundContext previous = FragmentWoundContext.Current;
            try
            {
                for (int i = 0; i < count && !target.Destroyed && target.Spawned; i++)
                {
                    // Each fragment is its own hit (its own part and armour roll); wounds of this burst on the same
                    // part and of the same type merge into one injury that counts its fragments.
                    FragmentWoundContext.Current = pawn != null && burstId >= 0
                        ? new FragmentWoundContext { pawn = pawn, burstId = burstId, fragmentId = ++fragmentSerial & int.MaxValue }
                        : null;
                    var dinfo = new DamageInfo(projectile.damageDef, projectile.GetDamageAmount(null), projectile.GetArmorPenetration(null),
                        heading, instigator, null, weaponDef, DamageInfo.SourceCategory.ThingOrUnknown, intended);
                    DamageWorker.DamageResult result = target.TakeDamage(dinfo);
                    if (log != null)
                    {
                        result.AssociateWithLog(log);
                    }
                }
            }
            finally
            {
                FragmentWoundContext.Current = previous;
            }
        }
    }

    /// <summary>Pending fragment arrivals of a map; resolved on their tick and saved with the map.</summary>
    public sealed class MapComponent_VirtualFragments : MapComponent
    {
        private List<VirtualFragmentHit> pending = new List<VirtualFragmentHit>();

        public MapComponent_VirtualFragments(Map map) : base(map) { }

        public int PendingCount => pending.Count;

        public void Schedule(VirtualFragmentHit hit) => pending.Add(hit);

        public override void MapComponentTick()
        {
            if (pending.Count == 0)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            List<VirtualFragmentHit> due = null;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].tick <= now)
                {
                    (due ??= new List<VirtualFragmentHit>()).Add(pending[i]);
                    pending.RemoveAt(i);
                }
            }

            if (due == null)
            {
                return;
            }

            for (int i = due.Count - 1; i >= 0; i--)
            {
                try
                {
                    due[i].Apply(map);
                }
                catch (Exception exception)
                {
                    Log.ErrorOnce("Helodrace: virtual fragment hit failed: " + exception, 97160420);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pending, "virtualFragments", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pending ??= new List<VirtualFragmentHit>();
                pending.RemoveAll(hit => hit == null);
            }
        }
    }
}
