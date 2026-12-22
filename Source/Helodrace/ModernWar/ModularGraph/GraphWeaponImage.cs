using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;
using Waylith.Graphics.Textures;
using Color32 = Waylith.Math.Color32;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// The assembled look of a graph rifle at rest as one picture: its part layers and the generated outline composed at map
    /// resolution, square and centred on the frame's reference centre like the item texture. It is the rifle's item icon, the
    /// icon of its fire command and its picture on the ground. A picture is composed when a rifle's part assembly is first
    /// shown and then kept for that assembly, so it is composed again only after parts change, a save loads or a rifle is made
    /// (each replaces <see cref="CompGraphModularWeapon.Assembly"/>). Rifles built alike share one picture. Nothing is saved.
    /// Composing runs in the background over a few frames; until it is done the rifle shows its item texture.
    /// </summary>
    public static class GraphWeaponImage
    {
        /// <summary>Picture pixels per map cell, the resolution of item textures and of <see cref="GraphWeaponOutline"/>.</summary>
        public const int PixelsPerCell = 1024;
        private const int MaxPixels = 2048;
        /// <summary>Pictures kept beyond those of rifles still in the game, for builds tried and discarded.</summary>
        private const int SpareCapacity = 12;

        public sealed class Image
        {
            /// <summary>The picture, for icons (the game's GUI and command icons take this type).</summary>
            public UnityEngine.Texture2D texture;
            /// <summary>The picture as a map material.</summary>
            public UnityEngine.Material material;
            /// <summary>Width and height of the picture in map cells (at least one cell, like the item texture).</summary>
            public float sizeCells;
            internal string signature;
            internal long used;
            internal bool released;
            internal readonly List<System.WeakReference<CompGraphModularWeapon>> users = new List<System.WeakReference<CompGraphModularWeapon>>();
        }

        private sealed class Entry
        {
            public Image image;
            /// <summary>The picture being composed for this assembly; <see cref="image"/> is null until it is done.</summary>
            public Composition pending;
        }

        /// <summary>A picture on its way: part textures are read on the main thread, painted in the background, uploaded on the main thread.</summary>
        private sealed class Composition
        {
            public string signature;
            public List<Layer> layers;
            public Canvas canvas;
            /// <summary>Pixels of part textures not resampled before, by texture path.</summary>
            public readonly Dictionary<string, Pixels> read = new Dictionary<string, Pixels>();
            public int nextLayer;
            public GraphBackground.Work<Picture> painting;
            public readonly List<(Entry entry, System.WeakReference<CompGraphModularWeapon> user)> waiting = new List<(Entry, System.WeakReference<CompGraphModularWeapon>)>();
        }

        private struct Canvas
        {
            public int size;
            public float sizeCells, scale, left, top;
        }

        /// <summary>A part texture's pixels, unpacked on the thread that paints.</summary>
        private sealed class Pixels
        {
            public Func<Color32[]> unpack;
            public int width, height;
            private Color32[] colors;
            public Color32[] Colors => colors ??= unpack();
        }

        private sealed class Source
        {
            // Premultiplied RGBA resampled to the picture's scale, rows top-down.
            public float[] pixels;
            public int width, height;
        }

        private struct Layer
        {
            public string texPath;
            public float shade;
            public Vector2 center, size;
            public float angle;
            public GraphRect sourceRect;
        }

        private static readonly ConditionalWeakTable<GraphWeaponAssembly, Entry> byAssembly = new ConditionalWeakTable<GraphWeaponAssembly, Entry>();
        private static readonly Dictionary<string, Image> bySignature = new Dictionary<string, Image>();
        private static readonly ConcurrentDictionary<string, Source> sources = new ConcurrentDictionary<string, Source>();
        private static readonly List<Composition> compositions = new List<Composition>();
        /// <summary>Main-thread time a frame may spend reading part textures for pictures.</summary>
        private const double ReadMillisecondsPerFrame = 3.0;
        private static long clock;
        private static bool reportedFailure;

        /// <summary>The rifle's picture; null while it is being composed after its parts last changed, or if it cannot be composed.</summary>
        public static Image For(CompGraphModularWeapon comp)
        {
            if (comp?.Frame == null) return null;
            GraphWeaponAssembly assembly = comp.Assembly;
            if (byAssembly.TryGetValue(assembly, out Entry known) && known.image?.released != true)
            {
                if (known.image != null) known.image.used = ++clock;
                return known.image;
            }
            var entry = new Entry();
            byAssembly.AddOrUpdate(assembly, entry);
            try
            {
                List<Layer> layers = Collect(comp, out string signature);
                if (layers == null) return null;
                if (bySignature.TryGetValue(signature, out Image shared))
                {
                    Show(entry, shared, comp);
                    return shared;
                }
                Composition composition = compositions.Find(c => c.signature == signature);
                if (composition == null)
                {
                    composition = new Composition { signature = signature, layers = layers, canvas = Measure(layers, GraphWeaponWorldRenderer.ReferenceCenter(comp.Frame)) };
                    compositions.Add(composition);
                }
                entry.pending = composition;
                composition.waiting.Add((entry, new System.WeakReference<CompGraphModularWeapon>(comp)));
            }
            catch (Exception ex)
            {
                ReportFailure(ex);
            }
            return null;
        }

        /// <summary>The rifle's picture, finished on the spot if it is still being composed.</summary>
        public static Image ForNow(CompGraphModularWeapon comp)
        {
            Image image = For(comp);
            if (image != null || comp?.Frame == null || !byAssembly.TryGetValue(comp.Assembly, out Entry entry) || entry.pending == null) return image;
            Composition composition = entry.pending;
            while (!ReadNext(composition)) { }
            Finish(composition);
            return entry.image;
        }

        /// <summary>Advances the pictures being composed: a little reading and at most one upload each frame.</summary>
        internal static void CollectFinished()
        {
            if (compositions.Count == 0) return;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            Composition finished = null;
            foreach (Composition composition in compositions)
            {
                if (composition.painting != null)
                {
                    if (finished == null && (composition.painting.Done || composition.painting.Failed)) finished = composition;
                    continue;
                }
                while (System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds < ReadMillisecondsPerFrame)
                    if (ReadNext(composition)) break;
            }
            if (finished != null) Finish(finished);
        }

        /// <summary>Reads the next part texture not seen before; true once all are read and painting has started.</summary>
        private static bool ReadNext(Composition composition)
        {
            while (composition.nextLayer < composition.layers.Count)
            {
                Layer layer = composition.layers[composition.nextLayer++];
                if (sources.ContainsKey(SourceKey(layer, composition.canvas.scale)) || composition.read.ContainsKey(layer.texPath)) continue;
                composition.read[layer.texPath] = Read(layer.texPath);
                return false;
            }
            composition.painting ??= GraphBackground.Start(() =>
            {
                Picture picture = Paint(composition.layers, composition.canvas, composition.read);
                picture.levels = GraphDeferredTexture.Encode(picture.pixels, picture.size, picture.size);
                return picture;
            });
            return true;
        }

        private static void Finish(Composition composition)
        {
            compositions.Remove(composition);
            Image image = null;
            try
            {
                image = Upload(composition.painting.Result(), composition.signature);
            }
            catch (Exception ex)
            {
                ReportFailure(ex);
            }
            foreach ((Entry entry, System.WeakReference<CompGraphModularWeapon> user) in composition.waiting)
            {
                entry.pending = null;
                if (image == null || !user.TryGetTarget(out CompGraphModularWeapon comp)) continue;
                Show(entry, image, comp);
                // A rifle on the ground was printed with its item texture meanwhile.
                if (comp.parent.Spawned && comp.parent.Map.listerThings.Contains(comp.parent)) comp.parent.DirtyMapMesh(comp.parent.Map);
            }
        }

        private static void Show(Entry entry, Image image, CompGraphModularWeapon comp)
        {
            entry.image = image;
            image.used = ++clock;
            image.users.Add(new System.WeakReference<CompGraphModularWeapon>(comp));
        }

        private static void ReportFailure(Exception ex)
        {
            if (reportedFailure) return;
            reportedFailure = true;
            Log.Warning("[Helodrace] Graph rifle picture could not be composed; using the item texture. " + ex);
        }

        private static Image Upload(Picture picture, string signature)
        {
            UnityEngine.Texture2D texture = GraphDeferredTexture.Upload(picture.levels, picture.size, picture.size, "HDG_GraphRifle");
            var image = new Image
            {
                texture = texture,
                material = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderDatabase.Transparent)),
                sizeCells = picture.sizeCells,
                signature = signature,
            };
            Trim();
            bySignature[signature] = image;
            return image;
        }

        /// <summary>Composed pixels of a picture, rows top-down like the engine texture's.</summary>
        public sealed class Picture
        {
            public Color32[] pixels;
            public int size;
            public float sizeCells;
            /// <summary>The pixels with mipmaps, ready to upload.</summary>
            internal byte[][] levels;
        }

        /// <summary>The rifle's picture as pixels, composed afresh (for checks; the game uses <see cref="For"/>).</summary>
        public static Picture PaintFor(CompGraphModularWeapon comp)
        {
            List<Layer> layers = comp?.Frame == null ? null : Collect(comp, out _);
            if (layers == null) return null;
            var composition = new Composition { layers = layers, canvas = Measure(layers, GraphWeaponWorldRenderer.ReferenceCenter(comp.Frame)) };
            while (!ReadNext(composition)) { }
            return composition.painting.Result();
        }

        /// <summary>Gathers the rifle's part layers at rest and the build's signature; null with no layers.</summary>
        private static List<Layer> Collect(CompGraphModularWeapon comp, out string signature)
        {
            signature = null;
            var layers = new List<Layer>();
            foreach (GraphWeaponWorldRenderer.Placed item in GraphWeaponWorldRenderer.PlaceParts(comp))
                layers.Add(new Layer { texPath = item.layer.texPath, shade = item.layer.shade, center = item.center, size = item.size, angle = item.angle, sourceRect = item.layer.sourceRect });
            if (layers.Count == 0) return null;
            var key = new StringBuilder(comp.Frame.defName);
            foreach (Layer layer in layers)
            {
                key.Append('|').Append(layer.texPath).Append('@').Append(Number(layer.center.X)).Append(',').Append(Number(layer.center.Y))
                    .Append('#').Append(Number(layer.size.X)).Append(',').Append(Number(layer.size.Y))
                    .Append('^').Append(Number(layer.angle)).Append('*').Append(Number(layer.shade));
                if (layer.sourceRect != null)
                    key.Append('[').Append(Number(layer.sourceRect.x)).Append(',').Append(Number(layer.sourceRect.y))
                        .Append(',').Append(Number(layer.sourceRect.w)).Append(',').Append(Number(layer.sourceRect.h)).Append(']');
            }
            signature = key.ToString();
            return layers;
        }

        /// <summary>The square canvas that holds the layers around <paramref name="reference"/>.</summary>
        private static Canvas Measure(List<Layer> layers, Vector2 reference)
        {
            // Square around the reference centre, wide enough for every layer (turned) and the outline.
            float outlineCanvas = GraphWeaponOutline.Radius / GraphWeaponOutline.Scale;
            float half = 0f;
            foreach (Layer layer in layers)
            {
                float radians = layer.angle * (MathF.PI / 180f);
                float cos = MathF.Abs(MathF.Cos(radians)), sin = MathF.Abs(MathF.Sin(radians));
                float extentX = (layer.size.X * cos + layer.size.Y * sin) * 0.5f;
                float extentY = (layer.size.X * sin + layer.size.Y * cos) * 0.5f;
                half = MathF.Max(half, MathF.Abs(layer.center.X - reference.X) + extentX);
                half = MathF.Max(half, MathF.Abs(layer.center.Y - reference.Y) + extentY);
            }
            half += outlineCanvas + 2f;
            float sizeCells = MathF.Max(1f, 2f * half * GraphWeaponWorldRenderer.CellsPerPixel);
            int size = Math.Min(MaxPixels, (int)MathF.Ceiling(sizeCells * PixelsPerCell));
            // Picture pixels per source canvas pixel (0.4 unless a very long rifle hits MaxPixels).
            float scale = size / (sizeCells / GraphWeaponWorldRenderer.CellsPerPixel);
            return new Canvas { size = size, sizeCells = sizeCells, scale = scale, left = reference.X - size * 0.5f / scale, top = reference.Y - size * 0.5f / scale };
        }

        /// <summary>Composes the layers. Runs on another thread, from pixels already read.</summary>
        private static Picture Paint(List<Layer> layers, Canvas canvas, Dictionary<string, Pixels> read)
        {
            int size = canvas.size;
            float scale = canvas.scale;
            // Premultiplied colour, rows top-down like the canvas.
            var color = new float[size * size * 4];
            foreach (Layer layer in layers)
            {
                Source source = Resampled(layer, scale, read);
                if (source != null) Draw(color, size, source, layer, scale, canvas.left, canvas.top);
            }

            // The outline: black grown around the composed silhouette, under the parts.
            var mask = new byte[size * size];
            for (int i = 0; i < mask.Length; i++) mask[i] = (byte)Math.Clamp((int)(color[i * 4 + 3] * 255f + 0.5f), 0, 255);
            float[] distance = GraphWeaponOutline.DistanceOutside(mask, size, size);
            float radius = GraphWeaponOutline.Radius * scale / GraphWeaponOutline.Scale;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float outline = Math.Clamp(radius + 0.5f - distance[i], 0f, 1f);
                    float a = color[i * 4 + 3];
                    float alpha = a + outline * (1f - a);
                    if (alpha <= 0f) continue;
                    pixels[i] = new Color32(Byte(color[i * 4] / alpha), Byte(color[i * 4 + 1] / alpha), Byte(color[i * 4 + 2] / alpha), Byte(alpha));
                }
            return new Picture { pixels = pixels, size = size, sizeCells = canvas.sizeCells };
        }

        private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static byte Byte(float value) => (byte)Math.Clamp((int)(value * 255f + 0.5f), 0, 255);

        /// <summary>Source-over of one layer, turned clockwise on screen by its angle about its centre.</summary>
        private static void Draw(float[] color, int size, Source source, Layer layer, float scale, float canvasLeft, float canvasTop)
        {
            float radians = layer.angle * (MathF.PI / 180f);
            float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
            Vector2 center = (layer.center - new Vector2(canvasLeft, canvasTop)) * scale;
            Vector2 extent = layer.size * scale * 0.5f;
            float reach = extent.Length() + 1f;
            int x0 = Math.Max(0, (int)MathF.Floor(center.X - reach)), x1 = Math.Min(size - 1, (int)MathF.Ceiling(center.X + reach));
            int y0 = Math.Max(0, (int)MathF.Floor(center.Y - reach)), y1 = Math.Min(size - 1, (int)MathF.Ceiling(center.Y + reach));
            float stepX = source.width / (layer.size.X * scale), stepY = source.height / (layer.size.Y * scale);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - center.X, dy = y + 0.5f - center.Y;
                    // Back into the layer's own (unturned) frame.
                    float lx = dx * cos + dy * sin, ly = -dx * sin + dy * cos;
                    float sx = (lx + extent.X) * stepX - 0.5f, sy = (ly + extent.Y) * stepY - 0.5f;
                    if (sx < -1f || sy < -1f || sx > source.width || sy > source.height) continue;
                    Sample(source, sx, sy, out float r, out float g, out float b, out float a);
                    if (a <= 0f) continue;
                    int i = (y * size + x) * 4;
                    float keep = 1f - a;
                    color[i] = r * layer.shade + color[i] * keep;
                    color[i + 1] = g * layer.shade + color[i + 1] * keep;
                    color[i + 2] = b * layer.shade + color[i + 2] * keep;
                    color[i + 3] = a + color[i + 3] * keep;
                }
        }

        /// <summary>Bilinear sample of premultiplied pixels; outside the image is transparent.</summary>
        private static void Sample(Source source, float sx, float sy, out float r, out float g, out float b, out float a)
        {
            int ix = (int)MathF.Floor(sx), iy = (int)MathF.Floor(sy);
            float fx = sx - ix, fy = sy - iy;
            r = g = b = a = 0f;
            for (int j = 0; j < 2; j++)
                for (int k = 0; k < 2; k++)
                {
                    int px = ix + k, py = iy + j;
                    if (px < 0 || py < 0 || px >= source.width || py >= source.height) continue;
                    float w = (k == 0 ? 1f - fx : fx) * (j == 0 ? 1f - fy : fy);
                    int i = (py * source.width + px) * 4;
                    r += source.pixels[i] * w;
                    g += source.pixels[i + 1] * w;
                    b += source.pixels[i + 2] * w;
                    a += source.pixels[i + 3] * w;
                }
        }

        private static (int width, int height) ResampledSize(Layer layer, float scale)
            => (Math.Max(1, (int)MathF.Round(layer.size.X * scale)), Math.Max(1, (int)MathF.Round(layer.size.Y * scale)));

        private static string SourceKey(Layer layer, float scale)
        {
            (int width, int height) = ResampledSize(layer, scale);
            GraphRect sourceRect = layer.sourceRect;
            return sourceRect == null
                ? layer.texPath + "@" + width + "x" + height
                : $"{layer.texPath}@{width}x{height}[{sourceRect.x:0.#},{sourceRect.y:0.#},{sourceRect.w:0.#},{sourceRect.h:0.#}]";
        }

        /// <summary>A part texture's pixels; null if it has none. Main thread only.</summary>
        private static Pixels Read(string texPath)
        {
            Waylith.Rendering.Texture2D core = ContentFinder<UnityEngine.Texture2D>.Get(texPath, false)?.CoreTexture;
            if (core == null) return null;
            var pixels = new Pixels { width = core.width, height = core.height };
            TexturePixelData data = core.EnsureCpuData();
            byte[] top = data?.Levels?.Length > 0 ? data.Levels[0] : null;
            if (top == null)
            {
                Color32[] colors = core.GetPixels32();
                pixels.unpack = () => colors;
                return pixels;
            }
            // The engine may drop its own data at any time, so a copy (compressed as it is) is unpacked in the background.
            var copy = new TexturePixelData(1, 1, data.Format, data.Linear, 1, true, 1);
            copy.Replace(data.Width, data.Height, data.Format, new[] { (byte[])top.Clone() }, 1, data.Linear);
            copy.Swizzle = data.Swizzle;
            copy.AlphaIsPremultiplied = data.AlphaIsPremultiplied;
            pixels.unpack = () =>
            {
                Color32[] colors = copy.GetPixels32();
                copy.Release();
                return colors;
            };
            return pixels;
        }

        /// <summary>A layer's texture box-filtered to its size on the canvas, premultiplied; kept for other pictures.</summary>
        private static Source Resampled(Layer layer, float scale, Dictionary<string, Pixels> textures)
        {
            string key = SourceKey(layer, scale);
            if (sources.TryGetValue(key, out Source known)) return known;
            (int width, int height) = ResampledSize(layer, scale);
            GraphRect sourceRect = layer.sourceRect;
            Source result = null;
            if (textures.TryGetValue(layer.texPath, out Pixels texture) && texture != null)
            {
                Color32[] read = texture.Colors;
                int tw = texture.width, th = texture.height;
                if (read != null && read.Length == tw * th)
                {
                    int rx = sourceRect != null ? Math.Clamp((int)MathF.Round(sourceRect.x), 0, tw - 1) : 0;
                    int ry = sourceRect != null ? Math.Clamp((int)MathF.Round(sourceRect.y), 0, th - 1) : 0;
                    int rw = sourceRect != null ? Math.Clamp((int)MathF.Round(sourceRect.w), 1, tw - rx) : tw;
                    int rh = sourceRect != null ? Math.Clamp((int)MathF.Round(sourceRect.h), 1, th - ry) : th;
                    result = new Source { width = width, height = height, pixels = new float[width * height * 4] };
                    for (int y = 0; y < height; y++)
                    {
                        int sy0 = ry + y * rh / height, sy1 = Math.Max(sy0 + 1, ry + (y + 1) * rh / height);
                        for (int x = 0; x < width; x++)
                        {
                            int sx0 = rx + x * rw / width, sx1 = Math.Max(sx0 + 1, rx + (x + 1) * rw / width);
                            float r = 0f, g = 0f, b = 0f, a = 0f;
                            for (int v = sy0; v < sy1; v++)
                            {
                                // Engine texture rows go top-down.
                                int row = v * tw;
                                for (int u = sx0; u < sx1; u++)
                                {
                                    Color32 p = read[row + u];
                                    float pa = p.a / 255f;
                                    r += p.r / 255f * pa;
                                    g += p.g / 255f * pa;
                                    b += p.b / 255f * pa;
                                    a += pa;
                                }
                            }
                            float n = (sx1 - sx0) * (sy1 - sy0);
                            int i = (y * width + x) * 4;
                            result.pixels[i] = r / n;
                            result.pixels[i + 1] = g / n;
                            result.pixels[i + 2] = b / n;
                            result.pixels[i + 3] = a / n;
                        }
                    }
                }
            }
            sources[key] = result;
            return result;
        }

        /// <summary>
        /// Releases the least recently used pictures that no rifle still in the game shows, beyond
        /// <see cref="SpareCapacity"/>, so builds tried at the bench and discarded do not pile up.
        /// </summary>
        private static void Trim()
        {
            var idle = new List<Image>();
            foreach (Image image in bySignature.Values)
            {
                image.users.RemoveAll(user => !user.TryGetTarget(out CompGraphModularWeapon comp)
                    || !byAssembly.TryGetValue(comp.Assembly, out Entry entry) || entry.image != image);
                if (image.users.Count == 0) idle.Add(image);
            }
            if (idle.Count < SpareCapacity) return;
            idle.Sort((a, b) => a.used.CompareTo(b.used));
            for (int i = 0; i <= idle.Count - SpareCapacity; i++)
            {
                Image image = idle[i];
                image.released = true;
                bySignature.Remove(image.signature);
                image.texture.CoreTexture.Dispose();
            }
        }
    }

    /// <summary>
    /// Item icons of a graph rifle show its current build: gear and inventory tabs, trade, the colonist bar, and the fire
    /// command, which draws its weapon (its owner thing) through
    /// <see cref="Widgets.ThingIcon(UnityEngine.Rect, Thing, float, Rot4?, bool, float, bool)"/>. Scale, proportions and
    /// colour of the item icon are otherwise kept.
    /// </summary>
    [HarmonyPatch(typeof(Widgets), nameof(Widgets.GetIconFor), new Type[] { typeof(Thing), typeof(UnityEngine.Vector2), typeof(Rot4?), typeof(bool),
        typeof(float), typeof(float), typeof(UnityEngine.Vector2), typeof(UnityEngine.Color), typeof(UnityEngine.Material) },
        new ArgumentType[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal,
            ArgumentType.Out, ArgumentType.Out, ArgumentType.Out, ArgumentType.Out, ArgumentType.Out })]
    public static class Patch_GraphWeaponIcon
    {
        public static void Postfix(Thing thing, ref UnityEngine.Texture __result)
        {
            CompGraphModularWeapon comp = (thing as ThingWithComps)?.GetComp<CompGraphModularWeapon>();
            if (comp == null || __result != thing.def.uiIcon) return;
            UnityEngine.Texture2D icon = GraphWeaponImage.For(comp)?.texture;
            if (icon != null) __result = icon;
        }
    }
}
