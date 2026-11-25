using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Helodrace.Tactics;
using Verse;
using Verse.AI.Group;
using Verse.Grammar;

namespace Helodrace.Recon
{
    // Picks the client of a reconnaissance quest: the leader of a Helod faction.
    // Only the Helod factions hire observers, and they act on what is reported.
    // Hostile Helod factions are chosen rarely and permanent enemies never.
    public sealed class QuestNode_HDGetHelodClient : QuestNode
    {
        [NoTranslate] public SlateRef<string> storeAs;
        public SlateRef<float> hostileWeight;

        protected override bool TestRunInt(Slate slate)
        {
            if (!TryFindClient(slate, out Pawn leader)) return false;
            slate.Set(storeAs.GetValue(slate), leader);
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (TryFindClient(slate, out Pawn leader)) slate.Set(storeAs.GetValue(slate), leader);
        }

        bool TryFindClient(Slate slate, out Pawn leader)
        {
            leader = null;
            float hostile = hostileWeight.GetValue(slate);
            var candidates = new List<Faction>();
            foreach (Faction faction in Find.FactionManager.AllFactionsVisible)
            {
                if (faction.IsPlayer || faction.defeated || faction.Hidden || faction.def.permanentEnemy
                    || !Economy.HelodMoneyTrading.IsHelodFaction(faction)) continue;
                Pawn factionLeader = faction.leader;
                if (factionLeader == null || factionLeader.Dead) continue;
                if (faction.HostileTo(Faction.OfPlayer) && hostile <= 0f) continue;
                candidates.Add(faction);
            }
            if (!candidates.TryRandomElementByWeight(f => f.HostileTo(Faction.OfPlayer) ? hostile : 1f, out Faction chosen))
                return false;
            leader = chosen.leader;
            return true;
        }
    }

