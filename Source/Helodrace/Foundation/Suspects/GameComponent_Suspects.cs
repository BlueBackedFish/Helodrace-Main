using System.Collections.Generic;
using Helodrace.Tactical;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.Suspects
{
    public sealed class SuspectRecord : IExposable
    {
        public Pawn Pawn;
        public float Resistance;
        public SuspectStatus Status;
        public int LastOrderTick = -99999;
        /// <summary>What the suspect put down; a false surrender grabs it back if it is still at hand.</summary>
        public Thing Dropped;
        /// <summary>The last person the suspect dealt with; faced while hesitating or surrendered.</summary>
        public Pawn Opponent;

        public bool Committed => Status.State is SuspectState.Complying or SuspectState.Surrendered;

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // Neither is worth a broken reference in the save.
                if (Dropped?.Destroyed == true) Dropped = null;
                if (Opponent?.Destroyed == true) Opponent = null;
            }
            Scribe_References.Look(ref Pawn, "pawn");
            Scribe_References.Look(ref Dropped, "dropped");
            Scribe_References.Look(ref Opponent, "opponent");
            Scribe_Values.Look(ref Resistance, "resistance");
            Scribe_Values.Look(ref LastOrderTick, "lastOrderTick", -99999);
            Scribe_Values.Look(ref Status.State, "state");
            Scribe_Values.Look(ref Status.Pressure, "pressure");
            Scribe_Values.Look(ref Status.TicksInState, "ticksInState");
            Scribe_Values.Look(ref Status.Feigned, "feigned");
        }
    }

    /// <summary>
    /// Runs the designated suspects. Nothing happens while there are none, and a suspect nobody
    /// has confronted is left entirely to its own AI.
    /// </summary>
    public sealed class GameComponent_Suspects : GameComponent
    {
        public const int Interval = 30;
        /// <summary>An order after this long without one startles the suspect again.</summary>
        public const int NewConfrontationTicks = 1800;
        private const float GrabRange = 2.9f;

        private List<SuspectRecord> records = new List<SuspectRecord>();
        private readonly Dictionary<Pawn, SuspectRecord> byPawn = new Dictionary<Pawn, SuspectRecord>();
        private readonly Game game;
        private static GameComponent_Suspects cached;

        public GameComponent_Suspects(Game game) => this.game = game;

        public static GameComponent_Suspects Instance
        {
            get
            {
                Game current = Current.Game;
                if (cached == null || cached.game != current) cached = current?.GetComponent<GameComponent_Suspects>();
                return cached;
            }
        }

        public SuspectRecord RecordOf(Pawn pawn) =>
            pawn != null && byPawn.Count > 0 && byPawn.TryGetValue(pawn, out SuspectRecord record) ? record : null;

        public SuspectRecord Add(Pawn pawn, float? resistance)
        {
            SuspectRecord record = RecordOf(pawn);
            if (record == null)
            {
                FloatRange range = SuspectComplianceDef.Current.resistanceRange;
                record = new SuspectRecord
                {
                    Pawn = pawn,
                    Resistance = Rand.RangeSeeded(range.min, range.max, Gen.HashCombineInt(pawn.thingIDNumber, 0x5355)),
                    Status = new SuspectStatus { State = SuspectState.Unconfronted }
                };
                records.Add(record);
                byPawn[pawn] = record;
                SuspectRegistry.Raise(pawn, SuspectState.None, SuspectState.Unconfronted);
            }
            if (resistance.HasValue) record.Resistance = SuspectCompliance.Clamp01(resistance.Value);
            return record;
        }

        public void Remove(Pawn pawn)
        {
            SuspectRecord record = RecordOf(pawn);
            if (record == null) return;
            records.Remove(record);
            byPawn.Remove(pawn);
            Release(pawn);
            SuspectRegistry.Raise(pawn, record.Status.State, SuspectState.None);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving) records.RemoveAll(r => r.Pawn == null || r.Pawn.Destroyed);
            Scribe_Collections.Look(ref records, "suspects", LookMode.Deep);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            records ??= new List<SuspectRecord>();
            records.RemoveAll(r => r?.Pawn == null);
            byPawn.Clear();
            foreach (SuspectRecord record in records) byPawn[record.Pawn] = record;
        }

        public override void GameComponentTick()
        {
            if (records.Count == 0 || GenTicks.TicksGame % Interval != 0) return;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                // A state listener may clear suspects while this runs.
                if (i >= records.Count) continue;
                SuspectRecord record = records[i];
                if (Finished(record.Pawn)) Remove(record.Pawn);
                else if (record.Pawn.Spawned) Advance(record);
            }
        }

        // In custody the prison takes over; off the map the suspect got away.
        private static bool Finished(Pawn pawn) => pawn.Dead || pawn.Destroyed || pawn.IsPrisoner || pawn.IsSlave
            || pawn.Faction == Faction.OfPlayer || !pawn.SpawnedOrAnyParentSpawned && pawn.IsWorldPawn();

        private void Advance(SuspectRecord record)
        {
            Pawn pawn = record.Pawn;
            SuspectStatus before = record.Status;
            if (TemporaryRestraint.Bound(pawn))
            {
                if (before.State != SuspectState.Restrained) SetState(record, SuspectState.Restrained, 1f);
                return;
            }
            // Untied: still beaten for the moment, but nothing holds them any more.
            if (before.State == SuspectState.Restrained) { SetState(record, SuspectState.Surrendered, 0.5f); before = record.Status; }
            if (pawn.Downed || pawn.InMentalState || !pawn.Awake()) return;

            Pawn commander = FindOpponents(pawn, out bool commanded, out bool aimed, out bool watched, out bool adjacent);
            if (commander != null) record.Opponent = commander;
            if (before.State == SuspectState.Unconfronted && !commanded) return;

            SuspectWeights weights = SuspectComplianceDef.Current.weights;
            SuspectReadings readings = SuspectReader.Read(pawn, commander, aimed, commanded, record.Resistance, record.Committed);
            SuspectAssessment assessment = SuspectCompliance.Assess(readings, weights);
            if (commanded)
            {
                int tick = GenTicks.TicksGame;
                if (before.State == SuspectState.Unconfronted || tick - record.LastOrderTick > NewConfrontationTicks)
                    record.Status = SuspectCompliance.Confront(record.Status, assessment, weights);
                record.LastOrderTick = tick;
            }
            var situation = new SuspectSituation
            {
                Commanded = commanded, Watched = watched, OpponentAdjacent = adjacent, WeaponAimed = aimed,
                Armed = readings.Armed, CanFlee = readings.CanFlee, CanFight = readings.CanFight,
                Resistance = record.Resistance, Ticks = Interval, Roll = Rand.Value, SecondRoll = Rand.Value
            };
            record.Status = SuspectCompliance.Step(record.Status, assessment, situation, weights);
            if (record.Status.State == SuspectState.Refusing && !commanded && !watched && record.Status.Pressure < 0.02f)
                record.Status = new SuspectStatus { State = SuspectState.Unconfronted };
            if (record.Status.State != before.State) Entered(record, before.State);
            if (RecordOf(pawn) == record) Act(record);
        }

        /// <summary>The person giving the order, or else the nearest armed opponent in view.</summary>
        private static Pawn FindOpponents(Pawn suspect, out bool commanded, out bool aimed, out bool watched, out bool adjacent)
        {
            commanded = aimed = watched = adjacent = false;
            SuspectComplianceDef def = SuspectComplianceDef.Current;
            Pawn commander = null, watcher = null;
            float commanderScore = float.MinValue, watcherDistance = float.MaxValue;
            foreach (Pawn pawn in suspect.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn.Downed || !pawn.RaceProps.Humanlike) continue;
                float distance = pawn.Position.DistanceTo(suspect.Position);
                if (distance > def.watchRange) continue;
                bool commanding = distance <= def.commandRange && JobDriver_SuspectCommand.IsCommanding(pawn, suspect);
                if (!commanding && !SuspectReader.IsOpponent(pawn, suspect)) continue;
                if (distance < 1.5f) adjacent = true;
                if (!commanding && !SuspectRegistry.IsArmed(pawn)) continue;
                if (!GenSight.LineOfSight(pawn.Position, suspect.Position, suspect.Map)) continue;
                watched |= SuspectRegistry.IsArmed(pawn);
                if (commanding)
                {
                    // With several voices the suspect listens to the most imposing one.
                    bool pawnAims = pawn.CurJob.count == 1 && SuspectRegistry.IsArmed(pawn);
                    SuspectWeights w = def.weights;
                    SuspectReadings r = SuspectReader.Read(suspect, pawn, pawnAims, true, 0f, false);
                    float score = SuspectCompliance.Assess(r, w).Score;
                    if (score <= commanderScore) continue;
                    commanderScore = score; commander = pawn; aimed = pawnAims; commanded = true;
                }
                else if (distance < watcherDistance) { watcherDistance = distance; watcher = pawn; }
            }
            if (commander == null && watcher != null) aimed = watcher.Drafted || watcher.stances?.curStance is Stance_Busy;
            return commander ?? watcher;
        }

        private static void SetState(SuspectRecord record, SuspectState state, float pressure)
        {
            SuspectState before = record.Status.State;
            record.Status = new SuspectStatus { State = state, Pressure = pressure };
            SuspectRegistry.Raise(record.Pawn, before, state);
        }

        private static void Entered(SuspectRecord record, SuspectState before)
        {
            Pawn pawn = record.Pawn;
            SuspectState state = record.Status.State;
            if (state == SuspectState.Surrendered && SuspectRegistry.IsArmed(pawn)
                && pawn.equipment.TryDropEquipment(pawn.equipment.Primary, out ThingWithComps dropped, pawn.Position))
                record.Dropped = dropped;
            if (state == SuspectState.Attacking) GrabWeapon(record);
            bool broken = before == SuspectState.Surrendered;
            string message = state switch
            {
                SuspectState.Surrendered => "HD_Suspect_Message_Surrendered",
                SuspectState.Fleeing => broken ? "HD_Suspect_Message_BrokeAndFled" : "HD_Suspect_Message_Fleeing",
                SuspectState.Attacking => broken ? "HD_Suspect_Message_FalseSurrender" : "HD_Suspect_Message_Attacking",
                _ => null
            };
            if (state is not (SuspectState.Unconfronted or SuspectState.Restrained))
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, StateLabel(state), 2.5f);
            if (message != null && !pawn.Position.Fogged(pawn.Map))
                Messages.Message(message.Translate(pawn.LabelShortCap), pawn,
                    state == SuspectState.Surrendered ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.ThreatSmall, historical: false);
            SuspectRegistry.Raise(pawn, before, state);
        }

        public static string StateLabel(SuspectState state) => ("HD_Suspect_State_" + state).Translate();

        private static void GrabWeapon(SuspectRecord record)
        {
            Pawn pawn = record.Pawn;
            if (record.Dropped is ThingWithComps weapon && !SuspectRegistry.IsArmed(pawn) && weapon.Spawned && weapon.Map == pawn.Map
                && weapon.Position.InHorDistOf(pawn.Position, GrabRange) && !pawn.Map.reservationManager.IsReserved(weapon))
            {
                weapon.DeSpawn();
                pawn.equipment.AddEquipment(weapon);
            }
            record.Dropped = null;
        }

        private static bool IsHeldJob(JobDef job) => job != null
            && (job == SuspectDefOf.HD_SuspectHesitate || job == SuspectDefOf.HD_SuspectHandsUp || job == SuspectDefOf.HD_SuspectProne);

        /// <summary>Keeps the pawn doing what its state says. Refusing pawns go back to their own AI.</summary>
        private static void Act(SuspectRecord record)
        {
            Pawn pawn = record.Pawn;
            JobDef current = pawn.CurJobDef;
            switch (record.Status.State)
            {
                case SuspectState.Hesitating:
                case SuspectState.Complying:
                    Hold(record, SuspectDefOf.HD_SuspectHesitate);
                    break;
                case SuspectState.Surrendered:
                    // Goes down under heavy pressure and stays down.
                    bool prone = current == SuspectDefOf.HD_SuspectProne
                        || record.Status.Pressure >= SuspectComplianceDef.Current.weights.proneAt;
                    Hold(record, prone ? SuspectDefOf.HD_SuspectProne : SuspectDefOf.HD_SuspectHandsUp);
                    break;
                case SuspectState.Fleeing:
                    if (current == JobDefOf.Goto && pawn.CurJob.exitMapOnArrival) break;
                    if (!RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit)) { Release(pawn); break; }
                    Job flee = JobMaker.MakeJob(JobDefOf.Goto, exit);
                    flee.exitMapOnArrival = true;
                    flee.locomotionUrgency = LocomotionUrgency.Sprint;
                    pawn.jobs.StartJob(flee, JobCondition.InterruptForced);
                    break;
                case SuspectState.Attacking:
                    Attack(record);
                    break;
                default:
                    Release(pawn);
                    break;
            }
        }

        /// <summary>Hands the pawn back to its own AI.</summary>
        private static void Release(Pawn pawn)
        {
            if (IsHeldJob(pawn.CurJobDef)) pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private static void Hold(SuspectRecord record, JobDef def)
        {
            if (record.Pawn.CurJobDef == def) return;
            Pawn opponent = record.Opponent;
            LocalTargetInfo face = opponent != null && opponent.Spawned && opponent.Map == record.Pawn.Map ? opponent : record.Pawn.Position;
            record.Pawn.jobs.StartJob(JobMaker.MakeJob(def, face), JobCondition.InterruptForced);
        }

        private static void Attack(SuspectRecord record)
        {
            Pawn pawn = record.Pawn, target = record.Opponent;
            if (target == null || !target.Spawned || target.Map != pawn.Map || target.Downed) { Release(pawn); return; }
            if (pawn.CurJobDef == JobDefOf.AttackStatic || pawn.CurJobDef == JobDefOf.AttackMelee) return;
            Verb verb = pawn.TryGetAttackVerb(target);
            bool shoot = verb != null && !verb.verbProps.IsMeleeAttack && !target.Position.AdjacentTo8WayOrInside(pawn.Position)
                && verb.CanHitTarget(target);
            if (!shoot && !pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly)) { Release(pawn); return; }
            Job job = JobMaker.MakeJob(shoot ? JobDefOf.AttackStatic : JobDefOf.AttackMelee, target);
            job.expiryInterval = 300;
            job.endIfCantShootTargetFromCurPos = shoot;
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
    }
}
