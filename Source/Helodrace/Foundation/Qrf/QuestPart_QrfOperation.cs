using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Foundation.Letterbox;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Foundation.Qrf
{
    public enum QrfPhase
    {
        /// <summary>Accepted; the aircraft waits for the team.</summary>
        Boarding,
        Engaged,
        /// <summary>The attackers are beaten and the outcome stands; the team may tidy up before it flies home.</summary>
        Secured,
        Finished
    }

    /// <summary>
    /// Runs the operation from boarding to the flight home. The time limit for boarding counts from the enable tick, which
    /// the focus map moves when another engagement holds everything up.
    /// </summary>
    public sealed class QuestPart_QrfOperation : QuestPartActivable, IFocusMapListener
    {
        private const int CheckInterval = 60;
        private const int ReinforcementTicks = 3600;
        private const int EarliestReinforcementTicks = 900;

        public MapParent homeParent;
        public Faction client;
        public Faction attacker;
        public SitePartDef sitePart;
        public float points;
        public int maxTeam = 8;
        public int deployTicks = 7200;
        public IntRange tileDistance;
        public int defenderCount = 3;
        public float reinforcementShare;
        public int notSentGoodwill;
        public int withdrawnGoodwill;
        public string outSignalHeld;
        public string outSignalFailed;
        public string outSignalCancelled;

        private QrfPhase phase;
        private Site site;
        private List<Pawn> team = new List<Pawn>();
        private List<Pawn> detachment = new List<Pawn>();
        private IntVec3 landingZone = IntVec3.Invalid;
        private IntVec3 position = IntVec3.Invalid;
        private IntVec3 attackFrom = IntVec3.Invalid;
        private int landedTick = -1;
        private int firstWave;
        private bool reinforced;
        private bool detachmentLost;
        private bool teamMissing;
        private bool departing;

        public QrfPhase Phase => phase;
        public IReadOnlyList<Pawn> Team => team;
        public IReadOnlyList<Pawn> Detachment => detachment;
        public Map Map => site is { HasMap: true } ? site.Map : null;
        public IntVec3 LandingZone => landingZone;
        public int BoardingTicksLeft => Math.Max(0, enableTick + deployTicks - Find.TickManager.TicksGame);
        public Map HomeMap => homeParent is { HasMap: true } ? homeParent.Map : Find.AnyPlayerHomeMap;

        /// <summary>The operation that is offered as running: accepted and not over.</summary>
        public static QuestPart_QrfOperation Current
        {
            get
            {
                foreach (Quest quest in Find.QuestManager.QuestsListForReading)
                {
                    if (quest.State != QuestState.Ongoing)
                    {
                        continue;
                    }

                    foreach (QuestPart part in quest.PartsListForReading)
                    {
                        if (part is QuestPart_QrfOperation { State: QuestPartState.Enabled } operation && operation.phase != QrfPhase.Finished)
                        {
                            return operation;
                        }
                    }
                }

                return null;
            }
        }

        public override string DescriptionPart => State != QuestPartState.Enabled ? null : phase switch
        {
            QrfPhase.Boarding => "HD_Qrf_StatusBoarding".Translate(FocusTime.ToText(BoardingTicksLeft)),
            QrfPhase.Engaged => "HD_Qrf_StatusEngaged".Translate(),
            QrfPhase.Secured => "HD_Qrf_StatusSecured".Translate(),
            _ => null
        };

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (Map != null)
                {
                    yield return new GlobalTargetInfo(landingZone, Map);
                }
            }
        }

        // ---- Boarding ----------------------------------------------------------------------------------------

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            OpenTeamDialog();
        }

        public void OpenTeamDialog()
        {
            if (phase == QrfPhase.Boarding && !departing && !FocusMap.Active && HomeMap != null && !Find.WindowStack.IsOpen<Dialog_QrfTeam>())
            {
                Find.WindowStack.Add(new Dialog_QrfTeam(this, HomeMap));
            }
        }

        /// <summary>Sends the team off: the flight scene first, then the map is generated behind the loading screen.</summary>
        public bool TryDeploy(IEnumerable<Pawn> chosen)
        {
            List<Pawn> boarding = chosen.Where(QrfTeam.CanBoard).Distinct().Take(maxTeam).ToList();
            if (phase != QrfPhase.Boarding || State != QuestPartState.Enabled || departing || boarding.Count == 0 || FocusMap.Active)
            {
                return false;
            }

            if (HomeMap == null || !HighContactSiteLayout.TryFindOpenSiteTile(HomeMap.Tile, tileDistance, out PlanetTile tile))
            {
                Finish(QrfOutcome.Cancelled);
                return false;
            }

            departing = true;
            QrfEvents.RaiseDeparting(quest, boarding);
            LetterboxScenes.Open(new LetterboxRequest(LetterboxSceneDefOf.HD_Letterbox_Helicopter)
            {
                PauseGame = true,
                OnFinished = _ => QueueLanding(boarding, tile)
            }.Cast("passenger", boarding));
            return true;
        }

        private void QueueLanding(List<Pawn> boarding, PlanetTile tile)
        {
            // The scene also closes when the player leaves the game.
            if (Verse.Current.ProgramState != ProgramState.Playing || !Find.QuestManager.QuestsListForReading.Contains(quest)
                || quest.State != QuestState.Ongoing || phase != QrfPhase.Boarding)
            {
                departing = false;
                return;
            }

            LongEventHandler.QueueLongEvent(() => Land(boarding, tile), "GeneratingMapForNewEncounter", false, e =>
            {
                Log.Error("[Helodrace] QRF operation could not be set up: " + e);
                departing = false;
                Finish(QrfOutcome.Cancelled);
            });
        }

        private void Land(List<Pawn> boarding, PlanetTile tile)
        {
            site = SiteMaker.MakeSite(sitePart, tile, null, false, 0f);
            Find.WorldObjects.Add(site);
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(tile, site.PreferredMapSize, null);
            float angle = Rand.Range(0f, MathF.PI * 2f);
            position = QrfBattlefield.BuildPosition(map);
            attackFrom = QrfBattlefield.Approach(map, position, angle, 60, 80);
            landingZone = QrfBattlefield.Approach(map, position, angle + MathF.PI, 20, 30);
            map.GetComponent<MapComponent_QrfLandingZone>().Set(landingZone);
            detachment = QrfBattlefield.SpawnDefenders(map, client, position, defenderCount);

            boarding.RemoveAll(p => !QrfTeam.CanBoard(p));
            team = boarding;
            foreach (Pawn pawn in team)
            {
                QrfTeam.Move(pawn, map, landingZone, true);
            }

            FloodFillerFog.FloodUnfog(landingZone, map);
            FloodFillerFog.FloodUnfog(position, map);
            firstWave = QrfBattlefield.SpawnAttackers(map, attacker, attackFrom, points * (1f - reinforcementShare)).Count;
            landedTick = Find.TickManager.TicksGame;
            phase = QrfPhase.Engaged;
            departing = false;

            if (!FocusMap.TryBegin(map, new FocusMapOptions { ownerQuest = quest }))
            {
                // The operation itself does not depend on the other maps standing still.
                Verse.Current.Game.CurrentMap = map;
            }

            CameraJumper.TryJump(landingZone, map);
            Find.LetterStack.ReceiveLetter("HD_Qrf_LandedLabel".Translate(), "HD_Qrf_LandedText".Translate(attacker.NameColored, client.NameColored),
                LetterDefOf.ThreatBig, new TargetInfo(position, map), attacker, quest);
            QrfEvents.RaiseLanded(quest, map, landingZone, team);
        }

        // ---- Engagement --------------------------------------------------------------------------------------

        public override void QuestPartTick()
        {
            if (phase == QrfPhase.Boarding)
            {
                if (!departing && BoardingTicksLeft == 0)
                {
                    Finish(QrfOutcome.NotSent);
                }
            }
            else if (phase != QrfPhase.Finished && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        private void Check()
        {
            Map map = Map;
            if (map == null || !map.mapPawns.AnyPawnBlockingMapRemoval)
            {
                // Two checks in a row: a pawn may be between holders for a tick.
                if (map == null || teamMissing)
                {
                    Finish(OutcomeWithoutTeam());
                }

                teamMissing = true;
                return;
            }

            teamMissing = false;
            if (phase == QrfPhase.Secured)
            {
                return;
            }

            if (!detachmentLost && !detachment.Any(p => p is { Dead: false } && p.MapHeld == map))
            {
                detachmentLost = true;
                Find.LetterStack.ReceiveLetter("HD_Qrf_DetachmentLostLabel".Translate(), "HD_Qrf_DetachmentLostText".Translate(),
                    LetterDefOf.NegativeEvent, new TargetInfo(position, map), client, quest);
            }

            int fighting = QrfBattlefield.Fighting(map, attacker);
            int elapsed = Find.TickManager.TicksGame - landedTick;
            if (!reinforced && (elapsed >= ReinforcementTicks || elapsed >= EarliestReinforcementTicks && fighting * 3 <= firstWave))
            {
                reinforced = true;
                IntVec3 edge = QrfBattlefield.Edge(map, position, attackFrom);
                fighting += QrfBattlefield.SpawnAttackers(map, attacker, edge, points * reinforcementShare).Count;
                Find.LetterStack.ReceiveLetter("HD_Qrf_ReinforcementsLabel".Translate(), "HD_Qrf_ReinforcementsText".Translate(attacker.NameColored),
                    LetterDefOf.ThreatSmall, new TargetInfo(edge, map), attacker, quest);
            }

            if (reinforced && fighting == 0)
            {
                phase = QrfPhase.Secured;
                Find.LetterStack.ReceiveLetter("HD_Qrf_SecuredLabel".Translate(), "HD_Qrf_SecuredText".Translate(),
                    detachmentLost ? LetterDefOf.NeutralEvent : LetterDefOf.PositiveEvent, new TargetInfo(landingZone, map), client, quest);
            }
            else if (!map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => !p.Downed) && !detachment.Any(p => p is { Dead: false, Downed: false }))
            {
                Finish(QrfOutcome.TeamLost);
            }
        }

        private QrfOutcome SecuredOutcome => detachmentLost ? QrfOutcome.DetachmentLost : QrfOutcome.Held;

        /// <summary>Nobody of the player is on the map: they left over the edge, or nobody is alive to leave.</summary>
        private QrfOutcome OutcomeWithoutTeam() => phase == QrfPhase.Secured ? SecuredOutcome
            : !team.Any(p => p is { Dead: false }) ? QrfOutcome.TeamLost
            : detachmentLost ? QrfOutcome.DetachmentLost : QrfOutcome.Withdrawn;

        // ---- Extraction --------------------------------------------------------------------------------------

        private bool NearZone(Thing thing) => thing.Position.InHorDistOf(landingZone, MapComponent_QrfLandingZone.Radius);

        /// <summary>Asks before flying: who stays behind, or that loose items do.</summary>
        public void OrderExtraction()
        {
            Map map = Map;
            if (map == null || phase != QrfPhase.Engaged && phase != QrfPhase.Secured)
            {
                return;
            }

            string text;
            if (phase == QrfPhase.Secured)
            {
                text = "HD_Qrf_ExtractSecured".Translate();
            }
            else
            {
                List<Pawn> all = map.mapPawns.PawnsInFaction(Faction.OfPlayer).Where(p => !p.Dead).ToList();
                List<string> left = all.Where(p => !p.PositionHeld.InHorDistOf(landingZone, MapComponent_QrfLandingZone.Radius)).Select(p => p.LabelShortCap).ToList();
                if (left.Count == all.Count)
                {
                    Messages.Message("HD_Qrf_NobodyAtZone".Translate(), new TargetInfo(landingZone, map), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                text = "HD_Qrf_ExtractEarly".Translate(-withdrawnGoodwill, client.NameColored);
                if (left.Count > 0)
                {
                    text += "\n\n" + "HD_Qrf_ExtractLeaves".Translate() + "\n" + left.ToLineList("- ");
                }
            }

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, Extract, phase == QrfPhase.Engaged));
        }

        /// <summary>Flies out: everyone once the area is secure, before that whoever is at the landing zone.</summary>
        public void Extract()
        {
            if (Map != null && phase is QrfPhase.Engaged or QrfPhase.Secured)
            {
                Finish(phase == QrfPhase.Secured ? SecuredOutcome : detachmentLost ? QrfOutcome.DetachmentLost : QrfOutcome.Withdrawn, true);
            }
        }

        private void Finish(QrfOutcome outcome, bool fly = false)
        {
            if (phase == QrfPhase.Finished)
            {
                return;
            }

            bool all = phase == QrfPhase.Secured;
            phase = QrfPhase.Finished;
            Map map = Map;
            List<Pawn> passengers = new List<Pawn>();
            List<Corpse> bodies = new List<Corpse>();
            if (map != null)
            {
                map.GetComponent<MapComponent_QrfLandingZone>().Set(IntVec3.Invalid);
                if (fly)
                {
                    passengers = QrfTeam.PlayerPawnsOn(map).Where(p => all || NearZone(p)).ToList();
                    bodies = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()
                        .Where(c => team.Contains(c.InnerPawn) && (all || NearZone(c))).ToList();
                }
            }

            // The other maps run again before anything reaches them.
            if (map != null && FocusMap.ActiveMap == map)
            {
                FocusMap.End();
            }

            PlanetTile tile = site?.Tile ?? PlanetTile.Invalid;
            QrfTeam.BringHome(passengers, bodies, HomeMap, tile);
            if (site is { HasMap: false, Destroyed: false })
            {
                site.Destroy();
            }

            int goodwill = outcome == QrfOutcome.NotSent ? notSentGoodwill : outcome == QrfOutcome.Withdrawn ? withdrawnGoodwill : 0;
            if (goodwill != 0)
            {
                client.TryAffectGoodwillWith(Faction.OfPlayer, goodwill, canSendMessage: true, canSendHostilityLetter: true);
            }

            SendResult(outcome, map, passengers);
            QrfEvents.RaiseFinished(quest, map, outcome, team);
            Find.SignalManager.SendSignal(new Signal(outcome == QrfOutcome.Held ? outSignalHeld
                : outcome == QrfOutcome.Cancelled ? outSignalCancelled : outSignalFailed));
        }

        private void SendResult(QrfOutcome outcome, Map map, List<Pawn> passengers)
        {
            string text = ("HD_Qrf_Result_" + outcome).Translate(client.NameColored);
            List<Pawn> left = map == null ? new List<Pawn>()
                : map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Where(p => p.RaceProps.Humanlike).ToList();
            if (left.Count > 0)
            {
                text += "\n\n" + "HD_Qrf_ResultLeft".Translate() + "\n" + left.Select(p => p.LabelShortCap).ToLineList("- ");
            }

            List<string> dead = team.Where(p => p is { Dead: true }).Select(p => p.LabelShortCap).ToList();
            if (dead.Count > 0)
            {
                text += "\n\n" + "HD_Qrf_ResultDead".Translate() + "\n" + dead.ToLineList("- ");
            }

            Find.LetterStack.ReceiveLetter("HD_Qrf_ResultLabel".Translate(quest.name), text,
                outcome == QrfOutcome.Held ? LetterDefOf.PositiveEvent : outcome == QrfOutcome.Cancelled ? LetterDefOf.NeutralEvent : LetterDefOf.NegativeEvent,
                left.Count > 0 ? new LookTargets(left) : passengers.Count > 0 ? new LookTargets(passengers) : LookTargets.Invalid, client, quest);
        }

        public void Notify_FocusMapEnded(Map map, FocusMapEndReason reason)
        {
            // After an emergency release the operation goes on beside the other maps.
            if (phase != QrfPhase.Finished && landedTick >= 0 && reason is FocusMapEndReason.PlayerPawnsGone or FocusMapEndReason.MapRemoved)
            {
                Finish(OutcomeWithoutTeam());
            }
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (phase != QrfPhase.Finished)
            {
                // The quest was ended from outside: nothing may stay stopped.
                phase = QrfPhase.Finished;
                Map map = Map;
                map?.GetComponent<MapComponent_QrfLandingZone>().Set(IntVec3.Invalid);
                if (map != null && FocusMap.ActiveMap == map)
                {
                    FocusMap.End();
                }
            }
        }

        public override IEnumerable<Gizmo> ExtraGizmos(ISelectable target)
        {
            if (target is Pawn { Spawned: true } pawn && pawn.Faction == Faction.OfPlayer && pawn.Map == Map && phase is QrfPhase.Engaged or QrfPhase.Secured)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Qrf_Extract".Translate(),
                    defaultDesc = (phase == QrfPhase.Secured ? "HD_Qrf_ExtractSecuredDesc" : "HD_Qrf_ExtractDesc").Translate(),
                    icon = TexCommand.Install,
                    action = OrderExtraction
                };
            }
        }

        public override void ReplacePawnReferences(Pawn replace, Pawn with)
        {
            team.Replace(replace, with);
            detachment.Replace(replace, with);
        }

        public override void Notify_FactionRemoved(Faction faction)
        {
            if (faction == client || faction == attacker && phase == QrfPhase.Boarding)
            {
                Finish(QrfOutcome.Cancelled);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref homeParent, "homeParent");
            Scribe_References.Look(ref client, "client");
            Scribe_References.Look(ref attacker, "attacker");
            Scribe_Defs.Look(ref sitePart, "sitePart");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref maxTeam, "maxTeam", 8);
            Scribe_Values.Look(ref deployTicks, "deployTicks", 7200);
            Scribe_Values.Look(ref tileDistance, "tileDistance");
            Scribe_Values.Look(ref defenderCount, "defenderCount", 3);
            Scribe_Values.Look(ref reinforcementShare, "reinforcementShare");
            Scribe_Values.Look(ref notSentGoodwill, "notSentGoodwill");
            Scribe_Values.Look(ref withdrawnGoodwill, "withdrawnGoodwill");
            Scribe_Values.Look(ref outSignalHeld, "outSignalHeld");
            Scribe_Values.Look(ref outSignalFailed, "outSignalFailed");
            Scribe_Values.Look(ref outSignalCancelled, "outSignalCancelled");
            Scribe_Values.Look(ref phase, "phase");
            Scribe_References.Look(ref site, "site");
            Scribe_Collections.Look(ref team, "team", LookMode.Reference);
            Scribe_Collections.Look(ref detachment, "detachment", LookMode.Reference);
            Scribe_Values.Look(ref landingZone, "landingZone", IntVec3.Invalid);
            Scribe_Values.Look(ref position, "position", IntVec3.Invalid);
            Scribe_Values.Look(ref attackFrom, "attackFrom", IntVec3.Invalid);
            Scribe_Values.Look(ref landedTick, "landedTick", -1);
            Scribe_Values.Look(ref firstWave, "firstWave");
            Scribe_Values.Look(ref reinforced, "reinforced");
            Scribe_Values.Look(ref detachmentLost, "detachmentLost");
            Scribe_Values.Look(ref teamMissing, "teamMissing");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                team ??= new List<Pawn>();
                team.RemoveAll(p => p == null);
                detachment ??= new List<Pawn>();
                detachment.RemoveAll(p => p == null);
            }
        }
    }
}
