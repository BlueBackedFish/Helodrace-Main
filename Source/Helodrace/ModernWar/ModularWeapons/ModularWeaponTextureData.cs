using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Rect = Waylith.Math.Rect;

namespace Helodrace.ModernWar
{
    internal sealed class ModularWeaponTextureData
    {
        public const int Resolution = 256;
        private static readonly ConditionalWeakTable<Texture2D, ModularWeaponTextureData> cache =
            new ConditionalWeakTable<Texture2D, ModularWeaponTextureData>();
        public byte[] Alpha { get; private set; }

        public static ModularWeaponTextureData For(Texture2D texture) => cache.GetValue(texture, Read);

        public bool Contains(float u, float v)
            => Alpha != null && Alpha[Mathf.Clamp((int)(v * Resolution), 0, Resolution - 1)
                * Resolution + Mathf.Clamp((int)(u * Resolution), 0, Resolution - 1)] > 24;

        private static ModularWeaponTextureData Read(Texture2D texture)
        {
            var result = new ModularWeaponTextureData();
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D copy = null;
            try
            {
                temporary = RenderTexture.GetTemporary(Resolution, Resolution,
                    0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                Graphics.Blit(texture, temporary);
                RenderTexture.active = temporary;
                copy = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0f, 0f, Resolution, Resolution).ToGame(), 0, 0, false);
                Color32[] pixels = copy.GetPixels32();
                result.Alpha = new byte[pixels.Length];
                for (int i = 0; i < pixels.Length; i++) result.Alpha[i] = pixels[i].a;
            }
            catch (Exception)
            {
                // Without pixels nothing is hit; the image itself remains usable if graphics readback is unavailable.
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
            return result;
        }
    }
}
