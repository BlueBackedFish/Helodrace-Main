using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Helodrace.ModernWar.ModularGraph;

namespace Helodrace
{
    /// <summary>
    /// Reload gizmo for tubular, fixed-box, detachable-box, and belt-fed weapons.
    /// Draws a zoomed-in, real-proportion cutaway of the feed mechanism cleanly clipped by the gizmo frame,
    /// using tightly auto-cropped & pre-rotated in-game cartridge textures in exact mixed-ammo order.
    /// Double-stack magazines alternate left-top / right-top (좌상탄 / 우상탄) as rounds are fired.
    /// </summary>
    public sealed class Command_MagazineReload : Command_Action
    {
        private readonly CompPersonalMagazine magazine;
        private readonly PersonalMagazineStyle style;

        public Command_MagazineReload(Pawn pawn, CompPersonalMagazine magazine, PersonalMagazineStyle style)
        {
            this.magazine = magazine;
            this.style = style;
            defaultLabel = "HD_PersonalReload_Label".Translate();
            defaultDesc = "HD_PersonalReload_CommandDesc".Translate(magazine.HolderReloadSeconds.ToString("0.#"))
                + "\n" + magazine.RoundsText;
            action = () => PersonalReload.RequestReload(pawn, magazine.parent, interruptible: true);
        }

        public override void DrawIcon(Rect rect, Material buttonMat, GizmoRenderParms parms)
        {
            Color prev = GUI.color;
            Color tint = parms.lowLight ? Command.LowLightIconColor : Color.white;

            Rect clip = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 20f);
            GUI.BeginGroup(clip);
            Rect local = new Rect(0f, 0f, clip.width, clip.height);
            bool chamber = magazine.SeparateChamber;
            if (chamber)
            {
                DrawChamber(new Rect(0f, 0f, clip.width, ChamberHeight), tint);
                local.height -= ChamberHeight;
                GUI.BeginGroup(new Rect(0f, ChamberHeight, local.width, local.height));
            }

            switch (style)
            {
                case PersonalMagazineStyle.Tube:
                    DrawTube(local, tint);
                    break;
                case PersonalMagazineStyle.FixedBox:
                    DrawBox(local, tint, isFixed: true);
                    break;
                case PersonalMagazineStyle.Belt:
                    DrawBelt(local, tint);
                    break;
                default:
                    DrawBox(local, tint, isFixed: false);
                    break;
            }

            if (chamber) GUI.EndGroup();
            GUI.EndGroup();

            if (magazine.Reloading)
            {
                float p = Mathf.Clamp01(magazine.ReloadProgress);
                Rect barBg = new Rect(rect.x + 4f, rect.yMax - 20f, rect.width - 8f, 4f);
                Fill(barBg, new Color(0.10f, 0.11f, 0.13f, 0.92f));
                Fill(new Rect(barBg.x, barBg.y, barBg.width * p, barBg.height), new Color(0.86f, 0.72f, 0.28f, 1f));
            }

            GUI.color = prev;
        }

        // ---- 0. Chamber above the magazine: the barrel's breech with the round in it, if any ----

        private const float ChamberHeight = 14f;

        private void DrawChamber(Rect area, Color tint)
        {
            CroppedRound sample = ResolveRoundArt(0, horizontal: true);
            float roundH = 9f;
            float roundW = Mathf.Clamp(roundH * (sample.tex != null ? sample.aspect : 3f), 20f, 46f);
            Rect breech = new Rect((area.width - roundW) * 0.5f - 3f, 0f, area.width, area.height - 1f);
            Fill(breech, new Color(0.07f, 0.08f, 0.10f, 1f) * tint);
            Fill(new Rect(breech.x + 1f, 1f, breech.width, breech.height - 2f), new Color(0.30f, 0.32f, 0.37f, 1f) * tint);
            Fill(new Rect(breech.x, 2f, roundW + 6f, breech.height - 4f), new Color(0.09f, 0.10f, 0.13f, 1f) * tint);
            if (magazine.ChamberLoaded)
                DrawHorizontalRound(new Rect(breech.x + 3f, (breech.height - roundH) * 0.5f, roundW, roundH), 0, tint);
        }

