using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;
using Quaternion = System.Numerics.Quaternion;

namespace Helodrace
{
    /// <summary>
    /// Implemented by the CompProperties of turrets whose visible top is drawn
    /// by a comp from several layers instead of the vanilla turret top graphic.
    /// The layers are drawn at rest, facing the placement rotation.
    /// </summary>
    public interface ITurretGhostLayers
    {
        void DrawGhostLayers(ThingDef def, Vector3 center, Rot4 rot, NativeColor ghostCol);
    }

    /// <summary>
    /// Draws comp-rendered turret tops in the placement preview.
    /// </summary>
    public class PlaceWorker_LayeredTurretGhost : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, UnityEngine.Color ghostCol, Thing thing = null)
        {
            if (def?.comps == null)
            {
                return;
            }

            NativeColor nativeGhostCol = ghostCol.ToNative();
            Vector3 drawPos = GenThing.TrueCenter(center, rot, def.Size, AltitudeLayer.MetaOverlays.AltitudeFor()).ToNative();
            foreach (CompProperties props in def.comps)
            {
                if (props is ITurretGhostLayers layers)
                {
                    layers.DrawGhostLayers(def, drawPos, rot, nativeGhostCol);
                }
            }
        }
    }

    public static class TurretGhostUtility
    {
        public const float LayerStep = 0.0015f;

        /// <summary>
        /// Draws one layer at <paramref name="pos"/> and raises the cursor so the next layer is drawn above it.
        /// </summary>
        public static void DrawLayer(ref Vector3 pos, string texPath, float angleDegrees, float size, NativeColor ghostCol)
        {
            if (texPath.NullOrEmpty())
            {
                return;
            }

            Material material = MaterialPool.MatFrom(texPath, ShaderDatabase.Transparent, ghostCol.ToGame());
            Quaternion rotation = Quaternion.AngleAxis(angleDegrees, Vector3.UnitY);
            Vector3 scale = new Vector3(size, 1f, size);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(pos, rotation, scale).ToGame(), material, 0);
            pos.Y += LayerStep;
        }
    }
}
