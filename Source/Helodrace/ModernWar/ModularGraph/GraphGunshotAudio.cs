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
        public static int Generated { get; private set; }

        private static SoundDef Def => soundDef ??= DefDatabase<SoundDef>.GetNamed("HDG_GraphGunshot");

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

        public static void PlayShot(CompGraphModularWeapon comp, SoundInfo info)
        {
            AudioClip clip = Clip(comp.GunshotSettings, comp.GunshotKey, random.Next(Variants));
            SampleOneShotManager manager = Find.SoundRoot.oneShotManager;
            if (!manager.CanAddPlayingOneShot(Def, info)) return;
            SampleOneShot sample = SampleOneShot.TryMakeAndPlay(Def.subSounds[0], clip, info);
            if (sample != null) manager.TryAddPlayingOneShot(sample);
        }
    }
}