        /// <summary>Place in the firing order of the round <paramref name="index"/> places down the magazine.</summary>
        private int InMagazine(int index) => index + (magazine.ChamberLoaded ? 1 : 0);

        // ---- 1. Detachable Box & Fixed Internal Box (cropped at bottom by gizmo) ----

        private void DrawBox(Rect area, Color tint, bool isFixed)
        {
            int cap = Math.Max(1, magazine.Capacity);
            int rounds = Mathf.Clamp(magazine.RoundsInMagazine, 0, cap);
            CroppedRound sample = ResolveRoundArt(InMagazine(0), horizontal: true);

            float aspect = sample.tex != null ? sample.aspect : (DetermineShape() == CartridgeShape.Pistol ? 2.8f : 4.4f);
            bool doubleStack = IsDoubleStack(cap);
            float roundH = aspect < 3.4f ? 11.5f : 10.5f;
            float roundW = Mathf.Clamp(roundH * aspect, 26f, 52f);
            float pitch = doubleStack ? roundH * 0.62f : roundH * 0.96f;

            float wellW = roundW + (doubleStack ? 9f : 6f);
            float bodyW = wellW + 8f;
            float bodyX = (area.width - bodyW) * 0.5f;
            float bodyY = isFixed ? 3f : 4f;
            float bodyH = area.height + 24f;

            Color outline = new Color(0.07f, 0.08f, 0.10f, 1f) * tint;
            Color wall = (isFixed ? new Color(0.27f, 0.29f, 0.34f, 1f) : new Color(0.21f, 0.23f, 0.27f, 1f)) * tint;
            Color interior = new Color(0.09f, 0.10f, 0.13f, 1f) * tint;
            Color lipCol = new Color(0.35f, 0.38f, 0.43f, 1f) * tint;

            if (isFixed)
            {
                Fill(new Rect(-2f, 0f, area.width + 4f, 11f), outline);
                Fill(new Rect(-2f, 1.5f, area.width + 4f, 8f), wall);
            }

            Fill(new Rect(bodyX, bodyY, bodyW, bodyH), outline);
            Fill(new Rect(bodyX + 1.5f, bodyY + 1.5f, bodyW - 3f, bodyH), wall);
            Rect well = new Rect(bodyX + 4f, bodyY + 4f, wellW, bodyH);
            Fill(well, interior);

            Fill(new Rect(well.x - 1f, bodyY + 1.5f, 7f, 3.5f), lipCol);
            Fill(new Rect(well.xMax - 6f, bodyY + 1.5f, 7f, 3.5f), lipCol);

            int fullVisible = Mathf.Max(1, Mathf.FloorToInt((area.height - well.y - roundH + pitch - 2f) / pitch));
            int drawCount = Math.Min(rounds, fullVisible + 1);
            int hidden = Math.Max(0, rounds - fullVisible);

            if (doubleStack)
            {
                // Alternate right-top (우상탄, near/bright) vs left-top (좌상탄, far/depth-shaded) as each shot is fired.
                // Parity is based on remaining round count from bottom so each cartridge keeps its physical column while climbing!
                Color farTint = new Color(tint.r * 0.72f, tint.g * 0.72f, tint.b * 0.74f, tint.a);
                float baseX = well.x + (well.width - roundW) * 0.5f;

                // Pass 1: draw far (left-column / 좌열) cartridges behind
                for (int i = 0; i < drawCount; i++)
                {
                    int slotFromBottom = rounds - 1 - i; // 0 = bottom-most round on follower
                    bool isRightColumn = (slotFromBottom & 1) == 1; // odd = right/near (우열), even = left/far (좌열)
                    if (isRightColumn) continue;
                    float ry = well.y + 2f + i * pitch;
                    DrawHorizontalRound(new Rect(baseX + 2.0f, ry, roundW, roundH), InMagazine(i), farTint);
                }
                // Pass 2: draw near (right-column / 우열) cartridges in front
                for (int i = 0; i < drawCount; i++)
                {
                    int slotFromBottom = rounds - 1 - i;
                    bool isRightColumn = (slotFromBottom & 1) == 1;
                    if (!isRightColumn) continue;
                    float ry = well.y + 2f + i * pitch;
                    DrawHorizontalRound(new Rect(baseX - 1.5f, ry, roundW, roundH), InMagazine(i), tint);
                }

                // Subtle feed-lip indicator showing whether the top round is 우상탄 (right/front) or 좌상탄 (left/back)
                if (rounds > 0)
                {
                    bool topRight = ((rounds - 1) & 1) == 1;
                    Color pip = new Color(0.92f, 0.78f, 0.36f, 0.95f) * tint;
                    Rect pipRect = topRight
                        ? new Rect(well.xMax - 5f, bodyY + 1.5f, 4f, 3f)
                        : new Rect(well.x + 1f, bodyY + 1.5f, 4f, 3f);
                    Fill(pipRect, pip);
                }
            }
            else
            {
                for (int i = 0; i < drawCount; i++)
                {
                    float ry = well.y + 2f + i * pitch;
                    Rect rRect = new Rect(well.x + (well.width - roundW) * 0.5f, ry, roundW, roundH);
                    DrawHorizontalRound(rRect, InMagazine(i), tint);
                }
            }

            if (rounds <= fullVisible)
            {
                float folY = well.y + 2f + (rounds > 0 ? (rounds - 1) * pitch + roundH + 1f : 2f);
                if (folY < area.height)
                {
                    Color folCol = new Color(0.44f, 0.47f, 0.52f, 1f) * tint;
                    Fill(new Rect(well.x + 1.5f, folY, well.width - 3f, 3.5f), folCol);
                    if (doubleStack)
                        Fill(new Rect(well.x + 1.5f, folY - 2f, (well.width - 3f) * 0.5f, 2f), folCol);
                    float sy = folY + 6f;
                    Color springCol = new Color(0.28f, 0.31f, 0.36f, 1f) * tint;
                    while (sy < area.height + 4f)
                    {
                        Fill(new Rect(well.x + 6f, sy, well.width - 12f, 1.5f), springCol);
                        sy += 5.5f;
                    }
                }
            }
            else if (hidden > 0)
            {
                DrawOverflowBadge(new Rect(area.width - 24f, area.height - 12f, 23f, 11f), "+" + hidden, tint);
            }
        }

