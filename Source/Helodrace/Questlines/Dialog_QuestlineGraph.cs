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
        private const float NodeWidth = 220f;
        private const float NodeHeight = 76f;
        private const float ColGap = 76f;
        private const float RowGap = 24f;
        private const float CanvasPad = 28f;

        private static readonly Color BgPanel = new(0.11f, 0.12f, 0.14f, 1f);
        private static readonly Color NodeFill = new(0.16f, 0.18f, 0.21f, 1f);
        private static readonly Color CardFill = new(0.14f, 0.16f, 0.19f, 1f);
        private static readonly Color MutedText = new(0.68f, 0.70f, 0.74f, 1f);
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

        private QuestlineDef selectedDef;
        private Vector2 graphScroll;
        private Vector2 inspectorScroll;
        private Vector2 canvasSize;
        private bool pressingCanvas;
        private float dragDistance;

        public Dialog_QuestlineGraph(QuestlineDef initialSelection = null)
        {
            selectedDef = initialSelection;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            RebuildLayout();
        }

        public override UnityEngine.Vector2 InitialSize =>
            new Vector2(Math.Min(1380f, UI.screenWidth - 40f), Math.Min(820f, UI.screenHeight - 40f)).ToGame();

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

            if (selectedDef == null || !defs.Contains(selectedDef))
            {
                selectedDef = defs[0];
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
                // Header
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(rect.x, rect.y, rect.width - 420f, 34f).ToGame(), "HD_Questline_WindowTitle".Translate());
                Text.Font = GameFont.Tiny;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(rect.x, rect.y + 32f, rect.width - 420f, 20f).ToGame(), "HD_Questline_WindowSubtitle".Translate());
                GUI.color = Color.white.ToGame();

                DrawLegend(new Rect(rect.xMax - 430f, rect.y + 6f, 400f, 28f));

                float bodyTop = rect.y + 60f;
                float bodyHeight = rect.height - 64f;
                float graphWidth = MathF.Floor(rect.width * 0.61f);
                float inspectorX = rect.x + graphWidth + 14f;
                float inspectorWidth = rect.xMax - inspectorX;

                DrawGraphPane(new Rect(rect.x, bodyTop, graphWidth, bodyHeight));
                DrawInspectorPane(new Rect(inspectorX, bodyTop, inspectorWidth, bodyHeight));
            }
            finally
            {
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                Text.WordWrap = oldWrap;
                GUI.color = oldColor;
            }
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

        private void DrawGraphPane(Rect outRect)
        {
            Widgets.DrawBoxSolidWithOutline(outRect.ToGame(), BgPanel.ToGame(), LockedColor.ToGame(), 1);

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

            Rect viewRect = new Rect(0f, 0f, MathF.Max(outRect.width - 16f, canvasSize.X), MathF.Max(outRect.height - 16f, canvasSize.Y));
            UnityEngine.Vector2 scroll = graphScroll.ToGame();
            Widgets.BeginScrollView(outRect.ToGame(), ref scroll, viewRect.ToGame());
            graphScroll = scroll.ToNative();

            HandleCanvasDrag(viewRect);

            // Draw DAG edges first
            for (int i = 0; i < layouts.Count; i++)
            {
                NodeLayout target = layouts[i];
                List<QuestlineDef> prereqs = target.Def.prerequisites;
                if (prereqs == null) continue;

                for (int p = 0; p < prereqs.Count; p++)
                {
                    if (prereqs[p] == null || !layoutByDef.TryGetValue(prereqs[p], out NodeLayout source))
                    {
                        continue;
                    }

                    QuestlineState srcState = source.Snapshot?.State ?? QuestlineState.Locked;
                    DrawWire(source.Box, target.Box, ColorForState(srcState));
                }
            }

            // Draw DAG nodes
            for (int i = 0; i < layouts.Count; i++)
            {
                DrawNode(layouts[i]);
            }

            Widgets.EndScrollView();
        }

        private void HandleCanvasDrag(Rect viewRect)
        {
            UnityEngine.Event e = UnityEngine.Event.current;
            if (e == null) return;

            if (e.type == UnityEngine.EventType.MouseDown && e.button == 0 && viewRect.Contains(e.mousePosition.ToNative()))
            {
                pressingCanvas = true;
                dragDistance = 0f;
            }
            else if (e.type == UnityEngine.EventType.MouseDrag && pressingCanvas)
            {
                Vector2 delta = e.delta.ToNative();
                dragDistance += delta.Length();
                graphScroll = new Vector2(MathF.Max(0f, graphScroll.X - delta.X), MathF.Max(0f, graphScroll.Y - delta.Y));
                e.Use();
            }
            else if (e.type == UnityEngine.EventType.MouseUp)
            {
                pressingCanvas = false;
            }
        }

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

        private void DrawNode(NodeLayout layout)
        {
            Rect box = layout.Box;
            QuestlineProgressSnapshot snap = layout.Snapshot;
            QuestlineState state = snap?.State ?? QuestlineState.Locked;
            bool selected = layout.Def == selectedDef;

            Color border = selected ? SelectedBorder : ColorForState(state);
            Widgets.DrawBoxSolidWithOutline(box.ToGame(), NodeFill.ToGame(), border.ToGame(), selected ? 2 : 1);
            Widgets.DrawHighlightIfMouseover(box.ToGame());

            // Left status bar
            Widgets.DrawBoxSolid(new Rect(box.x, box.y, 5f, box.height).ToGame(), ColorForState(state).ToGame());

            float x = box.x + 12f;
            float w = box.width - 20f;

            Text.Font = GameFont.Small;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(x, box.y + 6f, w, 24f).ToGame(), layout.Def.LabelCap.Resolve().Truncate(w));

            Text.Font = GameFont.Tiny;
            GUI.color = ColorForState(state).ToGame();
            Widgets.Label(new Rect(x, box.y + 30f, w, 18f).ToGame(), GameComponent_Questlines.StateLabel(state));

            GUI.color = MutedText.ToGame();
            string summary = snap?.StatusSummary ?? string.Empty;
            Widgets.Label(new Rect(x, box.y + 50f, w, 18f).ToGame(), summary.Truncate(w));
            GUI.color = Color.white.ToGame();

            if (Widgets.ButtonInvisible(box.ToGame()) && dragDistance < 6f)
            {
                selectedDef = layout.Def;
            }
        }

        private void DrawInspectorPane(Rect outRect)
        {
            Widgets.DrawBoxSolidWithOutline(outRect.ToGame(), BgPanel.ToGame(), LockedColor.ToGame(), 1);

            if (selectedDef == null || !layoutByDef.TryGetValue(selectedDef, out NodeLayout selected))
            {
                return;
            }

            QuestlineProgressSnapshot snap = selected.Snapshot;
            if (snap == null)
            {
                return;
            }

            Rect inner = new Rect(outRect.x + 12f, outRect.y + 12f, outRect.width - 24f, outRect.height - 24f);
            float viewHeight = EstimateInspectorHeight(snap, inner.width - 16f);
            Rect viewRect = new Rect(0f, 0f, inner.width - 16f, MathF.Max(inner.height, viewHeight));

            UnityEngine.Vector2 scroll = inspectorScroll.ToGame();
            Widgets.BeginScrollView(inner.ToGame(), ref scroll, viewRect.ToGame());
            inspectorScroll = scroll.ToNative();

            float y = 0f;
            float w = viewRect.width;

            // Title & State
            Text.Font = GameFont.Medium;
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(0f, y, w, 30f).ToGame(), selectedDef.LabelCap);
            y += 30f;

            Text.Font = GameFont.Tiny;
            GUI.color = ColorForState(snap.State).ToGame();
            string meta = $"{GameComponent_Questlines.StateLabel(snap.State)}  ·  {selectedDef.category}";
            Widgets.Label(new Rect(0f, y, w, 20f).ToGame(), meta);
            y += 22f;

            // Description
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            if (!selectedDef.description.NullOrEmpty())
            {
                float descH = Text.CalcHeight(selectedDef.description, w);
                Widgets.Label(new Rect(0f, y, w, descH).ToGame(), selectedDef.description);
                y += descH + 12f;
            }

            // Status summary
            if (!snap.StatusSummary.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                GUI.color = MutedText.ToGame();
                float sumH = Text.CalcHeight(snap.StatusSummary, w);
                Widgets.Label(new Rect(0f, y, w, sumH).ToGame(), snap.StatusSummary);
                y += sumH + 12f;
                GUI.color = Color.white.ToGame();
            }

            // Unlock Conditions
            DrawSectionHeader("HD_Questline_Section_Conditions".Translate(), ref y, w);
            if (snap.Conditions.Count == 0)
            {
                Text.Font = GameFont.Tiny;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(6f, y, w - 6f, 20f).ToGame(), "HD_Questline_NoConditions".Translate());
                y += 24f;
                GUI.color = Color.white.ToGame();
            }
            else
            {
                Text.Font = GameFont.Tiny;
                for (int i = 0; i < snap.Conditions.Count; i++)
                {
                    QuestlineConditionStatus cond = snap.Conditions[i];
                    GUI.color = (cond.Met ? CompletedColor : MutedText).ToGame();
                    string line = (cond.Met ? "[✓] " : "[ ] ") + cond.Label;
                    float lineH = Text.CalcHeight(line, w - 8f);
                    Widgets.Label(new Rect(6f, y, w - 8f, lineH).ToGame(), line);
                    y += lineH + 4f;
                }
                y += 8f;
                GUI.color = Color.white.ToGame();
            }

            // Progress & Steps
            DrawSectionHeader("HD_Questline_Section_Steps".Translate(), ref y, w);
            if (snap.Steps.Count == 0)
            {
                Text.Font = GameFont.Tiny;
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(6f, y, w - 6f, 20f).ToGame(), "HD_Questline_NoSteps".Translate());
                y += 24f;
                GUI.color = Color.white.ToGame();
            }
            else
            {
                for (int i = 0; i < snap.Steps.Count; i++)
                {
                    y = DrawStepCard(snap.Steps[i], i + 1, y, w) + 8f;
                }
            }

            // Manual Start Button
            if (snap.CanStartManually)
            {
                y += 6f;
                if (Widgets.ButtonText(new Rect(0f, y, w, 34f).ToGame(), "HD_Questline_StartButton".Translate()))
                {
                    if (!GameComponent_Questlines.Current.TryStartQuestline(selectedDef, out string reason) && !reason.NullOrEmpty())
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }
                }
            }

            Widgets.EndScrollView();
        }

        private float DrawStepCard(QuestlineStepSnapshot step, int index, float y, float w)
        {
            Color stateCol = ColorForStepState(step.State);
            float innerW = w - 16f;
            Text.Font = GameFont.Tiny;
            float descH = step.Description.NullOrEmpty() ? 0f : Text.CalcHeight(step.Description, innerW);
            float noteH = step.StatusNote.NullOrEmpty() ? 0f : 18f;
            float btnH = step.LinkedQuest != null ? 28f : 0f;
            float cardH = 30f + descH + noteH + btnH + (btnH > 0f ? 6f : 0f) + 6f;

            Rect card = new Rect(0f, y, w, cardH);
            Widgets.DrawBoxSolidWithOutline(card.ToGame(), CardFill.ToGame(), stateCol.ToGame(), 1);

            float cy = y + 6f;
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(8f, cy, innerW - 76f, 22f).ToGame(), $"{index}. {step.Label}".Truncate(innerW - 76f));

            Text.Font = GameFont.Tiny;
            Text.Anchor = UnityEngine.TextAnchor.UpperRight;
            GUI.color = stateCol.ToGame();
            Widgets.Label(new Rect(w - 84f, cy + 2f, 76f, 18f).ToGame(), GameComponent_Questlines.StepStateLabel(step.State));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            cy += 24f;

            if (!step.Description.NullOrEmpty())
            {
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(8f, cy, innerW, descH).ToGame(), step.Description);
                cy += descH + 2f;
            }

            if (!step.StatusNote.NullOrEmpty())
            {
                GUI.color = stateCol.ToGame();
                Widgets.Label(new Rect(8f, cy, innerW, 18f).ToGame(), step.StatusNote);
                cy += 18f;
            }

            GUI.color = Color.white.ToGame();
            if (step.LinkedQuest != null)
            {
                cy += 4f;
                string btnLabel = "HD_Questline_OpenQuest".Translate(step.LinkedQuest.name.Truncate(innerW - 110f));
                if (Widgets.ButtonText(new Rect(8f, cy, innerW, 24f).ToGame(), btnLabel))
                {
                    OpenQuestInVanillaTab(step.LinkedQuest);
                }
            }

            return y + cardH;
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

        private static void DrawSectionHeader(string label, ref float y, float w)
        {
            Text.Font = GameFont.Small;
            GUI.color = SelectedBorder.ToGame();
            Widgets.Label(new Rect(0f, y, w, 22f).ToGame(), label);
            y += 22f;
            Widgets.DrawBoxSolid(new Rect(0f, y, w, 1f).ToGame(), LockedColor.ToGame());
            y += 6f;
            GUI.color = Color.white.ToGame();
        }

        private static float EstimateInspectorHeight(QuestlineProgressSnapshot snap, float w)
        {
            float h = 150f;
            if (!snap.Def.description.NullOrEmpty())
            {
                Text.Font = GameFont.Small;
                h += Text.CalcHeight(snap.Def.description, w) + 16f;
            }

            h += 32f + Math.Max(1, snap.Conditions.Count) * 24f;
            h += 32f + Math.Max(1, snap.Steps.Count) * 96f;
            if (snap.CanStartManually) h += 46f;
            return h;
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
    }
}
