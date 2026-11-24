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
    /// cached; a rifle whose settings have not changed reuses its cached clips.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GraphGunshotAudio
    {
        public const int Variants = 4;
        private static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;

        public static int CachedSettings => cache.Count;
        public static bool IsCached(string key) => cache.ContainsKey(key);
        public static int Generated { get; private set; }

        private static SoundDef Def => soundDef ??= DefDatabase<SoundDef>.GetNamed("HDG_GraphGunshot");

        // Calibrate the mastering gain during loading rather than on the first shot.
        static GraphGunshotAudio() => _ = GraphGunshotSynth.MasterGain;

        /// <summary>The clip for one variant of a setting; synthesized on first use, then cached.</summary>
        public static AudioClip Clip(GraphGunshotSettings settings, string key, int variant)
        {
            AudioClip[] clips;
            if (!cache.TryGetValue(key, out clips))
            {
                clips = new AudioClip[Variants];
                cache[key] = clips;
            }
            if (clips[variant] == null)
            {
                float[] pcm = GraphGunshotSynth.Render(settings, variant);
                // The game's one-shot sample takes an AudioClip; this is the only crossing.
                AudioClip clip = AudioClip.Create("HDG_Gunshot_" + key + "_" + variant, pcm.Length, 1, GraphGunshotSynth.SampleRate, false);
                clip.SetData(pcm, 0);
                clips[variant] = clip;
                Generated++;
            }
            return clips[variant];
        }

        /// <summary>Plays one report of a setting; guns that share a setting share its clips.</summary>
        public static void PlayShot(GraphGunshotSettings settings, string key, SoundInfo info)
            => Play(Def, Clip(settings, key, random.Next(Variants)), info);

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
