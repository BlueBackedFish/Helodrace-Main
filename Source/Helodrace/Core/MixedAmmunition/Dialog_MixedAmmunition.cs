using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.Sound;
using Vector2 = System.Numerics.Vector2;
using Rect = Waylith.Math.Rect;
using Color = Waylith.Math.Color;

namespace Helodrace
{
    /// <summary>
    /// Loading editor for a mixed belt or magazine. The left column lists the rounds that can be loaded; the
    /// right side draws the feed the way the weapon holds it (ammunition can and link belt, cloth belt, linkless
    /// feed chute, remote station can, box or pistol magazine) with one slot per round of the repeating pattern. Pick a
    /// round, then click slots to load it. Faded rounds after the last slot show the pattern repeating.
    /// Layout is computed in native values; Widgets, GUI and Text calls are the Verse UI boundary.
    /// </summary>
    /// <summary>Belt, chute and container images of the editor (Textures/UI/MixedAmmo, ArtSource/MixedAmmoUI).</summary>
    internal static class PartTextures
    {
        private static readonly Dictionary<string, UnityEngine.Texture2D> cache = new Dictionary<string, UnityEngine.Texture2D>();

        public static UnityEngine.Texture2D Get(string name)
        {
            if (!cache.TryGetValue(name, out UnityEngine.Texture2D texture))
                cache[name] = texture = ContentFinder<UnityEngine.Texture2D>.Get("UI/MixedAmmo/" + name, false);
            return texture;
        }
    }

    public sealed class Dialog_MixedAmmunition : Window
    {
        private const float PaletteWidth = 250f, PaletteRow = 64f, Pad = 12f;

        private static readonly Color Muted = new(0.65f, 0.65f, 0.65f, 1f), Selected = new(0.95f, 0.82f, 0.4f, 1f),
            Next = new(0.45f, 0.85f, 0.45f, 1f), PanelFill = new(0.11f, 0.12f, 0.13f, 1f), PanelBorder = new(0.35f, 0.37f, 0.4f, 1f),
            Brass = new(0.78f, 0.62f, 0.2f, 1f),
            Screen = new(0.03f, 0.07f, 0.04f, 1f), ScreenText = new(0.4f, 1f, 0.45f, 1f),
            Polymer = new(0.16f, 0.16f, 0.17f, 1f), PolymerEdge = new(0.32f, 0.32f, 0.34f, 1f);

        private readonly IMixedAmmoHolder holder;
        private readonly List<ThingDef> sequence;
        private MixedRoundOption brush;
        private Vector2 paletteScroll;

        public Dialog_MixedAmmunition(IMixedAmmoHolder holder)
        {
            this.holder = holder;
            sequence = new List<ThingDef>(holder.CurrentSequence);
            if (sequence.Count == 0 && holder.Options.Count > 0) sequence.Add(holder.Options[0].projectile);
            brush = holder.Options.FirstOrDefault(o => o.MissingResearch == null);
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
        }

        public override UnityEngine.Vector2 InitialSize => new Vector2(900f, 600f).ToGame();

        private bool Magazine => holder.Style == MixedAmmoStyle.BoxMagazine || holder.Style == MixedAmmoStyle.PistolMagazine;

        public override void DoWindowContents(UnityEngine.Rect inRect)
        {
            Rect rect = inRect.ToNative();
            var font = Text.Font; var anchor = Text.Anchor; bool wrap = Text.WordWrap;
            try
            {
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(rect.x, rect.y, rect.width - 30f, 34f).ToGame(), holder.EditorTitle);
                Text.Font = GameFont.Tiny; Tint(Muted);
                Widgets.Label(new Rect(rect.x, rect.y + 34f, rect.width - 30f, 32f).ToGame(),
                    ("HD_MixedAmmo_Hint_" + holder.Style).Translate() + " " + "HD_MixedAmmo_Instructions".Translate());
                Tint(Color.white); Text.Font = GameFont.Small;

                float top = rect.y + 72f, bottom = rect.yMax - 84f;
                DrawPalette(new Rect(rect.x, top, PaletteWidth, bottom - top));
                Rect feed = new Rect(rect.x + PaletteWidth + Pad, top, rect.width - PaletteWidth - Pad, bottom - top);
                Box(feed, PanelFill, PanelBorder);
                DrawFeed(new Rect(feed.x + 10f, feed.y + 10f, feed.width - 20f, feed.height - 20f));
                DrawControls(new Rect(rect.x, bottom + 8f, rect.width, rect.yMax - bottom - 8f));
            }
            finally { Text.Font = font; Text.Anchor = anchor; Text.WordWrap = wrap; Tint(Color.white); }
        }

