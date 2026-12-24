using Verse;
using Color = Waylith.Math.Color;
using GUI = UnityEngine.GUI;
using Rect = Waylith.Math.Rect;

namespace Helodrace
{
    /// <summary>Colours and marks shared by the node graphs (research workspace, questlines).</summary>
    internal static class GraphUi
    {
        internal static readonly Color DoneFill = new Color(0.12f, 0.3f, 0.25f);
        internal static readonly Color OpenFill = new Color(0.19f, 0.28f, 0.34f);
        internal static readonly Color LockedFill = new Color(0.16f, 0.18f, 0.21f);
        internal static readonly Color SelectedFill = new Color(0.15f, 0.38f, 0.48f);

        internal static readonly Color Border = new Color(0.35f, 0.45f, 0.5f);
        internal static readonly Color SelectedBorder = new Color(0.35f, 0.9f, 1f);
        internal static readonly Color MarkedBorder = new Color(1f, 0.75f, 0.3f);
        internal static readonly Color Progress = new Color(0.3f, 0.8f, 0.7f);

        internal static readonly Color SelectedWire = new Color(0.35f, 0.95f, 1f);
        internal static readonly Color ActiveWire = new Color(0.95f, 0.74f, 0.3f);
        internal static readonly Color DoneWire = new Color(0.3f, 0.52f, 0.46f);
        internal static readonly Color DimWire = new Color(0.24f, 0.29f, 0.33f);

        internal static readonly Color MutedText = new Color(0.65f, 0.65f, 0.65f);

        internal static void Outline(Rect rect, Color color, int thickness = 1)
        {
            GUI.color = color.ToGame();
            Widgets.DrawBox(rect.ToGame(), thickness);
            GUI.color = Color.white.ToGame();
        }

        /// <summary>Node body: fill, a coloured strip on the left and an outline that is cyan when selected.</summary>
        internal static void Node(Rect rect, Color fill, Color strip, bool selected)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), (selected ? SelectedFill : fill).ToGame());
            Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, 3f, rect.height - 2f).ToGame(), Dim(strip, 0.8f).ToGame());
            Outline(rect, selected ? SelectedBorder : Border, selected ? 2 : 1);
        }

        /// <summary>Thin progress line along the bottom edge of a node.</summary>
        internal static void NodeProgress(Rect rect, float ratio)
            => Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.yMax - 4f, (rect.width - 2f) * ratio, 3f).ToGame(), Progress.ToGame());

        /// <summary>Band behind a group of nodes, tinted by the group's colour.</summary>
        internal static void Band(Rect rect, Color color)
        {
            Color fill = Dim(color, 0.12f);
            fill.a = 0.95f;
            Widgets.DrawBoxSolid(rect.ToGame(), fill.ToGame());
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 4f, rect.height).ToGame(), Dim(color, 0.75f).ToGame());
        }

        internal static Color Dim(Color color, float factor) => new Color(color.r * factor, color.g * factor, color.b * factor);
    }
}
