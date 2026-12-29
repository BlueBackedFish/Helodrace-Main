using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Plays synthesized reports through the game's own one-shot pipeline (volume settings,
    /// distance falloff, voice limits). Reports are generated once per distinct setting and
    /// cached; a rifle whose settings have not changed reuses its cached clips. They are
    /// synthesized in the background from the moment a gun aims; a shot fired before any variant
    /// is ready is heard as soon as one is, a frame or two later.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GraphGunshotAudio
    {
        public const int Variants = 4;
        /// <summary>A report still not synthesized this long after its shot is dropped.</summary>
        private const double LatestSeconds = 0.5;

        private struct Waiting
        {
            public GraphSoundBank bank;
            public GraphSoundBank.Entry entry;
            public int variant;
            public SoundDef def;
            public SoundInfo info;
            public double since;
        }

        private static readonly GraphSoundBank bank = new GraphSoundBank("HDG_Gunshot", Variants);
        private static readonly List<Waiting> waiting = new List<Waiting>();
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;
        private static SoundDef cannonSoundDef;

        public static int CachedSettings => bank.Settings;
        public static bool IsCached(string key) => bank.Contains(key);
        public static int Generated => bank.Generated;

        private static SoundDef Def => soundDef ??= DefDatabase<SoundDef>.GetNamed("HDG_GraphGunshot");
        private static SoundDef CannonDef => cannonSoundDef ??= DefDatabase<SoundDef>.GetNamedSilentFail("HDG_GraphCannonShot") ?? Def;

        // Calibrate the mastering gain during loading rather than on the first shot.
        static GraphGunshotAudio() => _ = GraphGunshotSynth.MasterGain;

        private static GraphSoundBank.Entry Entry(GraphGunshotSettings settings, string key)
            => bank.For(key, variant => GraphGunshotSynth.Render(settings, variant));

        /// <summary>The clip for one variant of a setting; synthesized on the spot if it is not ready, then cached.</summary>
        public static AudioClip Clip(GraphGunshotSettings settings, string key, int variant) => bank.Clip(Entry(settings, key), variant);

        /// <summary>Starts synthesizing a setting's reports ahead of its first shot.</summary>
        public static void Prepare(GraphGunshotSettings settings, string key) => bank.Prepare(Entry(settings, key));

        /// <summary>Plays one report of a setting; guns that share a setting share its clips.</summary>
        public static void PlayShot(GraphGunshotSettings settings, string key, SoundInfo info)
            => PlayWhenReady(bank, Entry(settings, key), random.Next(Variants), settings.IsHeavyCannon ? CannonDef : Def, info);

        /// <summary>Plays a variant of a sound now if one is ready, otherwise as soon as it is. False if it could not play.</summary>
        internal static bool PlayWhenReady(GraphSoundBank bank, GraphSoundBank.Entry entry, int variant, SoundDef def, SoundInfo info)
        {
            AudioClip clip = bank.Ready(entry, variant);
            if (clip != null)
            {
                bank.Prepare(entry);
                return Play(def, clip, info);
            }
            bank.Hurry(entry, variant);
            waiting.Add(new Waiting { bank = bank, entry = entry, variant = variant, def = def, info = info, since = Waylith.Time.RealtimeSinceStartupAsDouble });
            return true;
        }

        /// <summary>Plays the reports whose synthesis has finished since the last frame.</summary>
        internal static void PlayFinished()
        {
            for (int i = 0; i < waiting.Count; i++)
            {
                Waiting shot = waiting[i];
                AudioClip clip = shot.bank.Ready(shot.entry, shot.variant);
                if (clip == null && Waylith.Time.RealtimeSinceStartupAsDouble - shot.since < LatestSeconds) continue;
                waiting.RemoveAt(i--);
                // The map may have closed since the shot.
                Map map = shot.info.Maker.Map;
                if (clip != null && (map == null ? shot.info.IsOnCamera : Find.Maps.Contains(map))) Play(shot.def, clip, shot.info);
            }
        }

        /// <summary>Plays a synthesized clip with a sound def's ranges through the game's one-shot manager.</summary>
        public static bool Play(SoundDef def, AudioClip clip, SoundInfo info)
        {
            SampleOneShotManager manager = Find.SoundRoot.oneShotManager;
            if (clip == null || !manager.CanAddPlayingOneShot(def, info)) return false;
            SampleOneShot sample = SampleOneShot.TryMakeAndPlay(def.subSounds[0], clip, info);
            if (sample == null) return false;
            manager.TryAddPlayingOneShot(sample);
            return true;
        }
    }
}