        // ---------------- Round list ----------------

        private void DrawPalette(Rect area)
        {
            Text.Font = GameFont.Tiny; Tint(Muted);
            Widgets.Label(new Rect(area.x, area.y, area.width, 20f).ToGame(), "HD_MixedAmmo_Rounds".Translate());
            Tint(Color.white);
            Rect outer = new Rect(area.x, area.y + 22f, area.width, area.height - 22f);
            IReadOnlyList<MixedRoundOption> options = holder.Options;
            Rect view = new Rect(0f, 0f, outer.width - 16f, options.Count * PaletteRow);
            UnityEngine.Vector2 scroll = paletteScroll.ToGame();
            Widgets.BeginScrollView(outer.ToGame(), ref scroll, view.ToGame());
            for (int i = 0; i < options.Count; i++)
                DrawPaletteRow(new Rect(0f, i * PaletteRow, view.width, PaletteRow - 4f), options[i]);
            Widgets.EndScrollView();
            paletteScroll = scroll.ToNative();
        }

        private void DrawPaletteRow(Rect row, MixedRoundOption option)
        {
            ResearchProjectDef missing = option.MissingResearch;
            bool chosen = brush == option;
            Box(row, chosen ? new Color(0.24f, 0.22f, 0.14f, 1f) : new Color(0.15f, 0.16f, 0.17f, 1f),
                chosen ? Selected : PanelBorder);
            float alpha = missing == null ? 1f : 0.4f;
            DrawRound(new Rect(row.x + 4f, row.y + 3f, 22f, row.height - 6f), option, false, alpha);
            Text.Font = GameFont.Small; Tint(missing == null ? Color.white : Muted);
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            Widgets.Label(new Rect(row.x + 32f, row.y + 2f, row.width - 36f, 22f).ToGame(), option.Code);
            Text.Font = GameFont.Tiny; Tint(Muted);
            Widgets.Label(new Rect(row.x + 32f, row.y + 22f, row.width - 36f, 18f).ToGame(), option.projectile.LabelCap);
            Widgets.Label(new Rect(row.x + 32f, row.y + 39f, row.width - 36f, 18f).ToGame(),
                missing != null ? "HD_MixedAmmo_Locked".Translate(missing.LabelCap).ToString() : Stats(option.projectile));
            Tint(Color.white);
            UnityEngine.Rect game = row.ToGame();
            if (missing != null)
            {
                TooltipHandler.TipRegion(game, "HD_MixedAmmo_Locked".Translate(missing.LabelCap));
                return;
            }
            Widgets.DrawHighlightIfMouseover(game);
            if (Widgets.ButtonInvisible(game)) brush = option;
        }

        private static string Stats(ThingDef projectile)
        {
            ProjectileProperties props = projectile?.projectile;
            if (props == null) return string.Empty;
            string text = "HD_MixedAmmo_RoundStats".Translate(props.GetDamageAmount(1f, null),
                props.GetArmorPenetration((Thing)null).ToStringPercent());
            if (props.explosionRadius > 0f) text += " · " + "HD_MixedAmmo_RoundExplosive".Translate(props.explosionRadius.ToString("0.#"));
            return text;
        }

