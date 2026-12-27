using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Foundation
{
    /// <summary>Who leads an ACM raid and the Archotech Counter Measures it brings along, on its <see cref="RaidStrategyDef"/>.</summary>
    public sealed class AcmRaidExtension : DefModExtension
    {
        /// <summary>Leads the raid from behind. Everyone else is a contractor and dies once no leader is left.</summary>
        public PawnKindDef leaderKind;
        /// <summary>Apparel with a <see cref="CompProperties_TargetDenial"/>, worn by every leader; optional.</summary>
        public ThingDef leaderDevice;
        /// <summary>Building with a <see cref="CompProperties_AcmJammer"/> that contractors carry and set up; optional.</summary>
        public ThingDef jammer;
        public int jammers = 2;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (leaderKind == null) yield return "leaderKind must be set";
            if (leaderDevice != null && leaderDevice.GetCompProperties<CompProperties_TargetDenial>() == null) yield return "leaderDevice must have CompProperties_TargetDenial";
            if (jammer != null && jammer.GetCompProperties<CompProperties_AcmJammer>() == null) yield return "jammer must have CompProperties_AcmJammer";
        }
    }

    /// <summary>
    /// A staged raid of contractors under at least one leader. Needing the leader's kind also keeps the raid to the pawn
    /// groups that have it.
    /// </summary>
    public sealed class RaidStrategyWorker_AcmStage : RaidStrategyWorker_WithRequiredPawnKinds
    {
        private AcmRaidExtension Acm => def.GetModExtension<AcmRaidExtension>();

        protected override bool MatchesRequiredPawnKind(PawnKindDef kind) => kind == Acm.leaderKind;

        protected override int MinRequiredPawnsForPoints(float pointsTotal, Faction faction = null) => 1;

        public override void MakeLords(IncidentParms parms, List<Pawn> pawns)
        {
            List<Pawn> leaders = pawns.Where(pawn => pawn.kindDef == Acm.leaderKind).ToList();
            List<Pawn> contractors = pawns.Except(leaders).ToList();
            Equip(leaders, contractors);
            ((Map)parms.target).GetComponent<MapComponent_AcmRaid>().AddCrew(new AcmRaidCrew(leaders, contractors));
            base.MakeLords(parms, pawns);
        }

        protected override LordJob MakeLordJob(IncidentParms parms, Map map, List<Pawn> pawns, int raidSeed)
        {
            IntVec3 stageLoc = RCellFinder.FindSiegePositionFrom(parms.spawnCenter.IsValid ? parms.spawnCenter : pawns[0].PositionHeld,
                map, allowRoofed: true, errorOnFail: false);
            return new LordJob_AcmStage(Acm.leaderKind, stageLoc.IsValid ? stageLoc : pawns[0].PositionHeld, raidSeed);
        }

        private void Equip(List<Pawn> leaders, List<Pawn> contractors)
        {
            AcmRaidExtension acm = Acm;
            if (acm.leaderDevice != null)
            {
                foreach (Pawn pawn in leaders)
                    if (ApparelUtility.HasPartsToWear(pawn, acm.leaderDevice))
                        pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(acm.leaderDevice), dropReplacedApparel: false);
            }
            if (acm.jammer != null)
            {
                foreach (Pawn pawn in contractors.InRandomOrder().Take(acm.jammers))
                    pawn.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(acm.jammer));
            }
        }
    }

    /// <summary>
    /// Everyone gathers first. Then the contractors attack while the leaders stay at the gathering point, and at the end only
    /// the leaders retreat (<see cref="MapComponent_AcmRaid"/> kills the contractors once they are gone).
    /// Also has the carried jammers set up: one where the raid gathers, the others once their carriers come near the colony.
    /// </summary>
    public sealed class LordJob_AcmStage : LordJob
    {
        private const int CheckInterval = 90;
        private const float StageRange = 14f, ColonyRange = 26f;
        private const float AttackEarlyLosses = 0.3f, RetreatLosses = 0.6f;
        private static readonly IntRange StageTicks = new IntRange(5000, 15000), AssaultTicks = new IntRange(26000, 38000);

        private PawnKindDef leaderKind;
        private IntVec3 stageLoc;
        private int raidSeed;
        private bool stageJammed;

        public LordJob_AcmStage() { }

        public LordJob_AcmStage(PawnKindDef leaderKind, IntVec3 stageLoc, int raidSeed)
        {
            this.leaderKind = leaderKind;
            this.stageLoc = stageLoc;
            this.raidSeed = raidSeed;
        }

        public override bool GuiltyOnDowned => true;

        /// <summary>The contractors never flee; the leaders retreat by the graph.</summary>
        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            Faction faction = lord.faction;
            string raiders = faction.def.pawnsPlural.CapitalizeFirst();
            var graph = new StateGraph();
            var stage = new LordToil_Stage(stageLoc);
            var assault = new LordToil_AcmAssault(leaderKind, stageLoc, false);
            var retreat = new LordToil_AcmAssault(leaderKind, stageLoc, true);
            graph.StartingToil = stage;
            graph.AddToil(assault);
            graph.AddToil(retreat);

            var attack = new Transition(stage, assault);
            attack.AddTrigger(new Trigger_TicksPassed(Rand.RangeSeeded(StageTicks.min, StageTicks.max, raidSeed)));
            attack.AddTrigger(new Trigger_FractionPawnsLost(AttackEarlyLosses));
            attack.AddPreAction(new TransitionAction_Message("MessageRaidersBeginningAssault".Translate(raiders, faction.Name), MessageTypeDefOf.ThreatBig));
            attack.AddPostAction(new TransitionAction_WakeAll());
            graph.AddTransition(attack);

            var giveUp = new Transition(assault, retreat);
            var timeUp = new Trigger_TicksPassed(Rand.RangeSeeded(AssaultTicks.min, AssaultTicks.max, raidSeed));
            timeUp.WithFilter(new TriggerFilter_MapExitable());
            var losses = new Trigger_FractionPawnsLost(RetreatLosses);
            losses.WithFilter(new TriggerFilter_MapExitable());
            giveUp.AddTrigger(timeUp);
            giveUp.AddTrigger(losses);
            giveUp.AddPreAction(new TransitionAction_Message("HD_AcmRaid_LeadersRetreat".Translate(faction.Name), MessageTypeDefOf.NeutralEvent));
            graph.AddTransition(giveUp);

            var peace = new Transition(stage, retreat);
            peace.AddSource(assault);
            peace.AddTrigger(new Trigger_BecameNonHostileToPlayer());
            graph.AddTransition(peace);
            return graph;
        }

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (GenTicks.TicksGame % CheckInterval == 0) SetUpJammers();
        }

        private void SetUpJammers()
        {
            LordToil toil = lord.CurLordToil;
            bool staging = toil is LordToil_Stage;
            if (staging ? stageJammed : !(toil is LordToil_AssaultColony)) return;
            JobDef jobDef = DefDatabase<JobDef>.GetNamed("HD_SetUpAcmJammer");
            List<Pawn> pawns = lord.ownedPawns;
            if (staging && pawns.Any(pawn => pawn.CurJobDef == jobDef)) return;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!pawn.Spawned || pawn.Downed || pawn.InMentalState || !pawn.Awake() || pawn.CurJobDef == jobDef) continue;
                Thing jammer = CompAcmJammer.CarriedBy(pawn);
                if (jammer == null || !(staging ? pawn.Position.InHorDistOf(toil.FlagLoc, StageRange) : NearColony(pawn))) continue;
                if (!CellFinder.TryFindRandomCellNear(pawn.Position, pawn.Map, 3, cell => CompAcmJammer.CanStandOn(jammer.def, cell, pawn.Map)
                    && pawn.CanReserveAndReach(cell, PathEndMode.Touch, Danger.Deadly), out IntVec3 spot)) continue;
                pawn.jobs.StartJob(JobMaker.MakeJob(jobDef, spot), JobCondition.InterruptForced);
                if (staging) return;
            }
        }

        private static bool NearColony(Pawn pawn)
        {
            foreach (Building building in pawn.Map.listerBuildings.allBuildingsColonist)
                if (building.Position.InHorDistOf(pawn.Position, ColonyRange)) return true;
            foreach (Pawn colonist in pawn.Map.mapPawns.FreeColonistsSpawned)
                if (colonist.Position.InHorDistOf(pawn.Position, ColonyRange)) return true;
            return false;
        }

        internal void JammerSetUp()
        {
            if (lord.CurLordToil is LordToil_Stage) stageJammed = true;
        }

        public override void ExposeData()
        {
            Scribe_Defs.Look(ref leaderKind, "leaderKind");
            Scribe_Values.Look(ref stageLoc, "stageLoc");
            Scribe_Values.Look(ref raidSeed, "raidSeed");
            Scribe_Values.Look(ref stageJammed, "stageJammed");
        }
    }

    /// <summary>The contractors attack; the leaders hold a point behind them or, retreating, leave the map.</summary>
    public sealed class LordToil_AcmAssault : LordToil_AssaultColony
    {
        private const float HoldRadius = 28f;

        private readonly PawnKindDef leaderKind;
        private readonly IntVec3 holdLoc;
        private readonly bool retreating;

        public LordToil_AcmAssault(PawnKindDef leaderKind, IntVec3 holdLoc, bool retreating)
        {
            this.leaderKind = leaderKind;
            this.holdLoc = holdLoc;
            this.retreating = retreating;
        }

        public override IntVec3 FlagLoc => holdLoc;

        public override void UpdateAllDuties()
        {
            DutyDef leaderDuty = retreating ? DutyDefOf.ExitMapBest : DutyDefOf.Defend;
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn pawn = lord.ownedPawns[i];
                bool leader = pawn.kindDef == leaderKind;
                DutyDef wanted = leader ? leaderDuty : DutyDefOf.AssaultColony;
                if (pawn.mindState == null || pawn.mindState.duty?.def == wanted) continue;
                PawnDuty duty = leader && !retreating ? new PawnDuty(wanted, holdLoc) { radius = HoldRadius } : new PawnDuty(wanted);
                if (leader && retreating) duty.locomotion = LocomotionUrgency.Jog;
                pawn.mindState.duty = duty;
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }
    }

    /// <summary>Puts the carried jammer down on target A, which starts it.</summary>
    public sealed class JobDriver_SetUpAcmJammer : JobDriver
    {
        private const int WorkTicks = 240;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => CompAcmJammer.CarriedBy(pawn) == null);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(WorkTicks, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Thing jammer = CompAcmJammer.CarriedBy(pawn);
                if (!CompAcmJammer.CanStandOn(jammer.def, TargetLocA, Map))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                pawn.inventory.innerContainer.Remove(jammer);
                jammer.SetFactionDirect(pawn.Faction);
                GenSpawn.Spawn(jammer, TargetLocA, Map);
                (pawn.GetLord()?.LordJob as LordJob_AcmStage)?.JammerSetUp();
            });
        }
    }
}
