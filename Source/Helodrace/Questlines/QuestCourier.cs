using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Questlines
{
    /// <summary>
    /// People the Straw Boss sends to the settlement on foot, to set goods down or to collect them. They route around
    /// hostile positions, run from anything that comes near, and are not sent while enemies are about.
    /// </summary>
    internal static class QuestCourier
    {
        private const string CourierKind = "HD_WW_HelodSettler";
        private const int MaxCouriers = 2;
        private const int EntryAttempts = 12;

        /// <summary>
        /// Sends <paramref name="things"/> on foot; by pod only when nobody can walk in. While there are enemies on the map
        /// the goods wait.
        /// </summary>
        internal static void Send(Map map, List<Thing> things)
        {
            if (map == null || things.Count == 0)
            {
                return;
            }

            if (QuestVisitorSafety.ThreatOn(map))
            {
                map.GetComponent<MapComponent_QuestVisitors>().Hold(things);
                Messages.Message("HD_Courier_Waiting".Translate(Contents(things)), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            string contents = Contents(things);
            if (!TryFindDelivery(map, out IntVec3 entry, out IntVec3 spot))
            {
                DropPodUtility.DropThingsNear(DropCellFinder.TradeDropSpot(map), map, things, canRoofPunch: false, forbid: false);
                return;
            }

            List<Pawn> couriers = Spawn(map, entry, System.Math.Min(MaxCouriers, things.Count));
            for (int i = 0; i < things.Count; i++)
            {
                couriers[i % couriers.Count].inventory.innerContainer.TryAdd(things[i], canMergeWithExistingStacks: false);
            }

            LordMaker.MakeNewLord(GameComponent_HighContact.LowFaction, new LordJob_QuestCourier(spot), map, couriers);
            Messages.Message("HD_Courier_Coming".Translate(contents), new LookTargets(couriers), MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>
        /// Sends somebody to take <paramref name="count"/> of <paramref name="goods"/> from the settlement's stores. One of
        /// the signals follows when the collector has left the map, or cannot do it any more.
        /// </summary>
        internal static AcceptanceReport TryCollect(Map map, ThingDef goods, int count, string signalTaken, string signalFailed)
        {
            if (QuestVisitorSafety.ThreatOn(map))
            {
                return "HD_Courier_Threat".Translate().Resolve();
            }

            if (!Available || !TryFindEntry(map, ContractMoney.Payable(map, goods).First().Position, out IntVec3 entry))
            {
                return "HD_Courier_NoRoute".Translate().Resolve();
            }

            List<Pawn> collector = Spawn(map, entry, 1);
            LordMaker.MakeNewLord(GameComponent_HighContact.LowFaction,
                new LordJob_QuestCollector(goods, count, signalTaken, signalFailed), map, collector);
            Messages.Message("HD_Courier_Collecting".Translate(goods.label, count), new LookTargets(collector), MessageTypeDefOf.PositiveEvent);
            return true;
        }

        private static bool Available => GameComponent_HighContact.LowFaction is { defeated: false } faction && !faction.HostileTo(Faction.OfPlayer);

        private static string Contents(List<Thing> things) =>
            string.Join(", ", things.GroupBy(t => t.LabelCapNoCount).Select(g => g.Key + " x" + g.Sum(t => t.stackCount)));

        private static bool TryFindDelivery(Map map, out IntVec3 entry, out IntVec3 spot)
        {
            entry = IntVec3.Invalid;
            spot = DropCellFinder.TradeDropSpot(map);
            if (!Available)
            {
                return false;
            }

            QuestVisitorDanger danger = map.GetComponent<MapComponent_QuestVisitors>().Danger;
            danger.Refresh();
            if (!danger.At(spot) && TryFindEntry(map, spot, out entry))
            {
                return true;
            }

            // The trade spot is walled in or under a gun: somewhere outside the settlement will do.
            for (int i = 0; i < EntryAttempts; i++)
            {
                if (TryFindEdge(map, danger, out IntVec3 edge) && RCellFinder.TryFindRandomSpotJustOutsideColony(edge, map, out spot)
                    && !danger.At(spot) && TryFindEntry(map, spot, out entry))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryFindEdge(Map map, QuestVisitorDanger danger, out IntVec3 edge) => CellFinder.TryFindRandomEdgeCellWith(
            c => c.Standable(map) && !c.Fogged(map) && !danger.At(c) && map.reachability.CanReachColony(c), map, CellFinder.EdgeRoadChance_Neutral, out edge);

        /// <summary>An edge cell with a way to <paramref name="target"/> that keeps clear of every hostile position.</summary>
        private static bool TryFindEntry(Map map, IntVec3 target, out IntVec3 entry)
        {
            QuestVisitorDanger danger = map.GetComponent<MapComponent_QuestVisitors>().Danger;
            danger.Refresh();
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            for (int i = 0; i < EntryAttempts; i++)
            {
                if (!TryFindEdge(map, danger, out entry) || !map.reachability.CanReach(entry, target, PathEndMode.ClosestTouch, walk))
                {
                    continue;
                }

                if (Clear(map, entry, target, danger))
                {
                    return true;
                }
            }

            entry = IntVec3.Invalid;
            return false;
        }

        private static bool Clear(Map map, IntVec3 from, IntVec3 to, QuestVisitorDanger danger)
        {
            using PawnPath path = map.pathFinder.FindPathNow(from, to, TraverseParms.For(TraverseMode.PassDoors), null, PathEndMode.ClosestTouch, danger);
            return path.Found && !path.NodesReversed.Any(danger.At);
        }

        /// <summary>
        /// Where a visitor leaves the map: the nearby spot the game suggests if it is safe, otherwise another edge that keeps
        /// clear of every hostile position. Somebody already in reach of one only has to get to a safe edge.
        /// </summary>
        internal static bool TryFindSafeExit(Pawn pawn, IntVec3 suggested, out IntVec3 exit)
        {
            Map map = pawn.Map;
            QuestVisitorDanger danger = map.GetComponent<MapComponent_QuestVisitors>().Danger;
            danger.Refresh();
            bool exposed = danger.At(pawn.Position);
            exit = suggested;
            if (suggested.IsValid && !danger.At(suggested) && (exposed || Clear(map, pawn.Position, suggested, danger)))
            {
                return true;
            }

            if (!exposed)
            {
                return TryFindEntry(map, pawn.Position, out exit);
            }

            exit = Enumerable.Range(0, EntryAttempts).Select(_ => TryFindEdge(map, danger, out IntVec3 edge) ? edge : IntVec3.Invalid)
                .Where(c => c.IsValid && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                .OrderBy(c => c.DistanceToSquared(pawn.Position)).DefaultIfEmpty(IntVec3.Invalid).First();
            return exit.IsValid;
        }

        private static List<Pawn> Spawn(Map map, IntVec3 entry, int count)
        {
            List<Pawn> pawns = new List<Pawn>();
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(CourierKind);
            for (int i = 0; i < count; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, GameComponent_HighContact.LowFaction,
                    PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true, allowDead: false, allowDowned: false));
                // They carry nothing but the goods.
                pawn.inventory.DestroyAll();
                pawns.Add(pawn);
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
            }

            return pawns;
        }
    }

    /// <summary>What visitors on foot have in common: they open doors, and run for the edge when something hostile comes near.</summary>
    public abstract class LordJob_QuestVisitor : LordJob
    {
        protected const int GiveUpTicks = GenDate.TicksPerDay;

        public override bool AddFleeToil => false;

        public override bool CanOpenAnyDoor(Pawn p) => true;

        /// <summary>Adds the way out and the flight from every toil.</summary>
        protected LordToil AddLeaving(StateGraph graph, LordToil work)
        {
            LordToil leave = new LordToil_QuestLeave(LocomotionUrgency.Walk, canDig: true);
            LordToil flee = new LordToil_QuestLeave(LocomotionUrgency.Sprint, canDig: false, interruptCurrentJob: true);
            graph.AddToil(leave);
            graph.AddToil(flee);
            Transition fleeing = new Transition(work, flee);
            fleeing.AddSource(leave);
            fleeing.AddTrigger(new Trigger_VisitorThreatened());
            fleeing.AddTrigger(new Trigger_PawnHarmed());
            fleeing.AddTrigger(new Trigger_BecamePlayerEnemy());
            fleeing.AddPreAction(new TransitionAction_Custom(() =>
            {
                Map.GetComponent<MapComponent_QuestVisitors>().Danger.Refresh(force: true);
                Messages.Message("HD_Courier_Fleeing".Translate(), new LookTargets(lord.ownedPawns), MessageTypeDefOf.NegativeEvent);
            }));
            graph.AddTransition(fleeing);
            return leave;
        }

        protected static void Drop(Pawn pawn)
        {
            if (pawn.MapHeld != null)
            {
                pawn.inventory.innerContainer.TryDropAll(pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near,
                    (thing, _) => thing.SetForbidden(false, warnOnFail: false));
            }
        }
    }

    /// <summary>Walk to the spot, set the goods down, leave the map. Goods carried off in flight are sent again later.</summary>
    public sealed class LordJob_QuestCourier : LordJob_QuestVisitor
    {
        private IntVec3 spot;

        public LordJob_QuestCourier() { }

        public LordJob_QuestCourier(IntVec3 spot) => this.spot = spot;

        public IntVec3 Spot => spot;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil travel = graph.StartingToil = new LordToil_Travel(spot);
            LordToil leave = AddLeaving(graph, travel);

            // Held up on the way, they leave the goods where they stand.
            Transition arrived = new Transition(travel, leave);
            arrived.AddTrigger(new Trigger_Memo("TravelArrived"));
            arrived.AddTrigger(new Trigger_TicksPassed(GiveUpTicks));
            arrived.AddPreAction(new TransitionAction_Custom(SetDown));
            arrived.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(arrived);
            return graph;
        }

        private void SetDown()
        {
            lord.ownedPawns.ForEach(Drop);
            Messages.Message("HD_Courier_Delivered".Translate(), new TargetInfo(spot, Map), MessageTypeDefOf.PositiveEvent);
        }

        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            if (condition != PawnLostCondition.ExitedMap)
            {
                Drop(p);
            }
            else if (p.inventory.innerContainer.Any)
            {
                Map.GetComponent<MapComponent_QuestVisitors>().Hold(p.inventory.innerContainer.ToList());
            }
        }

        public override void ExposeData() => Scribe_Values.Look(ref spot, "spot");
    }

    /// <summary>Walk to the stores, pocket the goods, leave the map with them.</summary>
    public sealed class LordJob_QuestCollector : LordJob_QuestVisitor
    {
        private ThingDef goods;
        private int count;
        private string signalTaken, signalFailed;
        private bool reported;

        public LordJob_QuestCollector() { }

        public LordJob_QuestCollector(ThingDef goods, int count, string signalTaken, string signalFailed)
        {
            this.goods = goods;
            this.count = count;
            this.signalTaken = signalTaken;
            this.signalFailed = signalFailed;
        }

        private int Carried(Pawn pawn) => pawn.inventory.Count(goods);

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil collect = graph.StartingToil = new LordToil_QuestCollect();
            LordToil leave = AddLeaving(graph, collect);

            Transition done = new Transition(collect, leave);
            done.AddTrigger(new Trigger_Memo(LordToil_QuestCollect.Finished));
            done.AddTrigger(new Trigger_TicksPassed(GiveUpTicks));
            done.AddPreAction(new TransitionAction_Custom(() =>
            {
                // Not enough to be found: what was picked up goes back.
                lord.ownedPawns.Where(p => Carried(p) < count).ToList().ForEach(Drop);
            }));
            done.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(done);
            return graph;
        }

        /// <summary>The next stack to take from, or null.</summary>
        internal Thing Next(Pawn pawn, out int take)
        {
            int left = count - Carried(pawn);
            Thing stack = left <= 0 ? null : ContractMoney.Payable(Map, goods)
                .Where(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Deadly, 10))
                .OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
            take = stack == null ? 0 : System.Math.Min(left, stack.stackCount);
            return stack;
        }

        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            bool taken = condition == PawnLostCondition.ExitedMap && Carried(p) >= count;
            if (condition != PawnLostCondition.ExitedMap)
            {
                Drop(p);
            }
            else
            {
                p.inventory.DestroyAll();
            }

            Report(taken);
        }

        public override void Notify_MapRemoved() => Report(false);

        private void Report(bool taken)
        {
            if (!reported)
            {
                reported = true;
                Find.SignalManager.SendSignal(new Signal(taken ? signalTaken : signalFailed));
            }
        }

        public override void ExposeData()
        {
            Scribe_Defs.Look(ref goods, "goods");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref signalTaken, "signalTaken");
            Scribe_Values.Look(ref signalFailed, "signalFailed");
            Scribe_Values.Look(ref reported, "reported");
        }
    }

    public sealed class LordToil_QuestLeave : LordToil_ExitMap
    {
        public LordToil_QuestLeave(LocomotionUrgency locomotion, bool canDig, bool interruptCurrentJob = false)
            : base(locomotion, canDig, interruptCurrentJob) { }

        public override DutyDef ExitDuty => DefDatabase<DutyDef>.GetNamed("HD_QuestLeave");
    }

    public sealed class JobGiver_QuestLeave : JobGiver_ExitMapBest
    {
        protected override bool TryFindGoodExitDest(Pawn pawn, bool canDig, bool canBash, out IntVec3 spot)
        {
            bool found = base.TryFindGoodExitDest(pawn, canDig, canBash, out spot);
            if (!canDig && QuestCourier.TryFindSafeExit(pawn, found ? spot : IntVec3.Invalid, out IntVec3 safe))
            {
                spot = safe;
                return true;
            }

            return found;
        }
    }

    public sealed class LordToil_QuestCollect : LordToil
    {
        internal const string Finished = "QuestCollectFinished";

        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(DefDatabase<DutyDef>.GetNamed("HD_QuestCollect"));
            }
        }

        public override void LordToilTick()
        {
            if (Find.TickManager.TicksGame % 60 == 0 && lord.ownedPawns.All(p => p.CurJobDef != JobDefOf.TakeCountToInventory
                && ((LordJob_QuestCollector)lord.LordJob).Next(p, out _) == null))
            {
                lord.ReceiveMemo(Finished);
            }
        }
    }

    public sealed class JobGiver_QuestCollect : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            int take = 0;
            Thing stack = (pawn.GetLord()?.LordJob as LordJob_QuestCollector)?.Next(pawn, out take);
            if (stack == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.TakeCountToInventory, stack);
            job.count = take;
            job.locomotionUrgency = LocomotionUrgency.Walk;
            return job;
        }
    }
}