        // ---------------- Feed drawings ----------------
        // The gun is to the left: slot 1 is the next round into the feed, and the order runs right, back toward the
        // container on the right, where the belt drops into the can or box (or into the M167 drum).

        private static UnityEngine.Texture2D Part(string name) => PartTextures.Get(name);

        private void DrawFeed(Rect area)
        {
            switch (holder.Style)
            {
                case MixedAmmoStyle.ClothBelt: DrawBelt(area, BeltKind.Cloth, "HD_MixedAmmo_BoxWood", 1.25f, 0f); break;
                case MixedAmmoStyle.FeedChute: DrawChute(area); break;
                case MixedAmmoStyle.RemoteBox: DrawRemoteBox(area); break;
                case MixedAmmoStyle.BoxMagazine: DrawMagazine(area, true); break;
                case MixedAmmoStyle.PistolMagazine: DrawMagazine(area, false); break;
                case MixedAmmoStyle.BeltBox: DrawBelt(area, BeltKind.Link, "HD_MixedAmmo_BoxBelt", 1f, 0f); break;
                default: DrawBelt(area, BeltKind.Link, "HD_MixedAmmo_CanM2A1", 1.25f, 0f); break;
            }
        }

        private enum BeltKind { Link, Cloth }

        /// <summary>Round height of a belt row: about half the panel, the names fitting below it.</summary>
        private static float BeltSlotHeight(Rect area, float top) => Math.Min(170f, (area.yMax - top) * 0.5f);

        /// <summary>
        /// A belt row from the gun side (left) to the container (bottom right), the belt dropping into the container
        /// as a stack of lying rounds. Links and cloth pockets are drawn over the cases, the link bridges behind them.
        /// </summary>
        private void DrawBelt(Rect area, BeltKind kind, string container, float containerAspect, float topInset)
        {
            float slotTop = area.y + 16f + topInset, slotHeight = BeltSlotHeight(area, slotTop);
            // The container sits below the slot names, at the right; the belt drops into its open mouth.
            float containerHeight = Math.Max(90f, Math.Min(170f, area.yMax - 4f - (slotTop + slotHeight + 52f)));
            float containerWidth = containerHeight * containerAspect;
            Rect box = new Rect(area.xMax - containerWidth - 4f, area.yMax - containerHeight - 4f, containerWidth, containerHeight);
            float lying = Math.Min(slotHeight, box.width * 0.8f), dropCenter = box.x + box.width * 0.55f;
            float left = area.x + (kind == BeltKind.Cloth ? 34f : 8f);
            int total = sequence.Count + 2;
            float pitch = Math.Min(slotHeight * 0.5f, (dropCenter + lying * 0.5f - left) / total);

            DrawDrop(dropCenter, lying, slotTop + slotHeight * 0.8f, box.y + box.height * 0.42f, pitch * lying / slotHeight, kind, total);
            DrawPart(container, box, 1f);
            if (kind == BeltKind.Cloth)
                DrawPart("HD_MixedAmmo_ClothTab", new Rect(left - slotHeight * 0.25f, slotTop, slotHeight * 0.25f, slotHeight), 1f);

            bool stagger = pitch < 84f;
            for (int i = 0; i < total; i++)
            {
                Rect slot = new Rect(left + i * pitch, slotTop, pitch, slotHeight);
                bool ghost = i >= sequence.Count;
                float alpha = ghost ? 0.35f : 1f;
                if (kind == BeltKind.Link) DrawPart("HD_MixedAmmo_LinkBack", slot, alpha);
                if (ghost) { DrawGhost(slot, i, false); }
                else
                {
                    bool low = stagger && i % 2 == 1;
                    float labelTop = slot.yMax + 2f + (low ? 32f : 0f), centerX = slot.x + pitch * 0.5f;
                    if (low) Solid(new Rect(centerX, slot.yMax + 4f, 1f, 28f), PanelBorder);
                    DrawSlot(slot, i, 0f, false, new Rect(slot.x - 8f, labelTop, pitch + 16f, 16f),
                        new Rect(centerX - 60f, labelTop + 14f, 120f, 18f), UnityEngine.TextAnchor.UpperCenter,
                        kind == BeltKind.Link ? "HD_MixedAmmo_LinkFront" : "HD_MixedAmmo_ClothFront");
                }
                if (ghost) DrawPart(kind == BeltKind.Link ? "HD_MixedAmmo_LinkFront" : "HD_MixedAmmo_ClothFront", slot, alpha);
            }
        }

