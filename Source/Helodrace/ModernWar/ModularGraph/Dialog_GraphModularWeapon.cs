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
    /// <summary>
    /// Experimental modding window for graph-assembled rifles. The left column swaps parts by
    /// slot, the centre draws the rifle from its vector-cut layers with an outline generated
    /// here, and plays installation, firing and charging animations. The right column shows
    /// the experimental gas and reliability model.
    /// </summary>
    public sealed class Dialog_GraphModularWeapon : Window
    {
        private static readonly string[] SlotOrder =
        {
            "lower_receiver", "trigger_group", "pistol_grip", "buffer_tube", "stock", "upper_receiver",
            "carry_handle", "bolt_carrier_group", "barrel", "gas_block", "gas_tube", "handguard", "muzzle", "magazine",
        };

        private static readonly Color Background = new Color(0.075f, 0.085f, 0.09f);
        private static readonly Color PreviewBackground = new Color(0.62f, 0.64f, 0.6f);
        private static readonly Color SelectedTint = new Color(1f, 0.93f, 0.62f);
        private static readonly Color HoverTint = new Color(0.72f, 0.9f, 1f);
        private const float InstallSeconds = 0.38f;
        /// <summary>Selection key of the ammunition row below the part slots.</summary>
        public const string AmmoSlot = "ammunition";
        /// <summary>Time to move into or out of an inspection pose at normal speed.</summary>
        private const float PoseSeconds = 0.35f;
        /// <summary>Time to reassemble from a pose before the rifle fires or is charged.</summary>
        private const float ReassembleSeconds = 0.2f;

        private sealed class Ghost
        {
            public GraphWeaponPartDef part;
            public Vector2 shift;
            public Vector2 slide;
            public double start;
        }

        private sealed class DrawItem
        {
            public GraphPartNode node;
            public GraphWeaponPartDef part;
            public GraphPartLayer layer;
            public Vector2 shift;
            public float alpha;
        }

        private readonly CompGraphModularWeapon comp;
        private readonly GraphWeaponAnimator animator = new GraphWeaponAnimator();
        private readonly Dictionary<GraphWeaponPartDef, double> installedAt = new Dictionary<GraphWeaponPartDef, double>();
        private readonly List<Ghost> ghosts = new List<Ghost>();
        private readonly List<DrawItem> drawItems = new List<DrawItem>();
        private readonly List<string> slots;
        private string selectedSlot;
        private GraphWeaponPartDef hoveredPart;
        private Vector2 partsScroll, candidatesScroll;
        private bool showLinks = true;
        private bool slowMotion;
        private string message;
        private double messageUntil;
        private Vector2 canvasMin, canvasMax;
        private float viewScale;
        private Vector2 viewOrigin;
        // Inspection poses: blend per pose (0 assembled, 1 posed) and the offsets it gives each part.
        private readonly Dictionary<GraphInspectPose, float> poseBlend = new Dictionary<GraphInspectPose, float>();
        private readonly Dictionary<GraphPartNode, Vector2> inspectShift = new Dictionary<GraphPartNode, Vector2>();
        private readonly Dictionary<GraphPartNode, float> inspectAlpha = new Dictionary<GraphPartNode, float>();
        private double lastPoseUpdate = double.NegativeInfinity;
        private Action pendingAction;
        // The demo action of the settled pose, played once per selection.
        private GraphInspectPose demoPose;
        private double demoStart = double.NegativeInfinity;
        private string demoSlot;
        // Catalog row under the mouse: drawn see-through where it would be installed.
        private GraphWeaponPartDef candidate, forcedCandidate, cachedCandidate;
        private List<GraphWeaponPartDef> candidateParts, candidateDropped;
        private GraphPartNode candidateNode;
        private bool candidateSolved;
        private const float CandidateAlpha = 0.55f;
        private const float ReplacedAlpha = 0.3f;

        /// <summary>
        /// Changing ammunition by hand: receivers turn see-through, the charging handle pulls the
        /// carrier back and the extractor drags the chambered round out and flings it away, the
        /// magazine's top round shows the new cartridge, and the carrier runs forward and feeds it.
        /// Times are seconds at normal speed.
        /// </summary>
        private sealed class AmmoChange
        {
            public double start;
            public float slow;
            public ThingDef from, to;
            public bool chambered;
            public bool ejected;
            public float T(double now) => (float)((now - start) / slow);
        }

        private const float AmmoFadeIn = 0.35f, AmmoPullStart = 0.35f, AmmoPullEnd = 0.75f, AmmoShowStart = 1.3f,
            AmmoSwapEnd = 1.6f, AmmoReleaseStart = 2.2f, AmmoReleaseEnd = 2.6f, AmmoEnd = 2.95f, AmmoRoundFlight = 0.9f;
        /// <summary>Draw order of a chambered round (just above the barrel) and of the magazine's top round (above the magazine).</summary>
        private const float ChamberRoundLayer = 10.5f, MagazineRoundLayer = 5.5f;
        private AmmoChange ammoChange;

        public Dialog_GraphModularWeapon(CompGraphModularWeapon comp)
        {
            this.comp = comp;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            closeOnClickedOutside = false;
            slots = comp.Frame.AvailableParts.Select(part => part.slot).Distinct()
                .OrderBy(slot => { int index = Array.IndexOf(SlotOrder, slot); return index < 0 ? int.MaxValue : index; })
                .ThenBy(slot => slot).ToList();
            selectedSlot = slots.FirstOrDefault();
            animator.RoundsLoaded = comp.Performance?.Capacity ?? 0;
        }

        public override UnityEngine.Vector2 InitialSize => new UnityEngine.Vector2(1420f, 860f);

        private static double Now => Waylith.Time.RealtimeSinceStartupAsDouble;

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect inRect = gameRect.ToNative();
            double now = Now;
            animator.SlowMotion = slowMotion ? 14f : 4f;
            animator.Update(now);
            ghosts.RemoveAll(ghost => now - ghost.start > InstallSeconds);
            UpdatePoses(now);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 40f, 34f).ToGame(),
                "HDG_Window_Title".Translate(comp.Frame.LabelCap));
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.7f, 0.75f, 0.78f).ToGame();
            Widgets.Label(new Rect(inRect.x, inRect.y + 32f, inRect.width - 40f, 22f).ToGame(), "HDG_Window_Subtitle".Translate());
            GUI.color = Color.white.ToGame();

            float top = inRect.y + 60f;
            float height = inRect.height - 60f;
            Rect left = new Rect(inRect.x, top, 320f, height);
            Rect right = new Rect(inRect.xMax - 300f, top, 300f, height);
            Rect center = new Rect(left.xMax + 12f, top, right.x - left.xMax - 24f, height);
            DrawSlots(left);
            DrawPreviewPanel(center, now);
            DrawStats(right);
        }

        // ---------------------------------------------------------------- slots

        private void DrawSlots(Rect rect)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), Background.ToGame());
            GraphWeaponAssembly assembly = comp.Assembly;
            // The ammunition is not a part; it gets its own row under the slots.
            int rows = slots.Count + (ShowsAmmo ? 1 : 0);
            float slotsHeight = Mathf.Min(rows * 46f, rect.height * 0.55f);
            Rect slotsRect = new Rect(rect.x + 4f, rect.y + 4f, rect.width - 8f, slotsHeight);
            Rect view = new Rect(0f, 0f, slotsRect.width - 16f, rows * 46f);
            UnityEngine.Vector2 scroll = partsScroll.ToGame();
            Widgets.BeginScrollView(slotsRect.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < slots.Count; i++)
                DrawSlotRow(new Rect(0f, i * 46f, view.width, 44f), slots[i], assembly);
            if (ShowsAmmo) DrawAmmoRow(new Rect(0f, slots.Count * 46f, view.width, 44f));
            Widgets.EndScrollView();
            partsScroll = scroll.ToNative();

            Rect candidates = new Rect(rect.x + 4f, slotsRect.yMax + 8f, rect.width - 8f, rect.yMax - slotsRect.yMax - 12f);
            DrawCandidates(candidates, assembly);
        }

        private void DrawSlotRow(Rect row, string slot, GraphWeaponAssembly assembly)
        {
            GraphPartNode node = assembly.InSlot(slot);
            bool selected = slot == selectedSlot;
            Widgets.DrawBoxSolid(row.ToGame(), (selected ? new Color(0.22f, 0.24f, 0.2f) : new Color(0.12f, 0.13f, 0.14f)).ToGame());
            if (node != null && node.def == hoveredPart) Widgets.DrawHighlight(row.ToGame());
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.65f, 0.7f, 0.72f).ToGame();
            Widgets.Label(new Rect(row.x + 6f, row.y + 2f, row.width - 12f, 16f).ToGame(), SlotLabel(slot));
            Text.Font = GameFont.Small;
            GUI.color = (node == null ? new Color(0.6f, 0.45f, 0.4f) : Color.white).ToGame();
            string text = node == null ? "HDG_Slot_Empty".Translate().ToString() : node.def.LabelCap.ToString();
            Widgets.Label(new Rect(row.x + 6f, row.y + 17f, row.width - 12f, 24f).ToGame(), text);
            GUI.color = Color.white.ToGame();
            if (node != null && node.links.Count > 1)
            {
                // Mark parts carried by more than one parent.
                Text.Font = GameFont.Tiny;
                GUI.color = new Color(0.55f, 0.85f, 1f).ToGame();
                Widgets.Label(new Rect(row.xMax - 74f, row.y + 2f, 70f, 16f).ToGame(),
                    "HDG_Slot_Parents".Translate(node.links.Count));
                GUI.color = Color.white.ToGame();
                Text.Font = GameFont.Small;
            }
            if (node != null) TooltipHandler.TipRegion(row.ToGame(), PartTooltip(node));
            if (Widgets.ButtonInvisible(row.ToGame())) selectedSlot = slot;
        }

        private bool ShowsAmmo => comp.Frame.ammunition.Count > 0 && !GraphAmmo.CombatExtendedActive;

        private void DrawAmmoRow(Rect row)
        {
            bool selected = selectedSlot == AmmoSlot;
            Widgets.DrawBoxSolid(row.ToGame(), (selected ? new Color(0.22f, 0.24f, 0.2f) : new Color(0.12f, 0.13f, 0.14f)).ToGame());
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.65f, 0.7f, 0.72f).ToGame();
            Widgets.Label(new Rect(row.x + 6f, row.y + 2f, row.width - 12f, 16f).ToGame(), SlotLabel(AmmoSlot));
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            Widgets.Label(new Rect(row.x + 6f, row.y + 17f, row.width - 12f, 24f).ToGame(), comp.Ammo?.LabelCap.ToString() ?? "");
            if (comp.Ammo != null) TooltipHandler.TipRegion(row.ToGame(), comp.Ammo.description ?? "");
            if (Widgets.ButtonInvisible(row.ToGame())) selectedSlot = AmmoSlot;
        }

        /// <summary>The frame's cartridges, with the round drawn beside each name.</summary>
        private void DrawAmmoOptions(Rect rect)
        {
            List<GraphAmmoOption> options = comp.Frame.ammunition;
            const float rowHeight = 50f;
            Rect view = new Rect(0f, 0f, rect.width - 16f, options.Count * rowHeight);
            UnityEngine.Vector2 scroll = candidatesScroll.ToGame();
            Widgets.BeginScrollView(rect.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < options.Count; i++)
            {
                GraphAmmoOption option = options[i];
                Rect row = new Rect(0f, i * rowHeight, view.width, rowHeight - 4f);
                bool loaded = option.ammo == comp.Ammo;
                ResearchProjectDef missing = GraphAmmo.MissingResearch(option.ammo);
                Widgets.DrawBoxSolid(row.ToGame(), (loaded ? new Color(0.2f, 0.27f, 0.2f) : new Color(0.13f, 0.14f, 0.15f)).ToGame());
                if (Mouse.IsOver(row.ToGame())) Widgets.DrawHighlight(row.ToGame());
                Texture2D round = ContentFinder<Texture2D>.Get(option.roundTexPath, false);
                const float imageWidth = 72f;
                if (round != null)
                {
                    float height = imageWidth * round.height / round.width;
                    GUI.DrawTexture(new Rect(row.x + 6f, row.y + row.height * 0.5f - height * 0.5f, imageWidth, height).ToGame(), round);
                }
                float textX = row.x + imageWidth + 14f;
                GUI.color = (missing == null || loaded ? Color.white : new Color(0.55f, 0.55f, 0.55f)).ToGame();
                Widgets.Label(new Rect(textX, row.y + 3f, row.xMax - textX - 4f, 22f).ToGame(), option.ammo.LabelCap);
                Text.Font = GameFont.Tiny;
                string status = loaded ? "HDG_Ammo_Loaded".Translate().ToString()
                    : missing != null ? "HDG_Ammo_Research".Translate(missing.LabelCap).ToString()
                    : "HDG_Ammo_Available".Translate().ToString();
                GUI.color = (missing != null && !loaded ? new Color(0.85f, 0.5f, 0.45f) : new Color(0.65f, 0.75f, 0.7f)).ToGame();
                Widgets.Label(new Rect(textX, row.y + 25f, row.xMax - textX - 4f, 18f).ToGame(), status);
                Text.Font = GameFont.Small;
                GUI.color = Color.white.ToGame();
                TooltipHandler.TipRegion(row.ToGame(), option.ammo.description ?? "");
                if (!loaded && missing == null && Widgets.ButtonInvisible(row.ToGame())) ChangeAmmo(option.ammo);
            }
            Widgets.EndScrollView();
            candidatesScroll = scroll.ToNative();
        }

        private void DrawCandidates(Rect rect, GraphWeaponAssembly assembly)
        {
            if (Event.current.type == EventType.Repaint) candidate = null;
            if (selectedSlot == null) return;
            if (selectedSlot == AmmoSlot)
            {
                Widgets.DrawLineHorizontal(rect.x, rect.y - 4f, rect.width);
                DrawAmmoOptions(rect);
                return;
            }
            Widgets.DrawLineHorizontal(rect.x, rect.y - 4f, rect.width);
            GraphPartNode current = assembly.InSlot(selectedSlot);
            List<GraphWeaponPartDef> options = comp.Frame.AvailableParts.Where(part => part.slot == selectedSlot).ToList();
            float rowHeight = 50f;
            float y = 0f;
            Rect view = new Rect(0f, 0f, rect.width - 16f, (options.Count + 1) * rowHeight);
            UnityEngine.Vector2 scroll = candidatesScroll.ToGame();
            Widgets.BeginScrollView(rect.ToGame(), ref scroll, view.ToGame());
            if (current != null)
            {
                Rect row = new Rect(0f, y, view.width, rowHeight - 4f);
                List<GraphWeaponPartDef> dropped;
                GraphWeaponAssembly.Remove(comp.Parts.ToList(), current.def, out dropped);
                string tip = "HDG_Remove_Desc".Translate() + DroppedText(dropped, current.def);
                TooltipHandler.TipRegion(row.ToGame(), tip);
                if (Widgets.ButtonText(row.ToGame(), "HDG_Remove".Translate(current.def.LabelCap))) RemovePart(current.def);
                y += rowHeight;
            }
            foreach (GraphWeaponPartDef option in options)
            {
                Rect row = new Rect(0f, y, view.width, rowHeight - 4f);
                y += rowHeight;
                bool installed = current != null && current.def == option;
                List<GraphWeaponPartDef> dropped = null;
                bool loose = false;
                List<GraphWeaponPartDef> result = installed ? null
                    : GraphWeaponAssembly.Install(comp.Parts.ToList(), option, out dropped, out loose);
                Widgets.DrawBoxSolid(row.ToGame(), (installed ? new Color(0.2f, 0.27f, 0.2f) : new Color(0.13f, 0.14f, 0.15f)).ToGame());
                if (Mouse.IsOver(row.ToGame()))
                {
                    Widgets.DrawHighlight(row.ToGame());
                    if (result != null && Event.current.type == EventType.Repaint) candidate = option;
                }
                GUI.color = (installed || result != null ? Color.white : new Color(0.55f, 0.55f, 0.55f)).ToGame();
                Widgets.Label(new Rect(row.x + 6f, row.y + 3f, row.width - 12f, 22f).ToGame(), option.LabelCap);
                Text.Font = GameFont.Tiny;
                string status = installed ? "HDG_Candidate_Installed".Translate().ToString()
                    : result == null ? "HDG_Candidate_NoMount".Translate(MissingText(assembly, option)).ToString()
                    : loose ? "HDG_Candidate_Loose".Translate().ToString()
                    : dropped.Count > (current != null ? 1 : 0) ? "HDG_Candidate_Drops".Translate(dropped.Count - (current != null ? 1 : 0)).ToString()
                    : "HDG_Candidate_Fits".Translate().ToString();
                GUI.color = (result == null && !installed ? new Color(0.85f, 0.5f, 0.45f)
                    : loose ? new Color(1f, 0.72f, 0.35f) : new Color(0.65f, 0.75f, 0.7f)).ToGame();
                Widgets.Label(new Rect(row.x + 6f, row.y + 25f, row.width - 12f, 18f).ToGame(), status);
                Text.Font = GameFont.Small;
                GUI.color = Color.white.ToGame();
                string tip = option.description ?? "";
                if (result != null) tip += DroppedText(dropped, current?.def);
                if (!tip.NullOrEmpty()) TooltipHandler.TipRegion(row.ToGame(), tip);
                if (result != null && Widgets.ButtonInvisible(row.ToGame())) InstallPart(option, result, dropped, loose);
            }
            Widgets.EndScrollView();
            candidatesScroll = scroll.ToNative();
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

        private void InstallPart(GraphWeaponPartDef part, List<GraphWeaponPartDef> next,
            List<GraphWeaponPartDef> dropped, bool loose)
        {
            double now = Now;
            AddGhosts(dropped, now);
            comp.SetParts(next);
            installedAt[part] = now;
            // Children that stayed may have moved to a new parent position; replay their slide too.
            foreach (GraphPartNode child in comp.Assembly.Children(comp.Assembly.NodeFor(part)))
                installedAt[child.def] = now;
            if (loose) ShowMessage("HDG_Message_LooseFit".Translate(part.LabelCap));
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            AfterPartsChanged();
        }

        private void RemovePart(GraphWeaponPartDef part)
        {
            List<GraphWeaponPartDef> dropped;
            List<GraphWeaponPartDef> next = GraphWeaponAssembly.Remove(comp.Parts.ToList(), part, out dropped);
            AddGhosts(dropped, Now);
            comp.SetParts(next);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            AfterPartsChanged();
        }

        private void AfterPartsChanged()
        {
            ForgetCandidate();
            GraphWeaponPerformance stats = comp.Performance;
            if (stats != null && stats.Capacity == 0) animator.RoundsLoaded = 0;
            else if (stats != null && (animator.RoundsLoaded <= 0 || animator.RoundsLoaded > stats.Capacity))
                animator.RoundsLoaded = stats.Capacity;
        }

        private void AddGhosts(List<GraphWeaponPartDef> dropped, double now)
        {
            GraphWeaponAssembly assembly = comp.Assembly;
            foreach (GraphWeaponPartDef part in dropped)
            {
                GraphPartNode node = assembly.NodeFor(part);
                if (node == null || !node.supported) continue;
                ghosts.Add(new Ghost { part = part, shift = node.shift + InspectShiftOf(node), slide = SlideDirection(node), start = now });
                installedAt.Remove(part);
            }
        }

        // ---------------------------------------------------------------- preview

        private void DrawPreviewPanel(Rect rect, double now)
        {
            Rect toolbar = new Rect(rect.x, rect.y, rect.width, 30f);
            Rect area = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            GraphWeaponPerformance stats = comp.Performance;

            float x = toolbar.x;
            if (Button(ref x, toolbar, 90f, "HDG_Button_Fire".Translate())) Fire();
            if (Button(ref x, toolbar, 100f, "HDG_Button_Charge".Translate())) Charge();
            if (Button(ref x, toolbar, 90f, "HDG_Button_Reload".Translate()))
                animator.RoundsLoaded = stats.Capacity;
            x += 8f;
            Rect slowRect = new Rect(x, toolbar.y + 4f, 118f, 24f);
            Widgets.CheckboxLabeled(slowRect.ToGame(), "HDG_Toggle_SlowMotion".Translate(), ref slowMotion);
            Rect linkRect = new Rect(slowRect.xMax + 12f, toolbar.y + 4f, 140f, 24f);
            Widgets.CheckboxLabeled(linkRect.ToGame(), "HDG_Toggle_Links".Translate(), ref showLinks);
            Rect factoryRect = new Rect(toolbar.xMax - 104f, toolbar.y, 104f, toolbar.height);
            if (factoryRect.x > linkRect.xMax + 6f && Widgets.ButtonText(factoryRect.ToGame(), "HDG_Button_Factory".Translate()))
            {
                AddGhosts(comp.Parts.ToList(), now);
                comp.ResetToFactory();
                foreach (GraphWeaponPartDef part in comp.Parts) installedAt[part] = now;
                AfterPartsChanged();
            }

            Widgets.DrawBoxSolid(area.ToGame(), PreviewBackground.ToGame());
            GUI.BeginGroup(area.ToGame());
            Rect local = new Rect(0f, 0f, area.width, area.height);
            BuildDrawItems(now);
            FitView(local);
            DrawAssembly(now);
            DrawCasings(now);
            DrawEjectedRound(now);
            DrawAmmoChangeLabel(now);
            DrawMuzzleFlash(now);
            if (showLinks) DrawLinks();
            DrawPreviewStatus(local, stats);
            HandlePreviewMouse(local);
            GUI.EndGroup();
        }

        /// <summary>Pulls the trigger once (one burst for burst and automatic triggers).</summary>
        public void Fire()
        {
            if (ammoChange != null || WaitForReassembly(Fire)) return;
            GraphWeaponPerformance stats = comp.Performance;
            animator.Fire(Now, stats, EjectionPort());
            if (!stats.CanFire) ShowMessage("HDG_Message_CannotFire".Translate(MissingSlotsText(stats)));
        }

        /// <summary>Works the charging handle: clears a stoppage and chambers a round.</summary>
        public void Charge()
        {
            if (ammoChange != null || WaitForReassembly(Charge)) return;
            GraphWeaponPerformance stats = comp.Performance;
            animator.Charge(Now, EjectionPort());
            if (stats.Capacity > 0 && animator.RoundsLoaded <= 0) animator.RoundsLoaded = stats.Capacity;
        }

        public bool SlowMotion { get => slowMotion; set => slowMotion = value; }

        public GraphWeaponAnimator Animator => animator;

        /// <summary>Selects a slot as if its row were clicked.</summary>
        public void SelectSlot(string slot) => selectedSlot = slot;

        /// <summary>How far the inspection pose has moved the part in <paramref name="slot"/>, in canvas pixels.</summary>
        public Vector2 InspectOffset(string slot) => InspectShiftOf(comp.Assembly.InSlot(slot));

        /// <summary>How far the window is into the inspection pose of <paramref name="slot"/> (0 assembled, 1 posed).</summary>
        public float PoseProgress(string slot)
        {
            foreach (KeyValuePair<GraphInspectPose, float> entry in poseBlend)
                if (entry.Key.slot == slot) return entry.Value;
            return 0f;
        }

        /// <summary>Carrier travel drawn now, from firing or from a pose's demo (0 forward, 1 fully back).</summary>
        public float CurrentCarrierTravel => CarrierTravel(Now);

        /// <summary>Trigger angle drawn now, from firing or from a pose's demo.</summary>
        public float CurrentTriggerAngle => Mathf.Max(animator.TriggerAngle(Now), DemoTriggerAngle(Now));

        /// <summary>Shows <paramref name="part"/> as if its catalog row were under the mouse (null to stop).</summary>
        public void PreviewCandidate(GraphWeaponPartDef part) => forcedCandidate = part;

        /// <summary>The catalog part drawn see-through on the rifle, if any.</summary>
        public GraphWeaponPartDef ShownCandidate => candidateNode != null ? cachedCandidate : null;

        /// <summary>True while the rifle is cycling or a held shot waits for the rifle to reassemble.</summary>
        public bool Working => pendingAction != null || ammoChange != null || animator.Busy(Now);

        /// <summary>
        /// Loads another cartridge by hand, playing the change; false when the rifle is busy or
        /// the frame does not list it. The new cartridge is loaded at once; the animation follows.
        /// </summary>
        public bool ChangeAmmo(ThingDef ammo)
        {
            if (ammo == null || ammo == comp.Ammo || comp.Frame.AmmoOption(ammo) == null || Working) return false;
            if (WaitForReassembly(() => ChangeAmmo(ammo))) return true;
            double now = Now;
            ammoChange = new AmmoChange
            {
                start = now, slow = animator.SlowMotion / 4f, from = comp.Ammo, to = ammo,
                chambered = animator.RoundsLoaded > 0,
            };
            comp.SetAmmo(ammo);
            // Working the handle clears a stoppage as charging would.
            if (animator.Stoppage != GraphStoppage.None) animator.Charge(now, EjectionPort());
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            return true;
        }

        /// <summary>Seconds into the running ammunition change at normal speed, or -1.</summary>
        public float AmmoChangeTime => ammoChange == null ? -1f : ammoChange.T(Now);

        /// <summary>Opacity the inspection pose gives the part in <paramref name="slot"/>.</summary>
        public float InspectOpacity(string slot) => InspectAlphaOf(comp.Assembly.InSlot(slot));

        // ---------------------------------------------------------------- inspection poses

        /// <summary>
        /// A pose that does not stay while firing is undone first: the action waits until the
        /// rifle is back together.
        /// </summary>
        private bool WaitForReassembly(Action action)
        {
            if (pendingAction != null) return true;
            foreach (KeyValuePair<GraphInspectPose, float> entry in poseBlend)
                if (!entry.Key.keepWhileFiring && entry.Value > 0.001f)
                {
                    pendingAction = action;
                    return true;
                }
            return false;
        }

        private void UpdatePoses(double now)
        {
            float delta = double.IsNegativeInfinity(lastPoseUpdate) ? 0f : (float)Math.Min(0.1, Math.Max(0.0, now - lastPoseUpdate));
            lastPoseUpdate = now;
            float slow = animator.SlowMotion / 4f;
            bool busy = animator.Busy(now) || pendingAction != null || ammoChange != null;
            if (ammoChange != null)
            {
                float t = ammoChange.T(now);
                if (!ammoChange.ejected && t >= AmmoPullEnd)
                {
                    // The round pulled from the chamber is thrown away.
                    ammoChange.ejected = true;
                    if (ammoChange.chambered && animator.RoundsLoaded > 0) animator.RoundsLoaded--;
                }
                if (t >= AmmoEnd) ammoChange = null;
            }
            bool settling = false;
            foreach (GraphInspectPose pose in comp.Frame.inspectPoses)
            {
                bool hold = busy && !pose.keepWhileFiring;
                float target = pose.slot == selectedSlot && !hold ? 1f : 0f;
                float seconds = (hold ? ReassembleSeconds : PoseSeconds) * slow;
                float blend;
                poseBlend.TryGetValue(pose, out blend);
                blend = Mathf.MoveTowards(blend, target, delta / seconds);
                poseBlend[pose] = blend;
                if (hold && blend > 0f) settling = true;
            }
            if (pendingAction != null && !settling)
            {
                Action action = pendingAction;
                pendingAction = null;
                action();
            }
            if (demoSlot != selectedSlot)
            {
                demoSlot = selectedSlot;
                demoPose = null;
                demoStart = double.NegativeInfinity;
            }
            foreach (KeyValuePair<GraphInspectPose, float> entry in poseBlend)
                if (entry.Key.slot == selectedSlot && entry.Key.demo != GraphInspectDemo.None
                    && entry.Value >= 1f && demoPose == null && !animator.Busy(now))
                {
                    demoPose = entry.Key;
                    demoStart = now;
                }

            inspectShift.Clear();
            inspectAlpha.Clear();
            GraphWeaponAssembly assembly = comp.Assembly;
            foreach (KeyValuePair<GraphInspectPose, float> entry in poseBlend)
            {
                if (entry.Value <= 0f) continue;
                GraphInspectPose pose = entry.Key;
                float eased = entry.Value * entry.Value * (3f - 2f * entry.Value);
                // Full offsets of this pose so far, so a later move clears parts where earlier ones put them.
                var posed = new Dictionary<GraphPartNode, Vector2>();
                foreach (GraphInspectMove move in pose.moves)
                {
                    GraphPartNode node = assembly.InSlot(move.slot);
                    if (node == null || !node.supported) continue;
                    Vector2 offset = MoveOffset(assembly, node, move, pose, posed);
                    // A part an earlier move already placed stays there (the buffer eased out of the
                    // receiver is not carried off again by the tube it hangs from).
                    var placed = new HashSet<GraphPartNode>(posed.Keys);
                    foreach (GraphPartNode moved in WithDescendants(assembly, node))
                    {
                        if (moved != node && placed.Contains(moved)) continue;
                        Vector2 previous;
                        posed.TryGetValue(moved, out previous);
                        posed[moved] = previous + offset;
                        inspectShift[moved] = InspectShiftOf(moved) + offset * eased;
                    }
                }
                foreach (string slot in pose.fades)
                {
                    GraphPartNode node = assembly.InSlot(slot);
                    if (node != null) inspectAlpha[node] = InspectAlphaOf(node) * Mathf.Lerp(1f, pose.fadeAlpha, eased);
                }
            }
        }

        /// <summary>
        /// Full offset of one move: a share of the part's own size, or the distance along the
        /// move's direction that takes the part clear of the parts it should uncover. Clearing is
        /// measured from where the pose's earlier moves put those parts, so any stock or
        /// suppressor works.
        /// </summary>
        private static Vector2 MoveOffset(GraphWeaponAssembly assembly, GraphPartNode node, GraphInspectMove move,
            GraphInspectPose pose, Dictionary<GraphPartNode, Vector2> posed)
        {
            Vector2 movedMin, movedMax;
            if (!Bounds(node, out movedMin, out movedMax)) return Vector2.Zero;
            Vector2 own;
            if (posed.TryGetValue(node, out own)) { movedMin += own; movedMax += own; }
            Vector2 direction = move.direction.Value;
            if (move.fraction > 0f)
            {
                Vector2 size = movedMax - movedMin;
                return new Vector2(Math.Sign(direction.X) * size.X, Math.Sign(direction.Y) * size.Y) * move.fraction;
            }
            Vector2 clearMin = new Vector2(float.MaxValue), clearMax = new Vector2(float.MinValue);
            bool any = false;
            List<string> clearOf = move.clearOf.Count > 0 ? move.clearOf : new List<string> { pose.slot };
            foreach (string slot in clearOf)
            {
                GraphPartNode other = assembly.InSlot(slot);
                Vector2 min, max;
                if (other == null || other == node || !other.supported || !Bounds(other, out min, out max)) continue;
                Vector2 moved;
                if (posed.TryGetValue(other, out moved)) { min += moved; max += moved; }
                clearMin = Vector2.Min(clearMin, min);
                clearMax = Vector2.Max(clearMax, max);
                any = true;
            }
            if (!any) return Vector2.Zero;
            float x = direction.X > 0f ? clearMax.X + move.gap - movedMin.X
                : direction.X < 0f ? movedMax.X - (clearMin.X - move.gap) : 0f;
            float y = direction.Y > 0f ? clearMax.Y + move.gap - movedMin.Y
                : direction.Y < 0f ? movedMax.Y - (clearMin.Y - move.gap) : 0f;
            return new Vector2(Math.Sign(direction.X) * Math.Max(0f, x), Math.Sign(direction.Y) * Math.Max(0f, y));
        }

        private static bool Bounds(GraphPartNode node, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue);
            max = new Vector2(float.MinValue);
            foreach (GraphPartLayer layer in node.def.layers)
            {
                Vector2 corner = layer.offset.Value + node.shift;
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner + layer.size.Value);
            }
            return node.def.layers.Count > 0;
        }

        /// <summary>
        /// The part and everything it positions. Parts it only supports (the bolt carrier group
        /// resting on the buffer) stay where their positioning parent holds them.
        /// </summary>
        private static IEnumerable<GraphPartNode> WithDescendants(GraphWeaponAssembly assembly, GraphPartNode root)
        {
            var seen = new HashSet<GraphPartNode> { root };
            var open = new Queue<GraphPartNode>();
            open.Enqueue(root);
            while (open.Count > 0)
            {
                GraphPartNode node = open.Dequeue();
                yield return node;
                foreach (GraphPartNode child in assembly.Children(node))
                    if (child.supported && child.links.Any(link => link.provider == node && link.link.positions) && seen.Add(child))
                        open.Enqueue(child);
            }
        }

        private const float CarrierDemoSeconds = 1.1f;
        private const float TriggerDemoSeconds = 1.3f;

        /// <summary>Progress through the running demo of <paramref name="kind"/>, or -1 when none runs.</summary>
        private float DemoTime(double now, GraphInspectDemo kind, float seconds)
        {
            if (demoPose == null || demoPose.demo != kind || animator.Busy(now) || ammoChange != null) return -1f;
            float t = (float)((now - demoStart) / (seconds * animator.SlowMotion / 4f));
            return t >= 0f && t <= 1f ? t : -1f;
        }

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private float CarrierTravel(double now)
        {
            float t = DemoTime(now, GraphInspectDemo.CarrierCycle, CarrierDemoSeconds);
            float demo = t < 0f ? 0f : demoPose.demoTravel * (t < 0.45f ? Smooth01(t / 0.45f) : t < 0.55f ? 1f : 1f - Smooth01((t - 0.55f) / 0.45f));
            return Mathf.Max(Mathf.Max(animator.CarrierTravel(now), demo), AmmoHandleTravel(now));
        }

        /// <summary>Handle and carrier travel of the ammunition change: pulled back, held, released.</summary>
        private float AmmoHandleTravel(double now)
        {
            if (ammoChange == null) return 0f;
            float t = ammoChange.T(now);
            if (t < AmmoReleaseStart) return Smooth01((t - AmmoPullStart) / (AmmoPullEnd - AmmoPullStart));
            return 1f - Smooth01((t - AmmoReleaseStart) / (AmmoReleaseEnd - AmmoReleaseStart));
        }

        /// <summary>How far the receivers have turned see-through for the ammunition change (0 solid, 1 faded).</summary>
        private float AmmoCutaway(double now)
        {
            if (ammoChange == null) return 0f;
            float t = ammoChange.T(now);
            return Smooth01(t / AmmoFadeIn) * (1f - Smooth01((t - AmmoReleaseEnd) / (AmmoEnd - AmmoReleaseEnd)));
        }

        // Trigger pull demo: squeeze, hammer falls, trigger resets, hammer is cocked again.
        private float DemoTriggerAngle(double now)
        {
            float t = DemoTime(now, GraphInspectDemo.TriggerPull, TriggerDemoSeconds);
            return t < 0f ? 0f : 14f * Smooth01(t / 0.2f) * (1f - Smooth01((t - 0.5f) / 0.12f));
        }

        private float DemoHammerAngle(double now)
        {
            float t = DemoTime(now, GraphInspectDemo.TriggerPull, TriggerDemoSeconds);
            return t < 0f ? 0f : 38f * Smooth01((t - 0.2f) / 0.04f) * (1f - Smooth01((t - 0.7f) / 0.2f));
        }

        /// <summary>Solves the rifle with the hovered catalog part once per hover.</summary>
        private void UpdateCandidate()
        {
            GraphWeaponPartDef shown = forcedCandidate ?? candidate;
            if (shown == cachedCandidate && candidateSolved) return;
            cachedCandidate = shown;
            candidateSolved = true;
            candidateNode = null;
            candidateParts = null;
            candidateDropped = null;
            if (shown == null || comp.Assembly.NodeFor(shown) != null) return;
            bool loose;
            candidateParts = GraphWeaponAssembly.Install(comp.Parts.ToList(), shown, out candidateDropped, out loose);
            if (candidateParts == null) return;
            GraphPartNode node = GraphWeaponAssembly.Solve(candidateParts).NodeFor(shown);
            if (node != null && node.supported) candidateNode = node;
        }

        private void ForgetCandidate()
        {
            candidateSolved = false;
            cachedCandidate = null;
            candidateNode = null;
            candidateParts = null;
            candidateDropped = null;
        }

        private Texture2D RoundTexture(ThingDef ammo)
        {
            GraphAmmoOption option = comp.Frame.AmmoOption(ammo);
            return option == null ? null : ContentFinder<Texture2D>.Get(option.roundTexPath, false);
        }

        /// <summary>Where a chambered round's image sits now, following the upper receiver's pose.</summary>
        private Vector2? ChamberPoint()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.chamberRound != null) return node.def.chamberRound.Value + node.shift + InspectShiftOf(node);
            return null;
        }

        /// <summary>Where the magazine's top round sits now, following the magazine's pose.</summary>
        private Vector2? MagazinePoint()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.magazineRound != null) return node.def.magazineRound.Value + node.shift + InspectShiftOf(node);
            return null;
        }

        private void AddRound(ThingDef ammo, Vector2 position, float layer, float alpha)
        {
            Texture2D texture = RoundTexture(ammo);
            if (texture == null || alpha <= 0.01f) return;
            var image = new GraphPartLayer
            {
                texPath = comp.Frame.AmmoOption(ammo).roundTexPath,
                offset = new GraphPoint { x = position.X, y = position.Y },
                size = new GraphPoint { x = texture.width, y = texture.height },
                layer = layer,
            };
            drawItems.Add(new DrawItem { layer = image, shift = Vector2.Zero, alpha = alpha });
        }

        /// <summary>
        /// The chambered round and the magazine's top round. Both sit inside the receivers, so they
        /// show only where the receivers are cut away (ammunition change, bolt or trigger poses).
        /// </summary>
        private void AddRounds(double now)
        {
            Vector2? chamber = ChamberPoint(), magazine = MagazinePoint();
            float travel = comp.Frame.carrierTravel;
            if (ammoChange != null)
            {
                float t = ammoChange.T(now);
                if (chamber != null && ammoChange.chambered && t < AmmoPullEnd)
                    AddRound(ammoChange.from, chamber.Value - new Vector2(AmmoHandleTravel(now) * travel, 0f), ChamberRoundLayer, 1f);
                if (magazine != null && animator.RoundsLoaded > 0)
                {
                    float swap = Smooth01((t - AmmoShowStart) / (AmmoSwapEnd - AmmoShowStart));
                    AddRound(ammoChange.from, magazine.Value, MagazineRoundLayer, 1f - swap);
                    AddRound(ammoChange.to, magazine.Value, MagazineRoundLayer, swap);
                    if (chamber != null && t >= AmmoReleaseStart)
                    {
                        // The carrier strips the top round and rides it up the feed ramp into the chamber.
                        float feed = 1f - AmmoHandleTravel(now);
                        float x = Mathf.Lerp(magazine.Value.X, chamber.Value.X, feed);
                        float y = Mathf.Lerp(magazine.Value.Y, chamber.Value.Y, Smooth01(feed * 1.6f));
                        AddRound(ammoChange.to, new Vector2(x, y), ChamberRoundLayer, 1f);
                    }
                }
                return;
            }
            // Outside the change the rounds sit still; they show through whatever is see-through.
            if (animator.Busy(now) || animator.RoundsLoaded <= 0) return;
            if (chamber != null) AddRound(comp.Ammo, chamber.Value, ChamberRoundLayer, Mathf.Clamp01((1f - ChamberCoverAlpha()) / 0.82f));
            if (magazine != null && animator.RoundsLoaded > 1) AddRound(comp.Ammo, magazine.Value, MagazineRoundLayer, 1f);
        }

        /// <summary>Opacity of the upper receiver, which hides the chambered round's brass where the barrel does not.</summary>
        private float ChamberCoverAlpha()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.chamberRound != null) return InspectAlphaOf(node);
            return 1f;
        }

        /// <summary>The live round pulled from the chamber, flung out of the port more slowly than an empty case.</summary>
        private void DrawEjectedRound(double now)
        {
            if (ammoChange == null || !ammoChange.chambered) return;
            Vector2? chamber = ChamberPoint();
            Texture2D texture = RoundTexture(ammoChange.from);
            if (chamber == null || texture == null) return;
            float s = (ammoChange.T(now) - AmmoPullEnd) / AmmoRoundFlight;
            if (s < 0f || s > 1f) return;
            Vector2 start = chamber.Value - new Vector2(comp.Frame.carrierTravel, 0f) + new Vector2(texture.width, texture.height) * 0.5f;
            Vector2 canvas = start + new Vector2(0.7f * 260f * s, -0.7f * 420f * s + 620f * s * s);
            Vector2 screen = ToScreen(canvas);
            Vector2 size = new Vector2(texture.width, texture.height) * viewScale;
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - s) * 3f)).ToGame();
            UnityEngine.Matrix4x4 saved = GUI.matrix;
            UI.RotateAroundPivot(-320f * s, screen.ToGame());
            GUI.DrawTexture(new Rect(screen.X - size.X * 0.5f, screen.Y - size.Y * 0.5f, size.X, size.Y).ToGame(), texture);
            GUI.matrix = saved;
            GUI.color = previous;
        }

        /// <summary>Names the new cartridge above the magazine while it is shown.</summary>
        private void DrawAmmoChangeLabel(double now)
        {
            if (ammoChange == null) return;
            float t = ammoChange.T(now);
            Vector2? magazine = MagazinePoint();
            if (magazine == null || t < AmmoShowStart || t > AmmoReleaseStart) return;
            float alpha = Smooth01((t - AmmoShowStart) / 0.2f) * (1f - Smooth01((t - AmmoReleaseStart + 0.2f) / 0.2f));
            Vector2 screen = ToScreen(magazine.Value + new Vector2(70f, -60f));
            string text = ammoChange.to.LabelCap;
            Vector2 size = Text.CalcSize(text).ToNative() + new Vector2(16f, 6f);
            Rect box = new Rect(screen.X - size.X * 0.5f, screen.Y - size.Y, size.X, size.Y);
            Widgets.DrawBoxSolid(box.ToGame(), new Color(0.05f, 0.06f, 0.07f, 0.85f * alpha).ToGame());
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(SelectedTint.r, SelectedTint.g, SelectedTint.b, alpha).ToGame();
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(box.ToGame(), text);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = previous;
        }

        private Vector2 InspectShiftOf(GraphPartNode node)
        {
            Vector2 shift;
            return node != null && inspectShift.TryGetValue(node, out shift) ? shift : Vector2.Zero;
        }

        private float InspectAlphaOf(GraphPartNode node)
        {
            float alpha;
            return node != null && inspectAlpha.TryGetValue(node, out alpha) ? alpha : 1f;
        }

        private static bool Button(ref float x, Rect toolbar, float width, string label)
        {
            Rect rect = new Rect(x, toolbar.y, width, toolbar.height);
            x += width + 6f;
            return Widgets.ButtonText(rect.ToGame(), label);
        }

        private void BuildDrawItems(double now)
        {
            drawItems.Clear();
            UpdateCandidate();
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                float alpha = 1f;
                Vector2 slide = Vector2.Zero;
                double start;
                if (installedAt.TryGetValue(node.def, out start))
                {
                    float t = (float)((now - start) / InstallSeconds);
                    if (t >= 1f) installedAt.Remove(node.def);
                    else
                    {
                        float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                        slide = SlideDirection(node) * (1f - eased);
                        alpha = Mathf.Clamp01(t * 2.5f);
                    }
                }
                // A faded part keeps its own outline at the same opacity, so it reads as a ghost of itself.
                alpha *= InspectAlphaOf(node);
                // The ammunition change cuts away the receivers around the chamber and magazine well.
                if (comp.Frame.ammoCutaway.Contains(node.def.slot))
                    alpha *= Mathf.Lerp(1f, 0.18f, AmmoCutaway(now));
                // Parts the hovered catalog part would replace or knock off step back.
                if (candidateNode != null && candidateDropped.Contains(node.def)) alpha *= ReplacedAlpha;
                Vector2 shift = node.shift + slide + InspectShiftOf(node);
                foreach (GraphPartLayer layer in node.def.layers)
                    drawItems.Add(new DrawItem { node = node, part = node.def, layer = layer, shift = shift, alpha = alpha });
            }
            AddRounds(now);
            if (candidateNode != null)
            {
                // Where the hovered part would sit, moved with the pose like the part it replaces.
                GraphPartNode current = comp.Assembly.InSlot(candidateNode.def.slot);
                Vector2 shift = candidateNode.shift + InspectShiftOf(current);
                foreach (GraphPartLayer layer in candidateNode.def.layers)
                    drawItems.Add(new DrawItem { part = candidateNode.def, layer = layer, shift = shift, alpha = CandidateAlpha });
            }
            foreach (Ghost ghost in ghosts)
            {
                float t = Mathf.Clamp01((float)((now - ghost.start) / InstallSeconds));
                float eased = t * t;
                foreach (GraphPartLayer layer in ghost.part.layers)
                    drawItems.Add(new DrawItem { part = ghost.part, layer = layer, shift = ghost.shift + ghost.slide * eased, alpha = 1f - t });
            }
            drawItems.Sort((a, b) => a.layer.layer.CompareTo(b.layer.layer));
        }

        /// <summary>Direction a part slides in from: away from its positioning parent, 70 canvas px.</summary>
        private static Vector2 SlideDirection(GraphPartNode node)
        {
            GraphLinkState positioning = node.links.FirstOrDefault(link => link.link.positions);
            if (positioning == null) return new Vector2(0f, 70f);
            Vector2 away = node.Center - positioning.SocketPoint;
            if (away.LengthSquared() < 1f) away = new Vector2(0f, 1f);
            return Vector2.Normalize(away) * 70f;
        }

        private void FitView(Rect area)
        {
            canvasMin = new Vector2(float.MaxValue);
            canvasMax = new Vector2(float.MinValue);
            foreach (DrawItem item in drawItems)
            {
                Vector2 min = item.layer.offset.Value + item.shift;
                canvasMin = Vector2.Min(canvasMin, min);
                canvasMax = Vector2.Max(canvasMax, min + item.layer.size.Value);
            }
            if (drawItems.Count == 0) { canvasMin = Vector2.Zero; canvasMax = new Vector2(2480f, 720f); }
            // Leave room for the carrier's rearward travel and ejected casings.
            canvasMin.X -= 40f;
            canvasMax.X += 40f;
            canvasMin.Y -= 90f;
            Vector2 size = canvasMax - canvasMin;
            float target = Mathf.Min((area.width - 40f) / size.X, (area.height - 70f) / size.Y);
            // Ease the zoom so swapping a long barrel does not snap the view.
            viewScale = viewScale <= 0f ? target : Mathf.Lerp(viewScale, target, 0.15f);
            Vector2 centre = (canvasMin + canvasMax) * 0.5f;
            Vector2 desired = new Vector2(area.width * 0.5f, area.height * 0.5f - 10f) - centre * viewScale;
            viewOrigin = viewOrigin == Vector2.Zero ? desired : Vector2.Lerp(viewOrigin, desired, 0.15f);
        }

        private Vector2 ToScreen(Vector2 canvas) => viewOrigin + canvas * viewScale;

        private Vector2 MotionOffset(GraphPartLayer layer, double now)
        {
            if (layer.motion == GraphPartMotion.ChargingHandle)
                return new Vector2(-Mathf.Max(animator.HandleTravel(now), AmmoHandleTravel(now)) * comp.Frame.carrierTravel, 0f);
            if (layer.motion != GraphPartMotion.BoltCarrier && layer.motion != GraphPartMotion.Spring) return Vector2.Zero;
            return new Vector2(-CarrierTravel(now) * comp.Frame.carrierTravel, 0f);
        }

        private float MotionAngle(GraphPartLayer layer, double now)
        {
            switch (layer.motion)
            {
                case GraphPartMotion.Trigger: return Mathf.Max(animator.TriggerAngle(now), DemoTriggerAngle(now));
                case GraphPartMotion.Hammer: return Mathf.Max(animator.HammerAngle(now), DemoHammerAngle(now));
                default: return 0f;
            }
        }

        private void DrawAssembly(double now)
        {
            UnityEngine.Color previous = GUI.color;
            // The outline is drawn here from each layer's own alpha: black copies pushed out in
            // eight directions under every body layer, so only the rifle's outer edge shows.
            float edge = Mathf.Clamp(viewScale * 3.2f, 1.2f, 3.5f);
            foreach (DrawItem item in drawItems)
            {
                Texture2D texture = Texture(item.layer);
                if (texture == null) continue;
                GUI.color = new Color(0f, 0f, 0f, item.alpha).ToGame();
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4f;
                    DrawLayer(item, texture, now, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * edge);
                }
            }
            foreach (DrawItem item in drawItems)
            {
                Texture2D texture = Texture(item.layer);
                if (texture == null) continue;
                Color tint = item.node != null && item.part.slot == selectedSlot ? SelectedTint
                    : item.part == hoveredPart ? HoverTint : Color.white;
                GUI.color = new Color(tint.r, tint.g, tint.b, item.alpha).ToGame();
                DrawLayer(item, texture, now, Vector2.Zero);
            }
            GUI.color = previous;
        }

        private void DrawLayer(DrawItem item, Texture2D texture, double now, Vector2 screenOffset)
        {
            Vector2 min = ToScreen(item.layer.offset.Value + item.shift + MotionOffset(item.layer, now)) + screenOffset;
            float width = item.layer.size.x;
            if (item.layer.motion == GraphPartMotion.Spring)
            {
                // Undo the carrier offset at the rear edge and shorten the coil instead.
                min.X -= MotionOffset(item.layer, now).X * viewScale;
                width = Mathf.Max(1f, width + MotionOffset(item.layer, now).X);
            }
            Rect rect = new Rect(min.X, min.Y, width * viewScale, item.layer.size.y * viewScale);
            float angle = MotionAngle(item.layer, now);
            if (Mathf.Abs(angle) < 0.01f)
            {
                GUI.DrawTexture(rect.ToGame(), texture);
                return;
            }
            Vector2 pivot = ToScreen(item.layer.pivot.Value + item.shift) + screenOffset;
            UnityEngine.Matrix4x4 saved = GUI.matrix;
            UI.RotateAroundPivot(angle, pivot.ToGame());
            GUI.DrawTexture(rect.ToGame(), texture);
            GUI.matrix = saved;
        }

        private static Texture2D Texture(GraphPartLayer layer) => ContentFinder<Texture2D>.Get(layer.texPath, false);

        private Vector2 EjectionPort()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.ejectionPort != null) return node.def.ejectionPort.Value + node.shift;
            return new Vector2(1000f, 200f);
        }

        private void DrawCasings(double now)
        {
            Texture2D casing = comp.Frame.casingTexPath.NullOrEmpty() ? null
                : ContentFinder<Texture2D>.Get(comp.Frame.casingTexPath, false);
            if (casing == null) return;
            UnityEngine.Color previous = GUI.color;
            float seconds = animator.CasingSeconds;
            foreach (GraphWeaponAnimator.Casing item in animator.casings)
            {
                float t = (float)((now - item.start) / seconds);
                if (t < 0f) continue;
                // Thrown up and forward out of the port, then falls.
                Vector2 canvas = item.origin + new Vector2(260f * t, -420f * t + 620f * t * t);
                Vector2 screen = ToScreen(canvas);
                float size = 254f * viewScale;
                Rect rect = new Rect(screen.X - size * 0.5f, screen.Y - size * 0.5f, size, size);
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - t) * 3f)).ToGame();
                UnityEngine.Matrix4x4 saved = GUI.matrix;
                UI.RotateAroundPivot(90f + item.spin * t, screen.ToGame());
                GUI.DrawTexture(rect.ToGame(), casing);
                GUI.matrix = saved;
            }
            GUI.color = previous;
        }

        private sealed class MuzzleShot
        {
            public double start;
            public int flashVariant, smokeVariant;
            public Vector2 muzzle;
            public GraphMuzzleFx.Set set;
        }

        private readonly List<MuzzleShot> muzzleShots = new List<MuzzleShot>();
        private readonly System.Random fxRandom = new System.Random();
        private double lastFlashSeen = double.NegativeInfinity;

        /// <summary>Procedural flash and smoke frames, the same sequences the map uses, slowed with the window.</summary>
        private void DrawMuzzleFlash(double now)
        {
            if (animator.LastFlashAt > lastFlashSeen && now >= animator.LastFlashAt)
            {
                lastFlashSeen = animator.LastFlashAt;
                GraphGunshotAudio.PlayShot(comp.GunshotSettings, comp.GunshotKey, SoundInfo.OnCamera());
                Vector2? point = comp.Assembly.MuzzlePoint;
                if (point != null)
                    muzzleShots.Add(new MuzzleShot
                    {
                        start = animator.LastFlashAt,
                        flashVariant = fxRandom.Next(GraphMuzzleFx.Variants),
                        smokeVariant = fxRandom.Next(GraphMuzzleFx.Variants),
                        muzzle = point.Value,
                        set = GraphMuzzleFx.For(GraphMuzzleSettings.From(comp)),
                    });
            }
            float slow = animator.SlowMotion;
            double flashSeconds = GraphMuzzleFx.FlashSeconds * slow, smokeSeconds = GraphMuzzleFx.SmokeSeconds * slow / 4f;
            muzzleShots.RemoveAll(shot => now - shot.start > Math.Max(flashSeconds, smokeSeconds));
            UnityEngine.Color previous = GUI.color;
            GUI.color = Color.white.ToGame();
            foreach (MuzzleShot shot in muzzleShots)
            {
                double age = now - shot.start;
                Vector2 screen = ToScreen(shot.muzzle);
                float pixelsPerCell = viewScale / GraphWeaponWorldRenderer.CellsPerPixel;
                if (age < smokeSeconds)
                {
                    int frame = Math.Min(GraphMuzzleFx.SmokeFrames - 1, (int)(age / smokeSeconds * GraphMuzzleFx.SmokeFrames));
                    float side = shot.set.settings.SmokeCells * pixelsPerCell;
                    DrawAnchored(shot.set.Smoke(shot.smokeVariant, frame), screen, GraphMuzzleFx.SmokeMuzzle, new Vector2(side, side));
                }
                if (age < flashSeconds && shot.set.settings.Intensity > 0.05f)
                {
                    int frame = Math.Min(GraphMuzzleFx.FlashFrames - 1, (int)(age / flashSeconds * GraphMuzzleFx.FlashFrames));
                    float length = shot.set.settings.FlashCells * pixelsPerCell;
                    DrawAnchored(shot.set.Flash(shot.flashVariant, frame), screen, GraphMuzzleFx.FlashMuzzle,
                        new Vector2(length, length * GraphMuzzleFx.FlashHeight / GraphMuzzleFx.FlashWidth));
                }
            }
            GUI.color = previous;
        }

        /// <summary>Draws an image so its <paramref name="anchor"/> (fraction, y up) lands on <paramref name="screen"/>.</summary>
        private static void DrawAnchored(Texture2D texture, Vector2 screen, Vector2 anchor, Vector2 size)
        {
            Rect rect = new Rect(screen.X - anchor.X * size.X, screen.Y - (1f - anchor.Y) * size.Y, size.X, size.Y);
            GUI.DrawTexture(rect.ToGame(), texture);
        }

        private void DrawLinks()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (node.links.Count == 0) continue;
                bool focus = node.def.slot == selectedSlot || node.def == hoveredPart;
                Vector2 to = ToScreen(node.Center + InspectShiftOf(node));
                foreach (GraphLinkState link in node.links)
                {
                    Vector2 from = ToScreen(link.SocketPoint + InspectShiftOf(link.provider));
                    Color color = link.loose ? new Color(1f, 0.55f, 0.15f)
                        : link.link.positions ? new Color(1f, 0.85f, 0.25f) : new Color(0.3f, 0.85f, 1f);
                    color.a = focus ? 1f : 0.35f;
                    Widgets.DrawLine(from.ToGame(), to.ToGame(), color.ToGame(), focus ? 2f : 1f);
                    Widgets.DrawBoxSolid(new Rect(from.X - 3f, from.Y - 3f, 6f, 6f).ToGame(), color.ToGame());
                }
                if (focus && node.links.Count > 1)
                    Widgets.DrawBoxSolidWithOutline(new Rect(to.X - 4f, to.Y - 4f, 8f, 8f).ToGame(),
                        new Color(0.3f, 0.85f, 1f).ToGame(), Color.white.ToGame(), 1);
            }
        }

        private void DrawPreviewStatus(Rect area, GraphWeaponPerformance stats)
        {
            Rect bar = new Rect(8f, area.height - 30f, area.width - 16f, 24f);
            Widgets.DrawBoxSolid(bar.ToGame(), new Color(0.05f, 0.06f, 0.07f, 0.85f).ToGame());
            string state = !stats.CanFire ? "HDG_Status_CannotFire".Translate(MissingSlotsText(stats)).ToString()
                : animator.Stoppage == GraphStoppage.FailureToFeed ? "HDG_Status_FailureToFeed".Translate().ToString()
                : animator.Stoppage == GraphStoppage.ManualCycle ? "HDG_Status_Manual".Translate().ToString()
                : animator.Stoppage == GraphStoppage.Empty ? "HDG_Status_Empty".Translate().ToString()
                : "HDG_Status_Ready".Translate().ToString();
            string rounds = stats.Capacity > 0
                ? "HDG_Status_Rounds".Translate(Mathf.Max(0, animator.RoundsLoaded), stats.Capacity).ToString() : "";
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = (animator.Stoppage == GraphStoppage.FailureToFeed || !stats.CanFire
                ? new Color(1f, 0.6f, 0.45f) : new Color(0.85f, 0.9f, 0.88f)).ToGame();
            Widgets.Label(new Rect(bar.x + 8f, bar.y, bar.width - 200f, bar.height).ToGame(), state);
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(bar.xMax - 200f, bar.y, 192f, bar.height).ToGame(), rounds);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
            if (message != null && Now < messageUntil)
            {
                Rect messageRect = new Rect(8f, 8f, area.width - 16f, 26f);
                Widgets.DrawBoxSolid(messageRect.ToGame(), new Color(0.25f, 0.16f, 0.08f, 0.9f).ToGame());
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(messageRect.ToGame(), message);
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }

        private void HandlePreviewMouse(Rect area)
        {
            hoveredPart = null;
            Vector2 mouse = Event.current.mousePosition.ToNative();
            if (!area.Contains(mouse)) return;
            for (int i = drawItems.Count - 1; i >= 0; i--)
            {
                DrawItem item = drawItems[i];
                // Ghosts and see-through parts let clicks reach the part they uncover.
                if (item.node == null || item.alpha < 0.5f) continue;
                Texture2D texture = Texture(item.layer);
                if (texture == null) continue;
                Vector2 min = ToScreen(item.layer.offset.Value + item.shift + MotionOffset(item.layer, Now));
                Vector2 size = item.layer.size.Value * viewScale;
                float u = (mouse.X - min.X) / size.X;
                float v = 1f - (mouse.Y - min.Y) / size.Y;
                if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                if (!ModularWeaponTextureData.For(texture).Contains(u, v)) continue;
                hoveredPart = item.part;
                break;
            }
            if (hoveredPart != null)
            {
                GraphPartNode node = comp.Assembly.NodeFor(hoveredPart);
                if (node != null) TooltipHandler.TipRegion(area.ToGame(), PartTooltip(node));
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    selectedSlot = hoveredPart.slot;
                    Event.current.Use();
                }
            }
        }

        // ---------------------------------------------------------------- stats

        private void DrawStats(Rect rect)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), Background.ToGame());
            GraphWeaponPerformance stats = comp.Performance;
            var listing = new Listing_Standard();
            listing.Begin(rect.ToGame().ContractedBy(10f));
            Text.Font = GameFont.Medium;
            listing.Label("HDG_Stats_Title".Translate());
            Text.Font = GameFont.Small;
            listing.GapLine();

            listing.Label("HDG_Stats_Mass".Translate(stats.MassKg.ToString("0.00")));
            listing.Label(stats.Capacity > 0 ? "HDG_Stats_Capacity".Translate(stats.Capacity) : "HDG_Stats_NoMagazine".Translate());
            listing.Label(stats.Burst <= 0 ? "HDG_Stats_FireModeAuto".Translate() : stats.Burst > 1
                ? "HDG_Stats_FireModeBurst".Translate(stats.Burst) : "HDG_Stats_FireModeSemi".Translate());
            listing.Gap(8f);

            Text.Font = GameFont.Medium;
            listing.Label("HDG_Stats_Gas".Translate());
            Text.Font = GameFont.Small;
            if (!stats.HasGas)
                listing.Label("HDG_Stats_NoGas".Translate());
            else
            {
                listing.Label("HDG_Stats_GasSetting".Translate(comp.GasSetting.ToStringPercent()));
                float value = listing.Slider(comp.GasSetting, GraphWeaponPerformance.MinGasSetting, GraphWeaponPerformance.MaxGasSetting);
                value = Mathf.Round(value * 100f) / 100f;
                if (Mathf.Abs(value - comp.GasSetting) > 0.001f) comp.GasSetting = value;
                if (listing.ButtonText("HDG_Stats_GasReset".Translate())) comp.GasSetting = 1f;
                DrawGasGauge(listing.GetRect(34f).ToNative(), stats);
                listing.Label("HDG_Stats_Rpm".Translate(stats.RoundsPerMinute.ToString("0")));
            }
            GraphMuzzleSettings muzzle = GraphMuzzleSettings.From(comp);
            listing.Label("HDG_Stats_Muzzle".Translate(muzzle.Intensity.ToString("0.00"), muzzle.Smoke.ToString("0.00")));
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.65f, 0.7f, 0.72f).ToGame();
            listing.Label("HDG_Stats_MuzzleDetail".Translate(muzzle.barrelInches.ToString("0.#"),
                muzzle.device.flashSuppression.ToStringPercent()));
            GUI.color = Color.white.ToGame();
            Text.Font = GameFont.Small;
            listing.Gap(8f);

            Text.Font = GameFont.Medium;
            listing.Label("HDG_Stats_Reliability".Translate());
            Text.Font = GameFont.Small;
            listing.Label("HDG_Stats_Base".Translate(comp.Frame.baseReliability.ToStringPercent("0.0")));
            foreach (GraphReliabilityFactor factor in stats.factors)
            {
                GUI.color = (factor.multiplier < 0.97f ? new Color(1f, 0.6f, 0.45f) : new Color(1f, 0.85f, 0.6f)).ToGame();
                listing.Label("HDG_Stats_Factor".Translate(factor.label, factor.multiplier.ToStringPercent("0.0")));
            }
            GUI.color = Color.white.ToGame();
            listing.GapLine();
            listing.Label("HDG_Stats_CycleChance".Translate(stats.CycleChance.ToStringPercent("0.00")));
            listing.Label("HDG_Stats_Stoppage".Translate(stats.RoundsPerStoppage >= 100000f
                ? "∞" : stats.RoundsPerStoppage.ToString("0")));
            listing.Gap(6f);
            GUI.color = new Color(0.6f, 0.65f, 0.66f).ToGame();
            Text.Font = GameFont.Tiny;
            listing.Label("HDG_Stats_Experimental".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white.ToGame();
            listing.End();
        }

        private static void DrawGasGauge(Rect rect, GraphWeaponPerformance stats)
        {
            Rect bar = new Rect(rect.x, rect.y + 4f, rect.width, 12f);
            const float min = 0.4f, max = 2f;
            float Pos(float value) => bar.x + bar.width * Mathf.InverseLerp(min, max, value);
            Widgets.DrawBoxSolid(bar.ToGame(), new Color(0.45f, 0.2f, 0.18f).ToGame());
            Widgets.DrawBoxSolid(new Rect(Pos(GraphWeaponPerformance.NominalLow), bar.y,
                Pos(GraphWeaponPerformance.NominalHigh) - Pos(GraphWeaponPerformance.NominalLow), bar.height).ToGame(),
                new Color(0.25f, 0.45f, 0.28f).ToGame());
            float marker = Pos(Mathf.Clamp(stats.GasBalance, min, max));
            Widgets.DrawBoxSolid(new Rect(marker - 2f, bar.y - 3f, 4f, bar.height + 6f).ToGame(), Color.white.ToGame());
            Text.Font = GameFont.Tiny;
            string state = stats.GasState == GraphGasState.ShortStroke ? "HDG_Gas_Short".Translate()
                : stats.GasState == GraphGasState.OverGassed ? "HDG_Gas_Over".Translate() : "HDG_Gas_Nominal".Translate();
            Widgets.Label(new Rect(rect.x, bar.yMax + 2f, rect.width, 18f).ToGame(),
                "HDG_Gas_Balance".Translate(stats.GasBalance.ToString("0.00"), state));
            Text.Font = GameFont.Small;
        }

        // ---------------------------------------------------------------- text

        private static string SlotLabel(string slot) => ("HDG_Slot_" + slot).Translate();

        private static string SocketLabel(string type)
        {
            string key = "HDG_Socket_" + type;
            return key.CanTranslate() ? key.Translate().ToString() : type;
        }

        private string MissingSlotsText(GraphWeaponPerformance stats) => stats.missingSlots.Select(SlotLabel).ToCommaList();

        private static string PartTooltip(GraphPartNode node)
        {
            string text = node.def.LabelCap + "\n" + node.def.description;
            if (node.links.Count > 0)
            {
                text += "\n\n" + "HDG_Tooltip_Parents".Translate();
                foreach (GraphLinkState link in node.links)
                {
                    text += "\n - " + link.provider.def.LabelCap + " (" + SocketLabel(link.socket.type) + ")";
                    if (link.link.positions) text += " " + "HDG_Tooltip_Positions".Translate();
                    if (link.loose) text += " " + "HDG_Tooltip_Loose".Translate(link.link.loosePenalty.ToStringPercent());
                }
            }
            return text;
        }

        private void ShowMessage(string text)
        {
            message = text;
            messageUntil = Now + 3.0;
        }
    }
}
