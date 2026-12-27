using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;

namespace Helodrace.Foundation.Qrf
{
    /// <summary>Picks who boards. Closing it is no answer; the alert opens it again until the time is up.</summary>
    public sealed class Dialog_QrfTeam : Window
    {
        private const float RowHeight = 34f;

        private readonly QuestPart_QrfOperation operation;
        private readonly List<Pawn> candidates;
        private readonly HashSet<Pawn> selected = new HashSet<Pawn>();
        private UnityEngine.Vector2 scroll;

        public override UnityEngine.Vector2 InitialSize => new UnityEngine.Vector2(560f, 540f);

        public Dialog_QrfTeam(QuestPart_QrfOperation operation, Map map)
        {
            this.operation = operation;
            candidates = QrfTeam.Candidates(map).ToList();
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect area = gameRect.ToNative();
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(area.x, area.y, area.width - 30f, 34f).ToGame(), "HD_Qrf_DialogTitle".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(area.x, area.y + 36f, area.width, 24f).ToGame(),
                "HD_Qrf_DialogCount".Translate(selected.Count, operation.maxTeam, operation.BoardingTicksLeft.ToStringTicksToPeriod()));

            Rect outer = new Rect(area.x, area.y + 66f, area.width, area.height - 112f);
            Rect view = new Rect(0f, 0f, outer.width - 16f, Math.Max(outer.height, candidates.Count * RowHeight));
            Widgets.BeginScrollView(outer.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < candidates.Count; i++)
            {
                Row(candidates[i], new Rect(0f, i * RowHeight, view.width, RowHeight - 2f), i % 2 == 1);
            }

            Widgets.EndScrollView();
            if (candidates.Count == 0)
            {
                Widgets.Label(outer.ToGame(), "HD_Qrf_NoTeam".Translate());
            }

            float y = area.yMax - 36f;
            if (Widgets.ButtonText(new Rect(area.x, y, 150f, 36f).ToGame(), "HD_Qrf_Later".Translate()))
            {
                Close();
            }

            if (Widgets.ButtonText(new Rect(area.xMax - 150f, y, 150f, 36f).ToGame(), "HD_Qrf_Send".Translate(), active: selected.Count > 0)
                && selected.Count > 0)
            {
                Close();
                operation.TryDeploy(selected);
            }
        }

        private void Row(Pawn pawn, Rect row, bool shaded)
        {
            if (shaded)
            {
                Widgets.DrawLightHighlight(row.ToGame());
            }

            bool on = selected.Contains(pawn), next = on;
            string label = "HD_Qrf_DialogRow".Translate(pawn.LabelShortCap, pawn.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0,
                pawn.skills?.GetSkill(SkillDefOf.Melee)?.Level ?? 0, pawn.equipment?.Primary?.LabelCap ?? "HD_Qrf_Unarmed".Translate().ToString());
            Widgets.CheckboxLabeled(new Rect(row.x + 6f, row.y, row.width - 12f, row.height).ToGame(), label, ref next,
                disabled: !on && selected.Count >= operation.maxTeam);
            if (next && !on)
            {
                selected.Add(pawn);
            }
            else if (!next && on)
            {
                selected.Remove(pawn);
            }
        }
    }

    /// <summary>Shows what the operation waits for; a click opens the team dialog or orders the extraction.</summary>
    public sealed class Alert_Qrf : Alert
    {
        public Alert_Qrf() => defaultPriority = AlertPriority.High;

        private static QuestPart_QrfOperation Shown
        {
            get
            {
                QuestPart_QrfOperation operation = QuestPart_QrfOperation.Current;
                return operation == null || operation.Phase == QrfPhase.Boarding && FocusMap.Active ? null : operation;
            }
        }

        public override AlertReport GetReport() => Shown != null;

        public override string GetLabel() => Shown is not { } operation ? "" : operation.Phase switch
        {
            QrfPhase.Boarding => "HD_Qrf_AlertBoarding".Translate(operation.BoardingTicksLeft.ToStringTicksToPeriod()),
            QrfPhase.Secured => "HD_Qrf_AlertSecured".Translate(),
            _ => "HD_Qrf_AlertEngaged".Translate()
        };

        public override TaggedString GetExplanation() => Shown is not { } operation ? "" : operation.Phase switch
        {
            QrfPhase.Boarding => "HD_Qrf_AlertBoardingDesc".Translate(),
            QrfPhase.Secured => "HD_Qrf_ExtractSecuredDesc".Translate(),
            _ => "HD_Qrf_AlertEngagedDesc".Translate()
        };

        protected override void OnClick()
        {
            if (Shown is not { } operation)
            {
                return;
            }

            if (operation.Phase == QrfPhase.Boarding)
            {
                operation.OpenTeamDialog();
            }
            else
            {
                operation.OrderExtraction();
            }
        }
    }
}