        /// <summary>The belt between the row and the container: rounds lying one above another, the pattern continuing.</summary>
        private void DrawDrop(float centerX, float length, float top, float bottom, float spacing, BeltKind kind, int firstIndex)
        {
            if (bottom - top < spacing) return;
            int count = (int)Math.Ceiling((bottom - top) / spacing);
            float width = length * 0.5f;
            for (int k = 0; k < count; k++)
            {
                // A lying round: the slot turned a quarter, tip toward the gun, case head toward the container's back.
                Rect upright = new Rect(centerX - width * 0.5f, top + spacing * (k + 0.5f) - length * 0.5f, width, length);
                MixedRoundOption option = holder.Options.Option(sequence[(firstIndex + k) % sequence.Count]);
                Rotated(upright, -90f, () =>
                {
                    if (kind == BeltKind.Link) Tex(upright, Part("HD_MixedAmmo_LinkBack"), 0.6f);
                    RoundTexture(upright, option, 0.6f);
                    Tex(upright, Part(kind == BeltKind.Link ? "HD_MixedAmmo_LinkFront" : "HD_MixedAmmo_ClothFront"), 0.6f);
                });
            }
        }

        /// <summary>
        /// M167: the linkless chute from the drum (right) to the gun feeder (left). Rounds ride in carriers between
        /// the chute's rails; slot 1 is the next into the feeder's sprocket.
        /// </summary>
        private void DrawChute(Rect area)
        {
            float slotHeight = Math.Min(190f, area.height * 0.6f);
            float slotTop = area.y + slotHeight * 0.125f + 14f;
            float railPad = slotHeight * 0.125f;                   // chute canvas: 32 of 256 above and below the round
            float feederWidth = (slotHeight + railPad * 2f) * 0.6f, drumWidth = (slotHeight + railPad * 2f) * 0.8f;
            float left = area.x + feederWidth;
            float pitch = Math.Min(slotHeight * 0.5f, (area.xMax - drumWidth - left) / (sequence.Count + 2f));
            int total = sequence.Count + 2;
            Rect rail(Rect slot) => new Rect(slot.x, slot.y - railPad, slot.width, slot.height + railPad * 2f);

            DrawPart("HD_MixedAmmo_ChuteFeeder", new Rect(area.x, slotTop - railPad, feederWidth, slotHeight + railPad * 2f), 1f);
            DrawPart("HD_MixedAmmo_ChuteDrum", new Rect(left + pitch * total, slotTop - railPad - 10f, drumWidth, slotHeight + railPad * 2f + 20f), 1f);
            bool stagger = pitch < 84f;
            for (int i = 0; i < total; i++)
            {
                Rect slot = new Rect(left + i * pitch, slotTop, pitch, slotHeight);
                bool ghost = i >= sequence.Count;
                DrawPart("HD_MixedAmmo_ChuteBack", rail(slot), 1f);
                if (ghost) DrawGhost(slot, i, false);
                else
                {
                    bool low = stagger && i % 2 == 1;
                    float labelTop = slot.yMax + railPad + 4f + (low ? 32f : 0f), centerX = slot.x + pitch * 0.5f;
                    if (low) Solid(new Rect(centerX, slot.yMax + railPad + 6f, 1f, 28f), PanelBorder);
                    DrawSlot(slot, i, 0f, false, new Rect(slot.x - 8f, labelTop, pitch + 16f, 16f),
                        new Rect(centerX - 60f, labelTop + 14f, 120f, 18f), UnityEngine.TextAnchor.UpperCenter, null);
                }
                DrawPart("HD_MixedAmmo_ChuteFront", rail(slot), 1f);
            }
        }

