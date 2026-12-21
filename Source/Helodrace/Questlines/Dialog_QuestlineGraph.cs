using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Rect = Waylith.Math.Rect;
using Color = Waylith.Math.Color;
using GUI = UnityEngine.GUI;

namespace Helodrace.Questlines
{
    public sealed class Dialog_QuestlineGraph : Window
    {
        private enum DetailNodeKind
        {
            None,
            Prelude,
            SubLineStep,
            LinearStep,
            FinalReward
        }

        // Overview DAG layout constants
        private const float NodeWidth = 304f;
        private const float NodeHeight = 148f;
        private const float ColGap = 96f;
        private const float RowGap = 32f;
        private const float CanvasPad = 40f;

        // Converging branch flowchart constants (fits 1300x350 inside 1312x354 with zero scrollbars)
        private const float BranchPadX = 16f;
        private const float PreludeWidth = 154f;
        private const float PreludeCardHeight = 72f;
        private const float PreludeGapY = 18f;
        private const float FanOutWidth = 28f;
        private const float SwimlaneWidth = 856f;
        private const float SwimlaneHeight = 102f;
        private const float SwimlaneGapY = 10f;
        private const float FanInWidth = 44f;
        private const float RewardWidth = 186f;
        private const float RewardHeight = 176f;

        // Linear step flowchart constants
        private const float StepCardWidth = 216f;
        private const float StepCardHeight = 242f;
        private const float StepGap = 38f;
        private const float StepPadX = 24f;

        // Zoom transition timing (seconds, Waylith realtime clock)
        private const double ZoomDuration = 0.18d;

        // Palette (Waylith.Math.Color)
        private static readonly Color BgPanel = new(0.11f, 0.12f, 0.14f, 1f);
        private static readonly Color InsetBg = new(0.09f, 0.10f, 0.12f, 1f);
        private static readonly Color NodeFill = new(0.16f, 0.18f, 0.21f, 1f);
        private static readonly Color CardFill = new(0.14f, 0.16f, 0.19f, 1f);
        private static readonly Color ActiveCardFill = new(0.20f, 0.19f, 0.15f, 1f);
        private static readonly Color CompletedCardFill = new(0.14f, 0.19f, 0.16f, 1f);
        private static readonly Color TrackFill = new(0.09f, 0.10f, 0.12f, 1f);
        private static readonly Color DividerColor = new(0.24f, 0.26f, 0.30f, 1f);
        private static readonly Color MutedText = new(0.68f, 0.70f, 0.74f, 1f);
        private static readonly Color SubtleText = new(0.52f, 0.55f, 0.60f, 1f);
        private static readonly Color LockedColor = new(0.45f, 0.47f, 0.50f, 1f);
        private static readonly Color AvailableColor = new(0.38f, 0.66f, 0.92f, 1f);
        private static readonly Color ActiveColor = new(0.95f, 0.74f, 0.28f, 1f);
        private static readonly Color CompletedColor = new(0.42f, 0.80f, 0.48f, 1f);
        private static readonly Color FailedColor = new(0.88f, 0.36f, 0.32f, 1f);
        private static readonly Color SelectedBorder = new(0.98f, 0.90f, 0.60f, 1f);

        private sealed class NodeLayout
        {
            public QuestlineDef Def;
            public Rect Box;
            public QuestlineProgressSnapshot Snapshot;
        }

        private readonly List<NodeLayout> layouts = new List<NodeLayout>();
        private readonly Dictionary<QuestlineDef, NodeLayout> layoutByDef = new Dictionary<QuestlineDef, NodeLayout>();

        private QuestlineDef expandedDef;
        private QuestlineDef animatingDef;
        private DetailNodeKind selectedKind = DetailNodeKind.None;
        private int selectedSubLineIndex = -1;
        private int selectedStepIndex = -1;

        private Vector2 overviewScroll;
        private Vector2 canvasSize;
        private Vector2 lastOverviewOffset;
        private Rect lastOverviewRect;
        private Rect lastBodyRect;
        private bool pressingOverview;
        private float dragDistance;

        private Vector2 detailCondsScroll;
        private Vector2 detailLinksScroll;
        private Vector2 detailStepsScroll;
        private Vector2 detailStepBodyScroll;

        private bool zoomingIn;
        private double zoomAnimStart = -1d;
        private Rect zoomOriginScreenRect;

        public Dialog_QuestlineGraph(QuestlineDef initialSelection = null)
        {
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            RebuildLayout();

            if (initialSelection != null && layoutByDef.TryGetValue(initialSelection, out NodeLayout initial))
            {
                expandedDef = initialSelection;
                EnsureDefaultDetailSelection(initial.Snapshot);
            }
        }

        public override UnityEngine.Vector2 InitialSize =>
            new Vector2(Math.Min(1380f, UI.screenWidth - 40f), Math.Min(820f, UI.screenHeight - 40f)).ToGame();

        public override void OnCancelKeyPressed()
        {
            if (expandedDef != null)
            {
                StartZoomOut();
                return;
            }

            base.OnCancelKeyPressed();
        }

        private void RebuildLayout()
        {
            layouts.Clear();
            layoutByDef.Clear();

            GameComponent_Questlines manager = GameComponent_Questlines.Current;
            List<QuestlineDef> defs = DefDatabase<QuestlineDef>.AllDefsListForReading
                .Where(d => d != null)
                .OrderBy(d => d.order)
                .ThenBy(d => d.defName)
                .ToList();

            if (defs.Count == 0)
            {
                canvasSize = new Vector2(400f, 200f);
                return;
            }

            Dictionary<QuestlineDef, int> cols = GameComponent_Questlines.ComputeTopologicalColumns(defs);
            Dictionary<int, List<QuestlineDef>> byCol = new Dictionary<int, List<QuestlineDef>>();
            int maxCol = 0;

            for (int i = 0; i < defs.Count; i++)
            {
                QuestlineDef def = defs[i];
                int c = cols.TryGetValue(def, out int col) ? col : 0;
                if (c > maxCol) maxCol = c;
                if (!byCol.TryGetValue(c, out List<QuestlineDef> list))
                {
                    list = new List<QuestlineDef>();
                    byCol[c] = list;
                }
                list.Add(def);
            }

            int maxRows = 1;
            foreach (List<QuestlineDef> list in byCol.Values)
            {
                list.Sort((a, b) =>
                {
                    int ra = a.graphRow >= 0 ? a.graphRow : int.MaxValue / 2 + a.order;
                    int rb = b.graphRow >= 0 ? b.graphRow : int.MaxValue / 2 + b.order;
                    int cmp = ra.CompareTo(rb);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.defName, b.defName);
                });
                if (list.Count > maxRows) maxRows = list.Count;
            }

            float totalHeight = maxRows * NodeHeight + Math.Max(0, maxRows - 1) * RowGap;
            float totalWidth = (maxCol + 1) * NodeWidth + maxCol * ColGap;

            foreach (KeyValuePair<int, List<QuestlineDef>> kvp in byCol)
            {
                int col = kvp.Key;
                List<QuestlineDef> list = kvp.Value;
                float colHeight = list.Count * NodeHeight + Math.Max(0, list.Count - 1) * RowGap;
                float startY = CanvasPad + (totalHeight - colHeight) * 0.5f;
                float x = CanvasPad + col * (NodeWidth + ColGap);

                for (int r = 0; r < list.Count; r++)
                {
                    QuestlineDef def = list[r];
                    float y = startY + r * (NodeHeight + RowGap);
                    NodeLayout layout = new NodeLayout
                    {
                        Def = def,
                        Box = new Rect(x, y, NodeWidth, NodeHeight),
                        Snapshot = manager?.GetSnapshot(def)
                    };
                    layouts.Add(layout);
                    layoutByDef[def] = layout;
                }
            }

            canvasSize = new Vector2(totalWidth + CanvasPad * 2f, totalHeight + CanvasPad * 2f);
        }

        private void RefreshSnapshots()
        {
            GameComponent_Questlines manager = GameComponent_Questlines.Current;
            if (manager == null)
            {
                return;
            }

            for (int i = 0; i < layouts.Count; i++)
            {
                layouts[i].Snapshot = manager.GetSnapshot(layouts[i].Def);
            }
        }

        private void StartZoomIn(QuestlineDef def, Rect originScreenRect)
        {
            if (def == null) return;
            expandedDef = def;
            animatingDef = def;
            zoomingIn = true;
            zoomOriginScreenRect = originScreenRect;
            zoomAnimStart = Waylith.Time.RealtimeSinceStartupAsDouble;
            ResetDetailState();
            pressingOverview = false;
        }

        private void StartZoomOut()
        {
            if (expandedDef == null) return;
            QuestlineDef closing = expandedDef;
            zoomOriginScreenRect = ResolveNodeScreenRect(closing);
            animatingDef = closing;
            expandedDef = null;
            zoomingIn = false;
            zoomAnimStart = Waylith.Time.RealtimeSinceStartupAsDouble;
            pressingOverview = false;
        }

        private void SwitchExpandedQuestline(QuestlineDef nextDef)
        {
            if (nextDef == null || !layoutByDef.ContainsKey(nextDef)) return;
            expandedDef = nextDef;
            animatingDef = null;
            zoomAnimStart = -1d;
            ResetDetailState();
        }

