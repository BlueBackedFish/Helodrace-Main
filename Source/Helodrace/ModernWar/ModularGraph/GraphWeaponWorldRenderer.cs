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
    /// <summary>
    /// Draws graph-assembled rifles on the map from their part layers over one outline
    /// silhouette generated in game (<see cref="GraphWeaponOutline"/>), so only the assembled
    /// rifle's outer edge is outlined and moving parts still animate.
    /// </summary>
    public static class GraphWeaponWorldRenderer
    {
        /// <summary>Side-view round image of the frame's ammunition that fires <paramref name="projectile"/>.</summary>
        private static string RoundTexPathOf(CompGraphModularWeapon comp, ThingDef projectile)
        {
            if (projectile == null) return null;
            foreach (GraphAmmoOption option in comp.Frame.ammunition)
                if (GraphAmmo.ProjectileOf(option.ammo) == projectile) return option.roundTexPath;
            return null;
        }

        /// <summary>World cells per source canvas pixel (item images are 0.4 of the canvas on a 1024 px cell).</summary>
        public const float CellsPerPixel = 0.4f / 1024f;
        private const float LayerAltitudeStep = 0.0006f;
        private const float OutlineAltitude = -0.002f;

        private static readonly Dictionary<string, Material> bodyMaterials = new Dictionary<string, Material>();
        private static readonly Dictionary<GraphWeaponFrameDef, Vector2> referenceCenters = new Dictionary<GraphWeaponFrameDef, Vector2>();

        internal struct Placed
        {
            public GraphPartLayer layer;
            public Vector2 center;
            public Vector2 size;
            public float angle;
            /// <summary>Slot of the part the layer belongs to (null for rounds, hands and the launcher grenade).</summary>
            public string slot;
        }

        private static readonly List<Placed> placed = new List<Placed>();
        private static readonly List<GraphPartLayer> stackLayers = new List<GraphPartLayer>();

        /// <summary>
        /// The rifle is drawn around the middle of its factory assembly, so a longer barrel
        /// extends the rifle forward instead of shifting the grip.
        /// </summary>
        public static Vector2 ReferenceCenter(GraphWeaponFrameDef frame)
        {
            Vector2 center;
            if (referenceCenters.TryGetValue(frame, out center)) return center;
            GraphWeaponAssembly assembly = GraphWeaponAssembly.Solve(frame.defaultParts);
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (GraphPartNode node in assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers)
                {
                    min = Vector2.Min(min, layer.offset.Value + node.shift);
                    max = Vector2.Max(max, layer.offset.Value + node.shift + layer.size.Value);
                }
            center = assembly.nodes.Count == 0 ? Vector2.Zero : (min + max) * 0.5f;
            referenceCenters[frame] = center;
            return center;
        }

        /// <summary>The part layers alone at rest (no rounds, launcher grenade or launcher travel), as <see cref="GraphWeaponImage"/> composes them.</summary>
        internal static List<Placed> PlaceParts(CompGraphModularWeapon comp) => Place(comp, GraphWeaponPose.Rest, null, true);

        /// <summary>Layer centres and rotations on the source canvas, sorted by draw order.</summary>
        private static List<Placed> Place(CompGraphModularWeapon comp, GraphWeaponPose pose, GraphAnimSample sample = null, bool partsOnly = false,
            Func<GraphPartLayer, float> slingAngle = null)
        {
            placed.Clear();
            CompModularUnderbarrelLauncher launcher = partsOnly ? null : comp.Launcher;
            GraphPartNode launcherNode = null;
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.launcher != null && node.def.launcherTravel > 0f)
                {
                    launcherNode = node;
                    break;
                }

            float barrelTravel = pose.launcherTravel;
            bool clipDrivesRound = sample != null && sample.hasLauncherRound;
            ThingDef roundAmmo = null;
            bool roundVisible = false;
            if (launcherNode != null && launcherNode.def.launcherRound != null)
            {
                if (clipDrivesRound)
                {
                    roundVisible = !sample.launcherRound.hidden;
                    roundAmmo = launcher?.ReloadAmmoDef ?? launcher?.SelectedAmmoDef
                        ?? (launcherNode.def.launcherRounds.Count > 0 ? launcherNode.def.launcherRounds[0].ammo : null);
                }
                else if (launcher != null && launcher.Loaded)
                {
                    roundVisible = true;
                    roundAmmo = launcher.SelectedAmmoDef;
                }
            }

            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (node.def.hideOnWeapon) continue;
                // An empty en-bloc clip rifle (M1 Garand) has already popped its clip out while locked open.
                if (node.def.slot == "magazine" && comp.Frame.ejectsClipOnEmpty && comp.BoltHold.HeldOpen && sample == null) continue;
                // A bolt turned open past LiftedFrom: its traced open image stands in for the closed bolt and handle.
                List<GraphPartLayer> lifted = node.def.liftedLayers.Count > 0 && pose.boltLift >= GraphWeaponPartDef.LiftedFrom
                    ? node.def.liftedLayers : null;
                int closedCount = node.def.layers.Count;
                int layerCount = closedCount + (lifted?.Count ?? 0);
                for (int layerIndex = 0; layerIndex < layerCount; layerIndex++)
                {
                    GraphPartLayer layer = layerIndex < closedCount ? node.def.layers[layerIndex] : lifted[layerIndex - closedCount];
                    if (lifted != null && layerIndex < closedCount
                        && (layer.motion == GraphPartMotion.BoltCarrier || layer.motion == GraphPartMotion.BoltHandle)) continue;
                    Vector2 center = layer.offset.Value + layer.size.Value * 0.5f + node.shift;
                    Vector2 size = layer.size.Value;
                    float angle = layer.rotation;
                    // Where the layer turns: its pivot, carried back with the carrier for a bolt handle.
                    Vector2 pivotShift = node.shift;
                    switch (layer.motion)
                    {
                        case GraphPartMotion.BoltCarrier:
                            center.X -= pose.carrierTravel * comp.Frame.carrierTravel;
                            break;
                        case GraphPartMotion.BoltHandle:
                            center.X -= pose.carrierTravel * comp.Frame.carrierTravel;
                            pivotShift.X -= pose.carrierTravel * comp.Frame.carrierTravel;
                            angle = pose.boltLift * layer.swing;
                            break;
                        case GraphPartMotion.Lever:
                            angle = pose.leverThrow * layer.swing;
                            break;
                        case GraphPartMotion.Trigger:
                            if (layer.travel != 0f) center.X -= GraphWeaponAnimator.TriggerPullRatio(pose.triggerAngle) * layer.travel;
                            else angle = pose.triggerAngle;
                            break;
                        case GraphPartMotion.Hammer:
                            angle = GraphWeaponAnimator.HammerDrawAngle(pose.hammerAngle, layer.swing);
                            break;
                        case GraphPartMotion.GripSafety:
                            angle = pose.gripSafety * layer.swing;
                            break;
                        case GraphPartMotion.FoldingSight:
                            angle = pose.sightRaise * layer.swing;
                            break;
                        case GraphPartMotion.BipodLeg:
                            angle = pose.bipodDown * layer.swing;
                            break;
                        case GraphPartMotion.TiltingBarrel:
                        {
                            float tiltT = Mathf.Clamp01(pose.carrierTravel / 0.25f);
                            tiltT = tiltT * tiltT * (3f - 2f * tiltT);
                            float dx = tiltT * layer.travel;
                            center.X -= dx;
                            pivotShift.X -= dx;
                            angle = tiltT * layer.swing;
                            break;
                        }
                        case GraphPartMotion.Spring:
                            float squeeze = Mathf.Min(size.X - 1f, pose.carrierTravel * comp.Frame.carrierTravel);
                            size.X -= squeeze;
                            center.X -= squeeze * 0.5f;
                            break;
                        case GraphPartMotion.LauncherBarrel:
                            if (node == launcherNode) center.X += barrelTravel * node.def.launcherTravel;
                            break;
                        case GraphPartMotion.ChargingHandle:
                            center.X -= pose.handleTravel * comp.Frame.carrierTravel;
                            break;
                        case GraphPartMotion.SlingSwivel:
                            if (slingAngle != null) angle += slingAngle(layer);
                            break;
                    }
                    if (angle != 0f && layer.pivot != null)
                        center = RotateScreenClockwise(center, layer.pivot.Value + pivotShift, angle);
                    if (layer.motion == GraphPartMotion.FoldingSight && pose.leverThrow != 0f)
                        foreach (GraphPartLayer carrier in node.def.layers)
                        {
                            if (carrier.motion != GraphPartMotion.Lever) continue;
                            float swung = pose.leverThrow * carrier.swing;
                            center = RotateScreenClockwise(center, carrier.pivot.Value + node.shift, swung);
                            angle += swung;
                            break;
                        }
                    if (sample != null && !GraphWeaponAnimPose.Apply(sample, comp, node, ref center, ref angle)) continue;
                    GraphPartLayer drawnLayer = layer;
                    // On an en-bloc clip rifle (M1 Garand), show the exact remaining 1..7 rounds in the clip while firing or recovering a partial clip.
                    if (node.def.slot == "magazine" && comp.Frame.ejectsClipOnEmpty && layer.texPath.EndsWith("_ClipRounds")
                        && (sample == null || !sample.magazineFull))
                    {
                        CompPersonalMagazine pm = comp.parent.TryGetComp<CompPersonalMagazine>();
                        int rem = pm != null && pm.Reloading ? pm.ReloadStartRounds : (comp.LoadedRounds ?? 8);
                        if (rem >= 1 && rem <= 7)
                        {
                            drawnLayer = new GraphPartLayer
                            {
                                texPath = layer.texPath + "_" + rem,
                                offset = layer.offset,
                                size = layer.size,
                                layer = layer.layer,
                                motion = layer.motion,
                                pivot = layer.pivot,
                                swing = layer.swing,
                                rotation = layer.rotation,
                                shade = layer.shade,
                                sourceRect = layer.sourceRect,
                            };
                        }
                    }
                    placed.Add(new Placed { layer = drawnLayer, center = center, size = size, angle = angle, slot = node.def.slot });
                }
            }

            // A clip's spare copy of a part (the fresh magazine while the old one is still in the hand).
            if (sample != null && sample.spares.Count > 0)
                foreach (GraphPartNode node in comp.Assembly.Supported)
                {
                    if (!sample.spares.ContainsKey(node.def.slot)) continue;
                    foreach (GraphPartLayer layer in node.def.layers)
                    {
                        Vector2 center = layer.offset.Value + layer.size.Value * 0.5f + node.shift;
                        float angle = layer.rotation;
                        if (!GraphWeaponAnimPose.ApplySpare(sample, comp, node, ref center, ref angle)) break;
                        placed.Add(new Placed { layer = layer, center = center, size = layer.size.Value, angle = angle, slot = node.def.slot });
                    }
                    if (node.def.StackFor(comp.IsBigBore) == null) continue;
                    stackLayers.Clear();
                    GraphMagazineStackUtility.AddLayers(node.def, comp.Frame.AmmoOption(comp.MagazineAmmoShown)?.roundTexPath, node.def.CapacityFor(comp.IsBigBore), 1, stackLayers, comp.IsBigBore);
                    foreach (GraphPartLayer layer in stackLayers)
                    {
                        Vector2 center = layer.offset.Value + layer.size.Value * 0.5f + node.shift;
                        float angle = layer.rotation;
                        if (!GraphWeaponAnimPose.ApplySpare(sample, comp, node, ref center, ref angle)) break;
                        placed.Add(new Placed { layer = layer, center = center, size = layer.size.Value, angle = angle });
                    }
                }

            // Rounds left in the magazine, behind its body (they show through the PMAG's window).
            string roundTexPath = comp.Frame.AmmoOption(comp.MagazineAmmoShown)?.roundTexPath;
            // A mixed magazine shows each round of its order, the next one at the feed lips.
            CompPersonalMagazine mixed = comp.parent.TryGetComp<CompPersonalMagazine>();
            Func<int, string> mixedTexPath = mixed?.MixedProjectile == null ? null
                : position => RoundTexPathOf(comp, mixed.MagazineProjectileAt(position - 1)) ?? roundTexPath;
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (partsOnly || node.def.StackFor(comp.IsBigBore) == null) continue;
                stackLayers.Clear();
                // A reload animation shows the old magazine with the rounds it leaves with, and the fresh one full once it is in.
                int capacity = node.def.CapacityFor(comp.IsBigBore);
                int shown = sample != null && sample.magazineFull ? capacity
                    : sample != null && mixed?.RemovedMagazineRounds is int removed ? Math.Min(capacity, removed)
                    : comp.MagazineRoundsShown(node.def);
                if (mixedTexPath != null)
                    GraphMagazineStackUtility.AddLayers(node.def, mixedTexPath, shown, 1, stackLayers, comp.IsBigBore);
                else
                    GraphMagazineStackUtility.AddLayers(node.def, roundTexPath, shown, 1, stackLayers, comp.IsBigBore);
                foreach (GraphPartLayer layer in stackLayers)
                {
                    Vector2 center = layer.offset.Value + layer.size.Value * 0.5f + node.shift;
                    float angle = layer.rotation;
                    if (sample != null && !GraphWeaponAnimPose.Apply(sample, comp, node, ref center, ref angle)) continue;
                    placed.Add(new Placed { layer = layer, center = center, size = layer.size.Value, angle = angle });
                }
            }

            if (roundAmmo != null && roundVisible && launcherNode.def.launcherRound != null)
            {
                GraphLauncherRound round = null;
                foreach (GraphLauncherRound option in launcherNode.def.launcherRounds)
                    if (option.ammo == roundAmmo) { round = option; break; }
                round ??= launcherNode.def.launcherRounds.Count > 0 ? launcherNode.def.launcherRounds[0] : null;
                Vector2 restCenter = round == null ? Vector2.Zero : launcherNode.def.launcherRound.Value + round.size.Value * 0.5f + launcherNode.shift;
                Vector2 roundCenter = restCenter;
                float roundAngle = 0f;
                bool shown = round != null && (clipDrivesRound
                    ? GraphWeaponAnimPose.ApplyLauncherRound(sample, comp, restCenter, ref roundCenter, ref roundAngle)
                    : (sample == null || GraphWeaponAnimPose.Apply(sample, comp, launcherNode, ref roundCenter, ref roundAngle)));
                if (shown)
                {
                    Vector2 size = round.size.Value;
                    placed.Add(new Placed
                    {
                        layer = new GraphPartLayer
                        {
                            texPath = round.texPath,
                            offset = launcherNode.def.launcherRound,
                            size = round.size,
                            layer = launcherNode.def.launcherRoundLayer,
                        },
                        center = roundCenter,
                        size = size,
                        angle = roundAngle,
                    });
                }
            }
            // A loose round (or PMAG-style dynamic stripper-clip stack) in the hand while loading.
            // While an action is worked it is the round fed from the magazine: none after the last shot.
            bool nothingToFeed = sample?.def?.kind == GraphAnimKind.Cycle && comp.LoadedRounds == 0;
            if (sample != null && sample.round.visible && !partsOnly && !nothingToFeed)
            {
                GraphStripperClip clip = comp.Frame.stripperClip;
                if (clip != null && !clip.clipTexPath.NullOrEmpty() && clip.clipSize != null)
                {
                    // 1. Stationary steel stripper clip bar (stays fixed in bridge while cartridges slide down).
                    Vector2 clipLocal = RotateScreenClockwise(new Vector2(clip.clipRearOffset, 0f), Vector2.Zero, sample.round.rot);
                    Vector2 clipCenter = sample.round.position + clipLocal;
                    float clipAngle = sample.round.rot + clip.clipRotation;
                    GraphWeaponAnimPose.ApplyWeapon(sample, comp, ref clipCenter, ref clipAngle);
                    placed.Add(new Placed
                    {
                        layer = new GraphPartLayer
                        {
                            texPath = clip.clipTexPath,
                            size = clip.clipSize,
                            sourceRect = clip.clipSourceRect,
                            layer = clip.clipLayer,
                        },
                        center = clipCenter,
                        size = clip.clipSize.Value,
                        angle = clipAngle,
                    });

                    // 2. Individual stacked cartridges sliding downward out of the clip; remaining rounds stay at the BOTTOM of the clip.
                    int maxPush = mixed != null && mixed.Reloading ? mixed.ReloadMissingAtStart : clip.capacity;
                    float pushRounds = (sample.clipPush ?? 0f) * maxPush;
                    float topTilt = sample.topRoundTilt ?? 0f;
                    ThingDef fallbackProj = mixed?.MixedProjectile ?? comp.ProjectileOverride
                        ?? (comp.parent.def.Verbs.Count > 0 ? comp.parent.def.Verbs[0].defaultProjectile : null);
                    for (int i = 0; i < clip.capacity; i++)
                    {
                        float slotIndex = i + pushRounds;
                        if (slotIndex >= clip.capacity - 0.15f) continue; // Already pushed down into the magazine.
                        ThingDef proj = mixed?.ProjectileAt(i) ?? fallbackProj;
                        GraphLoadRound round = comp.Frame.LoadRound(proj, 0);
                        if (round == null || round.size == null) continue;
                        float dy = (slotIndex - (clip.capacity - 1) * 0.5f) * clip.pitch;
                        Vector2 localPos = new Vector2(0f, dy);
                        float localRot = 0f;
                        // Topmost round (i == 0) tilts its nose slightly upward around its rear rim before pushing.
                        if (i == 0 && MathF.Abs(topTilt) > 0.01f)
                        {
                            Vector2 rimPivot = new Vector2(clip.clipRearOffset, dy);
                            localPos = RotateScreenClockwise(localPos, rimPivot, topTilt);
                            localRot = topTilt;
                        }
                        Vector2 rCenter = sample.round.position + RotateScreenClockwise(localPos, Vector2.Zero, sample.round.rot);
                        float rAngle = sample.round.rot + localRot + round.rotation;
                        GraphWeaponAnimPose.ApplyWeapon(sample, comp, ref rCenter, ref rAngle);
                        placed.Add(new Placed
                        {
                            layer = new GraphPartLayer
                            {
                                texPath = round.texPath,
                                size = round.size,
                                sourceRect = round.sourceRect,
                                layer = clip.roundLayer,
                            },
                            center = rCenter,
                            size = round.size.Value,
                            angle = rAngle,
                        });
                    }
                }
                else
                {
                    ThingDef next = mixed?.HandProjectile ?? comp.ProjectileOverride
                        ?? comp.parent.TryGetComp<CompM79Launcher>()?.SelectedProjectileDef
                        ?? (comp.parent.def.Verbs.Count > 0 ? comp.parent.def.Verbs[0].defaultProjectile : null);
                    int clipCount = 0;
                    if (sample.roundEmpty) clipCount = -1;
                    else if (mixed != null && mixed.Reloading && sample.roundRemaining)
                        clipCount = mixed.ReloadStartRounds;
                    else if (mixed != null && mixed.HasSpeedloader)
                        clipCount = 6;
                    GraphLoadRound round = comp.Frame.LoadRound(next, clipCount);
                    if (round != null && round.size != null)
                    {
                        Vector2 center = sample.round.position;
                        float angle = sample.round.rot + round.rotation;
                        GraphWeaponAnimPose.ApplyWeapon(sample, comp, ref center, ref angle);
                        placed.Add(new Placed
                        {
                            layer = new GraphPartLayer
                            {
                                texPath = round.texPath,
                                size = round.size,
                                sourceRect = round.sourceRect,
                                layer = sample.def?.roundLayer ?? comp.Frame.loadRoundLayer,
                            },
                            center = center,
                            size = round.size.Value,
                            angle = angle,
                        });
                    }
                }
            }
            if (sample != null) GraphWeaponAnimPose.AddHands(sample, comp, AddHand);
            placed.Sort((a, b) => a.layer.layer.CompareTo(b.layer.layer));
            return placed;
        }

        private static void AddHand(GraphPartLayer hand, Vector2 center, float angle)
            => placed.Add(new Placed { layer = hand, center = center, size = hand.size.Value, angle = angle });

        /// <summary>Rotates a canvas point (y down) clockwise as seen on screen.</summary>
        private static Vector2 RotateScreenClockwise(Vector2 point, Vector2 pivot, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
            Vector2 d = point - pivot;
            return pivot + new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
        }

        /// <summary>Canvas point to the rifle's local plane (x forward, y up), in cells.</summary>
        private static Vector2 Local(Vector2 canvas, Vector2 reference, bool flipped)
        {
            Vector2 local = new Vector2(canvas.X - reference.X, reference.Y - canvas.Y) * CellsPerPixel;
            if (flipped) local.X = -local.X;
            return local;
        }

        private static Material Body(GraphPartLayer layer)
        {
            Material material;
            string key = layer.shade >= 0.999f ? layer.texPath : layer.texPath + "|" + layer.shade.ToString("0.###");
            if (!bodyMaterials.TryGetValue(key, out material))
            {
                // A darker copy for the far column of a magazine's rounds.
                material = layer.shade >= 0.999f ? MaterialPool.MatFrom(layer.texPath, ShaderDatabase.Cutout)
                    : MaterialPool.MatFrom(layer.texPath, ShaderDatabase.Cutout, new Waylith.Math.Color(layer.shade, layer.shade, layer.shade, 1f).ToGame());
                bodyMaterials[key] = material;
            }
            return material;
        }

        // ---------------------------------------------------------------- map mesh (ground)

        /// <summary>
        /// Prints a rifle lying on the ground into the map section mesh as its composed picture (<see cref="GraphWeaponImage"/>,
        /// the same one its icon shows), sized, stacked and turned like other items, with rime and water over its parts.
        /// Returns false when the picture cannot be composed, so the item texture is printed instead.
        /// </summary>
        public static bool Print(CompGraphModularWeapon comp, SectionLayer sectionLayer, Thing thing, float extraRotation)
        {
            GraphWeaponImage.Image image = GraphWeaponImage.For(comp);
            if (image == null) return false;
            Vector3 origin = thing.TrueCenter().ToNative();
            // Like Graphic.Print: items sharing a cell are drawn at 0.8 size.
            float stackScale = thing.MultipleItemsPerCellDrawn() ? 0.8f : 1f;
            Printer_Plane.PrintPlane(sectionLayer, origin.ToGame(), new Vector2(image.sizeCells * stackScale).ToGame(), image.material, extraRotation, false);
            GraphThermalState thermal = comp.Thermal;
            bool complete = true;
            if (thermal.SurfaceSignature != 0)
            {
                Vector2 reference = ReferenceCenter(comp.Frame);
                foreach (Placed item in PlaceParts(comp))
                {
                    Material wet = WetOf(thermal, item.slot, item.layer);
                    if (wet == null && item.slot != null && thermal.WetLevel(GraphWeaponThermal.ZoneOf(item.slot) == 0) > 0) complete = false;
                    PrintFilm(wet, item, WetAltitude);
                    PrintFilm(RimeOf(thermal, item.slot, item.layer), item, RimeAltitude);
                }

                void PrintFilm(Material film, Placed item, float altitude)
                {
                    if (film == null) return;
                    Vector2 world = ModularTransform2D.RotateForWorldYaw(Local(item.center, reference, false) * stackScale, extraRotation);
                    Vector3 center = origin + new Vector3(world.X, altitude + item.layer.layer * LayerAltitudeStep, world.Y);
                    Printer_Plane.PrintPlane(sectionLayer, center.ToGame(), (item.size * CellsPerPixel * stackScale).ToGame(), film,
                        extraRotation + item.angle, false);
                }
            }
            comp.MarkSurfacePrinted(complete);
            return true;
        }

        private const float WetAltitude = 0.0001f, RimeAltitude = 0.0002f, TipAltitude = 0.0003f;

        /// <summary>Water on a part of the rifle (rounds, hands and the launcher grenade have no slot and stay dry).</summary>
        private static Material WetOf(GraphThermalState thermal, string slot, GraphPartLayer layer)
            => slot == null ? null : GraphWeaponThermal.Wet(layer, thermal.WetLevel(GraphWeaponThermal.ZoneOf(slot) == 0));

        private static Material RimeOf(GraphThermalState thermal, string slot, GraphPartLayer layer)
        {
            int zone = GraphWeaponThermal.ZoneOf(slot);
            return zone < 0 ? null : GraphWeaponThermal.Rime(layer, thermal.FrostLevel(zone));
        }

        // ---------------------------------------------------------------- realtime (equipped)

        /// <summary>The vanilla aiming transform: body angle and west mirroring for an aim angle.</summary>
        public static GraphAimPose AimPose(Thing equipment, Vector3 drawLoc, float aimAngle)
        {
            float angle = aimAngle - 90f;
            bool flipped = false;
            if (aimAngle > 200f && aimAngle < 340f)
            {
                angle -= 180f;
                angle -= equipment.def.equippedAngleOffset;
                flipped = true;
            }
            else angle += equipment.def.equippedAngleOffset;
            return new GraphAimPose { origin = drawLoc, bodyAngle = angle, flipped = flipped, frame = Waylith.Time.FrameCount };
        }

        /// <summary>Draws an equipped rifle following the vanilla aiming pose and recoil.</summary>
        public static void DrawAiming(CompGraphModularWeapon comp, Thing equipment, Vector3 drawLoc, float aimAngle)
        {
            GraphAimPose pose = AimPose(equipment, drawLoc, aimAngle);
            Vector3 recoilOffset;
            float recoilAngle;
            ModularWeaponRecoilUtility.Resolve(equipment, aimAngle, out recoilOffset, out recoilAngle);
            bool recoilActive = recoilOffset.LengthSquared() > 0.000001f || Mathf.Abs(recoilAngle) > 0.001f;
            pose.origin += recoilOffset;
            pose.bodyAngle += pose.flipped ? -recoilAngle : recoilAngle;
            pose.bodyAngle %= 360f;
            comp.RecordAim(pose);
            ModularWeaponAimingPoseUtility.Record(equipment, pose.origin, aimAngle, pose.bodyAngle, pose.flipped, recoilActive);
            GraphAnimSample sample = GraphWeaponAnimPlayer.Sample(comp, equipment);
            comp.RecordAnimSample(sample);
            GraphWeaponPose parts = comp.CurrentPose();
            parts.sightRaise = comp.SightRaise();
            parts.bipodDown = comp.BipodDown();
            if (sample != null) GraphWeaponAnimPose.Override(sample, ref parts);
            Draw(comp, pose.origin, pose.bodyAngle, pose.flipped, pose.flipped ? MeshPool.plane10Flip : MeshPool.plane10, parts, sample);
        }

        /// <summary>A point on the source canvas, in world space for a drawn pose (map ground altitude).</summary>
        /// <summary>A point on the source canvas in the rifle's own plane (x toward the muzzle, y up), cells from its draw centre.</summary>
        public static Vector2 CanvasToLocal(CompGraphModularWeapon comp, Vector2 canvas) => Local(canvas, ReferenceCenter(comp.Frame), false);

        /// <summary>Height above the rifle's draw position of its topmost part (the parts are stacked by layer).</summary>
        public static float TopAltitude(CompGraphModularWeapon comp)
        {
            float top = 0f;
            foreach (GraphPartNode node in comp.Assembly.Supported)
                foreach (GraphPartLayer layer in node.def.layers)
                    top = Math.Max(top, layer.layer * LayerAltitudeStep);
            return top + TipAltitude;
        }

        public static Vector3 CanvasToWorld(CompGraphModularWeapon comp, Vector2 canvas, GraphAimPose pose)
        {
            Vector2 world = ModularTransform2D.RotateForWorldYaw(Local(canvas, ReferenceCenter(comp.Frame), pose.flipped), pose.bodyAngle);
            return pose.origin + new Vector3(world.X, 0f, world.Y);
        }

        /// <summary>
        /// Draws a rifle that is put by (slung or laid down) at rest: from its parts, or as its composed picture when zoomed far out.
        /// </summary>
        /// <param name="slingAngle">Turns of the sling loops, for loops a strap pulls on; null lets them hang.</param>
        public static void DrawAtRest(CompGraphModularWeapon comp, Vector3 origin, float bodyAngle, bool flipped, Func<GraphPartLayer, float> slingAngle = null)
        {
            Mesh mesh = flipped ? MeshPool.plane10Flip : MeshPool.plane10;
            GraphWeaponImage.Image image = Find.CameraDriver.ZoomRootSize > FarZoom ? GraphWeaponImage.For(comp) : null;
            if (image != null) DrawPlane(mesh, image.material, origin, Vector2.Zero, 0f, new Vector2(image.sizeCells), bodyAngle, bodyAngle);
            else Draw(comp, origin, bodyAngle, flipped, mesh, comp.CurrentPose(), null, slingAngle);
        }

        /// <param name="slingAngle">Turns of the sling loops; null swings them as <see cref="GraphSlingPhysics"/> does.</param>
        public static void Draw(CompGraphModularWeapon comp, Vector3 origin, float bodyAngle, bool flipped, Mesh mesh, GraphWeaponPose pose,
            GraphAnimSample sample = null, Func<GraphPartLayer, float> slingAngle = null)
        {
            Vector2 reference = ReferenceCenter(comp.Frame);
            // The outline is the assembled silhouette and follows the whole rifle; while a clip moves parts out of place,
            // the parts it leaves alone and each part it moves are outlined separately (GraphWeaponOutline.ForClip).
            if (sample?.def != null && sample.MovesParts)
            {
                GraphWeaponOutline.ClipOutline split = GraphWeaponOutline.ForClip(comp.Assembly, sample.def);
                if (split.still != null)
                {
                    Vector2 center = split.still.center;
                    float angle = 0f;
                    GraphWeaponAnimPose.ApplyWeapon(sample, comp, ref center, ref angle);
                    DrawOutline(mesh, split.still, origin, center, angle, reference, flipped, bodyAngle);
                }
                foreach (GraphWeaponOutline.ClipPart part in split.parts)
                {
                    Vector2 center = part.silhouette.center;
                    float angle = 0f;
                    if (part.kind == GraphWeaponOutline.ClipPartKind.Handle) center.X -= pose.handleTravel * comp.Frame.carrierTravel;
                    else if (part.kind == GraphWeaponOutline.ClipPartKind.Lever && part.pivot != null)
                    {
                        angle = pose.leverThrow * part.swing;
                        center = RotateScreenClockwise(center, part.pivot.Value + part.node.shift, angle);
                    }
                    else if (part.kind == GraphWeaponOutline.ClipPartKind.LauncherBarrel) center.X += pose.launcherTravel * part.node.def.launcherTravel;
                    bool shown = part.kind == GraphWeaponOutline.ClipPartKind.Spare
                        ? GraphWeaponAnimPose.ApplySpare(sample, comp, part.node, ref center, ref angle)
                        : GraphWeaponAnimPose.Apply(sample, comp, part.node, ref center, ref angle);
                    if (shown) DrawOutline(mesh, part.silhouette, origin, center, angle, reference, flipped, bodyAngle);
                }
            }
            else
            {
                GraphWeaponOutline.Silhouette outline = GraphWeaponOutline.For(comp.Assembly);
                if (outline != null)
                {
                    Vector2 center = outline.center;
                    float angle = 0f;
                    if (sample != null) GraphWeaponAnimPose.ApplyWeapon(sample, comp, ref center, ref angle);
                    DrawOutline(mesh, outline, origin, center, angle, reference, flipped, bodyAngle);
                }
            }
            GraphThermalState thermal = comp.Thermal;
            if (!thermal.Visible) thermal = null;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            float animRot = sample?.weapon.rot ?? 0f;
            Vector2 animOff = sample?.weapon.offset ?? Vector2.Zero;
            foreach (Placed item in Place(comp, pose, sample, false, slingAngle ?? (layer => GraphSlingPhysics.SampleWorld(comp, layer, origin, bodyAngle, flipped, animRot, animOff, pose.carrierTravel, now))))
            {
                Vector2 local = Local(item.center, reference, flipped);
                float yaw = bodyAngle + (flipped ? -item.angle : item.angle);
                Material bodyMat = Body(item.layer);
                Mesh drawMesh = item.layer.sourceRect != null && bodyMat != null
                    ? (GraphSlingPhysics.SubMesh(item.layer, bodyMat.mainTexture, flipped) ?? mesh)
                    : mesh;
                DrawPlane(drawMesh, bodyMat, origin, local, item.layer.layer * LayerAltitudeStep, item.size * CellsPerPixel, yaw, bodyAngle);
                // Moving action layers (bolt, lifted bolt, op-rod, lever, hammer, charging handle, sling swivel) carry their own outline live.
                if (GraphWeaponOutline.IsDynamicMotion(item.layer.motion))
                {
                    GraphWeaponOutline.Silhouette dyn = GraphWeaponOutline.ForDynamicLayer(item.layer);
                    if (dyn != null) DrawOutline(mesh, dyn, origin, item.center, item.angle, reference, flipped, bodyAngle);
                }
                if (thermal == null) continue;
                Material wet = WetOf(thermal, item.slot, item.layer);
                if (wet != null)
                    DrawPlane(mesh, wet, origin, local, item.layer.layer * LayerAltitudeStep + WetAltitude, item.size * CellsPerPixel, yaw, bodyAngle);
                Material rime = RimeOf(thermal, item.slot, item.layer);
                if (rime != null)
                    DrawPlane(mesh, rime, origin, local, item.layer.layer * LayerAltitudeStep + RimeAltitude, item.size * CellsPerPixel, yaw, bodyAngle);
                if (thermal.heat > GraphWeaponThermal.GlowStart && GraphWeaponThermal.GlowsAtTip(item.slot))
                {
                    Material tip = GraphWeaponThermal.Tip(item.layer,
                        (int)MathF.Round(GraphWeaponThermal.GlowStrength(thermal.heat) * GraphThermalState.FrostLevels));
                    if (tip != null)
                        DrawPlane(mesh, tip, origin, local, item.layer.layer * LayerAltitudeStep + TipAltitude, item.size * CellsPerPixel, yaw, bodyAngle);
                }
            }
            if (thermal != null && thermal.heat >= GraphWeaponThermal.HazeStart && (sample == null || !sample.MovesParts))
                DrawHeat(comp, thermal, origin, reference, flipped, bodyAngle);
            if (thermal != null) DrawDrips(comp, thermal, origin, reference, flipped, bodyAngle);
        }

        private const float HeatAltitude = 0.03f;

        /// <summary>Haze over the barrel and handguard, and thin smoke wisps rising from the muzzle and gas block of a hot rifle.</summary>
        private static void DrawHeat(CompGraphModularWeapon comp, GraphThermalState thermal, Vector3 origin, Vector2 reference, bool flipped, float bodyAngle)
        {
            GraphThermalGeometry geometry = comp.ThermalGeometry;
            if (!geometry.valid) return;
            int ticks = Find.TickManager.TicksGame;
            Vector2 span = geometry.spanMax - geometry.spanMin;
            Material haze = GraphWeaponThermal.Haze(ticks, GraphWeaponThermal.HazeStrength(thermal.heat));
            if (haze != null)
            {
                // Over the metal, lifted a little toward the top of the screen, as warm air rises.
                Vector2 world = ModularTransform2D.RotateForWorldYaw(Local((geometry.spanMin + geometry.spanMax) * 0.5f, reference, flipped), bodyAngle);
                float height = Math.Max(0.05f, span.Y * CellsPerPixel * 1.2f);
                Vector3 position = origin + new Vector3(world.X, HeatAltitude, world.Y + height * 0.55f);
                DrawFlat(haze, position, new Vector2(span.X * CellsPerPixel, height), 0f);
            }
            DrawShimmer(comp, GraphWeaponThermal.HazeStrength(thermal.heat), geometry, origin, reference, flipped, bodyAngle, ticks);
            // Rain on hot steel goes up as steam well before the barrel smokes by itself.
            float steam = Mathf.Clamp01((thermal.heat - GraphThermalState.SteamStart) / 90f) * Math.Max(thermal.Rain, thermal.wetFront);
            float wisps = Math.Max(GraphWeaponThermal.WispStrength(thermal.heat), steam);
            if (wisps <= 0f) return;
            if (geometry.hasMuzzle) DrawWisps(geometry.muzzle, wisps, comp, origin, reference, flipped, bodyAngle, 2, 0);
            if (geometry.hasGas) DrawWisps(geometry.gas, wisps * 0.7f, comp, origin, reference, flipped, bodyAngle, 1, 3);
        }

        private const int DripPeriod = 70, Drips = 3;
        private static Material dripMaterial;

        /// <summary>In the rain, drops run off the underside of a wet barrel now and then and fall.</summary>
        private static void DrawDrips(CompGraphModularWeapon comp, GraphThermalState thermal, Vector3 origin, Vector2 reference, bool flipped, float bodyAngle)
        {
            GraphThermalGeometry geometry = comp.ThermalGeometry;
            if (!geometry.valid || thermal.Rain <= 0f || thermal.wetBody < 0.4f || Find.CameraDriver.ZoomRootSize > FarZoom) return;
            dripMaterial ??= MaterialPool.MatFrom(new MaterialRequest(BaseContent.WhiteTex, ShaderDatabase.Transparent,
                new Waylith.Math.Color(0.78f, 0.87f, 0.95f, 0.6f).ToGame()));
            for (int i = 0; i < Drips; i++)
            {
                int phase = Find.TickManager.TicksGame + comp.parent.thingIDNumber % 89 * 13 + i * DripPeriod / Drips;
                float t = phase % DripPeriod / (float)DripPeriod * 2f;
                if (t >= 1f) continue;
                float along = (phase / DripPeriod * 0.618f + i * 0.37f) % 1f;
                Vector2 at = new Vector2(geometry.spanMin.X + (geometry.spanMax.X - geometry.spanMin.X) * along, (geometry.spanMin.Y + geometry.spanMax.Y) * 0.5f);
                Vector2 world = ModularTransform2D.RotateForWorldYaw(Local(at, reference, flipped), bodyAngle);
                DrawFlat(dripMaterial, origin + new Vector3(world.X, HeatAltitude, world.Y - 0.03f - 0.28f * t * t), new Vector2(0.018f, 0.03f + 0.04f * t), 0f);
            }
        }

        private const int ShimmerPeriod = 80, ShimmerCells = 3;

        /// <summary>Cells of hot air rising off the barrel that bend the view behind them; left out when zoomed too far to see.</summary>
        private static void DrawShimmer(CompGraphModularWeapon comp, float strength, GraphThermalGeometry geometry, Vector3 origin,
            Vector2 reference, bool flipped, float bodyAngle, int ticks)
        {
            float zoom = Find.CameraDriver.ZoomRootSize;
            if (strength <= 0.05f || zoom > FarZoom) return;
            int seed = comp.parent.thingIDNumber % 97;
            for (int i = 0; i < ShimmerCells; i++)
            {
                int phase = ticks + seed * 11 + i * ShimmerPeriod / ShimmerCells;
                float t = phase % ShimmerPeriod / (float)ShimmerPeriod;
                int turn = phase / ShimmerPeriod + i * 5 + seed;
                Material material = GraphWeaponThermal.Shimmer(turn, (0.4f + 0.6f * strength) * MathF.Sin(MathF.PI * t), zoom);
                if (material == null) continue;
                // Each cell of air leaves the barrel at another place, spread along it.
                float along = (i + 0.25f + turn * 0.37f % 0.5f) / ShimmerCells;
                Vector2 at = new Vector2(geometry.spanMin.X + (geometry.spanMax.X - geometry.spanMin.X) * along, (geometry.spanMin.Y + geometry.spanMax.Y) * 0.5f);
                Vector2 world = ModularTransform2D.RotateForWorldYaw(Local(at, reference, flipped), bodyAngle);
                float size = 0.26f + 0.16f * t;
                DrawFlat(material, origin + new Vector3(world.X, HeatAltitude + 0.004f, world.Y + 0.04f + 0.24f * t), new Vector2(size, size * 1.25f), 0f);
            }
        }

        /// <summary>Camera size beyond which the game itself draws pawns from cached pictures.</summary>
        internal const float FarZoom = 18f;

        private const int WispPeriod = 110;

        private static void DrawWisps(Vector2 canvas, float strength, CompGraphModularWeapon comp, Vector3 origin, Vector2 reference,
            bool flipped, float bodyAngle, int count, int salt)
        {
            int ticks = Find.TickManager.TicksGame;
            Vector2 anchor = ModularTransform2D.RotateForWorldYaw(Local(canvas, reference, flipped), bodyAngle);
            for (int i = 0; i < count; i++)
            {
                int offset = (i + salt) * 47 + (comp.parent.thingIDNumber % 31) * 7;
                int age = (ticks + offset) % WispPeriod;
                float t = age / (float)WispPeriod;
                // Rises and sways, widening as it thins out; hotter rifles throw them more often than they fade.
                float fade = MathF.Sin(MathF.PI * t) * (1f - 0.35f * t);
                Material material = GraphWeaponThermal.Wisp((i + salt) & 1, strength * fade);
                if (material == null) continue;
                float sway = 0.012f * MathF.Sin(t * 9f + (i + salt) * 2.1f);
                Vector3 position = origin + new Vector3(anchor.X + sway, HeatAltitude + 0.001f * (i + salt), anchor.Y + 0.02f + 0.11f * t);
                float width = 0.014f + 0.03f * t;
                DrawFlat(material, position, new Vector2(width, width * 2f), 0f);
            }
        }

        /// <summary>A sprite lying on the map plane, turned by <paramref name="yaw"/> degrees.</summary>
        private static void DrawFlat(Material material, Vector3 position, Vector2 size, float yaw)
        {
            Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Mathf.Deg2Rad);
            Matrix4x4 matrix = SpatialMath.CreateTransform(position, rotation, new Vector3(size.X, 1f, size.Y));
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        private static void DrawOutline(Mesh mesh, GraphWeaponOutline.Silhouette outline, Vector3 origin, Vector2 center, float angle,
            Vector2 reference, bool flipped, float bodyAngle)
            => DrawPlane(mesh, outline.material, origin, Local(center, reference, flipped), OutlineAltitude,
                outline.sizeCells, bodyAngle + (flipped ? -angle : angle), bodyAngle);

        private static void DrawPlane(Mesh mesh, Material material, Vector3 origin, Vector2 local, float altitude,
            Vector2 size, float yaw, float bodyAngle)
        {
            Vector2 world = ModularTransform2D.RotateForWorldYaw(local, bodyAngle);
            Vector3 position = origin + new Vector3(world.X, altitude, world.Y);
            Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Mathf.Deg2Rad);
            Matrix4x4 matrix = SpatialMath.CreateTransform(position, rotation, new Vector3(size.X, 1f, size.Y));
            Graphics.DrawMesh(mesh, matrix.ToGame(), material, 0);
        }
    }

    /// <summary>Moving-part pose for map drawing.</summary>
    public struct GraphWeaponPose
    {
        public float carrierTravel, triggerAngle, hammerAngle;
        /// <summary>Charging handle pulled back, 0..1 of the carrier travel (only animation clips move it on the map).</summary>
        public float handleTravel;
        /// <summary>Underbarrel launcher barrel slid forward, 0..1 of its travel (driven by LauncherReload clips).</summary>
        public float launcherTravel;
        /// <summary>Manual bolt handle lifted, 0..1 of its swing (only animation clips move it).</summary>
        public float boltLift;
        /// <summary>Lever thrown, 0..1 of its swing (only animation clips move it).</summary>
        public float leverThrow;
        /// <summary>Grip safety depressed, 0..1 of its swing (1 while held by a pawn or firing).</summary>
        public float gripSafety;
        /// <summary>Folding sight raised, 0..1 of its swing (up while the wielder aims).</summary>
        public float sightRaise;
        /// <summary>Bipod legs unfolded, 0..1 of their swing (down while the wielder has set the rifle on them).</summary>
        public float bipodDown;

        public static readonly GraphWeaponPose Rest = default;

        /// <summary>Pose a given fraction through one firing cycle (0 = shot, 1 = back in battery).</summary>
        public static GraphWeaponPose Cycle(float t)
        {
            if (t < 0f || t >= 1f) return Rest;
            return new GraphWeaponPose
            {
                carrierTravel = GraphWeaponAnimator.CarrierAt(t),
                hammerAngle = GraphWeaponAnimator.HammerFall(t),
                triggerAngle = 14f * (1f - Mathf.Clamp01((t - 0.6f) / 0.3f)),
            };
        }

        /// <summary>Pose a given fraction through one open-bolt firing cycle (1 = cocked open on the sear, 0 = forward).</summary>
        public static GraphWeaponPose OpenBoltCycle(float t, bool cocked)
        {
            if (t < 0f || t >= 1f) return new GraphWeaponPose { carrierTravel = cocked ? 1f : 0f };
            return new GraphWeaponPose
            {
                carrierTravel = GraphWeaponAnimator.OpenBoltAt(t),
                triggerAngle = 14f * (1f - Mathf.Clamp01((t - 0.6f) / 0.3f)),
            };
        }
    }

    /// <summary>
    /// Ground graphic for graph rifles: the rifle's composed picture, printed on the ground and handed out to real-time item
    /// drawing (a weapon rack, a carried rifle), also through the game's random-rotation wrapper.
    /// </summary>
    public sealed class Graphic_GraphModularWeapon : Graphic_Single
    {
        private static GraphWeaponImage.Image ImageOf(Thing thing)
            => GraphWeaponImage.For((thing as ThingWithComps)?.GetComp<CompGraphModularWeapon>());

        public override void Print(SectionLayer layer, Thing thing, float extraRotation)
        {
            CompGraphModularWeapon comp = (thing as ThingWithComps)?.GetComp<CompGraphModularWeapon>();
            if (comp?.Frame == null || !GraphWeaponWorldRenderer.Print(comp, layer, thing, extraRotation)) base.Print(layer, thing, extraRotation);
        }

        public override Material MatSingleFor(Thing thing) => ImageOf(thing)?.material ?? base.MatSingleFor(thing);

        public override Material MatAt(Rot4 rot, Thing thing = null) => ImageOf(thing)?.material ?? base.MatAt(rot, thing);

        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
            => GraphicDatabase.Get<Graphic_GraphModularWeapon>(path, newShader, drawSize, newColor, newColorTwo, data);
    }

    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    public static class Patch_DrawEquipmentAiming_GraphModularWeapon
    {
        [HarmonyPrefix]
        public static bool Prefix(Thing eq, UnityEngine.Vector3 drawLoc, float aimAngle)
        {
            CompGraphModularWeapon comp = (eq as ThingWithComps)?.GetComp<CompGraphModularWeapon>();
            if (comp?.Frame == null) return true;
            GraphWeaponWorldRenderer.DrawAiming(comp, eq, drawLoc.ToNative(), aimAngle);
            return false;
        }
    }
}
