using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    public enum GraphAnimKind
    {
        /// <summary>Plays while the weapon is reloaded; stretched to the reload's length.</summary>
        Reload,
        /// <summary>Clears a stoppage (tap-rack, double feed); chosen by <see cref="GraphWeaponAnimDef.stoppage"/>.</summary>
        ClearStoppage,
        /// <summary>Plays while an underbarrel grenade launcher (M203) is reloaded; stretched to the reload's length.</summary>
        LauncherReload,
        /// <summary>Played now and then while the holder stands drafted and is not aiming.</summary>
        Idle,
        /// <summary>Plays once when the holder is drafted (e.g. cocking an open-bolt submachine gun).</summary>
        Draft,
        /// <summary>
        /// Works a manual action (bolt, lever, pump) by hand after each shot of a gun that does not load itself;
        /// stretched to the time between its shots. Its <c>Eject</c> event throws out the fired case.
        /// </summary>
        Cycle,
        /// <summary>
        /// Clears a shotgun's chamber and puts one shell into it by hand; stretched to the load's length. The action is
        /// back and the chambered round out by 0.3 of the clip (<see cref="CompPersonalMagazine.StartSecondaryLoad"/>).
        /// </summary>
        ChamberLoad,
    }

    /// <summary>Which reload a reload clip is for.</summary>
    public enum GraphAnimVariant
    {
        Any,
        /// <summary>A round is still chambered: the bolt stays forward.</summary>
        Tactical,
        /// <summary>The magazine ran dry: the bolt must be released or charged.</summary>
        Empty,
    }

    /// <summary>Shape of the segment from a key to the next key.</summary>
    public enum GraphAnimEase
    {
        Linear,
        EaseIn,
        EaseOut,
        EaseInOut,
        /// <summary>Holds the key's value until the next key.</summary>
        Step,
    }

    /// <summary>One key, written in XML as <c>time value [ease]</c>.</summary>
    public sealed class GraphAnimKey
    {
        public float t, v;
        public GraphAnimEase ease;

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            string[] parts = xmlRoot.InnerText.Trim().Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out t)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                || parts.Length > 2 && !Enum.TryParse(parts[2], true, out ease))
                Log.Error("[Helodrace] Animation key must be 'time value [ease]': " + xmlRoot.OuterXml);
        }
    }

    /// <summary>
    /// The keys of one channel of one target. Targets: <c>weapon</c> (the whole rifle), <c>pose</c> (moving parts),
    /// <c>slot:&lt;slot&gt;</c> (an installed part and the parts it positions), <c>spare:&lt;slot&gt;</c> (a second copy of
    /// the installed part, e.g. the fresh magazine while the old one is still in the hand, drawn full and only while
    /// its <c>visible</c> channel is on), <c>hand:left</c>/<c>hand:right</c> and <c>hand:round</c> (a loose round of the
    /// loaded kind, <see cref="GraphWeaponFrameDef.loadRounds"/>, drawn only while its <c>visible</c> channel is on; x and y
    /// are its centre on the canvas and rot 0 lies it tip forward).
    /// </summary>
    public sealed class GraphAnimTrack
    {
        public string target;
        /// <summary>
        /// <c>x</c>, <c>y</c> (canvas pixels, y down), <c>rot</c> (degrees clockwise on screen) and <c>visible</c> (0/1)
        /// for weapon, slot and hand targets; <c>carrier</c>, <c>handle</c> (0..1 of the carrier travel),
        /// <c>trigger</c> (degrees), <c>hammer</c> (0 cocked .. 38 fallen), <c>lift</c> (bolt handle) and <c>lever</c>
        /// (0..1 of the layer's swing) for <c>pose</c>.
        /// </summary>
        public string channel;
        /// <summary>Rotation centre on the source canvas; defaults to the middle of the part (or of the rifle).</summary>
        public GraphPoint pivot;
        public List<GraphAnimKey> keys = new List<GraphAnimKey>();

        public float Sample(float time)
        {
            if (keys.Count == 0) return 0f;
            if (time <= keys[0].t) return keys[0].v;
            for (int i = 0; i < keys.Count - 1; i++)
            {
                GraphAnimKey a = keys[i], b = keys[i + 1];
                if (time >= b.t) continue;
                float span = b.t - a.t;
                if (span <= 0f || a.ease == GraphAnimEase.Step) return a.v;
                float x = Math.Clamp((time - a.t) / span, 0f, 1f);
                return a.v + (b.v - a.v) * Shape(a.ease, x);
            }
            return keys[keys.Count - 1].v;
        }

        private static float Shape(GraphAnimEase ease, float x)
        {
            switch (ease)
            {
                case GraphAnimEase.EaseIn: return x * x;
                case GraphAnimEase.EaseOut: return 1f - (1f - x) * (1f - x);
                case GraphAnimEase.EaseInOut: return x * x * (3f - 2f * x);
                default: return x;
            }
        }
    }

    /// <summary>
    /// Something that happens at a moment of a clip. <c>Sound</c> plays the SoundDef named in <see cref="value"/>;
    /// <c>MagIn</c> shows the inserted magazine full; <c>BoltRelease</c> lets the carrier off the bolt catch
    /// (<see cref="GraphWeaponBoltHold"/>). All of them, and the rest (<c>MagOut</c>, <c>MagDrop</c> for a magazine let
    /// fall, <c>Refill</c>, <c>StoppageClear</c>, <c>EjectCasing</c>, <c>RoundChambered</c>), are passed to
    /// <see cref="GraphWeaponAnimPlayer.EventFired"/>.
    /// </summary>
    public sealed class GraphAnimEvent
    {
        public float t;
        public string name;
        public string value;
    }

    /// <summary>
    /// A keyframed clip for graph-assembled rifles: reloads, stoppage clearing and idle fidgets.
    /// Written by Tools/GraphAnimEditor; see Docs/ModularWeapon_GraphAnimEditor.md.
    /// </summary>
    public class GraphWeaponAnimDef : Def
    {
        /// <summary>Frames of this family use the clip (AR15).</summary>
        public string family;
        /// <summary>Frame defNames that use the clip; when set, only these.</summary>
        public List<string> frames = new List<string>();
        /// <summary>Part defNames that must all be installed on the rifle for the clip to fit (e.g. an angled-magwell lower);
        /// "slot:x" asks for any part in slot x, "socket:x" for any part with a socket of type x.</summary>
        public List<string> requiredParts = new List<string>();
        public GraphAnimKind kind;
        public GraphAnimVariant variant;
        /// <summary>ClearStoppage clips: the stoppage this clip clears (None = any).</summary>
        public GraphStoppage stoppage;
        /// <summary>Seconds at normal speed.</summary>
        public float length = 1f;
        public bool loop;
        /// <summary>When true, each round of a one-at-a-time personal reload plays the clip's loop segment once, synced to the per-round gauge.</summary>
        public bool perRound;
        /// <summary>Start time (in clip units) of the per-round insertion loop (after bolt/lever opening).</summary>
        public float loopStart;
        /// <summary>End time (in clip units) of the per-round insertion loop (before bolt/lever closing; 0 means length).</summary>
        public float loopEnd;
        /// <summary>Chance weight among the clips that fit: idles, or reloads of the same variant.</summary>
        public float weight = 1f;
        /// <summary>Picture drawn for each visible hand; hands are not drawn without one.</summary>
        public string handTexPath;
        public GraphPoint handSize;
        /// <summary>Draw order of the hands.</summary>
        public float handLayer = 30f;
        /// <summary>Draw order of the loose round, when not the frame's (a shell put in through the port on the near side).</summary>
        public float? roundLayer;
        public List<GraphAnimTrack> tracks = new List<GraphAnimTrack>();
        public List<GraphAnimEvent> events = new List<GraphAnimEvent>();

        /// <summary>Whether the clip moves the left (support) or right (firing) hand.</summary>
        public bool MovesHand(bool right)
        {
            string target = right ? "hand:right" : "hand:left";
            foreach (GraphAnimTrack track in tracks)
                if (track.target == target) return true;
            return false;
        }

        public bool Fits(GraphWeaponFrameDef frame) => Fits(frame, null);

        public bool Fits(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly)
        {
            if (frame == null) return false;
            bool frameFits = frames.Count > 0
                ? frames.Contains(frame.defName)
                : family.NullOrEmpty() || family == frame.family;
            if (!frameFits) return false;
            if (requiredParts.Count == 0) return true;
            if (assembly == null) return false;
            foreach (string required in requiredParts)
            {
                bool bySlot = required.StartsWith("slot:");
                bool bySocket = required.StartsWith("socket:");
                string slotName = bySlot || bySocket ? required.Substring(required.IndexOf(':') + 1) : null;
                bool found = false;
                foreach (GraphPartNode node in assembly.Supported)
                {
                    if (bySocket ? node.def.sockets.Exists(s => s.type == slotName) : bySlot ? node.def.slot == slotName : node.def.defName == required)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
            return true;
        }

        public override void PostLoad()
        {
            base.PostLoad();
            foreach (GraphAnimTrack track in tracks) track.keys.Sort((a, b) => a.t.CompareTo(b.t));
            events.Sort((a, b) => a.t.CompareTo(b.t));
        }

        private static readonly HashSet<string> PartChannels = new HashSet<string> { "x", "y", "rot", "visible" };
        private static readonly HashSet<string> PoseChannels = new HashSet<string> { "carrier", "handle", "trigger", "hammer", "launcher", "lift", "lever" };

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (length <= 0f) yield return "length must be positive";
            foreach (GraphAnimTrack track in tracks)
            {
                if (track.target.NullOrEmpty() || track.channel.NullOrEmpty())
                {
                    yield return "track needs target and channel";
                    continue;
                }
                bool pose = track.target == "pose";
                bool part = track.target == "weapon" || track.target.StartsWith("slot:") || track.target.StartsWith("spare:")
                    || track.target == "hand:left" || track.target == "hand:right" || track.target == "hand:round"
                    || track.target == "launcher:round";
                if (!pose && !part) yield return "unknown track target " + track.target;
                else if (pose && !PoseChannels.Contains(track.channel) || part && !PartChannels.Contains(track.channel))
                    yield return track.target + ": unknown channel " + track.channel;
                if (track.keys.Count == 0) yield return track.target + "/" + track.channel + ": no keys";
            }
            foreach (GraphAnimEvent e in events)
                if (e.name.NullOrEmpty()) yield return "event without name";
        }
    }

    /// <summary>Where the moving parts and hands are at one moment of a clip.</summary>
    public sealed class GraphAnimSample
    {
        public struct Move
        {
            public Vector2 offset;
            public float rot;
            public Vector2? pivot;
            public bool hidden;
        }

        public struct Hand
        {
            public bool visible;
            public Vector2 position;
            public float rot;
        }

        public readonly Dictionary<string, Move> slots = new Dictionary<string, Move>();
        /// <summary>Second copies of installed parts (<c>spare:</c> tracks), relative to the part's assembled place.</summary>
        public readonly Dictionary<string, Move> spares = new Dictionary<string, Move>();
        public Move weapon;
        public Move launcherRound;
        public bool hasLauncherRound;
        public float? carrier, handle, trigger, hammer, launcher, lift, lever, clipPush, topRoundTilt;
        public Hand left, right;
        /// <summary>The loose round of a <c>hand:round</c> track (canvas centre, before the weapon's move).</summary>
        public Hand round;
        public GraphWeaponAnimDef def;
        /// <summary>The fresh magazine is in: draw it full.</summary>
        public bool magazineFull;
        /// <summary>After partial stripper-clip top-off (ClipRemaining event): draw the remaining live rounds left on the clip being recovered.</summary>
        public bool roundRemaining;
        /// <summary>After full 5-round stripper-clip insertion (ClipEmpty event): draw the empty steel clip being pulled out of the bridge.</summary>
        public bool roundEmpty;

        public void Clear()
        {
            slots.Clear();
            spares.Clear();
            weapon = default;
            launcherRound = default;
            hasLauncherRound = false;
            carrier = handle = trigger = hammer = launcher = lift = lever = clipPush = topRoundTilt = null;
            left = right = round = default;
            def = null;
            magazineFull = false;
            roundRemaining = false;
            roundEmpty = false;
        }

        /// <summary>True when some part leaves its assembled place (the generated outline no longer fits).</summary>
        public bool MovesParts
        {
            get
            {
                foreach (Move move in slots.Values)
                    if (move.hidden || move.offset != Vector2.Zero || move.rot != 0f) return true;
                foreach (Move move in spares.Values)
                    if (!move.hidden) return true;
                return handle > 0f || launcher > 0f || lever > 0f || (hasLauncherRound && !launcherRound.hidden);
            }
        }
    }
}
