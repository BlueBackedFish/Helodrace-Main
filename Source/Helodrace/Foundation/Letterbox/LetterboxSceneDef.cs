using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>
    /// A picture between two black bars with living pawns in it. Everything is placed in pixels of the
    /// <see cref="LetterboxStage.ArtWidth"/> x <see cref="LetterboxStage.ArtHeight"/> art canvas, so positions are read straight
    /// off the drawing and hold on every resolution and interface scale. Vectors, rectangles and colours are game types here
    /// because Verse.ParseHelper reads no others; they are converted once, at use.
    /// </summary>
    public sealed class LetterboxSceneDef : Def
    {
        /// <summary>Seconds of the bars and the picture coming in and going out.</summary>
        public float enterSeconds = 1.1f, leaveSeconds = 0.8f;
        /// <summary>The scene stays at least this long, however short its captions are.</summary>
        public float duration = 6f;
        /// <summary>Defaults that whoever opens the scene can override.</summary>
        public bool pauseGame = true, skippable = true;
        /// <summary>A sustained sound for as long as the scene is open.</summary>
        public SoundDef ambientSound;
        public List<LetterboxShake> shakes = new List<LetterboxShake>();
        public List<LetterboxJolt> jolts = new List<LetterboxJolt>();
        public List<LetterboxLayer> layers = new List<LetterboxLayer>();
        public List<LetterboxPawnSlot> slots = new List<LetterboxPawnSlot>();
        public List<LetterboxLine> lines = new List<LetterboxLine>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            foreach (LetterboxPawnSlot slot in slots)
                if (slot.cellSize <= 0f) yield return $"slot '{slot.role}' needs a positive cellSize";
            foreach (LetterboxShake shake in shakes)
                if (shake.period <= 0f) yield return "has a shake without a positive period";
            foreach (LetterboxJolt jolt in jolts)
                if (jolt.interval <= 0f || jolt.seconds <= 0f) yield return "has a jolt without a positive interval and length";
            if (duration <= 0f && lines.Count == 0) yield return "has neither a duration nor captions, so it would close at once";
            foreach (string error in LetterboxLine.Errors(lines)) yield return error;
        }
    }

    /// <summary>A steady tremor of the cabin.</summary>
    public sealed class LetterboxShake
    {
        public Vector2 amplitude;
        public float period = 1f;
    }

    /// <summary>A bump that comes at uneven times and dies away.</summary>
    public sealed class LetterboxJolt
    {
        public Vector2 amplitude;
        /// <summary>Average seconds from one bump to the next.</summary>
        public float interval = 3f;
        public float seconds = 0.5f;
    }

    /// <summary>One picture. Layers and pawns are drawn from the lowest <see cref="order"/> to the highest.</summary>
    public sealed class LetterboxLayer
    {
        /// <summary>A plain area of <see cref="color"/> when left out.</summary>
        public string texPath;
        public float order;
        /// <summary>Where on the canvas; the whole canvas when left out. A scrolling layer is cut off at its edges.</summary>
        public Rect area = new Rect(0f, 0f, LetterboxStage.ArtWidth, LetterboxStage.ArtHeight);
        /// <summary>Pixels a second to the right; the picture must join up with itself sideways.</summary>
        public float scroll;
        /// <summary>Width of one repeat of a scrolling picture; the width of the area when left out.</summary>
        public float tileWidth;
        /// <summary>How much of the cabin's shaking it takes part in: 1 for the cabin, 0 for the world outside.</summary>
        public float sway = 1f;
        /// <summary>Slow movement of its own.</summary>
        public Vector2 drift;
        public float driftPeriod = 4f;
        public Color color = Color.white;

        [Unsaved] private Texture2D texture;

        public Texture2D Texture => texture ??= texPath == null ? BaseContent.WhiteTex : ContentFinder<Texture2D>.Get(texPath);
    }

    public enum LetterboxPose : byte
    {
        /// <summary>The position is under the feet.</summary>
        Standing,
        /// <summary>The position is the seat; nothing below the hips is drawn, so something has to stand in front of the lap.</summary>
        Seated,
        /// <summary>The position is under the knees.</summary>
        Kneeling,
        /// <summary>The position is under the middle of the lying body.</summary>
        Lying,
    }

    public enum LetterboxHold : byte
    {
        /// <summary>Upright when seated, none when lying, carried otherwise.</summary>
        Default,
        None,
        /// <summary>Muzzle down, as the game draws a drafted pawn.</summary>
        Carried,
        Aimed,
        /// <summary>Muzzle up before the shoulder. Handguns and melee weapons stay put away.</summary>
        Upright,
    }

    /// <summary>A place for one pawn.</summary>
    public sealed class LetterboxPawnSlot
    {
        /// <summary>The name under which a pawn is cast here. Several slots may share one.</summary>
        public string role;
        public float order;
        public Vector2 position;
        /// <summary>Canvas pixels of one map cell; an adult Helod stands a little under one cell tall.</summary>
        public float cellSize = 300f;
        public Rot4 facing = Rot4.South;
        public LetterboxPose pose;
        public LetterboxHold hold;
        /// <summary>Moves and turns the weapon from where the hold puts it: cells, and degrees clockwise.</summary>
        public Vector2 weaponOffset;
        public float weaponAngle;
        public float sway = 1f;
        /// <summary>Light of the scene on the pawn and the weapon.</summary>
        public Color color = Color.white;
    }

    public sealed class LetterboxLine
    {
        /// <summary>Ends the scene when given as a <c>next</c>.</summary>
        public const string End = "end";

        /// <summary>Only needed to be jumped to.</summary>
        public string id;
        /// <summary>Role of the pawn who speaks. The line is left out when nobody plays it.</summary>
        public string speaker;
        /// <summary>Name shown instead of the pawn's, for a voice that is not in the picture.</summary>
        [MustTranslate] public string speakerLabel;
        /// <summary>
        /// May name the cast by role in capitals, as in <c>{DRIVER_labelShort}</c>, and whatever the opener passed as arguments.
        /// </summary>
        [MustTranslate] public string text;
        /// <summary>Seconds on screen; by the length of the text when left out. A line with choices waits for an answer.</summary>
        public float seconds;
        public List<LetterboxChoice> choices = new List<LetterboxChoice>();
        /// <summary>Line to go on with; the following one when left out.</summary>
        public string next;

        internal static IEnumerable<string> Errors(List<LetterboxLine> lines)
        {
            var ids = new HashSet<string>(lines.Where(line => line.id != null).Select(line => line.id)) { End };
            foreach (LetterboxLine line in lines)
            {
                if (line.text.NullOrEmpty()) yield return "has a caption without text";
                if (line.next != null && !ids.Contains(line.next)) yield return $"caption goes on to the unknown line '{line.next}'";
                foreach (LetterboxChoice choice in line.choices)
                {
                    if (choice.label.NullOrEmpty()) yield return "has a choice without a label";
                    if (choice.next != null && !ids.Contains(choice.next)) yield return $"choice '{choice.id}' goes on to the unknown line '{choice.next}'";
                }
            }
        }
    }

    public sealed class LetterboxChoice
    {
        /// <summary>Reported in <see cref="LetterboxResult.Choices"/>.</summary>
        public string id;
        [MustTranslate] public string label;
        /// <summary>Line to go on with; what follows the asking line when left out.</summary>
        public string next;
        /// <summary>Greys the choice out and explains why. Set by code.</summary>
        [Unsaved] public string disabledReason;
        /// <summary>Run at the moment of choosing, before the scene goes on. Set by code.</summary>
        [Unsaved] public Action onChosen;
    }
}
