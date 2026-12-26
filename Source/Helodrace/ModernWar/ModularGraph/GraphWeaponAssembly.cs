using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    public sealed class GraphLinkState
    {
        public GraphPartLink link;
        public GraphPartNode provider;
        public GraphSocket socket;
        public bool loose;
        /// <summary>What the part carries on itself, along the canvas x axis as the part was drawn (see <see cref="GraphWeaponAssembly.CarriedBody"/>).</summary>
        public GraphSpan carried;

        public Vector2 SocketPoint => provider.shift + socket.point.Value;

        /// <summary>Steps along the socket the part can take with its clamp still on the rail.</summary>
        public void StepBounds(out int minStep, out int maxStep)
        {
            if (!socket.Adjustable)
            {
                minStep = maxStep = 0;
                return;
            }
            link.Footprint(socket.stepPixels, out int min, out int max);
            minStep = socket.minStep - min;
            maxStep = socket.maxStep - max;
            // A clamp also fixed to another part stays where it was drawn, if the rail reaches it.
            if (link.fixedStep)
            {
                if (link.defaultStep < minStep || link.defaultStep > maxStep) maxStep = minStep - 1;
                else minStep = maxStep = link.defaultStep;
            }
        }

        /// <summary>Rail slots the clamp takes at <paramref name="step"/>, in track coordinates.</summary>
        public bool RailRange(int step, out string track, out int start, out int end)
        {
            if (!socket.IsRail)
            {
                track = null;
                start = end = 0;
                return false;
            }
            link.Footprint(socket.stepPixels, out int min, out int max);
            track = socket.railTrack;
            start = socket.trackOriginStep + step + min;
            end = socket.trackOriginStep + step + max;
            return true;
        }

        /// <summary>The part's body beside the rail at <paramref name="step"/>, along the canvas x axis.</summary>
        public bool BodyRange(int step, out float from, out float to)
        {
            from = to = 0f;
            if (!socket.IsRail || !link.BodyOffsets(carried, out float min, out float max)) return false;
            float at = SocketPoint.X + step * socket.stepPixels;
            from = at + min;
            to = at + max;
            return true;
        }
    }

    public sealed class GraphConflictResult
    {
        public GraphWeaponPartDef a;
        public GraphWeaponPartDef b;
        public GraphWeaponPartDef condition;
        public string reasonKey;

        public GraphWeaponPartDef OtherThan(GraphWeaponPartDef candidate) => a == candidate ? b : a;

        public string DescribeFor(GraphWeaponPartDef candidate)
        {
            if (!reasonKey.NullOrEmpty() && reasonKey.CanTranslate())
                return reasonKey.Translate(candidate.LabelCap, OtherThan(candidate).LabelCap, condition?.LabelCap ?? "").ToString();
            GraphWeaponPartDef other = OtherThan(candidate);
            if (condition != null && condition != candidate && condition != other)
                return "HDG_Conflict_WithCondition".Translate(other.LabelCap, condition.LabelCap).ToString();
            return "HDG_Conflict_Simple".Translate(other.LabelCap).ToString();
        }
    }

    public sealed class GraphPartNode
    {
        public GraphWeaponPartDef def;
        /// <summary>Offset from the part's authored canvas position, set by its positioning parent and discrete step.</summary>
        public Vector2 shift;
        /// <summary>Discrete step offset along an adjustable positioning socket (0 = authored position).</summary>
        public int step;
        public bool supported;
        /// <summary>Which of its link's rails a rail-mounted part sits on (0 = the link's own type, see <see cref="GraphPartLink.otherRails"/>).</summary>
        public int railIndex;
        public readonly List<GraphLinkState> links = new List<GraphLinkState>();
        private static readonly Dictionary<(GraphWeaponPartDef, float, bool), List<GraphPartLayer>> placedLayers
            = new Dictionary<(GraphWeaponPartDef, float, bool), List<GraphPartLayer>>();

        /// <summary>Degrees the part is turned about its anchor by the socket it sits on (see <see cref="GraphSocket.turn"/>).</summary>
        public float Turn { get; private set; }
        /// <summary>The part sits on a slide handle, or on something clamped to one, and runs back and forth with it.</summary>
        public bool RidesCarrier { get; private set; }
        /// <summary>The part's layers as they sit on this rifle: turned with its socket, and moving with the slide handle that carries it.</summary>
        public List<GraphPartLayer> Layers { get; private set; }

        /// <summary>Settles <see cref="Turn"/>, <see cref="RidesCarrier"/> and <see cref="Layers"/> once the part has found its sockets.</summary>
        internal void Settle(GraphLinkState at)
        {
            GraphPartNode provider = at?.provider;
            Turn = at?.socket.turn ?? 0f;
            RidesCarrier = provider != null && (provider.RidesCarrier
                || provider.def.slot == "handguard" && provider.def.layers.TrueForAll(l => l.motion == GraphPartMotion.BoltCarrier));
            if (Turn == 0f && !RidesCarrier)
            {
                Layers = def.layers;
                return;
            }
            // The outlines are kept per layer, so the same placement always gives the same layers.
            if (placedLayers.TryGetValue((def, Turn, RidesCarrier), out List<GraphPartLayer> known))
            {
                Layers = known;
                return;
            }
            Layers = def.layers.ConvertAll(layer =>
            {
                if (Turn != 0f) layer = layer.TurnedAbout(at.link.anchor.Value, Turn);
                return RidesCarrier && layer.motion == GraphPartMotion.None ? layer.WithCarrier() : layer;
            });
            placedLayers[(def, Turn, RidesCarrier)] = Layers;
        }

        /// <summary>A point of the part's drawing, on this rifle's canvas.</summary>
        public Vector2 OnCanvas(GraphPoint point)
            => Turn == 0f ? point.Value + shift : GraphSocket.Turned(point.Value - PositionLink.link.anchor.Value, Turn) + PositionLink.link.anchor.Value + shift;

        /// <summary>Key of the part on the rifle (see <see cref="GraphWeaponPartDef.NodeKey"/>).</summary>
        public string Key => def.NodeKey;

        public GraphLinkState PositionLink
        {
            get
            {
                for (int i = 0; i < links.Count; i++)
                    if (links[i].link.positions) return links[i];
                return null;
            }
        }

        public bool IsAdjustable
        {
            get
            {
                GraphLinkState pos = PositionLink;
                if (pos == null || !pos.socket.Adjustable) return false;
                StepBounds(out int min, out int max);
                return max > min;
            }
        }

        public void StepBounds(out int minStep, out int maxStep)
        {
            GraphLinkState pos = PositionLink;
            if (pos == null)
            {
                minStep = maxStep = 0;
                return;
            }
            pos.StepBounds(out minStep, out maxStep);
        }

        /// <summary>The step the part takes when freshly installed.</summary>
        public int DefaultStep
        {
            get
            {
                GraphLinkState pos = PositionLink;
                if (pos == null || !pos.socket.Adjustable) return 0;
                pos.StepBounds(out int min, out int max);
                return Math.Clamp(pos.link.defaultStep, min, max);
            }
        }

        public bool TrackRange(int candidateStep, out string track, out int start, out int end)
        {
            GraphLinkState pos = PositionLink;
            if (pos == null)
            {
                track = null;
                start = end = 0;
                return false;
            }
            return pos.RailRange(candidateStep, out track, out start, out end);
        }

        public bool CurrentTrackRange(out string track, out int start, out int end)
            => TrackRange(step, out track, out start, out end);

        /// <summary>The part's body beside its rail where it sits now.</summary>
        public bool CurrentBodyRange(out float from, out float to)
        {
            GraphLinkState pos = PositionLink;
            from = to = 0f;
            return pos != null && pos.BodyRange(step, out from, out to);
        }

        public Vector2 Center
        {
            get
            {
                Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
                foreach (GraphPartLayer layer in Layers)
                {
                    min = Vector2.Min(min, layer.offset.Value);
                    max = Vector2.Max(max, layer.offset.Value + layer.size.Value);
                }
                return shift + (min + max) * 0.5f;
            }
        }
    }

    /// <summary>
    /// Resolves a set of installed parts into a part graph. A part is supported once every
    /// parent link has found a free socket on an already supported part, so parts with two
    /// parents wait for both. Parts that never resolve (missing parent, full socket, or a
    /// cycle) stay unsupported.
    /// </summary>
    public sealed class GraphWeaponAssembly
    {
        public readonly List<GraphPartNode> nodes = new List<GraphPartNode>();
        private readonly Dictionary<GraphSocket, int> usage = new Dictionary<GraphSocket, int>();

        public static GraphWeaponAssembly Solve(IEnumerable<GraphWeaponPartDef> parts) => Solve(parts, null);

        public static GraphWeaponAssembly Solve(IEnumerable<GraphWeaponPartDef> parts, IReadOnlyDictionary<string, int> slotSteps)
        {
            var result = new GraphWeaponAssembly();
            foreach (GraphWeaponPartDef part in parts)
                if (part != null)
                {
                    var node = new GraphPartNode { def = part };
                    node.Settle(null);
                    result.nodes.Add(node);
                }
            // Rail parts first wait for the rail they were put on (it may hang from a part solved later),
            // then take any rail they fit with room.
            for (int pass = 0; pass < 2; pass++)
            {
                bool relaxed = pass == 1;
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (GraphPartNode node in result.nodes)
                        if (!node.supported && result.TryResolve(node, slotSteps, relaxed)) changed = true;
                }
            }
            return result;
        }

        public GraphPartNode NodeFor(GraphWeaponPartDef def)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].def == def) return nodes[i];
            return null;
        }

        /// <summary>The supported part with this key: the part in a slot, or a rail-mounted part by its name.</summary>
        public GraphPartNode InSlot(string key)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].supported && nodes[i].Key == key) return nodes[i];
            return null;
        }

        /// <summary>Rail-mounted parts on the rail <paramref name="railSlot"/>, rear to front.</summary>
        public List<GraphPartNode> OnRail(string railSlot)
        {
            var result = new List<GraphPartNode>();
            foreach (GraphPartNode node in nodes)
                if (node.supported && node.def.SharesRail && node.def.slot == railSlot) result.Add(node);
            result.Sort((a, b) => a.Center.X.CompareTo(b.Center.X));
            return result;
        }

        public IEnumerable<GraphPartNode> Supported
        {
            get
            {
                for (int i = 0; i < nodes.Count; i++)
                    if (nodes[i].supported) yield return nodes[i];
            }
        }

        public IEnumerable<GraphPartNode> Children(GraphPartNode parent)
        {
            foreach (GraphPartNode node in nodes)
                foreach (GraphLinkState link in node.links)
                    if (link.provider == parent)
                    {
                        yield return node;
                        break;
                    }
        }

        /// <summary>
        /// The body of whatever sits on <paramref name="mount"/> among these parts, drawn onto the mount's own canvas: a
        /// telescope in its rings takes the room above the rail, so the rings are clamped with it in mind. Null when bare.
        /// </summary>
        public GraphSpan CarriedBody(GraphWeaponPartDef mount)
        {
            GraphSpan result = null;
            foreach (GraphPartNode node in nodes)
            {
                GraphPartLink link = node.def.PositionLink;
                if (link?.body == null || link.RailMount) continue;
                foreach (GraphSocket socket in mount.sockets)
                {
                    if (!link.Accepts(socket.type, out _)) continue;
                    float move = socket.point.x - link.anchor.x;
                    float from = link.body.min + move, to = link.body.max + move;
                    result = result == null
                        ? new GraphSpan { min = from, max = to }
                        : new GraphSpan { min = Math.Min(result.min, from), max = Math.Max(result.max, to) };
                }
            }
            return result;
        }

        private bool TryResolve(GraphPartNode node, IReadOnlyDictionary<string, int> slotSteps, bool relaxed)
        {
            var found = new List<GraphLinkState>();
            var claimed = new Dictionary<GraphSocket, int>();
            GraphPartLink railLink = null;
            foreach (GraphPartLink link in node.def.parents)
            {
                if (link.positions && link.RailMount)
                {
                    railLink = link;
                    continue;
                }
                GraphLinkState state = FindSocket(link, false, claimed) ?? FindSocket(link, true, claimed);
                if (state == null) return false;
                int count;
                claimed.TryGetValue(state.socket, out count);
                claimed[state.socket] = count + 1;
                found.Add(state);
            }
            GraphLinkState posState = null;
            for (int i = 0; i < found.Count; i++)
                if (found[i].link.positions) { posState = found[i]; break; }

            int chosenStep = 0, railIndex = 0;
            if (railLink != null)
            {
                if (!TryPlaceOnRail(node, railLink, slotSteps, relaxed, out posState, out chosenStep, out railIndex))
                    return false;
                found.Add(posState);
            }
            else if (posState != null && posState.socket.Adjustable)
            {
                posState.StepBounds(out int minStep, out int maxStep);
                if (minStep > maxStep) return false;
                int preferred = posState.link.defaultStep;
                if (slotSteps != null && slotSteps.TryGetValue(node.Key, out int savedStep))
                    preferred = savedStep;
                preferred = Math.Clamp(preferred, minStep, maxStep);
                if (posState.socket.IsRail)
                {
                    if (!TryFindFreeTrackStep(posState, minStep, maxStep, preferred, node, out chosenStep))
                        return false;
                }
                else
                {
                    chosenStep = preferred;
                }
            }

            foreach (KeyValuePair<GraphSocket, int> claim in claimed)
            {
                int count;
                usage.TryGetValue(claim.Key, out count);
                usage[claim.Key] = count + claim.Value;
            }
            node.links.Clear();
            node.links.AddRange(found);
            node.step = chosenStep;
            node.railIndex = railIndex;
            node.shift = Vector2.Zero;
            if (posState != null)
                node.shift = posState.SocketPoint - posState.link.anchor.Value
                    + posState.socket.StepOffset(chosenStep);
            node.Settle(posState);
            node.supported = true;
            return true;
        }

        /// <summary>
        /// Clamps a rail-mounted part onto a rail with room: the one it was put on first, then (once every other part
        /// has been tried) the others its clamp fits in order. On the rail it was moved along it keeps its saved step.
        /// </summary>
        private bool TryPlaceOnRail(GraphPartNode node, GraphPartLink link, IReadOnlyDictionary<string, int> slotSteps,
            bool relaxed, out GraphLinkState placed, out int chosenStep, out int railIndex)
        {
            placed = null;
            chosenStep = 0;
            railIndex = 0;
            int savedRail = 0, savedStep = 0;
            bool hasStep = false;
            if (slotSteps != null)
            {
                slotSteps.TryGetValue(GraphWeaponPartDef.RailChoiceKey(node.Key), out savedRail);
                hasStep = slotSteps.TryGetValue(node.Key, out savedStep);
            }
            GraphSpan carried = CarriedBody(node.def);
            var candidates = new List<(GraphLinkState state, int index)>();
            foreach (GraphPartNode provider in nodes)
            {
                if (!provider.supported) continue;
                foreach (GraphSocket socket in provider.def.sockets)
                {
                    int index = link.RailIndex(socket.type);
                    if (index < 0 || !relaxed && index != savedRail) continue;
                    candidates.Add((new GraphLinkState { link = link, provider = provider, socket = socket, carried = carried }, index));
                }
            }
            // The rail it was put on first, then the link's own rail and the others in order; providers in part order.
            candidates.Sort((a, b) => Rank(a.index).CompareTo(Rank(b.index)));
            int Rank(int index) => index == savedRail ? -1 : index;
            foreach ((GraphLinkState state, int index) in candidates)
            {
                if (!state.socket.Adjustable)
                {
                    placed = state;
                    railIndex = index;
                    return true;
                }
                state.StepBounds(out int minStep, out int maxStep);
                if (minStep > maxStep) continue;
                int preferred = index == savedRail && hasStep ? savedStep : link.defaultStep;
                preferred = Math.Clamp(preferred, minStep, maxStep);
                if (!state.socket.IsRail)
                {
                    placed = state;
                    chosenStep = preferred;
                    railIndex = index;
                    return true;
                }
                // A magnifier backs away from the sight it looks through rather than past it.
                bool rearFirst = node.def.sight?.kind == ModularSightKind.Magnifier;
                if (TryFindFreeTrackStep(state, minStep, maxStep, preferred, node, out chosenStep, rearFirst))
                {
                    placed = state;
                    railIndex = index;
                    return true;
                }
            }
            return false;
        }

        private bool TryFindFreeTrackStep(GraphLinkState pos, int minStep, int maxStep,
            int preferred, GraphPartNode ignore, out int chosenStep, bool rearFirst = false)
        {
            int maxDist = Math.Max(preferred - minStep, maxStep - preferred);
            for (int dist = 0; dist <= maxDist; dist++)
            {
                if (dist == 0)
                {
                    if (!TrackOverlaps(pos, preferred, ignore, out _)) { chosenStep = preferred; return true; }
                    continue;
                }
                int up = preferred + dist, down = preferred - dist;
                if (rearFirst && down >= minStep && !TrackOverlaps(pos, down, ignore, out _)) { chosenStep = down; return true; }
                if (up <= maxStep && !TrackOverlaps(pos, up, ignore, out _)) { chosenStep = up; return true; }
                if (down >= minStep && !TrackOverlaps(pos, down, ignore, out _)) { chosenStep = down; return true; }
            }
            chosenStep = preferred;
            return false;
        }

        /// <summary>
        /// The face of the rifle a rail track runs along: the end of its name ("receiver_top" and "hg_top" are both
        /// on top). Bodies standing off rails on one face meet even across two rails, a scope over the handguard.
        /// </summary>
        public static string RailFace(string track)
        {
            int at = track.LastIndexOf('_');
            return at < 0 ? track : track.Substring(at + 1);
        }

        /// <summary>
        /// Parts that a part at <paramref name="candidateStep"/> would clash with: their clamps share a rail slot, or
        /// their bodies beside rails on the same face of the rifle overlap.
        /// </summary>
        private IEnumerable<GraphPartNode> RailClashes(GraphLinkState pos, int candidateStep, GraphPartNode ignore)
        {
            if (!pos.RailRange(candidateStep, out string track, out int start, out int end)) yield break;
            bool hasBody = pos.BodyRange(candidateStep, out float from, out float to);
            string face = RailFace(track);
            const float touch = 0.5f;
            foreach (GraphPartNode other in nodes)
            {
                if (!other.supported || other == ignore) continue;
                if (!other.CurrentTrackRange(out string otherTrack, out int oStart, out int oEnd)) continue;
                if (otherTrack == track && start <= oEnd && oStart <= end)
                    yield return other;
                else if (hasBody && RailFace(otherTrack) == face && other.CurrentBodyRange(out float oFrom, out float oTo)
                         && from < oTo - touch && oFrom < to - touch)
                    yield return other;
            }
        }

        private bool TrackOverlaps(GraphLinkState pos, int candidateStep, GraphPartNode ignore, out GraphPartNode blocker)
        {
            foreach (GraphPartNode other in RailClashes(pos, candidateStep, ignore))
            {
                blocker = other;
                return true;
            }
            blocker = null;
            return false;
        }

        /// <summary>True when <paramref name="node"/> can move to <paramref name="targetStep"/> without exceeding rail/tube bounds or overlapping another part.</summary>
        public bool CanMoveToStep(GraphPartNode node, int targetStep, out GraphPartNode blocker)
        {
            blocker = null;
            if (node == null || !node.supported) return false;
            GraphLinkState pos = node.PositionLink;
            if (pos == null || !pos.socket.Adjustable) return false;
            node.StepBounds(out int minStep, out int maxStep);
            if (targetStep < minStep || targetStep > maxStep) return false;
            return !TrackOverlaps(pos, targetStep, node, out blocker);
        }

        /// <summary>Returns the first physical clearance conflict present in <paramref name="parts"/>, or null when none.</summary>
        public static GraphConflictResult FindConflict(IEnumerable<GraphWeaponPartDef> parts)
        {
            var set = new HashSet<GraphWeaponPartDef>();
            foreach (GraphWeaponPartDef p in parts)
                if (p != null) set.Add(p);
            foreach (GraphWeaponPartDef p in set)
            {
                if (p.conflicts == null || p.conflicts.Count == 0) continue;
                foreach (GraphPartConflict rule in p.conflicts)
                {
                    if (rule.part == null || !set.Contains(rule.part)) continue;
                    if (rule.whenAnyParts == null || rule.whenAnyParts.Count == 0)
                        return new GraphConflictResult { a = p, b = rule.part, reasonKey = rule.reasonKey };
                    foreach (GraphWeaponPartDef cond in rule.whenAnyParts)
                        if (cond != null && set.Contains(cond))
                            return new GraphConflictResult { a = p, b = rule.part, condition = cond, reasonKey = rule.reasonKey };
                }
            }
            return null;
        }

        /// <summary>Extracts the resolved discrete step offsets for every adjustable part in this assembly.</summary>
        public Dictionary<string, int> ExtractSteps()
        {
            var result = new Dictionary<string, int>();
            foreach (GraphPartNode node in nodes)
            {
                if (!node.supported) continue;
                if (node.step != node.DefaultStep) result[node.Key] = node.step;
                if (node.railIndex != 0) result[GraphWeaponPartDef.RailChoiceKey(node.Key)] = node.railIndex;
            }
            return result;
        }

        private GraphLinkState FindSocket(GraphPartLink link, bool allowLoose, Dictionary<GraphSocket, int> claimed)
        {
            foreach (GraphPartNode provider in nodes)
            {
                if (!provider.supported) continue;
                foreach (GraphSocket socket in provider.def.sockets)
                {
                    bool loose;
                    if (!link.Accepts(socket.type, out loose) || loose != allowLoose) continue;
                    // A rail takes as many clamped parts as fit along it; the solver checks the room.
                    if (!(socket.IsRail && link.RailMount))
                    {
                        int used, pending;
                        usage.TryGetValue(socket, out used);
                        claimed.TryGetValue(socket, out pending);
                        if (used + pending >= socket.capacity) continue;
                    }
                    return new GraphLinkState { link = link, provider = provider, socket = socket, loose = loose };
                }
            }
            return null;
        }

        /// <summary>The parts of <paramref name="parts"/> that stay supported; the rest are dropped.</summary>
        public static List<GraphWeaponPartDef> Prune(List<GraphWeaponPartDef> parts, out List<GraphWeaponPartDef> dropped,
            IReadOnlyDictionary<string, int> slotSteps = null)
        {
            GraphWeaponAssembly solved = Solve(parts, slotSteps);
            var kept = new List<GraphWeaponPartDef>();
            dropped = new List<GraphWeaponPartDef>();
            foreach (GraphPartNode node in solved.nodes)
                (node.supported ? kept : dropped).Add(node.def);
            return kept;
        }

        /// <summary>
        /// Puts <paramref name="part"/> into its slot, replacing the current occupant, and drops
        /// every part that loses a parent. Returns null when the new part itself cannot mount or
        /// conflicts with an installed part.
        /// </summary>
        public static List<GraphWeaponPartDef> Install(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            out List<GraphWeaponPartDef> dropped, out bool loose)
            => Install(parts, part, null, out dropped, out loose, out _, out _);

        public static List<GraphWeaponPartDef> Install(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            IReadOnlyDictionary<string, int> slotSteps, out List<GraphWeaponPartDef> dropped, out bool loose,
            out GraphConflictResult conflict, out Dictionary<string, int> nextSteps)
        {
            loose = false;
            conflict = null;
            nextSteps = null;
            var next = new List<GraphWeaponPartDef>(parts.Count + 1);
            GraphWeaponPartDef replaced = null;
            // A part replaces the one under the same key: the part in its slot, or the same rail-mounted part.
            string key = part.NodeKey;
            foreach (GraphWeaponPartDef existing in parts)
            {
                if (existing.NodeKey == key) replaced = existing;
                else next.Add(existing);
            }
            // The rings of a scope come off with it when the new sight clamps to the rail by itself.
            GraphWeaponPartDef emptied = replaced?.slot == "optic" ? next.Find(other => other.slot == "optic_mount" && HeldBy(other, replaced)
                && !HeldBy(other, part) && !next.Any(held => HeldBy(other, held))) : null;
            if (emptied != null) next.Remove(emptied);
            // Keep the new part where the old one was so its children resolve in the same order.
            int index = replaced == null ? next.Count : Math.Min(parts.IndexOf(replaced), next.Count);
            next.Insert(index, part);
            // A newly installed part starts at its own default step rather than inheriting the replaced part's step.
            Dictionary<string, int> workingSteps = slotSteps == null ? null : new Dictionary<string, int>(slotSteps);
            workingSteps?.Remove(key);
            workingSteps?.Remove(GraphWeaponPartDef.RailChoiceKey(key));

            GraphWeaponAssembly solved = Solve(next, workingSteps);
            GraphPartNode node = solved.NodeFor(part);
            dropped = new List<GraphWeaponPartDef>();
            var displaced = new List<GraphWeaponPartDef>();
            if (node == null || !node.supported)
            {
                // A part that sits on a clamped mount (a telescope in its rings) needs room for the mount on the rail.
                GraphWeaponPartDef clamped = part.RailMounted ? part : next.Find(other => other.RailMounted && !solved.NodeFor(other).supported
                    && part.PositionLink != null && other.sockets.Any(socket => part.PositionLink.Accepts(socket.type, out _)));
                if (clamped != null)
                {
                    // No free room on the rail: the new part takes its place first, and the parts already
                    // clamped to the rails it fits slide aside where they can. Those left without room drop.
                    next.Remove(clamped);
                    int firstOnRail = next.FindIndex(other => SharesRailWith(clamped, other));
                    next.Insert(firstOnRail < 0 ? next.Count : firstOnRail, clamped);
                }
                else
                {
                    // The sockets it needs may be taken by parts from other slots (a carrying handle over
                    // both rail positions): the new part pushes them off and takes their place.
                    foreach (GraphPartLink wanted in part.parents)
                        foreach (GraphPartNode other in solved.nodes)
                        {
                            if (!other.supported || other == node || displaced.Contains(other.def)) continue;
                            foreach (GraphLinkState taken in other.links)
                                if (wanted.Accepts(taken.socket.type, out _))
                                {
                                    displaced.Add(other.def);
                                    break;
                                }
                        }
                    if (displaced.Count == 0) return null;
                    next.RemoveAll(displaced.Contains);
                }
                solved = Solve(next, workingSteps);
                node = solved.NodeFor(part);
                if (node == null || !node.supported) return null;
            }
            var kept = new List<GraphWeaponPartDef>();
            dropped.AddRange(displaced);
            foreach (GraphPartNode n in solved.nodes)
                (n.supported ? kept : dropped).Add(n.def);
            GraphWeaponPartDef blind = BlindMagnifier(solved);
            if (blind == part)
            {
                conflict = new GraphConflictResult { a = part, b = part, reasonKey = "HDG_Conflict_MagnifierNoSight" };
                dropped.Clear();
                return null;
            }
            if (blind != null)
            {
                // The sight it looked through is gone or now stands behind it: the magnifier comes off.
                kept.Remove(blind);
                dropped.Add(blind);
                solved = Solve(kept, workingSteps);
                node = solved.NodeFor(part);
            }
            conflict = FindConflict(kept) ?? solved.MuzzleConflict();
            if (conflict != null)
            {
                dropped.Clear();
                return null;
            }
            foreach (GraphLinkState link in node.links) loose |= link.loose;
            if (emptied != null) dropped.Insert(0, emptied);
            if (replaced != null) dropped.Insert(0, replaced);
            nextSteps = solved.ExtractSteps();
            return kept;
        }

        static bool HeldBy(GraphWeaponPartDef mount, GraphWeaponPartDef part)
            => part.PositionLink != null && mount.sockets.Any(socket => part.PositionLink.Accepts(socket.type, out _));

        public static List<GraphWeaponPartDef> Remove(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            out List<GraphWeaponPartDef> dropped, IReadOnlyDictionary<string, int> slotSteps = null)
        {
            var next = new List<GraphWeaponPartDef>(parts);
            next.Remove(part);
            List<GraphWeaponPartDef> kept = Prune(next, out dropped, slotSteps);
            // A free-floating handguard that only cleared the muzzle through the suppressor comes off with it.
            for (GraphConflictResult clash = Solve(kept, slotSteps).MuzzleConflict(); clash != null; clash = Solve(kept, slotSteps).MuzzleConflict())
            {
                kept.Remove(clash.a);
                kept = Prune(kept, out List<GraphWeaponPartDef> lost, slotSteps);
                dropped.Add(clash.a);
                dropped.AddRange(lost);
            }
            GraphWeaponPartDef blind = BlindMagnifier(Solve(kept, slotSteps));
            if (blind != null)
            {
                kept.Remove(blind);
                dropped.Add(blind);
            }
            dropped.Insert(0, part);
            return kept;
        }

        /// <summary>True when <paramref name="other"/> clamps to a rail that <paramref name="part"/> also fits.</summary>
        private static bool SharesRailWith(GraphWeaponPartDef part, GraphWeaponPartDef other)
        {
            GraphPartLink mine = part.PositionLink, theirs = other.PositionLink;
            if (mine == null || theirs == null || !other.RailMounted) return false;
            if (mine.RailIndex(theirs.type) >= 0) return true;
            foreach (string rail in theirs.otherRails)
                if (mine.RailIndex(rail) >= 0) return true;
            return false;
        }

        /// <summary>A fitted magnifier with no reflex or holographic sight ahead of it to look through, or null.</summary>
        private static GraphWeaponPartDef BlindMagnifier(GraphWeaponAssembly solved)
        {
            foreach (GraphPartNode node in solved.Supported)
                if (node.def.sight?.kind == ModularSightKind.Magnifier)
                    return MagnifierBehindSight(solved.Supported) ? null : node.def;
            return null;
        }

        /// <summary>
        /// A free-floating handguard whose front lip lies ahead of the muzzle: the bare barrel's, or the tip of a
        /// fitted suppressor, which runs out through the tube. Null when every handguard ends behind it.
        /// </summary>
        public GraphConflictResult MuzzleConflict()
        {
            GraphPartNode barrel = null;
            float reach = float.NegativeInfinity;
            foreach (GraphPartNode node in Supported)
            {
                if (node.def.muzzle == null) continue;
                float tip = node.def.muzzle.Value.X + node.shift.X;
                if (node.def.Fills("barrel")) barrel = node;
                if (node.def.Fills("barrel") || node.def.slot == "suppressor") reach = Math.Max(reach, tip);
            }
            if (barrel == null) return null;
            foreach (GraphPartNode node in Supported)
                if (node.def.freeFloatFront > 0f && node.def.freeFloatFront + node.shift.X > reach + 0.5f)
                    return new GraphConflictResult { a = node.def, b = barrel.def, reasonKey = "HDG_Conflict_PastMuzzle" };
            return null;
        }

        /// <summary>
        /// True when a magnifier is clamped behind the sight it looks through. One ahead of the sight, or with no sight
        /// to look into, shows nothing.
        /// </summary>
        public static bool MagnifierBehindSight(IEnumerable<GraphPartNode> parts)
        {
            float? magnifier = null, sight = null;
            foreach (GraphPartNode node in parts)
            {
                ModularSightKind? kind = node.def.sight?.kind;
                if (kind == ModularSightKind.Magnifier) magnifier = node.Center.X;
                else if (kind == ModularSightKind.Holographic || kind == ModularSightKind.Reflex) sight = node.Center.X;
            }
            return magnifier != null && sight != null && magnifier.Value < sight.Value;
        }

        /// <summary>Muzzle on the canvas: the foremost muzzle point (a device's tip lies ahead of the bare barrel's).</summary>
        public Vector2? MuzzlePoint
        {
            get
            {
                GraphPartNode node = MuzzleNode;
                return node == null ? (Vector2?)null : node.def.muzzle.Value + node.shift;
            }
        }

        /// <summary>Front of the launcher barrel on the canvas (the end of its foremost sliding layer), or null without a launcher.</summary>
        public Vector2? LauncherMuzzle
        {
            get
            {
                Vector2? result = null;
                foreach (GraphPartNode node in Supported)
                {
                    if (node.def.launcher == null) continue;
                    foreach (GraphPartLayer layer in node.Layers)
                    {
                        if (layer.motion != GraphPartMotion.LauncherBarrel) continue;
                        Vector2 front = new Vector2(layer.offset.Value.X + layer.size.Value.X, layer.offset.Value.Y + layer.size.Value.Y * 0.5f) + node.shift;
                        if (result == null || front.X > result.Value.X) result = front;
                    }
                }
                return result;
            }
        }

        /// <summary>The part whose muzzle is foremost: the barrel, or the device stacked furthest out on it.</summary>
        public GraphPartNode MuzzleNode
        {
            get
            {
                GraphPartNode result = null;
                foreach (GraphPartNode node in Supported)
                {
                    if (node.def.muzzle == null) continue;
                    if (result == null || node.def.muzzle.Value.X + node.shift.X > result.def.muzzle.Value.X + result.shift.X) result = node;
                }
                return result;
            }
        }

        /// <summary>The device gas leaves the rifle through, or null for a bare muzzle.</summary>
        public GraphMuzzleDevice MuzzleDevice => MuzzleNode?.def.muzzleDevice;

        public Vector2? EjectionPort
        {
            get
            {
                foreach (GraphPartNode node in Supported)
                    if (node.def.ejectionPort != null) return node.def.ejectionPort.Value + node.shift;
                return null;
            }
        }

        /// <summary>Top-left of the chambered round's image, or null without an upper that sets it.</summary>
        public Vector2? ChamberRound
        {
            get
            {
                foreach (GraphPartNode node in Supported)
                    if (node.def.chamberRound != null) return node.def.chamberRound.Value + node.shift;
                return null;
            }
        }

        /// <summary>Front face of the case deflector behind the ejection port, or null when the upper has none.</summary>
        public Vector2? CaseDeflector
        {
            get
            {
                foreach (GraphPartNode node in Supported)
                    if (node.def.caseDeflector != null) return node.def.caseDeflector.Value + node.shift;
                return null;
            }
        }

        /// <summary>Parent links of <paramref name="part"/> that no supported socket can take.</summary>
        public IEnumerable<GraphPartLink> MissingLinks(GraphWeaponPartDef part)
        {
            foreach (GraphPartLink link in part.parents)
            {
                bool any = false;
                foreach (GraphPartNode provider in Supported)
                {
                    if (provider.def.NodeKey == part.NodeKey) continue;
                    foreach (GraphSocket socket in provider.def.sockets)
                    {
                        bool loose;
                        if (link.Accepts(socket.type, out loose))
                        {
                            // For an adjustable positioning socket, verify the rail is at least as long as the clamp.
                            if (link.positions && socket.Adjustable)
                            {
                                link.Footprint(socket.stepPixels, out int min, out int max);
                                if (socket.minStep - min > socket.maxStep - max) continue;
                            }
                            any = true;
                        }
                    }
                }
                if (!any) yield return link;
            }
        }

        /// <summary>True when every parent link of <paramref name="part"/> has at least one matching socket on this assembly.</summary>
        public bool HasSocketsFor(GraphWeaponPartDef part)
        {
            foreach (GraphPartLink _ in MissingLinks(part)) return false;
            return true;
        }
    }
}
