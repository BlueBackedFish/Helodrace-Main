using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.RaidAI
{
    /// <summary>A leader's order to a member, carried out as one of the doctrine Duties.</summary>
    public enum RaidOrder
    {
        // No order: the raid Lord's own duty runs.
        None,
        Advance,
        Hold,
        Support,
        Move,
        Withdraw
    }

    [DefOf]
    public static class RaidDutyDefOf
    {
        public static DutyDef HD_RaidAdvance, HD_RaidHold, HD_RaidSupport, HD_RaidMove, HD_RaidWithdraw;
        static RaidDutyDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(RaidDutyDefOf)); }
    }

    /// <summary>Walks to the Duty focus; nothing once within the Duty radius.</summary>
    public sealed class JobGiver_RaidGotoFocus : ThinkNode_JobGiver
    {
        public LocomotionUrgency locomotion = LocomotionUrgency.Jog;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_RaidGotoFocus)base.DeepCopy(resolve);
            copy.locomotion = locomotion;
            return copy;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            PawnDuty duty = pawn.mindState.duty;
            if (duty == null || !duty.focus.IsValid) return null;
            // A withdrawal to a rally point on the map edge leaves the map there (design 9).
            bool exit = duty.def == RaidDutyDefOf.HD_RaidWithdraw && duty.focus.Cell.OnEdge(pawn.Map);
            if (!exit && pawn.Position.InHorDistOf(duty.focus.Cell, System.MathF.Max(1f, duty.radius))) return null;
            // An external suppression reaction (CE) goes first; a pinned pawn in cover does not
            // leave its spot except to withdraw (design 10.3, 10.4). Pinned in the open, it keeps going.
            if (SuppressionService.IsReacting(pawn) || RaidDuties.PinnedInPlace(pawn, duty)) return null;
            // Step 21: members sharing one focus spread over free cells around it instead of piling on one tile.
            if (!exit) return RaidDuties.Goto(pawn, duty.focus.Cell, locomotion, RaidDuties.SpreadRadius(duty.radius, 2f));
            // Already on the edge: any step starts the Goto, whose first tick on an exit cell leaves the map.
            IntVec3 target = duty.focus.Cell;
            if (pawn.Position.OnEdge(pawn.Map) && pawn.Position.InHorDistOf(target, 3f)) target = RaidDuties.StepAside(pawn);
            Job job = target.IsValid ? RaidDuties.Goto(pawn, target, locomotion) : null;
            if (job != null) job.exitMapOnArrival = true;
            return job;
        }
    }

    /// <summary>Stays within the Duty radius in combat stance; vanilla Wait_Combat fires at what it sees.</summary>
    public sealed class JobGiver_RaidHoldPosition : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            PawnDuty duty = pawn.mindState.duty;
            if (duty == null || !duty.focus.IsValid || SuppressionService.IsReacting(pawn)) return null;
            // A pinned pawn in cover outside the radius waits where it is instead of walking in.
            if (!pawn.Position.InHorDistOf(duty.focus.Cell, System.MathF.Max(1f, duty.radius)) && !RaidDuties.PinnedInPlace(pawn, duty))
            {
                Job go = RaidDuties.Goto(pawn, duty.focus.Cell, LocomotionUrgency.Jog, RaidDuties.SpreadRadius(duty.radius, 2f));
                if (go != null) return go;
                // Step 18: a focus out of reach for now is waited out in combat stance, not left to
                // the vanilla wander node below this one.
            }
            // Short waits: targets and Duty changes are picked up again within about a second.
            return JobMaker.MakeJob(JobDefOf.Wait_Combat, Rand.RangeInclusive(60, 90), true);
        }
    }

    /// <summary>
    /// Step 21: steps off a tile shared with another standing pawn. It sits before the fight nodes,
    /// whose combat waits would otherwise keep both on the tile for the whole fight. Only one of the
    /// two steps off (<see cref="RaidDuties.ShouldUnstack"/>), to a free cell near the Duty focus.
    /// </summary>
    public sealed class JobGiver_RaidUnstack : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            PawnDuty duty = pawn.mindState.duty;
            if (duty == null || !duty.focus.IsValid || pawn.Map == null || SuppressionService.IsReacting(pawn)) return null;
            if (!RaidDuties.ShouldUnstack(pawn) || RaidDuties.PinnedInPlace(pawn, duty)) return null;
            IntVec3 free = RaidDuties.PickUnoccupiedCell(pawn, duty.focus.Cell, RaidDuties.SpreadRadius(duty.radius, 2.5f));
            // Far from the focus (still walking there), any free cell next to the pawn does.
            if (!free.IsValid || free == pawn.Position || RaidDuties.HasOtherLivePawn(pawn.Map, free, pawn) || !free.InHorDistOf(pawn.Position, 6f))
                free = RaidDuties.PickUnoccupiedCell(pawn, pawn.Position, 2f);
            if (!free.IsValid || free == pawn.Position || RaidDuties.HasOtherLivePawn(pawn.Map, free, pawn)) return null;
            return RaidDuties.Goto(pawn, free, LocomotionUrgency.Jog);
        }
    }

    /// <summary>Turns member orders into Duties and keeps them against the Lord's own duty updates.</summary>
    public static class RaidDuties
    {
        public static DutyDef DefOf(RaidOrder order)
        {
            switch (order)
            {
                case RaidOrder.Advance: return RaidDutyDefOf.HD_RaidAdvance;
                case RaidOrder.Hold: return RaidDutyDefOf.HD_RaidHold;
                case RaidOrder.Support: return RaidDutyDefOf.HD_RaidSupport;
                case RaidOrder.Move: return RaidDutyDefOf.HD_RaidMove;
                case RaidOrder.Withdraw: return RaidDutyDefOf.HD_RaidWithdraw;
                default: return null;
            }
        }

        public static bool IsDoctrineDuty(DutyDef def) => def != null
            && (def == RaidDutyDefOf.HD_RaidAdvance || def == RaidDutyDefOf.HD_RaidHold || def == RaidDutyDefOf.HD_RaidSupport
                || def == RaidDutyDefOf.HD_RaidMove || def == RaidDutyDefOf.HD_RaidWithdraw);

        // Below this surrounding cover a pinned pawn is in the open and keeps moving rather than freeze there.
        public const float PinnedCoverScore = 0.2f;

        /// <summary>
        /// Pinned by suppression in some cover, under any Duty but withdrawal: the move nodes give
        /// no Job. A pawn pinned in the open is not held; standing there would only expose it longer.
        /// </summary>
        public static bool PinnedInPlace(Pawn pawn, PawnDuty duty) =>
            duty.def != RaidDutyDefOf.HD_RaidWithdraw && SuppressionService.State(pawn) == SuppressionState.Pinned
            && CoverUtility.TotalSurroundingCoverScore(pawn.Position, pawn.Map) >= PinnedCoverScore;

        /// <summary>The spread radius for a shared focus: the Duty radius kept between <paramref name="min"/> and 5 cells.</summary>
        public static float SpreadRadius(float dutyRadius, float min) => System.MathF.Min(System.MathF.Max(dutyRadius, min), 5f);

        /// <summary>Whether another standing pawn is on the cell. No allocation.</summary>
        public static bool HasOtherLivePawn(Map map, IntVec3 cell, Pawn self)
        {
            if (map == null || !cell.InBounds(map)) return false;
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
                if (things[i] is Pawn p && p != self && !p.Dead && !p.Downed) return true;
            return false;
        }

        /// <summary>
        /// Step 21: whether this pawn is the one to step off a tile it shares with another standing pawn.
        /// A pawn passing through is ignored. Of two of one faction that are only waiting the higher
        /// thingIDNumber steps off, so both never step aside at once and swap tiles. A pawn of another
        /// faction, or one working on the spot (a breach, a melee hit), is always yielded to.
        /// </summary>
        public static bool ShouldUnstack(Pawn pawn)
        {
            Map map = pawn.Map;
            if (map == null || pawn.pather != null && pawn.pather.Moving) return false;
            List<Thing> things = map.thingGrid.ThingsListAtFast(pawn.Position);
            for (int i = 0; i < things.Count; i++)
            {
                if (!(things[i] is Pawn p) || p == pawn || p.Dead || p.Downed || p.pather != null && p.pather.Moving) continue;
                if (p.Faction != pawn.Faction || p.thingIDNumber < pawn.thingIDNumber || !IsWaiting(p)) return true;
            }
            return false;
        }

        // Step 21: how often a member sharing a tile is checked while in a combat wait.
        public const int UnstackCheckTicks = 60;

        /// <summary>
        /// Step 21: vanilla's shoot-from-here wait lasts about 500 ticks before the think tree runs again,
        /// so two members that stopped on one tile in a fight stayed piled. Every
        /// <see cref="UnstackCheckTicks"/> ticks the combat wait of a member that should step off is ended
        /// (not mid-shot, not player-forced); <see cref="JobGiver_RaidUnstack"/> then moves it.
        /// </summary>
        public static void NudgeStacked(RaidForce force)
        {
            foreach (RaidMember member in force.AllMembers)
            {
                Pawn pawn = member.pawn;
                if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Drafted || pawn.InMentalState || pawn.jobs == null) continue;
                Job job = pawn.CurJob;
                if (job == null || job.def != JobDefOf.Wait_Combat || job.playerForced || pawn.stances.FullBodyBusy) continue;
                if (!IsDoctrineDuty(pawn.mindState.duty?.def) || !ShouldUnstack(pawn) || PinnedInPlace(pawn, pawn.mindState.duty)) continue;
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        // A pawn that would step off a shared tile itself: no job or only a wait.
        private static bool IsWaiting(Pawn p)
        {
            JobDef def = p.CurJobDef;
            return def == null || def == JobDefOf.Wait_Combat || def == JobDefOf.Wait || def == JobDefOf.Wait_Wander
                || def == JobDefOf.Wait_MaintainPosture || def == JobDefOf.Goto;
        }

        /// <summary>
        /// Step 21: the target itself when it is free, else the nearest cell within the spread radius
        /// (2 to 6 cells) that is standable, not a door, free of other standing pawns and destination
        /// reservations, out of the faction's fatal funnels, in line of sight of the target (not behind
        /// a wall) and reachable. A target that is not standable
        /// is first moved to a standable cell near it; one out of reach is returned as is, and so is one
        /// with no free cell round it. Invalid without a map or target.
        /// </summary>
        public static IntVec3 PickUnoccupiedCell(Pawn pawn, IntVec3 target, float spreadRadius)
        {
            if (pawn?.Map == null || !target.IsValid) return IntVec3.Invalid;
            Map map = pawn.Map;
            if (!target.InBounds(map)) return IntVec3.Invalid;
            Faction faction = pawn.Faction;
            MapComponent_RaidDanger danger = faction != null ? MapComponent_RaidDanger.For(map) : null;
            PawnDestinationReservationManager reservations = map.pawnDestinationReservationManager;
            // Only a taken target is swapped: a focus out of reach stays one (Step 18 waits it out), not a cell beside it.
            if (!target.Standable(map)) target = CellFinder.StandableCellNear(target, map, 3);
            if (!target.IsValid || !pawn.CanReach(target, PathEndMode.OnCell, Danger.Deadly)) return target;
            if (!HasOtherLivePawn(map, target, pawn) && reservations.CanReserve(target, pawn)) return target;
            float radius = System.MathF.Min(System.MathF.Max(spreadRadius, 2f), 6f);
            int count = GenRadial.NumCellsInRadius(radius);
            for (int i = 1; i < count; i++)
            {
                IntVec3 c = target + GenRadial.RadialPattern[i];
                if (!c.InBounds(map) || !c.Standable(map) || c.GetDoor(map) != null) continue;
                if (HasOtherLivePawn(map, c, pawn) || !reservations.CanReserve(c, pawn)) continue;
                if (danger != null && danger.InFunnel(faction, c)) continue;
                // On the focus's side of any wall: a cell behind one is reachable only the long way round.
                if (!GenSight.LineOfSight(target, c, map, true)) continue;
                if (!pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) continue;
                return c;
            }
            // A tight hallway with no free cell: the target as before.
            return target;
        }

        /// <summary>
        /// A Goto to the cell, or null when there is nothing to walk. With a spread radius (Step 21) a
        /// cell taken by another pawn or reserved is swapped for a free one near it. The destination is
        /// reserved so the next member sharing the focus picks another cell.
        /// </summary>
        public static Job Goto(Pawn pawn, IntVec3 cell, LocomotionUrgency urgency, float spreadRadius = 0f)
        {
            if (!cell.InBounds(pawn.Map)) return null;
            if (spreadRadius > 0f) cell = PickUnoccupiedCell(pawn, cell, spreadRadius);
            else if (!cell.Standable(pawn.Map)) cell = CellFinder.StandableCellNear(cell, pawn.Map, 3);
            if (!cell.IsValid || cell == pawn.Position || !pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly)) return null;
            // The destination is claimed so friendly shooting-position searches spread around it.
            if (GameComponent_RaidForces.Instance?.MemberOf(pawn) != null)
                MapComponent_RaidSpatialField.For(pawn.Map)?.RecordPosition(pawn.Faction, pawn.thingIDNumber, cell, IntVec3.Invalid, GenTicks.TicksGame);
            Job job = JobMaker.MakeJob(JobDefOf.Goto, cell);
            PawnDestinationReservationManager reservations = pawn.Map.pawnDestinationReservationManager;
            if (reservations.CanReserve(cell, pawn)) reservations.Reserve(pawn, job, cell);
            job.locomotionUrgency = urgency;
            // Re-checked like vanilla fight jobs, so an enemy seen on the way is handled by the nodes above.
            job.expiryInterval = 120;
            job.checkOverrideOnExpire = true;
            return job;
        }

        /// <summary>A standable neighbouring cell the pawn can reach; Invalid when it is boxed in.</summary>
        public static IntVec3 StepAside(Pawn pawn)
        {
            for (int i = 0; i < 8; i++)
            {
                IntVec3 c = pawn.Position + GenAdj.AdjacentCells[i];
                if (c.InBounds(pawn.Map) && c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) return c;
            }
            return IntVec3.Invalid;
        }

        /// <summary>Gives a member an order. Returns whether anything changed.</summary>
        public static bool Order(RaidMember member, RaidOrder order, IntVec3 focus, float radius, int tick, bool funnelHold = false,
            bool breacherHold = false)
        {
            if (member.order == order && member.orderFocus == focus && member.orderRadius == radius && member.funnelHold == funnelHold
                && member.breacherHold == breacherHold) return false;
            member.order = order; member.orderFocus = focus; member.orderRadius = radius; member.orderTick = tick;
            member.funnelHold = funnelHold;
            // Any new order replaces a breacher leash unless it is one; set before the interrupt so a breach on the spot stops.
            member.breacherHold = breacherHold;
            member.marchOrder = false;
            member.arrivedTick = -1;
            Apply(member, changed: true);
            return true;
        }

        /// <summary>
        /// Writes the member's order into its Duty. On a change, only move and wait Jobs
        /// are replaced at once; fighting, reloading and evasion pick the new Duty up when
        /// they end. Withdraw is the exception and applies immediately.
        /// </summary>
        public static void Apply(RaidMember member, bool changed)
        {
            Pawn pawn = member.pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.mindState == null) return;
            if (member.order == RaidOrder.None)
            {
                // Back to the duty the Lord last gave. Asking the toil to update all duties
                // instead would make some toils (assault) re-pick every pawn's Job.
                if (!IsDoctrineDuty(pawn.mindState.duty?.def)) return;
                pawn.mindState.duty = member.lordDuty;
                member.lordDuty = null;
            }
            else
            {
                DutyDef def = DefOf(member.order);
                PawnDuty duty = pawn.mindState.duty;
                // A duty that is not ours is the Lord's latest: keep it for when the order ends.
                if (!IsDoctrineDuty(duty?.def)) member.lordDuty = duty;
                if (duty == null || duty.def != def || duty.focus.Cell != member.orderFocus || duty.radius != member.orderRadius)
                    pawn.mindState.duty = new PawnDuty(def, member.orderFocus, member.orderRadius);
            }
            if (changed) Interrupt(pawn, member.order == RaidOrder.Withdraw);
        }

        // Re-picking a Job runs cover and path searches. A squad-wide order would run them
        // for every member in one tick, so only this many are re-picked at once.
        public const int MaxImmediateInterruptsPerTick = 2;
        private static int interruptTick = -1, interruptsThisTick;

        public static void Interrupt(Pawn pawn, bool urgent)
        {
            if (pawn.Downed || pawn.InMentalState || pawn.Drafted) return;
            // An external suppression reaction (CE) is only cut short by withdrawal.
            if (!urgent && SuppressionService.IsReacting(pawn)) return;
            Job job = pawn.CurJob;
            if (job == null || job.playerForced || job.jobGiverThinkTree == pawn.thinker?.ConstantThinkTree) return;
            if (urgent)
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            if (!IsMoveOrWait(pawn, job)) return;
            int tick = GenTicks.TicksGame;
            if (tick != interruptTick)
            {
                interruptTick = tick;
                interruptsThisTick = 0;
            }
            if (interruptsThisTick < MaxImmediateInterruptsPerTick)
            {
                interruptsThisTick++;
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            // The old move or wait still ends now; the rest stand ready for a tick or two
            // and pick the new Duty up in turn, two per tick.
            int slot = interruptsThisTick - MaxImmediateInterruptsPerTick;
            interruptsThisTick++;
            Job pause = JobMaker.MakeJob(JobDefOf.Wait_Combat, 1 + slot / MaxImmediateInterruptsPerTick, true);
            pause.checkOverrideOnExpire = true;
            pawn.jobs.StartJob(pause, JobCondition.InterruptForced, resumeCurJobAfterwards: false, cancelBusyStances: true);
        }

        private static JobDef sledgehammerBreach;

        /// <summary>
        /// A Job that only walks or waits; one that is shooting is fighting. Step 16: the Lord's
        /// assault gives a melee attack on a colony wall or door (a sledgehammer breach for a
        /// breacher) that can walk across the map for the whole raid. Bashing a building, or still
        /// walking to the target, is not a fight and gives way to an order; only melee against an
        /// adjacent pawn is kept. A breach on the spot also gives way to a funnel or breacher hold
        /// and to the squad's stack-up forming.
        /// </summary>
        public static bool IsMoveOrWait(Pawn pawn, Job job)
        {
            JobDef def = job.def;
            if (def == JobDefOf.Goto || def == JobDefOf.Wait || def == JobDefOf.Wait_Wander || def == JobDefOf.GotoWander
                || def == JobDefOf.Wait_MaintainPosture) return true;
            // Step 22: digging through a wall or rock (the sappers' and breachers' Lord) is not a fight;
            // the squad's stack-up breaks walls with its own melee or sledgehammer job instead.
            if (def == JobDefOf.Mine) return true;
            sledgehammerBreach ??= DefDatabase<JobDef>.GetNamedSilentFail(CompSledgehammerBreach.JobDefName);
            bool hammer = def != null && def == sledgehammerBreach;
            if (def == JobDefOf.AttackMelee || hammer)
            {
                // Step 17: breaking the stack-up's barrier in Prep is kept, also on the step to the work spot.
                RaidMember breaching = job.targetA.Thing is Building ? GameComponent_RaidForces.Instance?.MemberOf(pawn) : null;
                if (breaching != null && RaidStackUp.IsPrepBreachJob(breaching, job)) return false;
            }
            if (def == JobDefOf.AttackMelee) return !(job.targetA.Thing is Pawn) || pawn.pather != null && pawn.pather.Moving;
            if (hammer)
            {
                if (pawn.pather != null && pawn.pather.Moving) return true;
                RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(pawn);
                if (member == null) return false;
                if (member.funnelHold || member.breacherHold) return true;
                RaidUnit squad = RaidSquadBrain.SquadOf(member);
                return squad.HasActiveStackUp && squad.StackUp.stage == StackUpStage.Forming && squad.StackUp.entryTeam.Contains(member);
            }
            // Step 17: a member quiet for a second in Wait_Combat takes a new order at once.
            return def == JobDefOf.Wait_Combat && !pawn.stances.FullBodyBusy
                && GenTicks.TicksGame - pawn.mindState.lastAttackTargetTick > WaitCombatQuietTicks;
        }

        public const int WaitCombatQuietTicks = 60;

        /// <summary>
        /// The Lord rewrites every duty when its toil changes, a pawn joins or goes down.
        /// Orders are written back right after, and the doctrine raid's toil uses the
        /// avoid grid so painted danger shapes the paths.
        /// </summary>
        public static void Reapply(Lord lord)
        {
            GameComponent_RaidForces registry = GameComponent_RaidForces.Instance;
            if (registry == null || lord == null) return;
            bool doctrine = false;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                RaidMember member = registry.MemberOf(pawn);
                if (member == null) continue;
                doctrine = true;
                if (member.order != RaidOrder.None) Apply(member, changed: false);
            }
            if (doctrine && lord.CurLordToil != null) lord.CurLordToil.useAvoidGrid = true;
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.GotoToil))]
    public static class Patch_RaidAI_LordGotoToil
    {
        public static void Postfix(Lord __instance) => RaidDuties.Reapply(__instance);
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.AddPawn))]
    public static class Patch_RaidAI_LordAddPawn
    {
        public static void Postfix(Lord __instance) => RaidDuties.Reapply(__instance);
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.AddPawns))]
    public static class Patch_RaidAI_LordAddPawns
    {
        public static void Postfix(Lord __instance) => RaidDuties.Reapply(__instance);
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.Notify_PawnUndowned))]
    public static class Patch_RaidAI_LordPawnUndowned
    {
        public static void Postfix(Lord __instance) => RaidDuties.Reapply(__instance);
    }
}
