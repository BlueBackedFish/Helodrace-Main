using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Builds the map outline of a graph rifle in game, replacing hand-made _Outline files: the
    /// alpha of every installed layer is merged at map resolution, grown by a distance
    /// transform, and stored as one black silhouette drawn under the part layers. One texture
    /// is cached per part combination. While a clip moves parts out of place, <see cref="ForClip"/>
    /// splits the outline into the parts that stay and one silhouette per part that moves, and
    /// <see cref="ForTexture"/> outlines a single loose image (an ejected case, a dropped magazine).
    /// Swinging sling swivels are left out of those and get their own silhouette (<see cref="ForSwivel"/>),
    /// drawn at the swivel's current angle.
    /// </summary>
    public static class GraphWeaponOutline
    {
        /// <summary>Outline texture pixels per source canvas pixel (1024 px per map cell).</summary>
        public const float Scale = GraphWeaponWorldRenderer.CellsPerPixel * 1024f;
        /// <summary>Outline width in outline pixels, matching the hand-made outlines (16 px on 1024).</summary>
        public const float Radius = 16f;
        private const int Padding = 20;

        public sealed class Silhouette
        {
            /// <summary>Clear until the silhouette has been generated in the background.</summary>
            public Material material = BaseContent.ClearMat;
            /// <summary>Centre of the silhouette on the source canvas.</summary>
            public Vector2 center;
            /// <summary>Size in map cells.</summary>
            public Vector2 sizeCells;
        }

        /// <summary>How a part outline of a clip follows the clip.</summary>
        public enum ClipPartKind
        {
            /// <summary>Moves with its slot's track (and its positioning parents): <see cref="GraphWeaponAnimPose.Apply"/>.</summary>
            Slot,
            /// <summary>The second copy of the part drawn by a <c>spare:</c> track: <see cref="GraphWeaponAnimPose.ApplySpare"/>.</summary>
            Spare,
            /// <summary>Charging handle layers, pulled back by the handle travel, then moved with their part.</summary>
            Handle,
            /// <summary>Underbarrel launcher barrel layers, slid forward by the launcher travel.</summary>
            LauncherBarrel,
            /// <summary>One lever layer, swung around its pivot by the lever throw.</summary>
            Lever,
        }

        public sealed class ClipPart
        {
            public Silhouette silhouette;
            public GraphPartNode node;
            public ClipPartKind kind;
            /// <summary>For a <see cref="ClipPartKind.Lever"/>: the layer's pivot and full swing.</summary>
            public Vector2? pivot;
            public float swing;
        }

        /// <summary>The outline of a rifle while a clip plays: what the clip leaves in place, and each part it moves.</summary>
        public sealed class ClipOutline
        {
            /// <summary>Parts the clip never moves; null when it moves all of them.</summary>
            public Silhouette still;
            public readonly List<ClipPart> parts = new List<ClipPart>();
        }

        private static readonly Dictionary<string, Silhouette> cache = new Dictionary<string, Silhouette>();
        private static readonly Dictionary<GraphPartLayer, Silhouette> swivelCache = new Dictionary<GraphPartLayer, Silhouette>();
        private static readonly Dictionary<string, byte[]> alphaCache = new Dictionary<string, byte[]>();
        private static readonly ConditionalWeakTable<GraphWeaponAssembly, Dictionary<GraphWeaponAnimDef, ClipOutline>> clipCache
            = new ConditionalWeakTable<GraphWeaponAssembly, Dictionary<GraphWeaponAnimDef, ClipOutline>>();
        private static readonly List<(GraphPartLayer layer, Vector2 shift)> items = new List<(GraphPartLayer, Vector2)>();

        private sealed class AssemblyOutline
        {
            public Silhouette silhouette;
        }

        private static readonly ConditionalWeakTable<GraphWeaponAssembly, AssemblyOutline> assemblyCache
            = new ConditionalWeakTable<GraphWeaponAssembly, AssemblyOutline>();

        public static Silhouette For(GraphWeaponAssembly assembly)
        {
            if (assemblyCache.TryGetValue(assembly, out AssemblyOutline known)) return known.silhouette;
            Silhouette built = Build(assembly);
            assemblyCache.Add(assembly, new AssemblyOutline { silhouette = built });
            return built;
        }

        private static Silhouette Build(GraphWeaponAssembly assembly)
        {
            items.Clear();
            foreach (GraphPartNode node in assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers) items.Add((layer, node.shift));
            return ForLayers(items);
        }

        /// <summary>
        /// Outline of one loose image of <paramref name="size"/> source canvas pixels, for drawing a thing that has left the
        /// rifle (a case, a dropped magazine). <see cref="Silhouette.center"/> is then the image centre (size / 2), so the
        /// silhouette is drawn at the image's own centre and rotation, below it.
        /// </summary>
        public static Silhouette ForTexture(string texPath, Vector2 size)
        {
            items.Clear();
            items.Add((new GraphPartLayer { texPath = texPath, offset = new GraphPoint { x = 0f, y = 0f }, size = new GraphPoint { x = size.X, y = size.Y } }, Vector2.Zero));
            return ForLayers(items);
        }

        /// <summary>True for moving action layers whose outline is drawn dynamically at their live pose rather than baked into the static silhouette.</summary>
        public static bool IsDynamicMotion(GraphPartMotion motion)
            => motion == GraphPartMotion.SlingSwivel
               || motion == GraphPartMotion.BoltCarrier
               || motion == GraphPartMotion.BoltHandle
               || motion == GraphPartMotion.ChargingHandle
               || motion == GraphPartMotion.Lever
               || motion == GraphPartMotion.Hammer
               || motion == GraphPartMotion.GripSafety
               || motion == GraphPartMotion.TiltingBarrel
               || motion == GraphPartMotion.FoldingSight
               || motion == GraphPartMotion.BipodLeg;

        /// <summary>
        /// Outline of one dynamic moving layer (bolt, lifted bolt, op-rod, lever, hammer, charging handle, sling swivel)
        /// at rest, unshifted: <see cref="Silhouette.center"/> is the layer's centre, so it is drawn at the layer's live centre and angle.
        /// </summary>
        public static Silhouette ForDynamicLayer(GraphPartLayer layer)
        {
            if (swivelCache.TryGetValue(layer, out Silhouette known)) return known;
            var own = new List<(GraphPartLayer, Vector2)> { (layer, Vector2.Zero) };
            Silhouette built = Build(own, includeDynamic: true);
            swivelCache[layer] = built;
            return built;
        }

        /// <summary>Alias for <see cref="ForDynamicLayer"/>.</summary>
        public static Silhouette ForSwivel(GraphPartLayer layer) => ForDynamicLayer(layer);

        /// <summary>Outline of the given layers placed at their part shifts (cached by layers and placement).</summary>
        public static Silhouette ForLayers(List<(GraphPartLayer layer, Vector2 shift)> layers)
        {
            var key = new StringBuilder();
            foreach ((GraphPartLayer layer, Vector2 shift) in layers)
            {
                key.Append(layer.texPath).Append('@').Append(layer.offset.Value.X + shift.X).Append(',').Append(layer.offset.Value.Y + shift.Y)
                    .Append('#').Append(layer.size.Value.X).Append(',').Append(layer.size.Value.Y)
                    .Append('^').Append(layer.rotation);
                if (layer.sourceRect != null)
                    key.Append('[').Append(layer.sourceRect.x).Append(',').Append(layer.sourceRect.y).Append(',')
                        .Append(layer.sourceRect.w).Append(',').Append(layer.sourceRect.h).Append(']');
                key.Append('|');
            }
            string signature = key.ToString();
            Silhouette result;
            if (!cache.TryGetValue(signature, out result))
            {
                result = Build(layers);
                cache[signature] = result;
            }
            return result;
        }

        /// <summary>
        /// Splits the outline for a clip: slots it moves (and the parts they position), its <c>spare:</c> copies and,
        /// when it works the charging handle, the handle's layers get their own silhouettes; the rest stays one outline.
        /// </summary>
        public static ClipOutline ForClip(GraphWeaponAssembly assembly, GraphWeaponAnimDef def)
        {
            Dictionary<GraphWeaponAnimDef, ClipOutline> byDef = clipCache.GetOrCreateValue(assembly);
            if (byDef.TryGetValue(def, out ClipOutline result)) return result;
            var movedSlots = new HashSet<string>();
            var spareSlots = new HashSet<string>();
            bool launcher = false;
            foreach (GraphAnimTrack track in def.tracks)
            {
                if (track.target.StartsWith("slot:")) movedSlots.Add(track.target.Substring(5));
                else if (track.target.StartsWith("spare:")) spareSlots.Add(track.target.Substring(6));
                else if (track.target == "pose" && track.channel == "launcher") launcher = true;
            }
            result = new ClipOutline();
            var still = new List<(GraphPartLayer, Vector2)>();
            foreach (GraphPartNode node in assembly.Supported)
            {
                bool moved = MovesWith(node, movedSlots);
                var own = new List<(GraphPartLayer, Vector2)>();
                var launcherLayers = new List<(GraphPartLayer, Vector2)>();
                foreach (GraphPartLayer layer in node.def.layers)
                {
                    if (IsDynamicMotion(layer.motion)) continue; // Outlined live at its animated pose by ForDynamicLayer.
                    if (launcher && layer.motion == GraphPartMotion.LauncherBarrel) launcherLayers.Add((layer, node.shift));
                    else if (moved) own.Add((layer, node.shift));
                    else still.Add((layer, node.shift));
                }
                if (own.Count > 0) AddPart(result, own, node, ClipPartKind.Slot);
                if (launcherLayers.Count > 0) AddPart(result, launcherLayers, node, ClipPartKind.LauncherBarrel);
                if (spareSlots.Contains(node.def.slot))
                {
                    var spare = new List<(GraphPartLayer, Vector2)>();
                    foreach (GraphPartLayer layer in node.def.layers) spare.Add((layer, node.shift));
                    AddPart(result, spare, node, ClipPartKind.Spare);
                }
            }
            result.still = still.Count > 0 ? ForLayers(still) : null;
            byDef[def] = result;
            return result;
        }

        private static void AddPart(ClipOutline outline, List<(GraphPartLayer, Vector2)> layers, GraphPartNode node, ClipPartKind kind)
        {
            Silhouette silhouette = ForLayers(layers);
            if (silhouette != null) outline.parts.Add(new ClipPart { silhouette = silhouette, node = node, kind = kind });
        }

        /// <summary>True when the node or one of its positioning parents is in <paramref name="slots"/>.</summary>
        private static bool MovesWith(GraphPartNode node, HashSet<string> slots)
        {
            for (int depth = 0; node != null && depth < 32; depth++)
            {
                if (slots.Contains(node.def.slot)) return true;
                GraphPartNode parent = null;
                foreach (GraphLinkState link in node.links)
                    if (link.link.positions) parent = link.provider;
                node = parent;
            }
            return false;
        }

        private static Silhouette Build(List<(GraphPartLayer layer, Vector2 shift)> layers, bool includeDynamic = false)
        {
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach ((GraphPartLayer layer, Vector2 shift) in layers)
            {
                if (IsDynamicMotion(layer.motion) && !includeDynamic) continue;
                if (MathF.Abs(layer.rotation) >= 0.01f)
                {
                    Vector2 c = layer.offset.Value + shift + layer.size.Value * 0.5f;
                    float rad = layer.rotation * (MathF.PI / 180f);
                    float cos = MathF.Abs(MathF.Cos(rad)), sin = MathF.Abs(MathF.Sin(rad));
                    Vector2 half = new Vector2((layer.size.x * cos + layer.size.y * sin) * 0.5f,
                        (layer.size.x * sin + layer.size.y * cos) * 0.5f);
                    min = Vector2.Min(min, c - half);
                    max = Vector2.Max(max, c + half);
                }
                else
                {
                    min = Vector2.Min(min, layer.offset.Value + shift);
                    max = Vector2.Max(max, layer.offset.Value + shift + layer.size.Value);
                }
            }
            if (min.X > max.X) return null;
            int width = (int)MathF.Ceiling((max.X - min.X) * Scale) + Padding * 2;
            int height = (int)MathF.Ceiling((max.Y - min.Y) * Scale) + Padding * 2;
            // Layer images are read over the next frames; the silhouette is then painted and grown in the background.
            var placed = new List<(GraphPartLayer layer, Vector2 shift)>(layers);
            var alphas = new byte[placed.Count][];
            var silhouette = new Silhouette { center = (min + max) * 0.5f, sizeCells = new Vector2(width, height) / 1024f };
            GraphDeferredTexture.Request(Paint, width, height, "HDG_GraphOutline", material => silhouette.material = material, alphas.Length, Read);
            return silhouette;

            void Read(int n)
            {
                GraphPartLayer layer = placed[n].layer;
                alphas[n] = LayerAlpha(layer.texPath, Math.Max(1, (int)MathF.Round(layer.size.x * Scale)),
                    Math.Max(1, (int)MathF.Round(layer.size.y * Scale)), layer.sourceRect);
            }

            Color32[] Paint()
            {
                var mask = new byte[width * height];
                for (int n = 0; n < placed.Count; n++)
                    {
                        (GraphPartLayer layer, Vector2 shift) = placed[n];
                        if (IsDynamicMotion(layer.motion) && !includeDynamic) continue;
                        int w = Math.Max(1, (int)MathF.Round(layer.size.x * Scale));
                        int h = Math.Max(1, (int)MathF.Round(layer.size.y * Scale));
                        byte[] alpha = alphas[n];
                        if (alpha == null) continue;
                        if (MathF.Abs(layer.rotation) >= 0.01f)
                        {
                            float rad = layer.rotation * (MathF.PI / 180f);
                            float cos = MathF.Cos(rad), sin = MathF.Sin(rad);
                            Vector2 center = (layer.offset.Value + shift + layer.size.Value * 0.5f - min) * Scale + new Vector2(Padding, Padding);
                            float halfW = w * 0.5f, halfH = h * 0.5f;
                            float reachX = halfW * MathF.Abs(cos) + halfH * MathF.Abs(sin) + 1f;
                            float reachY = halfW * MathF.Abs(sin) + halfH * MathF.Abs(cos) + 1f;
                            int x0 = Math.Max(0, (int)MathF.Floor(center.X - reachX));
                            int x1 = Math.Min(width - 1, (int)MathF.Ceiling(center.X + reachX));
                            int y0 = Math.Max(0, (int)MathF.Floor(center.Y - reachY));
                            int y1 = Math.Min(height - 1, (int)MathF.Ceiling(center.Y + reachY));
                            for (int y = y0; y <= y1; y++)
                            {
                                int row = y * width;
                                float dy = y + 0.5f - center.Y;
                                for (int x = x0; x <= x1; x++)
                                {
                                    float dx = x + 0.5f - center.X;
                                    float lx = dx * cos + dy * sin + halfW;
                                    float ly = -dx * sin + dy * cos + halfH;
                                    int sx = (int)MathF.Floor(lx), sy = (int)MathF.Floor(ly);
                                    if (sx < 0 || sy < 0 || sx >= w || sy >= h) continue;
                                    byte a = alpha[(h - 1 - sy) * w + sx];
                                    if (a > mask[row + x]) mask[row + x] = a;
                                }
                            }
                            continue;
                        }
                        Vector2 corner = (layer.offset.Value + shift - min) * Scale;
                        int gx0 = (int)MathF.Round(corner.X) + Padding, gy0 = (int)MathF.Round(corner.Y) + Padding;
                        for (int y = 0; y < h; y++)
                        {
                            // Readback rows start at the bottom of the image; the mask's start at the top.
                            int row = (gy0 + y) * width, source = (h - 1 - y) * w;
                            for (int x = 0; x < w; x++)
                                if (alpha[source + x] > mask[row + gx0 + x]) mask[row + gx0 + x] = alpha[source + x];
                        }
                    }

                float[] distance = DistanceOutside(mask, width, height);
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        float d = distance[y * width + x];
                        byte a = (byte)(Mathf.Clamp01(Radius + 0.5f - d) * 255f);
                        pixels[y * width + x] = new Color32(0, 0, 0, a);
                    }
                return pixels;
            }
        }

        /// <summary>
        /// Distance in pixels from each pixel to the nearest half-opaque mask pixel (two-pass
        /// chamfer 3-4, exact enough for a 16 px outline).
        /// </summary>
        internal static float[] DistanceOutside(byte[] mask, int width, int height)
        {
            const int Straight = 3, Diagonal = 4;
            int infinity = (width + height) * Diagonal;
            var d = new int[mask.Length];
            for (int i = 0; i < mask.Length; i++) d[i] = mask[i] >= 128 ? 0 : infinity;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x, v = d[i];
                    if (v == 0) continue;
                    if (x > 0) v = Math.Min(v, d[i - 1] + Straight);
                    if (y > 0)
                    {
                        v = Math.Min(v, d[i - width] + Straight);
                        if (x > 0) v = Math.Min(v, d[i - width - 1] + Diagonal);
                        if (x < width - 1) v = Math.Min(v, d[i - width + 1] + Diagonal);
                    }
                    d[i] = v;
                }
            for (int y = height - 1; y >= 0; y--)
                for (int x = width - 1; x >= 0; x--)
                {
                    int i = y * width + x, v = d[i];
                    if (v == 0) continue;
                    if (x < width - 1) v = Math.Min(v, d[i + 1] + Straight);
                    if (y < height - 1)
                    {
                        v = Math.Min(v, d[i + width] + Straight);
                        if (x < width - 1) v = Math.Min(v, d[i + width + 1] + Diagonal);
                        if (x > 0) v = Math.Min(v, d[i + width - 1] + Diagonal);
                    }
                    d[i] = v;
                }
            var result = new float[d.Length];
            for (int i = 0; i < d.Length; i++) result[i] = d[i] / (float)Straight;
            return result;
        }

        /// <summary>
        /// Layer alpha resampled to <paramref name="width"/>×<paramref name="height"/>, rows bottom-up.
        /// Game textures are not CPU-readable, so they are copied through a render texture.
        /// </summary>
        internal static byte[] LayerAlpha(string texPath, int width, int height, GraphRect sourceRect = null)
        {
            string key = sourceRect == null
                ? texPath + "@" + width + "x" + height
                : $"{texPath}@{width}x{height}[{sourceRect.x:0.#},{sourceRect.y:0.#},{sourceRect.w:0.#},{sourceRect.h:0.#}]";
            byte[] alpha;
            if (alphaCache.TryGetValue(key, out alpha)) return alpha;
            Texture2D texture = ContentFinder<Texture2D>.Get(texPath, false);
            if (texture == null) return null;
            if (sourceRect != null && texture.width > 0 && texture.height > 0)
            {
                byte[] full = LayerAlpha(texPath, texture.width, texture.height);
                if (full == null) return null;
                int tw = texture.width, th = texture.height;
                alpha = new byte[width * height];
                for (int y = 0; y < height; y++)
                {
                    // Both full and alpha rows are bottom-up; sourceRect is top-down.
                    float topY = sourceRect.y + (height - 1 - y + 0.5f) * sourceRect.h / height;
                    int sy = Math.Clamp(th - 1 - (int)MathF.Floor(topY), 0, th - 1);
                    for (int x = 0; x < width; x++)
                    {
                        int sx = Math.Clamp((int)MathF.Floor(sourceRect.x + (x + 0.5f) * sourceRect.w / width), 0, tw - 1);
                        alpha[y * width + x] = full[sy * tw + sx];
                    }
                }
                alphaCache[key] = alpha;
                return alpha;
            }
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D copy = null;
            try
            {
                temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                Graphics.Blit(texture, temporary);
                RenderTexture.active = temporary;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Waylith.Math.Rect(0f, 0f, width, height).ToGame(), 0, 0, false);
                UnityEngine.Color32[] pixels = copy.GetPixels32();
                alpha = new byte[pixels.Length];
                for (int i = 0; i < pixels.Length; i++) alpha[i] = pixels[i].a;
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
            alphaCache[key] = alpha;
            return alpha;
        }
    }
}
