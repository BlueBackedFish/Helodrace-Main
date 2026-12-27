using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace.Foundation;
using Helodrace.Foundation.Letterbox;
using Helodrace.Foundation.Qrf;
using Helodrace.Foundation.Roe;
using Helodrace.Foundation.Suspects;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Tests.Qrf;

// Actual 1.7 check, run in Korean, of the urgent support request: offer, team, landing on the focused map, a stretch of
// real fighting, save and load in the middle, and every way it can end. Ticks are run by hand.
public sealed class Checks : GameComponent
{
    static IEnumerator run;
    static bool finished, loading;
    static int failures, flights, sceneFrames;
    static string output;
    static readonly List<string> events = new List<string>();
    public Checks(Game game) { }

    static void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    static bool Check(bool ok, string message) { Write((ok ? "PASS: " : "FAIL: ") + message); if (!ok) failures++; return ok; }
    static void Ticks(int count) { for (int i = 0; i < count; i++) Find.TickManager.DoSingleTick(); }
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');

    public override void GameComponentUpdate()
    {
        if (finished || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting
            || !GenCommandLine.TryGetCommandLineArg("hdQrf", out output)) return;
        loading = false;
        // The flight scene comes before every landing: looked at once, then closed.
        if (LetterboxScenes.IsOpen)
        {
            if (sceneFrames++ == 0) flights++;
            if (flights == 1 && sceneFrames == 150) UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, "flight.png"));
            if (flights > 1 || sceneFrames > 170) LetterboxScenes.Close();
            return;
        }
        sceneFrames = 0;
        try
        {
            if (run == null)
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 QRF checks\n");
                QrfEvents.TeamDeparting += (_, team) => events.Add("departing " + team.Count);
                QrfEvents.TeamLanded += (_, map, _, team) => events.Add("landed " + team.Count + " " + (FocusMap.ActiveMap == map));
                QrfEvents.Finished += (_, _, outcome, _) => events.Add("finished " + outcome);
                run = Run();
            }
            Find.TickManager.Pause();
            if (run.MoveNext()) return;
        }
        catch (Exception e) { failures++; Write("FAIL: aborted: " + e); }
        finished = true;
        foreach (LogMessage message in Log.Messages.Where(m => m.type == LogMessageType.Error)) Write("  log error: " + message.text.Split('\n')[0]);
        Write("FAILURES: " + failures);
        Write("COMPLETE");
        Waylith.EngineApplication.Instance.Quit(0);
    }

    static QuestPart_QrfOperation Part(Quest quest) => quest.PartsListForReading.OfType<QuestPart_QrfOperation>().Single();
    static Map Home => Find.Maps.First(m => m.IsPlayerHome);
    static List<Pawn> Enemies(QuestPart_QrfOperation op) => op.Map.mapPawns.SpawnedPawnsInFaction(op.attacker).ToList();
    static void KillEnemies(QuestPart_QrfOperation op) { foreach (Pawn p in Enemies(op)) p.Kill(null); }

    static void GiveUp(Pawn suspect)
    {
        var record = (SuspectRecord)AccessTools.Method(typeof(GameComponent_Suspects), "RecordOf").Invoke(Current.Game.GetComponent<GameComponent_Suspects>(), new object[] { suspect });
        record.Status.State = SuspectState.Surrendered;
    }

    static List<Pawn> Recruit(int count)
    {
        var team = new List<Pawn>();
        for (int i = 0; i < count; i++)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(Home.Center, Home, 10), Home);
            if (pawn.equipment.Primary == null) pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_BoltActionRifle")));
            team.Add(pawn);
        }
        return team;
    }

    static Quest Offer(float points)
    {
        Quest quest = QrfDebug.Offer(points);
        if (quest == null) throw new Exception("no offer");
        return quest;
    }

    static Quest Accept(float points)
    {
        Quest quest = Offer(points);
        QuestPart_Choice rewards = quest.PartsListForReading.OfType<QuestPart_Choice>().Single();
        rewards.Choose(rewards.choices[0]);
        quest.Accept(null);
        Find.WindowStack.TryRemove(typeof(Dialog_QrfTeam));
        return quest;
    }

    static IEnumerator Run()
    {
        Map home = Home;
        Faction high = GameComponent_HighContact.HighFaction;
        if (!Check(high?.leader != null, "The client exists")) yield break;
        high.TryAffectGoodwillWith(Faction.OfPlayer, 50 - high.PlayerGoodwill, false, false);
        if (!Find.FactionManager.AllFactions.Any(f => f.HostileTo(high) && f.HostileTo(Faction.OfPlayer) && f.def.humanlikeFaction && !f.Hidden && !f.temporary)) Write("  no natural attacker in this world");
        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed(QrfDebug.QuestDefName);
        var plain = new RimWorld.QuestGen.Slate(); plain.Set("points", 1000f);
        Check(!def.root.TestRun(plain), "Not offered before the colony has the state's intranet");

        // ---- Offer ----
        Quest quest = Offer(1000f);
        QuestPart_QrfOperation op = Part(quest);
        string text = quest.description.Resolve();
        Write("  " + quest.name + ": " + text.Replace("\n", " | "));
        Check(HasHangul(quest.name) && HasHangul(text) && !text.Contains("["), "The offer reads in Korean with every blank filled");
        Check(Math.Abs(quest.TicksUntilExpiry - 30000) < 10, "The offer stands half a day");
        QuestPart_Choice choice = quest.PartsListForReading.OfType<QuestPart_Choice>().FirstOrDefault();
        Check(choice != null && choice.choices.Count > 0, "Rewards are offered: " + string.Join(" / ", choice?.choices.Select(c => string.Join("+", c.rewards.Select(r => r.GetType().Name))) ?? new string[0]));
        Check(quest.PartsListForReading.OfType<QuestPart_QrfTeamAvailable>().Single().CanAccept().Accepted, "It can be accepted with people at home");
        Check(op.attacker.HostileTo(high) && op.attacker.HostileTo(Faction.OfPlayer), "The attacker is an enemy of both: " + op.attacker.Name + " (" + op.attacker.def.defName + ")");

        choice.Choose(choice.choices.First(c => c.rewards.Any(r => r is Reward_Goodwill)));

        // ---- Boarding ----
        quest.Accept(null);
        Check(op.Phase == QrfPhase.Boarding && Find.WindowStack.IsOpen<Dialog_QrfTeam>(), "Accepting opens the team dialog");
        Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log));
        for (int i = 0; i < 20; i++) yield return null;
        UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, "dialog.png"));
        for (int i = 0; i < 20; i++) yield return null;
        Find.WindowStack.TryRemove(typeof(Dialog_QrfTeam));
        var alert = new Alert_Qrf();
        Check(alert.GetReport().active && HasHangul(alert.GetLabel()), "The alert keeps the request in view: " + alert.GetLabel());
        AccessTools.Method(typeof(Alert_Qrf), "OnClick").Invoke(alert, null);
        Check(Find.WindowStack.IsOpen<Dialog_QrfTeam>(), "A click on the alert opens the dialog again");
        Find.WindowStack.TryRemove(typeof(Dialog_QrfTeam));
        Check(!op.TryDeploy(new List<Pawn>()), "Nobody selected, nobody flies");

        List<Pawn> team = Recruit(3);
        Pawn resident = Home.mapPawns.FreeColonistsSpawned.First(p => !team.Contains(p));
        Check(op.TryDeploy(team), "The team departs");
        Check(LetterboxScenes.IsOpen && op.Map == null, "The flight is shown before the map is generated");
        yield return null;
        Check(flights == 1, "The landing waits for the flight scene");

        // ---- Landing ----
        Map field = op.Map;
        Check(field != null && op.Phase == QrfPhase.Engaged && FocusMap.ActiveMap == field && Find.CurrentMap == field, "The focused engagement runs on the new map");
        Check(team.All(p => p.Spawned && p.Map == field && p.Drafted && p.Position.InHorDistOf(op.LandingZone, 11.9f)), "The team stands drafted at the landing zone");
        Check(op.Detachment.Count == 3 && op.Detachment.All(p => p.Spawned && p.Faction == high && !p.HostileTo(Faction.OfPlayer)), "The detachment is there: " + op.Detachment.Count + " " + op.Detachment[0].kindDef.defName);
        string operationId = "qrf-" + quest.id;
        Check(RulesOfEngagement.OperationOn(field)?.id == operationId, "Rules of engagement apply on the battlefield");
        Pawn suspect = Enemies(op)[0];
        SuspectRegistry.Designate(suspect);
        Check(RoePeople.StatusOf(suspect) == RoePersonStatus.Combatant, "An armed suspect may be engaged");
        GiveUp(suspect);
        Check(SuspectRegistry.HasSurrendered(suspect) && RoePeople.StatusOf(suspect) == RoePersonStatus.Protected, "A suspect who gave up is protected by the rules");
        SuspectRegistry.Clear(suspect);
        IntVec3 middle = op.Detachment[0].Position;
        List<Pawn> enemies = Enemies(op);
        Check(enemies.Count > 0 && enemies.All(p => p.GetLord()?.LordJob is LordJob_AssaultColony), "The attackers are there: " + enemies.Count);
        Write("  detachment to landing zone " + middle.DistanceTo(op.LandingZone).ToString("0") + ", to the attackers " + middle.DistanceTo(enemies[0].Position).ToString("0") + ", map " + field.Size);
        Check(!field.fogGrid.IsFogged(op.LandingZone) && !field.fogGrid.IsFogged(middle), "Landing zone and position are not fogged");
        Find.Selector.ClearSelection(); Find.Selector.Select(team[0]);
        Check(QuestUtility.GetQuestRelatedGizmos(team[0]).OfType<Command_Action>().Any(g => g.defaultLabel == "HD_Qrf_Extract".Translate()), "A selected team member can call the aircraft");
        Find.CameraDriver.JumpToCurrentMapLoc(middle);
        for (int i = 0; i < 30; i++) yield return null;
        UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, "position.png"));
        for (int i = 0; i < 20; i++) yield return null;

        Find.Selector.ClearSelection();
        Find.CameraDriver.JumpToCurrentMapLoc(op.LandingZone);

        // ---- Fighting, saved and loaded in the middle ----
        float food = resident.needs.food.CurLevel;
        float before = enemies.Average(p => p.Position.DistanceTo(middle));
        Ticks(800);
        List<Pawn> now = Enemies(op).Where(p => !p.Downed).ToList();
        float after = now.Count == 0 ? 0f : now.Average(p => p.Position.DistanceTo(middle));
        Check(after < before * 0.7f, "The attackers close in (" + before.ToString("0") + " -> " + after.ToString("0") + ", " + now.Count + "/" + enemies.Count + " fighting, detachment " + op.Detachment.Count(p => !p.Dead && !p.Downed) + ")");
        Check(resident.needs.food.CurLevel == food, "The colony stands still meanwhile");
        for (int i = 0; i < 60; i++) yield return null;
        UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, "landing-zone.png"));
        for (int i = 0; i < 20; i++) yield return null;
        int questId = quest.id;
        GameDataSaveLoader.SaveGame("qrf");
        loading = true;
        GameDataSaveLoader.LoadGame("qrf");
        while (loading && LongEventHandler.AnyEventNowOrWaiting) yield return null;
        yield return null;

        home = Home; high = GameComponent_HighContact.HighFaction;
        quest = Find.QuestManager.QuestsListForReading.First(q => q.id == questId);
        op = Part(quest); field = op.Map;
        Check(op.Phase == QrfPhase.Engaged && FocusMap.ActiveMap == field && op.Team.Count == 3, "The operation survives a save and load");
        Check(RulesOfEngagement.OperationOn(field)?.id == operationId, "So do the rules of engagement");

        // ---- Held ----
        if (!op.Detachment.Any(p => !p.Dead)) Write("  the detachment fell before the load");
        foreach (Pawn p in op.Team) if (p.Dead) Write("  lost in the fighting: " + p.LabelShort);
        op.Team.First(p => !p.Dead).health.AddHediff(HediffDefOf.Anesthetic);
        Pawn downed = op.Team.First(p => !p.Dead);
        int goodwill = high.PlayerGoodwill;
        KillEnemies(op);
        Ticks(900);
        Check(op.Phase == QrfPhase.Engaged && Enemies(op).Count(p => !p.Dead) > 0 || Find.LetterStack.LettersListForReading.Any(l => l.Label.ToString() == "HD_Qrf_ReinforcementsLabel".Translate()), "Reinforcements arrive: " + Enemies(op).Count);
        KillEnemies(op);
        Ticks(120);
        bool alive = op.Detachment.Any(p => !p.Dead);
        Check(op.Phase == QrfPhase.Secured, "The area is secure once both waves are beaten");
        Check(FocusMap.Active && quest.State == QuestState.Ongoing, "The team keeps the time to tidy up");
        Check(alert.GetReport().active, "The alert offers the flight home: " + alert.GetLabel());
        op.Extract();
        Check(!FocusMap.Active && Find.CurrentMap == home, "The flight home ends the focus");
        RoeReport report = RulesOfEngagement.ReportFor(operationId);
        Check(report != null && report.realTime && !RulesOfEngagement.IsActive(field) && Find.WindowStack.IsOpen<Dialog_RoeReport>(), "The damage report opens, timed in minutes and seconds");
        if (report != null) Write("  report: " + report.assessment.grade + ", cost " + report.assessment.TotalCost + ", violations " + report.violations.Count + ", casualties " + report.casualties.Count);
        for (int i = 0; i < 20; i++) yield return null;
        UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, "report.png"));
        for (int i = 0; i < 20; i++) yield return null;
        Find.WindowStack.TryRemove(typeof(Dialog_RoeReport));
        Check(op.Team.All(p => p.Dead || p.Spawned && p.Map == home) && downed.Map == home, "Everyone is home, the downed included");
        Check(quest.State == (alive ? QuestState.EndedSuccess : QuestState.EndedFailed), "The quest ends: " + quest.State);
        Ticks(300);
        Check(!Find.Maps.Contains(field) && !Find.WorldObjects.AllWorldObjects.Any(o => o is Site s && s.parts.Any(p => p.def.defName == "HD_Qrf_Position")), "Map and site are gone");
        Check(!alive || high.PlayerGoodwill > goodwill, "The chosen reward is paid (goodwill " + goodwill + " -> " + high.PlayerGoodwill + ")");
        Write("  events: " + string.Join(", ", events)); events.Clear();

        // ---- Withdrawal with one left behind ----
        quest = Accept(600f); op = Part(quest);
        team = Recruit(3); op.TryDeploy(team);
        yield return null;
        field = op.Map; goodwill = high.PlayerGoodwill;
        Pawn far = team[2];
        far.Position = op.Detachment[0].Position; far.Notify_Teleported();
        int loss = high.CalculateAdjustedGoodwillChange(Faction.OfPlayer, -5);
        op.OrderExtraction();
        Check(Find.WindowStack.Windows.OfType<Dialog_MessageBox>().Any(w => w.text.ToString().Contains(far.LabelShortCap)), "Withdrawal names who would be left behind");
        Find.WindowStack.TryRemove(typeof(Dialog_MessageBox));
        op.Extract();
        Check(!FocusMap.Active && team[0].Map == home && team[1].Map == home && far.Map == field, "Only those at the landing zone fly out");
        Check(quest.State == QuestState.EndedFailed && high.PlayerGoodwill == goodwill + loss, "Withdrawal fails the quest and costs 5 goodwill before the engine's adjustment (" + goodwill + " -> " + high.PlayerGoodwill + ")");
        float hunger = far.needs.food.CurLevel;
        Ticks(200);
        Check(Find.Maps.Contains(field) && far.needs.food.CurLevel < hunger, "The one left behind keeps the map and it runs");
        far.Destroy();
        Ticks(200);
        Check(!Find.Maps.Contains(field), "The map closes once nobody is left");

        // ---- Nobody sent ----
        quest = Accept(600f); op = Part(quest); goodwill = high.PlayerGoodwill;
        loss = high.CalculateAdjustedGoodwillChange(Faction.OfPlayer, -10);
        Ticks(7100);
        Check(quest.State == QuestState.Ongoing, "The aircraft still waits after 7,100 of 7,200 ticks");
        Ticks(200);
        Check(quest.State == QuestState.EndedFailed && high.PlayerGoodwill == goodwill + loss, "No team in time fails the quest and costs 10 goodwill before the engine's adjustment (" + goodwill + " -> " + high.PlayerGoodwill + ")");

        // ---- Team lost ----
        quest = Accept(600f); op = Part(quest); goodwill = high.PlayerGoodwill;
        team = Recruit(2); op.TryDeploy(team);
        yield return null;
        foreach (Pawn p in team) p.Kill(null);
        Ticks(300);
        Check(!FocusMap.Active && quest.State == QuestState.EndedFailed && high.PlayerGoodwill == goodwill, "Losing the team ends focus and quest without a penalty");
        Check(events.LastOrDefault() == "finished TeamLost", "Outcome: " + events.LastOrDefault());

        // ---- Detachment lost, then the area is cleared ----
        quest = Accept(600f); op = Part(quest);
        team = Recruit(2); op.TryDeploy(team);
        yield return null;
        foreach (Pawn p in op.Detachment.ToList()) p.Kill(null);
        KillEnemies(op); Ticks(120);
        Check(FocusMap.Active && quest.State == QuestState.Ongoing, "The team is not dropped when the detachment falls");
        Ticks(900); KillEnemies(op); Ticks(120);
        op.Extract();
        Check(quest.State == QuestState.EndedFailed && team.All(p => p.Map == home) && events.LastOrDefault() == "finished DetachmentLost", "Outcome: " + events.LastOrDefault());

        // ---- An item reward ----
        quest = Accept(600f); op = Part(quest);
        choice = quest.PartsListForReading.OfType<QuestPart_Choice>().Single();
        bool items = choice.choices[0].rewards.Any(r => r is Reward_Items);
        team = Recruit(2); op.TryDeploy(team);
        yield return null;
        field = op.Map;
        Ticks(3700); KillEnemies(op); Ticks(120);
        Write("  " + op.Phase + " after the wave, team " + team.Count(p => !p.Dead) + "/2, detachment " + op.Detachment.Count(p => !p.Dead));
        op.Extract();
        Check(quest.State != QuestState.EndedSuccess || !items || home.listerThings.AllThings.OfType<DropPodIncoming>().Any(), "Item rewards drop at home: " + quest.State);
        Check(!field.listerThings.AllThings.OfType<DropPodIncoming>().Any(), "Nothing drops on the battlefield");
        Ticks(300);

        // ---- Emergency release and an outside end ----
        quest = Accept(600f); op = Part(quest);
        team = Recruit(2); op.TryDeploy(team);
        yield return null;
        field = op.Map;
        FocusMap.End(FocusMapEndReason.Emergency);
        Ticks(120);
        Check(quest.State == QuestState.Ongoing && op.Phase == QrfPhase.Engaged && !FocusMap.Active, "The operation goes on beside the other maps after an emergency release");
        op.Extract();
        Check(quest.State == QuestState.EndedFailed && team.All(p => p.Map == home), "It can still be left");
        Ticks(200);

        quest = Accept(600f); op = Part(quest);
        team = Recruit(2); op.TryDeploy(team);
        yield return null;
        quest.End(QuestEndOutcome.Unknown, false);
        Check(!FocusMap.Active, "Ending the quest from outside releases the other maps");
    }
}
