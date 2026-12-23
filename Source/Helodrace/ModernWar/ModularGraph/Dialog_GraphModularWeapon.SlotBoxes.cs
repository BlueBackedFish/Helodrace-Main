using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    public enum GraphSlotBoxKind
    {
        /// <summary>The selected part (for the ammunition: the magazine holding it).</summary>
        Focus,
        /// <summary>The part the selected one hangs from, to go back up.</summary>
        Parent,
        /// <summary>A part mounted directly on the selected one, or a free place on it.</summary>
        Child,
    }

    /// <summary>One square slot box around the rifle in the preview.</summary>
    public sealed class GraphSlotBox
    {
        public string slot;
        public GraphSlotBoxKind kind;
        /// <summary>The installed part, or null for an empty slot (and the ammunition box).</summary>
        public GraphWeaponPartDef part;
        /// <summary>Where the part sits (or would sit) on the canvas; the leader line ends here.</summary>
        public Vector2 anchor;
        /// <summary>The box in preview coordinates.</summary>
        public Rect rect;
        public bool top;
    }

    /// <summary>
    /// Slot boxes in the preview: the selected part, the part it hangs from, and the parts
    /// mounted directly on it (with its free places and, on a magazine, the ammunition) get
    /// square boxes in rows above and below the rifle, ordered along the rifle and joined to
    /// their parts by lines. Clicking a box selects that slot, so the boxes move down to its
    /// children, and opens a list of what fits there; hovering an entry shows it on the rifle
    /// as the catalog does.
    /// </summary>
    public sealed partial class Dialog_GraphModularWeapon
    {
        private const float MaxBoxSize = 76f, MinBoxSize = 54f, BoxGap = 6f, BoxMargin = 8f, StatusBarSpace = 36f;
        private const float MenuWidth = 250f, MenuRowHeight = 40f;
        private const int MenuRows = 6;

        private bool showSlotBoxes = true;
        private readonly List<GraphSlotBox> slotBoxes = new List<GraphSlotBox>();
        private object slotBoxesKey;
        private float boxSize = MaxBoxSize;
        private string menuSlot;
        private Vector2 menuScroll;
        private Rect menuRect;

        public bool ShowSlotBoxes { get => showSlotBoxes; set => showSlotBoxes = value; }

        /// <summary>The slot boxes drawn on the last frame, in preview coordinates.</summary>
        public IReadOnlyList<GraphSlotBox> SlotBoxes => showSlotBoxes ? slotBoxes : (IReadOnlyList<GraphSlotBox>)new GraphSlotBox[0];

        /// <summary>The slot whose list of parts is open under its box, or null.</summary>
        public string OpenSlotMenu => menuSlot;

        /// <summary>Clicks a slot's box: selects the slot and opens its list (null closes it).</summary>
        public void ClickSlotBox(string slot)
        {
            if (slot == null || menuSlot == slot)
            {
                menuSlot = null;
                return;
            }
            selectedSlot = slot;
            menuSlot = slot;
            menuScroll = Vector2.Zero;
        }

        /// <summary>Height the box rows and position bar take from the preview, so the fitted rifle stays clear of them.</summary>
        private float SlotBoxReserve => (showSlotBoxes && slotBoxes.Count > 0 ? 2f * (boxSize + BoxMargin) : 0f) + PositionBarReserve;

        // ---------------------------------------------------------------- layout

        /// <summary>
        /// Lays the boxes out for a preview of <paramref name="size"/>: anchors are projected with
        /// the rifle's own fit (not the animated view), so boxes stay put while parts move,
        /// zoom or pan; only their lines follow.
        /// </summary>
        private void PrepareSlotBoxes(Vector2 size)
        {
            if (!showSlotBoxes) return;
            var key = (comp.Parts, comp.PartSteps, comp.Ammo, comp.SecondaryAmmo, size, selectedSlot, PositionBarVisible);
            if (Equals(slotBoxesKey, key)) return;
            slotBoxesKey = key;
            slotBoxes.Clear();
            GraphWeaponAssembly assembly = comp.Assembly;
            CollectSlotBoxes(assembly);
            if (slotBoxes.Count == 0) return;

            // The rifle's own bounds give a steady projection for ordering and rows.
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (GraphPartNode node in assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers)
                {
                    min = Vector2.Min(min, layer.offset.Value + node.shift);
                    max = Vector2.Max(max, layer.offset.Value + layer.size.Value + node.shift);
                }
            if (min.X > max.X) { min = Vector2.Zero; max = new Vector2(2480f, 720f); }
            float scale = (size.X - 40f) / Mathf.Max(1f, max.X - min.X);
            float middle = (min.Y + max.Y) * 0.5f;
            float X(GraphSlotBox box) => 20f + (box.anchor.X - min.X) * scale;

            int perRow = Mathf.CeilToInt(slotBoxes.Count / 2f);
            boxSize = Mathf.Clamp((size.X - 2f * BoxMargin - (perRow - 1) * BoxGap) / perRow, MinBoxSize, MaxBoxSize);
            int capacity = Mathf.Max(1, Mathf.FloorToInt((size.X - 2f * BoxMargin + BoxGap) / (boxSize + BoxGap)));
            // Parts above the rifle's middle go to the top row; a full row passes the parts
            // nearest the middle to the other row.
            foreach (GraphSlotBox box in slotBoxes) box.top = box.anchor.Y < middle;
            Balance(true, capacity, middle);
            Balance(false, capacity, middle);
            PlaceRow(slotBoxes.Where(box => box.top).OrderBy(X).ToList(), BoxMargin, size.X, X);
            PlaceRow(slotBoxes.Where(box => !box.top).OrderBy(X).ToList(), size.Y - StatusBarSpace - PositionBarReserve - boxSize, size.X, X);
        }

        private void Balance(bool top, int capacity, float middle)
        {
            List<GraphSlotBox> row = slotBoxes.Where(box => box.top == top).OrderBy(box => System.Math.Abs(box.anchor.Y - middle)).ToList();
            for (int i = 0; row.Count - i > capacity; i++) row[i].top = !top;
        }

        /// <summary>Each box as close above or below its part as the boxes beside it allow.</summary>
        private void PlaceRow(List<GraphSlotBox> row, float y, float width, System.Func<GraphSlotBox, float> x)
        {
            var left = new float[row.Count];
            for (int i = 0; i < row.Count; i++)
            {
                float wanted = Mathf.Clamp(x(row[i]) - boxSize * 0.5f, BoxMargin, width - BoxMargin - boxSize);
                left[i] = i == 0 ? wanted : Mathf.Max(wanted, left[i - 1] + boxSize + BoxGap);
            }
            for (int i = row.Count - 1; i >= 0; i--)
            {
                float limit = i == row.Count - 1 ? width - BoxMargin - boxSize : left[i + 1] - boxSize - BoxGap;
                left[i] = Mathf.Max(BoxMargin, Mathf.Min(left[i], limit));
            }
            for (int i = 0; i < row.Count; i++) row[i].rect = new Rect(left[i], y, boxSize, boxSize);
        }

        /// <summary>The selected part, the part it hangs from, and what is mounted directly on it.</summary>
        private void CollectSlotBoxes(GraphWeaponAssembly assembly)
        {
            GraphPartNode focus = FocusNode(assembly);
            if (focus == null) return;
            slotBoxes.Add(new GraphSlotBox { slot = focus.Key, kind = GraphSlotBoxKind.Focus, part = focus.def, anchor = focus.Center });
            GraphLinkState up = focus.links.FirstOrDefault(link => link.link.positions) ?? focus.links.FirstOrDefault();
            if (up != null)
                slotBoxes.Add(new GraphSlotBox { slot = up.provider.Key, kind = GraphSlotBoxKind.Parent, part = up.provider.def, anchor = up.provider.Center });
            var placed = new HashSet<string> { focus.Key };
            if (up != null) placed.Add(up.provider.Key);
            foreach (SlotGroup group in groups)
                foreach (string slot in group.slots)
                {
                    if (placed.Contains(slot)) continue;
                    if (IsAmmoSlot(slot))
                    {
                        if (focus.def.magazineRound != null)
                            slotBoxes.Add(new GraphSlotBox { slot = slot, kind = GraphSlotBoxKind.Child, anchor = focus.Center });
                        continue;
                    }
                    // Parts clamped to a rail the selected part carries get a box each.
                    foreach (GraphPartNode clamped in assembly.OnRail(slot))
                        if (placed.Add(clamped.Key) && clamped.links.Any(link => link.provider == focus))
                            slotBoxes.Add(new GraphSlotBox { slot = clamped.Key, kind = GraphSlotBoxKind.Child, part = clamped.def, anchor = clamped.Center });
                    GraphPartNode node = assembly.InSlot(slot);
                    if (node != null && node.supported)
                    {
                        if (node.links.Any(link => link.provider == focus))
                            slotBoxes.Add(new GraphSlotBox { slot = slot, kind = GraphSlotBoxKind.Child, part = node.def, anchor = node.Center });
                        continue;
                    }
                    // A free place: the first part that fits would hang from the selected part.
                    GraphPartNode mount = EmptyMount(slot);
                    if (mount != null && mount.links.Any(link => link.provider.def == focus.def))
                        slotBoxes.Add(new GraphSlotBox { slot = slot, kind = GraphSlotBoxKind.Child, anchor = mount.Center });
                }
        }

        /// <summary>The part the boxes centre on: the selected part, the magazine for the ammunition, or the part an empty slot would hang from.</summary>
        private GraphPartNode FocusNode(GraphWeaponAssembly assembly)
        {
            if (IsAmmoSlot(selectedSlot)) return assembly.Supported.FirstOrDefault(node => node.def.magazineRound != null);
            GraphPartNode selected = selectedSlot == null ? null : assembly.InSlot(selectedSlot);
            if (selected != null && selected.supported) return selected;
            if (selectedSlot != null)
            {
                GraphLinkState up = EmptyMount(selectedSlot)?.links.FirstOrDefault(link => link.link.positions);
                GraphPartNode parent = up == null ? null : assembly.NodeFor(up.provider.def);
                if (parent != null && parent.supported) return parent;
            }
            return assembly.Supported.FirstOrDefault(node => node.links.Count == 0);
        }

        /// <summary>Where the first part that fits an empty slot would be, solved with it; null when nothing fits now.</summary>
        private GraphPartNode EmptyMount(string slot)
        {
            string offered = RailSlotOf(slot);
            foreach (GraphWeaponPartDef option in comp.Frame.AvailableParts.Where(part => part.slot == offered && !comp.Parts.Contains(part)))
            {
                List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(comp.Parts.ToList(), option, comp.PartSteps,
                    out _, out _, out _, out Dictionary<string, int> nextSteps);
                GraphPartNode node = next == null ? null : GraphWeaponAssembly.Solve(next, nextSteps).NodeFor(option);
                if (node != null && node.supported) return node;
            }
            return null;
        }

        private bool OverSlotOverlay(Vector2 point)
        {
            if (PositionBarVisible && positionBarRect.Contains(point)) return true;
            if (!showSlotBoxes) return false;
            if (menuSlot != null && menuRect.Contains(point)) return true;
            foreach (GraphSlotBox box in slotBoxes)
                if (box.rect.Contains(point)) return true;
            return false;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>Leader lines, drawn under the boxes: from the box edge to the part as it is drawn now.</summary>
        private void DrawSlotBoxLines()
        {
            if (!showSlotBoxes) return;
            GraphWeaponAssembly assembly = comp.Assembly;
            foreach (GraphSlotBox box in slotBoxes)
            {
                GraphPartNode node = assembly.InSlot(box.slot);
                Vector2 target = ToScreen(box.anchor + InspectShiftOf(node));
                Vector2 from = new Vector2(box.rect.center.X, box.top ? box.rect.yMax : box.rect.y);
                bool selected = box.slot == selectedSlot, hovered = box.part != null && box.part == hoveredPart;
                bool focus = selected || hovered;
                Color color = selected ? HighlightSelected : hovered ? HighlightHover : new Color(0.2f, 0.28f, 0.32f, 0.45f);
                Widgets.DrawLine(from.ToGame(), target.ToGame(), color.ToGame(), focus ? 2f : 1f);
                Widgets.DrawBoxSolid(new Rect(target.X - 3f, target.Y - 3f, 6f, 6f).ToGame(), color.ToGame());
            }
        }

        private void DrawSlotBoxes(Rect area)
        {
            if (!showSlotBoxes) return;
            GraphWeaponPerformance stats = comp.Performance;
            Event current = Event.current;
            bool overMenu = menuSlot != null && menuRect.Contains(current.mousePosition.ToNative());
            foreach (GraphSlotBox box in slotBoxes)
                DrawSlotBox(box, stats, overMenu);
            if (menuSlot != null)
            {
                GraphSlotBox owner = slotBoxes.FirstOrDefault(box => box.slot == menuSlot);
                if (owner == null || menuSlot != selectedSlot) menuSlot = null;
                else DrawSlotMenu(owner, area);
            }
            // A press anywhere else closes the list; the press still reaches the preview.
            if (menuSlot != null && current.type == EventType.MouseDown && !OverSlotOverlay(current.mousePosition.ToNative()))
                menuSlot = null;
        }

        private void DrawSlotBox(GraphSlotBox box, GraphWeaponPerformance stats, bool overMenu)
        {
            Rect rect = box.rect;
            bool selected = box.slot == selectedSlot;
            bool hovered = !overMenu && Mouse.IsOver(rect.ToGame());
            bool marked = hovered || box.part != null && box.part == hoveredPart;
            bool ammo = IsAmmoSlot(box.slot);
            ThingDef round = ammo ? AmmoIn(box.slot) : null;
            bool missing = box.part == null && !ammo && stats.missingSlots.Contains(box.slot);
            Color fill = selected ? new Color(0.13f, 0.17f, 0.15f, 0.94f) : new Color(0.07f, 0.08f, 0.085f, 0.9f);
            Color border = selected ? HighlightSelected : marked ? HighlightHover : missing ? BadText
                : box.kind == GraphSlotBoxKind.Parent ? new Color(0.3f, 0.33f, 0.35f) : new Color(0.38f, 0.43f, 0.45f);
            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), fill.ToGame(), border.ToGame(), selected || marked ? 2 : 1);

            bool wrap = Text.WordWrap;
            Text.WordWrap = false;
            Text.Font = GameFont.Tiny;
            GUI.color = (missing ? BadText : MutedText).ToGame();
            string title = box.kind == GraphSlotBoxKind.Parent ? "HDG_SlotBox_Parent".Translate(SlotLabel(box.slot)).ToString() : SlotLabel(box.slot);
            Widgets.Label(new Rect(rect.x + 3f, rect.y + 1f, rect.width - 6f, 16f).ToGame(), title.Truncate(rect.width - 6f));
            Rect image = new Rect(rect.x + 4f, rect.y + 17f, rect.width - 8f, rect.height - 34f);
            string name;
            if (round != null)
            {
                DrawRoundFitted(image, round, 1f);
                name = round.LabelCap;
            }
            else if (box.part != null)
            {
                DrawPartImage(image, box.part, 1f);
                name = box.part.LabelCap;
            }
            else
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = (missing ? BadText : MutedText).ToGame();
                Widgets.Label(image.ToGame(), "+");
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Tiny;
                name = "HDG_Slot_Empty".Translate();
            }
            GUI.color = (box.part == null && round == null ? MutedText : Color.white).ToGame();
            Text.Anchor = TextAnchor.LowerCenter;
            Widgets.Label(new Rect(rect.x + 2f, rect.yMax - 17f, rect.width - 4f, 16f).ToGame(), name.Truncate(rect.width - 4f));
            Text.Anchor = TextAnchor.UpperLeft;
            GraphPartNode node = box.part == null ? null : comp.Assembly.NodeFor(box.part);
            if (node != null && node.links.Count > 1)
            {
                // Same mark as the parts tree: carried by more than one parent.
                GUI.color = new Color(0.55f, 0.85f, 1f).ToGame();
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(rect.xMax - 18f, rect.y + 15f, 15f, 16f).ToGame(), node.links.Count.ToString());
                Text.Anchor = TextAnchor.UpperLeft;
            }
            GUI.color = Color.white.ToGame();
            Text.Font = GameFont.Small;
            Text.WordWrap = wrap;

            if (hovered)
            {
                if (box.part != null) hoveredPart = box.part;
                string tip = node != null ? PartTooltip(node) : ammo ? AmmoSlotTip(box.slot) : SlotLabel(box.slot);
                TooltipHandler.TipRegion(rect.ToGame(), tip + "\n\n" + "HDG_SlotBox_Hint".Translate());
            }
            if (!overMenu && Widgets.ButtonInvisible(rect.ToGame())) ClickSlotBox(box.slot);
        }

        /// <summary>The list under (or above) an open box: the remove entry, then every part or cartridge with its status.</summary>
        private void DrawSlotMenu(GraphSlotBox owner, Rect area)
        {
            IReadOnlyList<GraphCatalogTile> entries = CatalogTiles;
            if (entries.Count == 0) return;
            float height = Mathf.Min(entries.Count, MenuRows) * MenuRowHeight + 4f;
            float x = Mathf.Clamp(owner.rect.x, BoxMargin, area.width - BoxMargin - MenuWidth);
            float y = owner.top ? owner.rect.yMax + 4f : owner.rect.y - 4f - height;
            menuRect = new Rect(x, y, MenuWidth, height);
            Widgets.DrawBoxSolidWithOutline(menuRect.ToGame(), new Color(0.06f, 0.07f, 0.075f, 0.97f).ToGame(), new Color(1f, 0.85f, 0.35f).ToGame(), 1);
            Rect outRect = new Rect(menuRect.x + 2f, menuRect.y + 2f, menuRect.width - 4f, menuRect.height - 4f);
            bool scrolls = entries.Count > MenuRows;
            Rect view = new Rect(0f, 0f, outRect.width - (scrolls ? 16f : 0f), entries.Count * MenuRowHeight);
            UnityEngine.Vector2 scroll = menuScroll.ToGame();
            Widgets.BeginScrollView(outRect.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < entries.Count; i++)
            {
                if (DrawMenuRow(new Rect(0f, i * MenuRowHeight, view.width, MenuRowHeight - 2f), entries[i]))
                {
                    menuSlot = null;
                    break;
                }
            }
            Widgets.EndScrollView();
            menuScroll = scroll.ToNative();
        }

        /// <summary>One entry of the open list; true when it was clicked and did something.</summary>
        private bool DrawMenuRow(Rect row, GraphCatalogTile entry)
        {
            bool current = entry.status == GraphTileStatus.Installed || entry.status == GraphTileStatus.AmmoLoaded;
            bool blocked = !entry.Usable && !current;
            bool hovered = Mouse.IsOver(row.ToGame());
            Widgets.DrawBoxSolid(row.ToGame(), (current ? new Color(0.13f, 0.2f, 0.14f) : new Color(0.1f, 0.11f, 0.115f)).ToGame());
            if (hovered && !blocked) Widgets.DrawHighlight(row.ToGame());
            Rect image = new Rect(row.x + 4f, row.y + 3f, 72f, row.height - 6f);
            string name;
            if (entry.ammo != null)
            {
                DrawRoundFitted(image, entry.ammo, blocked ? 0.45f : 1f);
                name = entry.ammo.LabelCap;
            }
            else if (entry.part != null)
            {
                DrawPartImage(image, entry.part, blocked ? 0.4f : 1f);
                name = entry.part.LabelCap;
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = BadText.ToGame();
                Widgets.Label(image.ToGame(), "×");
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white.ToGame();
                name = entry.secondary ? "HDG_SecondaryAmmo_None".Translate() : "HDG_Remove".Translate();
            }
            bool wrap = Text.WordWrap;
            Text.WordWrap = false;
            float textX = image.xMax + 6f, textWidth = row.xMax - textX - 4f;
            GUI.color = (blocked ? MutedText : Color.white).ToGame();
            Widgets.Label(new Rect(textX, row.y + 1f, textWidth, 20f).ToGame(), name.Truncate(textWidth));
            Text.Font = GameFont.Tiny;
            GUI.color = StatusColor(entry.status).ToGame();
            Widgets.Label(new Rect(textX, row.y + 20f, textWidth, 16f).ToGame(), StatusText(entry).Truncate(textWidth));
            GUI.color = Color.white.ToGame();
            Text.Font = GameFont.Small;
            Text.WordWrap = wrap;
            TooltipHandler.TipRegion(row.ToGame(), TileTooltip(entry));
            if (hovered && Event.current.type == EventType.Repaint) NoteHover(entry);
            return entry.Usable && Widgets.ButtonInvisible(row.ToGame()) && ClickTile(entry);
        }
    }
}
