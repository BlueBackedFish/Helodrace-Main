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
    /// the aim point and throws a few dozen drawn bomblets across the footprint, each at the strength of one real
    /// bomblet; the rest of the load is a virtual field in which every target draws its hits from
    /// <see cref="ClusterWarheadModel"/>. Real duds are counted bomblet by bomblet and left on the map as unexploded
    /// ordnance. Footprints follow the W48 scale (about 3.1 m per cell).
    /// </summary>
    public sealed class ClusterWarheadExtension : DefModExtension
    {
        public ThingDef submunitionDef;
        /// <summary>Bomblets in the real warhead.</summary>
        public int realSubmunitions = 100;
        /// <summary>Bomblets flown and drawn; the rest are resolved as a virtual field.</summary>
        public int visibleSubmunitions = 24;
        /// <summary>One drawn bomblet in this many is heard and shakes the screen; the rest burst silently.</summary>
        public int soundEvery = 4;
        /// <summary>Radius of the bomblet pattern on the ground, cells.</summary>
        public float footprintRadius = 8f;
        /// <summary>Hit chance of a virtual bomblet on a target under a thin roof.</summary>
        public float thinRoofFactor = 0.3f;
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

        /// <summary>Effective radius of one bomblet: the blast radius of the submunition def.</summary>
        public float BombletRadius => submunitionDef?.projectile?.explosionRadius ?? 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            if (submunitionDef == null) yield return "Cluster warhead needs a submunitionDef.";
            else if (submunitionDef.thingClass == null || !typeof(Projectile_Submunition).IsAssignableFrom(submunitionDef.thingClass))
                yield return "Cluster warhead submunitionDef must use Helodrace.Projectile_Submunition.";
            if (realSubmunitions < 1 || visibleSubmunitions < 1) yield return "Cluster warhead needs submunitions.";
            if (visibleSubmunitions > realSubmunitions) yield return "Cluster warhead draws more bomblets than it carries.";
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

            int visible = Math.Min(warhead.visibleSubmunitions, warhead.realSubmunitions);
            int duds = ClusterWarheadModel.CountDuds(warhead.realSubmunitions, warhead.dudChance, () => Rand.Value);
            int[] dudsPerBomblet = new int[Math.Max(1, visible)];
            for (int i = 0; i < duds; i++) dudsPerBomblet[Rand.Range(0, dudsPerBomblet.Length)]++;
            float dudSpread = ClusterWarheadModel.DudSpread(warhead.footprintRadius, visible);
            float speedPerTick = Math.Max(0.01f, warhead.submunitionDef.projectile.SpeedTilesPerTick);

            for (int i = 0; i < visible; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(warhead.footprintRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(aim.x + (int)MathF.Round(offset.X), 0, aim.z + (int)MathF.Round(offset.Y));
                if (!cell.InBounds(map)) continue;
                var submunition = (Projectile_Submunition)GenSpawn.Spawn(warhead.submunitionDef, burstCell, map);
                submunition.Configure(dudsPerBomblet[i], warhead.dudDef, dudSpread, i % Math.Max(1, warhead.soundEvery) == 0);
                submunition.Launch(Launcher, burst, cell, cell, ProjectileHitFlags.IntendedTarget, false, equipment);
            }

            int virtualCount = ClusterWarheadModel.VirtualCount(warhead.realSubmunitions, visible, duds);
            ScheduleVirtualField(map, warhead, aim, burst.ToNative(), virtualCount, speedPerTick);

            FleckMaker.ThrowSmoke(burst, map, 2.4f);
            FleckMaker.ThrowMicroSparks(burst, map);
            warhead.dispenseSound?.PlayOneShot(new TargetInfo(burstCell, map));
            Destroy();
        }

        /// <summary>
        /// The bomblets that are not drawn: every pawn and every building short of a wall in the footprint draws its
        /// hits from a Poisson law with mean <c>N p</c>, applied at the moment the drawn bomblets land. Thick roofs
        /// stop them; thin roofs let a share through. A scatter of ground puffs shows the rest of the pattern.
        /// </summary>
        private void ScheduleVirtualField(Map map, ClusterWarheadExtension warhead, IntVec3 aim, Vector3 burst,
            int virtualCount, float speedPerTick)
        {
            if (virtualCount <= 0) return;
            MapComponent_VirtualFragments field = map.GetComponent<MapComponent_VirtualFragments>();
            if (field == null) return;
            int now = Find.TickManager.TicksGame;
            float bombletRadius = warhead.BombletRadius;
            float reach = warhead.footprintRadius + bombletRadius;
            int burstId = Rand.Int & int.MaxValue;
            ThingDef bomblet = warhead.submunitionDef;

            int ArrivalTick(IntVec3 cell)
            {
                Vector3 to = cell.ToVector3Shifted().ToNative() - burst;
                to.Y = 0f;
                return now + Math.Max(1, (int)MathF.Ceiling(to.Length() / speedPerTick)) + Rand.Range(-6, 7);
            }

            var seen = new HashSet<Thing>();
            foreach (IntVec3 cell in CellsWithin(aim, reach, map))
            {
                RoofDef roof = cell.GetRoof(map);
                if (roof != null && roof.isThickRoof) continue;
                float p = ClusterWarheadModel.HitProbability(aim.DistanceTo(cell), warhead.footprintRadius, bombletRadius);
                if (roof != null) p *= warhead.thinRoofFactor;
                if (p <= 0f) continue;
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing target = things[i];
                    if (!IsVirtualTarget(target) || !seen.Add(target)) continue;
                    int hits = ClusterWarheadModel.SamplePoisson(virtualCount * p, () => Rand.Value);
                    if (hits <= 0) continue;
                    float heading = (target.Position - aim).AngleFlat;
                    field.Schedule(new VirtualFragmentHit(ArrivalTick(target.Position), target, target, Launcher, bomblet,
                        null, hits, heading, burstId));
                }
            }

            int puffs = Math.Min(virtualCount, warhead.visibleSubmunitions * 3);
            for (int i = 0; i < puffs; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(warhead.footprintRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(aim.x + (int)MathF.Round(offset.X), 0, aim.z + (int)MathF.Round(offset.Y));
                if (!cell.InBounds(map)) continue;
                Vector3 point = new Vector3(aim.x + 0.5f + offset.X, 0f, aim.z + 0.5f + offset.Y);
                field.Schedule(VirtualFragmentHit.Ground(ArrivalTick(cell), point, i % 6 == 0));
            }
        }

        private static IEnumerable<IntVec3> CellsWithin(IntVec3 center, float radius, Map map)
        {
            int r = (int)MathF.Ceiling(radius);
            float r2 = radius * radius;
            for (int x = center.x - r; x <= center.x + r; x++)
                for (int z = center.z - r; z <= center.z + r; z++)
                {
                    var cell = new IntVec3(x, 0, z);
                    if (cell.InBounds(map) && (x - center.x) * (x - center.x) + (z - center.z) * (z - center.z) <= r2)
                        yield return cell;
                }
        }

        private static bool IsVirtualTarget(Thing thing)
        {
            if (thing is Pawn pawn) return !pawn.Dead;
            if (!(thing is Building building) || building is Building_UnexplodedOrdnance) return false;
            return building.def.useHitPoints && building.def.Fillage != FillCategory.Full && !(building is Mineable);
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
    /// One drawn bomblet. It falls from the opening point onto its cell, bursts as a single real bomblet, then leaves
    /// the duds it stands for as unexploded ordnance across its share of the footprint.
    /// </summary>
    public class Projectile_Submunition : Projectile_Explosive
    {
        private int duds;
        private ThingDef dudDef;
        private float dudSpread = 1f;
        private bool audible = true;

        public void Configure(int dudCount, ThingDef unexplodedDef, float spread, bool heard)
        {
            duds = Math.Max(0, dudCount);
            dudDef = unexplodedDef;
            dudSpread = Math.Max(1f, spread);
            audible = heard;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref duds, "submunitionDuds");
            Scribe_Defs.Look(ref dudDef, "submunitionDudDef");
            Scribe_Values.Look(ref dudSpread, "submunitionDudSpread", 1f);
            Scribe_Values.Look(ref audible, "submunitionAudible", true);
        }

        protected override void Explode()
        {
            Map map = Map;
            IntVec3 cell = Position;
            if (audible)
            {
                base.Explode();
            }
            else
            {
                // Hundreds of bursts in two seconds: most are seen but not heard, and do not shake the screen.
                ProjectileProperties properties = def.projectile;
                int damage = DamageAmount;
                float penetration = ArmorPenetration;
                Thing instigator = Launcher;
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
            if (map != null && cell.InBounds(map)) LeaveDuds(map, cell);
        }

        private void LeaveDuds(Map map, IntVec3 center)
        {
            for (int i = 0; i < duds && dudDef != null; i++)
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    Vector2 offset = ClusterWarheadModel.ScatterPoint(dudSpread, Rand.Value, Rand.Value);
                    IntVec3 cell = new IntVec3(center.x + (int)MathF.Round(offset.X), 0, center.z + (int)MathF.Round(offset.Y));
                    if (!UnexplodedOrdnanceUtility.CanLieAt(cell, map)) continue;
                    GenSpawn.Spawn(dudDef, cell, map, WipeMode.VanishOrMoveAside);
                    break;
                }
            }
        }
    }
}
