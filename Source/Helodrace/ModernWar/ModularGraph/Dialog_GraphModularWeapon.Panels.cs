using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RimWorld;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>What a catalog tile would do if clicked.</summary>
    public enum GraphTileStatus
    {
        Installed,
        Fits,
        Loose,
        Drops,
        Conflict,
        NoMount,
        /// <summary>The first tile: takes the current part off.</summary>
        Remove,
        /// <summary>The first tile when the slot is empty.</summary>
        NothingToRemove,
        AmmoLoaded,
        AmmoAvailable,
        AmmoResearch,
        PartResearch,
    }

    /// <summary>One tile of the catalog strip: a part, a cartridge, or the remove tile.</summary>
    public sealed class GraphCatalogTile
    {
        /// <summary>The part offered, or null for the remove tile and cartridges.</summary>
        public GraphWeaponPartDef part;
        /// <summary>The remove tile: the installed part it takes off.</summary>
        public GraphWeaponPartDef removes;
        public ThingDef ammo;
        /// <summary>The tile picks (or, without a cartridge, clears) a shotgun's secondary shell.</summary>
        public bool secondary;
        public GraphTileStatus status;
        /// <summary>Parts that come off: with a part tile, besides the replaced one; with the remove tile, all of them.</summary>
        public int dropCount;
        public List<GraphWeaponPartDef> next, dropped;
        public Dictionary<string, int> nextSteps;
        public bool loose;
        public string missing;
        public string conflictReason;
        public ResearchProjectDef research;
        /// <summary>How the tile would change the rifle's hold and role, or null.</summary>
        public string setupChange;

        public bool Usable => status == GraphTileStatus.Fits || status == GraphTileStatus.Loose || status == GraphTileStatus.Drops
            || status == GraphTileStatus.Remove || status == GraphTileStatus.AmmoAvailable;
    }

    public sealed partial class Dialog_GraphModularWeapon
    {
        private const float HeaderHeight = 38f, FooterHeight = 34f, PanelTitleHeight = 26f;
        private const string OtherGroup = "other";
        private static readonly Color PanelBorder = new Color(0.27f, 0.31f, 0.32f);
        private static readonly Color TitleBackground = new Color(0.12f, 0.135f, 0.14f);
        private static readonly Color MutedText = new Color(0.65f, 0.7f, 0.72f);
        private static readonly Color GoodText = new Color(0.55f, 0.9f, 0.55f);
        private static readonly Color BadText = new Color(1f, 0.5f, 0.42f);
        private static readonly Color WarnText = new Color(1f, 0.72f, 0.35f);

        private sealed class SlotGroup
        {
            public string key;
            public List<string> slots;
        }

        private readonly List<SlotGroup> groups;
        private readonly HashSet<string> collapsedGroups = new HashSet<string>();
        private string search = "";
        private Vector2 treeScroll, catalogScroll, statsScroll;
        private float statsHeight = 600f;
        private bool factorsOpen;
        // Catalog hover, set while the tiles repaint and read on the next frame (the catalog may be
        // drawn after the preview, or not at all when its zone is folded or another tab is shown).
        private GraphWeaponPartDef removeCandidate, forcedRemove, nextCandidate, nextRemove;
        private ThingDef ammoCandidate, forcedAmmo, nextAmmo;

        private void TakeCatalogHover()
        {
            if (Event.current.type != EventType.Repaint) return;
            candidate = nextCandidate;
            removeCandidate = nextRemove;
            ammoCandidate = nextAmmo;
            nextCandidate = nextRemove = null;
            nextAmmo = null;
        }
        private List<GraphCatalogTile> tiles;
        private string tilesSlot;
        private object tilesParts;
        private object tilesSteps;
        private ThingDef tilesAmmo, tilesSecondaryAmmo;

        // ---------------------------------------------------------------- slot groups

        /// <summary>The frame's slot groups (Def data), keeping only slots this rifle offers; leftovers go last.</summary>
        private List<SlotGroup> BuildSlotGroups()
        {
            var available = comp.Frame.AvailableParts.Select(part => part.slot).Distinct().ToList();
            if (ShowsAmmo) available.Add(AmmoSlot);
            var placed = new HashSet<string>();
            var result = new List<SlotGroup>();
            foreach (GraphSlotGroup group in comp.Frame.slotGroups)
            {
                List<string> slots = group.slots.Where(slot => available.Contains(slot) && placed.Add(slot)).ToList();
                int ammoRow = slots.IndexOf(AmmoSlot);
                if (ammoRow >= 0 && ShowsSecondaryAmmo) slots.Insert(ammoRow + 1, SecondaryAmmoSlot);
                if (slots.Count > 0) result.Add(new SlotGroup { key = group.key, slots = slots });
            }
            List<string> rest = available.Where(slot => !placed.Contains(slot)).OrderBy(slot => slot).ToList();
            if (rest.Count > 0) result.Add(new SlotGroup { key = OtherGroup, slots = rest });
            return result;
        }

        /// <summary>Group keys of the parts tree, in order.</summary>
        public IEnumerable<string> GroupKeys => groups.Select(group => group.key);

        public IEnumerable<string> SlotsIn(string group) => groups.FirstOrDefault(g => g.key == group)?.slots ?? Enumerable.Empty<string>();

        public string SelectedSlot => selectedSlot;

        /// <summary>Text in the parts tree's search box.</summary>
        public string Search { get => search; set => search = value ?? ""; }

        public void SetGroupCollapsed(string group, bool collapsed)
        {
            if (collapsed) collapsedGroups.Add(group);
            else collapsedGroups.Remove(group);
        }

        /// <summary>True when a slot has a mounted part, is a missing required slot, or has at least one part whose sockets exist on the rifle.</summary>
        private bool SlotAvailableInTree(string slot, GraphWeaponAssembly assembly, GraphWeaponPerformance stats)
        {
            if (slot == AmmoSlot) return ShowsAmmo;
            if (slot == SecondaryAmmoSlot) return ShowsSecondaryAmmo;
            if (assembly.InSlot(slot) != null || assembly.OnRail(slot).Count > 0) return true;
            if (stats != null && stats.missingSlots.Contains(slot)) return true;
            foreach (GraphWeaponPartDef option in comp.Frame.AvailableParts)
                if (option.slot == slot && assembly.HasSocketsFor(option)) return true;
            return false;
        }

        /// <summary>Slots the tree shows now: available on the current rifle, matching the search, in expanded groups (all matches while searching).</summary>
        public IEnumerable<string> VisibleSlots
        {
            get
            {
                GraphWeaponAssembly assembly = comp.Assembly;
                GraphWeaponPerformance stats = comp.Performance;
                foreach (SlotGroup group in groups)
                {
                    List<string> matches = TreeRows(group, assembly, stats);
                    if (matches.Count == 0 || (search.NullOrEmpty() && collapsedGroups.Contains(group.key))) continue;
                    foreach (string slot in matches) yield return slot;
                }
            }
        }

        /// <summary>
        /// Rows of a group in the tree: each slot available now, and under a rail the parts clamped to it,
        /// rear to front. A rail row stays while one of its parts matches the search.
        /// </summary>
        private List<string> TreeRows(SlotGroup group, GraphWeaponAssembly assembly, GraphWeaponPerformance stats)
        {
            var rows = new List<string>();
            foreach (string slot in group.slots)
            {
                if (!SlotAvailableInTree(slot, assembly, stats)) continue;
                List<string> parts = assembly.OnRail(slot).Select(node => node.Key).Where(MatchesSearch).ToList();
                if (!MatchesSearch(slot) && parts.Count == 0) continue;
                rows.Add(slot);
                rows.AddRange(parts);
            }
            return rows;
        }

        private bool MatchesSearch(string slot)
        {
            if (search.NullOrEmpty()) return true;
            bool Has(string text) => text != null && text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has(SlotLabel(slot))) return true;
            if (IsAmmoSlot(slot)) return Has(AmmoIn(slot)?.label);
            return Has(comp.Assembly.InSlot(slot)?.def.label);
        }

        private bool ShowsAmmo => comp.Frame.ammunition.Count > 0 && !GraphAmmo.CombatExtendedActive;

        /// <summary>A shotgun that can load more than one kind of shell also picks the one chambered by hand.</summary>
        private bool ShowsSecondaryAmmo => ShowsAmmo && comp.parent.TryGetComp<CompPersonalMagazine>()?.SecondaryAvailable == true;

        // ---------------------------------------------------------------- frame

        private void DrawHeader(Rect rect, double now)
        {
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width - 420f, 32f).ToGame(), "HDG_Window_Title".Translate(comp.Frame.LabelCap));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            // Leave the corner to the window's close button.
            float x = rect.xMax - 34f;
            Rect undoRect = new Rect(x - 110f, rect.y + 2f, 110f, 28f);
            x = undoRect.x - 6f;
            Rect factoryRect = new Rect(x - 110f, rect.y + 2f, 110f, 28f);
            x = factoryRect.x - 6f;
            if (Widgets.ButtonText(factoryRect.ToGame(), "HDG_Button_Factory".Translate())) ResetToFactory();
            TooltipHandler.TipRegion(factoryRect.ToGame(), "HDG_Button_Factory_Desc".Translate());
            bool canUndo = undo.Count > 0;
            if (Widgets.ButtonText(undoRect.ToGame(), "HDG_Button_Undo".Translate(), active: canUndo) && canUndo) Undo();
            TooltipHandler.TipRegion(undoRect.ToGame(), "HDG_Button_Undo_Desc".Translate(undo.Count));
            DrawHeaderExtras(ref x, rect);
        }

        private void DrawFooter(Rect rect)
        {
            Widgets.DrawLineHorizontal(rect.x, rect.y, rect.width);
            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x + 4f, rect.y + 2f, rect.width - 140f, rect.height - 2f).ToGame(), "HDG_Window_Hint".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            Text.Font = GameFont.Small;
            if (Widgets.ButtonText(new Rect(rect.xMax - 120f, rect.y + 4f, 120f, rect.height - 4f).ToGame(), "CloseButton".Translate()))
                Close();
        }

        private string PanelTitle(GraphPanel panel)
        {
            switch (panel)
            {
                case GraphPanel.Tree: return "HDG_Panel_Tree".Translate();
                case GraphPanel.Stats: return "HDG_Panel_Stats".Translate();
                default:
                    return selectedSlot == null ? "HDG_Panel_Catalog".Translate().ToString()
                        : "HDG_Catalog_Title".Translate(SlotLabel(RailSlotOf(selectedSlot))).ToString();
            }
        }

        private void DrawPanelContents(GraphPanel panel, Rect rect)
        {
            switch (panel)
            {
                case GraphPanel.Tree: DrawTree(rect); break;
                case GraphPanel.Stats: DrawStats(rect); break;
                default: DrawCatalog(rect); break;
            }
        }

        // ---------------------------------------------------------------- parts tree

        private const float GroupRowHeight = 24f, SlotRowHeight = 42f;

        private void DrawTree(Rect rect)
        {
            Rect searchRect = new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, 26f);
            search = Widgets.TextField(searchRect.ToGame(), search) ?? "";
            if (search.Length == 0)
            {
                GUI.color = new Color(0.5f, 0.53f, 0.55f).ToGame();
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(searchRect.x + 6f, searchRect.y, searchRect.width - 12f, searchRect.height).ToGame(), "HDG_Tree_Search".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white.ToGame();
            }
            Rect list = new Rect(rect.x + 4f, searchRect.yMax + 6f, rect.width - 8f, rect.yMax - searchRect.yMax - 10f);
            bool searching = search.Length > 0;
            GraphWeaponAssembly assembly = comp.Assembly;
            GraphWeaponPerformance stats = comp.Performance;
            float height = 0f;
            foreach (SlotGroup group in groups)
            {
                int matches = TreeRows(group, assembly, stats).Count;
                if (matches == 0) continue;
                height += GroupRowHeight + 2f;
                if (searching || !collapsedGroups.Contains(group.key)) height += matches * (SlotRowHeight + 2f);
            }
            Rect view = new Rect(0f, 0f, list.width - 16f, Mathf.Max(height, list.height - 4f));
            UnityEngine.Vector2 scroll = treeScroll.ToGame();
            Widgets.BeginScrollView(list.ToGame(), ref scroll, view.ToGame());
            float y = 0f;
            foreach (SlotGroup group in groups)
            {
                List<string> matches = TreeRows(group, assembly, stats);
                if (matches.Count == 0) continue;
                bool open = searching || !collapsedGroups.Contains(group.key);
                Rect header = new Rect(0f, y, view.width, GroupRowHeight);
                DrawGroupHeader(header, group, open, matches, stats);
                y += GroupRowHeight + 2f;
                if (!open) continue;
                foreach (string slot in matches)
                {
                    float indent = RailPartNamed(slot) != null ? 24f : 10f;
                    Rect row = new Rect(indent, y, view.width - indent, SlotRowHeight);
                    if (IsAmmoSlot(slot)) DrawAmmoRow(row, slot);
                    else DrawSlotRow(row, slot, assembly, stats);
                    y += SlotRowHeight + 2f;
                }
            }
            Widgets.EndScrollView();
            treeScroll = scroll.ToNative();
        }

        private void DrawGroupHeader(Rect header, SlotGroup group, bool open, List<string> slots, GraphWeaponPerformance stats)
        {
            Widgets.DrawBoxSolid(header.ToGame(), new Color(0.15f, 0.165f, 0.17f).ToGame());
            if (Mouse.IsOver(header.ToGame())) Widgets.DrawHighlight(header.ToGame());
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(header.x + 6f, header.y, 16f, header.height).ToGame(), open ? "-" : "+");
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(header.x + 22f, header.y, header.width - 60f, header.height).ToGame(), ("HDG_SlotGroup_" + group.key).Translate());
            // A folded group still shows that a required part inside it is missing.
            int missing = slots.Count(stats.missingSlots.Contains);
            Text.Anchor = TextAnchor.MiddleRight;
            Text.Font = GameFont.Tiny;
            GUI.color = (missing > 0 ? BadText : MutedText).ToGame();
            Widgets.Label(new Rect(header.xMax - 60f, header.y, 54f, header.height).ToGame(), missing > 0 ? "!" + missing : slots.Count.ToString());
            GUI.color = Color.white.ToGame();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            if (search.Length == 0 && Widgets.ButtonInvisible(header.ToGame())) SetGroupCollapsed(group.key, open);
        }

        private void DrawSlotRow(Rect row, string slot, GraphWeaponAssembly assembly, GraphWeaponPerformance stats)
        {
            GraphPartNode node = assembly.InSlot(slot);
            bool selected = slot == selectedSlot;
            bool missing = node == null && stats.missingSlots.Contains(slot);
            List<GraphPartNode> onRail = node == null ? assembly.OnRail(slot) : null;
            Color fill = selected ? new Color(0.22f, 0.24f, 0.2f) : missing ? new Color(0.3f, 0.11f, 0.1f) : new Color(0.12f, 0.13f, 0.14f);
            Widgets.DrawBoxSolid(row.ToGame(), fill.ToGame());
            if (missing) Widgets.DrawBox(row.ToGame());
            if (node != null && node.def == hoveredPart || Mouse.IsOver(row.ToGame())) Widgets.DrawHighlight(row.ToGame());
            Text.Font = GameFont.Tiny;
            GUI.color = (missing ? BadText : MutedText).ToGame();
            // A rail-mounted part's row names the rail slots its clamp takes; a rail's row counts its parts.
            string caption = node != null && node.def.RailMounted ? RailSlotsText(node) : SlotLabel(slot);
            Widgets.Label(new Rect(row.x + 6f, row.y + 2f, row.width - 12f, 16f).ToGame(), caption);
            Text.Font = GameFont.Small;
            bool filledRail = onRail != null && onRail.Count > 0;
            GUI.color = (missing ? BadText : node == null && !filledRail ? new Color(0.6f, 0.5f, 0.45f) : Color.white).ToGame();
            string text = node != null ? node.def.LabelCap.ToString()
                : filledRail ? "HDG_Slot_RailParts".Translate(onRail.Count).ToString()
                : "HDG_Slot_Empty".Translate().ToString();
            Widgets.Label(new Rect(row.x + 6f, row.y + 17f, row.width - 12f, 24f).ToGame(), text);
            GUI.color = Color.white.ToGame();
            if (node != null && node.links.Count > 1)
            {
                // Mark parts carried by more than one parent.
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.UpperRight;
                GUI.color = new Color(0.55f, 0.85f, 1f).ToGame();
                Widgets.Label(new Rect(row.xMax - 84f, row.y + 2f, 80f, 16f).ToGame(), "HDG_Slot_Parents".Translate(node.links.Count));
                GUI.color = Color.white.ToGame();
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }
            // Hovering a row marks the part on the rifle as hovering it there does.
            if (node != null && Mouse.IsOver(row.ToGame())) hoveredPart = node.def;
            if (node != null) TooltipHandler.TipRegion(row.ToGame(), PartTooltip(node));
            else if (missing) TooltipHandler.TipRegion(row.ToGame(), "HDG_Slot_Required".Translate());
            if (Widgets.ButtonInvisible(row.ToGame())) selectedSlot = slot;
        }

        /// <summary>The rail slots a clamped part takes, counted from the rear of its rail.</summary>
        private static string RailSlotsText(GraphPartNode node)
        {
            GraphLinkState pos = node.PositionLink;
            if (pos == null || !node.CurrentTrackRange(out string track, out int start, out int end)) return SlotLabel(node.def.slot);
            int first = pos.socket.trackOriginStep + pos.socket.minStep;
            return "HDG_Slot_RailSlots".Translate(RailName(track, node.def.slot), start - first + 1, end - first + 1);
        }

        /// <summary>Name of a rail track ("receiver rail"), or the slot's when the track has none.</summary>
        private static string RailName(string track, string slot)
        {
            string key = "HDG_Rail_" + track;
            return key.CanTranslate() ? key.Translate().ToString() : SlotLabel(slot);
        }

        private void DrawAmmoRow(Rect row, string slot)
        {
            bool selected = selectedSlot == slot;
            ThingDef round = AmmoIn(slot);
            Widgets.DrawBoxSolid(row.ToGame(), (selected ? new Color(0.22f, 0.24f, 0.2f) : new Color(0.12f, 0.13f, 0.14f)).ToGame());
            if (Mouse.IsOver(row.ToGame())) Widgets.DrawHighlight(row.ToGame());
            Text.Font = GameFont.Tiny;
            GUI.color = MutedText.ToGame();
            Widgets.Label(new Rect(row.x + 6f, row.y + 2f, row.width - 12f, 16f).ToGame(), SlotLabel(slot));
            Text.Font = GameFont.Small;
            GUI.color = (round == null ? new Color(0.6f, 0.5f, 0.45f) : Color.white).ToGame();
            Widgets.Label(new Rect(row.x + 6f, row.y + 17f, row.width - 12f, 24f).ToGame(), round?.LabelCap.ToString() ?? "HDG_SecondaryAmmo_None".Translate().ToString());
            GUI.color = Color.white.ToGame();
            TooltipHandler.TipRegion(row.ToGame(), AmmoSlotTip(slot));
            if (Widgets.ButtonInvisible(row.ToGame())) selectedSlot = slot;
        }

        private string AmmoSlotTip(string slot)
        {
            string description = AmmoIn(slot)?.description ?? "";
            if (slot != SecondaryAmmoSlot) return description;
            string use = "HDG_SecondaryAmmo_Desc".Translate();
            return description.Length == 0 ? use : description + "\n\n" + use;
        }

        // ---------------------------------------------------------------- catalog

        private const float TileWidth = 136f, TileGap = 8f;

        /// <summary>Tiles of the selected slot: the remove tile, then each part; or each cartridge.</summary>
        public IReadOnlyList<GraphCatalogTile> CatalogTiles
        {
            get
            {
                if (tiles != null && tilesSlot == selectedSlot && ReferenceEquals(tilesParts, comp.Parts)
                    && ReferenceEquals(tilesSteps, comp.PartSteps) && tilesAmmo == comp.Ammo
                    && tilesSecondaryAmmo == comp.SecondaryAmmo)
                    return tiles;
                tilesSlot = selectedSlot;
                tilesParts = comp.Parts;
                tilesSteps = comp.PartSteps;
                tilesAmmo = comp.Ammo;
                tilesSecondaryAmmo = comp.SecondaryAmmo;
                tiles = BuildTiles();
                return tiles;
            }
        }

        private List<GraphCatalogTile> BuildTiles()
        {
            var result = new List<GraphCatalogTile>();
            if (selectedSlot == null) return result;
            if (IsAmmoSlot(selectedSlot))
            {
                bool secondary = selectedSlot == SecondaryAmmoSlot;
                ThingDef chosen = AmmoIn(selectedSlot);
                if (secondary)
                    result.Add(new GraphCatalogTile
                    {
                        secondary = true,
                        status = chosen == null ? GraphTileStatus.AmmoLoaded : GraphTileStatus.AmmoAvailable,
                    });
                foreach (GraphAmmoOption option in comp.Frame.ammunition)
                {
                    if (Foundation.RestrictedEquipment.HiddenFromPlayer(option.ammo)) continue;
                    // The magazine already holds this one.
                    if (secondary && option.ammo == comp.Ammo) continue;
                    if (!GraphAmmo.MatchesCaliber(comp.Frame, comp.Assembly, option))
                    {
                        result.Add(new GraphCatalogTile
                        {
                            ammo = option.ammo,
                            status = GraphTileStatus.NoMount,
                            missing = "HDG_Ammo_WrongCaliber".Translate(),
                        });
                        continue;
                    }
                    ResearchProjectDef missing = GraphAmmo.MissingResearch(option.ammo);
                    result.Add(new GraphCatalogTile
                    {
                        ammo = option.ammo, research = missing, secondary = secondary,
                        status = option.ammo == chosen ? GraphTileStatus.AmmoLoaded
                            : missing != null ? GraphTileStatus.AmmoResearch : GraphTileStatus.AmmoAvailable,
                    });
                }
                return result;
            }
            GraphWeaponAssembly assembly = comp.Assembly;
            GraphPartNode current = assembly.InSlot(selectedSlot);
            var remove = new GraphCatalogTile { removes = current?.def, status = GraphTileStatus.NothingToRemove };
            if (current != null)
            {
                remove.next = GraphWeaponAssembly.Remove(comp.Parts.ToList(), current.def, out remove.dropped, comp.PartSteps);
                remove.status = GraphTileStatus.Remove;
                remove.dropCount = remove.dropped.Count;
                remove.setupChange = SetupChangeText(remove.next, comp.PartSteps);
            }
            result.Add(remove);
            string offered = RailSlotOf(selectedSlot);
            foreach (GraphWeaponPartDef option in comp.Frame.AvailableParts.Where(part => part.slot == offered))
            {
                // A rail carries several parts: each one on it is installed, whichever is selected.
                bool installed = current != null && current.def == option || option.SharesRail && assembly.NodeFor(option)?.supported == true;
                // Hide parts that have no matching socket on the current weapon at all.
                if (!installed && !assembly.HasSocketsFor(option)) continue;
                var tile = new GraphCatalogTile { part = option };
                if (installed) tile.status = GraphTileStatus.Installed;
                else if (option.MissingResearch() is { } missingResearch)
                {
                    tile.status = GraphTileStatus.PartResearch;
                    tile.research = missingResearch;
                }
                else
                {
                    tile.next = GraphWeaponAssembly.Install(comp.Parts.ToList(), option, comp.PartSteps,
                        out tile.dropped, out tile.loose, out GraphConflictResult conflict, out tile.nextSteps);
                    tile.dropCount = tile.dropped == null ? 0 : tile.dropped.Count(part => part != current?.def);
                    if (tile.next == null)
                    {
                        if (conflict != null)
                        {
                            tile.status = GraphTileStatus.Conflict;
                            tile.conflictReason = conflict.DescribeFor(option);
                        }
                        else
                        {
                            tile.status = GraphTileStatus.NoMount;
                            tile.missing = option.RailMounted && assembly.HasSocketsFor(option)
                                ? "HDG_Candidate_RailFull".Translate().ToString()
                                : MissingText(assembly, option);
                        }
                    }
                    else
                    {
                        tile.status = tile.loose ? GraphTileStatus.Loose
                            : tile.dropCount > 0 ? GraphTileStatus.Drops : GraphTileStatus.Fits;
                        tile.setupChange = SetupChangeText(tile.next, tile.nextSteps);
                    }
                }
                result.Add(tile);
            }
            return result;
        }

        /// <summary>Clicks a catalog tile; false when the tile does nothing.</summary>
        public bool ClickTile(GraphCatalogTile tile)
        {
            if (tile == null || !tile.Usable) return false;
            if (tile.secondary) return ChangeSecondaryAmmo(tile.ammo);
            if (tile.ammo != null) return ChangeAmmo(tile.ammo);
            if (tile.status == GraphTileStatus.Remove) RemovePart(tile.removes);
            else InstallPart(tile.part, tile.next, tile.dropped, tile.loose, tile.nextSteps);
            return true;
        }

        private void DrawCatalog(Rect rect)
        {
            if (selectedSlot == null)
            {
                GUI.color = MutedText.ToGame();
                Widgets.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, 24f).ToGame(), "HDG_Catalog_None".Translate());
                GUI.color = Color.white.ToGame();
                return;
            }
            IReadOnlyList<GraphCatalogTile> entries = CatalogTiles;
            Rect outRect = new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - 10f);
            float tileHeight = Mathf.Clamp(outRect.height - 18f, 96f, 150f);
            int columns = Mathf.Max(1, Mathf.FloorToInt((outRect.width - 16f + TileGap) / (TileWidth + TileGap)));
            int rows = Mathf.CeilToInt(entries.Count / (float)columns);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(outRect.height - 4f, rows * (tileHeight + TileGap)));
            UnityEngine.Vector2 scroll = catalogScroll.ToGame();
            Widgets.BeginScrollView(outRect.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < entries.Count; i++)
            {
                Rect tile = new Rect((i % columns) * (TileWidth + TileGap), (i / columns) * (tileHeight + TileGap), TileWidth, tileHeight);
                DrawTile(tile, entries[i]);
            }
            Widgets.EndScrollView();
            catalogScroll = scroll.ToNative();
        }

        private void DrawTile(Rect tile, GraphCatalogTile entry)
        {
            bool hovered = Mouse.IsOver(tile.ToGame());
            bool current = entry.status == GraphTileStatus.Installed || entry.status == GraphTileStatus.AmmoLoaded;
            bool blocked = !entry.Usable && !current;
            Color fill = current ? new Color(0.13f, 0.2f, 0.14f) : hovered && !blocked ? new Color(0.18f, 0.22f, 0.18f) : new Color(0.105f, 0.115f, 0.12f);
            Color border = hovered && !blocked ? Color.yellow : current ? new Color(0.45f, 0.7f, 0.45f) : new Color(0.33f, 0.37f, 0.36f);
            Widgets.DrawBoxSolidWithOutline(tile.ToGame(), fill.ToGame(), border.ToGame(), hovered && !blocked ? 2 : 1);

            Text.Font = GameFont.Tiny;
            GUI.color = StatusColor(entry.status).ToGame();
            Widgets.Label(new Rect(tile.x + 6f, tile.y + 3f, tile.width - 12f, 18f).ToGame(), StatusText(entry));
            GUI.color = Color.white.ToGame();

            Rect image = new Rect(tile.x + 6f, tile.y + 22f, tile.width - 12f, tile.height - 22f - 36f);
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
                // The remove tile: the part that would come off, faded and struck through.
                if (entry.removes != null)
                {
                    DrawPartImage(image, entry.removes, 0.3f);
                    Vector2 a = new Vector2(image.x + image.width * 0.25f, image.y + image.height * 0.2f);
                    Vector2 b = new Vector2(image.xMax - image.width * 0.25f, image.yMax - image.height * 0.2f);
                    Widgets.DrawLine(a.ToGame(), b.ToGame(), BadText.ToGame(), 3f);
                    Widgets.DrawLine(new Vector2(a.X, b.Y).ToGame(), new Vector2(b.X, a.Y).ToGame(), BadText.ToGame(), 3f);
                }
                name = entry.secondary ? "HDG_SecondaryAmmo_None".Translate() : "HDG_Remove".Translate();
            }
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(tile.x + 4f, tile.yMax - 34f, tile.width - 8f, 32f).ToGame(), name);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            TooltipHandler.TipRegion(tile.ToGame(), TileTooltip(entry));
            if (hovered && Event.current.type == EventType.Repaint) NoteHover(entry);
            if (entry.Usable && Widgets.ButtonInvisible(tile.ToGame())) ClickTile(entry);
        }

        /// <summary>A catalog tile or slot list entry under the mouse: shown on the rifle and in the stats next frame.</summary>
        private void NoteHover(GraphCatalogTile entry)
        {
            // The secondary shell is not what the magazine fires: the stats stay the loaded ammunition's.
            if (entry.secondary) return;
            if (entry.part != null && entry.next != null) nextCandidate = entry.part;
            else if (entry.status == GraphTileStatus.Remove) nextRemove = entry.removes;
            else if (entry.ammo != null && entry.status != GraphTileStatus.AmmoLoaded) nextAmmo = entry.ammo;
        }

        private static Color StatusColor(GraphTileStatus status)
        {
            switch (status)
            {
                case GraphTileStatus.Installed:
                case GraphTileStatus.AmmoLoaded: return new Color(0.6f, 0.85f, 0.95f);
                case GraphTileStatus.Fits:
                case GraphTileStatus.AmmoAvailable: return GoodText;
                case GraphTileStatus.Loose:
                case GraphTileStatus.Drops:
                case GraphTileStatus.Remove: return WarnText;
                case GraphTileStatus.NothingToRemove: return MutedText;
                default: return BadText;
            }
        }

        private static string StatusText(GraphCatalogTile entry)
        {
            switch (entry.status)
            {
                case GraphTileStatus.Installed: return "HDG_Candidate_Installed".Translate();
                case GraphTileStatus.Fits: return "HDG_Candidate_Fits".Translate();
                case GraphTileStatus.Loose: return "HDG_Candidate_Loose".Translate();
                case GraphTileStatus.Drops:
                case GraphTileStatus.Remove: return "HDG_Candidate_Drops".Translate(entry.dropCount);
                case GraphTileStatus.Conflict: return "HDG_Candidate_Conflict".Translate();
                case GraphTileStatus.NoMount: return "HDG_Candidate_NoMount".Translate();
                case GraphTileStatus.NothingToRemove: return "HDG_Remove_Nothing".Translate();
                case GraphTileStatus.AmmoLoaded: return entry.secondary ? "HDG_SecondaryAmmo_Picked".Translate() : "HDG_Ammo_Loaded".Translate();
                case GraphTileStatus.AmmoAvailable: return entry.secondary ? "HDG_SecondaryAmmo_Pick".Translate() : "HDG_Ammo_Available".Translate();
                default: return "HDG_Ammo_Research".Translate(entry.research.LabelCap);
            }
        }

        private static string TileTooltip(GraphCatalogTile entry)
        {
            if (entry.ammo != null)
            {
                string ammoTip = entry.ammo.description ?? "";
                if (entry.status == GraphTileStatus.NoMount && !entry.missing.NullOrEmpty())
                    ammoTip += "\n\n" + "HDG_Candidate_NoMountDesc".Translate(entry.missing);
                return ammoTip;
            }
            if (entry.secondary) return "HDG_SecondaryAmmo_NoneDesc".Translate();
            if (entry.part == null)
                return entry.removes == null ? "HDG_Remove_Nothing".Translate().ToString()
                    : "HDG_Remove_Desc".Translate(entry.removes.LabelCap) + DroppedText(entry.dropped, entry.removes) + entry.setupChange;
            string tip = entry.part.LabelCap + "\n" + entry.part.DescriptionWithEffects;
            if (entry.status == GraphTileStatus.Conflict && !entry.conflictReason.NullOrEmpty())
                tip += "\n\n" + entry.conflictReason;
            if (entry.status == GraphTileStatus.NoMount) tip += "\n\n" + "HDG_Candidate_NoMountDesc".Translate(entry.missing);
            if (entry.status == GraphTileStatus.Loose) tip += "\n\n" + "HDG_Candidate_LooseDesc".Translate();
            if (entry.status == GraphTileStatus.PartResearch && entry.research != null)
                tip += "\n\n" + "HDG_Ammo_Research".Translate(entry.research.LabelCap);
            if (entry.next != null)
                tip += DroppedText(entry.dropped, entry.dropped?.FirstOrDefault(part => part.NodeKey == entry.part.NodeKey));
            return tip + entry.setupChange;
        }

        private static string DroppedText(List<GraphWeaponPartDef> dropped, GraphWeaponPartDef replaced)
        {
            if (dropped == null) return "";
            List<string> labels = dropped.Where(part => part != replaced).Select(part => part.label).ToList();
            return labels.Count == 0 ? "" : "\n\n" + "HDG_Candidate_DropList".Translate(labels.ToCommaList());
        }

        private static string MissingText(GraphWeaponAssembly assembly, GraphWeaponPartDef part)
        {
            List<string> missing = assembly.MissingLinks(part).Select(link => SocketLabel(link.type)).ToList();
            return missing.Count == 0 ? "HDG_Candidate_SocketFull".Translate().ToString() : missing.ToCommaList();
        }

        /// <summary>All layers of a part composited at their canvas positions and fit to <paramref name="rect"/>.</summary>
        internal static void DrawPartImage(Rect rect, GraphWeaponPartDef part, float alpha)
        {
            if (part.layers.Count == 0) return;
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (GraphPartLayer layer in part.layers)
            {
                min = Vector2.Min(min, layer.offset.Value);
                max = Vector2.Max(max, layer.offset.Value + layer.size.Value);
            }
            Vector2 size = max - min;
            float scale = Mathf.Min(rect.width / Mathf.Max(1f, size.X), rect.height / Mathf.Max(1f, size.Y));
            Vector2 origin = new Vector2(rect.x + (rect.width - size.X * scale) * 0.5f, rect.y + (rect.height - size.Y * scale) * 0.5f);
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha).ToGame();
            foreach (GraphPartLayer layer in part.layers.OrderBy(layer => layer.layer))
            {
                Texture2D texture = Texture(layer);
                if (texture == null) continue;
                Vector2 corner = origin + (layer.offset.Value - min) * scale;
                GUI.DrawTexture(new Rect(corner.X, corner.Y, layer.size.x * scale, layer.size.y * scale).ToGame(), texture);
            }
            GUI.color = previous;
        }

        private static void DrawFitted(Rect rect, Texture2D texture, float alpha)
        {
            float scale = Mathf.Min(rect.width / texture.width, rect.height / texture.height);
            float width = texture.width * scale, height = texture.height * scale;
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha).ToGame();
            GUI.DrawTexture(new Rect(rect.x + (rect.width - width) * 0.5f, rect.y + (rect.height - height) * 0.5f, width, height).ToGame(), texture);
            GUI.color = previous;
        }

        // ---------------------------------------------------------------- hover preview

        private object previewKey;
        private GraphWeaponPerformance previewStats;
        private GraphWeaponStats previewWeaponStats;
        private GraphMuzzleSettings previewMuzzle;
        private List<GraphWeaponPartDef> removalDropped;
        private string previewLabel;
        private readonly Dictionary<string, float> shownDeltas = new Dictionary<string, float>();

        /// <summary>Shows the remove tile of <paramref name="part"/> as if it were under the mouse (null to stop).</summary>
        public void PreviewRemove(GraphWeaponPartDef part) => forcedRemove = part;

        /// <summary>Shows a cartridge tile as if it were under the mouse (null to stop).</summary>
        public void PreviewAmmo(ThingDef ammo) => forcedAmmo = ammo;

        /// <summary>Stats of the rifle as the hovered tile would leave it, or null.</summary>
        public GraphWeaponPerformance PreviewStats => previewStats;

        public GraphMuzzleSettings PreviewMuzzle => previewMuzzle;

        /// <summary>Deltas drawn beside the stats on the last repaint: mass, rpm, flash, smoke, reliability.</summary>
        public IReadOnlyDictionary<string, float> ShownDeltas => shownDeltas;

        /// <summary>Works out the stats the hovered tile would give, once per hovered tile and rifle state.</summary>
        private void UpdatePreviewStats()
        {
            GraphWeaponPartDef part = forcedCandidate ?? candidate;
            GraphWeaponPartDef remove = part == null ? forcedRemove ?? removeCandidate : null;
            ThingDef ammo = part == null && remove == null ? forcedAmmo ?? ammoCandidate : null;
            var key = (part, remove, ammo, comp.Parts, comp.PartSteps, comp.GasSetting, comp.Ammo);
            if (Equals(previewKey, key)) return;
            previewKey = key;
            previewStats = null;
            previewWeaponStats = null;
            previewMuzzle = null;
            removalDropped = null;
            previewLabel = null;
            UpdatePreviewSetup(null);
            List<GraphWeaponPartDef> next = null;
            IReadOnlyDictionary<string, int> nextSteps = comp.PartSteps;
            ThingDef loaded = comp.Ammo;
            if (part != null && comp.Assembly.NodeFor(part) == null)
            {
                next = GraphWeaponAssembly.Install(comp.Parts.ToList(), part, comp.PartSteps,
                    out _, out _, out _, out Dictionary<string, int> installedSteps);
                if (installedSteps != null) nextSteps = installedSteps;
                previewLabel = part.LabelCap;
            }
            else if (remove != null && comp.Assembly.NodeFor(remove) != null)
            {
                next = GraphWeaponAssembly.Remove(comp.Parts.ToList(), remove, out removalDropped, comp.PartSteps);
                previewLabel = "HDG_Remove".Translate() + ": " + remove.LabelCap;
            }
            else if (ammo != null && ammo != comp.Ammo)
            {
                next = comp.Parts.ToList();
                loaded = ammo;
                previewLabel = ammo.LabelCap;
            }
            if (next == null) return;
            GraphWeaponAssembly assembly = GraphWeaponAssembly.Solve(next, nextSteps);
            previewStats = GraphWeaponPerformance.Evaluate(comp.Frame, assembly, comp.GasSetting);
            previewWeaponStats = GraphWeaponStats.Evaluate(comp.Frame, assembly, loaded, previewStats);
            previewMuzzle = GraphMuzzleSettings.From(comp.Frame, assembly, comp.GasSetting, loaded);
            UpdatePreviewSetup(assembly);
        }

        // ---------------------------------------------------------------- stats

        private const float StatRowHeight = 24f;

        private void DrawStats(Rect rect)
        {
            GraphWeaponPerformance stats = comp.Performance;
            GraphWeaponPerformance preview = previewStats;
            GraphMuzzleSettings muzzle = GraphMuzzleSettings.From(comp);
            if (Event.current.type == EventType.Repaint) shownDeltas.Clear();
            Rect outer = UiMath.Inset(rect, 8f);
            Rect view = new Rect(0f, 0f, outer.width - 16f, Mathf.Max(statsHeight, outer.height - 4f));
            UnityEngine.Vector2 scroll = statsScroll.ToGame();
            Widgets.BeginScrollView(outer.ToGame(), ref scroll, view.ToGame());
            float w = view.width, y = 0f;

            if (previewLabel != null)
            {
                Text.Font = GameFont.Tiny;
                GUI.color = HoverTint.ToGame();
                Widgets.Label(new Rect(0f, y, w, 18f).ToGame(), "HDG_Stats_Comparing".Translate(previewLabel));
                GUI.color = Color.white.ToGame();
                Text.Font = GameFont.Small;
                y += 20f;
            }

            Heading(ref y, w, "HDG_Stats_Weapon".Translate());
            List<ModularWeaponStatBar> bars = WeaponStatBars(comp.Stats, previewWeaponStats);
            if (Event.current.type == EventType.Repaint)
                foreach (ModularWeaponStatBar bar in bars)
                    if (bar.Preview != null) shownDeltas[bar.Key] = bar.Preview.Value - bar.Value;
            ModularWeaponStatBarDrawer.Draw(y, w, bars, statMotions, Waylith.Time.RealtimeSinceStartupAsDouble);
            y += bars.Count * ModularWeaponStatBarDrawer.RowHeight + 4f;
            Line(ref y, w, stats.Capacity > 0 ? "HDG_Stats_Capacity".Translate(stats.Capacity).ToString() : "HDG_Stats_NoMagazine".Translate().ToString());
            Line(ref y, w, stats.Burst <= 0 ? "HDG_Stats_FireModeAuto".Translate().ToString() : stats.Burst > 1
                ? "HDG_Stats_FireModeBurst".Translate(stats.Burst).ToString() : "HDG_Stats_FireModeSemi".Translate().ToString());
            y += 6f;

            DrawSetup(ref y, w);

            Heading(ref y, w, "HDG_Stats_Gas".Translate());
            if (stats.Blowback && !stats.HasGas)
            {
                Paragraph(ref y, w, "HDG_Stats_Blowback".Translate(), MutedText);
                StatRow(ref y, w, "HDG_Stats_Rpm".Translate(stats.RoundsPerMinute.ToString("0")), "rpm",
                    preview == null ? (float?)null : (preview.SelfLoading ? preview.RoundsPerMinute : 0f) - stats.RoundsPerMinute, "0", null);
            }
            else if (!stats.HasGas)
            {
                Paragraph(ref y, w, "HDG_Stats_NoGas".Translate(), MutedText);
                if (preview != null && preview.HasGas)
                    StatRow(ref y, w, "HDG_Stats_Rpm".Translate("-"), "rpm", preview.RoundsPerMinute, "0", null);
            }
            else
            {
                if (comp.GasAdjustable)
                {
                    Line(ref y, w, "HDG_Stats_GasSetting".Translate(comp.GasSetting.ToStringPercent()));
                    float value = Widgets.HorizontalSlider(new Rect(0f, y + 2f, w, 18f).ToGame(), comp.GasSetting,
                        GraphWeaponPerformance.MinGasSetting, GraphWeaponPerformance.MaxGasSetting, true);
                    value = Mathf.Round(value * 100f) / 100f;
                    if (Mathf.Abs(value - comp.GasSetting) > 0.001f)
                    {
                        SetGasSetting(value);
                        gasEditing = true;
                    }
                    y += 24f;
                    if (Widgets.ButtonText(new Rect(0f, y, w, 24f).ToGame(), "HDG_Stats_GasReset".Translate())) SetGasSetting(1f);
                    y += 30f;
                }
                else
                {
                    Text.Font = GameFont.Tiny;
                    Paragraph(ref y, w, "HDG_Stats_GasFixed".Translate(), MutedText);
                    Text.Font = GameFont.Small;
                }
                DrawGasGauge(new Rect(0f, y, w, 34f), stats, preview);
                y += 36f;
                StatRow(ref y, w, "HDG_Stats_Rpm".Translate(stats.RoundsPerMinute.ToString("0")), "rpm",
                    preview == null ? (float?)null : (preview.HasGas ? preview.RoundsPerMinute : 0f) - stats.RoundsPerMinute, "0", null);
            }
            StatRow(ref y, w, "HDG_Stats_Flash".Translate(muzzle.Intensity.ToString("0.00")), "flash",
                previewMuzzle == null ? (float?)null : previewMuzzle.Intensity - muzzle.Intensity, "0.00", true);
            StatRow(ref y, w, "HDG_Stats_Smoke".Translate(muzzle.Smoke.ToString("0.00")), "smoke",
                previewMuzzle == null ? (float?)null : previewMuzzle.Smoke - muzzle.Smoke, "0.00", true);
            Text.Font = GameFont.Tiny;
            Paragraph(ref y, w, "HDG_Stats_MuzzleDetail".Translate(muzzle.barrelInches.ToString("0.#"),
                muzzle.device.flashSuppression.ToStringPercent()), MutedText);
            Text.Font = GameFont.Small;
            y += 6f;

            // The reliability model only runs for a faulty setup; hovering a tile that would introduce a fault also shows it.
            if (stats.HasFault || (preview != null && preview.HasFault))
            {
            Heading(ref y, w, "HDG_Stats_Reliability".Translate());
            DrawReliabilityBar(new Rect(0f, y, w, 16f), stats, preview);
            y += 20f;
            StatRow(ref y, w, "HDG_Stats_CycleChance".Translate(stats.CycleChance.ToStringPercent("0.00")), "reliability",
                preview == null ? (float?)null : (preview.CycleChance - stats.CycleChance) * 100f, "0.00", false, "%");
            if (stats.HasFault)
                Paragraph(ref y, w, "HDG_Stats_Stoppage".Translate(stats.RoundsPerStoppage.ToString("0")), Color.white);

            Rect factorsHeader = new Rect(0f, y, w, 24f);
            Widgets.DrawBoxSolid(factorsHeader.ToGame(), new Color(0.13f, 0.145f, 0.15f).ToGame());
            if (Mouse.IsOver(factorsHeader.ToGame())) Widgets.DrawHighlight(factorsHeader.ToGame());
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(6f, y, w - 12f, 24f).ToGame(),
                (factorsOpen ? "-  " : "+  ") + "HDG_Stats_Factors".Translate(stats.factors.Count));
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(factorsHeader.ToGame())) factorsOpen = !factorsOpen;
            y += 28f;
            if (factorsOpen)
            {
                Line(ref y, w, "HDG_Stats_Base".Translate(comp.Frame.baseReliability.ToStringPercent("0.0")));
                foreach (GraphReliabilityFactor factor in stats.factors)
                    Paragraph(ref y, w, "HDG_Stats_Factor".Translate(factor.label, factor.multiplier.ToStringPercent("0.0")),
                        factor.multiplier < 0.97f ? BadText : new Color(1f, 0.85f, 0.6f));
            }
            y += 6f;
            }
            Text.Font = GameFont.Tiny;
            Paragraph(ref y, w, "HDG_Stats_Experimental".Translate(), new Color(0.6f, 0.65f, 0.66f));
            Text.Font = GameFont.Small;
            statsHeight = y;
            Widgets.EndScrollView();
            statsScroll = scroll.ToNative();
        }

        private readonly Dictionary<string, ModularWeaponStatMotion> statMotions = new Dictionary<string, ModularWeaponStatMotion>();

        /// <summary>
        /// The rifle's combat stats as the weapon's stat sheet gives them, and as the hovered tile
        /// would change them (scaled by the change of the part factors).
        /// </summary>
        private List<ModularWeaponStatBar> WeaponStatBars(GraphWeaponStats current, GraphWeaponStats next)
        {
            Thing weapon = comp.parent;
            VerbProperties verb = weapon.def.Verbs?.FirstOrDefault(v => v.isPrimary) ?? weapon.def.Verbs?.FirstOrDefault();
            var bars = new List<ModularWeaponStatBar>();
            ModularWeaponStatBar Add(string key, StatDef stat, string labelKey, float value, float? preview, float maximum,
                string format, bool lowerIsBetter)
            {
                var bar = new ModularWeaponStatBar
                {
                    Key = key, Stat = stat, Label = stat != null ? stat.LabelCap.ToString() : labelKey.Translate().ToString(),
                    Value = value, Preview = preview, Maximum = maximum, Format = format, LowerIsBetter = lowerIsBetter,
                };
                bars.Add(bar);
                return bar;
            }
            float? Scaled(float value, Func<GraphWeaponStats, float> factor)
                => next == null ? (float?)null : value * factor(next) / Mathf.Max(0.0001f, factor(current));
            float mass = weapon.GetStatValue(StatDefOf.Mass);
            Add("mass", StatDefOf.Mass, null, mass, next == null ? (float?)null : mass + next.MassKg - current.MassKg, 6f, null, true);
            if (verb != null)
            {
                float warmup = verb.warmupTime * weapon.GetStatValue(StatDefOf.RangedWeapon_WarmupMultiplier);
                Add("warmup", null, "HD_ModularWeapon_WarmupSeconds", warmup, Scaled(warmup, s => s.WarmupFactor), 3f, "0.###' s'", true);
            }
            float cooldown = weapon.GetStatValue(StatDefOf.RangedWeapon_Cooldown);
            Add("cooldown", StatDefOf.RangedWeapon_Cooldown, null, cooldown, Scaled(cooldown, s => s.CooldownFactor), 3f, null, true);
            if (verb != null)
            {
                float range = verb.range * weapon.GetStatValue(StatDefOf.RangedWeapon_RangeMultiplier);
                Add("range", null, "HD_ModularWeapon_EffectiveRange", range, Scaled(range, s => s.RangeFactor), 45f,
                    "0.#' " + "HD_ModularWeapon_Cells".Translate().ToString() + "'", false);
            }
            if (current.RoundsPerMinute > 0f || next?.RoundsPerMinute > 0f)
                Add("cyclic", null, "HD_ModularWeapon_RoundsPerMinute", current.RoundsPerMinute, next?.RoundsPerMinute, 1200f, "0' rpm'", false);
            float touch = weapon.GetStatValue(StatDefOf.AccuracyTouch), near = weapon.GetStatValue(StatDefOf.AccuracyShort);
            float medium = weapon.GetStatValue(StatDefOf.AccuracyMedium), far = weapon.GetStatValue(StatDefOf.AccuracyLong);
            Add("touch", StatDefOf.AccuracyTouch, null, touch, Scaled(touch, s => s.AccuracyTouchFactor), 1f, null, false).Explanation
                = AccuracyReport(current.Converted.Touch);
            Add("short", StatDefOf.AccuracyShort, null, near, Scaled(near, s => s.AccuracyShortFactor), 1f, null, false).Explanation
                = AccuracyReport(current.Converted.Short);
            Add("medium", StatDefOf.AccuracyMedium, null, medium, Scaled(medium, s => s.AccuracyMediumFactor), 1f, null, false).Explanation
                = AccuracyReport(current.Converted.Medium);
            Add("long", StatDefOf.AccuracyLong, null, far, Scaled(far, s => s.AccuracyLongFactor), 1f, null, false).Explanation
                = AccuracyReport(current.Converted.Long);
            Add("recoilControl", null, "HD_ModularWeapon_RecoilControl", current.Converted.RecoilControl,
                next?.Converted.RecoilControl, 1f, "P0", false);
            Add("handling", null, "HD_ModularWeapon_Handling", current.Converted.Handling, next?.Converted.Handling, 1f, "P0", false);
            return bars;
        }

        private static string AccuracyReport(ModularWeaponAccuracyBand band) =>
            "HD_ModularWeapon_AccuracyBreakdown".Translate(band.MechanicalCeiling.ToStringPercent(),
                band.SightEfficiency.ToStringPercent(), band.HoldEfficiency.ToStringPercent(), band.Accuracy.ToStringPercent());

        private static void Heading(ref float y, float width, string text)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, width, 30f).ToGame(), text);
            Text.Font = GameFont.Small;
            y += 30f;
        }

        private static void Line(ref float y, float width, string text)
        {
            Widgets.Label(new Rect(0f, y, width, StatRowHeight).ToGame(), text);
            y += StatRowHeight;
        }

        private static void Paragraph(ref float y, float width, string text, Color color)
        {
            float height = Text.CalcHeight(text, width);
            GUI.color = color.ToGame();
            Widgets.Label(new Rect(0f, y, width, height).ToGame(), text);
            GUI.color = Color.white.ToGame();
            y += height + 2f;
        }

        /// <summary>
        /// A stat line with the hovered tile's change on the right. <paramref name="lowerIsBetter"/>
        /// colours the change (null: neither better nor worse).
        /// </summary>
        private void StatRow(ref float y, float width, string text, string key, float? delta, string format, bool? lowerIsBetter, string suffix = "")
        {
            const float deltaWidth = 70f;
            Widgets.Label(new Rect(0f, y, width - (delta == null ? 0f : deltaWidth), StatRowHeight).ToGame(), text);
            if (delta != null)
            {
                float d = delta.Value;
                if (Event.current.type == EventType.Repaint) shownDeltas[key] = d;
                bool zero = Mathf.Abs(d) < (format == "0" ? 0.5f : 0.005f);
                string shown = zero ? "±0" : d.ToString("+" + format + ";-" + format) + suffix;
                Color color = zero || lowerIsBetter == null ? (zero ? MutedText : HoverTint)
                    : (d < 0f) == lowerIsBetter.Value ? GoodText : BadText;
                GUI.color = color.ToGame();
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(width - deltaWidth, y, deltaWidth, StatRowHeight).ToGame(), shown);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white.ToGame();
            }
            y += StatRowHeight;
        }

        private static void DrawGasGauge(Rect rect, GraphWeaponPerformance stats, GraphWeaponPerformance preview)
        {
            Rect bar = new Rect(rect.x, rect.y + 4f, rect.width, 12f);
            const float min = 0.4f, max = 2f;
            float Pos(float value) => bar.x + bar.width * Mathf.InverseLerp(min, max, value);
            Widgets.DrawBoxSolid(bar.ToGame(), new Color(0.45f, 0.2f, 0.18f).ToGame());
            Widgets.DrawBoxSolid(new Rect(Pos(GraphWeaponPerformance.NominalLow), bar.y,
                Pos(GraphWeaponPerformance.NominalHigh) - Pos(GraphWeaponPerformance.NominalLow), bar.height).ToGame(),
                new Color(0.25f, 0.45f, 0.28f).ToGame());
            if (preview != null && preview.HasGas && Mathf.Abs(preview.GasBalance - stats.GasBalance) > 0.005f)
            {
                float ghost = Pos(Mathf.Clamp(preview.GasBalance, min, max));
                Widgets.DrawBoxSolid(new Rect(ghost - 2f, bar.y - 3f, 4f, bar.height + 6f).ToGame(), HoverTint.ToGame());
            }
            float marker = Pos(Mathf.Clamp(stats.GasBalance, min, max));
            Widgets.DrawBoxSolid(new Rect(marker - 2f, bar.y - 3f, 4f, bar.height + 6f).ToGame(), Color.white.ToGame());
            Text.Font = GameFont.Tiny;
            string state = stats.GasState == GraphGasState.ShortStroke ? "HDG_Gas_Short".Translate()
                : stats.GasState == GraphGasState.OverGassed ? "HDG_Gas_Over".Translate() : "HDG_Gas_Nominal".Translate();
            Widgets.Label(new Rect(rect.x, bar.yMax + 2f, rect.width, 18f).ToGame(),
                "HDG_Gas_Balance".Translate(stats.GasBalance.ToString("0.00"), state));
            Text.Font = GameFont.Small;
        }

        /// <summary>Rounds between stoppages on a log scale: full at 1000 or more.</summary>
        private static float ReliabilityFill(GraphWeaponPerformance stats)
        {
            if (!stats.CanFire) return 0f;
            float rounds = stats.RoundsPerStoppage;
            return float.IsInfinity(rounds) ? 1f : Mathf.Clamp01((float)Math.Log10(Math.Max(1f, rounds)) / 3f);
        }

        private static void DrawReliabilityBar(Rect bar, GraphWeaponPerformance stats, GraphWeaponPerformance preview)
        {
            float fill = ReliabilityFill(stats);
            Widgets.DrawBoxSolid(bar.ToGame(), new Color(0.16f, 0.17f, 0.18f).ToGame());
            Color color = fill >= 0.8f ? new Color(0.3f, 0.62f, 0.35f) : fill >= 0.5f ? new Color(0.8f, 0.6f, 0.2f) : new Color(0.75f, 0.25f, 0.2f);
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * fill, bar.height).ToGame(), color.ToGame());
            if (preview != null)
            {
                float ghost = ReliabilityFill(preview);
                if (Mathf.Abs(ghost - fill) > 0.002f)
                    Widgets.DrawBoxSolid(new Rect(bar.x + bar.width * ghost - 2f, bar.y - 2f, 4f, bar.height + 4f).ToGame(), HoverTint.ToGame());
            }
            Widgets.DrawBox(bar.ToGame());
        }
    }
}
