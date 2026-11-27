using System;
using Helodrace.Ballistics;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace
{
    /// <summary>
    /// The Vesenica State's unarmed MQ-1 Predator (Docs/HighFaction_Contact.md): it comes in over a map edge on the
    /// MQ-1's flight profile, circles the map centre for a short while, then flies straight out over the opposite edge
    /// and is gone. It takes no commands and uncovers nothing; <see cref="GameComponent_HighContact"/> sends it, and its
    /// line's start quest appears once it has left.
    /// </summary>
    public class HighContactFlyover : FixedWingUav
    {
        public const string FlyingDefName = "HD_MQ1_HighFlyover";
        /// <summary>Time circling over the colony, ticks (3 in-game hours).</summary>
        public const int LoiterTicks = 3 * GenDate.TicksPerHour;

        private float leaveHeading;

        protected override DroneFlightProfile Profile => PredatorUav.PredatorProfile;
        protected override float OrbitRadius => 40f;
        protected override float RevealRadius => 0f;
        protected override float LiftCells => 2.5f;
        protected override float ShadowOffsetCells => 4f;
        protected override string ShadowTexPath => "Weapons/ModernWar/Drones/HD_MQ1_Shadow";
        protected override int MaxEnduranceTicks => LoiterTicks;
        public override Faction OwnerFaction => GameComponent_HighContact.HighFaction;

        /// <summary>Spawns the flyover just outside a random edge of <paramref name="map"/>, heading in to circle its centre.</summary>
        public static HighContactFlyover SendOver(Map map)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(FlyingDefName);
            if (def == null || map == null)
            {
                return null;
            }

            Vector2 size = new Vector2(map.Size.x, map.Size.z);
            float inbound = Rand.Range(0f, 360f);
            Vector2 entry = DroneExpedition.EdgeEntryPoint(size, inbound);
            IntVec3 cell = new IntVec3(
                Math.Clamp((int)MathF.Floor(entry.X), 0, map.Size.x - 1), 0,
                Math.Clamp((int)MathF.Floor(entry.Y), 0, map.Size.z - 1));
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(def), cell, map) is HighContactFlyover uav))
            {
                return null;
            }

            uav.PlaceInFlight(entry, inbound + 180f, uav.Profile.CruiseSpeed);
            uav.flightTicks = uav.ClimbTicks; // already at working height
            uav.enduranceTicks = LoiterTicks;
            uav.SetOrbit(map.Center);
            return uav;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref leaveHeading, "leaveHeading");
        }

        protected override void TickMode()
        {
            if (mode != UavMode.Leaving)
            {
                base.TickMode();
                return;
            }

            Fly(leaveHeading, Profile.CruiseSpeed, mayLeave: true);
            if (DroneExpedition.IsClearOfMap(FlatPosition, MapSize))
            {
                Destroy(DestroyMode.Vanish);
                GameComponent_HighContact.Instance?.Notify_FlyoverLeft();
            }
        }

        /// <summary>Loiter over: straight out along the current heading, rounded away from the map centre.</summary>
        protected override void OnEnduranceSpent()
        {
            Vector2 away = FlatPosition - MapSize * 0.5f;
            leaveHeading = away.LengthSquared() > 1f ? DroneFlightModel.HeadingOf(away) : heading;
            mode = UavMode.Leaving;
            Messages.Message("HD_HighContact_FlyoverLeaving".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
        }

        public override string GetInspectString() => "HD_HighContact_FlyoverInspect".Translate().ToString();
    }
}
