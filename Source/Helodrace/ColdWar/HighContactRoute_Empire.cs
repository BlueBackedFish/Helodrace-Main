using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Empire route (Docs/HighFaction_Contact.md, "제국 루트"). Common line: steps 1-5, needs Royalty and an alliance with
    /// the Empire; without Royalty the route does not exist there. Short line: starts at step 3 at once, no Royalty needed.
    /// Steps 1 and 2 are radio calls to the Empire, 3 is the journey to Vesenica's public trade city, 4 hauls cargo from
    /// a warehouse near home to that city, and 5 connects the colony to the intranet (Defs/ColdWar/HighContact_Empire.xml).
    /// </summary>
    public class HighContactRoute_Empire : HighContactRoute
    {
        /// <summary>Slate flag without which the Empire step quest roots refuse to run.</summary>
        public const string AllowedFlag = "highContactEmpireAllowed";
        /// <summary>Wait before offering a step again when it could not be given or ended without an outcome.</summary>
        public const int ShortRetryTicks = GenDate.TicksPerDay;
        /// <summary>The public trade city lies about this share of the world map's width from home.</summary>
        public const float CityDistanceFraction = 0.25f;
        public static readonly FloatRange CityDistanceWindow = new FloatRange(0.8f, 1.25f);
        public const float MinCityDistance = 10f;

        private Settlement city;
        private Quest ignoredQuest;

        public Settlement City => Usable(city) ? city : null;

        public override bool ExistsOn(HighContactLine line) => HighContactLineUtility.IsShortLine(line) || ModsConfig.RoyaltyActive;

        public override bool CommonEntryMet()
        {
            Faction empire = GameComponent_HighContact.EmpireFaction;
            return empire != null && !empire.defeated && empire.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Ally;
        }

        public override TaggedString CommonEntryText() => "HD_HighContactRoute_Empire_Entry".Translate();

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "3" : "1";

        public static string QuestDefFor(string step)
        {
            switch (step)
            {
                case "1": return "HD_Quest_HighContactEmpire_Sightings";
                case "2": return "HD_Quest_HighContactEmpire_OffTheRecord";
                case "3": return "HD_Quest_HighContactEmpire_Expedition";
                case "4": return "HD_Quest_HighContactEmpire_BorderControl";
                default: return null;
            }
        }

        private static bool NeedsCity(string step) => step == "3" || step == "4";

        // ---- The public trade city ---------------------------------------------------------------------------

        /// <summary>The colony's main home map on a planet surface.</summary>
        public static Map HomeMap() =>
            Find.Maps.Where(m => m.IsPlayerHome && !m.Tile.LayerDef.isSpace).OrderBy(m => m.uniqueID).FirstOrDefault();

        /// <summary>A Vesenica settlement that is still on the world.</summary>
        public static bool Usable(Settlement settlement) =>
            settlement is { Spawned: true, Destroyed: false } && settlement.Faction != null
            && settlement.Faction == GameComponent_HighContact.HighFaction;

        /// <summary>
        /// Where the city should go: a new settlement tile about <see cref="CityDistanceFraction"/> of the world map's
        /// width from home, reachable by caravan; failing that, the existing Vesenica settlement whose distance is
        /// closest to that. The width is the longest tile distance found by two sweeps over the home layer.
        /// </summary>
        private static bool TryPlanCity(out PlanetTile newTile, out Settlement existing)
        {
            newTile = PlanetTile.Invalid;
            existing = null;
            Map home = HomeMap();
            Faction high = GameComponent_HighContact.HighFaction;
            if (home == null || high == null || high.defeated)
            {
                return false;
            }

            PlanetTile origin = home.Tile;
            PlanetLayer layer = origin.Layer;
            WorldGrid grid = Find.WorldGrid;
            PlanetTile far = Farthest(layer, origin, out _);
            Farthest(layer, far, out float width);
            float target = Math.Max(MinCityDistance, width * CityDistanceFraction);
            float min = Math.Max(MinCityDistance, target * CityDistanceWindow.min);
            float max = target * CityDistanceWindow.max;

            List<PlanetTile> candidates = new List<PlanetTile>();
            for (int i = 0; i < layer.TilesCount; i++)
            {
                PlanetTile tile = layer.PlanetTileForID(i);
                float distance = grid.ApproxDistanceInTiles(origin, tile);
                if (distance >= min && distance <= max && TileFinder.IsValidTileForNewSettlement(tile, null, false)
                    && Find.WorldReachability.CanReach(origin, tile))
                {
                    candidates.Add(tile);
                }
            }

            if (candidates.TryRandomElement(out newTile))
            {
                return true;
            }

            existing = Find.WorldObjects.Settlements
                .Where(s => s.Faction == high && s.Tile.Valid && s.Tile.Layer == layer && Find.WorldReachability.CanReach(origin, s.Tile))
                .OrderBy(s => Math.Abs(grid.ApproxDistanceInTiles(origin, s.Tile) - target))
                .FirstOrDefault();
            return existing != null;
        }

        private static PlanetTile Farthest(PlanetLayer layer, PlanetTile from, out float distance)
        {
            PlanetTile best = from;
            distance = 0f;
            for (int i = 0; i < layer.TilesCount; i++)
            {
                PlanetTile tile = layer.PlanetTileForID(i);
                float d = Find.WorldGrid.ApproxDistanceInTiles(from, tile);
                if (d > distance)
                {
                    distance = d;
                    best = tile;
                }
            }

            return best;
        }

        /// <summary>Whether the route's city exists or could be placed now.</summary>
        public static bool CityAvailable() =>
            GameComponent_HighContact.Instance?.Route<HighContactRoute_Empire>()?.City != null || TryPlanCity(out _, out _);

        /// <summary>The route's city, placing a new Vesenica settlement (or picking an existing one) when there is none.</summary>
        public Settlement EnsureCity()
        {
            if (Usable(city))
            {
                return city;
            }

            city = null;
            if (!TryPlanCity(out PlanetTile tile, out Settlement existing))
            {
                return null;
            }

            if (existing != null)
            {
                city = existing;
                return city;
            }

            Settlement settlement = (Settlement)WorldObjectMaker.MakeWorldObject(tile.LayerDef.SettlementWorldObjectDef);
            settlement.SetFaction(GameComponent_HighContact.HighFaction);
            settlement.Tile = tile;
            settlement.Name = SettlementNameGenerator.GenerateSettlementName(settlement, null);
            Find.WorldObjects.Add(settlement);
            city = settlement;
            return city;
        }

        public static void SetCitySlate(Slate slate, Settlement settlement)
        {
            slate.Set("city", settlement);
            slate.Set("cityLabel", settlement.Label);
            Map home = HomeMap();
            if (home != null)
            {
                slate.Set("cityDistance", Find.WorldGrid.ApproxDistanceInTiles(home.Tile, settlement.Tile).ToString("0"));
                slate.Set("travelTime", CaravanArrivalTimeEstimator.EstimatedTicksToArrive(home.Tile, settlement.Tile, null).ToStringTicksToDays());
            }
        }

        public static string CargoList(IEnumerable<ThingDefCountClass> cargo) =>
            string.Join("\n", cargo.Select(c => "  - " + "HD_HighContactEmpire_CargoLine".Translate(c.thingDef.LabelCap, c.count).Resolve()));

        // ---- Steps -------------------------------------------------------------------------------------------

        public Slate StepSlate()
        {
            Slate slate = new Slate();
            slate.Set(AllowedFlag, true);
            slate.Set("highFaction", GameComponent_HighContact.HighFaction);
            slate.Set("empireFaction", GameComponent_HighContact.EmpireFaction);
            if (City != null)
            {
                slate.Set("city", City);
            }

            return slate;
        }

        protected override void RouteTick()
        {
            if (StepQuest != null)
            {
                return;
            }

            if (Step == "5")
            {
                FinishTrust();
                return;
            }

            if (NeedsCity(Step) && EnsureCity() == null)
            {
                Wait(ShortRetryTicks);
                return;
            }

            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefFor(Step) ?? "");
            Map target = HomeMap() ?? Find.AnyPlayerHomeMap;
            Slate slate = StepSlate();
            if (def == null || target == null || !def.CanRun(slate, target))
            {
                Wait(ShortRetryTicks);
                return;
            }

            GiveStepQuest(def, slate);
        }

        protected override void OnStepQuestEnded(Quest quest, QuestState outcome)
        {
            if (quest == ignoredQuest)
            {
                ignoredQuest = null;
                return;
            }

            if (outcome == QuestState.EndedSuccess)
            {
                Advance();
            }
            else if (NeedsCity(Step) && City == null)
            {
                Messages.Message("HD_HighContactEmpire_CityLost".Translate(GameComponent_HighContact.HighFaction?.Name ?? "?"),
                    MessageTypeDefOf.NegativeEvent, false);
                city = null;
                GoToStep("3");
                Wait(ShortRetryTicks);
            }
            else
            {
                Wait(ShortRetryTicks);
            }
        }

        /// <summary>The current step is done: tells the player what was learned and moves on.</summary>
        private void Advance()
        {
            string highName = GameComponent_HighContact.HighFaction?.Name ?? "?";
            string empireName = GameComponent_HighContact.EmpireFaction?.Name ?? "?";
            switch (Step)
            {
                case "1":
                    Letter("HD_HighContactEmpire_SightingsLabel", "HD_HighContactEmpire_SightingsText".Translate(highName, empireName),
                        LetterDefOf.NeutralEvent, null);
                    GoToStep("2");
                    return;
                case "2":
                    Settlement placed = EnsureCity();
                    Letter("HD_HighContactEmpire_LocationLabel", "HD_HighContactEmpire_LocationText".Translate(highName, empireName),
                        LetterDefOf.NeutralEvent, placed);
                    GoToStep("3");
                    return;
                case "3":
                    Letter("HD_HighContactEmpire_ArrivedLabel", "HD_HighContactEmpire_ArrivedText".Translate(City?.Label ?? "?", highName),
                        LetterDefOf.NeutralEvent, City);
                    GoToStep("4");
                    return;
                case "4":
                    GoToStep("5");
                    FinishTrust();
                    return;
                case "5":
                    FinishTrust();
                    return;
            }
        }

        private void FinishTrust()
        {
            Complete(grantIntranet: true);
            Letter("HD_HighContactEmpire_TrustLabel",
                "HD_HighContactEmpire_TrustText".Translate(City?.Label ?? GameComponent_HighContact.HighFaction?.Name ?? "?",
                    GameComponent_HighContact.HighFaction?.Name ?? "?"),
                LetterDefOf.PositiveEvent, City);
        }

        private void Letter(string labelKey, TaggedString text, LetterDef def, Settlement look) =>
            Find.LetterStack.ReceiveLetter(labelKey.Translate(), text, def, look != null ? new LookTargets(look) : null,
                GameComponent_HighContact.HighFaction, Contact?.LineQuest);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref city, "city");
            Scribe_References.Look(ref ignoredQuest, "ignoredQuest");
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        /// <summary>Ends the tracked step quest without its outcome counting.</summary>
        private void DropStepQuest()
        {
            Quest quest = StepQuest;
            if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted))
            {
                ignoredQuest = quest;
                quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            }
        }

        private void DebugJumpTo(string step)
        {
            if (State == HighContactRouteState.Locked)
            {
                Open(sendLetter: false);
            }

            DropStepQuest();
            GoToStep(step);
        }

        private void DebugSucceedStep()
        {
            DropStepQuest();
            Advance();
        }

        private static HighContactRoute_Empire DebugRoute()
        {
            GameComponent_HighContact contact = GameComponent_HighContact.Instance;
            if (contact.Stage != HighContactStage.LineStarted)
            {
                contact.StartLine(HighContactLineUtility.LineOf(Find.Scenario));
            }

            HighContactRoute_Empire route = contact.Route<HighContactRoute_Empire>();
            if (route == null)
            {
                Log.Warning("[Helodrace] HIGH contact has no Empire route: " + contact.DescribeFor(Find.CurrentMap));
            }

            return route;
        }

        [DebugAction("Helodrace/HIGH contact", "Empire route: jump to step...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugJumpToStep()
        {
            HighContactRoute_Empire route = DebugRoute();
            if (route == null)
            {
                return;
            }

            List<DebugMenuOption> options = new[] { "1", "2", "3", "4", "5" }
                .Select(step => new DebugMenuOption(step + " " + ("HD_HighContactRoute_Empire_Step_" + step).Translate(), DebugMenuOptionMode.Action,
                    () => route.DebugJumpTo(step)))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_HighContactEmpire_DebugPickStep".Translate()));
        }

        [DebugAction("Helodrace/HIGH contact", "Empire route: succeed current step", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugSucceedCurrentStep()
        {
            HighContactRoute_Empire route = DebugRoute();
            if (route != null && route.State == HighContactRouteState.Active)
            {
                route.DebugSucceedStep();
            }
        }

        [DebugAction("Helodrace/HIGH contact", "Empire route: log public trade city", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLogCity()
        {
            HighContactRoute_Empire route = DebugRoute();
            Settlement settlement = route?.City;
            Map home = HomeMap();
            Log.Message(settlement == null
                ? "[Helodrace] Empire route has no public trade city yet. Can place: " + TryPlanCity(out _, out _)
                : $"[Helodrace] Empire route city {settlement.Label} at {settlement.Tile}, "
                  + $"{(home != null ? Find.WorldGrid.ApproxDistanceInTiles(home.Tile, settlement.Tile).ToString("0") : "?")} tiles from home");
        }
    }
}
