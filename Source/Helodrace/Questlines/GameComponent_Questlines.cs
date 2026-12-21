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

    public sealed class QuestlineStepSnapshot
    {
        public string Id;
        public string Label;
        public string Description;
        public QuestlineStepState State;
        public Quest LinkedQuest;
        public string StatusNote;
    }

    public sealed class QuestlineProgressSnapshot
    {
        public QuestlineDef Def;
        public QuestlineState State;
        public string StatusSummary;
        public List<QuestlineConditionStatus> Conditions = new List<QuestlineConditionStatus>();
        public List<QuestlineStepSnapshot> Steps = new List<QuestlineStepSnapshot>();
        public Quest CurrentQuest;
        public bool CanStartManually;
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

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref state, "state", QuestlineState.Locked);
            Scribe_Values.Look(ref currentStepIndex, "currentStepIndex", 0);
            Scribe_References.Look(ref activeQuest, "activeQuest");
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1);
            Scribe_Collections.Look(ref completedStepIds, "completedStepIds", LookMode.Value);
            completedStepIds ??= new List<string>();
        }
    }

    public sealed class GameComponent_Questlines : GameComponent
    {
        private const int CheckIntervalTicks = 250;

        private List<QuestlineRecord> records = new List<QuestlineRecord>();
        private int nextCheckTick;

        public static GameComponent_Questlines Current => Verse.Current.Game?.GetComponent<GameComponent_Questlines>();

        public GameComponent_Questlines(Game game) { }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref records, "questlineRecords", LookMode.Deep);
            Scribe_Values.Look(ref nextCheckTick, "questlineNextCheckTick", 0);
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
                if (def == null || def.IsHighContactBridge)
                {
                    continue;
                }

                EvaluateGenericQuestline(def, now);
            }
        }

        private void EvaluateGenericQuestline(QuestlineDef def, int now)
        {
            QuestlineRecord record = GetOrCreateRecord(def);

            if (record.state == QuestlineState.Active && record.activeQuest != null)
            {
                QuestState qs = record.activeQuest.State;
                if (qs == QuestState.EndedSuccess)
                {
                    MarkCurrentStepCompleted(def, record, now);
                    if (record.state == QuestlineState.Active)
                    {
                        TryAutoStartCurrentStep(def, record, now);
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
                Messages.Message("HD_Questline_Completed".Translate(def.LabelCap), MessageTypeDefOf.PositiveEvent);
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
            out string reason)
        {
            reason = null;
            if (step?.questScript == null)
            {
                reason = "HD_Questline_NoQuestScript".Translate();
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

            record.activeQuest = quest;
            record.state = QuestlineState.Active;
            if (record.startedTick < 0)
            {
                record.startedTick = now;
            }

            Messages.Message("HD_Questline_Started".Translate(def.LabelCap), MessageTypeDefOf.PositiveEvent);
            return true;
        }

        public bool TryStartQuestline(QuestlineDef def, out string reason)
        {
            reason = null;
            if (def == null)
            {
                reason = "HD_Questline_StartFailed".Translate();
                return false;
            }

            if (def.IsHighContactBridge)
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

            if (def.IsHighContactBridge)
            {
                return GetHighContactBridgeState(def);
            }

            QuestlineRecord record = FindRecord(def.defName);
            return record?.state ?? QuestlineState.Locked;
        }

        public QuestlineProgressSnapshot GetSnapshot(QuestlineDef def)
        {
            if (def == null)
            {
                return null;
            }

            QuestlineProgressSnapshot snapshot = new QuestlineProgressSnapshot
            {
                Def = def,
                Conditions = BuildConditionStatuses(def)
            };

            if (def.IsHighContactBridge)
            {
                PopulateHighContactSnapshot(def, snapshot);
                return snapshot;
            }

            QuestlineRecord record = FindRecord(def.defName);
            snapshot.State = record?.state ?? QuestlineState.Locked;
            snapshot.CurrentQuest = record?.activeQuest;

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
                        State = stepState,
                        LinkedQuest = linked,
                        StatusNote = note
                    });
                }
            }

            snapshot.StatusSummary = totalCount > 0
                ? "HD_Questline_StepRatio".Translate(doneCount, totalCount).ToString()
                : StateLabel(snapshot.State);
            snapshot.CanStartManually = snapshot.State == QuestlineState.Available
                && def.steps != null
                && record != null
                && record.currentStepIndex < def.steps.Count
                && def.steps[record.currentStepIndex]?.questScript != null;
            return snapshot;
        }

        private QuestlineState GetHighContactBridgeState(QuestlineDef def)
        {
            GameComponent_HighContact hc = GameComponent_HighContact.Instance;
            if (def.highContactRouteDefName == QuestlineDef.HighContactRootBridge)
            {
                if (hc == null || hc.Stage == HighContactStage.Watching)
                {
                    return QuestlineState.Locked;
                }

                if (hc.IntranetAccess || (hc.LineQuest != null && hc.LineQuest.State == QuestState.EndedSuccess))
                {
                    return QuestlineState.Completed;
                }

                return QuestlineState.Active;
            }

            if (def.highContactRouteDefName == QuestlineDef.HighContactIntranetBridge)
            {
                if (hc?.IntranetAccess == true)
                {
                    return QuestlineState.Completed;
                }

                return ArePrerequisitesMet(def) ? QuestlineState.Available : QuestlineState.Locked;
            }

            HighContactRoute route = FindHighContactRoute(hc, def.highContactRouteDefName);
            if (route == null)
            {
                return QuestlineState.Locked;
            }

            return route.State switch
            {
                HighContactRouteState.Active => QuestlineState.Active,
                HighContactRouteState.Completed => QuestlineState.Completed,
                HighContactRouteState.Sealed => QuestlineState.Failed,
                HighContactRouteState.Superseded => QuestlineState.Completed,
                _ => QuestlineState.Locked
            };
        }

        private void PopulateHighContactSnapshot(QuestlineDef def, QuestlineProgressSnapshot snapshot)
        {
            GameComponent_HighContact hc = GameComponent_HighContact.Instance;
            snapshot.State = GetHighContactBridgeState(def);

            if (def.highContactRouteDefName == QuestlineDef.HighContactRootBridge)
            {
                snapshot.CurrentQuest = hc?.LineQuest;
                HighContactStage stage = hc?.Stage ?? HighContactStage.Watching;
                snapshot.StatusSummary = stage switch
                {
                    HighContactStage.Watching => "HD_Questline_HC_Watching".Translate().ToString(),
                    HighContactStage.Contacted => "HD_Questline_HC_Contacted".Translate().ToString(),
                    _ => "HD_Questline_HC_LineStarted".Translate().ToString()
                };

                snapshot.Steps.Add(new QuestlineStepSnapshot
                {
                    Id = "watch",
                    Label = "HD_Questline_HC_Step_Watch".Translate().ToString(),
                    Description = "HD_Questline_HC_Step_WatchDesc".Translate().ToString(),
                    State = stage == HighContactStage.Watching ? QuestlineStepState.Active : QuestlineStepState.Completed
                });
                snapshot.Steps.Add(new QuestlineStepSnapshot
                {
                    Id = "flyover",
                    Label = "HD_Questline_HC_Step_Flyover".Translate().ToString(),
                    Description = "HD_Questline_HC_Step_FlyoverDesc".Translate().ToString(),
                    State = stage switch
                    {
                        HighContactStage.Watching => QuestlineStepState.Locked,
                        HighContactStage.Contacted => QuestlineStepState.Active,
                        _ => QuestlineStepState.Completed
                    }
                });
                snapshot.Steps.Add(new QuestlineStepSnapshot
                {
                    Id = "line",
                    Label = "HD_Questline_HC_Step_Line".Translate().ToString(),
                    Description = "HD_Questline_HC_Step_LineDesc".Translate().ToString(),
                    State = stage switch
                    {
                        HighContactStage.LineStarted when hc?.IntranetAccess == true => QuestlineStepState.Completed,
                        HighContactStage.LineStarted => QuestlineStepState.Active,
                        _ => QuestlineStepState.Locked
                    },
                    LinkedQuest = hc?.LineQuest,
                    StatusNote = hc?.LineQuest != null ? FormatQuestState(hc.LineQuest.State) : string.Empty
                });
                return;
            }

            if (def.highContactRouteDefName == QuestlineDef.HighContactIntranetBridge)
            {
                bool access = hc?.IntranetAccess == true;
                snapshot.StatusSummary = access
                    ? "HD_Questline_Intranet_Unlocked".Translate().ToString()
                    : "HD_Questline_Intranet_Locked".Translate().ToString();

                string grantedBy = hc?.IntranetGrantedBy != null
                    ? hc.IntranetGrantedBy.LabelCapFor(hc.Line).ToString()
                    : string.Empty;
                snapshot.Steps.Add(new QuestlineStepSnapshot
                {
                    Id = "intranet",
                    Label = "HD_Questline_Intranet_Step".Translate().ToString(),
                    Description = "HD_Questline_Intranet_StepDesc".Translate().ToString(),
                    State = access ? QuestlineStepState.Completed : (snapshot.State == QuestlineState.Available ? QuestlineStepState.Pending : QuestlineStepState.Locked),
                    StatusNote = grantedBy
                });
                return;
            }

            HighContactRoute route = FindHighContactRoute(hc, def.highContactRouteDefName);
            if (route == null)
            {
                snapshot.StatusSummary = "HD_Questline_HC_NotActive".Translate().ToString();
                return;
            }

            snapshot.CurrentQuest = route.StepQuest;
            snapshot.StatusSummary = route.StatusLine();
            snapshot.Steps.Add(new QuestlineStepSnapshot
            {
                Id = route.Step ?? "route",
                Label = route.StepLabel.NullOrEmpty() ? def.LabelCap.ToString() : route.StepLabel.ToString(),
                Description = route.StatusLine(),
                State = route.State switch
                {
                    HighContactRouteState.Active => QuestlineStepState.Active,
                    HighContactRouteState.Completed => QuestlineStepState.Completed,
                    HighContactRouteState.Superseded => QuestlineStepState.Completed,
                    HighContactRouteState.Sealed => QuestlineStepState.Failed,
                    _ => QuestlineStepState.Locked
                },
                LinkedQuest = route.StepQuest,
                StatusNote = route.StepQuest != null ? FormatQuestState(route.StepQuest.State) : string.Empty
            });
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
                        Label = key.Translate(prereq.LabelCap).ToString(),
                        Met = GetState(prereq) == QuestlineState.Completed
                    });
                }
            }

            list.AddRange(BuildIndependentConditions(def));
            return list;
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
