using System;
using System.Collections.Generic;
using UnityEngine;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>Synthesized clips of one kind of sound: a few variants per setting, each calculated once and kept.</summary>
    internal sealed class GraphSoundBank
    {
        public sealed class Entry
        {
            internal string key;
            internal Func<int, float[]> render;
            internal GraphBackground.Work<float[]>[] samples;
            internal AudioClip[] clips;
        }

        private readonly string name;
        private readonly int variants;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        public GraphSoundBank(string name, int variants)
        {
            this.name = name;
            this.variants = variants;
        }

        public int Settings => entries.Count;
        public int Generated { get; private set; }
        public bool Contains(string key) => entries.ContainsKey(key);

        /// <param name="render">Samples of a variant; runs on another thread, so it may read only settled values.</param>
        public Entry For(string key, Func<int, float[]> render)
        {
            if (!entries.TryGetValue(key, out Entry entry))
                entries[key] = entry = new Entry
                {
                    key = key,
                    render = render,
                    samples = new GraphBackground.Work<float[]>[variants],
                    clips = new AudioClip[variants],
                };
            return entry;
        }

        /// <summary>Starts every variant in the background.</summary>
        public void Prepare(Entry entry)
        {
            for (int i = 0; i < variants; i++) Start(entry, i, false);
        }

        /// <summary>The clip of a variant, or of another finished variant; null while none is finished.</summary>
        public AudioClip Ready(Entry entry, int variant)
        {
            if (Finished(entry, variant)) return Clip(entry, variant);
            for (int i = 0; i < variants; i++)
                if (Finished(entry, i)) return Clip(entry, i);
            return null;
        }

        /// <summary>Puts a variant that has to be heard now ahead of prepared work, then the setting's other variants.</summary>
        public void Hurry(Entry entry, int variant)
        {
            if (entry.samples[variant] != null) GraphBackground.Hurry(entry.samples[variant]);
            else Start(entry, variant, true);
            Prepare(entry);
        }

        /// <summary>The clip of a variant, calculated on the spot if need be; null for a silent setting.</summary>
        public AudioClip Clip(Entry entry, int variant)
        {
            if (entry.clips[variant] != null) return entry.clips[variant];
            float[] pcm = entry.samples[variant] != null ? entry.samples[variant].Result() : entry.render(variant);
            if (pcm == null) return null;
            // The game's one-shot sample takes an AudioClip; this is the only crossing.
            AudioClip clip = AudioClip.Create(name + "_" + entry.key + "_" + variant, pcm.Length, 1, GraphGunshotSynth.SampleRate, false);
            clip.SetData(pcm, 0);
            entry.clips[variant] = clip;
            entry.samples[variant] = null;
            Generated++;
            return clip;
        }

        private void Start(Entry entry, int variant, bool first)
        {
            if (entry.clips[variant] != null || entry.samples[variant] != null) return;
            Func<int, float[]> render = entry.render;
            entry.samples[variant] = GraphBackground.Start(() => render(variant), first);
        }

        private static bool Finished(Entry entry, int variant)
            => entry.clips[variant] != null || entry.samples[variant]?.Done == true;
    }
}
