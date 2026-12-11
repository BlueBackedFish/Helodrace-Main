using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Helodrace.Ballistics;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Color = Waylith.Math.Color;

namespace Helodrace
{
    /// <summary>
    /// White-phosphorus burst (Docs/Cluster_Munitions_and_White_Phosphorus.md). The burster throws burning felt wedges
    /// and particles in all directions; each is a projectile that can strike a pawn or object on its way, sticks to
    /// what it hits and keeps burning, and burns on where it lands. The white smoke screen is the separate
    /// <see cref="HelodGasOnExplosionExtension"/>. Every figure is a game value [game].
    /// </summary>
    public sealed class WhitePhosphorusBurstExtension : DefModExtension
    {
        public ThingDef fragmentDef;
        public int fragmentCount = 16;
        /// <summary>Most wedges land between these radii, cells.</summary>
        public float innerRadius = 1f;
        public float outerRadius = 6f;

        public override IEnumerable<string> ConfigErrors()
        {
            if (fragmentDef?.projectile == null) yield return "White-phosphorus burst needs a projectile fragmentDef.";
            if (fragmentCount < 1 || outerRadius <= 0f) yield return "White-phosphorus burst needs fragments and a radius.";
        }
    }

    /// <summary>Burning wedge left on the ground or stuck to what a fragment struck.</summary>
    public sealed class WhitePhosphorusFragmentExtension : DefModExtension
    {
        public ThingDef groundFireDef;
        public HediffDef burnHediff;
        /// <summary>Severity of the burn hediff one fragment adds (1 is a wedge burning about 30 seconds).</summary>
        public float hediffSeverity = 0.6f;
        public float attachFireChance = 0.3f;
        public float attachFireSize = 0.3f;
    }

    [DefOf]
    public static class WhitePhosphorusDefOf
    {
        public static HediffDef HD_WhitePhosphorusBurn;

