using System;
using System.Collections.Generic;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// A magazine's side window (PMAG): the straight part of the slot on the source canvas and the
    /// spacing of the rounds stacked behind it.
    /// </summary>
    public sealed class GraphMagazineWindow
    {
        /// <summary>Centre of the window's slot at its top and bottom ends, canvas pixels.</summary>
        public GraphPoint top, bottom;
        /// <summary>Width of a round band inside the window's rim, canvas pixels.</summary>
        public float width = 18f;
        /// <summary>Height of the stack taken by one round, canvas pixels.</summary>
        public float roundPitch = 13f;
        /// <summary>Canvas height of the centre of the round at the feed lips.</summary>
        public float stackTop;
    }

    /// <summary>
    /// The rounds seen through a magazine window. A double-stack magazine holds its rounds in two staggered
    /// columns; seen from the rifle's right, the left column lies behind and is drawn darker. Rounds leave
    /// from the top, so each round keeps its column while the stack rises: the round on the follower is
    /// always in the same column and the pattern seen in the window flips with every round fired.
    /// </summary>
    public static class GraphMagazineWindowUtility
    {
        public const string NearTexPath = "Weapons/ModularGraph/AR15/HDG_AR15_MagWindowRound_Near";
        public const string FarTexPath = "Weapons/ModularGraph/AR15/HDG_AR15_MagWindowRound_Far";
        /// <summary>Drawn just over the magazine body (layer 5), under the parts in front of it.</summary>
        public const float LayerAboveMagazine = 0.05f;

        private static readonly Dictionary<GraphWeaponPartDef, GraphPartLayer[,]> cache =
            new Dictionary<GraphWeaponPartDef, GraphPartLayer[,]>();

        /// <summary>
        /// Stack positions (1 = the round at the feed lips) whose band lies wholly inside the window.
        /// </summary>
        public static void VisiblePositions(GraphMagazineWindow window, out int first, out int last)
        {
            float half = window.roundPitch * 0.5f;
            first = (int)Math.Ceiling((window.top.y + half - window.stackTop) / window.roundPitch) + 1;
            last = (int)Math.Floor((window.bottom.y - half - window.stackTop) / window.roundPitch) + 1;
            first = Math.Max(1, first);
        }

        /// <summary>True when the round at stack <paramref name="position"/> of <paramref name="rounds"/> is in the left (far) column.</summary>
        public static bool IsFarColumn(int position, int rounds) => (rounds - position) % 2 == 1;

        /// <summary>
        /// Adds the bands of the rounds visible in the window of magazine <paramref name="part"/> holding
        /// <paramref name="rounds"/> rounds. Layers are in canvas pixels without the part's shift.
        /// </summary>
        public static void AddLayers(GraphWeaponPartDef part, int rounds, List<GraphPartLayer> into)
        {
            GraphMagazineWindow window = part?.magazineWindow;
            if (window == null || window.top == null || window.bottom == null || rounds <= 0 || window.roundPitch <= 0f) return;
            GraphPartLayer[,] layers = Layers(part);
            VisiblePositions(window, out int first, out int last);
            for (int position = first; position <= last && position <= rounds; position++)
                into.Add(layers[position - first, IsFarColumn(position, rounds) ? 1 : 0]);
        }

        private static GraphPartLayer[,] Layers(GraphWeaponPartDef part)
        {
            if (cache.TryGetValue(part, out GraphPartLayer[,] layers)) return layers;
            GraphMagazineWindow window = part.magazineWindow;
            VisiblePositions(window, out int first, out int last);
            float magazineLayer = 0f;
            foreach (GraphPartLayer layer in part.layers) magazineLayer = Math.Max(magazineLayer, layer.layer);
            int count = Math.Max(0, last - first + 1);
            layers = new GraphPartLayer[count, 2];
            Vector2 top = window.top.Value, bottom = window.bottom.Value;
            for (int i = 0; i < count; i++)
            {
                float y = window.stackTop + (first + i - 1) * window.roundPitch;
                float x = top.X + (bottom.X - top.X) * (y - top.Y) / Math.Max(1f, bottom.Y - top.Y);
                for (int far = 0; far < 2; far++)
                    layers[i, far] = new GraphPartLayer
                    {
                        texPath = far == 1 ? FarTexPath : NearTexPath,
                        offset = new GraphPoint { x = x - window.width * 0.5f, y = y - window.roundPitch * 0.5f },
                        size = new GraphPoint { x = window.width, y = window.roundPitch },
                        layer = magazineLayer + LayerAboveMagazine,
                    };
            }
            cache[part] = layers;
            return layers;
        }
    }
}