        // ---- 2. Tubular Magazine (horizontal steel tube cropped at right by gizmo) ----

        private void DrawTube(Rect area, Color tint)
        {
            int cap = Math.Max(1, magazine.Capacity);
            int rounds = Mathf.Clamp(magazine.RoundsInMagazine, 0, cap);
            CroppedRound sample = ResolveRoundArt(0, horizontal: true);
            bool shotgun = DetermineShape() == CartridgeShape.Shotgun;

            float aspect = sample.tex != null ? sample.aspect : (shotgun ? 2.9f : 2.6f);
            float roundH = shotgun ? 13.5f : 10.5f;
            float roundW = Mathf.Clamp(roundH * aspect, 24f, 38f);
            float pitch = roundW + 1.5f;

            float tubeH = roundH + 10f;
            float tubeY = (area.height - tubeH) * 0.5f;
            float tubeX = 3f;
            float tubeW = area.width + 24f;

            Color outline = new Color(0.07f, 0.08f, 0.10f, 1f) * tint;
            Color wall = new Color(0.24f, 0.26f, 0.30f, 1f) * tint;
            Color interior = new Color(0.09f, 0.10f, 0.13f, 1f) * tint;
            Color breechLip = new Color(0.36f, 0.39f, 0.44f, 1f) * tint;

            Fill(new Rect(tubeX, tubeY, tubeW, tubeH), outline);
            Fill(new Rect(tubeX + 1.5f, tubeY + 1.5f, tubeW, tubeH - 3f), wall);
            Fill(new Rect(tubeX - 1f, tubeY - 1.5f, 4.5f, tubeH + 3f), breechLip);
            Rect well = new Rect(tubeX + 4f, tubeY + 4f, tubeW, tubeH - 8f);
            Fill(well, interior);

            int fullVisible = Mathf.Max(1, Mathf.FloorToInt((area.width - well.x - 2f) / pitch));
            int drawCount = Math.Min(rounds, fullVisible + 1);
            int hidden = Math.Max(0, rounds - fullVisible);

            for (int i = 0; i < drawCount; i++)
            {
                float rx = well.x + 1.5f + i * pitch;
                Rect rRect = new Rect(rx, well.y + (well.height - roundH) * 0.5f, roundW, roundH);
                DrawHorizontalRound(rRect, InMagazine(i), tint);
            }

            if (rounds <= fullVisible)
            {
                float folX = well.x + 1.5f + rounds * pitch + 1f;
                if (folX < area.width)
                {
                    Fill(new Rect(folX, well.y + 1f, 3.5f, well.height - 2f), new Color(0.62f, 0.40f, 0.20f, 1f) * tint);
                    float sx = folX + 6f;
                    Color springCol = new Color(0.28f, 0.31f, 0.36f, 1f) * tint;
                    while (sx < area.width + 4f)
                    {
                        Fill(new Rect(sx, well.y + 3f, 1.5f, well.height - 6f), springCol);
                        sx += 5f;
                    }
                }
            }
            else if (hidden > 0)
            {
                DrawOverflowBadge(new Rect(area.width - 24f, area.height - 12f, 23f, 11f), "+" + hidden, tint);
            }
        }

