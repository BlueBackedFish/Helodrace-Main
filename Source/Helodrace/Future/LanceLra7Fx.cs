using System;
using System.Collections.Generic;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.Future
{
    /// <summary>
    /// Procedurally generated frames of the LRA-7 shot, in the style of the graph rifles'
    /// muzzle effects: nothing is drawn by hand, every frame is computed and cached.
    /// There is no propellant, so there is no fire or smoke:
    /// <list type="bullet">
    /// <item>Emitter: during coupling the positive (white) and negative (violet) warheads close
    /// on the bore axis inside a tightening field node; at release a point flash, a thin shock
    /// disc across the bore and a short jet of ionized air.</item>
    /// <item>Channel: the air the shot heats at about 0.0005c glows as a straight plasma column
    /// (white core, blue-violet sheath) that expands and fades. The strip tiles along the path.</item>
    /// <item>Impact: the remaining energy is dumped at the end of the path as a plasma burst.</item>
    /// </list>
    /// </summary>
    public static class LanceLra7Fx
    {
        public const int EmitterFrames = 10, CouplingFrames = 4, ChannelFrames = 8, ImpactFrames = 7;
        public const int EmitterWidth = 128, EmitterHeight = 64, ChannelLength = 64, ChannelHeight = 32, ImpactSize = 64;
        /// <summary>Where the muzzle sits in the emitter image (fraction of width, height).</summary>
        public static readonly Vector2 EmitterMuzzle = new Vector2(0.3f, 0.5f);
        /// <summary>Game-time seconds of the release part of the emitter, the channel and the impact.</summary>
        public const float ReleaseSeconds = 0.1f, ChannelSeconds = 0.3f, ImpactSeconds = 0.2f;
        /// <summary>Emitter image length and channel image width (the sheath's full extent) in cells.</summary>
        public const float EmitterCells = 1.1f, ChannelCells = 0.42f, ImpactCells = 1.3f;
        public const int Variants = 2;

        private static readonly Texture2D[,] emitter = new Texture2D[Variants, EmitterFrames];
        private static readonly Texture2D[,] channel = new Texture2D[Variants, ChannelFrames];
        private static readonly Texture2D[,] impact = new Texture2D[Variants, ImpactFrames];
        private static readonly Dictionary<(Texture2D, int), Material> materials = new Dictionary<(Texture2D, int), Material>();
        public static int Generated { get; private set; }

        public static Material EmitterMaterial(int variant, int frame) => Material(ref emitter[variant, frame], () => RenderEmitter(variant, frame), EmitterWidth, EmitterHeight, 0);
        public static Material ChannelMaterial(int variant, int frame, int level) => Material(ref channel[variant, frame], () => RenderChannel(variant, frame), ChannelLength, ChannelHeight, level);
        public static Material ImpactMaterial(int variant, int frame) => Material(ref impact[variant, frame], () => RenderImpact(variant, frame), ImpactSize, ImpactSize, 0);

        /// <summary>Brightness steps of the channel tint (the shot gains energy along its path).</summary>
        public const int Levels = 6;

        private static Material Material(ref Texture2D texture, Func<Color32[]> render, int w, int h, int level)
        {
            if (texture == null)
            {
                texture = GraphMuzzleFx.Upload(render(), w, h, "HD_LanceLra7Fx");
                Generated++;
            }
            if (!materials.TryGetValue((texture, level), out Material material))
            {
                float k = 0.45f + 0.55f * level / (Levels - 1f);
                material = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderDatabase.MoteGlow, new Waylith.Math.Color(k, k, k, 1f).ToGame()));
                materials[(texture, level)] = material;
            }
            return material;
        }

        // ---------------------------------------------------------------- emitter

        /// <summary>One emitter frame, rows bottom-up; x along the bore from the muzzle, y up, in image heights.</summary>
        public static Color32[] RenderEmitter(int variant, int frame)
        {
            int w = EmitterWidth, h = EmitterHeight;
            var pixels = new Color32[w * h];
            int seed = variant * 4111 + 7;
            float aspect = w / (float)h;
            bool coupling = frame < CouplingFrames;
            float t = coupling ? (frame + 0.5f) / CouplingFrames : (frame - CouplingFrames + 0.5f) / (EmitterFrames - CouplingFrames);
            for (int py = 0; py < h; py++)
                for (int px = 0; px < w; px++)
                {
                    float x = (px / (float)w - EmitterMuzzle.X) * aspect, y = py / (float)h - EmitterMuzzle.Y;
                    float hot = 0f, cold = 0f;
                    if (coupling)
                    {
                        // R closes from the measured separation; the node ring tightens with it.
                        float r = 1f - 0.82f * t, half = 0.3f * r;
                        float cx = -0.04f;
                        hot += 1.2f * Blob(x - (cx + half), y, 0.045f);
                        cold += 1.0f * Blob(x - (cx - half), y, 0.055f);
                        float ring = MathF.Sqrt((x - cx) * (x - cx) * 0.7f + y * y);
                        float ringRadius = 0.1f + 0.28f * r;
                        hot += 0.6f * (0.5f + 0.5f * t) * MathF.Exp(-(ring - ringRadius) * (ring - ringRadius) / 0.0012f);
                        // The coil field brightens with the 1/R² thrust.
                        hot += 0.5f * t * t * Blob(x - cx, y, 0.12f);
                    }
                    else
                    {
                        float fade = MathF.Pow(1f - t, 1.6f);
                        float turbulence = GraphMuzzleFx.Fbm(x * 10f - t * 6f, y * 10f, seed);
                        // Point flash at release.
                        hot += 1.8f * MathF.Exp(-t * 5f) * Blob(x, y, 0.07f + 0.08f * t);
                        // Shock disc across the bore, seen edge-on, moving out.
                        float disc = 0.04f + 0.3f * GraphMuzzleFx.Smooth(t * 1.4f);
                        float edge = MathF.Abs(y) - disc;
                        hot += 0.5f * fade * MathF.Exp(-x * x / 0.0006f) * (edge < 0f ? 0.35f + 0.65f * MathF.Exp(-edge * edge / 0.0012f) : MathF.Exp(-edge * edge / 0.0004f));
                        // Ionized air jet along the bore (the start of the channel).
                        if (x > -0.02f)
                        {
                            float reach = 0.3f + 1.2f * t, radius = 0.02f + 0.04f * t;
                            hot += 0.9f * fade * MathF.Exp(-y * y / (radius * radius)) * MathF.Exp(-x * x / (reach * reach)) * (0.5f + turbulence);
                        }
                    }
                    pixels[py * w + px] = PlasmaColor(hot, cold);
                }
            return pixels;
        }

        // ---------------------------------------------------------------- channel

        /// <summary>One channel frame, rows bottom-up: across the path in y, along it (tiling) in x.</summary>
        public static Color32[] RenderChannel(int variant, int frame)
        {
            int w = ChannelLength, h = ChannelHeight;
            var pixels = new Color32[w * h];
            int seed = variant * 9029 + 41;
            float t = (frame + 0.5f) / ChannelFrames;
            float core = MathF.Exp(-t / 0.12f);
            float sheathRadius = 0.06f + 0.3f * MathF.Sqrt(t), sheath = MathF.Pow(1f - t, 1.3f);
            for (int py = 0; py < h; py++)
                for (int px = 0; px < w; px++)
                {
                    float u = px / (float)w, y = py / (float)h - 0.5f;
                    // Sampling the noise on a circle makes the strip tile along the path.
                    float a = 2f * MathF.PI * u;
                    float beads = GraphMuzzleFx.Fbm(2.2f * MathF.Cos(a) + 5f, 2.2f * MathF.Sin(a) + 3f * t, seed);
                    float hot = 1.3f * core * MathF.Exp(-y * y / 0.0012f)
                                + 0.55f * sheath * (0.5f + beads) * MathF.Exp(-y * y / (sheathRadius * sheathRadius * 0.25f));
                    // The edge of the expanding sheath.
                    hot *= Mathf.Clamp01((0.5f - MathF.Abs(y)) / 0.08f);
                    pixels[py * w + px] = PlasmaColor(hot, 0f);
                }
            return pixels;
        }

        // ---------------------------------------------------------------- impact

        public static Color32[] RenderImpact(int variant, int frame)
        {
            int s = ImpactSize;
            var pixels = new Color32[s * s];
            int seed = variant * 6151 + 3;
            float t = (frame + 0.5f) / ImpactFrames;
            float fade = MathF.Pow(1f - t, 1.5f);
            for (int py = 0; py < s; py++)
                for (int px = 0; px < s; px++)
                {
                    float x = px / (float)s - 0.5f, y = py / (float)s - 0.5f, r = MathF.Sqrt(x * x + y * y);
                    float angle = MathF.Atan2(y, x);
                    float hot = 1.8f * MathF.Exp(-t * 7f) * Blob(x, y, 0.05f + 0.06f * t);
                    float ring = 0.06f + 0.36f * GraphMuzzleFx.Smooth(t * 1.2f);
                    hot += 0.6f * fade * MathF.Exp(-(r - ring) * (r - ring) / 0.0015f);
                    // Radial streaks of ejected plasma.
                    int ray = (int)((angle + MathF.PI) / (2f * MathF.PI) * 20f);
                    float rayLength = 0.15f + 0.3f * GraphMuzzleFx.Hash01(ray, 1, seed);
                    float rayPhase = (angle + MathF.PI) / (2f * MathF.PI) * 20f - ray - 0.5f;
                    if (GraphMuzzleFx.Hash01(ray, 2, seed) > 0.45f && r < rayLength * (0.4f + 0.8f * t))
                        hot += 0.7f * fade * MathF.Exp(-rayPhase * rayPhase / 0.02f) * (1f - r / (rayLength * (0.4f + 0.8f * t)));
                    hot *= Mathf.Clamp01((0.5f - r) / 0.06f);
                    pixels[py * s + px] = PlasmaColor(hot, 0f);
                }
            return pixels;
        }

        // ---------------------------------------------------------------- colour

        private static float Blob(float x, float y, float radius) => MathF.Exp(-(x * x + y * y) / (radius * radius));

        /// <summary>
        /// Ionized air: faint violet, blue, pale blue, white core. <paramref name="cold"/> is the
        /// negative-mass warhead, which absorbs energy; it shows as a deep violet halo only.
        /// Premultiplied for additive glow.
        /// </summary>
        private static Color32 PlasmaColor(float hot, float cold)
        {
            float d = Mathf.Clamp01(hot);
            float r, g, b;
            if (d < 0.4f) { float k = d / 0.4f; r = Mathf.Lerp(0.3f, 0.45f, k); g = Mathf.Lerp(0.15f, 0.62f, k); b = Mathf.Lerp(0.8f, 1f, k); }
            else if (d < 0.75f) { float k = (d - 0.4f) / 0.35f; r = Mathf.Lerp(0.45f, 0.82f, k); g = Mathf.Lerp(0.62f, 0.92f, k); b = 1f; }
            else { float k = (d - 0.75f) / 0.25f; r = Mathf.Lerp(0.82f, 1f, k); g = Mathf.Lerp(0.92f, 1f, k); b = 1f; }
            float alpha = GraphMuzzleFx.Smooth((d - 0.02f) / 0.4f);
            float c = Mathf.Clamp01(cold);
            float cr = r * alpha + 0.42f * c, cg = g * alpha + 0.05f * c, cb = b * alpha + 0.75f * c;
            float a = MathF.Max(alpha, c);
            return new Color32((byte)(Mathf.Clamp01(cr) * 255f), (byte)(Mathf.Clamp01(cg) * 255f), (byte)(Mathf.Clamp01(cb) * 255f), (byte)(a * 255f));
        }
    }

    /// <summary>
    /// Plays the LRA-7's generated frames on the map on game time (stopped while paused, faster
    /// with the game speed). Effects are transient and are not saved.
    /// </summary>
    public sealed class MapComponent_LanceLra7Effects : MapComponent
    {
        private enum Kind { Emitter, Channel, Impact }

        private sealed class Effect
        {
            public Kind kind;
            public double start, seconds;
            public int variant;
            public Vector3 from, to;
            public float yaw, startCells, couplingSeconds;
            public LanceLra7ShotModel model;
        }

        private static readonly float Altitude = AltitudeLayer.MoteOverhead.AltitudeFor();
        private readonly List<Effect> effects = new List<Effect>();
        private readonly System.Random random = new System.Random();
        private double clock, lastRealtime = -1;

        public MapComponent_LanceLra7Effects(Map map) : base(map) { }

        public int ActiveEmitters => Count(Kind.Emitter);
        public int ActiveChannels => Count(Kind.Channel);
        public int ActiveImpacts => Count(Kind.Impact);
        public int Shots { get; private set; }
        /// <summary>Channel quads drawn last frame.</summary>
        public int ChannelQuads { get; private set; }

        private int Count(Kind kind)
        {
            int n = 0;
            foreach (Effect e in effects) if (e.kind == kind && clock >= e.start) n++;
            return n;
        }

        /// <summary>
        /// Starts one shot: the emitter at once (its coupling frames), then at release the
        /// channel from the muzzle to the impact and the impact burst.
        /// </summary>
        public void Shot(LanceLra7ShotModel model, Vector3 muzzle, Vector3 impact, bool burst)
        {
            Vector3 path = impact - muzzle;
            path.Y = 0f;
            float yaw = path.LengthSquared() < 1e-6f ? 0f : MathF.Atan2(-path.Z, path.X) * 180f / MathF.PI;
            double release = clock + model.couplingSeconds;
            effects.Add(new Effect { kind = Kind.Emitter, start = clock, seconds = model.couplingSeconds + LanceLra7Fx.ReleaseSeconds, variant = random.Next(LanceLra7Fx.Variants), from = muzzle, yaw = yaw, couplingSeconds = model.couplingSeconds });
            effects.Add(new Effect { kind = Kind.Channel, start = release, seconds = LanceLra7Fx.ChannelSeconds, variant = random.Next(LanceLra7Fx.Variants), from = muzzle, to = impact, yaw = yaw, model = model });
            if (burst)
                effects.Add(new Effect { kind = Kind.Impact, start = release, seconds = LanceLra7Fx.ImpactSeconds, variant = random.Next(LanceLra7Fx.Variants), from = impact, yaw = (float)random.NextDouble() * 360f, model = model, startCells = path.Length() });
            Shots++;
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            if (lastRealtime >= 0 && !Find.TickManager.Paused && Find.CurrentMap == map)
                clock += Math.Min(0.1, now - lastRealtime) * Math.Min(3f, Find.TickManager.TickRateMultiplier);
            lastRealtime = now;
            for (int i = effects.Count - 1; i >= 0; i--)
                if (clock - effects[i].start > effects[i].seconds) effects.RemoveAt(i);
            if (Find.CurrentMap != map) return;
            ChannelQuads = 0;
            foreach (Effect effect in effects)
                if (clock >= effect.start) Draw(effect);
        }

        private void Draw(Effect e)
        {
            float t = (float)((clock - e.start) / e.seconds);
            switch (e.kind)
            {
                case Kind.Emitter:
                {
                    double since = clock - e.start;
                    int frame = since < e.couplingSeconds
                        ? Math.Min(LanceLra7Fx.CouplingFrames - 1, (int)(since / e.couplingSeconds * LanceLra7Fx.CouplingFrames))
                        : Math.Min(LanceLra7Fx.EmitterFrames - 1, LanceLra7Fx.CouplingFrames + (int)((since - e.couplingSeconds) / LanceLra7Fx.ReleaseSeconds * (LanceLra7Fx.EmitterFrames - LanceLra7Fx.CouplingFrames)));
                    Vector2 size = new Vector2(LanceLra7Fx.EmitterCells, LanceLra7Fx.EmitterCells * LanceLra7Fx.EmitterHeight / LanceLra7Fx.EmitterWidth);
                    // The image's muzzle point sits on the muzzle.
                    float ahead = (0.5f - LanceLra7Fx.EmitterMuzzle.X) * size.X;
                    Vector3 centre = e.from + Along(e.yaw) * ahead;
                    Quad(LanceLra7Fx.EmitterMaterial(e.variant, frame), centre, size, e.yaw);
                    break;
                }
                case Kind.Channel:
                {
                    int frame = Math.Min(LanceLra7Fx.ChannelFrames - 1, (int)(t * LanceLra7Fx.ChannelFrames));
                    Vector3 path = e.to - e.from;
                    path.Y = 0f;
                    float length = path.Length();
                    if (length < 0.05f) break;
                    // Quads of about one tile each; width and brightness follow the shot's energy there.
                    int segments = Math.Max(1, (int)MathF.Ceiling(length / 1.5f));
                    float piece = length / segments;
                    float end = e.model.EnergyAt(length);
                    for (int i = 0; i < segments; i++)
                    {
                        float s = (i + 0.5f) * piece;
                        float energy = e.model.EnergyAt(s);
                        int level = Math.Clamp((int)MathF.Round((energy - 1f) / MathF.Max(0.01f, end - 1f) * (LanceLra7Fx.Levels - 1)), 0, LanceLra7Fx.Levels - 1);
                        Vector3 centre = e.from + path * (s / length);
                        Quad(LanceLra7Fx.ChannelMaterial(e.variant, frame, level), centre,
                            new Vector2(piece * 1.02f, LanceLra7Fx.ChannelCells * MathF.Sqrt(energy)), e.yaw);
                        ChannelQuads++;
                    }
                    break;
                }
                case Kind.Impact:
                {
                    int frame = Math.Min(LanceLra7Fx.ImpactFrames - 1, (int)(t * LanceLra7Fx.ImpactFrames));
                    float side = LanceLra7Fx.ImpactCells * MathF.Sqrt(e.model.EnergyAt(e.startCells));
                    Quad(LanceLra7Fx.ImpactMaterial(e.variant, frame), e.from, new Vector2(side, side), e.yaw);
                    break;
                }
            }
        }

        /// <summary>Unit flat direction of a yaw (0 = east, counter-clockwise seen from above).</summary>
        private static Vector3 Along(float yaw) => new Vector3(MathF.Cos(yaw * MathF.PI / 180f), 0f, -MathF.Sin(yaw * MathF.PI / 180f));

        private static void Quad(Material material, Vector3 centre, Vector2 size, float yaw)
        {
            Vector3 position = new Vector3(centre.X, Altitude, centre.Z);
            Matrix4x4 matrix = SpatialMath.CreateTransform(position,
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f), new Vector3(size.X, 1f, size.Y));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }
    }
}