        private void ResetDetailState()
        {
            selectedKind = DetailNodeKind.None;
            selectedSubLineIndex = -1;
            selectedStepIndex = -1;
            detailCondsScroll = Vector2.Zero;
            detailLinksScroll = Vector2.Zero;
            detailStepsScroll = Vector2.Zero;
            detailStepBodyScroll = Vector2.Zero;
        }

        private Rect ResolveNodeScreenRect(QuestlineDef def)
        {
            if (def != null && layoutByDef.TryGetValue(def, out NodeLayout layout) && lastOverviewRect.width > 1f)
            {
                return new Rect(
                    lastOverviewRect.x + lastOverviewOffset.X + layout.Box.x - overviewScroll.X,
                    lastOverviewRect.y + lastOverviewOffset.Y + layout.Box.y - overviewScroll.Y,
                    layout.Box.width,
                    layout.Box.height);
            }

            float cx = lastBodyRect.x + lastBodyRect.width * 0.5f;
            float cy = lastBodyRect.y + lastBodyRect.height * 0.5f;
            return new Rect(cx - NodeWidth * 0.5f, cy - NodeHeight * 0.5f, NodeWidth, NodeHeight);
        }

        public override void DoWindowContents(UnityEngine.Rect inRect)
        {
            RefreshSnapshots();

            Rect rect = inRect.ToNative();
            GameFont oldFont = Text.Font;
            UnityEngine.TextAnchor oldAnchor = Text.Anchor;
            bool oldWrap = Text.WordWrap;
            UnityEngine.Color oldColor = GUI.color;

            try
            {
                Rect headerRect = new Rect(rect.x, rect.y, rect.width, 58f);
                Rect bodyRect = new Rect(rect.x, rect.y + 62f, rect.width, rect.height - 64f);
                lastBodyRect = bodyRect;

                if (expandedDef != null && layoutByDef.TryGetValue(expandedDef, out NodeLayout expandedLayout))
                {
                    DrawExpandedHeader(headerRect, expandedLayout);
                }
                else
                {
                    DrawOverviewHeader(headerRect);
                }

                if (zoomAnimStart >= 0d)
                {
                    double elapsed = Waylith.Time.RealtimeSinceStartupAsDouble - zoomAnimStart;
                    float rawT = (float)(elapsed / ZoomDuration);
                    if (rawT >= 1f)
                    {
                        zoomAnimStart = -1d;
                        animatingDef = null;
                        if (expandedDef != null && layoutByDef.TryGetValue(expandedDef, out NodeLayout settledLayout))
                        {
                            DrawExpandedPane(bodyRect, settledLayout);
                        }
                        else
                        {
                            DrawOverviewPane(bodyRect);
                        }
                    }
                    else
                    {
                        float eased = EaseOutCubic(rawT);
                        float k = zoomingIn ? eased : (1f - eased);
                        DrawOverviewPane(bodyRect);
                        Widgets.DrawBoxSolid(bodyRect.ToGame(), new Color(0f, 0f, 0f, 0.55f * k).ToGame());
                        Rect animRect = LerpRect(zoomOriginScreenRect, bodyRect, k);
                        Widgets.DrawBoxSolidWithOutline(animRect.ToGame(), BgPanel.ToGame(), SelectedBorder.ToGame(), 2);

                        if (zoomingIn && k >= 0.88f && expandedDef != null && layoutByDef.TryGetValue(expandedDef, out NodeLayout targetLayout))
                        {
                            DrawExpandedPane(bodyRect, targetLayout);
                        }
                    }
                }
                else if (expandedDef != null && layoutByDef.TryGetValue(expandedDef, out NodeLayout activeLayout))
                {
                    DrawExpandedPane(bodyRect, activeLayout);
                }
                else
                {
                    DrawOverviewPane(bodyRect);
                }
            }
            finally
            {
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                Text.WordWrap = oldWrap;
                GUI.color = oldColor;
            }
        }

        // ---- Header Bars --------------------------------------------------------------------------------------

