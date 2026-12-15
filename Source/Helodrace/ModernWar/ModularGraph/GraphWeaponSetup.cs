using System.Collections.Generic;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>How the support hand holds an assembled rifle, and why.</summary>
    public sealed class GraphGripResult
    {
        /// <summary>The everyday grip.</summary>
        public GraphGripStyleDef style;
        /// <summary>The grip while the rifle is set down on a bipod, or null without one.</summary>
        public GraphGripStyleDef stationaryStyle;
        /// <summary>Where the support hand sits for <see cref="style"/>, on the canvas.</summary>
        public Vector2? supportHand;
        /// <summary>Where it sits for <see cref="stationaryStyle"/>.</summary>
        public Vector2? stationaryHand;
        /// <summary>The grip part or handguard the hand is on, if any.</summary>
        public GraphWeaponPartDef heldPart;
        /// <summary>A C-clamp thumb lies on a light or laser switch.</summary>
        public GraphWeaponPartDef thumbSwitch;
        /// <summary>The hand closes on bare Picatinny teeth.</summary>
        public bool bareRail;
        /// <summary>Length of the handguard's hand room, canvas pixels (0 without a handguard).</summary>
        public float handRoom;
    }

    /// <summary>The roles an assembled rifle scores, highest first.</summary>
    public sealed class GraphRoleResult
    {
        public GraphWeaponRoleDef role;
        /// <summary>Roles close enough to the top score for the player to choose; the top role first.</summary>
        public readonly List<GraphWeaponRoleDef> candidates = new List<GraphWeaponRoleDef>();
        public readonly Dictionary<GraphWeaponRoleDef, float> scores = new Dictionary<GraphWeaponRoleDef, float>();
        /// <summary>What each factor of the top role added, largest first.</summary>
        public readonly List<KeyValuePair<GraphRoleFactor, float>> reasons = new List<KeyValuePair<GraphRoleFactor, float>>();

        // What the scores were read from.
        public float barrelInches, capacity;
        public GraphOpticClass optic;
        public GraphTriggerClass trigger;
        public GraphGripStyleDef grip;
        public bool suppressed, bipod;

        public float ScoreOf(GraphWeaponRoleDef def) => def != null && scores.TryGetValue(def, out float value) ? value : 0f;
    }

    /// <summary>
    /// Reads the purpose and the support-hand grip of an assembled graph rifle from where its parts sit.
    /// Lengths are canvas pixels: one Picatinny slot is 24 px, about 0.39 inch.
    /// </summary>
    public static class GraphWeaponSetup
    {
        /// <summary>Hand room a palm needs along the handguard.</summary>
        public const float HandWidth = 240f;
        /// <summary>Palm contact length that must be covered where bare Picatinny would bite.</summary>
        public const float PalmWidth = 120f;
        /// <summary>Hand room needed to reach out into a C-clamp.</summary>
        public const float CClampReach = 360f;
        /// <summary>A vertical grip whose front lies this close to the end of the hand room is used as a stop.</summary>
        public const float ForwardReach = 96f;
        /// <summary>How far ahead of a C-clamp hand the thumb works a switch.</summary>
        public const float ThumbReach = 96f;
        /// <summary>Roles scoring within this share of the top score are offered as choices.</summary>
        public const float ChoiceMargin = 0.15f;

        private const string BottomTrack = "hg_bottom";
        private const string SideTrack = "hg_side";

        private static List<GraphGripStyleDef> styles;
        private static List<GraphWeaponRoleDef> roles;

        private static List<GraphGripStyleDef> Styles
        {
            get
            {
                if (styles != null) return styles;
                styles = new List<GraphGripStyleDef>(DefDatabase<GraphGripStyleDef>.AllDefsListForReading);
                styles.Sort((a, b) => a.order.CompareTo(b.order));
                return styles;
            }
        }

        private static List<GraphWeaponRoleDef> Roles
        {
            get
            {
                if (roles != null) return roles;
                roles = new List<GraphWeaponRoleDef>(DefDatabase<GraphWeaponRoleDef>.AllDefsListForReading);
                roles.Sort((a, b) => a.order.CompareTo(b.order));
                return roles;
            }
        }

        private sealed class Context
        {
            public GraphWeaponAssembly assembly;
            public GraphPartNode handguard, lower, magazine, stock;
            public float roomFrom, roomTo, top, under;
            public bool picatinny, railed;
            public bool rearCovered, frontCovered;
            public readonly List<GraphPartNode> grips = new List<GraphPartNode>();
            /// <summary>A handguard without hand-room data (a family not measured yet).</summary>
            public GraphPartNode unmeasured;

            public float Room => handguard == null ? 0f : roomTo - roomFrom;

            /// <summary>
            /// No hand room on the handguard: too short for a palm, or a short tube whose Picatinny is bare
            /// where the hand would go.
            /// </summary>
            public bool Short => handguard == null ? unmeasured == null
                : Room < HandWidth || picatinny && !rearCovered && !frontCovered && Room < CClampReach;
        }

        public static GraphGripResult EvaluateGrip(GraphWeaponAssembly assembly)
        {
            var result = new GraphGripResult();
            if (assembly == null) return result;
            Context c = Read(assembly);
            result.handRoom = c.Room;
            foreach (GraphGripStyleDef style in Styles)
            {
                if (style.stationary)
                {
                    if (result.stationaryStyle == null && Matches(style.rule, c, out Vector2? hand, out GraphWeaponPartDef held, out _))
                    {
                        result.stationaryStyle = style;
                        result.stationaryHand = hand;
                    }
                    continue;
                }
                if (result.style != null) continue;
                if (!Matches(style.rule, c, out Vector2? point, out GraphWeaponPartDef part, out bool bare)) continue;
                result.style = style;
                result.supportHand = point;
                result.heldPart = part;
                result.bareRail = bare;
                if (style.rule == GraphGripRule.CClamp) result.thumbSwitch = ThumbSwitch(c);
            }
            return result;
        }

        private static Context Read(GraphWeaponAssembly assembly)
        {
            var c = new Context { assembly = assembly };
            foreach (GraphPartNode node in assembly.Supported)
            {
                GraphWeaponPartDef def = node.def;
                if (c.handguard == null && def.supportHand != null) c.handguard = node;
                else if (c.unmeasured == null && def.slot == "handguard" && def.supportHand == null) c.unmeasured = node;
                if (c.lower == null && def.slot == "lower_receiver") c.lower = node;
                if (c.magazine == null && def.slot == "magazine") c.magazine = node;
                if (c.stock == null && def.slot == "stock") c.stock = node;
                if (def.gripKind != GraphGripKind.None) c.grips.Add(node);
            }
            if (c.handguard == null) return c;
            GraphWeaponPartDef hg = c.handguard.def;
            float dx = c.handguard.shift.X, dy = c.handguard.shift.Y;
            c.roomFrom = hg.supportHand.min + dx;
            c.roomTo = hg.supportHand.max + dx;
            c.top = (hg.supportHandHeight?.min ?? 0f) + dy;
            c.under = (hg.supportHandHeight?.max ?? 0f) + dy;
            c.picatinny = hg.handSurface == GraphHandSurface.Picatinny;
            foreach (GraphPartNode node in assembly.Supported)
            {
                if (node != c.handguard && node.def.slot != "handguard_lower") continue;
                foreach (GraphSocket socket in node.def.sockets)
                    if (socket.IsRail) c.railed = true;
            }
            c.rearCovered = !c.picatinny || Covered(c, c.roomFrom, c.roomFrom + PalmWidth, false);
            c.frontCovered = !c.picatinny || Covered(c, c.roomTo - PalmWidth, c.roomTo, true);
            return c;
        }

        private static bool Matches(GraphGripRule rule, Context c, out Vector2? hand, out GraphWeaponPartDef held, out bool bare)
        {
            hand = null;
            held = null;
            bare = false;
            switch (rule)
            {
                case GraphGripRule.Bipod:
                    if (Grip(c, GraphGripKind.Bipod) == null) return false;
                    held = c.stock?.def;
                    hand = Point(c.stock, c.stock?.def.stockSupport);
                    return true;
                case GraphGripRule.Magazine:
                    if (!c.Short || c.lower?.def.magwellGrip != null || c.magazine?.def.magazineGrip == null) return false;
                    held = c.magazine.def;
                    hand = Point(c.magazine, c.magazine.def.magazineGrip);
                    return true;
                case GraphGripRule.Magwell:
                    if (!c.Short) return false;
                    held = c.lower?.def;
                    hand = Point(c.lower, c.lower?.def.magwellGrip);
                    return true;
                case GraphGripRule.ForwardVertical:
                case GraphGripRule.Handstop:
                {
                    GraphPartNode stop = Grip(c, rule == GraphGripRule.Handstop ? GraphGripKind.Handstop : GraphGripKind.Vertical);
                    if (stop == null || c.handguard == null || !Body(stop, out float from, out float to)) return false;
                    if (rule == GraphGripRule.ForwardVertical && to < c.roomTo - ForwardReach) return false;
                    // The palm rests on the handguard just behind the stop.
                    if (from - PalmWidth < c.roomFrom - 0.5f) return false;
                    if (c.picatinny && !Covered(c, from - PalmWidth, from, false)) return false;
                    held = stop.def;
                    hand = new Vector2(from - PalmWidth * 0.5f, rule == GraphGripRule.ForwardVertical ? c.top : c.under);
                    return true;
                }
                case GraphGripRule.Angled:
                case GraphGripRule.Vertical:
                {
                    GraphPartNode grip = Grip(c, rule == GraphGripRule.Angled ? GraphGripKind.Angled : GraphGripKind.Vertical);
                    if (grip == null) return false;
                    held = grip.def;
                    hand = Point(grip, grip.def.gripPoint);
                    return true;
                }
                case GraphGripRule.CClamp:
                    if (c.handguard == null || !c.railed || c.Room < CClampReach || !c.frontCovered) return false;
                    foreach (GraphPartNode grip in c.grips)
                        if (grip.def.gripKind != GraphGripKind.Bipod) return false;
                    held = c.handguard.def;
                    hand = new Vector2(c.roomTo - PalmWidth * 0.5f, c.top);
                    return true;
                case GraphGripRule.Underhand:
                    if (c.handguard == null)
                    {
                        held = c.unmeasured?.def ?? c.lower?.def;
                        hand = c.unmeasured != null ? (Vector2?)null : Point(c.lower, c.lower?.def.magwellGrip);
                        return true;
                    }
                    held = c.handguard.def;
                    bare = !c.rearCovered;
                    hand = new Vector2(c.roomFrom + PalmWidth * 0.5f, c.under);
                    return true;
            }
            return false;
        }

        private static GraphPartNode Grip(Context c, GraphGripKind kind)
        {
            foreach (GraphPartNode grip in c.grips)
                if (grip.def.gripKind == kind) return grip;
            return null;
        }

        /// <summary>A grip's extent along the handguard: its body on the rail, or its grip point.</summary>
        private static bool Body(GraphPartNode node, out float from, out float to)
        {
            if (node.CurrentBodyRange(out from, out to)) return true;
            if (node.def.gripPoint == null) return false;
            from = to = node.def.gripPoint.x + node.shift.X;
            return true;
        }

        private static Vector2? Point(GraphPartNode node, GraphPoint point)
            => node == null || point == null ? (Vector2?)null : point.Value + node.shift;

        /// <summary>
        /// True when every Picatinny slot of the handguard rails between <paramref name="from"/> and
        /// <paramref name="to"/> lies under a rail panel. The underside always counts; the sides count
        /// for a hand wrapped round the front.
        /// </summary>
        private static bool Covered(Context c, float from, float to, bool sides)
        {
            foreach (GraphPartNode node in c.assembly.Supported)
                foreach (GraphSocket socket in node.def.sockets)
                {
                    if (!socket.IsRail || socket.railTrack != BottomTrack && !(sides && socket.railTrack == SideTrack)) continue;
                    float origin = socket.point.x + node.shift.X;
                    for (int t = socket.TrackMin; t <= socket.TrackMax; t++)
                    {
                        float x = origin + (t - socket.trackOriginStep) * socket.stepPixels;
                        if (x < from || x > to) continue;
                        if (!PanelOver(c, socket.railTrack, t)) return false;
                    }
                }
            return true;
        }

        private static bool PanelOver(Context c, string track, int slot)
        {
            foreach (GraphPartNode node in c.assembly.Supported)
                if (node.def.railCover && node.CurrentTrackRange(out string at, out int start, out int end)
                    && at == track && start <= slot && slot <= end)
                    return true;
            return false;
        }

        private static GraphWeaponPartDef ThumbSwitch(Context c)
        {
            float from = c.roomTo - PalmWidth - 24f, to = c.roomTo + ThumbReach;
            foreach (GraphPartNode node in c.assembly.Supported)
            {
                if (node.def.thumbSwitch == null) continue;
                float x = node.def.thumbSwitch.x + node.shift.X;
                if (x >= from && x <= to) return node.def;
            }
            return null;
        }

        // ---- Role ----

        public static GraphRoleResult EvaluateRole(GraphWeaponAssembly assembly, GraphGripResult grip)
        {
            var result = new GraphRoleResult();
            if (assembly == null) return result;
            float barrel = 0f, capacity = 0f;
            bool suppressed = false, bipod = false, magnifier = false;
            GraphOpticClass optic = GraphOpticClass.Iron;
            GraphTriggerClass trigger = GraphTriggerClass.Semi;
            foreach (GraphPartNode node in assembly.Supported)
            {
                GraphWeaponPartDef def = node.def;
                if (def.slot == "barrel") barrel = def.barrelLengthInches;
                else if (def.slot == "magazine") capacity = def.capacity;
                else if (def.slot == "suppressor") suppressed = true;
                else if (def.slot == "trigger_group")
                    trigger = def.burst == 0 ? GraphTriggerClass.Auto : def.burst > 1 ? GraphTriggerClass.Burst : GraphTriggerClass.Semi;
                if (def.gripKind == GraphGripKind.Bipod) bipod = true;
                switch (def.sight?.kind)
                {
                    case ModularSightKind.Scope:
                    case ModularSightKind.LowPowerVariableOptic:
                    case ModularSightKind.FireControl:
                        optic = GraphOpticClass.Magnified;
                        break;
                    case ModularSightKind.Holographic:
                    case ModularSightKind.Reflex:
                        if (optic == GraphOpticClass.Iron) optic = GraphOpticClass.RedDot;
                        break;
                    case ModularSightKind.Magnifier:
                        magnifier = true;
                        break;
                }
            }
            if (magnifier && optic == GraphOpticClass.RedDot && GraphWeaponAssembly.MagnifierBehindSight(assembly.Supported))
                optic = GraphOpticClass.DotMagnifier;
            result.barrelInches = barrel;
            result.capacity = capacity;
            result.optic = optic;
            result.trigger = trigger;
            result.grip = grip?.style;
            result.suppressed = suppressed;
            result.bipod = bipod;

            float best = 0f;
            foreach (GraphWeaponRoleDef role in Roles)
            {
                float score = 0f;
                foreach (GraphRoleFactor factor in role.factors)
                    score += factor.weight * Score(factor, barrel, capacity, optic, trigger, grip?.style, suppressed, bipod);
                result.scores[role] = score;
                if (score > best || result.role == null && score == best && role.fallback)
                {
                    best = score;
                    result.role = role;
                }
            }
            if (best <= 0f)
                foreach (GraphWeaponRoleDef role in Roles)
                    if (role.fallback) result.role = role;
            if (result.role == null) return result;
            result.candidates.Add(result.role);
            if (best > 0f)
                foreach (GraphWeaponRoleDef role in Roles)
                    if (role != result.role && result.scores[role] > 0f && result.scores[role] >= best * (1f - ChoiceMargin))
                        result.candidates.Add(role);
            foreach (GraphRoleFactor factor in result.role.factors)
            {
                float part = factor.weight * Score(factor, barrel, capacity, optic, trigger, grip?.style, suppressed, bipod);
                if (part > 0f) result.reasons.Add(new KeyValuePair<GraphRoleFactor, float>(factor, part));
            }
            result.reasons.Sort((a, b) => b.Value.CompareTo(a.Value));
            return result;
        }

        /// <summary>A reason line for one scored factor, as read from the rifle.</summary>
        public static string Describe(GraphRoleFactor factor, GraphRoleResult result)
        {
            switch (factor.kind)
            {
                case GraphRoleFactorKind.BarrelInches: return "HDG_RoleReason_Barrel".Translate(result.barrelInches.ToString("0.#"));
                case GraphRoleFactorKind.Capacity: return "HDG_RoleReason_Capacity".Translate(result.capacity.ToString("0"));
                case GraphRoleFactorKind.Optic: return ("HDG_RoleReason_Optic_" + result.optic).Translate();
                case GraphRoleFactorKind.Trigger: return ("HDG_RoleReason_Trigger_" + result.trigger).Translate();
                case GraphRoleFactorKind.Grip: return result.grip?.LabelCap ?? "";
                case GraphRoleFactorKind.Suppressed: return "HDG_RoleReason_Suppressed".Translate();
                case GraphRoleFactorKind.Bipod: return "HDG_RoleReason_Bipod".Translate();
            }
            return "";
        }

        private static float Score(GraphRoleFactor factor, float barrel, float capacity, GraphOpticClass optic,
            GraphTriggerClass trigger, GraphGripStyleDef grip, bool suppressed, bool bipod)
        {
            switch (factor.kind)
            {
                case GraphRoleFactorKind.BarrelInches: return barrel > 0f ? factor.Measure(barrel) : 0f;
                case GraphRoleFactorKind.Capacity: return capacity > 0f ? factor.Measure(capacity) : 0f;
                case GraphRoleFactorKind.Optic: return factor.optics.Contains(optic) ? 1f : 0f;
                case GraphRoleFactorKind.Trigger: return factor.triggers.Contains(trigger) ? 1f : 0f;
                case GraphRoleFactorKind.Grip: return grip != null && factor.grips.Contains(grip) ? 1f : 0f;
                case GraphRoleFactorKind.Suppressed: return suppressed ? 1f : 0f;
                case GraphRoleFactorKind.Bipod: return bipod ? 1f : 0f;
            }
            return 0f;
        }
    }
}