        /// <summary>CROWS: the station's readout over a belt from the cradle (left) to its mounted ammunition can.</summary>
        private void DrawRemoteBox(Rect area)
        {
            Rect screen = new Rect(area.x + 8f, area.y, area.width - 16f, 26f);
            Box(screen, Screen, PolymerEdge);
            Text.Font = GameFont.Tiny; Text.Anchor = UnityEngine.TextAnchor.MiddleLeft; Tint(ScreenText);
            Widgets.Label(new Rect(screen.x + 8f, screen.y, screen.width - 16f, screen.height).ToGame(),
                "HD_MixedAmmo_RemoteReadout".Translate(MixedAmmoUtility.Describe(holder.Options, sequence)));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft; Tint(Color.white);
            DrawBelt(area, BeltKind.Link, "HD_MixedAmmo_CanCrows", 1.25f, 36f);
        }

        /// <summary>Box or pistol magazine seen from the side: rounds lie bullet-forward, round 1 at the feed lips.</summary>
        private void DrawMagazine(Rect area, bool doubleStack)
        {
            int rows = sequence.Count + 2;
            float rowHeight = Math.Min(doubleStack ? 44f : 38f, (area.height - 40f) / rows);
            float roundLength = Math.Min(area.width - 300f, rowHeight * 5.2f);
            float stagger = doubleStack ? rowHeight * 0.3f : 0f;
            // Round images sit tip-forward of their canvas centre: room at the front of the body.
            float width = roundLength + stagger * 2f + 52f;
            Rect body = new Rect(area.x + area.width * 0.42f - width * 0.5f, area.y + 14f, width, rows * rowHeight + 24f);
            Box(body, Polymer, PolymerEdge);
            Solid(new Rect(body.x - 4f, body.y - 6f, 18f, 10f), PolymerEdge);
            Solid(new Rect(body.xMax - 14f, body.y - 6f, 18f, 10f), PolymerEdge);
            Solid(new Rect(body.x + 4f, body.yMax - 10f, body.width - 8f, 6f), PolymerEdge);
            for (int i = 0; i < rows; i++)
            {
                float offset = doubleStack ? (i % 2 == 0 ? -stagger : stagger) : 0f;
                Rect slot = new Rect(body.x + 10f + stagger + offset, body.y + 8f + i * rowHeight, roundLength, rowHeight);
                if (i >= sequence.Count) { DrawGhost(slot, i, true); continue; }
                Rect number = new Rect(body.x - 40f, slot.y, 30f, slot.height);
                Rect code = new Rect(body.xMax + 12f, slot.y, 180f, slot.height);
                DrawSlot(slot, i, 0f, true, number, code, UnityEngine.TextAnchor.MiddleLeft);
            }
        }

        // ---------------- Slots ----------------