    // Adds the observation mission to a site quest. Plain reconnaissance must
    // stay undetected for the whole hold. Reconnaissance in force must draw a
    // response, reach the post once and pull back without wrecking the camp.
    // Each quest also says whether the player's aircraft and drones may be used.
    public sealed class QuestNode_HDRecon : QuestNode
    {
        public SlateRef<MapParent> site;
        public SlateRef<bool> inForce;
        public SlateRef<float> holdHours;
        public SlateRef<int> zoneRadius;
        public SlateRef<int> withdrawDistance;
        public SlateRef<FloatRange> postDistance;
        public SlateRef<float> maxCampDamage;
        public SlateRef<float> aircraftAllowedChance;
        public SlateRef<Pawn> client;
        public SlateRef<float> strikeChance;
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
                postDistance = postDistance.GetValue(slate),
                maxCampDamage = maxCampDamage.GetValue(slate),
                aircraftAllowed = Rand.Chance(aircraftAllowedChance.GetValue(slate)),
                clientFaction = client.GetValue(slate)?.Faction,
                strikeChance = strikeChance.GetValue(slate),
                inSignalEnable = QuestGenUtility.HardcodedSignalWithQuestID(inSignalEnable.GetValue(slate)),
                outSignalSuccess = QuestGenUtility.HardcodedSignalWithQuestID(outSignalSuccess.GetValue(slate)),
                outSignalFail = QuestGenUtility.HardcodedSignalWithQuestID(outSignalFail.GetValue(slate)),
                siteDestroyedSignal = QuestGenUtility.HardcodedSignalWithQuestID("site.Destroyed"),
            };
            if (part.holdTicks <= 0) part.holdTicks = 3 * GenDate.TicksPerHour;
            if (part.zoneRadius <= 0) part.zoneRadius = 5;
            if (part.withdrawDistance <= 0) part.withdrawDistance = 25;
            if (part.postDistance.max <= 0f) part.postDistance = new FloatRange(50f, 60f);
            if (part.maxCampDamage <= 0f) part.maxCampDamage = 400f;
            QuestGen.quest.AddPart(part);
            QuestGen.AddQuestDescriptionRules(new List<Rule>
            {
                new Rule_String("aircraftRule", part.AircraftRuleText),
            });
        }
    }

    // The covert detection rules of the reconnaissance quest, shared with other
    // stealth missions (the HIGH contact wiretap). Each scan adds what every
    // observer notices of every intruder; with nothing noticed it decays.
    public static class CovertDetection
    {
        public const float Full = 100f, SightRange = 30f, HearingRange = 10f, SightGain = 30f, HearingGain = 8f, Decay = 2f;

        public static bool IsObserver(Pawn pawn) =>
            !pawn.Downed && pawn.Awake() && (pawn.RaceProps.Humanlike || pawn.RaceProps.IsMechanoid);

        // What an observer at from, seeing sightRange and hearing hearingRange
        // cells, notices of target in one scan: sight scaled by distance, light,
        // cover, movement and size, and the sound of a moving target nearby.
        public static float Gain(Map map, IntVec3 from, float sightRange, float hearingRange, Pawn target, TacticalContactState sight)
        {
            bool moving = target.pather?.MovingNow == true;
            float distance = from.DistanceTo(target.Position);
            float gain = 0f;
            if (distance <= sightRange && TacticalContactSight.CanSee(map, from, target, sight, (int)sightRange))
            {
                float light = 0.2f + 0.8f * System.Math.Clamp(map.glowGrid.GroundGlowAt(target.Position, false, false), 0f, 1f);
                float motion = moving ? 1.5f : 0.6f;
                float size = System.Math.Clamp(target.BodySize, 0.5f, 2f);
                float cover = 1f - 0.8f * CoverUtility.CalculateOverallBlockChance(target, from, map);
                gain += SightGain * (1f - distance / sightRange) * light * cover * motion * size;
            }
            if (moving && distance < hearingRange) gain += HearingGain * (1f - distance / hearingRange);
            return gain;
        }

        public static float PawnGain(Map map, Pawn observer, Pawn target, TacticalContactState sight) =>
            Gain(map, observer.Position, SightRange * observer.health.capacities.GetLevel(PawnCapacityDefOf.Sight),
                HearingRange * observer.health.capacities.GetLevel(PawnCapacityDefOf.Hearing), target, sight);

        public static float Next(float detection, float gain) =>
            gain > 0f ? System.Math.Min(Full, detection + gain) : System.Math.Max(0f, detection - Decay);

        // Sends every hostile lord on the map that is not already attacking
        // after the intruders.
        public static void AlertHostiles(Map map)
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
    }

    public sealed class QuestPart_HDRecon : QuestPartActivable
    {
        const int Interval = 60, ScanEvery = 4, SearchRadius = 10;
        const float Full = CovertDetection.Full;

        public MapParent site;
        public bool inForce, aircraftAllowed;
        public int holdTicks, zoneRadius, withdrawDistance;
        public FloatRange postDistance;
        public float maxCampDamage, strikeChance;
        public Faction clientFaction;
        public string outSignalSuccess, outSignalFail, siteDestroyedSignal;

        IntVec3 zoneCenter = IntVec3.Invalid;
        int heldTicks, lastCheckTick, scanCounter, responseTick = -1;
        float detection;
        bool arrived, visited, finished;

        // Transient sight buffers for the shared tactical line-of-sight test.
        readonly TacticalContactState sight = new TacticalContactState();
        readonly List<Pawn> players = new List<Pawn>(), observers = new List<Pawn>();
        readonly List<FixedWingUav> aircraft = new List<FixedWingUav>();

        Map Map => site?.Map;
        bool Responded => responseTick >= 0;
        bool HoldComplete => heldTicks >= holdTicks;
        public IntVec3 ZoneCenter => zoneCenter;
        public bool Finished => finished;

        public string AircraftRuleText =>
            (aircraftAllowed ? "HD_Recon_AircraftAllowed" : "HD_Recon_AircraftForbidden").Translate().Resolve();

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            lastCheckTick = Find.TickManager.TicksGame;
        }

        IntVec3 CampCenter(Map map)
        {
            IntVec3 camp = map.Center; int count = 0, x = 0, z = 0;
            if (site.Faction != null)
                foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(site.Faction)) { x += pawn.Position.x; z += pawn.Position.z; count++; }
            if (count > 0) camp = new IntVec3(x / count, 0, z / count);
            return camp;
        }

        bool ValidPost(Map map, IntVec3 c)
        {
            int margin = zoneRadius + 3;
            return c.x >= margin && c.z >= margin && c.x < map.Size.x - margin && c.z < map.Size.z - margin
                && c.Standable(map) && !c.Roofed(map)
                && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors));
        }

        // The post lies on the line from the camp toward where the team came in,
        // postDistance from the camp, or short of the entry point if that is closer.
        public IntVec3 FindZoneCenter(Map map, IntVec3 entry)
        {
            IntVec3 camp = CampCenter(map);
            float dx = entry.x - camp.x, dz = entry.z - camp.z;
            float length = (float)System.Math.Sqrt(dx * dx + dz * dz);
            if (length < 1f) { float angle = Rand.Range(0f, 360f) * (float)System.Math.PI / 180f; dx = (float)System.Math.Cos(angle); dz = (float)System.Math.Sin(angle); length = 1f; }
            float distance = System.Math.Min(postDistance.RandomInRange, System.Math.Max(zoneRadius + 4f, length - zoneRadius - 4f));
            var target = new IntVec3((int)System.Math.Round(camp.x + dx / length * distance), 0, (int)System.Math.Round(camp.z + dz / length * distance));
            IntVec3 best = IntVec3.Invalid; float bestScore = float.MaxValue;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(target, SearchRadius, true))
            {
                if (!cell.InBounds(map) || !ValidPost(map, cell)) continue;
                float score = cell.DistanceToSquared(target);
                if (score < bestScore) { best = cell; bestScore = score; }
            }
            if (best.IsValid) return best;
            if (CellFinder.TryFindRandomCell(map, c => ValidPost(map, c) && c.DistanceTo(camp) >= 24f, out IntVec3 cell2)) return cell2;
            if (CellFinder.TryFindRandomCell(map, c => ValidPost(map, c), out cell2)) return cell2;
            return target.InBounds(map) ? target : camp;
        }

        void PlaceZone(Map map, IntVec3 entry)
        {
            zoneCenter = FindZoneCenter(map, entry);
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(zoneCenter, zoneRadius, true))
                if (cell.InBounds(map)) map.fogGrid.Unfog(cell);
            map.GetComponent<MapComponent_HDReconZone>()?.Set(zoneCenter, zoneRadius, site.Faction);
            string text = (inForce ? "HD_Recon_ZoneTextInForce" : "HD_Recon_ZoneText").Translate(HoursText(holdTicks)).Resolve()
                + "\n\n" + AircraftRuleText;
            Find.LetterStack.ReceiveLetter("HD_Recon_ZoneLabel".Translate(), text,
                LetterDefOf.NeutralEvent, new LookTargets(zoneCenter, map), null, quest);
        }

        void GatherPresence(Map map)
        {
            players.Clear();
            aircraft.Clear();
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if (pawn.RaceProps.Humanlike || pawn.IsColonyMech) players.Add(pawn);
            foreach (Thing thing in map.listerThings.AllThings)
                if (thing is FixedWingUav uav && uav.Spawned && uav.OwnerFaction == Faction.OfPlayer) aircraft.Add(uav);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (finished || State != QuestPartState.Enabled || Find.TickManager.TicksGame % Interval != 0) return;
            Map map = Map;
            if (map == null)
            {
                // A drone can open the site's map before the team arrives; wait for it to open again.
                if (arrived) Resolve();
                return;
            }
            int tick = Find.TickManager.TicksGame;
            GatherPresence(map);
            if (!aircraftAllowed && aircraft.Count > 0) { Fail("HD_Recon_FailAircraft", true); return; }
            bool present = players.Count > 0 || aircraftAllowed && aircraft.Count > 0;
            if (!present) { if (arrived) Resolve(); return; }
            if (!zoneCenter.IsValid)
            {
                if (players.Count > 0)
                {
                    int x = 0, z = 0;
                    foreach (Pawn pawn in players) { x += pawn.Position.x; z += pawn.Position.z; }
                    PlaceZone(map, new IntVec3(x / players.Count, 0, z / players.Count));
                }
                else PlaceZone(map, aircraft[0].Position);
                lastCheckTick = tick;
            }
            arrived = true;

            bool fired = false, inside = aircraftAllowed && aircraft.Count > 0;
            foreach (Pawn pawn in players)
            {
                if (pawn.mindState.lastAttackTargetTick > lastCheckTick) fired = true;
                if (!pawn.Downed && InZone(pawn.Position)) inside = true;
            }
            lastCheckTick = tick;
            if (inside) { heldTicks += Interval; visited = true; }

            if (fired)
            {
                if (!inForce) { Fail("HD_Recon_FailFired", true); return; }
                TriggerResponse(map);
            }
            if (!Responded && players.Count > 0 && ++scanCounter % ScanEvery == 0)
            {
                Scan(map);
                if (detection >= Full)
                {
                    if (!inForce) { Fail("HD_Recon_FailDetected", true); return; }
                    TriggerResponse(map);
                }
            }

            if (!inForce) { if (HoldComplete) Succeed(); return; }
            if (CampDamageExceeded) { Fail("HD_Recon_FailCampDamage", false); return; }
            if (Responded && visited && AllWithdrawn()) Succeed();
        }

        void Scan(Map map)
        {
            observers.Clear();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                if (pawn.HostileTo(Faction.OfPlayer) && CovertDetection.IsObserver(pawn)) observers.Add(pawn);
            float gain = 0f;
            foreach (Pawn target in players)
                foreach (Pawn observer in observers)
                    gain += CovertDetection.PawnGain(map, observer, target, sight);
            detection = CovertDetection.Next(detection, gain);
        }

        void TriggerResponse(Map map)
        {
            if (Responded) return;
            responseTick = Find.TickManager.TicksGame;
            AlertEnemies(map);
            Messages.Message((visited ? "HD_Recon_ResponseDrawnVisited" : "HD_Recon_ResponseDrawn").Translate(),
                new LookTargets(zoneCenter, map), MessageTypeDefOf.ThreatBig, false);
        }

        static void AlertEnemies(Map map) => CovertDetection.AlertHostiles(map);

        float CampDamage => Map?.GetComponent<MapComponent_HDReconZone>()?.CampDamage ?? 0f;
        bool CampDamageExceeded => CampDamage > maxCampDamage;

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
            if (inForce && Responded && visited && !CampDamageExceeded) Succeed();
            else Fail("HD_Recon_FailAbandoned", false);
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (!finished && signal.tag == siteDestroyedSignal)
            {
                if (State == QuestPartState.Enabled && arrived) Resolve();
                else Fail("HD_Recon_FailAbandoned", false);
            }
        }

        const int StrikeDelayTicks = 15 * 60;
        const int BombCount = 8;
        const float BombSpacing = 3.5f, BombingClearance = 26f, ShellingClearance = 20f, ShellScatter = 9f;

        // On the strength of the report the client may shell or bomb the camp while
        // the team is still on the map. A strike that would land on the team is not
        // ordered.
        void TryOrderStrike()
        {
            Map map = Map;
            Faction client = clientFaction;
            if (map == null || client == null || client.defeated || client.HostileTo(Faction.OfPlayer)
                || !Rand.Chance(strikeChance)) return;
            IntVec3 target = CampTarget(map);
            float nearest = float.MaxValue;
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                nearest = System.Math.Min(nearest, pawn.Position.DistanceTo(target));
            bool canBomb = nearest >= BombingClearance, canShell = nearest >= ShellingClearance;
            if (!canBomb && !canShell) return;
            bool bombing = canBomb && (!canShell || Rand.Bool);
            HelodCasAircraftKind aircraft = HelodCasSupportUtility.AircraftForFaction(client);
            string text;
            if (bombing)
            {
                // Fly across the line between the camp and the post so the stick
                // runs away from the team rather than toward it.
                IntVec3 away = zoneCenter.IsValid ? zoneCenter - target : IntVec3.North;
                var direction = new System.Numerics.Vector2(-away.z, away.x);
                if (Rand.Bool) direction = -direction;
                map.GetComponent<MapComponent_HelodCasSupport>()?.QueueBombingRun(target, direction,
                    aircraft, BombCount, BombSpacing, StrikeDelayTicks);
                text = "HD_Recon_StrikeBombing".Translate(client.Name, HelodCasSupportUtility.AircraftLabel(aircraft));
            }
            else
            {
                ThingDef shell = DefDatabase<ThingDef>.GetNamedSilentFail(aircraft == HelodCasAircraftKind.A10C
                    ? "HD_155mmShell_M107HE" : "HD_105mmShell_M1HE");
                if (shell == null) return;
                map.GetComponent<MapComponent_HelodMortarSupport>()?.QueueBarrage(target, shell,
                    NearestSettlementTile(client, map.Tile), StrikeDelayTicks, 4, 3, 3 * 60, ShellScatter);
                text = "HD_Recon_StrikeShelling".Translate(client.Name, shell.LabelCap);
            }
            Find.LetterStack.ReceiveLetter("HD_Recon_StrikeLabel".Translate(), text,
                LetterDefOf.NeutralEvent, new LookTargets(target, map), client, quest);
        }

        // The middle of the camp's own structures, or of its people when it has none.
        IntVec3 CampTarget(Map map)
        {
            int count = 0, x = 0, z = 0;
            if (site.Faction != null)
                foreach (Building building in map.listerBuildings.allBuildingsNonColonist)
                    if (building.Faction == site.Faction) { x += building.Position.x; z += building.Position.z; count++; }
            return count > 0 ? new IntVec3(x / count, 0, z / count) : CampCenter(map);
        }

        static PlanetTile NearestSettlementTile(Faction faction, PlanetTile from)
        {
            PlanetTile best = PlanetTile.Invalid;
            float bestDistance = float.MaxValue;
            foreach (Settlement settlement in Find.WorldObjects.Settlements)
            {
                if (settlement.Faction != faction) continue;
                float distance = Find.WorldGrid.ApproxDistanceInTiles(from, settlement.Tile);
                if (distance < bestDistance) { bestDistance = distance; best = settlement.Tile; }
            }
            return best;
        }

        void Succeed()
        {
            finished = true;
            TryOrderStrike();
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
            if (!inForce)
            {
                text.Append("HD_Recon_StatusHold".Translate(HoursText(heldTicks), HoursText(holdTicks)));
                text.AppendLine().Append("HD_Recon_StatusDetection".Translate(((int)detection).ToString()));
            }
            else
            {
                text.Append((Responded ? "HD_Recon_StatusResponded" : "HD_Recon_StatusNoResponse").Translate());
                text.AppendLine().Append((visited ? "HD_Recon_StatusVisited" : "HD_Recon_StatusNotVisited").Translate());
                text.AppendLine().Append("HD_Recon_StatusCampDamage".Translate(((int)CampDamage).ToString(), ((int)maxCampDamage).ToString()));
                if (Responded && visited) text.AppendLine().Append("HD_Recon_StatusWithdraw".Translate(zoneRadius + withdrawDistance));
            }
            text.AppendLine().Append((aircraftAllowed ? "HD_Recon_StatusAircraftAllowed" : "HD_Recon_StatusAircraftForbidden").Translate());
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
            Scribe_Values.Look(ref aircraftAllowed, "aircraftAllowed");
            Scribe_Values.Look(ref holdTicks, "holdTicks");
            Scribe_Values.Look(ref zoneRadius, "zoneRadius");
            Scribe_Values.Look(ref withdrawDistance, "withdrawDistance");
            Scribe_Values.Look(ref postDistance, "postDistance");
            Scribe_Values.Look(ref maxCampDamage, "maxCampDamage");
            Scribe_Values.Look(ref strikeChance, "strikeChance");
            Scribe_References.Look(ref clientFaction, "clientFaction");
            Scribe_Values.Look(ref outSignalSuccess, "outSignalSuccess");
            Scribe_Values.Look(ref outSignalFail, "outSignalFail");
            Scribe_Values.Look(ref siteDestroyedSignal, "siteDestroyedSignal");
            Scribe_Values.Look(ref zoneCenter, "zoneCenter", IntVec3.Invalid);
            Scribe_Values.Look(ref heldTicks, "heldTicks");
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick");
            Scribe_Values.Look(ref scanCounter, "scanCounter");
            Scribe_Values.Look(ref responseTick, "responseTick", -1);
            Scribe_Values.Look(ref detection, "detection");
            Scribe_Values.Look(ref arrived, "arrived");
            Scribe_Values.Look(ref visited, "visited");
            Scribe_Values.Look(ref finished, "finished");
        }
    }

    // Draws the quest's observation zone on the site map and adds up the damage
    // the player does to the camp's structures.
    public sealed class MapComponent_HDReconZone : MapComponent
    {
        IntVec3 center = IntVec3.Invalid;
        int radius;
        Faction campFaction;
        float campDamage;
        List<IntVec3> cells;

        public MapComponent_HDReconZone(Map map) : base(map) { }

        public float CampDamage => campDamage;

        public void Set(IntVec3 zoneCenter, int zoneRadius, Faction camp)
        {
            center = zoneCenter; radius = zoneRadius; campFaction = camp; campDamage = 0f; cells = null;
        }

        public void Clear() { center = IntVec3.Invalid; campFaction = null; cells = null; }

        public void Notify_Damaged(Thing thing, DamageInfo dinfo, float amount)
        {
            if (!center.IsValid || campFaction == null || amount <= 0f || !(thing is Building)
                || thing.Faction != campFaction || dinfo.Instigator?.Faction != Faction.OfPlayer) return;
            campDamage += amount;
        }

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
            Scribe_References.Look(ref campFaction, "campFaction");
            Scribe_Values.Look(ref campDamage, "campDamage");
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    public static class Patch_HDRecon_CampDamage
    {
        public static void Prefix(Thing __instance, out Map __state) => __state = __instance is Building ? __instance.MapHeld : null;

        public static void Postfix(Thing __instance, DamageInfo dinfo, DamageWorker.DamageResult __result, Map __state)
        {
            if (__state == null || __result == null) return;
            __state.GetComponent<MapComponent_HDReconZone>()?.Notify_Damaged(__instance, dinfo, __result.totalDamageDealt);
        }
    }
}
