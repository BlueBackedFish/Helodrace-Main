using System;
using System.Collections.Generic;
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

        public Vector2 SocketPoint => provider.shift + socket.point.Value;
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
        public readonly List<GraphLinkState> links = new List<GraphLinkState>();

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
            if (pos == null || !pos.socket.Adjustable)
            {
                minStep = 0;
                maxStep = 0;
                return;
            }
            minStep = pos.socket.minStep - pos.link.railSpanMin;
            maxStep = pos.socket.maxStep - pos.link.railSpanMax;
        }

        public bool TrackRange(int candidateStep, out string track, out int start, out int end)
        {
            GraphLinkState pos = PositionLink;
            if (pos == null || pos.socket.stepPixels <= 0f || pos.socket.railTrack.NullOrEmpty())
            {
                track = null;
                start = end = 0;
                return false;
            }
            track = pos.socket.railTrack;
            start = pos.socket.trackOriginStep + candidateStep + pos.link.railSpanMin;
            end = pos.socket.trackOriginStep + candidateStep + pos.link.railSpanMax;
            return true;
        }

        public bool CurrentTrackRange(out string track, out int start, out int end)
            => TrackRange(step, out track, out start, out end);

        public Vector2 Center
        {
            get
            {
                Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
                foreach (GraphPartLayer layer in def.layers)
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
                if (part != null) result.nodes.Add(new GraphPartNode { def = part });
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (GraphPartNode node in result.nodes)
                    if (!node.supported && result.TryResolve(node, slotSteps)) changed = true;
            }
            return result;
        }

        public GraphPartNode NodeFor(GraphWeaponPartDef def)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].def == def) return nodes[i];
            return null;
        }

        public GraphPartNode InSlot(string slot)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].supported && nodes[i].def.slot == slot) return nodes[i];
            return null;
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

        private bool TryResolve(GraphPartNode node, IReadOnlyDictionary<string, int> slotSteps)
        {
            var found = new List<GraphLinkState>();
            var claimed = new Dictionary<GraphSocket, int>();
            foreach (GraphPartLink link in node.def.parents)
            {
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

            int chosenStep = 0;
            if (posState != null && posState.socket.Adjustable)
            {
                int minStep = posState.socket.minStep - posState.link.railSpanMin;
                int maxStep = posState.socket.maxStep - posState.link.railSpanMax;
                if (minStep > maxStep) return false;
                int preferred = posState.link.defaultStep;
                if (slotSteps != null && slotSteps.TryGetValue(node.def.slot, out int savedStep))
                    preferred = savedStep;
                preferred = Math.Clamp(preferred, minStep, maxStep);
                if (!posState.socket.railTrack.NullOrEmpty())
                {
                    if (!TryFindFreeTrackStep(posState.socket, posState.link, minStep, maxStep, preferred, node, out chosenStep))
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
            node.shift = Vector2.Zero;
            if (posState != null)
                node.shift = posState.SocketPoint - posState.link.anchor.Value
                    + new Vector2(chosenStep * posState.socket.stepPixels, 0f);
            node.supported = true;
            return true;
        }

        private bool TryFindFreeTrackStep(GraphSocket socket, GraphPartLink link, int minStep, int maxStep,
            int preferred, GraphPartNode ignore, out int chosenStep)
        {
            int maxDist = Math.Max(preferred - minStep, maxStep - preferred);
            for (int dist = 0; dist <= maxDist; dist++)
            {
                if (dist == 0)
                {
                    if (!TrackOverlaps(socket, link, preferred, ignore, out _)) { chosenStep = preferred; return true; }
                    continue;
                }
                int up = preferred + dist;
                if (up <= maxStep && !TrackOverlaps(socket, link, up, ignore, out _)) { chosenStep = up; return true; }
                int down = preferred - dist;
                if (down >= minStep && !TrackOverlaps(socket, link, down, ignore, out _)) { chosenStep = down; return true; }
            }
            chosenStep = preferred;
            return false;
        }

        private bool TrackOverlaps(GraphSocket socket, GraphPartLink link, int candidateStep, GraphPartNode ignore, out GraphPartNode blocker)
        {
            blocker = null;
            if (socket.railTrack.NullOrEmpty() || socket.stepPixels <= 0f) return false;
            int start = socket.trackOriginStep + candidateStep + link.railSpanMin;
            int end = socket.trackOriginStep + candidateStep + link.railSpanMax;
            foreach (GraphPartNode other in nodes)
            {
                if (!other.supported || other == ignore) continue;
                if (!other.CurrentTrackRange(out string otherTrack, out int oStart, out int oEnd) || otherTrack != socket.railTrack) continue;
                if (start <= oEnd && oStart <= end)
                {
                    blocker = other;
                    return true;
                }
            }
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
            return !TrackOverlaps(pos.socket, pos.link, targetStep, node, out blocker);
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
                if (node.supported && node.step != 0) result[node.def.slot] = node.step;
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
                    int used, pending;
                    usage.TryGetValue(socket, out used);
                    claimed.TryGetValue(socket, out pending);
                    if (used + pending >= socket.capacity) continue;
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
            foreach (GraphWeaponPartDef existing in parts)
            {
                if (existing.slot == part.slot) replaced = existing;
                else next.Add(existing);
            }
            // Keep the new part where the old one was so its children resolve in the same order.
            int index = replaced == null ? next.Count : Math.Min(parts.IndexOf(replaced), next.Count);
            next.Insert(index, part);
            // A newly installed part starts at its own default step rather than inheriting the replaced part's step.
            Dictionary<string, int> workingSteps = slotSteps == null ? null : new Dictionary<string, int>(slotSteps);
            workingSteps?.Remove(part.slot);

            GraphWeaponAssembly solved = Solve(next, workingSteps);
            GraphPartNode node = solved.NodeFor(part);
            dropped = new List<GraphWeaponPartDef>();
            var displaced = new List<GraphWeaponPartDef>();
            if (node == null || !node.supported)
            {
                // The sockets or rail track space it needs may be taken by parts from other slots
                // (a carrying handle over both rail positions, or a full-length rail panel):
                // the new part pushes them off and takes their place.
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
                // Also check parts sharing the same railTrack (even via a different socket type on the same rail).
                GraphPartLink posLink = part.PositionLink;
                if (posLink != null)
                {
                    var wantedTracks = new HashSet<string>();
                    foreach (GraphPartNode provider in solved.Supported)
                        foreach (GraphSocket s in provider.def.sockets)
                            if (!s.railTrack.NullOrEmpty() && posLink.Accepts(s.type, out _))
                                wantedTracks.Add(s.railTrack);
                    if (wantedTracks.Count > 0)
                        foreach (GraphPartNode other in solved.Supported)
                        {
                            if (other == node || displaced.Contains(other.def)) continue;
                            if (other.CurrentTrackRange(out string track, out _, out _) && wantedTracks.Contains(track))
                                displaced.Add(other.def);
                        }
                }
                if (displaced.Count == 0) return null;
                next.RemoveAll(displaced.Contains);
                solved = Solve(next, workingSteps);
                node = solved.NodeFor(part);
                if (node == null || !node.supported) return null;
            }
            var kept = new List<GraphWeaponPartDef>();
            dropped.AddRange(displaced);
            foreach (GraphPartNode n in solved.nodes)
                (n.supported ? kept : dropped).Add(n.def);
            conflict = FindConflict(kept);
            if (conflict != null)
            {
                dropped.Clear();
                return null;
            }
            foreach (GraphLinkState link in node.links) loose |= link.loose;
            if (replaced != null) dropped.Insert(0, replaced);
            nextSteps = solved.ExtractSteps();
            return kept;
        }

        public static List<GraphWeaponPartDef> Remove(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            out List<GraphWeaponPartDef> dropped, IReadOnlyDictionary<string, int> slotSteps = null)
        {
            var next = new List<GraphWeaponPartDef>(parts);
            next.Remove(part);
            List<GraphWeaponPartDef> kept = Prune(next, out dropped, slotSteps);
            dropped.Insert(0, part);
            return kept;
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
                    foreach (GraphPartLayer layer in node.def.layers)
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
                    if (provider.def.slot == part.slot) continue;
                    foreach (GraphSocket socket in provider.def.sockets)
                    {
                        bool loose;
                        if (link.Accepts(socket.type, out loose))
                        {
                            // For an adjustable positioning socket, verify the rail is at least as long as the part's span.
                            if (link.positions && socket.Adjustable && socket.minStep - link.railSpanMin > socket.maxStep - link.railSpanMax)
                                continue;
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
