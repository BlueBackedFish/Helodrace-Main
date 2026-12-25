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
    /// Experimental modding window for graph-assembled rifles, laid out like the tree-modding
    /// window: a parts tree grouped by area of the rifle, the preview in the centre, assembly
    /// stats with the deltas of the hovered catalog part, and an image-tile catalog of the
    /// selected slot along the bottom. The preview draws the rifle from its vector-cut layers
    /// with an outline generated here, and plays installation, firing and charging animations.
    /// The panels can be docked elsewhere (see the Docking part of this class).
    /// </summary>
    public sealed partial class Dialog_GraphModularWeapon : Window
    {
        private static readonly Color Background = new Color(0.075f, 0.085f, 0.09f);
        private static readonly Color PreviewBackground = new Color(0.62f, 0.64f, 0.6f);
        private static readonly Color SelectedTint = new Color(1f, 0.93f, 0.62f);
        private static readonly Color HoverTint = new Color(0.72f, 0.9f, 1f);
        private static readonly Color HighlightSelected = new Color(1f, 0.82f, 0.2f);
        private static readonly Color HighlightHover = new Color(0.35f, 0.85f, 1f);
        private const float InstallSeconds = 0.38f;
        /// <summary>Selection key of the ammunition row, listed in the frame's slot groups like a part slot.</summary>
        public const string AmmoSlot = "ammunition";
        /// <summary>Selection key of a shotgun's secondary shell, listed right after its ammunition.</summary>
        public const string SecondaryAmmoSlot = "secondary_ammunition";

        private static bool IsAmmoSlot(string slot) => slot == AmmoSlot || slot == SecondaryAmmoSlot;

        /// <summary>The cartridge standing in an ammunition row or box.</summary>
        private ThingDef AmmoIn(string slot) => slot == SecondaryAmmoSlot ? comp.SecondaryAmmo : comp.Ammo;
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
        private string selectedSlot;
        private GraphWeaponPartDef hoveredPart;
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
        /// <summary>How far the bipod's legs are unfolded: they come down while it is the selected part.</summary>
        private float bipodDown;
        public float BipodDown => bipodDown;
        private double demoStart = double.NegativeInfinity;
        private string demoSlot;
        // Catalog tile under the mouse: drawn see-through where it would be installed.
        private GraphWeaponPartDef candidate, forcedCandidate, cachedCandidate;
        private List<GraphWeaponPartDef> candidateParts, candidateDropped;
        private GraphPartNode candidateNode;
        private bool candidateSolved;
        private const float CandidateAlpha = 0.55f;
        private const float ReplacedAlpha = 0.3f;

        /// <summary>
        /// The ammunition tab works the rifle by hand. Selecting it turns the receivers see-through,
        /// pulls the carrier back with the charging handle and throws the chambered round out of the
        /// port. While it stays selected, choosing another cartridge changes only the round at the top
        /// of the magazine. Selecting any other tab lets the carrier run forward, which strips the top
        /// round and feeds it into the chamber. Times are seconds at normal speed.
        /// </summary>
        private const float AmmoFadeSeconds = 0.35f, AmmoHandleSeconds = 0.45f, AmmoSwapSeconds = 0.3f,
            AmmoRoundFlight = 0.9f, AmmoLabelSeconds = 1.6f, AmmoEjectAt = 0.6f;
        /// <summary>Draw order of a chambered round (just above the barrel) and of the magazine's top round (under the magazine).</summary>
        private const float ChamberRoundLayer = 10.5f, MagazineRoundLayer = 4.9f;
        private float ammoCutaway, ammoHandle;      // linear 0..1; the eased value is what is drawn
        private bool ammoHandleWanted;              // the carrier is being pulled back (tab open) or let go (tab closed)
        private ThingDef chamberAmmo;               // the round in the chamber, if any
        private ThingDef magFrom;                   // the top magazine round fading out after a swap
        private double magSwapStart = double.NegativeInfinity;
        private ThingDef ejectedAmmo;
        private double ejectStart = double.NegativeInfinity;

        /// <summary>
        /// Loading the launcher by hand, shown only (the chamber of the real launcher is filled from a pawn's
        /// inventory): the barrel slides forward, a grenade is pushed into the breech, the barrel slides back
        /// and locks. Unloading plays the other way and lets the grenade drop. Times are seconds at normal speed.
        /// </summary>
        private sealed class LauncherAction
        {
            public double start;
            public bool loading;
            public ThingDef ammo;
        }

        private const float LauncherLoadSeconds = 1.85f, LauncherUnloadSeconds = 1.9f, LauncherDropPixels = 90f;
        private LauncherAction launcherAction;
        private bool launcherLoaded, launcherInit;
        private float launcherBarrelPx;

        /// <summary>Parts, step positions, gas setting and ammunition before one change, for the undo button.</summary>
        private sealed class Snapshot
        {
            public List<GraphWeaponPartDef> parts;
            public Dictionary<string, int> steps;
            public float gas;
            public ThingDef ammo, secondaryAmmo;
        }

        private const int UndoLimit = 50;
        private readonly List<Snapshot> undo = new List<Snapshot>();

        // Preview camera: wheel zoom and drag panning on top of the automatic fit.
        private const float MinZoom = 0.5f, MaxZoom = 6f, ZoomStep = 1.15f;
        private float userZoom = 1f;
        private Vector2 userPan;
        private bool snapView, panning;
        private float fitScale;
        private Vector2 fitCentre, fitAnchor;

        // The bench session the window was opened from; null only for the development shortcut.
        private readonly ModularWeaponWorkshopSession workshop;

        public Dialog_GraphModularWeapon(CompGraphModularWeapon comp, ModularWeaponWorkshopSession workshop = null)
        {
            this.comp = comp;
            this.workshop = workshop;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            closeOnClickedOutside = false;
            groups = BuildSlotGroups();
            selectedSlot = groups.FirstOrDefault()?.slots.FirstOrDefault();
            animator.RoundsLoaded = comp.Performance?.Capacity ?? 0;
            if (comp.BoltHold.HeldOpen)
            {
                // The rifle was run dry: it opens empty with the carrier on the bolt catch.
                animator.RoundsLoaded = 0;
                animator.HoldOpen();
            }
            chamberAmmo = animator.RoundsLoaded > 0 ? comp.Ammo : null;
        }

        public override UnityEngine.Vector2 InitialSize => new UnityEngine.Vector2(1420f, 860f);

        private static double Now => Waylith.Time.RealtimeSinceStartupAsDouble;

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect inRect = gameRect.ToNative();
            if (comp?.parent == null || comp.parent.Destroyed || workshop?.IsValidFor(comp.parent) == false)
            {
                Close();
                return;
            }
            double now = Now;
            if (Event.current.rawType == EventType.MouseUp) gasEditing = false;
            animator.SlowMotion = slowMotion ? 14f : 4f;
            animator.Update(now);
            ghosts.RemoveAll(ghost => now - ghost.start > InstallSeconds);
            UpdatePoses(now);
            UpdatePreviewStats();

            DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight), now);
            Rect footer = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
            Rect body = new Rect(inRect.x, inRect.y + HeaderHeight, inRect.width, footer.y - inRect.y - HeaderHeight - 6f);
            DrawBody(body, now);
            DrawFooter(footer);
            TakeCatalogHover();
        }

        // ---------------------------------------------------------------- changes

        private void InstallPart(GraphWeaponPartDef part, List<GraphWeaponPartDef> next,
            List<GraphWeaponPartDef> dropped, bool loose, Dictionary<string, int> nextSteps = null)
        {
            double now = Now;
            PushUndo();
            AddGhosts(dropped, now);
            comp.SetParts(next, nextSteps);
            installedAt[part] = now;
            // A part clamped onto a rail is selected, so it can be slid along the rail at once.
            if (part.RailMounted && comp.Parts.Contains(part)) selectedSlot = part.NodeKey;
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
            List<GraphWeaponPartDef> next = GraphWeaponAssembly.Remove(comp.Parts.ToList(), part, out dropped, comp.PartSteps);
            PushUndo();
            AddGhosts(dropped, Now);
            comp.SetParts(next);
            if (part.SharesRail && selectedSlot == part.NodeKey) selectedSlot = part.slot;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            AfterPartsChanged();
        }

        /// <summary>Moves the currently selected adjustable part to <paramref name="targetStep"/>.</summary>
        public bool SetSelectedPartStep(int targetStep)
        {
            if (selectedSlot == null) return false;
            GraphPartNode node = comp.Assembly.InSlot(selectedSlot);
            if (node == null || !node.IsAdjustable) return false;
            if (node.step == targetStep) return true;
            if (!comp.Assembly.CanMoveToStep(node, targetStep, out GraphPartNode blocker))
            {
                if (blocker != null)
                    ShowMessage("HDG_Message_RailBlocked".Translate(node.def.LabelCap, blocker.def.LabelCap));
                return false;
            }
            PushUndo();
            if (!comp.TrySetPartStep(selectedSlot, targetStep, out blocker))
            {
                if (undo.Count > 0) undo.RemoveAt(undo.Count - 1);
                return false;
            }
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            AfterPartsChanged();
            return true;
        }

        /// <summary>Puts every factory part back, as the header's button does.</summary>
        public void ResetToFactory()
        {
            double now = Now;
            PushUndo();
            AddGhosts(comp.Parts.ToList(), now);
            comp.ResetToFactory();
            foreach (GraphWeaponPartDef part in comp.Parts) installedAt[part] = now;
            AfterPartsChanged();
        }

        /// <summary>Changes the gas setting as the slider does; one undo step per drag.</summary>
        public void SetGasSetting(float value)
        {
            if (!comp.GasAdjustable || Mathf.Abs(value - comp.GasSetting) < 0.0001f) return;
            if (!gasEditing) PushUndo();
            comp.GasSetting = value;
        }

        private bool gasEditing;

        private void PushUndo()
        {
            undo.Add(new Snapshot
            {
                parts = comp.Parts.ToList(),
                steps = new Dictionary<string, int>(comp.PartSteps),
                gas = comp.GasSetting,
                ammo = comp.Ammo,
                secondaryAmmo = comp.SecondaryAmmo,
            });
            if (undo.Count > UndoLimit) undo.RemoveAt(0);
        }

        /// <summary>Changes the undo button can take back.</summary>
        public int UndoCount => undo.Count;

        private static bool StepsEqual(IReadOnlyDictionary<string, int> a, IReadOnlyDictionary<string, int> b)
        {
            if (a.Count != b.Count) return false;
            foreach (KeyValuePair<string, int> kv in a)
                if (!b.TryGetValue(kv.Key, out int val) || val != kv.Value) return false;
            return true;
        }

        /// <summary>
        /// Takes back the last part, position, gas or ammunition change: parts that leave slide off,
        /// parts that come back slide in, and a different cartridge is loaded by hand again.
        /// </summary>
        public bool Undo()
        {
            if (undo.Count == 0) return false;
            Snapshot last = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            double now = Now;
            if (!last.parts.SequenceEqual(comp.Parts) || !StepsEqual(last.steps, comp.PartSteps))
            {
                List<GraphWeaponPartDef> returning = last.parts.Where(part => !comp.Parts.Contains(part)).ToList();
                AddGhosts(comp.Parts.Where(part => !last.parts.Contains(part)).ToList(), now);
                comp.SetParts(new List<GraphWeaponPartDef>(last.parts), last.steps);
                foreach (GraphWeaponPartDef part in returning) installedAt[part] = now;
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                AfterPartsChanged();
            }
            if (Mathf.Abs(last.gas - comp.GasSetting) > 0.0001f) comp.GasSetting = last.gas;
            if (last.ammo != comp.Ammo)
            {
                ThingDef ammo = last.ammo;
                void Load() => SwapAmmo(ammo);
                if (Working || !WaitForReassembly(Load)) Load();
            }
            if (last.secondaryAmmo != comp.SecondaryAmmo) comp.SetSecondaryAmmo(last.secondaryAmmo);
            return true;
        }

        private void AfterPartsChanged()
        {
            ForgetCandidate();
            if (selectedSlot != null && !SlotAvailableInTree(selectedSlot, comp.Assembly, comp.Performance))
                selectedSlot = VisibleSlots.FirstOrDefault() ?? groups.FirstOrDefault()?.slots.FirstOrDefault();
            GraphWeaponPerformance stats = comp.Performance;
            if (stats != null && stats.Capacity == 0) animator.RoundsLoaded = 0;
            else if (stats != null && (animator.RoundsLoaded <= 0 || animator.RoundsLoaded > stats.Capacity))
            {
                animator.RoundsLoaded = stats.Capacity;
                animator.ReleaseBolt(Now);
            }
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
            GraphWeaponPerformance stats = comp.Performance;
            float toolbarHeight = DrawToolbar(rect, stats);
            Rect area = new Rect(rect.x, rect.y + toolbarHeight + 6f, rect.width, rect.height - toolbarHeight - 6f);
            previewArea = area;

            Widgets.DrawBoxSolid(area.ToGame(), PreviewBackground.ToGame());
            GUI.BeginGroup(area.ToGame());
            Rect local = new Rect(0f, 0f, area.width, area.height);
            BuildDrawItems(now);
            PrepareSlotBoxes(new Vector2(local.width, local.height));
            FitView(local);
            DrawAssembly(now);
            DrawExplodedLabels();
            DrawCasings(now);
            DrawEjectedRound(now);
            DrawAmmoChangeLabel(now);
            DrawMuzzleFlash(now);
            if (showLinks) DrawLinks();
            DrawPositionOverlay();
            DrawSupportHandOverlay();
            DrawSlotBoxLines();
            HandlePreviewMouse(local);
            DrawSlotBoxes(local);
            DrawPositionBar(local);
            DrawPreviewStatus(local, stats);
            GUI.EndGroup();
        }

        // ---------------------------------------------------------------- preview camera

        private Rect previewArea;

        /// <summary>The preview's drawing area under its toolbar, in window coordinates.</summary>
        public Rect PreviewArea => previewArea;

        /// <summary>Zoom on top of the automatic fit (1 = fitted).</summary>
        public float ViewZoom => userZoom;

        /// <summary>Panning on top of the automatic fit, in screen pixels.</summary>
        public Vector2 ViewPan => userPan;

        /// <summary>Scale the preview draws at now, and the scale that fits the whole rifle.</summary>
        public float ViewScale => viewScale;
        public float FitScale => fitScale;

        /// <summary>Zooms about the centre of the preview, as one wheel notch per <see cref="ZoomStep"/>.</summary>
        public void ZoomView(float factor) => ZoomAt(fitAnchor, factor);

        public void PanView(Vector2 delta)
        {
            userPan += delta;
            snapView = true;
        }

        /// <summary>Back to the fitted view; the preview eases back to it.</summary>
        public void ResetView()
        {
            userZoom = 1f;
            userPan = Vector2.Zero;
        }

        /// <summary>Zooms keeping the canvas point under <paramref name="point"/> (preview-local) in place.</summary>
        private void ZoomAt(Vector2 point, float factor)
        {
            if (fitScale <= 0f) return;
            float zoom = Mathf.Clamp(userZoom * factor, MinZoom, MaxZoom);
            float scale = fitScale * userZoom, next = fitScale * zoom;
            Vector2 origin = fitAnchor - fitCentre * scale + userPan;
            Vector2 canvas = (point - origin) / scale;
            userPan = point - fitAnchor + fitCentre * next - canvas * next;
            userZoom = zoom;
            snapView = true;
        }

        /// <summary>Pulls the trigger once (one burst for burst and automatic triggers).</summary>
        public void Fire()
        {
            if (AmmoActive || WaitForReassembly(Fire)) return;
            GraphWeaponPerformance stats = comp.Performance;
            animator.Fire(Now, stats, EjectionPort(), ejectOnReloadOnly: comp.Frame.ejectOnReloadOnly);
            if (!stats.CanFire) ShowMessage("HDG_Message_CannotFire".Translate(MissingSlotsText(stats)));
        }

        /// <summary>Works the charging handle: clears a stoppage and chambers a round.</summary>
        public void Charge()
        {
            if (AmmoActive || WaitForReassembly(Charge)) return;
            GraphWeaponPerformance stats = comp.Performance;
            animator.Charge(Now, EjectionPort());
            if (stats.Capacity > 0 && animator.RoundsLoaded <= 0) animator.RoundsLoaded = stats.Capacity;
        }

        /// <summary>Seats a full magazine; a carrier held on the bolt catch is released and chambers its top round.</summary>
        public void Reload()
        {
            if (AmmoActive || WaitForReassembly(Reload)) return;
            GraphWeaponPerformance stats = comp.Performance;
            if (stats == null || stats.Capacity <= 0) return;
            int spent = animator.RoundsLoaded >= 0 ? Math.Max(0, stats.Capacity - animator.RoundsLoaded) : stats.Capacity;
            if (comp.Frame.ejectOnReloadOnly && spent > 0)
                animator.EjectSpentCases(Now, EjectionPort(), spent);
            animator.RoundsLoaded = stats.Capacity;
            animator.ReleaseBolt(Now);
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
        public bool Working => pendingAction != null || animator.Busy(Now) || AmmoMoving;

        /// <summary>The receivers are cut away or the carrier is pulled back for the ammunition tab.</summary>
        public bool AmmoActive => ammoCutaway > 0.001f || ammoHandle > 0.001f;

        /// <summary>The ammunition tab is still opening or closing (cutaway, carrier or an ejected round in flight).</summary>
        public bool AmmoMoving => Math.Abs(ammoHandle - (ammoHandleWanted ? 1f : 0f)) > 0.001f
            || Math.Abs(ammoCutaway - (ammoHandleWanted || ammoHandle > 0.001f ? 1f : 0f)) > 0.001f
            || Now - ejectStart < AmmoRoundFlight * AmmoSlow;

        /// <summary>Carrier travel of the ammunition tab, 0 in battery to 1 pulled back.</summary>
        public float AmmoCarrierTravel => Smooth01(ammoHandle);

        /// <summary>The cartridge in the chamber, or null while the chamber is empty.</summary>
        public ThingDef ChamberedAmmo => chamberAmmo;

        /// <summary>Whether a round thrown out of the chamber is still in flight.</summary>
        public bool EjectedRoundFlying => Now - ejectStart < AmmoRoundFlight * AmmoSlow;

        private float AmmoSlow => animator.SlowMotion / 4f;

        /// <summary>
        /// Loads another cartridge into the magazine; false when the rifle is busy or the frame does
        /// not list it. Only the round at the top of the magazine changes (the chamber keeps what it
        /// had until the carrier runs forward again).
        /// </summary>
        public bool ChangeAmmo(ThingDef ammo)
        {
            if (ammo == null || ammo == comp.Ammo || comp.Frame.AmmoOption(ammo) == null || pendingAction != null || animator.Busy(Now)) return false;
            PushUndo();
            SwapAmmo(ammo);
            return true;
        }

        /// <summary>Picks the shell a shotgun's holder chambers by hand (null for none); false when nothing changes.</summary>
        public bool ChangeSecondaryAmmo(ThingDef ammo)
        {
            if (ammo == comp.SecondaryAmmo || ammo != null && (ammo == comp.Ammo || comp.Frame.AmmoOption(ammo) == null)) return false;
            PushUndo();
            comp.SetSecondaryAmmo(ammo);
            (ammo == null ? SoundDefOf.Tick_Low : SoundDefOf.Tick_High).PlayOneShotOnCamera();
            return true;
        }

        private void SwapAmmo(ThingDef ammo)
        {
            if (ammo == null || ammo == comp.Ammo || comp.Frame.AmmoOption(ammo) == null) return;
            magFrom = comp.Ammo;
            magSwapStart = Now;
            comp.SetAmmo(ammo);
            // Out of the tab nothing is on show: the new cartridge is simply what the rifle holds.
            if (!AmmoActive && chamberAmmo != null) chamberAmmo = ammo;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }

        /// <summary>Moves the cutaway, the carrier and the ejected round with the ammunition tab.</summary>
        private void UpdateAmmo(double now, float delta, float slow)
        {
            bool wanted = selectedSlot == AmmoSlot && ShowsAmmo && !exploded && pendingAction == null && !animator.Busy(now);
            ammoCutaway = Step(ammoCutaway, wanted || ammoHandle > 0.001f ? 1f : 0f, delta / (AmmoFadeSeconds * slow));
            ammoHandleWanted = wanted;
            ammoHandle = Step(ammoHandle, ammoHandleWanted ? 1f : 0f, delta / (AmmoHandleSeconds * slow));
            if (ammoHandleWanted && chamberAmmo != null && Smooth01(ammoHandle) >= AmmoEjectAt)
            {
                // The extractor drags the chambered round out and throws it away.
                ejectedAmmo = chamberAmmo;
                ejectStart = now;
                chamberAmmo = null;
                if (animator.RoundsLoaded > 0) animator.RoundsLoaded--;
            }
            if (!ammoHandleWanted && ammoHandle <= 0.001f && chamberAmmo == null && animator.RoundsLoaded > 0 && ammoCutaway > 0.001f)
                chamberAmmo = comp.Ammo; // the carrier is home with the top round fed in
            if (!AmmoActive) chamberAmmo = animator.RoundsLoaded > 0 ? comp.Ammo : null;
        }

        private static float Step(float value, float target, float amount)
            => value < target ? Math.Min(target, value + amount) : Math.Max(target, value - amount);

        /// <summary>The installed launcher part's node, or null.</summary>
        private GraphPartNode LauncherNode()
        {
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.launcherTravel > 0f) return node;
            return null;
        }

        public bool HasLauncher => LauncherNode() != null;
        public bool LauncherLoaded => launcherLoaded;
        public bool LauncherBusy => launcherAction != null;

        /// <summary>How far the launcher barrel is slid forward now, in canvas pixels.</summary>
        public float LauncherBarrelShift => launcherBarrelPx;

        /// <summary>Plays loading (or unloading, when it is loaded); false when there is no launcher or it is busy.</summary>
        public bool StartLauncher()
        {
            GraphPartNode node = LauncherNode();
            if (node == null || launcherAction != null) return false;
            launcherAction = new LauncherAction { start = Now, loading = !launcherLoaded, ammo = comp.Launcher?.SelectedAmmoDef };
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            return true;
        }

        /// <summary>Takes the next grenade the launcher accepts; only while it is empty and still.</summary>
        public bool CycleLauncherAmmo()
        {
            CompModularUnderbarrelLauncher chamber = comp.Launcher;
            if (chamber == null || launcherLoaded || launcherAction != null || chamber.Props.allowedAmmoDefs.Count < 2) return false;
            List<ThingDef> kinds = chamber.Props.allowedAmmoDefs;
            chamber.ChooseAmmo(kinds[(kinds.IndexOf(chamber.SelectedAmmoDef) + 1) % kinds.Count]);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            return true;
        }

        private static float Ease(float t) => Smooth01(t);

        /// <summary>
        /// Pose of the running launcher action: barrel slide (0 locked, 1 forward), the grenade's slide as a share of
        /// the barrel travel, its drop in pixels, its opacity, and whether it is shown at all.
        /// </summary>
        private void LauncherPose(float t, bool loading, out float barrel, out float roundSlide, out float drop, out float alpha, out bool shown)
        {
            drop = 0f;
            alpha = 1f;
            if (loading)
            {
                barrel = t < 0.5f ? Ease(t / 0.5f) : t < 1.35f ? 1f : 1f - Ease((t - 1.35f) / 0.5f);
                roundSlide = t < 1.25f ? Ease((t - 0.75f) / 0.5f) : barrel;
                alpha = Ease((t - 0.5f) / 0.25f);
                shown = t >= 0.5f;
            }
            else
            {
                barrel = t < 0.5f ? Ease(t / 0.5f) : t < 1.4f ? 1f : 1f - Ease((t - 1.4f) / 0.5f);
                roundSlide = t < 0.5f ? barrel : t < 1f ? 1f - Ease((t - 0.5f) / 0.5f) : 0f;
                float fall = Ease((t - 1f) / 0.4f);
                drop = fall * LauncherDropPixels;
                alpha = 1f - fall;
                shown = t < 1.4f;
            }
        }

        /// <summary>Advances the launcher action and puts its grenade among the draw items.</summary>
        private void AddLauncher(double now)
        {
            GraphPartNode node = LauncherNode();
            launcherBarrelPx = 0f;
            if (node == null)
            {
                launcherAction = null;
                launcherInit = false;
                launcherLoaded = false;
                return;
            }
            if (!launcherInit)
            {
                launcherLoaded = comp.Launcher?.Loaded == true;
                launcherInit = true;
            }
            if (launcherAction == null) return;
            float t = (float)((now - launcherAction.start) / AmmoSlow);
            float length = launcherAction.loading ? LauncherLoadSeconds : LauncherUnloadSeconds;
            if (t >= length)
            {
                launcherLoaded = launcherAction.loading;
                launcherAction = null;
                return;
            }
            LauncherPose(t, launcherAction.loading, out float barrel, out float roundSlide, out float drop, out float alpha, out bool shown);
            launcherBarrelPx = barrel * node.def.launcherTravel;
            GraphLauncherRound round = node.def.launcherRounds.Find(r => r.ammo == launcherAction.ammo) ?? node.def.launcherRounds.FirstOrDefault();
            if (!shown || round == null || node.def.launcherRound == null || alpha <= 0.01f) return;
            var image = new GraphPartLayer
            {
                texPath = round.texPath,
                offset = node.def.launcherRound,
                size = round.size,
                layer = node.def.launcherRoundLayer,
            };
            drawItems.Add(new DrawItem
            {
                layer = image,
                shift = node.shift + InspectShiftOf(node) + new Vector2(roundSlide * node.def.launcherTravel, drop),
                alpha = alpha,
            });
        }

        /// <summary>Seconds since the last swap of the top magazine round at normal speed, or -1.</summary>
        public float AmmoSwapTime => double.IsNegativeInfinity(magSwapStart) ? -1f : (float)((Now - magSwapStart) / AmmoSlow);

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
            if (explodeBlend > 0.001f)
            {
                pendingAction = action;
                return true;
            }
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
            UpdateAmmo(now, delta, slow);
            bool busy = animator.Busy(now) || pendingAction != null || AmmoActive;
            bool settling = false;
            bool bipodSelected = comp.Assembly.Supported.Any(node => node.def.gripKind == GraphGripKind.Bipod && IsSelected(node.def));
            bipodDown = Mathf.MoveTowards(bipodDown, bipodSelected && !exploded ? 1f : 0f, delta / (PoseSeconds * slow));
            foreach (GraphInspectPose pose in comp.Frame.inspectPoses)
            {
                // The exploded view replaces the inspection poses while it is on.
                bool hold = busy && !pose.keepWhileFiring || exploded;
                float target = pose.slot == selectedSlot && !hold ? 1f : 0f;
                float seconds = (hold ? ReassembleSeconds : PoseSeconds) * slow;
                float blend;
                poseBlend.TryGetValue(pose, out blend);
                blend = Mathf.MoveTowards(blend, target, delta / seconds);
                poseBlend[pose] = blend;
                if (hold && blend > 0f) settling = true;
            }
            if (explodeBlend > 0f && (busy || !exploded)) settling = true;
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
                if (entry.Key.slot == selectedSlot && entry.Key.demo == GraphInspectDemo.TriggerPull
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
            UpdateExplode(delta, slow, busy);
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

        private const float TriggerDemoSeconds = 1.3f;

        /// <summary>Progress through the running demo of <paramref name="kind"/>, or -1 when none runs.</summary>
        private float DemoTime(double now, GraphInspectDemo kind, float seconds)
        {
            if (demoPose == null || demoPose.demo != kind || animator.Busy(now) || AmmoActive) return -1f;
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
            // A bolt part being inspected holds the carrier back as far as its pose says; the carrier runs forward when it is let go.
            float held = 0f;
            foreach (KeyValuePair<GraphInspectPose, float> entry in poseBlend)
                if (entry.Key.demo == GraphInspectDemo.CarrierHold && entry.Value > 0f)
                    held = Mathf.Max(held, entry.Key.demoTravel * Smooth01(entry.Value));
            return Mathf.Max(Mathf.Max(animator.CarrierTravel(now), held), AmmoHandleTravel(now));
        }

        /// <summary>Handle and carrier travel of the ammunition tab: pulled back while it is open, home when it is closed.</summary>
        private float AmmoHandleTravel(double now) => Smooth01(ammoHandle);

        /// <summary>How far the receivers have turned see-through for the ammunition tab (0 solid, 1 faded).</summary>
        private float AmmoCutaway(double now) => Smooth01(ammoCutaway);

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
            candidateParts = GraphWeaponAssembly.Install(comp.Parts.ToList(), shown, comp.PartSteps,
                out candidateDropped, out _, out _, out Dictionary<string, int> candidateSteps);
            if (candidateParts == null) return;
            GraphPartNode node = GraphWeaponAssembly.Solve(candidateParts, candidateSteps).NodeFor(shown);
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

        /// <summary>Draws a cartridge preview fitted horizontally inside <paramref name="area"/>, applying any round rotation and crop.</summary>
        private void DrawRoundFitted(Rect area, ThingDef ammo, float alpha)
        {
            GraphAmmoOption option = comp.Frame.AmmoOption(ammo);
            Texture2D texture = option == null ? null : ContentFinder<Texture2D>.Get(option.roundTexPath, false);
            if (texture == null) return;
            float srcW = option.roundSourceRect != null ? option.roundSourceRect.w : texture.width;
            float srcH = option.roundSourceRect != null ? option.roundSourceRect.h : texture.height;
            if (srcW <= 0f || srcH <= 0f) return;
            float rot = option.roundRotation;
            float rad = rot * (MathF.PI / 180f);
            float cos = MathF.Abs(MathF.Cos(rad)), sin = MathF.Abs(MathF.Sin(rad));
            float visW = srcW * cos + srcH * sin;
            float visH = srcW * sin + srcH * cos;
            float scale = MathF.Min((area.width - 4f) / visW, (area.height - 4f) / visH);
            float drawW = srcW * scale, drawH = srcH * scale;
            Vector2 center = new Vector2(area.x + area.width * 0.5f, area.y + area.height * 0.5f);
            Rect rect = new Rect(center.X - drawW * 0.5f, center.Y - drawH * 0.5f, drawW, drawH);
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha).ToGame();
            if (MathF.Abs(rot) >= 0.01f)
            {
                UnityEngine.Matrix4x4 saved = GUI.matrix;
                UI.RotateAroundPivot(rot, center.ToGame());
                DrawTextureRect(rect, texture, option.roundSourceRect);
                GUI.matrix = saved;
            }
            else DrawTextureRect(rect, texture, option.roundSourceRect);
            GUI.color = previous;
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
            GraphAmmoOption option = comp.Frame.AmmoOption(ammo);
            Texture2D texture = option == null ? null : ContentFinder<Texture2D>.Get(option.roundTexPath, false);
            if (texture == null || alpha <= 0.01f) return;
            GraphPoint size = option.roundSize ?? new GraphPoint { x = texture.width, y = texture.height };
            var image = new GraphPartLayer
            {
                texPath = option.roundTexPath,
                offset = new GraphPoint { x = position.X, y = position.Y },
                size = size,
                layer = layer,
                rotation = option.roundRotation,
                sourceRect = option.roundSourceRect,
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
            if (AmmoActive)
            {
                float handle = AmmoHandleTravel(now);
                if (chamber != null && chamberAmmo != null)
                    AddRound(chamberAmmo, chamber.Value - new Vector2(handle * travel, 0f), ChamberRoundLayer, 1f);
                int magazineRounds = Math.Max(0, animator.RoundsLoaded - (chamberAmmo != null ? 1 : 0));
                if (magazine != null && magazineRounds > 0)
                {
                    // Once the carrier lets go it strips the top round: that round rides forward and the magazine
                    // keeps no copy of it. It comes out from behind the magazine, never over it.
                    bool feeding = chamber != null && chamberAmmo == null && !ammoHandleWanted;
                    if (feeding)
                    {
                        float feed = 1f - handle;
                        float x = Mathf.Lerp(magazine.Value.X, chamber.Value.X, feed);
                        float y = Mathf.Lerp(magazine.Value.Y, chamber.Value.Y, Smooth01(feed * 1.6f));
                        AddRound(comp.Ammo, new Vector2(x, y), feed < 0.4f ? MagazineRoundLayer : ChamberRoundLayer, 1f);
                    }
                    else
                    {
                        float swap = magFrom == null ? 1f : Smooth01((float)((now - magSwapStart) / (AmmoSwapSeconds * AmmoSlow)));
                        if (swap < 1f)
                        {
                            AddRound(magFrom, magazine.Value, MagazineRoundLayer, 1f - swap);
                            AddRound(comp.Ammo, magazine.Value, MagazineRoundLayer, swap);
                        }
                        else AddRound(comp.Ammo, magazine.Value, MagazineRoundLayer, 1f);
                    }
                }
                return;
            }
            // Outside the change the rounds sit still; they show through whatever is see-through.
            if (animator.Busy(now) || animator.RoundsLoaded <= 0) return;
            // The chambered round goes back with the carrier when a bolt part holds it back.
            if (chamber != null) AddRound(comp.Ammo, chamber.Value - new Vector2(CarrierTravel(now) * travel, 0f), ChamberRoundLayer, Mathf.Clamp01((1f - ChamberCoverAlpha()) / 0.82f));
            if (magazine != null && animator.RoundsLoaded > 1) AddRound(comp.Ammo, magazine.Value, MagazineRoundLayer, 1f);
        }

        private readonly List<GraphPartLayer> stackLayers = new List<GraphPartLayer>();

        /// <summary>Rounds in the inserted magazine: those loaded, less the one in the chamber.</summary>
        private int MagazineRoundsShown(GraphWeaponPartDef magazine)
        {
            if (animator.RoundsLoaded < 0) return comp.MagazineRoundsShown(magazine);
            return Math.Max(0, Math.Min(magazine.CapacityFor(comp.IsBigBore), animator.RoundsLoaded - (chamberAmmo != null ? 1 : 0)));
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
            if (ejectedAmmo == null || double.IsNegativeInfinity(ejectStart)) return;
            Vector2? chamber = ChamberPoint();
            GraphAmmoOption option = comp.Frame.AmmoOption(ejectedAmmo);
            Texture2D texture = option == null ? null : ContentFinder<Texture2D>.Get(option.roundTexPath, false);
            if (chamber == null || texture == null) return;
            float s = (float)((now - ejectStart) / AmmoSlow) / AmmoRoundFlight;
            if (s < 0f || s > 1f) return;
            Vector2 baseSize = option.roundSize?.Value ?? new Vector2(texture.width, texture.height);
            Vector2 start = chamber.Value - new Vector2(comp.Frame.carrierTravel, 0f) + baseSize * 0.5f;
            Vector2 canvas = start + new Vector2(0.7f * 260f * s, -0.7f * 420f * s + 620f * s * s);
            Vector2 screen = ToScreen(canvas);
            Vector2 size = baseSize * viewScale;
            UnityEngine.Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - s) * 3f)).ToGame();
            UnityEngine.Matrix4x4 saved = GUI.matrix;
            UI.RotateAroundPivot(-320f * s + option.roundRotation, screen.ToGame());
            DrawTextureRect(new Rect(screen.X - size.X * 0.5f, screen.Y - size.Y * 0.5f, size.X, size.Y), texture, option.roundSourceRect);
            GUI.matrix = saved;
            GUI.color = previous;
        }

        /// <summary>Names the new cartridge above the magazine while it is shown.</summary>
        private void DrawAmmoChangeLabel(double now)
        {
            if (!AmmoActive || magFrom == null) return;
            float t = (float)((now - magSwapStart) / AmmoSlow);
            Vector2? magazine = MagazinePoint();
            if (magazine == null || t < 0f || t > AmmoLabelSeconds) return;
            float alpha = Smooth01(t / 0.2f) * (1f - Smooth01((t - AmmoLabelSeconds + 0.3f) / 0.3f));
            Vector2 screen = ToScreen(magazine.Value + new Vector2(70f, -60f));
            string text = comp.Ammo.LabelCap;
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

        private const float ToolbarRow = 30f;

        /// <summary>
        /// Buttons and toggles of the preview, each as wide as its label, flowing onto a second
        /// row when the preview is narrow (a docked layout). Returns the height used.
        /// </summary>
        private float DrawToolbar(Rect rect, GraphWeaponPerformance stats)
        {
            var items = new List<(float width, Action<Rect> draw)>();
            void AddButton(string label, string tip, Action click)
            {
                float width = Mathf.Max(64f, Text.CalcSize(label).x + 24f);
                items.Add((width, r =>
                {
                    if (Widgets.ButtonText(r.ToGame(), label)) click();
                    if (tip != null) TooltipHandler.TipRegion(r.ToGame(), tip);
                }));
            }
            void AddToggle(string label, string tip, Func<bool> get, Action<bool> set)
            {
                items.Add((Text.CalcSize(label).x + 34f, r =>
                {
                    bool value = get();
                    Widgets.CheckboxLabeled(new Rect(r.x, r.y + 3f, r.width, 24f).ToGame(), label, ref value);
                    if (value != get()) set(value);
                    if (tip != null) TooltipHandler.TipRegion(r.ToGame(), tip);
                }));
            }
            AddButton("HDG_Button_Fire".Translate(), null, Fire);
            AddButton("HDG_Button_Charge".Translate(), null, Charge);
            AddButton("HDG_Button_Reload".Translate(), null, Reload);
            if (HasLauncher)
            {
                AddButton((launcherLoaded ? "HDG_Button_LauncherUnload" : "HDG_Button_LauncherLoad").Translate(), "HDG_Button_Launcher_Desc".Translate(), () => StartLauncher());
                AddButton("HDG_Button_LauncherAmmo".Translate(comp.Launcher?.SelectedAmmoDef?.LabelCap ?? "-"), "HDG_Button_LauncherAmmo_Desc".Translate(), () => CycleLauncherAmmo());
            }
            AddToggle("HDG_Toggle_Exploded".Translate(), "HDG_Toggle_Exploded_Desc".Translate(), () => exploded, value => Exploded = value);
            AddToggle("HDG_Toggle_SlowMotion".Translate(), null, () => slowMotion, value => slowMotion = value);
            AddToggle("HDG_Toggle_SlotBoxes".Translate(), null, () => showSlotBoxes, value => showSlotBoxes = value);
            AddToggle("HDG_Toggle_Links".Translate(), null, () => showLinks, value => showLinks = value);
            AddToggle("HDG_Toggle_RailMap".Translate(), "HDG_Toggle_RailMap_Desc".Translate(), () => pinRailMap, value => pinRailMap = value);
            AddButton("HDG_Button_ResetView".Translate(), "HDG_Button_ResetView_Desc".Translate(), ResetView);
            float x = rect.x, y = rect.y;
            foreach ((float width, Action<Rect> draw) in items)
            {
                if (x > rect.x && x + width > rect.xMax)
                {
                    x = rect.x;
                    y += ToolbarRow + 4f;
                }
                draw(new Rect(x, y, Mathf.Min(width, rect.width), ToolbarRow));
                x += width + 8f;
            }
            return y + ToolbarRow - rect.y;
        }

        private void BuildDrawItems(double now)
        {
            drawItems.Clear();
            UpdateCandidate();
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (node.def.hideOnWeapon) continue;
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
                // So do the parts the hovered remove tile would take off.
                else if (candidateNode == null && removalDropped != null && removalDropped.Contains(node.def)) alpha *= ReplacedAlpha;
                Vector2 shift = node.shift + slide + InspectShiftOf(node);
                foreach (GraphPartLayer layer in node.def.layers)
                    drawItems.Add(new DrawItem { node = node, part = node.def, layer = layer, shift = shift, alpha = alpha });
                if (node.def.StackFor(comp.IsBigBore) != null)
                {
                    // The rounds left in the magazine, below the feed-lip round (AddRounds draws that one). They move
                    // and fade with the magazine; no node, so they get no selection rim.
                    stackLayers.Clear();
                    GraphMagazineStackUtility.AddLayers(node.def, comp.Frame.AmmoOption(comp.MagazineAmmoShown)?.roundTexPath, MagazineRoundsShown(node.def), 2, stackLayers, comp.IsBigBore);
                    foreach (GraphPartLayer layer in stackLayers)
                        drawItems.Add(new DrawItem { part = node.def, layer = layer, shift = shift, alpha = alpha });
                }
            }
            AddRounds(now);
            AddLauncher(now);
            if (candidateNode != null)
            {
                // Where the hovered part would sit, moved with the pose like the part it replaces.
                GraphPartNode current = comp.Assembly.InSlot(candidateNode.Key);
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
            // The slot box rows above and below the rifle keep their own room.
            fitScale = Mathf.Max(0.01f, Mathf.Min((area.width - 40f) / size.X, (area.height - 70f - SlotBoxReserve) / size.Y));
            fitCentre = (canvasMin + canvasMax) * 0.5f;
            fitAnchor = new Vector2(area.width * 0.5f, area.height * 0.5f - 10f);
            float target = fitScale * userZoom;
            Vector2 desired = fitAnchor - fitCentre * target + userPan;
            if (snapView || viewScale <= 0f)
            {
                // The wheel and dragging move the view at once.
                snapView = false;
                viewScale = target;
                viewOrigin = desired;
                return;
            }
            // Ease the zoom so swapping a long barrel does not snap the view.
            viewScale = Mathf.Lerp(viewScale, target, 0.15f);
            viewOrigin = viewOrigin == Vector2.Zero ? desired : Vector2.Lerp(viewOrigin, desired, 0.15f);
        }

        private Vector2 ToScreen(Vector2 canvas) => viewOrigin + canvas * viewScale;

        private Vector2 MotionOffset(GraphPartLayer layer, double now)
        {
            if (layer.motion == GraphPartMotion.ChargingHandle)
                return new Vector2(-Mathf.Max(animator.HandleTravel(now), AmmoHandleTravel(now)) * comp.Frame.carrierTravel, 0f);
            if (layer.motion == GraphPartMotion.LauncherBarrel) return new Vector2(launcherBarrelPx, 0f);
            if (layer.motion == GraphPartMotion.Trigger && layer.travel != 0f)
                return new Vector2(-GraphWeaponAnimator.TriggerPullRatio(Mathf.Max(animator.TriggerAngle(now), DemoTriggerAngle(now))) * layer.travel, 0f);
            if (layer.motion == GraphPartMotion.TiltingBarrel)
            {
                float tiltT = Mathf.Clamp01(CarrierTravel(now) / 0.25f);
                tiltT = tiltT * tiltT * (3f - 2f * tiltT);
                return new Vector2(-tiltT * layer.travel, 0f);
            }
            if (layer.motion != GraphPartMotion.BoltCarrier && layer.motion != GraphPartMotion.Spring) return Vector2.Zero;
            return new Vector2(-CarrierTravel(now) * comp.Frame.carrierTravel, 0f);
        }

        private float MotionAngle(GraphPartLayer layer, double now)
        {
            switch (layer.motion)
            {
                case GraphPartMotion.Trigger: return layer.travel != 0f ? 0f : Mathf.Max(animator.TriggerAngle(now), DemoTriggerAngle(now));
                case GraphPartMotion.Hammer: return GraphWeaponAnimator.HammerDrawAngle(Mathf.Max(animator.HammerAngle(now), DemoHammerAngle(now)), layer.swing);
                case GraphPartMotion.GripSafety: return Mathf.Max(animator.GripSafetyAmount(now), DemoTriggerAngle(now) > 0f ? 1f : 0f) * layer.swing;
                case GraphPartMotion.BipodLeg: return Smooth01(bipodDown) * layer.swing;
                case GraphPartMotion.TiltingBarrel:
                {
                    float tiltT = Mathf.Clamp01(CarrierTravel(now) / 0.25f);
                    tiltT = tiltT * tiltT * (3f - 2f * tiltT);
                    return tiltT * layer.swing;
                }
                case GraphPartMotion.SlingSwivel: return GraphSlingPhysics.SamplePreview(this, layer, userPan, 0f, animator.ShotsFired, animator.CarrierTravel(now), now);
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
                bool selected = item.node != null && IsSelected(item.part);
                bool hovered = item.node != null && item.part == hoveredPart;
                if (selected || hovered)
                {
                    // The selected and hovered parts get a coloured rim of their own, drawn
                    // just under each of their layers so it shows wherever the part does.
                    Color rim = hovered ? HighlightHover : HighlightSelected;
                    GUI.color = new Color(rim.r, rim.g, rim.b, item.alpha).ToGame();
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.PI / 4f;
                        DrawLayer(item, texture, now, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (edge + 1.6f));
                    }
                }
                Color tint = selected ? SelectedTint : hovered ? HoverTint : Color.white;
                float shade = item.layer.shade;
                GUI.color = new Color(tint.r * shade, tint.g * shade, tint.b * shade, item.alpha).ToGame();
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
            float angle = MotionAngle(item.layer, now) + item.layer.rotation;
            if (Mathf.Abs(angle) < 0.01f)
            {
                DrawTextureRect(rect, texture, item.layer.sourceRect);
                return;
            }
            // A fixed turn (a round in a curved magazine) is about the image's centre.
            Vector2 pivot = item.layer.pivot != null ? ToScreen(item.layer.pivot.Value + item.shift) + screenOffset
                : new Vector2(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f);
            UnityEngine.Matrix4x4 saved = GUI.matrix;
            UI.RotateAroundPivot(angle, pivot.ToGame());
            DrawTextureRect(rect, texture, item.layer.sourceRect);
            GUI.matrix = saved;
        }

        private static void DrawTextureRect(Rect rect, Texture2D texture, GraphRect sourceRect)
        {
            if (sourceRect != null)
                GUI.DrawTextureWithTexCoords(rect.ToGame(), texture, GraphSlingPhysics.GuiTexCoords(sourceRect, texture));
            else
                GUI.DrawTexture(rect.ToGame(), texture);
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
            Texture2D casing = comp.CasingTexPath.NullOrEmpty() ? null
                : ContentFinder<Texture2D>.Get(comp.CasingTexPath, false);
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
                // The case image is drawn at canvas scale, the same size as the chambered round's case.
                Vector2 baseSize = comp.Frame.casingSize?.Value ?? new Vector2(casing.width, casing.height);
                Vector2 size = baseSize * viewScale;
                Rect rect = new Rect(screen.X - size.X * 0.5f, screen.Y - size.Y * 0.5f, size.X, size.Y);
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - t) * 3f)).ToGame();
                UnityEngine.Matrix4x4 saved = GUI.matrix;
                UI.RotateAroundPivot(item.spin * t + comp.Frame.casingRotation, screen.ToGame());
                DrawTextureRect(rect, casing, comp.Frame.casingSourceRect);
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
                bool focus = IsSelected(node.def) || node.def == hoveredPart;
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
                : animator.BoltHeldOpen ? "HDG_Status_BoltHeldOpen".Translate().ToString()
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
            Event current = Event.current;
            Vector2 mouse = current.mousePosition.ToNative();
            if (panning)
            {
                if (current.type == EventType.MouseDrag)
                {
                    PanView(current.delta.ToNative());
                    current.Use();
                }
                else if (current.rawType == EventType.MouseUp) panning = false;
            }
            if (!area.Contains(mouse) || OverSlotOverlay(mouse)) return;
            if (current.type == EventType.ScrollWheel)
            {
                ZoomAt(mouse, current.delta.y < 0f ? ZoomStep : 1f / ZoomStep);
                current.Use();
                return;
            }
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
                if (current.type == EventType.MouseDown && current.button == 0)
                {
                    selectedSlot = hoveredPart.NodeKey;
                    panning = true;
                    current.Use();
                }
            }
            // Any button pressed on the preview starts panning; a click without moving only selects.
            if (current.type == EventType.MouseDown && current.button <= 2)
            {
                panning = true;
                current.Use();
            }
        }

        // ---------------------------------------------------------------- text

        /// <summary>Label of a tree key: a slot or rail, or a rail-mounted part by its name.</summary>
        private static string SlotLabel(string key) => RailPartNamed(key)?.LabelCap.ToString() ?? ("HDG_Slot_" + key).Translate().ToString();

        /// <summary>The rail-mounted part a tree key names, or null when the key is a slot.</summary>
        private static GraphWeaponPartDef RailPartNamed(string key)
        {
            if (key.NullOrEmpty()) return null;
            GraphWeaponPartDef def = DefDatabase<GraphWeaponPartDef>.GetNamedSilentFail(key);
            return def != null && def.SharesRail ? def : null;
        }

        /// <summary>The slot whose parts a tree key offers: the rail of a rail-mounted part, else the key itself.</summary>
        private static string RailSlotOf(string key) => RailPartNamed(key)?.slot ?? key;

        /// <summary>True when the selection is this part, or the rail it is clamped to.</summary>
        private bool IsSelected(GraphWeaponPartDef def)
            => selectedSlot != null && def != null && (def.NodeKey == selectedSlot || def.SharesRail && def.slot == selectedSlot);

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
