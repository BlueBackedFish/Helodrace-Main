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

    public sealed class GraphPartNode
    {
        public GraphWeaponPartDef def;
        /// <summary>Offset from the part's authored canvas position, set by its positioning parent.</summary>
        public Vector2 shift;
        public bool supported;
        public readonly List<GraphLinkState> links = new List<GraphLinkState>();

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

        public static GraphWeaponAssembly Solve(IEnumerable<GraphWeaponPartDef> parts)
        {
            var result = new GraphWeaponAssembly();
            foreach (GraphWeaponPartDef part in parts)
                if (part != null) result.nodes.Add(new GraphPartNode { def = part });
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (GraphPartNode node in result.nodes)
                    if (!node.supported && result.TryResolve(node)) changed = true;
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

        private bool TryResolve(GraphPartNode node)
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
            foreach (KeyValuePair<GraphSocket, int> claim in claimed)
            {
                int count;
                usage.TryGetValue(claim.Key, out count);
                usage[claim.Key] = count + claim.Value;
            }
            node.links.Clear();
            node.links.AddRange(found);
            node.shift = Vector2.Zero;
            foreach (GraphLinkState state in found)
                if (state.link.positions) node.shift = state.SocketPoint - state.link.anchor.Value;
            node.supported = true;
            return true;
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
        public static List<GraphWeaponPartDef> Prune(List<GraphWeaponPartDef> parts, out List<GraphWeaponPartDef> dropped)
        {
            GraphWeaponAssembly solved = Solve(parts);
            var kept = new List<GraphWeaponPartDef>();
            dropped = new List<GraphWeaponPartDef>();
            foreach (GraphPartNode node in solved.nodes)
                (node.supported ? kept : dropped).Add(node.def);
            return kept;
        }

        /// <summary>
        /// Puts <paramref name="part"/> into its slot, replacing the current occupant, and drops
        /// every part that loses a parent. Returns null when the new part itself cannot mount.
        /// </summary>
        public static List<GraphWeaponPartDef> Install(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            out List<GraphWeaponPartDef> dropped, out bool loose)
        {
            loose = false;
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
            GraphWeaponAssembly solved = Solve(next);
            GraphPartNode node = solved.NodeFor(part);
            dropped = new List<GraphWeaponPartDef>();
            var displaced = new List<GraphWeaponPartDef>();
            if (node == null || !node.supported)
            {
                // The sockets it needs may be taken by parts from other slots (a carrying handle
                // over both rail positions): the new part pushes them off and takes their place.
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
                solved = Solve(next);
                node = solved.NodeFor(part);
                if (node == null || !node.supported) return null;
            }
            foreach (GraphLinkState link in node.links) loose |= link.loose;
            var kept = new List<GraphWeaponPartDef>();
            dropped.AddRange(displaced);
            foreach (GraphPartNode n in solved.nodes)
                (n.supported ? kept : dropped).Add(n.def);
            if (replaced != null) dropped.Insert(0, replaced);
            return kept;
        }

        public static List<GraphWeaponPartDef> Remove(List<GraphWeaponPartDef> parts, GraphWeaponPartDef part,
            out List<GraphWeaponPartDef> dropped)
        {
            var next = new List<GraphWeaponPartDef>(parts);
            next.Remove(part);
            List<GraphWeaponPartDef> kept = Prune(next, out dropped);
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
                        if (link.Accepts(socket.type, out loose)) any = true;
                    }
                }
                if (!any) yield return link;
            }
        }
    }
}