        // ---- 3. Belt-Fed (vertical linked rifle cartridges cropped at right by gizmo) ----

        private void DrawBelt(Rect area, Color tint)
        {
            int cap = Math.Max(1, magazine.Capacity);
            int rounds = Mathf.Clamp(magazine.RoundsInMagazine, 0, cap);
            CroppedRound sample = ResolveRoundArt(0, horizontal: false);
            float aspect = sample.tex != null ? sample.aspect : 4.5f;

            float roundH = Mathf.Min(area.height - 4f, 50f);
            float roundW = Mathf.Clamp(roundH / aspect, 9.5f, 14f);
            float pitch = roundW + 1.5f;
            float topY = (area.height - roundH) * 0.5f;

            Fill(new Rect(-2f, topY + roundH * 0.44f, area.width + 4f, roundH * 0.18f), new Color(0.14f, 0.15f, 0.18f, 0.95f) * tint);

            int fullVisible = Mathf.Max(1, Mathf.FloorToInt((area.width - 3f) / pitch));
            int drawCount = Math.Min(rounds, fullVisible + 1);
            int hidden = Math.Max(0, rounds - fullVisible);

            Color linkCol = new Color(0.19f, 0.21f, 0.25f, 1f) * tint;
            Color linkEdge = new Color(0.08f, 0.09f, 0.11f, 1f) * tint;

            for (int i = 0; i < drawCount; i++)
            {
                float rx = 2.5f + i * pitch;
                Rect rRect = new Rect(rx, topY, roundW, roundH);
                DrawVerticalRound(rRect, InMagazine(i), tint);
                Rect link = new Rect(rx - 0.8f, topY + roundH * 0.46f, roundW + 1.6f, roundH * 0.15f);
                Fill(new Rect(link.x, link.y - 0.8f, link.width, link.height + 1.6f), linkEdge);
                Fill(link, linkCol);
            }

            if (hidden > 0)
                DrawOverflowBadge(new Rect(area.width - 26f, area.height - 12f, 25f, 11f), "+" + hidden, tint);
        }

        // ---- Real Game Cartridge Texture Resolution (auto-cropped & pre-rotated, zero GUI.matrix bugs) ----

