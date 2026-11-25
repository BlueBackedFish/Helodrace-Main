using System.Collections.Generic;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Exploded view: every part slides apart from where it is assembled until no two parts'
    /// images overlap, and each is named under it. The rifle reassembles before it fires, is
    /// charged or changes ammunition, then comes apart again.
    /// </summary>
    public sealed partial class Dialog_GraphModularWeapon
    {
        /// <summary>Space left between separated parts, in canvas pixels.</summary>
        private const float ExplodeGap = 36f;
        private const int ExplodeIterations = 600;
        private const float ExplodeSeconds = 0.5f;

        private bool exploded;
        private float explodeBlend;
        private readonly Dictionary<GraphWeaponPartDef, Vector2> explodeOffsets = new Dictionary<GraphWeaponPartDef, Vector2>();
        private object explodeKey;

        /// <summary>Whether the exploded view is on (it eases in and out).</summary>
        public bool Exploded
        {
            get => exploded;
            set => exploded = value;
        }

        /// <summary>How far the parts have come apart (0 assembled, 1 fully separated).</summary>
        public float ExplodeProgress => explodeBlend;

        private void UpdateExplode(float delta, float slow, bool busy)
        {
            float target = exploded && !busy ? 1f : 0f;
            explodeBlend = Mathf.MoveTowards(explodeBlend, target, delta / (ExplodeSeconds * slow));
            if (explodeBlend <= 0f) return;
            SolveExplode();
            float eased = explodeBlend * explodeBlend * (3f - 2f * explodeBlend);
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                Vector2 offset;
                if (explodeOffsets.TryGetValue(node.def, out offset))
                    inspectShift[node] = InspectShiftOf(node) + offset * eased;
            }
        }

        /// <summary>Separates the parts once per part list.</summary>
        private void SolveExplode()
        {
            if (Equals(explodeKey, comp.Parts)) return;
            explodeKey = comp.Parts;
            explodeOffsets.Clear();
            var nodes = new List<GraphPartNode>();
            var min = new List<Vector2>();
            var max = new List<Vector2>();
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                Vector2 a, b;
                if (!Bounds(node, out a, out b)) continue;
                nodes.Add(node);
                min.Add(a);
                max.Add(b);
            }
            Vector2[] offset = Separate(nodes, min, max);
            for (int i = 0; i < nodes.Count; i++) explodeOffsets[nodes[i].def] = offset[i];
        }

        /// <summary>
        /// Pushes overlapping pairs apart along the axis that needs the shorter move, half each,
        /// until none overlap. Parts keep their order along the rifle, so the layout still reads
        /// as the rifle.
        /// </summary>
        private static Vector2[] Separate(List<GraphPartNode> nodes, List<Vector2> min, List<Vector2> max)
        {
            var offset = new Vector2[nodes.Count];
            for (int iteration = 0; iteration < ExplodeIterations; iteration++)
            {
                bool moved = false;
                for (int i = 0; i < nodes.Count; i++)
                    for (int j = i + 1; j < nodes.Count; j++)
                    {
                        Vector2 aMin = min[i] + offset[i], aMax = max[i] + offset[i];
                        Vector2 bMin = min[j] + offset[j], bMax = max[j] + offset[j];
                        float overlapX = Mathf.Min(aMax.X, bMax.X) - Mathf.Max(aMin.X, bMin.X) + ExplodeGap;
                        float overlapY = Mathf.Min(aMax.Y, bMax.Y) - Mathf.Max(aMin.Y, bMin.Y) + ExplodeGap;
                        if (overlapX <= 0f || overlapY <= 0f) continue;
                        moved = true;
                        Vector2 push;
                        if (overlapY <= overlapX)
                        {
                            // Ties go by draw order: the part drawn on top moves up.
                            float side = (aMin.Y + aMax.Y) - (bMin.Y + bMax.Y);
                            if (Mathf.Abs(side) < 0.5f) side = TopLayer(nodes[i]) > TopLayer(nodes[j]) ? -1f : 1f;
                            push = new Vector2(0f, Mathf.Sign(side) * overlapY * 0.5f);
                        }
                        else
                        {
                            float side = (aMin.X + aMax.X) - (bMin.X + bMax.X);
                            if (Mathf.Abs(side) < 0.5f) side = i < j ? -1f : 1f;
                            push = new Vector2(Mathf.Sign(side) * overlapX * 0.5f, 0f);
                        }
                        offset[i] += push;
                        offset[j] -= push;
                    }
                if (!moved) break;
            }
            return offset;
        }

        private static float TopLayer(GraphPartNode node)
        {
            float top = float.MinValue;
            foreach (GraphPartLayer layer in node.def.layers) top = Mathf.Max(top, layer.layer);
            return top;
        }

        /// <summary>
        /// Each part's name once the parts have come apart: under the part, or above it, or
        /// further down, whichever does not cover a name already placed.
        /// </summary>
        private void DrawExplodedLabels()
        {
            if (explodeBlend < 0.5f) return;
            float alpha = Mathf.Clamp01((explodeBlend - 0.5f) * 2f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperCenter;
            var placed = new List<Rect>();
            var parts = new List<(GraphPartNode node, Vector2 top, Vector2 bottom)>();
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                Vector2 min, max;
                if (!Bounds(node, out min, out max)) continue;
                Vector2 shift = InspectShiftOf(node);
                parts.Add((node, ToScreen(new Vector2((min.X + max.X) * 0.5f, min.Y) + shift), ToScreen(new Vector2((min.X + max.X) * 0.5f, max.Y) + shift)));
            }
            parts.Sort((a, b) => a.bottom.Y.CompareTo(b.bottom.Y));
            foreach ((GraphPartNode node, Vector2 top, Vector2 bottom) in parts)
            {
                string label = node.def.LabelCap;
                float width = Text.CalcSize(label).x + 8f;
                Rect rect = default;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float y = attempt == 1 ? top.Y - 20f : bottom.Y + 2f + (attempt == 0 ? 0f : (attempt - 1) * 19f);
                    rect = new Rect(bottom.X - width * 0.5f, y, width, 18f);
                    bool clear = true;
                    foreach (Rect other in placed)
                        if (rect.x < other.xMax && other.x < rect.xMax && rect.y < other.yMax && other.y < rect.yMax) { clear = false; break; }
                    if (clear) break;
                }
                placed.Add(rect);
                bool focus = node.def.slot == selectedSlot || node.def == hoveredPart;
                Widgets.DrawBoxSolid(rect.ToGame(), new Color(0.05f, 0.06f, 0.07f, 0.72f * alpha).ToGame());
                Color text = focus ? SelectedTint : Color.white;
                GUI.color = new Color(text.r, text.g, text.b, alpha).ToGame();
                Widgets.Label(rect.ToGame(), label);
            }
            GUI.color = Color.white.ToGame();
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }
    }
}
