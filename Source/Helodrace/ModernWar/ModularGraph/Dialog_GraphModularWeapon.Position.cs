using System;
using System.Collections.Generic;
using System.Linq;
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
        private const float RailRowHeight = 22f;
        private const float RailRowGap = 3f;
        private const float RailFaceLabelWidth = 96f;
        private const float RailControlHeight = 24f;
        private Rect positionBarRect;

        private static readonly Color RailSlotFree = new Color(0.2f, 0.235f, 0.26f, 0.95f);
        private static readonly Color RailPartColor = new Color(0.42f, 0.58f, 0.68f);
        private static readonly Color RailCoverColor = new Color(0.4f, 0.42f, 0.44f);
        private static readonly Color RailGhostGood = new Color(0.45f, 0.95f, 0.5f);
        private static readonly Color RailGhostBad = new Color(1f, 0.38f, 0.3f);

        /// <summary>Keep the rail map open while no rail part or rail is selected.</summary>
        private bool pinRailMap;

        private GraphRailMap railMap;
        private GraphWeaponAssembly railMapFor;
        private static readonly Dictionary<string, bool> railSlots = new Dictionary<string, bool>();

        private string railDragKey;
        private int railDragGrab;
        private Vector2 railDragFrom;
        private bool railDragging;
        private string railProbeKey;
        private bool railProbeOk;

        /// <summary>The rifle's rails and the parts clamped to them, rebuilt when the parts change.</summary>
        public GraphRailMap RailMap
        {
            get
            {
                GraphWeaponAssembly assembly = comp.Assembly;
                if (railMap == null || railMapFor != assembly)
                {
                    railMap = GraphRailMap.Build(assembly);
                    railMapFor = assembly;
                }
                return railMap;
            }
        }

        public bool PinRailMap { get => pinRailMap; set => pinRailMap = value; }

        private GraphPartNode SelectedAdjustableNode
        {
            get
            {
                if (selectedSlot == null || selectedSlot == AmmoSlot) return null;
                GraphPartNode node = comp.Assembly.InSlot(selectedSlot);
                return node != null && node.IsAdjustable ? node : null;
            }
        }

        /// <summary>A slot whose parts clamp onto a rail (a rail of its own, an optic, a magnifier, a carrying handle).</summary>
        private static bool IsRailSlot(string slot)
        {
            if (slot.NullOrEmpty()) return false;
            if (!railSlots.TryGetValue(slot, out bool rail))
            {
                rail = slot.StartsWith(GraphWeaponPartDef.RailSlotPrefix)
                    || DefDatabase<GraphWeaponPartDef>.AllDefs.Any(part => part.slot == slot && part.RailMounted);
                railSlots[slot] = rail;
            }
            return rail;
        }

        /// <summary>The rail map shows while a rail, a rail part or a slot for one is selected (or it is pinned).</summary>
        public bool RailMapVisible
        {
            get
            {
                if (exploded || RailMap.Empty) return false;
                if (pinRailMap) return true;
                if (selectedSlot == null || selectedSlot == AmmoSlot) return false;
                GraphPartNode node = comp.Assembly.InSlot(selectedSlot);
                return node != null ? node.def.RailMounted : IsRailSlot(RailSlotOf(selectedSlot));
            }
        }

        /// <summary>The stock-tube (or other non-rail) position bar shows for a selected part that slides but sits on no rail.</summary>
        private bool TubeBarVisible
        {
            get
            {
                if (exploded || RailMapVisible) return false;
                GraphPartNode node = SelectedAdjustableNode;
                return node != null && !node.def.RailMounted;
            }
        }

        private bool PositionBarVisible => RailMapVisible || TubeBarVisible;

        private float RailPanelHeight
        {
            get
            {
                int rows = Math.Max(1, RailMap.faces.Count);
                return 6f + rows * RailRowHeight + (rows - 1) * RailRowGap + 5f + RailControlHeight + 5f;
            }
        }

        private float PositionBarReserve => RailMapVisible ? RailPanelHeight + 6f : TubeBarVisible ? PositionBarHeight + 6f : 0f;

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

        /// <summary>The rail map, or the stock-tube position bar, above the preview status bar.</summary>
        private void DrawPositionBar(Rect area)
        {
            if (RailMapVisible) DrawRailPanel(area);
            else if (TubeBarVisible) DrawTubeBar(area);
            else
            {
                positionBarRect = default;
                railDragKey = null;
            }
        }

        // ---------------------------------------------------------------- rail map

        /// <summary>
        /// Every rail on the rifle, one row per face (top, side, bottom) laid out along the rifle, with the parts on them drawn
        /// where they clamp and how far their bodies reach. A part is selected by clicking it, slid by dragging it along its
        /// rail and moved by dropping it on another rail; an empty stretch of rail offers the parts for that rail.
        /// </summary>
        private void DrawRailPanel(Rect area)
        {
            GraphRailMap map = RailMap;
            float height = RailPanelHeight;
            positionBarRect = new Rect(8f, area.height - 30f - 4f - height, area.width - 16f, height);
            Widgets.DrawBoxSolidWithOutline(positionBarRect.ToGame(),
                new Color(0.06f, 0.075f, 0.085f, 0.94f).ToGame(),
                new Color(0.85f, 0.72f, 0.25f, 0.85f).ToGame(), 1);

            GraphPartNode selected = selectedSlot == null ? null : comp.Assembly.InSlot(selectedSlot);
            string selectedRail = selected == null && selectedSlot != null && RailSlotOf(selectedSlot).StartsWith(GraphWeaponPartDef.RailSlotPrefix)
                ? RailSlotOf(selectedSlot) : null;

            float stripX = positionBarRect.x + 8f + RailFaceLabelWidth;
            float stripW = positionBarRect.xMax - 8f - stripX;
            float span = Mathf.Max(1f, map.toX - map.fromX);
            float scale = stripW / span;
            float ToStrip(float canvasX) => stripX + (canvasX - map.fromX) * scale;
            float ToCanvas(float x) => map.fromX + (x - stripX) / scale;

            Event ev = Event.current;
            Vector2 mouse = ev.mousePosition.ToNative();
            bool wrap = Text.WordWrap;
            Text.WordWrap = false;
            Text.Font = GameFont.Tiny;

            var rows = new Dictionary<string, Rect>();
            float y = positionBarRect.y + 6f;
            foreach (string face in map.faces)
            {
                Rect row = new Rect(positionBarRect.x + 6f, y, positionBarRect.width - 12f, RailRowHeight);
                rows[face] = row;
                y += RailRowHeight + RailRowGap;
                bool faceSelected = selectedRail != null && selectedRail.EndsWith("_" + face);
                Widgets.DrawBoxSolid(row.ToGame(), (faceSelected ? new Color(0.2f, 0.2f, 0.14f) : new Color(0.1f, 0.115f, 0.125f)).ToGame());
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = (faceSelected ? SelectedTint : MutedText).ToGame();
                Widgets.Label(new Rect(row.x + 4f, row.y, RailFaceLabelWidth - 6f, row.height).ToGame(), ("HDG_RailFace_" + face).Translate());
                GUI.color = Color.white.ToGame();

                // The rails along this face, slot by slot.
                foreach (GraphRailTrack track in map.TracksOn(face))
                {
                    for (int slot = track.first; slot <= track.last; slot++)
                    {
                        float x0 = ToStrip(track.SlotX(slot) - track.stepPixels * 0.5f);
                        float x1 = ToStrip(track.SlotX(slot) + track.stepPixels * 0.5f);
                        Rect cell = new Rect(x0 + 0.5f, row.y + 5f, Mathf.Max(1f, x1 - x0 - 1f), row.height - 10f);
                        Widgets.DrawBoxSolid(cell.ToGame(), RailSlotFree.ToGame());
                    }
                    Rect trackRect = new Rect(ToStrip(track.FromX), row.y, ToStrip(track.ToX) - ToStrip(track.FromX), row.height);
                    if (railDragKey == null && Mouse.IsOver(trackRect.ToGame()))
                        TooltipHandler.TipRegion(trackRect.ToGame(), "HDG_RailMap_TrackTip".Translate(RailName(track.track, ""),
                            1 + track.SlotAt(ToCanvas(mouse.X)) - track.first, track.last - track.first + 1));
                }

                // The parts on it: the body faint, the clamp solid, the name over both.
                foreach (GraphRailMount mount in map.MountsOn(face))
                {
                    bool isSelected = selected == mount.node;
                    bool dragged = railDragging && railDragKey == mount.node.Key;
                    Rect block = new Rect(ToStrip(mount.fromX), row.y + 2f, ToStrip(mount.toX) - ToStrip(mount.fromX), row.height - 4f);
                    bool hovered = railDragKey == null && Mouse.IsOver(block.ToGame());
                    Color tint = isSelected ? HighlightSelected : mount.node.def.railCover ? RailCoverColor : RailPartColor;
                    if (hovered && !isSelected) tint = HoverTint;
                    float alpha = dragged ? 0.35f : 1f;
                    Widgets.DrawBoxSolid(block.ToGame(), new Color(tint.r, tint.g, tint.b, 0.28f * alpha).ToGame());
                    float c0 = ToStrip(mount.track.SlotX(mount.start) - mount.track.stepPixels * 0.5f);
                    float c1 = ToStrip(mount.track.SlotX(mount.end) + mount.track.stepPixels * 0.5f);
                    Widgets.DrawBoxSolid(new Rect(c0 + 0.5f, row.y + 5f, c1 - c0 - 1f, row.height - 10f).ToGame(),
                        new Color(tint.r, tint.g, tint.b, 0.95f * alpha).ToGame());
                    GUI.color = new Color(tint.r, tint.g, tint.b, alpha).ToGame();
                    Widgets.DrawBox(block.ToGame());
                    Text.Anchor = TextAnchor.MiddleCenter;
                    string name = mount.node.def.LabelCap.ToString();
                    Rect nameRect = new Rect(block.x + 2f, block.y, Mathf.Max(0f, block.width - 4f), block.height);
                    if (isSelected && !dragged)
                    {
                        // Dark on the gold of the selection.
                        GUI.color = new Color(0.08f, 0.07f, 0.03f).ToGame();
                        Widgets.Label(nameRect.ToGame(), name.Truncate(nameRect.width));
                    }
                    else
                    {
                        GUI.color = new Color(0.92f, 0.94f, 0.95f, alpha).ToGame();
                        DrawOutlinedLabel(nameRect, name.Truncate(nameRect.width));
                    }
                    GUI.color = Color.white.ToGame();
                    if (hovered)
                    {
                        hoveredPart = mount.node.def;
                        TooltipHandler.TipRegion(block.ToGame(), mount.node.def.LabelCap + "\n" + RailSlotsText(mount.node)
                            + "\n\n" + "HDG_RailMap_PartHint".Translate());
                    }
                    if (railDragKey == null && ev.type == EventType.MouseDown && ev.button == 0 && block.Contains(mouse))
                    {
                        selectedSlot = mount.node.Key;
                        railDragKey = mount.node.Key;
                        railDragGrab = mount.track.SlotAt(ToCanvas(mouse.X)) - mount.start;
                        railDragFrom = mouse;
                        railDragging = false;
                        railProbeKey = null;
                        ev.Use();
                    }
                }

                // An empty stretch of rail offers the parts for it.
                if (railDragKey == null && ev.type == EventType.MouseDown && ev.button == 0 && row.Contains(mouse) && mouse.X >= stripX)
                {
                    GraphRailTrack track = map.TrackAt(face, ToCanvas(mouse.X));
                    string offer = track == null ? null : RailSlotForTrack(track);
                    if (offer != null)
                    {
                        selectedSlot = offer;
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                        ev.Use();
                    }
                }
            }

            DrawRailDrag(map, rows, ToStrip, ToCanvas, mouse);
            DrawRailControls(selected, selectedRail);

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Text.WordWrap = wrap;
            HandleArrowKeys(selected);
        }

        /// <summary>The part being dragged: a ghost where it would land (green with room, red without), dropped on release.</summary>
        private void DrawRailDrag(GraphRailMap map, Dictionary<string, Rect> rows, Func<float, float> toStrip, Func<float, float> toCanvas, Vector2 mouse)
        {
            if (railDragKey == null) return;
            Event ev = Event.current;
            GraphPartNode node = comp.Assembly.InSlot(railDragKey);
            if (node == null)
            {
                railDragKey = null;
                return;
            }
            if (!railDragging && ev.type == EventType.MouseDrag && Vector2.Distance(mouse, railDragFrom) > 4f) railDragging = true;
            if (ev.type == EventType.MouseDrag) ev.Use();

            GraphRailOption target = null;
            int step = 0;
            bool ok = false;
            if (railDragging && RailDropTarget(map, rows, toCanvas, node, mouse, out target, out step))
            {
                ok = RailMoveFits(node, target, step);
                target.state.RailRange(step, out _, out int start, out int end);
                GraphRailTrack track = map.tracks.First(t => t.track == target.Track);
                float from = track.SlotX(start) - track.stepPixels * 0.5f, to = track.SlotX(end) + track.stepPixels * 0.5f;
                if (target.state.BodyRange(step, out float bodyFrom, out float bodyTo))
                {
                    from = Mathf.Min(from, bodyFrom);
                    to = Mathf.Max(to, bodyTo);
                }
                Rect row = rows[track.face];
                Rect ghost = new Rect(toStrip(from), row.y + 1f, toStrip(to) - toStrip(from), row.height - 2f);
                Color edge = ok ? RailGhostGood : RailGhostBad;
                Widgets.DrawBoxSolid(ghost.ToGame(), new Color(edge.r, edge.g, edge.b, 0.22f).ToGame());
                GUI.color = edge.ToGame();
                Widgets.DrawBox(ghost.ToGame(), 2);
                Text.Anchor = TextAnchor.MiddleCenter;
                string label = node.def.LabelCap.ToString();
                DrawOutlinedLabel(ghost, label.Truncate(Mathf.Max(0f, ghost.width - 4f)));
                GUI.color = Color.white.ToGame();
                if (!ok) TooltipHandler.TipRegion(ghost.ToGame(), "HDG_RailMap_NoRoom".Translate(node.def.LabelCap, RailName(target.Track, "")));
            }
            if (ev.rawType == EventType.MouseUp && ev.button == 0)
            {
                string key = railDragKey;
                bool wasDragging = railDragging;
                railDragKey = null;
                railDragging = false;
                if (wasDragging && target != null)
                {
                    if (ok) MovePartToRail(key, target, step);
                    else SoundDefOf.ClickReject.PlayOneShotOnCamera();
                }
                if (ev.type == EventType.MouseUp) ev.Use();
            }
        }

        /// <summary>The rail and step under the mouse for the dragged part, keeping hold of it where it was grabbed.</summary>
        private bool RailDropTarget(GraphRailMap map, Dictionary<string, Rect> rows, Func<float, float> toCanvas, GraphPartNode node,
            Vector2 mouse, out GraphRailOption target, out int step)
        {
            target = null;
            step = 0;
            string face = null;
            float best = float.MaxValue;
            foreach (KeyValuePair<string, Rect> row in rows)
            {
                float gap = mouse.Y < row.Value.y ? row.Value.y - mouse.Y : mouse.Y > row.Value.yMax ? mouse.Y - row.Value.yMax : 0f;
                if (gap < best)
                {
                    best = gap;
                    face = row.Key;
                }
            }
            if (face == null) return false;
            float canvasX = toCanvas(mouse.X);
            GraphRailTrack track = map.TrackAt(face, canvasX);
            if (track == null) return false;
            List<GraphRailOption> options = comp.RailOptions(node.Key);
            target = options.FirstOrDefault(option => option.Track == track.track && CompGraphModularWeapon.IsCurrentRail(node, option))
                ?? options.FirstOrDefault(option => option.Track == track.track);
            if (target == null)
            {
                // The part does not clamp to this rail at all: show it red where it is.
                return false;
            }
            step = target.StepForTrackStart(track.SlotAt(canvasX) - railDragGrab);
            return true;
        }

        /// <summary>Whether the part lands on <paramref name="target"/> at <paramref name="step"/>; remembered while the ghost stays put.</summary>
        private bool RailMoveFits(GraphPartNode node, GraphRailOption target, int step)
        {
            if (CompGraphModularWeapon.IsCurrentRail(node, target))
                return step == node.step || comp.Assembly.CanMoveToStep(node, step, out _);
            string probe = node.Key + "|" + target.def.defName + "|" + target.railIndex + "|" + step;
            if (probe != railProbeKey)
            {
                railProbeKey = probe;
                railProbeOk = comp.PlanRailMove(node.Key, target, step, out _, out _);
            }
            return railProbeOk;
        }

        /// <summary>The selected part's name and place, and buttons to nudge it, put it back or send it to another rail.</summary>
        private void DrawRailControls(GraphPartNode node, string selectedRail)
        {
            float innerY = positionBarRect.yMax - 5f - RailControlHeight;
            Rect line = new Rect(positionBarRect.x + 8f, innerY, positionBarRect.width - 16f, RailControlHeight);
            Text.Anchor = TextAnchor.MiddleLeft;
            if (node == null || !node.def.RailMounted)
            {
                GUI.color = MutedText.ToGame();
                string hint = selectedRail != null
                    ? "HDG_RailMap_RailHint".Translate(("HDG_Slot_" + selectedRail).Translate()).ToString()
                    : "HDG_RailMap_Hint".Translate().ToString();
                Widgets.Label(line.ToGame(), hint.Truncate(line.width));
                GUI.color = Color.white.ToGame();
                return;
            }

            float right = line.xMax;
            // Another rail: a menu of the rails the part clamps to, those without room greyed out.
            List<GraphRailOption> options = comp.RailOptions(node.Key);
            if (options.Count > 1)
            {
                string railLabel = "HDG_Position_RailSwitch".Translate(RailName(node.PositionLink.socket.railTrack, node.def.slot));
                float railW = Mathf.Max(90f, Text.CalcSize(railLabel).x + 16f);
                Rect railRect = new Rect(right - railW, line.y, railW, line.height);
                right = railRect.x - 4f;
                if (Widgets.ButtonText(railRect.ToGame(), railLabel)) OpenRailMenu(node, options);
                TooltipHandler.TipRegion(railRect.ToGame(), "HDG_RailMap_SwitchTip".Translate());
            }
            if (node.IsAdjustable)
            {
                node.StepBounds(out int minStep, out int maxStep);
                int defaultStep = node.DefaultStep;
                string resetLabel = "HDG_Position_Reset".Translate();
                float resetW = Mathf.Max(54f, Text.CalcSize(resetLabel).x + 14f);
                Rect resetRect = new Rect(right - resetW, line.y, resetW, line.height);
                bool canReset = node.step != defaultStep && comp.Assembly.CanMoveToStep(node, defaultStep, out _);
                if (Widgets.ButtonText(resetRect.ToGame(), resetLabel, active: canReset) && canReset)
                    SetSelectedPartStep(defaultStep);
                Rect nextRect = new Rect(resetRect.x - 4f - 24f, line.y, 24f, line.height);
                Rect prevRect = new Rect(nextRect.x - 2f - 24f, line.y, 24f, line.height);
                right = prevRect.x - 6f;
                bool canPrev = node.step > minStep && comp.Assembly.CanMoveToStep(node, node.step - 1, out _);
                bool canNext = node.step < maxStep && comp.Assembly.CanMoveToStep(node, node.step + 1, out _);
                if (Widgets.ButtonText(prevRect.ToGame(), "◄", active: canPrev) && canPrev)
                    SetSelectedPartStep(node.step - 1);
                if (Widgets.ButtonText(nextRect.ToGame(), "►", active: canNext) && canNext)
                    SetSelectedPartStep(node.step + 1);
            }
            string label = node.def.LabelCap + " — " + RailSlotsText(node);
            GUI.color = SelectedTint.ToGame();
            Rect labelRect = new Rect(line.x, line.y, Mathf.Max(0f, right - line.x), line.height);
            Widgets.Label(labelRect.ToGame(), label.Truncate(labelRect.width));
            GUI.color = Color.white.ToGame();
        }

        /// <summary>Arrow keys nudge the selected part one notch at a time when no text field has focus.</summary>
        private void HandleArrowKeys(GraphPartNode node)
        {
            Event current = Event.current;
            if (node == null || !node.IsAdjustable || current.type != EventType.KeyDown || GUIUtility.keyboardControl != 0) return;
            node.StepBounds(out int minStep, out int maxStep);
            if (current.keyCode == KeyCode.LeftArrow && node.step > minStep)
            {
                SetSelectedPartStep(node.step - 1);
                current.Use();
            }
            else if (current.keyCode == KeyCode.RightArrow && node.step < maxStep)
            {
                SetSelectedPartStep(node.step + 1);
                current.Use();
            }
        }

        /// <summary>The slot whose parts clamp to <paramref name="track"/>: the handguard rail of that face, or the optic on the receiver.</summary>
        private string RailSlotForTrack(GraphRailTrack track)
        {
            string railSlot = GraphWeaponPartDef.RailSlotPrefix + "handguard_" + track.face;
            if (track.track.StartsWith("hg_") && comp.Frame.AvailableParts.Any(part => part.slot == railSlot)) return railSlot;
            // Elsewhere (the receiver rail), the sight first, then whatever else clamps there.
            foreach (GraphWeaponPartDef part in comp.Frame.AvailableParts.OrderBy(part => part.slot == "optic" ? 0 : 1))
            {
                GraphPartLink link = part.PositionLink;
                if (link == null || !link.RailMount || part.SharesRail) continue;
                foreach (GraphPartNode provider in comp.Assembly.Supported)
                    foreach (GraphSocket socket in provider.def.sockets)
                        if (socket.railTrack == track.track && link.RailIndex(socket.type) >= 0) return part.slot;
            }
            return null;
        }

        private static void DrawOutlinedLabel(Rect rect, string text)
        {
            UnityEngine.Color fore = GUI.color;
            GUI.color = new UnityEngine.Color(0f, 0f, 0f, fore.a * 0.85f);
            Widgets.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height).ToGame(), text);
            GUI.color = fore;
            Widgets.Label(rect.ToGame(), text);
        }

        /// <summary>Offers the other rails the selected part clamps to; one without room for it is shown greyed out.</summary>
        private void OpenRailMenu(GraphPartNode node, List<GraphRailOption> options)
        {
            var menu = new List<FloatMenuOption>();
            string key = node.Key;
            foreach (GraphRailOption option in options)
            {
                if (CompGraphModularWeapon.IsCurrentRail(node, option)) continue;
                string label = "HDG_Position_MoveToRail".Translate(RailName(option.Track, node.def.slot));
                if (!comp.PlanRailMove(key, option, null, out _, out _))
                    menu.Add(new FloatMenuOption("HDG_Position_RailNoRoom".Translate(label), null));
                else
                    menu.Add(new FloatMenuOption(label, () => MovePartToRail(key, option, null)));
            }
            if (menu.Count > 0) Find.WindowStack.Add(new FloatMenu(menu));
        }

        /// <summary>Moves a rail part onto another rail or along its own, as dragging it on the rail map does.</summary>
        public bool MovePartToRail(string key, GraphRailOption option, int? step)
        {
            GraphPartNode node = comp.Assembly.InSlot(key);
            if (node == null || option == null) return false;
            if (CompGraphModularWeapon.IsCurrentRail(node, option))
            {
                selectedSlot = key;
                return !step.HasValue || SetSelectedPartStep(step.Value);
            }
            PushUndo();
            if (!comp.TryMoveToRail(key, option, step))
            {
                if (undo.Count > 0) undo.RemoveAt(undo.Count - 1);
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                return false;
            }
            selectedSlot = option.def.NodeKey;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            AfterPartsChanged();
            return true;
        }

        // ---------------------------------------------------------------- stock tube

        /// <summary>Discrete stock-tube position bar above the preview status bar.</summary>
        private void DrawTubeBar(Rect area)
        {
            GraphPartNode node = SelectedAdjustableNode;
            GraphSocket socket = node.PositionLink.socket;
            node.StepBounds(out int minStep, out int maxStep);
            int total = maxStep - minStep + 1;

            positionBarRect = new Rect(8f, area.height - 30f - 4f - PositionBarHeight, area.width - 16f, PositionBarHeight);
            Widgets.DrawBoxSolidWithOutline(positionBarRect.ToGame(),
                new Color(0.06f, 0.075f, 0.085f, 0.93f).ToGame(),
                new Color(0.85f, 0.72f, 0.25f, 0.85f).ToGame(), 1);

            float pad = 4f;
            float innerY = positionBarRect.y + 4f;
            float innerH = positionBarRect.height - 8f;

            string readout = socket.isStockTube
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

            int defaultStep = node.DefaultStep;
            string resetLabel = "HDG_Position_Reset".Translate();
            float resetW = Mathf.Max(54f, Text.CalcSize(resetLabel).x + 14f);
            Rect resetRect = new Rect(positionBarRect.xMax - pad - resetW, innerY, resetW, innerH);
            bool canReset = node.step != defaultStep && comp.Assembly.CanMoveToStep(node, defaultStep, out _);
            if (Widgets.ButtonText(resetRect.ToGame(), resetLabel, active: canReset) && canReset)
                SetSelectedPartStep(defaultStep);

            float btnW = 24f;
            Rect prevRect = new Rect(labelRect.xMax + 4f, innerY, btnW, innerH);
            Rect nextRect = new Rect(resetRect.x - 4f - btnW, innerY, btnW, innerH);
            bool canPrev = node.step > minStep;
            bool canNext = node.step < maxStep;
            if (Widgets.ButtonText(prevRect.ToGame(), "◄", active: canPrev) && canPrev)
                SetSelectedPartStep(node.step - 1);
            if (Widgets.ButtonText(nextRect.ToGame(), "►", active: canNext) && canNext)
                SetSelectedPartStep(node.step + 1);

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
                    Event ev = Event.current;
                    if (hovered && ev.button == 0 && (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag))
                    {
                        if (stepVal != node.step) SetSelectedPartStep(stepVal);
                        ev.Use();
                    }
                }
            }

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Text.WordWrap = wrap;
            HandleArrowKeys(node);
        }
    }
}
