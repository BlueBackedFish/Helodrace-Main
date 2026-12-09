using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>A Marine squad's drone operations: the drone in the air and when the next may go up (saved).</summary>
    public sealed class SquadDroneState : IExposable
    {
        public FpvDrone activeDrone;
        public IntVec3 reconPoint = IntVec3.Invalid;
        public int lastLaunchTick = -99999;
        public int lastReconTick = -99999;
        // The assistant squad leader approved the strike the drone in the air is flying.
        public bool strikeApproved;
        // The squad called the drone back; no other command replaces that.
        public bool recalled;

        public void ExposeData()
        {
            Scribe_References.Look(ref activeDrone, "activeDrone");
            Scribe_Values.Look(ref reconPoint, "reconPoint", IntVec3.Invalid);
            Scribe_Values.Look(ref lastLaunchTick, "lastLaunch", -99999);
            Scribe_Values.Look(ref lastReconTick, "lastRecon", -99999);
            Scribe_Values.Look(ref strikeApproved, "strikeApproved");
            Scribe_Values.Look(ref recalled, "recalled");
        }
    }

    /// <summary>
    /// N9: Marine squad FPV drone operations (design 6.2). The squad systems operator flies one
    /// packed drone at a time from his inventory. Target acquisition watches open ground around
    /// the objective: what its camera sees within <see cref="DroneReconRadius"/> outdoors and out
    /// of smoke is an observed contact of the squad, stamped into the threat grid and reported on
    /// the comm net. With the assistant squad leader's approval a HEAT/HE drone strikes an observed
    /// hardpoint (turret, vehicle, automatic weapon; riflemen once the attack has stalled), or a
    /// mortar-drop drone releases a 60mm round over covered infantry. A wireless drone loses its
    /// link under jamming; a fiber-optic one does not. Losing the operator loses the link. Runs
    /// once per <see cref="DroneTickInterval"/> per squad; nothing here runs per pawn.
    /// </summary>
    [DoctrineRaidAI]
    public static class RaidDrones
    {
        public const int DroneTickInterval = 60, LaunchCooldownTicks = 600;
        public const float DroneReconRadius = 22f;
        public const int DroneReturnBatteryTicks = 800, MaxReconContactsPerPoll = 4;
        // Only fresh contacts are struck, and the pilot finds the target this close to where it was observed.
        public const int StrikeTrackMaxAge = 600;
        public const float StrikeSearchRadius = 3f, MaxStrikeRange = 60f;
        // A mortar-drop drone comes back this long after launch.
        public const int DropRunTicks = 900;
        // The operator flies from beside the squad headquarters and stays at the launch spot (design 6.1).
        public const float OperatorPostRadius = 6f, OperatorHoldRadius = 3.5f;
        // Smoke this dense over the drone or the target blinds the camera.
        public const byte SmokeDensity = 32;
        // The recon drone follows the anchor once it moved this far.
        public const float ReconShiftDistance = 8f;

        private static bool Present(RaidMember m) => m?.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        /// <summary>The squad's drone operator able to fly, in the squad or its teams.</summary>
        public static RaidMember FindOperator(RaidUnit squad)
        {
            List<RaidMember> members = squad.members;
            for (int i = 0; i < members.Count; i++)
                if (members[i].Role.combatFunction == CombatFunction.DroneOperator && Present(members[i])) return members[i];
            for (int c = 0; c < squad.children.Count; c++)
            {
                RaidMember found = FindOperator(squad.children[c]);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>
        /// A lethal strike needs approval: the assistant squad leader (or the squad leader) is up
        /// and the squad is under command, not confused or leaderless.
        /// </summary>
        public static bool CanApproveStrike(RaidUnit squad)
        {
            if (squad.state != CommandState.Normal && squad.state != CommandState.Acting) return false;
            List<RaidMember> members = squad.members;
            for (int i = 0; i < members.Count; i++)
            {
                RaidBillet billet = members[i].Billet;
                if ((billet.commander || billet.succession >= 0) && Present(members[i])) return true;
            }
            return false;
        }

        /// <summary>
        /// The operator is up and, for a wireless drone, the radio is not jammed (by the force's own
        /// net or a hostile force's jamming support). <paramref name="tick"/> defaults to now.
        /// </summary>
        public static bool HasControlLink(RaidForce force, FpvDrone drone, RaidMember op, int tick = -1)
        {
            if (op == null || !Present(op) || drone == null) return false;
            if (!drone.HasFiber && RaidSupportFire.IsRadioJammed(force, tick < 0 ? GenTicks.TicksGame : tick)) return false;
            return true;
        }

        /// <summary>The operator holds at the launch spot while his drone flies.</summary>
        public static bool IsOperatorPost(RaidMember m) =>
            m.order == RaidOrder.Hold && !m.funnelHold && m.orderRadius == OperatorHoldRadius && m.Role.combatFunction == CombatFunction.DroneOperator;

        /// <summary>The squad's turn on this tick (Marine squads only, spread over the interval).</summary>
        public static void TickSquad(RaidUnit squad, Map map, int tick)
        {
            RaidForce force = squad.force;
            if (map == null || squad.def.echelon != Echelon.Squad || !RaidPlatoonBrain.IsMarine(force)) return;
            if ((tick + force.id * 37 + squad.number * 43) % DroneTickInterval != 0) return;
            Run(squad, map, tick);
        }

        /// <summary>One drone decision for the squad.</summary>
        public static void Run(RaidUnit squad, Map map, int tick)
        {
            RaidForce force = squad.force;
            RaidMember op = FindOperator(squad);
            if (squad.drones == null && op == null) return;
            SquadDroneState state = squad.Drones;
            FpvDrone drone = state.activeDrone;
            if (drone != null && (drone.Destroyed || !drone.Spawned))
            {
                state.activeDrone = null;
                state.strikeApproved = false;
                state.recalled = false;
                state.reconPoint = IntVec3.Invalid;
                drone = null;
            }
            if (drone != null)
            {
                KeepOperatorWithSquad(squad, op, map, tick);
                Control(squad, state, drone, op, map, tick);
                return;
            }
            bool post = false;
            if (op != null && !force.Plan.withdrawing && tick - state.lastLaunchTick >= LaunchCooldownTicks)
                post = TryLaunch(squad, state, op, map, tick);
            if (!post && op != null && IsOperatorPost(op)) RaidDuties.Order(op, RaidOrder.None, IntVec3.Invalid, 0f, tick);
        }

        private static void Control(RaidUnit squad, SquadDroneState state, FpvDrone drone, RaidMember op, Map map, int tick)
        {
            RaidForce force = squad.force;
            // Lost link: the drone flies on its last command, or hovers, and sends nothing back.
            if (!HasControlLink(force, drone, op, tick) ||!drone.CanTakeCommands || state.recalled) return;
            if (force.Plan.withdrawing || drone.BatteryTicksLeft <= DroneReturnBatteryTicks
                || drone.Module == FpvModule.MortarDrop && tick - state.lastLaunchTick >= DropRunTicks)
            {
                Recall(state, drone);
                return;
            }
            if (drone.Module != FpvModule.TargetAcquisition) return;
            // A hardpoint was found and may be struck: the camera drone comes home so a strike drone can go.
            if (CanApproveStrike(squad) && FindStrikeTarget(squad, op, map, tick, out _) != null)
            {
                Recall(state, drone);
                return;
            }
            IntVec3 anchor = ReconAnchor(squad, op, map);
            if (anchor.IsValid && (!state.reconPoint.IsValid || !anchor.InHorDistOf(state.reconPoint, ReconShiftDistance)))
            {
                drone.MoveTo(anchor);
                state.reconPoint = anchor;
            }
            PollRecon(squad, drone, op, map, tick);
        }

        private static void Recall(SquadDroneState state, FpvDrone drone)
        {
            drone.ReturnToBase();
            state.recalled = true;
        }

        /// <summary>
        /// What the drone's camera sees now (design 6.2): hostiles within
        /// <see cref="DroneReconRadius"/> of the drone, not under a roof and not in smoke; nothing
        /// when the drone itself is in smoke. At most <see cref="MaxReconContactsPerPoll"/> are
        /// recorded per poll. Returns the number recorded.
        /// </summary>
        public static int PollRecon(RaidUnit squad, FpvDrone drone, RaidMember op, Map map, int tick)
        {
            if (drone == null || op?.pawn == null || !drone.Spawned || drone.Map != map || !drone.OverMap) return 0;
            IntVec3 at = drone.Position;
            if (RaidSmokeUtility.CoveringSmokeAt(map, at, SmokeDensity)) return 0;
            RaidForce force = squad.force;
            float rangeSquared = DroneReconRadius * DroneReconRadius;
            List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(op.pawn);
            MapComponent_RaidSpatialField field = null;
            int recorded = 0;
            for (int i = 0; i < targets.Count && recorded < MaxReconContactsPerPoll; i++)
            {
                Thing thing = targets[i].Thing;
                if (thing == null || !thing.Spawned || thing.Map != map) continue;
                if (thing is Pawn p && (p.Dead || p.Downed)) continue;
                IntVec3 c = thing.Position;
                if (c.DistanceToSquared(at) > rangeSquared) continue;
                // Roofs and smoke hide what is under them from the camera.
                if (map.roofGrid.Roofed(c) || RaidSmokeUtility.CoveringSmokeAt(map, c, SmokeDensity)) continue;
                ContactTrack.Classify(thing, out ContactKind kind, out int range);
                ContactTrack track = squad.Situation.Observe(thing.thingIDNumber, c, kind, ContactSource.Drone, range, tick);
                field ??= MapComponent_RaidSpatialField.For(map);
                field?.QueueThreatCast(force.faction, track.targetId, c, kind, track.estimatedRange, tick);
                Report(force, squad, track, map, tick);
                recorded++;
            }
            squad.Drones.lastReconTick = tick;
            return recorded;
        }

        // The squad leader passes what the drone saw to his teams, the platoon and the other squads.
        private static void Report(RaidForce force, RaidUnit squad, ContactTrack track, Map map, int tick)
        {
            RaidCommNet net = force.CommNet;
            net.Broadcast(force, squad, track, map, tick);
            for (int i = 0; i < squad.children.Count; i++) net.SendContactReport(force, squad, squad.children[i], track, map, tick);
        }

        // Where to look: the platoon's objective, the squad's latest threat, the Lord's focus, the map centre.
        private static IntVec3 ReconAnchor(RaidUnit squad, RaidMember op, Map map)
        {
            IntVec3 objective = squad.force.Plan.objectiveCell;
            if (objective.IsValid && objective.InBounds(map)) return objective;
            if (squad.threatCell.IsValid && squad.threatCell.InBounds(map)) return squad.threatCell;
            LocalTargetInfo focus = op?.pawn?.mindState?.duty?.focus ?? LocalTargetInfo.Invalid;
            if (focus.IsValid && focus.Cell.InBounds(map) && !focus.Cell.InHorDistOf(op.pawn.Position, DroneReconRadius)) return focus.Cell;
            return map.Center;
        }

        private static int StrikePriority(ContactKind kind) => kind switch
        {
            ContactKind.Turret => 0,
            ContactKind.Vehicle => 1,
            ContactKind.Automatic => 2,
            ContactKind.Rifle => 3,
            _ => 9
        };

        /// <summary>
        /// The observed contact a drone may strike (design 6.2): a fresh outdoor turret, vehicle or
        /// automatic weapon (riflemen too once the platoon has tried an alternative), still found
        /// by the pilot within <see cref="StrikeSearchRadius"/> of where it was observed and hostile.
        /// Turrets first, then the nearest. Never a roofed cell or a building that is not hostile.
        /// </summary>
        public static ContactTrack FindStrikeTarget(RaidUnit squad, RaidMember op, Map map, int tick, out Thing target)
        {
            target = null;
            if (op?.pawn == null) return null;
            RaidForce force = squad.force;
            bool stalled = force.Plan.alternativesTried > 0;
            ContactTrack best = null;
            int bestPriority = int.MaxValue, bestDistance = int.MaxValue;
            float maxSquared = MaxStrikeRange * MaxStrikeRange;
            for (int u = -1; u < squad.children.Count; u++)
            {
                List<ContactTrack> contacts = (u < 0 ? squad : squad.children[u]).Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack track = contacts[i];
                    int priority = StrikePriority(track.kind);
                    if (priority > 3 || priority == 3 && !stalled) continue;
                    if (track.targetId < 0 || tick - track.lastObservedTick > StrikeTrackMaxAge) continue;
                    IntVec3 cell = track.estimatedCell;
                    if (!cell.IsValid || !cell.InBounds(map) || map.roofGrid.Roofed(cell)) continue;
                    int distance = cell.DistanceToSquared(op.pawn.Position);
                    if (distance > maxSquared) continue;
                    if (priority > bestPriority || priority == bestPriority && distance >= bestDistance) continue;
                    Thing thing = FindNear(map, cell, track.targetId);
                    if (thing == null || !thing.HostileTo(force.faction) || map.roofGrid.Roofed(thing.Position)) continue;
                    if (thing is Pawn p && (p.Dead || p.Downed)) continue;
                    best = track; bestPriority = priority; bestDistance = distance; target = thing;
                }
            }
            return best;
        }

        private static Thing FindNear(Map map, IntVec3 center, int id)
        {
            int cells = GenRadial.NumCellsInRadius(StrikeSearchRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 c = center + GenRadial.RadialPattern[i];
                if (!c.InBounds(map)) continue;
                List<Thing> things = c.GetThingList(map);
                for (int t = 0; t < things.Count; t++)
                    if (things[t].thingIDNumber == id) return things[t];
            }
            return null;
        }

        private static bool Carries(Pawn pawn, FpvModule module) => DroneCarry.CountCarried(pawn, FpvModules.ItemDef(module)) > 0;

        private static ThingDef CarriedDropRound(Pawn pawn)
        {
            foreach (Thing thing in pawn.inventory.innerContainer)
                if (FpvModules.IsDropRound(thing.def)) return thing.def;
            return null;
        }

        // Step 16: an operator this far from his squad while flying follows it to a post this far behind it.
        public const float OperatorStrayDistance = 24f, OperatorTrailMin = 8f, OperatorTrailMax = 14f, OperatorTrailSearch = 2f;

        /// <summary>
        /// The squad's place for its operator to keep up with: the assistant squad leader, else the
        /// centre of the other present members of the squad and its teams. Invalid when nobody else is up.
        /// </summary>
        public static IntVec3 SquadAnchor(RaidUnit squad, RaidMember op)
        {
            Map map = op?.pawn?.Map;
            int sx = 0, sz = 0, count = 0;
            for (int u = -1; u < squad.children.Count; u++)
            {
                List<RaidMember> list = u < 0 ? squad.members : squad.children[u].members;
                for (int i = 0; i < list.Count; i++)
                {
                    RaidMember m = list[i];
                    if (m == op || !Present(m) || m.pawn.Map != map) continue;
                    if (u < 0 && !m.Billet.commander && m.Billet.succession >= 0) return m.pawn.Position;
                    sx += m.pawn.Position.x; sz += m.pawn.Position.z; count++;
                }
            }
            return count > 0 ? new IntVec3(sx / count, 0, sz / count) : IntVec3.Invalid;
        }

        /// <summary>
        /// Step 16: while his drone flies, an operator more than <see cref="OperatorStrayDistance"/> from
        /// his squad (<see cref="SquadAnchor"/>) moves his post up to a cell <see cref="OperatorTrailMin"/>..
        /// <see cref="OperatorTrailMax"/> behind it on his own side, in the best cover found there, so he is
        /// not left at the launch spot on the map edge. Any other order (a funnel hold) is left alone.
        /// Returns whether the post moved.
        /// </summary>
        public static bool KeepOperatorWithSquad(RaidUnit squad, RaidMember op, Map map, int tick)
        {
            if (op == null || !Present(op) || op.pawn.Map != map || squad.force.Plan.withdrawing) return false;
            if (op.order != RaidOrder.None && !IsOperatorPost(op)) return false;
            IntVec3 anchor = SquadAnchor(squad, op);
            IntVec3 at = op.pawn.Position;
            if (!anchor.IsValid || at.InHorDistOf(anchor, OperatorStrayDistance)) return false;
            IntVec3 post = TrailPost(anchor, at, map, op.pawn);
            if (!post.IsValid || IsOperatorPost(op) && op.orderFocus.InHorDistOf(post, ReconShiftDistance)) return false;
            return RaidDuties.Order(op, RaidOrder.Hold, post, OperatorHoldRadius, tick);
        }

        // A standable, reachable cell behind the anchor toward the operator, the one with the most cover.
        private static IntVec3 TrailPost(IntVec3 anchor, IntVec3 from, Map map, Pawn pawn)
        {
            float dx = from.x - anchor.x, dz = from.z - anchor.z;
            float len = System.MathF.Sqrt(dx * dx + dz * dz);
            if (len < 1f) return IntVec3.Invalid;
            dx /= len; dz /= len;
            int search = GenRadial.NumCellsInRadius(OperatorTrailSearch);
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            IntVec3 best = IntVec3.Invalid;
            float bestCover = -1f;
            for (int step = 0; step < 3; step++)
            {
                // Mid-way first, then nearer the squad, then farther back.
                float d = step == 0 ? (OperatorTrailMin + OperatorTrailMax) / 2f : step == 1 ? OperatorTrailMin : OperatorTrailMax;
                var center = new IntVec3(anchor.x + (int)System.MathF.Round(dx * d), 0, anchor.z + (int)System.MathF.Round(dz * d));
                for (int i = 0; i < search; i++)
                {
                    IntVec3 c = center + GenRadial.RadialPattern[i];
                    if (!c.InBounds(map) || !c.Standable(map) || danger != null && danger.InFunnel(pawn.Faction, c)) continue;
                    float cover = CoverUtility.TotalSurroundingCoverScore(c, map);
                    if (cover <= bestCover || !pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) continue;
                    best = c; bestCover = cover;
                }
                if (best.IsValid) return best;
            }
            return best;
        }

        // Beside the assistant squad leader, else the squad leader, else where the operator stands.
        private static IntVec3 HeadquartersPost(RaidUnit squad, RaidMember op)
        {
            RaidMember leader = null;
            List<RaidMember> members = squad.members;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m == op || !Present(m) || m.pawn.Map != op.pawn.Map) continue;
                if (!m.Billet.commander && m.Billet.succession >= 0) return m.pawn.Position;
                if (m.Billet.commander) leader = m;
            }
            return leader != null ? leader.pawn.Position : op.pawn.Position;
        }

        /// <summary>
        /// Launches the next drone: an approved strike on an observed hardpoint first, else aerial
        /// recon. Under jamming only a fiber-optic drone goes up. The operator first joins the
        /// squad headquarters and then holds at the launch spot. Returns whether the operator is
        /// on a drone post (moving to it or holding).
        /// </summary>
        public static bool TryLaunch(RaidUnit squad, SquadDroneState state, RaidMember op, Map map, int tick)
        {
            Pawn pawn = op.pawn;
            if (pawn.Map != map || pawn.inventory == null || pawn.InMentalState) return false;
            if (!(DroneCarry.CarriedDrone(pawn, fpv: true) is MinifiedThing packed)) return false;
            RaidForce force = squad.force;
            bool fiber = RaidSupportFire.IsRadioJammed(force, tick);
            if (fiber && DroneCarry.CountCarried(pawn, DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName)) < 1) return false;

            FpvModule module = FpvModule.None;
            ThingDef round = null;
            LocalTargetInfo target = LocalTargetInfo.Invalid;
            bool strike = false;
            Thing thing = null;
            ContactTrack track = CanApproveStrike(squad) ? FindStrikeTarget(squad, op, map, tick, out thing) : null;
            if (track != null)
            {
                if (track.kind == ContactKind.Turret || track.kind == ContactKind.Vehicle)
                    module = Carries(pawn, FpvModule.Heat) ? FpvModule.Heat : Carries(pawn, FpvModule.He) ? FpvModule.He : FpvModule.None;
                else
                {
                    // Infantry the operator cannot see behind cover: a round dropped from above.
                    ThingDef drop = Carries(pawn, FpvModule.MortarDrop) && !GenSight.LineOfSight(pawn.Position, thing.Position, map, true)
                        ? CarriedDropRound(pawn) : null;
                    if (drop != null) { module = FpvModule.MortarDrop; round = drop; }
                    else module = Carries(pawn, FpvModule.He) ? FpvModule.He : Carries(pawn, FpvModule.Heat) ? FpvModule.Heat : FpvModule.None;
                }
                if (module != FpvModule.None) { target = thing; strike = true; }
            }
            if (!strike)
            {
                if (!Carries(pawn, FpvModule.TargetAcquisition)) return false;
                module = FpvModule.TargetAcquisition;
                target = ReconAnchor(squad, op, map);
            }
            if (!target.IsValid) return false;

            // Fly from beside the headquarters, never from the assault.
            IntVec3 post = HeadquartersPost(squad, op);
            if (!pawn.Position.InHorDistOf(post, OperatorPostRadius))
            {
                if (!IsOperatorPost(op) || !op.orderFocus.InHorDistOf(post, OperatorPostRadius))
                    RaidDuties.Order(op, RaidOrder.Hold, post, OperatorHoldRadius, tick);
                return true;
            }

            // LaunchFromItem takes the module, the spool and the round from the inventory.
            FpvDrone drone = FpvDrone.LaunchFromItem(pawn, packed, module, fiber, round, target);
            if (drone == null) return IsOperatorPost(op);
            state.activeDrone = drone;
            state.lastLaunchTick = tick;
            state.recalled = false;
            state.strikeApproved = strike;
            if (strike)
            {
                // Launch homes on a Thing target itself; this keeps the order explicit.
                if (FpvModules.IsWarhead(module)) drone.Strike(target);
                else drone.DropOn(target);
                state.reconPoint = IntVec3.Invalid;
            }
            else state.reconPoint = target.Cell;
            RaidDuties.Order(op, RaidOrder.Hold, pawn.Position, OperatorHoldRadius, tick);
            return true;
        }
    }
}
