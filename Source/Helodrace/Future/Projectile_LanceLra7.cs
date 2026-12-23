using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Color = Waylith.Math.Color;
using Waylith.Math;

namespace Helodrace.Future
{
    public sealed class LanceLra7ProjectileExtension : DefModExtension
    {
        public float damagePerCell = 0.36f;
        public float armorPenetrationPerCell = 0.008f;
        public float feedbackRunawayMinDistance = 30f;
        public float feedbackRunawayGuaranteedDistance = 70f;
        public float feedbackConeRadius = 3.2f;
        public float feedbackConeAngle = 70f;
        public float feedbackDamageFactor = 0.18f;
        public SoundDef feedbackSound;
        public float attractionConeRadius = 4.2f;
        public float attractionConeAngle = 70f;
        public int attractionPullCells = 2;
        public float vacuumBurnDamage = 5f;
        /// <summary>2nd-generation single-measurement coupling: time from the measurement to release.</summary>
        public float couplingSeconds = 0.036f;
        /// <summary>Warhead separation at release against the measured separation.</summary>
        public float finalSeparation = 0.18f;
        /// <summary>Speed of the coupled shot as a fraction of light speed.</summary>
        public float velocityC = 0.0005f;
        /// <summary>Energy the shot leaves in the air per metre at the muzzle (J/m); sets the channel's sound.</summary>
        public float channelJoulesPerMeter = 40f;

        private LanceLra7ShotModel model;

        /// <summary>The sound and light model; its energy grows along the path like the shot's damage.</summary>
        public LanceLra7ShotModel Model(ThingDef projectile) => model ??= new LanceLra7ShotModel
        {
            couplingSeconds = couplingSeconds,
            finalSeparation = finalSeparation,
            velocityC = velocityC,
            channelJoulesPerMeter = channelJoulesPerMeter,
            damageBase = projectile.projectile.GetDamageAmount((Thing)null),
            damagePerCell = damagePerCell,
        };
    }

    /// <summary>
    /// The LRA-7 resolves its flight during Launch. The projectile Thing exists
    /// only long enough to use RimWorld's normal verb, accuracy and shield path.
    /// </summary>
    public sealed class Projectile_LanceLra7 : Projectile
    {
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
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);

            Map map = Map;
            if (map == null)
            {
                return;
            }

            IntVec3 impactCell = usedTarget.Cell;
            if (!impactCell.InBounds(map))
            {
                impactCell = intendedTarget.Cell;
            }

            Vector3 nativeOrigin = origin.ToNative();
            float distance = Vector3.Distance(nativeOrigin, impactCell.ToVector3Shifted().ToNative());
            LanceLra7ProjectileExtension extension = def.GetModExtension<LanceLra7ProjectileExtension>();
            CompSharpshooterWeapon sharpshooter = equipment?.TryGetComp<CompSharpshooterWeapon>();
            float accuracyMultiplier = sharpshooter != null
                && sharpshooter.AltModeEffective
                    ? sharpshooter.Props.altAccuracyMultiplier
                    : 1f;
            bool hitRollSucceeded = RollHit(launcher, equipment, distance, accuracyMultiplier);
            if (!hitRollSucceeded)
            {
                Vector2 missOffset = Rand.InsideUnitCircle.ToNative().normalized * Rand.Range(1.2f, 3.2f);
                IntVec3 missedCell = impactCell + new IntVec3(Mathf.RoundToInt(missOffset.X), 0, Mathf.RoundToInt(missOffset.Y));
                if (missedCell.InBounds(map))
                {
                    impactCell = missedCell;
                }
            }
            PlayShot(map, launcher, equipment, nativeOrigin, impactCell.ToVector3Shifted().ToNative(), extension);

            Position = impactCell;
            float damage = def.projectile.GetDamageAmount(equipment) + distance * (extension?.damagePerCell ?? 0.36f);
            float armorPenetration = def.projectile.GetArmorPenetration(equipment)
                + distance * (extension?.armorPenetrationPerCell ?? 0.008f);

            float runawayChance = Mathf.InverseLerp(
                extension?.feedbackRunawayMinDistance ?? 30f,
                extension?.feedbackRunawayGuaranteedDistance ?? 70f,
                distance);
            if (runawayChance > 0f && Rand.Chance(runawayChance))
            {
                ApplyFeedbackCone(
                    map,
                    impactCell,
                    impactCell.ToVector3Shifted().ToNative() - nativeOrigin,
                    launcher,
                    equipment,
                    damage,
                    armorPenetration,
                    extension);
                if (!Destroyed)
                {
                    Destroy(DestroyMode.Vanish);
                }
                return;
            }