        private CroppedRound ResolveRoundArt(int ahead, bool horizontal)
        {
            ThingDef proj = magazine.ProjectileAt(ahead);
            CompGraphModularWeapon graph = magazine.parent?.TryGetComp<CompGraphModularWeapon>();
            GraphWeaponFrameDef frame = graph?.Frame;
            if (proj == null) proj = graph?.ProjectileOverride;

            Texture2D raw = null;
            GraphRect src = null;

            // 1. GraphWeaponFrameDef.ammunition
            if (frame != null && frame.ammunition != null && frame.ammunition.Count > 0)
            {
                GraphAmmoOption opt = FindGraphAmmo(frame, proj);
                if (opt != null && !opt.roundTexPath.NullOrEmpty())
                {
                    raw = ContentFinder<Texture2D>.Get(opt.roundTexPath, false);
                    src = opt.roundSourceRect;
                }
            }

            // 2. GraphWeaponFrameDef.loadRounds
            if (raw == null && frame != null && frame.loadRounds != null && frame.loadRounds.Count > 0)
            {
                GraphLoadRound lr = frame.LoadRound(proj);
                if (lr != null && !lr.texPath.NullOrEmpty())
                {
                    raw = ContentFinder<Texture2D>.Get(lr.texPath, false);
                    src = lr.sourceRect;
                }
            }

            // 3. MixedRoundOption texture (covers tree-modded & legacy guns)
            if (raw == null)
            {
                IReadOnlyList<MixedRoundOption> opts = magazine.Options;
                if (opts != null && opts.Count > 0)
                {
                    MixedRoundOption opt = proj != null ? opts.Option(proj) : opts[0];
                    raw = opt?.Texture;
                }
            }

            // 4. Default projectile lookup in PersonalMixedOptions (for non-graph guns like Glock19, MP5, etc.)
            if (raw == null)
            {
                ThingDef defProj = proj ?? magazine.parent?.def?.Verbs?.FirstOrDefault(v => v.defaultProjectile != null)?.defaultProjectile;
                if (defProj != null)
                {
                    IReadOnlyList<MixedRoundOption> byProj = PersonalMixedOptions.ForProjectile(defProj);
                    if (byProj != null && byProj.Count > 0)
                        raw = (byProj.Option(defProj) ?? byProj[0])?.Texture;
                }
            }

            return raw != null ? MagazineGizmoArt.PrepareRound(raw, src, horizontal) : default;
        }

        private static GraphAmmoOption FindGraphAmmo(GraphWeaponFrameDef frame, ThingDef proj)
        {
            if (proj != null)
            {
                for (int i = 0; i < frame.ammunition.Count; i++)
                {
                    GraphAmmoOption o = frame.ammunition[i];
                    ThingDef p = o.ammo?.GetCompProperties<ModernWar.CompProperties_ModularWeaponNode>()?.projectileOverride;
                    if (p == proj) return o;
                }
            }
            if (frame.defaultAmmo != null)
            {
                for (int i = 0; i < frame.ammunition.Count; i++)
                    if (frame.ammunition[i].ammo == frame.defaultAmmo) return frame.ammunition[i];
            }
            return frame.ammunition[0];
        }

        private void DrawHorizontalRound(Rect r, int ahead, Color tint)
        {
            CroppedRound sp = ResolveRoundArt(ahead, horizontal: true);
            if (sp.tex != null)
            {
                GUI.color = tint;
                GUI.DrawTexture(r, sp.tex);
                return;
            }
            CartridgeShape shape = DetermineShape();
            GetFallbackColors(shape == CartridgeShape.Shotgun, out Color caseCol, out Color tipCol);
            GUI.color = tint;
            GUI.DrawTexture(r, MagazineGizmoArt.GetFallback(shape, caseCol, tipCol));
        }

        private void DrawVerticalRound(Rect r, int ahead, Color tint)
        {
            CroppedRound sp = ResolveRoundArt(ahead, horizontal: false);
            if (sp.tex != null)
            {
                GUI.color = tint;
                GUI.DrawTexture(r, sp.tex);
                return;
            }
            GetFallbackColors(false, out Color caseCol, out Color tipCol);
            GUI.color = tint;
            GUI.DrawTexture(r, MagazineGizmoArt.GetFallback(CartridgeShape.BeltVertical, caseCol, tipCol));
        }

