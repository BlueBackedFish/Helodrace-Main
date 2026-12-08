using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>The raid's mission (design 12). A deliberate attack is the default and adds nothing.</summary>
    public enum RaidMissionKind { DeliberateAttack, HastyAttack, Sabotage, Patrol, Outpost, Ambush }

    /// <summary>
    /// Mission playbooks (N12, design 9.2, 12) on top of the operation plan. Everything runs in
    /// the platoon's 600-tick cycle and the squads' 180-tick review: no per-pawn loop, and a
    /// deliberate attack returns at once. A mission ends in a planned withdrawal when its goal is
    /// reached or its time is up, whatever the pressure.
    /// </summary>
    [DoctrineRaidAI]
    public static class RaidPlaybooks
    {
        public const int DefaultTimeLimitTicks = 18000;
        public const float WaypointArrivalRadius = 8f, PatrolRadius = 30f, PatrolOrderRadius = 4f, WaypointSearchRadius = 6f;
        public const float OutpostMinRange = 24f, OutpostMaxRange = 42f, OutpostHoldRadius = 6f;
        public const float SabotageOrderRadius = 4f, AmbushMoveRadius = 8f, AmbushStandOff = 18f;
        public const int PatrolWaypointCount = 4;

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        /// <summary>
        /// Doctrine eligibility (design 12): 1945 neither infiltrates nor raids for sabotage; the
        /// Marine doctrine can fly every mission here.
        /// </summary>
        public static bool IsAllowed(RaidDoctrineDef doctrine, RaidMissionKind kind)
        {
            if (doctrine == null) return kind == RaidMissionKind.DeliberateAttack;
            if (doctrine.contactDrill == ContactDrill.AwaitOrders) return kind != RaidMissionKind.Ambush && kind != RaidMissionKind.Sabotage;
            return true;
        }

        /// <summary>
        /// Whether a newly generated force is given a mission by <see cref="PickMission"/>. Off,
        /// every force starts on a deliberate attack (the audit's fixed scenes turn it off).
        /// </summary>
        public static bool EnableAutoMissionSelection = true;

        private const int MissionSalt = 0x52414944;

        /// <summary>
        /// The doctrine's mission for a raid, a pure function of the seed (no Rand state).
        /// 1945: deliberate 50%, hasty 20%, patrol 15%, outpost 15%. Marine: deliberate 45%,
        /// hasty 20%, sabotage 20%, ambush 15%.
        /// </summary>
        public static RaidMissionKind PickMission(RaidDoctrineDef doctrine, int seed)
        {
            if (doctrine == null) return RaidMissionKind.DeliberateAttack;
            uint h = (uint)Gen.HashCombineInt(seed, MissionSalt);
            // The plain combine is near-linear in consecutive seeds; one integer mix spreads it.
            h ^= h >> 16; h *= 0x45d9f3bu; h ^= h >> 16;
            int roll = (int)(h % 100u);
            if (doctrine.contactDrill == ContactDrill.AwaitOrders)
                return roll < 50 ? RaidMissionKind.DeliberateAttack : roll < 70 ? RaidMissionKind.HastyAttack
                    : roll < 85 ? RaidMissionKind.Patrol : RaidMissionKind.Outpost;
            return roll < 45 ? RaidMissionKind.DeliberateAttack : roll < 65 ? RaidMissionKind.HastyAttack
                : roll < 85 ? RaidMissionKind.Sabotage : RaidMissionKind.Ambush;
        }

        /// <summary>The mission's worth in the will to accept losses (design 9.2): sweeping high, sabotage middle, patrol and outpost low.</summary>
        public static float MissionWillMultiplier(RaidMissionKind kind)
        {
            switch (kind)
            {
                case RaidMissionKind.Ambush: return 0.90f;
                case RaidMissionKind.Sabotage: return 0.85f;
                case RaidMissionKind.Patrol:
                case RaidMissionKind.Outpost: return 0.70f;
                default: return 1.0f;
            }
        }

        /// <summary>Gives the force a mission its doctrine allows. Returns false, changing nothing, otherwise.</summary>
        public static bool TrySetMission(RaidForce force, RaidMissionKind kind, Thing sabotageTarget = null)
        {
            if (force == null || !IsAllowed(force.doctrine, kind)) return false;
            OperationPlan plan = force.Plan;
            plan.mission = kind;
            plan.missionComplete = false;
            plan.missionStartTick = -1;
            plan.stealthActive = kind == RaidMissionKind.Ambush;
            plan.patrolWaypoints.Clear();
            plan.patrolIndex = 0;
            plan.sabotageTarget = kind == RaidMissionKind.Sabotage ? sabotageTarget : null;
            plan.sabotageAssigned = plan.sabotageTarget != null;
            plan.outpostCell = IntVec3.Invalid;
            return true;
        }

        /// <summary>The first casualty, shot or sight of the enemy ends an infiltration: it becomes a deliberate attack.</summary>
        public static void BreakStealth(RaidForce force, int tick)
        {
            OperationPlan plan = force?.plan;
            if (plan == null || !plan.stealthActive) return;
            plan.stealthActive = false;
            if (plan.mission == RaidMissionKind.Ambush) plan.mission = RaidMissionKind.DeliberateAttack;
        }

        /// <summary>An outpost holds its ground: no offensive maneuver toward the colony.</summary>
        public static bool HoldsGround(RaidForce force)
        {
            OperationPlan plan = force.plan;
            return plan != null && plan.mission == RaidMissionKind.Outpost && !plan.missionComplete && !plan.withdrawing;
        }

        /// <summary>
        /// The standing order of a squad out of contact under the mission, if it has one: patrol to
        /// the current waypoint, hold the outpost, go for the sabotage target, or infiltrate to the
        /// assault position. A deliberate or hasty attack has none (the Lord's duty runs).
        /// </summary>
        public static bool TryIdleOrder(RaidForce force, out RaidOrder order, out IntVec3 focus, out float radius)
        {
            order = RaidOrder.None; focus = IntVec3.Invalid; radius = 0f;
            OperationPlan plan = force.plan;
            if (plan == null || plan.withdrawing || plan.missionComplete) return false;
            switch (plan.mission)
            {
                case RaidMissionKind.Patrol:
                    if (plan.patrolWaypoints.Count == 0) return false;
                    order = RaidOrder.Advance; focus = plan.patrolWaypoints[plan.patrolIndex % plan.patrolWaypoints.Count]; radius = PatrolOrderRadius;
                    return true;
                case RaidMissionKind.Outpost:
                    if (!plan.outpostCell.IsValid) return false;
                    order = RaidOrder.Hold; focus = plan.outpostCell; radius = OutpostHoldRadius;
                    return true;
                case RaidMissionKind.Sabotage:
                    Thing target = plan.sabotageTarget;
                    if (target == null || target.Destroyed || !target.Spawned) return false;
                    order = RaidOrder.Advance; focus = target.Position; radius = SabotageOrderRadius;
                    return true;
                case RaidMissionKind.Ambush:
                    if (!plan.stealthActive || !plan.assaultPos.IsValid) return false;
                    // Dispersed: a wide radius, every member finding his own way in.
                    order = RaidOrder.Move; focus = plan.assaultPos; radius = AmbushMoveRadius;
                    return true;
                default:
                    return false;
            }
        }

        // ---- The 600-tick cycle ----

        /// <summary>One playbook step of the platoon's cycle; a deliberate attack returns at once.</summary>
        public static void TickMission(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (plan.mission == RaidMissionKind.DeliberateAttack || plan.withdrawing || plan.missionComplete) return;
            if (plan.missionStartTick < 0) plan.missionStartTick = tick;
            switch (plan.mission)
            {
                case RaidMissionKind.HastyAttack: TickHasty(force, tick); break;
                case RaidMissionKind.Sabotage: TickSabotage(force, map, tick); break;
                case RaidMissionKind.Patrol: TickPatrol(force, map, tick); break;
                case RaidMissionKind.Outpost: TickOutpost(force, map, tick); break;
                case RaidMissionKind.Ambush: TickAmbush(force, map, tick); break;
            }
        }

        /// <summary>The mission is done (goal reached or time up): a planned withdrawal, whatever the pressure (design 9.2).</summary>
        public static void CompleteMission(RaidForce force, Map map, int tick)
        {
            force.Plan.missionComplete = true;
            RaidPlatoonBrain.BeginWithdrawal(force, map, tick);
        }

        private static bool TimeUp(OperationPlan plan, int tick) =>
            plan.missionStartTick >= 0 && tick - plan.missionStartTick >= plan.missionTimeLimitTicks;

        // Hasty attack: no waiting for the support element to win the firefight; the main effort goes at once.
        private static void TickHasty(RaidForce force, int tick)
        {
            OperationPlan plan = force.Plan;
            if (!plan.objectiveCell.IsValid) return;
            bool changed = false;
            if (plan.alternativesTried == 0 && plan.currentCoa != CoaKind.DirectAttack)
            {
                plan.currentCoa = CoaKind.DirectAttack;
                changed = true;
            }
            if (!plan.assaultSignaled)
            {
                plan.assaultSignaled = true;
                plan.assaultSignalTick = tick;
            }
            if (changed) RaidPlatoonBrain.AssignTasks(force);
        }

        private static void TickSabotage(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            Thing target = plan.sabotageTarget;
            if (plan.sabotageAssigned && (target == null || target.Destroyed))
            {
                CompleteMission(force, map, tick);
                return;
            }
            if (target == null)
            {
                target = FindSabotageTarget(force, map);
                if (target == null)
                {
                    // Nothing worth sabotaging: the raid has no business here.
                    CompleteMission(force, map, tick);
                    return;
                }
                plan.sabotageTarget = target;
                plan.sabotageAssigned = true;
            }
            // Out of contact the target is the objective; in contact the enemy in the way is.
            if (!RaidPlatoonBrain.KnownObjective(force, tick).IsValid) plan.objectiveCell = target.Position;
            if (TryIdleOrder(force, out RaidOrder order, out IntVec3 focus, out float radius)) OrderIdleSquads(force, order, focus, radius, tick);
        }

        /// <summary>
        /// A player power plant, battery, comms console or turret, the nearest to the force. The
        /// raid was briefed on it; the choice is fixed for the mission.
        /// </summary>
        public static Thing FindSabotageTarget(RaidForce force, Map map)
        {
            IntVec3 from = RaidPlatoonBrain.Anchor(force);
            if (!from.IsValid) from = map.Center;
            List<Building> buildings = map.listerBuildings.allBuildingsColonist;
            Building best = null;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building b = buildings[i];
                if (b == null || !b.Spawned || b.Destroyed || !IsSabotageTarget(b)) continue;
                int d = b.Position.DistanceToSquared(from);
                if (d < bestDistance || d == bestDistance && best != null && b.thingIDNumber < best.thingIDNumber)
                {
                    best = b;
                    bestDistance = d;
                }
            }
            return best;
        }

        public static bool IsSabotageTarget(Building b) =>
            b is Building_Turret || b.def == ThingDefOf.CommsConsole
            || b.TryGetComp<CompPowerPlant>() != null || b.TryGetComp<CompPowerBattery>() != null;

        private static void TickPatrol(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (TimeUp(plan, tick))
            {
                CompleteMission(force, map, tick);
                return;
            }
            if (plan.patrolWaypoints.Count == 0) BuildPatrolWaypoints(force, map);
            if (plan.patrolWaypoints.Count == 0) return;
            AdvanceWaypointIfArrived(force);
            if (TryIdleOrder(force, out RaidOrder order, out IntVec3 focus, out float radius)) OrderIdleSquads(force, order, focus, radius, tick);
        }

        // Arrived: on to the next point of the round. Returns whether the index moved.
        private static bool AdvanceWaypointIfArrived(RaidForce force)
        {
            OperationPlan plan = force.Plan;
            plan.patrolIndex %= plan.patrolWaypoints.Count;
            float distance = RaidPlatoonBrain.MeanDistance(force, plan.patrolWaypoints[plan.patrolIndex]);
            if (distance < 0f || distance > WaypointArrivalRadius) return false;
            plan.patrolIndex = (plan.patrolIndex + 1) % plan.patrolWaypoints.Count;
            return true;
        }

        /// <summary>
        /// The squads' 180-tick review between platoon cycles: a patrol that reached its waypoint
        /// is sent on to the next one at once instead of waiting up to 600 ticks there. Only the
        /// waypoint check runs here; time limit and waypoint building stay in the platoon cycle.
        /// Returns whether the patrol moved on.
        /// </summary>
        public static bool CheckPatrolArrival(RaidForce force, int tick)
        {
            OperationPlan plan = force.Plan;
            if (plan.mission != RaidMissionKind.Patrol || plan.withdrawing || plan.missionComplete || plan.patrolWaypoints.Count == 0) return false;
            if (!AdvanceWaypointIfArrived(force)) return false;
            if (TryIdleOrder(force, out RaidOrder order, out IntVec3 focus, out float radius)) OrderIdleSquads(force, order, focus, radius, tick);
            return true;
        }

        /// <summary>
        /// Up to four points <see cref="PatrolRadius"/> around the colony, a quarter turn apart,
        /// starting on the force's own side. Only points the force can reach are kept.
        /// </summary>
        public static void BuildPatrolWaypoints(RaidForce force, Map map)
        {
            OperationPlan plan = force.Plan;
            plan.patrolWaypoints.Clear();
            plan.patrolIndex = 0;
            IntVec3 from = RaidPlatoonBrain.Anchor(force);
            if (!from.IsValid) return;
            IntVec3 center = ColonyCenter(map);
            float start = MathF.Atan2(from.z - center.z, from.x - center.x);
            for (int k = 0; k < PatrolWaypointCount; k++)
            {
                float angle = start + k * (MathF.PI / 2f);
                IntVec3 c = Clamp(map, center.x + (int)MathF.Round(MathF.Cos(angle) * PatrolRadius), center.z + (int)MathF.Round(MathF.Sin(angle) * PatrolRadius));
                c = CellFinder.StandableCellNear(c, map, WaypointSearchRadius);
                if (!c.IsValid || plan.patrolWaypoints.Contains(c)) continue;
                if (!map.reachability.CanReach(from, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) continue;
                plan.patrolWaypoints.Add(c);
            }
        }

        private static void TickOutpost(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (TimeUp(plan, tick))
            {
                CompleteMission(force, map, tick);
                return;
            }
            if (!plan.outpostCell.IsValid) plan.outpostCell = FindOutpostCell(force, map);
            if (TryIdleOrder(force, out RaidOrder order, out IntVec3 focus, out float radius)) OrderIdleSquads(force, order, focus, radius, tick);
        }

        /// <summary>
        /// A covered position <see cref="OutpostMinRange"/>..<see cref="OutpostMaxRange"/> cells from
        /// the colony on the force's side, in sight of it (the terrain sectors' best cover); the
        /// standable cell at 33 cells when the sectors have none yet.
        /// </summary>
        public static IntVec3 FindOutpostCell(RaidForce force, Map map)
        {
            IntVec3 from = RaidPlatoonBrain.Anchor(force);
            if (!from.IsValid) return IntVec3.Invalid;
            IntVec3 center = ColonyCenter(map);
            float dx = from.x - center.x, dz = from.z - center.z;
            float length = MathF.Sqrt(dx * dx + dz * dz);
            float mid = (OutpostMinRange + OutpostMaxRange) * 0.5f;
            IntVec3 anchor = length < 1f ? from
                : Clamp(map, center.x + (int)MathF.Round(dx / length * mid), center.z + (int)MathF.Round(dz / length * mid));
            anchor = CellFinder.StandableCellNear(anchor, map, WaypointSearchRadius);
            if (!anchor.IsValid || !map.reachability.CanReach(from, anchor, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) anchor = from;
            MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
            terrain?.EnsureInitialized();
            IntVec3 covered = terrain?.FindSupportPosition(anchor, center, force.faction, OutpostMinRange, OutpostMaxRange) ?? IntVec3.Invalid;
            return covered.IsValid ? covered : anchor;
        }

        private static void TickAmbush(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (!plan.stealthActive) return;
            if (!plan.assaultPos.IsValid)
            {
                IntVec3 from = RaidPlatoonBrain.Anchor(force);
                if (!from.IsValid) return;
                IntVec3 center = ColonyCenter(map);
                MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
                IntVec3 pos = terrain?.FindFlankPosition(from, center, IntVec3.Invalid, force.faction, plan.flankSide) ?? IntVec3.Invalid;
                if (!pos.IsValid)
                {
                    // The plain stand-off point on the force's side of the colony.
                    float dx = from.x - center.x, dz = from.z - center.z;
                    float length = MathF.Sqrt(dx * dx + dz * dz);
                    pos = length < 1f ? from : Clamp(map, center.x + (int)MathF.Round(dx / length * AmbushStandOff), center.z + (int)MathF.Round(dz / length * AmbushStandOff));
                    pos = CellFinder.StandableCellNear(pos, map, WaypointSearchRadius);
                }
                plan.assaultPos = pos;
            }
            if (TryIdleOrder(force, out RaidOrder order, out IntVec3 focus, out float radius)) OrderIdleSquads(force, order, focus, radius, tick);
        }

        // ---- Helpers ----

        /// <summary>The mean position of the player's buildings; the map center without any.</summary>
        public static IntVec3 ColonyCenter(Map map)
        {
            List<Building> buildings = map.listerBuildings.allBuildingsColonist;
            long sx = 0, sz = 0;
            int n = 0;
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i] == null || !buildings[i].Spawned) continue;
                sx += buildings[i].Position.x; sz += buildings[i].Position.z; n++;
            }
            return n > 0 ? new IntVec3((int)(sx / n), 0, (int)(sz / n)) : map.Center;
        }

        private static IntVec3 Clamp(Map map, int x, int z) =>
            new IntVec3(Math.Clamp(x, 2, map.Size.x - 3), 0, Math.Clamp(z, 2, map.Size.z - 3));

        private static bool InContactTree(RaidUnit unit, int tick)
        {
            if (unit.InContact(tick)) return true;
            for (int i = 0; i < unit.children.Count; i++)
                if (InContactTree(unit.children[i], tick)) return true;
            return false;
        }

        /// <summary>
        /// The standing order to every present member whose squad is out of contact. Members held at
        /// a funnel, at a drone operator's post or withdrawing keep their orders; a squad in contact fights.
        /// </summary>
        public static void OrderIdleSquads(RaidForce force, RaidOrder order, IntVec3 focus, float radius, int tick)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                List<RaidMember> members = unit.members;
                bool checkedContact = false, contact = false;
                for (int i = 0; i < members.Count; i++)
                {
                    RaidMember m = members[i];
                    if (!Present(m) || m.funnelHold || m.order == RaidOrder.Withdraw || RaidDrones.IsOperatorPost(m)) continue;
                    if (!checkedContact)
                    {
                        checkedContact = true;
                        contact = InContactTree(RaidSquadBrain.SquadOf(m), tick);
                    }
                    if (contact) break;
                    RaidDuties.Order(m, order, focus, radius, tick);
                }
            }
        }
    }
}
