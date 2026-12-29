using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Xml;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>A point on the shared vector canvas, written in XML as <c>x,y</c> pixels.</summary>
    public sealed class GraphPoint
    {
        public float x, y;

        public Vector2 Value => new Vector2(x, y);

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            string[] values = xmlRoot.InnerText.Trim().Trim('(', ')').Split(',');
            if (values.Length != 2
                || !float.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(values[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                Log.Error("[Helodrace] Graph point must be 'x,y': " + xmlRoot.OuterXml);
        }
    }

    /// <summary>A pixel sub-rectangle inside a source texture, written in XML as <c>x,y,w,h</c> (top-left origin).</summary>
    public sealed class GraphRect
    {
        public float x, y, w, h;

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            string[] values = xmlRoot.InnerText.Trim().Trim('(', ')').Split(',');
            if (values.Length != 4
                || !float.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(values[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(values[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out w)
                || !float.TryParse(values[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out h))
                Log.Error("[Helodrace] Graph rect must be 'x,y,w,h': " + xmlRoot.OuterXml);
        }
    }

    /// <summary>A stretch along the rail axis on the source canvas, written in XML as <c>from~to</c> pixels (x).</summary>
    public sealed class GraphSpan
    {
        public float min, max;

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            string[] values = xmlRoot.InnerText.Trim().Split('~');
            if (values.Length != 2
                || !float.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out min)
                || !float.TryParse(values[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out max))
                Log.Error("[Helodrace] Graph span must be 'from~to': " + xmlRoot.OuterXml);
        }
    }

    /// <summary>The picture of one grenade type of a launcher part.</summary>
    public sealed class GraphLauncherRound
    {
        public ThingDef ammo;
        public string texPath;
        public GraphPoint size;
    }

    /// <summary>
    /// The picture of a loose round of one kind, held in the hand while a gun is loaded a round at a time
    /// (<c>hand:round</c> tracks). The art stands tip up; <see cref="rotation"/> turns it to lie tip forward.
    /// </summary>
    public sealed class GraphLoadRound
    {
        /// <summary>The projectile the round fires; the first entry stands in for any other.</summary>
        public ThingDef projectile;
        public string texPath;
        /// <summary>Drawn size on the source canvas before <see cref="rotation"/> (width, height of the upright art).</summary>
        public GraphPoint size;
        /// <summary>Optional pixel sub-rectangle of the texture holding the round.</summary>
        public GraphRect sourceRect;
        /// <summary>Clockwise degrees from the upright art to the round as the clip's rot 0 draws it.</summary>
        public float rotation = 90f;
        /// <summary>Optional round count (e.g. 1..5 for partial/full stripper clips); 0 matches any count.</summary>
        public int count;
    }

    public enum GraphPartMotion
    {
        None,
        /// <summary>Slides back with the bolt carrier when the rifle cycles.</summary>
        BoltCarrier,
        /// <summary>Rotates around <see cref="GraphPartLayer.pivot"/> when the trigger is pulled.</summary>
        Trigger,
        /// <summary>Falls forward around its pivot on firing and is cocked again by the carrier.</summary>
        Hammer,
        /// <summary>
        /// A coil spring behind the carrier: its rear (left) edge stays put and its front edge
        /// follows the carrier back, so the image is squeezed along its length.
        /// </summary>
        Spring,
        /// <summary>Moves back with the carrier only when the rifle is charged by hand.</summary>
        ChargingHandle,
        /// <summary>A launcher barrel: slides forward by <see cref="GraphWeaponPartDef.launcherTravel"/> while a grenade is loaded.</summary>
        LauncherBarrel,
        /// <summary>A hinged sling swivel: swings around <see cref="GraphPartLayer.pivot"/> as a damped physical pendulum.</summary>
        SlingSwivel,
        /// <summary>
        /// A manual bolt's handle: turns around <see cref="GraphPartLayer.pivot"/> by the clip's <c>lift</c> (0..1 of
        /// <see cref="GraphPartLayer.swing"/>), then draws back with the carrier.
        /// </summary>
        BoltHandle,
        /// <summary>A lever action's lever: swings around <see cref="GraphPartLayer.pivot"/> by the clip's <c>lever</c> (0..1 of <see cref="GraphPartLayer.swing"/>).</summary>
        Lever,
        /// <summary>A pistol grip safety: turns around <see cref="GraphPartLayer.pivot"/> by <see cref="GraphPartLayer.swing"/> while gripped or firing.</summary>
        GripSafety,
        /// <summary>A Browning short-recoil tilting pistol barrel: unlocks rearward by <see cref="GraphPartLayer.travel"/> and tilts around <see cref="GraphPartLayer.pivot"/> by <see cref="GraphPartLayer.swing"/> as the slide retracts.</summary>
        TiltingBarrel,
        /// <summary>
        /// A folding sight, drawn folded: turns around <see cref="GraphPartLayer.pivot"/> by <see cref="GraphPartLayer.swing"/> while its
        /// wielder aims, and swings along with the part's <see cref="Lever"/> layers (the tipping barrel it stands on).
        /// </summary>
        FoldingSight,
        /// <summary>
        /// A bipod leg or the spring that pulls it, drawn folded along the barrel: turns around <see cref="GraphPartLayer.pivot"/> by
        /// <see cref="GraphPartLayer.swing"/> while the rifle is set down on the bipod.
        /// </summary>
        BipodLeg,
    }

    /// <summary>One image of a part, cut from the vector source at its assembled position.</summary>
    public sealed class GraphPartLayer
    {
        public string texPath;
        /// <summary>Top-left corner of the cropped image on the source canvas, in pixels.</summary>
        public GraphPoint offset;
        public GraphPoint size;
        /// <summary>Draw order; higher layers cover lower ones.</summary>
        public float layer;
        public GraphPartMotion motion;
        public GraphPoint pivot;
        /// <summary>
        /// Degrees turned clockwise on screen: full lift/throw for <see cref="GraphPartMotion.BoltHandle"/> or
        /// <see cref="GraphPartMotion.Lever"/>, depressed turn for <see cref="GraphPartMotion.GripSafety"/>,
        /// raising turn for <see cref="GraphPartMotion.FoldingSight"/>, unfolding turn for <see cref="GraphPartMotion.BipodLeg"/>, or
        /// fallen-to-cocked arc for <see cref="GraphPartMotion.Hammer"/> (0 defaults to 90 degrees).
        /// </summary>
        public float swing;
        /// <summary>
        /// Linear rearward travel in canvas pixels for a straight-pull <see cref="GraphPartMotion.Trigger"/>
        /// (such as a 1911); 0 rotates around <see cref="pivot"/> instead.
        /// </summary>
        public float travel;
        /// <summary>Fixed turn of the image around its centre, degrees clockwise on screen (rounds in a curved magazine).</summary>
        public float rotation;
        /// <summary>Brightness the image is drawn at (1 as painted; the far column of a magazine's rounds is darker).</summary>
        public float shade = 1f;
        /// <summary>Optional pixel sub-rectangle inside <see cref="texPath"/> (top-left origin) when multiple sub-parts share one texture.</summary>
        public GraphRect sourceRect;

        /// <summary>This layer moving back with the carrier.</summary>
        public GraphPartLayer WithCarrier()
        {
            var copy = (GraphPartLayer)MemberwiseClone();
            copy.motion = GraphPartMotion.BoltCarrier;
            return copy;
        }

        /// <summary>This layer with its image turned about a canvas point, degrees clockwise on screen.</summary>
        public GraphPartLayer TurnedAbout(Vector2 point, float degrees)
        {
            var copy = (GraphPartLayer)MemberwiseClone();
            Vector2 half = size.Value * 0.5f, corner = Turn(offset.Value + half) - half;
            copy.offset = new GraphPoint { x = corner.X, y = corner.Y };
            if (pivot != null)
            {
                Vector2 turned = Turn(pivot.Value);
                copy.pivot = new GraphPoint { x = turned.X, y = turned.Y };
            }
            copy.rotation += degrees;
            return copy;

            Vector2 Turn(Vector2 at) => GraphSocket.Turned(at - point, degrees) + point;
        }
    }

    /// <summary>A connection point a part offers to the parts mounted on it.</summary>
    public sealed class GraphSocket
    {
        public string type;
        public GraphPoint point;
        /// <summary>How many parts can share this socket.</summary>
        public int capacity = 1;
        /// <summary>Canvas pixels moved per discrete step (Picatinny rail notch or stock-tube detent). Zero = fixed.</summary>
        public float stepPixels;
        /// <summary>Slide axis angle in degrees on canvas (0 = horizontal +X; e.g. -16 for M1014's angled buffer tube).</summary>
        public float stepAngle;
        /// <summary>
        /// Degrees clockwise on screen that the parts mounted here are turned about <see cref="point"/>: a buffer tube that slopes
        /// down takes the same stocks as a level one. The parts are drawn level.
        /// </summary>
        public float turn;
        /// <summary>Minimum step offset relative to <see cref="point"/> (negative = rearward/left).</summary>
        public int minStep;
        /// <summary>Maximum step offset relative to <see cref="point"/> (positive = forward/right).</summary>
        public int maxStep;
        /// <summary>
        /// Shared rail track id. A rail socket takes any number of rail-mounted parts; parts on sockets
        /// sharing a track cannot overlap in clamped rail slots or in their bodies beside the rail.
        /// </summary>
        public string railTrack;
        /// <summary>Track coordinate of <see cref="point"/> on <see cref="railTrack"/>.</summary>
        public int trackOriginStep;
        /// <summary>True for notched stock tubes (shown as discrete stock positions rather than rail notches).</summary>
        public bool isStockTube;

        public bool Adjustable => stepPixels > 0f && maxStep > minStep;
        public bool IsRail => !railTrack.NullOrEmpty() && stepPixels > 0f;
        public int TrackMin => trackOriginStep + minStep;
        public int TrackMax => trackOriginStep + maxStep;

        public Vector2 StepOffset(float step)
        {
            float d = step * stepPixels;
            if (stepAngle + turn == 0f) return new Vector2(d, 0f);
            double rad = (stepAngle + turn) * (System.Math.PI / 180.0);
            return new Vector2(d * (float)System.Math.Cos(rad), d * (float)System.Math.Sin(rad));
        }

        /// <summary><paramref name="v"/> turned clockwise on screen (canvas y runs down).</summary>
        public static Vector2 Turned(Vector2 v, float degrees)
        {
            if (degrees == 0f) return v;
            float rad = degrees * (float)(System.Math.PI / 180.0), cos = (float)System.Math.Cos(rad), sin = (float)System.Math.Sin(rad);
            return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
        }
    }

    /// <summary>
    /// One parent connection a part needs. Every link must find a socket before the part is
    /// supported, so a part with two links has two parents (a bolt carrier group held by both
    /// the upper receiver and the buffer tube).
    /// </summary>
    public sealed class GraphPartLink
    {
        public string type;
        /// <summary>Socket types that fit but work worse; allowed with a reliability cost.</summary>
        public List<string> looseTypes = new List<string>();
        public float loosePenalty = 0.03f;
        /// <summary>Where the parent socket sat when this part was drawn on the source canvas.</summary>
        public GraphPoint anchor;
        /// <summary>The part follows this parent when the parent moves (a longer barrel moves the muzzle).</summary>
        public bool positions;
        /// <summary>
        /// Rail mounts: clamp screws (cross-bolts and recoil lugs) where the part was drawn. Each one sits in
        /// a rail slot, and the clamp between them takes the rail; a part with screws shares its rail with others.
        /// </summary>
        public List<GraphPoint> screws = new List<GraphPoint>();
        /// <summary>
        /// Rail mounts: the clamp base along the rail as drawn; every rail slot under it is taken.
        /// Without it the clamp spans its screws and half a slot past each end.
        /// </summary>
        public GraphSpan clamp;
        /// <summary>
        /// Rail mounts: the bulk of the part beside the rail as drawn (a light's head and tail, a grip),
        /// which no other part on the same rail face can share. Flat covers have none. A part that sits on a rail
        /// mount (a telescope in its rings) gives its own here, and the mount keeps that room free too.
        /// </summary>
        public GraphSpan body;
        /// <summary>
        /// Rail mounts: other rail socket types the same clamp fits, in order of preference after <see cref="type"/>
        /// (a reflex sight on the receiver rail or on the handguard's top rail). The part takes the first rail with
        /// room unless the player moved it to another.
        /// </summary>
        public List<string> otherRails = new List<string>();
        /// <summary>Preferred discrete step when the part is freshly installed (0 = authored position).</summary>
        public int defaultStep;
        /// <summary>
        /// Rail mounts: the clamp stays at <see cref="defaultStep"/>, because the part is fixed to another part as well
        /// (a cantilever rail clamped to the handguard rail and seated in the receiver).
        /// </summary>
        public bool fixedStep;

        public bool RailMount => screws.Count > 0;

        private float AnchorX => anchor?.x ?? 0f;

        /// <summary>Rail slots under the clamp, in steps from the slot under <see cref="anchor"/>.</summary>
        public void Footprint(float pitch, out int min, out int max)
        {
            if (!RailMount || pitch <= 0f)
            {
                min = max = 0;
                return;
            }
            float from, to;
            if (clamp != null)
            {
                from = clamp.min;
                to = clamp.max;
            }
            else
            {
                from = to = screws[0].x;
                foreach (GraphPoint screw in screws)
                {
                    from = System.Math.Min(from, screw.x);
                    to = System.Math.Max(to, screw.x);
                }
                from -= pitch * 0.5f;
                to += pitch * 0.5f;
            }
            min = SlotAt(from, pitch, true);
            max = SlotAt(to, pitch, false);
            if (max < min) max = min = SlotAt((from + to) * 0.5f, pitch, true);
        }

        /// <summary>Rail slots the screws sit in, in steps from the slot under <see cref="anchor"/>.</summary>
        public IEnumerable<int> ScrewSlots(float pitch)
        {
            if (pitch <= 0f) yield break;
            foreach (GraphPoint screw in screws)
                yield return (int)System.Math.Round((screw.x - AnchorX) / pitch);
        }

        /// <summary>The body along the rail with what the part carries, in canvas pixels from <see cref="anchor"/>.</summary>
        public bool BodyOffsets(GraphSpan carried, out float from, out float to)
        {
            from = to = 0f;
            if (!RailMount || body == null && carried == null) return false;
            from = System.Math.Min(body?.min ?? carried.min, carried?.min ?? body.min) - AnchorX;
            to = System.Math.Max(body?.max ?? carried.max, carried?.max ?? body.max) - AnchorX;
            return true;
        }

        private int SlotAt(float x, float pitch, bool rear)
        {
            const float slack = 0.01f;
            float slots = (x - AnchorX) / pitch;
            return rear ? (int)System.Math.Ceiling(slots - slack) : (int)System.Math.Floor(slots + slack);
        }

        /// <summary>0 for <see cref="type"/>, 1.. for <see cref="otherRails"/>, -1 for a rail this clamp does not fit.</summary>
        public int RailIndex(string socketType)
        {
            if (socketType == type) return 0;
            int i = otherRails.IndexOf(socketType);
            return i < 0 ? -1 : i + 1;
        }

        public bool Accepts(string socketType, out bool loose)
        {
            loose = false;
            if (socketType == type || otherRails.Contains(socketType)) return true;
            loose = looseTypes.Contains(socketType);
            return loose;
        }
    }

    /// <summary>
    /// A real-world physical clearance conflict between this part and <see cref="part"/>,
    /// optionally gated on any part in <see cref="whenAnyParts"/> also being installed.
    /// </summary>
    public sealed class GraphPartConflict
    {
        public GraphWeaponPartDef part;
        public List<GraphWeaponPartDef> whenAnyParts = new List<GraphWeaponPartDef>();
        public string reasonKey;
    }

    /// <summary>The sight a part is or carries (an optic, the rear aperture of a carrying handle, a front post).</summary>
    public sealed class GraphSight
    {
        public ModularSightKind kind;
        /// <summary>An iron front sight on a part that also carries the rear sight (an animation-only body).</summary>
        public bool ironPair;
    }

    /// <summary>What the support hand closes on along a handguard.</summary>
    public enum GraphHandSurface
    {
        /// <summary>Plastic shells, M-LOK tubes: comfortable bare.</summary>
        Smooth,
        /// <summary>Exposed Picatinny teeth: held only where rail panels cover them.</summary>
        Picatinny,
    }

    /// <summary>How a grip part takes the support hand.</summary>
    public enum GraphGripKind
    {
        None,
        /// <summary>A vertical foregrip, held round its post or used as a stop in front of the hand.</summary>
        Vertical,
        /// <summary>An angled foregrip the heel of the hand rests on.</summary>
        Angled,
        /// <summary>A low stop the hand presses forward against.</summary>
        Handstop,
        /// <summary>A bipod or bipod grip; the support hand moves to the stock when it is set down.</summary>
        Bipod,
    }

    public class GraphWeaponPartDef : Def
    {
        public string family;
        /// <summary>When true, this part can be fitted to any weapon family that offers matching sockets.</summary>
        public bool shared;
        public string slot;
        /// <summary>
        /// Other slots this part also fills. An animation-only gun is one body part that is at once the
        /// receiver, barrel, bolt, trigger group and stock: its body counts as each of them.
        /// </summary>
        public List<string> actsAs;

        /// <summary>True when the part is in <paramref name="key"/> or also acts as that slot.</summary>
        public bool Fills(string key) => slot == key || (actsAs != null && actsAs.Contains(key));

        public bool FitsFamily(string frameFamily) => shared || family == frameFamily;

        /// <summary>Slots named after a rail ("rail_handguard_top"): the parts in them share that rail.</summary>
        public const string RailSlotPrefix = "rail_";

        /// <summary>Clamped onto a rail by screws, sliding along it and sharing it with the other parts there.</summary>
        public bool RailMounted => PositionLink?.RailMount == true;

        /// <summary>
        /// A rail-mounted part in a slot named after its rail: a grip, a light and a cover sit on one rail together
        /// and are told apart by def. Rail-mounted parts with a slot of their own (an optic, a magnifier, a carrying
        /// handle) still fit one to a rifle, on whichever rail they clamp to.
        /// </summary>
        public bool SharesRail => RailMounted && slot != null && slot.StartsWith(RailSlotPrefix);

        /// <summary>Key of the part on the rifle: its slot, or its own name for a part sharing a rail slot.</summary>
        public string NodeKey => SharesRail ? defName : slot;

        /// <summary>Key under which the rail a part was moved to is saved with the part steps.</summary>
        public static string RailChoiceKey(string nodeKey) => nodeKey + "@rail";

        /// <summary>The part key a saved step key belongs to.</summary>
        public static string StepOwner(string stepKey)
        {
            int at = stepKey.IndexOf('@');
            return at < 0 ? stepKey : stepKey.Substring(0, at);
        }

        /// <summary>
        /// The same device drawn for another rail (a light seen from its side, from above, or hung upside down):
        /// the part this one is the version of. Moving the part between rails swaps it for the version there.
        /// </summary>
        public GraphWeaponPartDef railVariantOf;

        private static Dictionary<GraphWeaponPartDef, List<GraphWeaponPartDef>> railGroups;

        /// <summary>This device in every rail version, its own version first.</summary>
        public List<GraphWeaponPartDef> RailGroup
        {
            get
            {
                if (railGroups == null)
                {
                    railGroups = new Dictionary<GraphWeaponPartDef, List<GraphWeaponPartDef>>();
                    foreach (GraphWeaponPartDef part in DefDatabase<GraphWeaponPartDef>.AllDefs)
                    {
                        GraphWeaponPartDef root = part.railVariantOf ?? part;
                        if (!railGroups.TryGetValue(root, out List<GraphWeaponPartDef> group))
                            railGroups[root] = group = new List<GraphWeaponPartDef>();
                        if (part == root) group.Insert(0, part);
                        else group.Add(part);
                    }
                }
                var result = new List<GraphWeaponPartDef> { this };
                if (railGroups.TryGetValue(railVariantOf ?? this, out List<GraphWeaponPartDef> members))
                    foreach (GraphWeaponPartDef member in members)
                        if (member != this) result.Add(member);
                return result;
            }
        }
        public List<GraphPartLayer> layers = new List<GraphPartLayer>();
        /// <summary>
        /// A manual bolt drawn turned open (handle up, cocking piece drawn back), traced as its own image because the turn
        /// is about the bore, out of the picture's plane. Once a clip's <c>lift</c> reaches <see cref="LiftedFrom"/> these
        /// layers stand in for the part's <see cref="GraphPartMotion.BoltCarrier"/> and <see cref="GraphPartMotion.BoltHandle"/>
        /// layers, and they move back with the carrier. Only the world renderer draws them: at rest the bolt is closed.
        /// </summary>
        public List<GraphPartLayer> liftedLayers = new List<GraphPartLayer>();
        /// <summary>The clip's <c>lift</c> at which <see cref="liftedLayers"/> replace the closed bolt.</summary>
        public const float LiftedFrom = 0.5f;
        public List<GraphPartLink> parents = new List<GraphPartLink>();
        public List<GraphSocket> sockets = new List<GraphSocket>();
        public float massKg;
        /// <summary>Part quality multiplier for cycling reliability.</summary>
        public float reliability = 1f;
        /// <summary>Gas drive delivered at the port (barrels). 1 = rifle-length baseline.</summary>
        public float gasDrive;
        /// <summary>Recoil mass resisting the gas drive (buffer tubes). 1 = rifle buffer baseline.</summary>
        public float bufferMass;
        /// <summary>The rifle cannot fire while a required slot is empty.</summary>
        public bool required;
        /// <summary>Gas parts: without one the rifle only works as a manual repeater.</summary>
        public bool gasSystem;
        /// <summary>
        /// Blowback bolts: the bolt's own mass and spring hold the breech and the cartridge drives it back, so the action
        /// loads itself without a gas system (submachine guns).
        /// </summary>
        public bool blowback;
        /// <summary>
        /// Open-bolt guns: the bolt rests back on the sear when cocked, slams forward on firing, blows back and catches
        /// open again (Thompson M1A1, M3A1).
        /// </summary>
        public bool openBolt;
        /// <summary>Gas blocks: the gas passed to the tube can be set; without one the rifle runs at the factory setting.</summary>
        public bool adjustableGas;
        /// <summary>Revolver speedloader kit: enables simultaneous full-cylinder reload and switches the reload clip via requiredParts.</summary>
        public bool speedloader;
        /// <summary>A detachable magazine for a gun whose factory magazine is loaded round by round: the rounds change with it.</summary>
        public bool detachableMagazine;
        /// <summary>Multiplier on personal-magazine reload time when this part is installed (1 = unchanged).</summary>
        public float reloadTimeFactor = 1f;
        /// <summary>Accessory carried in the shooter's rig rather than bolted onto the gun (drawn in the modding catalog, skipped on the assembled weapon).</summary>
        public bool hideOnWeapon;
        /// <summary>Trigger groups: rounds per trigger pull (0 = automatic).</summary>
        public int burst = 1;
        /// <summary>Magazines: rounds held.</summary>
        public int capacity;
        /// <summary>Magazines: single-stack rounds held when chambered in .458 SOCOM.</summary>
        public int capacity458;
        public GraphPoint ejectionPort;
        /// <summary>
        /// Uppers with a case deflector: the deflector's front face behind the ejection port, on the canvas.
        /// A thrown case that strikes it is turned forward; without one the case keeps its rearward throw.
        /// </summary>
        public GraphPoint caseDeflector;
        public GraphPoint muzzle;
        /// <summary>
        /// Free-floating handguards: the canvas x of the front lip. The tube must end behind the bare muzzle,
        /// or behind the tip of a suppressor that runs out through it; 0 for other parts.
        /// </summary>
        public float freeFloatFront;
        /// <summary>
        /// Handguards: where the support hand can sit along the barrel, in canvas x. The rear end is the delta
        /// ring or barrel nut, the front end the cap, a handstop lip or the gas block.
        /// </summary>
        public GraphSpan supportHand;
        /// <summary>Handguards: the top and underside of the tube under the support hand, in canvas y.</summary>
        public GraphSpan supportHandHeight;
        /// <summary>Handguards: what the hand closes on; bare Picatinny teeth bite unless covered.</summary>
        public GraphHandSurface handSurface;
        /// <summary>Rail panels: cover the rail slots they clamp over so the hand can hold them.</summary>
        public bool railCover;
        /// <summary>Grip parts: how the support hand uses them.</summary>
        public GraphGripKind gripKind;
        /// <summary>Grip parts: where the support hand closes on the part, on the canvas.</summary>
        public GraphPoint gripPoint;
        /// <summary>Parts that take in the pistol grip (an animation-only body): where the firing hand closes on it.</summary>
        public GraphPoint firingHand;
        /// <summary>Lower receivers: the front of the magazine well where a support hand can cup it.</summary>
        public GraphPoint magwellGrip;
        /// <summary>Magazines: where a support hand holds the magazine body.</summary>
        public GraphPoint magazineGrip;
        /// <summary>Stocks: the underside the support hand squeezes when the rifle rests on a bipod.</summary>
        public GraphPoint stockSupport;
        /// <summary>Lights and lasers: the pressure switch or tail cap the thumb works.</summary>
        public GraphPoint thumbSwitch;
        /// <summary>
        /// Launchers: the tree-modding underbarrel launcher part whose chamber, ammunition choice,
        /// reload job and fire command this part uses. The graph part only supplies the picture and the mount.
        /// </summary>
        public ThingDef launcher;
        /// <summary>Launchers: how far the barrel slides forward for loading, in canvas pixels.</summary>
        public float launcherTravel;
        /// <summary>Launchers: top-left of a grenade's image where it sits loaded in the barrel.</summary>
        public GraphPoint launcherRound;
        /// <summary>Launchers: draw order of the grenade (under the body and the barrel).</summary>
        public float launcherRoundLayer;
        /// <summary>Launchers: the picture of each grenade the launcher takes.</summary>
        public List<GraphLauncherRound> launcherRounds = new List<GraphLauncherRound>();
        /// <summary>Barrels: length used by the procedural muzzle flash.</summary>
        public float barrelLengthInches;
        /// <summary>Muzzle devices: how they shape the procedural flash and report.</summary>
        public GraphMuzzleDevice muzzleDevice;
        /// <summary>Conversion parts: the cartridge they chamber, replacing the rifle's.</summary>
        public GraphCartridge cartridge;
        /// <summary>Uppers: top-left of a chambered round's image on the canvas.</summary>
        public GraphPoint chamberRound;
        /// <summary>Magazines: top-left of the image of the round held at the feed lips.</summary>
        public GraphPoint magazineRound;
        /// <summary>Magazines: where each round of a full magazine sits (see <see cref="GraphMagazineStackUtility"/>).</summary>
        public GraphMagazineStack magazineStack;
        /// <summary>Magazines: single-stack round positions when loaded with .458 SOCOM.</summary>
        public GraphMagazineStack magazineStack458;

        /// <summary>Description, and what the part does in numbers.</summary>
        public string DescriptionWithEffects => fireControl == null ? description : description + "\n\n" + fireControl.Description;

        public int CapacityFor(bool bigBore) => bigBore && capacity458 > 0 ? capacity458 : capacity;

        public GraphMagazineStack StackFor(bool bigBore) => bigBore && magazineStack458 != null ? magazineStack458 : magazineStack;
        /// <summary>
        /// Handling and precision points of the part, in the units of the tree-modded parts
        /// (<see cref="ModularWeaponInternalStats"/>). Mass comes from <see cref="massKg"/> and
        /// barrel length from <see cref="barrelLengthInches"/>.
        /// </summary>
        public ModularWeaponInternalStats internalStats;
        /// <summary>Stocks: shoulder support and the length the stock adds.</summary>
        public ModularWeaponStockProperties stock;
        /// <summary>Sight parts: the kind of sight the part is or carries.</summary>
        public GraphSight sight;
        /// <summary>Sights with a rangefinder and a ballistic computer: what they add to the shooter's aim.</summary>
        public GraphFireControl fireControl;
        /// <summary>Bolts, or receivers with one inside: bores of the other cartridges whose case heads fit the bolt face.</summary>
        public List<float> boltAlsoFitsMm = new List<float>();
        /// <summary>Laser emitter point on the source canvas (e.g. front lens of an aiming laser).</summary>
        public GraphPoint laserEmitter;
        /// <summary>Aiming laser beam settings; projects a beam and target dot while aiming.</summary>
        public ModularWeaponLaserProperties laser;
        /// <summary>Weapon light emitter point on the source canvas (e.g. front bezel of a weapon light).</summary>
        public GraphPoint flashlightEmitter;
        /// <summary>Weapon light beam and target dazzle settings.</summary>
        public ModularWeaponFlashlightProperties flashlight;
        /// <summary>Physical clearance conflicts with other parts (symmetric: declaring on one side suffices).</summary>
        public List<GraphPartConflict> conflicts = new List<GraphPartConflict>();
        /// <summary>Research projects required before this part can be installed.</summary>
        public List<ResearchProjectDef> requiredResearch = new List<ResearchProjectDef>();

        public ResearchProjectDef MissingResearch()
        {
            if (DebugSettings.godMode || requiredResearch == null || requiredResearch.Count == 0) return null;
            for (int i = 0; i < requiredResearch.Count; i++)
                if (requiredResearch[i] != null && !requiredResearch[i].IsFinished)
                    return requiredResearch[i];
            return null;
        }

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            if (barrelLengthInches > 0f)
            {
                internalStats ??= new ModularWeaponInternalStats();
                internalStats.barrelLengthInches = barrelLengthInches;
            }
        }

        public GraphPartLink PositionLink
        {
            get
            {
                for (int i = 0; i < parents.Count; i++)
                    if (parents[i].positions) return parents[i];
                return null;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (slot.NullOrEmpty()) yield return "slot is empty";
            if (layers.Count == 0 && magazineStack == null) yield return "no image layers";
            foreach (GraphPartLayer layer in layers)
            {
                if (layer.texPath.NullOrEmpty() || layer.offset == null || layer.size == null)
                    yield return "layer needs texPath, offset and size";
                if (((layer.motion == GraphPartMotion.Trigger && layer.travel == 0f) || layer.motion == GraphPartMotion.Hammer || layer.motion == GraphPartMotion.SlingSwivel
                     || layer.motion == GraphPartMotion.BoltHandle || layer.motion == GraphPartMotion.Lever || layer.motion == GraphPartMotion.GripSafety
                     || layer.motion == GraphPartMotion.TiltingBarrel || layer.motion == GraphPartMotion.FoldingSight || layer.motion == GraphPartMotion.BipodLeg) && layer.pivot == null)
                    yield return layer.texPath + ": " + layer.motion + " layer needs a pivot";
                if ((layer.motion == GraphPartMotion.BoltHandle || layer.motion == GraphPartMotion.Lever || layer.motion == GraphPartMotion.GripSafety
                     || layer.motion == GraphPartMotion.TiltingBarrel || layer.motion == GraphPartMotion.FoldingSight || layer.motion == GraphPartMotion.BipodLeg) && layer.swing == 0f)
                    yield return layer.texPath + ": " + layer.motion + " layer needs a swing";
                if (layer.motion == GraphPartMotion.LauncherBarrel && launcherTravel <= 0f)
                    yield return layer.texPath + ": a launcher barrel layer needs launcherTravel";
            }
            foreach (GraphPartLayer layer in liftedLayers)
            {
                if (layer.texPath.NullOrEmpty() || layer.offset == null || layer.size == null)
                    yield return "lifted layer needs texPath, offset and size";
                if (layer.motion != GraphPartMotion.BoltCarrier)
                    yield return layer.texPath + ": a lifted bolt layer moves with the carrier (motion BoltCarrier)";
            }
            int positioning = 0;
            foreach (GraphPartLink link in parents)
            {
                if (link.type.NullOrEmpty()) yield return "parent link without type";
                if (link.RailMount && !link.positions) yield return "parent link " + link.type + " has screws but does not position the part";
                if (link.clamp != null && link.clamp.min > link.clamp.max) yield return "parent link " + link.type + " has a clamp running backwards";
                if (link.body != null && link.body.min > link.body.max) yield return "parent link " + link.type + " has a body running backwards";
                if (!link.RailMount && link.clamp != null) yield return "parent link " + link.type + " has a clamp but no screws";
                if (link.body != null && !link.positions) yield return "parent link " + link.type + " has a body but does not position the part";
                if (!link.RailMount && link.otherRails.Count > 0) yield return "parent link " + link.type + " lists other rails but has no screws";
                if (railVariantOf != null && link.positions && !link.RailMount) yield return "a rail version must clamp onto its rail";
                if (link.fixedStep && !link.RailMount) yield return "parent link " + link.type + " is fixed on a rail but has no screws";
                if (!link.positions) continue;
                positioning++;
                if (link.anchor == null) yield return "positioning link " + link.type + " needs an anchor";
            }
            if (positioning > 1) yield return "only one parent link can position the part";
            if (railVariantOf != null)
            {
                if (railVariantOf.railVariantOf != null) yield return "railVariantOf " + railVariantOf.defName + " is itself a version of another part";
                if (railVariantOf.family != family) yield return "railVariantOf " + railVariantOf.defName + " is in another family";
                if (!railVariantOf.RailMounted) yield return "railVariantOf " + railVariantOf.defName + " is not rail-mounted";
            }
            if (gripKind != GraphGripKind.None && gripKind != GraphGripKind.Bipod && gripPoint == null) yield return gripKind + " grip needs a gripPoint";
            if (supportHand != null && supportHand.min >= supportHand.max) yield return "supportHand must run rear to front";
            if (supportHand != null && supportHandHeight == null) yield return "supportHand needs supportHandHeight (top~underside)";
            if (parents.Count > 0 && positioning == 0) yield return "a mounted part needs one positioning link";
            foreach (GraphSocket socket in sockets)
            {
                if (socket.type.NullOrEmpty() || socket.point == null) yield return "socket needs type and point";
                if (socket.stepPixels < 0f) yield return "socket " + socket.type + " has negative stepPixels";
                if (socket.minStep > socket.maxStep) yield return "socket " + socket.type + " has minStep > maxStep";
            }
            foreach (GraphPartConflict conflict in conflicts)
            {
                if (conflict.part == null) yield return "conflict entry has null part";
                else if (conflict.part == this) yield return "part cannot conflict with itself";
            }
        }
    }

    /// <summary>
    /// One part pushed aside while another is inspected, together with the parts it positions.
    /// By default it slides along <see cref="direction"/> until it clears the parts in
    /// <see cref="clearOf"/> (the inspected slot by default), so the distance follows whichever
    /// stock or suppressor is fitted. Moves run in order and clear the parts where earlier moves
    /// of the same pose left them.
    /// </summary>
    public sealed class GraphInspectMove
    {
        public string slot;
        /// <summary>Unit direction on the canvas; only its sign along each axis is used.</summary>
        public GraphPoint direction;
        public List<string> clearOf = new List<string>();
        /// <summary>Space left between the moved part and the parts it clears, in canvas pixels.</summary>
        public float gap = 24f;
        /// <summary>When above zero, move this share of the part's own size instead of clearing (a magazine half out of the well).</summary>
        public float fraction;
    }

    /// <summary>A short action played once a pose has settled.</summary>
    public enum GraphInspectDemo
    {
        None,
        /// <summary>The bolt carrier is held part of its travel back while the slot stays selected, and runs forward when it is released.</summary>
        CarrierHold,
        /// <summary>The trigger is pulled, the hammer falls and is cocked again.</summary>
        TriggerPull,
    }

    /// <summary>
    /// How the modding window shows one slot's part: parts covering it slide away
    /// (<see cref="moves"/>) or turn see-through (<see cref="fades"/>).
    /// </summary>
    public sealed class GraphInspectPose
    {
        public string slot;
        public List<GraphInspectMove> moves = new List<GraphInspectMove>();
        public List<string> fades = new List<string>();
        /// <summary>Opacity the faded parts settle at.</summary>
        public float fadeAlpha = 0.18f;
        /// <summary>Stay in the pose while the rifle fires or is charged; otherwise the rifle reassembles first.</summary>
        public bool keepWhileFiring;
        public GraphInspectDemo demo;
        /// <summary>Share of the carrier travel used by <see cref="GraphInspectDemo.CarrierHold"/>.</summary>
        public float demoTravel = 0.5f;
    }

    /// <summary>
    /// One area of the rifle in the modding window's parts tree (lower, upper, barrel...). The
    /// label is the Keyed string <c>HDG_SlotGroup_</c> + <see cref="key"/>; slots are listed
    /// in the order the tree shows them. The ammunition row is the slot <c>ammunition</c>.
    /// </summary>
    public sealed class GraphSlotGroup
    {
        public string key;
        public List<string> slots = new List<string>();
    }

    /// <summary>
    /// Stripper-clip configuration (e.g. M1903): the steel clip stays fixed in the receiver bridge while individual
    /// rounds (drawn from <see cref="GraphWeaponFrameDef.loadRounds"/>, PMAG-style) slide downward into the magazine
    /// driven by <c>pose clipPush</c> and <c>pose topRoundTilt</c>.
    /// </summary>
    public sealed class GraphStripperClip
    {
        public string clipTexPath;
        public GraphPoint clipSize;
        public GraphRect clipSourceRect;
        /// <summary>Clockwise degrees to orient the steel clip vertically at rest (90 for horizontal clip art).</summary>
        public float clipRotation = 90f;
        public int capacity = 5;
        /// <summary>Vertical spacing between stacked rounds on the clip, in canvas pixels.</summary>
        public float pitch = 29.1f;
        /// <summary>X offset of the steel clip bar from the rounds' centre (negative = rear rim side).</summary>
        public float clipRearOffset = -92f;
        /// <summary>Draw order of the rounds (behind near receiver wall so they disappear inside the magazine).</summary>
        public float roundLayer = 3.2f;
        /// <summary>Draw order of the steel clip bar.</summary>
        public float clipLayer = 3.6f;
    }

    /// <summary>Direction and arc of ejected spent casings for a weapon frame.</summary>
    public enum GraphEjectionStyle
    {
        /// <summary>Standard self-loading rightward throw (AR-15, M14, BAR, M1897).</summary>
        SideRight,
        /// <summary>Left-side ejection port (M1903 Pedersen Mk I).</summary>
        SideLeft,
        /// <summary>Open-top receiver upward ejection (M1895, Henry, M1887, M1873 Trapdoor).</summary>
        TopUp,
        /// <summary>High-arc forward-right 1-2 o'clock ejection (M1 Garand, M1/M2 Carbine).</summary>
        TopForwardRight,
        /// <summary>Hand-worked bolt-action moderate rightward toss (M1903, M1903A4, Krag).</summary>
        ManualRight,
    }

    /// <summary>An experimental rifle: its default parts and cycling data.</summary>
    public class GraphWeaponFrameDef : Def
    {
        public ThingDef weapon;
        public string family;
        public List<GraphWeaponPartDef> defaultParts = new List<GraphWeaponPartDef>();
        public float roundsPerMinute = 750f;
        /// <summary>
        /// Handling, recoil and precision points of the rifle itself, shared by its parts
        /// (<see cref="ModularWeaponInternalStats"/>). The stats of the weapon def are those of the
        /// factory parts; other parts change them by the difference.
        /// </summary>
        public ModularWeaponInternalStats internalStats;
        /// <summary>Shots in one burst of an automatic trigger group.</summary>
        public int automaticBurstShots = 6;
        /// <summary>
        /// False for animation-only guns: legacy guns brought over as one body part (plus the magazine) for their
        /// animation, with nothing to swap. They cannot be taken to the weapon bench.
        /// </summary>
        public bool moddable = true;
        /// <summary>Distance the bolt carrier travels on the canvas, in pixels.</summary>
        public float carrierTravel = 190f;
        /// <summary>Chance that one cycle completes with factory parts at the factory gas setting.</summary>
        public float baseReliability = 0.998f;
        public string casingTexPath;
        /// <summary>Clockwise degrees to rotate the casing texture at rest (90 for vertical shell art).</summary>
        public float casingRotation;
        /// <summary>Optional draw size of the casing on the source canvas (overrides texture pixel dimensions when set).</summary>
        public GraphPoint casingSize;
        /// <summary>Optional pixel sub-rectangle inside <see cref="casingTexPath"/> to tightly crop padded shell art.</summary>
        public GraphRect casingSourceRect;
        /// <summary>Casing image when a big-bore conversion (.458 SOCOM) is installed.</summary>
        public string bigBoreCasingTexPath;
        /// <summary>When true, firing the last round locks the bolt open and pops the empty en-bloc clip upward with a metallic ping (M1 Garand).</summary>
        public bool ejectsClipOnEmpty;
        /// <summary>Texture of the empty en-bloc clip ejected on the last round.</summary>
        public string emptyClipTexPath;
        /// <summary>Canvas pixel size (width, height) of the ejected empty en-bloc clip.</summary>
        public GraphPoint emptyClipSize;
        /// <summary>Draw layer of a fired case while still inside the receiver (between bolt and near receiver wall). Defaults to 10.5.</summary>
        public float chamberLayer = 10.5f;
        /// <summary>Ejection direction/arc style for spent casings.</summary>
        public GraphEjectionStyle ejectionStyle = GraphEjectionStyle.SideRight;
        /// <summary>When true (revolvers), fired cases stay in the cylinder and are ejected only by reload <c>Eject</c> events.</summary>
        public bool ejectOnReloadOnly;
        /// <summary>The factory cartridge; a conversion part can replace it.</summary>
        public GraphCartridge cartridge = new GraphCartridge();
        /// <summary>How the modding window shows each slot's part when it is selected.</summary>
        public List<GraphInspectPose> inspectPoses = new List<GraphInspectPose>();
        /// <summary>Cartridges the rifle can load, and the one it leaves the factory with.</summary>
        public List<GraphAmmoOption> ammunition = new List<GraphAmmoOption>();
        public ThingDef defaultAmmo;
        /// <summary>
        /// Round pictures of a gun without an <see cref="ammunition"/> list, one per projectile it fires: drawn in the hand by reload
        /// clips (<c>hand:round</c>) and in the magazine (<see cref="GraphMagazineStack"/>).
        /// </summary>
        public List<GraphLoadRound> loadRounds = new List<GraphLoadRound>();
        /// <summary>Draw order of the loose round among the gun's layers.</summary>
        public float loadRoundLayer = 100f;
        /// <summary>Optional stripper-clip setup: fixed steel clip + individually stacked rounds sliding down via <c>pose clipPush</c>.</summary>
        public GraphStripperClip stripperClip;

        /// <summary>The loose round or clip picture for <paramref name="projectile"/> (and optional count: 1..5 remaining, -1 empty clip), else the first one, else null.</summary>
        public GraphLoadRound LoadRound(ThingDef projectile, int count = 0)
        {
            if (count != 0)
            {
                foreach (GraphLoadRound round in loadRounds)
                    if (round.projectile == projectile && round.count == count) return round;
                foreach (GraphLoadRound round in loadRounds)
                    if (round.count == count) return round;
            }
            foreach (GraphLoadRound round in loadRounds)
                if (round.projectile == projectile && round.count == 0) return round;
            foreach (GraphLoadRound round in loadRounds)
                if (round.projectile == projectile) return round;
            return loadRounds.Count > 0 ? loadRounds[0] : null;
        }
        /// <summary>Slots turned see-through while ammunition is changed by hand, to show the chamber and magazine well.</summary>
        public List<string> ammoCutaway = new List<string>();
        /// <summary>How the modding window groups and orders the slots in its parts tree.</summary>
        public List<GraphSlotGroup> slotGroups = new List<GraphSlotGroup>();

        /// <summary>Picture of the round that fires <paramref name="projectile"/>, null when the frame has none for it.</summary>
        public string RoundTexPath(ThingDef projectile)
        {
            if (projectile == null) return null;
            foreach (GraphAmmoOption option in ammunition)
                if (GraphAmmo.ProjectileOf(option.ammo) == projectile) return option.roundTexPath;
            foreach (GraphLoadRound round in loadRounds)
                if (round.projectile == projectile && round.count == 0) return round.texPath;
            return null;
        }

        public GraphAmmoOption AmmoOption(ThingDef ammo)
        {
            foreach (GraphAmmoOption option in ammunition)
                if (option.ammo == ammo) return option;
            return null;
        }

        [Unsaved] private static Dictionary<ThingDef, GraphWeaponFrameDef> byWeapon;

        public static GraphWeaponFrameDef For(ThingDef weapon)
        {
            if (weapon == null) return null;
            if (byWeapon == null)
            {
                byWeapon = new Dictionary<ThingDef, GraphWeaponFrameDef>();
                foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading)
                    if (frame.weapon != null) byWeapon[frame.weapon] = frame;
            }
            GraphWeaponFrameDef result;
            return byWeapon.TryGetValue(weapon, out result) ? result : null;
        }

        [Unsaved] private List<GraphWeaponPartDef> availableParts;

        /// <summary>The family's own parts, and shared parts of other families that some part here has the sockets for.</summary>
        public IReadOnlyList<GraphWeaponPartDef> AvailableParts => availableParts ??= FindAvailableParts();

        private List<GraphWeaponPartDef> FindAvailableParts()
        {
            List<GraphWeaponPartDef> all = DefDatabase<GraphWeaponPartDef>.AllDefsListForReading;
            var found = new HashSet<GraphWeaponPartDef>(all.Where(part => part.family == family));
            // A shared part may hang on another shared part, so look again until nothing new fits.
            bool added;
            do
            {
                var sockets = new HashSet<string>(found.SelectMany(part => part.sockets).Select(socket => socket.type));
                added = false;
                foreach (GraphWeaponPartDef part in all)
                    if (part.shared && !found.Contains(part) && part.parents.All(link => sockets.Any(type => link.Accepts(type, out _))))
                        added |= found.Add(part);
            }
            while (added);
            return all.Where(found.Contains).ToList();
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (weapon == null) yield return "weapon is null";
            if (defaultParts.Count == 0) yield return "no default parts";
            if (roundsPerMinute <= 0f) yield return "roundsPerMinute must be positive";
            foreach (GraphWeaponPartDef part in defaultParts)
                if (!part.FitsFamily(family)) yield return part.defName + " is not in family " + family;
            if (internalStats == null) yield return "internalStats is null";
            if (automaticBurstShots < 1) yield return "automaticBurstShots must be positive";
            if (ammunition.Count > 0 && AmmoOption(defaultAmmo) == null) yield return "defaultAmmo is not in the ammunition list";
            foreach (GraphAmmoOption option in ammunition)
                if (option.ammo == null || option.roundTexPath.NullOrEmpty() || GraphAmmo.ProjectileOf(option.ammo) == null)
                    yield return "ammunition entry needs an ammo def with a projectile override and a roundTexPath";
            foreach (GraphSlotGroup group in slotGroups)
                if (group.key.NullOrEmpty() || group.slots.Count == 0) yield return "slot group needs a key and slots";
            foreach (GraphInspectPose pose in inspectPoses)
            {
                if (pose.slot.NullOrEmpty()) yield return "inspect pose without slot";
                foreach (GraphInspectMove move in pose.moves)
                    if (move.slot.NullOrEmpty() || move.direction == null) yield return "inspect move for " + pose.slot + " needs slot and direction";
            }
        }
    }
}
