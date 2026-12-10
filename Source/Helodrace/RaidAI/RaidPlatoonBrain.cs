using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>What the platoon gives a squad to do (design 2.3, 3.2).</summary>
    public enum SquadTask { None, Support, MainEffort, Flank, Reserve, Withdraw }

    /// <summary>
    /// The platoon's course of action (design 3.2, 4). The envelopment side follows
    /// <see cref="OperationPlan.flankSide"/>: +1 is called right, -1 left.
    /// </summary>
    public enum CoaKind { DirectAttack, SingleEnvelopmentLeft, SingleEnvelopmentRight, DualPressure }

    public enum WithdrawalDecision { Continue, AlternativeCoa, Withdraw }

    /// <summary>
    /// The platoon's operation plan with its control measures (design 2.3): objective,
    /// support-by-fire position, assault position and rally point, and the state of the
    /// withdrawal judgement (design 9.2). Saved on the force.
    /// </summary>
    public sealed class OperationPlan : IExposable
    {
        public CoaKind currentCoa;
        // Alternative courses of action already tried (1945 at most 1, Marine at most 2).
        public int alternativesTried;
        public IntVec3 objectiveCell = IntVec3.Invalid;
        public IntVec3 sbfCell = IntVec3.Invalid;
        public IntVec3 assaultPos = IntVec3.Invalid;
        // On the map edge the force came in from; set once on arrival.
        public IntVec3 rallyPoint = IntVec3.Invalid;
        public int lastDecisionTick = -99999;
        // Last time the force closed on the objective or the observed enemy grew weaker.
        public int lastProgressTick;
        // The local combat power ratio when the enemy was first observed.
        public float initialPowerRatio = -1f;
        public bool withdrawing;
        public int flankSide = 1;
        // Progress bookkeeping: the closest mean approach to the objective, and the last observed enemy power.
        public float closestApproach = -1f;
        public float lastEnemyPower = -1f;
        public int coaChangedTick = -99999;
        // Fire control (N8, design 8.1): the assault signal was given; the support element's fire is lifted.
        public bool assaultSignaled, rflActive;
        public int assaultSignalTick = -99999;
        // The raid's mission and its playbook state (N12, design 12).
        public RaidMissionKind mission = RaidMissionKind.DeliberateAttack;
        public bool stealthActive, missionComplete;
        public int missionStartTick = -1, missionTimeLimitTicks = RaidPlaybooks.DefaultTimeLimitTicks;
        public List<IntVec3> patrolWaypoints = new List<IntVec3>();
        public int patrolIndex;
        public Thing sabotageTarget;
        // A sabotage target was given; its loss (destroyed, or gone after a load) completes the mission.
        public bool sabotageAssigned;
        public IntVec3 outpostCell = IntVec3.Invalid;
        // Support fire effects in force (design 11): the illuminated window and the jamming window.
        public int flareUntilTick = -1, jammingUntilTick = -1;
        public IntVec3 flareCell = IntVec3.Invalid;

        // The last judgement, for the debug output; recomputed every cycle.
        [Unsaved] public float lastPressure, lastWill, lastRatio, lastCohesion;

        public void ExposeData()
        {
            Scribe_Values.Look(ref currentCoa, "coa");
            Scribe_Values.Look(ref alternativesTried, "alternativesTried");
            Scribe_Values.Look(ref objectiveCell, "objective", IntVec3.Invalid);
            Scribe_Values.Look(ref sbfCell, "sbf", IntVec3.Invalid);
            Scribe_Values.Look(ref assaultPos, "assaultPos", IntVec3.Invalid);
            Scribe_Values.Look(ref rallyPoint, "rally", IntVec3.Invalid);
            Scribe_Values.Look(ref lastDecisionTick, "lastDecision", -99999);
            Scribe_Values.Look(ref lastProgressTick, "lastProgress");
            Scribe_Values.Look(ref initialPowerRatio, "initialPowerRatio", -1f);
            Scribe_Values.Look(ref withdrawing, "withdrawing");
            Scribe_Values.Look(ref flankSide, "flankSide", 1);
            Scribe_Values.Look(ref closestApproach, "closestApproach", -1f);
            Scribe_Values.Look(ref lastEnemyPower, "lastEnemyPower", -1f);
            Scribe_Values.Look(ref coaChangedTick, "coaChanged", -99999);
            Scribe_Values.Look(ref assaultSignaled, "assaultSignaled");
            Scribe_Values.Look(ref rflActive, "rflActive");
            Scribe_Values.Look(ref assaultSignalTick, "assaultSignalTick", -99999);
            Scribe_Values.Look(ref mission, "mission", RaidMissionKind.DeliberateAttack);
            Scribe_Values.Look(ref stealthActive, "stealthActive");
            Scribe_Values.Look(ref missionComplete, "missionComplete");
            Scribe_Values.Look(ref missionStartTick, "missionStart", -1);
            Scribe_Values.Look(ref missionTimeLimitTicks, "missionTimeLimit", RaidPlaybooks.DefaultTimeLimitTicks);
            Scribe_Collections.Look(ref patrolWaypoints, "patrolWaypoints", LookMode.Value);
            Scribe_Values.Look(ref patrolIndex, "patrolIndex");
            Scribe_References.Look(ref sabotageTarget, "sabotageTarget");
            Scribe_Values.Look(ref sabotageAssigned, "sabotageAssigned");
            Scribe_Values.Look(ref outpostCell, "outpost", IntVec3.Invalid);
            Scribe_Values.Look(ref flareUntilTick, "flareUntil", -1);
            Scribe_Values.Look(ref flareCell, "flareCell", IntVec3.Invalid);
            Scribe_Values.Look(ref jammingUntilTick, "jammingUntil", -1);
            patrolWaypoints ??= new List<IntVec3>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && flankSide == 0) flankSide = 1;
        }
    }

    /// <summary>
    /// The platoon headquarters' operational judgement (design N7, 2.4, 2.5, 9.2): every
    /// <see cref="PlatoonIntervalTicks"/>, staggered per force, it places the control
    /// measures on the enemy the force has actually observed, gives each squad its task,
    /// and decides whether the attack is still worth continuing. Alternatives are tried
    /// before withdrawing. Nothing runs per pawn per tick.
    /// </summary>
    public static class RaidPlatoonBrain
    {
        public const int PlatoonIntervalTicks = 600;
        // A new course of action is given this long to work before another is tried.
        public const int MinCoaDwellTicks = 1200;
        public const float StallTicks = 3600f;
        // Defenders are assumed to fight from cover (design 2.4).
        public const float DefenderCoverFactor = 1.3f;
        public const float MinEnemyPower = 0.5f, DirectAttackRatio = 3f;
        public const float ProgressDistance = 2f, ObjectiveShiftDistance = 12f, ProgressEnemyDrop = 0.5f;
        public const float WithdrawRadius = 1f;
        public const int RallyEdgeSearch = 30, RallyReachChecks = 12;

        // Weights of the pressure terms (design 9.2).
        public const float CasualtyWeight = 2.2f, PowerDropWeight = 0.45f, CohesionWeight = 0.65f, CommandWeight = 0.35f, StallWeight = 0.35f;
        public const float Will1945 = 0.78f, WillMarine = 0.95f, WillPerAlternative = 0.20f, AlternativeThreshold = 0.75f;
        public const int MaxAlternatives1945 = 1, MaxAlternativesMarine = 2;
        public const float RoutCasualtyRatio = 0.75f, RoutCohesion = 0.15f;

        // Scratch buffers; main thread only, never nested.
        private static readonly HashSet<int> seenTargets = new HashSet<int>();
        private static readonly List<IntVec3> seenAnonymous = new List<IntVec3>();
        private static readonly List<RaidUnit> squadBuffer = new List<RaidUnit>();

        public static bool IsMarine(RaidForce force) => force.doctrine.contactDrill == ContactDrill.LeaderInitiative;
        public static int MaxAlternatives(RaidForce force) => IsMarine(force) ? MaxAlternativesMarine : MaxAlternatives1945;

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        // ---- Local combat power (design 2.4) ----

        public static float WeaponWeight(Pawn pawn)
        {
            VerbProperties verb = pawn?.equipment?.PrimaryEq?.PrimaryVerb?.verbProps;
            if (verb == null || verb.IsMeleeAttack) return 0.6f;
            ProjectileProperties projectile = verb.defaultProjectile?.projectile;
            if (projectile != null && projectile.explosionRadius > 0f) return 1.5f;
            return verb.burstShotCount >= 3 ? 2.5f : 1f;
        }

        public static float ShooterFactor(Pawn pawn) =>
            Math.Clamp(pawn.health.summaryHealth.SummaryHealthPercent * (1f - 0.5f * SuppressionService.Level(pawn)), 0.15f, 1f);

        public static float ContactPowerWeight(ContactKind kind)
        {
            switch (kind)
            {
                case ContactKind.Turret: return 5f;
                case ContactKind.Vehicle: return 4.5f;
                case ContactKind.Automatic: return 3f;
                case ContactKind.Rifle: return 1.2f;
                case ContactKind.Melee: return 0.7f;
                default: return 1f;
            }
        }

        /// <summary>The fighting power of the unit's present members, its teams included.</summary>
        public static float FriendlyPower(RaidUnit unit)
        {
            float power = 0f;
            for (int i = 0; i < unit.members.Count; i++)
                if (Present(unit.members[i])) power += WeaponWeight(unit.members[i].pawn) * ShooterFactor(unit.members[i].pawn);
            for (int i = 0; i < unit.children.Count; i++) power += FriendlyPower(unit.children[i]);
            return power;
        }

        public static float FriendlyPower(RaidForce force)
        {
            float power = 0f;
            for (int i = 0; i < force.roots.Count; i++) power += FriendlyPower(force.roots[i]);
            return power;
        }

        /// <summary>
        /// The enemy power the force knows of: every live contact of its units' situations,
        /// counted once however many units hold it. An enemy nobody saw, was shot by or was
        /// told of counts nothing (design 2.4).
        /// </summary>
        public static float ObservedEnemyPower(RaidForce force, int tick)
        {
            seenTargets.Clear();
            seenAnonymous.Clear();
            float power = 0f;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<ContactTrack> contacts = units[u].Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack track = contacts[i];
                    int age = tick - track.lastObservedTick;
                    if (age >= UnitSituation.ContactFadeTicks) continue;
                    if (track.targetId >= 0)
                    {
                        if (!seenTargets.Add(track.targetId)) continue;
                    }
                    else
                    {
                        if (KnownAnonymous(track.estimatedCell)) continue;
                        seenAnonymous.Add(track.estimatedCell);
                    }
                    power += ContactPowerWeight(track.kind) * DefenderCoverFactor;
                }
            }
            return power;
        }

        private static bool KnownAnonymous(IntVec3 cell)
        {
            const int merge = UnitSituation.AnonymousMergeDistance * UnitSituation.AnonymousMergeDistance;
            for (int i = 0; i < seenAnonymous.Count; i++)
                if (cell.IsValid && seenAnonymous[i].IsValid && seenAnonymous[i].DistanceToSquared(cell) <= merge) return true;
            return false;
        }

        /// <summary>Friendly power over observed enemy power (the enemy counted at least <see cref="MinEnemyPower"/>).</summary>
        public static float ComputeCombatPower(RaidForce force, int tick, out float friendly, out float enemy)
        {
            friendly = FriendlyPower(force);
            enemy = ObservedEnemyPower(force, tick);
            return friendly / MathF.Max(MinEnemyPower, enemy);
        }

        // ---- Cohesion (design 2.5) ----

        private static void Count(RaidUnit unit, ref int billets, ref int present, ref float suppression)
        {
            for (int i = 0; i < unit.members.Count; i++)
            {
                RaidMember m = unit.members[i];
                billets++;
                if (!Present(m)) continue;
                present++;
                suppression += SuppressionService.Level(m.pawn);
            }
            for (int i = 0; i < unit.children.Count; i++) Count(unit.children[i], ref billets, ref present, ref suppression);
        }

        public static float Cohesion(float casualtyRatio, bool commandLost, float averageSuppression) =>
            Math.Clamp(1f - 0.45f * casualtyRatio - (commandLost ? 0.20f : 0f) - 0.25f * averageSuppression, 0f, 1f);

        private static bool CommandLost(RaidUnit unit) => unit.state == CommandState.Confused || unit.state == CommandState.Leaderless;

        /// <summary>The unit's cohesion: casualties against its billets, its own command and its members' suppression.</summary>
        public static float ComputeCohesion(RaidUnit unit)
        {
            int billets = 0, present = 0;
            float suppression = 0f;
            Count(unit, ref billets, ref present, ref suppression);
            float casualties = 1f - present / (float)Math.Max(1, billets);
            return Cohesion(casualties, CommandLost(unit), present > 0 ? suppression / present : 0f);
        }

        /// <summary>The force's cohesion: casualties against the strength it arrived with, the top command and suppression.</summary>
        public static float ComputeCohesion(RaidForce force)
        {
            int billets = 0, present = 0;
            float suppression = 0f;
            for (int i = 0; i < force.roots.Count; i++) Count(force.roots[i], ref billets, ref present, ref suppression);
            float casualties = CasualtyRatio(force, present, billets);
            bool lost = force.roots.Count > 0 && CommandLost(force.roots[0]);
            return Cohesion(casualties, lost, present > 0 ? suppression / present : 0f);
        }

        private static float CasualtyRatio(RaidForce force, int present, int billets)
        {
            int initial = force.initialMemberCount > 0 ? force.initialMemberCount : billets;
            return Math.Clamp(1f - present / (float)Math.Max(1, initial), 0f, 1f);
        }

        /// <summary>Share of the force's units whose command is confused or gone.</summary>
        public static float CommandLossFraction(RaidForce force)
        {
            List<RaidUnit> units = force.Units;
            if (units.Count == 0) return 0f;
            int lost = 0;
            for (int i = 0; i < units.Count; i++)
                if (CommandLost(units[i])) lost++;
            return lost / (float)units.Count;
        }

        // ---- Withdrawal (design 9.2) ----

        public static float Pressure(float casualtyRatio, float powerDrop, float cohesion, float commandLoss, float stallFactor) =>
            CasualtyWeight * casualtyRatio * casualtyRatio + PowerDropWeight * powerDrop + CohesionWeight * (1f - cohesion)
            + CommandWeight * commandLoss + StallWeight * stallFactor;

        public static float Will(bool marine, int remainingAlternatives) =>
            (marine ? WillMarine : Will1945) * (1f + WillPerAlternative * remainingAlternatives);

        /// <summary>
        /// Alternatives come first: while one remains, pressure above three quarters of the
        /// will changes the course of action; with none left, pressure above the will is a
        /// withdrawal. Ruinous losses or broken cohesion withdraw at once.
        /// </summary>
        public static WithdrawalDecision Judge(float pressure, float will, int remainingAlternatives, float casualtyRatio, float cohesion)
        {
            if (casualtyRatio >= RoutCasualtyRatio || cohesion <= RoutCohesion) return WithdrawalDecision.Withdraw;
            if (remainingAlternatives > 0) return pressure > will * AlternativeThreshold ? WithdrawalDecision.AlternativeCoa : WithdrawalDecision.Continue;
            return pressure > will ? WithdrawalDecision.Withdraw : WithdrawalDecision.Continue;
        }

        /// <summary>Weighs pressure against will and acts on it: another course of action, withdrawal, or nothing.</summary>
        public static WithdrawalDecision EvaluateWithdrawal(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            if (plan.withdrawing) return WithdrawalDecision.Withdraw;
            int billets = 0, present = 0;
            float suppression = 0f;
            for (int i = 0; i < force.roots.Count; i++) Count(force.roots[i], ref billets, ref present, ref suppression);
            float casualtyRatio = CasualtyRatio(force, present, billets);
            float ratio = ComputeCombatPower(force, tick, out _, out float enemy);
            float powerDrop = plan.initialPowerRatio > 0f && enemy > 0f ? MathF.Max(0f, (plan.initialPowerRatio - ratio) / plan.initialPowerRatio) : 0f;
            float cohesion = ComputeCohesion(force);
            float commandLoss = CommandLossFraction(force);
            float stall = MathF.Min(1f, MathF.Max(0f, (tick - plan.lastProgressTick) / StallTicks));
            bool marine = IsMarine(force);
            int remaining = Math.Max(0, MaxAlternatives(force) - plan.alternativesTried);
            float pressure = Pressure(casualtyRatio, powerDrop, cohesion, commandLoss, stall);
            // The mission's worth scales what the force accepts (design 9.2); a deliberate attack is 1.
            float will = Will(marine, remaining) * RaidPlaybooks.MissionWillMultiplier(plan.mission);
            plan.lastPressure = pressure; plan.lastWill = will; plan.lastRatio = ratio; plan.lastCohesion = cohesion;
            WithdrawalDecision decision = Judge(pressure, will, remaining, casualtyRatio, cohesion);
            // A new course of action is given time to work; meanwhile the attack goes on.
            if (decision == WithdrawalDecision.AlternativeCoa && tick - plan.coaChangedTick < MinCoaDwellTicks) return WithdrawalDecision.Continue;
            if (decision == WithdrawalDecision.AlternativeCoa) TryAlternativeCoa(force, map, tick);
            else if (decision == WithdrawalDecision.Withdraw) BeginWithdrawal(force, map, tick);
            return decision;
        }

        /// <summary>The other axis: the envelopment side flips and the flank positions follow it.</summary>
        public static void TryAlternativeCoa(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            plan.alternativesTried++;
            plan.flankSide = -plan.flankSide;
            plan.currentCoa = plan.flankSide > 0 ? CoaKind.SingleEnvelopmentRight : CoaKind.SingleEnvelopmentLeft;
            plan.coaChangedTick = tick;
            plan.lastProgressTick = tick;
            force.RecordDecision("PlatoonBrain: AltCOA", tick);
            plan.closestApproach = -1f;
            // A new axis: the assault waits for a new signal.
            plan.assaultSignaled = false;
            plan.rflActive = false;
            MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
            if (plan.objectiveCell.IsValid && terrain != null)
            {
                IntVec3 from = Anchor(force);
                if (from.IsValid)
                {
                    plan.sbfCell = terrain.FindSupportPosition(from, plan.objectiveCell, force.faction);
                    plan.assaultPos = terrain.FindFlankPosition(from, plan.objectiveCell, plan.sbfCell, force.faction, plan.flankSide);
                }
            }
            AssignTasks(force);
            Reorient(force, map, terrain, tick);
        }

        // Members already moving on the old axis are sent to the new one; without a position there they halt.
        private static void Reorient(RaidForce force, Map map, MapComponent_RaidTerrain terrain, int tick)
        {
            OperationPlan plan = force.Plan;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                IntVec3 flank = IntVec3.Invalid;
                bool searched = false;
                for (int i = 0; i < unit.members.Count; i++)
                {
                    RaidMember m = unit.members[i];
                    // Step 19: a squad's own march to its way in is not a maneuver on the old axis.
                    if (!Present(m) || m.funnelHold || m.marchOrder || m.order != RaidOrder.Move && m.order != RaidOrder.Advance) continue;
                    if (!searched)
                    {
                        searched = true;
                        if (terrain != null && plan.objectiveCell.IsValid)
                            flank = terrain.FindFlankPosition(m.pawn.Position, plan.objectiveCell, plan.sbfCell, force.faction, plan.flankSide);
                    }
                    if (flank.IsValid) RaidDuties.Order(m, RaidOrder.Move, flank, RaidSquadBrain.MoveRadius, tick);
                    else RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.HoldRadius, tick);
                }
            }
        }

        /// <summary>The withdrawal decision: every present member falls back to the rally point and leaves the map.</summary>
        public static void BeginWithdrawal(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            plan.withdrawing = true;
            plan.lastDecisionTick = tick;
            force.RecordDecision("PlatoonBrain: Withdraw", tick);
            if (!plan.rallyPoint.IsValid) InitRallyPoint(force, map);
            AssignTasks(force);
            IssueWithdraw(force, tick);
            // Each squad screens its break from contact.
            RaidOrdnance.OnWithdrawalBegun(force, map, tick);
        }

        private static void IssueWithdraw(RaidForce force, int tick)
        {
            IntVec3 rally = force.Plan.rallyPoint;
            if (!rally.IsValid) return;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                    if (Present(members[i])) RaidDuties.Order(members[i], RaidOrder.Withdraw, rally, WithdrawRadius, tick);
            }
        }

        // ---- Control measures ----

        /// <summary>
        /// The rally point: the standable edge cell nearest the force's centroid on the
        /// closest map edge, reachable from a member; the vanilla exit spot otherwise.
        /// </summary>
        public static void InitRallyPoint(RaidForce force, Map map)
        {
            OperationPlan plan = force.Plan;
            Pawn first = null;
            long sx = 0, sz = 0;
            int n = 0;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                {
                    Pawn p = members[i].pawn;
                    if (p == null || !p.Spawned || p.Map != map) continue;
                    first ??= p;
                    sx += p.Position.x; sz += p.Position.z; n++;
                }
            }
            if (n == 0) return;
            int cx = (int)(sx / n), cz = (int)(sz / n), maxX = map.Size.x - 1, maxZ = map.Size.z - 1;
            int west = cx, east = maxX - cx, south = cz, north = maxZ - cz;
            int nearest = Math.Min(Math.Min(west, east), Math.Min(south, north));
            bool alongZ = nearest == west || nearest == east;
            IntVec3 edge = nearest == west ? new IntVec3(0, 0, cz) : nearest == east ? new IntVec3(maxX, 0, cz)
                : nearest == south ? new IntVec3(cx, 0, 0) : new IntVec3(cx, 0, maxZ);
            int reachChecks = 0;
            for (int k = 0; k <= RallyEdgeSearch * 2 && reachChecks < RallyReachChecks; k++)
            {
                int offset = (k + 1) / 2 * (k % 2 == 0 ? -1 : 1);
                IntVec3 c = alongZ ? new IntVec3(edge.x, 0, edge.z + offset) : new IntVec3(edge.x + offset, 0, edge.z);
                if (!c.InBounds(map) || !c.Standable(map)) continue;
                reachChecks++;
                if (map.reachability.CanReach(first.Position, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
                {
                    plan.rallyPoint = c;
                    return;
                }
            }
            plan.rallyPoint = RCellFinder.TryFindBestExitSpot(first, out IntVec3 spot) ? spot : edge;
        }

        /// <summary>The squads of the force: its squad units, or the top units when it has none.</summary>
        public static List<RaidUnit> Squads(RaidForce force)
        {
            squadBuffer.Clear();
            List<RaidUnit> units = force.Units;
            for (int i = 0; i < units.Count; i++)
                if (units[i].def.echelon == Echelon.Squad) squadBuffer.Add(units[i]);
            if (squadBuffer.Count == 0) squadBuffer.AddRange(force.roots);
            return squadBuffer;
        }

        private static bool HasPresent(RaidUnit unit)
        {
            for (int i = 0; i < unit.members.Count; i++)
                if (Present(unit.members[i])) return true;
            for (int i = 0; i < unit.children.Count; i++)
                if (HasPresent(unit.children[i])) return true;
            return false;
        }

        /// <summary>
        /// Squad tasks from the course of action: the first squad with anyone left is the fire
        /// base, the next flanks (or attacks directly), any third presses or stays in reserve.
        /// A single squad is its own main effort.
        /// </summary>
        public static void AssignTasks(RaidForce force)
        {
            OperationPlan plan = force.Plan;
            List<RaidUnit> squads = Squads(force);
            int index = 0;
            for (int i = 0; i < squads.Count; i++)
            {
                RaidUnit squad = squads[i];
                if (plan.withdrawing) { squad.task = SquadTask.Withdraw; continue; }
                if (!HasPresent(squad)) { squad.task = SquadTask.None; continue; }
                if (squads.Count == 1) { squad.task = SquadTask.MainEffort; continue; }
                if (index == 0) squad.task = SquadTask.Support;
                else if (plan.currentCoa == CoaKind.DirectAttack) squad.task = SquadTask.MainEffort;
                else if (index == 1) squad.task = SquadTask.Flank;
                else squad.task = plan.currentCoa == CoaKind.DualPressure ? SquadTask.MainEffort : SquadTask.Reserve;
                index++;
            }
        }

        /// <summary>Where the force knows the enemy to be: the centroid of its live contacts, else the latest threat cell.</summary>
        public static IntVec3 KnownObjective(RaidForce force, int tick)
        {
            long sx = 0, sz = 0;
            int n = 0, latest = int.MinValue;
            IntVec3 threat = IntVec3.Invalid;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                List<ContactTrack> contacts = unit.Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack track = contacts[i];
                    if (tick - track.lastObservedTick >= UnitSituation.ContactFadeTicks || !track.estimatedCell.IsValid) continue;
                    sx += track.estimatedCell.x; sz += track.estimatedCell.z; n++;
                }
                if (unit.threatCell.IsValid && unit.InContact(tick) && unit.lastContactTick > latest)
                {
                    latest = unit.lastContactTick;
                    threat = unit.threatCell;
                }
            }
            return n > 0 ? new IntVec3((int)(sx / n), 0, (int)(sz / n)) : threat;
        }

        // A present member to measure from: the first squad leader standing, else anyone.
        internal static IntVec3 Anchor(RaidForce force)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
                if (units[u].leader != null && units[u].leader.Spawned && !units[u].leader.Downed) return units[u].leader.Position;
            for (int u = 0; u < units.Count; u++)
                for (int i = 0; i < units[u].members.Count; i++)
                    if (Present(units[u].members[i])) return units[u].members[i].pawn.Position;
            return IntVec3.Invalid;
        }

        internal static float MeanDistance(RaidForce force, IntVec3 target)
        {
            float sum = 0f;
            int n = 0;
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
                for (int i = 0; i < units[u].members.Count; i++)
                {
                    RaidMember m = units[u].members[i];
                    if (!Present(m)) continue;
                    sum += m.pawn.Position.DistanceTo(target);
                    n++;
                }
            return n > 0 ? sum / n : -1f;
        }

        internal static Map FirstMap(RaidForce force)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
                for (int i = 0; i < units[u].members.Count; i++)
                {
                    Pawn p = units[u].members[i].pawn;
                    if (p != null && p.Spawned) return p.Map;
                }
            return null;
        }

        // ---- The 600-tick cycle ----

        public static void Tick(RaidForce force, int tick)
        {
            if (!force.arrived) return;
            OperationPlan plan = force.Plan;
            bool due = (tick + force.id * 97) % PlatoonIntervalTicks == 0;
            // Support fire on its way lands on its tick; nothing to do while none is requested.
            if (force.pendingSupport != null && tick >= force.pendingSupport.deliverTick)
            {
                Map supportMap = FirstMap(force);
                if (supportMap != null) RaidSupportFire.Tick(force, supportMap, tick);
            }
            // The rally point is fixed on arrival, before the force moves far from its edge.
            if (!due && plan.rallyPoint.IsValid) return;
            Map map = FirstMap(force);
            if (map == null) return;
            if (!plan.rallyPoint.IsValid)
            {
                InitRallyPoint(force, map);
                plan.lastProgressTick = tick;
                if (!plan.rallyPoint.IsValid) plan.rallyPoint = map.Center;
            }
            if (due) Run(force, map, tick);
        }

        /// <summary>One platoon decision cycle.</summary>
        public static void Run(RaidForce force, Map map, int tick)
        {
            OperationPlan plan = force.Plan;
            plan.lastDecisionTick = tick;
            if (plan.withdrawing)
            {
                AssignTasks(force);
                IssueWithdraw(force, tick);
                // Smoke screens the break from contact (design 11).
                RaidSupportFire.Review(force, map, tick);
                return;
            }
            IntVec3 objective = KnownObjective(force, tick);
            if (objective.IsValid)
            {
                float ratio = ComputeCombatPower(force, tick, out _, out float enemy);
                if (plan.initialPowerRatio < 0f && enemy > 0f) plan.initialPowerRatio = ratio;
                if (!plan.objectiveCell.IsValid || !plan.objectiveCell.InHorDistOf(objective, ObjectiveShiftDistance))
                {
                    plan.closestApproach = -1f;
                    // A new objective: the assault waits for a new signal.
                    plan.assaultSignaled = false;
                    plan.rflActive = false;
                }
                bool firstPlan = !plan.objectiveCell.IsValid;
                plan.objectiveCell = objective;
                // Progress: closing on the objective, or the observed enemy growing weaker.
                float distance = MeanDistance(force, objective);
                if (distance >= 0f && (plan.closestApproach < 0f || distance < plan.closestApproach - ProgressDistance))
                {
                    if (plan.closestApproach >= 0f) plan.lastProgressTick = tick;
                    plan.closestApproach = distance;
                }
                if (plan.lastEnemyPower > 0f && enemy < plan.lastEnemyPower - ProgressEnemyDrop) plan.lastProgressTick = tick;
                plan.lastEnemyPower = enemy;
                if (firstPlan)
                {
                    plan.lastProgressTick = tick;
                    plan.currentCoa = ratio >= DirectAttackRatio ? CoaKind.DirectAttack
                        : IsMarine(force) && Squads(force).Count >= 3 ? CoaKind.DualPressure
                        : plan.flankSide > 0 ? CoaKind.SingleEnvelopmentRight : CoaKind.SingleEnvelopmentLeft;
                    force.RecordDecision("PlatoonBrain: COA", tick);
                }
                MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
                IntVec3 from = Anchor(force);
                if (terrain != null && from.IsValid)
                {
                    plan.sbfCell = terrain.FindSupportPosition(from, objective, force.faction);
                    plan.assaultPos = terrain.FindFlankPosition(from, objective, plan.sbfCell, force.faction, plan.flankSide);
                }
                AssignTasks(force);
            }
            else
            {
                // Not engaged: the approach is not a stall.
                plan.lastProgressTick = tick;
            }
            // The mission's playbook (N12): a deliberate attack needs nothing more.
            RaidPlaybooks.TickMission(force, map, tick);
            EvaluateWithdrawal(force, map, tick);
            RaidSupportFire.Review(force, map, tick);
        }
    }
}
