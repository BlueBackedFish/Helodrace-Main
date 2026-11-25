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
    /// loaded through the vanilla transport-pod loading (items only, no pawns) and a chemfuel tank. Sent off, it climbs
    /// near-vertically from its pad, flies to the chosen cell on this map or on another open map (crossing the world as
    /// a <see cref="SnowGooseTransit"/>), lands, sets the cargo down, and flies back to land on its pad.
    /// All numbers are map/world units [game].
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
        /// <summary>Cruise speed, cells per tick (9 cells per second; the real aircraft cruises at about 60 km/h).</summary>
        public const float CruiseSpeed = 0.15f;
        public const float Acceleration = 0.002f;
        public const float TurnDegreesPerTick = 2.5f;
        public const int SpinUpTicks = 150;
        public const int ClimbTicks = 180;
        public const int DescendTicks = 210;
        public const int UnloadTicks = 150;
        public const int SpinDownTicks = 120;
        /// <summary>World flight time per tile, ticks (0.44 in-game hours; slower than the MQ-1's 750).</summary>
        public const int TicksPerTile = 1100;
        /// <summary>Chemfuel per world tile flown, each way.</summary>
        public const float FuelPerTile = 0.8f;
        /// <summary>Chemfuel for one take-off and landing.</summary>
        public const float FuelPerSortie = 1f;
        /// <summary>Draw lift at cruise height, cells (about 5.6 m seen at 54 deg).</summary>
        public const float LiftCells = 2.4f;
        /// <summary>Rotor turn rate when flying, degrees per tick.</summary>
        public const float FlightRotorSpeed = 34f;

        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static float RoundTripFuel(int tiles) => 2f * (tiles * FuelPerTile + FuelPerSortie);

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

        /// <summary>East / north / south sprite for a heading (0 north, clockwise); west is the east sprite mirrored.</summary>
        public static string DirectionOf(float heading, out bool flip)
        {
            float h = DroneFlightModel.NormalizeHeading(heading);
            flip = h >= 225f && h < 315f;
            return h >= 315f || h < 45f ? "north" : h < 135f ? "east" : h < 225f ? "south" : "east";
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

            string direction = DirectionOf(heading, out bool flip);
            UnityEngine.Mesh mesh = flip ? MeshPool.plane10Flip : MeshPool.plane10;
            Vector3 body = new Vector3(ground.X, bodyY, ground.Y + AnchorLiftCells + altitude * LiftCells);
            Vector3 scale = new Vector3(DrawCells, 1f, DrawCells);
            Color white = new Color(1f, 1f, 1f, 1f);
            Graphics.DrawMesh(mesh, SpatialMath.CreateTransform(body, Quaternion.Identity, scale).ToGame(),
                MaterialFor(TexRoot + "HD_CQ10B_" + direction, white), 0);
            string rotor = rotorSpeed < 0.5f
                ? "HD_CQ10B_Rotor_"
                : "HD_CQ10B_RotorFly" + ((int)(rotorAngle / RotorFrameDegrees) % RotorFlyFrames + 1) + "_";
            Graphics.DrawMesh(mesh, SpatialMath.CreateTransform(body + new Vector3(0f, 0.04f, 0f), Quaternion.Identity, scale).ToGame(),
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
            if (map == null || !cell.InBounds(map) || map.fogGrid.IsFogged(cell))
            {
                return "HD_CQ10B_BadCell".Translate();
            }

            if (!cell.Standable(map) || cell.Roofed(map))
            {
                return "HD_CQ10B_BadCell".Translate();
            }

            return null;
        }

        /// <summary>Its own pad if free, else the nearest open 2x3 spot within 20 cells; Invalid if none.</summary>
        public static IntVec3 FindPad(Map map, IntVec3 preferred, Thing parked)
        {
            if (PadFree(map, preferred, parked))
            {
                return preferred;
            }

            int cells = GenRadial.NumCellsInRadius(20f);
            for (int i = 1; i < cells; i++)
            {
                IntVec3 cell = preferred + GenRadial.RadialPattern[i];
                if (PadFree(map, cell, parked))
                {
                    return cell;
                }
            }

            return IntVec3.Invalid;
        }

        private static bool PadFree(Map map, IntVec3 cell, Thing parked)
        {
            if (!cell.InBounds(map))
            {
                return false;
            }

            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, parked.Rotation, parked.def.Size))
            {
                if (!c.InBounds(map) || !c.Standable(map) || c.Roofed(map) || c.GetEdifice(map) != null)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>The CQ-10B on its pad: cargo hold (CompTransporter), chemfuel tank (CompRefuelable), send commands.</summary>
    public class Building_SnowGoose : Building
    {
        public CompTransporter Transporter => GetComp<CompTransporter>();
        public CompRefuelable Fuel => GetComp<CompRefuelable>();
        private bool HasCargo => Transporter?.innerContainer?.Any == true;

        /// <summary>Farthest map, in world tiles, it can fly to and come back from on its current fuel.</summary>
        public int RangeTiles => Fuel == null ? 0 : Math.Max(0, (int)MathF.Floor((Fuel.Fuel / 2f - SnowGoose.FuelPerSortie) / SnowGoose.FuelPerTile));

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
                defaultLabel = "HD_CQ10B_DeliverHere_Label".Translate().ToString(),
                defaultDesc = "HD_CQ10B_DeliverHere_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginLocalTargeting
            };
            Command_Action away = new Command_Action
            {
                defaultLabel = "HD_CQ10B_DeliverAway_Label".Translate().ToString(),
                defaultDesc = "HD_CQ10B_DeliverAway_Desc".Translate(RangeTiles).ToString(),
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
            if (!HasCargo)
            {
                return "HD_CQ10B_NoCargo".Translate();
            }

            float needed = SnowGoose.RoundTripFuel(tiles);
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
                    SnowGoose.RoundTripFuel(tiles).ToString("0.#"), Fuel.Fuel.ToString("0.#"));
            });
        }

        /// <summary>Burns the round trip's fuel, moves the cargo aboard and turns the parked aircraft into a flight.</summary>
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

            Map home = Map;
            IntVec3 pad = Position;
            Vector3 hub = DrawPos.ToNative();
            Fuel.ConsumeFuel(SnowGoose.RoundTripFuel(tiles));
            CompTransporter transporter = Transporter;
            SnowGooseFlight flight = (SnowGooseFlight)ThingMaker.MakeThing(ThingDef.Named(SnowGoose.FlyingDefName));
            flight.SetFaction(Faction);
            // Whatever is aboard flies; anything still waiting to be loaded is no longer wanted.
            transporter.innerContainer.TryTransferAllToContainer(flight.Cargo);
            transporter.CancelLoad(home);
            DeSpawn();
            flight.Aircraft.TryAdd(this);
            GenSpawn.Spawn(flight, pad, home);
            flight.Launch(home, pad, new Vector2(hub.X, hub.Z), Rotation.AsAngle, target == home ? null : target.Parent, cell);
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
        SpinUp,
        Climb,
        Cruise,
        Leave,
        Descend,
        Unload,
        SpinDown
    }

    /// <summary>The CQ-10B in the air over a map. Holds the parked building and the cargo while away from the pad.</summary>
    public class SnowGooseFlight : ThingWithComps, IThingHolder
    {
        private ThingOwner<Thing> aircraft;
        private ThingOwner<Thing> cargo;
        private Map homeMap;
        private IntVec3 pad = IntVec3.Invalid;
        private MapParent destination;
        private IntVec3 targetCell = IntVec3.Invalid;
        private IntVec3 landingCell = IntVec3.Invalid;
        private bool delivered;
        private SnowGoosePhase phase;
        private int phaseTicks;
        private Vector2 position;
        private float heading;
        private float speed;
        private float altitude;
        private float rotorAngle;
        private float rotorSpeed;

        public SnowGooseFlight()
        {
            aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
            cargo = new ThingOwner<Thing>(this, LookMode.Deep, false);
        }

        public ThingOwner<Thing> Aircraft => aircraft;
        public ThingOwner<Thing> Cargo => cargo;
        public Map HomeMap => homeMap;
        public MapParent Destination => destination;
        public bool Homeward => delivered;
        private Building_SnowGoose Parked => aircraft.Count > 0 ? aircraft[0] as Building_SnowGoose : null;
        private Vector2 MapSize => new Vector2(Map.Size.x, Map.Size.z);

        public override UnityEngine.Vector3 DrawPos =>
            new Vector3(position.X, AltitudeLayer.MoteOverhead.AltitudeFor(), position.Y + altitude * SnowGoose.LiftCells).ToGame();

        public ThingOwner GetDirectlyHeldThings() => cargo;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, cargo);
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, aircraft);
        }

        public void Launch(Map home, IntVec3 padCell, Vector2 hub, float padHeading, MapParent away, IntVec3 cell)
        {
            homeMap = home;
            pad = padCell;
            destination = away;
            targetCell = cell;
            delivered = false;
            position = hub;
            heading = padHeading;
            speed = 0f;
            altitude = 0f;
            SetPhase(SnowGoosePhase.SpinUp);
        }

        /// <summary>Comes in over the edge of <paramref name="map"/> from the direction of <paramref name="fromTile"/>.</summary>
        public void ArriveOver(Map map, PlanetTile fromTile)
        {
            float inbound = Mq1Expedition.HeadingFromTo(map.Tile, fromTile, 0f);
            position = Mq1Expedition.EdgeEntryPoint(new Vector2(map.Size.x, map.Size.z), inbound);
            heading = DroneFlightModel.NormalizeHeading(inbound + 180f);
            speed = SnowGoose.CruiseSpeed;
            altitude = 1f;
            rotorSpeed = SnowGoose.FlightRotorSpeed;
            if (delivered)
            {
                ChooseLanding();
            }
            else
            {
                landingCell = targetCell;
            }

            SetPhase(SnowGoosePhase.Cruise);
            SyncPosition();
        }

        private void SetPhase(SnowGoosePhase next)
        {
            phase = next;
            phaseTicks = 0;
        }

        private void ChooseLanding()
        {
            Building_SnowGoose parked = Parked;
            landingCell = parked == null ? IntVec3.Invalid : SnowGoose.FindPad(Map, pad, parked);
            if (!landingCell.IsValid)
            {
                landingCell = pad;
            }
        }

        /// <summary>Where the hub sits over a landing cell: on its pad, the centre of the 2x3 footprint.</summary>
        private Vector2 HubOver(IntVec3 cell)
        {
            if (delivered && Parked != null)
            {
                Vector3 centre = GenThing.TrueCenter(cell, Parked.Rotation, Parked.def.Size, 0f).ToNative();
                return new Vector2(centre.X, centre.Z);
            }

            return new Vector2(cell.x + 0.5f, cell.z + 0.5f);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref aircraft, "aircraft", this);
            Scribe_Deep.Look(ref cargo, "cargo", this);
            Scribe_References.Look(ref homeMap, "homeMap");
            Scribe_Values.Look(ref pad, "pad", IntVec3.Invalid);
            Scribe_References.Look(ref destination, "destination");
            Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref landingCell, "landingCell", IntVec3.Invalid);
            Scribe_Values.Look(ref delivered, "delivered");
            Scribe_Values.Look(ref phase, "phase");
            Scribe_Values.Look(ref phaseTicks, "phaseTicks");
            NativeVectorScribe.Look(ref position, "position");
            Scribe_Values.Look(ref heading, "heading");
            Scribe_Values.Look(ref speed, "speed");
            Scribe_Values.Look(ref altitude, "altitude");
            Scribe_Values.Look(ref rotorAngle, "rotorAngle");
            Scribe_Values.Look(ref rotorSpeed, "rotorSpeed");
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

            rotorAngle = (rotorAngle + rotorSpeed) % 360f;
            phaseTicks++;
            switch (phase)
            {
                case SnowGoosePhase.SpinUp:
                    rotorSpeed = SnowGoose.FlightRotorSpeed * Math.Clamp(phaseTicks / (float)SnowGoose.SpinUpTicks, 0f, 1f);
                    if (phaseTicks >= SnowGoose.SpinUpTicks)
                    {
                        SetPhase(SnowGoosePhase.Climb);
                    }

                    break;
                case SnowGoosePhase.Climb:
                    // Near-vertical take-off: straight up, then away.
                    altitude = Math.Clamp(phaseTicks / (float)SnowGoose.ClimbTicks, 0f, 1f);
                    if (phaseTicks >= SnowGoose.ClimbTicks)
                    {
                        NextLeg();
                    }

                    break;
                case SnowGoosePhase.Cruise:
                    TickCruise();
                    break;
                case SnowGoosePhase.Leave:
                    TickLeave();
                    break;
                case SnowGoosePhase.Descend:
                    TickDescend();
                    break;
                case SnowGoosePhase.Unload:
                    if (phaseTicks == SnowGoose.UnloadTicks / 3)
                    {
                        DropCargo();
                    }

                    if (phaseTicks >= SnowGoose.UnloadTicks)
                    {
                        delivered = true;
                        SetPhase(SnowGoosePhase.Climb);
                    }

                    break;
                case SnowGoosePhase.SpinDown:
                    rotorSpeed = SnowGoose.FlightRotorSpeed * Math.Clamp(1f - phaseTicks / (float)SnowGoose.SpinDownTicks, 0f, 1f);
                    if (phaseTicks >= SnowGoose.SpinDownTicks)
                    {
                        Park();
                    }

                    break;
            }
        }

        /// <summary>After a climb: to the target here, out toward the destination map, home here, or out toward home.</summary>
        private void NextLeg()
        {
            if (!delivered && destination != null && (destination.Destroyed || !destination.HasMap))
            {
                Messages.Message("HD_CQ10B_TargetGone".Translate(), this, MessageTypeDefOf.NeutralEvent, false);
                TurnHome();
            }

            Map goal = delivered ? homeMap : destination?.Map ?? homeMap;
            if (goal == Map)
            {
                if (delivered)
                {
                    ChooseLanding();
                }
                else
                {
                    landingCell = targetCell;
                }

                SetPhase(SnowGoosePhase.Cruise);
            }
            else
            {
                SetPhase(SnowGoosePhase.Leave);
            }
        }

        private void Steer(float desiredHeading, float desiredSpeed)
        {
            float delta = DroneFlightModel.DeltaAngle(heading, desiredHeading);
            heading = DroneFlightModel.NormalizeHeading(heading + Math.Clamp(delta, -SnowGoose.TurnDegreesPerTick, SnowGoose.TurnDegreesPerTick));
            speed += Math.Clamp(desiredSpeed - speed, -SnowGoose.Acceleration * 2f, SnowGoose.Acceleration);
            position += DroneFlightModel.Direction(heading) * speed;
            SyncPosition();
        }

        private void TickCruise()
        {
            Vector2 goal = HubOver(landingCell);
            Vector2 toGoal = goal - position;
            float distance = toGoal.Length();
            // Slow down so it comes to a hover over the spot (v^2 = 2ad with the braking rate).
            float brake = MathF.Sqrt(2f * SnowGoose.Acceleration * 2f * distance);
            if (distance < 0.08f || distance < speed && speed < 0.02f)
            {
                position = goal;
                speed = 0f;
                SyncPosition();
                SetPhase(SnowGoosePhase.Descend);
                return;
            }

            float desired = distance > 0.5f ? DroneFlightModel.HeadingOf(toGoal) : heading;
            if (distance <= 0.5f)
            {
                // Close in: slide onto the spot without swinging the nose round.
                float step = MathF.Min(distance, MathF.Max(speed, 0.01f));
                position += Vector2.Normalize(toGoal) * step;
                speed = MathF.Max(0f, speed - SnowGoose.Acceleration * 2f);
                SyncPosition();
                return;
            }

            float turnShare = MathF.Abs(DroneFlightModel.DeltaAngle(heading, desired)) > 60f ? 0.35f : 1f;
            Steer(desired, MathF.Min(SnowGoose.CruiseSpeed * turnShare, brake));
        }

        private void TickLeave()
        {
            PlanetTile to = delivered ? homeMap?.Tile ?? Map.Tile : destination?.Tile ?? Map.Tile;
            Steer(Mq1Expedition.HeadingFromTo(Map.Tile, to, heading), SnowGoose.CruiseSpeed);
            if (Mq1Expedition.IsClearOfMap(position, MapSize))
            {
                SnowGooseTransit.Depart(this, Map.Tile, to);
            }
        }

        private void TickDescend()
        {
            // Over its pad it turns to the way it was parked, so the building lines up with the flight.
            if (delivered && Map == homeMap && Parked != null)
            {
                float delta = DroneFlightModel.DeltaAngle(heading, Parked.Rotation.AsAngle);
                heading = DroneFlightModel.NormalizeHeading(heading + Math.Clamp(delta, -SnowGoose.TurnDegreesPerTick, SnowGoose.TurnDegreesPerTick));
            }

            altitude = Math.Clamp(1f - phaseTicks / (float)SnowGoose.DescendTicks, 0f, 1f);
            if (phaseTicks < SnowGoose.DescendTicks)
            {
                return;
            }

            if (!delivered)
            {
                SetPhase(SnowGoosePhase.Unload);
            }
            else
            {
                SetPhase(SnowGoosePhase.SpinDown);
            }
        }

        private void DropCargo()
        {
            if (cargo.Count == 0)
            {
                return;
            }

            IntVec3 at = landingCell.IsValid ? landingCell : Position;
            cargo.TryDropAll(at, Map, ThingPlaceMode.Near);
            Messages.Message("HD_CQ10B_Delivered".Translate(Map.Parent?.LabelCap ?? ""), new TargetInfo(at, Map), MessageTypeDefOf.PositiveEvent, false);
        }

        private void Park()
        {
            Map map = Map;
            Building_SnowGoose parked = Parked;
            IntVec3 cell = landingCell;
            DeSpawn();
            if (parked != null)
            {
                aircraft.Remove(parked);
                GenSpawn.Spawn(parked, cell, map, parked.Rotation, WipeMode.VanishOrMoveAside);
                Messages.Message("HD_CQ10B_Home".Translate(), parked, MessageTypeDefOf.NeutralEvent, false);
            }

            // Cargo it could not deliver goes down beside the aircraft, after it is parked so nothing is pushed aside.
            if (cargo.Count > 0)
            {
                cargo.TryDropAll(cell, map, ThingPlaceMode.Near);
                Messages.Message("HD_CQ10B_CargoReturned".Translate(), new TargetInfo(cell, map), MessageTypeDefOf.NeutralEvent, false);
            }

            Destroy();
        }

        /// <summary>The destination is gone: fly home with the cargo, which is set down beside the pad.</summary>
        public void TurnHome() => delivered = true;

        /// <summary>Lost in the world (home map gone): the aircraft and what it carries are gone.</summary>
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
            string own;
            if (phase == SnowGoosePhase.Unload)
            {
                own = "HD_CQ10B_Phase_Unloading".Translate();
            }
            else if (delivered)
            {
                own = "HD_CQ10B_Phase_Homeward".Translate(homeMap?.Parent?.LabelCap ?? "");
            }
            else
            {
                own = "HD_CQ10B_Phase_Outbound".Translate((destination ?? homeMap?.Parent)?.LabelCap ?? "");
            }

            if (cargo.Count > 0)
            {
                own += "\n" + "HD_CQ10B_CargoAboard".Translate(cargo.ContentsString);
            }

            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    /// <summary>The CQ-10B between maps. Arriving, it comes in over the map's edge; if the map is gone it turns home.</summary>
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
        public Map FlyingTo
        {
            get
            {
                SnowGooseFlight flight = Flight;
                return flight == null ? null : flight.Homeward ? flight.HomeMap : flight.Destination?.HasMap == true ? flight.Destination.Map : null;
            }
        }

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
            Map home = flight.HomeMap != null && Find.Maps.Contains(flight.HomeMap) ? flight.HomeMap : null;
            Map map = flight.Homeward ? home : flight.Destination != null && !flight.Destination.Destroyed && flight.Destination.HasMap ? flight.Destination.Map : null;
            if (map == null)
            {
                if (flight.Homeward || home == null)
                {
                    holder.Remove(flight);
                    flight.Lose();
                    Destroy();
                    return;
                }

                // The destination's map closed while it was on the way: it brings the cargo back.
                Messages.Message("HD_CQ10B_TargetGone".Translate(), this, MessageTypeDefOf.NeutralEvent, false);
                flight.TurnHome();
                SetLeg(to, home.Tile);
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
            string target = flight == null ? "" : flight.Homeward ? flight.HomeMap?.Parent?.LabelCap ?? "" : flight.Destination?.LabelCap ?? "";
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
