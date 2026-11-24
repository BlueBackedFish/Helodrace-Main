using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Helodrace.Recon;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Tests.Recon;

// Actual 1.7 check, run in Korean: post placement on the approach line, the
// reconnaissance-in-force visit/withdraw and camp-damage rules, the aircraft
// rule both ways, and the translated payment letters.
public sealed class Checks : GameComponent
{
    bool started; string output;
    public Checks(Game game) { }
    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    void Check(bool ok, string message) { if (!ok) throw new Exception(message); Write("PASS: " + message); }
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdRecon", out output)) return;
        started = true;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 recon checks\n");
        try
        {
            Find.TickManager.Pause();
            Run();
            Write("COMPLETE");
        }
        catch (Exception e) { Write("FAIL: " + e); Log.Error(e.ToString()); }
        Waylith.EngineApplication.Instance.Quit(0);
    }

    void Run()
    {
        Map home = Find.CurrentMap;
        Check(LanguageDatabase.activeLanguage.folderName.StartsWith("Korean"), "Running in " + LanguageDatabase.activeLanguage.folderName);
        var injections = LanguageDatabase.activeLanguage.defInjections.Where(p => p.defType == typeof(QuestScriptDef))
            .SelectMany(p => p.injections).Where(e => e.Key.StartsWith("HD_Recon_")).ToList();
        foreach (var injection in injections) Write($"  injection {injection.Key}: injected={injection.Value.injected}");
        Check(injections.Count == 16 && injections.All(e => e.Value.injected), "All recon quest translations are injected (" + injections.Count(e => e.Value.injected) + "/" + injections.Count + ")");
        foreach (string defName in new[] { "HD_Recon_Covert", "HD_Recon_InForce" })
        {
            QuestNode_GiveRewards rewards = Nodes(DefDatabase<QuestScriptDef>.GetNamed(defName).root).OfType<QuestNode_GiveRewards>().Single();
            string label = rewards.customLetterLabel.ToString(), text = rewards.customLetterText.ToString();
            Check(HasHangul(label) && HasHangul(text), defName + " payment letter is translated: " + label + " / " + text.Replace("\n", " "));
        }

        // Reconnaissance in force: too much damage to the camp's structures fails it.
        var (quest, part, map) = Start("HD_Recon_InForce", home, false);
        List<Pawn> team = Team(map, out IntVec3 entry);
        Step(part);
        CheckPlacement(part, map, entry);
        var zone = map.GetComponent<MapComponent_HDReconZone>();
        foreach (Building building in map.listerThings.AllThings.OfType<Building>().Where(b => b.Faction == part.site.Faction).ToList())
        {
            if (zone.CampDamage > part.maxCampDamage) break;
            if (!building.Destroyed) building.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 150f, 0f, -1f, team[0]));
        }
        Write("Camp structure damage " + zone.CampDamage);
        Check(zone.CampDamage > part.maxCampDamage, "Player damage to camp structures is counted");
        Step(part);
        Check(quest.State == QuestState.EndedFailed, "Too much damage to the camp fails reconnaissance in force");

        // Reconnaissance in force: draw the response, reach the post once, pull back.
        (quest, part, map) = Start("HD_Recon_InForce", home, false);
        team = Team(map, out entry);
        Step(part);
        CheckPlacement(part, map, entry);
        team[0].mindState.lastAttackTargetTick = Find.TickManager.TicksGame + 1;
        Step(part);
        Check(Field<int>(part, "responseTick") >= 0, "Firing draws the camp's response");
        Move(team[1], part.ZoneCenter, map);
        Step(part);
        Check(Field<bool>(part, "visited"), "Reaching the post once marks it visited");
        Check(quest.State == QuestState.Ongoing, "The mission waits for the team to pull back");
        foreach (Pawn pawn in team) Move(pawn, entry, map);
        int letters = Find.LetterStack.LettersListForReading.Count;
        Step(part);
        Check(quest.State == QuestState.EndedSuccess, "Pulling back after the visit completes reconnaissance in force");
        CheckRewardLetter(letters, "끌어낸 뒤 물러났습니다");

        // Covert: an aircraft over the site breaks the client's terms when they are not allowed.
        (quest, part, map) = Start("HD_Recon_Covert", home, false);
        Drone(map, home);
        Step(part);
        Check(quest.State == QuestState.EndedFailed, "A drone over the site fails a mission that forbids aircraft");

        // Covert: an allowed drone alone keeps watch and is not detected.
        (quest, part, map) = Start("HD_Recon_Covert", home, true);
        Drone(map, home);
        Step(part);
        Check(part.ZoneCenter.IsValid, "The post is marked once the drone is over the site");
        letters = Find.LetterStack.LettersListForReading.Count;
        for (int i = 0; i < 130 && quest.State == QuestState.Ongoing; i++) Step(part);
        Check(quest.State == QuestState.EndedSuccess, "An allowed drone over the site completes the covert hold");
        CheckRewardLetter(letters, "들키지 않고");
    }

    (Quest, QuestPart_HDRecon, Map) Start(string defName, Map home, bool aircraftAllowed)
    {
        var script = DefDatabase<QuestScriptDef>.GetNamed(defName);
        var slate = new Slate();
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(home));
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
        string description = quest.description.Resolve();
        Write("  " + quest.name + "\n" + description);
        Check(!description.Contains('[') && HasHangul(description), defName + " description resolves in Korean, with the aircraft rule");
        QuestPart_HDRecon part = quest.PartsListForReading.OfType<QuestPart_HDRecon>().Single();
        Check(description.Contains(part.AircraftRuleText), defName + " description states the aircraft rule (allowed " + part.aircraftAllowed + ")");
        part.aircraftAllowed = aircraftAllowed;
        quest.Accept(null);
        Map map = GetOrGenerateMapUtility.GetOrGenerateMap(part.site.Tile, Find.World.info.initialMapSize, null);
        Check(part.State == QuestPartState.Enabled, defName + " mission starts when the site map is generated");
        return (quest, part, map);
    }

    static IntVec3 Camp(Map map, Faction faction)
    {
        var pawns = map.mapPawns.SpawnedPawnsInFaction(faction);
        return pawns.Count == 0 ? map.Center
            : new IntVec3(pawns.Sum(p => p.Position.x) / pawns.Count, 0, pawns.Sum(p => p.Position.z) / pawns.Count);
    }

    // Colonists coming in from the edge farthest from the camp.
    List<Pawn> Team(Map map, out IntVec3 entry)
    {
        IntVec3 camp = Camp(map, map.Parent.Faction);
        entry = CellRect.WholeMap(map).EdgeCells.Where(c => c.Standable(map))
            .OrderByDescending(c => c.DistanceToSquared(camp)).First();
        entry = CellFinder.RandomClosewalkCellNear(entry, map, 3);
        var team = new List<Pawn>();
        for (int i = 0; i < 2; i++)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 2), map);
            team.Add(pawn);
        }
        return team;
    }

    void CheckPlacement(QuestPart_HDRecon part, Map map, IntVec3 entry)
    {
        IntVec3 camp = Camp(map, part.site.Faction), post = part.ZoneCenter;
        Check(post.IsValid, "The post is marked once the team arrives");
        float campToPost = post.DistanceTo(camp), campToEntry = entry.DistanceTo(camp);
        double angle = Math.Abs(Math.Atan2(post.z - camp.z, post.x - camp.x) - Math.Atan2(entry.z - camp.z, entry.x - camp.x)) * 180 / Math.PI;
        if (angle > 180) angle = 360 - angle;
        Write($"  camp {camp}, entry {entry} ({campToEntry:0}), post {post} ({campToPost:0}), angle {angle:0.0}");
        Check(angle < 15, $"The post lies on the line from the camp toward the entry ({angle:0.0} degrees off)");
        Check(campToPost < campToEntry && (campToPost >= part.postDistance.min - 12 || campToPost >= campToEntry - part.zoneRadius - 16),
            $"The post is {campToPost:0} cells out from the camp, short of the entry at {campToEntry:0}");
    }

    void Drone(Map map, Map home)
    {
        Pawn pilot = home.mapPawns.FreeColonistsSpawned.First();
        IntVec3 cell = CellFinder.RandomEdgeCell(map);
        var uav = (RavenUav)GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(RavenUav.FlyingDefName)), cell, map);
        uav.Launch(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(RavenUav.ItemDefName)), pilot, null, map.Center);
        Check(uav.OwnerFaction == Faction.OfPlayer, "Player drone flying over the site");
    }

    static void Move(Pawn pawn, IntVec3 cell, Map map)
    {
        pawn.DeSpawn();
        GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(cell, map, 1), map);
    }

    // The part acts every 60 ticks.
    static void Step(QuestPart_HDRecon part)
    {
        int now = Find.TickManager.TicksGame;
        Find.TickManager.DebugSetTicksGame(now - now % 60 + 60);
        part.QuestPartTick();
    }

    static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    // The reward letter is the payment letter, or the favor recipient letter when
    // the reward is royal favor. Either way it must come in Korean.
    void CheckRewardLetter(int before, string phrase)
    {
        var letters = Find.LetterStack.LettersListForReading.Skip(before).OfType<ChoiceLetter>().ToList();
        foreach (ChoiceLetter l in letters) Write("  reward letter: " + l.Label + " / " + l.Text.ToString().Replace("\n", " "));
        Check(letters.Count > 0 && letters.All(l => HasHangul(l.Label) && HasHangul(l.Text)), "Reward letters arrive in Korean");
        if (letters.Any(l => l.Text.ToString().Contains(phrase))) Write("PASS: Payment letter text is the translated recon text");
    }

    // Every quest node under a root, through fields and node lists.
    static IEnumerable<QuestNode> Nodes(QuestNode node)
    {
        if (node == null) yield break;
        yield return node;
        for (Type type = node.GetType(); type != null && type != typeof(object); type = type.BaseType)
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                object value = field.GetValue(node);
                if (value is QuestNode child) foreach (QuestNode n in Nodes(child)) yield return n;
                else if (value is IEnumerable list && !(value is string))
                    foreach (object item in list)
                        if (item is QuestNode listed) foreach (QuestNode n in Nodes(listed)) yield return n;
            }
    }
}
