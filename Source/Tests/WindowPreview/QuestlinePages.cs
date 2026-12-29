using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Helodrace.Questlines;
using UnityEngine;
using Verse;

namespace Helodrace.Tests.WindowPreview;

// The questline window with made-up progress in the real questline definitions.
internal static partial class Program
{
    static readonly Dictionary<QuestlineDef, QuestlineProgressSnapshot> snapshots = new();
    static bool Manager(ref GameComponent_Questlines __result) { __result = questlines; return false; }
    static bool Snapshot(QuestlineDef def, ref QuestlineProgressSnapshot __result) { __result = snapshots[def]; return false; }
    static bool Dependents(QuestlineDef __0, ref List<QuestlineDef> __result) { __result = snapshots.Keys.Where(d => d.prerequisites.Contains(__0)).ToList(); return false; }
    static bool MenuSection(Rect rect)
    {
        var canvas = UnityStubs.Gui.GuiBackend.Current;
        canvas.FillRect(rect, new Color(0.529f, 0.529f, 0.529f));
        canvas.FillRect(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), new Color(42 / 255f, 43 / 255f, 44 / 255f));
        return false;
    }
    static bool GameButton(Rect rect, string label, ref bool __result)
    {
        var canvas = UnityStubs.Gui.GuiBackend.Current;
        canvas.FillRect(rect, new Color(0.2f, 0.13f, 0.09f));
        canvas.FillRect(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), new Color(0.42f, 0.29f, 0.2f));
        TextAnchor anchor = Verse.Text.Anchor;
        Verse.Text.Anchor = TextAnchor.MiddleCenter; Widgets.Label(rect, label); Verse.Text.Anchor = anchor;
        __result = Widgets.ButtonInvisible(rect);
        return false;
    }
    static GameComponent_Questlines questlines;

    static QuestlineStepSnapshot Step(string label, QuestlineStepState state, string note = null, string reward = null) => new()
    {
        Id = label, Label = label, State = state, StatusNote = note, RewardSummary = reward,
        Description = label + " 단계의 과제 설명이다. 무엇을 준비하고 어디에 보내야 하는지 두세 문장으로 이어지며, 카드에는 앞부분만 보이고 아래 상세 칸에는 전부 보인다."
    };

    static void Questlines()
    {
        Patch(typeof(GameComponent_Questlines), "Current", nameof(Manager));
        Patch(typeof(GameComponent_Questlines), "GetSnapshot", nameof(Snapshot));
        Patch(typeof(GameComponent_Questlines), "GetDependentQuestlines", nameof(Dependents));
        Patch(typeof(Widgets), "DrawMenuSection", nameof(MenuSection));
        foreach (var button in typeof(Widgets).GetMethods().Where(m => m.Name == "ButtonText" && m.ReturnType == typeof(bool))) Patch(button, nameof(GameButton));
        questlines = new GameComponent_Questlines(Current.Game);

        XElement texts = XDocument.Load(Path.Combine(repository, "Languages/Korean (한국어)/DefInjected/Helodrace.Questlines.QuestlineDef/Questlines_Helod.xml")).Root;
        QuestlineDef Def(string name, int row)
        {
            string T(string field) => texts.Element(name + "." + field)?.Value ?? name + "." + field;
            var def = new QuestlineDef { defName = name, label = T("label"), description = T("description"), finalRewardLabel = T("finalRewardLabel"), finalRewardDescription = T("finalRewardDescription"), category = "프로그램", graphRow = row, order = row };
            DefDatabase<QuestlineDef>.Add(def);
            return def;
        }
        QuestlineDef frontier = Def("HD_Questline_FrontierProgram", 0), contact = Def("HD_Questline_HighContact", 1);
        contact.prerequisites.Add(frontier);
        var trials = new QuestlineDef { defName = "Trials", label = "시범 운용", description = "무기를 받아 실전 기록을 남긴다.", category = "전투", graphColumn = 1, graphRow = 0, order = 2 };
        DefDatabase<QuestlineDef>.Add(trials);
        frontier.stepLinks.Add(new QuestlineStepLink { step = "시범 운용", questline = trials, linkedStep = "Pt.1" });
        const QuestlineStepState Done = QuestlineStepState.Completed, Now = QuestlineStepState.Active, Wait = QuestlineStepState.Pending, Shut = QuestlineStepState.Locked;
        var linear = new QuestlineProgressSnapshot { Def = frontier, State = QuestlineState.Active, StatusSummary = "진행 중: 정유 시설", CompletedStepCount = 2, TotalStepCount = 8 };
        linear.Conditions.Add(new QuestlineConditionStatus { Label = "서부개척시대 시나리오로 시작", Met = true });
        linear.Steps.AddRange(new[] { Step("전신기 설치", Done, "완료", "300 스탈러"), Step("주변 정찰", Done, "완료", "지도 자료"), Step("정유 시설", Now, "화학연료 40/75", "발전기 부품"), Step("총기 제작", Wait), Step("보급 계약", Shut), Step("주변 순찰", Shut), Step("시범 운용", Shut), Step("포격 요청", Shut) });
        linear.Steps[6].Links.Add(new QuestlineStepLinkSnapshot { Target = trials, TargetStepId = "Pt.1" });
        linear.FinalRewardStep = Step(frontier.finalRewardLabel, Shut);
        // The first step shows the real words, in the shape a running quest gives them.
        string words = XDocument.Load(Path.Combine(repository, "Languages/Korean (한국어)/DefInjected/QuestScriptDef/FrontierProgram_Quests.xml")).Root
            .Element("HD_Quest_FrontierProgram_Education.questDescriptionRules.rulesStrings").Elements("li").Select(l => l.Value).First(l => l.StartsWith("questDescription->"));
        XElement keyed = XDocument.Load(Path.Combine(repository, "Languages/Korean (한국어)/Keyed/Questlines.xml")).Root;
        string Keyed(string key, params object[] args) => string.Format(keyed.Element(key).Value.Replace("\\n", "\n"), args);
        linear.Steps[2].Dialogue = words.Substring("questDescription->".Length).Replace("\\n", "\n");
        linear.Steps[2].Brief = new QuestBrief
        {
            Client = Keyed("HD_StrawBoss_Note"), Goals = Keyed("HD_FrontierProgram_Goal_Education", "12/15", "완료", "작전 기획 책상", "미완료"),
            Notes = Keyed("HD_FrontierProgram_Note_Education", 2, "작전 기획 책상"), Rewards = Keyed("HD_QuestBrief_Silver", "300"),
        };
        var branch = new QuestlineProgressSnapshot { Def = contact, State = QuestlineState.Active, StatusSummary = "경로 2개 진행 중", CompletedStepCount = 4, TotalStepCount = 11 };
        branch.Conditions.Add(new QuestlineConditionStatus { Label = "컴퓨터 단말기 연구 완료", Met = true });
        branch.Conditions.Add(new QuestlineConditionStatus { Label = "정착지 자산 80000 이상", Met = false });
        branch.PreludeSteps.AddRange(new[] { Step("소문 수집", Done, "완료"), Step("신호 추적", Now, "2/3 지점") });
        QuestlineSubLineSnapshot Lane(string label, QuestlineState state, bool met, params QuestlineStepSnapshot[] steps)
        {
            var lane = new QuestlineSubLineSnapshot { Id = label, Label = label, ShortLabel = label[..2], State = state, EntryRequirement = "진입 조건 문장", EntryMet = met, CompletedStepCount = steps.Count(s => s.State == Done), TotalStepCount = steps.Length };
            lane.Steps.AddRange(steps);
            return lane;
        }
        branch.SubLines.Add(Lane("외교 경로", QuestlineState.Active, true, Step("서신 교환", Done, "완료"), Step("사절 접대", Now, "3일 남음"), Step("협정 서명", Shut)));
        branch.SubLines.Add(Lane("무역 경로", QuestlineState.Available, true, Step("시제품 납품", Wait), Step("신용 심사", Shut), Step("정기 운송", Shut), Step("대리점 개설", Shut)));
        branch.SubLines.Add(Lane("군사 경로", QuestlineState.Failed, false, Step("정찰대 지원", Done, "완료"), Step("진지 방어", QuestlineStepState.Failed, "기한 초과")));
        branch.FinalRewardStep = Step(contact.finalRewardLabel, Shut);
        var trialSteps = new QuestlineProgressSnapshot { Def = trials, State = QuestlineState.Active, StatusSummary = "0/3", TotalStepCount = 3 };
        trialSteps.Steps.AddRange(new[] { Step("Pt.1", Now, "수락 대기", "은 300"), Step("Pt.2", Wait), Step("Pt.3", Wait) });
        trialSteps.Steps[0].Links.Add(new QuestlineStepLinkSnapshot { Target = frontier, TargetStepId = "시범 운용", Incoming = true });
        snapshots[frontier] = linear; snapshots[contact] = branch; snapshots[trials] = trialSteps;

        QuestShot("90_quest_overview", new Dialog_QuestlineGraph(), new Vector2(-50, -50));
        QuestShot("91_quest_linear", new Dialog_QuestlineGraph(frontier), new Vector2(-50, -50));
        // The jump along the link selects the step at its other end.
        var jump = new Dialog_QuestlineGraph(trials);
        jump.GetType().GetMethod("SwitchExpandedQuestline", Any).Invoke(jump, new object[] { frontier, "시범 운용" });
        QuestShot("93_quest_link_out", jump, new Vector2(-50, -50));
        QuestShot("94_quest_link_in", new Dialog_QuestlineGraph(trials), new Vector2(-50, -50));
        QuestShot("92_quest_branch", new Dialog_QuestlineGraph(contact), new Vector2(-50, -50));
    }

    static void QuestShot(string name, Window window, Vector2 mouse)
    {
        if (filter != null && !name.Contains(filter)) return;
        const float width = 1380, height = 820, margin = 18;
        using var canvas = new Canvas((int)width, (int)height) { Mouse = mouse };
        UnityStubs.Gui.GuiBackend.Current = canvas;
        Event.current = new Event { rawType = EventType.Repaint, type = EventType.Repaint, mousePosition = mouse };
        canvas.FillRect(new Rect(0, 0, width, height), new Color(21 / 255f, 25 / 255f, 29 / 255f));
        canvas.PushGroup(new Rect(margin, margin, width - margin * 2, height - margin * 2));
        window.DoWindowContents(new Rect(0, 0, width - margin * 2, height - margin * 2));
        canvas.PopGroup();
        if (canvas.GroupCount != 0) Report("unbalanced groups in " + name);
        canvas.Save(Path.Combine(output, name + ".png"));
        foreach (string text in canvas.Overflow) Console.WriteLine($"NOTE: {name}: {text.Replace("\n", " ")}");
    }
}
