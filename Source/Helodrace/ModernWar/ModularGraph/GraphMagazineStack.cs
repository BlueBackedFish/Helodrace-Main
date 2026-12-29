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
        /// <summary>Draw order of the near column; 0 puts the rounds just behind the magazine body.</summary>
        public float layer;
        /// <summary>The rounds stand out from the magazine (an en-bloc clip, a hanging belt), so each is drawn with its own outline.</summary>
        public bool outlined;
        /// <summary>Belts: the steel link over each round, which leaves with it. Its centre is <see cref="linkOffset"/> from the round's.</summary>
        public string linkTexPath;
        public GraphPoint linkSize, linkOffset;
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
        private const float LinkAboveRound = 0.02f;

        private static readonly Dictionary<(GraphMagazineStack, string), GraphPartLayer[,]> cache =
            new Dictionary<(GraphMagazineStack, string), GraphPartLayer[,]>();
        private static readonly Dictionary<GraphMagazineStack, GraphPartLayer[]> links = new Dictionary<GraphMagazineStack, GraphPartLayer[]>();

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
            {
                into.Add(layers[position - 1, !stack.singleStack && IsFarColumn(position, rounds) ? 1 : 0]);
                AddLink(part, stack, position, into);
            }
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
                AddLink(part, stack, position, into);
            }
        }

        /// <summary>Draw order of the near column.</summary>
        private static float NearLayer(GraphWeaponPartDef part, GraphMagazineStack stack)
        {
            if (stack.layer != 0f) return stack.layer;
            float magazineLayer = 0f;
            foreach (GraphPartLayer layer in part.layers) magazineLayer = Math.Max(magazineLayer, layer.layer);
            return magazineLayer - NearBelowMagazine;
        }

        private static void AddLink(GraphWeaponPartDef part, GraphMagazineStack stack, int position, List<GraphPartLayer> into)
        {
            if (stack.linkTexPath.NullOrEmpty() || stack.linkSize == null) return;
            if (!links.TryGetValue(stack, out GraphPartLayer[] layers))
            {
                float layer = NearLayer(part, stack) + LinkAboveRound;
                layers = new GraphPartLayer[stack.rounds.Count];
                for (int i = 0; i < layers.Length; i++)
                    layers[i] = new GraphPartLayer
                    {
                        texPath = stack.linkTexPath,
                        offset = new GraphPoint
                        {
                            x = stack.rounds[i].x + (stack.linkOffset?.x ?? 0f) - stack.linkSize.x * 0.5f,
                            y = stack.rounds[i].y + (stack.linkOffset?.y ?? 0f) - stack.linkSize.y * 0.5f,
                        },
                        size = stack.linkSize,
                        layer = layer,
                        rotation = stack.rounds[i].angle,
                    };
                links[stack] = layers;
            }
            into.Add(layers[position - 1]);
        }

        private static GraphPartLayer[,] Layers(GraphWeaponPartDef part, GraphMagazineStack stack, string roundTexPath)
        {
            if (cache.TryGetValue((stack, roundTexPath), out GraphPartLayer[,] layers)) return layers;
            float near = NearLayer(part, stack);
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
                        layer = far == 1 ? near - (FarBelowMagazine - NearBelowMagazine) : near,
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