        private void DrawSlot(Rect slot, int index, float angle, bool horizontal, Rect number, Rect code, UnityEngine.TextAnchor codeAnchor, string frontPart = null)
        {
            MixedRoundOption option = holder.Options.Option(sequence[index]);
            UnityEngine.Rect game = slot.ToGame();
            bool next = index == Mod(holder.NextIndex, sequence.Count) && MixedAmmoUtility.SameSequence(sequence, holder.CurrentSequence);
            if (Mouse.IsOver(game)) Solid(slot, new Color(1f, 1f, 1f, 0.08f));
            if (angle != 0f) DrawRotated(slot, option, angle, 1f, false);
            else DrawRound(slot, option, horizontal, 1f);
            if (frontPart != null) DrawPart(frontPart, slot, 1f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = horizontal ? UnityEngine.TextAnchor.MiddleRight : UnityEngine.TextAnchor.UpperCenter;
            Tint(next ? Next : Muted);
            Widgets.Label(number.ToGame(), (index + 1).ToString());
            Tint(Color.white); Text.Anchor = codeAnchor;
            Widgets.Label(code.ToGame(), option?.Code ?? "?");
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(game, (index + 1) + ": " + (option?.projectile.LabelCap ?? "?"));
            if (brush != null && Widgets.ButtonInvisible(game))
            {
                sequence[index] = brush.projectile;
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
            }
        }

        /// <summary>Faded repeat of the pattern after the last slot.</summary>
        private void DrawGhost(Rect slot, int index, bool horizontal)
            => DrawRound(slot, holder.Options.Option(sequence[index % sequence.Count]), horizontal, 0.3f);

        private static int Mod(int value, int count) => count <= 0 ? 0 : ((value % count) + count) % count;

        // ---------------- Round images ----------------

        /// <summary>Draws a round to fill <paramref name="slot"/>: tip up, or lying bullet-forward in a magazine.</summary>
        private static void DrawRound(Rect slot, MixedRoundOption option, bool horizontal, float alpha)
        {
            if (horizontal) { DrawRotated(slot, option, 90f, alpha, true); return; }
            Texture(slot, option, alpha);
        }

        /// <summary>
        /// Draws the round turned by <paramref name="angle"/> degrees clockwise about the slot centre. A sideways slot
        /// (<paramref name="sideways"/>: wide, a lying round) is drawn as the upright slot of the same size, then turned.
        /// </summary>
        /// <summary>Runs <paramref name="draw"/> turned by <paramref name="angle"/> degrees clockwise about <paramref name="pivotRect"/>'s centre.</summary>
        private static void Rotated(Rect pivotRect, float angle, Action draw)
        {
            Vector2 center = new Vector2(pivotRect.x + pivotRect.width * 0.5f, pivotRect.y + pivotRect.height * 0.5f);
            UnityEngine.Matrix4x4 matrix = UnityEngine.GUI.matrix;
            try
            {
                UI.RotateAroundPivot(angle, center.ToGame());
                draw();
            }
            finally { UnityEngine.GUI.matrix = matrix; }
        }

        /// <summary>Stretches a belt or container part over <paramref name="rect"/>.</summary>
        private static void Tex(Rect rect, UnityEngine.Texture2D texture, float alpha)
        {
            if (texture == null) return;
            Tint(new Color(1f, 1f, 1f, alpha));
            UnityEngine.GUI.DrawTexture(rect.ToGame(), texture);
            Tint(Color.white);
        }

        private static void DrawPart(string name, Rect rect, float alpha) => Tex(rect, Part(name), alpha);

        private static void RoundTexture(Rect slot, MixedRoundOption option, float alpha) => Texture(slot, option, alpha);

        private static void DrawRotated(Rect slot, MixedRoundOption option, float angle, float alpha, bool sideways)
        {
            Vector2 center = new Vector2(slot.x + slot.width * 0.5f, slot.y + slot.height * 0.5f);
            Rect upright = sideways
                ? new Rect(center.X - slot.height * 0.5f, center.Y - slot.width * 0.5f, slot.height, slot.width)
                : slot;
            UnityEngine.Matrix4x4 matrix = UnityEngine.GUI.matrix;
            try
            {
                UI.RotateAroundPivot(angle, center.ToGame());
                Texture(upright, option, alpha);
            }
            finally { UnityEngine.GUI.matrix = matrix; }
        }

        private static void Texture(Rect slot, MixedRoundOption option, float alpha)
        {
            UnityEngine.Texture2D texture = option?.Texture;
            if (texture == null)
            {
                // No image: a brass case with a coloured tip.
                float w = Math.Min(slot.width * 0.5f, slot.height * 0.2f);
                Rect caseRect = new Rect(slot.x + slot.width * 0.5f - w * 0.5f, slot.y + slot.height * 0.3f, w, slot.height * 0.65f);
                Solid(caseRect, new Color(Brass.r, Brass.g, Brass.b, alpha));
                Solid(new Rect(caseRect.x + w * 0.15f, slot.y + slot.height * 0.08f, w * 0.7f, slot.height * 0.22f),
                    new Color(0.5f, 0.5f, 0.5f, alpha));
                return;
            }
            // The canvas is square and the round fills texFill of its height.
            float size = slot.height / Math.Max(0.1f, option.texFill);
            Rect canvas = new Rect(slot.x + slot.width * 0.5f - size * 0.5f, slot.y + slot.height * 0.5f - size * 0.5f, size, size);
            Tint(new Color(1f, 1f, 1f, alpha));
            UnityEngine.GUI.DrawTexture(canvas.ToGame(), texture);
            Tint(Color.white);
        }

        // ---------------- Controls ----------------

        private void DrawControls(Rect area)
        {
            Text.Font = GameFont.Small; Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(area.x, area.y, 70f, 30f).ToGame(), "HD_MixedAmmo_Slots".Translate());
            if (Widgets.ButtonText(new Rect(area.x + 70f, area.y, 30f, 30f).ToGame(), "-") && sequence.Count > 1)
                sequence.RemoveAt(sequence.Count - 1);
            Text.Anchor = UnityEngine.TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(area.x + 100f, area.y, 40f, 30f).ToGame(), sequence.Count.ToString());
            if (Widgets.ButtonText(new Rect(area.x + 140f, area.y, 30f, 30f).ToGame(), "+") && sequence.Count < holder.MaxSlots)
                sequence.Add(brush?.projectile ?? sequence[sequence.Count - 1]);
            Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
            if (brush != null && Widgets.ButtonText(new Rect(area.x + 186f, area.y, 150f, 30f).ToGame(), "HD_MixedAmmo_FillAll".Translate()))
                for (int i = 0; i < sequence.Count; i++) sequence[i] = brush.projectile;
            if (Widgets.ButtonText(new Rect(area.x + 344f, area.y, 150f, 30f).ToGame(), "HD_MixedAmmo_Default".Translate())
                && holder.DefaultSequence.Count > 0)
            {
                sequence.Clear();
                sequence.AddRange(holder.DefaultSequence);
            }
            Text.Font = GameFont.Tiny; Tint(Muted);
            Widgets.Label(new Rect(area.x + 504f, area.y, area.width - 504f, 30f).ToGame(),
                "HD_MixedAmmo_Pattern".Translate(MixedAmmoUtility.Describe(holder.Options, sequence)));
            Tint(Color.white); Text.Font = GameFont.Small; Text.Anchor = UnityEngine.TextAnchor.UpperLeft;