        private bool IsDoubleStack(int capacity)
        {
            string name = magazine.parent?.def?.defName ?? "";
            if (name.IndexOf("M1911", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("WinMNinetyFive", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Krag", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            CompGraphModularWeapon graph = magazine.parent?.TryGetComp<CompGraphModularWeapon>();
            if (graph?.IsBigBore == true) return false;
            if (name.IndexOf("SprMThree", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("M1903", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("M1Garand", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("M1D", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return capacity >= 10;
        }

        private CartridgeShape DetermineShape()
        {
            string name = magazine.parent?.def?.defName ?? "";
            if (magazine.IsShotgun) return CartridgeShape.Shotgun;
            if (name.IndexOf("M1911", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Glock", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("P320", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("MP5", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("M1A1SMG", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("M3A1", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Henry", StringComparison.OrdinalIgnoreCase) >= 0)
                return CartridgeShape.Pistol;
            return CartridgeShape.Rifle;
        }

        private static void GetFallbackColors(bool shotgun, out Color caseCol, out Color tipCol)
        {
            caseCol = new Color(0.86f, 0.69f, 0.28f, 1f);
            tipCol = shotgun ? new Color(0.72f, 0.18f, 0.18f, 1f) : new Color(0.80f, 0.46f, 0.22f, 1f);
        }

        private static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
        }

        private static void DrawOverflowBadge(Rect r, string text, Color tint)
        {
            Fill(r, new Color(0.08f, 0.09f, 0.11f, 0.88f) * tint);
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.95f, 0.84f, 0.46f, 1f) * tint;
            Widgets.Label(r, text);
            Text.Anchor = prevAnchor;
            Text.Font = prevFont;
        }
    }

    internal struct CroppedRound
    {
        public Texture2D tex;
        public float aspect; // length / diameter
    }

    internal enum CartridgeShape : byte
    {
        Rifle,
        Pistol,
        Shotgun,
        BeltVertical,
    }

    [StaticConstructorOnStartup]
    internal static class MagazineGizmoArt
    {
        private static readonly Dictionary<(int, bool), CroppedRound> Prepared =
            new Dictionary<(int, bool), CroppedRound>();

        private static readonly Dictionary<(CartridgeShape, uint, uint), Texture2D> Fallbacks =
            new Dictionary<(CartridgeShape, uint, uint), Texture2D>();

        /// <summary>
        /// Blits a game cartridge texture (which may be non-readable & padded in a square canvas),
        /// tightly auto-crops its non-transparent alpha bounds, and optionally rotates it 90 deg clockwise
        /// so horizontal magazines draw with zero GUI.matrix rotation artifacts inside GUI.BeginGroup.
        /// </summary>
        public static CroppedRound PrepareRound(Texture2D source, GraphRect srcRect, bool horizontal)
        {
            var key = (source.GetInstanceID(), horizontal);
            if (Prepared.TryGetValue(key, out CroppedRound cached)) return cached;

            int sw = source.width, sh = source.height;
            if (sw <= 0 || sh <= 0) return default;

            RenderTexture prevRT = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(sw, sh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            Texture2D readable = new Texture2D(sw, sh, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, sw, sh), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = prevRT;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = readable.GetPixels32();
            UnityEngine.Object.Destroy(readable);

            // Restrict search to srcRect if provided (GraphRect has top-left origin), then tighten to non-transparent alpha.
            int rx0 = 0, rx1 = sw - 1, ry0 = 0, ry1 = sh - 1;
            if (srcRect != null && srcRect.w > 0f && srcRect.h > 0f)
            {
                rx0 = Mathf.Clamp(Mathf.FloorToInt(srcRect.x), 0, sw - 1);
                rx1 = Mathf.Clamp(Mathf.CeilToInt(srcRect.x + srcRect.w) - 1, rx0, sw - 1);
                ry0 = Mathf.Clamp(Mathf.FloorToInt(sh - (srcRect.y + srcRect.h)), 0, sh - 1);
                ry1 = Mathf.Clamp(Mathf.CeilToInt(sh - srcRect.y) - 1, ry0, sh - 1);
            }

            int x0 = rx1, x1 = rx0, y0 = ry1, y1 = ry0;
            for (int y = ry0; y <= ry1; y++)
            {
                int row = y * sw;
                for (int x = rx0; x <= rx1; x++)
                {
                    if (pixels[row + x].a > 24)
                    {
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
                }
            }
            if (x1 < x0 || y1 < y0) { x0 = rx0; x1 = rx1; y0 = ry0; y1 = ry1; }

            int cw = Math.Max(1, x1 - x0 + 1);
            int ch = Math.Max(1, y1 - y0 + 1);
            // If upright art is taller than wide, aspect = ch / cw.
            float aspect = Mathf.Clamp((float)Math.Max(cw, ch) / Math.Max(1, Math.Min(cw, ch)), 1.8f, 5.8f);
            bool sourceIsUpright = ch >= cw;

            Texture2D outTex;
            if (horizontal && sourceIsUpright)
            {
                // Rotate 90 deg clockwise: upright (tip at y=ch-1) -> horizontal (tip at x=ch-1, right!).
                int nw = ch, nh = cw;
                Color32[] rot = new Color32[nw * nh];
                for (int sy = 0; sy < ch; sy++)
                {
                    int srcRow = (y0 + sy) * sw;
                    for (int sx = 0; sx < cw; sx++)
                    {
                        // Tip (sy = ch - 1) maps to dx = nw - 1 (right); sx maps to dy = nh - 1 - sx.
                        int dx = sy;
                        int dy = (nh - 1) - sx;
                        rot[dy * nw + dx] = pixels[srcRow + (x0 + sx)];
                    }
                }
                outTex = NewTex(nw, nh);
                outTex.SetPixels32(rot);
                outTex.Apply(false, true);
            }
            else if (!horizontal && !sourceIsUpright)
            {
                // Rotate 90 deg counter-clockwise: horizontal (tip at right) -> upright (tip at top).
                int nw = ch, nh = cw;
                Color32[] rot = new Color32[nw * nh];
                for (int sy = 0; sy < ch; sy++)
                {
                    int srcRow = (y0 + sy) * sw;
                    for (int sx = 0; sx < cw; sx++)
                    {
                        int dx = (nw - 1) - sy;
                        int dy = sx;
                        rot[dy * nw + dx] = pixels[srcRow + (x0 + sx)];
                    }
                }
                outTex = NewTex(nw, nh);
                outTex.SetPixels32(rot);
                outTex.Apply(false, true);
            }
            else
            {
                Color32[] cropped = new Color32[cw * ch];
                for (int sy = 0; sy < ch; sy++)
                    Array.Copy(pixels, (y0 + sy) * sw + x0, cropped, sy * cw, cw);
                outTex = NewTex(cw, ch);
                outTex.SetPixels32(cropped);
                outTex.Apply(false, true);
            }

            CroppedRound result = new CroppedRound { tex = outTex, aspect = aspect };
            Prepared[key] = result;
            return result;
        }

        private static uint Pack(Color c)
            => ((uint)(Mathf.Clamp01(c.r) * 255f) << 16)
             | ((uint)(Mathf.Clamp01(c.g) * 255f) << 8)
             | (uint)(Mathf.Clamp01(c.b) * 255f);

        public static Texture2D GetFallback(CartridgeShape shape, Color caseCol, Color tipCol)
        {
            var key = (shape, Pack(caseCol), Pack(tipCol));
            if (!Fallbacks.TryGetValue(key, out Texture2D tex))
            {
                tex = shape == CartridgeShape.BeltVertical
                    ? BuildVerticalRifle(24, 96, caseCol, tipCol)
                    : shape == CartridgeShape.Shotgun
                        ? BuildShotgunShell(78, 26, caseCol, tipCol)
                        : shape == CartridgeShape.Pistol
                            ? BuildPistolRound(72, 24, caseCol, tipCol)
                            : BuildRifleRound(96, 24, caseCol, tipCol);
                Fallbacks[key] = tex;
            }
            return tex;
        }

        private static Texture2D BuildRifleRound(int w, int h, Color caseCol, Color tipCol)
        {
            Texture2D tex = NewTex(w, h);
            Color[] px = new Color[w * h];
            Color outline = new Color(0.09f, 0.10f, 0.12f, 1f);
            Color copper = new Color(0.76f, 0.44f, 0.22f, 1f);
            Color caseDark = new Color(caseCol.r * 0.80f, caseCol.g * 0.80f, caseCol.b * 0.80f, 1f);
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y - cy) / (h * 0.5f);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float halfH;
                    if (u < 0.04f) halfH = 0.88f;
                    else if (u < 0.08f) halfH = 0.68f;
                    else if (u < 0.56f) halfH = Mathf.Lerp(0.86f, 0.80f, (u - 0.08f) / 0.48f);
                    else if (u < 0.65f) halfH = Mathf.Lerp(0.80f, 0.54f, (u - 0.56f) / 0.09f);
                    else if (u < 0.72f) halfH = 0.54f;
                    else { float t = (u - 0.72f) / 0.28f; halfH = 0.50f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)); }

                    if (dy > halfH) { px[y * w + x] = Color.clear; continue; }
                    if (dy > halfH - 0.16f || x == 0 || x == w - 1) { px[y * w + x] = outline; continue; }
                    px[y * w + x] = u < 0.72f ? (y < cy ? caseDark : caseCol) : u < 0.84f ? copper : tipCol;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildPistolRound(int w, int h, Color caseCol, Color tipCol)
        {
            Texture2D tex = NewTex(w, h);
            Color[] px = new Color[w * h];
            Color outline = new Color(0.09f, 0.10f, 0.12f, 1f);
            Color copper = new Color(0.76f, 0.44f, 0.22f, 1f);
            Color caseDark = new Color(caseCol.r * 0.80f, caseCol.g * 0.80f, caseCol.b * 0.80f, 1f);
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y - cy) / (h * 0.5f);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float halfH = u < 0.06f ? 0.88f : u < 0.11f ? 0.70f : u < 0.68f ? 0.84f
                        : 0.78f * Mathf.Sqrt(Mathf.Max(0f, 1f - ((u - 0.68f) / 0.32f) * ((u - 0.68f) / 0.32f)));
                    if (dy > halfH) { px[y * w + x] = Color.clear; continue; }
                    if (dy > halfH - 0.16f || x == 0 || x == w - 1) { px[y * w + x] = outline; continue; }
                    px[y * w + x] = u < 0.68f ? (y < cy ? caseDark : caseCol) : u < 0.82f ? copper : tipCol;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildShotgunShell(int w, int h, Color brassCol, Color hullCol)
        {
            Texture2D tex = NewTex(w, h);
            Color[] px = new Color[w * h];
            Color outline = new Color(0.09f, 0.10f, 0.12f, 1f);
            Color brassDark = new Color(brassCol.r * 0.80f, brassCol.g * 0.80f, brassCol.b * 0.80f, 1f);
            Color hullDark = new Color(hullCol.r * 0.78f, hullCol.g * 0.78f, hullCol.b * 0.78f, 1f);
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y - cy) / (h * 0.5f);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float halfH = u < 0.06f ? 0.94f : u > 0.95f ? 0.78f : 0.84f;
                    if (dy > halfH) { px[y * w + x] = Color.clear; continue; }
                    if (dy > halfH - 0.15f || x == 0 || x == w - 1) { px[y * w + x] = outline; continue; }
                    px[y * w + x] = u < 0.28f ? (y < cy ? brassDark : brassCol) : (y < cy ? hullDark : hullCol);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildVerticalRifle(int w, int h, Color caseCol, Color tipCol)
        {
            Texture2D tex = NewTex(w, h);
            Color[] px = new Color[w * h];
            Color outline = new Color(0.09f, 0.10f, 0.12f, 1f);
            Color copper = new Color(0.76f, 0.44f, 0.22f, 1f);
            Color caseDark = new Color(caseCol.r * 0.80f, caseCol.g * 0.80f, caseCol.b * 0.80f, 1f);
            float cx = (w - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float u = y / (float)(h - 1);
                float halfW;
                if (u < 0.04f) halfW = 0.88f;
                else if (u < 0.08f) halfW = 0.68f;
                else if (u < 0.56f) halfW = Mathf.Lerp(0.86f, 0.80f, (u - 0.08f) / 0.48f);
                else if (u < 0.65f) halfW = Mathf.Lerp(0.80f, 0.54f, (u - 0.56f) / 0.09f);
                else if (u < 0.72f) halfW = 0.54f;
                else { float t = (u - 0.72f) / 0.28f; halfW = 0.50f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)); }

                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x - cx) / (w * 0.5f);
                    if (dx > halfW) { px[y * w + x] = Color.clear; continue; }
                    if (dx > halfW - 0.16f || y == 0 || y == h - 1) { px[y * w + x] = outline; continue; }
                    px[y * w + x] = u < 0.72f ? (x > cx ? caseDark : caseCol) : u < 0.84f ? copper : tipCol;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D NewTex(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }
    }
}
