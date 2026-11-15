using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;

namespace Helodrace.Airdrop
{
    // Flight settings of an air resupply aircraft (DefModExtension on its ThingDef).
    public class AirResupplyFlightProperties : DefModExtension
    {
        // Ground speed in tiles per second at normal game speed.
        public float speed = 24f;
        // Length of the aircraft sprite in tiles (nose up in the texture).
        public float drawSize = 19f;
        // Ground distance from the sprite centre back to the cargo door.
        public float doorOffset = 6f;
        // Extra distance beyond the map edge where the aircraft appears and disappears.
        public float edgeMargin = 4f;
        public float shadowAlpha = .22f;

        public float TilesPerTick => speed / GenTicks.TicksPerRealSecond;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (speed <= 0) yield return "speed must be positive.";
            if (drawSize <= 0) yield return "drawSize must be positive.";
        }
    }

    // A transport aircraft that crosses the map in a straight line at drop height, releases its cargo as a
    // stick of parachute bundles over the target and flies off the far edge. It never lands.
    public class AirResupplyAircraft : ThingWithComps, IThingHolder
    {
        private ThingOwner<Thing> cargo;
        private IntVec3 target;
        private float heading;
        private Vector3 ground;
        private float releaseAt, exitAt, travelled;
        private bool released, freeFall;

        public AirResupplyAircraft() { cargo = new ThingOwner<Thing>(this, false, LookMode.Deep); }

        public AirResupplyFlightProperties Flight => def.GetModExtension<AirResupplyFlightProperties>();
        public ThingOwner<Thing> Cargo => cargo;
        public IntVec3 Target => target;
        public float Heading => heading;
        public bool Released => released;
        // Padded bundles dropped without parachutes instead of parachute bundles.
        public bool FreeFall { get => freeFall; set => freeFall = value; }
        // Flat ground point under the sprite centre.
        public Vector3 Ground => ground;
        public Vector3 Forward => AirResupply.Forward(heading);
        public Vector3 DoorGround => ground - Forward * Flight.doorOffset;
        // Distance flown since entering, and where along the track the drop and the exit happen.
        public float Travelled => travelled;
        public float ReleaseAt => releaseAt;
        public float ExitAt => exitAt;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref cargo, "resupplyCargo", this);
            Scribe_Values.Look(ref target, "target");
            Scribe_Values.Look(ref heading, "heading");
            NativeVectorScribe.Look(ref ground, "ground");
            Scribe_Values.Look(ref releaseAt, "releaseAt");
            Scribe_Values.Look(ref exitAt, "exitAt");
            Scribe_Values.Look(ref travelled, "travelled");
            Scribe_Values.Look(ref released, "released");
            Scribe_Values.Look(ref freeFall, "freeFall");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && cargo == null) cargo = new ThingOwner<Thing>(this, false, LookMode.Deep);
        }

        // Lays out the straight track across the map through target. Called once, right after spawning.
        public void Plan(IntVec3 dropCell, float headingDegrees)
        {
            var flight = Flight;
            target = dropCell;
            heading = (headingDegrees % 360 + 360) % 360;
            Vector3 forward = Forward;
            Vector3 center = dropCell.ToVector3Shifted().ToNative(); center.Y = 0;
            // The whole sprite and its shadow start and end outside the map.
            float margin = flight.drawSize / 2 + ParachuteDropMotion.InitialHeight + flight.edgeMargin;
            float back = AirResupply.DistanceToEdge(Map, center, -forward) + margin;
            float ahead = AirResupply.DistanceToEdge(Map, center, forward) + margin;
            ground = center - forward * back;
            int bundles = ParachuteDropUtility.BundleCountEstimate(cargo);
            // The door reaches the first bundle's release point DefaultReleaseDistance short of its landing point.
            float firstRelease = back - ParachuteDropUtility.HalfStickLength(bundles) - ParachuteDropUtility.DefaultReleaseDistance;
            releaseAt = Math.Max(0, firstRelease + flight.doorOffset);
            exitAt = back + ahead;
            travelled = 0;
            released = false;
            SyncPosition();
        }

        protected override void Tick()
        {
            base.Tick();
            float step = Flight.TilesPerTick;
            ground += Forward * step;
            travelled += step;
            if (!released && travelled >= releaseAt) Release();
            if (travelled >= exitAt) { Destroy(DestroyMode.Vanish); return; }
            SyncPosition();
        }

        private void Release()
        {
            released = true;
            if (cargo.Count == 0) return;
            var things = cargo.ToList();
            foreach (Thing thing in things) cargo.Remove(thing);
            // Bundles leave the door one stick spacing apart along the track.
            float speed = Flight.TilesPerTick;
            int interval = Math.Max(1, (int)MathF.Round(ParachuteDropUtility.StickSpacing / speed));
            ParachuteDropUtility.Drop(Map, target, things, heading, DoorGround, speed, interval, freeFall);
        }

        // Keeps the Thing's cell inside the map so it stays registered and drawn while its sprite is visible.
        private void SyncPosition()
        {
            IntVec3 cell = new IntVec3((int)MathF.Floor(ground.X), 0, (int)MathF.Floor(ground.Z)).ClampInsideMap(Map);
            if (cell != Position) Position = cell;
        }

        protected override void DrawAt(UnityEngine.Vector3 gameDrawLoc, bool flip = false)
        {
            var flight = Flight;
            Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading * Mathf.Deg2Rad);
            Vector3 scale = new Vector3(flight.drawSize, 1, flight.drawSize);
            // Shadow on the ground, then the aircraft at drop height (height reads as northward screen shift).
            Vector3 shadow = new Vector3(ground.X, AltitudeLayer.Shadows.AltitudeFor(), ground.Z);
            Graphics.DrawMesh(MeshPool.plane10, Transform(shadow, yaw, scale).ToGame(),
                MaterialPool.MatFrom(def.graphicData.texPath, ShaderDatabase.Transparent, new Color(0, 0, 0, flight.shadowAlpha).ToGame()), 0);
            Vector3 air = ground + ParachuteRig.Project(Vector3.UnitY * ParachuteDropMotion.InitialHeight);
            air.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            Graphics.DrawMesh(MeshPool.plane10, Transform(air, yaw, scale).ToGame(), Graphic.MatSingleFor(this), 0);
        }

        private static Matrix4x4 Transform(Vector3 position, Quaternion rotation, Vector3 scale) =>
            Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);

        public ThingOwner GetDirectlyHeldThings() => cargo;
        public void GetChildHolders(List<IThingHolder> children) => ThingOwnerUtility.AppendThingHoldersFromThings(children, cargo);
    }

    public static class AirResupply
    {
        public static ThingDef AircraftDef => DefDatabase<ThingDef>.GetNamed("HD_AirResupplyAircraft");

        public static Vector3 Forward(float headingDegrees) =>
            new Vector3(MathF.Sin(headingDegrees * Mathf.Deg2Rad), 0, MathF.Cos(headingDegrees * Mathf.Deg2Rad));

        // Ground distance from point along direction until it leaves the map rectangle.
        public static float DistanceToEdge(Map map, Vector3 point, Vector3 direction)
        {
            float best = float.MaxValue;
            if (MathF.Abs(direction.X) > 1e-5f) best = Math.Min(best, ((direction.X > 0 ? map.Size.x : 0) - point.X) / direction.X);
            if (MathF.Abs(direction.Z) > 1e-5f) best = Math.Min(best, ((direction.Z > 0 ? map.Size.z : 0) - point.Z) / direction.Z);
            return Math.Max(0, best);
        }

        // Sends a transport across the map that drops things (unspawned items) by parachute on target and
        // flies on. Without a heading the approach direction is random. freeFall drops padded bundles
        // without parachutes.
        public static AirResupplyAircraft Send(Map map, IntVec3 target, IEnumerable<Thing> things, float? headingDegrees = null,
            bool freeFall = false)
        {
            if (map == null || !target.InBounds(map)) return null;
            var aircraft = (AirResupplyAircraft)ThingMaker.MakeThing(AircraftDef);
            foreach (Thing thing in things.Where(t => t != null && !(t is Pawn)).ToList())
                aircraft.Cargo.TryAdd(thing, false);
            aircraft.FreeFall = freeFall;
            GenSpawn.Spawn(aircraft, target, map);
            aircraft.Plan(target, headingDegrees ?? Rand.Range(0f, 360f));
            return aircraft;
        }

        // Stacks no larger than the item's stack limit, ready to hand to Send.
        public static IEnumerable<Thing> Stacks(ThingDef def, int count)
        {
            while (count > 0)
            {
                Thing thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                thing.stackCount = Math.Min(count, def.stackLimit);
                count -= thing.stackCount;
                yield return thing;
            }
        }

        [DebugAction("Helodrace", "Air resupply (C-17)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugSend() => Send(Find.CurrentMap, UI.MouseCell(), DebugSupplies());

        [DebugAction("Helodrace", "Air resupply free drop (C-17)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugSendFreeDrop() => Send(Find.CurrentMap, UI.MouseCell(), DebugSupplies(), freeFall: true);

        private static IEnumerable<Thing> DebugSupplies() =>
            Stacks(ThingDefOf.Steel, 1500).Concat(Stacks(ThingDefOf.MealSurvivalPack, 60))
                .Concat(Stacks(ThingDefOf.MedicineIndustrial, 30)).Concat(Stacks(ThingDefOf.ComponentIndustrial, 20));
    }
}
