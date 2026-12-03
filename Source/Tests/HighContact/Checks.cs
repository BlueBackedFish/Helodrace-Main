using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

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
        AircraftFerry(home);
        BackSlungLaunchers(home);
        ColdWarLine();
        Sites(high, home);
        Settlement(high, home);
    }

    // ---- Route sites (2026-11-27 revision) ----------------------------------------------------------------------

    void Sites(Faction high, Map home)
    {
        Hideout(home);
        Warehouse(home);
        // The station on open ground and, when the world has one nearby, on a hilly or mountainous tile.
        Station(high, home, false);
        Station(high, home, true);
    }

    static bool TryTile(Map home, bool rough, out PlanetTile tile)
    {
        Predicate<PlanetTile> wanted = rough
            ? t => Find.WorldGrid[t].hilliness == Hilliness.Mountainous || Find.WorldGrid[t].hilliness == Hilliness.LargeHills
            : t => HighContactSiteLayout.OpenTile(t);
        return TileFinder.TryFindNewSiteTile(out tile, home.Tile, 2, 30, validator: wanted);
    }

    Map SiteMap(string partName, Faction faction, PlanetTile tile, Action<SitePart> fill = null)
    {
        Site site = SiteMaker.MakeSite(DefDatabase<SitePartDef>.GetNamed(partName), tile, faction);
        fill?.Invoke(site.parts[0]);
        Find.WorldObjects.Add(site);
        return GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, new IntVec3(200, 1, 200), null);
    }

    /// <summary>Writes the cells round <paramref name="center"/> to the evidence folder as text, north up.</summary>
    void Dump(Map map, IntVec3 center, int radius, string name)
    {
        var lines = new List<string>();
        for (int z = center.z + radius; z >= center.z - radius; z--)
        {
            var row = new System.Text.StringBuilder();
            for (int x = center.x - radius; x <= center.x + radius; x++)
            {
                IntVec3 c = new IntVec3(x, 0, z);
                if (!c.InBounds(map)) { row.Append(' '); continue; }
                Pawn pawn = c.GetFirstPawn(map);
                Building edifice = c.GetEdifice(map);
                char ch = pawn != null ? (pawn.Faction == Faction.OfPlayer ? 'P' : pawn.IsPrisoner ? 'C' : 'o')
                    : edifice is Building_Door ? '+'
                    : edifice?.def == ThingDefOf.Wall ? (edifice.Stuff == ThingDefOf.Steel ? 'W' : '#')
                    : edifice?.def.building?.isNaturalRock == true ? 'r'
                    : edifice != null ? 'b'
                    : c.GetThingList(map).Any(t => t.def.category == ThingCategory.Item) ? 'i'
                    : c.GetTerrain(map).IsWater ? '~'
                    : c.Roofed(map) ? ',' : '.';
                row.Append(ch);
            }
            lines.Add(row.ToString());
        }
        File.WriteAllLines(Path.Combine(output, name + ".txt"), lines);
    }

    static int NaturalRockOrDeepRoof(Map map, CellRect rect) =>
        rect.ClipInsideMap(map).Cells.Count(c => c.GetEdifice(map) is { def.building.isNaturalRock: true } || c.GetRoof(map) is { isThickRoof: true });

    void Hideout(Map home)
    {
        Faction gang = OutlawGangReplacement.GangFaction();
        Faction high = GameComponent_HighContact.HighFaction;
        PlanetTile tile = PlanetTile.Invalid;
        if (!Check(gang != null && TryTile(home, false, out tile), "LOW hideout: gang faction and a site tile")) return;
        Pawn contact = PawnGenerator.GeneratePawn(new PawnGenerationRequest(high.def.basicMemberKind ?? PawnKindDefOf.Villager, high,
            PawnGenerationContext.NonPlayer, tile, forceGenerateNewPawn: true));
        contact.guest.SetGuestStatus(gang, GuestStatus.Prisoner);
        Map map = SiteMap("HD_HighContactLow_Hideout", null, tile, part =>
        {
            part.things = new ThingOwner<Pawn>(part, true, LookMode.Deep);
            part.things.TryAdd(contact);
        });
        var outlaws = map.mapPawns.SpawnedPawnsInFaction(gang).Where(p => p != contact).ToList();
        Dump(map, contact.Spawned ? contact.Position : map.Center, 30, "hideout");
        // Plank buildings only: the map's ancient ruins have walls and doors of their own.
        var walls = map.listerThings.ThingsOfDef(ThingDefOf.Wall).Where(w => w.Stuff == ThingDefOf.WoodLog).ToList();
        var doors = map.listerThings.AllThings.OfType<Building_Door>().Where(d => d.Stuff == ThingDefOf.WoodLog).ToList();
        Write("  hideout: outlaws " + outlaws.Count + ", walls " + walls.Count + ", doors " + doors.Count
            + ", faction-owned buildings " + map.listerBuildings.allBuildingsNonColonist.Count(b => b.Faction != null));
        Check(outlaws.Count >= 9 && outlaws.Count <= 11, "The hideout holds 9~11 outlaws (" + outlaws.Count + ")");
        Check(doors.Count == 4, "Four buildings, one door each (" + doors.Count + ")");
        Check(map.listerBuildings.allBuildingsNonColonist.All(b => b.Faction == null), "No hideout building belongs to a faction");
        Check(contact.Spawned && contact.GetRoom()?.PsychologicallyOutdoors == false, "The contact is inside a building");
        Building_Door cellDoor = doors.FirstOrDefault(d => contact.Spawned
            && GenAdj.CellsAdjacentCardinal(d).Any(c => c.InBounds(map) && c.GetRoom(map) == contact.GetRoom()));
        if (Check(cellDoor != null && outlaws.Count > 0, "The cell door is found"))
        {
            Pawn colonist = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            GenSpawn.Spawn(colonist, CellFinder.RandomClosewalkCellNear(cellDoor.Position, map, 6), map);
            Check(!cellDoor.PawnCanOpen(outlaws[0]), "An outlaw cannot open the cell door");
            Check(cellDoor.PawnCanOpen(colonist), "A colonist can open the cell door");
            Check(doors.Where(d => d != cellDoor).All(d => d.PawnCanOpen(outlaws[0])), "Outlaws open the other doors");
            int before = gang.PlayerGoodwill;
            foreach (Thing wall in walls.Take(3).ToList())
                wall.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 15f, instigator: colonist));
            cellDoor.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 15f, instigator: colonist));
            Check(gang.PlayerGoodwill == before, "Shooting hideout buildings costs no Association goodwill (" + before + " -> " + gang.PlayerGoodwill + ")");
            colonist.Destroy();
        }

        Current.Game.DeinitAndRemoveMap(map, false);
    }

    void Warehouse(Map home)
    {
        if (!Check(TryTile(home, false, out PlanetTile tile), "Empire warehouse: a site tile")) return;
        var cargo = new List<ThingDefCountClass>
        {
            new ThingDefCountClass(DefDatabase<ThingDef>.GetNamed("HD_ElectronicComponent"), 184),
            new ThingDefCountClass(DefDatabase<ThingDef>.GetNamed("HD_AluminiumAlloy"), 119),
        };
        Map map = SiteMap("HD_HighContactEmpire_Warehouse", null, tile, part =>
        {
            part.things = new ThingOwner<Thing>(part, false);
            foreach (ThingDefCountClass entry in cargo)
            {
                int left = entry.count;
                while (left > 0)
                {
                    Thing stack = ThingMaker.MakeThing(entry.thingDef);
                    stack.stackCount = Math.Min(left, entry.thingDef.stackLimit);
                    left -= stack.stackCount;
                    part.things.TryAdd(stack, false);
                }
            }
        });
        int shelves = map.listerThings.ThingsOfDef(ThingDefOf.Shelf).Count;
        Thing anyCargo = map.listerThings.ThingsOfDef(cargo[0].thingDef).FirstOrDefault();
        Dump(map, anyCargo?.Position ?? map.Center, 25, "warehouse");
        // The hall's walls round the shelving; steel ruins nearby are left out.
        var shelfList = map.listerThings.ThingsOfDef(ThingDefOf.Shelf);
        IntVec3 middle = shelfList.Count == 0 ? IntVec3.Invalid
            : new IntVec3((shelfList.Min(t => t.Position.x) + shelfList.Max(t => t.Position.x)) / 2, 0, (shelfList.Min(t => t.Position.z) + shelfList.Max(t => t.Position.z)) / 2);
        var steelWalls = !middle.IsValid ? new List<Thing>() : map.listerThings.ThingsOfDef(ThingDefOf.Wall)
            .Where(w => w.Stuff == ThingDefOf.Steel && Math.Abs(w.Position.x - middle.x) <= 11 && Math.Abs(w.Position.z - middle.z) <= 9).ToList();
        CellRect hall = steelWalls.Count == 0 ? CellRect.Empty : CellRect.FromLimits(steelWalls.Min(w => w.Position.x), steelWalls.Min(w => w.Position.z),
            steelWalls.Max(w => w.Position.x), steelWalls.Max(w => w.Position.z));
        Write("  warehouse " + hall + ": shelves " + shelves + ", rock/deep roof cells " + NaturalRockOrDeepRoof(map, hall));
        Check(hall.Width == 21 && hall.Height == 15, "The warehouse is 21x15 (" + hall.Width + "x" + hall.Height + ")");
        Check(shelves >= 10, "The warehouse has shelf rows (" + shelves + ")");
        foreach (ThingDefCountClass entry in cargo)
        {
            int have = map.listerThings.ThingsOfDef(entry.thingDef).Sum(t => t.stackCount);
            Check(have >= entry.count, "The warehouse holds the " + entry.thingDef.defName + " (" + have + "/" + entry.count + ")");
        }

        Check(NaturalRockOrDeepRoof(map, hall.ExpandedBy(3)) == 0, "No rock or mountain roof in or round the warehouse");
        Current.Game.DeinitAndRemoveMap(map, false);
    }

    void Station(Faction high, Map home, bool rough)
    {
        if (!TryTile(home, rough, out PlanetTile tile))
        {
            Write("  (no " + (rough ? "hilly" : "open") + " tile near home for the station check)");
            return;
        }

        Map map = SiteMap("HD_HighContactUnion_Station", high, tile);
        CellRect station = map.GetComponent<MapComponent_HighContactUnionStation>()?.Station ?? CellRect.Empty;
        int computers = map.listerThings.AllThings.Count(t => t is Building_CrowsComputer);
        int turrets = map.listerThings.AllThings.Count(t => t is Building_Crows);
        int generators = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("ChemfuelPoweredGenerator")).Count;
        int consoles = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("HD_HighContactUnion_SignalConsole")).Count;
        int sandbags = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Sandbags")).Count;
        int doors = map.listerThings.AllThings.Count(t => t is Building_Door);
        int rock = NaturalRockOrDeepRoof(map, station.ExpandedBy(4));
        bool edge = station.Area > 0 && station.ExpandedBy(1).EdgeCells.Any(c => c.InBounds(map) && c.Standable(map)
            && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors)));
        string label = rough ? "Station (" + Find.WorldGrid[tile].hilliness + ")" : "Station (open)";
        Write("  " + label + " " + station + ": computers " + computers + ", CROWS " + turrets + ", generators " + generators
            + ", consoles " + consoles + ", sandbags " + sandbags + ", doors " + doors + ", rock/deep roof " + rock
            + ", guards " + map.mapPawns.SpawnedPawnsInFaction(high).Count);
        Check(station.Width >= 31 && station.Width <= 37 && station.Height >= 25 && station.Height <= 31, label + ": wall size in range");
        Check(computers == 4 && turrets == 4, label + ": four CROWS II with four computers (" + turrets + ", " + computers + ")");
        Check(generators == 2 && consoles == 1, label + ": two generators and the signal console (" + generators + ", " + consoles + ")");
        Check(sandbags >= 8, label + ": at least two sandbag posts (" + sandbags + " sandbags)");
        Check(rock == 0, label + ": no rock or mountain roof in or round the station (" + rock + ")");
        Check(edge, label + ": the station reaches the map edge");
        var powered = map.listerThings.AllThings.Where(t => t is Building_CrowsComputer || t is Building_Crows).ToList();
        Check(powered.All(t => t.TryGetComp<CompPowerTrader>() is not { } p || p.PowerNet != null),
            label + ": computers and CROWS II are on the power net");
        Current.Game.DeinitAndRemoveMap(map, false);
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
        foreach (string key in new[] { "HD_HighContact_FlyoverLabel", "HD_HighContact_FlyoverTextColdWar", "HD_HighContactRoute_Low_Step_1", "HD_HighContactRoute_Empire_Step_3",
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
        bool empire = ModsConfig.RoyaltyActive && GameComponent_HighContact.EmpireFaction != null;
        if (empire) SetGoodwill(GameComponent_HighContact.EmpireFaction, 90);
        else Check(false, "Royalty Empire is available for the Empire route");
        Faction union = Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.def.defName == GameComponent_HighContact.UnionFactionDefName && !f.defeated);
        if (Check(union != null, "An outlander union exists")) SetGoodwill(union, 90);

        // Every route's steps and quest texts, each on a fresh common line: completing one closes the others.
        string[] all = { "1", "2", "3", "4", "5" };
        Route(Contact.Route<HighContactRoute_Low>(), all, complete: true);
        Check(Contact.IntranetAccess, "A finished route grants intranet access (by " + Contact.IntranetGrantedBy?.defName + ")");
        if (empire)
        {
            Contact.StartLine(HighContactLine.Common);
            Route(Contact.Route<HighContactRoute_Empire>(), all, complete: true);
        }
        if (union != null)
        {
            Contact.StartLine(HighContactLine.Common);
            Route(Contact.Route<HighContactRoute_Union>(), all, complete: true);
        }

        Exclusive(empire, union != null);
    }

    /// <summary>One route completing closes the others, except an outlander union route that already holds the investment.</summary>
    void Exclusive(bool empire, bool union)
    {
        Check(Contact.StartLine(HighContactLine.Common), "Exclusive: the common line restarts");
        HighContactRoute_Low low = Contact.Route<HighContactRoute_Low>();
        HighContactRoute_Empire emp = Contact.Route<HighContactRoute_Empire>();
        HighContactRoute_Union uni = Contact.Route<HighContactRoute_Union>();
        if (union) Route(uni, new[] { "1", "2" }, complete: false);
        Check(!union || uni.HasInvested && uni.Step == "3", "Exclusive: the union route holds the investment at step 3 (" + uni?.Describe() + ")");
        Quest empireQuest = null;
        if (empire)
        {
            Route(emp, new[] { "1" }, complete: false);
            emp.DebugSkipWait();
            CheckNow();
            empireQuest = emp.StepQuest;
            Check(empireQuest != null, "Exclusive: the Empire route has a step quest running (" + emp.Describe() + ")");
        }
        if (union)
        {
            uni.DebugSkipWait();
            CheckNow();
        }
        Quest unionQuest = uni?.StepQuest;
        Check(!union || unionQuest != null, "Exclusive: the union route has its wiretap quest running (" + uni?.Describe() + ")");

        Route(low, new[] { "1", "2", "3", "4", "5" }, complete: true);
        if (empire)
        {
            Check(emp.State == HighContactRouteState.Superseded, "Exclusive: the Empire route closes once the LOW route made contact (" + emp.Describe() + ")");
            Check(empireQuest.State != QuestState.Ongoing && emp.StepQuest == null, "Exclusive: the Empire step quest ends with it (" + empireQuest.State + ")");
            Check(HasHangul(emp.StatusLine()), "Exclusive: the closed route's status line is Korean: " + emp.StatusLine());
        }
        if (!union) return;

        Check(uni.State == HighContactRouteState.Active && uni.Step == HighContactRoute_Union.PayoutStep,
            "Exclusive: the invested union route waits to pay out (" + uni.Describe() + ")");
        Check(unionQuest.State != QuestState.Ongoing && uni.StepQuest == null, "Exclusive: the wiretap quest is dropped (" + unionQuest.State + ")");
        Check(HasHangul(uni.StatusLine()) && !uni.StatusLine().Contains("Step_"), "Exclusive: payout status line is Korean: " + uni.StatusLine());
        CheckNow();
        Check(uni.State == HighContactRouteState.Active, "Exclusive: no payout before the wait runs out");
        Check(Contact.LineQuest?.State == QuestState.Ongoing, "Exclusive: the start quest waits for the payout (" + Contact.LineQuest?.State + ")");
        Map map = Find.AnyPlayerHomeMap;
        int pods = map.listerThings.AllThings.Count(t => t is Skyfaller);
        uni.DebugSkipWait();
        CheckNow();
        Check(uni.State == HighContactRouteState.Completed, "Exclusive: the union route completes with the payout (" + uni.Describe() + ")");
        Check(map.listerThings.AllThings.Count(t => t is Skyfaller) > pods, "Exclusive: the share arrives by drop pod");
        CheckNow();
        Check(Contact.LineQuest?.State == QuestState.EndedSuccess, "Exclusive: the start quest succeeds once every route is resolved (" + Contact.LineQuest?.State + ")");

        // Without an investment the union route just closes.
        Contact.StartLine(HighContactLine.Common);
        uni = Contact.Route<HighContactRoute_Union>();
        Route(uni, new[] { "1" }, complete: false);
        Route(Contact.Route<HighContactRoute_Low>(), new[] { "1", "2", "3", "4", "5" }, complete: true);
        Check(uni.State == HighContactRouteState.Superseded, "Exclusive: an uninvested union route closes (" + uni.Describe() + ")");
    }

    void Route(HighContactRoute route, string[] steps, bool complete)
    {
        if (!Check(route != null, "Route exists")) return;
        string name = route.def.defName;
        CheckNow();
        Check(route.State == HighContactRouteState.Active && route.Step == steps[0], name + " is open at step " + steps[0] + " (" + route.Describe() + ")");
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
        if (!complete) return;
        CheckNow();
        Check(route.State == HighContactRouteState.Completed, name + " completes after its last step (" + route.Describe() + ")");
        Check(Contact.Routes.All(r => r.IsResolved || r.Step == HighContactRoute_Union.PayoutStep),
            name + " completing resolves every other route: " + string.Join(", ", Contact.Routes.Select(r => r.Describe())));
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

    // ---- Loomwing aircraft fly in and land on their marked spots -------------------------------------------------

    void AircraftFerry(Map home)
    {
        var terms = VesenicaCompanyTermsDef.Terms;
        Check(terms.loomwing.landingSpots && !terms.halberd.landingSpots, "Loomwing orders take landing spots; Halberd orders do not");
        var lots = new Dictionary<ThingDef, int> { { ThingDef.Named("HD_MQ1Predator"), 1 }, { ThingDef.Named("HD_CQ10BSnowGoose"), 2 } };
        Check(GameComponent_VesenicaCompanies.OrderedAircraft(TelegraphCompany.Loomwing, lots).Count == 3, "Each ordered aircraft needs its own landing spot");
        int mq1Before = home.listerThings.AllThings.Count(t => t is Building_Mq1);
        int gooseBefore = home.listerThings.AllThings.Count(t => t is Building_SnowGoose);
        IntVec3 Spot(ThingDef def, Rot4 rot, IntVec3 near)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(near, 40f, true))
                if (SnowGoose.PadFree(home, c, rot, def.Size) && !GenAdj.OccupiedRect(c, rot, def.Size).Any(x => home.fogGrid.IsFogged(x))) return c;
            return IntVec3.Invalid;
        }
        ThingDef mqDef = ThingDef.Named("HD_MQ1Predator"), gooseDef = ThingDef.Named("HD_CQ10BSnowGoose");
        IntVec3 mqSpot = Spot(mqDef, Rot4.North, home.Center);
        IntVec3 gooseSpot = Spot(gooseDef, Rot4.East, home.Center + new IntVec3(0, 0, -20));
        if (!Check(mqSpot.IsValid && gooseSpot.IsValid, "Open landing spots exist on the test map")) return;
        var delivery = new VesenicaDelivery { company = TelegraphCompany.Loomwing, mapId = home.uniqueID };
        delivery.landings.Add(new VesenicaLanding { def = mqDef, cell = mqSpot, rotation = Rot4.North });
        delivery.landings.Add(new VesenicaLanding { def = gooseDef, cell = gooseSpot, rotation = Rot4.East });
        GameComponent_VesenicaCompanies.Instance.Deliver(delivery);
        Check(home.listerThings.AllThings.OfType<PredatorUav>().Any() && home.listerThings.AllThings.OfType<SnowGooseFlight>().Any(),
            "Both aircraft fly in");
        int start = Find.TickManager.TicksGame;
        for (int i = 0; i < 20000; i++)
        {
            Find.TickManager.DoSingleTick();
            if (home.listerThings.AllThings.Count(t => t is Building_Mq1) > mq1Before
                && home.listerThings.AllThings.Count(t => t is Building_SnowGoose) > gooseBefore) break;
        }
        Write("  ferry flights parked after " + (Find.TickManager.TicksGame - start) + " ticks");
        Building_Mq1 mq1 = home.listerThings.AllThings.OfType<Building_Mq1>().FirstOrDefault(b => b.Position == mqSpot);
        Building_SnowGoose goose = home.listerThings.AllThings.OfType<Building_SnowGoose>().FirstOrDefault(b => b.Position == gooseSpot);
        Check(mq1 != null && mq1.Faction == Faction.OfPlayer && mq1.Rotation == Rot4.North, "The MQ-1C parks on its marked spot as a colony aircraft");
        Check(goose != null && goose.Faction == Faction.OfPlayer && goose.Rotation == Rot4.East, "The CQ-10B parks on its marked spot and facing as a colony aircraft (spot " + gooseSpot + "; parked "
            + string.Join(", ", home.listerThings.AllThings.OfType<Building_SnowGoose>().Select(b => b.Position + " " + b.Rotation + " " + b.Faction?.Name)) + ")");
        Check(mq1 == null || mq1.Fuel.Fuel == 0f, "A ferried aircraft arrives with an empty tank");
        mq1?.Destroy();
        goose?.Destroy();
    }

    // ---- Launchers slung on the back (Docs/BackSlungLaunchers.md) --------------------------------------------------

    void BackSlungLaunchers(Map home)
    {
        foreach (string name in new[] { "HD_Gun_M9A1_Weapon", "HD_Gun_M47_Dragon", "HD_Gun_FGM148_Javelin", "HD_Gun_M79_Weapon" })
            Check(ThingDef.Named(name).GetCompProperties<CompProperties_BackSlung>() != null, name + " is carried slung on the back");
        foreach (string job in new[] { BackSlung.ReadyJob, BackSlung.StowJob, BackSlung.TakeJob })
            Check(DefDatabase<JobDef>.GetNamedSilentFail(job) != null, "JobDef " + job + " loaded");
        Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        IntVec3 at = CellFinder.RandomClosewalkCellNear(home.Center, home, 8);
        GenSpawn.Spawn(pawn, at, home);
        pawn.equipment.DestroyAllEquipment();
        ThingWithComps rifle = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("HD_Gun_M16A2_Weapon"));
        pawn.equipment.AddEquipment(rifle);
        Thing javelin = GenSpawn.Spawn(ThingDef.Named("HD_Gun_FGM148_Javelin"), at, home);
        Check(BackSlung.TakeFailure(pawn, javelin) == null && BackSlung.Take(pawn, javelin), "A colonist slings the M98A2 CLU on the back");
        Check(BackSlung.SlungOn(pawn)?.parent == javelin && pawn.equipment.Primary == rifle, "The launcher rides on the back while the rifle stays in hand");
        Thing second = GenSpawn.Spawn(ThingDef.Named("HD_Gun_M79_Weapon"), at, home);
        Check(BackSlung.TakeFailure(pawn, second) != null, "Only one launcher is carried on the back");
        second.Destroy();
        int deploy = javelin.TryGetComp<CompBackSlung>().Props.deployTicks;
        pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(BackSlung.ReadyJob), javelin), JobTag.Misc);
        int start = Find.TickManager.TicksGame;
        for (int i = 0; i < deploy * 3 && pawn.equipment.Primary != javelin; i++) Find.TickManager.DoSingleTick();
        int took = Find.TickManager.TicksGame - start;
        Write("  M98A2 CLU readied after " + took + " ticks (deploy " + deploy + ")");
        Check(pawn.equipment.Primary == javelin && took >= deploy, "Readying the launcher takes its deploy time and puts it in hand");
        Check(pawn.inventory.innerContainer.Contains(rifle), "The rifle is slung while the launcher is up");
        pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(BackSlung.StowJob), javelin), JobTag.Misc);
        for (int i = 0; i < 1000 && pawn.equipment.Primary != rifle; i++) Find.TickManager.DoSingleTick();
        Check(pawn.equipment.Primary == rifle && BackSlung.SlungOn(pawn)?.parent == javelin, "Slinging the launcher again brings the rifle back");
        pawn.Destroy();
        BackSlungAi(home);
    }

    void BackSlungAi(Map home)
    {
        Faction low = Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.def.defName == "HD_HelodCivilLowFaction" && f.HostileTo(Faction.OfPlayer))
            ?? Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => !f.IsPlayer && !f.Hidden && f.HostileTo(Faction.OfPlayer) && f.def.humanlikeFaction);
        if (!Check(low != null, "A hostile humanlike faction exists for the launcher AI check")) return;
        Pawn gunner = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("HD_GW_HelodBazooka"), low));
        CompBackSlung slung = BackSlung.SlungOn(gunner);
        Check(slung?.parent.def.defName == "HD_Gun_M9A1_Weapon", "A generated bazooka gunner carries the M9A1 on the back");
        Check(gunner.equipment.Primary?.def.defName == "HD_Gun_M1A1Carbine_Weapon", "and an M1A1 carbine in hand (" + gunner.equipment.Primary?.def.defName + ")");
        if (slung == null) return;
        IntVec3 at = CellFinder.RandomClosewalkCellNear(home.Center, home, 8);
        GenSpawn.Spawn(gunner, at, home);
        IntVec3 wallCell = IntVec3.Invalid;
        foreach (IntVec3 c in GenRadial.RadialCellsAround(at, 14f, false))
            if (c.DistanceTo(at) >= 10f && c.Standable(home) && c.GetFirstBuilding(home) == null) { wallCell = c; break; }
        if (!Check(wallCell.IsValid, "A cell for a target wall exists")) { gunner.Destroy(); return; }
        Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog), wallCell, home);
        wall.SetFaction(Faction.OfPlayer);
        Check(BackSlungAI.Worth(slung, gunner, wall), "A colony building in range is worth the launcher");
        Pawn lone = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        GenSpawn.Spawn(lone, CellFinder.RandomClosewalkCellNear(wallCell, home, 2), home);
        Check(!BackSlungAI.Worth(slung, gunner, lone), "A lone colonist is not worth the launcher");
        lone.Destroy();
        gunner.mindState.enemyTarget = wall;
        Job ready = BackSlungAI.JobFor(gunner);
        Check(ready?.def.defName == BackSlung.ReadyJob, "The gunner readies the launcher against the building (" + ready?.def.defName + ")");
        if (ready != null) gunner.jobs.StartJob(ready, JobCondition.InterruptForced);
        for (int i = 0; i < 600 && gunner.equipment.Primary?.def.defName != "HD_Gun_M9A1_Weapon"; i++) Find.TickManager.DoSingleTick();
        Check(gunner.equipment.Primary?.def.defName == "HD_Gun_M9A1_Weapon", "After the deploy time the M9A1 is in hand");
        gunner.mindState.enemyTarget = null;
        wall.Destroy();
        Job stow = null;
        for (int i = 0; i < 1200 && stow == null && !gunner.Destroyed; i++)
        {
            Find.TickManager.DoSingleTick();
            if (i % 60 == 0 && gunner.Spawned) stow = BackSlungAI.JobFor(gunner);
        }
        Check(stow?.def.defName == BackSlung.StowJob, "With nothing worth it the gunner slings the launcher again (" + stow?.def.defName + ")");
        if (!gunner.Destroyed) gunner.Destroy();
    }

    // ---- SnowGoose company delivery ------------------------------------------------------------------------------

    void Delivery(Map home)
    {
        var companies = GameComponent_VesenicaCompanies.Instance;
        Check(VesenicaCompanyTermsDef.Terms.forwardDynamics.baseFee == 20, "Forward Dynamics base delivery fee is 20 STL (" + VesenicaCompanyTermsDef.Terms.forwardDynamics.baseFee + ")");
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

        VesenicaCompanyTermsDef terms = VesenicaCompanyTermsDef.Terms;
        Check(terms.halberd.catalog.Count == 6 && terms.halberd.catalog.All(i => i.thing != null && i.price > 0), "Halberd Aerospace sells six priced missiles and launchers");
        Check(terms.loomwing.catalog.Count == 2 && terms.loomwing.catalog.All(i => i.thing != null && i.thing.Minifiable), "Loomwing sells two aircraft that ship crated");
        Check(!DefDatabase<RecipeDef>.AllDefs.Any(r => r.products.Any(p => terms.halberd.catalog.Any(i => i.thing == p.thingDef))), "No recipe makes a Halberd catalog item");
        Check(GameComponent_VesenicaCompanies.GoodsCost(TelegraphCompany.HalberdAerospace, new Dictionary<ThingDef, int> { { terms.halberd.catalog[0].thing, 2 } })
            == terms.halberd.catalog[0].price * 2, "A fixed catalog price is charged per lot");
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
