using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Plays <see cref="GraphWeaponAnimDef"/> clips on equipped graph rifles. Reloads follow the reload in progress
    /// (Helodrace personal magazines, or Combat Extended's reload job), idles play while the holder stands drafted,
    /// and anything else can start a clip through <see cref="Play(CompGraphModularWeapon, GraphAnimKind, GraphStoppage, float)"/>.
    /// </summary>
    public static class GraphWeaponAnimPlayer
    {
        private enum Driver
        {
            /// <summary>Runs on game time for its own length (or the length asked for).</summary>
            Timed,
            /// <summary>Runs on real time, so it plays while the game is paused (dev preview).</summary>
            Realtime,
            /// <summary>Follows a Helodrace personal magazine's reload progress.</summary>
            PersonalReload,
            /// <summary>Follows Combat Extended's reload job.</summary>
            JobReload,
            /// <summary>Follows an underbarrel grenade launcher's reload progress.</summary>
            LauncherReload,
            /// <summary>Follows the reload job of a grenade launcher (M79, M32).</summary>
            GrenadeReload,
        }

        private sealed class State
        {
            public GraphWeaponAnimDef def;
            public Driver driver;
            public double start;
            public float duration;
            public bool loop;
            public float lastTime = -1f;
            public int lastStepIndex = -1;
            public bool clipRemaining;
            public bool clipEmpty;
            public Job job;
            public int jobTicks;
            public double nextIdle = -1;
            /// <summary>An idle played since the holder last stood calm: the next waits the longer cooldown.</summary>
            public bool idled;
            public bool draftKnown;
            public bool wasDrafted;
            public readonly GraphAnimSample sample = new GraphAnimSample();
        }

        private static readonly ConditionalWeakTable<CompGraphModularWeapon, State> states = new ConditionalWeakTable<CompGraphModularWeapon, State>();
        private static readonly List<GraphWeaponAnimDef> candidates = new List<GraphWeaponAnimDef>();
        private static readonly Random random = new Random();

        /// <summary>A clip reached one of its events (after sounds are played).</summary>
        public static event Action<CompGraphModularWeapon, GraphWeaponAnimDef, GraphAnimEvent> EventFired;

        private static double GameSeconds => Find.TickManager.TicksGame / 60.0;

        /// <summary>Starts the best clip of a kind; returns false when the rifle has none.</summary>
        public static bool Play(CompGraphModularWeapon comp, GraphAnimKind kind, GraphStoppage stoppage = GraphStoppage.None, float seconds = 0f)
        {
            GraphWeaponAnimDef def = Choose(comp, kind, GraphAnimVariant.Any, stoppage);
            if (def == null) return false;
            Play(comp, def, seconds);
            return true;
        }

        /// <summary>Plays a clip on game time, stretched to <paramref name="seconds"/> when that is positive.</summary>
        public static void Play(CompGraphModularWeapon comp, GraphWeaponAnimDef def, float seconds = 0f)
            => Start(comp, def, Driver.Timed, seconds > 0f ? seconds : def.length, def.loop);

        /// <summary>Dev preview: plays a clip on real time, looping until <see cref="Stop"/>.</summary>
        public static void Preview(CompGraphModularWeapon comp, GraphWeaponAnimDef def, bool loop)
            => Start(comp, def, Driver.Realtime, def.length, loop);

        public static void Stop(CompGraphModularWeapon comp)
        {
            if (states.TryGetValue(comp, out State state)) state.def = null;
        }

        /// <summary>The clip playing on a rifle, if any.</summary>
        public static GraphWeaponAnimDef Playing(CompGraphModularWeapon comp)
            => states.TryGetValue(comp, out State state) ? state.def : null;

        private static State Start(CompGraphModularWeapon comp, GraphWeaponAnimDef def, Driver driver, float duration, bool loop)
        {
            State state = states.GetOrCreateValue(comp);
            state.def = def;
            state.driver = driver;
            state.start = driver == Driver.Realtime ? Waylith.Time.RealtimeSinceStartupAsDouble : GameSeconds;
            state.duration = Math.Max(0.01f, duration);
            state.loop = loop;
            state.lastTime = -1f;
            state.lastStepIndex = -1;
            state.clipRemaining = false;
            state.clipEmpty = false;
            state.job = null;
            return state;
        }

        /// <summary>A clip of <paramref name="kind"/> for the assembled rifle: prefers part-specific clips, then exact variant/stoppage.</summary>
        public static GraphWeaponAnimDef Choose(CompGraphModularWeapon comp, GraphAnimKind kind, GraphAnimVariant variant, GraphStoppage stoppage)
            => Choose(comp?.Frame, comp?.Assembly, kind, variant, stoppage);

        /// <summary>A clip of <paramref name="kind"/> for the frame: the variant or stoppage asked for, else a general one.</summary>
        public static GraphWeaponAnimDef Choose(GraphWeaponFrameDef frame, GraphAnimKind kind, GraphAnimVariant variant, GraphStoppage stoppage)
            => Choose(frame, null, kind, variant, stoppage);

        private static GraphWeaponAnimDef Choose(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly, GraphAnimKind kind, GraphAnimVariant variant, GraphStoppage stoppage)
        {
            candidates.Clear();
            foreach (GraphWeaponAnimDef def in GraphWeaponAnimLibrary.All)
            {
                if (def.kind != kind || !def.Fits(frame, assembly)) continue;
                if (kind == GraphAnimKind.Reload && def.variant != GraphAnimVariant.Any && def.variant != variant && variant != GraphAnimVariant.Any) continue;
                if (kind == GraphAnimKind.ClearStoppage && def.stoppage != GraphStoppage.None && def.stoppage != stoppage && stoppage != GraphStoppage.None) continue;
                candidates.Add(def);
            }
            if (candidates.Count == 0) return null;
            // Prefer part-specific clips (e.g. Banshee MkGs angled Glock magwell reloads) over general frame clips.
            if (candidates.Exists(def => def.requiredParts.Count > 0))
                candidates.RemoveAll(def => def.requiredParts.Count == 0);
            // Prefer the clips made for this variant or stoppage over the general ones; among them, pick by weight
            // (a tactical reload may keep the old magazine or drop it).
            if ((kind == GraphAnimKind.Reload || kind == GraphAnimKind.ClearStoppage) && candidates.Exists(def => Exact(def, kind, variant, stoppage)))
                candidates.RemoveAll(def => !Exact(def, kind, variant, stoppage));
            float total = 0f;
            foreach (GraphWeaponAnimDef def in candidates) total += Math.Max(0f, def.weight);
            float pick = (float)random.NextDouble() * total;
            foreach (GraphWeaponAnimDef def in candidates)
            {
                pick -= Math.Max(0f, def.weight);
                if (pick <= 0f) return def;
            }
            return candidates[candidates.Count - 1];
        }

        private static bool Exact(GraphWeaponAnimDef def, GraphAnimKind kind, GraphAnimVariant variant, GraphStoppage stoppage)
            => kind == GraphAnimKind.Reload ? def.variant == variant : def.stoppage == stoppage;

        /// <summary>Which reload fits the rifle: an empty one when the carrier is locked back or nothing is left to chamber.</summary>
        private static GraphAnimVariant ReloadVariant(CompGraphModularWeapon comp, int? rounds)
            => comp.BoltHold.HeldOpen || rounds <= 0 ? GraphAnimVariant.Empty : GraphAnimVariant.Tactical;

        /// <summary>
        /// Advances the rifle's clip and returns its pose for this frame, or null when nothing plays.
        /// Called once per draw of an equipped rifle.
        /// </summary>
        public static GraphAnimSample Sample(CompGraphModularWeapon comp, Thing equipment)
        {
            if (comp.Frame == null) return null;
            Pawn pawn = (equipment.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            State state = states.GetOrCreateValue(comp);
            UpdateTriggers(comp, equipment, pawn, state);
            if (state.def == null) return null;
            // A hot reload replaces the clip object; follow it by name.
            state.def = GraphWeaponAnimLibrary.Named(state.def.defName);
            if (state.def == null) return null;

            float time;
            double elapsed;
            switch (state.driver)
            {
                case Driver.PersonalReload:
                {
                    CompPersonalMagazine mag = equipment.TryGetComp<CompPersonalMagazine>();
                    if (mag != null && state.def.perRound && mag.LoadsOneAtATime)
                    {
                        if (state.lastStepIndex != mag.ReloadStepIndex)
                        {
                            state.lastStepIndex = mag.ReloadStepIndex;
                            state.lastTime = -1f;
                        }
                        float step = mag.StepReloadProgress;
                        float a = mag.IsFirstReloadStep ? 0f : state.def.loopStart;
                        float end = state.def.loopEnd > state.def.loopStart ? state.def.loopEnd : state.def.length;
                        float b = mag.IsLastReloadStep ? state.def.length : end;
                        time = a + step * (b - a);
                    }
                    else
                        time = (mag?.ReloadProgress ?? 1f) * state.def.length;
                    break;
                }
                case Driver.LauncherReload:
                    time = (comp.Launcher?.ReloadProgress ?? 1f) * state.def.length;
                    break;
                case Driver.GrenadeReload:
                    CompM79Launcher grenades = equipment.TryGetComp<CompM79Launcher>();
                    time = grenades.ReloadClipTime(state.def);
                    // Each round plays the loop again: finish the last pass, then start over without the opening's events.
                    if (state.def.perRound && state.lastStepIndex != grenades.ReloadStep)
                    {
                        if (state.lastStepIndex >= 0)
                        {
                            FireEvents(comp, pawn, state, state.def.loopEnd > state.def.loopStart ? state.def.loopEnd : state.def.length);
                            state.lastTime = Math.Min(state.def.loopStart, time);
                        }
                        state.lastStepIndex = grenades.ReloadStep;
                    }
                    break;
                case Driver.JobReload:
                    float progress = state.jobTicks <= 0 ? 1f
                        : (float)((GameSeconds - state.start) * 60.0 / state.jobTicks);
                    time = Math.Min(progress, 1f) * state.def.length;
                    break;
                default:
                    elapsed = (state.driver == Driver.Realtime ? Waylith.Time.RealtimeSinceStartupAsDouble : GameSeconds) - state.start;
                    float scaled = (float)(elapsed / state.duration) * state.def.length;
                    if (state.loop) time = scaled % state.def.length;
                    else if (scaled >= state.def.length)
                    {
                        FireEvents(comp, pawn, state, state.def.length + 1f);
                        state.def = null;
                        return null;
                    }
                    else time = scaled;
                    break;
            }
            FireEvents(comp, pawn, state, time);
            Evaluate(state.def, time, state.sample);
            state.sample.roundRemaining = state.clipRemaining;
            state.sample.roundEmpty = state.clipEmpty;
            return state.sample;
        }

        private static void UpdateTriggers(CompGraphModularWeapon comp, Thing equipment, Pawn pawn, State state)
        {
            bool preview = state.def != null && state.driver == Driver.Realtime;
            // Reload from a Helodrace personal magazine.
            CompPersonalMagazine magazine = equipment.TryGetComp<CompPersonalMagazine>();
            if (magazine != null && magazine.Reloading)
            {
                GraphAnimKind kind = magazine.LoadingSecondary ? GraphAnimKind.ChamberLoad : GraphAnimKind.Reload;
                if (state.def != null && state.driver == Driver.PersonalReload && state.def.kind != kind) state.def = null;
                if (state.def == null || state.driver != Driver.PersonalReload)
                {
                    GraphWeaponAnimDef def = Choose(comp, kind, ReloadVariant(comp, magazine.RemovedMagazineRounds.HasValue ? magazine.ReloadStartRounds : magazine.Rounds), GraphStoppage.None);
                    if (def != null && !preview) Start(comp, def, Driver.PersonalReload, def.length, false);
                }
                return;
            }
            if (state.def != null && state.driver == Driver.PersonalReload) state.def = null;

            // Reload of a grenade launcher from the inventory (M79, M32).
            CompM79Launcher grenadeLauncher = equipment.TryGetComp<CompM79Launcher>();
            if (grenadeLauncher != null && grenadeLauncher.Reloading)
            {
                if (!preview && (state.def == null || state.driver != Driver.GrenadeReload))
                {
                    GraphWeaponAnimDef def = Choose(comp, GraphAnimKind.Reload, ReloadVariant(comp, grenadeLauncher.Rounds), GraphStoppage.None);
                    if (def != null) Start(comp, def, Driver.GrenadeReload, def.length, false);
                }
                return;
            }
            if (state.def != null && state.driver == Driver.GrenadeReload) state.def = null;

            // Reload by Combat Extended's job (matched by name so Main does not depend on CE).
            JobDriver driver = pawn?.jobs?.curDriver;
            bool jobReload = driver != null && driver.GetType().Name == "JobDriver_Reload" && pawn.equipment?.Primary == equipment;
            if (jobReload)
            {
                if (!preview && (state.def == null || state.driver != Driver.JobReload || state.job != driver.job))
                {
                    GraphWeaponAnimDef def = Choose(comp, GraphAnimKind.Reload, ReloadVariant(comp, comp.LoadedRounds), GraphStoppage.None);
                    if (def != null)
                    {
                        Start(comp, def, Driver.JobReload, def.length, false);
                        state.job = driver.job;
                        // The reload toil waits; its remaining ticks when first seen give the length.
                        state.jobTicks = driver.ticksLeftThisToil > 0 ? driver.ticksLeftThisToil : (int)(def.length * 60f);
                    }
                }
                return;
            }
            if (state.def != null && state.driver == Driver.JobReload) state.def = null;

            // Reload of an installed underbarrel grenade launcher (M203).
            CompModularUnderbarrelLauncher launcher = comp.Launcher;
            if (launcher != null && launcher.Reloading)
            {
                if (!preview && (state.def == null || state.driver != Driver.LauncherReload))
                {
                    GraphWeaponAnimDef def = Choose(comp, GraphAnimKind.LauncherReload, GraphAnimVariant.Any, GraphStoppage.None);
                    if (def != null) Start(comp, def, Driver.LauncherReload, def.length, false);
                }
                return;
            }
            if (state.def != null && state.driver == Driver.LauncherReload) state.def = null;

            bool drafted = pawn != null && pawn.Drafted;
            bool justDrafted = state.draftKnown && !state.wasDrafted && drafted;
            state.wasDrafted = drafted;
            state.draftKnown = true;
            if (justDrafted && !preview && state.def == null && (comp.LoadedRounds == null || comp.LoadedRounds > 0))
            {
                GraphWeaponAnimDef draft = Choose(comp, GraphAnimKind.Draft, GraphAnimVariant.Any, GraphStoppage.None);
                if (draft != null)
                {
                    Start(comp, draft, Driver.Timed, draft.length, false);
                    return;
                }
            }

            // Idle checks (chamber, magazine, inspection) while standing drafted and waiting: never while aiming,
            // moving, doing another job or in a mental state, and not on a rifle locked open (it waits for its reload).
            bool aiming = pawn?.stances?.curStance is Stance_Busy;
            bool calm = pawn != null && pawn.Drafted && !aiming && !(pawn.pather?.Moving ?? false) && !comp.BoltHold.HeldOpen
                && pawn.CurJobDef == JobDefOf.Wait_Combat && !pawn.InMentalState && !pawn.Downed;
            if (state.def != null && state.driver == Driver.Timed && state.def.kind == GraphAnimKind.Idle && !calm)
                state.def = null;
            if (!calm)
            {
                state.nextIdle = -1;
                state.idled = false;
                return;
            }
            if (state.def != null) return;
            double now = GameSeconds;
            // First check 4-10 s after settling, then 12-30 s apart (game time).
            if (state.nextIdle < 0) state.nextIdle = now + (state.idled ? 12.0 + random.NextDouble() * 18.0 : 4.0 + random.NextDouble() * 6.0);
            else if (now >= state.nextIdle)
            {
                state.nextIdle = -1;
                state.idled = true;
                GraphWeaponAnimDef idle = Choose(comp, GraphAnimKind.Idle, GraphAnimVariant.Any, GraphStoppage.None);
                if (idle != null) Start(comp, idle, Driver.Timed, idle.length, false);
            }
        }

        private static void FireEvents(CompGraphModularWeapon comp, Pawn pawn, State state, float time)
        {
            float last = state.lastTime;
            state.lastTime = time;
            if (time < last) last = -1f; // looped or restarted
            foreach (GraphAnimEvent e in state.def.events)
            {
                if (e.t <= last || e.t > time) continue;
                if (e.name == "Sound" && !e.value.NullOrEmpty() && pawn != null && pawn.Spawned)
                    DefDatabase<SoundDef>.GetNamedSilentFail(e.value)?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
                // The bolt catch was pressed (or the carrier charged off it); a dev preview leaves the rifle's state alone.
                if (e.name == "BoltRelease" && state.driver != Driver.Realtime) comp.BoltHold.Release();
                // A manual action or revolver reload threw out a fired case (or an unfired live round on top-break revolvers).
                if (e.name == "Eject" && state.driver != Driver.Realtime)
                {
                    CompPersonalMagazine mag = comp.parent.TryGetComp<CompPersonalMagazine>();
                    CompM79Launcher grenades = comp.parent.TryGetComp<CompM79Launcher>();
                    if (grenades != null)
                    {
                        if (grenades.TakeSpentCase()) comp.NotifyEject(pawn);
                    }
                    else if (mag == null || !mag.IsRevolver)
                        comp.NotifyEject(pawn);
                    else
                    {
                        RevolverChamberState ejected = mag.NotifyChamberEjected();
                        if (ejected == RevolverChamberState.Spent) comp.NotifyEject(pawn);
                        else if (ejected == RevolverChamberState.Live) comp.NotifyEject(pawn, liveRound: true);
                    }
                }
                // A single round entered the magazine/breech during a round-by-round reload.
                if (e.name == "RoundIn" && state.driver == Driver.PersonalReload)
                    comp.parent.TryGetComp<CompPersonalMagazine>()?.NotifyRoundInserted();
                // A speedloader seated all chambers simultaneously.
                if (e.name == "Refill" && state.driver == Driver.PersonalReload)
                    comp.parent.TryGetComp<CompPersonalMagazine>()?.NotifySpeedloaderRefill();
                // An empty stripper clip was knocked/pulled clear after clip loading (M1903).
                if (e.name == "EjectClip" && state.driver != Driver.Realtime) comp.NotifyStripperClipEject(pawn);
                // Partial stripper-clip top-off finished pushing missing rounds: swap hand:round to the remaining live rounds left on the clip.
                if (e.name == "ClipRemaining") state.clipRemaining = true;
                // Full stripper-clip push finished: swap hand:round to the empty steel clip being pulled out.
                if (e.name == "ClipEmpty") state.clipEmpty = true;
                EventFired?.Invoke(comp, state.def, e);
            }
        }

        /// <summary>Fills <paramref name="sample"/> with the clip's pose at <paramref name="time"/> seconds.</summary>
        public static void Evaluate(GraphWeaponAnimDef def, float time, GraphAnimSample sample)
        {
            sample.Clear();
            sample.def = def;
            bool leftSeen = false, rightSeen = false, leftHidden = false, rightHidden = false, hasSpare = false;
            foreach (GraphAnimTrack track in def.tracks)
            {
                float v = track.Sample(time);
                string target = track.target;
                if (target == "pose")
                {
                    switch (track.channel)
                    {
                        case "carrier": sample.carrier = v; break;
                        case "handle": sample.handle = v; break;
                        case "trigger": sample.trigger = v; break;
                        case "hammer": sample.hammer = v; break;
                        case "launcher": sample.launcher = v; break;
                        case "lift": sample.lift = v; break;
                        case "lever": sample.lever = v; break;
                        case "clipPush": sample.clipPush = v; break;
                        case "topRoundTilt": sample.topRoundTilt = v; break;
                    }
                    continue;
                }
                if (target == "hand:round")
                {
                    switch (track.channel)
                    {
                        case "x": sample.round.position.X = v; break;
                        case "y": sample.round.position.Y = v; break;
                        case "rot": sample.round.rot = v; break;
                        case "visible": sample.round.visible = v >= 0.5f; break;
                    }
                    continue;
                }
                if (target == "hand:left" || target == "hand:right")
                {
                    bool left = target == "hand:left";
                    GraphAnimSample.Hand hand = left ? sample.left : sample.right;
                    switch (track.channel)
                    {
                        case "x": hand.position.X = v; break;
                        case "y": hand.position.Y = v; break;
                        case "rot": hand.rot = v; break;
                        case "visible":
                            if (v < 0.5f)
                            {
                                if (left) leftHidden = true;
                                else rightHidden = true;
                            }
                            break;
                    }
                    if (left) { sample.left = hand; leftSeen = true; }
                    else { sample.right = hand; rightSeen = true; }
                    continue;
                }
                GraphAnimSample.Move move;
                string slot = null;
                bool spare = target.StartsWith("spare:");
                bool launcherRound = target == "launcher:round";
                if (target == "weapon") move = sample.weapon;
                else if (launcherRound) move = sample.launcherRound;
                else
                {
                    slot = target.Substring(spare ? 6 : 5);
                    (spare ? sample.spares : sample.slots).TryGetValue(slot, out move);
                }
                switch (track.channel)
                {
                    case "x": move.offset.X += v; break;
                    case "y": move.offset.Y += v; break;
                    case "rot":
                        move.rot += v;
                        if (track.pivot != null) move.pivot = track.pivot.Value;
                        break;
                    case "visible":
                        move.hidden |= v < 0.5f;
                        // A magazine or belt that comes back into view after it was taken away is the fresh one.
                        if (!spare && (slot == "magazine" || slot == "belt") && v >= 0.5f && track.keys.Exists(key => key.t <= time && key.v < 0.5f))
                            sample.magazineFull = true;
                        break;
                }
                if (target == "weapon") sample.weapon = move;
                else if (launcherRound) { sample.launcherRound = move; sample.hasLauncherRound = true; }
                else if (spare) sample.spares[slot] = move;
                else sample.slots[slot] = move;
                hasSpare |= spare;
            }
            sample.left.visible = leftSeen && !leftHidden;
            sample.right.visible = rightSeen && !rightHidden;
            // With a spare the fresh magazine is the spare (always full) and the installed one keeps its count while it stays in view.
            if (!hasSpare)
                foreach (GraphAnimEvent e in def.events)
                    if (e.name == "MagIn" && e.t <= time) sample.magazineFull = true;
        }
    }

    /// <summary>
    /// All animation clips, keyed by defName. Starts from the DefDatabase; in dev mode
    /// <see cref="GameComponent_GraphWeaponAnimHotReload"/> replaces clips whose files change on disk.
    /// </summary>
    public static class GraphWeaponAnimLibrary
    {
        private static Dictionary<string, GraphWeaponAnimDef> byName;
        private static readonly List<GraphWeaponAnimDef> all = new List<GraphWeaponAnimDef>();

        public static IReadOnlyList<GraphWeaponAnimDef> All
        {
            get
            {
                Ensure();
                return all;
            }
        }

        public static GraphWeaponAnimDef Named(string defName)
        {
            Ensure();
            return byName.TryGetValue(defName, out GraphWeaponAnimDef def) ? def : null;
        }

        private static void Ensure()
        {
            if (byName != null) return;
            byName = new Dictionary<string, GraphWeaponAnimDef>();
            foreach (GraphWeaponAnimDef def in DefDatabase<GraphWeaponAnimDef>.AllDefsListForReading) byName[def.defName] = def;
            Rebuild();
        }

        /// <summary>Swaps in clips read again from a file; clips named in <paramref name="removed"/> are dropped.</summary>
        public static void Replace(IEnumerable<GraphWeaponAnimDef> defs, IEnumerable<string> removed)
        {
            Ensure();
            foreach (string name in removed) byName.Remove(name);
            foreach (GraphWeaponAnimDef def in defs) byName[def.defName] = def;
            Rebuild();
        }

        private static void Rebuild()
        {
            all.Clear();
            all.AddRange(byName.Values);
        }
    }
}
