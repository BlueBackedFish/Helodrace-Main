using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>
    /// A patch of map seen from above between two black bars: terrain, props and living pawns laid out by the cell. Positions are
    /// cells from the middle of the picture, x to the east and y to the north, and hold on every resolution and interface scale.
    /// Vectors, rectangles and colours are game types here because Verse.ParseHelper reads no others; they are converted at use.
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
        /// <summary>
        /// Canvas pixels of one cell. Every screen shows <see cref="LetterboxStage.SafeWidth"/> x <see cref="LetterboxStage.SafeHeight"/>
        /// of them, which at 80 is 24 x 10 cells; wide screens show up to 29 cells across.
        /// </summary>
        public float cellSize = 80f;
        /// <summary>Cells a second at which the camera travels east, west if negative. Ground and props stay behind.</summary>
        public float travel;
        /// <summary>A travelling scene meets its props again after this many cells.</summary>
        public float loopLength = 40f;
        public List<LetterboxShake> shakes = new List<LetterboxShake>();
        public List<LetterboxJolt> jolts = new List<LetterboxJolt>();
        /// <summary>From the lowest to the topmost.</summary>
        public List<LetterboxGround> ground = new List<LetterboxGround>();
        public List<LetterboxProp> props = new List<LetterboxProp>();
        public List<LetterboxPuffs> puffs = new List<LetterboxPuffs>();
        public List<LetterboxPawnSlot> slots = new List<LetterboxPawnSlot>();
        public List<LetterboxLine> lines = new List<LetterboxLine>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (cellSize <= 0f) yield return "needs a positive cellSize";
            if (travel != 0f && loopLength * cellSize < LetterboxStage.ArtWidth) yield return "has a loopLength shorter than the picture is wide";
            foreach (LetterboxGround patch in ground)
                if (patch.terrain == null) yield return "has ground without terrain";
            foreach (LetterboxProp prop in props)
            {
                if (prop.def == null && prop.frames.Count == 0) yield return "has a prop with neither def nor frames";
                if (prop.def == null && prop.size <= 0f) yield return $"prop {prop.frames.FirstOrDefault()} needs a size";
                if (prop.count < 1) yield return "has a prop with a count below one";
            }
            foreach (LetterboxPuffs puff in puffs)
                if (puff.texPath.NullOrEmpty() || puff.every <= 0f || puff.life <= 0f) yield return "has puffs without texPath or a positive every and life";
            foreach (LetterboxShake shake in shakes)
                if (shake.period <= 0f) yield return "has a shake without a positive period";
            foreach (LetterboxJolt jolt in jolts)
                if (jolt.interval <= 0f || jolt.seconds <= 0f) yield return "has a jolt without a positive interval and length";
            if (duration <= 0f && lines.Count == 0) yield return "has neither a duration nor captions, so it would close at once";
            foreach (string error in LetterboxLine.Errors(lines)) yield return error;
        }
    }

    /// <summary>A steady tremor of whatever has <c>sway</c>, in cells.</summary>
    public sealed class LetterboxShake
    {
        public Vector2 amplitude;
        public float period = 1f;
    }

    /// <summary>A bump that comes at uneven times and dies away, in cells.</summary>
    public sealed class LetterboxJolt
    {
        public Vector2 amplitude;
        /// <summary>Average seconds from one bump to the next.</summary>
        public float interval = 3f;
        public float seconds = 0.5f;
    }

    public sealed class LetterboxGround
    {
        public TerrainDef terrain;
        /// <summary>South-west corner and size in cells; everywhere when left out.</summary>
        public Rect area = new Rect(-60f, -30f, 120f, 60f);
        /// <summary>Cells over which the edge gives way to what lies below.</summary>
        public float fade = 0.5f;
    }

    /// <summary>A thing, or a row or scattering of them.</summary>
    public sealed class LetterboxProp
    {
        /// <summary>Drawn as this thing looks on a map. A row of linked things such as barricades joins up.</summary>
        public ThingDef def;
        public ThingDef stuff;
        /// <summary>Pictures to show in turn instead of a def.</summary>
        public List<string> frames = new List<string>();
        public float frameSeconds = 0.05f;
        /// <summary>Low to high; things of equal order are drawn from north to south. Pawns stand at 20.</summary>
        public float order = 10f;
        public Vector2 at;
        /// <summary>For things that look different from each side.</summary>
        public Rot4 facing = Rot4.South;
        /// <summary>Cells across; the def's own size when left out.</summary>
        public float size;
        /// <summary>Degrees clockwise.</summary>
        public float angle;
        /// <summary>Mirrored to face west.</summary>
        public bool flip;
        public int count = 1;
        /// <summary>From one of the row to the next.</summary>
        public Vector2 step = new Vector2(1f, 0f);
        /// <summary>Spreads the count over this area instead, south-west corner and size in cells.</summary>
        public Rect scatter;
        /// <summary>Goes along with the camera instead of staying behind.</summary>
        public bool travels;
        /// <summary>Share in the shaking.</summary>
        public float sway;
        public Color color = Color.white;
    }

    /// <summary>Dust or smoke that keeps rising from one spot.</summary>
    public sealed class LetterboxPuffs
    {
        public string texPath;
        public float order = 15f;
        public Vector2 at;
        /// <summary>How far from the spot a puff may start.</summary>
        public Vector2 spread;
        /// <summary>Seconds between puffs, and until one is gone.</summary>
        public float every = 0.15f, life = 1.5f;
        /// <summary>Cells across at first and at last.</summary>
        public float size = 0.6f, grownSize = 2f;
        /// <summary>Cells a second. A puff also stays behind when the camera travels.</summary>
        public Vector2 speed;
        /// <summary>Cells a second away from the spot.</summary>
        public float outward;
        public Color color = Color.white;
    }

    public enum LetterboxHold : byte
    {
        /// <summary>Muzzle down, as the game draws a drafted pawn.</summary>
        Carried,
        /// <summary>Pointed the way the pawn faces.</summary>
        Aimed,
        None,
    }

    /// <summary>A place for one pawn.</summary>
    public sealed class LetterboxPawnSlot
    {
        /// <summary>The name under which a pawn is cast here. Several slots may share one.</summary>
        public string role;
        /// <summary>Inside a vehicle: not drawn on the map, but can speak.</summary>
        public bool aboard;
        public float order = 20f;
        /// <summary>The middle of the pawn's cell.</summary>
        public Vector2 at;
        public Rot4 facing = Rot4.South;
        public LetterboxHold hold;
        /// <summary>Moves and turns the weapon from where the hold puts it: cells, and degrees clockwise.</summary>
        public Vector2 weaponOffset;
        public float weaponAngle;
        /// <summary>Goes along with the camera instead of staying behind.</summary>
        public bool travels;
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
