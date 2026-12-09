using System.Collections.Generic;
using Helodrace.ModernWar;
using Helodrace.Tactics;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>A hand grenade the squad leader told one member to throw.</summary>
    public enum OrdnanceKind { None, Smoke, Frag }

    /// <summary>
    /// Squad-directed smoke and fragmentation grenades (design 3.3, 4, 7). The squad brain
    /// decides on its 180-tick review (and when the withdrawal begins) and leaves one order on
    /// one carrier; <see cref="JobGiver_RaidUseOrdnance"/> only reads that order. No pawn
    /// searches for grenade targets on its own. The throw itself is the mod's inventory
    /// grenade Job (<see cref="InventoryGrenadeUtility.ThrowJobName"/>).
    /// </summary>
    [DoctrineRaidAI]
    public static class RaidOrdnance
    {
        public const int SmokeCooldownTicks = 900, FragCooldownTicks1945 = 600, FragCooldownTicksMarine = 720, OrdnanceOrderLifetimeTicks = 240;
        public const float MinThrowRange = 5f, MaxThrowRange = 13f, FragFriendlySafeRadius = 4.5f;
        // How far toward the enemy the screen is laid from the squad.
        public const float ScreenDistance = 6f;
        // A 1945 squad moving on an enemy farther than this does not screen yet.
        public const float ScreenMaxThreatRange = 30f;
        // A Marine throws only at a covered or indoor enemy, a turret or an automatic weapon (design 4).
        public const float MarineCoverHurdle = 0.4f;
        // Line-of-sight checks one frag review may make in all.
        public const int MaxFragSightChecks = 8;
        // A contact older than this is no longer where it was seen.
        public const int FragContactFreshTicks = 2 * RaidSquadBrain.ReviewIntervalTicks;

        private static JobDef throwJob;
        public static JobDef ThrowJob => throwJob ??= DefDatabase<JobDef>.GetNamedSilentFail(InventoryGrenadeUtility.ThrowJobName);

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        /// <summary>A harmless screening smoke grenade: a gas that only blocks sight (M8 HC).</summary>
        public static bool IsSmoke(ThingDef item)
        {
            if (!InventoryGrenadeUtility.IsInventoryGrenade(item)) return false;
            ThingDef projectile = item.projectileWhenLoaded;
            if (projectile.projectile?.damageDef?.harmsHealth == true) return false;
            HelodGasDef gas = projectile.GetModExtension<HelodGasOnExplosionExtension>()?.gasDef
                ?? projectile.GetModExtension<ModernGrenadeProjectileExtension>()?.gasDef;
            return gas != null && gas.workerClass == null && gas.severityPerTickAtFullDensity <= 0f && gas.accuracyFactor < 1f;
        }

        /// <summary>A lethal fragmentation grenade (MK II, M67).</summary>
        public static bool IsFrag(ThingDef item) => InventoryGrenadeUtility.IsInventoryGrenade(item) && TacticalFieldGrenadePolicy.Lethal(item)
            && item.projectileWhenLoaded.GetModExtension<FragmentationGrenadeExtension>() != null;

        public static bool Matches(OrdnanceKind kind, ThingDef item) => kind == OrdnanceKind.Smoke ? IsSmoke(item) : kind == OrdnanceKind.Frag && IsFrag(item);

        /// <summary>The first grenade of the kind the pawn carries and its faction may use; null when none.</summary>
        public static Thing CarriedGrenade(Pawn pawn, OrdnanceKind kind)
        {
            ThingOwner<Thing> inner = pawn?.inventory?.innerContainer;
            if (inner == null || kind == OrdnanceKind.None) return null;
            for (int i = 0; i < inner.Count; i++)
            {
                Thing t = inner[i];
                if (t.stackCount > 0 && Matches(kind, t.def) && TacticalGrenadePolicy.AllowsAutomatic(pawn.Faction?.def, t.def)) return t;
            }
            return null;
        }

        public static int FragCooldown(RaidForce force) => RaidPlatoonBrain.IsMarine(force) ? FragCooldownTicksMarine : FragCooldownTicks1945;

        public static bool InThrowRange(IntVec3 from, IntVec3 target)
        {
            int d = from.DistanceToSquared(target);
            return d >= MinThrowRange * MinThrowRange && d <= MaxThrowRange * MaxThrowRange;
        }

        /// <summary>No pawn of the faction or one not hostile to it within <see cref="FragFriendlySafeRadius"/> of the cell.</summary>
        public static bool FriendlyNear(Map map, Faction faction, IntVec3 target)
        {
            int cells = GenRadial.NumCellsInRadius(FragFriendlySafeRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 c = target + GenRadial.RadialPattern[i];
                if (!c.InBounds(map)) continue;
                List<Thing> things = map.thingGrid.ThingsListAtFast(c);
                for (int t = 0; t < things.Count; t++)
                    if (things[t] is Pawn p && !p.Dead && p.Faction != null && (p.Faction == faction || !p.Faction.HostileTo(faction))) return true;
            }
            return false;
        }

        /// <summary>Whether the doctrine lets a squad throw a frag at this contact (design 4).</summary>
        public static bool PassesHurdle(RaidForce force, ContactKind kind, IntVec3 target, Map map)
        {
            if (!RaidPlatoonBrain.IsMarine(force)) return true;
            if (kind == ContactKind.Turret || kind == ContactKind.Automatic) return true;
            Room room = target.GetRoom(map);
            if (room != null && !room.PsychologicallyOutdoors) return true;
            return CoverUtility.TotalSurroundingCoverScore(target, map) >= MarineCoverHurdle;
        }

        // A member who can take an ordnance order now.
        private static bool Available(RaidMember m, int tick) =>
            Present(m) && !SuppressionService.IsReacting(m.pawn) && InventoryGrenadeUtility.CanUseGrenades(m.pawn)
            && (m.pendingOrdnance == OrdnanceKind.None || tick > m.pendingOrdnanceExpireTick)
            && m.pawn.CurJobDef != ThrowJob;

        private static void Assign(RaidMember m, OrdnanceKind kind, IntVec3 target, int tick)
        {
            m.pendingOrdnance = kind;
            m.pendingOrdnanceTarget = target;
            m.pendingOrdnanceExpireTick = tick + OrdnanceOrderLifetimeTicks;
            // A walking or waiting carrier picks the order up now; a fighting one when its Job ends.
            RaidDuties.Interrupt(m.pawn, urgent: false);
        }

        public static void Clear(RaidMember m)
        {
            m.pendingOrdnance = OrdnanceKind.None;
            m.pendingOrdnanceTarget = IntVec3.Invalid;
            m.pendingOrdnanceExpireTick = -1;
        }

        /// <summary>The squad's review: smoke first, then a frag while in contact and not withdrawing.</summary>
        public static void Review(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            if (unit.def.echelon == Echelon.Platoon || members.Count == 0) return;
            if (TryAssignSmoke(unit, members, map, tick) != null) unit.RecordDecision("Ordnance: smoke", tick);
            if (!unit.force.Plan.withdrawing && TryAssignFrag(unit, members, map, tick) != null) unit.RecordDecision("Ordnance: frag", tick);
        }

        /// <summary>The withdrawal began: every squad screens its break from contact.</summary>
        public static void OnWithdrawalBegun(RaidForce force, Map map, int tick)
        {
            List<RaidUnit> units = force.Units;
            var members = new List<RaidMember>();
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                if (unit.def.echelon == Echelon.Platoon || unit.def.echelon == Echelon.Team && unit.parent != null) continue;
                members.Clear();
                foreach (RaidMember m in unit.AllMembers)
                    if (Present(m) && m.pawn.Map == map) members.Add(m);
                if (members.Count > 0) TryAssignSmoke(unit, members, map, tick);
            }
        }

        /// <summary>The most recent known enemy position of the unit or its teams; Invalid when none.</summary>
        public static IntVec3 Threat(RaidUnit unit, int tick)
        {
            IntVec3 threat = IntVec3.Invalid;
            int latest = int.MinValue;
            foreach (RaidUnit u in unit.SelfAndDescendants)
                if (u.threatCell.IsValid && u.lastContactTick > latest && tick - u.lastContactTick <= RaidUnit.ContactMemoryTicks)
                {
                    threat = u.threatCell;
                    latest = u.lastContactTick;
                }
            return threat;
        }

        private static IntVec3 Centroid(List<RaidMember> list)
        {
            if (list.Count == 0) return IntVec3.Invalid;
            long x = 0, z = 0;
            for (int i = 0; i < list.Count; i++) { x += list[i].pawn.Position.x; z += list[i].pawn.Position.z; }
            return new IntVec3((int)(x / list.Count), 0, (int)(z / list.Count));
        }

        /// <summary>The cell <see cref="ScreenDistance"/> from <paramref name="from"/> toward the threat; Invalid when off the map.</summary>
        public static IntVec3 ScreenCell(IntVec3 from, IntVec3 threat, Map map)
        {
            float dx = threat.x - from.x, dz = threat.z - from.z;
            float length = System.MathF.Sqrt(dx * dx + dz * dz);
            if (length < 1f) return IntVec3.Invalid;
            var c = new IntVec3(from.x + (int)System.MathF.Round(dx / length * ScreenDistance), 0, from.z + (int)System.MathF.Round(dz / length * ScreenDistance));
            return c.InBounds(map) ? c : IntVec3.Invalid;
        }

        /// <summary>
        /// Lays a smoke screen toward the enemy when the squad withdraws, holds members at a fatal
        /// funnel, or (1945) moves in contact. One carrier, at most once per <see cref="SmokeCooldownTicks"/>.
        /// Returns the member given the order, or null.
        /// </summary>
        public static RaidMember TryAssignSmoke(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            if (tick - unit.lastSmokeOrderTick < SmokeCooldownTicks) return null;
            IntVec3 threat = Threat(unit, tick);
            if (!threat.IsValid) return null;
            IntVec3 from = IntVec3.Invalid;
            if (unit.force.Plan.withdrawing) from = Centroid(members);
            else
            {
                var held = new List<RaidMember>();
                for (int i = 0; i < members.Count; i++)
                    if (members[i].funnelHold) held.Add(members[i]);
                if (held.Count > 0) from = Centroid(held);
                else if (unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders)
                {
                    var movers = new List<RaidMember>();
                    for (int i = 0; i < members.Count; i++)
                        if ((members[i].order == RaidOrder.Move || members[i].order == RaidOrder.Advance) && !members[i].funnelHold) movers.Add(members[i]);
                    IntVec3 c = Centroid(movers);
                    if (c.IsValid && c.InHorDistOf(threat, ScreenMaxThreatRange)) from = c;
                }
            }
            if (!from.IsValid) return null;
            IntVec3 target = ScreenCell(from, threat, map);
            if (!target.IsValid) return null;
            RaidMember carrier = null;
            int best = int.MaxValue;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (!Available(m, tick) || !InThrowRange(m.pawn.Position, target)) continue;
                // Pinned, only a screen at the edge of his own cover.
                if (SuppressionService.State(m.pawn) == SuppressionState.Pinned && !m.pawn.Position.InHorDistOf(target, ScreenDistance + 1f)) continue;
                int d = m.pawn.Position.DistanceToSquared(target);
                if (d >= best || CarriedGrenade(m.pawn, OrdnanceKind.Smoke) == null) continue;
                if (!InventoryGrenadeUtility.CanThrowAt(m.pawn, target, MaxThrowRange)) continue;
                carrier = m;
                best = d;
            }
            if (carrier == null) return null;
            unit.lastSmokeOrderTick = tick;
            Assign(carrier, OrdnanceKind.Smoke, target, tick);
            return carrier;
        }

        public const float EmergencySmokeCarrierRange = 14f, EmergencyScreenNear = 4f, EmergencyScreenFar = 6f;

        /// <summary>
        /// Step 17: a squadmate was hit in the open. One smoke carrier of the squad within
        /// <see cref="EmergencySmokeCarrierRange"/> cells of him (one not shooting first, then the
        /// nearest) screens him: 4 to 6 cells from him toward the shooter, or on him when the shooter
        /// is that close. The smoke cooldown applies. Returns the member given the order, or null.
        /// </summary>
        public static RaidMember TryAssignEmergencySmoke(RaidUnit squad, IntVec3 victimPos, IntVec3 shooter, Map map, int tick)
        {
            if (squad == null || map == null || !victimPos.InBounds(map) || !shooter.IsValid) return null;
            if (tick - squad.lastSmokeOrderTick < SmokeCooldownTicks) return null;
            float rangeSquared = EmergencySmokeCarrierRange * EmergencySmokeCarrierRange;
            var carriers = new List<RaidMember>(4);
            foreach (RaidMember m in squad.AllMembers)
                if (Available(m, tick) && m.pawn.Map == map && m.pawn.Position.DistanceToSquared(victimPos) <= rangeSquared
                    && CarriedGrenade(m.pawn, OrdnanceKind.Smoke) != null) carriers.Add(m);
            if (carriers.Count == 0) return null;
            // Not shooting first, then the nearest to the victim.
            carriers.Sort((a, b) =>
            {
                bool sa = a.pawn.CurJobDef == JobDefOf.AttackStatic, sb = b.pawn.CurJobDef == JobDefOf.AttackStatic;
                if (sa != sb) return sa ? 1 : -1;
                return a.pawn.Position.DistanceToSquared(victimPos).CompareTo(b.pawn.Position.DistanceToSquared(victimPos));
            });
            float dx = shooter.x - victimPos.x, dz = shooter.z - victimPos.z;
            float length = System.MathF.Sqrt(dx * dx + dz * dz);
            var screens = new List<IntVec3>(4);
            if (length > EmergencyScreenFar)
                for (float k = EmergencyScreenFar; k >= EmergencyScreenNear; k -= 1f)
                {
                    var c = new IntVec3(victimPos.x + (int)System.MathF.Round(dx / length * k), 0, victimPos.z + (int)System.MathF.Round(dz / length * k));
                    if (c.InBounds(map) && c.Standable(map) && !screens.Contains(c)) screens.Add(c);
                }
            screens.Add(victimPos);
            for (int s = 0; s < screens.Count; s++)
                for (int i = 0; i < carriers.Count; i++)
                {
                    RaidMember m = carriers[i];
                    IntVec3 target = screens[s];
                    if (!InThrowRange(m.pawn.Position, target) || !InventoryGrenadeUtility.CanThrowAt(m.pawn, target, MaxThrowRange)) continue;
                    squad.lastSmokeOrderTick = tick;
                    Assign(m, OrdnanceKind.Smoke, target, tick);
                    squad.RecordDecision("Reflex: emergency smoke", tick);
                    return m;
                }
            return null;
        }

        /// <summary>
        /// A frag at an observed enemy 5 to 13 cells from a carrier who sees it, with no friendly
        /// within <see cref="FragFriendlySafeRadius"/> of the cell and past the doctrine's hurdle.
        /// Only the unit's own contacts are read. Returns the member given the order, or null.
        /// </summary>
        public static RaidMember TryAssignFrag(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            if (tick - unit.lastFragOrderTick < FragCooldown(unit.force)) return null;
            RaidForce force = unit.force;
            int sightChecks = 0;
            foreach (RaidUnit u in unit.SelfAndDescendants)
            {
                List<ContactTrack> contacts = u.Situation.contacts;
                for (int t = 0; t < contacts.Count; t++)
                {
                    ContactTrack track = contacts[t];
                    // Observed, not only reported, and recent.
                    if (track.source == ContactSource.Report || tick - track.lastObservedTick > FragContactFreshTicks) continue;
                    IntVec3 target = track.estimatedCell;
                    if (!target.IsValid || !target.InBounds(map) || track.kind == ContactKind.Vehicle) continue;
                    if (!PassesHurdle(force, track.kind, target, map) || FriendlyNear(map, force.faction, target)) continue;
                    for (int i = 0; i < members.Count; i++)
                    {
                        RaidMember m = members[i];
                        if (!Available(m, tick) || SuppressionService.State(m.pawn) == SuppressionState.Pinned) continue;
                        if (!InThrowRange(m.pawn.Position, target) || CarriedGrenade(m.pawn, OrdnanceKind.Frag) == null) continue;
                        if (++sightChecks > MaxFragSightChecks) return null;
                        if (!GenSight.LineOfSight(m.pawn.Position, target, map, true)) continue;
                        unit.lastFragOrderTick = tick;
                        Assign(m, OrdnanceKind.Frag, target, tick);
                        return m;
                    }
                }
            }
            return null;
        }

        // A carrier of the kind who can throw at the cell from where he stands or leaning round a corner.
        private static RaidMember BreachCarrier(List<RaidMember> team, OrdnanceKind kind, IntVec3 target, int tick)
        {
            for (int i = 0; i < team.Count; i++)
            {
                RaidMember m = team[i];
                if (!Available(m, tick) || SuppressionService.State(m.pawn) == SuppressionState.Pinned) continue;
                if (!InThrowRange(m.pawn.Position, target) || CarriedGrenade(m.pawn, kind) == null) continue;
                if (InventoryGrenadeUtility.TryFindThrowSource(m.pawn, target, MaxThrowRange, out _)) return m;
            }
            return null;
        }

        /// <summary>
        /// Pre-breach frag (stack-up, design 7): one carrier of the stacked entry team throws at a
        /// hostile known inside the room, round the breach corner if need be. The frag cooldown and
        /// the friendly-safe radius apply as on the review. Returns the member given the order, or null.
        /// </summary>
        public static RaidMember TryAssignBreachFrag(RaidUnit unit, List<RaidMember> team, IntVec3 target, Map map, int tick)
        {
            if (tick - unit.lastFragOrderTick < FragCooldown(unit.force) || !target.IsValid || !target.InBounds(map)) return null;
            if (FriendlyNear(map, unit.force.faction, target)) return null;
            RaidMember m = BreachCarrier(team, OrdnanceKind.Frag, target, tick);
            if (m == null) return null;
            unit.lastFragOrderTick = tick;
            Assign(m, OrdnanceKind.Frag, target, tick);
            return m;
        }

        /// <summary>Pre-breach smoke into a covered breach (stack-up): one carrier of the entry team, the smoke cooldown applies.</summary>
        public static RaidMember TryAssignBreachSmoke(RaidUnit unit, List<RaidMember> team, IntVec3 target, Map map, int tick)
        {
            if (tick - unit.lastSmokeOrderTick < SmokeCooldownTicks || !target.IsValid || !target.InBounds(map)) return null;
            RaidMember m = BreachCarrier(team, OrdnanceKind.Smoke, target, tick);
            if (m == null) return null;
            unit.lastSmokeOrderTick = tick;
            Assign(m, OrdnanceKind.Smoke, target, tick);
            return m;
        }

        /// <summary>
        /// The order still stands: the grenade, the range, a throw line (straight or leaning round a
        /// corner, as the throw Job allows) and (frag) nobody friendly near the cell.
        /// </summary>
        public static bool StillValid(RaidMember m, Pawn pawn, out Thing grenade)
        {
            grenade = null;
            IntVec3 target = m.pendingOrdnanceTarget;
            Map map = pawn.Map;
            if (map == null || !target.InBounds(map) || !InThrowRange(pawn.Position, target)) return false;
            grenade = CarriedGrenade(pawn, m.pendingOrdnance);
            if (grenade == null) return false;
            if (m.pendingOrdnance == OrdnanceKind.Frag && FriendlyNear(map, m.unit.force.faction, target)) return false;
            return InventoryGrenadeUtility.TryFindThrowSource(pawn, target, MaxThrowRange, out _);
        }
    }

    /// <summary>
    /// Throws the grenade the squad leader ordered (design 3.3, explicit action node). Reads only
    /// the member's pending order: without one it returns null at once and the vanilla nodes below
    /// decide. Sits below the constant tree and an external suppression reaction.
    /// </summary>
    public sealed class JobGiver_RaidUseOrdnance : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (SuppressionService.IsReacting(pawn)) return null;
            RaidMember m = GameComponent_RaidForces.Instance?.MemberOf(pawn);
            if (m == null || m.pendingOrdnance == OrdnanceKind.None) return null;
            int tick = GenTicks.TicksGame;
            if (tick > m.pendingOrdnanceExpireTick || !m.pendingOrdnanceTarget.IsValid)
            {
                RaidOrdnance.Clear(m);
                return null;
            }
            JobDef def = RaidOrdnance.ThrowJob;
            if (def == null || !InventoryGrenadeUtility.CanUseGrenades(pawn) || !RaidOrdnance.StillValid(m, pawn, out Thing grenade))
            {
                RaidOrdnance.Clear(m);
                return null;
            }
            Job job = JobMaker.MakeJob(def, m.pendingOrdnanceTarget, grenade);
            job.canUseRangedWeapon = false;
            RaidOrdnance.Clear(m);
            return job;
        }
    }
}
