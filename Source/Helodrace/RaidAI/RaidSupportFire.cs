using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.RaidAI
{
    public enum SupportFireKind { SmokeBarrage, FlareIllumination, RadioJamming, HeBarrage }

    /// <summary>A support fire request on its way: what, where, and when it lands.</summary>
    public sealed class PendingSupportFire
    {
        public SupportFireKind kind;
        public IntVec3 targetCell = IntVec3.Invalid;
        public int deliverTick;
    }

    /// <summary>
    /// Support fire (design 11): bought from the raid's unspent points, requested over a real
    /// radio (or by a unit leader when the force has no radio billet), delivered after a delay,
    /// and only onto a place the force has observed: a live contact or one of its own fatal
    /// funnels. Never onto a player position nobody saw. No pawn is added to the map. High
    /// explosive is off unless the mod setting allows it. Idle cost is one null check per tick.
    /// </summary>
    [DoctrineRaidAI]
    public static class RaidSupportFire
    {
        public const int SupportDelayTicks = 180, SupportCooldownTicks = 1800;
        public const int FlareDurationTicks = 1200, JammingDurationTicks = 1200;
        public const float HonestTargetRadius = 6f, SmokeRadius = 3f, HeRadius = 3.9f, NightSkyGlow = 0.45f;
        // How far in front of an observed enemy a withdrawal's smoke screen lands.
        public const float ScreenOffset = 5f;
        public const int SmokeDensity = 255;
        public const float FlareGlowSize = 8f;

        public static float Cost(SupportFireKind kind)
        {
            switch (kind)
            {
                case SupportFireKind.SmokeBarrage: return 250f;
                case SupportFireKind.FlareIllumination: return 150f;
                case SupportFireKind.RadioJamming: return 300f;
                default: return 500f;
            }
        }

        private const float CheapestCost = 150f;

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        public static bool HeEnabled => RaidSettings.RaidSupportHeEnabled;

        /// <summary>
        /// The force's radio is jammed: by its own net's state, or by the radio jamming support of
        /// any other registered force hostile to it (one pass over the few live forces).
        /// </summary>
        public static bool IsRadioJammed(RaidForce force, int tick)
        {
            if (force == null) return false;
            if (force.CommNet.radioJammed) return true;
            IReadOnlyList<RaidForce> forces = GameComponent_RaidForces.Instance?.Forces;
            if (forces == null || force.faction == null) return false;
            for (int i = 0; i < forces.Count; i++)
            {
                RaidForce other = forces[i];
                if (other == null || other == force || other.plan == null || other.plan.jammingUntilTick <= tick) continue;
                if (other.faction != null && other.faction.HostileTo(force.faction)) return true;
            }
            return false;
        }

        /// <summary>
        /// Someone can call for fire: a present radio operator; without any radio billet in the
        /// force, a squad or platoon leader standing. A force whose radio operators are all lost cannot.
        /// </summary>
        public static bool HasRequester(RaidForce force)
        {
            bool radioBillet = false;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                {
                    if (members[i].Role.combatFunction != CombatFunction.Radio) continue;
                    radioBillet = true;
                    if (Present(members[i])) return true;
                }
            }
            if (radioBillet) return false;
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                if (unit.def.echelon != Echelon.Team && unit.leader != null && unit.leader.Spawned && force.CanLead(unit.leader)) return true;
            }
            return false;
        }

        /// <summary>The cell is within <see cref="HonestTargetRadius"/> of a live contact of the force or of one of its faction's fatal funnels.</summary>
        public static bool IsObservedTarget(RaidForce force, IntVec3 cell, Map map, int tick)
        {
            const float radiusSq = HonestTargetRadius * HonestTargetRadius;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<ContactTrack> contacts = units[u].Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack track = contacts[i];
                    if (tick - track.lastObservedTick >= UnitSituation.ContactFadeTicks || !track.estimatedCell.IsValid) continue;
                    if (track.estimatedCell.DistanceToSquared(cell) <= radiusSq) return true;
                }
            }
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            if (danger == null) return false;
            IReadOnlyList<FatalFunnel> funnels = danger.Funnels;
            for (int f = 0; f < funnels.Count; f++)
            {
                if (funnels[f].faction != force.faction) continue;
                List<IntVec3> cells = funnels[f].cells;
                for (int i = 0; i < cells.Count; i++)
                    if (cells[i].DistanceToSquared(cell) <= radiusSq) return true;
            }
            return false;
        }

        public static bool CanRequest(RaidForce force, SupportFireKind kind, IntVec3 targetCell, Map map, int tick)
        {
            if (force == null || map == null || !targetCell.IsValid || !targetCell.InBounds(map)) return false;
            if (force.pendingSupport != null || force.supportPoints < Cost(kind) || tick - force.lastSupportTick < SupportCooldownTicks) return false;
            if (kind == SupportFireKind.HeBarrage && !HeEnabled) return false;
            return HasRequester(force) && IsObservedTarget(force, targetCell, map, tick);
        }

        /// <summary>Pays for the request and puts it on its way; it lands <see cref="SupportDelayTicks"/> later.</summary>
        public static bool TryRequest(RaidForce force, SupportFireKind kind, IntVec3 targetCell, Map map, int tick)
        {
            if (!CanRequest(force, kind, targetCell, map, tick)) return false;
            force.supportPoints -= Cost(kind);
            force.lastSupportTick = tick;
            force.pendingSupport = new PendingSupportFire { kind = kind, targetCell = targetCell, deliverTick = tick + SupportDelayTicks };
            return true;
        }

        /// <summary>Delivers the pending request on its tick; returns at once with none.</summary>
        public static void Tick(RaidForce force, Map map, int tick)
        {
            PendingSupportFire pending = force.pendingSupport;
            if (pending == null || tick < pending.deliverTick) return;
            force.pendingSupport = null;
            Deliver(force, pending.kind, pending.targetCell, map, tick);
        }

        private static void Deliver(RaidForce force, SupportFireKind kind, IntVec3 target, Map map, int tick)
        {
            if (!target.InBounds(map)) return;
            OperationPlan plan = force.Plan;
            switch (kind)
            {
                case SupportFireKind.SmokeBarrage:
                    foreach (IntVec3 c in GenRadial.RadialCellsAround(target, SmokeRadius, true))
                        if (c.InBounds(map) && !c.Filled(map)) GasUtility.AddGas(c, map, GasType.BlindSmoke, SmokeDensity);
                    break;
                case SupportFireKind.FlareIllumination:
                    plan.flareUntilTick = tick + FlareDurationTicks;
                    plan.flareCell = target;
                    FleckMaker.ThrowLightningGlow(target.ToVector3Shifted(), map, FlareGlowSize);
                    break;
                case SupportFireKind.RadioJamming:
                    plan.jammingUntilTick = tick + JammingDurationTicks;
                    break;
                case SupportFireKind.HeBarrage:
                    // The setting may have been turned off while the round was in the air.
                    if (HeEnabled) GenExplosion.DoExplosion(target, map, HeRadius, DamageDefOf.Bomb, null);
                    break;
            }
        }

        // ---- Automatic requests in the platoon's 600-tick cycle ----

        /// <summary>
        /// The platoon's calls for fire: smoke on a fatal funnel holding a squad back, or in front
        /// of the enemy while the force withdraws under fire; flares over the objective when a
        /// 1945 force attacks at night; high explosive (setting) on an observed turret or automatic
        /// weapon once an alternative course of action is being tried.
        /// </summary>
        public static void Review(RaidForce force, Map map, int tick)
        {
            if (force.pendingSupport != null || force.supportPoints < CheapestCost || tick - force.lastSupportTick < SupportCooldownTicks) return;
            OperationPlan plan = force.Plan;
            IntVec3 smoke = FunnelScreenTarget(force, map);
            if (!smoke.IsValid && plan.withdrawing && AnyInContact(force, tick)) smoke = WithdrawalScreenTarget(force, tick);
            if (smoke.IsValid && TryRequest(force, SupportFireKind.SmokeBarrage, smoke, map, tick)) return;
            if (plan.withdrawing || !plan.objectiveCell.IsValid) return;
            if (!RaidPlatoonBrain.IsMarine(force) && tick >= plan.flareUntilTick && map.skyManager.CurSkyGlow < NightSkyGlow)
            {
                IntVec3 flare = NearestContact(force, plan.objectiveCell, tick, false);
                if (flare.IsValid && TryRequest(force, SupportFireKind.FlareIllumination, flare, map, tick)) return;
            }
            if (HeEnabled && plan.alternativesTried > 0)
            {
                IntVec3 he = NearestContact(force, plan.objectiveCell, tick, true);
                if (he.IsValid) TryRequest(force, SupportFireKind.HeBarrage, he, map, tick);
            }
        }

        private static bool AnyInContact(RaidForce force, int tick)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
                if (units[u].InContact(tick)) return true;
            return false;
        }

        /// <summary>The funnel cell nearest a member held outside it; Invalid when nobody is held.</summary>
        public static IntVec3 FunnelScreenTarget(RaidForce force, Map map)
        {
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            if (danger == null || danger.Funnels.Count == 0) return IntVec3.Invalid;
            RaidMember held = null;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count && held == null; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                    if (members[i].funnelHold && Present(members[i])) { held = members[i]; break; }
            }
            if (held == null) return IntVec3.Invalid;
            IntVec3 from = held.pawn.Position, best = IntVec3.Invalid;
            int bestDistance = int.MaxValue;
            IReadOnlyList<FatalFunnel> funnels = danger.Funnels;
            for (int f = 0; f < funnels.Count; f++)
            {
                if (funnels[f].faction != force.faction) continue;
                List<IntVec3> cells = funnels[f].cells;
                for (int i = 0; i < cells.Count; i++)
                {
                    int d = cells[i].DistanceToSquared(from);
                    if (d < bestDistance) { bestDistance = d; best = cells[i]; }
                }
            }
            return best;
        }

        // A screen in front of the nearest observed enemy, on the force's side of it.
        private static IntVec3 WithdrawalScreenTarget(RaidForce force, int tick)
        {
            IntVec3 from = RaidPlatoonBrain.Anchor(force);
            if (!from.IsValid) return IntVec3.Invalid;
            IntVec3 enemy = NearestContact(force, from, tick, false);
            if (!enemy.IsValid) return IntVec3.Invalid;
            float dx = from.x - enemy.x, dz = from.z - enemy.z;
            float length = System.MathF.Sqrt(dx * dx + dz * dz);
            if (length <= ScreenOffset) return enemy;
            return new IntVec3(enemy.x + (int)System.MathF.Round(dx / length * ScreenOffset), 0, enemy.z + (int)System.MathF.Round(dz / length * ScreenOffset));
        }

        /// <summary>The live contact nearest <paramref name="to"/>; only turrets and automatic weapons when <paramref name="hardpoints"/>.</summary>
        public static IntVec3 NearestContact(RaidForce force, IntVec3 to, int tick, bool hardpoints)
        {
            IntVec3 best = IntVec3.Invalid;
            int bestDistance = int.MaxValue;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<ContactTrack> contacts = units[u].Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack track = contacts[i];
                    if (tick - track.lastObservedTick >= UnitSituation.ContactFadeTicks || !track.estimatedCell.IsValid) continue;
                    if (hardpoints && track.kind != ContactKind.Turret && track.kind != ContactKind.Automatic) continue;
                    int d = track.estimatedCell.DistanceToSquared(to);
                    if (d < bestDistance) { bestDistance = d; best = track.estimatedCell; }
                }
            }
            return best;
        }
    }
}
