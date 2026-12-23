using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Reload gizmo for revolvers: draws a rear view of the revolver cylinder showing each chamber's live status
    /// — live cartridge (intact primer), spent casing (dented primer), or empty chamber (ejected).
    /// </summary>
    public sealed class Command_RevolverReload : Command_Action
    {
        private readonly CompPersonalMagazine magazine;

        public Command_RevolverReload(Pawn pawn, CompPersonalMagazine magazine)
        {
            this.magazine = magazine;
            defaultLabel = "HD_PersonalReload_Label".Translate();
            defaultDesc = "HD_PersonalReload_CommandDesc".Translate(magazine.HolderReloadSeconds.ToString("0.#"))
                + "\n" + "HD_PersonalReload_RevolverStatus".Translate(magazine.Rounds, magazine.SpentCount, magazine.EmptyCount);
            action = () => PersonalReload.RequestReload(pawn, magazine.parent, interruptible: true);
        }

        public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
        {
            int count = Mathf.Clamp(magazine.Capacity, 4, 10);
            // Leave room at the bottom for the standard RimWorld label strip.
            float side = Mathf.Min(rect.width - 8f, rect.height - 20f);
            float cx = rect.x + rect.width * 0.5f;
            float cy = rect.y + 4f + side * 0.5f;
            Rect cylRect = new Rect(cx - side * 0.5f, cy - side * 0.5f, side, side);

            Color prev = GUI.color;
            if (parms.lowLight) GUI.color = Command.LowLightIconColor;

            // 1. Cylinder body (rear view with scalloped outer flutes and center arbor)
            GUI.DrawTexture(cylRect, RevolverGizmoArt.CylinderTexture(count));

            // 2. Chambers arranged radially; cylinderIndex sits at 12 o'clock under the hammer
            float ringR = side * 0.285f;
            float chamberSize = side * (count <= 6 ? 0.25f : 0.20f);
            int topIndex = magazine.CylinderIndex;
            for (int i = 0; i < count; i++)
            {
                int slot = (topIndex + i) % count;
                float angleRad = (-90f + i * (360f / count)) * Mathf.Deg2Rad;
                float px = cx + Mathf.Cos(angleRad) * ringR;
                float py = cy + Mathf.Sin(angleRad) * ringR;
                Rect cRect = new Rect(px - chamberSize * 0.5f, py - chamberSize * 0.5f, chamberSize, chamberSize);

                RevolverChamberState state = magazine.ChamberAt(slot);
                Texture2D tex = state == RevolverChamberState.Live ? RevolverGizmoArt.LiveRound
                    : state == RevolverChamberState.Spent ? RevolverGizmoArt.SpentRound
                    : RevolverGizmoArt.EmptyChamber;
                GUI.DrawTexture(cRect, tex);
            }

            // 3. Reload progress bar along the top of the label strip while reloading
            if (magazine.Reloading)
            {
                float p = Mathf.Clamp01(magazine.ReloadProgress);
                Rect barBg = new Rect(rect.x + 5f, rect.yMax - 20f, rect.width - 10f, 4f);
                GUI.color = new Color(0.10f, 0.11f, 0.13f, 0.90f);
                GUI.DrawTexture(barBg, BaseContent.WhiteTex);
                GUI.color = new Color(0.86f, 0.72f, 0.28f, 1f);
                GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * p, barBg.height), BaseContent.WhiteTex);
            }

            GUI.color = prev;
        }
    }

    [StaticConstructorOnStartup]
    internal static class RevolverGizmoArt
    {
        private static readonly Dictionary<int, Texture2D> Cylinders = new Dictionary<int, Texture2D>();

        public static readonly Texture2D EmptyChamber = BuildEmptyChamber(48);
        public static readonly Texture2D LiveRound = BuildLiveRound(48);
        public static readonly Texture2D SpentRound = BuildSpentRound(48);

        public static Texture2D CylinderTexture(int chambers)
        {
            if (!Cylinders.TryGetValue(chambers, out Texture2D tex))
            {
                tex = BuildCylinder(128, chambers);
                Cylinders[chambers] = tex;
            }
            return tex;
        }

        private static Texture2D BuildCylinder(int size, int chambers)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = size * 0.455f;
            float rimR = size * 0.415f;
            float arborR = size * 0.095f;
            float starR = size * 0.145f;
            float fluteDist = size * 0.470f;
            float fluteR = size * (chambers <= 6 ? 0.088f : 0.068f);

            Color outline = new Color(0.08f, 0.09f, 0.11f, 1f);
            Color body = new Color(0.24f, 0.26f, 0.30f, 1f);
            Color innerFace = new Color(0.29f, 0.32f, 0.36f, 1f);
            Color starCol = new Color(0.36f, 0.39f, 0.44f, 1f);
            Color arborCol = new Color(0.11f, 0.12f, 0.14f, 1f);
            Color markerCol = new Color(0.88f, 0.78f, 0.44f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    // Texture2D y=0 is bottom; flip dy so -90 deg (top) is visual top.
                    float dy = half - y;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    // Top-strap 12-o'clock index triangle just above the cylinder rim
                    if (dy < -outerR + 3f && dy > -outerR - 7f && Mathf.Abs(dx) <= (-dy - outerR + 7f) * 0.65f)
                    {
                        px[y * size + x] = markerCol;
                        continue;
                    }

                    // Check scalloped flute cutouts between chambers
                    bool inFlute = false;
                    for (int i = 0; i < chambers; i++)
                    {
                        float a = (-90f + (i + 0.5f) * (360f / chambers)) * Mathf.Deg2Rad;
                        float fx = Mathf.Cos(a) * fluteDist;
                        float fy = Mathf.Sin(a) * fluteDist;
                        float fd = Mathf.Sqrt((dx - fx) * (dx - fx) + (dy - fy) * (dy - fy));
                        if (fd < fluteR) { inFlute = true; break; }
                    }

                    if (dist > outerR + 1.5f || inFlute)
                    {
                        px[y * size + x] = Color.clear;
                        continue;
                    }

                    Color c;
                    if (dist > outerR - 1.5f) c = outline;
                    else if (dist > rimR) c = body;
                    else if (dist < arborR) c = arborCol;
                    else if (dist < starR) c = starCol;
                    else c = innerFace;

                    // Crisp anti-aliased outer edge
                    if (dist > outerR)
                        c.a = Mathf.Clamp01(1f - (dist - outerR) / 1.5f);

                    px[y * size + x] = c;
                }
            }

            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildEmptyChamber(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float rOuter = size * 0.46f;
            float rInner = size * 0.37f;

            Color rim = new Color(0.16f, 0.18f, 0.21f, 1f);
            Color bore = new Color(0.06f, 0.07f, 0.09f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    if (d > rOuter + 1f) { px[y * size + x] = Color.clear; continue; }
                    Color c = d > rInner ? rim : bore;
                    if (d > rOuter) c.a = Mathf.Clamp01(1f - (d - rOuter));
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildLiveRound(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float rOuter = size * 0.47f;
            float rRim = size * 0.39f;
            float rPocket = size * 0.20f;
            float rPrimer = size * 0.16f;

            Color edge = new Color(0.42f, 0.31f, 0.10f, 1f);
            Color brassRim = new Color(0.84f, 0.66f, 0.25f, 1f);
            Color brassFace = new Color(0.91f, 0.76f, 0.36f, 1f);
            Color pocket = new Color(0.32f, 0.24f, 0.10f, 1f);
            Color primer = new Color(0.95f, 0.84f, 0.52f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                    if (d > rOuter + 1f) { px[y * size + x] = Color.clear; continue; }
                    Color c;
                    if (d > rOuter - 1.5f) c = edge;
                    else if (d > rRim) c = brassRim;
                    else if (d > rPocket) c = brassFace;
                    else if (d > rPrimer) c = pocket;
                    else c = primer;
                    if (d > rOuter) c.a = Mathf.Clamp01(1f - (d - rOuter));
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildSpentRound(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float rOuter = size * 0.47f;
            float rRim = size * 0.39f;
            float rPocket = size * 0.21f;
            float rPrimer = size * 0.17f;
            float rDent = size * 0.10f;

            // Only slightly duller brass than live rounds (~10% darker) so the dented primer is the primary visual cue.
            Color edge = new Color(0.38f, 0.28f, 0.10f, 1f);
            Color brassRim = new Color(0.76f, 0.60f, 0.24f, 1f);
            Color brassFace = new Color(0.81f, 0.67f, 0.32f, 1f);
            Color pocket = new Color(0.28f, 0.21f, 0.09f, 1f);
            Color primerRim = new Color(0.82f, 0.71f, 0.42f, 1f);
            Color dentShadow = new Color(0.09f, 0.08f, 0.07f, 1f);
            Color dentRing = new Color(0.42f, 0.35f, 0.20f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > rOuter + 1f) { px[y * size + x] = Color.clear; continue; }

                    // Slightly offset firing-pin dent crater so the struck dimple reads crisply
                    float dDent = Mathf.Sqrt((dx - 0.6f) * (dx - 0.6f) + (dy - 0.6f) * (dy - 0.6f));
                    Color c;
                    if (d > rOuter - 1.5f) c = edge;
                    else if (d > rRim) c = brassRim;
                    else if (d > rPocket) c = brassFace;
                    else if (d > rPrimer) c = pocket;
                    else if (dDent < rDent * 0.72f) c = dentShadow;
                    else if (dDent < rDent) c = dentRing;
                    else c = primerRim;

                    if (d > rOuter) c.a = Mathf.Clamp01(1f - (d - rOuter));
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
