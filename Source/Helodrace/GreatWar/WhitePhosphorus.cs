using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Helodrace.Ballistics;
using RimWorld;
using Verse;
using Verse.Sound;
using Vector2 = System.Numerics.Vector2;
using Color = Waylith.Math.Color;
using Graphics = UnityEngine.Graphics;
using Material = UnityEngine.Material;

namespace Helodrace
{
    /// <summary>
    /// White-phosphorus burst (Docs/Cluster_Munitions_and_White_Phosphorus.md). The burster throws burning felt wedges
    /// and particles in all directions; each is a projectile that trails dense white smoke, sticks to what it hits and
    /// keeps burning, skips along the ground and burns where it stops. Shells with <see cref="airburstHeight"/> burst
    /// above the target and the wedges fall as streamers. The burst itself makes no smoke: the screen
    /// (<see cref="HelodGasOnExplosionExtension"/>'s gas) is shed by every wedge from where it is in the air, more as
    /// it falls, and then by the wedges burning on the ground.
    /// Every figure is a game value [game].
    /// </summary>
    public sealed class WhitePhosphorusBurstExtension : DefModExtension
    {
        public ThingDef fragmentDef;
        public int fragmentCount = 16;
        /// <summary>Most wedges land between these radii, cells.</summary>
        public float innerRadius = 1f;
        public float outerRadius = 6f;
        /// <summary>
        /// Height the streamers of an airburst fall, cells; 0 bursts on impact. The shell flies and is drawn as any shell;
        /// the streamers leave the point where it is drawn when the fuze functions and fall this far down the screen onto
        /// the ring around the target.
        /// </summary>
        public float airburstHeight;
        /// <summary>Fragment def of the falling streamers of an airburst; null uses <see cref="fragmentDef"/>.</summary>
        public ThingDef streamerDef;
        /// <summary>The fuze functions this many ticks before the shell would reach the ground.</summary>
        public int airburstLeadTicks = 10;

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
        /// <summary>Hops a wedge makes along the ground before it stops and burns.</summary>
        public IntRange bounces = new IntRange(1, 2);
        /// <summary>Length of the first hop, cells; later hops shorten.</summary>
        public FloatRange bounceDistance = new FloatRange(1f, 2.4f);
        public float bounceHeight = 0.45f;
        /// <summary>A landing wedge strikes the nearest person within this many cells of where it comes down...</summary>
        public float directHitRadius = 1.5f;
        /// <summary>...with this chance (scaled by body size, 0.5-1.5).</summary>
        public float directHitChance = 0.6f;
        /// <summary>Glow drawn with a wedge in flight, centred on it, so that the spread shows from far out.</summary>
        public string haloTexPath;
        public float haloSize = 1.9f;
        /// <summary>
        /// Glow colour; components above 1 brighten the additive glow. Orange like the vanilla fire texture the wedges
        /// burn with on the ground, at the same peak brightness as before (red 1.6).
        /// </summary>
        public Color haloColor = new Color(1.6f, 1.0f, 0.45f, 1f);
    }

    [DefOf]
    public static class WhitePhosphorusDefOf
    {
        public static HediffDef HD_WhitePhosphorusBurn;
        public static FleckDef HD_WhitePhosphorusTrailSmoke;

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

