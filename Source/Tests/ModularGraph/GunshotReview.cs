using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;

namespace Helodrace.Tests.ModularGraph;

// Measurements and review files for synthesized reports: WAV per setting and a spectrogram sheet.
static class GunshotReview
{
    public sealed class Measure
    {
        public string name;
        public float peakDb, earlyRmsDb, crackRatio, centroidHz, actionRatio, tonality, highShare, renderMs;
    }

    public static Measure Analyze(string name, float[] pcm, float renderMs, float lockTime, int rate = GraphGunshotSynth.SampleRate)
    {
        float peak = pcm.Max(Math.Abs);
        float early = Rms(pcm, 0, (int)(0.05f * rate));
        // Crack: mean sample-to-sample change (high frequency) where the bullet's N-wave sits
        // (1.4-1.9 ms) against the blast after it (3-8 ms).
        int c0 = (int)(0.0014f * rate), c1 = (int)(0.0019f * rate), b0 = (int)(0.003f * rate), b1 = (int)(0.008f * rate);
        float crack = Diff(pcm, c0, c1) / (c1 - c0) / Math.Max(1e-6f, Diff(pcm, b0, b1) / (b1 - b0));
        // Action: energy just after the lock click against the same span before it.
        int at = (int)(lockTime * rate), span = (int)(0.006f * rate);
        float action = Rms(pcm, at, at + span) / Math.Max(1e-6f, Rms(pcm, at - span - (int)(0.004f * rate), at - (int)(0.004f * rate)));
        return new Measure
        {
            name = name, peakDb = Db(peak), earlyRmsDb = Db(early), crackRatio = crack,
            centroidHz = Centroid(pcm, 0, 4096), actionRatio = action, tonality = Tonality(pcm, (int)(0.02f * rate), 4096), highShare = HighShare(pcm, (int)(0.02f * rate), rate), renderMs = renderMs,
        };
    }

    /// <summary>
    /// How tonal (bell-like) the early action window is: the largest ratio of a spectrum bin to
    /// the median of its neighbours between 250 Hz and 9 kHz. Noise stays near 3-5; a ringing
    /// pure tone stands far above its neighbourhood.
    /// </summary>
    static float Tonality(float[] x, int start, int n)
    {
        double[] mags = Spectrum(x, start, n);
        int rate = GraphGunshotSynth.SampleRate, lo = 250 * n / rate, hi = 9000 * n / rate, half = 40;
        double worst = 0;
        var window = new List<double>(half * 2 + 1);
        for (int k = lo; k < hi; k++)
        {
            window.Clear();
            for (int j = Math.Max(1, k - half); j <= Math.Min(mags.Length - 1, k + half); j++) window.Add(mags[j]);
            window.Sort();
            worst = Math.Max(worst, mags[k] / Math.Max(1e-12, window[window.Count / 2]));
        }
        return (float)worst;
    }

    /// <summary>Share of the first samples' energy above 3 kHz: how sharp the report is.</summary>
    public static float HighShare(float[] x, int n, int rate = GraphGunshotSynth.SampleRate)
    {
        int size = 1;
        while (size < n) size <<= 1;
        double[] mags = Spectrum(x, 0, size);
        double high = 0, all = 0;
        for (int k = 1; k < mags.Length; k++)
        {
            double e = mags[k] * mags[k];
            all += e;
            if (k * (double)rate / size > 3000) high += e;
        }
        return (float)(high / Math.Max(1e-12, all));
    }

    static float Db(float v) => 20f * MathF.Log10(Math.Max(1e-6f, v));

    static float Rms(float[] x, int a, int b)
    {
        double sum = 0; a = Math.Max(0, a); b = Math.Min(x.Length, b);
        for (int i = a; i < b; i++) sum += x[i] * x[i];
        return (float)Math.Sqrt(sum / Math.Max(1, b - a));
    }

    static float Diff(float[] x, int a, int b)
    {
        double sum = 0;
        for (int i = Math.Max(1, a); i < Math.Min(x.Length, b); i++) sum += Math.Abs(x[i] - x[i - 1]);
        return (float)sum;
    }

    static float Centroid(float[] x, int start, int n)
    {
        var mags = Spectrum(x, start, n);
        double num = 0, den = 0;
        for (int k = 1; k < mags.Length; k++) { double f = k * (double)GraphGunshotSynth.SampleRate / n; num += f * mags[k]; den += mags[k]; }
        return (float)(num / Math.Max(1e-9, den));
    }