            float y = area.y + 40f;
            if (Widgets.ButtonText(new Rect(area.xMax - 330f, y, 160f, 34f).ToGame(), "CancelButton".Translate())) Close();
            if (Widgets.ButtonText(new Rect(area.xMax - 160f, y, 160f, 34f).ToGame(), "HD_MixedAmmo_Apply".Translate()))
            {
                holder.ApplySequence(sequence);
                Close();
            }
            if (Magazine || holder.Style == MixedAmmoStyle.BeltBox)
            {
                Text.Font = GameFont.Tiny; Tint(Muted);
                Widgets.Label(new Rect(area.x, y + 4f, area.width - 340f, 34f).ToGame(), "HD_MixedAmmo_ApplyReloads".Translate());
                Tint(Color.white); Text.Font = GameFont.Small;
            }
        }

        // ---------------- Primitives ----------------

        private static void Tint(Color color) => UnityEngine.GUI.color = color.ToGame();
        private static void Solid(Rect rect, Color color) => Widgets.DrawBoxSolid(rect.ToGame(), color.ToGame());

        private static void Box(Rect rect, Color fill, Color border)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), fill.ToGame());
            Tint(border);
            Widgets.DrawBox(rect.ToGame(), 2);
            Tint(Color.white);
        }
    }
}
