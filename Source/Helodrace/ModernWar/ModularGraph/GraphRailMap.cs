using System;
using System.Collections.Generic;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>A rail a rail-mounted part could clamp to: the version of the part drawn for it and which of its link's rails it is.</summary>
    public sealed class GraphRailOption
    {
        public GraphWeaponPartDef def;
        public int railIndex;
        public GraphLinkState state;

        public string Track => state.socket.railTrack;
        /// <summary>Canvas x of the rail's rear end.</summary>
        public float RearX => state.SocketPoint.X + state.socket.minStep * state.socket.stepPixels;

        /// <summary>The step at which the part's clamp starts at rail slot <paramref name="trackStart"/>, kept on the rail.</summary>
        public int StepForTrackStart(int trackStart)
        {
            state.link.Footprint(state.socket.stepPixels, out int min, out _);
            state.StepBounds(out int minStep, out int maxStep);
            return Math.Clamp(trackStart - state.socket.trackOriginStep - min, minStep, maxStep);
        }
    }

    /// <summary>One Picatinny rail on the rifle, in rail slots along the canvas.</summary>
    public sealed class GraphRailTrack
    {
        public string track;
        public string face;
        public int first;
        public int last;
        /// <summary>Canvas x of rail slot 0 (slots run forward from it).</summary>
        public float originX;
        public float stepPixels;

        public float SlotX(int index) => originX + index * stepPixels;
        public float FromX => SlotX(first) - stepPixels * 0.5f;
        public float ToX => SlotX(last) + stepPixels * 0.5f;
        public int SlotAt(float canvasX) => (int)Math.Round((canvasX - originX) / stepPixels);
    }

    /// <summary>A part clamped to a rail: the slots its clamp takes and the stretch its body covers.</summary>
    public sealed class GraphRailMount
    {
        public GraphPartNode node;
        public GraphRailTrack track;
        public int start;
        public int end;
        public float fromX;
        public float toX;
    }

    /// <summary>
    /// The rifle's rails grouped by the face they run along (top, side, bottom), with the parts clamped to them,
    /// laid out along the canvas so the receiver rail sits behind the handguard's top rail as on the rifle.
    /// </summary>
    public sealed class GraphRailMap
    {
        private static readonly string[] Faces = { "top", "side", "bottom" };

        public readonly List<string> faces = new List<string>();
        public readonly List<GraphRailTrack> tracks = new List<GraphRailTrack>();
        public readonly List<GraphRailMount> mounts = new List<GraphRailMount>();
        public float fromX = float.MaxValue;
        public float toX = float.MinValue;

        public bool Empty => tracks.Count == 0;

        public static int FaceOrder(string track)
        {
            int index = Array.IndexOf(Faces, GraphWeaponAssembly.RailFace(track));
            return index < 0 ? Faces.Length : index;
        }

        public static GraphRailMap Build(GraphWeaponAssembly assembly)
        {
            var map = new GraphRailMap();
            var byName = new Dictionary<string, GraphRailTrack>();
            foreach (GraphPartNode provider in assembly.Supported)
            {
                foreach (GraphSocket socket in provider.def.sockets)
                {
                    if (!socket.IsRail) continue;
                    int first = socket.trackOriginStep + socket.minStep;
                    int last = socket.trackOriginStep + socket.maxStep;
                    if (!byName.TryGetValue(socket.railTrack, out GraphRailTrack track))
                    {
                        track = new GraphRailTrack
                        {
                            track = socket.railTrack,
                            face = GraphWeaponAssembly.RailFace(socket.railTrack),
                            first = first,
                            last = last,
                            originX = provider.shift.X + socket.point.Value.X - socket.trackOriginStep * socket.stepPixels,
                            stepPixels = socket.stepPixels,
                        };
                        byName[socket.railTrack] = track;
                        map.tracks.Add(track);
                    }
                    track.first = Math.Min(track.first, first);
                    track.last = Math.Max(track.last, last);
                }
            }
            map.tracks.Sort((a, b) =>
            {
                int byFace = FaceOrder(a.track).CompareTo(FaceOrder(b.track));
                return byFace != 0 ? byFace : a.FromX.CompareTo(b.FromX);
            });
            foreach (GraphRailTrack track in map.tracks)
            {
                if (!map.faces.Contains(track.face)) map.faces.Add(track.face);
                map.fromX = Math.Min(map.fromX, track.FromX);
                map.toX = Math.Max(map.toX, track.ToX);
            }
            foreach (GraphPartNode node in assembly.Supported)
            {
                if (!node.def.RailMounted || !node.CurrentTrackRange(out string name, out int start, out int end)) continue;
                if (!byName.TryGetValue(name, out GraphRailTrack track)) continue;
                var mount = new GraphRailMount
                {
                    node = node,
                    track = track,
                    start = start,
                    end = end,
                    fromX = track.SlotX(start) - track.stepPixels * 0.5f,
                    toX = track.SlotX(end) + track.stepPixels * 0.5f,
                };
                if (node.CurrentBodyRange(out float bodyFrom, out float bodyTo))
                {
                    mount.fromX = Math.Min(mount.fromX, bodyFrom);
                    mount.toX = Math.Max(mount.toX, bodyTo);
                }
                map.mounts.Add(mount);
                map.fromX = Math.Min(map.fromX, mount.fromX);
                map.toX = Math.Max(map.toX, mount.toX);
            }
            map.mounts.Sort((a, b) => a.fromX.CompareTo(b.fromX));
            return map;
        }

        public IEnumerable<GraphRailTrack> TracksOn(string face)
        {
            foreach (GraphRailTrack track in tracks)
                if (track.face == face) yield return track;
        }

        public IEnumerable<GraphRailMount> MountsOn(string face)
        {
            foreach (GraphRailMount mount in mounts)
                if (mount.track.face == face) yield return mount;
        }

        public GraphRailMount MountOf(GraphPartNode node)
        {
            foreach (GraphRailMount mount in mounts)
                if (mount.node == node) return mount;
            return null;
        }

        /// <summary>The rail on <paramref name="face"/> nearest canvas x <paramref name="canvasX"/>.</summary>
        public GraphRailTrack TrackAt(string face, float canvasX)
        {
            GraphRailTrack best = null;
            float bestGap = float.MaxValue;
            foreach (GraphRailTrack track in TracksOn(face))
            {
                float gap = canvasX < track.FromX ? track.FromX - canvasX : canvasX > track.ToX ? canvasX - track.ToX : 0f;
                if (gap < bestGap)
                {
                    best = track;
                    bestGap = gap;
                }
            }
            return best;
        }
    }
}
