using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace.Foundation;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.FocusMap;

// Actual 1.7 check of the focused engagement map: the other maps, the world, the storyteller and the quests stand
// still and their deadlines move, speed and view are held, and nothing stays stopped after a save and load, a lost
// team, a removed map or an emergency release. Ticks are run by hand from the first tick of the quicktest game.
public sealed class Checks : GameComponent
{
    static int phase, failures;
    static string output;
    public Checks(Game game) { }

    static void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    static bool Check(bool ok, string message) { Write((ok ? "PASS: " : "FAIL: ") + message); if (!ok) failures++; return ok; }
    static int Now => Find.TickManager.TicksGame;
    static void Ticks(int count) { for (int i = 0; i < count; i++) Find.TickManager.DoSingleTick(); }

    // Update, not tick: the checks run ticks themselves.
    public override void GameComponentUpdate()
    {
        if (phase < 0 || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting
            || !GenCommandLine.TryGetCommandLineArg("hdFocusMap", out output)) return;
        int current = phase;
        phase = -1;
        try
        {
            if (current == 0)
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 focus map checks\n");
                Find.TickManager.Pause();
                BeforeSave();
                GameDataSaveLoader.SaveGame("focusmap");
                phase = 1;
                GameDataSaveLoader.LoadGame("focusmap");
                return;
            }

            Find.TickManager.Pause();
            AfterLoad();
        }
        catch (Exception e) { failures++; Write("FAIL: aborted: " + e); Log.Error(e.ToString()); }
        Write("FAILURES: " + failures);
        Write("COMPLETE");
        Waylith.EngineApplication.Instance.Quit(0);
    }

    // ---- Helpers ----

    static Map Battlefield(Map home, int near)
    {
        if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, near, near + 20)) throw new Exception("no tile");
        var parent = (MapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
        parent.Tile = tile; parent.SetFaction(Faction.OfPlayer); Find.WorldObjects.Add(parent);
        return MapGenerator.GenerateMap(new IntVec3(100, 1, 100), parent, MapGeneratorDefOf.Encounter);
    }

    static Pawn Colonist(Map map)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(map.Center, map, 10), map);
        return pawn;
    }

    static List<Thing> Listed()
    {
        var things = new List<Thing>();
        foreach (string name in new[] { "tickListNormal", "tickListRare", "tickListLong" })
        {
            object list = AccessTools.Field(typeof(TickManager), name).GetValue(Find.TickManager);
            foreach (List<Thing> bucket in (List<List<Thing>>)AccessTools.Field(typeof(TickList), "thingLists").GetValue(list)) things.AddRange(bucket);
            things.AddRange((List<Thing>)AccessTools.Field(typeof(TickList), "thingsToRegister").GetValue(list));
        }
        return things;
    }

    static int ListedOn(Map map) => Listed().Count(t => t.Spawned && t.Map == map);
    static QueuedIncident Incident() => ((List<QueuedIncident>)AccessTools.Field(typeof(IncidentQueue), "queuedIncidents")
        .GetValue(Find.Storyteller.incidentQueue)).Last();

    // ---- Before the save ----

    static void BeforeSave()
    {
        Map home = Find.CurrentMap;
        Map field = Battlefield(home, 3);
        Pawn resident = home.mapPawns.FreeColonistsSpawned.First();
        Pawn fighter = Colonist(field);
        Current.Game.CurrentMap = home;
        Ticks(5);

        // Things that must wait.
        Plant plant = home.listerThings.ThingsInGroup(ThingRequestGroup.Plant).OfType<Plant>().First(p => p.Growth < 0.5f);
        Thing meal = ThingMaker.MakeThing(ThingDefOf.MealSimple);
        GenPlace.TryPlaceThing(meal, resident.Position, home, ThingPlaceMode.Near, out meal);
        CompRottable rot = meal.TryGetComp<CompRottable>();
        GameCondition condition = GameConditionMaker.MakeCondition(GameConditionDefOf.Eclipse, 60000);
        home.gameConditionManager.RegisterCondition(condition);
        Find.Storyteller.incidentQueue.Add(IncidentDefOf.RaidEnemy, Now + 1500, StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, home));
        QueuedIncident raid = Incident();
        Quest offer = Quest.MakeRaw(); offer.name = "Offer"; offer.acceptanceExpireTick = Now + 1500; offer.root = DefDatabase<QuestScriptDef>.AllDefs.First();
        Find.QuestManager.Add(offer);
        Pawn traveller = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        Caravan caravan = CaravanMaker.MakeCaravan(new[] { traveller }, Faction.OfPlayer, home.Tile, true);
        Ticks(1);

        int listedBefore = ListedOn(home);
        float growth = plant.Growth, rotBefore = rot.RotProgress, food = resident.needs.food.CurLevel, roadFood = traveller.needs.food.CurLevel;
        int weather = home.weatherManager.curWeatherAge, conditionLeft = condition.TicksLeft, raidLeft = raid.FireTick - Now, offerLeft = offer.TicksUntilExpiry;
        float fighterFood = fighter.needs.food.CurLevel;
        IntVec3 at = resident.Position;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;

        Check(Foundation.FocusMap.TryBegin(field), "An engagement starts on a generated map");
        Check(!Foundation.FocusMap.TryBegin(home), "A second engagement is refused");
        Check(Find.CurrentMap == field, "The view moves to the focus map");
        Check(Find.TickManager.CurTimeSpeed == TimeSpeed.Normal && Find.TickManager.TickRateMultiplier == 1f, "Speed drops to normal");
        Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
        Check(Find.TickManager.CurTimeSpeed == TimeSpeed.Normal, "A faster speed is refused");
        Find.TickManager.TogglePaused();
        Check(Find.TickManager.Paused, "Pausing is allowed by default");
        Current.Game.CurrentMap = home;
        Check(Find.CurrentMap == field, "Switching to another map is refused");
        CameraJumper.TryJumpAndSelect(resident);
        Check(Find.CurrentMap == field && !Find.Selector.IsSelected(resident), "Jumping to a pawn on another map is refused");
        CameraJumper.TryShowWorld();
        Check(Find.World.renderer.wantedMode == WorldRenderMode.None, "The world view is refused");
        Check(ListedOn(home) == 0, "Nothing on the home map is left in the tick lists");
        Thing late = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.TorchLamp), CellFinder.RandomClosewalkCellNear(home.Center, home, 20), home);
        int start = Now, date = Find.TickManager.TicksAbs;
        float hour = GenLocalDate.HourFloat(home);
        Need_Rest tired = fighter.needs.rest;
        tired.CurLevel = 0.9f; fighter.needs.food.CurLevel = fighterFood = 0.9f * fighter.needs.food.MaxLevel;
        float foodRate = fighter.needs.food.FoodFallPerTick;
        Ticks(3000);

        int moved = Find.TickManager.TicksAbs - date;
        Check(moved is >= 33 and <= 36, "50 seconds of fighting move the date by 50 seconds (" + moved + " ticks, " + (GenLocalDate.HourFloat(home) - hour).ToString("0.000") + " h)");
        float eaten = (fighterFood - fighter.needs.food.CurLevel) / (foodRate * 3000);
        Check(eaten is > 0.03f and < 0.16f, "Hunger grows about 12 times slower (" + eaten.ToString("0.000") + " of the usual)");
        Check(7200.ToStringTicksToPeriod() == "2분" && 5000.ToStringTicksToPeriod() == "1분 23초" && 300.ToStringTicksToPeriod() == "5초", "Periods read in minutes and seconds: " + 5000.ToStringTicksToPeriod());

        Check(Now - start == 3000, "The game clock runs on");
        Check(fighter.needs.food.CurLevel < fighterFood, "Pawns on the focus map live on");
        Check(resident.needs.food.CurLevel == food && resident.Position == at, "Home pawns stand still");
        Check(traveller.needs.food.CurLevel == roadFood, "The caravan stands still");
        Check(plant.Growth == growth && rot.RotProgress == rotBefore, "Plants do not grow and food does not rot at home");
        Check(home.weatherManager.curWeatherAge == weather, "Home weather stands still");
        Check(!raid.TriedToFire && offer.State == QuestState.NotYetAccepted, "A due raid and a due quest offer wait");
        Check(ListedOn(home) == 0, "A thing placed on the home map meanwhile waits too");

        Check(Foundation.FocusMap.End(), "The engagement ends");
        Check(!Foundation.FocusMap.Active && Find.CurrentMap == home, "The view returns home");
        Check(Math.Abs(GenLocalDate.HourFloat(home) - hour) < 0.05f, "The hour at home has not jumped");
        Check(5000.ToStringTicksToPeriod() != "1분 23초", "Periods read in hours again: " + 5000.ToStringTicksToPeriod());
        Check(raid.FireTick - Now == raidLeft, "The raid keeps its remaining time (" + (raid.FireTick - Now) + "/" + raidLeft + ")");
        Check(offer.TicksUntilExpiry == offerLeft, "The offer keeps its remaining time (" + offer.TicksUntilExpiry + "/" + offerLeft + ")");
        Check(condition.TicksLeft == conditionLeft, "The game condition keeps its remaining time (" + condition.TicksLeft + "/" + conditionLeft + ")");
        List<Thing> listed = Listed();
        Check(ListedOn(home) >= listedBefore && listed.Contains(late), "The home map is back in the tick lists (" + ListedOn(home) + ", was " + listedBefore + ")");
        Check(listed.Distinct().Count() == listed.Count, "Nothing is in the tick lists twice");
        Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
        Check(Find.TickManager.CurTimeSpeed == TimeSpeed.Superfast, "Speed is free again");
        Find.TickManager.Pause();
        date = Find.TickManager.TicksAbs;
        Ticks(200);
        Check(Find.TickManager.TicksAbs - date == 200, "The calendar runs at its usual pace again");
        Check(resident.needs.food.CurLevel < food && food - resident.needs.food.CurLevel < 0.05f, "Home pawns live on without catching up");

        // Without pausing.
        Foundation.FocusMap.TryBegin(field, new FocusMapOptions { allowPause = false });
        Find.TickManager.TogglePaused();
        Check(Find.TickManager.CurTimeSpeed == TimeSpeed.Normal, "An engagement without pausing cannot be paused");
        // Saved while it runs.
    }

    // ---- After the load ----

    static void AfterLoad()
    {
        Map field = Foundation.FocusMap.ActiveMap;
        if (!Check(field != null, "The engagement survives a save and load")) return;
        Map home = Find.Maps.First(m => m != field && m.IsPlayerHome);
        Pawn resident = home.mapPawns.FreeColonistsSpawned.First();
        Check(Find.CurrentMap == field && ListedOn(home) == 0, "The home map is stopped again after loading");
        float food = resident.needs.food.CurLevel;
        int date = Find.TickManager.TicksAbs;
        Ticks(300);
        Check(Find.TickManager.TicksAbs - date is >= 2 and <= 5, "The calendar stays slow after loading (" + (Find.TickManager.TicksAbs - date) + ")");
        Check(resident.needs.food.CurLevel == food, "Home pawns stand still after loading");

        foreach (Pawn pawn in field.mapPawns.FreeColonistsSpawned.ToList()) pawn.Kill(null);
        Ticks(200);
        Check(!Foundation.FocusMap.Active && ListedOn(home) > 0, "Losing every player pawn releases the other maps");

        Colonist(field);
        Foundation.FocusMap.TryBegin(field);
        Ticks(120);
        Check(Foundation.FocusMap.Active, "A new engagement runs");
        Current.Game.DeinitAndRemoveMap(field, false);
        Check(!Foundation.FocusMap.Active && Find.CurrentMap == home && ListedOn(home) > 0, "Removing the focus map releases the other maps");

        Map second = Battlefield(home, 5);
        Foundation.FocusMap.TryBegin(second);
        Ticks(2600);
        Check(!Foundation.FocusMap.Active, "An engagement no player pawn ever joins is released");
        Colonist(second);
        Foundation.FocusMap.TryBegin(second);
        Foundation.FocusMap.End(FocusMapEndReason.Emergency);
        int before = ListedOn(home);
        Ticks(60);
        Check(!Foundation.FocusMap.Active && before > 0, "The emergency release works");
    }
}
