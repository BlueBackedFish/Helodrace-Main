using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>Entry point for everything that wants to show a letterboxed scene.</summary>
    public static class LetterboxScenes
    {
        private static Window_Letterbox Current => Find.WindowStack?.WindowOfType<Window_Letterbox>();

        public static bool IsOpen => Current != null;

        /// <summary>
        /// Shows the scene, or lines it up behind the one now open. <see cref="LetterboxRequest.OnFinished"/> is called exactly
        /// once, after the window has closed and the game's speed is back to what it was.
        /// </summary>
        public static void Open(LetterboxRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Window_Letterbox open = Current;
            if (open != null) open.Enqueue(request);
            else Find.WindowStack.Add(new Window_Letterbox(request));
        }

        /// <summary>Lets the open scene fade out now, reported as <see cref="LetterboxEnd.Closed"/>.</summary>
        public static void Close() => Current?.Leave(LetterboxEnd.Closed);
    }

    /// <summary>What to show, with whom, and whom to tell. Everything but the scene is optional.</summary>
    public sealed class LetterboxRequest
    {
        private readonly Dictionary<string, List<Pawn>> cast = new Dictionary<string, List<Pawn>>();
        private readonly List<Pawn> anyone = new List<Pawn>();

        public LetterboxRequest(LetterboxSceneDef scene) => Scene = scene ?? throw new ArgumentNullException(nameof(scene));

        public LetterboxSceneDef Scene { get; }

        /// <summary>Overrides of the scene's own settings.</summary>
        public bool? PauseGame, Skippable;

        /// <summary>Captions instead of the scene's own. An empty list shows none.</summary>
        public List<LetterboxLine> Lines;

        /// <summary>Arguments for the captions, made with <c>value.Named("NAME")</c>.</summary>
        public List<NamedArgument> Arguments = new List<NamedArgument>();

        public Action<LetterboxResult> OnFinished;

        /// <summary>Puts pawns in the slots of a role, in slot order. Pawns beyond the last slot are not shown.</summary>
        public LetterboxRequest Cast(string role, params Pawn[] pawns) => Cast(role, (IEnumerable<Pawn>)pawns);

        public LetterboxRequest Cast(string role, IEnumerable<Pawn> pawns)
        {
            if (!cast.TryGetValue(role, out List<Pawn> list)) cast[role] = list = new List<Pawn>();
            list.AddRange(pawns.Where(Showable));
            return this;
        }

        /// <summary>Puts pawns in whatever slots are still free once the roles are filled.</summary>
        public LetterboxRequest CastAnyone(IEnumerable<Pawn> pawns)
        {
            anyone.AddRange(pawns.Where(Showable));
            return this;
        }

        /// <summary>Adds a caption, replacing the scene's own captions.</summary>
        public LetterboxRequest Say(string speakerRole, string text, params LetterboxChoice[] choices)
        {
            Lines ??= new List<LetterboxLine>();
            Lines.Add(new LetterboxLine { speaker = speakerRole, text = text, choices = choices.ToList() });
            return this;
        }

        private static bool Showable(Pawn pawn) => pawn != null && !pawn.Discarded && pawn.RaceProps.Humanlike;

        /// <summary>The pawn of each slot, null where nobody is left to fill it. Nobody appears twice.</summary>
        internal Pawn[] FillSlots()
        {
            var filled = new Pawn[Scene.slots.Count];
            var shown = new HashSet<Pawn>();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < filled.Length; i++)
                {
                    if (filled[i] != null) continue;
                    List<Pawn> from = pass == 1 ? anyone : Scene.slots[i].role != null && cast.TryGetValue(Scene.slots[i].role, out List<Pawn> own) ? own : null;
                    Pawn next = from?.FirstOrDefault(pawn => !shown.Contains(pawn));
                    if (next == null) continue;
                    filled[i] = next;
                    shown.Add(next);
                }
            return filled;
        }
    }

    public enum LetterboxEnd : byte
    {
        /// <summary>Ran to its end.</summary>
        Completed,
        /// <summary>The player skipped the rest.</summary>
        Skipped,
        /// <summary>Closed by code, or by the game closing its windows.</summary>
        Closed,
    }

    public sealed class LetterboxResult
    {
        internal LetterboxResult(LetterboxSceneDef scene, LetterboxEnd end, List<string> choices)
        {
            Scene = scene;
            End = end;
            Choices = choices;
        }

        public LetterboxSceneDef Scene { get; }
        public LetterboxEnd End { get; }
        /// <summary>Ids of the choices made, in order.</summary>
        public IReadOnlyList<string> Choices { get; }
        public string LastChoice => Choices.Count == 0 ? null : Choices[Choices.Count - 1];
    }

    /// <summary>The scenes that come with the frame. Role names are listed in Defs/Foundation/LetterboxScenes.xml.</summary>
    [DefOf]
    public static class LetterboxSceneDefOf
    {
        public static LetterboxSceneDef HD_Letterbox_Helicopter;
        public static LetterboxSceneDef HD_Letterbox_Vehicle;
        public static LetterboxSceneDef HD_Letterbox_Standoff;

        static LetterboxSceneDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(LetterboxSceneDefOf));
    }
}
