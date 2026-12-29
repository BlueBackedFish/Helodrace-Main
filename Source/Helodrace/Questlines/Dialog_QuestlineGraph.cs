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
        private const float NodeHeight = 118f;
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
        private const float StepCardWidthMin = 180f;
        private const float StepGapMin = 26f;
        private const float StepPadX = 24f;
        private const float StepLinkDrop = 12f;
        private const float StepLinkHeight = 24f;

        // Zoom transition timing (seconds, Waylith realtime clock)
        private const double ZoomDuration = 0.18d;
        private const float MinOverviewZoom = 0.50f;
        private const float MaxOverviewZoom = 1.60f;
        private const float ZoomStep = 0.12f;

        // State colours of labels and node strips; surfaces and wires come from GraphUi.
        private static readonly Color MutedText = GraphUi.MutedText;
        private static readonly Color SubtleText = new(0.52f, 0.55f, 0.60f, 1f);
        private static readonly Color LockedColor = new(0.55f, 0.6f, 0.64f, 1f);
        private static readonly Color AvailableColor = new(0.45f, 0.72f, 0.88f, 1f);
        private static readonly Color ActiveColor = GraphUi.ActiveWire;
        private static readonly Color CompletedColor = new(0.3f, 0.8f, 0.6f, 1f);
        private static readonly Color FailedColor = new(0.88f, 0.36f, 0.32f, 1f);
        private static readonly Color RewardColor = GraphUi.MarkedBorder;
        private static readonly Color DialogueFill = new(0.15f, 0.14f, 0.12f, 1f);
        private static readonly Color BriefFill = new(0.12f, 0.14f, 0.17f, 1f);
        private string briefStep;
        private float briefHeight;
        private Vector2 detailBriefScroll;

        private sealed class NodeLayout
        {
            public QuestlineDef Def;
            public int Column;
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
        private Vector2 overviewPan;
        private float overviewZoom = 1f;
        private bool overviewInitialized;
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
        private bool scrollToSelected = true;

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
            new Vector2(Math.Min(1640f, UI.screenWidth - 32f), Math.Min(940f, UI.screenHeight - 32f)).ToGame();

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
                        Column = col,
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

        private void SwitchExpandedQuestline(QuestlineDef nextDef, string stepId = null)
        {
            if (nextDef == null || !layoutByDef.TryGetValue(nextDef, out NodeLayout layout)) return;
            expandedDef = nextDef;
            animatingDef = null;
            zoomAnimStart = -1d;
            ResetDetailState();
            if (stepId != null)
            {
                SelectStep(layout.Snapshot, stepId);
            }
        }

        private void SelectStep(QuestlineProgressSnapshot snap, string stepId)
        {
            bool Select(DetailNodeKind kind, List<QuestlineStepSnapshot> steps, int subLine = -1)
            {
                int index = steps.FindIndex(s => s.Id == stepId);
                if (index < 0) return false;
                selectedKind = kind;
                selectedSubLineIndex = subLine;
                selectedStepIndex = index;
                return true;
            }

            if (snap == null || Select(DetailNodeKind.LinearStep, snap.Steps) || Select(DetailNodeKind.Prelude, snap.PreludeSteps)) return;
            for (int i = 0; i < snap.SubLines.Count && !Select(DetailNodeKind.SubLineStep, snap.SubLines[i].Steps, i); i++) { }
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
            scrollToSelected = true;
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
                        Widgets.DrawMenuSection(animRect.ToGame());
                        GraphUi.Outline(animRect, GraphUi.SelectedBorder, 2);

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
            Widgets.Label(new Rect(rect.x, rect.y, rect.width - 660f, 32f).ToGame(), "HD_Questline_WindowTitle".Translate());

            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(rect.x, rect.y + 32f, rect.width - 660f, 22f).ToGame(), "HD_Questline_WindowSubtitle".Translate());
            GUI.color = Color.white.ToGame();

            // Zoom controls to the left of the legend
            float zx = rect.xMax - 650f;
            float zy = rect.y + 12f;
            Text.Font = GameFont.Tiny;
            if (Widgets.ButtonText(new Rect(zx, zy, 26f, 26f).ToGame(), "-"))
            {
                SetOverviewZoom(overviewZoom - ZoomStep, lastOverviewRect);
            }
            if (Widgets.ButtonText(new Rect(zx + 30f, zy, 54f, 26f).ToGame(), $"{MathF.Round(overviewZoom * 100f):0}%"))
            {
                SetOverviewZoom(1f, lastOverviewRect);
            }
            if (Widgets.ButtonText(new Rect(zx + 88f, zy, 26f, 26f).ToGame(), "+"))
            {
                SetOverviewZoom(overviewZoom + ZoomStep, lastOverviewRect);
            }
            if (Widgets.ButtonText(new Rect(zx + 118f, zy, 88f, 26f).ToGame(), "HD_Questline_ZoomReset".Translate()))
            {
                ResetOverviewCamera(lastOverviewRect);
            }

            DrawLegend(new Rect(rect.xMax - 430f, rect.y + 12f, 400f, 28f));
        }

        private void ResetOverviewCamera(Rect outRect)
        {
            overviewZoom = 1f;
            float ox = canvasSize.X < outRect.width ? MathF.Floor((outRect.width - canvasSize.X) * 0.5f) : 24f;
            float oy = canvasSize.Y < outRect.height ? MathF.Floor((outRect.height - canvasSize.Y) * 0.5f) : 24f;
            overviewPan = new Vector2(ox, oy);
            overviewInitialized = true;
        }

        private void SetOverviewZoom(float nextZoom, Rect outRect, Vector2? screenPivot = null)
        {
            float clamped = Math.Clamp(nextZoom, MinOverviewZoom, MaxOverviewZoom);
            if (MathF.Abs(clamped - overviewZoom) < 0.001f)
            {
                return;
            }

            Vector2 localPivot = screenPivot.HasValue
                ? new Vector2(screenPivot.Value.X - outRect.x, screenPivot.Value.Y - outRect.y)
                : new Vector2(outRect.width * 0.5f, outRect.height * 0.5f);
            Vector2 canvasBefore = (localPivot - overviewPan) / overviewZoom;
            overviewZoom = clamped;
            overviewPan = localPivot - canvasBefore * overviewZoom;
        }

        private bool IsFogged(NodeLayout layout)
        {
            if (layout == null) return false;
            QuestlineState st = layout.Snapshot?.State ?? QuestlineState.Locked;
            if (st != QuestlineState.Locked) return false;

            // Frontier Program root is always visible as the starting anchor.
            if (layout.Def.IsFrontierProgram) return false;

            // Reveal locked questlines that are directly adjacent (1 hop) to any already-unlocked questline.
            if (layout.Def.prerequisites != null)
            {
                foreach (QuestlineDef pre in layout.Def.prerequisites)
                {
                    if (pre != null && layoutByDef.TryGetValue(pre, out NodeLayout src) && (src.Snapshot?.State ?? QuestlineState.Locked) != QuestlineState.Locked)
                    {
                        return false;
                    }
                }
            }

            if (layout.Def.requiredCompletedSteps != null)
            {
                foreach (QuestlineStepRequirement req in layout.Def.requiredCompletedSteps)
                {
                    if (req?.questline != null && layoutByDef.TryGetValue(req.questline, out NodeLayout src) && (src.Snapshot?.State ?? QuestlineState.Locked) != QuestlineState.Locked)
                    {
                        return false;
                    }
                }
            }

            for (int i = 0; i < layouts.Count; i++)
            {
                NodeLayout other = layouts[i];
                if ((other.Snapshot?.State ?? QuestlineState.Locked) == QuestlineState.Locked) continue;
                if (other.Def.stepLinks != null && other.Def.stepLinks.Any(l => l.questline == layout.Def))
                {
                    return false;
                }
            }

            return true;
        }

        private void DrawExpandedHeader(Rect rect, NodeLayout layout)
        {
            QuestlineDef def = layout.Def;
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;

            // Commands sit at the top right, left of the window's close button.
            float right = rect.xMax - 34f;
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Rect backBtn = new Rect(right - 172f, rect.y + 6f, 172f, 34f);
            if (Widgets.ButtonText(backBtn.ToGame(), "HD_Questline_BackToOverview".Translate()))
            {
                StartZoomOut();
                return;
            }

            right = backBtn.x - 8f;
            if (snap?.CanStartManually == true)
            {
                Rect startRect = new Rect(right - 140f, rect.y + 6f, 140f, 34f);
                if (Widgets.ButtonText(startRect.ToGame(), "HD_Questline_StartButton".Translate()))
                {
                    if (!GameComponent_Questlines.Current.TryStartQuestline(def, out string reason) && !reason.NullOrEmpty())
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }
                }
                right = startRect.x - 8f;
            }

            float titleW = MathF.Max(120f, right - rect.x - 8f);
            Text.Font = GameFont.Medium;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            Widgets.Label(new Rect(rect.x, rect.y, titleW, 32f).ToGame(), "HD_Questline_Breadcrumb".Translate(def.Title));

            Text.Font = GameFont.Tiny;
            GUI.color = ColorForState(state).ToGame();
            string statusLine = $"{GameComponent_Questlines.StateLabel(state)}  ·  {def.category}";
            if (!snap?.StatusSummary.NullOrEmpty() ?? false)
            {
                statusLine += $"  ·  {snap.StatusSummary}";
            }
            Widgets.Label(new Rect(rect.x, rect.y + 32f, titleW, 22f).ToGame(), statusLine.Truncate(titleW));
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

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            float x = rect.xMax;
            for (int i = states.Length - 1; i >= 0; i--)
            {
                string label = GameComponent_Questlines.StateLabel(states[i]);
                float w = Text.CalcSize(label).x + 4f;
                x -= w;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(x, rect.y, w, rect.height).ToGame(), label);
                x -= 14f;
                Widgets.DrawBoxSolid(new Rect(x, rect.y + rect.height * 0.5f - 4f, 8f, 8f).ToGame(), ColorForState(states[i]).ToGame());
                x -= 16f;
            }

            GUI.color = Color.white.ToGame();
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
        }

        // ---- View 1: Full-Window Overview DAG -----------------------------------------------------------------

        private void DrawOverviewPane(Rect outRect)
        {
            Widgets.DrawMenuSection(outRect.ToGame());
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

            if (!overviewInitialized)
            {
                ResetOverviewCamera(outRect);
            }

            HandleOverviewPanAndZoom(outRect);

            lastOverviewOffset = overviewPan;
            overviewScroll = Vector2.Zero;

            UnityEngine.GUI.BeginGroup(outRect.ToGame());
            UnityEngine.Matrix4x4 prevMatrix = GUI.matrix;
            try
            {
                GUI.matrix = prevMatrix * UnityEngine.Matrix4x4.TRS(
                    new UnityEngine.Vector3(overviewPan.X, overviewPan.Y, 0f),
                    UnityEngine.Quaternion.identity,
                    new UnityEngine.Vector3(overviewZoom, overviewZoom, 1f));

                // Draw prerequisite wires between top-level questlines
                for (int i = 0; i < layouts.Count; i++)
                {
                    NodeLayout target = layouts[i];
                    List<QuestlineDef> prereqs = target.Def.prerequisites;
                    if (prereqs == null || prereqs.Count == 0) continue;

                    bool targetFog = IsFogged(target);
                    Rect targetBox = target.Box;
                    float mergeMidX = float.NaN;

                    for (int p = 0; p < prereqs.Count; p++)
                    {
                        if (prereqs[p] == null || !layoutByDef.TryGetValue(prereqs[p], out NodeLayout source))
                        {
                            continue;
                        }

                        Rect sourceBox = source.Box;
                        QuestlineState srcState = source.Snapshot?.State ?? QuestlineState.Locked;
                        Color wireCol = targetFog || IsFogged(source)
                            ? new Color(0.22f, 0.24f, 0.28f, 0.35f)
                            : WireColorForState(srcState);
                        DrawWire(sourceBox, targetBox, wireCol);
                        mergeMidX = (sourceBox.xMax + targetBox.x) * 0.5f;
                    }

                    if (!targetFog && target.Def.requireAnyPrerequisite && prereqs.Count > 1 && !float.IsNaN(mergeMidX))
                    {
                        DrawOrBadge(mergeMidX, targetBox.y + targetBox.height * 0.5f, MutedText);
                    }
                }

                // Broken wires for steps played in another questline
                for (int i = 0; i < layouts.Count; i++)
                {
                    bool srcFog = IsFogged(layouts[i]);
                    foreach (QuestlineDef linked in layouts[i].Def.stepLinks.Select(l => l.questline).Distinct())
                    {
                        if (linked != null && layoutByDef.TryGetValue(linked, out NodeLayout other))
                        {
                            if (srcFog || IsFogged(other))
                            {
                                DrawWire(layouts[i].Box, other.Box, new Color(0.22f, 0.24f, 0.28f, 0.30f));
                            }
                            else
                            {
                                DrawLinkWire(layouts[i].Box, other.Box);
                            }
                        }
                    }
                }

                // Draw questline cards (revealed or fogged by prerequisite reachability, no stage walls)
                for (int i = 0; i < layouts.Count; i++)
                {
                    if (IsFogged(layouts[i]))
                    {
                        DrawFoggedCard(layouts[i], outRect);
                    }
                    else
                    {
                        DrawOverviewCard(layouts[i], 0f, 0f, outRect);
                    }
                }
            }
            finally
            {
                GUI.matrix = prevMatrix;
                UnityEngine.GUI.EndGroup();
            }
        }

        private void HandleOverviewPanAndZoom(Rect outRect)
        {
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e == null) return;

            Vector2 mouse = e.mousePosition.ToNative();
            if (e.type == UnityEngine.EventType.ScrollWheel && outRect.Contains(mouse))
            {
                float step = e.delta.y > 0f ? -ZoomStep : ZoomStep;
                SetOverviewZoom(overviewZoom + step, outRect, mouse);
                e.Use();
                return;
            }

            if (e.type == UnityEngine.EventType.MouseDown && (e.button == 0 || e.button == 2) && outRect.Contains(mouse))
            {
                pressingOverview = true;
                dragDistance = 0f;
            }
            else if (e.type == UnityEngine.EventType.MouseDrag && pressingOverview)
            {
                Vector2 delta = e.delta.ToNative();
                dragDistance += delta.Length();
                overviewPan = new Vector2(overviewPan.X + delta.X, overviewPan.Y + delta.Y);
                e.Use();
            }
            else if (e.type == UnityEngine.EventType.MouseUp)
            {
                pressingOverview = false;
            }
        }

        private void DrawFoggedCard(NodeLayout layout, Rect outRect)
        {
            Rect box = layout.Box;
            // Soft local mist halo around each shrouded node instead of a rigid stage wall.
            Widgets.DrawBoxSolid(box.ToGame().ExpandedBy(16f), new Color(0.06f, 0.07f, 0.09f, 0.28f).ToGame());
            Widgets.DrawBoxSolid(box.ToGame().ExpandedBy(7f), new Color(0.06f, 0.07f, 0.09f, 0.42f).ToGame());
            Color fogFill = new Color(0.09f, 0.10f, 0.12f, 0.88f);
            Color fogBorder = new Color(0.28f, 0.30f, 0.35f, 0.55f);
            GraphUi.Node(box, fogFill, fogBorder, selected: false);

            Text.Font = GameFont.Medium;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = new Color(0.48f, 0.51f, 0.56f, 0.85f).ToGame();
            Widgets.Label(new Rect(box.x + 10f, box.y + 20f, box.width - 20f, 32f).ToGame(), "HD_Questline_FogTitle".Translate());

            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.42f, 0.45f, 0.50f, 0.8f).ToGame();
            Widgets.Label(new Rect(box.x + 14f, box.y + 56f, box.width - 28f, 44f).ToGame(), "HD_Questline_FogDesc".Translate());
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();

            if (Prefs.DevMode && Widgets.ButtonInvisible(box.ToGame()) && dragDistance < 6f)
            {
                Rect screenRect = new Rect(
                    outRect.x + overviewPan.X + box.x * overviewZoom,
                    outRect.y + overviewPan.Y + box.y * overviewZoom,
                    box.width * overviewZoom,
                    box.height * overviewZoom);
                StartZoomIn(layout.Def, screenRect);
            }
        }

        private void DrawOverviewCard(NodeLayout layout, float offsetX, float offsetY, Rect outRect)
        {
            Rect box = OffsetRect(layout.Box, offsetX, offsetY);
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;
            Color stateCol = ColorForState(state);
            bool hovered = Mouse.IsOver(box.ToGame());

            GraphUi.Node(box, FillForState(state), stateCol, selected: false);
            if (hovered)
            {
                Widgets.DrawHighlight(box.ToGame());
            }
            GraphUi.NodeProgress(box, Math.Clamp(snap?.ProgressRatio ?? 0f, 0f, 1f));

            float x = box.x + 14f;
            float w = box.width - 24f;

            // Row 1: Title + state badge
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(x, box.y + 9f, w - 68f, 24f).ToGame(), layout.Def.Title.Truncate(w - 68f));

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(box.xMax - 74f, box.y + 11f, 64f, 18f).ToGame(), GameComponent_Questlines.StateLabel(state));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            int done = snap?.CompletedStepCount ?? 0;
            int total = snap?.TotalStepCount ?? 0;

            // Row 2: Inline sub-line chips (if branching) or status summary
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
                    Rect chip = new Rect(x + s * (chipW + chipGap), box.y + 36f, chipW, 22f);
                    Widgets.DrawBoxSolid(chip.ToGame(), GraphUi.LockedFill.ToGame());
                    GraphUi.Outline(chip, GraphUi.Border);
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
                Widgets.Label(new Rect(x, box.y + 38f, w, 20f).ToGame(), summary.Truncate(w));
            }

            // Row 3: Final reward line
            if (snap?.FinalRewardStep != null)
            {
                bool rewardUnlocked = snap.FinalRewardStep.State == QuestlineStepState.Completed;
                GUI.color = (rewardUnlocked ? CompletedColor : RewardColor).ToGame();
                string rewardTxt = "★ " + "HD_Questline_FinalRewardInline".Translate(snap.FinalRewardStep.Label);
                Widgets.Label(new Rect(x, box.y + 64f, w, 20f).ToGame(), rewardTxt.Truncate(w));
            }

            // Footer
            GUI.color = (hovered ? Color.white : MutedText).ToGame();
            string footer;
            if (hovered)
            {
                footer = "HD_Questline_ClickToExpand".Translate().ToString();
            }
            else if (snap?.HasSubLines == true)
            {
                footer = snap.FinalRewardStep != null
                    ? "HD_Questline_SubLinesFooter".Translate(snap.SubLines.Count).ToString()
                    : "HD_Questline_ParallelLinesFooter".Translate(snap.SubLines.Count).ToString();
            }
            else
            {
                footer = "HD_Questline_StepCount".Translate(total).ToString();
            }

            Widgets.Label(new Rect(x, box.y + 90f, w - 56f, 20f).ToGame(), footer.Truncate(w - 56f));
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(box.xMax - 62f, box.y + 90f, 52f, 20f).ToGame(), $"{done}/{total}");
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()) && dragDistance < 6f)
            {
                Rect screenRect = new Rect(
                    outRect.x + overviewPan.X + box.x * overviewZoom,
                    outRect.y + overviewPan.Y + box.y * overviewZoom,
                    box.width * overviewZoom,
                    box.height * overviewZoom);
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
            if (snap == null)
            {
                return;
            }

            EnsureValidDetailSelection(snap);

            float innerX = bodyRect.x;
            float innerW = bodyRect.width;
            float y = bodyRect.y;
            const float gap = 8f;

            // Band 1: Summary + Conditions/Links
            float band1H = 116f;
            float leftW = MathF.Floor((innerW - gap) * 0.56f);
            float rightW = innerW - gap - leftW;
            DrawSummaryCard(new Rect(innerX, y, leftW, band1H), def, snap);
            DrawConditionsAndLinksCard(new Rect(innerX + leftW + gap, y, rightW, band1H), def, snap);
            y += band1H + gap;

            // Band 2: Quest Progression Flowchart (Converging Branch or Linear)
            // The row of steps leaves more room than the branches for the words and goals of the selected one.
            float band2H = snap.HasSubLines ? 392f : 332f;
            DrawStepFlowBand(new Rect(innerX, y, innerW, band2H), snap);
            y += band2H + gap;

            // Band 3: Selected Node Detail Bar
            float band3H = MathF.Max(80f, bodyRect.yMax - y);
            DrawSelectedNodeDetail(new Rect(innerX, y, innerW, band3H), snap);
        }

        private static void DrawSummaryCard(Rect rect, QuestlineDef def, QuestlineProgressSnapshot snap)
        {
            Widgets.DrawMenuSection(rect.ToGame());

            float x = rect.x + 14f;
            float w = rect.width - 28f;
            float y = rect.y + 10f;

            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            string desc = def.Summary;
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
                ratio);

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
                    : (snap.FinalRewardStep != null
                        ? "HD_Questline_SubLinesFooter".Translate(snap.SubLines.Count).ToString()
                        : "HD_Questline_ParallelLinesFooter".Translate(snap.SubLines.Count).ToString());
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
            Widgets.DrawMenuSection(rect.ToGame());

            List<QuestlineDef> prereqs = def.prerequisites ?? new List<QuestlineDef>();
            List<QuestlineDef> dependents = GameComponent_Questlines.GetDependentQuestlines(def);
            List<QuestlineDef> leadsTo = def.stepLinks.Select(l => l.questline).Where(q => q != null).ToList();
            prereqs = prereqs.Concat(layouts.Select(l => l.Def).Where(d => d.stepLinks.Any(l => l.questline == def))).Distinct().ToList();
            dependents = dependents.Concat(leadsTo).Distinct().ToList();
            bool hasLinks = prereqs.Count > 0 || dependents.Count > 0;

            float x = rect.x + 12f;
            float w = rect.width - 24f;
            float y = rect.y + 8f;

            Text.Font = GameFont.Tiny;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(x, y, w, 18f).ToGame(), "HD_Questline_Section_Conditions".Translate());
            y += 18f;
            Widgets.DrawBoxSolid(new Rect(x, y, w, 1f).ToGame(), GraphUi.DimWire.ToGame());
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
            Widgets.DrawBoxSolid(new Rect(x, y, w, 1f).ToGame(), GraphUi.DimWire.ToGame());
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
                string lbl = "HD_Questline_PrereqLink".Translate(prereqs[i].Title).ToString();
                float cw = MathF.Max(82f, Text.CalcSize(lbl).x + 18f);
                chips.Add((prereqs[i], lbl, cw));
                totalChipW += cw + 6f;
            }

            for (int i = 0; i < dependents.Count; i++)
            {
                if (dependents[i] == null) continue;
                string lbl = "HD_Questline_NextLink".Translate(dependents[i].Title).ToString();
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
            Widgets.DrawMenuSection(rect.ToGame());
            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(rect.x + 12f, rect.y + 6f, rect.width * 0.45f, 22f).ToGame(), "HD_Questline_Section_StepFlow".Translate());

            string rightHint;
            if (snap.HasSubLines && snap.RequiredSubLineCompletions > 0)
            {
                int doneSubs = snap.SubLines.Count(s => s.State == QuestlineState.Completed);
                rightHint = "HD_Questline_GateHint".Translate(doneSubs, snap.RequiredSubLineCompletions, snap.SubLines.Count).ToString();
            }
            else if (snap.HasSubLines && snap.FinalRewardStep != null)
            {
                rightHint = "HD_Questline_BranchHint".Translate().ToString();
            }
            else if (snap.HasSubLines)
            {
                rightHint = "HD_Questline_ParallelLinesHint".Translate().ToString();
            }
            else
            {
                CountLinearSteps(snap, out int completedCount, out int activeCount, out int remainingCount);
                rightHint = "HD_Questline_StepBreakdown".Translate(completedCount, activeCount, remainingCount).ToString();
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(rect.x + rect.width * 0.45f, rect.y + 9f, rect.width * 0.55f - 12f, 18f).ToGame(), rightHint);
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            Rect flowOut = new Rect(rect.x + 1f, rect.y + 32f, rect.width - 2f, rect.height - 33f);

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
            bool hasPostMerge = snap.Steps != null && snap.Steps.Count > 0;
            bool hasReward = snap.FinalRewardStep != null;

            float preludeBlockW = hasPrelude ? PreludeWidth + FanOutWidth : 0f;
            float postMergeCardW = 160f;
            float postMergeGapX = 28f;
            float postMergeBlockW = hasPostMerge
                ? FanInWidth + snap.Steps.Count * postMergeCardW + Math.Max(0, snap.Steps.Count - 1) * postMergeGapX
                : 0f;
            float rewardBlockW = hasReward ? (hasPostMerge ? 32f : FanInWidth) + RewardWidth : 0f;
            float contentW = BranchPadX * 2f + preludeBlockW + SwimlaneWidth + postMergeBlockW + rewardBlockW;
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
            float postMergeX = swimX + SwimlaneWidth + FanInWidth;
            float rewardX = hasPostMerge
                ? swimX + SwimlaneWidth + postMergeBlockW + 32f
                : swimX + SwimlaneWidth + FanInWidth;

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
                Color fanOutCol = preludeDone ? GraphUi.DoneWire : GraphUi.DimWire;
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

            // Fan-in merge wires -> optional Post-Merge steps -> Final Reward card
            if (hasPostMerge)
            {
                float pmH = RewardHeight;
                float pmY = swimStartY + MathF.Floor((lanesTotalH - pmH) * 0.5f);
                Rect firstPostRect = new Rect(postMergeX, pmY, postMergeCardW, pmH);
                int doneSubs = snap.SubLines.Count(s => s.State == QuestlineState.Completed);
                bool gateMet = snap.RequiredSubLineCompletions > 0
                    ? doneSubs >= snap.RequiredSubLineCompletions
                    : snap.Steps[0].State == QuestlineStepState.Active || snap.Steps[0].State == QuestlineStepState.Completed;

                QuestlineState[] order = { QuestlineState.Locked, QuestlineState.Available, QuestlineState.Failed, QuestlineState.Active, QuestlineState.Completed };
                foreach (QuestlineState state in order)
                {
                    for (int s = 0; s < subCount; s++)
                    {
                        if (snap.SubLines[s].State == state) DrawWire(swimRects[s], firstPostRect, WireColorForState(state));
                    }
                }

                float mergeMidX = (swimX + SwimlaneWidth + postMergeX) * 0.5f;
                string badgeText = snap.RequiredSubLineCompletions > 0
                    ? $"{doneSubs}/{snap.RequiredSubLineCompletions}"
                    : "HD_Questline_OrBadge".Translate().ToString();
                DrawMergeBadge(mergeMidX, firstPostRect.y + firstPostRect.height * 0.5f, gateMet ? CompletedColor : MutedText, badgeText);

                Rect lastPostRect = firstPostRect;
                for (int i = 0; i < snap.Steps.Count; i++)
                {
                    Rect pRect = new Rect(postMergeX + i * (postMergeCardW + postMergeGapX), pmY, postMergeCardW, pmH);
                    if (i > 0)
                    {
                        DrawWire(lastPostRect, pRect, WireColorForStep(snap.Steps[i - 1].State));
                    }

                    DrawPostMergeStepCard(pRect, snap.Steps[i], i);
                    lastPostRect = pRect;
                }

                if (hasReward)
                {
                    float rY = swimStartY + MathF.Floor((lanesTotalH - RewardHeight) * 0.5f);
                    Rect rewardRect = new Rect(rewardX, rY, RewardWidth, RewardHeight);
                    DrawWire(lastPostRect, rewardRect, WireColorForStep(snap.Steps[snap.Steps.Count - 1].State));
                    DrawRewardCard(rewardRect, snap.FinalRewardStep);
                }
            }
            else if (hasReward)
            {
                float rY = swimStartY + MathF.Floor((lanesTotalH - RewardHeight) * 0.5f);
                Rect rewardRect = new Rect(rewardX, rY, RewardWidth, RewardHeight);
                bool unlocked = snap.FinalRewardStep.State == QuestlineStepState.Completed;

                // The shared trunk takes the colour of the route furthest along, so that one is drawn last.
                QuestlineState[] order = { QuestlineState.Locked, QuestlineState.Available, QuestlineState.Failed, QuestlineState.Active, QuestlineState.Completed };
                foreach (QuestlineState state in order)
                {
                    for (int s = 0; s < subCount; s++)
                    {
                        if (snap.SubLines[s].State == state) DrawWire(swimRects[s], rewardRect, WireColorForState(state));
                    }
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
            GraphUi.Node(box, FillForStep(step.State), stateCol, selected);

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
            GraphUi.Band(lane, laneCol);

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
            GraphUi.Node(box, FillForStep(step.State), stateCol, selected);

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
            GraphUi.Node(box, FillForStep(reward.State), unlocked ? CompletedColor : RewardColor, selected);
            Rect hdr = new Rect(box.x + 1f, box.y + 4f, box.width - 2f, 26f);

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = (unlocked ? CompletedColor : RewardColor).ToGame();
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

            // Cards narrow down to a readable minimum before the row starts to scroll.
            float cardW = StepCardWidth;
            float gap = StepGap;
            float room = flowOut.width - 4f - StepPadX * 2f;
            if (totalCards * cardW + (totalCards - 1) * gap > room)
            {
                gap = StepGapMin;
                cardW = Math.Clamp(MathF.Floor((room - (totalCards - 1) * gap) / totalCards), StepCardWidthMin, StepCardWidth);
            }
            float contentW = StepPadX * 2f + totalCards * cardW + (totalCards - 1) * gap;
            bool needsScrollX = contentW > flowOut.width - 4f;
            float viewW = MathF.Max(flowOut.width - 4f, contentW);
            float viewH = flowOut.height - (needsScrollX ? 18f : 4f);
            float offsetX = contentW < viewW ? MathF.Floor((viewW - contentW) * 0.5f) : 0f;
            float rowH = StepCardHeight + (snap.Steps.Any(s => s.Links.Count > 0) ? StepLinkDrop + StepLinkHeight : 0f);
            float startY = MathF.Max(4f, MathF.Floor((viewH - rowH) * 0.5f));

            if (scrollToSelected)
            {
                scrollToSelected = false;
                if (selectedKind == DetailNodeKind.LinearStep)
                {
                    float center = offsetX + StepPadX + selectedStepIndex * (cardW + gap) + cardW * 0.5f;
                    detailStepsScroll = new Vector2(Math.Clamp(center - flowOut.width * 0.5f, 0f, MathF.Max(0f, viewW - flowOut.width)), 0f);
                }
            }

            Rect viewRect = new Rect(0f, 0f, viewW, viewH);
            UnityEngine.Vector2 scroll = detailStepsScroll.ToGame();
            Widgets.BeginScrollView(flowOut.ToGame(), ref scroll, viewRect.ToGame());
            detailStepsScroll = scroll.ToNative();

            for (int i = 0; i < totalCards - 1; i++)
            {
                float x1 = offsetX + StepPadX + i * (cardW + gap);
                float x2 = x1 + cardW + gap;
                Rect fromBox = new Rect(x1, startY, cardW, StepCardHeight);
                Rect toBox = new Rect(x2, startY, cardW, StepCardHeight);
                QuestlineStepState srcState = i < stepCount ? snap.Steps[i].State : snap.FinalRewardStep.State;
                DrawWire(fromBox, toBox, WireColorForStep(srcState));
            }

            for (int i = 0; i < stepCount; i++)
            {
                float sx = offsetX + StepPadX + i * (cardW + gap);
                DrawFlowStepCard(new Rect(sx, startY, cardW, StepCardHeight), snap.Steps[i], i);
            }

            if (hasReward)
            {
                float rx = offsetX + StepPadX + stepCount * (cardW + gap);
                DrawRewardCard(new Rect(rx, startY + 33f, MathF.Min(RewardWidth, cardW), RewardHeight), snap.FinalRewardStep);
            }

            Widgets.EndScrollView();
        }

        private void DrawFlowStepCard(Rect box, QuestlineStepSnapshot step, int index)
        {
            Color stateCol = ColorForStepState(step.State);
            bool selected = selectedKind == DetailNodeKind.LinearStep && selectedStepIndex == index;
            GraphUi.Node(box, FillForStep(step.State), stateCol, selected);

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

            bool hasReward = !step.RewardSummary.NullOrEmpty();
            float descMaxH = hasReward ? 64f : 86f;
            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            if (!step.Description.NullOrEmpty())
            {
                Widgets.Label(new Rect(tx, cy, tw, descMaxH).ToGame(), FitTextToBox(step.Description, tw, descMaxH));
            }

            if (hasReward)
            {
                GUI.color = (step.State == QuestlineStepState.Completed ? CompletedColor : RewardColor).ToGame();
                Widgets.Label(new Rect(tx, box.y + 150f, tw, 20f).ToGame(), ("★ " + step.RewardSummary).Truncate(tw));
                cy = box.y + 174f;
            }
            else
            {
                cy += 92f;
            }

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

            DrawStepLinkTab(box, step);
        }

        /// <summary>A tab hanging below the card of a step that is played in another questline. The detail bar lists every link.</summary>
        private void DrawStepLinkTab(Rect card, QuestlineStepSnapshot step)
        {
            QuestlineStepLinkSnapshot link = step.Links.FirstOrDefault();
            if (link == null)
            {
                return;
            }

            Rect tab = new Rect(card.x, card.yMax + StepLinkDrop, card.width, StepLinkHeight);
            float cx = MathF.Round(card.x + card.width * 0.5f);
            for (float wy = card.yMax + 1f; wy < tab.y; wy += 4f)
            {
                Widgets.DrawBoxSolid(new Rect(cx, wy, 1f, 2f).ToGame(), AvailableColor.ToGame());
            }

            bool hovered = Mouse.IsOver(tab.ToGame());
            Widgets.DrawBoxSolid(tab.ToGame(), (hovered ? GraphUi.SelectedFill : GraphUi.OpenFill).ToGame());
            GraphUi.Outline(tab, AvailableColor);
            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = Color.white.ToGame();
            Widgets.Label(tab.ToGame(), link.ShortLabel.Truncate(tab.width - 12f));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(tab.ToGame(), link.Label);
            if (Widgets.ButtonInvisible(tab.ToGame()))
            {
                SwitchExpandedQuestline(link.Target, link.TargetStepId);
            }
        }

        // ---- Band 3: Selected Node Detail Bar -----------------------------------------------------------------

        private void DrawSelectedNodeDetail(Rect rect, QuestlineProgressSnapshot snap)
        {
            Widgets.DrawMenuSection(rect.ToGame());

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
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(x, y, MathF.Max(180f, w - 320f), 18f).ToGame(), contextLabel);
            y += 20f;

            // Buttons in one row at the top right
            float buttonRight = rect.xMax - 14f;
            bool Button(string label)
            {
                Text.Font = GameFont.Tiny;
                GUI.color = Color.white.ToGame();
                float width = MathF.Min(280f, Text.CalcSize(label).x + 28f);
                Rect button = new Rect(buttonRight - width, rect.y + 11f, width, 30f);
                buttonRight = button.x - 8f;
                return Widgets.ButtonText(button.ToGame(), label.Truncate(width - 12f));
            }

            if (step.LinkedQuest != null && Button("HD_Questline_OpenQuestShort".Translate()))
            {
                OpenQuestInVanillaTab(step.LinkedQuest);
                return;
            }

            QuestPart_FrontierOilInspection inspection = step.LinkedQuest?.PartsListForReading.OfType<QuestPart_FrontierOilInspection>().FirstOrDefault();
            if (inspection?.CollectLabel is string collect && Button(collect))
            {
                inspection.Collect();
                return;
            }

            QuestPart_WeaponTrial stopped = step.LinkedQuest?.PartsListForReading.OfType<QuestPart_WeaponTrial>().FirstOrDefault(t => t.Stopped);
            if (stopped != null && Button("HD_WeaponTrial_Resupply".Translate()))
            {
                WeaponTrialResupply.Open(stopped);
                return;
            }

            QuestPart_OilRigGuard guard = step.LinkedQuest?.PartsListForReading.OfType<QuestPart_OilRigGuard>().FirstOrDefault();
            if (guard?.ActionLabel is string guardAction && Button(guardAction))
            {
                guard.InvokeAction();
                return;
            }

            foreach (QuestlineStepLinkSnapshot link in step.Links)
            {
                if (Button(link.Label))
                {
                    SwitchExpandedQuestline(link.Target, link.TargetStepId);
                    return;
                }
            }

            if (Prefs.DevMode)
            {
                // Steps of the contact routes have no record of their own; their quest is completed instead.
                bool current = expandedDef != null && GameComponent_Questlines.Current?.CurrentStepId(expandedDef) == step.Id;
                if ((current || QuestForceCompletion.Completable(step.LinkedQuest)) && Button("HD_DebugQuest_CompleteButton".Translate()))
                {
                    if (current)
                    {
                        GameComponent_Questlines.Current.ForceCompleteStep(expandedDef);
                    }
                    else
                    {
                        QuestForceCompletion.Complete(step.LinkedQuest);
                    }

                    return;
                }
            }

            float btnAreaW = rect.xMax - 14f - buttonRight;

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
            if (step.Brief != null)
            {
                DrawQuestBrief(new Rect(x, y, w, bodyH), step, stateCol);
                return;
            }

            Rect bodyOut = new Rect(x, y, w, bodyH);
            Text.Font = GameFont.Small;
            float descH = step.Description.NullOrEmpty() ? 0f : Text.CalcHeight(step.Description, w - 16f);
            float rewardH = step.RewardSummary.NullOrEmpty() ? 0f : 22f;
            float noteH = step.StatusNote.NullOrEmpty() ? 0f : 22f;
            float entryH = (parentSub != null && !parentSub.EntryRequirement.NullOrEmpty()) ? 20f : 0f;
            float viewH = MathF.Max(bodyH, descH + rewardH + noteH + entryH + 8f);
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

            if (!step.RewardSummary.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                GUI.color = (step.State == QuestlineStepState.Completed ? CompletedColor : RewardColor).ToGame();
                Widgets.Label(new Rect(0f, sy, bodyView.width, 20f).ToGame(), "HD_Questline_StepRewardLine".Translate(step.RewardSummary));
                sy += 20f;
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

        /// <summary>The giver's words on the left; goals, notes and rewards in a panel of their own on the right.</summary>
        private void DrawQuestBrief(Rect rect, QuestlineStepSnapshot step, Color stateColor)
        {
            if (briefStep != step.Label)
            {
                briefStep = step.Label;
                detailStepBodyScroll = detailBriefScroll = Vector2.Zero;
            }

            const float gap = 10f;
            float leftW = MathF.Floor((rect.width - gap) * 0.5f);
            Rect words = new Rect(rect.x, rect.y, leftW, rect.height);
            Rect tasks = new Rect(words.xMax + gap, rect.y, rect.width - leftW - gap, rect.height);

            Widgets.DrawBoxSolid(words.ToGame(), DialogueFill.ToGame());
            Widgets.DrawBoxSolid(new Rect(words.x, words.y, 3f, words.height).ToGame(), RewardColor.ToGame());
            Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            Text.Font = GameFont.Tiny;
            GUI.color = RewardColor.ToGame();
            Widgets.Label(new Rect(words.x + 14f, words.y + 4f, words.width - 24f, 22f).ToGame(), step.Brief.Client.Truncate(words.width - 24f));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = GraphUi.Border.ToGame();
            Widgets.DrawLineHorizontal(words.x + 14f, words.y + 28f, words.width - 24f);

            Rect wordsOut = new Rect(words.x + 14f, words.y + 34f, words.width - 20f, words.height - 40f);
            Text.Font = GameFont.Small;
            float wordsW = wordsOut.width - 18f;
            float wordsH = Text.CalcHeight(step.Dialogue, wordsW);
            UnityEngine.Vector2 scroll = detailStepBodyScroll.ToGame();
            Widgets.BeginScrollView(wordsOut.ToGame(), ref scroll, new Rect(0f, 0f, wordsW, MathF.Max(wordsH, wordsOut.height - 1f)).ToGame());
            detailStepBodyScroll = scroll.ToNative();
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(0f, 0f, wordsW, wordsH).ToGame(), step.Dialogue);
            Widgets.EndScrollView();

            Widgets.DrawBoxSolid(tasks.ToGame(), BriefFill.ToGame());
            Widgets.DrawBoxSolid(new Rect(tasks.x, tasks.y, 3f, tasks.height).ToGame(), stateColor.ToGame());
            Rect tasksOut = new Rect(tasks.x + 14f, tasks.y + 6f, tasks.width - 20f, tasks.height - 12f);
            float tasksW = tasksOut.width - 18f;
            scroll = detailBriefScroll.ToGame();
            Widgets.BeginScrollView(tasksOut.ToGame(), ref scroll, new Rect(0f, 0f, tasksW, MathF.Max(briefHeight, tasksOut.height - 1f)).ToGame());
            detailBriefScroll = scroll.ToNative();
            float y = 0f;
            void Section(string key, string text, Color heading, Color body, GameFont font)
            {
                if (text.NullOrEmpty())
                {
                    return;
                }

                Text.Font = GameFont.Tiny;
                GUI.color = heading.ToGame();
                Widgets.Label(new Rect(0f, y, tasksW, 18f).ToGame(), key.Translate());
                y += 19f;
                Text.Font = font;
                GUI.color = body.ToGame();
                foreach (string line in QuestBrief.Lines(text))
                {
                    // The dash stands apart so that wrapped lines stay aligned.
                    string item = line.Substring(2);
                    float h = Text.CalcHeight(item, tasksW - 14f);
                    Widgets.Label(new Rect(2f, y, 12f, h).ToGame(), "-");
                    Widgets.Label(new Rect(14f, y, tasksW - 14f, h).ToGame(), item);
                    y += h + 1f;
                }

                y += 7f;
            }

            Section("HD_QuestBrief_Goals", step.Brief.Goals, stateColor, Color.white, GameFont.Small);
            Section("HD_QuestBrief_Rewards", step.Brief.Rewards, RewardColor, RewardColor, GameFont.Tiny);
            Section("HD_QuestBrief_Notes", step.Brief.Notes, MutedText, MutedText, GameFont.Tiny);
            briefHeight = y;
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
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
            float y1 = MathF.Round(from.y + from.height * 0.5f);
            float y2 = MathF.Round(to.y + to.height * 0.5f);
            float mid = MathF.Round((from.xMax + to.x) * 0.5f);

            Widgets.DrawBoxSolid(new Rect(from.xMax, y1, mid - from.xMax + 1f, 1f).ToGame(), gc);
            Widgets.DrawBoxSolid(new Rect(mid, MathF.Min(y1, y2), 1f, MathF.Abs(y2 - y1) + 1f).ToGame(), gc);
            Widgets.DrawBoxSolid(new Rect(mid, y2, to.x - mid - 1f, 1f).ToGame(), gc);
            for (int i = 0; i < 4; i++)
            {
                Widgets.DrawBoxSolid(new Rect(to.x - 2f - i, y2 - i, 1f, i * 2f + 1f).ToGame(), gc);
            }
        }

        /// <summary>A broken wire to the questline a step leads into.</summary>
        private static void DrawLinkWire(Rect from, Rect to)
        {
            UnityEngine.Color gc = AvailableColor.ToGame();
            float y1 = MathF.Round(from.y + from.height * 0.5f);
            float y2 = MathF.Round(to.y + to.height * 0.5f);
            float mid = MathF.Round((from.xMax + to.x) * 0.5f);
            for (float x = from.xMax; x < to.x - 6f; x += 8f)
            {
                Widgets.DrawBoxSolid(new Rect(x, x < mid ? y1 : y2, 4f, 1f).ToGame(), gc);
            }

            for (float y = MathF.Min(y1, y2); y < MathF.Max(y1, y2); y += 8f)
            {
                Widgets.DrawBoxSolid(new Rect(mid, y, 1f, 4f).ToGame(), gc);
            }

            for (int i = 0; i < 4; i++)
            {
                Widgets.DrawBoxSolid(new Rect(to.x - 2f - i, y2 - i, 1f, i * 2f + 1f).ToGame(), gc);
            }
        }

        private static void DrawVerticalWire(Rect from, Rect to, Color color)
        {
            UnityEngine.Color gc = color.ToGame();
            float cx = MathF.Round(from.x + from.width * 0.5f);
            Widgets.DrawBoxSolid(new Rect(cx, from.yMax, 1f, to.y - from.yMax - 1f).ToGame(), gc);
            for (int i = 0; i < 4; i++)
            {
                Widgets.DrawBoxSolid(new Rect(cx - i, to.y - 2f - i, i * 2f + 1f, 1f).ToGame(), gc);
            }
        }

        private void DrawPostMergeStepCard(Rect box, QuestlineStepSnapshot step, int index)
        {
            Color stateCol = ColorForStepState(step.State);
            bool selected = selectedKind == DetailNodeKind.LinearStep && selectedStepIndex == index;
            GraphUi.Node(box, FillForStep(step.State), stateCol, selected);

            float tx = box.x + 10f;
            float tw = box.width - 16f;

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(tx, box.y + 6f, tw, 16f).ToGame(), StepGlyph(step.State) + GameComponent_Questlines.StepStateLabel(step.State));

            Text.Font = GameFont.Small;
            GUI.color = (step.State == QuestlineStepState.Locked ? MutedText : Color.white).ToGame();
            Widgets.Label(new Rect(tx, box.y + 24f, tw, 38f).ToGame(), FitTextToBox(step.Label, tw, 38f));

            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(tx, box.yMax - 20f, tw, 16f).ToGame(), FitTextToBox(step.StatusNote ?? string.Empty, tw, 16f));

            GUI.color = Color.white.ToGame();
            if (Widgets.ButtonInvisible(box.ToGame()))
            {
                selectedKind = DetailNodeKind.LinearStep;
                selectedSubLineIndex = -1;
                selectedStepIndex = index;
            }
        }

        private static void DrawOrBadge(float centerX, float centerY, Color borderCol)
            => DrawMergeBadge(centerX, centerY, borderCol, "HD_Questline_OrBadge".Translate().ToString());

        private static void DrawMergeBadge(float centerX, float centerY, Color borderCol, string label)
        {
            Rect badge = new Rect(centerX - 18f, centerY - 9f, 36f, 18f);
            Widgets.DrawBoxSolid(badge.ToGame(), GraphUi.LockedFill.ToGame());
            GraphUi.Outline(badge, GraphUi.Border);
            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            GUI.color = borderCol.ToGame();
            Widgets.Label(badge.ToGame(), label);
            GUI.color = Color.white.ToGame();
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
        }

        private static void DrawProgressBar(Rect rect, float ratio)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), GraphUi.LockedFill.ToGame());
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width * Math.Clamp(ratio, 0f, 1f), rect.height).ToGame(), GraphUi.Progress.ToGame());
            GraphUi.Outline(rect, GraphUi.Border);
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
            QuestlineStepState.Completed => GraphUi.DoneWire,
            QuestlineStepState.Active => GraphUi.ActiveWire,
            QuestlineStepState.Failed => FailedColor,
            _ => GraphUi.DimWire
        };

        private static Color WireColorForState(QuestlineState state) => state switch
        {
            QuestlineState.Completed => GraphUi.DoneWire,
            QuestlineState.Active => GraphUi.ActiveWire,
            QuestlineState.Failed => FailedColor,
            _ => GraphUi.DimWire
        };

        private static Color FillForState(QuestlineState state) => state switch
        {
            QuestlineState.Completed => GraphUi.DoneFill,
            QuestlineState.Available or QuestlineState.Active => GraphUi.OpenFill,
            _ => GraphUi.LockedFill
        };

        private static Color FillForStep(QuestlineStepState state) => state switch
        {
            QuestlineStepState.Completed => GraphUi.DoneFill,
            QuestlineStepState.Active => GraphUi.OpenFill,
            _ => GraphUi.LockedFill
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