            Thing hitThing = hitRollSucceeded ? usedTarget.Thing ?? intendedTarget.Thing : null;
            if (hitThing != null && !hitThing.Destroyed)
            {
                DamageInfo damageInfo = new DamageInfo(
                    def.projectile.damageDef,
                    damage,
                    armorPenetration,
                    ExactRotation.ToNative().eulerAngles.Y,
                    launcher,
                    null,
                    equipment?.def);
                hitThing.TakeDamage(damageInfo);
            }
            else
            {
                FleckMaker.Static(impactCell, map, FleckDefOf.ShotHit_Dirt);
            }

            if (!Destroyed)
            {
                Destroy(DestroyMode.Vanish);
            }
        }

        private static bool RollHit(
            Thing launcher,
            Thing equipment,
            float distance,
            float accuracyMultiplier)
        {
            StatDef accuracyStat = distance <= 3f
                ? StatDefOf.AccuracyTouch
                : distance <= 12f
                    ? StatDefOf.AccuracyShort
                    : distance <= 25f
                        ? StatDefOf.AccuracyMedium
                        : StatDefOf.AccuracyLong;
            float weaponAccuracy = equipment?.GetStatValue(accuracyStat) ?? 0.75f;
            float shooterAccuracy = launcher is Pawn pawn ? pawn.GetStatValue(StatDefOf.ShootingAccuracyPawn) : 1f;
            float chance = weaponAccuracy
                * Mathf.Clamp(shooterAccuracy, 0.35f, 1.35f)
                * Mathf.Max(0.01f, accuracyMultiplier);

            return Rand.Chance(Mathf.Clamp(chance, 0.05f, 0.99f));
        }

        private static void ApplyFeedbackCone(
            Map map,
            IntVec3 originCell,
            Vector3 firingDirection,
            Thing launcher,
            Thing equipment,
            float shotDamage,
            float armorPenetration,
            LanceLra7ProjectileExtension extension)
        {
            float radius = Mathf.Max(0.1f, extension?.feedbackConeRadius ?? 3.2f);
            float halfAngle = Mathf.Clamp(extension?.feedbackConeAngle ?? 70f, 1f, 180f) * 0.5f;
            float damageFactor = Mathf.Max(0f, extension?.feedbackDamageFactor ?? 0.22f);
            int maximumDamage = Mathf.Max(1, Mathf.RoundToInt(shotDamage * damageFactor));
            Vector3 forward = firingDirection;
            forward.Y = 0f;
            forward.Normalize();

            HashSet<Thing> damagedThings = new HashSet<Thing>();
            List<IntVec3> affectedCells = new List<IntVec3>(
                LanceLra7FeedbackUtility.AffectedCells(map, originCell, forward, radius, halfAngle * 2f));
            foreach (IntVec3 cell in affectedCells)
            {
                Vector3 offset = cell.ToVector3Shifted().ToNative() - originCell.ToVector3Shifted().ToNative();
                offset.Y = 0f;
                float cellDistance = offset.Length();

                float falloff = Mathf.Lerp(1f, 0.25f, Mathf.Clamp01(cellDistance / radius));
                int cellDamage = Mathf.Max(1, Mathf.RoundToInt(maximumDamage * falloff));
                List<Thing> things = cell.GetThingList(map);
                for (int index = things.Count - 1; index >= 0; index--)
                {
                    Thing thing = things[index];
                    if (thing == null || thing.Destroyed || thing.def.category == ThingCategory.Ethereal || !damagedThings.Add(thing))
                    {
                        continue;
                    }

                    thing.TakeDamage(new DamageInfo(
                        DamageDefOf.Bomb,
                        cellDamage,
                        armorPenetration * damageFactor,
                        SpatialMath.FlatAngle(forward),
                        launcher,
                        null,
                        equipment?.def));
                }

            }

            extension?.feedbackSound?.PlayOneShot(new TargetInfo(originCell, map));
            SpawnVanillaExplosionEffect(map, originCell, radius, affectedCells, launcher, equipment);
            ApplyOppositeAttractionCone(map, originCell, -forward, launcher, extension);
        }

        private static void SpawnVanillaExplosionEffect(
            Map map,
            IntVec3 originCell,
            float radius,
            List<IntVec3> affectedCells,
            Thing launcher,
            Thing equipment)
        {
            GenExplosion.DoExplosion(
                originCell,
                map,
                radius,
                DamageDefOf.Bomb,
                launcher,
                damAmount: 0,
                armorPenetration: 0f,
                explosionSound: null,
                weapon: equipment?.def,
                doVisualEffects: true,
                propagationSpeed: 1f,
                doSoundEffects: false,
                screenShakeFactor: 0.35f,
                overrideCells: affectedCells);
        }

        private static void ApplyOppositeAttractionCone(
            Map map,
            IntVec3 originCell,
            Vector3 reverseDirection,
            Thing launcher,
            LanceLra7ProjectileExtension extension)
        {
            float radius = Mathf.Max(0.1f, extension?.attractionConeRadius ?? 4.2f);
            float angle = Mathf.Clamp(extension?.attractionConeAngle ?? 70f, 1f, 180f);
            List<IntVec3> cells = new List<IntVec3>(
                LanceLra7FeedbackUtility.AffectedCells(map, originCell, reverseDirection, radius, angle));
            SpawnFeedbackWave(map, originCell, cells, true);

            DamageDef vacuumDamage = DefDatabase<DamageDef>.GetNamedSilentFail("VacuumBurn")
                ?? DefDatabase<DamageDef>.GetNamedSilentFail("Frostbite");
            HashSet<Pawn> affectedPawns = new HashSet<Pawn>();
            foreach (IntVec3 cell in cells)
            {
                List<Thing> things = cell.GetThingList(map);
                for (int index = things.Count - 1; index >= 0; index--)
                {
                    Pawn pawn = things[index] as Pawn;
                    if (pawn == null || pawn.Destroyed || !affectedPawns.Add(pawn))
                    {
                        continue;
                    }

                    if (vacuumDamage != null)
                    {
                        pawn.TakeDamage(new DamageInfo(
                            vacuumDamage,
                            Mathf.Max(1f, extension?.vacuumBurnDamage ?? 5f),
                            0f,
                            SpatialMath.FlatAngle(reverseDirection),
                            launcher));
                    }

                    if (!pawn.Destroyed && pawn.Spawned)
                    {
                        TryPullPawn(pawn, originCell, Mathf.Max(1, extension?.attractionPullCells ?? 2));
                    }
                }
            }
        }

        private static void TryPullPawn(Pawn pawn, IntVec3 originCell, int maximumCells)
        {
            Map map = pawn.Map;
            IntVec3 destination = pawn.Position;
            for (int step = 0; step < maximumCells; step++)
            {
                IntVec3 delta = originCell - destination;
                IntVec3 next = destination + new IntVec3(System.Math.Sign(delta.x), 0, System.Math.Sign(delta.z));
                if (next == destination
                    || !next.InBounds(map)
                    || !next.Standable(map)
                    || next.GetFirstPawn(map) != null)
                {
                    break;
                }

                destination = next;
            }

            if (destination == pawn.Position)
            {
                return;
            }

            // Direct forced displacement keeps the pawn's current job, stance
            // and burst intact. The drawer tweener provides the visible slide.
            pawn.SetPositionDirect(destination);
        }

        private static void SpawnFeedbackWave(Map map, IntVec3 originCell, List<IntVec3> affectedCells, bool inward)
        {
            ThingDef waveDef = DefDatabase<ThingDef>.GetNamedSilentFail("HD_LANCE_LRA7_FeedbackWave");
            LanceLra7FeedbackWave wave = waveDef == null ? null : ThingMaker.MakeThing(waveDef) as LanceLra7FeedbackWave;
            if (wave == null)
            {
                return;
            }

            wave.Initialize(originCell, affectedCells, inward);
            GenSpawn.Spawn(wave, originCell, map);
        }

        /// <summary>
        /// The generated emitter, channel and impact frames and the synthesized shot. The
        /// channel starts at the muzzle: 0.4 cells ahead of the shooter plus 45% of the gun's
        /// graphic, like the procedural gunfire of ordinary guns.
        /// </summary>
        private void PlayShot(Map map, Thing launcher, Thing equipment, Vector3 origin, Vector3 impact, LanceLra7ProjectileExtension extension)
        {
            if (extension == null)
            {
                return;
            }

            LanceLra7ShotModel model = extension.Model(def);
            Vector3 path = impact - origin;
            path.Y = 0f;
            Vector3 muzzle = origin;
            if (path.LengthSquared() > 1e-4f)
            {
                ThingDef gun = equipment?.def;
                float reach = 0.4f + (gun?.equippedDistanceOffset ?? 0f) + 0.45f * (gun?.graphicData?.drawSize.x ?? 0.8f);
                muzzle = origin + Vector3.Normalize(path) * System.MathF.Min(reach, path.Length())
                    + HelodAimHeight.Offset(launcher as Pawn, equipment, System.MathF.Atan2(path.X, path.Z) * (180f / System.MathF.PI));
            }
            float cells = (impact - muzzle).Length();
            map.GetComponent<MapComponent_LanceLra7Effects>()?.Shot(model, muzzle, impact, true);
            IntVec3 soundCell = (launcher?.Spawned == true ? launcher.Position : muzzle.ToGame().ToIntVec3());
            if (soundCell.InBounds(map))
            {
                LanceLra7Synth.Play(model, cells, new TargetInfo(soundCell, map));
            }
        }
    }

    public static class LanceLra7FeedbackUtility
    {
        public static IEnumerable<IntVec3> AffectedCells(
            Map map,
            IntVec3 originCell,
            Vector3 forward,
            float radius,
            float coneAngle)
        {
            if (map == null || !originCell.InBounds(map))
            {
                yield break;
            }

            forward.Y = 0f;
            forward.Normalize();
            float halfAngle = Mathf.Clamp(coneAngle, 1f, 180f) * 0.5f;
            Building originEdifice = originCell.GetEdifice(map);
            bool embeddedInWall = originEdifice?.def.Fillage == FillCategory.Full;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(originCell, radius, true))
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }

                Vector3 offset = cell.ToVector3Shifted().ToNative() - originCell.ToVector3Shifted().ToNative();
                offset.Y = 0f;
                if (offset.LengthSquared() > 0.01f && SpatialMath.AngleBetween(forward, offset) > halfAngle)
                {
                    continue;
                }

                if (cell != originCell && (embeddedInWall || !GenSight.LineOfSight(originCell, cell, map, true)))
                {
                    continue;
                }

                yield return cell;
            }
        }
    }

    public sealed class LanceLra7FeedbackWave : Thing
    {
        private IntVec3 originCell;
        private List<IntVec3> cells;
        private int ageTicks;
        private bool inward;

        public void Initialize(IntVec3 origin, List<IntVec3> affectedCells, bool drawInward)
        {
            originCell = origin;
            cells = affectedCells ?? new List<IntVec3>();
            inward = drawInward;
            cells.Sort((left, right) => inward
                ? right.DistanceToSquared(origin).CompareTo(left.DistanceToSquared(origin))
                : left.DistanceToSquared(origin).CompareTo(right.DistanceToSquared(origin)));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref originCell, "originCell");
            Scribe_Collections.Look(ref cells, "cells", LookMode.Value);
            Scribe_Values.Look(ref ageTicks, "ageTicks");
            Scribe_Values.Look(ref inward, "inward");
        }

        protected override void Tick()
        {
            base.Tick();
            if (Map == null || cells == null)
            {
                Destroy(DestroyMode.Vanish);
                return;
            }

            int cellsPerTick = Mathf.Max(1, Mathf.CeilToInt(cells.Count / 5f));
            int startIndex = ageTicks * cellsPerTick;
            int endIndex = Mathf.Min(cells.Count, startIndex + cellsPerTick);
            for (int index = startIndex; index < endIndex; index++)
            {
                IntVec3 cell = cells[index];
                if (inward)
                {
                    FleckMaker.Static(cell, Map, FleckDefOf.FlashHollow, Rand.Range(0.72f, 1.05f));
                }
                else
                {
                    // This is the same cell-level effect used by vanilla explosions,
                    // constrained to the already calculated directional cells.
                    FleckMaker.ThrowExplosionCell(
                        cell,
                        Map,
                        FleckDefOf.ExplosionFlash,
                        new Color(0.72f, 0.9f, 1f).ToGame());
                }
                FleckMaker.ThrowMicroSparks(cell.ToVector3Shifted(), Map);
                if (Rand.Chance(0.48f))
                {
                    FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), Map, Rand.Range(0.35f, 0.7f));
                }
            }

            ageTicks++;
            if (endIndex >= cells.Count || ageTicks > 7)
            {
                Destroy(DestroyMode.Vanish);
            }
        }
    }
}
