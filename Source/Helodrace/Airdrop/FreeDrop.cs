using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;

namespace Helodrace.Airdrop
{
    // Free-fall settings on the falling cargo's ThingDef.
    public class FreeDropProperties : DefModExtension
    {
        // The closed padded bundle the cargo becomes on the ground.
        public ThingDef landedDef;
        public int fallTicks = 75;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (landedDef == null) yield return "landedDef is required.";
            if (fallTicks <= 0) yield return "fallTicks must be positive.";
        }
    }

    // Pure free-fall motion over progress 0..1: the bundle leaves the aircraft at drop height carrying
    // forward speed that air drag takes off, and accelerates down until it hits the ground.
    public static class FreeDropMotion
    {
        public const float InitialHeight = ParachuteDropMotion.InitialHeight;
        public const float TumbleDegrees = 14f;

        public static float Height(float progress) { float t = Math.Clamp(progress, 0, 1); return InitialHeight * (1 - t * t); }
        // Share of the release offset still ahead of the landing point (forward speed decays to zero).
        public static float DriftRemaining(float progress) { float t = Math.Clamp(progress, 0, 1); return (1 - t) * (1 - t); }
        // Screen-plane tumble of the bundle, dying out toward impact.
        public static float Tumble(float progress)
        {
            float t = Math.Clamp(progress, 0, 1);
            return TumbleDegrees * MathF.Sin(t * MathF.PI * 2.5f) * (1 - t);
        }
        public static Vector3 GroundPosition(Vector3 landing, Vector3 releaseOffset, float progress) =>
            landing + releaseOffset * DriftRemaining(progress);
        // The ground shadow darkens as the bundle comes down.
        public static float ShadowAlpha(float progress) => .10f + .22f * Math.Clamp(progress, 0, 1);
    }

    // A padded supply bundle dropped without a parachute. It lands hard as a closed free-drop bundle.
    public class FreeDropCargo : AirdropCargo
    {
        public FreeDropProperties Props => def.GetModExtension<FreeDropProperties>();
        public override int DescentTicks => Props.fallTicks;
        public override ThingDef LandedDef => Props.landedDef;

        protected override void DrawAt(UnityEngine.Vector3 gameDrawLoc, bool flip = false)
        {
            if (elapsed < 0 || contents.Count == 0) return;
            float progress = Progress;
            var graphic = LandedDef.graphicData;
            float size = graphic.drawSize.x, offsetZ = graphic.drawOffset.z;
            Rot4 facing = Facing;
            Vector3 ground = FreeDropMotion.GroundPosition(Landing, releaseOffset, progress);
            Matrix4x4 scale = Matrix4x4.CreateScale(new Vector3(size, 1, size)) * Matrix4x4.CreateTranslation(new Vector3(0, 0, offsetZ));
            // Shadow on the ground under the falling bundle.
            Matrix4x4 shadow = scale * Matrix4x4.CreateTranslation(new Vector3(ground.X, AltitudeLayer.Shadows.AltitudeFor(), ground.Z));
            Graphics.DrawMesh(MeshPool.plane10, shadow.ToGame(), MaterialPool.MatFrom(graphic.texPath + "_" + Suffix(facing),
                ShaderDatabase.Transparent, new Color(0, 0, 0, FreeDropMotion.ShadowAlpha(progress)).ToGame()), 0);
            Vector3 screen = ground + ParachuteRig.Project(Vector3.UnitY * FreeDropMotion.Height(progress));
            Matrix4x4 body = scale * Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromAxisAngle(Vector3.UnitY,
                FreeDropMotion.Tumble(progress) * Mathf.Deg2Rad)) *
                Matrix4x4.CreateTranslation(new Vector3(screen.X, AltitudeLayer.Skyfaller.AltitudeFor(), screen.Z));
            Graphics.DrawMesh(MeshPool.plane10, body.ToGame(), LandedDef.graphic.MatAt(facing), 0);
        }

        private static string Suffix(Rot4 rotation) => rotation.AsInt switch { 0 => "north", 1 => "east", 2 => "south", _ => "west" };

        // A hard landing throws up more dust than a parachute touchdown.
        protected override void Touchdown(Map map, IntVec3 cell)
        {
            UnityEngine.Vector3 at = cell.ToVector3Shifted();
            FleckMaker.ThrowDustPuff(at, map, 2.2f);
            foreach (IntVec3 side in GenAdj.CardinalDirections)
                FleckMaker.ThrowDustPuff((cell + side).ToVector3Shifted(), map, 1.2f);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string state = elapsed < 0 ? "HD_Airdrop_Releasing".Translate() :
                "HD_Airdrop_Falling".Translate((100f * Progress).ToString("F0"), CargoMass.ToString("N0"));
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }
    }
}
