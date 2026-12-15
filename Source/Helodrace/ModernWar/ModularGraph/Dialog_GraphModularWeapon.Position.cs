using System;
using System.Collections.Generic;
using UnityEngine;
using RimWorld;
using Verse;
using Verse.Sound;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    public sealed partial class Dialog_GraphModularWeapon
    {
        private const float PositionBarHeight = 32f;
        private Rect positionBarRect;

        private GraphPartNode SelectedAdjustableNode
        {
            get
            {
                if (selectedSlot == null || selectedSlot == AmmoSlot) return null;
                GraphPartNode node = comp.Assembly.InSlot(selectedSlot);
                return node != null && node.IsAdjustable ? node : null;
            }
        }

        /// <summary>The selected part when it can slide along its rail or tube, or clamp onto another rail.</summary>
        private GraphPartNode SelectedPositionNode
        {
            get
            {
                if (selectedSlot == null || selectedSlot == AmmoSlot) return null;
                GraphPartNode node = comp.Assembly.InSlot(selectedSlot);
                if (node == null) return null;
                return node.IsAdjustable || comp.RailChoices(selectedSlot).Count > 1 ? node : null;
            }
        }

        private bool PositionBarVisible => !exploded && SelectedPositionNode != null;
        private float PositionBarReserve => PositionBarVisible ? PositionBarHeight + 6f : 0f;

        /// <summary>Draws discrete rail notches or stock-tube detents along the parent's track on the rifle preview.</summary>
        private void DrawPositionOverlay()
        {
            if (exploded) return;
            GraphPartNode node = SelectedAdjustableNode;
            if (node == null) return;
            GraphLinkState pos = node.PositionLink;
            if (pos == null || !pos.socket.Adjustable) return;

            GraphSocket socket = pos.socket;
            Vector2 parentOrigin = pos.provider.shift + InspectShiftOf(pos.provider) + socket.point.Value;
            Vector2 startCanvas = parentOrigin + new Vector2(socket.minStep * socket.stepPixels, 0f);
            Vector2 endCanvas = parentOrigin + new Vector2(socket.maxStep * socket.stepPixels, 0f);
            Vector2 startScreen = ToScreen(startCanvas);
            Vector2 endScreen = ToScreen(endCanvas);

            Color trackColor = new Color(0.75f, 0.85f, 0.9f, 0.55f);
            Widgets.DrawLine(startScreen.ToGame(), endScreen.ToGame(), trackColor.ToGame(), 2f);

            if (socket.isStockTube)
            {
                for (int s = socket.minStep; s <= socket.maxStep; s++)
                {
                    Vector2 p = ToScreen(parentOrigin + new Vector2(s * socket.stepPixels, 0f));
                    bool current = s == node.step;
                    float r = current ? 5f : 3.5f;
                    Color fill = current ? HighlightSelected : new Color(0.2f, 0.25f, 0.28f, 0.9f);
                    Color rim = current ? Color.white : new Color(0.75f, 0.85f, 0.9f, 0.8f);
                    Widgets.DrawBoxSolidWithOutline(new Rect(p.X - r, p.Y - r, r * 2f, r * 2f).ToGame(),
                        fill.ToGame(), rim.ToGame(), 1);
                }
                return;
            }

            // Picatinny rail notches: highlight this part's occupied slots, other parts' slots, and free slots.
            bool hasTrack = node.CurrentTrackRange(out string track, out int myStart, out int myEnd);
            var blockedSlots = new HashSet<int>();
            if (hasTrack)
            {
                foreach (GraphPartNode other in comp.Assembly.Supported)
                {
                    if (other == node) continue;
                    if (!other.CurrentTrackRange(out string oTrack, out int oStart, out int oEnd) || oTrack != track) continue;
                    for (int t = oStart; t <= oEnd; t++) blockedSlots.Add(t);
                }
            }
            for (int s = socket.minStep; s <= socket.maxStep; s++)
            {
                int trackIdx = socket.trackOriginStep + s;
                Vector2 p = ToScreen(parentOrigin + new Vector2(s * socket.stepPixels, 0f));
                bool mine = hasTrack && trackIdx >= myStart && trackIdx <= myEnd;
                bool other = !mine && blockedSlots.Contains(trackIdx);
                Color tick = mine ? HighlightSelected : other ? BadText : new Color(0.75f, 0.85f, 0.9f, 0.65f);
                float halfH = mine ? 6f : 4f;
                Widgets.DrawLine(new Vector2(p.X, p.Y - halfH).ToGame(), new Vector2(p.X, p.Y + halfH).ToGame(),
                    tick.ToGame(), mine ? 2.5f : 1.5f);
            }
            // The rail slots the part's screws sit in.
            foreach (int screw in pos.link.ScrewSlots(socket.stepPixels))
            {
                Vector2 p = ToScreen(parentOrigin + new Vector2((node.step + screw) * socket.stepPixels, 0f));
                Widgets.DrawBoxSolidWithOutline(new Rect(p.X - 3.5f, p.Y - 3.5f, 7f, 7f).ToGame(),
                    HighlightSelected.ToGame(), Color.white.ToGame(), 1);
            }
        }

        /// <summary>Discrete rail-slot / stock-tube position fine-tuning bar above the preview status bar.</summary>
        private void DrawPositionBar(Rect area)
        {
            if (!PositionBarVisible)
            {
                positionBarRect = default;
                return;
            }
            GraphPartNode node = SelectedPositionNode;
            GraphLinkState pos = node.PositionLink;
            GraphSocket socket = pos.socket;
            node.StepBounds(out int minStep, out int maxStep);
            int total = maxStep - minStep + 1;
            List<GraphLinkState> rails = comp.RailChoices(selectedSlot);
            bool slides = node.IsAdjustable && total > 1;
            if (!slides && rails.Count <= 1)
            {
                positionBarRect = default;
                return;
            }

            positionBarRect = new Rect(8f, area.height - 30f - 4f - PositionBarHeight, area.width - 16f, PositionBarHeight);
            Widgets.DrawBoxSolidWithOutline(positionBarRect.ToGame(),
                new Color(0.06f, 0.075f, 0.085f, 0.93f).ToGame(),
                new Color(0.85f, 0.72f, 0.25f, 0.85f).ToGame(), 1);

            float pad = 4f;
            float innerY = positionBarRect.y + 4f;
            float innerH = positionBarRect.height - 8f;

            // Left label: part name + discrete step/position readout.
            string readout = !slides ? RailName(socket.railTrack, node.def.slot)
                : socket.isStockTube
                ? "HDG_Position_Stock".Translate(1 + (maxStep - node.step), total).ToString()
                : "HDG_Position_Rail".Translate(1 + (node.step - minStep), total).ToString();
            string label = node.def.LabelCap + " — " + readout;

            bool wrap = Text.WordWrap;
            Text.WordWrap = false;
            Text.Font = GameFont.Tiny;
            float labelW = Mathf.Clamp(Text.CalcSize(label).x + 12f, 140f, positionBarRect.width * 0.42f);
            Rect labelRect = new Rect(positionBarRect.x + 8f, innerY, labelW, innerH);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = SelectedTint.ToGame();
            Widgets.Label(labelRect.ToGame(), label.Truncate(labelW));
            GUI.color = Color.white.ToGame();

            // Rail switch at the right end: the other rails the clamp fits (the receiver rail or the handguard's top rail).
            float right = positionBarRect.xMax - pad;
            if (rails.Count > 1)
            {
                string railLabel = "HDG_Position_RailSwitch".Translate(RailName(socket.railTrack, node.def.slot));
                float railW = Mathf.Max(80f, Text.CalcSize(railLabel).x + 14f);
                Rect railRect = new Rect(right - railW, innerY, railW, innerH);
                right = railRect.x - 4f;
                if (Widgets.ButtonText(railRect.ToGame(), railLabel)) OpenRailMenu(node, rails);
            }
            if (!slides)
            {
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
                Text.WordWrap = wrap;
                return;
            }

            // Reset button.
            int defaultStep = node.DefaultStep;
            string resetLabel = "HDG_Position_Reset".Translate();
            float resetW = Mathf.Max(54f, Text.CalcSize(resetLabel).x + 14f);
            Rect resetRect = new Rect(right - resetW, innerY, resetW, innerH);
            bool canReset = node.step != defaultStep && comp.Assembly.CanMoveToStep(node, defaultStep, out _);
            if (Widgets.ButtonText(resetRect.ToGame(), resetLabel, active: canReset) && canReset)
                SetSelectedPartStep(defaultStep);

            // Step rearward (◄) and forward (►) buttons flanking the discrete notch strip.
            float btnW = 24f;
            Rect prevRect = new Rect(labelRect.xMax + 4f, innerY, btnW, innerH);
            Rect nextRect = new Rect(resetRect.x - 4f - btnW, innerY, btnW, innerH);
            bool canPrev = node.step > minStep;
            bool canNext = node.step < maxStep;
            if (Widgets.ButtonText(prevRect.ToGame(), "◄", active: canPrev) && canPrev)
                SetSelectedPartStep(node.step - 1);
            if (Widgets.ButtonText(nextRect.ToGame(), "►", active: canNext) && canNext)
                SetSelectedPartStep(node.step + 1);

            // Discrete clickable notch/detent cells between prevRect and nextRect.
            Rect strip = new Rect(prevRect.xMax + 4f, innerY + 1f, nextRect.x - prevRect.xMax - 8f, innerH - 2f);
            if (strip.width >= 16f)
            {
                float gap = total > 20 ? 1f : 2f;
                float cellW = (strip.width - gap * (total - 1)) / total;
                for (int i = 0; i < total; i++)
                {
                    int stepVal = minStep + i;
                    Rect cell = new Rect(strip.x + i * (cellW + gap), strip.y, Mathf.Max(2f, cellW), strip.height);
                    bool active = stepVal == node.step;
                    GraphPartNode blocker = null;
                    bool movable = active || comp.Assembly.CanMoveToStep(node, stepVal, out blocker);
                    bool hovered = Mouse.IsOver(cell.ToGame());
                    Color fill = active ? HighlightSelected
                        : !movable ? new Color(0.55f, 0.2f, 0.18f, 0.85f)
                        : hovered ? HoverTint
                        : new Color(0.22f, 0.26f, 0.29f, 0.9f);
                    Widgets.DrawBoxSolid(cell.ToGame(), fill.ToGame());
                    if (!movable && blocker != null)
                        TooltipHandler.TipRegion(cell.ToGame(), "HDG_Position_BlockedBy".Translate(blocker.def.LabelCap));
                    else if (hovered)
                    {
                        string tip = socket.isStockTube
                            ? "HDG_Position_Stock".Translate(1 + (maxStep - stepVal), total).ToString()
                            : "HDG_Position_Rail".Translate(1 + (stepVal - minStep), total).ToString();
                        TooltipHandler.TipRegion(cell.ToGame(), tip);
                    }
                    Event ev = Event.current;
                    if (hovered && ((ev.type == EventType.MouseDown && ev.button == 0) || (ev.type == EventType.MouseDrag && ev.button == 0)))
                    {
                        if (stepVal != node.step) SetSelectedPartStep(stepVal);
                        ev.Use();
                    }
                }
            }

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Text.WordWrap = wrap;

            // Arrow keys nudge the selected adjustable part one notch at a time when no text field has focus.
            Event current = Event.current;
            if (current.type == EventType.KeyDown && GUIUtility.keyboardControl == 0)
            {
                if (current.keyCode == KeyCode.LeftArrow && canPrev)
                {
                    SetSelectedPartStep(node.step - 1);
                    current.Use();
                }
                else if (current.keyCode == KeyCode.RightArrow && canNext)
                {
                    SetSelectedPartStep(node.step + 1);
                    current.Use();
                }
            }
        }

        /// <summary>Offers the other rails the selected part clamps to; one without room for it is shown greyed out.</summary>
        private void OpenRailMenu(GraphPartNode node, List<GraphLinkState> rails)
        {
            var options = new List<FloatMenuOption>();
            string key = selectedSlot;
            foreach (GraphLinkState rail in rails)
            {
                int index = rail.link.RailIndex(rail.socket.type);
                if (index == node.railIndex) continue;
                string label = "HDG_Position_MoveToRail".Translate(RailName(rail.socket.railTrack, node.def.slot));
                var updated = new Dictionary<string, int>(comp.PartSteps);
                updated.Remove(key);
                updated[GraphWeaponPartDef.RailChoiceKey(key)] = index;
                GraphPartNode moved = GraphWeaponAssembly.Solve(comp.Parts, updated).InSlot(key);
                if (moved == null || moved.railIndex != index)
                    options.Add(new FloatMenuOption("HDG_Position_RailNoRoom".Translate(label), null));
                else
                    options.Add(new FloatMenuOption(label, () => SetSelectedPartRail(key, index)));
            }
            if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
        }

        private void SetSelectedPartRail(string key, int index)
        {
            PushUndo();
            if (!comp.TrySetPartRail(key, index))
            {
                if (undo.Count > 0) undo.RemoveAt(undo.Count - 1);
                return;
            }
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            AfterPartsChanged();
        }
    }
}
