using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Color32 = Waylith.Math.Color32;
using Quaternion = System.Numerics.Quaternion;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// The sling a graph rifle takes, read from its swinging sling loops: one loop hangs it from a single point, two carry it
    /// across the back, and three add a strap along the rifle. Rings drawn at the same place count as one loop.
    /// </summary>
    public sealed class GraphSlingLayout
    {
        /// <summary>Loops closer along the rifle than this (canvas pixels) are one fitting.</summary>
        private const float SamePlace = 120f;

        public sealed class Loop
        {
            /// <summary>Where the loop hangs, on the canvas.</summary>
            public Vector2 pivot;
            /// <summary>From the pivot to where the strap runs through it.</summary>
            public float reach;
            public readonly List<GraphPartLayer> layers = new List<GraphPartLayer>();
        }

        /// <summary>From the butt to the muzzle.</summary>
        public readonly List<Loop> loops = new List<Loop>();

        /// <summary>1, 2 or 3 point sling; 0 for a rifle without swinging loops.</summary>
        public int Points => Math.Min(3, loops.Count);

        private static readonly ConditionalWeakTable<GraphWeaponAssembly, GraphSlingLayout> cache = new ConditionalWeakTable<GraphWeaponAssembly, GraphSlingLayout>();

        public static GraphSlingLayout For(GraphWeaponAssembly assembly) => cache.GetValue(assembly, Build);

        private static GraphSlingLayout Build(GraphWeaponAssembly assembly)
        {
            var found = new List<Loop>();
            foreach (GraphPartNode node in assembly.Supported)
            {
                foreach (GraphPartLayer layer in node.def.layers)
                {
                    if (layer.motion != GraphPartMotion.SlingSwivel) continue;
                    Vector2 pivot = (layer.pivot?.Value ?? layer.offset.Value + new Vector2(layer.size.x * 0.5f, 0f)) + node.shift;
                    var loop = new Loop { pivot = pivot, reach = Math.Max(8f, layer.offset.y + node.shift.Y + layer.size.y * 0.88f - pivot.Y) };
                    loop.layers.Add(layer);
                    found.Add(loop);
                }
            }
            found.Sort((a, b) => a.pivot.X.CompareTo(b.pivot.X));
            var layout = new GraphSlingLayout();
            foreach (Loop loop in found)
            {
                Loop last = layout.loops.Count > 0 ? layout.loops[layout.loops.Count - 1] : null;
                if (last != null && loop.pivot.X - last.pivot.X < SamePlace) last.layers.AddRange(loop.layers);
                else layout.loops.Add(loop);
            }
            return layout;
        }
    }

    /// <summary>
    /// How a rifle hangs on the back for one facing, with its strap. Everything is in the pawn's own plane (x east, z north, in
    /// cells from its centre) and does not change while the rifle, the facing and the pawn's size stay the same.
    /// </summary>
    public sealed class GraphSlungPose
    {
        public Vector2 offset;
        public float angle;
        public bool flipped;
        /// <summary>The back faces the viewer: the rifle lies over the body, and the strap on the chest is out of sight.</summary>
        public bool overBody;
        /// <summary>Strap on the body, under the head, and strap beside the rifle; null when there is none to see.</summary>
        public Mesh body, back;
        /// <summary>Turn of each sling loop layer, pulled toward its strap.</summary>
        public Func<GraphPartLayer, float> loopAngle;

        private const float StrapWidth = 0.05f;

        private sealed class Poses
        {
            public readonly Dictionary<(int facing, bool mirrored, float size, Fit fit), GraphSlungPose> known =
                new Dictionary<(int, bool, float, Fit), GraphSlungPose>();

            // The meshes are the engine's; they go with the assembly they were made for.
            ~Poses()
            {
                lock (discarded)
                    foreach (GraphSlungPose pose in known.Values)
                    {
                        if (pose.body != null) discarded.Add(pose.body);
                        if (pose.back != null) discarded.Add(pose.back);
                    }
            }
        }

        private static readonly ConditionalWeakTable<GraphWeaponAssembly, Poses> cache = new ConditionalWeakTable<GraphWeaponAssembly, Poses>();
        private static readonly List<Mesh> discarded = new List<Mesh>();

        /// <param name="mirrored">Tilts it the other way, to cross a launcher already on the back.</param>
        public static GraphSlungPose For(CompGraphModularWeapon comp, Pawn pawn, Rot4 facing, bool mirrored)
        {
            GraphSlingLayout layout = GraphSlingLayout.For(comp.Assembly);
            if (layout.Points == 0) return null;
            Poses poses = cache.GetOrCreateValue(comp.Assembly);
            Fit fit = Fit.For(pawn);
            float size = fit == Fit.Helod ? HelodAimHeight.Frame(pawn) : pawn.ageTracker?.CurLifeStage?.equipmentDrawDistanceFactor ?? 1f;
            var key = (facing.AsInt, mirrored, size, fit);
            if (!poses.known.TryGetValue(key, out GraphSlungPose pose))
            {
                DestroyDiscarded();
                pose = Build(comp, layout, facing, mirrored, size, fit);
                poses.known[key] = pose;
            }
            return pose;
        }

        private static void DestroyDiscarded()
        {
            lock (discarded)
            {
                foreach (Mesh mesh in discarded) UnityEngine.Object.Destroy(mesh);
                discarded.Clear();
            }
        }

        /// <summary>
        /// Where the strap runs on a body, seen from behind or facing east (in cells of an adult): over the shoulder, across the
        /// chest and round the waist, and where the rifle lies.
        /// </summary>
        private sealed class Fit
        {
            public Vector2 shoulder, hip, sideShoulder, sideHip;
            /// <summary>The strap across the body between shoulder and hip: from the front, and from the side with its own start.</summary>
            public Vector2[] chest, sideChest;
            /// <summary>Middle of the rifle, and the shoulder blade a single loop hangs at.</summary>
            public Vector2 centre, sideCentre, blade, sideBlade;
            /// <summary>Tilt of the rifle seen from the side, along the back.</summary>
            public float sideTilt;
            /// <summary>Lowest the middle of a rifle on a single loop hangs.</summary>
            public float lowest;

            /// <summary>A Helod: a narrow chest with the hips behind it, leaning forward, and most of the height above the shoulders.</summary>
            public static readonly Fit Helod = new Fit
            {
                shoulder = new Vector2(0.12f, 0.2f), hip = new Vector2(-0.18f, -0.13f),
                chest = new[] { new Vector2(0.12f, 0.2f), new Vector2(-0.01f, 0.06f), new Vector2(-0.18f, -0.13f) },
                sideShoulder = new Vector2(-0.06f, 0.2f), sideHip = new Vector2(-0.2f, -0.12f),
                sideChest = new[] { new Vector2(0.08f, 0.21f), new Vector2(0.07f, 0.08f), new Vector2(-0.02f, -0.05f), new Vector2(-0.2f, -0.12f) },
                centre = new Vector2(0f, 0.03f), sideCentre = new Vector2(-0.16f, 0.09f),
                blade = new Vector2(0.03f, 0.16f), sideBlade = new Vector2(-0.13f, 0.16f), sideTilt = 70f, lowest = 0.03f,
            };

            private static readonly Dictionary<BodyTypeDef, Fit> others = new Dictionary<BodyTypeDef, Fit>();
            private static readonly Fit unknown = Human(null);

            public static Fit For(Pawn pawn)
            {
                if (HelodRace.IsHelod(pawn)) return Helod;
                BodyTypeDef body = pawn.story?.bodyType;
                if (body == null) return unknown;
                if (!others.TryGetValue(body, out Fit fit)) others[body] = fit = Human(body);
                return fit;
            }

            private static Fit Human(BodyTypeDef body)
            {
                Vector2 shoulder = new Vector2(0.17f, 0.15f), hip = new Vector2(-Waist(body, false), -0.25f);
                Vector2 sideShoulder = new Vector2(-0.05f, 0.15f), sideHip = new Vector2(-Waist(body, true), -0.25f);
                return new Fit
                {
                    shoulder = shoulder, hip = hip, chest = new[] { shoulder, new Vector2(0.03f, -0.03f), hip },
                    sideShoulder = sideShoulder, sideHip = sideHip,
                    sideChest = new[] { sideShoulder, new Vector2(0.06f, 0.07f), new Vector2(0.09f, -0.08f), new Vector2(0.03f, -0.2f), sideHip },
                    centre = new Vector2(0f, -0.02f), sideCentre = new Vector2(-0.2f, -0.02f),
                    blade = new Vector2(0.04f, 0.12f), sideBlade = new Vector2(-0.17f, 0.12f), sideTilt = 80f, lowest = -0.1f,
                };
            }

            /// <summary>From the middle of the body to its edge at the height of the hip, inside the outline.</summary>
            private static float Waist(BodyTypeDef body, bool side)
            {
                if (body == null) return 0.17f;
                if (body == BodyTypeDefOf.Fat) return side ? 0.4f : 0.42f;
                if (body == BodyTypeDefOf.Hulk) return side ? 0.24f : 0.3f;
                if (body == BodyTypeDefOf.Male) return side ? 0.19f : 0.22f;
                if (body == BodyTypeDefOf.Thin) return side ? 0.14f : 0.11f;
                return 0.17f;
            }
        }

        private static GraphSlungPose Build(CompGraphModularWeapon comp, GraphSlingLayout layout, Rot4 facing, bool mirrored, float size, Fit fit)
        {
            // Worked out for a pawn seen from behind or facing east; the other two facings are their mirror images.
            bool side = facing.IsHorizontal;
            bool flip = facing == Rot4.South || facing == Rot4.West;
            if (mirrored && !side) flip = !flip;
            List<GraphSlingLayout.Loop> loops = layout.loops;
            GraphSlingLayout.Loop rear = loops[0], front = loops[loops.Count - 1];
            // With three points the body strap runs from the middle loop and another strap joins the ends along the rifle.
            GraphSlingLayout.Loop upper = layout.Points == 3 ? loops[loops.Count / 2] : front;

            // The muzzle points up, except on a rifle hung by a single loop behind its middle, which tips muzzle down.
            bool muzzleDown = layout.Points == 1 && Canvas(comp, front.pivot).X < 0f;
            float tilt = layout.Points == 1 ? 80f : layout.Points == 3 ? 62f : 54f;
            if (side) tilt = fit.sideTilt;
            var pose = new GraphSlungPose { angle = muzzleDown ? tilt : -tilt, overBody = facing == Rot4.North };

            Vector2 shoulder = (side ? fit.sideShoulder : fit.shoulder) * size, hip = (side ? fit.sideHip : fit.hip) * size;
            Vector2 centre = (side ? fit.sideCentre : fit.centre) * size;
            if (layout.Points == 1)
            {
                // The loop hangs at the shoulder blade and the weight below it.
                Vector2 wanted = (side ? fit.sideBlade : fit.blade) * size;
                centre = wanted - ModularTransform2D.RotateForWorldYaw(Canvas(comp, front.pivot), pose.angle);
                centre.Y = Math.Clamp(centre.Y, fit.lowest * size, 0.1f * size);
            }
            pose.offset = centre;

            var turns = new Dictionary<GraphPartLayer, float>();
            Vector2 upperEnd = Pull(upper, shoulder), lowerEnd = layout.Points == 1 ? upperEnd : Pull(rear, hip);
            StrapMesh backStrap = new StrapMesh(), bodyStrap = new StrapMesh();
            // Seen from behind, the strap goes from the loops over the shoulder and round the waist on the body itself.
            StrapMesh ends = pose.overBody ? bodyStrap : backStrap;
            ends.Add(upperEnd, shoulder);
            ends.Add(lowerEnd, hip);
            if (layout.Points == 3)
            {
                Vector2 end = Pull(front, World(upper.pivot));
                backStrap.Add(end, upperEnd);
                backStrap.Add(upperEnd, Vector2.Lerp(upperEnd, lowerEnd, 0.5f) + Down(0.03f), lowerEnd);
            }
            pose.back = backStrap.ToMesh(flip);

            if (!pose.overBody) bodyStrap.Add(Array.ConvertAll(side ? fit.sideChest : fit.chest, point => point * size));
            pose.body = bodyStrap.ToMesh(flip);
            pose.loopAngle = layer => turns.TryGetValue(layer, out float turn) ? turn : 0f;
            if (flip)
            {
                pose.flipped = true;
                pose.angle = -pose.angle;
                pose.offset.X = -pose.offset.X;
            }
            return pose;

            Vector2 World(Vector2 canvas) => pose.offset + ModularTransform2D.RotateForWorldYaw(Canvas(comp, canvas), pose.angle);

            // Toward the underside of the rifle.
            Vector2 Down(float cells) => ModularTransform2D.RotateForWorldYaw(new Vector2(0f, -cells), pose.angle);

            // Turns a loop toward where its strap goes and returns the strap's end in it.
            Vector2 Pull(GraphSlingLayout.Loop loop, Vector2 toward)
            {
                Vector2 pull = ModularTransform2D.RotateForWorldYaw(toward - World(loop.pivot), -pose.angle);
                float turn = pull.LengthSquared() < 0.000001f ? 0f : MathF.Atan2(-pull.X, -pull.Y);
                turn = Math.Clamp(turn, -1.75f, 1.75f);
                foreach (GraphPartLayer layer in loop.layers) turns[layer] = turn * (180f / MathF.PI);
                return World(loop.pivot + new Vector2(-MathF.Sin(turn), MathF.Cos(turn)) * loop.reach);
            }
        }

        private static Vector2 Canvas(CompGraphModularWeapon comp, Vector2 point) => GraphWeaponWorldRenderer.CanvasToLocal(comp, point);

        /// <summary>Flat strips along smoothed lines, one mesh for all of them.</summary>
        private sealed class StrapMesh
        {
            private const int StepsPerSpan = 5;
            private readonly List<Vector2> points = new List<Vector2>();
            private readonly List<UnityEngine.Vector3> vertices = new List<UnityEngine.Vector3>();
            private readonly List<UnityEngine.Vector2> uvs = new List<UnityEngine.Vector2>();
            private readonly List<int> triangles = new List<int>();

            public void Add(params Vector2[] line)
            {
                points.Clear();
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    Vector2 before = line[Math.Max(0, i - 1)], after = line[Math.Min(line.Length - 1, i + 2)];
                    int steps = line.Length == 2 ? 1 : StepsPerSpan;
                    for (int s = 0; s < steps; s++) points.Add(CatmullRom(before, line[i], line[i + 1], after, s / (float)steps));
                }
                points.Add(line[line.Length - 1]);
                float along = 0f;
                int first = vertices.Count;
                for (int i = 0; i < points.Count; i++)
                {
                    Vector2 direction = points[Math.Min(points.Count - 1, i + 1)] - points[Math.Max(0, i - 1)];
                    direction = direction.LengthSquared() < 0.0000001f ? Vector2.UnitX : Vector2.Normalize(direction);
                    Vector2 across = new Vector2(-direction.Y, direction.X) * (StrapWidth * 0.5f);
                    if (i > 0) along += Vector2.Distance(points[i], points[i - 1]) / StrapWidth;
                    vertices.Add(new Vector3(points[i].X + across.X, 0f, points[i].Y + across.Y).ToGame());
                    vertices.Add(new Vector3(points[i].X - across.X, 0f, points[i].Y - across.Y).ToGame());
                    uvs.Add(new Vector2(along, 1f).ToGame());
                    uvs.Add(new Vector2(along, 0f).ToGame());
                    if (i == 0) continue;
                    int a = first + i * 2 - 2;
                    triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
            }

            private static Vector2 CatmullRom(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
                => 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

            /// <summary>The strips as an engine mesh facing up, mirrored east to west when <paramref name="flip"/>; null without any.</summary>
            public Mesh ToMesh(bool flip)
            {
                if (vertices.Count == 0) return null;
                if (flip)
                {
                    for (int i = 0; i < vertices.Count; i++) vertices[i] = new UnityEngine.Vector3(-vertices[i].x, 0f, vertices[i].z);
                    for (int i = 0; i < triangles.Count; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
                }
                var mesh = new Mesh { name = "HDG_SlingStrap", vertices = vertices.ToArray(), uv = uvs.ToArray(), triangles = triangles.ToArray() };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    /// <summary>
    /// Where a gun is while it is not in the hands. A graph rifle with sling loops hangs on the back of a pawn that is not
    /// drafted. A sleeper's gun lies beside the body; a few pawns, always the same ones, sleep holding theirs, and so does
    /// everyone in a cryptosleep casket or another pod.
    /// </summary>
    public static class GraphWeaponCarry
    {
        /// <summary>Of every hundred pawns, how many sleep with the gun in their arms.</summary>
        public const int HuggersPerHundred = 12;

        /// <summary>Whether this pawn is one of those who hold the gun asleep: fixed by its ID.</summary>
        public static bool HugsByNature(int pawnId)
        {
            uint hash = (uint)pawnId * 2654435761u;
            hash = (hash ^ (hash >> 15)) * 2246822519u;
            return (hash >> 8) % 100 < HuggersPerHundred;
        }

        public static bool Hugs(Pawn pawn) => InPod(pawn) || HugsByNature(pawn.thingIDNumber);

        private static bool InPod(Pawn pawn)
            => pawn.ParentHolder is Building_CryptosleepCasket || pawn.ParentHolder is IThingHolderWithDrawnPawn
                || pawn.ParentHolder?.ParentHolder is IThingHolderWithDrawnPawn;

        private static bool IsGun(ThingWithComps weapon)
        {
            if (weapon.def.IsRangedWeapon != true) return false;
            foreach (VerbProperties verb in weapon.def.Verbs)
                if (verb.verbClass != null && typeof(Verb_LaunchProjectileStatic).IsAssignableFrom(verb.verbClass)) return false;
            return true;
        }

        /// <summary>Asleep, or lying down to sleep or rest; not a pawn that has collapsed or is in bed for something else.</summary>
        private static bool Resting(Pawn pawn) => InPod(pawn) || pawn.jobs?.curDriver is JobDriver_LayDown || pawn.jobs?.curDriver?.asleep == true;

        /// <param name="drawPos">The body's centre, at the altitude of its lowest layer.</param>
        internal static void Draw(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
        {
            const PawnRenderFlags Pictures = PawnRenderFlags.Portrait | PawnRenderFlags.Cache | PawnRenderFlags.Statue | PawnRenderFlags.Invisible;
            ThingWithComps weapon = pawn?.equipment?.Primary;
            if (weapon == null || pawn.Dead || (flags & Pictures) != 0 || !pawn.RaceProps.Humanlike) return;
            CompGraphModularWeapon comp = weapon.GetComp<CompGraphModularWeapon>();
            if (comp?.Frame == null) comp = null;
            if (comp?.DrawnInHands == true || pawn.Swimming || pawn.Crawling) return;
            if (pawn.GetPosture() == PawnPosture.Standing)
            {
                if (comp != null && !pawn.Drafted && pawn.Spawned) DrawSlung(pawn, comp, drawPos, facing);
            }
            else if (IsGun(weapon) && Resting(pawn)) DrawLaid(pawn, weapon, comp, drawPos, flags);
        }

        // ---------------------------------------------------------------- slung on the back

        /// <summary>The rifle's part layers are stacked upward this far from its draw position; under the body it starts below that.</summary>
        private const float UnderBody = -0.024f, StrapDrop = 0.003f;

        private static void DrawSlung(Pawn pawn, CompGraphModularWeapon comp, Vector3 drawPos, Rot4 facing)
        {
            GraphSlungPose pose = GraphSlungPose.For(comp, pawn, facing, BackSlung.SlungOn(pawn) != null);
            if (pose == null) return;
            Vector3 origin = drawPos + new Vector3(pose.offset.X, pose.overBody ? PawnRenderUtility.AltitudeForLayer(92f) : UnderBody, pose.offset.Y);
            // It rocks a little against the strap with each step.
            float sway = pawn.pather?.MovingNow == true ? 1.2f * MathF.Sin((Find.TickManager.TicksGame + pawn.thingIDNumber % 60) * 0.22f) : 0f;
            GraphWeaponWorldRenderer.DrawAtRest(comp, origin, pose.angle + sway, pose.flipped, pose.loopAngle);
            Material strap = Strap(comp.Frame.moddable);
            if (pose.back != null) DrawStrap(pose.back, drawPos, origin.Y - StrapDrop, strap);
            // Over the clothes, under the head.
            if (pose.body != null) DrawStrap(pose.body, drawPos, drawPos.Y + PawnRenderUtility.AltitudeForLayer(48f), strap);
        }

        private static void DrawStrap(Mesh mesh, Vector3 at, float altitude, Material material)
            => Graphics.DrawMesh(mesh, SpatialMath.CreateTransform(new Vector3(at.X, altitude, at.Z), Quaternion.Identity, Vector3.One).ToGame(), material, 0);

        private static readonly Material[] straps = new Material[2];

        /// <summary>Webbing for the modern modular rifles, leather for the older ones, with the dark edge weapons are drawn with.</summary>
        private static Material Strap(bool webbing)
        {
            ref Material material = ref straps[webbing ? 1 : 0];
            if (material != null) return material;
            const int Width = 16, Height = 16;
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    float edge = Math.Min(y, Height - 1 - y);
                    float shade = edge < 2.5f ? 0.12f : webbing ? (((x / 2 + y / 2) & 1) == 0 ? 1f : 0.86f) : edge < 4.5f ? 0.8f : 1f;
                    pixels[y * Width + x] = webbing
                        ? new Color32((byte)(84 * shade), (byte)(86 * shade), (byte)(66 * shade), 255)
                        : new Color32((byte)(118 * shade), (byte)(78 * shade), (byte)(46 * shade), 255);
                }
            Texture2D texture = GraphMuzzleFx.Upload(pixels, Width, Height, "HDG_SlingStrap");
            texture.wrapMode = TextureWrapMode.Repeat;
            return material = MaterialPool.MatFrom(new MaterialRequest(texture, ShaderDatabase.Cutout));
        }

        // ---------------------------------------------------------------- beside or in the arms of a sleeper

        private static void DrawLaid(Pawn pawn, ThingWithComps weapon, CompGraphModularWeapon comp, Vector3 drawPos, PawnRenderFlags flags)
        {
            float body = pawn.Drawer.renderer.BodyAngle(flags);
            float size = pawn.ageTracker?.CurLifeStage?.equipmentDrawDistanceFactor ?? 1f;
            bool hugs = Hugs(pawn);
            bool right = hugs ? (pawn.thingIDNumber & 1) == 0 : RightSideFree(pawn, body);
            float side = right ? 1f : -1f;
            // The muzzle points past the head. Held, the gun leans across the chest with the muzzle over the shoulder, clear of the face.
            Vector2 local = hugs ? new Vector2(0.07f * side, -0.23f) * size : new Vector2(0.36f * side, -0.04f);
            float lean = hugs ? 34f * side : (pawn.thingIDNumber / 2 % 9 - 4) * 1.2f;
            float angle = body + lean + (right ? -90f : 90f);
            Vector2 world = ModularTransform2D.RotateForWorldYaw(local, body);
            Vector3 origin = drawPos + new Vector3(world.X, hugs ? PawnRenderUtility.AltitudeForLayer(92f) : UnderBody, world.Y);
            if (comp != null)
            {
                GraphWeaponWorldRenderer.DrawAtRest(comp, origin, angle, !right);
                return;
            }
            Graphic graphic = weapon.Graphic;
            Material material = graphic is Graphic_StackCount stack ? stack.SubGraphicForStackCount(1, weapon.def).MatSingleFor(weapon) : graphic?.MatSingleFor(weapon);
            if (material == null) return;
            angle += right ? weapon.def.equippedAngleOffset : -weapon.def.equippedAngleOffset;
            Graphics.DrawMesh(right ? MeshPool.plane10 : MeshPool.plane10Flip,
                SpatialMath.CreateTransform(origin, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle * (MathF.PI / 180f)),
                    new Vector3(graphic.drawSize.x, 1f, graphic.drawSize.y)).ToGame(), material, 0);
        }

        /// <summary>Whether the gun goes on the sleeper's right (as seen on screen with the head up): away from a bedmate and from walls.</summary>
        private static bool RightSideFree(Pawn pawn, float body)
        {
            bool preferred = (pawn.thingIDNumber & 1) == 0;
            if (!pawn.Spawned) return preferred;
            Vector2 across = ModularTransform2D.RotateForWorldYaw(Vector2.UnitX, body);
            var step = new IntVec3((int)MathF.Round(across.X), 0, (int)MathF.Round(across.Y));
            Building_Bed bed = pawn.CurrentBed();
            int right = Room(pawn.Position + step), left = Room(pawn.Position - step);
            return right == left ? preferred : right > left;

            int Room(IntVec3 cell)
            {
                if (!cell.InBounds(pawn.Map)) return 0;
                if (bed != null && bed.OccupiedRect().Contains(cell)) return 0;
                return cell.Impassable(pawn.Map) ? 1 : 2;
            }
        }
    }

    /// <summary>
    /// The game calls one of these for each pawn it draws, after the weapon in hand or the thing carried would be drawn. The
    /// position it passes sits on the weapon's layer: under the body facing north, over it otherwise.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_PawnRenderUtility_GraphWeaponCarry
    {
        private static Vector3 BodyPosition(UnityEngine.Vector3 drawPos, Rot4 facing)
        {
            Vector3 position = drawPos.ToNative();
            position.Y -= PawnRenderUtility.AltitudeForLayer(facing == Rot4.North ? PawnRenderUtility.Layer_Carried_Behind : PawnRenderUtility.Layer_Carried);
            return position;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras))]
        public static void Extras(Pawn pawn, UnityEngine.Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
            => GraphWeaponCarry.Draw(pawn, BodyPosition(drawPos, facing), facing, flags);

        /// <summary>With something in the arms the game leaves the weapon out; the rifle stays on the back.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawCarriedThing))]
        public static void Carrying(Pawn pawn, UnityEngine.Vector3 drawLoc)
            => GraphWeaponCarry.Draw(pawn, BodyPosition(drawLoc, pawn.Rotation), pawn.Rotation, PawnRenderFlags.None);

        /// <summary>A pawn shown inside a pod is not on the map, and the game never reaches the calls above for it.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(PawnRenderTree), nameof(PawnRenderTree.Draw))]
        public static void InPod(PawnDrawParms parms)
        {
            if (parms.pawn == null || parms.pawn.Spawned || parms.pawn.equipment?.Primary == null) return;
            if (parms.pawn.ParentHolder == null) return;
            GraphWeaponCarry.Draw(parms.pawn, parms.matrix.Position().ToNative(), parms.facing, parms.flags);
        }
    }
}
