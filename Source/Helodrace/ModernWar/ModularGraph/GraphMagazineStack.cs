using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>One round's place in a full magazine, written in XML as <c>x,y,angle</c>: its image centre in canvas pixels and its turn, degrees clockwise on screen.</summary>
    public sealed class GraphRoundPose
    {
        public float x, y, angle;

        public void LoadDataFromXmlCustom(XmlNode xmlRoot)
        {
            string[] values = xmlRoot.InnerText.Trim().Split(',');
            if (values.Length != 3
                || !float.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(values[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(values[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out angle))
                Log.Error("[Helodrace] Magazine round pose must be 'x,y,angle': " + xmlRoot.OuterXml);
        }
    }

    /// <summary>
    /// The rounds of a full magazine, measured from its image (ArtSource/AR15Vector/magazine_stack.py): each case
    /// head against the back wall, each round square to the curved body, evenly spaced from the feed lips down.
    /// </summary>
    public sealed class GraphMagazineStack
    {
        /// <summary>Single-column stack (.458 SOCOM): every round is drawn at full brightness without alternating far-column shading.</summary>
        public bool singleStack;
        /// <summary>Size of a round image, canvas pixels.</summary>
        public GraphPoint roundSize;
        /// <summary>Extra clockwise rotation applied to each round texture (90 for vertical bullet art).</summary>
        public float roundRotation;
        /// <summary>Optional pixel sub-rectangle inside the round texture to tightly crop padded cartridge art.</summary>
        public GraphRect roundSourceRect;
        /// <summary>Round 1 is the one at the feed lips.</summary>
        public List<GraphRoundPose> rounds = new List<GraphRoundPose>();
    }

    /// <summary>
    /// Draws the rounds left in a magazine at their places in the stack, behind the magazine body: they show where
    /// the body is see-through (the PMAG's window) or faded. A double-stack magazine holds its rounds in two
    /// staggered columns; seen from the rifle's right, the left column lies behind and is drawn darker. Rounds leave
    /// from the top, so each keeps its column while the stack rises: the round on the follower is always in the near
    /// column, and the pattern flips with every round fired.
    /// </summary>
    public static class GraphMagazineStackUtility
    {
        public const float FarShade = 0.8f;
        /// <summary>Layers under the magazine body (5): the far column, then the near column over it.</summary>
        public const float FarBelowMagazine = 0.2f, NearBelowMagazine = 0.15f;

        private static readonly Dictionary<(GraphMagazineStack, string), GraphPartLayer[,]> cache =
            new Dictionary<(GraphMagazineStack, string), GraphPartLayer[,]>();

        /// <summary>True when the round at stack <paramref name="position"/> of <paramref name="rounds"/> is in the left (far) column.</summary>
        public static bool IsFarColumn(int position, int rounds) => (rounds - position) % 2 == 1;

        /// <summary>
        /// Adds the rounds at stack positions <paramref name="firstPosition"/> to <paramref name="rounds"/> of magazine
        /// <paramref name="part"/>, drawn with the image <paramref name="roundTexPath"/>. Layers are in canvas pixels
        /// without the part's shift.
        /// </summary>
        public static void AddLayers(GraphWeaponPartDef part, string roundTexPath, int rounds, int firstPosition, List<GraphPartLayer> into, bool bigBore = false)
        {
            GraphMagazineStack stack = part?.StackFor(bigBore);
            if (stack == null || stack.roundSize == null || roundTexPath.NullOrEmpty() || rounds <= 0) return;
            GraphPartLayer[,] layers = Layers(part, stack, roundTexPath);
            int last = Math.Min(rounds, stack.rounds.Count);
            for (int position = Math.Max(1, firstPosition); position <= last; position++)
                into.Add(layers[position - 1, !stack.singleStack && IsFarColumn(position, rounds) ? 1 : 0]);
        }

        /// <summary>
        /// As <see cref="AddLayers(GraphWeaponPartDef, string, int, int, List{GraphPartLayer}, bool)"/>, with the image of each
        /// stack position from <paramref name="roundTexPathAt"/> (a mixed magazine; position 1 is the next round).
        /// </summary>
        public static void AddLayers(GraphWeaponPartDef part, Func<int, string> roundTexPathAt, int rounds, int firstPosition, List<GraphPartLayer> into, bool bigBore = false)
        {
            GraphMagazineStack stack = part?.StackFor(bigBore);
            if (stack == null || stack.roundSize == null || roundTexPathAt == null || rounds <= 0) return;
            int last = Math.Min(rounds, stack.rounds.Count);
            for (int position = Math.Max(1, firstPosition); position <= last; position++)
            {
                string texPath = roundTexPathAt(position);
                if (texPath.NullOrEmpty()) continue;
                into.Add(Layers(part, stack, texPath)[position - 1, !stack.singleStack && IsFarColumn(position, rounds) ? 1 : 0]);
            }
        }

        private static GraphPartLayer[,] Layers(GraphWeaponPartDef part, GraphMagazineStack stack, string roundTexPath)
        {
            if (cache.TryGetValue((stack, roundTexPath), out GraphPartLayer[,] layers)) return layers;
            float magazineLayer = 0f;
            foreach (GraphPartLayer layer in part.layers) magazineLayer = Math.Max(magazineLayer, layer.layer);
            float width = stack.roundSize.x, height = stack.roundSize.y;
            layers = new GraphPartLayer[stack.rounds.Count, 2];
            for (int i = 0; i < stack.rounds.Count; i++)
            {
                GraphRoundPose pose = stack.rounds[i];
                for (int far = 0; far < 2; far++)
                    layers[i, far] = new GraphPartLayer
                    {
                        texPath = roundTexPath,
                        offset = new GraphPoint { x = pose.x - width * 0.5f, y = pose.y - height * 0.5f },
                        size = new GraphPoint { x = width, y = height },
                        layer = magazineLayer - (far == 1 ? FarBelowMagazine : NearBelowMagazine),
                        rotation = pose.angle + stack.roundRotation,
                        shade = far == 1 ? FarShade : 1f,
                        sourceRect = stack.roundSourceRect,
                    };
            }
            cache[(stack, roundTexPath)] = layers;
            return layers;
        }
    }
}
