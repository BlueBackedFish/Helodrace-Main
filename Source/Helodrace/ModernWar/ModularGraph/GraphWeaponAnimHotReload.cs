using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Dev mode only: watches the mod's animation Def files and the editor's preview request, so clips saved
    /// from Tools/GraphAnimEditor show on the map without restarting. See Docs/ModularWeapon_GraphAnimEditor.md.
    /// </summary>
    public sealed class GameComponent_GraphWeaponAnimHotReload : GameComponent
    {
        public const string AnimationFolder = "Defs/ModernWar/ModularGraph/Animations";
        private const double PollSeconds = 0.5;

        private static readonly Dictionary<string, DateTime> fileTimes = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, List<string>> fileDefs = new Dictionary<string, List<string>>();
        private static DateTime requestTime;
        private static bool scanned;
        private double nextPoll;

        public GameComponent_GraphWeaponAnimHotReload(Game game) { }

        /// <summary>The file the editor writes to ask for a preview: defName, then <c>loop</c> or <c>once</c>.</summary>
        public static string RequestPath => Path.Combine(GenFilePaths.SaveDataFolderPath, "Helodrace", "GraphAnimLive.txt");

        public static string Folder
        {
            get
            {
                string root = HelodraceBase.Instance?.Content?.RootDir;
                return root == null ? null : Path.Combine(root, AnimationFolder);
            }
        }

        public override void GameComponentUpdate()
        {
            if (!Prefs.DevMode) return;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            if (now < nextPoll) return;
            nextPoll = now + PollSeconds;
            try
            {
                ScanDefs();
                ScanRequest();
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[Helodrace] Graph animation hot reload failed: " + e, 0x48474152);
            }
        }

        private static void ScanDefs()
        {
            string folder = Folder;
            if (folder == null || !Directory.Exists(folder)) return;
            foreach (string path in Directory.GetFiles(folder, "*.xml"))
            {
                DateTime time = File.GetLastWriteTimeUtc(path);
                if (fileTimes.TryGetValue(path, out DateTime known) && known == time) continue;
                fileTimes[path] = time;
                // The first scan only notes the files the game loaded at startup.
                if (scanned) Reload(path);
            }
            scanned = true;
        }

        private static void Reload(string path)
        {
            var doc = new XmlDocument();
            try { doc.Load(path); }
            catch (Exception e)
            {
                // The editor may still be writing; the next change of the file retries.
                Log.Warning("[Helodrace] Could not read " + path + ": " + e.Message);
                return;
            }
            var defs = new List<GraphWeaponAnimDef>();
            string typeName = typeof(GraphWeaponAnimDef).FullName;
            foreach (XmlNode node in doc.DocumentElement.ChildNodes)
            {
                if (!(node is XmlElement) || node.Name != typeName) continue;
                GraphWeaponAnimDef def = DirectXmlToObject.ObjectFromXml<GraphWeaponAnimDef>(node, false);
                if (def == null || def.defName.NullOrEmpty()) continue;
                def.PostLoad();
                foreach (string error in def.ConfigErrors()) Log.Warning("[Helodrace] " + def.defName + ": " + error);
                defs.Add(def);
            }
            var names = new List<string>();
            foreach (GraphWeaponAnimDef def in defs) names.Add(def.defName);
            var removed = new List<string>();
            if (fileDefs.TryGetValue(path, out List<string> before))
                foreach (string name in before)
                    if (!names.Contains(name)) removed.Add(name);
            fileDefs[path] = names;
            GraphWeaponAnimLibrary.Replace(defs, removed);
            Log.Message("[Helodrace] Reloaded " + defs.Count + " graph weapon animations from " + Path.GetFileName(path));
        }

        private static void ScanRequest()
        {
            string path = RequestPath;
            if (!File.Exists(path)) return;
            DateTime time = File.GetLastWriteTimeUtc(path);
            if (time == requestTime) return;
            bool first = requestTime == default;
            requestTime = time;
            // A request left over from an earlier session is not replayed.
            if (first && (DateTime.UtcNow - time).TotalSeconds > 10) return;
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0) return;
            string name = lines[0].Trim();
            bool loop = lines.Length < 2 || lines[1].Trim() != "once";
            if (name == "stop")
            {
                foreach (CompGraphModularWeapon comp in Targets(null)) GraphWeaponAnimPlayer.Stop(comp);
                return;
            }
            GraphWeaponAnimDef def = GraphWeaponAnimLibrary.Named(name);
            if (def == null)
            {
                Log.Warning("[Helodrace] Preview request for unknown graph animation " + name);
                return;
            }
            int count = 0;
            foreach (CompGraphModularWeapon comp in Targets(def))
            {
                GraphWeaponAnimPlayer.Preview(comp, def, loop);
                count++;
            }
            if (count == 0) Log.Message("[Helodrace] No drafted pawn holds a rifle for " + name + "; select one and draft it.");
        }

        /// <summary>Selected pawns' graph rifles, or every graph rifle held on the current map when none is selected.</summary>
        internal static IEnumerable<CompGraphModularWeapon> Targets(GraphWeaponAnimDef def)
        {
            Map map = Find.CurrentMap;
            if (map == null) yield break;
            bool anySelected = false;
            foreach (object selected in Find.Selector.SelectedObjects)
                if (selected is Pawn) anySelected = true;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (anySelected && !Find.Selector.IsSelected(pawn)) continue;
                CompGraphModularWeapon comp = pawn.equipment?.Primary?.TryGetComp<CompGraphModularWeapon>();
                if (comp?.Frame == null || def != null && !def.Fits(comp.Frame, comp.Assembly)) continue;
                yield return comp;
            }
        }
    }

    public static class GraphWeaponAnimDebugActions
    {
        // Developer tools only; not player-facing text.
        [DebugAction("Helodrace", "Preview graph weapon animation...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void Preview()
        {
            var options = new List<FloatMenuOption>();
            foreach (GraphWeaponAnimDef def in GraphWeaponAnimLibrary.All)
            {
                GraphWeaponAnimDef clip = def;
                options.Add(new FloatMenuOption(def.defName + " (" + def.kind + ")", () =>
                {
                    foreach (CompGraphModularWeapon comp in GameComponent_GraphWeaponAnimHotReload.Targets(clip))
                        GraphWeaponAnimPlayer.Preview(comp, clip, true);
                }));
            }
            if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
        }

        [DebugAction("Helodrace", "Stop graph weapon animations", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void StopAll()
        {
            foreach (CompGraphModularWeapon comp in GameComponent_GraphWeaponAnimHotReload.Targets(null))
                GraphWeaponAnimPlayer.Stop(comp);
        }
    }
}
