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

        /// <summary>
        /// A fired case: drawn at the chamber with the round's size and rotation, under the receiver while the bolt
        /// draws it back, above the rifle once the ejector swings it out of the port, and at ground level once it lands.
        /// </summary>
        private sealed class Casing : Effect
        {
            public Material material;
            /// <summary>Thin black outline in the rifle's style, drawn under the case once it is out of the receiver.</summary>
            public GraphCasingOutline.Silhouette outline;
            public GraphCasingFlight flight;
            public Vector2 size;
            public bool flipped;
            public float baseRotation;
            public GraphRect sourceRect;
            public float receiverAltitude, aboveGunAltitude;
            public override double Seconds => flight.RestAt + CasingRestSeconds;

            public override void Draw(double clock)
            {
                float t = (float)(clock - start);
                if (t < 0f) return;
                GraphCasingFlight.Sample sample = flight.At(t);
                float altitude = sample.inReceiver ? receiverAltitude : sample.landed ? CasingGroundAltitude : aboveGunAltitude;
                float yaw = sample.yaw + (flipped ? -baseRotation : baseRotation);
                Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * (MathF.PI / 180f));
                Mesh plane = flipped ? MeshPool.plane10Flip : MeshPool.plane10;
                Mesh mesh = sourceRect != null && material?.mainTexture != null
                    ? (GraphSlingPhysics.SubMesh(new GraphPartLayer { sourceRect = sourceRect }, material.mainTexture, flipped) ?? plane)
                    : plane;
                // In the receiver the case shows only through the port window; outside it carries the rifle-style outline.
                if (outline != null && !sample.inReceiver)
                {
                    Matrix4x4 under = SpatialMath.CreateTransform(GraphCasingFlight.World(sample.position, altitude - CasingOutlineDrop),
                        rotation, new Vector3(outline.sizeCells.X, 1f, outline.sizeCells.Y));
                    Graphics.DrawMesh(plane, under.ToGame(), outline.material, 0);
                }
                Matrix4x4 matrix = SpatialMath.CreateTransform(GraphCasingFlight.World(sample.position, altitude), rotation, new Vector3(size.X, 1f, size.Y));
                Graphics.DrawMesh(mesh, matrix.ToGame(), material, 0);
            }
        }

        /// <summary>Seconds a case lies on the ground after it stops.</summary>
        private const float CasingRestSeconds = 6f;
        /// <summary>The case's outline sits this far under the case: above the rifle in flight, above the floor on the ground.</summary>
        private const float CasingOutlineDrop = 0.0003f;
        /// <summary>Altitude between two part layers of a drawn rifle (as in <see cref="GraphWeaponWorldRenderer"/>).</summary>
        private const float GunLayerStep = 0.0006f;
        /// <summary>Draw order of the case in the receiver: over the bolt and barrel, under the receiver and charging handle.</summary>
        private const float ChamberLayer = 10.5f;
        private static readonly float FlashAltitude = AltitudeLayer.MoteOverhead.AltitudeFor();
        private static readonly float SmokeAltitude = AltitudeLayer.MoteOverhead.AltitudeFor() - 0.01f;
        private static readonly float CasingGroundAltitude = AltitudeLayer.Item.AltitudeFor();

        private readonly List<Effect> effects = new List<Effect>();
        private struct PendingCase { public int dueTick; public ThingDef mote; public Vector3 at; public float angle; }
        private readonly List<PendingCase> pendingCases = new List<PendingCase>();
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
            if (comp.ManualCycleActive)
            {
                // Low-pressure round (e.g. X12 XREP) fails to auto-cycle a semi-auto shotgun: play manual bolt-rack Cycle clip (which fires Eject).
                if (!GraphWeaponAnimPlayer.Play(comp, GraphAnimKind.Cycle, GraphStoppage.None, 0.9f) && !comp.Frame.ejectOnReloadOnly)
                    EjectCase(comp, pose);
            }
            else if (comp.Performance?.SelfLoading == true && !comp.Frame.ejectOnReloadOnly)
            {
                EjectCase(comp, pose);
            }
        }

        /// <summary>Throws a fired case (or an unfired live cartridge when <paramref name="liveRound"/> is true) out of the ejection port.</summary>
        public void EjectCase(CompGraphModularWeapon comp, GraphAimPose pose, bool liveRound = false)
        {
            GraphLoadRound live = liveRound ? comp.Frame?.LoadRound(comp.ProjectileOverride) : null;
            string casingPath = live != null && !live.texPath.NullOrEmpty() ? live.texPath : comp.CasingTexPath;
            Material casing = casingPath.NullOrEmpty() ? null : MaterialPool.MatFrom(casingPath, ShaderDatabase.Cutout);
            if (casing == null) return;
            Casing thrown = Eject(comp, casing, casingPath, pose, live);
            if (thrown != null) effects.Add(thrown);
        }

        /// <summary>Pops the empty en-bloc clip upward out of the receiver on the last round (M1 Garand).</summary>
        public void EjectClip(CompGraphModularWeapon comp, GraphAimPose pose)
        {
            string clipPath = comp.Frame?.emptyClipTexPath;
            if (clipPath.NullOrEmpty()) return;
            Material mat = MaterialPool.MatFrom(clipPath, ShaderDatabase.Cutout);
            if (mat == null) return;
            GraphWeaponAssembly assembly = comp.Assembly;
            Vector2? port = assembly.EjectionPort ?? assembly.ChamberRound;
            if (port == null) return;
            UnityEngine.Texture tex = mat.mainTexture;
            Vector2 pixels = comp.Frame.emptyClipSize?.Value ?? (tex == null ? new Vector2(75f, 135f) : new Vector2(tex.width, tex.height));
            Vector3 at = GraphWeaponWorldRenderer.CanvasToWorld(comp, port.Value, pose);
            Vector3 ahead = GraphWeaponWorldRenderer.CanvasToWorld(comp, port.Value + new Vector2(100f, 0f), pose);
            Vector2 bore = Vector2.Normalize(new Vector2(ahead.X - at.X, ahead.Z - at.Z));
            float maxLayer = 0f;
            foreach (GraphPartNode node in assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers)
                    maxLayer = Math.Max(maxLayer, layer.layer);
            var setup = new GraphCasingFlight.Setup
            {
                chamberCenter = new Vector2(at.X, at.Z),
                bore = bore,
                bodyAngle = pose.bodyAngle,
                caseLength = MathF.Max(pixels.X, pixels.Y) * GraphWeaponWorldRenderer.CellsPerPixel,
                fromPort = true,
                clipPop = true,
            };
            effects.Add(new Casing
            {
                material = mat,
                outline = GraphCasingOutline.For(clipPath, pixels, null),
                flight = new GraphCasingFlight(setup, random),
                size = pixels * GraphWeaponWorldRenderer.CellsPerPixel,
                flipped = pose.flipped,
                baseRotation = 0f,
                receiverAltitude = pose.origin.Y + ChamberLayer * GunLayerStep,
                aboveGunAltitude = pose.origin.Y + (maxLayer + 1f) * GunLayerStep,
                start = clock,
            });
        }

        /// <summary>
        /// The fired case of a shot. Its image is the case part of the chambered round's image (head at the left,
        /// same pixel size), so it starts exactly where the round was drawn at the upper's chamber point.
        /// </summary>
        private Casing Eject(CompGraphModularWeapon comp, Material material, string casingPath, GraphAimPose pose, GraphLoadRound liveOverride = null)
        {
            GraphWeaponAssembly assembly = comp.Assembly;
            Vector2? chamber = assembly.ChamberRound, port = assembly.EjectionPort;
            if (chamber == null && port == null) return null;
            UnityEngine.Texture texture = material.mainTexture;
            Vector2 pixels = liveOverride?.size?.Value ?? comp.Frame.casingSize?.Value ?? (texture == null ? new Vector2(111f, 24f) : new Vector2(texture.width, texture.height));
            GraphRect rect = liveOverride != null ? liveOverride.sourceRect : comp.Frame.casingSourceRect;
            float baseRot = liveOverride != null ? liveOverride.rotation : comp.Frame.casingRotation;
            // Manual actions fire Eject after the hand has already drawn the bolt back, and left-port/enclosed-bolt
            // guns (Pedersen) throw directly from their ejection port instead of running a delayed gas-bolt stroke.
            bool immediatePort = chamber == null || liveOverride != null || comp.Performance?.SelfLoading != true
                || comp.ManualCycleActive
                || comp.Frame.ejectOnReloadOnly
                || comp.Frame.ejectionStyle == GraphEjectionStyle.SideLeft;
            Vector2 center = !immediatePort ? chamber.Value + pixels * 0.5f : (port ?? chamber.Value);
            Vector3 at = GraphWeaponWorldRenderer.CanvasToWorld(comp, center, pose);
            Vector3 ahead = GraphWeaponWorldRenderer.CanvasToWorld(comp, center + new Vector2(100f, 0f), pose);
            Vector2 bore = Vector2.Normalize(new Vector2(ahead.X - at.X, ahead.Z - at.Z));
            Vector2? deflector = assembly.CaseDeflector;
            float maxLayer = 0f;
            foreach (GraphPartNode node in assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers)
                    maxLayer = Math.Max(maxLayer, layer.layer);
            var setup = new GraphCasingFlight.Setup
            {
                chamberCenter = new Vector2(at.X, at.Z),
                bore = bore,
                bodyAngle = pose.bodyAngle,
                caseLength = MathF.Max(pixels.X, pixels.Y) * GraphWeaponWorldRenderer.CellsPerPixel,
                carrierTravel = comp.Frame.carrierTravel * GraphWeaponWorldRenderer.CellsPerPixel,
                cycleSeconds = 60f / Math.Max(200f, comp.Performance.RoundsPerMinute),
                deflector = !immediatePort && deflector != null
                    ? (deflector.Value.X - chamber.Value.X) * GraphWeaponWorldRenderer.CellsPerPixel : (float?)null,
                fromPort = immediatePort,
                ejectionStyle = comp.Frame.ejectionStyle,
            };
            float chamberLayer = comp.Frame.chamberLayer;
            return new Casing
            {
                material = material,
                outline = GraphCasingOutline.For(casingPath, pixels, rect),
                flight = new GraphCasingFlight(setup, random),
                size = pixels * GraphWeaponWorldRenderer.CellsPerPixel,
                flipped = pose.flipped,
                baseRotation = baseRot,
                sourceRect = rect,
                receiverAltitude = pose.origin.Y + chamberLayer * GunLayerStep,
                aboveGunAltitude = pose.origin.Y + (maxLayer + 1f) * GunLayerStep,
                start = clock,
            };
        }

        /// <summary>Throws an empty case of an ordinary gun using AR-15-style GraphCasingFlight physics, now or after <paramref name="delayTicks"/>.</summary>
        public void ThrowCase(ThingDef mote, Vector3 at, float angle, int delayTicks)
        {
            if (delayTicks <= 0) SpawnFlightCase(mote, at, angle);
            else pendingCases.Add(new PendingCase { dueTick = Find.TickManager.TicksGame + delayTicks, mote = mote, at = at, angle = angle });
        }

        private void SpawnFlightCase(ThingDef mote, Vector3 at, float ejectAngle)
        {
            string texPath = mote?.graphicData?.texPath;
            Material material = texPath.NullOrEmpty() ? null : MaterialPool.MatFrom(texPath, ShaderDatabase.Cutout);
            if (material == null)
            {
                GunCasings.Throw(map, mote, at, ejectAngle);
                return;
            }
            // ejectAngle is aimAngle + 90 (to the shooter's right); recover aimAngle so bore points toward the target.
            float aimDeg = ejectAngle - 90f;
            float rad = aimDeg * (MathF.PI / 180f);
            Vector2 bore = new Vector2(MathF.Sin(rad), MathF.Cos(rad));
            float bodyAngle = aimDeg - 90f;
            Vector2 drawSize = mote.graphicData.drawSize.x > 0f
                ? new Vector2(mote.graphicData.drawSize.x, mote.graphicData.drawSize.y)
                : new Vector2(0.14f, 0.14f);
            var setup = new GraphCasingFlight.Setup
            {
                chamberCenter = new Vector2(at.X, at.Z),
                bore = bore,
                bodyAngle = bodyAngle,
                caseLength = MathF.Max(drawSize.X, drawSize.Y) * 0.5f,
                fromPort = true,
            };
            effects.Add(new Casing
            {
                material = material,
                outline = null,
                flight = new GraphCasingFlight(setup, random),
                size = drawSize,
                flipped = false,
                baseRotation = 90f,
                receiverAltitude = at.Y,
                aboveGunAltitude = AltitudeLayer.MoteOverhead.AltitudeFor() - 0.02f,
                start = clock,
            });
            GunCasings.CountThrown();
        }

        /// <summary>
        /// Drops a spent 40x46mm grenade case out of an open launcher breech (M203, M79) with the same
        /// gravity, bounce, skid and ground-rest physics as AR-15 rifle casings.
        /// </summary>
        public void DropGrenadeCase(Vector3 at, float bodyAngle, bool flipped,
            string texPath = "Weapons/ColdWar/Projectiles/40mmLow/HD_40MMLow_cartridge")
        {
            if (texPath.NullOrEmpty()) return;
            Material material = MaterialPool.MatFrom(texPath, ShaderDatabase.Cutout);
            if (material == null) return;
            float rad = bodyAngle * (MathF.PI / 180f);
            Vector2 bore = new Vector2(MathF.Cos(rad), -MathF.Sin(rad));
            if (flipped) bore = -bore;
            var setup = new GraphCasingFlight.Setup
            {
                chamberCenter = new Vector2(at.X, at.Z),
                bore = bore,
                bodyAngle = bodyAngle + Rand.Range(-25f, 25f),
                caseLength = 0.14f,
                fromPort = true,
                drop = true,
            };
            effects.Add(new Casing
            {
                material = material,
                outline = null,
                flight = new GraphCasingFlight(setup, random),
                size = new Vector2(0.22f, 0.22f),
                flipped = flipped,
                receiverAltitude = at.Y,
                aboveGunAltitude = AltitudeLayer.MoteOverhead.AltitudeFor() - 0.02f,
                start = clock,
            });
            GunCasings.CountThrown();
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
            for (int i = pendingCases.Count - 1; i >= 0; i--)
            {
                PendingCase pending = pendingCases[i];
                if (Find.TickManager.TicksGame < pending.dueTick) continue;
                pendingCases.RemoveAt(i);
                SpawnFlightCase(pending.mote, pending.at, pending.angle);
            }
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
            if (comp?.Frame != null)
            {
                // The launcher's grenade is its own shot: no rifle report, casing or bolt cycle.
                if (verb is Verb_ShootModularUnderbarrel) comp.NotifyLauncherShot(verb);
                else comp.NotifyShot(verb);
                return;
            }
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
