using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using Verse;
using Waylith.Graphics.Textures;
using Waylith.Graphics.Textures.Mips;
using Color32 = Waylith.Math.Color32;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>Transparent textures whose pixels are calculated in the background and handed over as a material once uploaded.</summary>
    internal static class GraphDeferredTexture
    {
        /// <summary>Main-thread time a frame may spend on reading, and again on uploading; at least one step of each is made.</summary>
        private const double MillisecondsPerFrame = 2.0;

        private sealed class Pending
        {
            public Func<Color32[]> pixels;
            public int width, height;
            public string name;
            public Action<Material> ready;
            public int reads, nextRead;
            public Action<int> read;
            public GraphBackground.Work<byte[][]> levels;

            public void Start() => levels = GraphBackground.Start(() => GraphDeferredTexture.Encode(pixels(), width, height), true);
        }

        private static readonly List<Pending> pending = new List<Pending>();

        /// <param name="pixels">Rows top-down; runs on another thread once everything is read.</param>
        /// <param name="ready">Receives the material on the main thread.</param>
        /// <param name="reads">How many source images <paramref name="read"/> fetches first, on the main thread over several frames.</param>
        public static void Request(Func<Color32[]> pixels, int width, int height, string name, Action<Material> ready, int reads = 0, Action<int> read = null)
        {
            var request = new Pending { pixels = pixels, width = width, height = height, name = name, ready = ready, reads = reads, read = read };
            pending.Add(request);
            if (reads == 0) request.Start();
        }

        internal static void CollectFinished()
        {
            if (pending.Count == 0) return;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (Pending next in pending)
            {
                if (next.levels != null) continue;
                while (next.nextRead < next.reads && !Spent(from)) next.read(next.nextRead++);
                if (next.nextRead < next.reads) break;
                next.Start();
            }
            from = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < pending.Count && !Spent(from); i++)
            {
                Pending next = pending[i];
                if (next.levels == null || !next.levels.Done && !next.levels.Failed) continue;
                pending.RemoveAt(i--);
                if (next.levels.Failed) continue;
                next.ready(MaterialPool.MatFrom(new MaterialRequest(Upload(next.levels.Result(), next.width, next.height, next.name), ShaderDatabase.Transparent)));
            }
        }

        private static bool Spent(long from) => System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds >= MillisecondsPerFrame;

        /// <summary>
        /// Pixels (rows top-down) with their mipmaps, ready to upload. Runs on any thread: making the mipmaps is most of the
        /// cost of a texture. The box filter gives the same levels as the engine's own Texture2D.Apply.
        /// </summary>
        public static byte[][] Encode(Color32[] topDown, int width, int height)
        {
            byte[] pixels = MemoryMarshal.AsBytes(topDown.AsSpan()).ToArray();
            return TexturePixelData.GenerateRgba32MipChain(pixels, width, height, TexturePixelData.CalculateMipCount(width, height), MipFilter.Box);
        }

        /// <summary>Uploads encoded pixels. The game's material and icon contracts take its own texture type; the pixels go in through the engine texture.</summary>
        public static Texture2D Upload(byte[][] levels, int width, int height, string name)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = name };
            Waylith.Rendering.Texture2D core = texture.CoreTexture;
            core.wrapMode = Waylith.Rendering.TextureWrapMode.Clamp;
            core.filterMode = Waylith.Rendering.FilterMode.Bilinear;
            core.ReplaceCpuData(width, height, Waylith.Rendering.LoadedTextureFormat.Rgba32, levels, levels.Length, false, true);
            core.CpuData?.Release();
            return texture;
        }
    }
}