        private void DrawOverviewHeader(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(rect.x, rect.y, rect.width - 430f, 32f).ToGame(), "HD_Questline_WindowTitle".Translate());

            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(rect.x, rect.y + 32f, rect.width - 430f, 22f).ToGame(), "HD_Questline_WindowSubtitle".Translate());
            GUI.color = Color.white.ToGame();

            DrawLegend(new Rect(rect.xMax - 430f, rect.y + 12f, 400f, 28f));
        }

        private void DrawExpandedHeader(Rect rect, NodeLayout layout)
        {
            QuestlineDef def = layout.Def;
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;

            Rect backBtn = new Rect(rect.x, rect.y + 10f, 172f, 34f);
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = Color.white.ToGame();
            if (Widgets.ButtonText(backBtn.ToGame(), "HD_Questline_BackToOverview".Translate()))
            {
                StartZoomOut();
                return;
            }

            float rightEdge = rect.xMax - 28f;
            float pillW = 250f;
            Rect pillRect = new Rect(rightEdge - pillW, rect.y + 6f, pillW, 42f);
            if (snap?.CanStartManually == true)
            {
                Rect startRect = new Rect(pillRect.x - 152f, rect.y + 10f, 140f, 34f);
                if (Widgets.ButtonText(startRect.ToGame(), "HD_Questline_StartButton".Translate()))
                {
                    if (!GameComponent_Questlines.Current.TryStartQuestline(def, out string reason) && !reason.NullOrEmpty())
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }
                }
            }

            DrawHeaderProgressPill(pillRect, snap);

            float titleX = rect.x + 188f;
            float titleW = MathF.Max(120f, pillRect.x - (snap?.CanStartManually == true ? 168f : 16f) - titleX);
            Text.Font = GameFont.Medium;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(titleX, rect.y + 2f, titleW, 30f).ToGame(), "HD_Questline_Breadcrumb".Translate(def.LabelCap));

            Text.Font = GameFont.Tiny;
            GUI.color = ColorForState(state).ToGame();
            string statusLine = $"{GameComponent_Questlines.StateLabel(state)}  ·  {def.category}";
            if (!snap?.StatusSummary.NullOrEmpty() ?? false)
            {
                statusLine += $"  ·  {snap.StatusSummary}";
            }
            Widgets.Label(new Rect(titleX, rect.y + 33f, titleW, 20f).ToGame(), statusLine.Truncate(titleW));
            GUI.color = Color.white.ToGame();
        }

        private static void DrawHeaderProgressPill(Rect rect, QuestlineProgressSnapshot snap)
        {
            QuestlineState state = snap?.State ?? QuestlineState.Locked;
            Color accent = ColorForState(state);
            float ratio = snap?.ProgressRatio ?? 0f;
            int done = snap?.CompletedStepCount ?? 0;
            int total = snap?.TotalStepCount ?? 0;
            int pct = (int)MathF.Round(ratio * 100f);

            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), CardFill.ToGame(), accent.ToGame(), 1);

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = Color.white.ToGame();
            Widgets.Label(
                new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, 18f).ToGame(),
                "HD_Questline_ProgressPercent".Translate(done, total, pct));

            DrawProgressBar(
                new Rect(rect.x + 12f, rect.y + 26f, rect.width - 24f, 8f),
                ratio,
                state == QuestlineState.Completed ? CompletedColor : accent);

            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
        }

        private static void DrawLegend(Rect rect)
        {
            QuestlineState[] states =
            {
                QuestlineState.Locked,
                QuestlineState.Available,
                QuestlineState.Active,
                QuestlineState.Completed,
                QuestlineState.Failed
            };

            float pillW = rect.width / states.Length;
            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            for (int i = 0; i < states.Length; i++)
            {
                Rect pill = new Rect(rect.x + i * pillW + 2f, rect.y, pillW - 4f, rect.height - 4f);
                Color c = ColorForState(states[i]);
                Widgets.DrawBoxSolidWithOutline(pill.ToGame(), CardFill.ToGame(), c.ToGame(), 1);
                GUI.color = c.ToGame();
                Widgets.Label(pill.ToGame(), GameComponent_Questlines.StateLabel(states[i]));
            }

            GUI.color = Color.white.ToGame();
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
        }

        // ---- View 1: Full-Window Overview DAG -----------------------------------------------------------------

        private void DrawOverviewPane(Rect outRect)
        {
            Widgets.DrawBoxSolidWithOutline(outRect.ToGame(), BgPanel.ToGame(), LockedColor.ToGame(), 1);
            lastOverviewRect = outRect;

            if (layouts.Count == 0)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
                GUI.color = MutedText.ToGame();
                Widgets.Label(outRect.ToGame(), "HD_Questline_Empty".Translate());
                GUI.color = Color.white.ToGame();
                Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
                return;
            }

            bool needsScrollX = canvasSize.X > outRect.width - 4f;
            bool needsScrollY = canvasSize.Y > outRect.height - 4f;
            float viewW = MathF.Max(outRect.width - (needsScrollY ? 18f : 4f), canvasSize.X);
            float viewH = MathF.Max(outRect.height - (needsScrollX ? 18f : 4f), canvasSize.Y);
            float offsetX = canvasSize.X < viewW ? MathF.Floor((viewW - canvasSize.X) * 0.5f) : 0f;
            float offsetY = canvasSize.Y < viewH ? MathF.Floor((viewH - canvasSize.Y) * 0.5f) : 0f;
            lastOverviewOffset = new Vector2(offsetX, offsetY);

            Rect viewRect = new Rect(0f, 0f, viewW, viewH);
            UnityEngine.Vector2 scroll = overviewScroll.ToGame();
            Widgets.BeginScrollView(outRect.ToGame(), ref scroll, viewRect.ToGame());
            overviewScroll = scroll.ToNative();

            HandleOverviewDrag(viewRect);

            // Draw prerequisite wires between top-level questlines
            for (int i = 0; i < layouts.Count; i++)
            {
                NodeLayout target = layouts[i];
                List<QuestlineDef> prereqs = target.Def.prerequisites;
                if (prereqs == null || prereqs.Count == 0) continue;

                Rect targetBox = OffsetRect(target.Box, offsetX, offsetY);
                float mergeMidX = float.NaN;

                for (int p = 0; p < prereqs.Count; p++)
                {
                    if (prereqs[p] == null || !layoutByDef.TryGetValue(prereqs[p], out NodeLayout source))
                    {
                        continue;
                    }

                    Rect sourceBox = OffsetRect(source.Box, offsetX, offsetY);
                    QuestlineState srcState = source.Snapshot?.State ?? QuestlineState.Locked;
                    DrawWire(sourceBox, targetBox, ColorForState(srcState));
                    mergeMidX = (sourceBox.xMax + targetBox.x) * 0.5f;
                }

                if (target.Def.requireAnyPrerequisite && prereqs.Count > 1 && !float.IsNaN(mergeMidX))
                {
                    DrawOrBadge(mergeMidX, targetBox.y + targetBox.height * 0.5f, MutedText);
                }
            }

            // Draw questline cards
            for (int i = 0; i < layouts.Count; i++)
            {
                DrawOverviewCard(layouts[i], offsetX, offsetY, outRect);
            }

            Widgets.EndScrollView();
        }

        private void HandleOverviewDrag(Rect viewRect)
        {
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e == null) return;

            if (e.type == UnityEngine.EventType.MouseDown && e.button == 0 && viewRect.Contains(e.mousePosition.ToNative()))
            {
                pressingOverview = true;
                dragDistance = 0f;
            }
            else if (e.type == UnityEngine.EventType.MouseDrag && pressingOverview)
            {
                Vector2 delta = e.delta.ToNative();
                dragDistance += delta.Length();
                overviewScroll = new Vector2(MathF.Max(0f, overviewScroll.X - delta.X), MathF.Max(0f, overviewScroll.Y - delta.Y));
                e.Use();
            }
            else if (e.type == UnityEngine.EventType.MouseUp)
            {
                pressingOverview = false;
            }
        }

        private void DrawOverviewCard(NodeLayout layout, float offsetX, float offsetY, Rect outRect)
        {
            Rect box = OffsetRect(layout.Box, offsetX, offsetY);
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;
            Color stateCol = ColorForState(state);
            bool hovered = Mouse.IsOver(box.ToGame());

            Color border = hovered ? SelectedBorder : stateCol;
            Widgets.DrawBoxSolidWithOutline(box.ToGame(), NodeFill.ToGame(), border.ToGame(), hovered ? 2 : 1);
            if (hovered)
            {
                Widgets.DrawHighlight(box.ToGame());
            }

            // Left status bar
            Widgets.DrawBoxSolid(new Rect(box.x, box.y, 6f, box.height).ToGame(), stateCol.ToGame());

            float x = box.x + 14f;
            float w = box.width - 24f;

            // Row 1: Title + state badge
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(x, box.y + 9f, w - 68f, 24f).ToGame(), layout.Def.LabelCap.Resolve().Truncate(w - 68f));

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(box.xMax - 74f, box.y + 11f, 64f, 18f).ToGame(), GameComponent_Questlines.StateLabel(state));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            // Row 2: Progress bar + ratio
            float ratio = snap?.ProgressRatio ?? 0f;
            int done = snap?.CompletedStepCount ?? 0;
            int total = snap?.TotalStepCount ?? 0;
            DrawProgressBar(
                new Rect(x, box.y + 41f, box.width - 78f, 7f),
                ratio,
                state == QuestlineState.Completed ? CompletedColor : stateCol);

            Text.Anchor = UnityEngine.TextAnchor.MiddleRight;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(box.xMax - 58f, box.y + 35f, 48f, 18f).ToGame(), $"{done}/{total}");
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            // Row 3: Inline sub-line chips (if branching) or status summary
            if (snap?.HasSubLines == true)
            {
                int subCount = snap.SubLines.Count;
                float chipGap = 5f;
                float chipW = MathF.Floor((w - chipGap * Math.Max(0, subCount - 1)) / Math.Max(1, subCount));
                Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
                for (int s = 0; s < subCount; s++)
                {
                    QuestlineSubLineSnapshot sub = snap.SubLines[s];
                    Color sc = sub.IsSuperseded ? SubtleText : ColorForState(sub.State);
                    Rect chip = new Rect(x + s * (chipW + chipGap), box.y + 56f, chipW, 24f);
                    Widgets.DrawBoxSolidWithOutline(chip.ToGame(), CardFill.ToGame(), sc.ToGame(), 1);
                    GUI.color = sc.ToGame();
                    string chipLbl = $"{sub.ShortLabel} {sub.CompletedStepCount}/{sub.TotalStepCount}";
                    Widgets.Label(chip.ToGame(), chipLbl.Truncate(chipW - 6f));
                }
                Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            }
            else
            {
                string summary = snap?.StatusSummary ?? string.Empty;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(x, box.y + 58f, w, 20f).ToGame(), summary.Truncate(w));
            }

            // Row 4: Final reward line
            if (snap?.FinalRewardStep != null)
            {
                bool rewardUnlocked = snap.FinalRewardStep.State == QuestlineStepState.Completed;
                GUI.color = (rewardUnlocked ? CompletedColor : SelectedBorder).ToGame();
                string rewardTxt = "★ " + "HD_Questline_FinalRewardInline".Translate(snap.FinalRewardStep.Label);
                Widgets.Label(new Rect(x, box.y + 88f, w, 20f).ToGame(), rewardTxt.Truncate(w));
            }

            // Footer
            Widgets.DrawBoxSolid(new Rect(box.x + 6f, box.y + 114f, box.width - 6f, 1f).ToGame(), DividerColor.ToGame());
            GUI.color = (hovered ? SelectedBorder : SubtleText).ToGame();
            string footer;
            if (hovered)
            {
                footer = "HD_Questline_ClickToExpand".Translate().ToString();
            }
            else if (snap?.HasSubLines == true)
            {
                footer = "HD_Questline_SubLinesFooter".Translate(snap.SubLines.Count).ToString();
            }
            else
            {
                footer = "HD_Questline_StepCount".Translate(total).ToString();
            }

            Widgets.Label(new Rect(x, box.y + 120f, w, 20f).ToGame(), footer.Truncate(w));
            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()) && dragDistance < 6f)
            {
                Rect screenRect = new Rect(
                    outRect.x + box.x - overviewScroll.X,
                    outRect.y + box.y - overviewScroll.Y,
                    box.width,
                    box.height);
                StartZoomIn(layout.Def, screenRect);
            }
        }

        // ---- View 2: Zoomed Questline Detail View -------------------------------------------------------------

        private void DrawExpandedPane(Rect bodyRect, NodeLayout layout)
        {
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e != null && e.type == UnityEngine.EventType.MouseDown && e.button == 1 && bodyRect.Contains(e.mousePosition.ToNative()))
            {
                StartZoomOut();
                e.Use();
                return;
            }

            QuestlineDef def = layout.Def;
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;

            Widgets.DrawBoxSolidWithOutline(bodyRect.ToGame(), BgPanel.ToGame(), ColorForState(state).ToGame(), 1);

            if (snap == null)
            {
                return;
            }

            EnsureValidDetailSelection(snap);

            float pad = 16f;
            float innerX = bodyRect.x + pad;
            float innerW = bodyRect.width - pad * 2f;
            float y = bodyRect.y + pad;
            float gap = 10f;

            // Band 1: Summary + Conditions/Links
            float band1H = 116f;
            float leftW = MathF.Floor((innerW - 12f) * 0.56f);
            float rightW = innerW - 12f - leftW;
            DrawSummaryCard(new Rect(innerX, y, leftW, band1H), def, snap);
            DrawConditionsAndLinksCard(new Rect(innerX + leftW + 12f, y, rightW, band1H), def, snap);
            y += band1H + gap;

            // Band 2: Quest Progression Flowchart (Converging Branch or Linear)
            float band2H = 382f;
            DrawStepFlowBand(new Rect(innerX, y, innerW, band2H), snap);
            y += band2H + gap;

            // Band 3: Selected Node Detail Bar
            float band3H = MathF.Max(80f, bodyRect.yMax - pad - y);
            DrawSelectedNodeDetail(new Rect(innerX, y, innerW, band3H), snap);
        }

        private static void DrawSummaryCard(Rect rect, QuestlineDef def, QuestlineProgressSnapshot snap)
        {
            QuestlineState state = snap.State;
            Color accent = ColorForState(state);
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), CardFill.ToGame(), DividerColor.ToGame(), 1);

            float x = rect.x + 14f;
            float w = rect.width - 28f;
            float y = rect.y + 10f;

            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            string desc = def.description ?? string.Empty;
            if (!desc.NullOrEmpty())
            {
                string fitted = FitTextToBox(desc, w, 42f);
                Widgets.Label(new Rect(x, y, w, 42f).ToGame(), fitted);
            }

            float barY = rect.yMax - 44f;
            float ratio = snap.ProgressRatio;
            int done = snap.CompletedStepCount;
            int total = snap.TotalStepCount;
            int pct = (int)MathF.Round(ratio * 100f);

            DrawProgressBar(
                new Rect(x, barY, w, 14f),
                ratio,
                state == QuestlineState.Completed ? CompletedColor : accent);

            Text.Font = GameFont.Tiny;
            GUI.color = Color.white.ToGame();
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            Widgets.Label(
                new Rect(x, barY + 19f, w * 0.45f, 18f).ToGame(),
                "HD_Questline_ProgressPercent".Translate(done, total, pct));

            string rightText;
            if (snap.HasSubLines)
            {
                rightText = !snap.StatusSummary.NullOrEmpty()
                    ? snap.StatusSummary
                    : "HD_Questline_SubLinesFooter".Translate(snap.SubLines.Count).ToString();
            }
            else
            {
                CountLinearSteps(snap, out int completedCount, out int activeCount, out int remainingCount);
                rightText = "HD_Questline_StepBreakdown".Translate(completedCount, activeCount, remainingCount).ToString();
            }

            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(x + w * 0.45f, barY + 19f, w * 0.55f, 18f).ToGame(), rightText.Truncate(w * 0.55f));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
        }

        private void DrawConditionsAndLinksCard(Rect rect, QuestlineDef def, QuestlineProgressSnapshot snap)
        {
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), CardFill.ToGame(), DividerColor.ToGame(), 1);

            List<QuestlineDef> prereqs = def.prerequisites ?? new List<QuestlineDef>();
            List<QuestlineDef> dependents = GameComponent_Questlines.GetDependentQuestlines(def);
            bool hasLinks = prereqs.Count > 0 || dependents.Count > 0;

            float x = rect.x + 12f;
            float w = rect.width - 24f;
            float y = rect.y + 8f;

            Text.Font = GameFont.Tiny;
            GUI.color = SelectedBorder.ToGame();
            Widgets.Label(new Rect(x, y, w, 18f).ToGame(), "HD_Questline_Section_Conditions".Translate());
            y += 18f;
            Widgets.DrawBoxSolid(new Rect(x, y, w, 1f).ToGame(), DividerColor.ToGame());
            y += 4f;

            float condH = hasLinks ? 38f : 78f;
            Rect condOut = new Rect(x, y, w, condH);
            float viewH = MathF.Max(condH, EstimateConditionsHeight(snap.Conditions, w - 16f));
            Rect condView = new Rect(0f, 0f, w - (viewH > condH ? 16f : 2f), viewH);

            UnityEngine.Vector2 cScroll = detailCondsScroll.ToGame();
            Widgets.BeginScrollView(condOut.ToGame(), ref cScroll, condView.ToGame());
            detailCondsScroll = cScroll.ToNative();

            float cy = 0f;
            if (snap.Conditions.Count == 0)
            {
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(2f, cy, condView.width - 4f, 18f).ToGame(), "HD_Questline_NoConditions".Translate());
            }
            else
            {
                for (int i = 0; i < snap.Conditions.Count; i++)
                {
                    QuestlineConditionStatus cond = snap.Conditions[i];
                    GUI.color = (cond.Met ? CompletedColor : MutedText).ToGame();
                    string line = (cond.Met ? "[✓] " : "[ ] ") + cond.Label;
                    float lh = Text.CalcHeight(line, condView.width - 4f);
                    Widgets.Label(new Rect(2f, cy, condView.width - 4f, lh).ToGame(), line);
                    cy += lh + 2f;
                }
            }

            Widgets.EndScrollView();

            if (!hasLinks)
            {
                GUI.color = Color.white.ToGame();
                return;
            }

            y = rect.yMax - 46f;
            Widgets.DrawBoxSolid(new Rect(x, y, w, 1f).ToGame(), DividerColor.ToGame());
            y += 3f;
            GUI.color = SubtleText.ToGame();
            Widgets.Label(new Rect(x, y, 160f, 16f).ToGame(), "HD_Questline_Section_Links".Translate());
            y += 17f;

            Rect linksOut = new Rect(x, y, w, 22f);
            float totalChipW = 0f;
            List<(QuestlineDef Target, string Label, float Width)> chips = new List<(QuestlineDef, string, float)>();
            Text.Font = GameFont.Tiny;
            for (int i = 0; i < prereqs.Count; i++)
            {
                if (prereqs[i] == null) continue;
                string lbl = "HD_Questline_PrereqLink".Translate(prereqs[i].LabelCap).ToString();
                float cw = MathF.Max(82f, Text.CalcSize(lbl).x + 18f);
                chips.Add((prereqs[i], lbl, cw));
                totalChipW += cw + 6f;
            }

            for (int i = 0; i < dependents.Count; i++)
            {
                if (dependents[i] == null) continue;
                string lbl = "HD_Questline_NextLink".Translate(dependents[i].LabelCap).ToString();
                float cw = MathF.Max(82f, Text.CalcSize(lbl).x + 18f);
                chips.Add((dependents[i], lbl, cw));
                totalChipW += cw + 6f;
            }

            if (totalChipW <= w)
            {
                float cx = x;
                GUI.color = Color.white.ToGame();
                for (int i = 0; i < chips.Count; i++)
                {
                    if (Widgets.ButtonText(new Rect(cx, y, chips[i].Width, 22f).ToGame(), chips[i].Label))
                    {
                        SwitchExpandedQuestline(chips[i].Target);
                        return;
                    }
                    cx += chips[i].Width + 6f;
                }
            }
            else
            {
                Rect linksView = new Rect(0f, 0f, totalChipW, 22f);
                UnityEngine.Vector2 lScroll = detailLinksScroll.ToGame();
                Widgets.BeginScrollView(linksOut.ToGame(), ref lScroll, linksView.ToGame());
                detailLinksScroll = lScroll.ToNative();
                float cx = 0f;
                GUI.color = Color.white.ToGame();
                for (int i = 0; i < chips.Count; i++)
                {
                    if (Widgets.ButtonText(new Rect(cx, 0f, chips[i].Width, 22f).ToGame(), chips[i].Label))
                    {
                        Widgets.EndScrollView();
                        SwitchExpandedQuestline(chips[i].Target);
                        return;
                    }
                    cx += chips[i].Width + 6f;
                }
                Widgets.EndScrollView();
            }

            GUI.color = Color.white.ToGame();
        }

        private void DrawStepFlowBand(Rect rect, QuestlineProgressSnapshot snap)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = SelectedBorder.ToGame();
            Widgets.Label(new Rect(rect.x, rect.y, rect.width * 0.45f, 22f).ToGame(), "HD_Questline_Section_StepFlow".Translate());

            string rightHint;
            if (snap.HasSubLines)
            {
                rightHint = "HD_Questline_BranchHint".Translate().ToString();
            }
            else
            {
                CountLinearSteps(snap, out int completedCount, out int activeCount, out int remainingCount);
                rightHint = "HD_Questline_StepBreakdown".Translate(completedCount, activeCount, remainingCount).ToString();
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(rect.x + rect.width * 0.45f, rect.y + 3f, rect.width * 0.55f, 18f).ToGame(), rightHint);
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            Rect flowOut = new Rect(rect.x, rect.y + 28f, rect.width, rect.height - 28f);
            Widgets.DrawBoxSolidWithOutline(flowOut.ToGame(), InsetBg.ToGame(), DividerColor.ToGame(), 1);

            if (snap.HasSubLines)
            {
                DrawConvergingBranchFlow(flowOut, snap);
            }
            else
            {
                DrawLinearStepFlow(flowOut, snap);
            }
        }

        // ---- Converging Branch Flowchart (Prelude -> Sub-Lines -> Final Reward) -------------------------------

        private void DrawConvergingBranchFlow(Rect flowOut, QuestlineProgressSnapshot snap)
        {
            int subCount = snap.SubLines.Count;
            bool hasPrelude = snap.PreludeSteps != null && snap.PreludeSteps.Count > 0;
            bool hasReward = snap.FinalRewardStep != null;

            float preludeBlockW = hasPrelude ? PreludeWidth + FanOutWidth : 0f;
            float rewardBlockW = hasReward ? FanInWidth + RewardWidth : 0f;
            float contentW = BranchPadX * 2f + preludeBlockW + SwimlaneWidth + rewardBlockW;
            float lanesTotalH = subCount * SwimlaneHeight + Math.Max(0, subCount - 1) * SwimlaneGapY;
            float contentH = lanesTotalH + 24f;

            bool needsScrollX = contentW > flowOut.width - 2f;
            bool needsScrollY = contentH > flowOut.height - 2f;
            float viewW = MathF.Max(flowOut.width - (needsScrollY ? 16f : 2f), contentW);
            float viewH = MathF.Max(flowOut.height - (needsScrollX ? 16f : 2f), contentH);
            float offsetX = contentW < viewW ? MathF.Floor((viewW - contentW) * 0.5f) : 0f;
            float swimStartY = MathF.Max(12f, MathF.Floor((viewH - lanesTotalH) * 0.5f));

            Rect viewRect = new Rect(0f, 0f, viewW, viewH);
            UnityEngine.Vector2 scroll = detailStepsScroll.ToGame();
            Widgets.BeginScrollView(flowOut.ToGame(), ref scroll, viewRect.ToGame());
            detailStepsScroll = scroll.ToNative();

            float preludeX = offsetX + BranchPadX;
            float swimX = preludeX + preludeBlockW;
            float rewardX = swimX + SwimlaneWidth + FanInWidth;

            Rect lastPreludeRect = default;
            if (hasPrelude)
            {
                int pCount = snap.PreludeSteps.Count;
                float pTotalH = pCount * PreludeCardHeight + Math.Max(0, pCount - 1) * PreludeGapY;
                float pStartY = swimStartY + MathF.Floor((lanesTotalH - pTotalH) * 0.5f);

                // Prelude header label
                Text.Font = GameFont.Tiny;
                Text.Anchor = UnityEngine.TextAnchor.LowerCenter;
                GUI.color = SubtleText.ToGame();
                Widgets.Label(new Rect(preludeX, pStartY - 22f, PreludeWidth, 18f).ToGame(), "HD_Questline_PreludeHeader".Translate());
                Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

                for (int i = 0; i < pCount; i++)
                {
                    float py = pStartY + i * (PreludeCardHeight + PreludeGapY);
                    Rect pRect = new Rect(preludeX, py, PreludeWidth, PreludeCardHeight);
                    if (i > 0)
                    {
                        Rect prevRect = new Rect(preludeX, py - PreludeGapY - PreludeCardHeight, PreludeWidth, PreludeCardHeight);
                        DrawVerticalWire(prevRect, pRect, WireColorForStep(snap.PreludeSteps[i - 1].State));
                    }

                    DrawCompactPreludeCard(pRect, snap.PreludeSteps[i], i);
                    lastPreludeRect = pRect;
                }
            }

            // Compute swimlane rects
            Rect[] swimRects = new Rect[subCount];
            for (int s = 0; s < subCount; s++)
            {
                swimRects[s] = new Rect(swimX, swimStartY + s * (SwimlaneHeight + SwimlaneGapY), SwimlaneWidth, SwimlaneHeight);
            }

            // Fan-out wires from last prelude card to each swimlane
            if (hasPrelude)
            {
                bool preludeDone = snap.PreludeSteps[snap.PreludeSteps.Count - 1].State == QuestlineStepState.Completed;
                Color fanOutCol = preludeDone ? CompletedColor : LockedColor;
                for (int s = 0; s < subCount; s++)
                {
                    DrawWire(lastPreludeRect, swimRects[s], fanOutCol);
                }
            }

            // Draw swimlanes
            for (int s = 0; s < subCount; s++)
            {
                DrawSubLineSwimlane(swimRects[s], snap.SubLines[s], s);
            }

            // Fan-in merge wires + Final Reward card
            if (hasReward)
            {
                float rY = swimStartY + MathF.Floor((lanesTotalH - RewardHeight) * 0.5f);
                Rect rewardRect = new Rect(rewardX, rY, RewardWidth, RewardHeight);
                bool unlocked = snap.FinalRewardStep.State == QuestlineStepState.Completed;

                for (int s = 0; s < subCount; s++)
                {
                    QuestlineSubLineSnapshot sub = snap.SubLines[s];
                    Color wireCol = sub.State switch
                    {
                        QuestlineState.Completed => CompletedColor,
                        QuestlineState.Active => ActiveColor,
                        QuestlineState.Failed => FailedColor,
                        _ => LockedColor
                    };
                    DrawWire(swimRects[s], rewardRect, wireCol);
                }

                float mergeMidX = (swimX + SwimlaneWidth + rewardX) * 0.5f;
                DrawOrBadge(mergeMidX, rewardRect.y + rewardRect.height * 0.5f, unlocked ? CompletedColor : MutedText);
                DrawRewardCard(rewardRect, snap.FinalRewardStep);
            }

            Widgets.EndScrollView();
        }

        private void DrawCompactPreludeCard(Rect box, QuestlineStepSnapshot step, int index)
        {
            Color stateCol = ColorForStepState(step.State);
            bool selected = selectedKind == DetailNodeKind.Prelude && selectedStepIndex == index;
            Color fill = step.State switch
            {
                QuestlineStepState.Active => ActiveCardFill,
                QuestlineStepState.Completed => CompletedCardFill,
                _ => CardFill
            };
            Color border = selected ? SelectedBorder : stateCol;
            int borderW = (selected || step.State == QuestlineStepState.Active) ? 2 : 1;

            Widgets.DrawBoxSolidWithOutline(box.ToGame(), fill.ToGame(), border.ToGame(), borderW);
            Widgets.DrawBoxSolid(new Rect(box.x, box.y, 4f, box.height).ToGame(), stateCol.ToGame());

            float tx = box.x + 10f;
            float tw = box.width - 16f;

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = SubtleText.ToGame();
            Widgets.Label(new Rect(tx, box.y + 6f, 54f, 16f).ToGame(), "HD_Questline_StepNumber".Translate(index + 1));

            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(box.xMax - 82f, box.y + 6f, 74f, 16f).ToGame(), StepGlyph(step.State) + GameComponent_Questlines.StepStateLabel(step.State));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(tx, box.y + 26f, tw, 22f).ToGame(), step.Label.Truncate(tw));

            Text.Font = GameFont.Tiny;
            GUI.color = (step.State == QuestlineStepState.Active ? stateCol : MutedText).ToGame();
            Widgets.Label(new Rect(tx, box.y + 49f, tw, 16f).ToGame(), step.StatusNote.Truncate(tw));
            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()))
            {
                selectedKind = DetailNodeKind.Prelude;
                selectedSubLineIndex = -1;
                selectedStepIndex = index;
                detailStepBodyScroll = Vector2.Zero;
            }
        }

        private void DrawSubLineSwimlane(Rect lane, QuestlineSubLineSnapshot sub, int subIndex)
        {
            Color laneCol = sub.IsSuperseded ? SubtleText : ColorForState(sub.State);
            Widgets.DrawBoxSolidWithOutline(lane.ToGame(), CardFill.ToGame(), laneCol.ToGame(), sub.State == QuestlineState.Active ? 2 : 1);

            // Top swimlane header bar (24px)
            Rect headerRect = new Rect(lane.x + 1f, lane.y + 1f, lane.width - 2f, 23f);
            Color tint = new Color(
                CardFill.r * 0.78f + laneCol.r * 0.22f,
                CardFill.g * 0.78f + laneCol.g * 0.22f,
                CardFill.b * 0.78f + laneCol.b * 0.22f,
                1f);
            Widgets.DrawBoxSolid(headerRect.ToGame(), tint.ToGame());

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            GUI.color = Color.white.ToGame();
            string leftLbl = $"{sub.Label}  ·  {GameComponent_Questlines.StateLabel(sub.State)} ({sub.CompletedStepCount}/{sub.TotalStepCount})";
            Widgets.Label(new Rect(lane.x + 10f, lane.y + 1f, 380f, 23f).ToGame(), leftLbl.Truncate(380f));

            Text.Anchor = UnityEngine.TextAnchor.MiddleRight;
            string entryTxt;
            Color entryCol;
            if (sub.IsSuperseded)
            {
                entryTxt = "HD_Questline_HC_Superseded".Translate().ToString();
                entryCol = SubtleText;
            }
            else if (!sub.EntryRequirement.NullOrEmpty())
            {
                entryTxt = (sub.EntryMet ? "[✓] " : "[ ] ") + sub.EntryRequirement;
                entryCol = sub.EntryMet ? CompletedColor : MutedText;
            }
            else
            {
                entryTxt = string.Empty;
                entryCol = MutedText;
            }

            GUI.color = entryCol.ToGame();
            Widgets.Label(new Rect(lane.xMax - 450f, lane.y + 1f, 440f, 23f).ToGame(), entryTxt.Truncate(440f));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();

            // Compact step cards inside swimlane
            int count = sub.Steps.Count;
            if (count == 0) return;

            float cardW;
            float cardGap;
            if (count <= 3)
            {
                cardW = 220f;
                cardGap = 40f;
            }
            else if (count == 4)
            {
                cardW = 180f;
                cardGap = 28f;
            }
            else
            {
                cardW = 148f;
                cardGap = 22f;
            }

            float cardH = 64f;
            float totalCardsW = count * cardW + Math.Max(0, count - 1) * cardGap;
            float startX = lane.x + MathF.Floor((lane.width - totalCardsW) * 0.5f);
            float cardY = lane.y + 31f;

            // Horizontal wires between step cards
            for (int i = 0; i < count - 1; i++)
            {
                Rect fromBox = new Rect(startX + i * (cardW + cardGap), cardY, cardW, cardH);
                Rect toBox = new Rect(fromBox.x + cardW + cardGap, cardY, cardW, cardH);
                DrawWire(fromBox, toBox, WireColorForStep(sub.Steps[i].State));
            }

            // Step cards
            for (int i = 0; i < count; i++)
            {
                Rect cardBox = new Rect(startX + i * (cardW + cardGap), cardY, cardW, cardH);
                DrawCompactStepCard(cardBox, sub.Steps[i], subIndex, i);
            }
        }

        private void DrawCompactStepCard(Rect box, QuestlineStepSnapshot step, int subIndex, int stepIndex)
        {
            Color stateCol = ColorForStepState(step.State);
            bool selected = selectedKind == DetailNodeKind.SubLineStep
                && selectedSubLineIndex == subIndex
                && selectedStepIndex == stepIndex;
            Color fill = step.State switch
            {
                QuestlineStepState.Active => ActiveCardFill,
                QuestlineStepState.Completed => CompletedCardFill,
                _ => NodeFill
            };
            Color border = selected ? SelectedBorder : stateCol;
            int borderW = (selected || step.State == QuestlineStepState.Active) ? 2 : 1;

            Widgets.DrawBoxSolidWithOutline(box.ToGame(), fill.ToGame(), border.ToGame(), borderW);
            Widgets.DrawBoxSolid(new Rect(box.x, box.y, 4f, box.height).ToGame(), stateCol.ToGame());

            float tx = box.x + 9f;
            float tw = box.width - 14f;

            // Line 1: step index + state glyph/label
            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = SubtleText.ToGame();
            Widgets.Label(new Rect(tx, box.y + 5f, 52f, 16f).ToGame(), "HD_Questline_StepNumber".Translate(stepIndex + 1));

            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(
                new Rect(box.xMax - 82f, box.y + 5f, 76f, 16f).ToGame(),
                StepGlyph(step.State) + GameComponent_Questlines.StepStateLabel(step.State));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            // Line 2: Step title
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(tx, box.y + 23f, tw, 20f).ToGame(), step.Label.Truncate(tw));

            // Line 3: Status note
            if (!step.StatusNote.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                GUI.color = stateCol.ToGame();
                Widgets.Label(new Rect(tx, box.y + 44f, tw, 16f).ToGame(), step.StatusNote.Truncate(tw));
            }

            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()))
            {
                selectedKind = DetailNodeKind.SubLineStep;
                selectedSubLineIndex = subIndex;
                selectedStepIndex = stepIndex;
                detailStepBodyScroll = Vector2.Zero;
            }
        }

        private void DrawRewardCard(Rect box, QuestlineStepSnapshot reward)
        {
            bool unlocked = reward.State == QuestlineStepState.Completed;
            bool selected = selectedKind == DetailNodeKind.FinalReward;
            Color stateCol = unlocked ? CompletedColor : ColorForStepState(reward.State);
            Color fill = unlocked ? CompletedCardFill : CardFill;
            Color border = (selected || unlocked) ? SelectedBorder : stateCol;
            int borderW = (selected || unlocked) ? 2 : 1;

            Widgets.DrawBoxSolidWithOutline(box.ToGame(), fill.ToGame(), border.ToGame(), borderW);

            // Top gold/green header strip
            Rect hdr = new Rect(box.x + 1f, box.y + 1f, box.width - 2f, 28f);
            Color hdrAccent = unlocked ? CompletedColor : SelectedBorder;
            Color hdrTint = new Color(
                fill.r * 0.68f + hdrAccent.r * 0.32f,
                fill.g * 0.68f + hdrAccent.g * 0.32f,
                fill.b * 0.68f + hdrAccent.b * 0.32f,
                1f);
            Widgets.DrawBoxSolid(hdr.ToGame(), hdrTint.ToGame());

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = (unlocked ? CompletedColor : SelectedBorder).ToGame();
            Widgets.Label(hdr.ToGame(), "HD_Questline_FinalRewardHeader".Translate());
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            float tx = box.x + 12f;
            float tw = box.width - 24f;

            // Title (up to 2 lines)
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(tx, box.y + 38f, tw, 42f).ToGame(), FitTextToBox(reward.Label, tw, 42f));

            // State badge
            Text.Font = GameFont.Tiny;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(tx, box.y + 82f, tw, 18f).ToGame(), StepGlyph(reward.State) + GameComponent_Questlines.StepStateLabel(reward.State));

            // Description preview
            if (!reward.Description.NullOrEmpty())
            {
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(tx, box.y + 102f, tw, 44f).ToGame(), FitTextToBox(reward.Description, tw, 44f));
            }

            // Bottom status note
            if (!reward.StatusNote.NullOrEmpty())
            {
                GUI.color = stateCol.ToGame();
                Widgets.Label(new Rect(tx, box.yMax - 24f, tw, 18f).ToGame(), reward.StatusNote.Truncate(tw));
            }

            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()))
            {
                selectedKind = DetailNodeKind.FinalReward;
                selectedSubLineIndex = -1;
                selectedStepIndex = -1;
                detailStepBodyScroll = Vector2.Zero;
            }
        }

        // ---- Linear Step Flowchart (Generic Questlines) -------------------------------------------------------

        private void DrawLinearStepFlow(Rect flowOut, QuestlineProgressSnapshot snap)
        {
            int stepCount = snap.Steps.Count;
            bool hasReward = snap.FinalRewardStep != null;
            int totalCards = stepCount + (hasReward ? 1 : 0);

            if (totalCards == 0)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
                GUI.color = MutedText.ToGame();
                Widgets.Label(flowOut.ToGame(), "HD_Questline_NoSteps".Translate());
                Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
                GUI.color = Color.white.ToGame();
                return;
            }

            float contentW = StepPadX * 2f + totalCards * StepCardWidth + Math.Max(0, totalCards - 1) * StepGap;
            bool needsScrollX = contentW > flowOut.width - 4f;
            float viewW = MathF.Max(flowOut.width - 4f, contentW);
            float viewH = flowOut.height - (needsScrollX ? 18f : 4f);
            float offsetX = contentW < viewW ? MathF.Floor((viewW - contentW) * 0.5f) : 0f;
            float startY = MathF.Max(6f, MathF.Floor((viewH - StepCardHeight) * 0.5f));

            Rect viewRect = new Rect(0f, 0f, viewW, viewH);
            UnityEngine.Vector2 scroll = detailStepsScroll.ToGame();
            Widgets.BeginScrollView(flowOut.ToGame(), ref scroll, viewRect.ToGame());
            detailStepsScroll = scroll.ToNative();

            for (int i = 0; i < totalCards - 1; i++)
            {
                float x1 = offsetX + StepPadX + i * (StepCardWidth + StepGap);
                float x2 = x1 + StepCardWidth + StepGap;
                Rect fromBox = new Rect(x1, startY, StepCardWidth, StepCardHeight);
                Rect toBox = new Rect(x2, startY, StepCardWidth, StepCardHeight);
                QuestlineStepState srcState = i < stepCount ? snap.Steps[i].State : snap.FinalRewardStep.State;
                DrawWire(fromBox, toBox, WireColorForStep(srcState));
            }

            for (int i = 0; i < stepCount; i++)
            {
                float sx = offsetX + StepPadX + i * (StepCardWidth + StepGap);
                DrawFlowStepCard(new Rect(sx, startY, StepCardWidth, StepCardHeight), snap.Steps[i], i);
            }

            if (hasReward)
            {
                float rx = offsetX + StepPadX + stepCount * (StepCardWidth + StepGap);
                DrawRewardCard(new Rect(rx, startY + 33f, RewardWidth, RewardHeight), snap.FinalRewardStep);
            }

            Widgets.EndScrollView();
        }

        private void DrawFlowStepCard(Rect box, QuestlineStepSnapshot step, int index)
        {
            Color stateCol = ColorForStepState(step.State);
            bool selected = selectedKind == DetailNodeKind.LinearStep && selectedStepIndex == index;
            Color fill = step.State switch
            {
                QuestlineStepState.Active => ActiveCardFill,
                QuestlineStepState.Completed => CompletedCardFill,
                _ => CardFill
            };
            Color border = selected ? SelectedBorder : stateCol;
            int borderW = (selected || step.State == QuestlineStepState.Active) ? 2 : 1;

            Widgets.DrawBoxSolidWithOutline(box.ToGame(), fill.ToGame(), border.ToGame(), borderW);

            Rect headerRect = new Rect(box.x + 1f, box.y + 1f, box.width - 2f, 28f);
            Color headerTint = new Color(
                fill.r * 0.72f + stateCol.r * 0.28f,
                fill.g * 0.72f + stateCol.g * 0.28f,
                fill.b * 0.72f + stateCol.b * 0.28f,
                1f);
            Widgets.DrawBoxSolid(headerRect.ToGame(), headerTint.ToGame());

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(box.x + 10f, box.y + 1f, 84f, 28f).ToGame(), "HD_Questline_StepNumber".Translate(index + 1));

            Text.Anchor = UnityEngine.TextAnchor.MiddleRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(
                new Rect(box.xMax - 110f, box.y + 1f, 100f, 28f).ToGame(),
                StepGlyph(step.State) + GameComponent_Questlines.StepStateLabel(step.State));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            float tx = box.x + 12f;
            float tw = box.width - 24f;
            float cy = box.y + 38f;

            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            float titleH = MathF.Min(44f, Text.CalcHeight(step.Label, tw));
            Widgets.Label(new Rect(tx, cy, tw, titleH).ToGame(), step.Label);
            cy += 46f;

            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            if (!step.Description.NullOrEmpty())
            {
                Widgets.Label(new Rect(tx, cy, tw, 86f).ToGame(), FitTextToBox(step.Description, tw, 86f));
            }
            cy += 92f;

            if (!step.StatusNote.NullOrEmpty())
            {
                GUI.color = stateCol.ToGame();
                Widgets.Label(new Rect(tx, cy, tw, 20f).ToGame(), step.StatusNote.Truncate(tw));
            }

            GUI.color = Color.white.ToGame();

            bool clickedOpen = false;
            if (step.LinkedQuest != null)
            {
                Rect btnRect = new Rect(tx, box.yMax - 36f, tw, 26f);
                if (Widgets.ButtonText(btnRect.ToGame(), "HD_Questline_OpenQuestShort".Translate()))
                {
                    clickedOpen = true;
                    OpenQuestInVanillaTab(step.LinkedQuest);
                }
            }

            if (!clickedOpen && Widgets.ButtonInvisible(box.ToGame()))
            {
                selectedKind = DetailNodeKind.LinearStep;
                selectedSubLineIndex = -1;
                selectedStepIndex = index;
                detailStepBodyScroll = Vector2.Zero;
            }
        }

        // ---- Band 3: Selected Node Detail Bar -----------------------------------------------------------------

        private void DrawSelectedNodeDetail(Rect rect, QuestlineProgressSnapshot snap)
        {
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), CardFill.ToGame(), DividerColor.ToGame(), 1);

            if (!TryResolveSelectedNode(snap, out QuestlineStepSnapshot step, out string contextLabel, out QuestlineSubLineSnapshot parentSub))
            {
                Text.Font = GameFont.Tiny;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(rect.x + 14f, rect.y + 12f, rect.width - 28f, 20f).ToGame(), "HD_Questline_NoSteps".Translate());
                GUI.color = Color.white.ToGame();
                return;
            }

            Color stateCol = selectedKind == DetailNodeKind.FinalReward && step.State == QuestlineStepState.Completed
                ? CompletedColor
                : ColorForStepState(step.State);

            float x = rect.x + 14f;
            float w = rect.width - 28f;
            float y = rect.y + 10f;

            // Context header
            Text.Font = GameFont.Tiny;
            GUI.color = SelectedBorder.ToGame();
            Widgets.Label(new Rect(x, y, MathF.Max(180f, w - 320f), 18f).ToGame(), contextLabel);
            y += 20f;

            // Optional right-side Open Quest button
            float btnAreaW = 0f;
            if (step.LinkedQuest != null)
            {
                float btnW = MathF.Min(300f, MathF.Max(180f, w * 0.28f));
                Rect btnRect = new Rect(rect.xMax - 14f - btnW, rect.y + 12f, btnW, 30f);
                Text.Font = GameFont.Tiny;
                GUI.color = Color.white.ToGame();
                string btnLabel = "HD_Questline_OpenQuest".Translate(step.LinkedQuest.name.Truncate(btnW - 96f));
                if (Widgets.ButtonText(btnRect.ToGame(), btnLabel))
                {
                    OpenQuestInVanillaTab(step.LinkedQuest);
                    return;
                }
                btnAreaW = btnW + 16f;
            }

            // Title & status badge
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            float titleW = Text.CalcSize(step.Label).x;
            float maxTitleW = MathF.Max(120f, w - btnAreaW - 120f);
            float drawTitleW = MathF.Min(titleW + 4f, maxTitleW);
            Widgets.Label(new Rect(x, y, drawTitleW, 24f).ToGame(), step.Label.Truncate(maxTitleW));

            Text.Font = GameFont.Tiny;
            GUI.color = stateCol.ToGame();
            Widgets.Label(
                new Rect(x + drawTitleW + 10f, y + 3f, 100f, 18f).ToGame(),
                StepGlyph(step.State) + GameComponent_Questlines.StepStateLabel(step.State));
            y += 26f;

            // Full wrapped description + status note + sub-line entry condition
            float bodyH = MathF.Max(24f, rect.yMax - 10f - y);
            Rect bodyOut = new Rect(x, y, w, bodyH);
            Text.Font = GameFont.Small;
            float descH = step.Description.NullOrEmpty() ? 0f : Text.CalcHeight(step.Description, w - 16f);
            float noteH = step.StatusNote.NullOrEmpty() ? 0f : 22f;
            float entryH = (parentSub != null && !parentSub.EntryRequirement.NullOrEmpty()) ? 20f : 0f;
            float viewH = MathF.Max(bodyH, descH + noteH + entryH + 8f);
            Rect bodyView = new Rect(0f, 0f, w - (viewH > bodyH ? 16f : 2f), viewH);

            UnityEngine.Vector2 sScroll = detailStepBodyScroll.ToGame();
            Widgets.BeginScrollView(bodyOut.ToGame(), ref sScroll, bodyView.ToGame());
            detailStepBodyScroll = sScroll.ToNative();

            float sy = 0f;
            if (!step.Description.NullOrEmpty())
            {
                GUI.color = Color.white.ToGame();
                float h = Text.CalcHeight(step.Description, bodyView.width);
                Widgets.Label(new Rect(0f, sy, bodyView.width, h).ToGame(), step.Description);
                sy += h + 6f;
            }

            if (!step.StatusNote.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                GUI.color = stateCol.ToGame();
                Widgets.Label(new Rect(0f, sy, bodyView.width, 20f).ToGame(), step.StatusNote);
                sy += 20f;
            }

            if (parentSub != null && !parentSub.EntryRequirement.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                GUI.color = (parentSub.EntryMet ? CompletedColor : MutedText).ToGame();
                string entryLine = "HD_Questline_EntryConditionLabel".Translate(parentSub.EntryRequirement);
                Widgets.Label(new Rect(0f, sy, bodyView.width, 20f).ToGame(), entryLine);
            }

            Widgets.EndScrollView();
            GUI.color = Color.white.ToGame();
        }

        private void EnsureValidDetailSelection(QuestlineProgressSnapshot snap)
        {
            if (snap == null) return;
            if (selectedKind == DetailNodeKind.Prelude
                && snap.PreludeSteps != null
                && selectedStepIndex >= 0
                && selectedStepIndex < snap.PreludeSteps.Count)
            {
                return;
            }

            if (selectedKind == DetailNodeKind.SubLineStep
                && snap.SubLines != null
                && selectedSubLineIndex >= 0
                && selectedSubLineIndex < snap.SubLines.Count
                && selectedStepIndex >= 0
                && selectedStepIndex < snap.SubLines[selectedSubLineIndex].Steps.Count)
            {
                return;
            }

            if (selectedKind == DetailNodeKind.LinearStep
                && snap.Steps != null
                && selectedStepIndex >= 0
                && selectedStepIndex < snap.Steps.Count)
            {
                return;
            }

            if (selectedKind == DetailNodeKind.FinalReward && snap.FinalRewardStep != null)
            {
                return;
            }

            EnsureDefaultDetailSelection(snap);
        }

        private void EnsureDefaultDetailSelection(QuestlineProgressSnapshot snap)
        {
            if (snap == null)
            {
                selectedKind = DetailNodeKind.None;
                selectedSubLineIndex = -1;
                selectedStepIndex = -1;
                return;
            }

            if (snap.HasSubLines)
            {
                // 1. Active step in any active sub-line
                for (int s = 0; s < snap.SubLines.Count; s++)
                {
                    QuestlineSubLineSnapshot sub = snap.SubLines[s];
                    if (sub.State != QuestlineState.Active) continue;
                    for (int i = 0; i < sub.Steps.Count; i++)
                    {
                        if (sub.Steps[i].State == QuestlineStepState.Active)
                        {
                            selectedKind = DetailNodeKind.SubLineStep;
                            selectedSubLineIndex = s;
                            selectedStepIndex = i;
                            return;
                        }
                    }
                }

                // 2. Active step in prelude
                for (int i = 0; i < snap.PreludeSteps.Count; i++)
                {
                    if (snap.PreludeSteps[i].State == QuestlineStepState.Active)
                    {
                        selectedKind = DetailNodeKind.Prelude;
                        selectedSubLineIndex = -1;
                        selectedStepIndex = i;
                        return;
                    }
                }

                // 3. Completed final reward
                if (snap.FinalRewardStep?.State == QuestlineStepState.Completed)
                {
                    selectedKind = DetailNodeKind.FinalReward;
                    selectedSubLineIndex = -1;
                    selectedStepIndex = -1;
                    return;
                }

                // 4. First prelude step
                if (snap.PreludeSteps.Count > 0)
                {
                    selectedKind = DetailNodeKind.Prelude;
                    selectedSubLineIndex = -1;
                    selectedStepIndex = 0;
                    return;
                }

                if (snap.SubLines[0].Steps.Count > 0)
                {
                    selectedKind = DetailNodeKind.SubLineStep;
                    selectedSubLineIndex = 0;
                    selectedStepIndex = 0;
                    return;
                }
            }

            if (snap.Steps != null && snap.Steps.Count > 0)
            {
                selectedKind = DetailNodeKind.LinearStep;
                selectedSubLineIndex = -1;
                selectedStepIndex = DefaultLinearStepIndex(snap.Steps);
                return;
            }

            if (snap.FinalRewardStep != null)
            {
                selectedKind = DetailNodeKind.FinalReward;
                selectedSubLineIndex = -1;
                selectedStepIndex = -1;
                return;
            }

            selectedKind = DetailNodeKind.None;
            selectedSubLineIndex = -1;
            selectedStepIndex = -1;
        }

        private bool TryResolveSelectedNode(
            QuestlineProgressSnapshot snap,
            out QuestlineStepSnapshot step,
            out string contextLabel,
            out QuestlineSubLineSnapshot parentSub)
        {
            step = null;
            contextLabel = string.Empty;
            parentSub = null;

            if (selectedKind == DetailNodeKind.Prelude
                && snap.PreludeSteps != null
                && selectedStepIndex >= 0
                && selectedStepIndex < snap.PreludeSteps.Count)
            {
                step = snap.PreludeSteps[selectedStepIndex];
                contextLabel = "HD_Questline_DetailContext_Prelude".Translate(selectedStepIndex + 1).ToString();
                return true;
            }

            if (selectedKind == DetailNodeKind.SubLineStep
                && snap.SubLines != null
                && selectedSubLineIndex >= 0
                && selectedSubLineIndex < snap.SubLines.Count)
            {
                parentSub = snap.SubLines[selectedSubLineIndex];
                if (selectedStepIndex >= 0 && selectedStepIndex < parentSub.Steps.Count)
                {
                    step = parentSub.Steps[selectedStepIndex];
                    contextLabel = "HD_Questline_DetailContext_SubLine".Translate(parentSub.Label, selectedStepIndex + 1).ToString();
                    return true;
                }
            }

            if (selectedKind == DetailNodeKind.LinearStep
                && snap.Steps != null
                && selectedStepIndex >= 0
                && selectedStepIndex < snap.Steps.Count)
            {
                step = snap.Steps[selectedStepIndex];
                contextLabel = "HD_Questline_Section_StepDetail".Translate().ToString();
                return true;
            }

            if (selectedKind == DetailNodeKind.FinalReward && snap.FinalRewardStep != null)
            {
                step = snap.FinalRewardStep;
                contextLabel = "HD_Questline_FinalRewardHeader".Translate().ToString();
                return true;
            }

            return false;
        }

        // ---- Shared Drawing Helpers ---------------------------------------------------------------------------

        private static void DrawWire(Rect from, Rect to, Color color)
        {
            UnityEngine.Color gc = color.ToGame();
            float y1 = from.y + from.height * 0.5f;
            float y2 = to.y + to.height * 0.5f;
            float mid = (from.xMax + to.x) * 0.5f;

            Widgets.DrawBoxSolid(new Rect(from.xMax, y1 - 1f, MathF.Max(1f, mid - from.xMax + 1f), 2f).ToGame(), gc);
            Widgets.DrawBoxSolid(new Rect(mid - 1f, MathF.Min(y1, y2) - 1f, 2f, MathF.Abs(y2 - y1) + 2f).ToGame(), gc);
            Widgets.DrawBoxSolid(new Rect(mid, y2 - 1f, MathF.Max(1f, to.x - mid - 6f), 2f).ToGame(), gc);

            for (int i = 0; i < 6; i++)
            {
                Widgets.DrawBoxSolid(new Rect(to.x - 6f + i, y2 - 5f + i * 5f / 6f, 1f, 10f - i * 10f / 6f).ToGame(), gc);
            }
        }

        private static void DrawVerticalWire(Rect from, Rect to, Color color)
        {
            UnityEngine.Color gc = color.ToGame();
            float cx = from.x + from.width * 0.5f;
            float y1 = from.yMax;
            float y2 = to.y;
            Widgets.DrawBoxSolid(new Rect(cx - 1f, y1, 2f, MathF.Max(1f, y2 - y1 - 5f)).ToGame(), gc);

            for (int i = 0; i < 5; i++)
            {
                float halfW = 5f - i;
                Widgets.DrawBoxSolid(new Rect(cx - halfW, y2 - 5f + i, halfW * 2f, 1f).ToGame(), gc);
            }
        }

        private static void DrawOrBadge(float centerX, float centerY, Color borderCol)
        {
            Rect badge = new Rect(centerX - 18f, centerY - 9f, 36f, 18f);
            Widgets.DrawBoxSolidWithOutline(badge.ToGame(), CardFill.ToGame(), borderCol.ToGame(), 1);
            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = borderCol.ToGame();
            Widgets.Label(badge.ToGame(), "HD_Questline_OrBadge".Translate());
            GUI.color = Color.white.ToGame();
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
        }

        private static void DrawProgressBar(Rect rect, float ratio, Color fillCol)
        {
            float clamped = Math.Clamp(ratio, 0f, 1f);
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), TrackFill.ToGame(), DividerColor.ToGame(), 1);
            if (clamped > 0f && rect.width > 2f && rect.height > 2f)
            {
                float fillW = MathF.Max(2f, (rect.width - 2f) * clamped);
                Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, fillW, rect.height - 2f).ToGame(), fillCol.ToGame());
            }
        }

        private static string FitTextToBox(string text, float width, float maxHeight)
        {
            if (text.NullOrEmpty() || Text.CalcHeight(text, width) <= maxHeight)
            {
                return text;
            }

            const string ellipsis = "...";
            int lo = 0;
            int hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                string candidate = text.Substring(0, mid).TrimEnd() + ellipsis;
                if (Text.CalcHeight(candidate, width) <= maxHeight)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return lo > 0 ? text.Substring(0, lo).TrimEnd() + ellipsis : ellipsis;
        }

        private static float EstimateConditionsHeight(List<QuestlineConditionStatus> conditions, float width)
        {
            if (conditions == null || conditions.Count == 0)
            {
                return 22f;
            }

            float h = 0f;
            Text.Font = GameFont.Tiny;
            for (int i = 0; i < conditions.Count; i++)
            {
                h += Text.CalcHeight("[ ] " + conditions[i].Label, width) + 2f;
            }

            return h + 4f;
        }

        private static void CountLinearSteps(QuestlineProgressSnapshot snap, out int completed, out int active, out int remaining)
        {
            completed = 0;
            active = 0;
            remaining = 0;
            if (snap?.Steps == null)
            {
                return;
            }

            for (int i = 0; i < snap.Steps.Count; i++)
            {
                switch (snap.Steps[i].State)
                {
                    case QuestlineStepState.Completed:
                        completed++;
                        break;
                    case QuestlineStepState.Active:
                        active++;
                        break;
                    default:
                        remaining++;
                        break;
                }
            }
        }

        private static int DefaultLinearStepIndex(List<QuestlineStepSnapshot> steps)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == QuestlineStepState.Active) return i;
            }

            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == QuestlineStepState.Failed) return i;
            }

            for (int i = steps.Count - 1; i >= 0; i--)
            {
                if (steps[i].State == QuestlineStepState.Completed) return i;
            }

            return 0;
        }

        private void OpenQuestInVanillaTab(Quest quest)
        {
            if (quest == null) return;
            Find.MainTabsRoot?.SetCurrentTab(MainButtonDefOf.Quests);
            if (MainButtonDefOf.Quests?.TabWindow is MainTabWindow_Quests questsTab)
            {
                questsTab.Select(quest);
            }
            Close();
        }

        private static Rect OffsetRect(Rect r, float dx, float dy) => new Rect(r.x + dx, r.y + dy, r.width, r.height);

        private static Rect LerpRect(Rect a, Rect b, float t) => new Rect(
            a.x + (b.x - a.x) * t,
            a.y + (b.y - a.y) * t,
            a.width + (b.width - a.width) * t,
            a.height + (b.height - a.height) * t);

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Math.Clamp(t, 0f, 1f);
            return 1f - inv * inv * inv;
        }

        private static Color ColorForState(QuestlineState state) => state switch
        {
            QuestlineState.Available => AvailableColor,
            QuestlineState.Active => ActiveColor,
            QuestlineState.Completed => CompletedColor,
            QuestlineState.Failed => FailedColor,
            _ => LockedColor
        };

        private static Color ColorForStepState(QuestlineStepState state) => state switch
        {
            QuestlineStepState.Pending => AvailableColor,
            QuestlineStepState.Active => ActiveColor,
            QuestlineStepState.Completed => CompletedColor,
            QuestlineStepState.Failed => FailedColor,
            _ => LockedColor
        };

        private static Color WireColorForStep(QuestlineStepState state) => state switch
        {
            QuestlineStepState.Completed => CompletedColor,
            QuestlineStepState.Active => ActiveColor,
            QuestlineStepState.Failed => FailedColor,
            _ => LockedColor
        };

        private static string StepGlyph(QuestlineStepState state) => state switch
        {
            QuestlineStepState.Completed => "✓ ",
            QuestlineStepState.Active => "▶ ",
            QuestlineStepState.Pending => "○ ",
            QuestlineStepState.Failed => "✕ ",
            _ => "· "
        };
    }
}
