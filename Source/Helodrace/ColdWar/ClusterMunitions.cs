using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using Helodrace.ModernWar;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.Sound;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Cluster warhead of a rocket or missile (Docs/Cluster_Munitions_and_White_Phosphorus.md). The carrier opens over
    /// the aim point and throws every bomblet of the real load across the footprint; each one flies and bursts on its
    /// own (blast, a small virtual fragment field and its warhead's own effect). Duds, rolled bomblet by bomblet, fly
    /// like the rest and lie where they fall as unexploded ordnance. Footprints follow the W48 scale (about 3.1 m per
    /// cell).
    /// </summary>
    public sealed class ClusterWarheadExtension : DefModExtension
    {
        public ThingDef submunitionDef;
        /// <summary>Bomblets in the real warhead.</summary>
        public int realSubmunitions = 100;
        /// <summary>One bomblet in this many is heard and shakes the screen; the rest burst silently.</summary>
        public int soundEvery = 4;
        /// <summary>Radius of the bomblet pattern on the ground, cells.</summary>
        public float footprintRadius = 8f;
        /// <summary>Chance of each real bomblet failing to function.</summary>
        public float dudChance = 0.02f;
        /// <summary>Unexploded-ordnance building a dud leaves.</summary>
        public ThingDef dudDef;
        /// <summary>The canister opens this far, in cells, before the carrier reaches its aim point.</summary>
        public float dispenseDistance = 8f;
        public SoundDef dispenseSound;
        /// <summary>Body texture once the motor has burned out; null keeps the def's texture.</summary>
        public string motorOffTexPath;
        /// <summary>Fraction of the flight the motor is seen burning.</summary>
        public float motorBurnFraction = 0.2f;

        public override IEnumerable<string> ConfigErrors()
        {
            if (submunitionDef == null) yield return "Cluster warhead needs a submunitionDef.";
            else if (submunitionDef.thingClass == null || !typeof(Projectile_Submunition).IsAssignableFrom(submunitionDef.thingClass))
                yield return "Cluster warhead submunitionDef must use Helodrace.Projectile_Submunition.";
            if (realSubmunitions < 1) yield return "Cluster warhead needs submunitions.";
            if (dudChance < 0f || dudChance > 1f) yield return "Cluster warhead dudChance must be within 0..1.";
            if (dudChance > 0f && dudDef == null) yield return "Cluster warhead with duds needs a dudDef.";
        }
    }

    /// <summary>Rocket or missile carrying a cluster warhead. It flies the vanilla overhead arc and opens near the end.</summary>
    public class Projectile_ClusterMunition : Projectile
    {
        private bool dispensed;
        [Unsaved] private UnityEngine.Material motorOffMaterial;

        public ClusterWarheadExtension Warhead => def.GetModExtension<ClusterWarheadExtension>();

        public override UnityEngine.Material DrawMat
        {
            get
            {
                ClusterWarheadExtension warhead = Warhead;
                if (warhead == null || warhead.motorOffTexPath.NullOrEmpty() || DistanceCoveredFraction < warhead.motorBurnFraction)
                    return base.DrawMat;
                return motorOffMaterial ??= MaterialPool.MatFrom(warhead.motorOffTexPath, ShaderDatabase.Cutout);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref dispensed, "clusterDispensed");
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (Destroyed || !Spawned || dispensed) return;
            Vector3 toAim = destination.ToNative() - ExactPosition.ToNative();
            toAim.Y = 0f;
            if (toAim.Length() <= Math.Max(0.5f, Warhead?.dispenseDistance ?? 0f)) Dispense();
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (!dispensed && Spawned) Dispense();
            else if (!Destroyed) Destroy();
        }

        private void Dispense()
        {
            dispensed = true;
            Map map = Map;
            ClusterWarheadExtension warhead = Warhead;
            UnityEngine.Vector3 burst = ExactPosition;
            IntVec3 burstCell = burst.ToIntVec3();
            IntVec3 aim = DestinationCell;
            if (map == null || warhead?.submunitionDef == null || !burstCell.InBounds(map))
            {
                Destroy();
                return;
            }

            int heardEvery = Math.Max(1, warhead.soundEvery);
            for (int i = 0; i < warhead.realSubmunitions; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(warhead.footprintRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(aim.x + (int)MathF.Round(offset.X), 0, aim.z + (int)MathF.Round(offset.Y));
                if (!cell.InBounds(map)) continue;
                var submunition = (Projectile_Submunition)GenSpawn.Spawn(warhead.submunitionDef, burstCell, map);
                bool dud = Rand.Chance(warhead.dudChance);
                submunition.Configure(dud ? warhead.dudDef : null, i % heardEvery == 0);
                submunition.Launch(Launcher, burst, cell, cell, ProjectileHitFlags.IntendedTarget, false, equipment);
            }

            FleckMaker.ThrowSmoke(burst, map, 2.4f);
            FleckMaker.ThrowMicroSparks(burst, map);
            warhead.dispenseSound?.PlayOneShot(new TargetInfo(burstCell, map));
            Destroy();
        }

        // Debug launches: the rocket arrives from the far edge of the map on the overhead arc.
        [DebugAction("Helodrace", "Fire MGM-140A ATACMS (cluster)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugFireMgm140A() => DebugFire("HD_MGM140A_Proj");

        [DebugAction("Helodrace", "Fire MGM-140B ATACMS (cluster)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugFireMgm140B() => DebugFire("HD_MGM140B_Proj");

        [DebugAction("Helodrace", "Fire M30 GMLRS (cluster)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugFireM30() => DebugFire("HD_M30GMLRS_Proj");

        public static Projectile LaunchFromMapEdge(ThingDef projectileDef, Map map, IntVec3 target, Thing launcher = null)
        {
            if (projectileDef == null || map == null || !target.InBounds(map)) return null;
            IntVec3 center = map.Center;
            Vector2 away = new Vector2(center.x - target.x, center.z - target.z);
            if (away.LengthSquared() < 1f) away = new Vector2(0f, -1f);
            away = Vector2.Normalize(away);
            // Walk from the target past the map centre to the far edge.
            IntVec3 origin = target;
            for (float step = 1f; step < map.Size.x + map.Size.z; step += 1f)
            {
                IntVec3 next = new IntVec3(target.x + (int)MathF.Round(away.X * step), 0, target.z + (int)MathF.Round(away.Y * step));
                if (!next.InBounds(map)) break;
                origin = next;
            }
            var projectile = (Projectile)GenSpawn.Spawn(projectileDef, origin, map);
            projectile.Launch(launcher, origin.ToVector3Shifted(), target, target, ProjectileHitFlags.IntendedTarget);
            return projectile;
        }

        private static void DebugFire(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            LaunchFromMapEdge(def, Find.CurrentMap, UI.MouseCell());
        }
    }

    /// <summary>M74 zirconium incendiary ring: burning sparks thrown from the burst that can start fires.</summary>
    public sealed class SubmunitionIncendiaryExtension : DefModExtension
    {
        public FleckDef sparkFleck;
        /// <summary>Sparks drawn per burst.</summary>
        public IntRange sparks = new IntRange(6, 9);
        /// <summary>Sparks per burst rolled for fire; the rest are only seen.</summary>
        public int burningSparks = 2;
        public float sparkRadius = 2.4f;
        public float igniteChance = 0.25f;
        public float fireSize = 0.25f;
        public float attachFireChance = 0.3f;
    }

    /// <summary>M85 shaped charge: the jet strikes what is in the landing cell before the case fragments.</summary>
    public sealed class SubmunitionShapedChargeExtension : DefModExtension
    {
        public DamageDef damageDef;
        public int damage = 40;
        public float armorPenetration = 1.2f;
        /// <summary>Chance to strike a pawn in the cell, per unit of body size (a man 0.35, a vehicle certain).</summary>
        public float pawnHitChancePerBodySize = 0.35f;
    }

    /// <summary>
    /// One bomblet. It falls from the opening point onto its cell and bursts as one real bomblet: its blast, a small
    /// virtual fragment field (<see cref="ModernWar.FragmentationGrenadeExtension"/>) and, by its kind, an incendiary
    /// spark ring or a shaped-charge strike. A dud lies where it falls as unexploded ordnance.
    /// </summary>
    public class Projectile_Submunition : Projectile_Explosive
    {
        private ThingDef dudDef;
        private bool audible = true;

        /// <summary><paramref name="unexplodedDef"/> non-null makes this bomblet a dud.</summary>
        public void Configure(ThingDef unexplodedDef, bool heard)
        {
            dudDef = unexplodedDef;
            audible = heard;
        }

        public bool IsDud => dudDef != null;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref dudDef, "submunitionDudDef");
            Scribe_Values.Look(ref audible, "submunitionAudible", true);
        }

        protected override void Explode()
        {
            Map map = Map;
            IntVec3 cell = Position;
            if (dudDef != null)
            {
                ThingDef unexploded = dudDef;
                Destroy();
                if (map != null && cell.InBounds(map)) LieAsDud(map, cell, unexploded);
                return;
            }

            Thing instigator = Launcher;
            ProjectileProperties properties = def.projectile;
            if (map != null && cell.InBounds(map))
            {
                ShapedChargeStrike(map, cell, instigator);
                try
                {
                    ModernWar.GrenadeExplosionEffectUtility.ThrowFragments(cell, map,
                        def.GetModExtension<ModernWar.FragmentationGrenadeExtension>(), instigator, this);
                }
                catch (Exception exception)
                {
                    Log.ErrorOnce("Helodrace bomblet fragments failed; continuing the burst. " + exception, 61734005);
                }
                IncendiarySparks(map, cell, instigator);
            }

            if (audible)
            {
                base.Explode();
                return;
            }

            // Hundreds of bursts in two seconds: most are seen but not heard, and do not shake the screen.
            int damage = DamageAmount;
            float penetration = ArmorPenetration;
            ThingDef weapon = EquipmentDef;
            Thing intended = intendedTarget.Thing;
            Destroy();
            if (map != null && cell.InBounds(map))
                GenExplosion.DoExplosion(cell, map, properties.explosionRadius, properties.damageDef, instigator, damage,
                    penetration, null, weapon, def, intended,
                    chanceToStartFire: properties.explosionChanceToStartFire,
                    damageFalloff: properties.explosionDamageFalloff,
                    doVisualEffects: properties.doExplosionVFX,
                    doSoundEffects: false,
                    screenShakeFactor: 0f);
        }

        private void ShapedChargeStrike(Map map, IntVec3 cell, Thing instigator)
        {
            SubmunitionShapedChargeExtension jet = def.GetModExtension<SubmunitionShapedChargeExtension>();
            if (jet == null) return;
            List<Thing> things = cell.GetThingList(map);
            for (int i = things.Count - 1; i >= 0; i--)
            {
                Thing target = things[i];
                if (target.Destroyed) continue;
                if (target is Pawn pawn)
                {
                    if (pawn.Dead || !Rand.Chance(Math.Clamp(pawn.BodySize * jet.pawnHitChancePerBodySize, 0f, 1f))) continue;
                }
                else if (!(target is Building building) || !building.def.useHitPoints || building is Building_UnexplodedOrdnance)
                {
                    continue;
                }

                // Straight down onto the top: the angle is that of the fall, not of the approach.
                target.TakeDamage(new DamageInfo(jet.damageDef ?? DamageDefOf.Bomb, jet.damage, jet.armorPenetration, -1f,
                    instigator, null, def, DamageInfo.SourceCategory.ThingOrUnknown, target));
                return;
            }
        }

        private void IncendiarySparks(Map map, IntVec3 cell, Thing instigator)
        {
            SubmunitionIncendiaryExtension incendiary = def.GetModExtension<SubmunitionIncendiaryExtension>();
            if (incendiary == null) return;

            for (int i = 0; i < incendiary.burningSparks; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(incendiary.sparkRadius, Rand.Value, Rand.Value);
                IntVec3 target = new IntVec3(cell.x + (int)MathF.Round(offset.X), 0, cell.z + (int)MathF.Round(offset.Y));
                if (!target.InBounds(map) || !Rand.Chance(incendiary.igniteChance)) continue;
                if (ModernWar.GrenadeExplosionEffectUtility.BlockingEdificeOnLine(cell, target, map) != null) continue;
                Pawn pawn = target.GetFirstPawn(map);
                if (pawn != null && Rand.Chance(incendiary.attachFireChance)) pawn.TryAttachFire(incendiary.fireSize, instigator);
                else FireUtility.TryStartFireIn(target, map, incendiary.fireSize, instigator);
            }

            if (incendiary.sparkFleck == null || !cell.ShouldSpawnMotesAt(map)) return;
            // Camera-only rolls must not perturb gameplay RNG.
            Rand.PushState(cell.GetHashCode() ^ Find.TickManager.TicksGame);
            try
            {
                UnityEngine.Vector3 origin = cell.ToVector3Shifted();
                int count = incendiary.sparks.RandomInRange;
                for (int i = 0; i < count; i++)
                {
                    float angle = Rand.Range(0f, 360f);
                    FleckCreationData data = FleckMaker.GetDataStatic(origin, map, incendiary.sparkFleck, Rand.Range(0.55f, 0.95f));
                    data.velocityAngle = angle;
                    data.velocitySpeed = Rand.Range(2.6f, 5.2f);
                    data.rotation = angle;
                    data.airTimeLeft = Rand.Range(0.25f, 0.55f);
                    data.instanceColor = new Waylith.Math.Color(Rand.Range(2.2f, 2.8f), Rand.Range(1.5f, 2.0f), Rand.Range(0.6f, 0.9f), 1f).ToGame();
                    map.flecks.CreateFleck(data);
                }
            }
            finally
            {
                Rand.PopState();
            }
        }

        /// <summary>A dud lies where it fell, or in the nearest open cell beside it.</summary>
        private static void LieAsDud(Map map, IntVec3 cell, ThingDef unexploded)
        {
            for (int i = 0; i < 9; i++)
            {
                IntVec3 candidate = cell + GenRadial.RadialPattern[i];
                if (!UnexplodedOrdnanceUtility.CanLieAt(candidate, map)) continue;
                GenSpawn.Spawn(unexploded, candidate, map, WipeMode.VanishOrMoveAside);
                return;
            }
        }
    }
}
