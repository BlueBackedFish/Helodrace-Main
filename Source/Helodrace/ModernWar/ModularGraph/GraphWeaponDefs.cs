using System.Collections.Generic;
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

    /// <summary>The picture of one grenade type of a launcher part.</summary>
    public sealed class GraphLauncherRound
    {
        public ThingDef ammo;
        public string texPath;
        public GraphPoint size;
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
        /// <summary>Fixed turn of the image around its centre, degrees clockwise on screen (rounds in a curved magazine).</summary>
        public float rotation;
        /// <summary>Brightness the image is drawn at (1 as painted; the far column of a magazine's rounds is darker).</summary>
        public float shade = 1f;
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
        /// <summary>Minimum step offset relative to <see cref="point"/> (negative = rearward/left).</summary>
        public int minStep;
        /// <summary>Maximum step offset relative to <see cref="point"/> (positive = forward/right).</summary>
        public int maxStep;
        /// <summary>Shared rail track id. Parts on sockets sharing a track cannot overlap in occupied track steps.</summary>
        public string railTrack;
        /// <summary>Track coordinate of <see cref="point"/> on <see cref="railTrack"/>.</summary>
        public int trackOriginStep;
        /// <summary>True for notched stock tubes (shown as discrete stock positions rather than rail notches).</summary>
        public bool isStockTube;

        public bool Adjustable => stepPixels > 0f && maxStep > minStep;
        public int TrackMin => trackOriginStep + minStep;
        public int TrackMax => trackOriginStep + maxStep;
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
        /// <summary>Start of the part's occupied rail footprint in steps relative to <see cref="anchor"/> (inclusive).</summary>
        public int railSpanMin;
        /// <summary>End of the part's occupied rail footprint in steps relative to <see cref="anchor"/> (inclusive).</summary>
        public int railSpanMax;
        /// <summary>Preferred discrete step when the part is freshly installed (0 = authored position).</summary>
        public int defaultStep;

        public bool Accepts(string socketType, out bool loose)
        {
            loose = false;
            if (socketType == type) return true;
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
    }

    public class GraphWeaponPartDef : Def
    {
        public string family;
        public string slot;
        public List<GraphPartLayer> layers = new List<GraphPartLayer>();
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
        /// <summary>Gas blocks: the gas passed to the tube can be set; without one the rifle runs at the factory setting.</summary>
        public bool adjustableGas;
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
            if (layers.Count == 0) yield return "no image layers";
            foreach (GraphPartLayer layer in layers)
            {
                if (layer.texPath.NullOrEmpty() || layer.offset == null || layer.size == null)
                    yield return "layer needs texPath, offset and size";
                if ((layer.motion == GraphPartMotion.Trigger || layer.motion == GraphPartMotion.Hammer) && layer.pivot == null)
                    yield return layer.texPath + ": " + layer.motion + " layer needs a pivot";
                if (layer.motion == GraphPartMotion.LauncherBarrel && launcherTravel <= 0f)
                    yield return layer.texPath + ": a launcher barrel layer needs launcherTravel";
            }
            int positioning = 0;
            foreach (GraphPartLink link in parents)
            {
                if (link.type.NullOrEmpty()) yield return "parent link without type";
                if (link.railSpanMin > link.railSpanMax) yield return "parent link " + link.type + " has railSpanMin > railSpanMax";
                if (!link.positions) continue;
                positioning++;
                if (link.anchor == null) yield return "positioning link " + link.type + " needs an anchor";
            }
            if (positioning > 1) yield return "only one parent link can position the part";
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
        /// <summary>Distance the bolt carrier travels on the canvas, in pixels.</summary>
        public float carrierTravel = 190f;
        /// <summary>Chance that one cycle completes with factory parts at the factory gas setting.</summary>
        public float baseReliability = 0.998f;
        public string casingTexPath;
        /// <summary>Casing image when a big-bore conversion (.458 SOCOM) is installed.</summary>
        public string bigBoreCasingTexPath;
        /// <summary>The factory cartridge; a conversion part can replace it.</summary>
        public GraphCartridge cartridge = new GraphCartridge();
        /// <summary>How the modding window shows each slot's part when it is selected.</summary>
        public List<GraphInspectPose> inspectPoses = new List<GraphInspectPose>();
        /// <summary>Cartridges the rifle can load, and the one it leaves the factory with.</summary>
        public List<GraphAmmoOption> ammunition = new List<GraphAmmoOption>();
        public ThingDef defaultAmmo;
        /// <summary>Slots turned see-through while ammunition is changed by hand, to show the chamber and magazine well.</summary>
        public List<string> ammoCutaway = new List<string>();
        /// <summary>How the modding window groups and orders the slots in its parts tree.</summary>
        public List<GraphSlotGroup> slotGroups = new List<GraphSlotGroup>();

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

        public IEnumerable<GraphWeaponPartDef> AvailableParts
        {
            get
            {
                foreach (GraphWeaponPartDef part in DefDatabase<GraphWeaponPartDef>.AllDefsListForReading)
                    if (part.family == family) yield return part;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (weapon == null) yield return "weapon is null";
            if (defaultParts.Count == 0) yield return "no default parts";
            if (roundsPerMinute <= 0f) yield return "roundsPerMinute must be positive";
            foreach (GraphWeaponPartDef part in defaultParts)
                if (part.family != family) yield return part.defName + " is not in family " + family;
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
