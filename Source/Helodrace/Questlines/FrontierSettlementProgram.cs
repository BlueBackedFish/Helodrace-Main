using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>
    /// Hidden scenario part that arms the Overseas Settlement Incentive Program. A <see cref="variant"/> names the group that
    /// enrolled: steps use the quest (defName_Variant) and texts (key_Variant) written for it, and the common ones otherwise.
    /// </summary>
    public sealed class ScenPart_FrontierSettlementProgram : ScenPart
    {
        public string variant;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref variant, "variant");
        }

        public override void PostGameStart()
        {
            base.PostGameStart();
            GameComponent_FrontierProgram.Current?.Arm(Find.TickManager?.TicksGame ?? 0, variant);
        }

        public override string Summary(Scenario scen) => null;
    }

    public enum FrontierProgramStage
    {
        Inactive,
        PendingTrigger,
        Education,
        CommLink,
        OilInspection,
        RefinedOrder,
        Gunsmith,
        WeaponTrial,
        FireMission,
        Completed,
        // Extended branch-and-merge stages (appended after Completed for save compatibility):
        MidTasks,
        Courier,
        Survey,
        RelayRepair,
        Inspection
    }

    public enum FrontierProgramPhase
    {
        Prelude,
        MidTask,
        Finale
    }

    /// <summary>
    /// One step of the program: its quest, its text keys (HD_Questline_FP_&lt;Key&gt;_*) and the companies it unlocks. A step
    /// without a quest of its own is played in the questline its <see cref="Link"/> names.
    /// </summary>
    public sealed class FrontierProgramStep
    {
        public readonly FrontierProgramStage Stage;
        public readonly FrontierProgramPhase Phase;
        public readonly string Key;
        public readonly string QuestDefName;
        public readonly string RewardDocDefName;
        public readonly int RewardDocCount;
        public readonly TelegraphCompany[] Unlocks;

        private FrontierProgramStep(FrontierProgramStage stage, FrontierProgramPhase phase, string questDefName, string rewardDocDefName = null, int rewardDocCount = 0, params TelegraphCompany[] unlocks)
        {
            Stage = stage;
            Phase = phase;
            Key = stage.ToString();
            QuestDefName = questDefName;
            RewardDocDefName = rewardDocDefName;
            RewardDocCount = rewardDocCount;
            Unlocks = unlocks;
        }

        public bool IsPrelude => Phase == FrontierProgramPhase.Prelude;
        public bool IsMidTask => Phase == FrontierProgramPhase.MidTask;
        public bool IsFinale => Phase == FrontierProgramPhase.Finale;

        // Prelude (5 sequential tutorial steps) -> MidTasks (5 open simultaneously; any 3 advance) -> Finale (Inspection -> Debt Cancelled).
        public static readonly IReadOnlyList<FrontierProgramStep> All = new[]
        {
            new FrontierProgramStep(FrontierProgramStage.Education, FrontierProgramPhase.Prelude, "HD_Quest_FrontierProgram_Education"),
            new FrontierProgramStep(FrontierProgramStage.CommLink, FrontierProgramPhase.Prelude, "HD_Quest_FrontierProgram_CommLink", null, 0, TelegraphCompany.PioneerOverseasService, TelegraphCompany.ContinentalPetroleum),
            new FrontierProgramStep(FrontierProgramStage.OilInspection, FrontierProgramPhase.Prelude, "HD_Quest_FrontierProgram_OilInspection", "HD_ResearchDoc_Chemistry", 1),
            new FrontierProgramStep(FrontierProgramStage.RefinedOrder, FrontierProgramPhase.Prelude, "HD_Quest_FrontierProgram_RefinedOrder", "HD_ResearchDoc_Mechanical", 1, TelegraphCompany.CentralHardwareSupply),
            new FrontierProgramStep(FrontierProgramStage.Gunsmith, FrontierProgramPhase.Prelude, "HD_Quest_FrontierProgram_Gunsmith", "HD_ResearchDoc_Ordnance", 1, TelegraphCompany.NationalIndustrialCredit, TelegraphCompany.WhitmoreArms),

            new FrontierProgramStep(FrontierProgramStage.WeaponTrial, FrontierProgramPhase.MidTask, null, null, 0, TelegraphCompany.HarringtonProtective),
            new FrontierProgramStep(FrontierProgramStage.FireMission, FrontierProgramPhase.MidTask, "HD_Quest_FrontierProgram_FireMission", "HD_ResearchDoc_Electronics", 1),
            new FrontierProgramStep(FrontierProgramStage.Courier, FrontierProgramPhase.MidTask, "HD_Quest_FrontierProgram_Courier", "HD_ResearchDoc_Chemistry", 1),
            new FrontierProgramStep(FrontierProgramStage.Survey, FrontierProgramPhase.MidTask, "HD_Quest_FrontierProgram_Survey", "HD_ResearchDoc_Mechanical", 1),
            new FrontierProgramStep(FrontierProgramStage.RelayRepair, FrontierProgramPhase.MidTask, "HD_Quest_FrontierProgram_RelayRepair", "HD_ResearchDoc_Electronics", 1),

            new FrontierProgramStep(FrontierProgramStage.Inspection, FrontierProgramPhase.Finale, "HD_Quest_FrontierProgram_Inspection", "HD_ResearchDoc_Tactical", 1),
        };

        public static IEnumerable<FrontierProgramStep> PreludeSteps => All.Where(s => s.IsPrelude);
        public static IEnumerable<FrontierProgramStep> MidTaskSteps => All.Where(s => s.IsMidTask);
        public static IEnumerable<FrontierProgramStep> FinaleSteps => All.Where(s => s.IsFinale);

        public static FrontierProgramStep ForStage(FrontierProgramStage stage) => All.FirstOrDefault(s => s.Stage == stage);

        /// <summary>Optional research dossier awarded on step completion, or null.</summary>
        public ThingDefCountClass RewardDoc => !RewardDocDefName.NullOrEmpty() && RewardDocCount > 0
            && DefDatabase<ThingDef>.GetNamedSilentFail(RewardDocDefName) is ThingDef def
                ? new ThingDefCountClass(def, RewardDocCount)
                : null;

        public string RewardDocLabel => RewardDoc is ThingDefCountClass doc ? $"{doc.thingDef.LabelCap} x{doc.count}" : null;

        /// <summary>The step of another questline that completes this one, from the program's QuestlineDef; null for ordinary steps.</summary>
        public QuestlineStepLink Link => QuestDefName != null ? null
            : DefDatabase<QuestlineDef>.AllDefsListForReading.Find(d => d.IsFrontierProgram)?.stepLinks.Find(l => l.step == Key);

        /// <summary>Written in the note handed out before departure. Every later step is given over the telegraph or radio.</summary>
        public bool FromNote => Stage == FrontierProgramStage.Education || Stage == FrontierProgramStage.CommLink;

        public string Label => ("HD_Questline_FP_" + Key + "_Label").Translate();
        public string Description => VariantText("HD_Questline_FP_" + Key + "_Desc") ?? ("HD_Questline_FP_" + Key + "_Desc").Translate();

        private static string Suffix => GameComponent_FrontierProgram.Current?.Variant is string variant ? "_" + variant : null;

        /// <summary>The text written only for the group that enrolled, or null.</summary>
        internal static string VariantText(string key) => Suffix != null && (key + Suffix).CanTranslate() ? (key + Suffix).Translate().Resolve() : null;

        /// <summary>The quest of this step, or of the step it is linked to.</summary>
        public QuestScriptDef Script => QuestDefName != null
            ? DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName + Suffix) ?? DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName)
            : Link?.questline.steps.Find(s => s.id == Link.linkedStep)?.questScript;

        public string UnlockNames => string.Join(", ", Unlocks.Select(TelegraphCompanies.Name));
    }

    /// <summary>
    /// Runs the Overseas Settlement Incentive Program (국외개척장려프로그램), the tutorial questline of the Wild West
    /// and Great War scenarios. It starts three hours after landing; each step is one quest and completing it unlocks companies.
    /// </summary>
    public sealed class GameComponent_FrontierProgram : GameComponent
    {
        public const int TriggerDelayTicks = 3 * GenDate.TicksPerHour;
        public const int CheckIntervalTicks = 250;
        public const int RequiredMidTasks = 3;
        public const string TelegraphDefName = "HD_TelegraphTable";
        public const string RadioDefName = "HD_Radio";

        private FrontierProgramStage stage = FrontierProgramStage.Inactive;
        private int triggerTick = -1;
        private int nextCheckTick;
        private Quest stepQuest;
        private string variant;
        private HashSet<FrontierProgramStage> completedMidTasks = new HashSet<FrontierProgramStage>();
        private Dictionary<FrontierProgramStage, Quest> midTaskQuests = new Dictionary<FrontierProgramStage, Quest>();
        private List<FrontierProgramStage> tmpMidTaskKeys;
        private List<Quest> tmpMidTaskValues;

        public GameComponent_FrontierProgram(Game game) { }

        public static GameComponent_FrontierProgram Current
            => Verse.Current.Game?.GetComponent<GameComponent_FrontierProgram>();

        public FrontierProgramStage Stage => stage;

        /// <summary>The group that enrolled, from the scenario part; null for the ordinary one.</summary>
        public string Variant => variant;

        public FrontierProgramStep CurrentStep => stage == FrontierProgramStage.MidTasks
            ? FrontierProgramStep.MidTaskSteps.FirstOrDefault(s => !completedMidTasks.Contains(s.Stage))
            : FrontierProgramStep.ForStage(stage);

        public bool IsMidTaskPhaseReached => stage == FrontierProgramStage.MidTasks
            || stage == FrontierProgramStage.Inspection
            || stage == FrontierProgramStage.Completed;

        public bool IsInspectionReached => stage == FrontierProgramStage.Inspection
            || stage == FrontierProgramStage.Completed;

        public bool IsMidTaskCompleted(FrontierProgramStage midStage) => completedMidTasks.Contains(midStage);

        public int CompletedMidTaskCount => completedMidTasks.Count;

        public Quest MidTaskQuest(FrontierProgramStage midStage)
        {
            FrontierProgramStep step = FrontierProgramStep.ForStage(midStage);
            if (step?.Link is QuestlineStepLink link)
            {
                return GameComponent_Questlines.Current?.StepQuest(link.questline, link.linkedStep);
            }

            return midTaskQuests.TryGetValue(midStage, out Quest q) ? q : null;
        }

        public bool IsStepActive(FrontierProgramStage stepStage)
        {
            FrontierProgramStep step = FrontierProgramStep.ForStage(stepStage);
            if (step == null) return false;
            if (step.IsMidTask)
            {
                return (stage == FrontierProgramStage.MidTasks || stage == FrontierProgramStage.Inspection)
                    && !completedMidTasks.Contains(stepStage);
            }

            return stage == stepStage;
        }

        public bool IsStepQuest(FrontierProgramStage stepStage, Quest q)
        {
            if (q == null) return false;
            FrontierProgramStep step = FrontierProgramStep.ForStage(stepStage);
            if (step?.IsMidTask == true)
            {
                return MidTaskQuest(stepStage) == q;
            }

            return stage == stepStage && stepQuest == q;
        }

        public bool IsScenarioEligible
            => stage != FrontierProgramStage.Inactive
            || Find.Scenario?.AllParts?.OfType<ScenPart_FrontierSettlementProgram>().Any() == true;

        public int RemainingTriggerTicks
            => stage == FrontierProgramStage.PendingTrigger && Find.TickManager != null
                ? Math.Max(0, triggerTick - Find.TickManager.TicksGame)
                : 0;

        public Quest StepQuest => stage == FrontierProgramStage.MidTasks
            ? FrontierProgramStep.MidTaskSteps.Select(s => MidTaskQuest(s.Stage)).FirstOrDefault(q => q != null && !q.Historical)
            : stepQuest;

        /// <summary>The next step cannot be given because no telegraph line or radio reaches the settlement.</summary>
        public bool WaitsForCommLink
        {
            get
            {
                if (HasCommLink()) return false;
                if (stage == FrontierProgramStage.MidTasks || stage == FrontierProgramStage.Inspection) return true;
                return stepQuest?.Historical != false && CurrentStep is { FromNote: false };
            }
        }

        public void Arm(int nowTick, string variant = null)
        {
            if (stage != FrontierProgramStage.Inactive)
            {
                return;
            }

            this.variant = variant;
            stage = FrontierProgramStage.PendingTrigger;
            triggerTick = nowTick + TriggerDelayTicks;
            nextCheckTick = triggerTick;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stage, "frontierProgStage", FrontierProgramStage.Inactive);
            Scribe_Values.Look(ref triggerTick, "frontierProgTriggerTick", -1);
            Scribe_Values.Look(ref nextCheckTick, "frontierProgNextCheckTick", 0);
            Scribe_References.Look(ref stepQuest, "frontierProgStepQuest");
            Scribe_Values.Look(ref variant, "frontierProgVariant");
            Scribe_Collections.Look(ref completedMidTasks, "frontierProgCompletedMidTasks", LookMode.Value);
            Scribe_Collections.Look(ref midTaskQuests, "frontierProgMidTaskQuests", LookMode.Value, LookMode.Reference, ref tmpMidTaskKeys, ref tmpMidTaskValues);
            if (completedMidTasks == null) completedMidTasks = new HashSet<FrontierProgramStage>();
            if (midTaskQuests == null) midTaskQuests = new Dictionary<FrontierProgramStage, Quest>();

            // Migrate saves from the older linear 7-step version cleanly into MidTasks.
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (stage == FrontierProgramStage.WeaponTrial)
                {
                    stage = FrontierProgramStage.MidTasks;
                    stepQuest = null;
                }
                else if (stage == FrontierProgramStage.FireMission)
                {
                    completedMidTasks.Add(FrontierProgramStage.WeaponTrial);
                    if (stepQuest != null)
                    {
                        midTaskQuests[FrontierProgramStage.FireMission] = stepQuest;
                        stepQuest = null;
                    }

                    stage = FrontierProgramStage.MidTasks;
                }
            }
        }

        public override void GameComponentTick()
        {
            if (stage == FrontierProgramStage.Inactive || stage == FrontierProgramStage.Completed || Find.TickManager == null)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (now < nextCheckTick)
            {
                return;
            }

            nextCheckTick = now + CheckIntervalTicks;
            Check();
        }

        private void Check()
        {
            if (stage == FrontierProgramStage.PendingTrigger)
            {
                Begin();
                return;
            }

            if (stage == FrontierProgramStage.MidTasks)
            {
                CheckMidTasks(issueMissing: true);
                return;
            }

            if (stage == FrontierProgramStage.Inspection)
            {
                // Still track any remaining optional mid-tasks that the player finishes.
                CheckMidTasks(issueMissing: false);

                if (stepQuest?.State == QuestState.EndedSuccess
                    || stepQuest?.State == QuestState.Ongoing && stepQuest.PartsListForReading.OfType<QuestPart_FrontierProgramStatus>().Any(p => p.CheckDone()))
                {
                    CompleteStep(FrontierProgramStage.Inspection);
                    return;
                }

                if (stepQuest == null || stepQuest.Historical)
                {
                    IssueQuest();
                }

                return;
            }

            if (stage == FrontierProgramStage.CommLink && HasCommLink()
                || stepQuest?.State == QuestState.EndedSuccess
                || stepQuest?.State == QuestState.Ongoing && stepQuest.PartsListForReading.OfType<QuestPart_FrontierProgramStatus>().Any(p => p.CheckDone()))
            {
                CompleteStep(stage);
                return;
            }

            // A quest that could not be written yet, or ended without success, is issued again.
            if (stepQuest == null || stepQuest.Historical)
            {
                IssueQuest();
            }
        }

        private void CheckMidTasks(bool issueMissing)
        {
            GameComponent_Questlines questlines = GameComponent_Questlines.Current;
            foreach (FrontierProgramStep mid in FrontierProgramStep.MidTaskSteps)
            {
                if (completedMidTasks.Contains(mid.Stage)) continue;

                if (mid.Link != null)
                {
                    if (questlines?.IsStepCompleted(mid.Link.questline, mid.Link.linkedStep) == true)
                    {
                        CompleteMidTask(mid.Stage);
                    }

                    continue;
                }

                midTaskQuests.TryGetValue(mid.Stage, out Quest q);
                if (q?.State == QuestState.EndedSuccess
                    || q?.State == QuestState.Ongoing && q.PartsListForReading.OfType<QuestPart_FrontierProgramStatus>().Any(p => p.CheckDone()))
                {
                    CompleteMidTask(mid.Stage);
                    continue;
                }

                if (issueMissing && (q == null || q.Historical))
                {
                    IssueMidTaskQuest(mid);
                }
            }
        }

        private void IssueAllMidTaskQuests()
        {
            if (!HasCommLink()) return;
            foreach (FrontierProgramStep mid in FrontierProgramStep.MidTaskSteps)
            {
                if (mid.Link != null || completedMidTasks.Contains(mid.Stage)) continue;
                if (!midTaskQuests.TryGetValue(mid.Stage, out Quest q) || q == null || q.Historical)
                {
                    IssueMidTaskQuest(mid);
                }
            }
        }

        private void IssueMidTaskQuest(FrontierProgramStep mid)
        {
            if (mid == null || mid.QuestDefName == null || !HasCommLink()) return;
            QuestScriptDef script = mid.Script;
            Map map = Find.AnyPlayerHomeMap;
            if (script == null || map == null) return;

            Slate slate = new Slate();
            slate.Set(QuestNode_Root_FrontierProgram.AllowedFlag, true);
            slate.Set("map", map);
            if (script.CanRun(slate, map))
            {
                midTaskQuests[mid.Stage] = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            }
        }

        /// <summary>A radio, or a telegraph whose line has been opened, on a home map.</summary>
        public static bool HasCommLink()
        {
            ThingDef telegraphDef = DefDatabase<ThingDef>.GetNamedSilentFail(TelegraphDefName);
            ThingDef radioDef = DefDatabase<ThingDef>.GetNamedSilentFail(RadioDefName);
            return Find.Maps.Any(map => map.IsPlayerHome
                && (telegraphDef != null && map.listerBuildings.ColonistsHaveBuilding(telegraphDef)
                        && map.GetComponent<MapComponent_TelegraphNetwork>() is { InstallationRequested: true, TicksUntilReady: 0 }
                    || radioDef != null && map.listerBuildings.ColonistsHaveBuilding(radioDef)));
        }

        private void Begin()
        {
            stage = FrontierProgramStep.All[0].Stage;
            IssueQuest();
            Faction low = GameComponent_HighContact.LowFaction;
            string text = "HD_FrontierProgram_StartText".Translate(low?.Name ?? "?", CurrentStep.Label);
            Economy.LoanAccount debt = Economy.GameComponent_Loans.Current?.ProgramDebt?.Account;
            if (debt != null)
            {
                text += "\n\n" + "HD_FrontierProgram_StartDebt".Translate(debt.Principal.ToString("N0"),
                    (debt.DurationDays * GenDate.TicksPerDay).ToStringTicksToPeriod());
            }

            Find.LetterStack?.ReceiveLetter(
                DefDatabase<QuestlineDef>.AllDefsListForReading.Find(d => d.IsFrontierProgram).Title,
                text,
                LetterDefOf.PositiveEvent, null, low, stepQuest);
        }

        private void IssueQuest()
        {
            stepQuest = null;
            if (WaitsForCommLink)
            {
                return;
            }

            QuestScriptDef script = CurrentStep?.QuestDefName == null ? null : CurrentStep.Script;
            Map map = Find.AnyPlayerHomeMap;
            if (script == null || map == null)
            {
                return;
            }

            Slate slate = new Slate();
            slate.Set(QuestNode_Root_FrontierProgram.AllowedFlag, true);
            slate.Set("map", map);
            if (script.CanRun(slate, map))
            {
                stepQuest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            }
        }

        /// <summary>Completes <paramref name="completed"/> when it is running (prelude, mid-task, or inspection) and advances.</summary>
        public void CompleteStep(FrontierProgramStage completed)
        {
            FrontierProgramStep step = FrontierProgramStep.ForStage(completed);
            if (step == null) return;

            if (step.IsMidTask)
            {
                CompleteMidTask(completed);
                return;
            }

            if (stage != completed)
            {
                return;
            }

            if (stepQuest != null && !stepQuest.Historical && step.Link == null)
            {
                stepQuest.End(QuestEndOutcome.Success, sendLetter: false);
            }

            Economy.GameComponent_CompanyRelations.Current?.UnlockAll(step.Unlocks);
            ThingDefCountClass rewardDoc = step.RewardDoc;
            if (rewardDoc != null)
            {
                QuestGoods.Send(Find.AnyPlayerHomeMap, QuestGoods.Make(new[] { rewardDoc }));
            }

            FrontierProgramStage nextStage = completed switch
            {
                FrontierProgramStage.Education => FrontierProgramStage.CommLink,
                FrontierProgramStage.CommLink => FrontierProgramStage.OilInspection,
                FrontierProgramStage.OilInspection => FrontierProgramStage.RefinedOrder,
                FrontierProgramStage.RefinedOrder => FrontierProgramStage.Gunsmith,
                FrontierProgramStage.Gunsmith => FrontierProgramStage.MidTasks,
                FrontierProgramStage.Inspection => FrontierProgramStage.Completed,
                _ => FrontierProgramStage.Completed
            };

            stage = nextStage;
            stepQuest = null;
            nextCheckTick = (Find.TickManager?.TicksGame ?? 0) + CheckIntervalTicks;

            string text = (step.FromNote ? "HD_FrontierProgram_NoteDoneText" : "HD_FrontierProgram_StepDoneText").Translate(step.Label);
            if (rewardDoc != null)
            {
                text += "\n\n" + "HD_FrontierProgram_StepDoneRewardDoc".Translate(step.RewardDocLabel);
            }

            if (step.Unlocks.Length > 0)
            {
                text += "\n\n" + "HD_FrontierProgram_StepDoneUnlocks".Translate(step.UnlockNames);
            }

            if (stage == FrontierProgramStage.MidTasks)
            {
                IssueAllMidTaskQuests();
                text += "\n\n" + "HD_FrontierProgram_MidTasksOpened".Translate(RequiredMidTasks, FrontierProgramStep.MidTaskSteps.Count());
                if (WaitsForCommLink)
                {
                    text += "\n\n" + "HD_Questline_NeedsCommLink".Translate();
                }
            }
            else if (stage != FrontierProgramStage.Completed)
            {
                IssueQuest();
                text += "\n\n" + "HD_FrontierProgram_NextStepText".Translate(CurrentStep.Label, CurrentStep.Description);
                if (WaitsForCommLink)
                {
                    text += "\n\n" + "HD_Questline_NeedsCommLink".Translate();
                }
            }
            else
            {
                text += "\n\n" + "HD_FrontierProgram_AllDoneText".Translate();
                int cancelled = Economy.GameComponent_Loans.Current?.CancelProgramDebt() ?? 0;
                if (cancelled > 0)
                {
                    text += "\n\n" + "HD_FrontierProgram_DebtCancelled".Translate(cancelled.ToString("N0"));
                }
            }

            Find.LetterStack?.ReceiveLetter("HD_FrontierProgram_StepDoneLabel".Translate(step.Label), text,
                LetterDefOf.PositiveEvent, null, GameComponent_HighContact.LowFaction, stepQuest);
        }

        private void CompleteMidTask(FrontierProgramStage midStage)
        {
            if (!IsMidTaskPhaseReached || completedMidTasks.Contains(midStage)) return;
            FrontierProgramStep step = FrontierProgramStep.ForStage(midStage);
            if (step == null || !step.IsMidTask) return;

            completedMidTasks.Add(midStage);

            if (midTaskQuests.TryGetValue(midStage, out Quest q) && q != null && !q.Historical && step.Link == null)
            {
                q.End(QuestEndOutcome.Success, sendLetter: false);
            }

            Economy.GameComponent_CompanyRelations.Current?.UnlockAll(step.Unlocks);
            ThingDefCountClass rewardDoc = step.RewardDoc;
            if (rewardDoc != null)
            {
                QuestGoods.Send(Find.AnyPlayerHomeMap, QuestGoods.Make(new[] { rewardDoc }));
            }

            string text = "HD_FrontierProgram_StepDoneText".Translate(step.Label);
            if (rewardDoc != null)
            {
                text += "\n\n" + "HD_FrontierProgram_StepDoneRewardDoc".Translate(step.RewardDocLabel);
            }

            if (step.Unlocks.Length > 0)
            {
                text += "\n\n" + "HD_FrontierProgram_StepDoneUnlocks".Translate(step.UnlockNames);
            }

            if (stage == FrontierProgramStage.MidTasks)
            {
                if (completedMidTasks.Count >= RequiredMidTasks)
                {
                    // Ensure all mid-task company unlocks (e.g. Harrington) are open before final inspection.
                    foreach (FrontierProgramStep m in FrontierProgramStep.MidTaskSteps)
                    {
                        Economy.GameComponent_CompanyRelations.Current?.UnlockAll(m.Unlocks);
                    }

                    stage = FrontierProgramStage.Inspection;
                    stepQuest = null;
                    IssueQuest();
                    FrontierProgramStep insp = FrontierProgramStep.ForStage(FrontierProgramStage.Inspection);
                    text += "\n\n" + "HD_FrontierProgram_GateMet".Translate(completedMidTasks.Count, RequiredMidTasks);
                    text += "\n\n" + "HD_FrontierProgram_NextStepText".Translate(insp.Label, insp.Description);
                }
                else
                {
                    text += "\n\n" + "HD_FrontierProgram_MidTaskProgress".Translate(completedMidTasks.Count, RequiredMidTasks);
                }
            }

            Find.LetterStack?.ReceiveLetter("HD_FrontierProgram_StepDoneLabel".Translate(step.Label), text,
                LetterDefOf.PositiveEvent, null, GameComponent_HighContact.LowFaction, stepQuest);
        }

        // ---- Notifications from the systems the steps teach ---------------------------------------------------

        /// <summary>Artillery or mortar fire was called on <paramref name="map"/>.</summary>
        public static void NotifyFireSupportCalled(Map map)
        {
            if (map != null && !map.IsPlayerHome)
            {
                Current?.CompleteStep(FrontierProgramStage.FireMission);
            }
        }

        /// <summary>A caravan of <paramref name="company"/> was called over a telegraph or radio.</summary>
        public static void NotifyCaravanCalled(TelegraphCompany company)
        {
            QuestPart_FrontierRefinedOrder order = QuestPart_FrontierRefinedOrder.Active;
            if (order != null && order.buyer == company)
            {
                order.called = true;
            }
        }

        /// <summary>The buyer of the running refinery order, or the company of a running errand, comes without the financial goodwill a call normally needs.</summary>
        public static bool SponsorsCaravan(TelegraphCompany company) =>
            QuestPart_FrontierRefinedOrder.Active?.buyer == company || QuestPart_CompanyErrand.Active(company).Any();

        [DebugAction("Helodrace/Frontier Program", "Trigger now (skip 3h wait)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugTriggerNow()
        {
            GameComponent_FrontierProgram program = Current;
            if (program != null && program.stage <= FrontierProgramStage.PendingTrigger)
            {
                program.Begin();
            }
        }

        /// <summary>Completes the current step for debugging, even while its quest cannot be given yet.</summary>
        internal void ForceCompleteStep()
        {
            if (stage <= FrontierProgramStage.PendingTrigger)
            {
                Begin();
            }

            if (stage == FrontierProgramStage.MidTasks)
            {
                FrontierProgramStep nextMid = FrontierProgramStep.MidTaskSteps.FirstOrDefault(s => !completedMidTasks.Contains(s.Stage));
                if (nextMid != null)
                {
                    if (nextMid.Link is QuestlineStepLink link && !GameComponent_Questlines.Current.IsStepCompleted(link.questline, link.linkedStep))
                    {
                        GameComponent_Questlines.Current.ForceCompleteStep(link.questline);
                    }
                    else if (midTaskQuests.TryGetValue(nextMid.Stage, out Quest mq) && mq is { Historical: false })
                    {
                        QuestForceCompletion.Complete(mq);
                    }

                    CompleteMidTask(nextMid.Stage);
                }

                return;
            }

            FrontierProgramStage forced = stage;
            if (stepQuest is { Historical: false })
            {
                QuestForceCompletion.Complete(stepQuest);
            }

            // Without a quest, or when its end is only noticed at the next check.
            CompleteStep(forced);
        }
    }

    /// <summary>A finished bill that made a gun at a workbench with linked production facilities.</summary>
    [HarmonyPatch(typeof(RecordsUtility), nameof(RecordsUtility.Notify_BillDone))]
    public static class Patch_FrontierProgram_GunMade
    {
        public static void Postfix(Pawn billDoer, List<Thing> products)
        {
            GameComponent_FrontierProgram program = GameComponent_FrontierProgram.Current;
            if (program?.Stage == FrontierProgramStage.Gunsmith && billDoer?.Faction == Faction.OfPlayer
                && products != null && products.Any(p => p.def.IsRangedWeapon)
                && LinkedFacilityRecipes.RequiresFacility(billDoer.CurJob?.bill?.recipe))
            {
                program.CompleteStep(FrontierProgramStage.Gunsmith);
            }
        }
    }

    /// <summary>Base of the program's quest roots: they run only when the program issues them.</summary>
    public class QuestNode_Root_FrontierProgram : QuestNode
    {
        public const string AllowedFlag = "frontierProgramAllowed";

        public FrontierProgramStage stage;

        protected override bool TestRunInt(Slate slate) => slate.Get<bool>(AllowedFlag);

        protected override void RunInt() => QuestGen.quest.AddPart(new QuestPart_FrontierProgramStatus { stage = stage });
    }

    /// <summary>The goals, notes and rewards of the running step.</summary>
    public class QuestPart_FrontierProgramStatus : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public FrontierProgramStage stage;

        public override string DescriptionPart => Brief?.Format();

        public QuestBrief Brief
        {
            get
            {
                GameComponent_FrontierProgram program = GameComponent_FrontierProgram.Current;
                return program == null ? null : FrontierProgramBrief.Make(stage,
                    program.IsStepQuest(stage, quest) ? Goals : null, Notes, ExtraReward);
            }
        }

        /// <summary>Asked at every check of the running step, for steps that watch the settlement.</summary>
        public virtual bool CheckDone() => false;

        public virtual void ForceComplete()
        {
            if (GameComponent_FrontierProgram.Current?.IsStepQuest(stage, quest) == true)
            {
                GameComponent_FrontierProgram.Current.CompleteStep(stage);
            }
        }

        protected virtual string Goals => ("HD_FrontierProgram_Goal_" + stage).Translate(TelegraphNetworkRules.InstallationCost).Resolve();

        protected virtual string Notes => stage switch
        {
            FrontierProgramStage.CommLink => "HD_FrontierProgram_Note_CommLink".Translate(
                Research(GameComponent_FrontierProgram.TelegraphDefName), Research(GameComponent_FrontierProgram.RadioDefName)).Resolve(),
            FrontierProgramStage.FireMission => "HD_FrontierProgram_Note_FireMission".Translate().Resolve(),
            _ => null
        };

        protected virtual string ExtraReward => null;

        private static string Research(string building) => string.Join(", ",
            DefDatabase<ThingDef>.GetNamed(building).researchPrerequisites?.Select(r => r.LabelCap.Resolve()) ?? Enumerable.Empty<string>());

        protected static string Mark(bool done) => (done ? "HD_FrontierProgram_Mark_Done" : "HD_FrontierProgram_Mark_Open").Translate();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stage, "stage");
        }
    }

    internal static class FrontierProgramBrief
    {
        /// <summary>The brief of a step; without <paramref name="goals"/> the step is over.</summary>
        internal static QuestBrief Make(FrontierProgramStage stage, string goals, string notes, string extraReward)
        {
            FrontierProgramStep step = FrontierProgramStep.All.First(s => s.Stage == stage);
            List<string> rewardLines = new List<string>();
            if (!extraReward.NullOrEmpty())
            {
                rewardLines.Add(extraReward);
            }

            if (step.RewardDocLabel is string docLabel)
            {
                rewardLines.Add(docLabel);
            }

            if (step.Unlocks.Length > 0)
            {
                rewardLines.Add("HD_Questline_FP_UnlockReward".Translate(step.UnlockNames).Resolve());
            }

            if (stage == FrontierProgramStage.Inspection && Economy.GameComponent_Loans.Current?.ProgramDebt != null)
            {
                rewardLines.Add("HD_FrontierProgram_Reward_Debt".Translate().Resolve());
            }

            string rewards = rewardLines.Count > 0 ? string.Join("\n", rewardLines) : null;

            return new QuestBrief
            {
                Client = (step.FromNote ? "HD_StrawBoss_Note" : "HD_StrawBoss").Translate().Resolve(),
                Goals = goals ?? "HD_FrontierProgram_Status_Done".Translate().Resolve(),
                Notes = goals == null ? null : notes,
                Rewards = rewards,
            };
        }
    }
}
