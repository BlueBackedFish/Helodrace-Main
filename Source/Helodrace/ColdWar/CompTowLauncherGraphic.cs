using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;
using Quaternion = System.Numerics.Quaternion;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Defines the two artwork layers used when this ammunition is loaded into
    /// an M220 TOW launcher. More missile types can provide different paths.
    /// </summary>
    public class TowLoadedGraphicExtension : DefModExtension
    {
        public string loadedLineTexPath;
        public string loadedTexPath;
    }

    public class CompProperties_TowLauncherGraphic : CompProperties, ITurretGhostLayers
    {
        public string lowTexPath;
        public string highTexPath;
        public string baseTexPath;
        public float baseDrawSize = 1.3f;
        public float drawSize = 2f;
        public float rotationOffsetDegrees = -90f;

        public CompProperties_TowLauncherGraphic()
        {
            compClass = typeof(CompTowLauncherGraphic);
        }

        public void DrawGhostLayers(ThingDef def, Vector3 center, Rot4 rot, NativeColor ghostCol)
        {
            // A new launcher is unloaded.
            float angle = rot.AsAngle + rotationOffsetDegrees;
            TurretGhostUtility.DrawLayer(ref center, baseTexPath, angle, baseDrawSize, ghostCol);
            TurretGhostUtility.DrawLayer(ref center, lowTexPath, angle, drawSize, ghostCol);
            TurretGhostUtility.DrawLayer(ref center, highTexPath, angle, drawSize, ghostCol);
        }
    }

    /// <summary>
    /// Draw order (bottom to top): loaded missile line, launcher low, loaded
    /// missile, launcher high. The launcher halves are always drawn, while the
    /// ammunition layers disappear after firing and throughout reloading.
    /// </summary>
    public class CompTowLauncherGraphic : ThingComp
    {
        private Material lowMaterial;
        private Material highMaterial;
        private Material baseMaterial;
        private ThingDef cachedShellDef;
        private Material loadedLineMaterial;
        private Material loadedMaterial;

        private CompProperties_TowLauncherGraphic Props =>
            (CompProperties_TowLauncherGraphic)props;

        public override void PostDraw()
        {
            base.PostDraw();

            Building_TurretGun turret = parent as Building_TurretGun;
            if (turret?.Top == null)
            {
                return;
            }

            Quaternion rotation = Quaternion.AngleAxis(
                turret.Top.CurRotation + Props.rotationOffsetDegrees,
                Vector3.UnitY);
            Vector3 drawPos = parent.DrawPos.ToNative();
            drawPos.Y = AltitudeLayer.BuildingOnTop.AltitudeFor();
            Vector3 scale = new Vector3(Props.drawSize, 1f, Props.drawSize);

            // The tripod stays laid in the building's facing; only the launcher traverses.
            Vector3 basePos = drawPos;
            basePos.Y -= 0.002f;
            DrawLayer(basePos,
                Quaternion.AngleAxis(parent.Rotation.AsAngle + Props.rotationOffsetDegrees, Vector3.UnitY),
                new Vector3(Props.baseDrawSize, 1f, Props.baseDrawSize),
                BaseMaterial);

            CompChangeableProjectile loader = turret.GunCompEq?.parent?.TryGetComp<CompChangeableProjectile>();
            TowLoadedGraphicExtension shellGraphic = loader?.Loaded == true
                ? loader.LoadedShell?.GetModExtension<TowLoadedGraphicExtension>()
                : null;

            // Keep these increments explicit: changing their order changes how
            // the missile is occluded by the launch tube artwork.
            if (shellGraphic != null)
            {
                CacheShellMaterials(loader.LoadedShell, shellGraphic);
                DrawLayer(drawPos, rotation, scale, loadedLineMaterial);
            }

            drawPos.Y += 0.001f;
            DrawLayer(drawPos, rotation, scale, LowMaterial);

            if (shellGraphic != null)
            {
                drawPos.Y += 0.001f;
                DrawLayer(drawPos, rotation, scale, loadedMaterial);
            }

            drawPos.Y += 0.001f;
            DrawLayer(drawPos, rotation, scale, HighMaterial);
        }

        private static void DrawLayer(Vector3 drawPos, Quaternion rotation, Vector3 scale, Material material)
        {
            if (material != null)
            {
                Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(drawPos, rotation, scale).ToGame(), material, 0);
            }
        }

        private void CacheShellMaterials(ThingDef shellDef, TowLoadedGraphicExtension extension)
        {
            if (cachedShellDef == shellDef)
            {
                return;
            }

            cachedShellDef = shellDef;
            loadedLineMaterial = MaterialFrom(extension.loadedLineTexPath);
            loadedMaterial = MaterialFrom(extension.loadedTexPath);
        }

        private static Material MaterialFrom(string texPath)
        {
            return texPath.NullOrEmpty() ? null : MaterialPool.MatFrom(texPath, ShaderDatabase.Cutout);
        }

        private Material LowMaterial => lowMaterial ?? (lowMaterial = MaterialFrom(Props.lowTexPath));
        private Material BaseMaterial => baseMaterial ?? (baseMaterial = MaterialFrom(Props.baseTexPath));
        private Material HighMaterial => highMaterial ?? (highMaterial = MaterialFrom(Props.highTexPath));
    }
}
