using HarmonyLib;
using Helodrace.Tactical;
using RimWorld;
using Verse;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Moves a standing Helod about its feet. Everything worn or grown hangs off this one transform; the gun, its sling
    /// and carried things take their position from it. Zoomed far out the game draws a cached picture and nothing moves.
    /// </summary>
    [HarmonyPatch(typeof(PawnRenderer), "GetDrawParms")]
    public static class Patch_PawnRenderer_GetDrawParms_HelodBody
    {
        /// <summary>From the middle of an adult's drawing to its feet, in cells.</summary>
        internal const float Feet = 0.55f;
        private const PawnRenderFlags StillPictures = PawnRenderFlags.Portrait | PawnRenderFlags.Cache | PawnRenderFlags.Statue;

        public static void Postfix(Pawn ___pawn, ref PawnDrawParms __result)
        {
            if ((__result.flags & StillPictures) != 0 || __result.posture != PawnPosture.Standing || __result.swimming
                || !___pawn.Spawned || !HelodRace.IsHelod(___pawn) || TacticalHighSpeedMovementUtility.IsSliding(___pawn)) return;
            // Turned about its middle, from which the game places the gun.
            float lean = HelodAimHeight.Lean(___pawn, __result.facing);
            if (lean != 0f)
            {
                Vector3 middle = __result.matrix.Position().ToNative();
                Quaternion leaning = HelodAppendageAnimation.RotationAboutUp(lean);
                __result.matrix = SpatialMath.CreateTransform(middle - Vector3.Transform(middle, leaning), leaning, Vector3.One).ToGame() * __result.matrix;
            }
            if (SupportedFire.For(___pawn) != null) return;
            BodyPose pose = HelodAppendageAnimation.BodyPoseFor(___pawn, __result.facing);
            if (pose.IsStill) return;

            Vector3 feet = __result.matrix.Position().ToNative() - new Vector3(0f, 0f, Feet * HelodAimHeight.Frame(___pawn));
            Quaternion turn = HelodAppendageAnimation.RotationAboutUp(pose.Angle);
            var scale = new Vector3(1f, 1f, pose.Height);
            Vector3 move = feet + new Vector3(pose.Shift, 0f, 0f) - Vector3.Transform(feet * scale, turn);
            // Engine contract: PawnDrawParms.matrix is a game matrix.
            __result.matrix = SpatialMath.CreateTransform(move, turn, scale).ToGame() * __result.matrix;
        }
    }
}
