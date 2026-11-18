using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Helodrace.Tactics;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Recon
{
    // Adds the observation mission to a site quest. Plain reconnaissance must
    // stay undetected for the whole hold; reconnaissance in force must draw a
    // response, observe for a minimum time and withdraw within a loss limit.
    public sealed class QuestNode_HDRecon : QuestNode
    {
        public SlateRef<MapParent> site;
        public SlateRef<bool> inForce;
        public SlateRef<float> holdHours;
        public SlateRef<int> zoneRadius;
        public SlateRef<int> withdrawDistance;
        public SlateRef<int> maxCasualties;
        public SlateRef<float> maxInjury;
        [NoTranslate] public SlateRef<string> inSignalEnable;
        [NoTranslate] public SlateRef<string> outSignalSuccess;
        [NoTranslate] public SlateRef<string> outSignalFail;

        // The site is only generated in the real run, so the test run cannot check it.
        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_HDRecon
            {
                site = site.GetValue(slate),
                inForce = inForce.GetValue(slate),
                holdTicks = (int)(holdHours.GetValue(slate) * GenDate.TicksPerHour),
                zoneRadius = zoneRadius.GetValue(slate),
                withdrawDistance = withdrawDistance.GetValue(slate),
                maxCasualties = maxCasualties.GetValue(slate),
                maxInjury = maxInjury.GetValue(slate),
                inSignalEnable = QuestGenUtility.HardcodedSignalWithQuestID(inSignalEnable.GetValue(slate)),
                outSignalSuccess = QuestGenUtility.HardcodedSignalWithQuestID(outSignalSuccess.GetValue(slate)),
                outSignalFail = QuestGenUtility.HardcodedSignalWithQuestID(outSignalFail.GetValue(slate)),
                siteDestroyedSignal = QuestGenUtility.HardcodedSignalWithQuestID("site.Destroyed"),
            };
            if (part.holdTicks <= 0) part.holdTicks = (part.inForce ? 1 : 3) * GenDate.TicksPerHour;
            if (part.zoneRadius <= 0) part.zoneRadius = 5;
            if (part.withdrawDistance <= 0) part.withdrawDistance = 25;
            QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_HDRecon : QuestPartActivable
    {
        const int Interval = 60, ScanEvery = 4;
        const float Full = 100f, SightRange = 30f, HearingRange = 10f, SightGain = 30f, HearingGain = 8f, Decay = 2f;

        public MapParent site;
        public bool inForce;
        public int holdTicks, zoneRadius, withdrawDistance, maxCasualties;
        public float maxInjury;
        public string outSignalSuccess, outSignalFail, siteDestroyedSignal;

        IntVec3 zoneCenter = IntVec3.Invalid;
        int heldTicks, lastCheckTick, scanCounter, responseTick = -1;
        float detection;
        bool finished;
        Dictionary<Pawn, float> injuryBaseline = new Dictionary<Pawn, float>();
        HashSet<Pawn> casualties = new HashSet<Pawn>();
        List<Pawn> baselineKeys; List<float> baselineValues;

        // Transient sight buffers for the shared tactical line-of-sight test.
        readonly TacticalContactState sight = new TacticalContactState();
        readonly List<Pawn> players = new List<Pawn>(), observers = new List<Pawn>();

        Map Map => site?.Map;
        bool Responded => responseTick >= 0;
        bool HoldComplete => heldTicks >= holdTicks;

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = Map;
            if (map == null) return;
            zoneCenter = FindZoneCenter(map);
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(zoneCenter, zoneRadius, true))
                if (cell.InBounds(map)) map.fogGrid.Unfog(cell);
            map.GetComponent<MapComponent_HDReconZone>()?.Set(zoneCenter, zoneRadius);
            lastCheckTick = Find.TickManager.TicksGame;
            Find.LetterStack.ReceiveLetter("HD_Recon_ZoneLabel".Translate(),
                (inForce ? "HD_Recon_ZoneTextInForce" : "HD_Recon_ZoneText").Translate(HoursText(holdTicks)),
                LetterDefOf.NeutralEvent, new LookTargets(zoneCenter, map), null, quest);
        }

        IntVec3 FindZoneCenter(Map map)
        {
            IntVec3 camp = map.Center; int count = 0, x = 0, z = 0;
            if (site.Faction != null)
                foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(site.Faction)) { x += pawn.Position.x; z += pawn.Position.z; count++; }
            if (count > 0) camp = new IntVec3(x / count, 0, z / count);
            int margin = zoneRadius + 3;
            bool Valid(IntVec3 c, float min, float max)
            {
                if (c.x < margin || c.z < margin || c.x >= map.Size.x - margin || c.z >= map.Size.z - margin) return false;
                float distance = c.DistanceTo(camp);
                return distance >= min && distance <= max && c.Standable(map) && !c.Roofed(map)
                    && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors));
            }
            if (CellFinder.TryFindRandomCell(map, c => Valid(c, 36f, 44f), out IntVec3 cell)) return cell;
            if (CellFinder.TryFindRandomCell(map, c => Valid(c, 24f, 70f), out cell)) return cell;
            if (CellFinder.TryFindRandomCell(map, c => Valid(c, 0f, 999f), out cell)) return cell;
            return camp;
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (finished || State != QuestPartState.Enabled || Find.TickManager.TicksGame % Interval != 0) return;
            Map map = Map;
            if (map == null) { Resolve(); return; }
            int tick = Find.TickManager.TicksGame;
            players.Clear();
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if (pawn.RaceProps.Humanlike || pawn.IsColonyMech) players.Add(pawn);
            if (players.Count == 0) { Resolve(); return; }

            bool fired = false, inside = false;
            foreach (Pawn pawn in players)
            {
                if (pawn.mindState.lastAttackTargetTick > lastCheckTick) fired = true;
                if (!pawn.Downed && InZone(pawn.Position)) inside = true;
                if (inForce && !injuryBaseline.ContainsKey(pawn)) injuryBaseline[pawn] = InjurySum(pawn);
            }
            lastCheckTick = tick;
            if (inside) heldTicks += Interval;

            if (fired)
            {
                if (!inForce) { Fail("HD_Recon_FailFired", true); return; }
                TriggerResponse(map);
            }
            if (!Responded && ++scanCounter % ScanEvery == 0)
            {
                Scan(map);
                if (detection >= Full)
                {
                    if (!inForce) { Fail("HD_Recon_FailDetected", true); return; }
                    TriggerResponse(map);
                }
            }

            if (!inForce) { if (HoldComplete) Succeed(); return; }
            if (LossesExceeded()) { Fail("HD_Recon_FailLosses", false); return; }
            if (Responded && HoldComplete && AllWithdrawn()) Succeed();
        }

        void Scan(Map map)
        {
            observers.Clear();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                if (!pawn.Downed && pawn.Awake() && pawn.HostileTo(Faction.OfPlayer)
                    && (pawn.RaceProps.Humanlike || pawn.RaceProps.IsMechanoid)) observers.Add(pawn);
            float gain = 0f;
            foreach (Pawn target in players)
            {
                bool moving = target.pather?.MovingNow == true;
                float light = 0.2f + 0.8f * System.Math.Clamp(map.glowGrid.GroundGlowAt(target.Position, false, false), 0f, 1f);
                float motion = moving ? 1.5f : 0.6f;
                float size = System.Math.Clamp(target.BodySize, 0.5f, 2f);
                foreach (Pawn observer in observers)
                {
                    float distance = observer.Position.DistanceTo(target.Position);
                    float range = SightRange * observer.health.capacities.GetLevel(PawnCapacityDefOf.Sight);
                    if (distance <= range && TacticalContactSight.CanSee(map, observer.Position, target, sight, (int)range))
                    {
                        float cover = 1f - 0.8f * CoverUtility.CalculateOverallBlockChance(target, observer.Position, map);
                        gain += SightGain * (1f - distance / range) * light * cover * motion * size;
                    }
                    float hearing = HearingRange * observer.health.capacities.GetLevel(PawnCapacityDefOf.Hearing);
                    if (moving && distance < hearing) gain += HearingGain * (1f - distance / hearing);
                }
            }
            detection = gain > 0f ? System.Math.Min(Full, detection + gain) : System.Math.Max(0f, detection - Decay);
        }

        void TriggerResponse(Map map)
        {
            if (Responded) return;
            responseTick = Find.TickManager.TicksGame;
            AlertEnemies(map);
            Messages.Message("HD_Recon_ResponseDrawn".Translate(HoursText(System.Math.Max(0, holdTicks - heldTicks))),
                new LookTargets(zoneCenter, map), MessageTypeDefOf.ThreatBig, false);
        }

        void AlertEnemies(Map map)
        {
            foreach (Lord lord in new List<Lord>(map.lordManager.lords))
            {
                if (lord.faction == null || !lord.faction.HostileTo(Faction.OfPlayer) || lord.LordJob is LordJob_AssaultColony) continue;
                var pawns = new List<Pawn>(lord.ownedPawns);
                map.lordManager.RemoveLord(lord);
                if (pawns.Count > 0)
                    LordMaker.MakeNewLord(lord.faction, new LordJob_AssaultColony(lord.faction, true, false, false, false, true, false, false), map, pawns);
            }
        }

        static float InjurySum(Pawn pawn)
        {
            float sum = 0f;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs) if (hediff is Hediff_Injury) sum += hediff.Severity;
            return sum;
        }

        float InjuryTaken()
        {
            float taken = 0f;
            foreach (KeyValuePair<Pawn, float> entry in injuryBaseline)
                if (entry.Key != null && !entry.Key.Dead) taken += System.Math.Max(0f, InjurySum(entry.Key) - entry.Value);
            return taken;
        }

        bool LossesExceeded()
        {
            foreach (Pawn pawn in injuryBaseline.Keys) if (pawn != null && (pawn.Dead || pawn.Downed)) casualties.Add(pawn);
            return casualties.Count > maxCasualties || InjuryTaken() > maxInjury;
        }

        bool InZone(IntVec3 cell) => zoneCenter.IsValid && cell.DistanceToSquared(zoneCenter) <= zoneRadius * zoneRadius;

        bool AllWithdrawn()
        {
            float limit = zoneRadius + withdrawDistance;
            foreach (Pawn pawn in players) if (pawn.Position.DistanceToSquared(zoneCenter) < limit * limit) return false;
            return true;
        }

        // The team left the map or the site disappeared with the mission open.
        void Resolve()
        {
            if (finished) return;
            if (inForce && Responded && HoldComplete && !LossesExceeded()) Succeed();
            else Fail("HD_Recon_FailAbandoned", false);
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (!finished && signal.tag == siteDestroyedSignal)
            {
                if (State == QuestPartState.Enabled) Resolve();
                else Fail("HD_Recon_FailAbandoned", false);
            }
        }

        public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            if (inForce && injuryBaseline.ContainsKey(pawn)) casualties.Add(pawn);
        }

        void Succeed()
        {
            finished = true;
            ClearZone();
            Find.SignalManager.SendSignal(new Signal(outSignalSuccess));
            Complete();
        }

        void Fail(string reasonKey, bool alert)
        {
            finished = true;
            Map map = Map;
            if (alert && map != null) AlertEnemies(map);
            ClearZone();
            Find.LetterStack.ReceiveLetter("HD_Recon_FailLabel".Translate(quest.name), reasonKey.Translate(),
                LetterDefOf.NegativeEvent, map != null && zoneCenter.IsValid ? new LookTargets(zoneCenter, map) : LookTargets.Invalid, null, quest);
            Find.SignalManager.SendSignal(new Signal(outSignalFail));
            Complete();
        }

        void ClearZone() => Map?.GetComponent<MapComponent_HDReconZone>()?.Clear();

        public override void Cleanup()
        {
            base.Cleanup();
            ClearZone();
        }

        static string HoursText(int ticks) => (ticks / (float)GenDate.TicksPerHour).ToString("0.#");

        string Status()
        {
            var text = new StringBuilder();
            text.Append("HD_Recon_StatusHold".Translate(HoursText(heldTicks), HoursText(holdTicks)));
            if (!inForce) text.AppendLine().Append("HD_Recon_StatusDetection".Translate(((int)detection).ToString()));
            else
            {
                text.AppendLine().Append((Responded ? "HD_Recon_StatusResponded" : "HD_Recon_StatusNoResponse").Translate());
                text.AppendLine().Append("HD_Recon_StatusLosses".Translate(casualties.Count, maxCasualties,
                    ((int)InjuryTaken()).ToString(), ((int)maxInjury).ToString()));
                if (Responded && HoldComplete) text.AppendLine().Append("HD_Recon_StatusWithdraw".Translate(zoneRadius + withdrawDistance));
            }
            return text.ToString();
        }

        public override string AlertLabel => (inForce ? "HD_Recon_AlertLabelInForce" : "HD_Recon_AlertLabel").Translate();
        public override string AlertExplanation => Status();
        public override AlertReport AlertReport =>
            State == QuestPartState.Enabled && !finished && Map != null && zoneCenter.IsValid
                ? AlertReport.CulpritIs(new GlobalTargetInfo(zoneCenter, Map)) : AlertReport.Inactive;

        public override string ExtraInspectString(ISelectable target)
        {
            if (State != QuestPartState.Enabled || finished || !(target is Pawn pawn) || pawn.Map == null
                || pawn.Map != Map || pawn.Faction != Faction.OfPlayer) return null;
            return Status();
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets) yield return target;
                if (site != null) yield return site;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
            Scribe_Values.Look(ref inForce, "inForce");
            Scribe_Values.Look(ref holdTicks, "holdTicks");
            Scribe_Values.Look(ref zoneRadius, "zoneRadius");
            Scribe_Values.Look(ref withdrawDistance, "withdrawDistance");
            Scribe_Values.Look(ref maxCasualties, "maxCasualties");
            Scribe_Values.Look(ref maxInjury, "maxInjury");
            Scribe_Values.Look(ref outSignalSuccess, "outSignalSuccess");
            Scribe_Values.Look(ref outSignalFail, "outSignalFail");
            Scribe_Values.Look(ref siteDestroyedSignal, "siteDestroyedSignal");
            Scribe_Values.Look(ref zoneCenter, "zoneCenter", IntVec3.Invalid);
            Scribe_Values.Look(ref heldTicks, "heldTicks");
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick");
            Scribe_Values.Look(ref scanCounter, "scanCounter");
            Scribe_Values.Look(ref responseTick, "responseTick", -1);
            Scribe_Values.Look(ref detection, "detection");
            Scribe_Values.Look(ref finished, "finished");
            Scribe_Collections.Look(ref injuryBaseline, "injuryBaseline", LookMode.Reference, LookMode.Value, ref baselineKeys, ref baselineValues);
            Scribe_Collections.Look(ref casualties, "casualties", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                injuryBaseline ??= new Dictionary<Pawn, float>();
                injuryBaseline.RemoveAll(entry => entry.Key == null);
                casualties ??= new HashSet<Pawn>();
                casualties.RemoveWhere(pawn => pawn == null);
            }
        }
    }

    // Draws the quest's observation zone on the site map.
    public sealed class MapComponent_HDReconZone : MapComponent
    {
        IntVec3 center = IntVec3.Invalid;
        int radius;
        List<IntVec3> cells;

        public MapComponent_HDReconZone(Map map) : base(map) { }

        public void Set(IntVec3 zoneCenter, int zoneRadius) { center = zoneCenter; radius = zoneRadius; cells = null; }
        public void Clear() { center = IntVec3.Invalid; cells = null; }

        public override void MapComponentUpdate()
        {
            if (!center.IsValid || Find.CurrentMap != map) return;
            if (cells == null)
            {
                cells = new List<IntVec3>();
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true)) if (cell.InBounds(map)) cells.Add(cell);
            }
            GenDraw.DrawFieldEdges(cells, 2900);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref center, "center", IntVec3.Invalid);
            Scribe_Values.Look(ref radius, "radius");
        }
    }
}
