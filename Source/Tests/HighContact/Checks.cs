using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Tests.HighContact;

// Actual 1.7 check, run in Korean, of the HIGH (Vesenica) contact questline: def and translation loading, the trigger
// (research, machining center, radio, rated generator output with generators off), the MQ-1 flyover and the start
// quest after it leaves, each route's step quests on the Common line (LOW, Empire, union) through to intranet access,
// the Cold War line's entry steps, a Vesenica settlement map's defence and its off-map fire support. Each check is
// recorded and the run goes on after a failure, so one broken step does not hide the rest.
public sealed class Checks : GameComponent
{
    bool started; string output; int failures;
    public Checks(Game game) { }
    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    bool Check(bool ok, string message) { Write((ok ? "PASS: " : "FAIL: ") + message); if (!ok) failures++; return ok; }
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdHighContact", out output)) return;
        started = true;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 HIGH contact checks\n");
        try
        {
            Find.TickManager.Pause();
            Run();
        }
        catch (Exception e) { failures++; Write("FAIL: aborted: " + e); Log.Error(e.ToString()); }
        Write("FAILURES: " + failures);
        Write("COMPLETE");
        Waylith.EngineApplication.Instance.Quit(0);
    }

    GameComponent_HighContact Contact => GameComponent_HighContact.Instance;

    void Run()
    {
        Map home = Find.CurrentMap;
        Check(LanguageDatabase.activeLanguage.folderName.StartsWith("Korean"), "Running in " + LanguageDatabase.activeLanguage.folderName);
        Defs();
        Faction high = GameComponent_HighContact.HighFaction;
        if (!Check(high != null, "The Vesenica faction exists in the quicktest world")) return;
        Write("  Vesenica: " + high.Name + ", relation " + high.RelationKindWith(Faction.OfPlayer) + " " + high.PlayerGoodwill
            + ", settlements " + Find.WorldObjects.Settlements.Count(s => s.Faction == high) + " of " + Find.WorldObjects.Settlements.Count);
        Trigger(home);
        Flyover(home);
        Routes(home);
        ResearchAndBuilds();
        Delivery(home);
        ColdWarLine();
        Settlement(high, home);
    }

    // ---- Defs and translation ----------------------------------------------------------------------------------

    void Defs()
    {
        string[] things = { "HD_MQ1_HighFlyover", "HD_GridCorePowerPort", "HD_HighContactUnion_AnalysisKit",
            "HD_HighContactUnion_SignalConsole" };
        foreach (string name in things) Check(DefDatabase<ThingDef>.GetNamedSilentFail(name) != null, "ThingDef " + name + " loaded");
        var quests = DefDatabase<QuestScriptDef>.AllDefs.Where(d => d.defName.StartsWith("HD_Quest_HighContact")).ToList();
        Check(quests.Count == 18, "18 HIGH contact quest scripts loaded (" + quests.Count + ")");
        Check(DefDatabase<HighContactRouteDef>.AllDefsListForReading.Count == 3, "3 route defs loaded");
        Check(DefDatabase<VesenicaCompanyTermsDef>.GetNamedSilentFail(VesenicaCompanyTermsDef.DefName) != null, "Vesenica company terms loaded");
        var injections = LanguageDatabase.activeLanguage.defInjections
            .Where(p => p.defType == typeof(QuestScriptDef) || p.defType == typeof(HighContactRouteDef) || p.defType == typeof(SitePartDef))
            .SelectMany(p => p.injections).Where(e => e.Key.StartsWith("HD_Quest_HighContact") || e.Key.StartsWith("HD_HighContact")).ToList();
        var missing = injections.Where(e => !e.Value.injected).Select(e => e.Key).ToList();
        Check(injections.Count > 0 && missing.Count == 0, "HIGH contact Korean def injections applied (" + (injections.Count - missing.Count) + "/" + injections.Count + ")"
            + (missing.Count > 0 ? " missing: " + string.Join(", ", missing.Take(10)) : ""));
        foreach (string key in new[] { "HD_HighContact_FlyoverLabel", "HD_HighContactRoute_Low_Step_1", "HD_HighContactRoute_Empire_Step_3",
            "HD_HighContactRoute_Union_Step_2C", "HD_SettlementFireSupport_Label" })
            Check(HasHangul(key.Translate().ToString()), "Keyed " + key + " is Korean: " + key.Translate());
    }

    // ---- Trigger ------------------------------------------------------------------------------------------------

    void Trigger(Map home)
    {
        Check(Contact.Stage == HighContactStage.Watching, "The questline starts out watching");
        Write("  before: " + Contact.DescribeFor(home));
        Check(!GameComponent_HighContact.TriggerMet(home), "A new colony does not meet the trigger");
        foreach (string research in new[] { GameComponent_HighContact.MachiningResearch, GameComponent_HighContact.ColdWarResearch })
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(research), doCompletionDialog: false, doCompletionLetter: false);
        Check(GameComponent_HighContact.ResearchMet(), "Both researches finished");
        Spawn(home, GameComponent_HighContact.MachiningCenterDefName);
        Spawn(home, GameComponent_HighContact.RadioDefName);
        float before = GameComponent_HighContact.RatedGeneratorWatts(home);
        Check(!GameComponent_HighContact.TriggerMet(home), "Without generators the trigger still fails (" + before + " W)");
        var generators = new List<Thing>();
        for (int i = 0; i < 11; i++) generators.Add(Spawn(home, "ChemfuelPoweredGenerator"));
        foreach (Thing generator in generators)
        {
            CompFlickable flick = generator.TryGetComp<CompFlickable>();
            if (flick != null) flick.SwitchIsOn = false;
        }
        float rated = GameComponent_HighContact.RatedGeneratorWatts(home);
        Check(rated - before >= 11000f, "Eleven switched-off 1000 W generators count at rated output (" + (rated - before) + " W)");
        Check(GameComponent_HighContact.TriggerMet(home), "Research, machining center, radio and > 10,000 W meet the trigger");
        CheckNow();
        Check(Contact.Stage == HighContactStage.Contacted, "The rare check sends the MQ-1 (stage " + Contact.Stage + ")");
        SetField(Contact, "nextCheckTick", 0);
        Check(Contact.Stage == HighContactStage.Contacted, "The trigger is not checked again once it fired");
    }

    // ---- Flyover ------------------------------------------------------------------------------------------------

    void Flyover(Map home)
    {
        HighContactFlyover uav = home.listerThings.AllThings.OfType<HighContactFlyover>().FirstOrDefault();
        if (!Check(uav != null, "The unarmed MQ-1 is on the home map")) return;
        Check(uav.def.graphicData.texPath.EndsWith("HD_MQ1_Hellfire0"), "It is drawn with empty rails (" + uav.def.graphicData.texPath + ")");
        int start = Find.TickManager.TicksGame, overMap = -1, gone = -1;
        for (int i = 0; i < 12000 && gone < 0; i++)
        {
            Find.TickManager.DoSingleTick();
            if (overMap < 0 && !uav.Destroyed && uav.Position.InBounds(home) && uav.Position.x > 5 && uav.Position.z > 5
                && uav.Position.x < home.Size.x - 5 && uav.Position.z < home.Size.z - 5) overMap = Find.TickManager.TicksGame;
            if (uav.Destroyed) gone = Find.TickManager.TicksGame;
        }
        Write("  flyover over map at +" + (overMap - start) + ", gone at +" + (gone - start) + " ticks");
        Check(gone > 0, "The MQ-1 leaves the map");
        Check(gone - start >= HighContactFlyover.LoiterTicks, "It stayed at least the 3-hour loiter (" + (gone - start) + " ticks)");
        Check(Contact.Stage == HighContactStage.LineStarted && Contact.Line == HighContactLine.Common, "The start quest follows at once on the Common line ("
            + Contact.Stage + ", " + Contact.Line + ")");
        Quest quest = Contact.LineQuest;
        if (Check(quest != null, "The start quest exists"))
        {
            Write("  " + quest.name + "\n" + quest.description.Resolve());
            Check(quest.name == "미확인 비행체", "Common start quest is named 미확인 비행체 (" + quest.name + ")");
            Check(!quest.description.Resolve().Contains('[') && HasHangul(quest.description.Resolve()), "Start quest description resolves in Korean");
        }
        Check(Contact.Routes.Count == 3, "Three routes exist on the Common line with Royalty (" + Contact.Routes.Count + ")");
    }

    // ---- Routes -------------------------------------------------------------------------------------------------

    void Routes(Map home)
    {
        CheckNow();
        foreach (HighContactRoute route in Contact.Routes) Write("  locked? " + route.Describe());
        Check(Contact.Routes.All(r => r.State == HighContactRouteState.Locked || r.CommonEntryMet()), "Routes whose entry fails stay locked");

        Faction low = GameComponent_HighContact.LowFaction;
        var lowNear = Find.WorldObjects.Settlements.Where(s => s.Faction == low)
            .Select(s => Find.WorldGrid.ApproxDistanceInTiles(home.Tile, s.Tile)).OrderBy(d => d).Take(3).ToList();
        Write("  nearest Mercantile Association settlements (tiles): " + string.Join(", ", lowNear.Select(d => d.ToString("F1"))));
        SetGoodwill(low, 60);
        Route(Contact.Route<HighContactRoute_Low>(), new[] { "1", "2", "3", "4", "5" });
        if (ModsConfig.RoyaltyActive && GameComponent_HighContact.EmpireFaction != null)
        {
            SetGoodwill(GameComponent_HighContact.EmpireFaction, 90);
            Route(Contact.Route<HighContactRoute_Empire>(), new[] { "1", "2", "3", "4", "5" });
        }
        else Check(false, "Royalty Empire is available for the Empire route");
        Faction union = Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.def.defName == GameComponent_HighContact.UnionFactionDefName && !f.defeated);
        if (Check(union != null, "An outlander union exists"))
        {
            SetGoodwill(union, 90);
            Route(Contact.Route<HighContactRoute_Union>(), new[] { "1", "2", "3", "4", "5" });
        }
        Check(Contact.IntranetAccess, "A finished route grants intranet access (by " + Contact.IntranetGrantedBy?.defName + ")");
        CheckNow();
        Check(Contact.LineQuest?.State == QuestState.EndedSuccess, "The start quest succeeds once every route is resolved (" + Contact.LineQuest?.State + ")");
    }

    void Route(HighContactRoute route, string[] steps)
    {
        if (!Check(route != null, "Route exists")) return;
        string name = route.def.defName;
        CheckNow();
        Check(route.State == HighContactRouteState.Active && route.Step == steps[0], name + " opens at step " + steps[0] + " once its entry holds (" + route.Describe() + ")");
        foreach (string step in steps)
        {
            if (route.State != HighContactRouteState.Active) break;
            Check(route.Step == step, name + " is at step " + step + " (" + route.Step + ")");
            route.DebugSkipWait();
            CheckNow();
            Quest quest = route.StepQuest;
            if (Check(quest != null, name + " step " + step + " gives its quest (" + route.Describe() + ")"))
            {
                string description = quest.description.Resolve();
                Write("  [" + name + " " + step + "] " + quest.name + "\n" + description);
                Check(HasHangul(quest.name) && HasHangul(description) && !description.Contains('['), name + " step " + step + " quest text resolves in Korean");
            }
            Invoke(route, "DebugSucceedStep");
        }
        CheckNow();
        Check(route.State == HighContactRouteState.Completed, name + " completes after its last step (" + route.Describe() + ")");
    }

    // ---- Modern technology research, unbuildable aircraft, intranet computer --------------------------------------

    void ResearchAndBuilds()
    {
        ResearchProjectDef modern = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("HelodModernTech");
        if (!Check(modern != null, "The Modern Technology research exists")) return;
        Check(HasHangul(modern.LabelCap.ToString()), "Modern Technology research is Korean (" + modern.LabelCap + ")");
        ThingDef computer = DefDatabase<ThingDef>.GetNamed("HD_CrowsComputer");
        ThingDef fpv = DefDatabase<ThingDef>.GetNamed("HD_FPVDrone");
        Check(computer.researchPrerequisites?.SingleOrDefault() == modern, "The computer is built after Modern Technology");
        Check(fpv.researchPrerequisites?.SingleOrDefault() == modern, "The FPV drone is built after Modern Technology");
        RecipeDef raven = DefDatabase<RecipeDef>.AllDefs.FirstOrDefault(r => r.ProducedThingDef?.defName == "HD_RQ11Raven");
        Check(raven?.researchPrerequisite == modern, "The RQ-11 is made after Modern Technology (" + raven?.researchPrerequisite?.defName + ")");
        foreach (string name in new[] { "HD_MQ1Predator", "HD_CQ10BSnowGoose" })
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
            Check(!def.BuildableByPlayer && def.designationCategory == null, name + " cannot be built by the colony");
        }

        Check(computer.comps.OfType<CompProperties_TelegraphTable>().Any(c => c.intranet), "The computer carries the Vesenica intranet");
        Check(DefDatabase<ThingDef>.GetNamedSilentFail("HD_IntranetTerminal") == null, "The separate intranet terminal is gone");
    }

    // ---- SnowGoose company delivery ------------------------------------------------------------------------------

    void Delivery(Map home)
    {
        var companies = GameComponent_VesenicaCompanies.Instance;
        Check(VesenicaCompanyTermsDef.Terms.forwardDynamicsBaseFee == 20, "Forward Dynamics base delivery fee is 20 STL (" + VesenicaCompanyTermsDef.Terms.forwardDynamicsBaseFee + ")");
        int clothBefore = home.listerThings.ThingsOfDef(ThingDefOf.Cloth).Sum(t => t.stackCount);
        int parkedBefore = home.listerThings.AllThings.Count(t => t is Building_SnowGoose);
        var delivery = new VesenicaDelivery { mapId = home.uniqueID };
        delivery.items.Add(new ThingDefCountClass(ThingDefOf.Cloth, 50));
        companies.Deliver(delivery);
        SnowGooseFlight flight = home.listerThings.AllThings.OfType<SnowGooseFlight>().FirstOrDefault();
        if (!Check(flight != null, "A company CQ-10B SnowGoose flies the delivery in")) return;
        Check(flight.Cargo.Sum(t => t.stackCount) == 50, "It carries the order (" + flight.Cargo.ContentsString + ")");
        int start = Find.TickManager.TicksGame, landedAt = -1;
        for (int i = 0; i < 9000 && !flight.Destroyed; i++)
        {
            Find.TickManager.DoSingleTick();
            if (landedAt < 0 && !flight.Destroyed && flight.Cargo.Count == 0) landedAt = Find.TickManager.TicksGame;
        }
        int clothAfter = home.listerThings.ThingsOfDef(ThingDefOf.Cloth).Sum(t => t.stackCount);
        Write("  SnowGoose unloaded at +" + (landedAt - start) + ", gone at +" + (Find.TickManager.TicksGame - start) + " ticks");
        Check(landedAt > 0, "It lands and sets the cargo down");
        Check(clothAfter - clothBefore == 50, "The 50 cloth are on the map (" + (clothAfter - clothBefore) + ")");
        Check(flight.Destroyed, "It takes off again and leaves the map");
        Check(home.listerThings.AllThings.Count(t => t is Building_SnowGoose) == parkedBefore, "No parked SnowGoose is left behind");
    }

    // ---- Cold War line ------------------------------------------------------------------------------------------

    void ColdWarLine()
    {
        Check(Contact.StartLine(HighContactLine.ColdWar), "The Cold War line starts");
        Quest quest = Contact.LineQuest;
        Check(quest?.name == "불청객", "Cold War start quest is named 불청객 (" + quest?.name + ")");
        foreach (Faction f in new[] { GameComponent_HighContact.LowFaction, GameComponent_HighContact.EmpireFaction })
            if (f != null) SetGoodwill(f, 0);
        CheckNow();
        var expected = new Dictionary<Type, string> { { typeof(HighContactRoute_Low), "1C" }, { typeof(HighContactRoute_Empire), "3" }, { typeof(HighContactRoute_Union), "2C" } };
        foreach (HighContactRoute route in Contact.Routes)
            Check(route.State == HighContactRouteState.Active && route.Step == expected[route.GetType()],
                "Cold War " + route.def.defName + " opens without its condition at " + expected[route.GetType()] + " (" + route.Describe() + ")");
    }

    // ---- Vesenica settlement ------------------------------------------------------------------------------------

    void Settlement(Faction high, Map home)
    {
        Settlement settlement = Find.WorldObjects.Settlements.Where(s => s.Faction == high && !s.HasMap)
            .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(s.Tile, home.Tile)).FirstOrDefault();
        if (!Check(settlement != null, "A Vesenica settlement without a map exists")) return;
        SetGoodwill(high, -100);
        Check(high.HostileTo(Faction.OfPlayer), "Vesenica is hostile for the attack");
        Map map = GetOrGenerateMapUtility.GetOrGenerateMap(settlement.Tile, Find.World.info.initialMapSize, null);
        var defenders = map.mapPawns.SpawnedPawnsInFaction(high).ToList();
        int turrets = map.listerThings.AllThings.Count(t => t.def == ThingDefOf.Turret_MiniTurret);
        int mortars = map.listerThings.AllThings.Count(t => t.def.building?.IsMortar == true);
        Write("  settlement map " + map.Size + ": defenders " + defenders.Count + " (" + string.Join(", ", defenders.GroupBy(p => p.kindDef.defName).Select(g => g.Key + " " + g.Count()))
            + "), mini turrets " + turrets + ", mortars " + mortars + ", Vesenica buildings " + map.listerBuildings.allBuildingsNonColonist.Count(b => b.Faction == high));
        Check(defenders.Count >= 25, "The settlement holds a large garrison (" + defenders.Count + " ≥ 25)");
        Check(turrets >= 6, "The edge defence has at least 6 mini turrets (" + turrets + ")");
        Check(mortars >= 2, "The edge defence has at least 2 mortars (" + mortars + ")");

        // An attacker far from every defender draws a fire mission; one beside a defender does not.
        var fire = map.GetComponent<MapComponent_SettlementFireSupport>();
        var barrage = map.GetComponent<MapComponent_HelodMortarSupport>();
        IList strikes = Field<IList>(barrage, "strikes");
        Pawn attacker = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        // Open sky far from the garrison (shells do not go through a thick mountain roof).
        IntVec3 far = CellRect.WholeMap(map).ContractedBy(3).Cells.Where(c => c.Standable(map) && !c.Roofed(map))
            .OrderByDescending(c => defenders.Count == 0 ? 0 : defenders.Min(d => d.Position.DistanceToSquared(c))).First();
        GenSpawn.Spawn(attacker, far, map);
        Write("  attacker at " + far + ", roof " + (far.GetRoof(map)?.defName ?? "none") + ", nearest defender "
            + (defenders.Count == 0 ? -1f : defenders.Min(d => d.Position.DistanceTo(far))).ToString("F0") + ", nearest Vesenica building "
            + map.listerBuildings.allBuildingsNonColonist.Where(b => b.Faction == high).Select(b => b.Position.DistanceTo(far)).DefaultIfEmpty(-1f).Min().ToString("F0")
            + ", other faction pawns " + string.Join(", ", map.mapPawns.AllPawnsSpawned.Where(p => p.Faction != null && p.Faction != high && p.Faction != Faction.OfPlayer).Select(p => p.Faction.Name).Distinct()));
        int before = strikes.Count;
        for (int i = 0; i < 1600 && strikes.Count == before; i++) Find.TickManager.DoSingleTick();
        Check(strikes.Count > before, "An attacker far from the defenders draws off-map 155mm fire (" + (strikes.Count - before) + " barrage)");
        Check(Find.LetterStack.LettersListForReading.Any(l => l.Label.ToString() == "HD_SettlementFireSupport_Label".Translate().ToString()), "The incoming-artillery letter arrives");

        strikes.Clear();
        Pawn defender = map.mapPawns.SpawnedPawnsInFaction(high).FirstOrDefault();
        if (!Check(defender != null, "A defender is still on the map")) return;
        attacker.Position = CellFinder.RandomClosewalkCellNear(defender.Position, map, 2);
        attacker.Notify_Teleported();
        SetField(fire, "nextMissionTick", 0);
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        Check(strikes.Count == 0, "An attacker beside a defender draws no fire (" + strikes.Count + ")");
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>Runs the contact component's next check on the coming tick.</summary>
    void CheckNow()
    {
        SetField(Contact, "nextCheckTick", 0);
        Find.TickManager.DoSingleTick();
    }

    static void SetGoodwill(Faction faction, int goodwill)
    {
        // Relation kinds follow goodwill for these factions, so goodwill is changed the normal way.
        if (faction == null) return;
        int change = goodwill - faction.PlayerGoodwill;
        if (change != 0) Faction.OfPlayer.TryAffectGoodwillWith(faction, change, canSendMessage: false, canSendHostilityLetter: false);
    }

    static Thing Spawn(Map map, string defName)
    {
        ThingDef def = DefDatabase<ThingDef>.GetNamed(defName);
        Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
        thing.SetFaction(Faction.OfPlayer);
        IntVec3 cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 40, c =>
            GenAdj.OccupiedRect(c, Rot4.North, def.size).ExpandedBy(1).Cells.All(x => x.InBounds(map) && x.Standable(map) && x.GetEdifice(map) == null));
        GenSpawn.Spawn(thing, cell, map, Rot4.North, WipeMode.Vanish);
        return thing;
    }

    static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(target);

    static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(target, value);

    static void Invoke(object target, string name) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(target, null);
}