        /// <summary>
        /// Airburst: the wedges leave <paramref name="drawnBurstPoint"/>, where the shell is drawn when it bursts, and
        /// fall <paramref name="height"/> cells down the screen as streamers onto the ring around <paramref name="center"/>.
        /// Each is launched from the ground point under its start, <paramref name="height"/> below on the screen, so it is
        /// first drawn exactly at the shell.
        /// </summary>
        public static void AirBurst(ThingDef sourceDef, IntVec3 center, UnityEngine.Vector3 drawnBurstPoint, float height,
            Map map, Thing instigator)
        {
            WhitePhosphorusBurstExtension burst = sourceDef?.GetModExtension<WhitePhosphorusBurstExtension>();
            ThingDef streamerDef = burst?.streamerDef ?? burst?.fragmentDef;
            if (streamerDef == null || map == null || !center.InBounds(map)) return;
            height = Math.Max(0f, height);
            UnityEngine.Vector3 burstPoint = drawnBurstPoint;
            burstPoint.z -= height;
            IntVec3 burstCell = burstPoint.ToIntVec3();
            if (!burstCell.InBounds(map)) burstCell = center;
            for (int i = 0; i < burst.fragmentCount; i++)
            {
                Vector2 offset = ClusterWarheadModel.ScatterPoint(burst.outerRadius, Rand.Value, Rand.Value);
                IntVec3 cell = new IntVec3(center.x + (int)MathF.Round(offset.X), 0, center.z + (int)MathF.Round(offset.Y));
                cell.x = Math.Clamp(cell.x, 0, map.Size.x - 1);
                cell.z = Math.Clamp(cell.z, 0, map.Size.z - 1);
                var fragment = (Projectile_WhitePhosphorusFragment)GenSpawn.Spawn(streamerDef, burstCell, map);
                fragment.SetFall(height);
                fragment.Launch(instigator, burstPoint, cell, cell, ProjectileHitFlags.All);
            }
        }

        /// <summary>White-phosphorus smoke screen gas added to one cell (0..1 of a full cell).</summary>
        public static void EmitSmoke(IntVec3 cell, Map map, float amount)
        {
            if (HelodGasDefOf.HD_WhitePhosphorusSmokeGrid != null)
                HelodGasStore.AddGas(cell, map, HelodGasDefOf.HD_WhitePhosphorusSmokeGrid, amount);
        }