    /// <summary>Hann-windowed magnitude spectrum (radix-2 FFT), n a power of two.</summary>
    static double[] Spectrum(float[] x, int start, int n)
    {
        var re = new double[n]; var im = new double[n];
        for (int i = 0; i < n; i++)
        {
            int j = start + i;
            re[i] = (j >= 0 && j < x.Length ? x[j] : 0) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
        }
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            for (int i = 0; i < n; i += len)
                for (int k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                    double ur = re[i + k], ui = im[i + k];
                    double vr = re[i + k + len / 2] * wr - im[i + k + len / 2] * wi, vi = re[i + k + len / 2] * wi + im[i + k + len / 2] * wr;
                    re[i + k] = ur + vr; im[i + k] = ui + vi; re[i + k + len / 2] = ur - vr; im[i + k + len / 2] = ui - vi;
                }
        }
        var mags = new double[n / 2];
        for (int k = 0; k < n / 2; k++) mags[k] = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
        return mags;
    }

    public static void WriteWav(string path, float[] pcm)
    {
        using var w = new BinaryWriter(File.Create(path));
        int rate = GraphGunshotSynth.SampleRate, bytes = pcm.Length * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (float s in pcm) w.Write((short)(Math.Clamp(s, -1f, 1f) * 32767));
    }

    /// <summary>One row per setting: waveform (top) and log-frequency spectrogram of the first 0.5 s.</summary>
    public static void WriteSheet(string path, List<(string name, float[] pcm)> rows)
    {
        const int Width = 1000, Wave = 60, Spec = 120, Row = Wave + Spec + 6, N = 1024, Hop = 24;
        int height = rows.Count * Row;
        var rgba = new byte[Width * height * 4];
        for (int i = 0; i < Width * height; i++) { rgba[i * 4] = 18; rgba[i * 4 + 1] = 20; rgba[i * 4 + 2] = 24; rgba[i * 4 + 3] = 255; }
        void Put(int x, int y, byte r, byte g, byte b) { if (x < 0 || y < 0 || x >= Width || y >= height) return; int i = (y * Width + x) * 4; rgba[i] = r; rgba[i + 1] = g; rgba[i + 2] = b; }
        int rate = GraphGunshotSynth.SampleRate;
        for (int r = 0; r < rows.Count; r++)
        {
            float[] pcm = rows[r].pcm;
            int top = r * Row;
            int samples = Math.Min((int)(0.5f * rate), pcm.Length);
            // Normalise each row to its own loudest bin so quiet and loud reports both read.
            double rowMax = -200;
            for (int x = 0; x < Width; x += 8)
                foreach (double m in Spectrum(pcm, x * samples / Width - N / 2 + Hop, N)) rowMax = Math.Max(rowMax, 20 * Math.Log10(m + 1e-9));
            for (int x = 0; x < Width; x++)
            {
                int a = x * samples / Width, b = (x + 1) * samples / Width;
                float lo = 0, hi = 0;
                for (int i = a; i < Math.Max(b, a + 1) && i < pcm.Length; i++) { lo = Math.Min(lo, pcm[i]); hi = Math.Max(hi, pcm[i]); }
                for (int y = (int)(Wave / 2 - hi * Wave / 2); y <= (int)(Wave / 2 - lo * Wave / 2); y++) Put(x, top + y, 120, 200, 140);
                double[] mags = Spectrum(pcm, a - N / 2 + Hop, N);
                for (int y = 0; y < Spec; y++)
                {
                    // 60 Hz .. 20 kHz, log scale, low at the bottom.
                    double f = 60 * Math.Pow(20000.0 / 60, (Spec - 1 - y) / (double)(Spec - 1));
                    int k = Math.Clamp((int)(f * N / rate), 1, mags.Length - 1);
                    double db = 20 * Math.Log10(mags[k] + 1e-9) - rowMax;
                    float v = (float)Math.Clamp((db + 60) / 60, 0, 1);
                    Put(x, top + Wave + 3 + y, (byte)(255 * Math.Min(1, v * 1.6)), (byte)(255 * Math.Clamp(v * 1.6 - 0.5, 0, 1)), (byte)(255 * Math.Clamp(v * 2 - 1.4, 0, 1)));
                }
            }
        }
        Png.Write(path, rgba, Width, height);
    }
}
