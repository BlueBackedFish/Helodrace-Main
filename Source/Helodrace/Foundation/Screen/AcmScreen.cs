using System;
using System.Collections.Generic;
using Verse;
using Verse.Sound;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Screen effects of a running Archotech Counter Measure. The feed turns the map screen into a camera viewfinder with a
    /// recording mark, clock and signal meter; a jam hides a circle of the map or screen, or a window, like a
    /// censored picture breaking up: black pixel blocks torn sideways by digital static.
    /// <para>Effects belong to the map they were started on. They end when their time is up, when another map is shown and
    /// when a game is started, loaded or left, and they are not saved: a lasting source calls the start method again, which
    /// only refreshes a running feed. Durations are game ticks, so they stand still while paused; 0 lasts until stopped.</para>
    /// <para>Main thread only.</para>
    /// </summary>
    public static class AcmScreen
    {
        internal sealed class Jam
        {
            public int Id;
            public int UntilTick;
            public float Strength;
            public bool BlocksInput;
            /// <summary>Centre in fractions of the screen, or <see cref="Cell"/> on the map.</summary>
            public Vector2 Center;
            public IntVec3 Cell;
            public bool OnMap;
            /// <summary>In map cells, or a fraction of the screen height.</summary>
            public float Radius;
            public Window Window;
            public Type WindowType;

            public bool OnWindow => Window != null || WindowType != null;

            /// <summary>The square around the circle, in UI units.</summary>
            public Rect Bounds
            {
                get
                {
                    Vector2 center = OnMap ? Cell.ToVector3Shifted().MapToUIPosition().ToNative()
                        : new Vector2(Center.X * UI.screenWidth, Center.Y * UI.screenHeight);
                    float radius = Radius * (OnMap ? UI.CurUICellSize() : UI.screenHeight);
                    return new Rect(center.X - radius, center.Y - radius, radius * 2f, radius * 2f);
                }
            }

            public bool Contains(Vector2 point)
            {
                Rect bounds = Bounds;
                return Vector2.Distance(point, bounds.center) <= bounds.width * 0.5f;
            }

            public bool Covers(Window window) => Window != null ? Window == window : WindowType != null && WindowType.IsInstanceOfType(window);
        }

        /// <summary>Signal bars of a clear line; 0 is no signal.</summary>
        public const int MaxSignal = 4;

        internal static readonly List<Jam> Jams = new List<Jam>();
        /// <summary>The only thing the drawing and input hooks read while nothing runs.</summary>
        internal static bool Any;
        internal static int FeedStartTick;

        /// <summary>Length of the switching-on effect, in real seconds.</summary>
        internal const float PowerOnSeconds = 1.4f;
        private static double powerOnStart = double.NegativeInfinity;
        /// <summary>Real seconds since the feed was switched on with its effect.</summary>
        internal static float SincePowerOn => (float)Math.Min(Waylith.Time.RealtimeSinceStartupAsDouble - powerOnStart, 1000.0);

        private static Map map;
        private static bool feed;
        private static int feedUntilTick;
        private static int lastId;

        public static bool FeedActive => Any && Refresh() && feed;

        /// <summary>Share of the screen hidden by jams right now, from 0 to 1; a jam below full strength counts in part.</summary>
        public static float HiddenShare
        {
            get
            {
                if (!Refresh() || Jams.Count == 0) return 0f;
                const int columns = 24, rows = 14;
                float sum = 0f;
                for (int row = 0; row < rows; row++)
                    for (int column = 0; column < columns; column++)
                        sum += HiddenAt(new Vector2((column + 0.5f) / columns * UI.screenWidth, (row + 0.5f) / rows * UI.screenHeight));
                return sum / (columns * rows);
            }
        }

        /// <summary>Signal bars of the feed: all of them on a clear screen, fewer the more of it is hidden.</summary>
        public static int Signal => SignalFor(HiddenShare);

        public static int SignalFor(float hiddenShare)
            => hiddenShare >= 0.6f ? 0 : hiddenShare >= 0.35f ? 1 : hiddenShare >= 0.15f ? 2 : hiddenShare > 0f ? 3 : MaxSignal;

        /// <summary>
        /// Starts the feed, or changes the remaining time of the running one without resetting its recording time.
        /// With powerOn a feed that was off comes up like a camera being switched on, with a sound. Returns false when the
        /// map is not the one on screen.
        /// </summary>
        public static bool StartFeed(Map onMap, int durationTicks = 0, bool powerOn = false)
        {
            if (!Begin(onMap)) return false;
            if (!feed)
            {
                FeedStartTick = GenTicks.TicksGame;
                powerOnStart = powerOn ? Waylith.Time.RealtimeSinceStartupAsDouble : double.NegativeInfinity;
                if (powerOn) DefDatabase<SoundDef>.GetNamed("HD_ACM_FeedOn").PlayOneShotOnCamera();
            }
            feed = true;
            feedUntilTick = Until(durationTicks);
            return true;
        }

        public static void StopFeed()
        {
            feed = false;
            Settle();
        }

        /// <summary>
        /// Hides a circle on the map, which moves and scales with the camera and lies below the game's controls. Strength is
        /// the share of blocks drawn; 1 hides the circle completely. Returns a handle for <see cref="StopJam"/>, or 0 when
        /// the map is not the one on screen.
        /// </summary>
        public static int JamMapCircle(Map onMap, IntVec3 center, float radiusCells, float strength = 1f, int durationTicks = 0, bool blockInput = false)
            => Add(onMap, new Jam { Cell = center, OnMap = true, Radius = radiusCells }, strength, durationTicks, blockInput);

        /// <summary>
        /// Hides a circle of the screen above every window. The centre is in fractions of the screen from the top left, the
        /// radius a fraction of its height. Otherwise as <see cref="JamMapCircle"/>.
        /// </summary>
        public static int JamScreenCircle(Map onMap, Vector2 center, float radius, float strength = 1f, int durationTicks = 0, bool blockInput = false)
            => Add(onMap, new Jam { Center = center, Radius = radius }, strength, durationTicks, blockInput);

        /// <summary>Hides one open window; windows above it stay visible. The jam ends when the window closes.</summary>
        public static int JamWindow(Map onMap, Window window, float strength = 1f, int durationTicks = 0, bool blockInput = false)
            => window == null ? 0 : Add(onMap, new Jam { Window = window }, strength, durationTicks, blockInput);

        /// <summary>Hides every window of a type or derived from it, also ones opened later.</summary>
        public static int JamWindows(Map onMap, Type windowType, float strength = 1f, int durationTicks = 0, bool blockInput = false)
            => windowType == null ? 0 : Add(onMap, new Jam { WindowType = windowType }, strength, durationTicks, blockInput);

        public static bool JamActive(int handle) => Any && Refresh() && Find(handle) != null;

        public static void SetJamStrength(int handle, float strength)
        {
            Jam jam = Find(handle);
            if (jam != null) jam.Strength = Clamp01(strength);
        }

        public static void SetJamRadius(int handle, float radius)
        {
            Jam jam = Find(handle);
            if (jam != null) jam.Radius = Math.Max(radius, 0f);
        }

        public static void StopJam(int handle)
        {
            Jam jam = Find(handle);
            if (jam == null) return;
            Jams.Remove(jam);
            Settle();
        }

        public static void StopAll()
        {
            feed = false;
            Jams.Clear();
            Settle();
        }

        /// <summary>Drops what has ended; true while anything is left.</summary>
        internal static bool Refresh()
        {
            if (!Any) return false;
            if (Current.ProgramState != ProgramState.Playing || map != Verse.Find.CurrentMap)
            {
                StopAll();
                return false;
            }
            int now = GenTicks.TicksGame;
            if (feed && now >= feedUntilTick) feed = false;
            for (int i = Jams.Count - 1; i >= 0; i--)
            {
                Jam jam = Jams[i];
                if (now >= jam.UntilTick || jam.Window != null && !jam.Window.IsOpen) Jams.RemoveAt(i);
            }
            Settle();
            return Any;
        }

        private static int Add(Map onMap, Jam jam, float strength, int durationTicks, bool blockInput)
        {
            if (!Begin(onMap)) return 0;
            jam.Id = ++lastId;
            jam.Strength = Clamp01(strength);
            jam.UntilTick = Until(durationTicks);
            jam.BlocksInput = blockInput;
            Jams.Add(jam);
            return jam.Id;
        }

        private static bool Begin(Map onMap)
        {
            if (onMap == null || Current.ProgramState != ProgramState.Playing || onMap != Verse.Find.CurrentMap) return false;
            // Leftovers of another map or game must not carry over to this one.
            Refresh();
            map = onMap;
            Any = true;
            return true;
        }

        private static void Settle()
        {
            Any = feed || Jams.Count > 0;
            if (!Any) map = null;
        }

        private static float HiddenAt(Vector2 point)
        {
            float hidden = 0f;
            for (int i = 0; i < Jams.Count; i++)
            {
                Jam jam = Jams[i];
                if (jam.Strength > hidden && (jam.OnWindow ? OverWindow(jam, point) : jam.Contains(point))) hidden = jam.Strength;
            }
            return hidden;
        }

        private static bool OverWindow(Jam jam, Vector2 point)
        {
            WindowStack windows = Verse.Find.WindowStack;
            for (int i = 0; i < windows.Count; i++)
                if (jam.Covers(windows[i]) && windows[i].windowRect.ToNative().Contains(point)) return true;
            return false;
        }

        private static Jam Find(int handle)
        {
            for (int i = 0; i < Jams.Count; i++)
                if (Jams[i].Id == handle) return Jams[i];
            return null;
        }

        private static int Until(int durationTicks)
            => durationTicks <= 0 ? int.MaxValue : (int)Math.Min((long)GenTicks.TicksGame + durationTicks, int.MaxValue);

        private static float Clamp01(float value) => value > 0f ? Math.Min(value, 1f) : 0f;
    }
}
