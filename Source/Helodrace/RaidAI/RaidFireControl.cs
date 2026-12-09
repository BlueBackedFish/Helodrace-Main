using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Fire control (design N8, 8.1): fire superiority from the shots a unit actually fired
    /// and received, the assault signal, and the restrictive fire line that lifts the
    /// support element's fire when the assault closes on the objective. Counters are bumped
    /// by shot events; everything else is read on the squad's 180-tick review. No per-pawn loop.
    /// </summary>
    public static class RaidFireControl
    {
        public const int FireWindowTicks = 300, QuietTicks = 180, MinShotsForSuperiority = 6;
        public const float SuperiorityRatio = 2f, AssaultArrivalRadius = 6f;
        // Support lifts its fire when the assault is this close to the objective; earlier without comms (8.1).
        public const float LiftDistanceComms = 7f, LiftDistanceNoComms = 11f;

        // Scratch: targets already counted in one superiority judgement. Main thread only.
        private static readonly HashSet<int> countedTargets = new HashSet<int>();

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        // The 300-tick window starts over once it has run out.
        private static void Roll(RaidUnit unit, int tick)
        {
            if (tick - unit.fireWindowStartTick < FireWindowTicks && tick >= unit.fireWindowStartTick) return;
            unit.shotsFiredWindow = 0;
            unit.shotsReceivedWindow = 0;
            unit.fireWindowStartTick = tick;
        }

        public static void RecordShotFired(RaidUnit unit, int tick)
        {
            if (unit == null) return;
            Roll(unit, tick);
            unit.shotsFiredWindow++;
        }

        public static void RecordShotReceived(RaidUnit unit, int tick)
        {
            if (unit == null) return;
            Roll(unit, tick);
            unit.shotsReceivedWindow++;
        }

        /// <summary>A member's shot or near miss counts for its squad and, in a modern squad, its fireteam.</summary>
        public static void RecordMemberShot(RaidMember member, bool fired, int tick)
        {
            // Gunfire, the force's or the enemy's, gives an infiltration away (N12).
            RaidPlaybooks.BreakStealth(member.unit.force, tick);
            RaidUnit squad = RaidSquadBrain.SquadOf(member);
            if (fired) RecordShotFired(squad, tick); else RecordShotReceived(squad, tick);
            if (member.unit != squad)
            {
                if (fired) RecordShotFired(member.unit, tick); else RecordShotReceived(member.unit, tick);
            }
        }

        private static Map MapOf(RaidUnit unit)
        {
            if (unit.leader != null && unit.leader.Spawned) return unit.leader.Map;
            foreach (RaidMember m in unit.AllMembers)
                if (Present(m)) return m.pawn.Map;
            return null;
        }

        /// <summary>
        /// Design 8.1: in the last 300 ticks the unit fired at least <see cref="MinShotsForSuperiority"/>
        /// shots and twice what it received, and of the ranged enemies it knows of at most half are
        /// still shooting and unsuppressed. An enemy counts as silenced when it has not fired on the unit
        /// for <see cref="QuietTicks"/>, or when it is in sight now and at least Pressed. Only observed
        /// enemies count; with none known, the shot counts decide.
        /// </summary>
        public static bool HasFireSuperiority(RaidUnit squad, int tick)
        {
            if (squad == null) return false;
            Roll(squad, tick);
            int fired = squad.shotsFiredWindow, received = squad.shotsReceivedWindow;
            if (fired < MinShotsForSuperiority || fired < received * SuperiorityRatio) return false;
            countedTargets.Clear();
            int ranged = 0, silenced = 0;
            Map map = null;
            bool mapResolved = false;
            CountContacts(squad, tick, ref ranged, ref silenced, ref map, ref mapResolved);
            return ranged == 0 || silenced * 2 >= ranged;
        }

        private static void CountContacts(RaidUnit unit, int tick, ref int ranged, ref int silenced, ref Map map, ref bool mapResolved)
        {
            List<ContactTrack> contacts = unit.Situation.contacts;
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack track = contacts[i];
                if (track.kind == ContactKind.Melee || tick - track.lastObservedTick >= UnitSituation.ContactFadeTicks) continue;
                if (track.targetId >= 0 && !countedTargets.Add(track.targetId)) continue;
                ranged++;
                if (tick - track.lastFireTick >= QuietTicks) { silenced++; continue; }
                // Firing recently: silenced only if it is in sight now and visibly pressed.
                bool inSight = track.source == ContactSource.DirectSight && tick - track.lastObservedTick <= RaidSquadBrain.ReviewIntervalTicks;
                if (!inSight || track.targetId < 0) continue;
                if (!mapResolved) { map = MapOf(unit); mapResolved = true; }
                Pawn enemy = FindPawn(map, unit.force.faction, track.targetId);
                if (enemy != null && SuppressionService.State(enemy) >= SuppressionState.Pressed) silenced++;
            }
            for (int i = 0; i < unit.children.Count; i++) CountContacts(unit.children[i], tick, ref ranged, ref silenced, ref map, ref mapResolved);
        }

        // Among the faction's potential targets on the map: no global id lookup is kept.
        private static Pawn FindPawn(Map map, Faction faction, int thingId)
        {
            if (map == null || faction == null) return null;
            foreach (IAttackTarget target in map.attackTargetsCache.TargetsHostileToFaction(faction))
                if (target.Thing is Pawn p && p.thingIDNumber == thingId) return p.Spawned && !p.Dead ? p : null;
            return null;
        }

        /// <summary>
        /// The assault signal (design 3.2, 8.1): the support unit has fire superiority, at least half
        /// of the assault unit's present members are within <see cref="AssaultArrivalRadius"/> of their
        /// assault focus (their move order's, else the plan's assault position), and the support leader
        /// reaches the assault leader by the doctrine's PACE media. Once given, it stands.
        /// </summary>
        public static bool EvaluateAssaultSignal(RaidForce force, RaidUnit supportUnit, RaidUnit assaultUnit, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (plan.assaultSignaled || plan.withdrawing) return plan.assaultSignaled;
            if (supportUnit == null || assaultUnit == null || map == null) return false;
            if (!HasFireSuperiority(supportUnit, tick)) return false;
            int present = 0, arrived = 0;
            foreach (RaidMember m in assaultUnit.AllMembers)
            {
                if (!Present(m)) continue;
                present++;
                IntVec3 focus = (m.order == RaidOrder.Move || m.order == RaidOrder.Advance) && !m.funnelHold && m.orderFocus.IsValid
                    ? m.orderFocus : plan.assaultPos;
                if (focus.IsValid && m.pawn.Position.InHorDistOf(focus, AssaultArrivalRadius)) arrived++;
            }
            if (present == 0 || arrived * 2 < present) return false;
            if (!force.CommNet.TryResolveMedium(force, supportUnit, assaultUnit, map, tick, out _, out _)) return false;
            plan.assaultSignaled = true;
            plan.assaultSignalTick = tick;
            return true;
        }

        /// <summary>
        /// Lift and shift (design 8.1): true once any present member of the assault unit is within
        /// <see cref="LiftDistanceComms"/> of the objective, or <see cref="LiftDistanceNoComms"/> when
        /// the assault leader cannot reach the support leader (the signal would come too late).
        /// </summary>
        public static bool ShouldLiftSupportFire(RaidForce force, RaidUnit supportUnit, RaidUnit assaultUnit, IntVec3 objective, Map map, int tick)
        {
            // Step 16: no objective on the map, no fire line around it.
            if (map == null || !objective.IsValid || !objective.InBounds(map))
            {
                if (force != null) force.Plan.rflActive = false;
                return false;
            }
            if (supportUnit == null || assaultUnit == null) return false;
            bool hasComms = force.CommNet.TryResolveMedium(force, assaultUnit, supportUnit, map, tick, out _, out _);
            float liftDist = hasComms ? LiftDistanceComms : LiftDistanceNoComms;
            foreach (RaidMember m in assaultUnit.AllMembers)
                if (Present(m) && m.pawn.Map == map && m.pawn.Position.InHorDistOf(objective, liftDist)) return true;
            return false;
        }

        /// <summary>
        /// Step 16: the restrictive fire line exists only around a platoon objective on the map. A
        /// line left standing after the objective was dropped (or one lifted against a bare threat
        /// before) is cleared on the next squad review, in contact or not.
        /// </summary>
        public static void ValidateFireLine(OperationPlan plan, Map map)
        {
            if (plan.rflActive && (map == null || !plan.objectiveCell.IsValid || !plan.objectiveCell.InBounds(map))) plan.rflActive = false;
        }

        // ---- The squad review's part ----

        private static bool MostlyOrdered(RaidUnit unit, RaidOrder a, RaidOrder b)
        {
            int present = 0, ordered = 0;
            foreach (RaidMember m in unit.AllMembers)
            {
                if (!Present(m)) continue;
                present++;
                if (!m.funnelHold && (m.order == a || m.order == b)) ordered++;
            }
            return present > 0 && ordered * 2 >= present;
        }

        private static bool HasPresent(RaidUnit unit)
        {
            foreach (RaidMember m in unit.AllMembers)
                if (Present(m)) return true;
            return false;
        }

        /// <summary>
        /// The support and assault elements seen from this squad: a platoon's Support squad and its
        /// Flank or MainEffort sibling, or inside a modern squad the supporting fireteam and the
        /// moving or assaulting one. False when the squad has no such pair.
        /// </summary>
        public static bool TryPair(RaidUnit unit, out RaidUnit support, out RaidUnit assault)
        {
            support = assault = null;
            if (unit.def.echelon == Echelon.Platoon) return false;
            if (unit.task == SquadTask.Support && unit.parent != null)
            {
                List<RaidUnit> siblings = unit.parent.children;
                for (int i = 0; i < siblings.Count && assault == null; i++)
                    if (siblings[i] != unit && (siblings[i].task == SquadTask.Flank || siblings[i].task == SquadTask.MainEffort) && HasPresent(siblings[i]))
                        assault = siblings[i];
                if (assault != null) support = unit;
                return assault != null;
            }
            List<RaidUnit> teams = unit.children;
            for (int i = 0; i < teams.Count; i++)
            {
                RaidUnit team = teams[i];
                if (support == null && MostlyOrdered(team, RaidOrder.Support, RaidOrder.Hold)) support = team;
                else if (assault == null && MostlyOrdered(team, RaidOrder.Move, RaidOrder.Advance)) assault = team;
            }
            return support != null && assault != null;
        }

        /// <summary>
        /// Every review in contact: gives the assault signal when its conditions hold (a platoon's
        /// flanking squad then assaults the objective), and lifts the support element's fire onto
        /// a hold while the assault is inside the restrictive fire line.
        /// </summary>
        public static void Review(RaidUnit unit, Map map, IntVec3 threat, int tick)
        {
            OperationPlan plan = unit.force.Plan;
            ValidateFireLine(plan, map);
            if (plan.withdrawing || !TryPair(unit, out RaidUnit support, out RaidUnit assault)) return;
            // The fire line is drawn around the platoon's objective only (Step 16); without one the
            // assault signal still goes against the threat, but nobody lifts fire on the whole force.
            IntVec3 objective = plan.objectiveCell;
            IntVec3 assaultTarget = objective.IsValid ? objective : threat;
            if (!assaultTarget.IsValid) return;
            bool platoon = unit.task == SquadTask.Support;
            if (EvaluateAssaultSignal(unit.force, support, assault, map, tick) && platoon)
            {
                // The flanking squad goes in from its assault position. Fireteams already press on their own (N6).
                foreach (RaidMember m in assault.AllMembers)
                    if (Present(m) && m.order == RaidOrder.Move && !m.funnelHold)
                        RaidDuties.Order(m, RaidOrder.Advance, assaultTarget, RaidSquadBrain.AssaultRadius, tick);
            }
            if (ShouldLiftSupportFire(unit.force, support, assault, objective, map, tick))
            {
                plan.rflActive = true;
                // Support stops firing into the objective: it holds where it is, watching flanks and rear.
                foreach (RaidMember m in support.AllMembers)
                    if (Present(m) && m.order == RaidOrder.Support && !m.funnelHold)
                        RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.HoldRadius, tick);
            }
            else if (plan.rflActive)
            {
                // The assault moved away or the objective changed: the fire line is open again.
                plan.rflActive = false;
            }
        }
    }

    // A doctrine raider's shot counts for its squad's fire superiority (design 8.1).
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_RaidAI_ShotFired
    {
        public static void Postfix(Verb_LaunchProjectile __instance, bool __result)
        {
            if (!__result) return;
            Pawn caster = __instance.CasterPawn;
            if (caster == null) return;
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(caster);
            if (member != null) RaidFireControl.RecordMemberShot(member, true, GenTicks.TicksGame);
        }
    }
}
