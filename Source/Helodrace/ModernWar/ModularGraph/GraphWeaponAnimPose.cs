using System;
using System.Collections.Generic;
using System.Numerics;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Applies an animation sample to the rifle's layers on the source canvas (y down, rotation clockwise on screen).
    /// A slot's move carries the parts it positions (the magazine carries its rounds, the upper its barrel), and the
    /// whole-rifle move is applied last.
    /// </summary>
    public static class GraphWeaponAnimPose
    {
        private static readonly Dictionary<GraphWeaponAnimDef, (GraphPartLayer left, GraphPartLayer right)> handLayers
            = new Dictionary<GraphWeaponAnimDef, (GraphPartLayer, GraphPartLayer)>();

        /// <summary>Moves a layer of <paramref name="node"/>; returns false when the clip hides the part.</summary>
        public static bool Apply(GraphAnimSample sample, CompGraphModularWeapon comp, GraphPartNode node, ref Vector2 center, ref float angle)
        {
            Matrix3x2 matrix = Matrix3x2.Identity;
            if (!Chain(sample, comp, node, ref matrix, 0)) return false;
            matrix *= WeaponMatrix(sample, comp);
            Transform(matrix, ref center, ref angle);
            return true;
        }

        /// <summary>
        /// Places a layer of the spare copy of <paramref name="node"/>: its own move from the assembled place, then the
        /// whole rifle (the spare is held in the hand, not carried by the part's parents). False when there is no spare
        /// now or it is hidden.
        /// </summary>
        public static bool ApplySpare(GraphAnimSample sample, CompGraphModularWeapon comp, GraphPartNode node, ref Vector2 center, ref float angle)
        {
            if (!sample.spares.TryGetValue(node.def.slot, out GraphAnimSample.Move move) || move.hidden) return false;
            Transform(Local(move, node.Center) * WeaponMatrix(sample, comp), ref center, ref angle);
            return true;
        }

        /// <summary>Moves a point of the whole rifle (the outline).</summary>
        public static void ApplyWeapon(GraphAnimSample sample, CompGraphModularWeapon comp, ref Vector2 center, ref float angle)
            => Transform(WeaponMatrix(sample, comp), ref center, ref angle);

        /// <summary>Places the animated grenade round relative to the launcher breech, then moves with the rifle.</summary>
        public static bool ApplyLauncherRound(GraphAnimSample sample, CompGraphModularWeapon comp, Vector2 restCenter, ref Vector2 center, ref float angle)
        {
            if (!sample.hasLauncherRound || sample.launcherRound.hidden) return false;
            Transform(Local(sample.launcherRound, restCenter) * WeaponMatrix(sample, comp), ref center, ref angle);
            return true;
        }

        /// <summary>Replaces the moving-part pose with the clip's pose channels.</summary>
        public static void Override(GraphAnimSample sample, ref GraphWeaponPose pose)
        {
            if (sample.carrier != null) pose.carrierTravel = sample.carrier.Value;
            if (sample.handle != null)
            {
                pose.handleTravel = sample.handle.Value;
                // The handle pulls the carrier back with it.
                pose.carrierTravel = Math.Max(pose.carrierTravel, sample.handle.Value);
            }
            if (sample.trigger != null) pose.triggerAngle = sample.trigger.Value;
            if (sample.hammer != null) pose.hammerAngle = sample.hammer.Value;
            if (sample.launcher != null) pose.launcherTravel = sample.launcher.Value;
            if (sample.lift != null) pose.boltLift = sample.lift.Value;
            if (sample.lever != null) pose.leverThrow = sample.lever.Value;
        }

        /// <summary>Visible hands, when the clip has a hand picture.</summary>
        public static void AddHands(GraphAnimSample sample, CompGraphModularWeapon comp, Action<GraphPartLayer, Vector2, float> add)
        {
            GraphWeaponAnimDef def = sample.def;
            if (def == null || def.handTexPath.NullOrEmpty() || def.handSize == null) return;
            if (!handLayers.TryGetValue(def, out var layers))
            {
                layers = (Hand(def, false), Hand(def, true));
                handLayers[def] = layers;
            }
            Matrix3x2 weapon = WeaponMatrix(sample, comp);
            if (sample.left.visible) AddHand(add, layers.left, sample.left, weapon);
            if (sample.right.visible) AddHand(add, layers.right, sample.right, weapon);
        }

        private static void AddHand(Action<GraphPartLayer, Vector2, float> add, GraphPartLayer layer, GraphAnimSample.Hand hand, Matrix3x2 weapon)
        {
            Vector2 center = hand.position;
            float angle = hand.rot;
            Transform(weapon, ref center, ref angle);
            add(layer, center, angle);
        }

        /// <summary>A point of the rifle as drawn at this moment of the clip (the clip may tilt and lift the whole rifle).</summary>
        public static Vector2 WeaponCanvas(GraphAnimSample sample, CompGraphModularWeapon comp, Vector2 canvas)
        {
            float angle = 0f;
            Transform(WeaponMatrix(sample, comp), ref canvas, ref angle);
            return canvas;
        }

        /// <summary>Where a hand of the clip is on the canvas at this moment.</summary>
        public static Vector2 HandCanvas(GraphAnimSample sample, CompGraphModularWeapon comp, GraphAnimSample.Hand hand)
            => WeaponCanvas(sample, comp, hand.position);

        private static GraphPartLayer Hand(GraphWeaponAnimDef def, bool right)
            => new GraphPartLayer { texPath = def.handTexPath, size = def.handSize, layer = def.handLayer + (right ? 0.01f : 0f) };

        private static bool Chain(GraphAnimSample sample, CompGraphModularWeapon comp, GraphPartNode node, ref Matrix3x2 matrix, int depth)
        {
            if (node == null || depth > 32) return true;
            if (sample.slots.TryGetValue(node.def.slot, out GraphAnimSample.Move move))
            {
                if (move.hidden) return false;
                matrix *= Local(move, node.Center);
            }
            GraphPartNode parent = null;
            foreach (GraphLinkState link in node.links)
                if (link.link.positions) parent = link.provider;
            return Chain(sample, comp, parent, ref matrix, depth + 1);
        }

        private static Matrix3x2 WeaponMatrix(GraphAnimSample sample, CompGraphModularWeapon comp)
            => Local(sample.weapon, GraphWeaponWorldRenderer.ReferenceCenter(comp.Frame));

        private static Matrix3x2 Local(GraphAnimSample.Move move, Vector2 defaultPivot)
        {
            Matrix3x2 matrix = Matrix3x2.Identity;
            if (move.rot != 0f) matrix = Matrix3x2.CreateRotation(move.rot * MathF.PI / 180f, move.pivot ?? defaultPivot);
            if (move.offset != Vector2.Zero) matrix *= Matrix3x2.CreateTranslation(move.offset);
            return matrix;
        }

        private static void Transform(Matrix3x2 matrix, ref Vector2 center, ref float angle)
        {
            if (matrix.IsIdentity) return;
            center = Vector2.Transform(center, matrix);
            angle += MathF.Atan2(matrix.M12, matrix.M11) * 180f / MathF.PI;
        }
    }
}
