using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The modding window's panels around the preview.</summary>
    public enum GraphPanel
    {
        Tree,
        Stats,
        Catalog,
    }

    /// <summary>Where panels dock around the preview. The centre always holds the preview.</summary>
    public enum GraphDockZone
    {
        Left,
        Right,
        Bottom,
    }

    /// <summary>
    /// Docking layout of the graph modding window, shared by every graph rifle and saved in the
    /// Helodrace mod settings. Each zone holds its panels as tabs, a size (width of the side
    /// zones, height of the bottom zone) and whether it is folded down to its title bar.
    /// </summary>
    public sealed class GraphModdingLayout : IExposable
    {
        public const float DefaultLeft = 300f, DefaultRight = 290f, DefaultBottom = 196f;
        public const float MinSide = 200f, MinBottom = 110f;
        public static readonly GraphDockZone[] Zones = { GraphDockZone.Left, GraphDockZone.Right, GraphDockZone.Bottom };
        private static readonly string[] ZoneNames = { "left", "right", "bottom" };

        private List<GraphPanel>[] panels = new List<GraphPanel>[3];
        private int[] tabs = new int[3];
        private float[] sizes = new float[3];
        private bool[] folded = new bool[3];

        public GraphModdingLayout() => Reset();

        /// <summary>The layout the window uses: the saved one in the mod settings.</summary>
        public static GraphModdingLayout Current
        {
            get
            {
                RaidSettings settings = HelodraceBase.Instance?.RaidOptions;
                if (settings == null) return fallback ??= new GraphModdingLayout();
                return settings.graphModdingLayout ??= new GraphModdingLayout();
            }
        }

        private static GraphModdingLayout fallback;

        /// <summary>Writes the mod settings file.</summary>
        public static void Save() => HelodraceBase.Instance?.RaidOptions?.Write();

        /// <summary>The fixed layout: parts tree left, stats right, catalog along the bottom.</summary>
        public void Reset()
        {
            panels = new[]
            {
                new List<GraphPanel> { GraphPanel.Tree },
                new List<GraphPanel> { GraphPanel.Stats },
                new List<GraphPanel> { GraphPanel.Catalog },
            };
            tabs = new int[3];
            sizes = new[] { DefaultLeft, DefaultRight, DefaultBottom };
            folded = new bool[3];
        }

        public bool IsDefault
            => Equivalent(new GraphModdingLayout());

        public bool Equivalent(GraphModdingLayout other)
        {
            for (int i = 0; i < 3; i++)
                if (!panels[i].SequenceEqual(other.panels[i]) || tabs[i] != other.tabs[i]
                    || System.Math.Abs(sizes[i] - other.sizes[i]) > 0.5f || folded[i] != other.folded[i])
                    return false;
            return true;
        }

        public IReadOnlyList<GraphPanel> Panels(GraphDockZone zone) => panels[(int)zone];

        /// <summary>The panel shown in a zone (its active tab), or null when the zone is empty.</summary>
        public GraphPanel? Active(GraphDockZone zone)
        {
            List<GraphPanel> list = panels[(int)zone];
            return list.Count == 0 ? (GraphPanel?)null : list[Tab(zone)];
        }

        public int Tab(GraphDockZone zone)
        {
            int count = panels[(int)zone].Count;
            return count == 0 ? 0 : System.Math.Max(0, System.Math.Min(count - 1, tabs[(int)zone]));
        }

        public void SetTab(GraphDockZone zone, int index) => tabs[(int)zone] = index;

        public float Size(GraphDockZone zone) => sizes[(int)zone];

        public void SetSize(GraphDockZone zone, float size) => sizes[(int)zone] = System.Math.Max(MinSize(zone), size);

        public static float MinSize(GraphDockZone zone) => zone == GraphDockZone.Bottom ? MinBottom : MinSide;

        public bool Folded(GraphDockZone zone) => folded[(int)zone];

        public void SetFolded(GraphDockZone zone, bool value) => folded[(int)zone] = value;

        public GraphDockZone ZoneOf(GraphPanel panel)
        {
            foreach (GraphDockZone zone in Zones)
                if (panels[(int)zone].Contains(panel)) return zone;
            return GraphDockZone.Left;
        }

        /// <summary>Docks <paramref name="panel"/> in <paramref name="zone"/> as its last, shown tab; the zone unfolds.</summary>
        public void Move(GraphPanel panel, GraphDockZone zone)
        {
            GraphDockZone from = ZoneOf(panel);
            if (from == zone) return;
            List<GraphPanel> source = panels[(int)from];
            int index = source.IndexOf(panel);
            source.RemoveAt(index);
            if (tabs[(int)from] >= index) tabs[(int)from] = System.Math.Max(0, tabs[(int)from] - 1);
            panels[(int)zone].Add(panel);
            tabs[(int)zone] = panels[(int)zone].Count - 1;
            folded[(int)zone] = false;
        }

        public void ExposeData()
        {
            for (int i = 0; i < 3; i++)
            {
                List<GraphPanel> list = panels[i];
                Scribe_Collections.Look(ref list, ZoneNames[i] + "Panels", LookMode.Value);
                panels[i] = list;
                Scribe_Values.Look(ref tabs[i], ZoneNames[i] + "Tab");
                Scribe_Values.Look(ref sizes[i], ZoneNames[i] + "Size", i == 0 ? DefaultLeft : i == 1 ? DefaultRight : DefaultBottom);
                Scribe_Values.Look(ref folded[i], ZoneNames[i] + "Folded");
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit) Repair();
        }

        /// <summary>Every panel docked exactly once, wherever the saved file left it.</summary>
        private void Repair()
        {
            var seen = new HashSet<GraphPanel>();
            for (int i = 0; i < 3; i++)
            {
                panels[i] = (panels[i] ?? new List<GraphPanel>()).Where(seen.Add).ToList();
                sizes[i] = System.Math.Max(MinSize(Zones[i]), sizes[i]);
            }
            var defaults = new GraphModdingLayout();
            foreach (GraphPanel panel in new[] { GraphPanel.Tree, GraphPanel.Stats, GraphPanel.Catalog })
                if (!seen.Contains(panel)) panels[(int)defaults.ZoneOf(panel)].Add(panel);
        }
    }
}
