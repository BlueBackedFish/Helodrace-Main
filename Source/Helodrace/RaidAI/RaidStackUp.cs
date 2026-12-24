using System.Collections.Generic;
using Helodrace.Tactics;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    public enum StackUpStage { None, Forming, Prep, Execute }

    /// <summary>
    /// One squad's pre-breach stack-up (design 7, N11 entry). Volatile: not saved, a squad
    /// loaded mid-stack simply starts its entry again on the next review.
    /// </summary>
    public sealed class StackUpState
    {
        public StackUpStage stage;
        // The door (or breachable wall) cell the entry team goes through.
        public IntVec3 breachCell = IntVec3.Invalid;
        public IntVec3 interiorCell = IntVec3.Invalid;
        // Cardinal unit vector from the exterior through the breach into the room.
        public IntVec3 entryDir = IntVec3.Zero;
        public int targetRoomId = -1;
        public readonly List<IntVec3> slots = new List<IntVec3>(4);
        public readonly List<RaidMember> entryTeam = new List<RaidMember>(4);
        // Step 21: the distinct cells inside the entry team advances on at Execute, one per member.
        public readonly List<IntVec3> fanCells = new List<IntVec3>(4);
        public int stageStartTick, prepOrdnanceTick = -1;
        public bool prepPeekDone, prepOrdnanceIssued;
        // Step 23: the barrier has fallen and the post-breach look and grenade were done; the hole stays open.
        public bool postBreachPrepDone;
        // After a stack-up timed out the squad goes in directly until this tick, so a blocked
        // stack never repeats Forming -> Timeout forever.
        public int directEntryUntilTick = -99999;
        // Step 16: started on a colony building without contact (the squad was bashing its walls).
        public bool assault;
        // Step 16: the wall or door standing in the breach that the team breaks before going in.
        public Building barrier;
        // Step 26: 0 before, 1 while part of the support is out on security, 2 once it was called back. Post and support cell per man.
        public int securityStage;
        public readonly List<RaidMember> security = new List<RaidMember>(6);
        public readonly List<IntVec3> securityPosts = new List<IntVec3>(6), securityReturn = new List<IntVec3>(6);

        public bool Active => stage != StackUpStage.None;

        public void Clear()
        {
            stage = StackUpStage.None;
            breachCell = IntVec3.Invalid;
            interiorCell = IntVec3.Invalid;
            entryDir = IntVec3.Zero;
            targetRoomId = -1;
            slots.Clear();
            entryTeam.Clear();
            fanCells.Clear();
            stageStartTick = 0;
            prepOrdnanceTick = -1;
            prepPeekDone = false;
            prepOrdnanceIssued = false;
            postBreachPrepDone = false;
            directEntryUntilTick = -99999;
            assault = false;
            barrier = null;
            securityStage = 0;
            security.Clear();
            securityPosts.Clear();
            securityReturn.Clear();
        }
    }

    /// <summary>
    /// Pre-breach stack-up (design 7): before a room is entered the entry team forms up flat on
    /// the exterior wall beside the breach, out of the cone an interior shooter sees through the
    /// opening; the pointman peeks, a frag or smoke goes in when warranted, and the team then
    /// enters together. Slots are computed once per breach; the state machine runs every
    /// <see cref="StackTickInterval"/> ticks only for squads that are stacking, so an idle squad
    /// costs nothing. Without valid slots the squad goes in directly as before.
    /// </summary>
    [DoctrineRaidAI]
    public static class RaidStackUp
    {
        public const int StackTickInterval = 30;
        public const int FormingReachTicks = 60, FormingTimeoutTicks = 300, FormingLateTicks = 240, PrepTimeoutTicks = 120, PrepReadyTicks = 45, ExecuteTimeoutTicks = 480;
        // After a timeout the squad enters directly for this long.
        public const int DirectEntryTicks = 900;
        // Step 21: with a slot for every team member each holds his own wall-shoulder tile; only a team
        // sharing slots keeps the wider radii.
        public const float SlotArrivalRadius = 1.2f, SlotHoldRadius = 1.0f, SharedSlotArrivalRadius = 1.8f, SharedSlotHoldRadius = 1.5f;
        // Step 21: on Execute each entry member advances on his own cell inside, up to this deep and wide.
        public const int FanDepth = 5, FanWidth = 3;
        public const float FanRadius = 2.5f;

        public static float ArrivalRadius(StackUpState state) => state.slots.Count >= state.entryTeam.Count ? SlotArrivalRadius : SharedSlotArrivalRadius;
        public static float HoldRadius(int slots, int team) => slots >= team ? SlotHoldRadius : SharedSlotHoldRadius;
        // cos of the opening's exposure cone. Step 23: the diagonal next to the opening (cos 0.707) is
        // inside it, so the opening is left clear; the stack starts two cells along the wall (cos 0.447).
        // A team still short of slots falls back to the wider cone, where that diagonal is outside.
        public const float ExposureConeCos = 0.55f, FallbackExposureConeCos = 0.75f;
        // Step 21: a team short of slots within MaxShoulderOffset looks out to MaxWideShoulderOffset.
        public const int MaxPeekSightChecks = 4, MaxShoulderOffset = 4, MaxWideShoulderOffset = 5, MaxSlots = 4;
        public const float SlotCoverScore = 0.4f, SmokeThreatPenalty = 0.5f;

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        /// <summary>Whether the cell lies in the cone an interior shooter covers through the opening (or on it).</summary>
        public static bool IsInExposureCone(IntVec3 candidate, IntVec3 breachCell, IntVec3 entryDir, float coneCos = ExposureConeCos)
        {
            float vx = candidate.x - breachCell.x, vz = candidate.z - breachCell.z;
            float len = System.MathF.Sqrt(vx * vx + vz * vz);
            if (len < 0.01f) return true;
            float dot = (vx * -entryDir.x + vz * -entryDir.z) / len;
            return dot > coneCos;
        }

        /// <summary>The cardinal direction from outside through the breach into the room; Zero when none.</summary>
        public static IntVec3 ResolveEntryDir(IntVec3 breachCell, Room targetRoom, Map map)
        {
            if (targetRoom == null || !breachCell.InBounds(map)) return IntVec3.Zero;
            for (int i = 0; i < 4; i++)
            {
                IntVec3 dir = GenAdj.CardinalDirections[i];
                IntVec3 inside = breachCell + dir, outside = breachCell - dir;
                if (!inside.InBounds(map) || !outside.InBounds(map)) continue;
                if (inside.GetRoom(map) == targetRoom && outside.GetRoom(map) != targetRoom) return dir;
            }
            return IntVec3.Zero;
        }

        private static IntVec3 Scale(IntVec3 v, int k) => new IntVec3(v.x * k, 0, v.z * k);

        /// <summary>
        /// Up to <see cref="MaxSlots"/> stack slots on the exterior wall shoulders of the breach,
        /// first one cell out from the wall, then two. A slot is standable, reachable, outside the
        /// room, out of fatal funnels and passages, and outside the exposure cone; cells against
        /// the wall or in cover come first. Step 23: a slot is always on the team's own side of the
        /// wall, in sight of the cell in front of the breach and in its room, never behind a
        /// perpendicular or corner wall; the first two passes also keep out of sight from two cells
        /// inside the breach, so the opening stays clear. Returns whether enough slots were found (2,
        /// or 1 for a team of one or two).
        /// </summary>
        public static bool ComputeStackSlots(IntVec3 breachCell, IntVec3 entryDir, IntVec3 from, Map map, MapComponent_RaidDanger danger,
            Faction faction, List<IntVec3> outSlots, int teamSize = MaxSlots)
        {
            outSlots.Clear();
            if (entryDir == IntVec3.Zero || !breachCell.InBounds(map) || !from.IsValid) return false;
            Room interiorRoom = (breachCell + entryDir).GetRoom(map);
            // Step 17: a wall with the same open air on both sides has no interior to keep the slots out of.
            IntVec3 front = breachCell - entryDir;
            Room frontRoom = front.InBounds(map) ? front.GetRoom(map) : null;
            if (interiorRoom != null && frontRoom == interiorRoom) interiorRoom = null;
            // Step 23: where a shooter inside looks out through the opening from.
            IntVec3 lookFrom = breachCell + Scale(entryDir, 2);
            if (!lookFrom.InBounds(map) || lookFrom.Filled(map)) lookFrom = breachCell + entryDir;
            bool look = lookFrom.InBounds(map);
            var perp = new IntVec3(-entryDir.z, 0, entryDir.x);
            IntVec3 back1 = breachCell - entryDir, back2 = breachCell - Scale(entryDir, 2);
            // Pass 0: cells against the wall or in cover; pass 1: the rest; pass 2 (Step 21), only for a team
            // still short of a slot each: out to MaxWideShoulderOffset and (Step 23) the wider fallback cone,
            // so members do not share a slot.
            for (int pass = 0; pass < 3 && outSlots.Count < MaxSlots; pass++)
            {
                if (pass == 2 && outSlots.Count >= teamSize) break;
                int maxOffset = pass == 2 ? MaxWideShoulderOffset : MaxShoulderOffset;
                float cone = pass == 2 ? FallbackExposureConeCos : ExposureConeCos;
                for (int row = 0; row < 2 && outSlots.Count < MaxSlots; row++)
                {
                    IntVec3 baseCell = row == 0 ? back1 : back2;
                    for (int k = 1; k <= maxOffset && outSlots.Count < MaxSlots; k++)
                        for (int side = 1; side >= -1 && outSlots.Count < MaxSlots; side -= 2)
                        {
                            IntVec3 c = baseCell + Scale(perp, k * side);
                            if (outSlots.Contains(c) || !c.InBounds(map) || !c.Standable(map) || c.GetDoor(map) != null) continue;
                            if (danger != null && (danger.InFunnel(faction, c) || danger.IsChoke(c))) continue;
                            if (IsInExposureCone(c, breachCell, entryDir, cone) || c.GetRoom(map) == interiorRoom) continue;
                            // Step 23, every pass: on the near side of any wall beside the breach.
                            if (frontRoom != null && c.GetRoom(map) != frontRoom || front.InBounds(map) && !GenSight.LineOfSight(front, c, map, true)) continue;
                            bool preferred = (c + entryDir).Filled(map) || CoverUtility.TotalSurroundingCoverScore(c, map) >= SlotCoverScore;
                            if (pass < 2 && (pass == 0) != preferred) continue;
                            // Step 23: the opening stays clear; nobody stacks where a shooter inside sees through it.
                            if (pass < 2 && look && GenSight.LineOfSight(lookFrom, c, map, true)) continue;
                            if (!map.reachability.CanReach(from, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) continue;
                            outSlots.Add(c);
                        }
                }
            }
            return outSlots.Count >= (teamSize <= 2 ? 1 : 2);
        }

        /// <summary>
        /// Step 15: the entry team with the squad's breacher (a sledgehammer, or the vanilla breaching
        /// duty) in slot 1, right behind the pointman, so the breacher stacks with the team instead of
        /// going alone. A breacher already in the team is moved there; one from elsewhere in the squad
        /// joins unless pinned, withdrawing or in a funnel, and the team stays within <see cref="MaxSlots"/>.
        /// Returns the given list unchanged when there is nothing to do.
        /// </summary>
        public static List<RaidMember> WithBreacher(RaidUnit squad, List<RaidMember> team, MapComponent_RaidDanger danger)
        {
            if (squad == null || team.Count == 0) return team;
            if (team.Exists(m => m.Role.combatFunction == CombatFunction.DroneOperator))
                team = team.FindAll(m => m.Role.combatFunction != CombatFunction.DroneOperator);
            if (team.Count == 0) return team;
            RaidMember breacher = null;
            for (int i = 0; i < team.Count && breacher == null; i++)
                if (RaidSquadBrain.IsBreacher(team[i].pawn) || team[i].breacherHold) breacher = team[i];
            if (breacher == null)
                for (int u = -1; u < squad.children.Count && breacher == null; u++)
                {
                    List<RaidMember> list = u < 0 ? squad.members : squad.children[u].members;
                    for (int i = 0; i < list.Count; i++)
                    {
                        RaidMember m = list[i];
                        // Step 24: the drone operator flies or fires from the headquarters, never goes in with the entry team.
                        if (!Present(m) || m.order == RaidOrder.Withdraw || SuppressionService.State(m.pawn) == SuppressionState.Pinned
                            || m.Role.combatFunction == CombatFunction.DroneOperator) continue;
                        if (danger != null && danger.InFunnel(squad.force.faction, m.pawn.Position)) continue;
                        if (RaidSquadBrain.IsBreacher(m.pawn) || m.breacherHold) { breacher = m; break; }
                    }
                }
            if (breacher == null || team.Count > 1 && team[1] == breacher || team.Count == 1 && team[0] == breacher) return team;
            var result = new List<RaidMember>(team);
            result.Remove(breacher);
            result.Insert(System.Math.Min(1, result.Count), breacher);
            while (result.Count > MaxSlots) result.RemoveAt(result.Count - 1);
            return result;
        }

        /// <summary>
        /// Starts the stack-up:the entry team moves to its slots while the rest supports.
        /// False when no stack is possible here (no entry direction, no slots, a recent timeout):
        /// the caller then sends the team in directly.
        /// </summary>
        public static bool TryBegin(RaidUnit squad, List<RaidMember> entryTeam, IntVec3 breachCell, Room targetRoom, IntVec3 interiorCell,
            Map map, MapComponent_RaidDanger danger, int tick, bool assault = false)
        {
            if (squad == null || entryTeam.Count == 0 || targetRoom == null) return false;
            IntVec3 dir = ResolveEntryDir(breachCell, targetRoom, map);
            return Begin(squad, entryTeam, breachCell, dir, targetRoom.ID, null, interiorCell, map, danger, tick, assault);
        }

        /// <summary>
        /// Step 17: a stack-up on a hostile perimeter wall or door with no indoor room behind it (a
        /// walled, unroofed courtyard). The barrier is broken in Prep and the team goes through to
        /// <paramref name="interiorCell"/>; no room is checked or cleared (targetRoomId -1).
        /// </summary>
        public static bool TryBeginWallBreach(RaidUnit squad, List<RaidMember> entryTeam, Building barrier, IntVec3 dir, IntVec3 interiorCell,
            Map map, MapComponent_RaidDanger danger, int tick)
        {
            if (squad == null || entryTeam.Count == 0 || barrier == null || !barrier.Spawned) return false;
            return Begin(squad, entryTeam, barrier.Position, dir, -1, barrier, interiorCell, map, danger, tick, assault: true);
        }

        private static bool Begin(RaidUnit squad, List<RaidMember> entryTeam, IntVec3 breachCell, IntVec3 dir, int roomId, Building barrier,
            IntVec3 interiorCell, Map map, MapComponent_RaidDanger danger, int tick, bool assault)
        {
            StackUpState state = squad.StackUp;
            if (state.Active || tick < state.directEntryUntilTick) return false;
            if (dir == IntVec3.Zero) return false;
            IntVec3 from = entryTeam[0].pawn.Position;
            var slots = new List<IntVec3>(MaxSlots);
            if (!ComputeStackSlots(breachCell, dir, from, map, danger, squad.force.faction, slots, entryTeam.Count)) return false;
            int keepUntil = state.directEntryUntilTick;
            state.Clear();
            state.directEntryUntilTick = keepUntil;
            state.assault = assault;
            state.stage = StackUpStage.Forming;
            state.stageStartTick = tick;
            state.breachCell = breachCell;
            state.interiorCell = interiorCell;
            state.entryDir = dir;
            state.targetRoomId = roomId;
            state.barrier = barrier;
            state.slots.AddRange(slots);
            state.entryTeam.AddRange(entryTeam);
            float hold = HoldRadius(slots.Count, entryTeam.Count);
            // Step 23: on Advance, so the team keeps its full sight (and fires) on the way to the wall.
            for (int i = 0; i < entryTeam.Count; i++)
                RaidDuties.Order(entryTeam[i], RaidOrder.Advance, slots[i % slots.Count], hold, tick);
            squad.RecordDecision("StackUp:Forming", tick);
            return true;
        }

        /// <summary>Step 23: the stack-up's wall or door has fallen (or was already got through).</summary>
        public static bool Breached(StackUpState state) => state.postBreachPrepDone || state.barrier != null && !BarrierStands(state.barrier);

        private static bool AnyInContact(RaidUnit unit, int tick)
        {
            if (unit.InContact(tick)) return true;
            for (int i = 0; i < unit.children.Count; i++)
                if (AnyInContact(unit.children[i], tick)) return true;
            return false;
        }

        /// <summary>
        /// Step 26: ends the stack-up and takes back the slot orders nobody will follow up: a member still on its
        /// way to a slot, or holding on one, would stand on that order (the maneuver leaves an assaulting member
        /// alone). Without an order the next review tells it what the others do.
        /// </summary>
        public static void Disband(RaidUnit squad, int tick)
        {
            StackUpState state = squad.StackUp;
            List<RaidMember> left = null;
            for (int i = 0; i < state.entryTeam.Count; i++)
            {
                RaidMember m = state.entryTeam[i];
                if (Present(m) && !m.funnelHold && !m.breacherHold && (m.order == RaidOrder.Advance || m.order == RaidOrder.Hold)
                    && state.slots.Contains(m.orderFocus)) (left ??= new List<RaidMember>()).Add(m);
            }
            state.Clear();
            for (int i = 0; left != null && i < left.Count; i++) RaidDuties.Order(left[i], RaidOrder.None, IntVec3.Invalid, 0f, tick);
        }

        private static void Abort(RaidUnit squad, string reason, int tick, bool directEntry)
        {
            Disband(squad, tick);
            if (directEntry) squad.StackUp.directEntryUntilTick = tick + DirectEntryTicks;
            squad.RecordDecision(reason, tick);
        }

        /// <summary>Advances a stacking squad by one step. Called only while its stack-up is active.</summary>
        public static void TickUnit(RaidUnit squad, Map map, int tick)
        {
            StackUpState state = squad.StackUp;
            if (!state.Active) return;
            if (squad.force.Plan.withdrawing) { Abort(squad, "StackUp:Abort(withdraw)", tick, false); return; }
            int present = 0;
            for (int i = 0; i < state.entryTeam.Count; i++)
                if (Present(state.entryTeam[i])) present++;
            if (present == 0 || map == null) { Abort(squad, "StackUp:Abort(no team)", tick, false); return; }
            // Step 23: once the barrier is down the team goes through the hole it made, whatever a casualty or a
            // lull in contact did meanwhile, so the squad never turns away to break another wall beside it.
            bool breached = Breached(state);
            if (!breached && squad.state == CommandState.Leaderless) { Abort(squad, "StackUp:Abort(leaderless)", tick, false); return; }
            // Step 17: a perimeter wall breach has no room behind it to lose; it ends once through (TickBreached).
            bool perimeter = state.targetRoomId < 0;
            Room room = perimeter || !state.interiorCell.InBounds(map) ? null : state.interiorCell.GetRoom(map);
            if (!perimeter && (room == null || room.PsychologicallyOutdoors))
            {
                // A broken wall opens the room to the outside: the breach is through, the team goes in.
                if (breached && state.stage != StackUpStage.Execute)
                {
                    if (state.stage == StackUpStage.Forming)
                    {
                        state.stage = StackUpStage.Prep;
                        state.stageStartTick = tick;
                        squad.RecordDecision("StackUp:Prep", tick);
                    }
                    TickPrep(squad, state, null, map, tick);
                }
                else if (breached && state.stage == StackUpStage.Execute)
                {
                    if (tick - state.stageStartTick >= ExecuteTimeoutTicks) Abort(squad, "StackUp:Breached", tick, false);
                }
                else Abort(squad, "StackUp:Abort(room gone)", tick, false);
                return;
            }
            // The contact is over: the review's standing orders take over. A building assault started without one.
            if (state.stage != StackUpStage.Execute && !state.assault && !breached && !AnyInContact(squad, tick)) { Abort(squad, "StackUp:Abort(no contact)", tick, false); return; }
            switch (state.stage)
            {
                case StackUpStage.Forming: TickForming(squad, state, present, tick); break;
                case StackUpStage.Prep: TickPrep(squad, state, room, map, tick); break;
                case StackUpStage.Execute:
                    if (perimeter) TickBreached(squad, state, tick);
                    else TickExecute(squad, state, room, map, tick);
                    break;
            }
        }

        public const int PerimeterExecuteTicks = 240;

        // Through a perimeter wall: the team has its advance orders; the stack-up ends once everyone standing
        // is through on his cell (Step 25), at the latest after a short surge.
        private static void TickBreached(RaidUnit squad, StackUpState state, int tick)
        {
            if (tick - state.stageStartTick >= PerimeterExecuteTicks || AllThrough(state)) Abort(squad, "StackUp:Breached", tick, false);
        }

        private static bool AllThrough(StackUpState state)
        {
            bool any = false;
            for (int i = 0; i < state.entryTeam.Count; i++)
            {
                RaidMember m = state.entryTeam[i];
                if (!Present(m) || m.order == RaidOrder.Withdraw) continue;
                IntVec3 at = m.pawn.Position;
                // Past the wall, not merely near a cell just behind it.
                bool past = (at.x - state.breachCell.x) * state.entryDir.x + (at.z - state.breachCell.z) * state.entryDir.z > 0;
                if (!past || !at.InHorDistOf(m.orderFocus, FanRadius + 1f)) return false;
                any = true;
            }
            return any;
        }

        private static void TickForming(RaidUnit squad, StackUpState state, int present, int tick)
        {
            int arrived = 0, cutOff = 0;
            int elapsed = tick - state.stageStartTick;
            float arrival = ArrivalRadius(state), hold = HoldRadius(state.slots.Count, state.entryTeam.Count);
            for (int i = 0; i < state.entryTeam.Count; i++)
            {
                RaidMember m = state.entryTeam[i];
                if (!Present(m) || m.order == RaidOrder.Withdraw) continue;
                IntVec3 slot = state.slots[i % state.slots.Count];
                if (!m.pawn.Position.InHorDistOf(slot, arrival))
                {
                    if (elapsed >= FormingReachTicks && !m.pawn.CanReach(slot, PathEndMode.OnCell, Danger.Deadly)) cutOff++;
                    continue;
                }
                arrived++;
                // On the wall: hold there until the team goes in.
                if (!m.funnelHold) RaidDuties.Order(m, RaidOrder.Hold, slot, hold, tick);
            }
            if (arrived >= System.Math.Max(1, (present * 2 + 2) / 3) || arrived >= 1 && elapsed >= FormingLateTicks)
            {
                state.stage = StackUpStage.Prep;
                state.stageStartTick = tick;
                squad.RecordDecision("StackUp:Prep", tick);
            }
            // Step 26: a door that stood open when the wall was picked has shut between the team and its slots. The
            // approach is picked again from where the squad is, instead of waiting out the timeout.
            else if (cutOff > 0 && arrived + cutOff >= present)
            {
                squad.ClearApproach();
                Abort(squad, "StackUp:Abort(cut off)", tick, false);
            }
            else if (elapsed >= FormingTimeoutTicks) Abort(squad, "StackUp:Timeout", tick, true);
        }

        private static RaidMember Pointman(StackUpState state)
        {
            for (int i = 0; i < state.entryTeam.Count; i++)
                if (Present(state.entryTeam[i])) return state.entryTeam[i];
            return null;
        }

        /// <summary>
        /// The pointman looks round the breach: up to <see cref="MaxPeekSightChecks"/> live hostiles
        /// inside the room are checked for sight from the breach cell; those seen go into the
        /// squad's situation. Returns the first hostile cell seen, Invalid when none.
        /// </summary>
        public static IntVec3 Peek(RaidUnit squad, StackUpState state, Room room, Map map, int tick)
        {
            RaidMember pointman = Pointman(state);
            if (pointman == null) return IntVec3.Invalid;
            IntVec3 seen = IntVec3.Invalid;
            int checks = 0;
            List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(pointman.pawn);
            for (int i = 0; i < targets.Count && checks < MaxPeekSightChecks; i++)
            {
                Thing thing = targets[i].Thing;
                if (thing == null || !thing.Spawned || thing.Map != map) continue;
                if (thing is Pawn p && (p.Dead || p.Downed)) continue;
                if (thing.Position.GetRoom(map) != room) continue;
                checks++;
                if (!GenSight.LineOfSight(state.breachCell, thing.Position, map, true)) continue;
                ContactTrack.Classify(thing, out ContactKind kind, out int range);
                squad.Situation.Observe(thing.thingIDNumber, thing.Position, kind, ContactSource.DirectSight, range, tick);
                if (!seen.IsValid) seen = thing.Position;
            }
            return seen;
        }

        // A fresh observed contact of the squad or its teams inside the room.
        private static IntVec3 KnownInside(RaidUnit unit, Room room, Map map, int tick)
        {
            List<ContactTrack> contacts = unit.Situation.contacts;
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack t = contacts[i];
                if (t.source == ContactSource.Report || tick - t.lastObservedTick > RaidOrdnance.FragContactFreshTicks) continue;
                if (t.estimatedCell.IsValid && t.estimatedCell.InBounds(map) && t.estimatedCell.GetRoom(map) == room) return t.estimatedCell;
            }
            for (int i = 0; i < unit.children.Count; i++)
            {
                IntVec3 c = KnownInside(unit.children[i], room, map, tick);
                if (c.IsValid) return c;
            }
            return IntVec3.Invalid;
        }

        private static bool BreachCovered(StackUpState state, Map map, Faction faction, int tick)
        {
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            if (danger != null)
                for (int i = 0; i < 9; i++)
                {
                    IntVec3 c = state.breachCell + GenAdj.AdjacentCellsAndInside[i];
                    if (danger.InFunnel(faction, c)) return true;
                }
            MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
            return field != null && field.ThreatPenalty(faction, state.breachCell, tick) >= SmokeThreatPenalty;
        }

        // Step 23: a cell on the far side of the breach (along the entry direction) within throw range of it.
        private static bool Beyond(StackUpState state, IntVec3 c) =>
            (c.x - state.breachCell.x) * state.entryDir.x + (c.z - state.breachCell.z) * state.entryDir.z > 0
            && c.InHorDistOf(state.breachCell, RaidOrdnance.MaxThrowRange);

        /// <summary>
        /// Step 23: the pointman looks through the hole just made: up to <see cref="MaxPeekSightChecks"/> live
        /// hostiles beyond it are checked for sight from the breach cell; those seen go into the squad's
        /// situation. Returns the first hostile cell seen, Invalid when none.
        /// </summary>
        public static IntVec3 PeekThroughHole(RaidUnit squad, StackUpState state, Map map, int tick)
        {
            RaidMember pointman = Pointman(state);
            if (pointman == null || state.entryDir == IntVec3.Zero) return IntVec3.Invalid;
            IntVec3 seen = IntVec3.Invalid;
            int checks = 0;
            List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(pointman.pawn);
            for (int i = 0; i < targets.Count && checks < MaxPeekSightChecks; i++)
            {
                Thing thing = targets[i].Thing;
                if (thing == null || !thing.Spawned || thing.Map != map) continue;
                if (thing is Pawn p && (p.Dead || p.Downed)) continue;
                if (!Beyond(state, thing.Position)) continue;
                checks++;
                if (!GenSight.LineOfSight(state.breachCell, thing.Position, map, true)) continue;
                ContactTrack.Classify(thing, out ContactKind kind, out int range);
                squad.Situation.Observe(thing.thingIDNumber, thing.Position, kind, ContactSource.DirectSight, range, tick);
                if (!seen.IsValid) seen = thing.Position;
            }
            return seen;
        }

        // Step 23: a fresh observed contact of the squad or its teams beyond the hole.
        private static IntVec3 KnownBeyond(RaidUnit unit, StackUpState state, Map map, int tick)
        {
            List<ContactTrack> contacts = unit.Situation.contacts;
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack t = contacts[i];
                if (t.source == ContactSource.Report || tick - t.lastObservedTick > RaidOrdnance.FragContactFreshTicks) continue;
                if (t.estimatedCell.IsValid && t.estimatedCell.InBounds(map) && Beyond(state, t.estimatedCell)) return t.estimatedCell;
            }
            for (int i = 0; i < unit.children.Count; i++)
            {
                IntVec3 c = KnownBeyond(unit.children[i], state, map, tick);
                if (c.IsValid) return c;
            }
            return IntVec3.Invalid;
        }

        /// <summary>
        /// Step 23: right after the barrier falls, a frag through the hole at a hostile seen or known beyond
        /// it (only with every friendly <see cref="RaidOrdnance.FragFriendlySafeRadius"/> cells clear), else a
        /// smoke into a covered breach. Returns the member given the order, or null.
        /// </summary>
        private static RaidMember PostBreachOrdnance(RaidUnit squad, StackUpState state, Map map, int tick)
        {
            IntVec3 hostile = PeekThroughHole(squad, state, map, tick);
            if (!hostile.IsValid) hostile = KnownBeyond(squad, state, map, tick);
            RaidMember thrower = hostile.IsValid ? RaidOrdnance.TryAssignBreachFrag(squad, state.entryTeam, hostile, map, tick, state) : null;
            if (thrower != null || !BreachCovered(state, map, squad.force.faction, tick)) return thrower;
            thrower = RaidOrdnance.TryAssignBreachSmoke(squad, state.entryTeam, state.interiorCell, map, tick, state);
            IntVec3 deeper = state.breachCell + Scale(state.entryDir, 4);
            if (thrower == null && deeper.InBounds(map)) thrower = RaidOrdnance.TryAssignBreachSmoke(squad, state.entryTeam, deeper, map, tick, state);
            return thrower;
        }

        /// <summary>
        /// Whether the breach is open to look and throw through: no door, an open door, or a door
        /// the pointman stacked beside it can open (he then opens it).
        /// </summary>
        public const float CrackReach = 2.5f;

        public static bool CrackBreach(StackUpState state, Map map)
        {
            Building_Door door = state.breachCell.GetDoor(map);
            if (door == null || door.Open) return true;
            RaidMember pointman = Pointman(state);
            // Step 23: the first slot is two cells along the wall (the opening's diagonal is kept clear), so he reaches that far.
            if (pointman == null || !pointman.pawn.Position.InHorDistOf(state.breachCell, CrackReach) || !door.PawnCanOpen(pointman.pawn)) return false;
            door.StartManualOpenBy(pointman.pawn);
            return door.Open;
        }

        private static void TickPrep(RaidUnit squad, StackUpState state, Room room, Map map, int tick)
        {
            if (!state.prepPeekDone)
            {
                state.prepPeekDone = true;
                // The pointman beside the door cracks it open; a door he cannot open hides the room.
                bool open = CrackBreach(state, map);
                // Step 16: a wall or a door nobody can open is broken first. Step 17: a wall in the
                // breach (no door there to crack) is a barrier too.
                if (!open || state.breachCell.GetDoor(map) == null) state.barrier ??= Barrier(state.breachCell, map);
                // Nobody looks or throws through a wall; a perimeter breach has no room to look into.
                bool sight = room != null && state.barrier == null;
                IntVec3 hostile = sight && open ? Peek(squad, state, room, map, tick) : IntVec3.Invalid;
                if (!hostile.IsValid && sight) hostile = KnownInside(squad, room, map, tick);
                RaidMember thrower = null;
                if (hostile.IsValid) thrower = RaidOrdnance.TryAssignBreachFrag(squad, state.entryTeam, hostile, map, tick, state);
                else if (BreachCovered(state, map, squad.force.faction, tick))
                {
                    thrower = RaidOrdnance.TryAssignBreachSmoke(squad, state.entryTeam, state.interiorCell, map, tick, state);
                    IntVec3 deeper = state.breachCell + Scale(state.entryDir, 4);
                    if (thrower == null && deeper.InBounds(map)) thrower = RaidOrdnance.TryAssignBreachSmoke(squad, state.entryTeam, deeper, map, tick, state);
                }
                if (thrower != null)
                {
                    state.prepOrdnanceIssued = true;
                    state.prepOrdnanceTick = tick;
                    squad.RecordDecision("StackUp:Prep(Ordnance)", tick);
                }
            }
            if (state.barrier != null)
            {
                if (BarrierStands(state.barrier))
                {
                    if (tick - state.stageStartTick >= BreachTimeoutTicks) { Abort(squad, "StackUp:Breach timeout", tick, true); return; }
                    if (Breach(state)) squad.RecordDecision("StackUp:Prep(Breach)", tick);
                    // From the next step on, once the hammering is under way.
                    else RaidSquadBrain.BreachSecurity(squad, state, map, BreachTicksLeft(state), AnyInContact(squad, tick), tick);
                    return;
                }
                RaidSquadBrain.RecallSecurity(squad, state, tick);
                // Step 23: through. The squad remembers the hole; one look through it and, when warranted and safe,
                // a grenade in first, then the team goes in. Without one it goes in at once.
                squad.lastBreachedCell = state.breachCell;
                squad.lastBreachedTick = tick;
                state.postBreachPrepDone = true;
                state.barrier = null;
                state.stageStartTick = tick;
                RaidMember thrower = PostBreachOrdnance(squad, state, map, tick);
                if (thrower == null)
                {
                    StartExecute(squad, state, map, tick);
                    return;
                }
                state.prepOrdnanceIssued = true;
                state.prepOrdnanceTick = tick;
                squad.RecordDecision("StackUp:Prep(Post-breach ordnance)", tick);
                return;
            }
            bool anyPending = false;
            for (int i = 0; i < state.entryTeam.Count; i++)
                anyPending |= Present(state.entryTeam[i]) && state.entryTeam[i].pendingOrdnance != OrdnanceKind.None
                    && tick <= state.entryTeam[i].pendingOrdnanceExpireTick;
            bool ready = !state.prepOrdnanceIssued && tick - state.stageStartTick >= PrepReadyTicks
                || state.prepOrdnanceIssued && !anyPending && tick - state.prepOrdnanceTick >= PrepReadyTicks
                || tick - state.stageStartTick >= PrepTimeoutTicks;
            if (ready) StartExecute(squad, state, map, tick);
        }

        private static void StartExecute(RaidUnit squad, StackUpState state, Map map, int tick)
        {
            state.stage = StackUpStage.Execute;
            state.stageStartTick = tick;
            squad.RecordDecision("StackUp:Execute", tick);
            ComputeInteriorFanOut(state, map, map != null ? MapComponent_RaidDanger.For(map) : null, squad.force.faction, state.fanCells);
            // Everyone goes through together, each to his own cell inside.
            for (int i = 0; i < state.entryTeam.Count; i++)
            {
                RaidMember m = state.entryTeam[i];
                IntVec3 cell = i < state.fanCells.Count ? state.fanCells[i] : state.interiorCell;
                if (Present(m) && m.order != RaidOrder.Withdraw)
                    RaidDuties.Order(m, RaidOrder.Advance, cell, FanRadius, tick);
            }
        }

        /// <summary>
        /// Step 21: one distinct cell inside per entry member, filled into <paramref name="fanCells"/> in
        /// team order. Cells lie up to <see cref="FanDepth"/> deep along the entry direction from the
        /// interior cell and <see cref="FanWidth"/> to either side, in the interior cell's room (and past
        /// the breach for a perimeter wall), standable, not a door, out of fatal funnels and free of
        /// pawns other than the team; Step 23: in sight of the interior cell and reached from it without
        /// a closed door, so never behind an interior wall. Cells not next to one already taken come first; nearer ones before
        /// farther. A room with too few such cells gives the rest the interior cell itself.
        /// </summary>
        public static void ComputeInteriorFanOut(StackUpState state, Map map, MapComponent_RaidDanger danger, Faction faction, List<IntVec3> fanCells)
        {
            fanCells.Clear();
            int team = state.entryTeam.Count;
            if (team == 0) return;
            IntVec3 origin = state.interiorCell;
            if (map == null || !origin.InBounds(map))
            {
                for (int i = 0; i < team; i++) fanCells.Add(origin);
                return;
            }
            Room room = origin.GetRoom(map);
            IntVec3 dir = state.entryDir, perp = new IntVec3(-dir.z, 0, dir.x);
            bool perimeter = state.targetRoomId < 0;
            int width = 2 * FanWidth + 1, total = (FanDepth + 1) * width;
            for (int pass = 0; pass < 2 && fanCells.Count < team; pass++)
                // Rings of growing size: the interior cell, then the cells round it within the fan.
                for (int ring = 0; ring <= FanDepth + FanWidth && fanCells.Count < team; ring++)
                    for (int n = 0; n < total && fanCells.Count < team; n++)
                    {
                        int d = n / width, lat = n % width - FanWidth;
                        if (d + System.Math.Abs(lat) != ring) continue;
                        IntVec3 c = origin + Scale(dir, d) + Scale(perp, lat);
                        if (fanCells.Contains(c) || !FanCellOk(state, c, map, room, danger, faction, perimeter)) continue;
                        if (pass == 0 && NextToAny(c, fanCells)) continue;
                        fanCells.Add(c);
                    }
            while (fanCells.Count < team) fanCells.Add(origin);
        }

        private static bool NextToAny(IntVec3 c, List<IntVec3> cells)
        {
            for (int i = 0; i < cells.Count; i++)
                if (System.Math.Abs(cells[i].x - c.x) <= 1 && System.Math.Abs(cells[i].z - c.z) <= 1) return true;
            return false;
        }

        private static bool FanCellOk(StackUpState state, IntVec3 c, Map map, Room room, MapComponent_RaidDanger danger, Faction faction, bool perimeter)
        {
            if (!c.InBounds(map) || !c.Standable(map) || c.GetDoor(map) != null || c.GetRoom(map) != room) return false;
            // Through a perimeter wall the open air may be one room on both sides: only the far side counts.
            if (perimeter && (c.x - state.breachCell.x) * state.entryDir.x + (c.z - state.breachCell.z) * state.entryDir.z <= 0) return false;
            if (danger != null && faction != null && danger.InFunnel(faction, c)) return false;
            List<Thing> things = map.thingGrid.ThingsListAtFast(c);
            for (int i = 0; i < things.Count; i++)
            {
                if (!(things[i] is Pawn p) || p.Dead || p.Downed) continue;
                bool member = false;
                for (int k = 0; k < state.entryTeam.Count && !member; k++) member = state.entryTeam[k].pawn == p;
                if (!member) return false;
            }
            // Step 23: never behind an interior wall: in sight of the interior cell and reached from it without a closed door.
            return GenSight.LineOfSight(state.interiorCell, c, map, true)
                && map.reachability.CanReach(state.interiorCell, c, PathEndMode.OnCell, TraverseMode.NoPassClosedDoors, Danger.Deadly);
        }

        // ---- Step 16: breaking a wall or a locked door in the breach ----

        // A breach that has not fallen in this long is given up; the squad then goes in directly for a while.
        public const int BreachTimeoutTicks = 1800;

        /// <summary>A wall or a closed door at the cell that blocks the way in and can be broken; null when none.</summary>
        public static Building Barrier(IntVec3 cell, Map map)
        {
            if (!cell.InBounds(map)) return null;
            Building b = cell.GetEdifice(map);
            if (b == null || !b.def.destroyable || !b.def.useHitPoints || b.def.building?.isNaturalRock == true) return null;
            if (b is Building_Door door) return door.Open ? null : b;
            return b.def.passability == Traversability.Impassable ? b : null;
        }

        public static bool BarrierStands(Building barrier) =>
            barrier != null && barrier.Spawned && !barrier.Destroyed && !(barrier is Building_Door door && door.Open);

        private static JobDef sledgehammerBreach;
        public static JobDef SledgehammerJob => sledgehammerBreach ??= DefDatabase<JobDef>.GetNamedSilentFail(CompSledgehammerBreach.JobDefName);

        /// <summary>
        /// Puts the team's breacher (a sledgehammer that can take this barrier), else the pointman,
        /// on the barrier. Step 17: the breacher gets the sledgehammer job directly, past the raid
        /// AI's start guard; only a breach that failed on this barrier lately, a lost work spot or a
        /// reservation falls back to a melee attack. Nothing when he is already on it. Returns
        /// whether a job was started.
        /// </summary>
        public static bool Breach(StackUpState state)
        {
            Building barrier = state.barrier;
            RaidMember worker = null;
            CompSledgehammerBreach tool = null;
            for (int i = 0; i < state.entryTeam.Count && worker == null; i++)
            {
                RaidMember m = state.entryTeam[i];
                if (!Present(m) || m.order == RaidOrder.Withdraw) continue;
                CompSledgehammerBreach worn = CompSledgehammerBreach.WornBy(m.pawn);
                if (worn != null && CompSledgehammerBreach.IsValidTarget(m.pawn, barrier)) { worker = m; tool = worn; }
            }
            worker ??= Pointman(state);
            Pawn pawn = worker?.pawn;
            if (pawn == null || pawn.InMentalState || pawn.Drafted || pawn.jobs == null) return false;
            Job current = pawn.CurJob;
            if (current != null && current.targetA.Thing == barrier
                && (current.def == JobDefOf.AttackMelee || current.def == SledgehammerJob)) return false;
            if (!pawn.CanReach(barrier, PathEndMode.Touch, Danger.Deadly)) return false;
            Job job = null;
            if (tool != null && SledgehammerJob != null && !BasicRaidAI.BreachFailedRecently(pawn, barrier) && pawn.CanReserve(barrier)
                && CompSledgehammerBreach.TryFindInteractionCell(pawn, barrier, out IntVec3 workCell))
            {
                BasicRaidAI.ClearBreachGuard(pawn);
                job = JobMaker.MakeJob(SledgehammerJob, barrier, workCell, tool.parent);
            }
            job ??= JobMaker.MakeJob(JobDefOf.AttackMelee, barrier);
            pawn.jobs.StartJob(job, JobCondition.InterruptForced, resumeCurJobAfterwards: false, cancelBusyStances: true);
            return true;
        }

        /// <summary>
        /// Step 26: about how long the sledgehammer still needs for the barrier, from its hit points; 0 for a
        /// door (broken in one go) and when nobody is at it with a sledgehammer.
        /// </summary>
        public static int BreachTicksLeft(StackUpState state)
        {
            if (state.barrier == null || state.barrier is Building_Door) return 0;
            for (int i = 0; i < state.entryTeam.Count; i++)
            {
                Pawn pawn = state.entryTeam[i].pawn;
                if (!Present(state.entryTeam[i]) || pawn.CurJobDef != SledgehammerJob || pawn.CurJob.targetA.Thing != state.barrier) continue;
                CompSledgehammerBreach tool = CompSledgehammerBreach.WornBy(pawn);
                if (tool == null) continue;
                return (int)System.Math.Ceiling(state.barrier.HitPoints / System.Math.Max(1f, tool.Props.hitDamage)) * System.Math.Max(1, tool.Props.hitIntervalTicks);
            }
            return 0;
        }

        /// <summary>
        /// Step 17: the job breaking the squad's stack-up barrier in Prep. It is never cut short by an
        /// order or a reflex, also while the breacher still walks the cell or two to his work spot.
        /// </summary>
        public static bool IsPrepBreachJob(RaidMember member, Job job)
        {
            if (member == null || job == null) return false;
            RaidUnit squad = RaidSquadBrain.SquadOf(member);
            if (!squad.HasActiveStackUp) return false;
            StackUpState state = squad.StackUp;
            return state.stage == StackUpStage.Prep && state.barrier != null && job.targetA.Thing == state.barrier
                && (job.def == JobDefOf.AttackMelee || job.def == SledgehammerJob);
        }

        private static void TickExecute(RaidUnit squad, StackUpState state, Room room, Map map, int tick)
        {
            MapComponent_RaidRoomClear rooms = MapComponent_RaidRoomClear.For(map);
            Faction faction = squad.force.faction;
            bool cleared = rooms != null && (rooms.IsCleared(faction, room, tick) || rooms.CheckAndMarkCleared(squad, room, map, tick));
            if (cleared) Abort(squad, "StackUp:Cleared", tick, false);
            else if (tick - state.stageStartTick >= ExecuteTimeoutTicks) Abort(squad, "StackUp:Execute timeout", tick, false);
        }
    }
}
