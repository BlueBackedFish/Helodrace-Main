using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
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
    /// the aim point and throws representative submunitions across the footprint; <see cref="ClusterWarheadModel"/>
    /// turns the real bomblet count into representative blast radius and damage. Real duds are counted bomblet by
    /// bomblet and left on the map as unexploded ordnance. Every figure is a game value [game].
    /// </summary>
    public sealed class ClusterWarheadExtension : DefModExtension
    {
        public ThingDef submunitionDef;
        /// <summary>Bomblets in the real warhead.</summary>
        public int realSubmunitions = 100;
        /// <summary>Representatives actually flown and burst.</summary>
        public int representativeSubmunitions = 24;
        /// <summary>Radius of the bomblet pattern on the ground, cells.</summary>
        public float footprintRadius = 8f;
        /// <summary>Effective radius of one real bomblet, cells.</summary>
        public float bombletRadius = 1f;
        /// <summary>Blast damage of one real bomblet.</summary>
        public int bombletDamage = 15;
        public float overlapCap = 1.6f;
        public float maxDamageMultiplier = 3f;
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

        [Unsaved] private ClusterWarheadPlan? plan;

        public ClusterWarheadPlan Plan => plan ??= ClusterWarheadModel.Plan(realSubmunitions, representativeSubmunitions,
            footprintRadius, bombletRadius, bombletDamage, overlapCap, maxDamageMultiplier);

        public override IEnumerable<string> ConfigErrors()
        {
            if (submunitionDef == null) yield return "Cluster warhead needs a submunitionDef.";
            else if (submunitionDef.thingClass == null || !typeof(Projectile_Submunition).IsAssignableFrom(submunitionDef.thingClass))
                yield return "Cluster warhead submunitionDef must use Helodrace.Projectile_Submunition.";
            if (realSubmunitions < 1 || representativeSubmunitions < 1) yield return "Cluster warhead needs submunitions.";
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

            ClusterWarheadPlan plan = warhead.Plan;
            int[] dudsPerRepresentative = new int[plan.Representatives];
            int duds = ClusterWarheadModel.CountDuds(warhead.realSubmunitions, warhead.dudChance, () => Rand.Value);
            for (int i = 0; i < duds; i++) dudsPerRepresentative[Rand.Range(0, plan.Representatives)]++;

            for (int i = 0; i < plan.Representatives; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(warhead.footprintRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(aim.x + (int)MathF.Round(offset.X), 0, aim.z + (int)MathF.Round(offset.Y));
                if (!cell.InBounds(map)) continue;
                var submunition = (Projectile_Submunition)GenSpawn.Spawn(warhead.submunitionDef, burstCell, map);
                submunition.Configure(plan.RepresentativeRadius, plan.RepresentativeDamage, dudsPerRepresentative[i], warhead.dudDef);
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

    /// <summary>
    /// One representative bomblet. It falls from the opening point onto its cell and bursts with the radius and damage
    /// the warhead plan gave it, then leaves the duds it stands for as unexploded ordnance nearby.
    /// </summary>
    public class Projectile_Submunition : Projectile_Explosive
    {
        private float radius = -1f;
        private int damage = -1;
        private int duds;
        private ThingDef dudDef;

        public void Configure(float blastRadius, int blastDamage, int dudCount, ThingDef unexplodedDef)
        {
            radius = blastRadius;
            damage = blastDamage;
            duds = Math.Max(0, dudCount);
            dudDef = unexplodedDef;
        }

        public override int DamageAmount => damage > 0 ? damage : base.DamageAmount;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref radius, "submunitionRadius", -1f);
            Scribe_Values.Look(ref damage, "submunitionDamage", -1);
            Scribe_Values.Look(ref duds, "submunitionDuds");
            Scribe_Defs.Look(ref dudDef, "submunitionDudDef");
        }

        protected override void Explode()
        {
            Map map = Map;
            IntVec3 cell = Position;
            float blastRadius = radius > 0f ? radius : def.projectile.explosionRadius;
            int blastDamage = DamageAmount;
            float penetration = ArmorPenetration;
            Destroy();
            if (map == null || !cell.InBounds(map)) return;
            ProjectileProperties properties = def.projectile;
            GenExplosion.DoExplosion(cell, map, blastRadius, properties.damageDef, Launcher, blastDamage, penetration,
                properties.soundExplode, EquipmentDef, def, intendedTarget.Thing,
                chanceToStartFire: properties.explosionChanceToStartFire,
                damageFalloff: properties.explosionDamageFalloff,
                doVisualEffects: properties.doExplosionVFX,
                screenShakeFactor: properties.screenShakeFactor);
            LeaveDuds(map, cell, blastRadius);
        }

        private void LeaveDuds(Map map, IntVec3 center, float spread)
        {
            for (int i = 0; i < duds && dudDef != null; i++)
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    Vector2 offset = ClusterWarheadModel.ScatterPoint(Math.Max(1f, spread), Rand.Value, Rand.Value);
                    IntVec3 cell = new IntVec3(center.x + (int)MathF.Round(offset.X), 0, center.z + (int)MathF.Round(offset.Y));
                    if (!UnexplodedOrdnanceUtility.CanLieAt(cell, map)) continue;
                    GenSpawn.Spawn(dudDef, cell, map, WipeMode.VanishOrMoveAside);
                    break;
                }
            }
        }
    }
}