        static WhitePhosphorusDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(WhitePhosphorusDefOf));
        }
    }

    public static class WhitePhosphorusUtility
    {
        public static void Burst(ThingDef sourceDef, IntVec3 center, Map map, Thing instigator)
        {
            WhitePhosphorusBurstExtension burst = sourceDef?.GetModExtension<WhitePhosphorusBurstExtension>();
            if (burst?.fragmentDef == null || map == null || !center.InBounds(map)) return;
            UnityEngine.Vector3 origin = center.ToVector3Shifted();
            for (int i = 0; i < burst.fragmentCount; i++)
            {
                Vector2 offset = ClusterWarheadModel.RingPoint(burst.innerRadius, burst.outerRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(center.x + (int)MathF.Round(offset.X), 0, center.z + (int)MathF.Round(offset.Y));
                cell.x = Math.Clamp(cell.x, 0, map.Size.x - 1);
                cell.z = Math.Clamp(cell.z, 0, map.Size.z - 1);
                if (cell == center) continue;
                // A wall in the way stops the wedge on its face.
                LocalTargetInfo target = new LocalTargetInfo(cell);
                ThingDef coverDef = null;
                Thing wall = ModernWar.GrenadeExplosionEffectUtility.BlockingEdificeOnLine(center, cell, map);
                if (wall != null)
                {
                    target = new LocalTargetInfo(wall);
                    coverDef = wall.def;
                }
                var fragment = (Projectile)GenSpawn.Spawn(burst.fragmentDef, center, map);
                fragment.Launch(instigator, origin, target, target, ProjectileHitFlags.All, false, null, coverDef);
            }
        }

        /// <summary>Phosphorus stuck on a pawn: a burn now, and a burn hediff that keeps burning until it is out or tended.</summary>
        public static void StickToPawn(Pawn pawn, WhitePhosphorusFragmentExtension fragment, Thing instigator, int burnDamage)
        {
            if (pawn == null || pawn.Dead) return;
            if (burnDamage > 0)
                pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, burnDamage, 0f, -1f, instigator));
            if (pawn.Dead) return;
            HediffDef burnDef = fragment?.burnHediff ?? WhitePhosphorusDefOf.HD_WhitePhosphorusBurn;
            Hediff burning = pawn.health.hediffSet.GetFirstHediffOfDef(burnDef);
            float severity = fragment?.hediffSeverity ?? 0.6f;
            if (burning == null)
            {
                burning = HediffMaker.MakeHediff(burnDef, pawn);
                burning.Severity = severity;
                pawn.health.AddHediff(burning);
            }
            else burning.Severity += severity;
            if (fragment != null && Rand.Chance(fragment.attachFireChance))
                pawn.TryAttachFire(fragment.attachFireSize, instigator);
        }
    }

    /// <summary>A burning white-phosphorus wedge in flight, trailing white smoke.</summary>
    public class Projectile_WhitePhosphorusFragment : Projectile
    {
        private WhitePhosphorusFragmentExtension Fragment => def.GetModExtension<WhitePhosphorusFragmentExtension>();

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (Spawned && this.IsHashIntervalTick(4, delta) && Position.ShouldSpawnMotesAt(Map))
                FleckMaker.ThrowSmoke(DrawPos, Map, Rand.Range(0.35f, 0.55f));
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            IntVec3 cell = Position;
            WhitePhosphorusFragmentExtension fragment = Fragment;
            Thing instigator = Launcher;
            int damage = DamageAmount;
            base.Impact(hitThing, blockedByShield);
            if (map == null || !cell.InBounds(map) || blockedByShield) return;

            if (hitThing is Pawn pawn)
            {
                WhitePhosphorusUtility.StickToPawn(pawn, fragment, instigator, damage);
                return;
            }
            if (hitThing != null && !hitThing.Destroyed && hitThing.GetStatValue(StatDefOf.Flammability) > 0f
                && Rand.Chance(fragment?.attachFireChance ?? 0.3f))
                hitThing.TryAttachFire(fragment?.attachFireSize ?? 0.3f, instigator);
            if (fragment?.groundFireDef != null && cell.Standable(map) && !cell.GetTerrain(map).IsWater)
                GenSpawn.Spawn(fragment.groundFireDef, cell, map);
        }
    }

    /// <summary>
    /// A white-phosphorus wedge burning on the ground. It smokes, sheds sparks, sets light to what burns in its cell and
    /// burns whoever stands on it. Water does not put it out; it burns until the phosphorus is spent.
    /// </summary>
    public class WhitePhosphorusBurningFragment : ThingWithComps
    {
        private const int IntervalTicks = 60;
        private const float SmokePerInterval = 0.22f;
        private const float IgniteChance = 0.12f;
        private const float GroundFireChance = 0.04f;
        private const int StandingBurnDamage = 2;
        private const float StandingStickChance = 0.15f;

        private int ticksLeft = -1;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad) ticksLeft = Rand.Range(1500, 3300);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksLeft, "wpTicksLeft", -1);
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!Spawned) return;
            ticksLeft -= delta;
            if (ticksLeft <= 0)
            {
                Destroy();
                return;
            }
            if (!this.IsHashIntervalTick(IntervalTicks, delta)) return;

            Map map = Map;
            IntVec3 cell = Position;
            float strength = Math.Clamp(ticksLeft / 1500f, 0.35f, 1f);
            if (HelodGasDefOf.HD_WhitePhosphorusSmokeGrid != null)
                HelodGasStore.AddGas(cell, map, HelodGasDefOf.HD_WhitePhosphorusSmokeGrid, SmokePerInterval * strength);

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = things.Count - 1; i >= 0; i--)
            {
                Thing thing = things[i];
                if (thing == this || thing is Fire || thing.Destroyed) continue;
                if (thing is Pawn pawn)
                {
                    if (pawn.Dead) continue;
                    pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, StandingBurnDamage, 0f, -1f, this));
                    if (Rand.Chance(StandingStickChance))
                        WhitePhosphorusUtility.StickToPawn(pawn, null, this, 0);
                }
                else if (thing.def.category != ThingCategory.Ethereal && thing.GetStatValue(StatDefOf.Flammability) > 0f
                    && Rand.Chance(IgniteChance * strength))
                {
                    thing.TryAttachFire(0.25f, this);
                }
            }
            if (Rand.Chance(GroundFireChance * strength)) FireUtility.TryStartFireIn(cell, map, 0.2f, this);

            if (cell.ShouldSpawnMotesAt(map))
            {
                // Camera-dependent visual rolls must not perturb gameplay RNG.
                Rand.PushState((cell.GetHashCode() * 397) ^ Find.TickManager.TicksGame);
                try
                {
                    WhitePhosphorusEmbers.SpawnDriftingFleck(cell, map, HelodGasFleckDefOf.HD_WhitePhosphorusSpark,
                        Rand.Range(0.34f, 0.52f), new Color(Rand.Range(1.55f, 2.05f), Rand.Range(0.82f, 1.18f), Rand.Range(0.18f, 0.42f), 1f));
                    if (Rand.Chance(0.5f))
                        WhitePhosphorusEmbers.SpawnDriftingFleck(cell, map, HelodGasFleckDefOf.HD_WhitePhosphorusEmber,
                            Rand.Range(0.72f, 1.05f), new Color(Rand.Range(1.20f, 1.75f), Rand.Range(0.42f, 0.78f), Rand.Range(0.08f, 0.20f), 1f));
                    FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), map, Rand.Range(0.7f, 1.1f) * strength);
                }
                finally
                {
                    Rand.PopState();
                }
            }
        }
    }

    /// <summary>
    /// Phosphorus stuck to the body. Severity is the phosphorus left; it burns the outer body every few seconds until it
    /// is spent. Tending scrapes it off and covers the wounds.
    /// </summary>
    public class Hediff_WhitePhosphorusBurn : HediffWithComps
    {
        private const int BurnIntervalTicks = 90;
        /// <summary>Severity spent per tick: one wedge's worth (severity 1) burns for about 30 seconds.</summary>
        private const float SeverityPerTick = 1f / 1800f;

        private int ticksToBurn = BurnIntervalTicks;

        public override bool ShouldRemove => base.ShouldRemove || Severity <= 0f;
        public override float TendPriority => 2f;
        public override bool TendableNow(bool ignoreTimer = false) => pawn != null && !pawn.Dead;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksToBurn, "wpTicksToBurn", BurnIntervalTicks);
        }

        public override void PostTickInterval(int delta)
        {
            base.PostTickInterval(delta);
            if (pawn == null || pawn.Dead) return;
            Severity -= SeverityPerTick * delta;
            ticksToBurn -= delta;
            if (ticksToBurn > 0 || Severity <= 0f) return;
            ticksToBurn = BurnIntervalTicks;
            int damage = Math.Max(1, (int)MathF.Round(Rand.Range(1f, 2.5f) * Math.Clamp(Severity, 0.5f, 2f)));
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, damage, 0f, -1f));
        }

        public override void Tended(float quality, float maxQuality, int batchPosition = 0)
        {
            base.Tended(quality, maxQuality, batchPosition);
            Severity = 0f;
        }
    }

    // The burst goes off with the explosion of a projectile or of an item cooking off.
    [HarmonyPatch(typeof(Projectile_Explosive), "Explode")]
    internal static class Patch_WhitePhosphorusBurst_Projectile
    {
        private static void Prefix(Projectile_Explosive __instance)
        {
            if (__instance.def.HasModExtension<WhitePhosphorusBurstExtension>())
                WhitePhosphorusUtility.Burst(__instance.def, __instance.Position, __instance.Map, __instance.Launcher ?? __instance);
        }
    }

    [HarmonyPatch]
    internal static class Patch_WhitePhosphorusBurst_CompExplosive
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(CompExplosive), "Detonate");

        private static void Prefix(CompExplosive __instance, Map map)
        {
            Thing parent = __instance?.parent;
            if (parent == null || !parent.def.HasModExtension<WhitePhosphorusBurstExtension>()) return;
            WhitePhosphorusUtility.Burst(parent.def, parent.PositionHeld, map ?? parent.MapHeld, parent);
        }
    }
}
