using System;
using System.Collections.Generic;
using HarmonyLib;
using Helodrace.Ballistics;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// CQ-10B SnowGoose unmanned cargo autogyro (Docs/CQ10B_SnowGoose.md). Parked it is a building with a cargo hold
    /// loaded through the vanilla transport-pod loading (items only, no pawns) and a kerosene tank refuelled wherever it
    /// stands. Sent to a cell on this or another open map, it pre-rotates its rotor, rolls forward to lift off, flies
    /// there (crossing the world as a <see cref="SnowGooseTransit"/>), glides in, rolls out, parks and sets its cargo
    /// down beside it. It stays there until it is sent again. All numbers are map/world units [game].
    /// </summary>
    public static class SnowGoose
    {
        public const string BuildingDefName = "HD_CQ10BSnowGoose";
        public const string FlyingDefName = "HD_CQ10B_Flying";
        public const string TransitDefName = "HD_CQ10BTransit";
        public const string TexRoot = "Weapons/ModernWar/Drones/CQ10B/";
        public const string ShadowTexPath = TexRoot + "HD_CQ10B_Shadow";
        public const string RotorShadowTexPath = TexRoot + "HD_CQ10B_RotorShadow";

        /// <summary>
        /// Direction sprites (ArtSource/CQ10BSnowGoose/render_directions.py): 54 deg elevation views east / north / south
        /// (west is east mirrored), a 6.5-cell canvas centred on the model point 2 m above the ground under the rotor hub.
        /// </summary>
        public const float DrawCells = 6.5f;
        /// <summary>The canvas centre sits this far north of the ground point under the hub: 2 m x cos 54 deg / 1.3545 m.</summary>
        public const float AnchorLiftCells = 0.868f;
        /// <summary>Straight-down shadow textures: 6 cells centred on the hub (game_sprites.json), squashed north-south by sin 54 deg.</summary>
        public const float ShadowCells = 6f;
        public const float GroundDepthScale = 0.809f;
        public const int RotorFlyFrames = 4;
        public const float RotorFrameDegrees = 30f;
        /// <summary>Headings within this many degrees of east or west use the side sprite; the rest turn the north or south sprite.</summary>
        public const float SideBandDegrees = 10f;

        /// <summary>One knot in cells per tick: the C-17 resupply flight's 24 cells per second is 150 kn.</summary>
        public const float Knot = 24f / 60f / 150f;
        /// <summary>Cruise on a map: 1.2 times the first version's 0.15 cells per tick (10.8 cells per second, user 2026-11-25).</summary>
        public const float CruiseSpeed = 0.18f;
        /// <summary>Lift-off at 20 kn on a pre-rotated rotor, touchdown at 18 kn.</summary>
        public const float LiftoffSpeed = 20f * Knot;
        public const float TouchdownSpeed = 18f * Knot;
        /// <summary>Ground roll to lift-off, cells (13.5 m).</summary>
        public const float TakeoffRollCells = 10f;
        /// <summary>Ground roll after touchdown, cells (4 m).</summary>
        public const float RolloutCells = 3f;
        /// <summary>Final approach glide from cruise height, cells (about 8 deg).</summary>
        public const float ApproachCells = 30f;
        public const float AirAcceleration = 0.0004f;
        /// <summary>Slowing down on the final approach, cells per tick per tick.</summary>
        public const float ApproachDeceleration = 0.0008f;
        public const float TurnDegreesPerTick = 1.2f;
        public const int ClimbTicks = 300;
        public const int PrerotateTicks = 240;
        public const int SpinDownTicks = 180;
        /// <summary>Rotor turn rate from the engine's pre-rotator and at cruise (autorotation grows with airspeed), degrees per tick.</summary>
        public const float PrerotateRotorSpeed = 20f;
        public const float CruiseRotorSpeed = 34f;
        /// <summary>World flight time per tile, ticks (0.18 in-game hours).</summary>
        public const int TicksPerTile = 450;
        /// <summary>Kerosene per world tile flown.</summary>
        public const float FuelPerTile = 0.8f;
        /// <summary>Kerosene for one take-off and landing.</summary>
        public const float FuelPerSortie = 1f;
        /// <summary>Draw lift at cruise height, cells (about 5.6 m seen at 54 deg).</summary>
        public const float LiftCells = 2.4f;

        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static float FlightFuel(int tiles) => tiles * FuelPerTile + FuelPerSortie;

        public static int Tiles(PlanetTile from, PlanetTile to) =>
            !from.Valid || !to.Valid || from == to ? 0 : (int)MathF.Ceiling(Find.WorldGrid.ApproxDistanceInTiles(from, to));

        public static Material MaterialFor(string texPath, Color colour)
        {
            string key = texPath + "|" + colour;
            if (!Materials.TryGetValue(key, out Material material))
            {
                material = MaterialPool.MatFrom(texPath, ShaderDatabase.Transparent, colour.ToGame());
                Materials[key] = material;
            }

            return material;
        }

        /// <summary>
        /// Sprite for a heading (0 north, clockwise): within <see cref="SideBandDegrees"/> of east the east view, of west
        /// the east view mirrored; otherwise the north view (nose up) or south view (nose down) turned by the rest.
        /// </summary>
        public static string SpriteFor(float heading, out float turn, out bool flip)
        {
            float h = DroneFlightModel.NormalizeHeading(heading);
            turn = 0f;
            flip = false;
            if (MathF.Abs(DroneFlightModel.DeltaAngle(90f, h)) <= SideBandDegrees)
            {
                return "east";
            }

            if (MathF.Abs(DroneFlightModel.DeltaAngle(270f, h)) <= SideBandDegrees)
            {
                flip = true;
                return "east";
            }

            if (h < 90f || h > 270f)
            {
                turn = DroneFlightModel.DeltaAngle(0f, h);
                return "north";
            }

            turn = DroneFlightModel.DeltaAngle(180f, h);
            return "south";
        }

        /// <summary>
        /// Draws the aircraft over map point <paramref name="ground"/> (x east, z north), the ground under its rotor hub.
        /// <paramref name="altitude"/> 0 on the ground to 1 at cruise lifts the sprite north; the straight-down shadow
        /// stays on the ground, turned with the heading. A turning rotor cycles the four motion-blurred frames, one per
        /// 30 deg of rotor angle.
        /// </summary>
        public static void Draw(Vector2 ground, float heading, float altitude, float rotorAngle, float rotorSpeed, bool shadow, float bodyY)
        {
            if (shadow)
            {
                float alpha = 0.25f * (1f - altitude * 0.3f);
                Vector3 shadowAt = new Vector3(ground.X, AltitudeLayer.Shadows.AltitudeFor(), ground.Y);
                DrawGround(shadowAt, heading, ShadowTexPath, alpha);
                // The rotor turns counter-clockwise seen from above; map headings turn clockwise.
                DrawGround(shadowAt + new Vector3(0f, 0.001f, 0f), heading - rotorAngle, RotorShadowTexPath, alpha * 0.8f);
            }

            string direction = SpriteFor(heading, out float turn, out bool flip);
            UnityEngine.Mesh mesh = flip ? MeshPool.plane10Flip : MeshPool.plane10;
            Quaternion rotation = Quaternion.AngleAxis(turn, Vector3.UnitY);
            Vector3 body = new Vector3(ground.X, bodyY, ground.Y + AnchorLiftCells + altitude * LiftCells);
            Vector3 scale = new Vector3(DrawCells, 1f, DrawCells);
            Color white = new Color(1f, 1f, 1f, 1f);
            Graphics.DrawMesh(mesh, SpatialMath.CreateTransform(body, rotation, scale).ToGame(),
                MaterialFor(TexRoot + "HD_CQ10B_" + direction, white), 0);
            string rotor = rotorSpeed < 0.5f
                ? "HD_CQ10B_Rotor_"
                : "HD_CQ10B_RotorFly" + ((int)(rotorAngle / RotorFrameDegrees) % RotorFlyFrames + 1) + "_";
            Graphics.DrawMesh(mesh, SpatialMath.CreateTransform(body + new Vector3(0f, 0.04f, 0f), rotation, scale).ToGame(),
                MaterialFor(TexRoot + rotor + direction, white), 0);
        }

        private static void DrawGround(Vector3 at, float angle, string texPath, float alpha)
        {
            // Turned with the heading, then squashed north-south as the 54 deg camera sees the ground.
            System.Numerics.Matrix4x4 transform = System.Numerics.Matrix4x4.CreateScale(ShadowCells, 1f, ShadowCells)
                * System.Numerics.Matrix4x4.CreateFromQuaternion(Quaternion.AngleAxis(angle, Vector3.UnitY))
                * System.Numerics.Matrix4x4.CreateScale(1f, 1f, GroundDepthScale)
                * System.Numerics.Matrix4x4.CreateTranslation(at);
            Graphics.DrawMesh(MeshPool.plane10, transform.ToGame(), MaterialFor(texPath, new Color(1f, 1f, 1f, alpha)), 0);
        }

        /// <summary>Why the aircraft cannot set down at <paramref name="cell"/>, or null.</summary>
        public static string LandingRejectReason(Map map, IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map) || map.fogGrid.IsFogged(cell) || !cell.Standable(map) || cell.Roofed(map))
            {
                return "HD_CQ10B_BadCell".Translate();
            }

            return null;
        }

        /// <summary>The nearest cell within 20 of <paramref name="preferred"/> where the footprint is open; Invalid if none.</summary>
        public static IntVec3 FindPad(Map map, IntVec3 preferred, Rot4 rotation, IntVec2 size)
        {
            int cells = GenRadial.NumCellsInRadius(20f);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = preferred + GenRadial.RadialPattern[i];
                if (PadFree(map, cell, rotation, size))
                {
                    return cell;
                }
            }

            return IntVec3.Invalid;
        }

        public static bool PadFree(Map map, IntVec3 cell, Rot4 rotation, IntVec2 size)
        {
            if (!cell.InBounds(map))
            {
                return false;
            }

            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, rotation, size))
            {
                if (!c.InBounds(map) || !c.Standable(map) || c.Roofed(map) || c.GetEdifice(map) != null)
                {
                    return false;
                }
            }

            return true;
        }

        public static Rot4 RotationOf(float heading) => new Rot4((int)MathF.Round(DroneFlightModel.NormalizeHeading(heading) / 90f) % 4);
    }

    /// <summary>The CQ-10B parked: cargo hold (CompTransporter), kerosene tank (CompRefuelable), flight commands.</summary>
    public class Building_SnowGoose : Building
    {
        public CompTransporter Transporter => GetComp<CompTransporter>();
        public CompRefuelable Fuel => GetComp<CompRefuelable>();

        /// <summary>Farthest map, in world tiles, it can reach on its current fuel.</summary>
        public int RangeTiles => Fuel == null ? 0 : Math.Max(0, (int)MathF.Floor((Fuel.Fuel - SnowGoose.FuelPerSortie) / SnowGoose.FuelPerTile));

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            // Parked: the footprint centre is under the rotor hub; the rotor stands still.
            Vector3 at = drawLoc.ToNative();
            SnowGoose.Draw(new Vector2(at.X, at.Z), Rotation.AsAngle, 0f, 0f, 0f, false, AltitudeLayer.BuildingOnTop.AltitudeFor());
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Command_Action here = new Command_Action
            {
                defaultLabel = "HD_CQ10B_FlyHere_Label".Translate().ToString(),
                defaultDesc = "HD_CQ10B_FlyHere_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginLocalTargeting
            };
            Command_Action away = new Command_Action
            {
                defaultLabel = "HD_CQ10B_FlyAway_Label".Translate().ToString(),
                defaultDesc = "HD_CQ10B_FlyAway_Desc".Translate(RangeTiles).ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginWorldTargeting
            };
            string reason = SendRejectReason(0);
            if (reason != null)
            {
                here.Disable(reason);
                away.Disable(reason);
            }

            yield return here;
            yield return away;
        }

        private string SendRejectReason(int tiles)
        {
            float needed = SnowGoose.FlightFuel(tiles);
            if (Fuel == null || Fuel.Fuel < needed)
            {
                return "HD_CQ10B_NoFuel".Translate(needed.ToString("0.#"), (Fuel?.Fuel ?? 0f).ToString("0.#"));
            }

            return null;
        }

        private void BeginLocalTargeting() => BeginCellTargeting(Map);

        private void BeginCellTargeting(Map target)
        {
            if (target == null)
            {
                return;
            }

            if (Find.CurrentMap != target)
            {
                CameraJumper.TryHideWorld();
                Current.Game.CurrentMap = target;
            }

            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = t => t.IsValid && SnowGoose.LandingRejectReason(target, t.Cell) == null
            },
                t =>
                {
                    string reason = SnowGoose.LandingRejectReason(target, t.Cell);
                    if (reason != null)
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                        return;
                    }

                    Send(target, t.Cell);
                });
        }

        private static MapParent TargetParent(GlobalTargetInfo target) =>
            target.WorldObject as MapParent ?? (target.Tile.Valid ? Find.WorldObjects.MapParentAt(target.Tile) : null);

        private string WorldRejectReason(MapParent parent)
        {
            if (!Spawned)
            {
                return "HD_CQ10B_Away".Translate();
            }

            if (parent == null || parent.Destroyed || !parent.HasMap || parent.Tile.Layer != Map.Tile.Layer)
            {
                return "HD_CQ10B_World_NoMap".Translate();
            }

            return SendRejectReason(SnowGoose.Tiles(Map.Tile, parent.Tile));
        }

        private void BeginWorldTargeting()
        {
            CameraJumper.TryJump(new GlobalTargetInfo(Map.Tile));
            Find.WorldTargeter.BeginTargeting(target =>
            {
                MapParent parent = TargetParent(target);
                string reason = WorldRejectReason(parent);
                if (reason != null)
                {
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    return false;
                }

                BeginCellTargeting(parent.Map);
                return true;
            }, true, closeWorldTabWhenFinished: true, extraLabelGetter: target =>
            {
                MapParent parent = TargetParent(target);
                if (parent == null)
                {
                    return TaggedString.Empty;
                }

                string reason = WorldRejectReason(parent);
                if (reason != null)
                {
                    return reason.Colorize(ColoredText.WarningColor);
                }

                int tiles = SnowGoose.Tiles(Map.Tile, parent.Tile);
                return "HD_CQ10B_World_Flight".Translate((tiles * SnowGoose.TicksPerTile).ToStringTicksToPeriod(),
                    SnowGoose.FlightFuel(tiles).ToString("0.#"), Fuel.Fuel.ToString("0.#"));
            });
        }

        /// <summary>Burns the flight's fuel, moves the cargo aboard and turns the parked aircraft into a flight.</summary>
        private void Send(Map target, IntVec3 cell)
        {
            if (!Spawned)
            {
                return;
            }

            int tiles = target == Map ? 0 : SnowGoose.Tiles(Map.Tile, target.Tile);
            string reason = SendRejectReason(tiles);
            if (reason != null)
            {
                Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Map origin = Map;
            IntVec3 pad = Position;
            Vector3 hub = DrawPos.ToNative();
            Fuel.ConsumeFuel(SnowGoose.FlightFuel(tiles));
            CompTransporter transporter = Transporter;
            SnowGooseFlight flight = (SnowGooseFlight)ThingMaker.MakeThing(ThingDef.Named(SnowGoose.FlyingDefName));
            flight.SetFaction(Faction);
            // Whatever is aboard flies; anything still waiting to be loaded is no longer wanted.
            transporter.innerContainer.TryTransferAllToContainer(flight.Cargo);
            transporter.CancelLoad(origin);
            DeSpawn();
            flight.Aircraft.TryAdd(this);
            GenSpawn.Spawn(flight, pad, origin);
            flight.Launch(origin, pad, new Vector2(hub.X, hub.Z), Rotation.AsAngle, target == origin ? null : target.Parent, cell);
            Messages.Message("HD_CQ10B_Departed".Translate(target.Parent?.LabelCap ?? ""), flight, MessageTypeDefOf.NeutralEvent, false);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string own = "HD_CQ10B_Range".Translate(RangeTiles).ToString();
            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    public enum SnowGoosePhase
    {
        /// <summary>Engine spins the rotor up on the ground.</summary>
        Prerotate,
        /// <summary>Rolling forward until lift-off speed.</summary>
        TakeoffRoll,
        /// <summary>Airborne: climbing, cruising, gliding in.</summary>
        Air,
        /// <summary>Airborne, flying off the map edge into the world.</summary>
        Leave,
        /// <summary>Braking on the ground after touchdown.</summary>
        Rollout,
        /// <summary>Stopped; the rotor winds down before it parks.</summary>
        SpinDown
    }

    /// <summary>The CQ-10B moving over a map. Holds the parked building and the cargo until it parks again.</summary>
    public class SnowGooseFlight : ThingWithComps, IThingHolder
    {
        private ThingOwner<Thing> aircraft;
        private ThingOwner<Thing> cargo;
        private Map originMap;
        private IntVec3 originPad = IntVec3.Invalid;
        private MapParent destination;
        private IntVec3 targetCell = IntVec3.Invalid;
        /// <summary>The destination closed: it flies back to where it took off.</summary>
        private bool returning;
        private bool goingAround;
        private SnowGoosePhase phase;
        private int phaseTicks;
        private Vector2 position;
        private float heading;
        private float speed;
        private float altitude;
        private float rotorAngle;
        private float rotorSpeed;
        /// <summary>A Vesenica company delivery (Docs/Vesenica_Intranet.md): no aircraft to park; it unloads and flies off.</summary>
        private bool companyRun;
        private bool unloaded;
        /// <summary>Where a company run comes from and flies back to.</summary>
        private PlanetTile homeTile = PlanetTile.Invalid;
        /// <summary>A new aircraft flown in by its maker (Loomwing) parks on this footprint and facing when it is free.</summary>
        private IntVec3 parkCell = IntVec3.Invalid;
        private Rot4 parkRotation = Rot4.Invalid;

        public SnowGooseFlight()
        {
            aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
            cargo = new ThingOwner<Thing>(this, LookMode.Deep, false);
        }

        public ThingOwner<Thing> Aircraft => aircraft;
        public ThingOwner<Thing> Cargo => cargo;
        public Map OriginMap => originMap;
        public MapParent Destination => destination;
        public bool Returning => returning;
        private Building_SnowGoose Parked => aircraft.Count > 0 ? aircraft[0] as Building_SnowGoose : null;
        private Vector2 MapSize => new Vector2(Map.Size.x, Map.Size.z);

        /// <summary>The map it is landing on: the destination's, or this map for a flight within it.</summary>
        public Map GoalMap => returning ? originMap : destination == null ? originMap : destination.HasMap ? destination.Map : null;

        public override UnityEngine.Vector3 DrawPos =>
            new Vector3(position.X, AltitudeLayer.MoteOverhead.AltitudeFor(), position.Y + altitude * SnowGoose.LiftCells).ToGame();

        public ThingOwner GetDirectlyHeldThings() => cargo;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, cargo);
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, aircraft);
        }

        public void Launch(Map origin, IntVec3 pad, Vector2 hub, float padHeading, MapParent away, IntVec3 cell)
        {
            originMap = origin;
            originPad = pad;
            destination = away;
            targetCell = cell;
            returning = false;
            position = hub;
            heading = padHeading;
            speed = 0f;
            altitude = 0f;
            SetPhase(SnowGoosePhase.Prerotate);
        }

        /// <summary>Comes in over the edge of <paramref name="map"/> from the direction of <paramref name="fromTile"/>.</summary>
        public void ArriveOver(Map map, PlanetTile fromTile)
        {
            float inbound = DroneExpedition.HeadingFromTo(map.Tile, fromTile, 0f);
            position = DroneExpedition.EdgeEntryPoint(new Vector2(map.Size.x, map.Size.z), inbound);
            heading = DroneFlightModel.NormalizeHeading(inbound + 180f);
            speed = SnowGoose.CruiseSpeed;
            altitude = 1f;
            rotorSpeed = SnowGoose.CruiseRotorSpeed;
            goingAround = false;
            if (returning)
            {
                targetCell = originPad;
            }

            SetPhase(SnowGoosePhase.Air);
            SyncPosition();
        }

        /// <summary>
        /// Sends a company CQ-10B in over the edge of <paramref name="map"/> facing <paramref name="fromTile"/> to land
        /// near <paramref name="preferred"/>, set <paramref name="goods"/> down and fly off again. False (nothing sent)
        /// when the map has no open spot to land on near it.
        /// </summary>
        public static bool TrySendCompanyDelivery(Map map, IntVec3 preferred, IEnumerable<Thing> goods, PlanetTile fromTile)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(SnowGoose.FlyingDefName);
            ThingDef parkedDef = DefDatabase<ThingDef>.GetNamedSilentFail(SnowGoose.BuildingDefName);
            if (map == null || flyingDef == null || parkedDef == null)
            {
                return false;
            }

            IntVec3 pad = SnowGoose.FindPad(map, preferred, Rot4.North, parkedDef.Size);
            if (!pad.IsValid || SnowGoose.LandingRejectReason(map, pad) != null)
            {
                return false;
            }

            SnowGooseFlight flight = (SnowGooseFlight)ThingMaker.MakeThing(flyingDef);
            flight.companyRun = true;
            flight.originMap = map;
            flight.originPad = pad;
            flight.destination = null;
            flight.targetCell = pad;
            flight.homeTile = fromTile.Valid ? fromTile : map.Tile;
            foreach (Thing thing in goods)
            {
                flight.cargo.TryAdd(thing);
            }

            GenSpawn.Spawn(flight, pad, map);
            flight.ArriveOver(map, flight.homeTile);
            return true;
        }

        /// <summary>
        /// Flies <paramref name="parked"/>, a new aircraft, in over the edge of <paramref name="map"/> from the side facing
        /// <paramref name="fromTile"/> to land at <paramref name="cell"/> and park there facing <paramref name="rotation"/>
        /// with an empty tank. False (nothing sent) when the flight def is missing.
        /// </summary>
        public static bool TryFerryIn(Building_SnowGoose parked, Map map, IntVec3 cell, Rot4 rotation, PlanetTile fromTile)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(SnowGoose.FlyingDefName);
            if (parked == null || map == null || flyingDef == null)
            {
                return false;
            }

            SnowGooseFlight flight = (SnowGooseFlight)ThingMaker.MakeThing(flyingDef);
            flight.aircraft.TryAdd(parked);
            flight.originMap = map;
            flight.originPad = cell;
            flight.destination = null;
            flight.targetCell = cell;
            flight.parkCell = cell;
            flight.parkRotation = rotation;
            flight.homeTile = fromTile.Valid ? fromTile : map.Tile;
            GenSpawn.Spawn(flight, map.Center, map);
            flight.ArriveOver(map, flight.homeTile);
            return true;
        }

        /// <summary>A company run on the ground: set the goods down beside it and take off again for home.</summary>
        private void UnloadAndDepart()
        {
            unloaded = true;
            if (cargo.Count > 0)
            {
                cargo.TryDropAll(Position, Map, ThingPlaceMode.Near);
            }

            Messages.Message("HD_Vesenica_DeliveryLanded".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.PositiveEvent, false);
            SetPhase(SnowGoosePhase.Prerotate);
        }

        /// <summary>The destination is gone: fly back to where it took off.</summary>
        public void TurnBack()
        {
            returning = true;
            targetCell = originPad;
        }

        private void SetPhase(SnowGoosePhase next)
        {
            phase = next;
            phaseTicks = 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref aircraft, "aircraft", this);
            Scribe_Deep.Look(ref cargo, "cargo", this);
            Scribe_References.Look(ref originMap, "originMap");
            Scribe_Values.Look(ref originPad, "originPad", IntVec3.Invalid);
            Scribe_References.Look(ref destination, "destination");
            Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref returning, "returning");
            Scribe_Values.Look(ref goingAround, "goingAround");
            Scribe_Values.Look(ref phase, "phase");
            Scribe_Values.Look(ref phaseTicks, "phaseTicks");
            NativeVectorScribe.Look(ref position, "position");
            Scribe_Values.Look(ref heading, "heading");
            Scribe_Values.Look(ref speed, "speed");
            Scribe_Values.Look(ref altitude, "altitude");
            Scribe_Values.Look(ref rotorAngle, "rotorAngle");
            Scribe_Values.Look(ref rotorSpeed, "rotorSpeed");
            Scribe_Values.Look(ref companyRun, "companyRun");
            Scribe_Values.Look(ref unloaded, "unloaded");
            Scribe_Values.Look(ref homeTile, "homeTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref parkCell, "parkCell", IntVec3.Invalid);
            Scribe_Values.Look(ref parkRotation, "parkRotation", Rot4.Invalid);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                aircraft ??= new ThingOwner<Thing>(this, LookMode.Deep, false);
                cargo ??= new ThingOwner<Thing>(this, LookMode.Deep, false);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Map == null)
            {
                return;
            }

            phaseTicks++;
            switch (phase)
            {
                case SnowGoosePhase.Prerotate:
                    rotorSpeed = SnowGoose.PrerotateRotorSpeed * Math.Clamp(phaseTicks / (float)SnowGoose.PrerotateTicks, 0f, 1f);
                    if (phaseTicks >= SnowGoose.PrerotateTicks)
                    {
                        SetPhase(SnowGoosePhase.TakeoffRoll);
                    }

                    break;
                case SnowGoosePhase.TakeoffRoll:
                    TickTakeoffRoll();
                    break;
                case SnowGoosePhase.Air:
                    TickAir();
                    break;
                case SnowGoosePhase.Leave:
                    TickLeave();
                    break;
                case SnowGoosePhase.Rollout:
                    TickRollout();
                    break;
                case SnowGoosePhase.SpinDown:
                    rotorSpeed = MathF.Max(0f, rotorSpeed - SnowGoose.PrerotateRotorSpeed / SnowGoose.SpinDownTicks);
                    if (phaseTicks >= SnowGoose.SpinDownTicks)
                    {
                        if (companyRun)
                        {
                            UnloadAndDepart();
                            break;
                        }

                        Park();
                        return;
                    }

                    break;
            }

            rotorAngle = (rotorAngle + rotorSpeed) % 360f;
        }

        /// <summary>Autorotation: the rotor turns with airspeed, never slower than the pre-rotator left it while rolling.</summary>
        private void UpdateRotor(float floor)
        {
            float windmill = SnowGoose.CruiseRotorSpeed * speed / SnowGoose.CruiseSpeed;
            float target = MathF.Max(floor, windmill);
            rotorSpeed += Math.Clamp(target - rotorSpeed, -0.15f, 0.25f);
        }

        private void Move()
        {
            position += DroneFlightModel.Direction(heading) * speed;
            SyncPosition();
        }

        private void Turn(float desiredHeading)
        {
            float delta = DroneFlightModel.DeltaAngle(heading, desiredHeading);
            heading = DroneFlightModel.NormalizeHeading(heading + Math.Clamp(delta, -SnowGoose.TurnDegreesPerTick, SnowGoose.TurnDegreesPerTick));
        }

        private void TickTakeoffRoll()
        {
            // Straight ahead along the way it was parked; acceleration sized to lift off after TakeoffRollCells.
            float acceleration = SnowGoose.LiftoffSpeed * SnowGoose.LiftoffSpeed / (2f * SnowGoose.TakeoffRollCells);
            speed = MathF.Min(SnowGoose.LiftoffSpeed, speed + acceleration);
            UpdateRotor(SnowGoose.PrerotateRotorSpeed);
            Move();
            if (speed >= SnowGoose.LiftoffSpeed)
            {
                goingAround = false;
                SetPhase(GoalMap == Map && !unloaded ? SnowGoosePhase.Air : SnowGoosePhase.Leave);
            }
        }

        private void Climb()
        {
            altitude = MathF.Min(1f, altitude + 1f / SnowGoose.ClimbTicks);
            speed = MathF.Min(SnowGoose.CruiseSpeed, speed + SnowGoose.AirAcceleration);
        }

        private void TickAir()
        {
            if (GoalMap != Map)
            {
                if (!returning && destination != null && (destination.Destroyed || !destination.HasMap))
                {
                    Messages.Message("HD_CQ10B_TargetGone".Translate(), this, MessageTypeDefOf.NeutralEvent, false);
                    TurnBack();
                }

                if (GoalMap != Map)
                {
                    SetPhase(SnowGoosePhase.Leave);
                    return;
                }
            }

            UpdateRotor(0f);
            Vector2 goal = new Vector2(targetCell.x + 0.5f, targetCell.z + 0.5f);
            Vector2 toGoal = goal - position;
            float distance = toGoal.Length();
            float bearing = DroneFlightModel.HeadingOf(toGoal);
            bool aligned = MathF.Abs(DroneFlightModel.DeltaAngle(heading, bearing)) < 8f;
            if (goingAround)
            {
                // Out far enough to turn back and line up on the spot.
                Climb();
                if (distance > SnowGoose.ApproachCells * 1.6f)
                {
                    goingAround = false;
                }

                Move();
                return;
            }

            if (distance <= SnowGoose.ApproachCells && !aligned)
            {
                goingAround = true;
                Move();
                return;
            }

            Turn(bearing);
            if (distance > SnowGoose.ApproachCells)
            {
                Climb();
                Move();
                return;
            }

            // Final approach: glide down to touch down RolloutCells short of the spot, slowing to touchdown speed.
            float share = Math.Clamp((distance - SnowGoose.RolloutCells) / (SnowGoose.ApproachCells - SnowGoose.RolloutCells), 0f, 1f);
            altitude = MathF.Min(altitude, share);
            float wanted = SnowGoose.TouchdownSpeed + (SnowGoose.CruiseSpeed - SnowGoose.TouchdownSpeed) * share;
            speed += Math.Clamp(wanted - speed, -SnowGoose.ApproachDeceleration, SnowGoose.AirAcceleration);
            Move();
            if (altitude <= 0f)
            {
                SetPhase(SnowGoosePhase.Rollout);
            }
        }

        private void TickLeave()
        {
            PlanetTile to = companyRun ? homeTile : returning ? originMap?.Tile ?? Map.Tile : destination?.Tile ?? Map.Tile;
            UpdateRotor(0f);
            Climb();
            Turn(DroneExpedition.HeadingFromTo(Map.Tile, to, heading));
            Move();
            if (DroneExpedition.IsClearOfMap(position, MapSize))
            {
                if (companyRun)
                {
                    // Home to Vesenica: nothing follows it across the world.
                    cargo.ClearAndDestroyContents();
                    Destroy();
                    return;
                }

                SnowGooseTransit.Depart(this, Map.Tile, to);
            }
        }

        private void TickRollout()
        {
            // Rolls on and brakes only as hard as it needs to stop on the spot (a short hop touches down early and taxis).
            Vector2 toGoal = new Vector2(targetCell.x + 0.5f, targetCell.z + 0.5f) - position;
            bool ahead = Vector2.Dot(toGoal, DroneFlightModel.Direction(heading)) > 0f;
            float distance = ahead ? toGoal.Length() : 0f;
            float braking = SnowGoose.TouchdownSpeed * SnowGoose.TouchdownSpeed / (2f * SnowGoose.RolloutCells);
            speed = MathF.Max(0f, MathF.Min(speed, MathF.Sqrt(2f * braking * distance)));
            UpdateRotor(0f);
            Move();
            if (speed <= 0.001f)
            {
                speed = 0f;
                SetPhase(SnowGoosePhase.SpinDown);
            }
        }

        /// <summary>Stops as a parked building facing the nearest of the four ways, and sets the cargo down beside it.</summary>
        private void Park()
        {
            Map map = Map;
            Building_SnowGoose parked = Parked;
            Rot4 rotation = parkRotation.IsValid ? parkRotation : SnowGoose.RotationOf(heading);
            IntVec3 cell = Position;
            DeSpawn();
            if (parked != null)
            {
                Vector3 offset = GenThing.TrueCenter(IntVec3.Zero, rotation, parked.def.Size, 0f).ToNative();
                IntVec3 under = new IntVec3((int)MathF.Round(position.X - offset.X), 0, (int)MathF.Round(position.Y - offset.Z));
                IntVec3 pad = parkCell.IsValid && SnowGoose.PadFree(map, parkCell, rotation, parked.def.Size)
                    ? parkCell
                    : SnowGoose.FindPad(map, under, rotation, parked.def.Size);
                if (pad.IsValid)
                {
                    cell = pad;
                }

                aircraft.Remove(parked);
                GenSpawn.Spawn(parked, cell, map, rotation, WipeMode.VanishOrMoveAside);
            }

            string where = map.Parent?.LabelCap ?? "";
            if (cargo.Count > 0)
            {
                cargo.TryDropAll(cell, map, ThingPlaceMode.Near);
                Messages.Message("HD_CQ10B_LandedUnloaded".Translate(where), new TargetInfo(cell, map), MessageTypeDefOf.PositiveEvent, false);
            }
            else
            {
                Messages.Message("HD_CQ10B_Landed".Translate(where), new TargetInfo(cell, map), MessageTypeDefOf.NeutralEvent, false);
            }

            Destroy();
        }

        /// <summary>Nowhere left to land: the aircraft and what it carries are gone.</summary>
        public void Lose()
        {
            Messages.Message("HD_CQ10B_Lost".Translate(), MessageTypeDefOf.NegativeEvent, false);
            aircraft.ClearAndDestroyContents();
            cargo.ClearAndDestroyContents();
            if (!Destroyed)
            {
                Destroy();
            }
        }

        private void SyncPosition()
        {
            if (Map == null)
            {
                return;
            }

            IntVec3 cell = new IntVec3(
                Math.Clamp((int)MathF.Floor(position.X), 0, Map.Size.x - 1),
                0,
                Math.Clamp((int)MathF.Floor(position.Y), 0, Map.Size.z - 1));
            if (cell != Position)
            {
                Position = cell;
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (Map == null || !DroneFlightModel.IsInside(position, MapSize))
            {
                return;
            }

            float y = altitude > 0.01f ? AltitudeLayer.MoteOverhead.AltitudeFor() : AltitudeLayer.BuildingOnTop.AltitudeFor();
            SnowGoose.Draw(position, heading, altitude, rotorAngle, rotorSpeed, altitude > 0.01f, y);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            Map goal = GoalMap;
            string own = (returning ? "HD_CQ10B_Phase_Returning" : "HD_CQ10B_Phase_Flying").Translate((goal?.Parent ?? destination)?.LabelCap ?? "");
            if (cargo.Count > 0)
            {
                own += "\n" + "HD_CQ10B_CargoAboard".Translate(cargo.ContentsString);
            }

            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    /// <summary>The CQ-10B between maps. Arriving, it comes in over the map's edge; if that map is gone it flies back.</summary>
    public class SnowGooseTransit : WorldObject, IThingHolder
    {
        private ThingOwner<Thing> holder;
        private PlanetTile from = PlanetTile.Invalid;
        private PlanetTile to = PlanetTile.Invalid;
        private int totalTicks;
        private int elapsedTicks;

        public SnowGooseTransit()
        {
            holder = new ThingOwner<Thing>(this, LookMode.Deep, false);
        }

        private SnowGooseFlight Flight => holder.Count > 0 ? holder[0] as SnowGooseFlight : null;

        /// <summary>The map it will come in over, if that map is open.</summary>
        public Map FlyingTo => Flight?.GoalMap;

        public ThingOwner GetDirectlyHeldThings() => holder;

        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, holder);

        public static void Depart(SnowGooseFlight flight, PlanetTile fromTile, PlanetTile toTile)
        {
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SnowGoose.TransitDefName);
            if (def == null)
            {
                return;
            }

            Faction faction = flight.Faction;
            flight.DeSpawn();
            SnowGooseTransit transit = (SnowGooseTransit)WorldObjectMaker.MakeWorldObject(def);
            transit.SetFaction(faction);
            transit.holder.TryAdd(flight);
            transit.SetLeg(fromTile, toTile);
            Find.WorldObjects.Add(transit);
        }

        private void SetLeg(PlanetTile fromTile, PlanetTile toTile)
        {
            from = fromTile;
            to = toTile;
            Tile = fromTile;
            totalTicks = Math.Max(1, SnowGoose.Tiles(from, to) * SnowGoose.TicksPerTile);
            elapsedTicks = 0;
        }

        public override UnityEngine.Vector3 DrawPos
        {
            get
            {
                // World draw positions are game vectors (WorldObject.DrawPos contract); the arc is computed natively.
                Vector3 start = Find.WorldGrid.GetTileCenter(from).ToNative();
                Vector3 end = Find.WorldGrid.GetTileCenter(to).ToNative();
                float share = Math.Clamp(elapsedTicks / (float)totalTicks, 0f, 1f);
                Vector3 point = Vector3.Lerp(start, end, share);
                if (point.LengthSquared() > 1e-6f)
                {
                    point = Vector3.Normalize(point) * start.Length();
                }

                return point.ToGame();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref holder, "holder", this);
            Scribe_Values.Look(ref from, "from", PlanetTile.Invalid);
            Scribe_Values.Look(ref to, "to", PlanetTile.Invalid);
            Scribe_Values.Look(ref totalTicks, "totalTicks");
            Scribe_Values.Look(ref elapsedTicks, "elapsedTicks");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                holder ??= new ThingOwner<Thing>(this, LookMode.Deep, false);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            SnowGooseFlight flight = Flight;
            if (flight == null)
            {
                Destroy();
                return;
            }

            if (++elapsedTicks >= totalTicks)
            {
                Arrive(flight);
            }
        }

        private void Arrive(SnowGooseFlight flight)
        {
            Map map = flight.GoalMap;
            if (map == null || !Find.Maps.Contains(map))
            {
                Map origin = flight.OriginMap != null && Find.Maps.Contains(flight.OriginMap) ? flight.OriginMap : null;
                if (flight.Returning || origin == null)
                {
                    holder.Remove(flight);
                    flight.Lose();
                    Destroy();
                    return;
                }

                // The destination's map closed while it was on the way: it flies back to where it took off.
                Messages.Message("HD_CQ10B_TargetGone".Translate(), this, MessageTypeDefOf.NeutralEvent, false);
                flight.TurnBack();
                SetLeg(to, origin.Tile);
                return;
            }

            holder.Remove(flight);
            GenSpawn.Spawn(flight, map.Center, map);
            flight.ArriveOver(map, from);
            Destroy();
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            SnowGooseFlight flight = Flight;
            string target = flight == null ? "" : (flight.Returning ? flight.OriginMap?.Parent?.LabelCap : flight.Destination?.LabelCap) ?? "";
            string own = "HD_CQ10B_Transit_Inspect".Translate(target, Math.Max(0, totalTicks - elapsedTicks).ToStringTicksToPeriod()).ToString();
            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    /// <summary>Keeps a map open while the player's CQ-10B is over it or flying to it, as a caravan would.</summary>
    [HarmonyPatch(typeof(MapPawns), nameof(MapPawns.AnyPawnBlockingMapRemoval), MethodType.Getter)]
    public static class SnowGooseMapRetention
    {
        public static void Postfix(Map ___map, ref bool __result)
        {
            if (__result || ___map == null || Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(SnowGoose.FlyingDefName);
            if (flyingDef != null && ___map.listerThings.ThingsOfDef(flyingDef).Exists(t => t.Faction == Faction.OfPlayer))
            {
                __result = true;
                return;
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is SnowGooseTransit transit && transit.FlyingTo == ___map)
                {
                    __result = true;
                    return;
                }
            }
        }
    }

    /// <summary>The CQ-10B carries cargo only: its loading window lists no pawns.</summary>
    [HarmonyPatch(typeof(Dialog_LoadTransporters), "AddPawnsToTransferables")]
    public static class SnowGooseNoPawnLoading
    {
        public static bool Prefix(List<CompTransporter> ___transporters) =>
            ___transporters == null || !___transporters.Exists(t => t?.parent is Building_SnowGoose);
    }
}
