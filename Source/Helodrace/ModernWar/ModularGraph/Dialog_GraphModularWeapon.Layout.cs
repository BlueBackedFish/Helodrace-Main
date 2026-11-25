using Rect = Waylith.Math.Rect;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The modding window's panels around the preview.</summary>
    public enum GraphPanel
    {
        Tree,
        Stats,
        Catalog,
    }

    public sealed partial class Dialog_GraphModularWeapon
    {
        private const float CatalogHeight = 196f, TreeWidth = 300f, StatsWidth = 290f, ZoneGap = 8f;

        /// <summary>Parts tree on the left, stats on the right, the catalog along the bottom, the preview in between.</summary>
        private void DrawBody(Rect body, double now)
        {
            Rect catalog = new Rect(body.x, body.yMax - CatalogHeight, body.width, CatalogHeight);
            float upper = catalog.y - ZoneGap - body.y;
            Rect left = new Rect(body.x, body.y, TreeWidth, upper);
            Rect right = new Rect(body.xMax - StatsWidth, body.y, StatsWidth, upper);
            Rect center = new Rect(left.xMax + ZoneGap, body.y, right.x - left.xMax - 2f * ZoneGap, upper);
            DrawPanelContents(GraphPanel.Tree, PanelFrame(left, PanelTitle(GraphPanel.Tree)));
            DrawPreviewPanel(center, now);
            DrawPanelContents(GraphPanel.Stats, PanelFrame(right, PanelTitle(GraphPanel.Stats)));
            DrawPanelContents(GraphPanel.Catalog, PanelFrame(catalog, PanelTitle(GraphPanel.Catalog)));
        }

        private void DrawHeaderExtras(ref float x, Rect header)
        {
        }
    }
}
