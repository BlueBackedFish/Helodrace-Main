using System;
using System.Collections.Generic;
using System.Numerics;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Matrix4x4 = System.Numerics.Matrix4x4;

namespace Helodrace.Airdrop
{
    // Canopy sprite registration. The canopy art is drawn for the map camera (dome seen from above
    // and in front), so it is only ever rotated in the screen plane, never yawed with the load.
    public class ParachuteCanopyDef : Def
    {
        public string texPath;
        // XML authoring fields (Verse ParseHelper reads only game vectors); imported with ToNative() at use.
        public UnityEngine.Vector2 drawSize = new UnityEngine.Vector2(3.77f, 3.4f);
        public UnityEngine.Vector2 skirtCenter;
        public UnityEngine.Vector2 skirtRadius = new UnityEngine.Vector2(.42f, .42f);
        public int suspensionLines = 9;
        public UnityEngine.Color lineColor = new UnityEngine.Color(177 / 255f, 173 / 255f, 144 / 255f);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (texPath.NullOrEmpty()) yield return "texPath is required.";
            if (suspensionLines < 2) yield return "At least two suspension lines are required.";
        }
    }

    // Geometry of one rig, in tiles.
    public struct ParachuteRigLayout
    {
        public int canopies;
        public float canopyScale;
        public float slingLength;   // hang points -> clevis
        public float riserLength;   // clevis -> canopy cluster centre
        public float ringRadius;    // canopy centres around the cluster axis
        public float lineLength;    // canopy skirt -> confluence of its suspension lines
        public float splay;         // outward lean of each canopy axis in a cluster

        public static ParachuteRigLayout ForCanopies(int count, float scale = 1)
        {
            count = Math.Max(1, count);
            return new ParachuteRigLayout
            {
                canopies = count, canopyScale = scale,
                slingLength = 1.6f * scale, riserLength = (count > 1 ? 5.0f : 3.8f) * scale,
                ringRadius = count == 1 ? 0 : (count == 2 ? 1.9f : count == 3 ? 2.2f : 2.7f) * scale,
                lineLength = 2.4f * scale, splay = count == 1 ? 0 : .22f,
            };
        }
    }

    // Draws the slings, risers, suspension lines and canopies of one descending load. All points are
    // screen points on the map plane (X east, Z north + height); air-space directions are projected
    // with Project. Owns a dynamic line mesh; dispose it with the load.
    public sealed class ParachuteRig : IDisposable
    {
        private const float SlingWidth = .055f, RiserWidth = .045f, LineWidth = .026f;
        private static Material lineMaterial;
        private Mesh lineMesh;
        private readonly MaterialPropertyBlock canopyProperties = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock lineProperties = new MaterialPropertyBlock();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<CanopyPose> poses = new List<CanopyPose>();
        // Mesh upload buffer (game resource boundary).
        private readonly List<UnityEngine.Vector3> upload = new List<UnityEngine.Vector3>();

        public struct CanopyPose
        {
            public Vector3 center;      // screen point of the sprite centre
            public float angle;         // screen-plane rotation, degrees clockwise from map north
            public Vector2 scale;       // sprite size in tiles
            public Vector3 confluence;  // where its suspension lines meet the riser
            public Matrix4x4 sprite;    // unit quad -> screen
        }

        // Air space (X east, Y up, Z north) -> map screen offset. Height is shown as a northward shift.
        public static Vector3 Project(Vector3 air) => new Vector3(air.X, 0, air.Z + air.Y);
        // Rig offsets read as seen by an oblique map camera: ground north-south distance is foreshortened
        // against height, so canopies trailing a north- or south-bound load still rise above it.
        public const float DepthScale = .45f;
        public static Vector3 ProjectRig(Vector3 air) => new Vector3(air.X, 0, air.Z * DepthScale + air.Y);

        // Pure layout of the rig, shared by drawing and tests.
        public static Vector3 Solve(IReadOnlyList<Vector3> hangPoints, Vector3 riser, ParachuteRigLayout layout,
            ParachuteCanopyDef canopy, float opening, int ticks, List<CanopyPose> result)
        {
            result.Clear();
            Vector3 load = Vector3.Zero;
            for (int i = 0; i < hangPoints.Count; i++) load += hangPoints[i];
            load /= Math.Max(1, hangPoints.Count); load.Y = 0;
            riser = Vector3.Normalize(riser);
            // Canopies are pulled out of their bags first, then the risers stretch to full length.
            float stretch = .6f + .4f * opening;
            Vector3 clevis = load + ProjectRig(riser * layout.slingLength * stretch);
            Vector3 e1 = Vector3.Cross(riser, Vector3.UnitZ);
            e1 = e1.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(e1);
            Vector3 e2 = Vector3.Cross(e1, riser);
            Vector2 size = canopy.drawSize.ToNative() * layout.canopyScale;
            Vector2 skirt = canopy.skirtCenter.ToNative();
            for (int i = 0; i < layout.canopies; i++)
            {
                float a = layout.canopies switch { 1 => 0f, 2 => i * MathF.PI, 3 => MathF.PI / 2 + i * 2 * MathF.PI / 3, _ => MathF.PI / 4 + i * MathF.PI / 2 };
                Vector3 ring = layout.canopies == 1 ? Vector3.Zero : e1 * MathF.Cos(a) + e2 * MathF.Sin(a);
                Vector3 axis = Vector3.Normalize(riser + ring * layout.splay);
                Vector3 centerAir = riser * layout.riserLength * stretch + ring * layout.ringRadius * opening;
                Vector3 screenAxis = ProjectRig(axis);
                // Bias toward screen north so a canopy seen nose-on keeps a stable upright pose.
                float angle = Math.Clamp(MathF.Atan2(screenAxis.X, screenAxis.Z + .35f) * Mathf.Rad2Deg, -80f, 80f);
                // Opening: a narrow streamer that blooms; afterwards a slow, per-canopy breathing.
                float breathe = opening * .025f * MathF.Sin(ticks * .19f + i * 1.7f);
                var scale = new Vector2(size.X * (.15f + .85f * opening) * (1 + breathe),
                    size.Y * (.5f + .5f * opening) * (1 - breathe * .8f));
                var pose = new CanopyPose { center = clevis + ProjectRig(centerAir), angle = angle, scale = scale };
                pose.sprite = Matrix4x4.CreateScale(new Vector3(scale.X, 1, scale.Y)) *
                    Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle * Mathf.Deg2Rad)) *
                    Matrix4x4.CreateTranslation(pose.center);
                Vector3 skirtCenter = Vector3.Transform(new Vector3(skirt.X, 0, skirt.Y), pose.sprite);
                pose.confluence = skirtCenter - ProjectRig(axis) * layout.lineLength * stretch;
                result.Add(pose);
            }
            return clevis;
        }

        public void Draw(IReadOnlyList<Vector3> hangPoints, Vector3 riser, ParachuteRigLayout layout, ParachuteCanopyDef canopy,
            float opening, float alpha, float altitude, int ticks)
        {
            if (alpha <= 0 || hangPoints.Count == 0) return;
            Vector3 clevis = Solve(hangPoints, riser, layout, canopy, opening, ticks, poses);
            vertices.Clear(); triangles.Clear();
            float lineY = altitude + .16f;
            for (int i = 0; i < hangPoints.Count; i++) AddLine(hangPoints[i], clevis, SlingWidth, lineY);
            Vector2 skirt = canopy.skirtCenter.ToNative(), radius = canopy.skirtRadius.ToNative();
            foreach (var pose in poses)
            {
                AddLine(clevis, pose.confluence, RiserWidth, lineY);
                // Lines run to the visible lower skirt arc, between the two side edges.
                for (int k = 0; k < canopy.suspensionLines; k++)
                {
                    float phi = -MathF.PI * k / (canopy.suspensionLines - 1);
                    var local = new Vector3(skirt.X + MathF.Cos(phi) * radius.X, 0, skirt.Y + MathF.Sin(phi) * radius.Y);
                    AddLine(pose.confluence, Vector3.Transform(local, pose.sprite), LineWidth, lineY);
                }
            }
            if (lineMesh == null) { lineMesh = new Mesh { name = "Parachute rig lines" }; lineMesh.MarkDynamic(); }
            upload.Clear();
            foreach (var v in vertices) upload.Add(v.ToGame());
            lineMesh.Clear(); lineMesh.SetVertices(upload); lineMesh.SetTriangles(triangles, 0); lineMesh.RecalculateBounds();
            if (lineMaterial == null) lineMaterial = new Material(ShaderDatabase.Transparent) { mainTexture = BaseContent.WhiteTex };
            var color = canopy.lineColor.ToNative(); color.a = alpha;
            lineProperties.SetColor("_Color", color.ToGame());
            Graphics.DrawMesh(lineMesh, UnityEngine.Matrix4x4.identity, lineMaterial, 0, null, 0, lineProperties);

            // Far canopies (further north on screen) first, so nearer domes overlap them.
            poses.Sort((a, b) => b.center.Z.CompareTo(a.center.Z));
            var material = MaterialPool.MatFrom(canopy.texPath, ShaderDatabase.Transparent);
            canopyProperties.SetColor("_Color", new UnityEngine.Color(1, 1, 1, alpha));
            for (int i = 0; i < poses.Count; i++)
            {
                var sprite = poses[i].sprite;
                sprite.M42 = altitude + .25f + i * .004f;
                Graphics.DrawMesh(MeshPool.plane10, sprite.ToGame(), material, 0, null, 0, canopyProperties);
            }
        }

        private void AddLine(Vector3 a, Vector3 b, float width, float y)
        {
            a.Y = y; b.Y = y;
            Vector3 along = b - a;
            if (along.LengthSquared() < 1e-8f) return;
            Vector3 side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, along)) * width * .5f;
            int i = vertices.Count;
            vertices.Add(a - side); vertices.Add(a + side); vertices.Add(b + side); vertices.Add(b - side);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 1); triangles.Add(i); triangles.Add(i + 3); triangles.Add(i + 2);
        }

        public void Dispose()
        {
            if (lineMesh != null) UnityEngine.Object.Destroy(lineMesh);
            lineMesh = null;
        }
    }
}
