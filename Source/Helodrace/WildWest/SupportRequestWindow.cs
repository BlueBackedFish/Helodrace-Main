using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace
{
    // The tabs of the support window. Each service belongs to one.
    public enum SupportCategory
    {
        Artillery,
        Sniper,
        CloseAir,
        Helicopter,
        Logistics,
        Strategic
    }

    // Quick support presets are kept per game, not per radio, so the same
    // presets follow every SCR-300 and station. A preset names a base, a service
    // and an entry; the map is whichever one the radio is calling for.
    public sealed class GameComponent_SupportPresets : GameComponent
    {
        public const int MaxPresets = 12;

        private List<SupportRequest> presets = new List<SupportRequest>();
        private bool panelOpen = true;

        public GameComponent_SupportPresets(Game game)
        {
        }

        public static GameComponent_SupportPresets Current => Verse.Current.Game?.GetComponent<GameComponent_SupportPresets>();

        public List<SupportRequest> Presets => presets;

        public bool PanelOpen
        {
            get => panelOpen;
            set => panelOpen = value;
        }

        public bool Contains(SupportRequest request) => presets.Any(p => SamePreset(p, request));

        public void Toggle(SupportOption option)
        {
            SupportRequest existing = presets.FirstOrDefault(p => SamePreset(p, option.Request));
            if (existing != null)
            {
                presets.Remove(existing);
                return;
            }
            if (presets.Count >= MaxPresets)
            {
                Messages.Message("HD_SupportWindow_PresetsFull".Translate(MaxPresets), MessageTypeDefOf.RejectInput, false);
                return;
            }
            SupportRequest preset = new SupportRequest(option.Base, option.Map, option.Request.service, option.Request.variant)
            {
                label = option.FullLabel(false, false, false)
            };
            presets.Add(preset);
        }

        public void Remove(SupportRequest preset) => presets.Remove(preset);

        public static bool SamePreset(SupportRequest a, SupportRequest b) => a != null && b != null
            && a.forwardBase == b.forwardBase && a.service == b.service && a.variant == b.variant;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref presets, "presets", LookMode.Deep);
            Scribe_Values.Look(ref panelOpen, "panelOpen", true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                presets ??= new List<SupportRequest>();
                presets.RemoveAll(p => p?.forwardBase == null);
            }
        }
    }

    // Requests from a radio, sorted into tabs, with the quick support presets
    // in a panel beside them. Picking an entry closes the window and starts its
    // targeting at once, as the menu did.
    public sealed class Dialog_SupportRequest : Window
    {
        private const float MainWidth = 640f;
        private const float PanelWidth = 260f;
        private const float RowHeight = 32f;
        private const float HeaderHeight = 36f;

        private readonly SupportRadioSource source;
        private readonly Action<SupportRequest> remember;
        private SupportCategory tab;
        private List<SupportOption> options = new List<SupportOption>();
        private readonly Dictionary<SupportRequest, SupportOption> presetOptions = new Dictionary<SupportRequest, SupportOption>();
        private int builtFrame = -1;
        private Vector2 scroll;
        private Vector2 presetScroll;

        public Dialog_SupportRequest(SupportRadioSource source, Action<SupportRequest> remember,
            SupportCategory? initialTab = null)
        {
            this.source = source;
            this.remember = remember;
            doCloseX = true;
            draggable = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
            onlyOneOfTypeAllowed = true;
            Rebuild();
            tab = initialTab ?? FirstTabWithOptions();
        }

        private static GameComponent_SupportPresets Presets => GameComponent_SupportPresets.Current;

        private bool PanelOpen => Presets?.PanelOpen ?? false;

        public override UnityEngine.Vector2 InitialSize => new Vector2(MainWidth + PanelWidth + 18f, 560f).ToGame();

        protected override void SetInitialSizeAndPosition()
        {
            base.SetInitialSizeAndPosition();
            ApplyWidth();
        }

        private void ApplyWidth()
        {
            float width = MainWidth + (PanelOpen ? PanelWidth + 18f : 0f) + Margin * 2f;
            if (Mathf.Abs(windowRect.width - width) > 0.5f)
            {
                windowRect.width = width;
                windowRect.x = Mathf.Clamp(windowRect.x, 0f, UI.screenWidth - width);
            }
        }

        private void Rebuild()
        {
            options = source.ConnectionFailure == null ? SupportRadioMenu.Options(source) : new List<SupportOption>();
            presetOptions.Clear();
            builtFrame = RealTime.frameCount;
        }

        private SupportOption PresetOption(SupportRequest preset)
        {
            if (!presetOptions.TryGetValue(preset, out SupportOption option))
            {
                option = source.ConnectionFailure == null ? SupportRadioMenu.FindPresetOption(source, preset) : null;
                presetOptions[preset] = option;
            }
            return option;
        }

        private SupportCategory FirstTabWithOptions()
        {
            foreach (SupportCategory category in Enum.GetValues(typeof(SupportCategory)))
                if (options.Any(o => o.Category == category)) return category;
            return SupportCategory.Artillery;
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            if (RealTime.frameCount - builtFrame > 20) Rebuild();
            ApplyWidth();
            Rect inRect = gameRect.ToNative();
            Rect main = new Rect(inRect.x, inRect.y, MainWidth, inRect.height);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(main.x, main.y, main.width - 170f, HeaderHeight).ToGame(), "HD_SupportWindow_Title".Translate());
            Text.Font = GameFont.Small;
            string toggle = (PanelOpen ? "HD_SupportWindow_HidePresets" : "HD_SupportWindow_ShowPresets").Translate();
            if (Presets != null && Widgets.ButtonText(new Rect(main.xMax - 160f, main.y + 2f, 150f, 28f).ToGame(), toggle))
            {
                Presets.PanelOpen = !Presets.PanelOpen;
            }

            string failure = source.ConnectionFailure;
            float y = main.y + HeaderHeight;
            if (failure != null)
            {
                GUI.color = Color.gray.ToGame();
                Widgets.Label(new Rect(main.x, y, main.width, 26f).ToGame(), failure);
                GUI.color = Color.white.ToGame();
                y += 26f;
            }

            List<TabRecord> tabs = new List<TabRecord>();
            foreach (SupportCategory category in Enum.GetValues(typeof(SupportCategory)))
            {
                SupportCategory local = category;
                int count = options.Count(o => o.Category == local);
                if (count == 0 && local != tab) continue;
                tabs.Add(new TabRecord(("HD_SupportWindow_Tab_" + local).Translate() + " (" + count + ")",
                    () => { tab = local; scroll = Vector2.Zero; }, tab == local));
            }
            Rect body = new Rect(main.x, y + TabDrawer.TabHeight + 4f, main.width, main.yMax - y - TabDrawer.TabHeight - 4f);
            Widgets.DrawMenuSection(body.ToGame());
            if (tabs.Count > 0) TabDrawer.DrawTabs(body.ToGame(), tabs, 160f);
            DrawOptions(UiMath.Inset(body, 6f));

            if (PanelOpen && Presets != null)
            {
                DrawPresets(new Rect(main.xMax + 18f, inRect.y, PanelWidth, inRect.height));
            }
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
        }

        private void DrawOptions(Rect rect)
        {
            List<SupportOption> shown = options.Where(o => o.Category == tab).ToList();
            if (shown.Count == 0)
            {
                GUI.color = Color.gray.ToGame();
                Widgets.Label(rect.ToGame(), "HD_SupportWindow_Empty".Translate());
                GUI.color = Color.white.ToGame();
                return;
            }
            bool showBase = options.Select(o => o.Base).Distinct().Count() > 1;
            bool showMap = options.Select(o => o.Map).Distinct().Count() > 1;
            Rect view = new Rect(0f, 0f, rect.width - 18f, shown.Count * RowHeight);
            UnityEngine.Vector2 gameScroll = scroll.ToGame();
            Widgets.BeginScrollView(rect.ToGame(), ref gameScroll, view.ToGame());
            scroll = gameScroll.ToNative();
            for (int i = 0; i < shown.Count; i++)
            {
                SupportOption option = shown[i];
                Rect row = new Rect(0f, i * RowHeight, view.width, RowHeight - 2f);
                if (i % 2 == 1) Widgets.DrawLightHighlight(row.ToGame());
                bool inPresets = Presets?.Contains(option.Request) == true;
                Rect presetButton = new Rect(row.x + 2f, row.y + 3f, 26f, row.height - 6f);
                if (Presets != null)
                {
                    if (Widgets.ButtonText(presetButton.ToGame(), inPresets ? "-" : "+"))
                    {
                        Presets.Toggle(option);
                        Presets.PanelOpen = true;
                    }
                    TooltipHandler.TipRegion(presetButton.ToGame(),
                        (inPresets ? "HD_SupportWindow_RemovePreset" : "HD_SupportWindow_AddPreset").Translate());
                }
                Rect entry = new Rect(presetButton.xMax + 6f, row.y, row.width - presetButton.width - 8f, row.height);
                DrawEntry(entry, option, option.FullLabel(showBase, showMap, true), () => Execute(option));
            }
            Widgets.EndScrollView();
        }

        private void DrawPresets(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, HeaderHeight).ToGame(), "HD_SupportWindow_Presets".Translate());
            Text.Font = GameFont.Small;
            Rect body = new Rect(rect.x, rect.y + HeaderHeight, rect.width, rect.height - HeaderHeight);
            Widgets.DrawMenuSection(body.ToGame());
            Rect inner = UiMath.Inset(body, 6f);
            List<SupportRequest> presets = Presets.Presets;
            if (presets.Count == 0)
            {
                GUI.color = Color.gray.ToGame();
                Widgets.Label(inner.ToGame(), "HD_SupportWindow_PresetsEmpty".Translate());
                GUI.color = Color.white.ToGame();
                return;
            }
            Rect view = new Rect(0f, 0f, inner.width - 18f, presets.Count * RowHeight);
            UnityEngine.Vector2 gameScroll = presetScroll.ToGame();
            Widgets.BeginScrollView(inner.ToGame(), ref gameScroll, view.ToGame());
            presetScroll = gameScroll.ToNative();
            SupportRequest removed = null;
            bool showBase = presets.Select(p => p.forwardBase).Distinct().Count() > 1;
            for (int i = 0; i < presets.Count; i++)
            {
                SupportRequest preset = presets[i];
                Rect row = new Rect(0f, i * RowHeight, view.width, RowHeight - 2f);
                Rect remove = new Rect(row.xMax - 26f, row.y + 3f, 24f, row.height - 6f);
                if (Widgets.ButtonText(remove.ToGame(), "-")) removed = preset;
                TooltipHandler.TipRegion(remove.ToGame(), "HD_SupportWindow_RemovePreset".Translate());
                SupportOption option = PresetOption(preset);
                Rect entry = new Rect(row.x, row.y, row.width - remove.width - 4f, row.height);
                if (option == null)
                {
                    GUI.color = Color.gray.ToGame();
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label(UiMath.Inset(entry, 4f).ToGame(), preset.label.Truncate(entry.width - 8f));
                    Text.Anchor = TextAnchor.UpperLeft;
                    GUI.color = Color.white.ToGame();
                    TooltipHandler.TipRegion(entry.ToGame(), preset.label + "\n\n" + "HD_SupportWindow_PresetUnavailable".Translate());
                    continue;
                }
                DrawEntry(entry, option, option.FullLabel(showBase, false, false), () => Execute(option));
            }
            Widgets.EndScrollView();
            if (removed != null) Presets.Remove(removed);
        }

        private static void DrawEntry(Rect entry, SupportOption option, string label, Action execute)
        {
            bool enabled = option.Disabled == null && option.Execute != null;
            Widgets.DrawHighlightIfMouseover(entry.ToGame());
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = (enabled ? Color.white : Color.gray).ToGame();
            Widgets.Label(UiMath.Inset(entry, 4f).ToGame(), label.Truncate(entry.width - 8f));
            GUI.color = Color.white.ToGame();
            Text.Anchor = TextAnchor.UpperLeft;
            string tip = option.Tooltip;
            if (option.Disabled != null) tip = tip.NullOrEmpty() ? option.Disabled : tip + "\n\n" + option.Disabled;
            tip = tip.NullOrEmpty() ? label : label + "\n\n" + tip;
            TooltipHandler.TipRegion(entry.ToGame(), tip);
            if (Widgets.ButtonInvisible(entry.ToGame()))
            {
                if (enabled) execute();
                else Messages.Message(option.Disabled ?? label, MessageTypeDefOf.RejectInput, false);
            }
        }

        private void Execute(SupportOption option)
        {
            Close();
            SupportRadioMenu.Run(option, remember);
        }
    }
}
