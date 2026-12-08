using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Building entry and room clearing (design N11, 7): per faction, the rooms its raiders
    /// entered and found empty, shared by every squad of the faction for
    /// <see cref="ClearedLifetimeTicks"/>. Rooms, doors and interiors come from RimWorld's own
    /// room and region graph; nothing is flood-filled and nothing runs per tick. Not saved:
    /// after a load the rooms are cleared again.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class MapComponent_RaidRoomClear : MapComponent
    {
        public const int ClearedLifetimeTicks = 3600;
        public const int MaxSightMembers = 4;
        public const float InteriorMinDistance = 2f, InteriorMaxDistance = 5f;

        // faction.loadID -> (room.ID -> tick cleared)
        private readonly Dictionary<int, Dictionary<int, int>> clearedByFaction = new Dictionary<int, Dictionary<int, int>>();

        // Scratch: door cells of one room, nearest first. Main thread only.
        private static readonly List<IntVec3> doorBuffer = new List<IntVec3>();
        private static readonly Pawn[] eyes = new Pawn[MaxSightMembers];

        public MapComponent_RaidRoomClear(Map map) : base(map) { }

        public static MapComponent_RaidRoomClear For(Map map) => map?.GetComponent<MapComponent_RaidRoomClear>();

        private static bool Indoors(Room room) => room != null && !room.PsychologicallyOutdoors && !room.IsDoorway;

        public bool IsCleared(Faction faction, Room room, int tick)
        {
            if (faction == null || !Indoors(room)) return false;
            return clearedByFaction.TryGetValue(faction.loadID, out Dictionary<int, int> rooms)
                && rooms.TryGetValue(room.ID, out int at) && tick - at < ClearedLifetimeTicks && tick >= at;
        }

        public void MarkCleared(Faction faction, Room room, int tick)
        {
            if (faction == null || !Indoors(room)) return;
            if (!clearedByFaction.TryGetValue(faction.loadID, out Dictionary<int, int> rooms))
                clearedByFaction[faction.loadID] = rooms = new Dictionary<int, int>();
            rooms[room.ID] = tick;
        }

        /// <summary>
        /// The door into the room nearest <paramref name="from"/> that is not in one of the faction's
        /// fatal funnels and can be reached. Doors are found through the room's region links.
        /// Invalid when every door is a funnel or none is reachable: then nobody is sent in.
        /// </summary>
        public IntVec3 FindEntryDoor(IntVec3 from, Room targetRoom, Map map, MapComponent_RaidDanger danger, Faction faction)
        {
            if (!Indoors(targetRoom) || !from.IsValid) return IntVec3.Invalid;
            doorBuffer.Clear();
            List<Region> regions = targetRoom.Regions;
            for (int r = 0; r < regions.Count; r++)
            {
                Region region = regions[r];
                List<RegionLink> links = region.links;
                for (int l = 0; l < links.Count; l++)
                {
                    Region other = links[l].GetOtherRegion(region);
                    Building_Door door = other?.door;
                    if (door == null || !door.Spawned) continue;
                    IntVec3 cell = door.Position;
                    if (doorBuffer.Contains(cell) || danger?.InFunnel(faction, cell) == true) continue;
                    doorBuffer.Add(cell);
                }
            }
            doorBuffer.Sort((a, b) => a.DistanceToSquared(from).CompareTo(b.DistanceToSquared(from)));
            for (int i = 0; i < doorBuffer.Count; i++)
                if (map.reachability.CanReach(from, doorBuffer[i], PathEndMode.Touch, TraverseMode.PassDoors, Danger.Deadly)) return doorBuffer[i];
            return IntVec3.Invalid;
        }

        /// <summary>
        /// A standable cell of the room 2..5 cells from the door, nearest first, that is neither in a
        /// fatal funnel nor a passage: where the entry team goes to clear the room.
        /// </summary>
        public IntVec3 FindInteriorCell(Room targetRoom, IntVec3 nearDoor, Map map, MapComponent_RaidDanger danger, Faction faction)
        {
            if (!Indoors(targetRoom) || !nearDoor.IsValid) return IntVec3.Invalid;
            int start = GenRadial.NumCellsInRadius(InteriorMinDistance - 0.01f), end = GenRadial.NumCellsInRadius(InteriorMaxDistance);
            for (int i = start; i < end; i++)
            {
                IntVec3 c = nearDoor + GenRadial.RadialPattern[i];
                if (!c.InBounds(map) || !c.Standable(map) || c.GetRoom(map) != targetRoom) continue;
                if (danger != null ? danger.InFunnel(faction, c) || danger.IsChoke(c) : c.GetDoor(map) != null) continue;
                return c;
            }
            return IntVec3.Invalid;
        }

        /// <summary>
        /// The unit has someone inside the room, no contact it knows of is in the room, and up to
        /// <see cref="MaxSightMembers"/> members inside see no live hostile in it: the room is cleared
        /// for the faction, the unit forgets the contacts it had placed there, and the platoon counts
        /// it as progress (design 9.2).
        /// </summary>
        public bool CheckAndMarkCleared(RaidUnit unit, Room room, Map map, int tick)
        {
            if (unit == null || !Indoors(room)) return false;
            int inside = 0;
            System.Array.Clear(eyes, 0, eyes.Length);
            foreach (RaidMember m in unit.AllMembers)
            {
                Pawn p = m.pawn;
                if (p == null || !p.Spawned || p.Dead || p.Downed || p.Map != map || p.Position.GetRoom(map) != room) continue;
                if (inside < MaxSightMembers) eyes[inside] = p;
                inside++;
            }
            if (inside == 0) return false;
            // A contact still being seen or shot at from the room (refreshed within a review) keeps it uncleared.
            if (LiveContactIn(unit, room, map, tick)) return false;
            int observers = System.Math.Min(inside, MaxSightMembers);
            for (int o = 0; o < observers; o++)
            {
                Pawn eye = eyes[o];
                List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(eye);
                for (int i = 0; i < targets.Count; i++)
                {
                    Thing thing = targets[i].Thing;
                    if (thing == null || !thing.Spawned || thing.Map != map) continue;
                    if (thing is Pawn hostile && (hostile.Dead || hostile.Downed)) continue;
                    if (thing.Position.GetRoom(map) != room) continue;
                    if (GenSight.LineOfSight(eye.Position, thing.Position, map, true)) return false;
                }
            }
            MarkCleared(unit.force.faction, room, tick);
            ForgetContactsIn(unit, room, map);
            unit.force.Plan.lastProgressTick = tick;
            return true;
        }

        private static bool LiveContactIn(RaidUnit unit, Room room, Map map, int tick)
        {
            List<ContactTrack> contacts = unit.Situation.contacts;
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack t = contacts[i];
                if (tick - t.lastObservedTick < RaidSquadBrain.ReviewIntervalTicks && t.estimatedCell.IsValid && t.estimatedCell.InBounds(map)
                    && t.estimatedCell.GetRoom(map) == room) return true;
            }
            for (int i = 0; i < unit.children.Count; i++)
                if (LiveContactIn(unit.children[i], room, map, tick)) return true;
            return false;
        }

        // The room was looked into and found empty: older contacts placed there are gone.
        private static void ForgetContactsIn(RaidUnit unit, Room room, Map map)
        {
            List<ContactTrack> contacts = unit.Situation.contacts;
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                IntVec3 c = contacts[i].estimatedCell;
                if (c.IsValid && c.InBounds(map) && c.GetRoom(map) == room) contacts.RemoveAt(i);
            }
            for (int i = 0; i < unit.children.Count; i++) ForgetContactsIn(unit.children[i], room, map);
        }
    }
}
