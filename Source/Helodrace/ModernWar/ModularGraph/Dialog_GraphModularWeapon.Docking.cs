using System.Collections.Generic;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Docking: the parts tree, stats and catalog sit in fixed zones around the preview (left,
    /// right, bottom). Dragging a panel's title onto another zone moves it there; panels in one
    /// zone become tabs. Splitters resize the zones and a zone folds to its title bar. The
    /// layout is shared by every graph rifle and saved in the mod settings.
    /// </summary>
    public sealed partial class Dialog_GraphModularWeapon
    {
        private const float SplitterWidth = 8f, FoldedSideWidth = 28f, FoldButtonWidth = 26f;
        private const float MinCentreWidth = 380f, MinCentreHeight = 260f, DragThreshold = 6f;
        /// <summary>Drop target of an empty zone while a panel is dragged.</summary>
        private const float EmptySideTarget = 110f, EmptyBottomTarget = 90f;
        private static readonly Color DropHighlight = new Color(0.95f, 0.8f, 0.3f);

        private readonly GraphModdingLayout layout = GraphModdingLayout.Current;
        private Rect body;
        private readonly Rect[] zoneRects = new Rect[3];
        private Rect centreRect;
        // Title drag: the panel pressed, where, and the panel being dragged once the mouse moved.
        private GraphPanel? pressedPanel, draggedPanel;
        private Vector2 pressPoint;
        private Vector2? simulatedDragPoint;
        private GraphDockZone? dropZone;
        private GraphDockZone? resizing;

        /// <summary>The shared layout this window draws.</summary>
        public GraphModdingLayout Layout => layout;

        /// <summary>A zone's area in the window (window coordinates) on the last frame; empty zones are zero-sized.</summary>
        public Rect ZoneRect(GraphDockZone zone) => zoneRects[(int)zone];

        public Rect CentreRect => centreRect;

        /// <summary>The zone a dragged panel would drop into, or null.</summary>
        public GraphDockZone? DropTarget => dropZone;

        // ---------------------------------------------------------------- layout

        private void DrawBody(Rect area, double now)
        {
            body = area;
            if (Event.current.rawType == EventType.MouseUp && resizing != null)
            {
                resizing = null;
                GraphModdingLayout.Save();
            }
            ComputeZones();
            DrawPreviewPanel(centreRect, now);
            foreach (GraphDockZone zone in GraphModdingLayout.Zones)
                if (layout.Panels(zone).Count > 0) DrawZone(zone);
            DrawSplitters();
            HandlePanelDrag();
        }

        private float ZoneExtent(GraphDockZone zone, float max)
        {
            if (layout.Panels(zone).Count == 0) return 0f;
            if (layout.Folded(zone)) return zone == GraphDockZone.Bottom ? PanelTitleHeight : FoldedSideWidth;
            return Mathf.Clamp(layout.Size(zone), GraphModdingLayout.MinSize(zone), Mathf.Max(GraphModdingLayout.MinSize(zone), max));
        }

        private void ComputeZones()
        {
            float bottom = ZoneExtent(GraphDockZone.Bottom, body.height - MinCentreHeight - SplitterWidth);
            float upper = body.height - bottom - (bottom > 0f ? SplitterWidth : 0f);
            float rightRaw = ZoneExtent(GraphDockZone.Right, float.MaxValue);
            float left = ZoneExtent(GraphDockZone.Left, body.width - MinCentreWidth - rightRaw - 2f * SplitterWidth);
            float right = ZoneExtent(GraphDockZone.Right, body.width - MinCentreWidth - left - 2f * SplitterWidth);
            zoneRects[(int)GraphDockZone.Left] = new Rect(body.x, body.y, left, left > 0f ? upper : 0f);
            zoneRects[(int)GraphDockZone.Right] = new Rect(body.xMax - right, body.y, right, right > 0f ? upper : 0f);
            zoneRects[(int)GraphDockZone.Bottom] = new Rect(body.x, body.yMax - bottom, bottom > 0f ? body.width : 0f, bottom);
            float x0 = body.x + left + (left > 0f ? SplitterWidth : 0f);
            float x1 = body.xMax - right - (right > 0f ? SplitterWidth : 0f);
            centreRect = new Rect(x0, body.y, x1 - x0, upper);
        }

        private void DrawZone(GraphDockZone zone)
        {
            Rect rect = ZoneRect(zone);
            if (layout.Folded(zone) && zone != GraphDockZone.Bottom)
            {
                DrawFoldedSide(zone, rect);
                return;
            }
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), Background.ToGame(), PanelBorder.ToGame(), 1);
            Rect bar = new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, PanelTitleHeight - 1f);
            DrawTabs(zone, bar);
            if (layout.Folded(zone)) return;
            GraphPanel? active = layout.Active(zone);
            if (active != null)
                DrawPanelContents(active.Value, new Rect(rect.x, rect.y + PanelTitleHeight, rect.width, rect.height - PanelTitleHeight));
        }

        /// <summary>The zone's title bar: one tab per panel (pressed to show, dragged to dock elsewhere) and the fold button.</summary>
        private void DrawTabs(GraphDockZone zone, Rect bar)
        {
            Widgets.DrawBoxSolid(bar.ToGame(), TitleBackground.ToGame());
            IReadOnlyList<GraphPanel> panels = layout.Panels(zone);
            int active = layout.Tab(zone);
            float available = bar.width - FoldButtonWidth - 4f;
            float x = bar.x;
            for (int i = 0; i < panels.Count; i++)
            {
                string title = PanelTitle(panels[i]);
                float width = panels.Count == 1 ? available : Mathf.Min(Text.CalcSize(title).x + 24f, available / panels.Count);
                Rect tab = new Rect(x, bar.y, width, bar.height);
                x += width + 2f;
                if (i == active && panels.Count > 1)
                    Widgets.DrawBoxSolid(tab.ToGame(), new Color(0.2f, 0.23f, 0.24f).ToGame());
                if (Mouse.IsOver(tab.ToGame()) && draggedPanel == null) Widgets.DrawHighlight(tab.ToGame());
                GUI.color = (i == active ? Color.white : MutedText).ToGame();
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(tab.x + 8f, tab.y, tab.width - 10f, tab.height).ToGame(), title.Truncate(tab.width - 12f));
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white.ToGame();
                TooltipHandler.TipRegion(tab.ToGame(), "HDG_Panel_DragHint".Translate());
                Event current = Event.current;
                if (current.type == EventType.MouseDown && current.button == 0 && Mouse.IsOver(tab.ToGame()))
                {
                    SetActiveTab(zone, i);
                    pressedPanel = panels[i];
                    pressPoint = current.mousePosition.ToNative();
                    current.Use();
                }
            }
            Rect fold = new Rect(bar.xMax - FoldButtonWidth, bar.y, FoldButtonWidth, bar.height);
            if (Widgets.ButtonText(fold.ToGame(), layout.Folded(zone) ? "+" : "-", drawBackground: false))
                SetFolded(zone, !layout.Folded(zone));
            TooltipHandler.TipRegion(fold.ToGame(), (layout.Folded(zone) ? "HDG_Panel_Unfold" : "HDG_Panel_Fold").Translate());
        }

        /// <summary>A folded side zone: a narrow strip with its titles written down it; clicking it unfolds.</summary>
        private void DrawFoldedSide(GraphDockZone zone, Rect rect)
        {
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), TitleBackground.ToGame(), PanelBorder.ToGame(), 1);
            if (Mouse.IsOver(rect.ToGame())) Widgets.DrawHighlight(rect.ToGame());
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(rect.x, rect.y + 2f, rect.width, 22f).ToGame(), "+");
            float y = rect.y + 30f;
            foreach (GraphPanel panel in layout.Panels(zone))
            {
                string title = PanelTitle(panel);
                float length = Text.CalcSize(title).x + 16f;
                // Written top to bottom: the label is laid out horizontally and turned a quarter.
                Vector2 pivot = new Vector2(rect.center.X, y + length * 0.5f);
                UnityEngine.Matrix4x4 saved = GUI.matrix;
                UI.RotateAroundPivot(90f, pivot.ToGame());
                Widgets.Label(new Rect(pivot.X - length * 0.5f, pivot.Y - 11f, length, 22f).ToGame(), title);
                GUI.matrix = saved;
                y += length + 6f;
            }
            Text.Anchor = TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(rect.ToGame(), "HDG_Panel_Unfold".Translate());
            if (Widgets.ButtonInvisible(rect.ToGame())) SetFolded(zone, false);
        }

        // ---------------------------------------------------------------- splitters

        private Rect SplitterRect(GraphDockZone zone)
        {
            Rect rect = ZoneRect(zone);
            if (layout.Panels(zone).Count == 0 || layout.Folded(zone)) return default;
            switch (zone)
            {
                case GraphDockZone.Left: return new Rect(rect.xMax, rect.y, SplitterWidth, rect.height);
                case GraphDockZone.Right: return new Rect(rect.x - SplitterWidth, rect.y, SplitterWidth, rect.height);
                default: return new Rect(rect.x, rect.y - SplitterWidth, rect.width, SplitterWidth);
            }
        }

        private void DrawSplitters()
        {
            Event current = Event.current;
            foreach (GraphDockZone zone in GraphModdingLayout.Zones)
            {
                Rect splitter = SplitterRect(zone);
                if (splitter.width <= 0f) continue;
                bool hot = resizing == zone || Mouse.IsOver(splitter.ToGame()) && draggedPanel == null;
                if (hot)
                {
                    Rect grip = zone == GraphDockZone.Bottom
                        ? new Rect(splitter.x, splitter.center.Y - 1.5f, splitter.width, 3f)
                        : new Rect(splitter.center.X - 1.5f, splitter.y, 3f, splitter.height);
                    Widgets.DrawBoxSolid(grip.ToGame(), new Color(0.55f, 0.6f, 0.62f, 0.8f).ToGame());
                }
                if (current.type == EventType.MouseDown && current.button == 0 && Mouse.IsOver(splitter.ToGame()))
                {
                    resizing = zone;
                    current.Use();
                }
            }
            if (resizing != null && current.type == EventType.MouseDrag)
            {
                GraphDockZone zone = resizing.Value;
                float delta = zone == GraphDockZone.Left ? current.delta.x : zone == GraphDockZone.Right ? -current.delta.x : -current.delta.y;
                // Start from the drawn size, so dragging a zone that is held at its limit moves at once.
                float drawn = zone == GraphDockZone.Bottom ? ZoneRect(zone).height : ZoneRect(zone).width;
                ResizeZone(zone, drawn + delta, save: false);
                current.Use();
            }
        }

        /// <summary>Largest size <paramref name="zone"/> can take with the other zones as they are.</summary>
        public float MaxZoneSize(GraphDockZone zone)
        {
            if (zone == GraphDockZone.Bottom) return body.height - MinCentreHeight - SplitterWidth;
            GraphDockZone other = zone == GraphDockZone.Left ? GraphDockZone.Right : GraphDockZone.Left;
            float otherWidth = ZoneRect(other).width;
            return body.width - MinCentreWidth - otherWidth - (otherWidth > 0f ? 2f : 1f) * SplitterWidth;
        }

        /// <summary>Resizes a zone as its splitter does, kept between its minimum and what leaves the preview room.</summary>
        public void ResizeZone(GraphDockZone zone, float size, bool save = true)
        {
            float min = GraphModdingLayout.MinSize(zone);
            layout.SetSize(zone, Mathf.Clamp(size, min, Mathf.Max(min, MaxZoneSize(zone))));
            if (save) GraphModdingLayout.Save();
        }

        public void SetFolded(GraphDockZone zone, bool folded)
        {
            layout.SetFolded(zone, folded);
            GraphModdingLayout.Save();
        }

        public void SetActiveTab(GraphDockZone zone, int index)
        {
            if (layout.Tab(zone) == index) return;
            layout.SetTab(zone, index);
            GraphModdingLayout.Save();
        }

        // ---------------------------------------------------------------- dragging panels

        /// <summary>Where a panel dragged onto <paramref name="zone"/> must be released: the zone, or a strip at the edge when it is empty.</summary>
        private Rect DropRect(GraphDockZone zone)
        {
            Rect rect = ZoneRect(zone);
            if (rect.width > 0f && rect.height > 0f) return rect;
            float upper = (layout.Panels(GraphDockZone.Bottom).Count > 0 ? ZoneRect(GraphDockZone.Bottom).y - SplitterWidth : body.yMax) - body.y;
            switch (zone)
            {
                case GraphDockZone.Left: return new Rect(body.x, body.y, EmptySideTarget, upper);
                case GraphDockZone.Right: return new Rect(body.xMax - EmptySideTarget, body.y, EmptySideTarget, upper);
                default: return new Rect(body.x, body.yMax - EmptyBottomTarget, body.width, EmptyBottomTarget);
            }
        }

        /// <summary>Centre of a zone's drop target, for dragging a panel there.</summary>
        public Vector2 DropPoint(GraphDockZone zone) => DropRect(zone).center;

        private GraphDockZone? ZoneAt(Vector2 point)
        {
            // Empty zones' edge strips come first so they can be reached over the preview.
            foreach (GraphDockZone zone in GraphModdingLayout.Zones)
                if (layout.Panels(zone).Count == 0 && DropRect(zone).Contains(point)) return zone;
            foreach (GraphDockZone zone in GraphModdingLayout.Zones)
                if (layout.Panels(zone).Count > 0 && DropRect(zone).Contains(point)) return zone;
            return null;
        }

        private void HandlePanelDrag()
        {
            Event current = Event.current;
            Vector2 mouse = simulatedDragPoint ?? current.mousePosition.ToNative();
            if (pressedPanel != null && draggedPanel == null && simulatedDragPoint == null)
            {
                if (current.rawType == EventType.MouseUp) pressedPanel = null;
                else if (current.type == EventType.MouseDrag && Vector2.Distance(mouse, pressPoint) > DragThreshold)
                    draggedPanel = pressedPanel;
            }
            if (draggedPanel == null) return;
            dropZone = ZoneAt(mouse);
            if (simulatedDragPoint == null)
            {
                if (current.type == EventType.MouseDrag) current.Use();
                if (current.rawType == EventType.MouseUp)
                {
                    Drop();
                    return;
                }
            }
            DrawDropTargets(mouse);
        }

        private void Drop()
        {
            if (draggedPanel != null && dropZone != null && dropZone != layout.ZoneOf(draggedPanel.Value))
            {
                layout.Move(draggedPanel.Value, dropZone.Value);
                GraphModdingLayout.Save();
            }
            draggedPanel = null;
            pressedPanel = null;
            dropZone = null;
            simulatedDragPoint = null;
        }

        /// <summary>Every zone the panel can go to is outlined; the one under the mouse is filled.</summary>
        private void DrawDropTargets(Vector2 mouse)
        {
            foreach (GraphDockZone zone in GraphModdingLayout.Zones)
            {
                Rect rect = DropRect(zone);
                bool target = zone == dropZone;
                Color fill = new Color(DropHighlight.r, DropHighlight.g, DropHighlight.b, target ? 0.28f : 0.06f);
                Widgets.DrawBoxSolidWithOutline(rect.ToGame(), fill.ToGame(),
                    new Color(DropHighlight.r, DropHighlight.g, DropHighlight.b, target ? 1f : 0.45f).ToGame(), target ? 3 : 1);
            }
            string title = PanelTitle(draggedPanel.Value);
            Vector2 size = Text.CalcSize(title).ToNative() + new Vector2(16f, 6f);
            Rect label = new Rect(mouse.X + 12f, mouse.Y + 8f, size.X, size.Y);
            Widgets.DrawBoxSolidWithOutline(label.ToGame(), TitleBackground.ToGame(), DropHighlight.ToGame(), 1);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(label.ToGame(), title);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>Drags <paramref name="panel"/>'s title to <paramref name="point"/> (window coordinates) and holds it there.</summary>
        public void SimulateDrag(GraphPanel panel, Vector2 point)
        {
            pressedPanel = panel;
            draggedPanel = panel;
            simulatedDragPoint = point;
        }

        /// <summary>Releases a <see cref="SimulateDrag"/> as the mouse button would.</summary>
        public void EndSimulatedDrag()
        {
            if (simulatedDragPoint != null) dropZone = ZoneAt(simulatedDragPoint.Value);
            Drop();
        }

        /// <summary>Docks a panel in another zone as a drag and drop does.</summary>
        public void MovePanel(GraphPanel panel, GraphDockZone zone)
        {
            layout.Move(panel, zone);
            GraphModdingLayout.Save();
        }

        /// <summary>Back to the fixed layout: parts tree left, stats right, catalog along the bottom.</summary>
        public void ResetLayout()
        {
            layout.Reset();
            draggedPanel = null;
            pressedPanel = null;
            resizing = null;
            GraphModdingLayout.Save();
        }

        private void DrawHeaderExtras(ref float x, Rect header)
        {
            Rect reset = new Rect(x - 130f, header.y + 2f, 130f, 28f);
            x = reset.x - 6f;
            bool changed = !layout.IsDefault;
            if (Widgets.ButtonText(reset.ToGame(), "HDG_Button_ResetLayout".Translate(), active: changed) && changed) ResetLayout();
            TooltipHandler.TipRegion(reset.ToGame(), "HDG_Button_ResetLayout_Desc".Translate());
        }
    }
}
