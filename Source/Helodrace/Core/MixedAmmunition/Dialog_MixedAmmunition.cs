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
    /// right side draws the feed the way the weapon holds it (ammunition can and link belt, cloth belt, drum,
    /// remote station box, box or pistol magazine) with one slot per round of the repeating pattern. Pick a
    /// round, then click slots to load it. Faded rounds after the last slot show the pattern repeating.
    /// Layout is computed in native values; Widgets, GUI and Text calls are the Verse UI boundary.
    /// </summary>
    public sealed class Dialog_MixedAmmunition : Window
    {
        private const float PaletteWidth = 250f, PaletteRow = 64f, Pad = 12f;

        private static readonly Color Muted = new(0.65f, 0.65f, 0.65f, 1f), Selected = new(0.95f, 0.82f, 0.4f, 1f),
            Next = new(0.45f, 0.85f, 0.45f, 1f), PanelFill = new(0.11f, 0.12f, 0.13f, 1f), PanelBorder = new(0.35f, 0.37f, 0.4f, 1f),
            Brass = new(0.78f, 0.62f, 0.2f, 1f), LinkSteel = new(0.27f, 0.28f, 0.3f, 1f), LinkEdge = new(0.42f, 0.43f, 0.46f, 1f),
            OliveCan = new(0.29f, 0.33f, 0.2f, 1f), OliveDark = new(0.2f, 0.23f, 0.14f, 1f),
            Canvas = new(0.6f, 0.53f, 0.36f, 1f), CanvasDark = new(0.47f, 0.41f, 0.27f, 1f), CanvasStitch = new(0.72f, 0.66f, 0.5f, 1f),
            Wood = new(0.45f, 0.31f, 0.18f, 1f), WoodDark = new(0.34f, 0.23f, 0.13f, 1f),
            DrumGreen = new(0.24f, 0.29f, 0.22f, 1f), DrumRim = new(0.5f, 0.55f, 0.45f, 1f),
            Desert = new(0.62f, 0.56f, 0.42f, 1f), DesertDark = new(0.48f, 0.43f, 0.31f, 1f),
            Screen = new(0.03f, 0.07f, 0.04f, 1f), ScreenText = new(0.4f, 1f, 0.45f, 1f),
            Polymer = new(0.16f, 0.16f, 0.17f, 1f), PolymerEdge = new(0.32f, 0.32f, 0.34f, 1f),
            Pouch = new(0.5f, 0.46f, 0.34f, 1f), PouchDark = new(0.38f, 0.35f, 0.25f, 1f);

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

        private void DrawFeed(Rect area)
        {
            switch (holder.Style)
            {
                case MixedAmmoStyle.ClothBelt: DrawClothBelt(area); break;
                case MixedAmmoStyle.Drum: DrawDrum(area); break;
                case MixedAmmoStyle.RemoteBox: DrawRemoteBox(area); break;
                case MixedAmmoStyle.BoxMagazine: DrawMagazine(area, true); break;
                case MixedAmmoStyle.PistolMagazine: DrawMagazine(area, false); break;
                case MixedAmmoStyle.BeltBox: DrawLinkedBelt(area, Pouch, PouchDark, 90f); break;
                default: DrawLinkedBelt(area, OliveCan, OliveDark, 120f); break;
            }
        }

        /// <summary>Round height of a belt row: about half the panel, the names fitting below it.</summary>
        private static float BeltSlotHeight(Rect area, float top) => Math.Min(180f, (area.yMax - top) * 0.56f);

        /// <summary>Slot pitch for a horizontal belt that also shows two faded repeat rounds.</summary>
        private float BeltPitch(float width, float slotHeight) => Math.Min(slotHeight * 0.48f, width / (sequence.Count + 2.3f));

        /// <summary>M2HB / belt box: a can on the left, the link belt rising from it and running to the right.</summary>
        private void DrawLinkedBelt(Rect area, Color can, Color canDark, float canWidth)
        {
            float canHeight = Math.Min(170f, area.height * 0.42f);
            Rect box = new Rect(area.x + 8f, area.yMax - canHeight - 8f, canWidth, canHeight);
            Box(box, can, canDark);
            Solid(new Rect(box.x - 3f, box.y, box.width + 6f, 16f), canDark);
            Solid(new Rect(box.x + box.width * 0.5f - 14f, box.y + 20f, 28f, 10f), canDark);
            float slotTop = area.y + 16f, slotHeight = BeltSlotHeight(area, slotTop), beltLeft = box.xMax + 18f;
            FeedLinks(box, slotTop + slotHeight * 0.67f);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), LinkSteel, LinkEdge, false);
        }

        /// <summary>The belt climbing out of the container to the feed line.</summary>
        private static void FeedLinks(Rect box, float feedY)
        {
            for (float y = box.y - 6f; y > feedY; y -= 10f)
                Box(new Rect(box.xMax - 26f, y - 6f, 22f, 7f), LinkSteel, LinkEdge);
        }

        /// <summary>M1917: a wooden box and a woven belt with one pocket per round and a brass starter tab.</summary>
        private void DrawClothBelt(Rect area)
        {
            float boxHeight = Math.Min(150f, area.height * 0.4f);
            Rect box = new Rect(area.x + 8f, area.yMax - boxHeight - 8f, 120f, boxHeight);
            Box(box, Wood, WoodDark);
            for (int i = 1; i < 4; i++) Solid(new Rect(box.x, box.y + box.height * i / 4f, box.width, 2f), WoodDark);
            float slotTop = area.y + 16f, slotHeight = BeltSlotHeight(area, slotTop), beltLeft = box.xMax + 30f;
            Solid(new Rect(beltLeft - 22f, slotTop + slotHeight * 0.48f, 18f, slotHeight * 0.36f), Brass);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), Canvas, CanvasDark, true);
        }

        /// <summary>A row of belt slots: the belt strip behind the lower half of each round, links or pockets per slot.</summary>
        private void DrawBeltRow(Rect row, Color strip, Color edge, bool cloth)
        {
            float pitch = BeltPitch(row.width, row.height);
            int total = sequence.Count + 2;
            float stripTop = row.y + row.height * 0.5f, stripHeight = row.height * 0.34f;
            Rect band = new Rect(row.x, stripTop, pitch * total, stripHeight);
            Solid(band, strip);
            if (cloth)
            {
                Solid(new Rect(band.x, band.y + 3f, band.width, 1f), CanvasStitch);
                Solid(new Rect(band.x, band.yMax - 4f, band.width, 1f), CanvasStitch);
            }
            for (int i = 0; i < total; i++)
            {
                float x = row.x + i * pitch;
                if (cloth) Solid(new Rect(x, band.y, 2f, band.height), edge);
                else Box(new Rect(x + pitch * 0.12f, band.y + 2f, pitch * 0.76f, band.height - 4f), strip, edge);
            }
            // Names wider than a slot alternate between two lines.
            bool stagger = pitch < 84f;
            for (int i = 0; i < total; i++)
            {
                Rect slot = new Rect(row.x + i * pitch, row.y, pitch, row.height);
                if (i >= sequence.Count) { DrawGhost(slot, i, false); continue; }
                bool low = stagger && i % 2 == 1;
                float labelTop = row.yMax + 2f + (low ? 32f : 0f);
                float centerX = slot.x + pitch * 0.5f;
                Rect number = new Rect(slot.x - 8f, labelTop, pitch + 16f, 16f);
                Rect code = new Rect(centerX - 60f, labelTop + 14f, 120f, 18f);
                if (low) Solid(new Rect(centerX, row.yMax + 4f, 1f, 28f), PanelBorder);
                DrawSlot(slot, i, 0f, false, number, code, UnityEngine.TextAnchor.UpperCenter);
            }
        }

        /// <summary>M167: rounds stand radially in the drum, tips inward; slot 1 at the feed chute (top right).</summary>
        private void DrawDrum(Rect area)
        {
            Vector2 center = new Vector2(area.x + area.width * 0.45f, area.y + area.height * 0.5f);
            float radius = Math.Min(area.width * 0.3f, area.height * 0.36f);
            Circle(center, radius + 10f, DrumRim, 3f);
            Circle(center, radius * 0.42f, DrumRim, 2f);
            Solid(new Rect(center.X - 14f, center.Y - 14f, 28f, 28f), DrumGreen);
            Widgets.DrawLine(new Vector2(center.X + (radius + 10f) * 0.7071f, center.Y - (radius + 10f) * 0.7071f).ToGame(),
                new Vector2(area.xMax - 10f, area.y + 14f).ToGame(), LinkEdge.ToGame(), 8f);
            int count = sequence.Count;
            float slotHeight = radius * 0.56f;
            float distance = radius - slotHeight * 0.5f - 4f;
            float slotWidth = Math.Min(slotHeight * 0.4f, (float)(2 * Math.PI * distance / Math.Max(count, 4)) * 0.8f);
            for (int i = 0; i < count; i++)
            {
                // Clockwise from the feed chute.
                float angle = 45f + 360f * i / count;
                double rad = angle * Math.PI / 180.0;
                float sin = (float)Math.Sin(rad), cos = (float)Math.Cos(rad);
                Vector2 c = new Vector2(center.X + sin * distance, center.Y - cos * distance);
                Rect slot = new Rect(c.X - slotWidth * 0.5f, c.Y - slotHeight * 0.5f, slotWidth, slotHeight);
                Vector2 label = new Vector2(center.X + sin * (radius + 38f), center.Y - cos * (radius + 38f));
                Rect number = new Rect(label.X - 60f, label.Y - 17f, 120f, 16f);
                Rect code = new Rect(label.X - 60f, label.Y - 2f, 120f, 18f);
                DrawSlot(slot, i, angle + 180f, false, number, code, UnityEngine.TextAnchor.UpperCenter);
            }
        }

        /// <summary>CROWS: desert ammunition box with the station's readout, belt running out to the cradle.</summary>
        private void DrawRemoteBox(Rect area)
        {
            float boxHeight = Math.Min(160f, area.height * 0.4f);
            Rect box = new Rect(area.x + 8f, area.yMax - boxHeight - 8f, 130f, boxHeight);
            Box(box, Desert, DesertDark);
            Rect screen = new Rect(area.x + 8f, area.y, area.width - 16f, 26f);
            Box(screen, Screen, DesertDark);
            Text.Font = GameFont.Tiny; Text.Anchor = UnityEngine.TextAnchor.MiddleLeft; Tint(ScreenText);
            Widgets.Label(new Rect(screen.x + 8f, screen.y, screen.width - 16f, screen.height).ToGame(),
                "HD_MixedAmmo_RemoteReadout".Translate(MixedAmmoUtility.Describe(holder.Options, sequence)));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft; Tint(Color.white);
            float slotTop = area.y + 52f, slotHeight = BeltSlotHeight(area, slotTop), beltLeft = box.xMax + 18f;
            FeedLinks(box, slotTop + slotHeight * 0.67f);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), LinkSteel, LinkEdge, false);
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

        private void DrawSlot(Rect slot, int index, float angle, bool horizontal, Rect number, Rect code, UnityEngine.TextAnchor codeAnchor)
        {
            MixedRoundOption option = holder.Options.Option(sequence[index]);
            UnityEngine.Rect game = slot.ToGame();
            bool next = index == Mod(holder.NextIndex, sequence.Count) && MixedAmmoUtility.SameSequence(sequence, holder.CurrentSequence);
            if (Mouse.IsOver(game)) Solid(slot, new Color(1f, 1f, 1f, 0.08f));
            if (angle != 0f) DrawRotated(slot, option, angle, 1f, false);
            else DrawRound(slot, option, horizontal, 1f);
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

        private static void Circle(Vector2 center, float radius, Color color, float width)
        {
            const int Segments = 48;
            Vector2 previous = new Vector2(center.X + radius, center.Y);
            for (int i = 1; i <= Segments; i++)
            {
                double a = 2 * Math.PI * i / Segments;
                Vector2 point = new Vector2(center.X + (float)Math.Cos(a) * radius, center.Y + (float)Math.Sin(a) * radius);
                Widgets.DrawLine(previous.ToGame(), point.ToGame(), color.ToGame(), width);
                previous = point;
            }
        }
    }
}
