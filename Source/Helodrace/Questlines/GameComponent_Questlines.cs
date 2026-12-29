using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    public enum QuestlineState
    {
        Locked,
        Available,
        Active,
        Completed,
        Failed
    }

    public enum QuestlineStepState
    {
        Locked,
        Pending,
        Active,
        Completed,
        Failed
    }

    public sealed class QuestlineConditionStatus
    {
        public string Label;
        public bool Met;
    }

    /// <summary>A link of a step to a step of another questline, seen from either end.</summary>
    public sealed class QuestlineStepLinkSnapshot
    {
        public QuestlineDef Target;
        public string TargetStepId;
        /// <summary>The other questline leads here, rather than this step leading there.</summary>
        public bool Incoming;

        public string ShortLabel => (Incoming ? "HD_Questline_PrereqLink" : "HD_Questline_NextLink").Translate(Target.Title).ToString();
        public string Label => (Incoming ? "HD_Questline_StepLinkFrom" : "HD_Questline_StepLinkTo").Translate(Target.Title).ToString();
    }

    public sealed class QuestlineStepSnapshot
    {
        public string Id;
        public string Label;
        public string Description;
        public string RewardSummary;
        public QuestlineStepState State;
        public Quest LinkedQuest;
        public string StatusNote;
        /// <summary>The quest's own words, and what it asks for. Null until the step's quest has been given.</summary>
        public string Dialogue;
        public QuestBrief Brief;
        public List<QuestlineStepLinkSnapshot> Links = new List<QuestlineStepLinkSnapshot>();
    }

    public sealed class QuestlineSubLineSnapshot
    {
        public string Id;
        public string Label;
        public string ShortLabel;
        public string EntryRequirement;
        public bool EntryMet;
        public QuestlineState State;
        public bool IsSuperseded;
        public int RequiredSubLineCompletions;
        public string StatusSummary;
        public List<QuestlineStepSnapshot> Steps = new List<QuestlineStepSnapshot>();
        public int CompletedStepCount;
        public int TotalStepCount;
    }

    public sealed class QuestlineProgressSnapshot
    {
        public QuestlineDef Def;
        public QuestlineState State;
        public string StatusSummary;
        public List<QuestlineConditionStatus> Conditions = new List<QuestlineConditionStatus>();
        public List<QuestlineStepSnapshot> PreludeSteps = new List<QuestlineStepSnapshot>();
        public List<QuestlineSubLineSnapshot> SubLines = new List<QuestlineSubLineSnapshot>();
        public List<QuestlineStepSnapshot> Steps = new List<QuestlineStepSnapshot>();
        public QuestlineStepSnapshot FinalRewardStep;
        public Quest CurrentQuest;
        public bool CanStartManually;
        public int CompletedStepCount;
        public int TotalStepCount;
        public bool IsSuperseded;
        public int RequiredSubLineCompletions;

        public bool HasSubLines => SubLines != null && SubLines.Count > 0;

        public float ProgressRatio => TotalStepCount > 0
            ? Math.Clamp((float)CompletedStepCount / TotalStepCount, 0f, 1f)
            : (State == QuestlineState.Completed ? 1f : 0f);
    }

    public sealed class QuestlineRecord : IExposable
    {
        public string defName;
        public QuestlineState state = QuestlineState.Locked;
        public int currentStepIndex;
        public Quest activeQuest;
        public int startedTick = -1;
        public int completedTick = -1;
        public List<string> completedStepIds = new List<string>();
        public List<QuestlineRecord> subLineRecords = new List<QuestlineRecord>();

        public QuestlineRecord GetOrCreateSubLine(string subLineId)
        {
            subLineRecords ??= new List<QuestlineRecord>();
            QuestlineRecord sub = subLineRecords.Find(r => r.defName == subLineId);
            if (sub == null)
            {
                sub = new QuestlineRecord { defName = subLineId, state = QuestlineState.Locked };
                subLineRecords.Add(sub);
            }

            return sub;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref state, "state", QuestlineState.Locked);
            Scribe_Values.Look(ref currentStepIndex, "currentStepIndex", 0);
            Scribe_References.Look(ref activeQuest, "activeQuest");
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1);
            Scribe_Collections.Look(ref completedStepIds, "completedStepIds", LookMode.Value);
            Scribe_Collections.Look(ref subLineRecords, "subLineRecords", LookMode.Deep);
            completedStepIds ??= new List<string>();
            subLineRecords ??= new List<QuestlineRecord>();
        }
    }

    public sealed class GameComponent_Questlines : GameComponent
    {
        private const int CheckIntervalTicks = 250;

        private List<QuestlineRecord> records = new List<QuestlineRecord>();
        private int nextCheckTick;
        public bool badDebtPt1HadCombat;

        public static GameComponent_Questlines Current => Verse.Current.Game?.GetComponent<GameComponent_Questlines>();

        public GameComponent_Questlines(Game game) { }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref records, "questlineRecords", LookMode.Deep);
            Scribe_Values.Look(ref nextCheckTick, "questlineNextCheckTick", 0);
            Scribe_Values.Look(ref badDebtPt1HadCombat, "badDebtPt1HadCombat", false);
            records ??= new List<QuestlineRecord>();
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager == null)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (now < nextCheckTick)
            {
                return;
            }

            nextCheckTick = now + CheckIntervalTicks;

            List<QuestlineDef> defs = DefDatabase<QuestlineDef>.AllDefsListForReading;
            for (int i = 0; i < defs.Count; i++)
            {
                QuestlineDef def = defs[i];
                if (def == null || def.IsBridge)
                {
                    continue;
                }

                EvaluateGenericQuestline(def, now);
            }
        }

        private void EvaluateGenericQuestline(QuestlineDef def, int now)
        {
            QuestlineRecord record = GetOrCreateRecord(def);

            if (def.HasSubLines)
            {
                EvaluateSubLineQuestline(def, record, now);
                return;
            }

            if (record.state == QuestlineState.Active && record.activeQuest != null)
            {
                QuestState qs = record.activeQuest.State;
                if (qs == QuestState.EndedSuccess)
                {
                    MarkCurrentStepCompleted(def, record, now);
                    if (record.state == QuestlineState.Active)
                    {
                        // Waits as available when the next step cannot start yet.
                        if (!TryAutoStartCurrentStep(def, record, now))
                        {
                            record.state = QuestlineState.Available;
                        }
                    }
                }
                else if (qs == QuestState.EndedFailed)
                {
                    record.activeQuest = null;
                    record.state = QuestlineState.Failed;
                }
                else if (qs == QuestState.EndedOfferExpired || qs == QuestState.EndedUnknownOutcome || qs == QuestState.EndedInvalid)
                {
                    record.activeQuest = null;
                    record.state = QuestlineState.Available;
                }

                return;
            }

            if (record.state == QuestlineState.Locked)
            {
                if (ArePrerequisitesMet(def) && AreIndependentConditionsMet(def))
                {
                    record.state = QuestlineState.Available;
                    TryAutoStartCurrentStep(def, record, now);
                }

                return;
            }

            if (record.state == QuestlineState.Available && record.activeQuest == null)
            {
                TryAutoStartCurrentStep(def, record, now);
            }
        }

        private void EvaluateSubLineQuestline(QuestlineDef def, QuestlineRecord record, int now)
        {
            if (record.state == QuestlineState.Locked)
            {
                if (!ArePrerequisitesMet(def) || !AreIndependentConditionsMet(def))
                {
                    return;
                }

                record.state = QuestlineState.Available;
                if (record.startedTick < 0)
                {
                    record.startedTick = now;
                }
            }

            bool anyActive = false;
            bool allCompleted = true;
            for (int i = 0; i < def.subLines.Count; i++)
            {
                QuestlineSubLineDef subDef = def.subLines[i];
                if (subDef == null)
                {
                    continue;
                }

                QuestlineRecord sub = record.GetOrCreateSubLine(subDef.id);
                EvaluateSubLineTrack(def, subDef, sub, now);
                if (sub.state == QuestlineState.Active)
                {
                    anyActive = true;
                }

                if (sub.state != QuestlineState.Completed)
                {
                    allCompleted = false;
                }
            }

            if (allCompleted && def.subLines.Count > 0)
            {
                if (record.state != QuestlineState.Completed)
                {
                    record.state = QuestlineState.Completed;
                    record.completedTick = now;
                    Messages.Message("HD_Questline_Completed".Translate(def.Title), MessageTypeDefOf.PositiveEvent);
                }
            }
            else
            {
                record.state = anyActive ? QuestlineState.Active : QuestlineState.Available;
            }
        }

        private static void EvaluateSubLineTrack(QuestlineDef def, QuestlineSubLineDef subDef, QuestlineRecord sub, int now)
        {
            List<QuestlineStepDef> steps = subDef.steps;
            if (steps == null || steps.Count == 0)
            {
                sub.state = QuestlineState.Completed;
                return;
            }

            if (sub.state == QuestlineState.Active && sub.activeQuest != null)
            {
                QuestState qs = sub.activeQuest.State;
                if (qs == QuestState.EndedSuccess)
                {
                    if (sub.currentStepIndex >= 0 && sub.currentStepIndex < steps.Count)
                    {
                        string stepId = steps[sub.currentStepIndex].id;
                        if (!stepId.NullOrEmpty() && !sub.completedStepIds.Contains(stepId))
                        {
                            sub.completedStepIds.Add(stepId);
                        }
                    }

                    sub.activeQuest = null;
                    sub.currentStepIndex++;
                    if (sub.currentStepIndex >= steps.Count)
                    {
                        sub.state = QuestlineState.Completed;
                        sub.completedTick = now;
                        return;
                    }

                    if (!TryStartSubLineStep(def, steps, sub, now))
                    {
                        sub.state = QuestlineState.Available;
                    }
                }
                else if (qs == QuestState.EndedFailed || qs == QuestState.EndedOfferExpired || qs == QuestState.EndedUnknownOutcome || qs == QuestState.EndedInvalid)
                {
                    sub.activeQuest = null;
                    sub.state = qs == QuestState.EndedFailed ? QuestlineState.Failed : QuestlineState.Available;
                }

                return;
            }

            if (sub.state == QuestlineState.Locked)
            {
                sub.state = QuestlineState.Available;
            }

            if (sub.state == QuestlineState.Available && sub.activeQuest == null)
            {
                TryStartSubLineStep(def, steps, sub, now);
            }
        }

        private static bool TryStartSubLineStep(QuestlineDef def, List<QuestlineStepDef> steps, QuestlineRecord sub, int now)
        {
            if (sub.currentStepIndex < 0 || sub.currentStepIndex >= steps.Count)
            {
                return false;
            }

            QuestlineStepDef step = steps[sub.currentStepIndex];
            return step != null && step.autoStart && step.questScript != null && StartStepQuest(def, sub, step, now, out _);
        }

        private void MarkCurrentStepCompleted(QuestlineDef def, QuestlineRecord record, int now)
        {
            if (def.steps != null && record.currentStepIndex >= 0 && record.currentStepIndex < def.steps.Count)
            {
                string stepId = def.steps[record.currentStepIndex].id;
                if (!stepId.NullOrEmpty() && !record.completedStepIds.Contains(stepId))
                {
                    record.completedStepIds.Add(stepId);
                }
            }

            record.activeQuest = null;
            record.currentStepIndex++;

            if (def.steps == null || record.currentStepIndex >= def.steps.Count)
            {
                record.state = QuestlineState.Completed;
                record.completedTick = now;
                Messages.Message("HD_Questline_Completed".Translate(def.Title), MessageTypeDefOf.PositiveEvent);
            }
        }

        private bool TryAutoStartCurrentStep(QuestlineDef def, QuestlineRecord record, int now)
        {
            if (def.steps == null || def.steps.Count == 0)
            {
                return false;
            }

            if (record.currentStepIndex < 0 || record.currentStepIndex >= def.steps.Count)
            {
                return false;
            }

            QuestlineStepDef step = def.steps[record.currentStepIndex];
            if (step == null || !step.autoStart || step.questScript == null)
            {
                return false;
            }

            return StartStepQuest(def, record, step, now, out _);
        }

        private static bool StartStepQuest(
            QuestlineDef def,
            QuestlineRecord record,
            QuestlineStepDef step,
            int now,
            out string reason,
            bool force = false)
        {
            reason = null;
            if (step?.questScript == null)
            {
                reason = "HD_Questline_NoQuestScript".Translate();
                return false;
            }

            if (!force && WaitingFor(def, step) is string waiting)
            {
                reason = waiting;
                return false;
            }

            Slate slate = new Slate();
            if (Find.AnyPlayerHomeMap != null)
            {
                slate.Set("map", Find.AnyPlayerHomeMap);
                slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(Find.AnyPlayerHomeMap));
            }

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(step.questScript, slate);
            if (quest == null)
            {
                reason = "HD_Questline_StartFailed".Translate();
                return false;
            }

            if (!quest.hidden && quest.root.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }

            if (!step.introText.NullOrEmpty())
            {
                Find.LetterStack.ReceiveLetter(step.introLabel, step.introText, LetterDefOf.PositiveEvent, null, GameComponent_HighContact.LowFaction, quest);
            }

            record.activeQuest = quest;
            record.state = QuestlineState.Active;
            if (record.startedTick < 0)
            {
                record.startedTick = now;
            }

            Messages.Message("HD_Questline_Started".Translate(def.Title), MessageTypeDefOf.PositiveEvent);
            return true;
        }

        /// <summary>What the step still waits for before its quest can be given, or null.</summary>
        private static string WaitingFor(QuestlineDef def, QuestlineStepDef step) =>
            def.needsCommLink && !GameComponent_FrontierProgram.HasCommLink() ? "HD_Questline_NeedsCommLink".Translate().Resolve()
            : step.MissingCompanies.Any() ? "HD_Questline_StepNeedsCompany".Translate(string.Join(", ", step.MissingCompanies.Select(TelegraphCompanies.Name))).Resolve()
            : null;

        private QuestlineStepDef CurrentStep(QuestlineDef def)
        {
            QuestlineRecord record = FindRecord(def.defName);
            int index = record?.currentStepIndex ?? 0;
            return record?.state != QuestlineState.Completed && def.steps != null && index < def.steps.Count ? def.steps[index] : null;
        }

        /// <summary>The id of the step that <see cref="ForceCompleteStep"/> would complete, or null.</summary>
        public string CurrentStepId(QuestlineDef def) => def.IsFrontierProgram ? CurrentProgramStep()?.Key : def.IsBridge ? null : CurrentStep(def)?.id;

        public string CurrentStepLabel(QuestlineDef def) => def.IsFrontierProgram ? CurrentProgramStep()?.Label : def.IsBridge ? null : CurrentStep(def)?.label;

        private static FrontierProgramStep CurrentProgramStep()
        {
            GameComponent_FrontierProgram program = GameComponent_FrontierProgram.Current;
            return program == null ? null : program.Stage <= FrontierProgramStage.PendingTrigger ? FrontierProgramStep.All[0] : program.CurrentStep;
        }

        /// <summary>Completes the current step for debugging. A step whose quest is not out yet is given and completed at once.</summary>
        public void ForceCompleteStep(QuestlineDef def)
        {
            if (def.IsFrontierProgram)
            {
                GameComponent_FrontierProgram.Current?.ForceCompleteStep();
                return;
            }

            QuestlineStepDef step = def.IsBridge ? null : CurrentStep(def);
            if (step == null)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            QuestlineRecord record = GetOrCreateRecord(def);
            if (record.activeQuest?.Historical != false && record.activeQuest?.State != QuestState.EndedSuccess
                && !StartStepQuest(def, record, step, now, out string reason, force: true))
            {
                Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return;
            }

            QuestForceCompletion.Complete(record.activeQuest);
            EvaluateGenericQuestline(def, now);
        }

        public bool TryStartQuestline(QuestlineDef def, out string reason)
        {
            reason = null;
            if (def == null)
            {
                reason = "HD_Questline_StartFailed".Translate();
                return false;
            }

            if (def.IsBridge)
            {
                reason = "HD_Questline_AutoManaged".Translate();
                return false;
            }

            QuestlineRecord record = GetOrCreateRecord(def);
            if (record.state != QuestlineState.Available)
            {
                reason = "HD_Questline_NotAvailable".Translate();
                return false;
            }

            if (def.steps == null || record.currentStepIndex < 0 || record.currentStepIndex >= def.steps.Count)
            {
                reason = "HD_Questline_NoQuestScript".Translate();
                return false;
            }

            return StartStepQuest(def, record, def.steps[record.currentStepIndex], Find.TickManager.TicksGame, out reason);
        }

        public QuestlineState GetState(QuestlineDef def)
        {
            if (def == null)
            {
                return QuestlineState.Locked;
            }

            if (def.IsBridge)
            {
                if (def.IsFrontierProgram)
                {
                    return GetFrontierProgramBridgeState();
                }

                return GetHighContactBridgeState(def);
            }

            QuestlineRecord record = FindRecord(def.defName);
            return record?.state ?? QuestlineState.Locked;
        }

        /// <summary>Whether a step of a generic questline (or one of its sub-lines) has been completed.</summary>
        public bool IsStepCompleted(QuestlineDef def, string stepId)
        {
            QuestlineRecord record = FindRecord(def?.defName);
            if (record == null)
            {
                return false;
            }

            return record.completedStepIds.Contains(stepId)
                || record.subLineRecords != null && record.subLineRecords.Any(s => s.completedStepIds.Contains(stepId));
        }

        /// <summary>The running or offered quest of a generic questline's step, or null when that step is not current.</summary>
        public Quest StepQuest(QuestlineDef def, string stepId)
        {
            QuestlineRecord record = FindRecord(def?.defName);
            return record?.activeQuest != null && record.currentStepIndex < def.steps.Count && def.steps[record.currentStepIndex].id == stepId
                ? record.activeQuest
                : null;
        }

        public QuestlineProgressSnapshot GetSnapshot(QuestlineDef def)
        {
            if (def == null)
            {
                return null;
            }

            QuestlineProgressSnapshot snapshot = BuildSnapshot(def);
            AddStepLinks(def, snapshot);
            AttachBriefs(def, snapshot);
            return snapshot;
        }

        private static void AddStepLinks(QuestlineDef def, QuestlineProgressSnapshot snapshot)
        {
            void Add(string stepId, QuestlineDef target, string targetStepId, bool incoming)
            {
                snapshot.Steps.Concat(snapshot.PreludeSteps).Concat(snapshot.SubLines.SelectMany(l => l.Steps))
                    .FirstOrDefault(s => s.Id == stepId)?.Links
                    .Add(new QuestlineStepLinkSnapshot { Target = target, TargetStepId = targetStepId, Incoming = incoming });
            }

            foreach (QuestlineDef other in DefDatabase<QuestlineDef>.AllDefsListForReading)
            {
                foreach (QuestlineStepLink link in other.stepLinks)
                {
                    if (other == def)
                    {
                        Add(link.step, link.questline, link.linkedStep, incoming: false);
                    }
                    else if (link.questline == def)
                    {
                        Add(link.linkedStep, other, link.step, incoming: true);
                    }
                }
            }
        }

        /// <summary>The words and the brief of each step's quest. A finished step keeps those of its last quest.</summary>
        private static void AttachBriefs(QuestlineDef def, QuestlineProgressSnapshot snapshot)
        {
            IEnumerable<QuestlineStepSnapshot> allSteps = snapshot.Steps.Concat(snapshot.SubLines.SelectMany(l => l.Steps));
            foreach (QuestlineStepSnapshot step in allSteps)
            {
                Quest quest = step.LinkedQuest;
                if (quest == null && step.State == QuestlineStepState.Completed)
                {
                    QuestScriptDef script = def.IsFrontierProgram ? FrontierProgramStep.All.FirstOrDefault(s => s.Key == step.Id)?.Script
                        : def.steps.Find(s => s.id == step.Id)?.questScript
                        ?? def.subLines.SelectMany(l => l.steps).FirstOrDefault(s => s.id == step.Id)?.questScript;
                    quest = script == null ? null : Find.QuestManager?.QuestsListForReading.LastOrDefault(q => q.root == script && !q.hidden);
                }

                step.Brief = QuestBrief.Of(quest);
                step.Dialogue = step.Brief == null ? null : quest.description.Resolve();
            }
        }

        private QuestlineProgressSnapshot BuildSnapshot(QuestlineDef def)
        {
            QuestlineProgressSnapshot snapshot = new QuestlineProgressSnapshot
            {
                Def = def,
                Conditions = BuildConditionStatuses(def)
            };

            if (def.IsBridge)
            {
                if (def.IsFrontierProgram)
                {
                    PopulateFrontierProgramSnapshot(def, snapshot);
                }
                else
                {
                    PopulateHighContactSnapshot(def, snapshot);
                }

                return snapshot;
            }

            QuestlineRecord record = FindRecord(def.defName);
            snapshot.State = record?.state ?? QuestlineState.Locked;
            snapshot.CurrentQuest = record?.activeQuest;

            if (def.HasSubLines)
            {
                PopulateGenericSubLinesSnapshot(def, record, snapshot);
                return snapshot;
            }

            int doneCount = 0;
            int totalCount = def.steps?.Count ?? 0;
            if (def.steps != null)
            {
                for (int i = 0; i < def.steps.Count; i++)
                {
                    QuestlineStepDef stepDef = def.steps[i];
                    QuestlineStepState stepState = QuestlineStepState.Locked;
                    Quest linked = null;
                    string note = string.Empty;

                    if (record != null)
                    {
                        if (record.completedStepIds.Contains(stepDef.id) || record.state == QuestlineState.Completed)
                        {
                            stepState = QuestlineStepState.Completed;
                            doneCount++;
                        }
                        else if (i == record.currentStepIndex)
                        {
                            if (record.state == QuestlineState.Active)
                            {
                                stepState = QuestlineStepState.Active;
                                linked = record.activeQuest;
                                note = linked != null ? FormatQuestState(linked.State) : string.Empty;
                            }
                            else if (record.state == QuestlineState.Available)
                            {
                                stepState = QuestlineStepState.Pending;
                                note = WaitingFor(def, stepDef) ?? string.Empty;
                            }
                            else if (record.state == QuestlineState.Failed)
                            {
                                stepState = QuestlineStepState.Failed;
                            }
                        }
                        else if (i > record.currentStepIndex && record.state != QuestlineState.Locked)
                        {
                            stepState = QuestlineStepState.Pending;
                        }
                    }

                    snapshot.Steps.Add(new QuestlineStepSnapshot
                    {
                        Id = stepDef.id,
                        Label = stepDef.ResolvedLabel,
                        Description = stepDef.description ?? string.Empty,
                        RewardSummary = stepDef.rewardSummary ?? string.Empty,
                        State = stepState,
                        LinkedQuest = linked,
                        StatusNote = note
                    });
                }
            }

            snapshot.CompletedStepCount = doneCount;
            snapshot.TotalStepCount = totalCount;
            snapshot.StatusSummary = totalCount > 0
                ? "HD_Questline_StepRatio".Translate(doneCount, totalCount).ToString()
                : StateLabel(snapshot.State);
            snapshot.CanStartManually = snapshot.State == QuestlineState.Available
                && def.steps != null
                && record != null
                && record.currentStepIndex < def.steps.Count
                && def.steps[record.currentStepIndex]?.questScript != null
                && WaitingFor(def, def.steps[record.currentStepIndex]) == null;

            if (!def.finalRewardLabel.NullOrEmpty())
            {
                snapshot.FinalRewardStep = new QuestlineStepSnapshot
                {
                    Id = "__FINAL_REWARD__",
                    Label = def.finalRewardLabel,
                    Description = def.finalRewardDescription ?? string.Empty,
                    State = snapshot.State == QuestlineState.Completed
                        ? QuestlineStepState.Completed
                        : (snapshot.State == QuestlineState.Active ? QuestlineStepState.Pending : QuestlineStepState.Locked),
                    StatusNote = snapshot.State == QuestlineState.Completed
                        ? "HD_Questline_Reward_Unlocked".Translate().ToString()
                        : "HD_Questline_Reward_Locked".Translate().ToString()
                };
            }

            return snapshot;
        }

        private static void PopulateGenericSubLinesSnapshot(QuestlineDef def, QuestlineRecord record, QuestlineProgressSnapshot snapshot)
        {
            int totalDone = 0;
            int totalSteps = 0;

            for (int s = 0; s < def.subLines.Count; s++)
            {
                QuestlineSubLineDef subDef = def.subLines[s];
                if (subDef == null)
                {
                    continue;
                }

                QuestlineRecord sub = record?.subLineRecords?.Find(r => r.defName == subDef.id);
                QuestlineState subState = sub?.state ?? (record != null && record.state != QuestlineState.Locked ? QuestlineState.Available : QuestlineState.Locked);
                QuestlineSubLineSnapshot subSnap = new QuestlineSubLineSnapshot
                {
                    Id = subDef.id,
                    Label = subDef.ResolvedLabel,
                    ShortLabel = subDef.ResolvedShortLabel,
                    EntryMet = subState != QuestlineState.Locked,
                    State = subState,
                    TotalStepCount = subDef.steps?.Count ?? 0,
                };

                int subDone = 0;
                if (subDef.steps != null)
                {
                    for (int i = 0; i < subDef.steps.Count; i++)
                    {
                        QuestlineStepDef stepDef = subDef.steps[i];
                        QuestlineStepState stepState = QuestlineStepState.Locked;
                        Quest linked = null;
                        string note = string.Empty;

                        if (sub != null)
                        {
                            if (sub.completedStepIds.Contains(stepDef.id) || sub.state == QuestlineState.Completed)
                            {
                                stepState = QuestlineStepState.Completed;
                                subDone++;
                            }
                            else if (i == sub.currentStepIndex)
                            {
                                if (sub.state == QuestlineState.Active)
                                {
                                    stepState = QuestlineStepState.Active;
                                    linked = sub.activeQuest;
                                    note = linked != null ? FormatQuestState(linked.State) : string.Empty;
                                    if (snapshot.CurrentQuest == null)
                                    {
                                        snapshot.CurrentQuest = linked;
                                    }
                                }
                                else if (sub.state == QuestlineState.Available)
                                {
                                    stepState = QuestlineStepState.Pending;
                                    note = WaitingFor(def, stepDef) ?? string.Empty;
                                }
                                else if (sub.state == QuestlineState.Failed)
                                {
                                    stepState = QuestlineStepState.Failed;
                                }
                            }
                            else if (i > sub.currentStepIndex && sub.state != QuestlineState.Locked)
                            {
                                stepState = QuestlineStepState.Pending;
                            }
                        }

                        subSnap.Steps.Add(new QuestlineStepSnapshot
                        {
                            Id = stepDef.id,
                            Label = stepDef.ResolvedLabel,
                            Description = stepDef.description ?? string.Empty,
                            RewardSummary = stepDef.rewardSummary ?? string.Empty,
                            State = stepState,
                            LinkedQuest = linked,
                            StatusNote = note,
                        });
                    }
                }

                subSnap.CompletedStepCount = subDone;
                subSnap.StatusSummary = subSnap.TotalStepCount > 0
                    ? "HD_Questline_StepRatio".Translate(subDone, subSnap.TotalStepCount).ToString()
                    : StateLabel(subState);
                snapshot.SubLines.Add(subSnap);
                totalDone += subDone;
                totalSteps += subSnap.TotalStepCount;
            }

            snapshot.CompletedStepCount = totalDone;
            snapshot.TotalStepCount = totalSteps;
            snapshot.StatusSummary = totalSteps > 0
                ? "HD_Questline_StepRatio".Translate(totalDone, totalSteps).ToString()
                : StateLabel(snapshot.State);
        }

        private QuestlineState GetHighContactBridgeState(QuestlineDef def)
        {
            GameComponent_HighContact hc = GameComponent_HighContact.Instance;
            if (def.IsHighContactUnified)
            {
                if (hc == null || hc.Stage == HighContactStage.Watching)
                {
                    return QuestlineState.Locked;
                }

                if (hc.IntranetAccess)
                {
                    return QuestlineState.Completed;
                }

                return QuestlineState.Active;
            }

            HighContactRoute route = FindHighContactRoute(hc, def.bridgeId);
            if (route == null)
            {
                return QuestlineState.Locked;
            }

            return route.State switch
            {
                HighContactRouteState.Active => QuestlineState.Active,
                HighContactRouteState.Completed => QuestlineState.Completed,
                HighContactRouteState.Sealed => QuestlineState.Failed,
                HighContactRouteState.Superseded => QuestlineState.Locked,
                _ => QuestlineState.Locked
            };
        }

        private void PopulateHighContactSnapshot(QuestlineDef def, QuestlineProgressSnapshot snapshot)
        {
            GameComponent_HighContact hc = GameComponent_HighContact.Instance;
            snapshot.State = GetHighContactBridgeState(def);

            if (!def.IsHighContactUnified)
            {
                return;
            }

            HighContactStage stage = hc?.Stage ?? HighContactStage.Watching;
            HighContactLine activeLine = ResolveHighContactLine(hc);
            bool isShort = HighContactLineUtility.IsShortLine(activeLine);
            bool unlocked = hc?.IntranetAccess == true;
            string doneNote = "HD_Questline_StepState_Completed".Translate().ToString();

            snapshot.CurrentQuest = hc?.LineQuest;

            // Prelude steps (2 steps)
            snapshot.PreludeSteps.Add(new QuestlineStepSnapshot
            {
                Id = "watch",
                Label = "HD_Questline_HC_Step_Watch".Translate().ToString(),
                Description = "HD_Questline_HC_Step_WatchDesc".Translate().ToString(),
                State = stage == HighContactStage.Watching ? QuestlineStepState.Active : QuestlineStepState.Completed,
                StatusNote = stage == HighContactStage.Watching ? "HD_Questline_HC_Watching".Translate().ToString() : doneNote
            });
            snapshot.PreludeSteps.Add(new QuestlineStepSnapshot
            {
                Id = "flyover",
                Label = "HD_Questline_HC_Step_Flyover".Translate().ToString(),
                Description = "HD_Questline_HC_Step_FlyoverDesc".Translate().ToString(),
                State = stage switch
                {
                    HighContactStage.Watching => QuestlineStepState.Locked,
                    HighContactStage.Contacted => QuestlineStepState.Active,
                    _ => QuestlineStepState.Completed
                },
                LinkedQuest = hc?.LineQuest,
                StatusNote = stage switch
                {
                    HighContactStage.LineStarted => doneNote,
                    HighContactStage.Contacted => "HD_Questline_HC_Contacted".Translate().ToString(),
                    _ => string.Empty
                }
            });

            // 3 Sub-lines
            snapshot.SubLines.Add(BuildHighContactSubLine(
                hc,
                "HD_HighContactRoute_Low",
                "HD_Questline_SubLine_Low".Translate().ToString(),
                "HD_Questline_SubLineShort_Low".Translate().ToString(),
                activeLine,
                isShort,
                stage));
            snapshot.SubLines.Add(BuildHighContactSubLine(
                hc,
                "HD_HighContactRoute_Union",
                "HD_Questline_SubLine_Union".Translate().ToString(),
                "HD_Questline_SubLineShort_Union".Translate().ToString(),
                activeLine,
                isShort,
                stage));
            snapshot.SubLines.Add(BuildHighContactSubLine(
                hc,
                "HD_HighContactRoute_Empire",
                (isShort ? "HD_Questline_SubLine_EmpireShort" : "HD_Questline_SubLine_Empire").Translate().ToString(),
                (isShort ? "HD_Questline_SubLineShort_EmpireShort" : "HD_Questline_SubLineShort_Empire").Translate().ToString(),
                activeLine,
                isShort,
                stage));

            // Final reward convergence node
            string rewardLabel = !def.finalRewardLabel.NullOrEmpty()
                ? def.finalRewardLabel
                : "HD_Questline_Intranet_Step".Translate().ToString();
            string rewardDesc = !def.finalRewardDescription.NullOrEmpty()
                ? def.finalRewardDescription
                : "HD_Questline_Intranet_StepDesc".Translate().ToString();
            string rewardNote = unlocked
                ? (hc?.IntranetGrantedBy != null
                    ? "HD_Questline_Reward_GrantedBy".Translate(hc.IntranetGrantedBy.LabelCapFor(hc.Line)).ToString()
                    : "HD_Questline_Intranet_Unlocked".Translate().ToString())
                : "HD_Questline_Intranet_Locked".Translate().ToString();

            snapshot.FinalRewardStep = new QuestlineStepSnapshot
            {
                Id = "__FINAL_REWARD__",
                Label = rewardLabel,
                Description = rewardDesc,
                State = unlocked
                    ? QuestlineStepState.Completed
                    : (stage == HighContactStage.LineStarted ? QuestlineStepState.Pending : QuestlineStepState.Locked),
                StatusNote = rewardNote
            };

            // Overall progress: prelude + best/winning sub-line + final reward
            int preludeDone = snapshot.PreludeSteps.Count(s => s.State == QuestlineStepState.Completed);
            int preludeTotal = snapshot.PreludeSteps.Count;

            QuestlineSubLineSnapshot bestSub = null;
            if (unlocked && hc?.IntranetGrantedBy != null)
            {
                bestSub = snapshot.SubLines.FirstOrDefault(s => s.Id == hc.IntranetGrantedBy.defName);
            }

            if (bestSub == null)
            {
                bestSub = snapshot.SubLines
                    .OrderByDescending(s => s.State == QuestlineState.Completed ? 1 : 0)
                    .ThenByDescending(s => s.CompletedStepCount)
                    .ThenByDescending(s => s.State == QuestlineState.Active ? 1 : 0)
                    .FirstOrDefault();
            }

            int subDone = bestSub?.CompletedStepCount ?? 0;
            int subTotal = bestSub?.TotalStepCount ?? (isShort ? 3 : 5);
            int rewardDone = unlocked ? 1 : 0;

            snapshot.CompletedStepCount = preludeDone + subDone + rewardDone;
            snapshot.TotalStepCount = preludeTotal + subTotal + 1;

            if (unlocked)
            {
                snapshot.StatusSummary = "HD_Questline_Intranet_Unlocked".Translate().ToString();
            }
            else if (stage == HighContactStage.Watching)
            {
                snapshot.StatusSummary = "HD_Questline_HC_Watching".Translate().ToString();
            }
            else if (stage == HighContactStage.Contacted)
            {
                snapshot.StatusSummary = "HD_Questline_HC_Contacted".Translate().ToString();
            }
            else
            {
                QuestlineSubLineSnapshot activeSub = snapshot.SubLines
                    .Where(s => s.State == QuestlineState.Active)
                    .OrderByDescending(s => s.CompletedStepCount)
                    .FirstOrDefault();
                snapshot.StatusSummary = activeSub != null
                    ? "HD_Questline_ActiveSubLineSummary".Translate(activeSub.ShortLabel, activeSub.StatusSummary).ToString()
                    : "HD_Questline_HC_LineStarted".Translate().ToString();
            }
        }

        private static QuestlineSubLineSnapshot BuildHighContactSubLine(
            GameComponent_HighContact hc,
            string routeDefName,
            string label,
            string shortLabel,
            HighContactLine activeLine,
            bool isShort,
            HighContactStage stage)
        {
            QuestlineSubLineSnapshot sub = new QuestlineSubLineSnapshot
            {
                Id = routeDefName,
                Label = label,
                ShortLabel = shortLabel
            };

            // Entry condition evaluation
            if (isShort)
            {
                sub.EntryRequirement = "HD_Questline_ShortLineOpen".Translate().ToString();
                sub.EntryMet = stage == HighContactStage.LineStarted;
            }
            else if (routeDefName == "HD_HighContactRoute_Low")
            {
                Faction low = GameComponent_HighContact.LowFaction;
                int gw = low?.PlayerGoodwill ?? int.MinValue;
                string fName = low?.def?.LabelCap.ToString() ?? GameComponent_HighContact.LowFactionDefName;
                sub.EntryRequirement = "HD_Questline_Cond_FactionGoodwill".Translate(
                    fName,
                    HighContactRoute_Low.CommonEntryGoodwill,
                    low != null ? gw.ToString() : "-").ToString();
                sub.EntryMet = low != null && gw >= HighContactRoute_Low.CommonEntryGoodwill;
            }
            else if (routeDefName == "HD_HighContactRoute_Union")
            {
                sub.EntryRequirement = "HD_HighContactRoute_Union_Entry".Translate().ToString();
                sub.EntryMet = GameComponent_HighContact.UnionAlly() != null;
            }
            else if (routeDefName == "HD_HighContactRoute_Empire")
            {
                if (!ModsConfig.RoyaltyActive)
                {
                    sub.EntryRequirement = "HD_Questline_Cond_Royalty".Translate().ToString();
                    sub.EntryMet = false;
                }
                else
                {
                    Faction empire = GameComponent_HighContact.EmpireFaction;
                    sub.EntryRequirement = "HD_HighContactRoute_Empire_Entry".Translate().ToString();
                    sub.EntryMet = empire != null && !empire.defeated && empire.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Ally;
                }
            }

            IReadOnlyList<string> stepIds = GetHighContactStepSequence(routeDefName, activeLine);
            if (routeDefName == "HD_HighContactRoute_Empire" && !isShort && !ModsConfig.RoyaltyActive)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepIds[i], QuestlineStepState.Locked));
                }

                sub.State = QuestlineState.Locked;
                sub.StatusSummary = "HD_Questline_HC_NeedsRoyalty".Translate().ToString();
                sub.CompletedStepCount = 0;
                sub.TotalStepCount = sub.Steps.Count;
                return sub;
            }

            HighContactRoute route = FindHighContactRoute(hc, routeDefName);
            if (route == null)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepIds[i], QuestlineStepState.Locked));
                }

                sub.State = QuestlineState.Locked;
                sub.StatusSummary = "HD_Questline_HC_NotActive".Translate().ToString();
                sub.CompletedStepCount = 0;
                sub.TotalStepCount = sub.Steps.Count;
                return sub;
            }

            sub.State = route.State switch
            {
                HighContactRouteState.Active => QuestlineState.Active,
                HighContactRouteState.Completed => QuestlineState.Completed,
                HighContactRouteState.Sealed => QuestlineState.Failed,
                HighContactRouteState.Superseded => QuestlineState.Locked,
                _ => QuestlineState.Locked
            };

            int currentIdx = -1;
            if (!route.Step.NullOrEmpty())
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    if (stepIds[i] == route.Step)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }

            string doneNote = "HD_Questline_StepState_Completed".Translate().ToString();
            if (route.State == HighContactRouteState.Locked)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepIds[i], QuestlineStepState.Locked));
                }

                sub.StatusSummary = route.CommonEntryText().Resolve();
            }
            else if (routeDefName == "HD_HighContactRoute_Union" && route.Step == HighContactRoute_Union.PayoutStep)
            {
                string[] prePayout = isShort ? new[] { "2C" } : new[] { "1", "2" };
                for (int i = 0; i < prePayout.Length; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, prePayout[i], QuestlineStepState.Completed, statusNote: doneNote));
                }

                bool payoutDone = route.State == HighContactRouteState.Completed;
                string payoutNote = payoutDone
                    ? "HD_Questline_State_Completed".Translate().ToString()
                    : (route.RemainingWaitTicks > 0
                        ? "HD_Questline_WaitingTime".Translate(route.RemainingWaitTicks.ToStringTicksToPeriod()).ToString()
                        : "HD_Questline_StepPreparing".Translate().ToString());
                sub.Steps.Add(BuildHighContactStepSnapshot(
                    routeDefName,
                    HighContactRoute_Union.PayoutStep,
                    payoutDone ? QuestlineStepState.Completed : QuestlineStepState.Active,
                    linkedQuest: route.StepQuest,
                    statusNote: payoutNote));
                sub.StatusSummary = payoutDone
                    ? "HD_Questline_HC_PayoutDone".Translate().ToString()
                    : "HD_Questline_CurrentStepSummary".Translate(route.StepLabel).ToString();
            }
            else if (route.State == HighContactRouteState.Active)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    string stepId = stepIds[i];
                    if (currentIdx >= 0 && i < currentIdx)
                    {
                        sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepId, QuestlineStepState.Completed, statusNote: doneNote));
                    }
                    else if (i == currentIdx)
                    {
                        string note = route.StepQuest != null
                            ? FormatQuestState(route.StepQuest.State)
                            : (route.RemainingWaitTicks > 0
                                ? "HD_Questline_WaitingTime".Translate(route.RemainingWaitTicks.ToStringTicksToPeriod()).ToString()
                                : "HD_Questline_StepPreparing".Translate().ToString());
                        sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepId, QuestlineStepState.Active, linkedQuest: route.StepQuest, statusNote: note));
                    }
                    else
                    {
                        sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepId, QuestlineStepState.Pending));
                    }
                }

                sub.StatusSummary = "HD_Questline_CurrentStepSummary".Translate(route.StepLabel).ToString();
            }
            else if (route.State == HighContactRouteState.Completed)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepIds[i], QuestlineStepState.Completed, statusNote: doneNote));
                }

                sub.StatusSummary = "HD_Questline_State_Completed".Translate().ToString();
            }
            else if (route.State == HighContactRouteState.Sealed)
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    QuestlineStepState stepState = currentIdx >= 0
                        ? (i < currentIdx ? QuestlineStepState.Completed : (i == currentIdx ? QuestlineStepState.Failed : QuestlineStepState.Locked))
                        : QuestlineStepState.Locked;
                    sub.Steps.Add(BuildHighContactStepSnapshot(
                        routeDefName,
                        stepIds[i],
                        stepState,
                        statusNote: stepState == QuestlineStepState.Completed ? doneNote : string.Empty));
                }

                sub.StatusSummary = "HD_Questline_HC_Sealed".Translate().ToString();
            }
            else if (route.State == HighContactRouteState.Superseded)
            {
                sub.IsSuperseded = true;
                for (int i = 0; i < stepIds.Count; i++)
                {
                    QuestlineStepState stepState = currentIdx >= 0 && i < currentIdx
                        ? QuestlineStepState.Completed
                        : QuestlineStepState.Locked;
                    sub.Steps.Add(BuildHighContactStepSnapshot(
                        routeDefName,
                        stepIds[i],
                        stepState,
                        statusNote: stepState == QuestlineStepState.Completed ? doneNote : string.Empty));
                }

                sub.StatusSummary = "HD_Questline_HC_Superseded".Translate().ToString();
            }
            else
            {
                for (int i = 0; i < stepIds.Count; i++)
                {
                    sub.Steps.Add(BuildHighContactStepSnapshot(routeDefName, stepIds[i], QuestlineStepState.Locked));
                }

                sub.StatusSummary = route.StatusLine();
            }

            sub.TotalStepCount = sub.Steps.Count;
            sub.CompletedStepCount = sub.Steps.Count(s => s.State == QuestlineStepState.Completed);
            return sub;
        }

        private static HighContactLine ResolveHighContactLine(GameComponent_HighContact hc)
        {
            return hc != null && hc.Stage == HighContactStage.LineStarted
                ? hc.Line
                : HighContactLineUtility.LineOf(Find.Scenario);
        }

        private static IReadOnlyList<string> GetHighContactStepSequence(string routeDefName, HighContactLine line)
        {
            return routeDefName switch
            {
                "HD_HighContactRoute_Low" => HighContactRoute_Low.StepsForLine(line),
                "HD_HighContactRoute_Union" => HighContactRoute_Union.StepsForLine(line),
                "HD_HighContactRoute_Empire" => HighContactRoute_Empire.StepsForLine(line),
                _ => Array.Empty<string>()
            };
        }

        private static QuestlineStepSnapshot BuildHighContactStepSnapshot(
            string routeDefName,
            string stepId,
            QuestlineStepState state,
            Quest linkedQuest = null,
            string statusNote = null)
        {
            string labelKey = routeDefName + "_Step_" + stepId;
            string descKey = "HD_Questline_StepDesc_" + routeDefName + "_" + stepId;
            return new QuestlineStepSnapshot
            {
                Id = stepId,
                Label = labelKey.CanTranslate() ? labelKey.Translate().ToString() : stepId,
                Description = descKey.CanTranslate() ? descKey.Translate().ToString() : string.Empty,
                State = state,
                LinkedQuest = linkedQuest,
                StatusNote = statusNote ?? string.Empty
            };
        }

        private static HighContactRoute FindHighContactRoute(GameComponent_HighContact hc, string routeDefName)
        {
            if (hc?.Routes == null || routeDefName.NullOrEmpty())
            {
                return null;
            }

            for (int i = 0; i < hc.Routes.Count; i++)
            {
                HighContactRoute r = hc.Routes[i];
                if (r?.def?.defName == routeDefName)
                {
                    return r;
                }
            }

            return null;
        }

        public bool ArePrerequisitesMet(QuestlineDef def)
        {
            if (def?.prerequisites == null || def.prerequisites.Count == 0)
            {
                return true;
            }

            if (def.requireAnyPrerequisite)
            {
                for (int i = 0; i < def.prerequisites.Count; i++)
                {
                    if (GetState(def.prerequisites[i]) == QuestlineState.Completed)
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int i = 0; i < def.prerequisites.Count; i++)
            {
                if (GetState(def.prerequisites[i]) != QuestlineState.Completed)
                {
                    return false;
                }
            }

            return true;
        }

        public bool AreIndependentConditionsMet(QuestlineDef def)
        {
            List<QuestlineConditionStatus> conditions = BuildIndependentConditions(def);
            for (int i = 0; i < conditions.Count; i++)
            {
                if (!conditions[i].Met)
                {
                    return false;
                }
            }

            return true;
        }

        private List<QuestlineConditionStatus> BuildConditionStatuses(QuestlineDef def)
        {
            List<QuestlineConditionStatus> list = new List<QuestlineConditionStatus>();

            if (def?.prerequisites != null && def.prerequisites.Count > 0)
            {
                for (int i = 0; i < def.prerequisites.Count; i++)
                {
                    QuestlineDef prereq = def.prerequisites[i];
                    if (prereq == null)
                    {
                        continue;
                    }

                    string key = def.requireAnyPrerequisite ? "HD_Questline_Cond_PrereqAny" : "HD_Questline_Cond_Prereq";
                    list.Add(new QuestlineConditionStatus
                    {
                        Label = key.Translate(prereq.Title).ToString(),
                        Met = GetState(prereq) == QuestlineState.Completed
                    });
                }
            }

            if (def?.IsFrontierProgram == true)
            {
                list.AddRange(BuildFrontierProgramTriggerConditions());
                list.AddRange(BuildIndependentConditions(def));
                return list;
            }

            if (def?.IsHighContactUnified == true)
            {
                list.AddRange(BuildHighContactTriggerConditions());
                list.AddRange(BuildIndependentConditions(def));
                return list;
            }

            list.AddRange(BuildIndependentConditions(def));
            return list;
        }

        private static QuestlineState GetFrontierProgramBridgeState()
        {
            GameComponent_FrontierProgram fp = GameComponent_FrontierProgram.Current;
            if (fp == null)
            {
                return QuestlineState.Locked;
            }

            return fp.Stage switch
            {
                FrontierProgramStage.Inactive => QuestlineState.Locked,
                FrontierProgramStage.PendingTrigger => QuestlineState.Locked,
                FrontierProgramStage.Completed => QuestlineState.Completed,
                _ => QuestlineState.Active
            };
        }

        private static void PopulateFrontierProgramSnapshot(QuestlineDef def, QuestlineProgressSnapshot snapshot)
        {
            GameComponent_FrontierProgram fp = GameComponent_FrontierProgram.Current;
            FrontierProgramStage stage = fp?.Stage ?? FrontierProgramStage.Inactive;
            snapshot.State = GetFrontierProgramBridgeState();
            snapshot.CurrentQuest = fp?.StepQuest;
            snapshot.RequiredSubLineCompletions = GameComponent_FrontierProgram.RequiredMidTasks;
            bool started = stage > FrontierProgramStage.PendingTrigger;
            bool completed = stage == FrontierProgramStage.Completed;
            bool midReached = fp?.IsMidTaskPhaseReached == true;
            bool inspReached = fp?.IsInspectionReached == true;
            string waiting = stage == FrontierProgramStage.PendingTrigger
                ? "HD_Questline_FP_PendingTrigger".Translate(fp.RemainingTriggerTicks.ToStringTicksToPeriod()).ToString()
                : "HD_Questline_FP_ProgramOnly".Translate().ToString();

            QuestlineStepSnapshot BuildStep(FrontierProgramStep step, QuestlineStepState state, Quest linkedQuest)
            {
                List<string> stepRewards = new List<string>();
                if (step.Unlocks.Length > 0)
                {
                    stepRewards.Add("HD_Questline_FP_UnlockReward".Translate(step.UnlockNames).ToString());
                }

                if (step.RewardDocLabel is string docLabel)
                {
                    stepRewards.Add(docLabel);
                }

                return new QuestlineStepSnapshot
                {
                    Id = step.Key,
                    Label = step.Label,
                    Description = step.Description,
                    RewardSummary = string.Join(", ", stepRewards),
                    State = state,
                    LinkedQuest = state == QuestlineStepState.Active ? linkedQuest : null,
                    StatusNote = state switch
                    {
                        QuestlineStepState.Completed => "HD_Questline_StepState_Completed".Translate().ToString(),
                        QuestlineStepState.Active => linkedQuest != null
                            ? FormatQuestState(linkedQuest.State)
                            : (fp?.WaitsForCommLink == true ? "HD_Questline_NeedsCommLink" : "HD_Questline_StepPreparing").Translate().ToString(),
                        QuestlineStepState.Locked => waiting,
                        _ => string.Empty
                    }
                };
            }

            // 1. Prelude: 5 sequential tutorial steps
            foreach (FrontierProgramStep step in FrontierProgramStep.PreludeSteps)
            {
                QuestlineStepState state = !started ? QuestlineStepState.Locked
                    : (midReached || step.Stage < stage) ? QuestlineStepState.Completed
                    : step.Stage == stage ? QuestlineStepState.Active
                    : QuestlineStepState.Pending;
                snapshot.PreludeSteps.Add(BuildStep(step, state, fp?.StepQuest));
            }

            // 2. Mid-game simultaneous open pool (5 tasks; any 3 advance to Inspection)
            foreach (FrontierProgramStep mid in FrontierProgramStep.MidTaskSteps)
            {
                bool midDone = fp?.IsMidTaskCompleted(mid.Stage) == true;
                QuestlineStepState stepState = !started ? QuestlineStepState.Locked
                    : midDone ? QuestlineStepState.Completed
                    : midReached ? QuestlineStepState.Active
                    : QuestlineStepState.Pending;
                QuestlineState subState = !started ? QuestlineState.Locked
                    : midDone ? QuestlineState.Completed
                    : midReached ? QuestlineState.Active
                    : QuestlineState.Locked;

                Quest midQuest = fp?.MidTaskQuest(mid.Stage);
                QuestlineStepSnapshot stepSnap = BuildStep(mid, stepState, midQuest);
                snapshot.SubLines.Add(new QuestlineSubLineSnapshot
                {
                    Id = mid.Key,
                    Label = mid.Label,
                    ShortLabel = mid.Label,
                    State = subState,
                    Steps = new List<QuestlineStepSnapshot> { stepSnap },
                    CompletedStepCount = midDone ? 1 : 0,
                    TotalStepCount = 1,
                    StatusSummary = stepSnap.StatusNote
                });
            }

            // 3. Converged post-merge finale step (Inspection)
            foreach (FrontierProgramStep fin in FrontierProgramStep.FinaleSteps)
            {
                QuestlineStepState state = !started ? QuestlineStepState.Locked
                    : completed ? QuestlineStepState.Completed
                    : inspReached ? QuestlineStepState.Active
                    : QuestlineStepState.Pending;
                snapshot.Steps.Add(BuildStep(fin, state, fp?.StepQuest));
            }

            // 4. Final Reward (Debt Cancelled)
            snapshot.FinalRewardStep = new QuestlineStepSnapshot
            {
                Id = "__FINAL_REWARD__",
                Label = def.finalRewardLabel,
                Description = def.finalRewardDescription ?? string.Empty,
                State = completed ? QuestlineStepState.Completed : started ? QuestlineStepState.Pending : QuestlineStepState.Locked,
                StatusNote = ProgramDebtNote() ?? (completed ? "HD_Questline_Reward_Unlocked" : "HD_Questline_FP_FinalRewardWaiting").Translate().ToString()
            };

            int preludeDone = snapshot.PreludeSteps.Count(s => s.State == QuestlineStepState.Completed);
            int midCounted = Math.Min(GameComponent_FrontierProgram.RequiredMidTasks, fp?.CompletedMidTaskCount ?? 0);
            int finDone = snapshot.Steps.Count(s => s.State == QuestlineStepState.Completed);
            snapshot.CompletedStepCount = preludeDone + midCounted + finDone;
            snapshot.TotalStepCount = snapshot.PreludeSteps.Count + GameComponent_FrontierProgram.RequiredMidTasks + snapshot.Steps.Count;

            snapshot.StatusSummary = !started ? waiting
                : completed ? StateLabel(QuestlineState.Completed)
                : stage == FrontierProgramStage.MidTasks
                    ? "HD_Questline_FP_MidTasksSummary".Translate(fp.CompletedMidTaskCount, GameComponent_FrontierProgram.RequiredMidTasks).ToString()
                    : "HD_Questline_CurrentStepSummary".Translate(fp.CurrentStep?.Label ?? string.Empty).ToString();
        }

        /// <summary>What is still owed of the program debt and until when, or null without one.</summary>
        private static string ProgramDebtNote()
        {
            Economy.LoanAccount debt = Economy.GameComponent_Loans.Current?.ProgramDebt?.Account;
            if (debt == null)
            {
                return null;
            }

            int now = Find.TickManager.TicksGame;
            string owed = debt.OwedAt(now, Economy.LoanRules.Terms).ToString("N0");
            return debt.Overdue(now)
                ? "HD_Questline_FP_DebtOverdue".Translate(owed).ToString()
                : "HD_Questline_FP_DebtNote".Translate(owed, (debt.DueTick - now).ToStringTicksToPeriod()).ToString();
        }

        private static List<QuestlineConditionStatus> BuildFrontierProgramTriggerConditions()
        {
            GameComponent_FrontierProgram fp = GameComponent_FrontierProgram.Current;
            bool eligible = fp?.IsScenarioEligible == true;
            bool started = fp != null && fp.Stage > FrontierProgramStage.PendingTrigger;
            return new List<QuestlineConditionStatus>
            {
                new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_ProgramScenario".Translate().ToString(),
                    Met = eligible
                },
                new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_StartDelay3h".Translate().ToString(),
                    Met = started
                }
            };
        }

        private static List<QuestlineConditionStatus> BuildHighContactTriggerConditions()
        {
            List<QuestlineConditionStatus> list = new List<QuestlineConditionStatus>();
            GameComponent_HighContact hc = GameComponent_HighContact.Instance;
            bool passed = hc != null && hc.Stage != HighContactStage.Watching;

            ResearchProjectDef r1 = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(GameComponent_HighContact.MachiningResearch);
            if (r1 != null)
            {
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_Research".Translate(r1.LabelCap).ToString(),
                    Met = passed || r1.IsFinished
                });
            }

            ResearchProjectDef r2 = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(GameComponent_HighContact.ColdWarResearch);
            if (r2 != null)
            {
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_Research".Translate(r2.LabelCap).ToString(),
                    Met = passed || r2.IsFinished
                });
            }

            ThingDef machiningDef = DefDatabase<ThingDef>.GetNamedSilentFail(GameComponent_HighContact.MachiningCenterDefName);
            ThingDef radioDef = DefDatabase<ThingDef>.GetNamedSilentFail(GameComponent_HighContact.RadioDefName);
            bool hasMachining = passed;
            bool hasRadio = passed;
            float bestWatts = 0f;

            if (Find.Maps != null)
            {
                for (int i = 0; i < Find.Maps.Count; i++)
                {
                    Map map = Find.Maps[i];
                    if (map == null || !map.IsPlayerHome)
                    {
                        continue;
                    }

                    if (!hasMachining && GameComponent_HighContact.HasBuilding(map, GameComponent_HighContact.MachiningCenterDefName))
                    {
                        hasMachining = true;
                    }

                    if (!hasRadio && GameComponent_HighContact.HasBuilding(map, GameComponent_HighContact.RadioDefName))
                    {
                        hasRadio = true;
                    }

                    float watts = GameComponent_HighContact.RatedGeneratorWatts(map);
                    if (watts > bestWatts)
                    {
                        bestWatts = watts;
                    }
                }
            }

            list.Add(new QuestlineConditionStatus
            {
                Label = "HD_Questline_Cond_Building".Translate(machiningDef?.LabelCap.ToString() ?? GameComponent_HighContact.MachiningCenterDefName).ToString(),
                Met = hasMachining
            });

            list.Add(new QuestlineConditionStatus
            {
                Label = "HD_Questline_Cond_Building".Translate(radioDef?.LabelCap.ToString() ?? GameComponent_HighContact.RadioDefName).ToString(),
                Met = hasRadio
            });

            list.Add(new QuestlineConditionStatus
            {
                Label = "HD_Questline_Cond_Power".Translate(
                    GameComponent_HighContact.RequiredGeneratorWatts.ToString("N0"),
                    bestWatts.ToString("N0")).ToString(),
                Met = passed || bestWatts > GameComponent_HighContact.RequiredGeneratorWatts
            });

            return list;
        }

        public static List<QuestlineDef> GetDependentQuestlines(QuestlineDef def)
        {
            List<QuestlineDef> result = new List<QuestlineDef>();
            if (def == null)
            {
                return result;
            }

            List<QuestlineDef> all = DefDatabase<QuestlineDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                QuestlineDef other = all[i];
                if (other?.prerequisites != null && other.prerequisites.Contains(def))
                {
                    result.Add(other);
                }
            }

            result.Sort((a, b) =>
            {
                int cmp = a.order.CompareTo(b.order);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.defName, b.defName);
            });
            return result;
        }

        private static List<QuestlineConditionStatus> BuildIndependentConditions(QuestlineDef def)
        {
            List<QuestlineConditionStatus> list = new List<QuestlineConditionStatus>();
            if (def == null)
            {
                return list;
            }

            if (def.requiredResearch != null)
            {
                for (int i = 0; i < def.requiredResearch.Count; i++)
                {
                    ResearchProjectDef proj = def.requiredResearch[i];
                    if (proj == null)
                    {
                        continue;
                    }

                    list.Add(new QuestlineConditionStatus
                    {
                        Label = "HD_Questline_Cond_Research".Translate(proj.LabelCap).ToString(),
                        Met = proj.IsFinished
                    });
                }
            }

            if (def.minWealth > 0f)
            {
                float maxWealth = 0f;
                if (Find.Maps != null)
                {
                    for (int i = 0; i < Find.Maps.Count; i++)
                    {
                        Map map = Find.Maps[i];
                        if (map != null && map.IsPlayerHome && map.wealthWatcher.WealthTotal > maxWealth)
                        {
                            maxWealth = map.wealthWatcher.WealthTotal;
                        }
                    }
                }

                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_Wealth".Translate(def.minWealth.ToString("N0"), maxWealth.ToString("N0")).ToString(),
                    Met = maxWealth >= def.minWealth
                });
            }

            if (def.minDaysPassed > 0f)
            {
                float daysPassed = Find.TickManager != null ? GenDate.DaysPassedFloat : 0f;
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_MinDays".Translate(def.minDaysPassed.ToString("0"), Math.Floor(daysPassed).ToString("0")).ToString(),
                    Met = daysPassed >= def.minDaysPassed
                });
            }

            if (def.requireProtectionEnded)
            {
                Economy.GameComponent_CommercialUnionProtection prot = Economy.GameComponent_CommercialUnionProtection.Current;
                bool ended = prot == null || !prot.IsProtectionActive;
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_ProtectionEnded".Translate().ToString(),
                    Met = ended
                });
            }

            if (!def.requiredFaction.NullOrEmpty() && def.minFactionGoodwill > int.MinValue)
            {
                FactionDef fDef = DefDatabase<FactionDef>.GetNamedSilentFail(def.requiredFaction);
                Faction faction = fDef == null
                    ? null
                    : Find.FactionManager?.AllFactionsListForReading.FirstOrDefault(f => f.def == fDef && !f.defeated);
                int gw = faction?.PlayerGoodwill ?? int.MinValue;
                string fLabel = fDef?.LabelCap.ToString() ?? def.requiredFaction;
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_FactionGoodwill".Translate(fLabel, def.minFactionGoodwill, faction != null ? gw.ToString() : "-").ToString(),
                    Met = faction != null && gw >= def.minFactionGoodwill
                });
            }

            if (def.requireIntranet)
            {
                bool met = GameComponent_HighContact.Instance?.IntranetAccess == true;
                list.Add(new QuestlineConditionStatus
                {
                    Label = "HD_Questline_Cond_Intranet".Translate().ToString(),
                    Met = met
                });
            }

            if (def.requiredUnlockedCompanies != null && def.requiredUnlockedCompanies.Count > 0)
            {
                Economy.GameComponent_CompanyRelations rel = Economy.GameComponent_CompanyRelations.Current;
                for (int i = 0; i < def.requiredUnlockedCompanies.Count; i++)
                {
                    TelegraphCompany company = def.requiredUnlockedCompanies[i];
                    list.Add(new QuestlineConditionStatus
                    {
                        Label = "HD_Questline_Cond_CompanyUnlocked".Translate(TelegraphCompanies.Name(company)).ToString(),
                        Met = rel?.IsUnlocked(company) == true
                    });
                }
            }

            if (def.requiredCompanyTrust != null && def.requiredCompanyTrust.Count > 0)
            {
                Economy.GameComponent_CompanyRelations rel = Economy.GameComponent_CompanyRelations.Current;
                for (int i = 0; i < def.requiredCompanyTrust.Count; i++)
                {
                    QuestlineCompanyTrustRequirement req = def.requiredCompanyTrust[i];
                    if (req == null) continue;
                    string companyName = TelegraphCompanies.Name(req.company);

                    if (req.minTrust >= 0f)
                    {
                        float current = rel?.GetTrust(req.company) ?? 0f;
                        list.Add(new QuestlineConditionStatus
                        {
                            Label = "HD_Questline_Cond_CompanyTrust".Translate(
                                companyName,
                                req.minTrust.ToString("0.##"),
                                current.ToString("0.##")).ToString(),
                            Met = current >= req.minTrust
                        });
                    }

                    if (req.minBaseTrust >= 0f)
                    {
                        float currentBase = rel?.GetBaseTrust(req.company) ?? 0f;
                        list.Add(new QuestlineConditionStatus
                        {
                            Label = "HD_Questline_Cond_CompanyBaseTrust".Translate(
                                companyName,
                                req.minBaseTrust.ToString("0.##"),
                                currentBase.ToString("0.##")).ToString(),
                            Met = currentBase >= req.minBaseTrust
                        });
                    }

                    if (req.minActivityTrust > -900f)
                    {
                        float currentAct = rel?.GetActivityTrust(req.company) ?? 0f;
                        string actText = currentAct > 0f ? "+" + currentAct.ToString("0.##") : currentAct.ToString("0.##");
                        string minText = req.minActivityTrust > 0f ? "+" + req.minActivityTrust.ToString("0.##") : req.minActivityTrust.ToString("0.##");
                        list.Add(new QuestlineConditionStatus
                        {
                            Label = "HD_Questline_Cond_CompanyActivityTrust".Translate(
                                companyName,
                                minText,
                                actText).ToString(),
                            Met = currentAct >= req.minActivityTrust
                        });
                    }
                }
            }

            if (def.requiredCompletedSteps != null)
            {
                for (int i = 0; i < def.requiredCompletedSteps.Count; i++)
                {
                    QuestlineStepRequirement req = def.requiredCompletedSteps[i];
                    if (req?.questline == null || req.step.NullOrEmpty())
                    {
                        continue;
                    }

                    string stepLabel = req.questline.FindStepDef(req.step)?.ResolvedLabel ?? req.step;
                    list.Add(new QuestlineConditionStatus
                    {
                        Label = "HD_Questline_Cond_Step".Translate(stepLabel).ToString(),
                        Met = Current?.IsStepCompleted(req.questline, req.step) == true
                    });
                }
            }

            if (def.customConditionClass != null)
            {
                try
                {
                    if (Activator.CreateInstance(def.customConditionClass) is IQuestlineCondition custom)
                    {
                        custom.IsMet(out string customLabel, out bool customMet);
                        list.Add(new QuestlineConditionStatus
                        {
                            Label = customLabel ?? def.customConditionClass.Name,
                            Met = customMet
                        });
                    }
                }
                catch (Exception ex)
                {
                    Log.WarningOnce($"Helodrace: Failed to evaluate questline condition '{def.customConditionClass.FullName}': {ex.Message}", 88231409);
                }
            }

            return list;
        }

        public static Dictionary<QuestlineDef, int> ComputeTopologicalColumns(IReadOnlyList<QuestlineDef> defs)
        {
            Dictionary<QuestlineDef, int> result = new Dictionary<QuestlineDef, int>();
            HashSet<QuestlineDef> visiting = new HashSet<QuestlineDef>();

            int Depth(QuestlineDef node)
            {
                if (node == null)
                {
                    return 0;
                }

                if (result.TryGetValue(node, out int cached))
                {
                    return cached;
                }

                if (node.graphColumn >= 0)
                {
                    result[node] = node.graphColumn;
                    return node.graphColumn;
                }

                if (!visiting.Add(node))
                {
                    return 0;
                }

                int col = 0;
                if (node.prerequisites != null)
                {
                    for (int i = 0; i < node.prerequisites.Count; i++)
                    {
                        int parentCol = Depth(node.prerequisites[i]);
                        if (parentCol + 1 > col)
                        {
                            col = parentCol + 1;
                        }
                    }
                }

                visiting.Remove(node);
                result[node] = col;
                return col;
            }

            for (int i = 0; i < defs.Count; i++)
            {
                Depth(defs[i]);
            }

            return result;
        }

        public static string StateLabel(QuestlineState state)
        {
            return ("HD_Questline_State_" + state).Translate().ToString();
        }

        public static string StepStateLabel(QuestlineStepState state)
        {
            return ("HD_Questline_StepState_" + state).Translate().ToString();
        }

        private static string FormatQuestState(QuestState state)
        {
            return ("HD_Questline_QuestState_" + state).Translate().ToString();
        }

        private QuestlineRecord FindRecord(string defName)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i]?.defName == defName)
                {
                    return records[i];
                }
            }

            return null;
        }

        private QuestlineRecord GetOrCreateRecord(QuestlineDef def)
        {
            QuestlineRecord record = FindRecord(def.defName);
            if (record != null)
            {
                return record;
            }

            record = new QuestlineRecord { defName = def.defName };
            records.Add(record);
            return record;
        }
    }
}
