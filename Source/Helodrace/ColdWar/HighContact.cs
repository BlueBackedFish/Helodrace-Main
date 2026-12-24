using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>Where the Vesenica contact questline stands (Docs/HighFaction_Contact.md).</summary>
    public enum HighContactStage
    {
        /// <summary>Waiting for a home map to reach the trigger; checked every <see cref="GameComponent_HighContact.TriggerIntervalTicks"/>.</summary>
        Watching,
        /// <summary>The MQ-1 is over the colony; the line's start quest follows as soon as it has left.</summary>
        Contacted,
        /// <summary>The start quest is up and the routes are running.</summary>
        LineStarted
    }

    /// <summary>
    /// HIGH faction contact. Every three in-game days it checks whether a player home map has reached the Cold War
    /// industrial level: The Tireless Factory and Better Living researched, a machining center, a radio and more than
    /// 10,000 W of rated generator capacity (switched off or not). The first time it does, an unarmed Vesenica MQ-1
    /// circles that map for three hours and the trigger is never checked again. When it has left, the scenario's line
    /// (<see cref="ScenPart_HighContactLine"/>) gives its start quest, which groups the three routes
    /// (<see cref="HighContactRouteDef"/>). Each route opens on its own condition (on a short line, at once), keeps its own
    /// state and may run beside the others until one of them completes: that route grants intranet access and every other
    /// unresolved route is closed as no longer needed, except an outlander union route holding the colony's investment,
    /// which pays the share out a few days later.
    /// </summary>
    public sealed class GameComponent_HighContact : GameComponent
    {
        public const string HighFactionDefName = "HD_HelodCivilHighFaction";
        public const string LowFactionDefName = "HD_HelodCivilLowFaction";
        public const string UnionFactionDefName = "OutlanderCivil";
        public const string MachiningResearch = "HelodIndustrialAutomation";
        public const string ColdWarResearch = "HelodColdWarTech";
        public const string MachiningCenterDefName = "HD_MachiningCenter";
        public const string RadioDefName = "HD_Radio";
        public const string CommonStartQuest = "HD_Quest_HighContact_Common";
        public const string ColdWarStartQuest = "HD_Quest_HighContact_ColdWar";
        public const float RequiredGeneratorWatts = 10000f;
        public const int TriggerIntervalTicks = 3 * GenDate.TicksPerDay;
        /// <summary>How often locked routes are checked for their entry condition and open routes are ticked.</summary>
        public const int RouteIntervalTicks = GenDate.TicksPerHour;
        /// <summary>If the MQ-1 never reports leaving (its map was abandoned), the start quest comes this long after it arrived.</summary>
        public const int FlyoverFallbackTicks = HighContactFlyover.LoiterTicks + GenDate.TicksPerDay;

        private HighContactStage stage = HighContactStage.Watching;
        private HighContactLine line = HighContactLine.Common;
        private int nextCheckTick;
        private int contactTick = -1;
        private Quest lineQuest;
        private List<HighContactRoute> routes = new List<HighContactRoute>();
        private bool intranetAccess;
        private HighContactRouteDef intranetGrantedBy;
        private int intranetTick = -1;

        public GameComponent_HighContact(Game game) { }

        public static GameComponent_HighContact Instance => Current.Game?.GetComponent<GameComponent_HighContact>();
        public HighContactStage Stage => stage;
        /// <summary>The line this game runs, fixed when the start quest appears.</summary>
        public HighContactLine Line => line;
        public Quest LineQuest => lineQuest;
        public IReadOnlyList<HighContactRoute> Routes => routes;

        /// <summary>Whether any route has connected the colony to the Vesenica intranet.</summary>
        public bool IntranetAccess => intranetAccess;
        public HighContactRouteDef IntranetGrantedBy => intranetGrantedBy;
        public int IntranetTick => intranetTick;

        public static Faction HighFaction => FactionOf(HighFactionDefName);
        public static Faction LowFaction => FactionOf(LowFactionDefName);
        public static Faction EmpireFaction => ModsConfig.RoyaltyActive ? Find.FactionManager.OfEmpire : null;

        private static Faction FactionOf(string defName)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            return def == null ? null : Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.def == def && !f.defeated);
        }

        /// <summary>The first undefeated outlander union allied with the player, if any.</summary>
        public static Faction UnionAlly()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(UnionFactionDefName);
            return def == null ? null : Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f =>
                f.def == def && !f.defeated && f.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Ally);
        }

        public HighContactRoute Route(HighContactRouteDef def) => routes.FirstOrDefault(r => r.def == def);

        public T Route<T>() where T : HighContactRoute => routes.OfType<T>().FirstOrDefault();

        public override void ExposeData()
        {
            Scribe_Values.Look(ref stage, "highContactStage", HighContactStage.Watching);
            Scribe_Values.Look(ref line, "highContactLine", HighContactLine.Common);
            Scribe_Values.Look(ref nextCheckTick, "highContactNextCheck");
            Scribe_Values.Look(ref contactTick, "highContactTick", -1);
            Scribe_References.Look(ref lineQuest, "highContactLineQuest");
            Scribe_Collections.Look(ref routes, "highContactRoutes", LookMode.Deep);
            Scribe_Values.Look(ref intranetAccess, "highContactIntranet");
            Scribe_Defs.Look(ref intranetGrantedBy, "highContactIntranetBy");
            Scribe_Values.Look(ref intranetTick, "highContactIntranetTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                routes ??= new List<HighContactRoute>();
                routes.RemoveAll(r => r?.def == null);
                if (stage == HighContactStage.LineStarted)
                {
                    EnsureRoutes();
                }
            }
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now < nextCheckTick)
            {
                return;
            }

            switch (stage)
            {
                case HighContactStage.Watching:
                    nextCheckTick = now + TriggerIntervalTicks;
                    Map map = Find.Maps.FirstOrDefault(m => m.IsPlayerHome && TriggerMet(m));
                    if (map != null)
                    {
                        SendFlyover(map);
                    }
                    break;
                case HighContactStage.Contacted:
                    nextCheckTick = now + GenDate.TicksPerHour;
                    if (contactTick < 0 || now >= contactTick + FlyoverFallbackTicks)
                    {
                        StartLine(HighContactLineUtility.LineOf(Find.Scenario));
                    }
                    break;
                case HighContactStage.LineStarted:
                    nextCheckTick = now + RouteIntervalTicks;
                    TickRoutes();
                    break;
            }
        }

        // ---- Trigger -----------------------------------------------------------------------------------------

        public static bool ResearchMet() => Finished(MachiningResearch) && Finished(ColdWarResearch);

        private static bool Finished(string defName) => DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName)?.IsFinished ?? false;

        public static bool TriggerMet(Map map) =>
            ResearchMet() && HasBuilding(map, MachiningCenterDefName) && HasBuilding(map, RadioDefName)
            && RatedGeneratorWatts(map) > RequiredGeneratorWatts;

        public static bool HasBuilding(Map map, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return def != null && map.listerBuildings.ColonistsHaveBuilding(def);
        }

        /// <summary>Rated output of every player generator on the map, on or off and whatever it makes right now, watts.</summary>
        public static float RatedGeneratorWatts(Map map)
        {
            float total = 0f;
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                CompPowerPlant plant = building.GetComp<CompPowerPlant>();
                if (plant == null)
                {
                    continue;
                }

                CompMechanicalGenerator mechanical = building.GetComp<CompMechanicalGenerator>();
                float rated = mechanical != null ? mechanical.MaximumElectricalOutput : -plant.Props.PowerConsumption;
                if (rated > 0f)
                {
                    total += rated;
                }
            }

            return total;
        }

        /// <summary>Starts the questline: the MQ-1 comes over <paramref name="map"/>. The trigger is not checked again.</summary>
        public bool SendFlyover(Map map)
        {
            Faction high = HighFaction;
            if (high == null || stage != HighContactStage.Watching)
            {
                return false;
            }

            HighContactFlyover uav = HighContactFlyover.SendOver(map);
            if (uav == null)
            {
                return false;
            }

            stage = HighContactStage.Contacted;
            contactTick = Find.TickManager.TicksGame;
            nextCheckTick = contactTick + GenDate.TicksPerHour;
            // On the common line the colony does not know whose aircraft this is yet, so the letter names no faction;
            // the short lines' caravan veterans recognize it as Vesenica's.
            if (HighContactLineUtility.IsShortLine(HighContactLineUtility.LineOf(Find.Scenario)))
            {
                Find.LetterStack.ReceiveLetter("HD_HighContact_FlyoverLabelColdWar".Translate(),
                    "HD_HighContact_FlyoverTextColdWar".Translate(high.Name), LetterDefOf.NeutralEvent, uav, high);
            }
            else
            {
                Find.LetterStack.ReceiveLetter("HD_HighContact_FlyoverLabel".Translate(),
                    "HD_HighContact_FlyoverText".Translate(), LetterDefOf.NeutralEvent, uav);
            }
            return true;
        }

        /// <summary>The MQ-1 has flown off the map: the line's start quest appears now.</summary>
        public void Notify_FlyoverLeft()
        {
            if (stage == HighContactStage.Contacted)
            {
                StartLine(HighContactLineUtility.LineOf(Find.Scenario));
            }
        }

        // ---- Line --------------------------------------------------------------------------------------------

        /// <summary>
        /// Gives <paramref name="which"/>'s start quest and sets up the routes. Called once the MQ-1 has left; debug may
        /// call it from any stage, which ends an earlier line quest and starts every route afresh.
        /// </summary>
        public bool StartLine(HighContactLine which)
        {
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(HighContactLineUtility.StartQuestFor(which));
            if (def == null || HighFaction == null)
            {
                return false;
            }

            if (lineQuest != null && lineQuest.State == QuestState.Ongoing)
            {
                lineQuest.End(QuestEndOutcome.Unknown, sendLetter: false);
            }

            line = which;
            stage = HighContactStage.LineStarted;
            if (contactTick < 0)
            {
                contactTick = Find.TickManager.TicksGame;
            }

            routes.Clear();
            EnsureRoutes();
            Slate slate = new Slate();
            slate.Set(QuestNode_Root_HighContactLine.AllowedFlag, true);
            slate.Set("highFaction", HighFaction);
            lineQuest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            if (!lineQuest.hidden && lineQuest.root.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(lineQuest);
            }

            nextCheckTick = Find.TickManager.TicksGame;
            return true;
        }

        /// <summary>Adds a route for every route def this line has and that is not tracked yet.</summary>
        private void EnsureRoutes()
        {
            foreach (HighContactRouteDef def in DefDatabase<HighContactRouteDef>.AllDefs.OrderBy(d => d.order))
            {
                if (Route(def) != null)
                {
                    continue;
                }

                HighContactRoute route = def.MakeRoute();
                if (route != null && route.ExistsOn(line))
                {
                    routes.Add(route);
                }
            }
        }

        private void TickRoutes()
        {
            foreach (HighContactRoute route in routes.ToList())
            {
                if (route.State == HighContactRouteState.Locked)
                {
                    if (HighContactLineUtility.IsShortLine(line) || route.CommonEntryMet())
                    {
                        route.Open(sendLetter: true);
                    }
                }
                else if (route.State == HighContactRouteState.Active)
                {
                    route.TickIfDue();
                }
            }

            if (lineQuest != null && lineQuest.State == QuestState.Ongoing && routes.Count > 0 && routes.All(r => r.IsResolved))
            {
                lineQuest.End(QuestEndOutcome.Success);
            }
        }

        // ---- Intranet ----------------------------------------------------------------------------------------

        /// <summary>Connects the colony to the Vesenica intranet. The first route to do so is recorded; later calls do nothing.</summary>
        public bool GrantIntranet(HighContactRouteDef by)
        {
            if (intranetAccess)
            {
                return false;
            }

            intranetAccess = true;
            intranetGrantedBy = by;
            intranetTick = Find.TickManager.TicksGame;
            Economy.GameComponent_CompanyRelations.Current?.UnlockAll(TelegraphCompanies.VesenicaCompanies, notify: false);
            Messages.Message("HD_HighContact_IntranetGranted".Translate(HighFaction?.Name ?? "?"), MessageTypeDefOf.PositiveEvent, false);
            return true;
        }

        /// <summary>
        /// <paramref name="completed"/> has made contact, so the other unresolved routes are no longer needed. Each decides
        /// how it ends (<see cref="HighContactRoute.OnContactMadeElsewhere"/>); the player is told which ones closed.
        /// </summary>
        public void CloseOtherRoutes(HighContactRoute completed)
        {
            List<string> closed = new List<string>();
            foreach (HighContactRoute route in routes.ToList())
            {
                if (route == completed || route.IsResolved)
                {
                    continue;
                }

                route.OnContactMadeElsewhere();
                if (route.State == HighContactRouteState.Superseded)
                {
                    closed.Add(route.def.LabelCapFor(line));
                }
            }

            if (closed.Count > 0)
            {
                Messages.Message("HD_HighContact_OtherRoutesClosed".Translate(completed.def.LabelFor(line), closed.ToCommaList()),
                    MessageTypeDefOf.NeutralEvent, false);
            }
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        public string DescribeFor(Map map) =>
            $"stage={stage} line={line} scenarioLine={HighContactLineUtility.LineOf(Find.Scenario)} "
            + $"nextCheck={nextCheckTick - Find.TickManager.TicksGame} ticks; "
            + $"research={ResearchMet()} machiningCenter={HasBuilding(map, MachiningCenterDefName)} radio={HasBuilding(map, RadioDefName)} "
            + $"ratedWatts={RatedGeneratorWatts(map):F0} trigger={TriggerMet(map)}; "
            + $"lineQuest={lineQuest?.name ?? "none"} {lineQuest?.State}; intranet={intranetAccess} by={intranetGrantedBy?.defName}; "
            + "routes: " + string.Join(", ", routes.Select(r => r.Describe()));

        [DebugAction("Helodrace/HIGH contact", "Log contact state", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLog() => Log.Message("[Helodrace] HIGH contact: " + Instance.DescribeFor(Find.CurrentMap));

        [DebugAction("Helodrace/HIGH contact", "Send MQ-1 flyover now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugFlyover()
        {
            if (!Instance.SendFlyover(Find.CurrentMap))
            {
                Log.Warning("[Helodrace] HIGH contact flyover not sent: " + Instance.DescribeFor(Find.CurrentMap));
            }
        }

        [DebugAction("Helodrace/HIGH contact", "Start line quest...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugStartLine()
        {
            List<DebugMenuOption> options = new[] { HighContactLine.Common, HighContactLine.ColdWar, HighContactLine.Modern }
                .Select(which => new DebugMenuOption(which.ToString(), DebugMenuOptionMode.Action, () =>
                {
                    if (!Instance.StartLine(which))
                    {
                        Log.Warning("[Helodrace] HIGH contact line quest not started: " + Instance.DescribeFor(Find.CurrentMap));
                    }
                }))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_HighContact_DebugPickLine".Translate()));
        }

        [DebugAction("Helodrace/HIGH contact", "Open route...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugOpenRoute()
        {
            GameComponent_HighContact contact = Instance;
            if (contact.stage != HighContactStage.LineStarted)
            {
                contact.StartLine(HighContactLineUtility.LineOf(Find.Scenario));
            }

            List<DebugMenuOption> options = contact.routes
                .Select(route => new DebugMenuOption(route.def.defName + " (" + route.State + ")", DebugMenuOptionMode.Action,
                    () => route.Open(sendLetter: true, force: true)))
                .ToList();
            if (options.Count == 0)
            {
                Log.Warning("[Helodrace] HIGH contact has no routes: " + contact.DescribeFor(Find.CurrentMap));
                return;
            }

            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_HighContact_DebugPickRoute".Translate()));
        }

        [DebugAction("Helodrace/HIGH contact", "Grant intranet access", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugGrantIntranet() => Instance.GrantIntranet(null);

        [DebugAction("Helodrace/HIGH contact", "Run next check now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugCheckNow()
        {
            Instance.nextCheckTick = 0;
            foreach (HighContactRoute route in Instance.routes)
            {
                route.DebugSkipWait();
            }
        }
    }
}