        /// <summary>Dense white smoke shed by burning phosphorus, drawn at <paramref name="drawPosition"/>.</summary>
        public static void ThrowTrailSmoke(UnityEngine.Vector3 drawPosition, Map map, float scale)
        {
            FleckDef smoke = WhitePhosphorusDefOf.HD_WhitePhosphorusTrailSmoke;
            if (smoke == null || map == null || !drawPosition.ToIntVec3().ShouldSpawnMotesAt(map)) return;
            FleckCreationData data = FleckMaker.GetDataStatic(drawPosition, map, smoke, scale);
            data.rotation = Rand.Range(0f, 360f);
            data.rotationRate = Rand.Range(-30f, 30f);
            data.velocityAngle = Rand.Range(-30f, 30f);
            data.velocitySpeed = Rand.Range(0.12f, 0.3f);
            map.flecks.CreateFleck(data);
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

    /// <summary>
    /// A burning white-phosphorus wedge in flight, trailing dense white smoke. A streamer from an airburst falls from
    /// its burst height; a wedge that lands on open ground skips on in short hops before it stops and burns.
    /// </summary>
    public class Projectile_WhitePhosphorusFragment : Projectile
    {
        private const float LandingSmokePerBounce = 0.3f;
        private const int AirSmokeIntervalTicks = 4;
        /// <summary>Screen gas shed in flight into the cell under the wedge: little at first, more as it falls.</summary>
        private const float AirSmokeBase = 0.03f;
        private const float AirSmokeRamp = 0.30f;

        private float fallHeight;
        private float hopHeight;
        private int bouncesLeft = -1;
        private int bounceIndex;

        private WhitePhosphorusFragmentExtension Fragment => def.GetModExtension<WhitePhosphorusFragmentExtension>();

        /// <summary>Drawn height above the ground at launch, falling to zero on landing.</summary>
        public void SetFall(float height) => fallHeight = Math.Max(0f, height);

        private void SetHop(float height, int remaining, int index)
        {
            hopHeight = Math.Max(0f, height);
            bouncesLeft = Math.Max(0, remaining);
            bounceIndex = index;
        }

        /// <summary>Drawn height above the ground now, cells.</summary>
        public float Height
        {
            get
            {
                float t = Math.Clamp(DistanceCoveredFraction, 0f, 1f);
                return fallHeight * (1f - t * t) + hopHeight * 4f * t * (1f - t);
            }
        }

        public override UnityEngine.Vector3 DrawPos
        {
            get
            {
                UnityEngine.Vector3 pos = base.DrawPos;
                pos.z += Height;
                return pos;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref fallHeight, "wpFallHeight");
            Scribe_Values.Look(ref hopHeight, "wpHopHeight");
            Scribe_Values.Look(ref bouncesLeft, "wpBouncesLeft", -1);
            Scribe_Values.Look(ref bounceIndex, "wpBounceIndex");
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!Spawned) return;
            Map map = Map;
            if (this.IsHashIntervalTick(AirSmokeIntervalTicks, delta) && Position.InBounds(map) && !Position.Roofed(map))
            {
                float t = Math.Clamp(DistanceCoveredFraction, 0f, 1f);
                WhitePhosphorusUtility.EmitSmoke(Position, map, AirSmokeBase + AirSmokeRamp * t * t);
            }
            if (!this.IsHashIntervalTick(2, delta)) return;
            UnityEngine.Vector3 drawn = DrawPos;
            float scale = bounceIndex == 0 ? Rand.Range(0.55f, 0.85f) : Rand.Range(0.4f, 0.6f);
            WhitePhosphorusUtility.ThrowTrailSmoke(drawn, map, scale);
            if (!drawn.ToIntVec3().ShouldSpawnMotesAt(map)) return;
            // Camera-only rolls must not perturb gameplay RNG.
            Rand.PushState(thingIDNumber ^ Find.TickManager.TicksGame);
            try
            {
                if (Rand.Chance(0.3f)) FleckMaker.ThrowMicroSparks(drawn, map);
            }
            finally
            {
                Rand.PopState();
            }
        }

        private Material haloMaterial;
        private System.Numerics.Vector3 lastDrawLoc;
        private bool drawnBefore;
        private float heading;

        /// <summary>
        /// The burning wedge is a spark streak turned to the way it moves on the screen (<see cref="SparkHeading"/>),
        /// with its glow drawn in the same frame at the same point so the two never drift apart.
        /// </summary>
        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            System.Numerics.Vector3 at = drawLoc.ToNative();
            at.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            WhitePhosphorusFragmentExtension fragment = Fragment;
            if (fragment?.haloTexPath != null && fragment.haloSize > 0f)
            {
                haloMaterial ??= MaterialPool.MatFrom(fragment.haloTexPath, ShaderDatabase.MoteGlow, fragment.haloColor.ToGame());
                // A slow flicker from the thing's id and the clock; no RNG in drawing.
                float flicker = 0.9f + 0.1f * MathF.Sin((Find.TickManager.TicksGame + thingIDNumber * 7) * 0.9f);
                float size = fragment.haloSize * (bounceIndex == 0 ? 1f : 0.7f) * flicker;
                Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(at, System.Numerics.Quaternion.Identity,
                    new System.Numerics.Vector3(size, 1f, size)).ToGame(), haloMaterial, 0);
            }
            at.Y += 0.01f;
            System.Numerics.Vector3 now = drawLoc.ToNative();
            heading = drawnBefore
                ? SparkHeading.Toward(lastDrawLoc, now, heading)
                : SparkHeading.Toward(now, destination.ToNative(), heading);
            lastDrawLoc = now;
            drawnBefore = true;
            UnityEngine.Vector2 drawSize = def.graphicData?.drawSize ?? UnityEngine.Vector2.one;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(at, SparkHeading.Rotation(heading),
                new System.Numerics.Vector3(drawSize.x, 1f, drawSize.y)).ToGame(), Graphic.MatSingleFor(this), 0);
        }

        /// <summary>Where the wedge was first drawn: its launch point raised by its fall height.</summary>
        public UnityEngine.Vector3 StartDrawPos
        {
            get
            {
                UnityEngine.Vector3 pos = origin;
                pos.z += fallHeight;
                return pos;
            }
        }

        /// <summary>Heading the streak is drawn at, degrees (RimWorld rotation).</summary>
        public float DrawnHeading => heading;

        protected override void ImpactSomething()
        {
            Map map = Map;
            // Wedges falling on a roof burn out up there instead of breaking it.
            if (def.projectile.flyOverhead && map != null && Position.InBounds(map) && Position.Roofed(map))
            {
                WhitePhosphorusUtility.ThrowTrailSmoke(ExactPosition, map, 1.2f);
                Destroy();
                return;
            }

            // Burning phosphorus splashes and sticks: a wedge coming down beside someone often catches them.
            WhitePhosphorusFragmentExtension fragment = Fragment;
            if (map != null && fragment != null && fragment.directHitRadius > 0f)
            {
                Pawn nearest = null;
                float best = float.MaxValue;
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, fragment.directHitRadius, true))
                {
                    if (!cell.InBounds(map)) continue;
                    Pawn pawn = cell.GetFirstPawn(map);
                    if (pawn == null || pawn.Dead) continue;
                    float distance = cell.DistanceToSquared(Position);
                    if (distance < best && (cell == Position || !cell.Roofed(map)))
                    {
                        best = distance;
                        nearest = pawn;
                    }
                }
                if (nearest != null && Rand.Chance(fragment.directHitChance * Math.Clamp(nearest.BodySize, 0.5f, 1.5f)))
                {
                    Impact(nearest);
                    return;
                }
            }
            base.ImpactSomething();
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            IntVec3 cell = Position;
            WhitePhosphorusFragmentExtension fragment = Fragment;
            Thing instigator = Launcher;
            int damage = DamageAmount;
            UnityEngine.Vector3 from = origin;
            UnityEngine.Vector3 landing = ExactPosition;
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
            if (hitThing == null && TryBounce(map, cell, from, landing, fragment, instigator)) return;
            if (fragment?.groundFireDef != null && cell.Standable(map) && !cell.GetTerrain(map).IsWater)
                GenSpawn.Spawn(fragment.groundFireDef, cell, map);
        }

        /// <summary>Skips on along the ground in the direction of travel; false when the wedge stops here.</summary>
        private bool TryBounce(Map map, IntVec3 cell, UnityEngine.Vector3 from, UnityEngine.Vector3 landing,
            WhitePhosphorusFragmentExtension fragment, Thing instigator)
        {
            if (fragment == null) return false;
            if (bouncesLeft < 0) bouncesLeft = fragment.bounces.RandomInRange;
            if (bouncesLeft <= 0 || !cell.Standable(map) || cell.GetTerrain(map).IsWater) return false;

            Vector2 travel = new Vector2(landing.x - from.x, landing.z - from.z);
            if (travel.LengthSquared() < 0.01f)
            {
                float angle = Rand.Range(0f, MathF.PI * 2f);
                travel = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            }
            // Each hop turns a little and is shorter than the last.
            float turn = Rand.Range(-0.45f, 0.45f);
            travel = Vector2.Normalize(travel);
            travel = new Vector2(travel.X * MathF.Cos(turn) - travel.Y * MathF.Sin(turn),
                travel.X * MathF.Sin(turn) + travel.Y * MathF.Cos(turn));
            float distance = fragment.bounceDistance.RandomInRange / (1f + bounceIndex);
            IntVec3 next = new IntVec3((int)MathF.Floor(landing.x + travel.X * distance), 0,
                (int)MathF.Floor(landing.z + travel.Y * distance));
            if (next == cell || !next.InBounds(map) || !next.Standable(map)
                || ModernWar.GrenadeExplosionEffectUtility.BlockingEdificeOnLine(cell, next, map) != null)
                return false;

            FleckMaker.ThrowMicroSparks(landing, map);
            WhitePhosphorusUtility.EmitSmoke(cell, map, LandingSmokePerBounce);
            var hop = (Projectile_WhitePhosphorusFragment)GenSpawn.Spawn(def, cell, map);
            hop.SetHop(fragment.bounceHeight / (1f + bounceIndex), bouncesLeft - 1, bounceIndex + 1);
            hop.Launch(instigator, landing, next, next, ProjectileHitFlags.All);
            return true;
        }
    }

    /// <summary>
    /// A white-phosphorus shell. With an airburst height the fuze functions just above the target: no blast on the
    /// ground and no smoke at the burst; the burster scatters the wedges as falling streamers and the screen rises
    /// where they land.
    /// </summary>
    public class Projectile_WhitePhosphorusShell : Projectile_Explosive
    {
        private WhitePhosphorusBurstExtension Burst => def.GetModExtension<WhitePhosphorusBurstExtension>();

        /// <summary>
        /// Where the shell is drawn now, as <see cref="Projectile.DrawAt"/> draws it: its ground point raised by the
        /// def's arc (none for the white-phosphorus shells). The airburst starts its streamers here.
        /// </summary>
        public UnityEngine.Vector3 ShellDrawPoint
        {
            get
            {
                UnityEngine.Vector3 pos = ExactPosition;
                float arc = def.projectile.arcHeightFactor;
                float span = (destination - origin).MagnitudeHorizontalSquared();
                if (arc * arc > span * 0.2f * 0.2f) arc = (float)Math.Sqrt(span) * 0.2f;
                if (arc > 0f) pos.z += arc * GenMath.InverseParabola(DistanceCoveredFractionArc);
                return pos;
            }
        }

        protected override void TickInterval(int delta)
        {
            WhitePhosphorusBurstExtension burst = Burst;
            if (Spawned && burst != null && burst.airburstHeight > 0f && ticksToImpact <= burst.airburstLeadTicks)
            {
                Explode();
                return;
            }
            base.TickInterval(delta);
        }

        protected override void Explode()
        {
            WhitePhosphorusBurstExtension burst = Burst;
            if (burst == null || burst.airburstHeight <= 0f)
            {
                base.Explode();
                return;
            }

            Map map = Map;
            IntVec3 aim = DestinationCell;
            UnityEngine.Vector3 drawn = ShellDrawPoint;
            Thing instigator = Launcher ?? this;
            Destroy();
            if (map == null || !aim.InBounds(map)) return;

            // Flash and sparks only: the smoke comes from the falling and burning phosphorus.
            def.projectile.soundExplode?.PlayOneShot(new TargetInfo(aim, map));
            FleckMaker.Static(drawn, map, FleckDefOf.ExplosionFlash, 6f);
            FleckMaker.ThrowMicroSparks(drawn, map);
            WhitePhosphorusUtility.AirBurst(def, aim, drawn, burst.airburstHeight, map, instigator);
        }
    }

    /// <summary>
    /// A white-phosphorus wedge burning on the ground. It smokes, sheds sparks, sets light to what burns in its cell and
    /// burns whoever stands on it. Water does not put it out; it burns until the phosphorus is spent.
    /// </summary>
    public class WhitePhosphorusBurningFragment : ThingWithComps
    {
        private const int IntervalTicks = 60;
        private const int SmokeIntervalTicks = 20;
        /// <summary>Over its first ten seconds on the ground the wedge burns up from a slow start to its hardest.</summary>
        private const int FastSmokeTicks = 600;
        private const float StartSmokePerInterval = 0.12f;
        private const float FastSmokePerInterval = 0.45f;
        private const float SmokePerInterval = 0.18f;
        private const float IgniteChance = 0.12f;
        private const float GroundFireChance = 0.04f;
        private const int StandingBurnDamage = 2;
        private const float StandingStickChance = 0.15f;

        private int ticksLeft = -1;
        private int ticksBurnt;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad) ticksLeft = Rand.Range(1500, 3300);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksLeft, "wpTicksLeft", -1);
            Scribe_Values.Look(ref ticksBurnt, "wpTicksBurnt");
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!Spawned) return;
            ticksLeft -= delta;
            ticksBurnt += delta;
            if (ticksLeft <= 0)
            {
                Destroy();
                return;
            }

            Map map = Map;
            IntVec3 cell = Position;
            float strength = Math.Clamp(ticksLeft / 1500f, 0.35f, 1f);
            if (this.IsHashIntervalTick(SmokeIntervalTicks, delta))
                WhitePhosphorusUtility.EmitSmoke(cell, map,
                    (ticksBurnt < FastSmokeTicks
                        ? StartSmokePerInterval + (FastSmokePerInterval - StartSmokePerInterval) * ticksBurnt / FastSmokeTicks
                        : SmokePerInterval) * strength);
            if (!this.IsHashIntervalTick(IntervalTicks, delta)) return;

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
                    WhitePhosphorusUtility.ThrowTrailSmoke(cell.ToVector3Shifted(), map, Rand.Range(0.8f, 1.2f) * strength);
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
