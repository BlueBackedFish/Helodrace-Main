using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>Where and how an equipped graph rifle was last drawn.</summary>
    public struct GraphAimPose
    {
        public Vector3 origin;
        public float bodyAngle;
        public bool flipped;
        public int frame;
    }

    /// <summary>
    /// Map effects of graph rifles: procedurally generated muzzle flash and smoke frame
    /// sequences (<see cref="GraphMuzzleFx"/>) and ejected casings. Effects run on game time,
    /// so they stop while paused and speed up with the game.
    /// </summary>
    public sealed class MapComponent_GraphWeaponEffects : MapComponent
    {
        private abstract class Effect
        {
            public double start;
            public abstract double Seconds { get; }
            public abstract void Draw(double clock);
        }

        private sealed class Flash : Effect
        {
            public GraphMuzzleFx.Set set;
            public int variant;
            public Vector3 muzzle;
            public float yaw;
            public bool flipped;
            public override double Seconds => GraphMuzzleFx.FlashSeconds;

            public override void Draw(double clock)
            {
                int frame = Math.Min(GraphMuzzleFx.FlashFrames - 1, (int)((clock - start) / Seconds * GraphMuzzleFx.FlashFrames));
                float length = set.settings.FlashCells;
                Vector2 size = new Vector2(length, length * GraphMuzzleFx.FlashHeight / GraphMuzzleFx.FlashWidth);
                DrawSprite(set.FlashMaterial(variant, frame), muzzle, GraphMuzzleFx.FlashMuzzle, size, yaw, flipped, FlashAltitude);
            }
        }

        private sealed class Smoke : Effect
        {
            public GraphMuzzleFx.Set set;
            public int variant;
            public Vector3 muzzle;
            public float yaw;
            public bool flipped;
            public override double Seconds => GraphMuzzleFx.SmokeSeconds;

            public override void Draw(double clock)
            {
                int frame = Math.Min(GraphMuzzleFx.SmokeFrames - 1, (int)((clock - start) / Seconds * GraphMuzzleFx.SmokeFrames));
                float side = set.settings.SmokeCells;
                DrawSprite(set.SmokeMaterial(variant, frame), muzzle, GraphMuzzleFx.SmokeMuzzle, new Vector2(side, side), yaw, flipped, SmokeAltitude);
            }
        }

        private sealed class Casing : Effect
        {
            public Material material;
            public Vector3 origin;
            public Vector2 velocity;
            public float angle, spin;
            public override double Seconds => 2.4;

            public override void Draw(double clock)
            {
                float t = (float)(clock - start);
                if (t < 0f) return;
                // Thrown clear, skids to a stop on the ground, then fades.
                const float Drag = 4.5f;
                float travel = (1f - MathF.Exp(-Drag * t)) / Drag;
                Vector3 position = origin + new Vector3(velocity.X * travel, 0f, velocity.Y * travel);
                position.Y = CasingAltitude;
                float yaw = angle + spin * travel;
                Matrix4x4 matrix = SpatialMath.CreateTransform(position,
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Mathf.Deg2Rad), new Vector3(CasingCells, 1f, CasingCells));
                Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
            }
        }

        /// <summary>The casing image is 256 px with a 101 px casing; a 45 mm case is about 0.04 cells.</summary>
        private const float CasingCells = 0.1f;
        private static readonly float FlashAltitude = AltitudeLayer.MoteOverhead.AltitudeFor();
        private static readonly float SmokeAltitude = AltitudeLayer.MoteOverhead.AltitudeFor() - 0.01f;
        private static readonly float CasingAltitude = AltitudeLayer.ItemImportant.AltitudeFor();

        private readonly List<Effect> effects = new List<Effect>();
        private readonly System.Random random = new System.Random();
        private double clock, lastRealtime = -1;

        public MapComponent_GraphWeaponEffects(Map map) : base(map) { }

        public int ActiveFlashes => effects.FindAll(e => e is Flash).Count;
        public int ActiveSmoke => effects.FindAll(e => e is Smoke).Count;
        public int ActiveCasings => effects.FindAll(e => e is Casing).Count;

        /// <summary>Starts the flash, smoke and casing of one shot.</summary>
        public void Shot(CompGraphModularWeapon comp, GraphAimPose pose)
        {
            GraphWeaponAssembly assembly = comp.Assembly;
            Vector2? muzzle = assembly.MuzzlePoint;
            if (muzzle != null)
                Muzzle(GraphMuzzleFx.For(GraphMuzzleSettings.From(comp)), GraphWeaponWorldRenderer.CanvasToWorld(comp, muzzle.Value, pose), pose);
            Vector2? port = assembly.EjectionPort;
            Material casing = comp.Frame.casingTexPath.NullOrEmpty() ? null : MaterialPool.MatFrom(comp.Frame.casingTexPath, ShaderDatabase.Cutout);
            if (port != null && casing != null && comp.Performance?.HasGas == true)
            {
                // Out of the port to the rifle's right (up in its side view), slightly forward.
                Vector2 local = new Vector2(0.25f + 0.2f * (float)random.NextDouble(), 1f) * (1.6f + 0.6f * (float)random.NextDouble());
                if (pose.flipped) local.X = -local.X;
                effects.Add(new Casing
                {
                    material = casing,
                    origin = GraphWeaponWorldRenderer.CanvasToWorld(comp, port.Value, pose),
                    velocity = ModularTransform2D.RotateForWorldYaw(local, pose.bodyAngle),
                    angle = pose.bodyAngle + (float)random.NextDouble() * 360f,
                    spin = ((float)random.NextDouble() * 2f - 1f) * 900f,
                    start = clock + GraphWeaponAnimator.EjectFraction * 60.0 / Math.Max(200f, comp.Performance.RoundsPerMinute),
                });
            }
        }

        /// <summary>Starts the generated flash and smoke of one shot at a muzzle, pointing along the pose.</summary>
        public void Muzzle(GraphMuzzleFx.Set set, Vector3 at, GraphAimPose pose)
        {
            if (set.settings.Intensity > 0.05f)
                effects.Add(new Flash { set = set, variant = random.Next(GraphMuzzleFx.Variants), muzzle = at, yaw = pose.bodyAngle, flipped = pose.flipped, start = clock });
            effects.Add(new Smoke { set = set, variant = random.Next(GraphMuzzleFx.Variants), muzzle = at, yaw = pose.bodyAngle, flipped = pose.flipped, start = clock });
        }

        /// <summary>Rifles lying on the map gather and lose rime; their section mesh is reprinted when it shows.</summary>
        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (Find.TickManager.TicksGame % 250 != 17) return;
            List<Thing> weapons = map.listerThings.ThingsInGroup(ThingRequestGroup.Weapon);
            for (int i = 0; i < weapons.Count; i++)
                (weapons[i] as ThingWithComps)?.GetComp<CompGraphModularWeapon>()?.ThermalTickRare();
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            if (lastRealtime >= 0 && !Find.TickManager.Paused && Find.CurrentMap == map)
                clock += Math.Min(0.1, now - lastRealtime) * Math.Min(3f, Find.TickManager.TickRateMultiplier);
            lastRealtime = now;
            for (int i = effects.Count - 1; i >= 0; i--)
                if (clock - effects[i].start > effects[i].Seconds) effects.RemoveAt(i);
            if (Find.CurrentMap != map) return;
            foreach (Effect effect in effects)
                if (clock >= effect.start) effect.Draw(clock);
        }

        /// <summary>Draws a generated frame whose <paramref name="anchor"/> (image fraction) sits on the muzzle.</summary>
        private static void DrawSprite(Material material, Vector3 muzzle, Vector2 anchor, Vector2 size, float yaw, bool flipped, float altitude)
        {
            Vector2 local = new Vector2((0.5f - anchor.X) * size.X, (0.5f - anchor.Y) * size.Y);
            if (flipped) local.X = -local.X;
            Vector2 world = ModularTransform2D.RotateForWorldYaw(local, yaw);
            Vector3 position = new Vector3(muzzle.X + world.X, altitude, muzzle.Z + world.Y);
            Matrix4x4 matrix = SpatialMath.CreateTransform(position,
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Mathf.Deg2Rad), new Vector3(size.X, 1f, size.Y));
            Graphics.DrawMesh(flipped ? MeshPool.plane10Flip : MeshPool.plane10, matrix.ToGame(), material, 0);
        }
    }

    /// <summary>
    /// One fired shot of any gun: a graph rifle cycles and plays its generated report, flash and casing; an ordinary
    /// gun or turret gun with <see cref="ProceduralGunfireExtension"/> plays its report, crack, flash and smoke.
    /// Vanilla projectile verbs reach it through <see cref="Patch_Verb_GraphModularWeaponShot"/>; an integration
    /// whose verbs do not derive from <see cref="Verb_LaunchProjectile"/> calls it once for each shot it fires.
    /// </summary>
    public static class GraphWeaponShots
    {
        public static void NotifyFired(Verb verb)
        {
            ThingWithComps equipment = verb?.EquipmentSource;
            if (equipment == null) return;
            CompGraphModularWeapon comp = equipment.GetComp<CompGraphModularWeapon>();
            if (comp?.Frame != null) { comp.NotifyShot(verb); return; }
            // Ordinary guns and turret guns that carry real-world gunfire settings.
            ProceduralGunfireExtension gunfire = equipment.def.GetModExtension<ProceduralGunfireExtension>();
            if (gunfire != null) ProceduralGunfire.NotifyShot(verb, gunfire);
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_Verb_GraphModularWeaponShot
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_LaunchProjectile __instance, bool __result)
        {
            if (__result) GraphWeaponShots.NotifyFired(__instance);
        }
    }
}
