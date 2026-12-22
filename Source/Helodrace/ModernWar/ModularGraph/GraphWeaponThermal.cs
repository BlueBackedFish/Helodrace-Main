using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Barrel heat and rime of one graph rifle. Both are advanced lazily from the game tick the rifle is next drawn or
    /// scanned at, so a rifle nobody looks at costs nothing and an idle one costs a few comparisons.
    /// Heat is kept as kelvin above the ambient air and follows Newton cooling, quicker outdoors and in the cold.
    /// Rime builds on exposed metal below freezing; heat from firing melts it from the barrel outward.
    /// Rain wets a rifle under the open sky; it dries slowly in the air and quickly off a hot barrel.
    /// </summary>
    public sealed class GraphThermalState
    {
        /// <summary>Front of the rifle (barrel, muzzle device, gas system), handguard, receiver.</summary>
        public const int Zones = 3;
        public const int FrostLevels = 8;
        /// <summary>Kelvin above ambient at which a zone begins to lose its rime.</summary>
        private static readonly float[] MeltStart = { 8f, 22f, 55f };
        public const float MaxHeat = 650f;
        /// <summary>Joules each shot leaves in the barrel per unit of cartridge energy, and the steel's heat capacity per kilogram.</summary>
        private const float JoulesPerShot = 650f, SteelJoulesPerKgKelvin = 500f;
        private const int AmbientInterval = 120;

        public float heat;
        public readonly float[] frost = new float[Zones];
        /// <summary>Water standing on the front of the rifle (which its own heat dries) and on the rest of it, 0..1.</summary>
        public float wetFront, wetBody;
        public const int WetLevels = 5;
        /// <summary>Kelvin above ambient at which the barrel starts to boil the water off.</summary>
        public const float SteamStart = 55f;
        private float rain;
        private int tick = -1;
        private float ambient = 21f;
        private bool outdoors;
        private int ambientTick = -100000;
        private GraphWeaponAssembly shotAssembly;
        private ThingDef shotAmmo;
        private float heatPerShot;

        public float Ambient => ambient;

        /// <summary>Barrel temperature in °C.</summary>
        public float BarrelCelsius => ambient + heat;

        /// <summary>Rain falling on the rifle now, 0..1.</summary>
        public float Rain => rain;

        /// <summary>Anything worth drawing: a warm barrel, water or rime on a part.</summary>
        public bool Visible { get; private set; }

        public int FrostLevel(int zone) => Mathf.Clamp((int)MathF.Round(frost[zone] * FrostLevels), 0, FrostLevels);

        public int WetLevel(bool front) => Mathf.Clamp((int)MathF.Round((front ? wetFront : wetBody) * WetLevels), 0, WetLevels);

        /// <summary>One number that changes whenever the printed frost or water on a lying rifle would look different.</summary>
        public int SurfaceSignature
        {
            get
            {
                int signature = 0;
                for (int i = 0; i < Zones; i++) signature = signature * (FrostLevels + 1) + FrostLevel(i);
                return (signature * (WetLevels + 1) + WetLevel(true)) * (WetLevels + 1) + WetLevel(false);
            }
        }

        public void AddShot(CompGraphModularWeapon comp)
        {
            Update(comp);
            if (shotAssembly != comp.Assembly || shotAmmo != comp.Ammo)
            {
                shotAssembly = comp.Assembly;
                shotAmmo = comp.Ammo;
                float mass = 0f;
                foreach (GraphPartNode node in comp.Assembly.Supported)
                    if (node.def.Fills("barrel")) mass = node.def.massKg;
                heatPerShot = JoulesPerShot * GraphMuzzleSettings.From(comp).energy / (Math.Max(0.3f, mass) * SteelJoulesPerKgKelvin);
            }
            heat = Math.Min(MaxHeat, heat + heatPerShot);
            Visible = true;
        }

        public void Update(CompGraphModularWeapon comp)
        {
            int now = Find.TickManager.TicksGame;
            if (tick < 0 || now < tick) tick = now;
            int dt = now - tick;
            if (dt <= 0) return;
            tick = now;
            if (now - ambientTick >= AmbientInterval) SampleAmbient(comp.parent);
            if (heat < 0.5f && ambient >= 0f)
            {
                bool rime = false;
                for (int i = 0; i < Zones; i++) if (frost[i] > 0.0005f) rime = true;
                heat = 0f;
                if (!rime && rain <= 0f && wetFront <= 0f && wetBody <= 0f) { Visible = false; return; }
            }

            // Cooling: air takes heat faster outdoors (wind) and the colder it is.
            float tau = 900f / ((outdoors ? 1.5f : 1f) * (1f + Math.Clamp((15f - ambient) / 45f, 0f, 1.5f)) * (1f + rain));
            int steps = dt <= 30 ? 1 : Math.Min(8, dt / 30);
            float step = dt / (float)steps;
            float decay = MathF.Exp(-step / tau);
            float grow = 1f - MathF.Exp(-step / 2400f);
            float thaw = 1f - MathF.Exp(-step / (ambient > 5f ? 700f : 2600f));
            float cold = Math.Clamp((-ambient - 1f) / 14f, 0f, 1f);
            // Water: a steady rain covers the rifle in about a quarter of an hour of the day; it dries over a few hours.
            float soak = rain > 0f ? 1f - MathF.Exp(-step * rain / 600f) : 0f;
            float dry = MathF.Exp(-step * (outdoors ? 1.4f : 1f) * (1f + Math.Clamp(ambient / 25f, -0.6f, 1.5f)) / 5000f);
            for (int s = 0; s < steps; s++)
            {
                if (soak > 0f)
                {
                    wetFront += (1f - wetFront) * soak;
                    wetBody += (1f - wetBody) * soak;
                }
                else
                {
                    wetFront *= dry;
                    wetBody *= dry;
                }
                if (heat > SteamStart) wetFront *= MathF.Exp(-step * (1f + (heat - SteamStart) / 40f) / 260f);
                if (wetFront < 0.01f) wetFront = 0f;
                if (wetBody < 0.01f) wetBody = 0f;
                for (int zone = 0; zone < Zones; zone++)
                {
                    float f = frost[zone];
                    if (heat > MeltStart[zone])
                        f *= MathF.Exp(-step / (150f / (1f + (heat - MeltStart[zone]) / 35f)));
                    else if (cold > 0f)
                        f += (cold - f) * (cold > f ? grow : thaw * 0.3f);
                    else
                        f -= f * thaw;
                    frost[zone] = f < 0.001f ? 0f : Math.Min(1f, f);
                }
                heat *= decay;
            }
            Visible = heat >= 20f || frost[0] > 0.04f || frost[1] > 0.04f || frost[2] > 0.04f || WetLevel(true) > 0 || WetLevel(false) > 0;
        }

        private void SampleAmbient(Thing parent)
        {
            ambientTick = Find.TickManager.TicksGame;
            Map map = parent.MapHeld;
            IntVec3 cell = parent.PositionHeld;
            if (map == null || !cell.IsValid || !cell.InBounds(map))
            {
                ambient = 21f;
                outdoors = false;
                rain = 0f;
                return;
            }
            ambient = GenTemperature.GetTemperatureForCell(cell, map);
            outdoors = cell.UsesOutdoorTemperature(map);
            // Rain reaches a rifle on the ground or in someone's hands or on their back, not one packed away.
            bool open = parent.Spawned || (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn?.Spawned == true;
            float falling = open && !map.roofGrid.Roofed(cell) ? map.weatherManager.RainRate : 0f;
            rain = falling > 0.05f ? Math.Min(1f, falling) : 0f;
        }

        public void Expose()
        {
            Scribe_Values.Look(ref heat, "graphHeat", 0f);
            Scribe_Values.Look(ref wetFront, "graphWetFront", 0f);
            Scribe_Values.Look(ref wetBody, "graphWetBody", 0f);
            float rimeFront = frost[0], rimeGuard = frost[1], rimeReceiver = frost[2];
            Scribe_Values.Look(ref rimeFront, "graphFrostFront", 0f);
            Scribe_Values.Look(ref rimeGuard, "graphFrostGuard", 0f);
            Scribe_Values.Look(ref rimeReceiver, "graphFrostReceiver", 0f);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                frost[0] = rimeFront;
                frost[1] = rimeGuard;
                frost[2] = rimeReceiver;
                tick = -1;
            }
        }
    }

    /// <summary>Where on the source canvas heat is seen: the barrel and handguard span, the muzzle and the gas block.</summary>
    public sealed class GraphThermalGeometry
    {
        public Vector2 spanMin, spanMax, muzzle, gas;
        public bool valid, hasMuzzle, hasGas;
        public GraphWeaponAssembly assembly;

        /// <summary>Share of a rifle drawn in one piece that is its barrel, and half the barrel's thickness in canvas pixels.</summary>
        private const float OnePieceBarrel = 0.42f, OnePieceHalfHeight = 40f;

        public static GraphThermalGeometry Build(GraphWeaponAssembly assembly)
        {
            var geometry = new GraphThermalGeometry { assembly = assembly };
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            float butt = float.MaxValue;
            foreach (GraphPartNode node in assembly.Supported)
            {
                string slot = node.def.slot;
                foreach (GraphPartLayer layer in node.def.layers) butt = Math.Min(butt, layer.offset.x + node.shift.X);
                bool span = slot == "barrel" || slot == "handguard" || slot == "handguard_lower";
                if ((slot == "gas_block" || slot == "gas_system") && node.def.layers.Count > 0)
                {
                    GraphPartLayer layer = node.def.layers[0];
                    geometry.gas = layer.offset.Value + layer.size.Value * 0.5f + node.shift;
                    geometry.hasGas = true;
                }
                if (!span) continue;
                foreach (GraphPartLayer layer in node.def.layers)
                {
                    min = Vector2.Min(min, layer.offset.Value + node.shift);
                    max = Vector2.Max(max, layer.offset.Value + node.shift + layer.size.Value);
                }
            }
            if (min.X > max.X && assembly.MuzzlePoint is Vector2 front)
            {
                // Drawn in one piece with its receiver: the barrel is the forward part of the rifle, in line with the muzzle.
                min = new Vector2(front.X - (front.X - butt) * OnePieceBarrel, front.Y - OnePieceHalfHeight);
                max = new Vector2(front.X, front.Y + OnePieceHalfHeight);
            }
            geometry.valid = min.X <= max.X;
            if (!geometry.valid) return geometry;
            geometry.spanMin = min;
            geometry.spanMax = max;
            if (assembly.MuzzlePoint != null)
            {
                geometry.muzzle = assembly.MuzzlePoint.Value;
                geometry.hasMuzzle = true;
            }
            return geometry;
        }
    }

    /// <summary>
    /// Procedural overlays for heat and rime. Rime and the tip tint are baked once from each part layer's own alpha
    /// (so they sit exactly on the metal and follow every animated part), then drawn over the layer with a low alpha.
    /// Haze and smoke wisps are small generated sprites. Nothing is allocated while drawing.
    /// </summary>
    public static class GraphWeaponThermal
    {
        private const float BakeScale = 0.5f;
        private const int HazeFrames = 8, HazeLevels = 6, WispLevels = 6, WispVariants = 2;
        private const int HazeWidth = 96, HazeHeight = 24, WispWidth = 24, WispHeight = 48;
        /// <summary>Strongest overlay alphas; kept low so it reads as a film, not a paint job.</summary>
        private const float FrostAlpha = 0.5f, TipAlpha = 0.34f, HazeAlpha = 0.2f, WispAlpha = 0.34f;

        /// <summary>Kelvin above ambient where haze starts, where it is full, where wisps start and where the tip begins to glow.</summary>
        public const float HazeStart = 45f, HazeFull = 260f, WispStart = 110f, GlowStart = 320f, GlowFull = 520f;

        private sealed class Baked
        {
            public Texture2D texture;
            public readonly Material[] levels = new Material[GraphThermalState.FrostLevels + 1];
        }

        private static readonly Dictionary<GraphPartLayer, Baked> frostCache = new Dictionary<GraphPartLayer, Baked>();
        private static readonly Dictionary<GraphPartLayer, Baked> tipCache = new Dictionary<GraphPartLayer, Baked>();
        private static readonly Dictionary<string, int> zones = new Dictionary<string, int>
        {
            { "barrel", 0 }, { "muzzle", 0 }, { "suppressor", 0 }, { "gas_block", 0 }, { "gas_tube", 0 }, { "gas_system", 0 },
            { "handguard", 1 }, { "handguard_lower", 1 }, { "op_rod", 1 }, { "chassis", 1 },
            { "upper_receiver", 2 }, { "lower_receiver", 2 }, { "receiver", 2 }, { "carry_handle", 2 }, { "charging_handle", 2 }, { "top_rail", 2 },
        };
        private static readonly Texture2D[] hazeTextures = new Texture2D[HazeFrames];
        private static readonly Material[,] hazeMaterials = new Material[HazeFrames, HazeLevels + 1];
        private static readonly Texture2D[] wispTextures = new Texture2D[WispVariants];
        private static readonly Material[,] wispMaterials = new Material[WispVariants, WispLevels + 1];

        /// <summary>Rime zone of a part slot, or -1 for parts that stay clear (polymer, glass, internals).</summary>
        public static int ZoneOf(string slot) => slot != null && zones.TryGetValue(slot, out int zone) ? zone : -1;

        /// <summary>True for barrel steel that can show a dull red tip at very high heat.</summary>
        public static bool GlowsAtTip(string slot) => slot == "barrel" || slot == "muzzle" || slot == "suppressor";

        public static float HazeStrength(float heat) => Mathf.Clamp01((heat - HazeStart) / (HazeFull - HazeStart));
        public static float WispStrength(float heat) => Mathf.Clamp01((heat - WispStart) / 160f);
        public static float GlowStrength(float heat) => Mathf.Clamp01((heat - GlowStart) / (GlowFull - GlowStart));

        // ---------------------------------------------------------------- per-layer rime and tip tint

        /// <summary>Rime image of a layer at one of <see cref="GraphThermalState.FrostLevels"/> strengths, or null.</summary>
        public static Material Rime(GraphPartLayer layer, int level) => Overlay(frostCache, layer, level, true);

        /// <summary>Dull red tint of a barrel layer's muzzle end, or null.</summary>
        public static Material Tip(GraphPartLayer layer, int level) => Overlay(tipCache, layer, level, false);

        private static Material Overlay(Dictionary<GraphPartLayer, Baked> cache, GraphPartLayer layer, int level, bool rime)
        {
            if (level <= 0) return null;
            level = Math.Min(level, GraphThermalState.FrostLevels);
            if (!cache.TryGetValue(layer, out Baked baked))
            {
                baked = Bake(layer, rime);
                cache[layer] = baked;
            }
            if (baked == null) return null;
            Material material = baked.levels[level];
            if (material == null)
            {
                float alpha = (rime ? FrostAlpha : TipAlpha) * level / GraphThermalState.FrostLevels;
                material = MaterialPool.MatFrom(new MaterialRequest(baked.texture, ShaderDatabase.Transparent,
                    new Waylith.Math.Color(1f, 1f, 1f, alpha).ToGame()));
                baked.levels[level] = material;
            }
            return material;
        }

        private static Baked Bake(GraphPartLayer layer, bool rime)
        {
            int w = Math.Max(2, (int)MathF.Round(layer.size.x * BakeScale));
            int h = Math.Max(2, (int)MathF.Round(layer.size.y * BakeScale));
            byte[] alpha = GraphWeaponOutline.LayerAlpha(layer.texPath, w, h);
            if (alpha == null) return null;
            var pixels = new Color32[w * h];
            int seed = layer.texPath.GetHashCode() & 0xFFFF;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float mask = alpha[i] / 255f;
                    if (mask <= 0.02f) continue;
                    float a, r, g, b;
                    if (rime)
                    {
                        // Rime gathers in patches and along edges that stand into the air.
                        float patch = GraphMuzzleFx.Fbm(x * 0.08f, y * 0.08f, seed);
                        float grain = GraphMuzzleFx.Fbm(x * 1.1f, y * 1.1f, seed + 7);
                        float edge = Mathf.Clamp01(mask - NeighbourMin(alpha, w, h, x, y, 2) / 255f);
                        a = mask * Mathf.Clamp01(0.3f + 0.22f * GraphMuzzleFx.Smooth((patch - 0.3f) / 0.4f) + 0.3f * (grain - 0.5f) + 0.5f * edge * grain);
                        r = 0.87f; g = 0.93f; b = 1f;
                    }
                    else
                    {
                        float t = x / (float)(w - 1);
                        a = mask * GraphMuzzleFx.Smooth((t - 0.62f) / 0.38f);
                        r = 0.66f; g = 0.15f; b = 0.07f;
                    }
                    pixels[i] = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), (byte)(Mathf.Clamp01(a) * 255f));
                }
            return new Baked { texture = GraphMuzzleFx.Upload(pixels, w, h, rime ? "HDG_GraphRime" : "HDG_GraphTip") };
        }

        private static float NeighbourMin(byte[] alpha, int w, int h, int x, int y, int distance)
        {
            int min = 255;
            for (int k = 0; k < 4; k++)
            {
                int nx = x + (k == 0 ? -distance : k == 1 ? distance : 0), ny = y + (k == 2 ? -distance : k == 3 ? distance : 0);
                int v = nx < 0 || ny < 0 || nx >= w || ny >= h ? 0 : alpha[ny * w + nx];
                if (v < min) min = v;
            }
            return min;
        }

        // ---------------------------------------------------------------- water

        private const float WetAlpha = 0.85f;

        private sealed class WetFilm
        {
            /// <summary>Null until its pixels are painted (in the background) and uploaded.</summary>
            public Texture texture;
            public readonly Material[] levels = new Material[GraphThermalState.WetLevels + 1];
        }

        // By image, size and crop: a layer rebuilt for each draw (the rounds left in a clip) keeps its film.
        private static readonly Dictionary<(string path, float w, float h, GraphRect crop), WetFilm> wetCache =
            new Dictionary<(string, float, float, GraphRect), WetFilm>();

        /// <summary>
        /// Water on a layer at one of <see cref="GraphThermalState.WetLevels"/> strengths: the surface darkens, its upper
        /// edges shine and drops stand on it. Null while dry or while the film is still being painted.
        /// </summary>
        public static Material Wet(GraphPartLayer layer, int level)
        {
            if (level <= 0) return null;
            level = Math.Min(level, GraphThermalState.WetLevels);
            var key = (layer.texPath, layer.size.x, layer.size.y, layer.sourceRect);
            if (!wetCache.TryGetValue(key, out WetFilm film))
            {
                film = new WetFilm();
                wetCache[key] = film;
                RequestWet(layer, film);
            }
            if (film.texture == null) return null;
            return film.levels[level] ??= MaterialPool.MatFrom(new MaterialRequest(film.texture, ShaderDatabase.Transparent,
                new Waylith.Math.Color(1f, 1f, 1f, WetAlpha * level / GraphThermalState.WetLevels).ToGame()));
        }

        private static void RequestWet(GraphPartLayer layer, WetFilm film)
        {
            int w = Math.Max(2, (int)MathF.Round(layer.size.x * BakeScale));
            int h = Math.Max(2, (int)MathF.Round(layer.size.y * BakeScale));
            byte[] alpha = null;
            string path = layer.texPath;
            GraphRect crop = layer.sourceRect;
            GraphDeferredTexture.Request(() => PaintWet(alpha, w, h, path.GetHashCode() & 0xFFFF), w, h, "HDG_GraphWet",
                material => film.texture = material.mainTexture, 1, _ => alpha = GraphWeaponOutline.LayerAlpha(path, w, h, crop));
        }

        /// <summary>The water film of a part image, rows top-down (<paramref name="alpha"/> goes bottom-up). Runs on another thread.</summary>
        internal static Color32[] PaintWet(byte[] alpha, int w, int h, int seed)
        {
            var pixels = new Color32[w * h];
            if (alpha == null) return pixels;
            // A map cell is about 1300 of these pixels and at most 50 on the screen in the unmodified game, so drops and the
            // shining edge are drawn large enough to survive that.
            const float cell = 64f;
            const int edge = 22;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float mask = alpha[y * w + x] / 255f;
                    if (mask <= 0.02f) continue;
                    float film = 0.26f + 0.16f * GraphMuzzleFx.Fbm(x * 0.012f, y * 0.02f, seed);
                    float above = y + edge < h ? alpha[(y + edge) * w + x] / 255f : 0f;
                    float sheen = Mathf.Clamp01(mask - above) * (0.35f + 0.65f * GraphMuzzleFx.Fbm(x * 0.008f, 0f, seed + 3));
                    int cx = (int)(x / cell), cy = (int)(y / cell);
                    uint hash = (uint)(cx * 73856093 ^ cy * 19349663 ^ seed * 83492791);
                    hash = (hash ^ (hash >> 13)) * 1274126177u;
                    float drop = 0f, glint = 0f;
                    if ((hash & 7) < 5)
                    {
                        float radius = 10f + ((hash >> 3) & 15) / 15f * 12f;
                        float dx = x + 0.5f - (cx + 0.3f + ((hash >> 7) & 15) / 15f * 0.4f) * cell;
                        float dy = y + 0.5f - (cy + 0.3f + ((hash >> 11) & 15) / 15f * 0.4f) * cell;
                        drop = Mathf.Clamp01((radius - MathF.Sqrt(dx * dx + dy * dy)) * 0.5f);
                        // Light from the upper left stands on the drop.
                        glint = drop * Mathf.Clamp01((dy - dx) / radius);
                    }
                    float light = Mathf.Clamp01(0.75f * sheen + glint);
                    float a = mask * Mathf.Clamp01(film + 0.18f * drop + 0.5f * light);
                    pixels[(h - 1 - y) * w + x] = new Color32((byte)(18f + 192f * light), (byte)(24f + 200f * light), (byte)(32f + 208f * light), (byte)(a * 255f));
                }
            return pixels;
        }

        // ---------------------------------------------------------------- haze and wisps

        private const int ShimmerFrames = 4, ShimmerLevels = 16, ShimmerSize = 48;
        /// <summary>Furthest the shimmer shifts what is behind it, in cells, and the share of the screen the shader shifts at full strength.</summary>
        private const float ShimmerCells = 0.022f, ShimmerIntensity = 0.005f;
        private static readonly Material[,] shimmerMaterials = new Material[ShimmerFrames, ShimmerLevels + 1];
        private static readonly Texture2D[] shimmerTextures = new Texture2D[ShimmerFrames];

        /// <summary>
        /// Hot air that bends what is seen through it, with the game's own distortion shader. The game copies the screen once
        /// a frame for all such effects, and only while one is drawn. The shift is a share of the screen, so it follows the
        /// camera's <paramref name="zoom"/> (half the height of the view, in cells) to stay the same size on the map.
        /// </summary>
        public static Material Shimmer(int frame, float strength, float zoom)
        {
            float share = ShimmerCells / (2f * Math.Max(1f, zoom)) / ShimmerIntensity;
            int level = Mathf.Clamp((int)MathF.Round(strength * share * ShimmerLevels), 0, ShimmerLevels);
            if (level == 0) return null;
            frame %= ShimmerFrames;
            Material material = shimmerMaterials[frame, level];
            if (material == null)
            {
                if (shimmerTextures[frame] == null)
                    shimmerTextures[frame] = GraphMuzzleFx.Upload(RenderShimmer(frame), ShimmerSize, ShimmerSize, "HDG_GraphShimmer");
                material = new Material(ShaderDatabase.MoteGlowDistortBG) { mainTexture = BaseContent.BlackTex };
                material.SetTexture("_DistortionTex", shimmerTextures[frame]);
                material.SetFloat("_distortionIntensity", ShimmerIntensity);
                material.SetFloat("_brightnessMultiplier", 1f);
                material.color = new Waylith.Math.Color(1f, 1f, 1f, level / (float)ShimmerLevels).ToGame();
                shimmerMaterials[frame, level] = material;
            }
            return material;
        }

        /// <summary>How strongly each point bends the view (red): rolling cells of air, fading out toward the edge.</summary>
        private static Color32[] RenderShimmer(int frame)
        {
            var pixels = new Color32[ShimmerSize * ShimmerSize];
            for (int y = 0; y < ShimmerSize; y++)
                for (int x = 0; x < ShimmerSize; x++)
                {
                    float u = x / (ShimmerSize - 1f) * 2f - 1f, v = y / (ShimmerSize - 1f) * 2f - 1f;
                    float envelope = GraphMuzzleFx.Smooth(Mathf.Clamp01((1f - MathF.Sqrt(u * u + v * v)) / 0.6f));
                    float roll = GraphMuzzleFx.Fbm(u * 3.2f + 7f, v * 2.2f + 11f, 5151 + frame * 97);
                    byte value = (byte)(255f * envelope * Mathf.Clamp01(roll * 1.7f - 0.25f));
                    pixels[y * ShimmerSize + x] = new Color32(value, value, value, 255);
                }
            return pixels;
        }

        /// <summary>Haze frame for a game tick at a strength (0..1); a few frames loop slowly.</summary>
        public static Material Haze(int ticks, float strength)
        {
            int level = Mathf.Clamp((int)MathF.Round(strength * HazeLevels), 0, HazeLevels);
            if (level == 0) return null;
            int frame = (ticks / 5) % HazeFrames;
            Material material = hazeMaterials[frame, level];
            if (material == null)
            {
                if (hazeTextures[frame] == null)
                    hazeTextures[frame] = GraphMuzzleFx.Upload(RenderHaze(frame), HazeWidth, HazeHeight, "HDG_GraphHaze");
                material = MaterialPool.MatFrom(new MaterialRequest(hazeTextures[frame], ShaderDatabase.Transparent,
                    new Waylith.Math.Color(1f, 1f, 1f, HazeAlpha * level / HazeLevels).ToGame()));
                hazeMaterials[frame, level] = material;
            }
            return material;
        }

        /// <summary>Wisp sprite of a variant at a strength (0..1).</summary>
        public static Material Wisp(int variant, float strength)
        {
            int level = Mathf.Clamp((int)MathF.Round(strength * WispLevels), 0, WispLevels);
            if (level == 0) return null;
            variant %= WispVariants;
            Material material = wispMaterials[variant, level];
            if (material == null)
            {
                if (wispTextures[variant] == null)
                    wispTextures[variant] = GraphMuzzleFx.Upload(RenderWisp(variant), WispWidth, WispHeight, "HDG_GraphWisp");
                material = MaterialPool.MatFrom(new MaterialRequest(wispTextures[variant], ShaderDatabase.Transparent,
                    new Waylith.Math.Color(1f, 1f, 1f, WispAlpha * level / WispLevels).ToGame()));
                wispMaterials[variant, level] = material;
            }
            return material;
        }

        /// <summary>Faint warm streaks rising and wavering over the barrel, rows bottom-up.</summary>
        private static Color32[] RenderHaze(int frame)
        {
            var pixels = new Color32[HazeWidth * HazeHeight];
            float drift = frame / (float)HazeFrames;
            for (int y = 0; y < HazeHeight; y++)
                for (int x = 0; x < HazeWidth; x++)
                {
                    float v = y / (float)(HazeHeight - 1), u = x / (float)(HazeWidth - 1);
                    float sway = 0.8f * MathF.Sin(v * 5f + drift * MathF.PI * 2f);
                    float streak = GraphMuzzleFx.Fbm(u * 26f + sway, v * 2.2f - drift * 2.2f, 4242);
                    float envelope = MathF.Sin(MathF.PI * Math.Min(1f, v * 1.15f)) * GraphMuzzleFx.Smooth(u / 0.12f) * GraphMuzzleFx.Smooth((1f - u) / 0.12f);
                    float a = Mathf.Clamp01((streak - 0.45f) * 3f) * envelope * (1f - 0.5f * v);
                    pixels[y * HazeWidth + x] = new Color32(250, 244, 232, (byte)(a * 255f));
                }
            return pixels;
        }

        /// <summary>One thin curling thread of smoke, rows bottom-up.</summary>
        private static Color32[] RenderWisp(int variant)
        {
            var pixels = new Color32[WispWidth * WispHeight];
            int seed = 9001 + variant * 313;
            for (int y = 0; y < WispHeight; y++)
                for (int x = 0; x < WispWidth; x++)
                {
                    float v = y / (float)(WispHeight - 1), u = x / (float)(WispWidth - 1);
                    float centre = 0.5f + 0.2f * MathF.Sin(v * (4.5f + variant) + variant * 1.7f) * (0.4f + v);
                    float width = 0.05f + 0.1f * v;
                    float across = (u - centre) / width;
                    float body = MathF.Exp(-across * across);
                    float erosion = GraphMuzzleFx.Fbm(u * 6f, v * 9f, seed);
                    float a = body * Mathf.Clamp01(erosion * 1.6f - 0.2f) * GraphMuzzleFx.Smooth(v / 0.12f) * (1f - GraphMuzzleFx.Smooth((v - 0.55f) / 0.45f));
                    byte shade = (byte)(176 + 24 * erosion);
                    pixels[y * WispWidth + x] = new Color32(shade, shade, (byte)(shade - 4), (byte)(Mathf.Clamp01(a) * 255f));
                }
            return pixels;
        }
    }
}
