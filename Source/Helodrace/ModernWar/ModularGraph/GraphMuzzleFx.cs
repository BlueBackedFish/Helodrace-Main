using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>One gas jet leaving a muzzle device port, in the rifle's side view.</summary>
    public sealed class GraphMuzzleJet
    {
        /// <summary>Degrees from the bore axis, counter-clockwise (90 = straight up).</summary>
        public float angle;
        public float strength = 0.5f;
    }

    /// <summary>How a muzzle device shapes the flash.</summary>
    public sealed class GraphMuzzleDevice
    {
        /// <summary>0 = bare muzzle, 1 = no visible flash.</summary>
        public float flashSuppression;
        /// <summary>Half-angle of the forward gas cone in degrees.</summary>
        public float coneSpread = 12f;
        public List<GraphMuzzleJet> jets = new List<GraphMuzzleJet>();
        /// <summary>Baffled devices (suppressors) trap gas: almost no flash, more smoke, a muffled report.</summary>
        public bool baffled;
        /// <summary>Muzzle brakes throw gas sideways: a harsher, louder report.</summary>
        public bool brake;
        /// <summary>Change in blast loudness at the shooter, in decibels (suppressors about -25).</summary>
        public float blastGainDb;

        public static readonly GraphMuzzleDevice Bare = new GraphMuzzleDevice { coneSpread = 14f };
    }

    /// <summary>The settings a muzzle effect is generated from, read from the installed parts.</summary>
    public sealed class GraphMuzzleSettings
    {
        public float barrelInches = 20f;
        public float gasSetting = 1f;
        public float energy = 1f;
        public GraphMuzzleDevice device = GraphMuzzleDevice.Bare;
        public bool blackPowder;

        /// <summary>
        /// Flash strength: unburnt powder grows as the barrel shortens, a device suppresses it,
        /// and opening the gas port bleeds a little pressure before the muzzle.
        /// </summary>
        public float Intensity
        {
            get
            {
                float barrel = MathF.Pow(20f / Mathf.Clamp(barrelInches, 7f, 26f), 1.3f);
                float gas = 1f - 0.15f * (gasSetting - 1f);
                return Mathf.Clamp(barrel * energy * gas * (1f - device.flashSuppression), 0.03f, 2.5f);
            }
        }

        /// <summary>Visible smoke per shot.</summary>
        public float Smoke
        {
            get
            {
                float barrel = MathF.Pow(20f / Mathf.Clamp(barrelInches, 7f, 26f), 0.8f);
                // Black powder leaves over half its mass as solid residue: a thick white cloud
                // even from a light load.
                if (blackPowder) return Mathf.Clamp(1.6f + 0.5f * barrel * energy, 1.6f, 2.2f);
                return Mathf.Clamp(0.3f + 0.35f * barrel * energy + (device.baffled ? 0.35f : 0f), 0.1f, 1.2f);
            }
        }

        /// <summary>Fireball after the jet leaves the muzzle; only strong, unsuppressed flashes make one.</summary>
        public float Fireball => Mathf.Clamp01((Intensity - 0.8f) * 1.4f) * (1f - device.flashSuppression);

        /// <summary>Flash image length in map cells (scaled with the wider flash canvas so 5.56 keeps its size while .458 never clips).</summary>
        public float FlashCells => (0.3f + 0.5f * Mathf.Min(Intensity, 2.5f)) * 1.6f;

        /// <summary>Smoke image size in map cells.</summary>
        public float SmokeCells => 0.7f + 0.5f * Smoke;

        public string Key
        {
            get
            {
                var key = string.Format(CultureInfo.InvariantCulture, "{0:0.0}|{1:0.0}|{2:0.00}|{3:0.00}|{4:0}|{5}|{6}",
                    barrelInches, gasSetting, energy, device.flashSuppression, device.coneSpread, device.baffled, blackPowder);
                foreach (GraphMuzzleJet jet in device.jets)
                    key += string.Format(CultureInfo.InvariantCulture, "|{0:0}:{1:0.00}", jet.angle, jet.strength);
                return key;
            }
        }

        public static GraphMuzzleSettings From(CompGraphModularWeapon comp)
            => From(comp.Frame, comp.Assembly, comp.GasSetting, comp.Ammo);

        /// <summary>Settings of any assembly, such as the one a catalog part would make.</summary>
        public static GraphMuzzleSettings From(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly, float gasSetting, Verse.ThingDef ammo)
        {
            var settings = new GraphMuzzleSettings { gasSetting = GraphWeaponPerformance.EffectiveGasSetting(assembly, gasSetting) };
            GraphCartridge cartridge = GraphAmmo.Adjust(frame?.cartridge, frame?.defaultAmmo, ammo);
            foreach (GraphPartNode node in assembly.Supported)
            {
                if (node.def.barrelLengthInches > 0f) settings.barrelInches = node.def.barrelLengthInches;
                if (node.def.cartridge != null) cartridge = node.def.cartridge;
            }
            settings.energy = cartridge?.energy ?? 1f;
            settings.blackPowder = cartridge?.blackPowder == true;
            settings.device = assembly.MuzzleDevice ?? GraphMuzzleDevice.Bare;
            return settings;
        }
    }

    /// <summary>
    /// Procedurally generated muzzle flash and smoke frames. Nothing is drawn by hand: each
    /// frame is computed from the settings (gas cone, device port jets, shock diamond,
    /// secondary fireball, noise turbulence) and cached per settings as a short frame
    /// sequence with several random variants.
    /// </summary>
    public static class GraphMuzzleFx
    {
        public const int FlashFrames = 6, SmokeFrames = 14, Variants = 3;
        public const int FlashWidth = 256, FlashHeight = 160, SmokeSize = 112;
        /// <summary>Coordinate span of the flash height (y in [-1, +1] gives generous headroom for .458 fireballs and 90-degree brake jets).</summary>
        private const float FlashCoordHeight = 2.0f;
        /// <summary>Where the muzzle sits in each image (fraction of width, height).</summary>
        public static readonly Vector2 FlashMuzzle = new Vector2(0.16f, 0.5f), SmokeMuzzle = new Vector2(0.18f, 0.42f);
        /// <summary>Seconds of game time each sequence lasts at normal speed.</summary>
        public const float FlashSeconds = 0.09f, SmokeSeconds = 1.4f;

        /// <summary>
        /// The frame sequences of one setting. Pixels are calculated in the background, one variant as soon as a gun aims and
        /// the others once a shot first uses them; each frame becomes a texture the first time it is drawn. While a variant
        /// is still being calculated its shots show the prepared one, so drawing never waits.
        /// </summary>
        public sealed class Set
        {
            public GraphMuzzleSettings settings;
            private readonly Sequence flash, smoke;

            public Set(GraphMuzzleSettings settings)
            {
                this.settings = settings;
                flash = new Sequence("HDG_MuzzleFlash", FlashWidth, FlashHeight, FlashFrames, ShaderDatabase.MoteGlow, (v, f) => RenderFlash(settings, v, f));
                smoke = new Sequence("HDG_MuzzleSmoke", SmokeSize, SmokeSize, SmokeFrames, ShaderDatabase.Transparent, (v, f) => RenderSmoke(settings, v, f));
            }

            /// <summary>Starts one variant of flash and smoke ahead of the first shot.</summary>
            public void Prepare()
            {
                if (settings.Intensity > MinimumFlash) flash.Start(0, false);
                smoke.Start(0, false);
            }

            /// <summary>A frame's texture, calculated on the spot if it is not ready.</summary>
            public Texture2D Flash(int variant, int frame) => flash.Now(variant, frame);
            public Texture2D Smoke(int variant, int frame) => smoke.Now(variant, frame);

            /// <summary>A frame's material for map drawing, or the closest finished one; clear while there is none.</summary>
            public Material FlashMaterial(int variant, int frame) => flash.Soon(variant, frame);
            public Material SmokeMaterial(int variant, int frame) => smoke.Soon(variant, frame);
        }

        /// <summary>Weaker flashes are not drawn.</summary>
        public const float MinimumFlash = 0.05f;
        /// <summary>Main-thread time one drawn frame may spend making textures; a frame over it shows the previous picture.</summary>
        private const double UploadMillisecondsPerFrame = 2.0;
        private static int uploadFrame = -1;
        private static double uploadSpent;

        /// <summary>Every variant of one effect of one setting.</summary>
        private sealed class Sequence
        {
            private readonly string name;
            private readonly int width, height, frames;
            private readonly Shader shader;
            private readonly Func<int, int, Color32[]> render;
            private readonly GraphBackground.Work<byte[][]>[,] pixels;
            private readonly Texture2D[,] textures;
            private readonly Material[,] materials;
            private readonly bool[] started = new bool[Variants], hurried = new bool[Variants], calculated = new bool[Variants];

            public Sequence(string name, int width, int height, int frames, Shader shader, Func<int, int, Color32[]> render)
            {
                this.name = name;
                this.width = width;
                this.height = height;
                this.frames = frames;
                this.shader = shader;
                this.render = render;
                pixels = new GraphBackground.Work<byte[][]>[Variants, frames];
                textures = new Texture2D[Variants, frames];
                materials = new Material[Variants, frames];
            }

            public void Start(int variant, bool first)
            {
                if (started[variant] && (!first || hurried[variant])) return;
                for (int f = 0; f < frames; f++)
                {
                    if (textures[variant, f] != null) continue;
                    if (pixels[variant, f] == null) pixels[variant, f] = Calculate(variant, f, first);
                    else if (first) GraphBackground.Hurry(pixels[variant, f]);
                }
                started[variant] = true;
                hurried[variant] |= first;
            }

            private GraphBackground.Work<byte[][]> Calculate(int variant, int frame, bool first)
                => GraphBackground.Start(() => Encode(variant, frame), first);

            private byte[][] Encode(int variant, int frame)
                => GraphDeferredTexture.Encode(FlipRows(render(variant, frame), width, height), width, height);

            public Texture2D Now(int variant, int frame)
            {
                if (textures[variant, frame] == null)
                    Upload(variant, frame, pixels[variant, frame] != null ? pixels[variant, frame].Result() : Encode(variant, frame));
                return textures[variant, frame];
            }

            public Material Soon(int variant, int frame)
            {
                if (!Calculated(variant))
                {
                    // A prepared variant stands in for the whole shot; the chosen one is calculated for later shots.
                    bool standIn = Calculated(0);
                    Start(variant, !standIn);
                    if (standIn) variant = 0;
                }
                if (textures[variant, frame] == null && pixels[variant, frame]?.Done == true && MayUpload())
                {
                    long from = System.Diagnostics.Stopwatch.GetTimestamp();
                    Upload(variant, frame, pixels[variant, frame].Result());
                    uploadSpent += System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
                }
                for (int f = frame; f >= 0; f--)
                    if (materials[variant, f] != null) return materials[variant, f];
                return BaseContent.ClearMat;
            }

            /// <summary>Whether every frame of a variant can be shown.</summary>
            private bool Calculated(int variant)
            {
                if (calculated[variant]) return true;
                for (int f = 0; f < frames; f++)
                    if (textures[variant, f] == null && pixels[variant, f]?.Done != true) return false;
                return calculated[variant] = true;
            }

            private static bool MayUpload()
            {
                if (uploadFrame != Waylith.Time.FrameCount)
                {
                    uploadFrame = Waylith.Time.FrameCount;
                    uploadSpent = 0;
                }
                return uploadSpent < UploadMillisecondsPerFrame;
            }

            private void Upload(int variant, int frame, byte[][] levels)
            {
                Texture2D texture = GraphDeferredTexture.Upload(levels, width, height, name);
                textures[variant, frame] = texture;
                materials[variant, frame] = MaterialPool.MatFrom(new MaterialRequest(texture, shader));
                pixels[variant, frame] = null;
            }
        }

        /// <summary>Engine texture rows go top-down; the effects are calculated bottom-up.</summary>
        private static Color32[] FlipRows(Color32[] pixels, int width, int height)
        {
            for (int low = 0, high = height - 1; low < high; low++, high--)
            {
                Span<Color32> a = pixels.AsSpan(low * width, width), b = pixels.AsSpan(high * width, width);
                for (int x = 0; x < width; x++) (a[x], b[x]) = (b[x], a[x]);
            }
            return pixels;
        }

        private static readonly Dictionary<string, Set> cache = new Dictionary<string, Set>();

        public static Set For(GraphMuzzleSettings settings)
        {
            string key = settings.Key;
            Set set;
            if (!cache.TryGetValue(key, out set))
            {
                set = new Set(settings);
                cache[key] = set;
            }
            return set;
        }

        internal static Texture2D Upload(Color32[] pixels, int width, int height, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var gamePixels = new UnityEngine.Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) gamePixels[i] = pixels[i].ToGame();
            texture.SetPixels32(gamePixels);
            texture.Apply(true, true);
            return texture;
        }

        // ---------------------------------------------------------------- flash

        /// <summary>
        /// One flash frame, rows bottom-up. Coordinates: x along the bore from the muzzle,
        /// y up, both in image heights; colour follows gas temperature from red to white.
        /// </summary>
        public static Color32[] RenderFlash(GraphMuzzleSettings s, int variant, int frame)
        {
            int w = FlashWidth, h = FlashHeight;
            var pixels = new Color32[w * h];
            // Sample the middle of each frame's interval so the first and last frames are not wasted.
            float t = (frame + 0.5f) / FlashFrames;
            float intensity = s.Intensity;
            float strength = Mathf.Clamp(intensity, 0.05f, 1.6f) / 1.6f;
            float grow = Smooth(t / 0.25f), fade = 1f - Smooth((t - 0.15f) / 0.85f);
            float coneLength = (0.35f + 1.05f * strength) * (0.55f + 0.45f * grow) * (1f + 0.25f * t);
            float tanSpread = MathF.Tan(s.device.coneSpread * Mathf.Deg2Rad);
            float fireball = s.Fireball;
            int seed = variant * 7919 + 13;
            float aspect = w / (float)h;
            // Each port jet's direction and reach are the same for every pixel of the frame.
            int jetCount = s.device.jets.Count;
            var jetCos = new float[jetCount];
            var jetSin = new float[jetCount];
            var jetLength = new float[jetCount];
            for (int j = 0; j < jetCount; j++)
            {
                GraphMuzzleJet jet = s.device.jets[j];
                float a = jet.angle * Mathf.Deg2Rad;
                jetCos[j] = MathF.Cos(a);
                jetSin[j] = MathF.Sin(a);
                jetLength[j] = (0.2f + 0.45f * jet.strength) * (0.5f + 0.6f * strength + 0.35f * grow);
            }
            for (int py = 0; py < h; py++)
            {
                float ny = py / (float)h;
                float edgeY = Smooth(MathF.Min(ny, 1f - ny) / 0.06f);
                float y = (ny - FlashMuzzle.Y) * FlashCoordHeight;
                for (int px = 0; px < w; px++)
                {
                    float nx = px / (float)w;
                    float edge = edgeY * Smooth(MathF.Min(nx, 1f - nx) / 0.05f);
                    float x = (nx - FlashMuzzle.X) * aspect * FlashCoordHeight;
                    float density = strength * Jet(x, y, coneLength, tanSpread, 0.025f);
                    for (int j = 0; j < jetCount; j++)
                    {
                        GraphMuzzleJet jet = s.device.jets[j];
                        float cos = jetCos[j], sin = jetSin[j], length = jetLength[j];
                        // Gas leaves along the device's slots, which run back from its tip.
                        for (int slot = 0; slot < 3; slot++)
                        {
                            float jx = x + 0.02f + slot * 0.045f;
                            float along = jx * cos + y * sin, across = -jx * sin + y * cos;
                            density += jet.strength * (0.55f + strength) * 0.55f * Jet(along, across, length, JetSpread, 0.022f);
                        }
                    }
                    // Shock diamond just ahead of a bare muzzle.
                    float diamond = (1f - s.device.flashSuppression) * strength;
                    float dx = x - 0.12f * (0.6f + 0.4f * strength);
                    density += diamond * 0.9f * MathF.Exp(-(dx * dx * 900f + y * y * 2500f)) * (1f - t);
                    if (fireball > 0f)
                    {
                        float fx = x - coneLength * 0.55f, radius = 0.08f + 0.2f * Smooth(t / 0.7f);
                        density += fireball * 1.1f * MathF.Exp(-(fx * fx + y * y) / (radius * radius)) * Smooth((t - 0.1f) / 0.3f);
                    }
                    // Turbulence scales the gas by at most 1.45; where even that stays under the
                    // colour ramp's threshold the pixel is clear, so the noise is skipped there.
                    float reach = density * fade * edge;
                    if (reach * 1.45f < 0.0199f) continue;
                    float turbulence = Fbm(x * 9f - t * 4f, y * 9f + t * 1.5f, seed);
                    pixels[py * w + px] = FlashColor(reach * (0.45f + 1.0f * turbulence));
                }
            }
            return pixels;
        }

        private static readonly float JetSpread = MathF.Tan(20f * Mathf.Deg2Rad);

        /// <summary>Gaussian gas jet from the origin along +x.</summary>
        private static float Jet(float along, float across, float length, float tanSpread, float r0)
        {
            if (along < -0.03f) return 0f;
            float radius = r0 + Mathf.Max(0f, along) * tanSpread;
            float core = MathF.Exp(-(across * across) / (radius * radius) * 1.4f);
            float reach = along < 0f ? MathF.Exp(-along * along * 2000f) : MathF.Exp(-(along * along) / (length * length) * 2.2f);
            return core * reach;
        }

        private static Color32 FlashColor(float density)
        {
            float d = Mathf.Clamp01(density);
            // Temperature ramp: dull red, orange, yellow, white core.
            float r, g, b;
            if (d < 0.35f) { float k = d / 0.35f; r = Mathf.Lerp(0.45f, 1f, k); g = Mathf.Lerp(0.04f, 0.38f, k); b = 0.02f; }
            else if (d < 0.7f) { float k = (d - 0.35f) / 0.35f; r = 1f; g = Mathf.Lerp(0.38f, 0.78f, k); b = Mathf.Lerp(0.02f, 0.3f, k); }
            else { float k = (d - 0.7f) / 0.3f; r = 1f; g = Mathf.Lerp(0.78f, 0.97f, k); b = Mathf.Lerp(0.3f, 0.88f, k); }
            float alpha = Smooth((d - 0.02f) / 0.45f);
            // Additive glow: premultiply so faint gas fades to nothing.
            return new Color32((byte)(r * alpha * 255f), (byte)(g * alpha * 255f), (byte)(b * alpha * 255f), (byte)(alpha * 255f));
        }

        // ---------------------------------------------------------------- smoke

        /// <summary>One smoke frame, rows bottom-up: noisy puffs drifting forward and rising.</summary>
        public static Color32[] RenderSmoke(GraphMuzzleSettings s, int variant, int frame)
        {
            int size = SmokeSize;
            var pixels = new Color32[size * size];
            float t = (frame + 0.5f) / SmokeFrames;
            int seed = variant * 4447 + 101;
            const int Puffs = 6;
            var centers = new Vector2[Puffs];
            var radii = new float[Puffs];
            for (int i = 0; i < Puffs; i++)
            {
                float along = 0.04f + 0.3f * Hash01(i, 0, seed) * (0.6f + 0.4f * s.Smoke);
                float rise = (Hash01(i, 1, seed) - 0.4f) * 0.08f;
                centers[i] = SmokeMuzzle + new Vector2(along + t * (0.18f + 0.12f * Hash01(i, 2, seed)), rise + t * (0.12f + 0.1f * Hash01(i, 3, seed)));
                radii[i] = (0.04f + 0.04f * Hash01(i, 4, seed)) * (1f + 2.6f * Smooth(t)) * (0.7f + 0.5f * s.Smoke);
            }
            float life = Smooth(t / 0.08f) * MathF.Pow(1f - t, 1.4f);
            for (int py = 0; py < size; py++)
                for (int px = 0; px < size; px++)
                {
                    float x = px / (float)size, y = py / (float)size;
                    float density = 0f;
                    for (int i = 0; i < Puffs; i++)
                    {
                        Vector2 d = new Vector2(x, y) - centers[i];
                        density += MathF.Exp(-d.LengthSquared() / (radii[i] * radii[i]));
                    }
                    float erosion = Fbm(x * 7f + t * 1.2f, y * 7f - t * 0.8f, seed);
                    density = Smooth((density * (0.4f + 0.9f * erosion) - 0.2f) / 0.8f);
                    float alpha = density * life * Mathf.Min(1f, 0.35f + 0.55f * s.Smoke);
                    float shade = 0.62f + 0.18f * erosion;
                    pixels[py * size + px] = new Color32((byte)(shade * 255f), (byte)(shade * 252f), (byte)(shade * 246f), (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            return pixels;
        }

        // ---------------------------------------------------------------- noise

        internal static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        internal static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float fx = x - ix, fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            float a = Hash01(ix, iy, seed), b = Hash01(ix + 1, iy, seed);
            float c = Hash01(ix, iy + 1, seed), d = Hash01(ix + 1, iy + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        /// <summary>Four-octave fractal noise in 0..1.</summary>
        internal static float Fbm(float x, float y, int seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int octave = 0; octave < 4; octave++)
            {
                sum += amplitude * ValueNoise(x, y, seed + octave * 31);
                total += amplitude;
                x *= 2.03f;
                y *= 2.03f;
                amplitude *= 0.5f;
            }
            return sum / total;
        }
    }
}
