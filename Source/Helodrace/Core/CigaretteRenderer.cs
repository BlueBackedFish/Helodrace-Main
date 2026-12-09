using UnityEngine;
using Verse;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;
using Quaternion = System.Numerics.Quaternion;

namespace Helodrace
{
    /// <summary>
    /// Assembles a cigarette of any length from parts cut out of the original
    /// 128px on-hand frame (ArtSource/Cigarette/make_cigarette_parts.py):
    /// filter | paper (stretched) | burn line | ash (stretched) | tip, with the
    /// ember glow laid over the burn line. Lengths are continuous, so the stick
    /// burns down smoothly and only a flick or a falling ash shortens it at once.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class CigaretteRenderer
    {
        private const string Root = "Items/Cigarette/OnHand/HD_Cigarette";

        // Layout in pixels of the original 128px canvas. Every part is cut from
        // rows 50..65, i.e. centred 6px above the canvas centre.
        private const float CanvasPixels = 128f;
        private const float PartPixels = 16f;
        private const float PartAboveCentre = 6f;
        private const float FilterLeft = 6f;
        private const float FilterWidth = 32f;
        private const float BurnLineWidth = 3f;
        private const float TipWidth = 6f;
        private const float EmberWidth = 9f;
        private const float StickRight = 122f;
        /// <summary>Paper length one burn stage consumes, as in the old frame steps.</summary>
        internal const float BurnUnitPixels = 61f / 12f;

        private static readonly Material Filter = PartMaterial("Filter", ShaderDatabase.Cutout);
        private static readonly Material Paper = PartMaterial("Paper", ShaderDatabase.Cutout);
        private static readonly Material BurnLine = PartMaterial("BurnLine", ShaderDatabase.Cutout);
        private static readonly Material Ash = PartMaterial("Ash", ShaderDatabase.Cutout);
        private static readonly Material TipLit = PartMaterial("TipLit", ShaderDatabase.Cutout);
        private static readonly Material TipUnlit = PartMaterial("TipUnlit", ShaderDatabase.Cutout);
        private static readonly Texture2D EmberTexture = PartTexture("Ember");

        /// <param name="center">Where the whole 128px frame would have been drawn.</param>
        /// <param name="angle">Yaw in degrees, as Graphic.Draw rotates the frame.</param>
        /// <param name="burned">Tobacco consumed, in burn units; ignored when unlit.</param>
        /// <param name="ash">Ash still on the tip, in burn units.</param>
        /// <param name="ember">Glow colour; alpha 0 draws no ember.</param>
        internal static void Draw(Vector3 center, float angle, Vector2 drawSize, bool lit,
            float burned, float ash, NativeColor ember)
        {
            Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.UnitY);
            float right = lit ? StickRight - (burned - ash) * BurnUnitPixels : StickRight;
            float tipLeft = right - TipWidth;
            float ashWidth = lit ? ash * BurnUnitPixels : 0f;
            float burnLeft = tipLeft - ashWidth - BurnLineWidth;
            float paperLeft = FilterLeft + FilterWidth;
            float paperRight = Mathf.Max(paperLeft, lit ? burnLeft : tipLeft);

            Part(Filter, center, rotation, drawSize, FilterLeft, FilterWidth);
            Part(Paper, center, rotation, drawSize, paperLeft, paperRight - paperLeft);
            if (!lit)
            {
                Part(TipUnlit, center, rotation, drawSize, tipLeft, TipWidth);
                return;
            }
            Part(BurnLine, center, rotation, drawSize, paperRight, BurnLineWidth);
            Part(Ash, center, rotation, drawSize, paperRight + BurnLineWidth, ashWidth);
            Part(TipLit, center, rotation, drawSize, paperRight + BurnLineWidth + ashWidth, TipWidth);
            if (ember.a > 0f)
            {
                Vector3 emberCenter = center;
                emberCenter.Y += 0.001f;
                Part(EmberMaterial(ember), emberCenter, rotation, drawSize, paperRight, EmberWidth);
            }
        }

        private static void Part(Material material, Vector3 center, Quaternion rotation,
            Vector2 drawSize, float left, float width)
        {
            if (width <= 0f)
            {
                return;
            }
            float metresPerPixelX = drawSize.X / CanvasPixels;
            float metresPerPixelZ = drawSize.Y / CanvasPixels;
            Vector3 local = new Vector3(
                (left + width * 0.5f - CanvasPixels * 0.5f) * metresPerPixelX,
                0f,
                PartAboveCentre * metresPerPixelZ);
            Vector3 position = center + Vector3.Transform(local, rotation);
            Vector3 scale = new Vector3(width * metresPerPixelX, 1f, PartPixels * metresPerPixelZ);
            Graphics.DrawMesh(MeshPool.plane10,
                SpatialMath.CreateTransform(position, rotation, scale).ToGame(), material, 0);
        }

        // MaterialPool caches one material per colour; callers quantize the colour.
        private static Material EmberMaterial(NativeColor color)
            => MaterialPool.MatFrom(new MaterialRequest(EmberTexture, ShaderDatabase.MoteGlow, color.ToGame()));

        private static Material PartMaterial(string part, Shader shader)
            => MaterialPool.MatFrom(new MaterialRequest(PartTexture(part), shader));

        private static Texture2D PartTexture(string part)
        {
            Texture2D texture = ContentFinder<Texture2D>.Get(Root + part);
            // Stretched one-pixel columns must not wrap into their opposite edge.
            texture.CoreTexture.wrapMode = Waylith.Rendering.TextureWrapMode.Clamp;
            return texture;
        }
    }
}
