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

        /// <summary>Slot pitch for a horizontal belt that also shows two faded repeat rounds.</summary>
        private float BeltPitch(float width) => Math.Min(54f, width / (sequence.Count + 2.4f));

        /// <summary>M2HB / belt box: a can on the left, the link belt rising from it and running to the right.</summary>
        private void DrawLinkedBelt(Rect area, Color can, Color canDark, float canWidth)
        {
            float canHeight = Math.Min(170f, area.height * 0.55f);
            Rect box = new Rect(area.x + 8f, area.yMax - canHeight - 8f, canWidth, canHeight);
            Box(box, can, canDark);
            Solid(new Rect(box.x - 3f, box.y, box.width + 6f, 16f), canDark);
            Solid(new Rect(box.x + box.width * 0.5f - 14f, box.y + 20f, 28f, 10f), canDark);
            float beltLeft = box.xMax + 18f, slotHeight = Math.Min(110f, area.height * 0.42f);
            float slotTop = area.y + 30f;
            // Belt leaves the can's mouth and climbs to the feed line.
            for (float y = box.y - 6f; y > slotTop + slotHeight * 0.55f; y -= 10f)
                Box(new Rect(box.xMax - 26f, y - 6f, 22f, 7f), LinkSteel, LinkEdge);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), LinkSteel, LinkEdge, false);
        }

        /// <summary>M1917: a wooden box and a woven belt with one pocket per round and a brass starter tab.</summary>
        private void DrawClothBelt(Rect area)
        {
            float boxHeight = Math.Min(150f, area.height * 0.5f);
            Rect box = new Rect(area.x + 8f, area.yMax - boxHeight - 8f, 120f, boxHeight);
            Box(box, Wood, WoodDark);
            for (int i = 1; i < 4; i++) Solid(new Rect(box.x, box.y + box.height * i / 4f, box.width, 2f), WoodDark);
            float beltLeft = box.xMax + 30f, slotHeight = Math.Min(110f, area.height * 0.42f), slotTop = area.y + 30f;
            Solid(new Rect(beltLeft - 22f, slotTop + slotHeight * 0.48f, 18f, slotHeight * 0.36f), Brass);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), Canvas, CanvasDark, true);
        }

        /// <summary>A row of belt slots: the belt strip behind the lower half of each round, links or pockets per slot.</summary>
        private void DrawBeltRow(Rect row, Color strip, Color edge, bool cloth)
        {
            float pitch = BeltPitch(row.width);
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
            for (int i = 0; i < total; i++)
            {
                Rect slot = new Rect(row.x + i * pitch, row.y, pitch, row.height);
                if (i < sequence.Count) DrawSlot(slot, i, false);
                else DrawGhost(slot, i, false);
            }
        }

        /// <summary>M167: rounds stand radially in the drum, tips inward, the feed chute leaving at the top right.</summary>
        private void DrawDrum(Rect area)
        {
            Vector2 center = new Vector2(area.x + area.width * 0.42f, area.y + area.height * 0.5f);
            float radius = Math.Min(area.width * 0.36f, area.height * 0.46f);
            Circle(center, radius + 14f, DrumRim, 3f);
            Circle(center, radius - 40f, DrumRim, 2f);
            Solid(new Rect(center.X - 14f, center.Y - 14f, 28f, 28f), DrumGreen);
            Widgets.DrawLine(new Vector2(center.X + radius * 0.7f, center.Y - radius * 0.7f).ToGame(),
                new Vector2(area.xMax - 10f, area.y + 14f).ToGame(), LinkEdge.ToGame(), 6f);
            int count = sequence.Count;
            float slotHeight = Math.Min(64f, radius * 0.62f);
            float slotWidth = Math.Min(30f, (float)(2 * Math.PI * (radius - slotHeight * 0.5f) / Math.Max(count, 6)));
            for (int i = 0; i < count; i++)
            {
                // Slot 1 at the feed, the rest following clockwise.
                float angle = -45f + 360f * i / count;
                double rad = angle * Math.PI / 180.0;
                float distance = radius - slotHeight * 0.5f;
                Vector2 c = new Vector2(center.X + (float)Math.Sin(rad) * distance, center.Y - (float)Math.Cos(rad) * distance);
                Rect slot = new Rect(c.X - slotWidth * 0.5f, c.Y - slotHeight * 0.5f, slotWidth, slotHeight);
                DrawSlot(slot, i, false, angle + 180f);
            }
        }

        /// <summary>CROWS: desert ammunition box with the station's readout, belt running out to the cradle.</summary>
        private void DrawRemoteBox(Rect area)
        {
            float boxHeight = Math.Min(160f, area.height * 0.55f);
            Rect box = new Rect(area.x + 8f, area.yMax - boxHeight - 8f, 130f, boxHeight);
            Box(box, Desert, DesertDark);
            Rect screen = new Rect(area.x + 8f, area.y, area.width - 16f, 26f);
            Box(screen, Screen, DesertDark);
            Text.Font = GameFont.Tiny; Text.Anchor = UnityEngine.TextAnchor.MiddleLeft; Tint(ScreenText);
            Widgets.Label(new Rect(screen.x + 8f, screen.y, screen.width - 16f, screen.height).ToGame(),
                "HD_MixedAmmo_RemoteReadout".Translate(MixedAmmoUtility.Describe(holder.Options, sequence)));
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft; Tint(Color.white);
            float beltLeft = box.xMax + 18f, slotHeight = Math.Min(104f, area.height * 0.4f), slotTop = area.y + 40f;
            for (float y = box.y - 6f; y > slotTop + slotHeight * 0.55f; y -= 10f)
                Box(new Rect(box.xMax - 26f, y - 6f, 22f, 7f), LinkSteel, LinkEdge);
            DrawBeltRow(new Rect(beltLeft, slotTop, area.xMax - beltLeft, slotHeight), LinkSteel, LinkEdge, false);
        }

        /// <summary>Box or pistol magazine seen from the side: rounds lie bullet-forward, round 1 at the feed lips.</summary>
        private void DrawMagazine(Rect area, bool doubleStack)
        {
            int rows = sequence.Count + 2;
            float rowHeight = Math.Min(doubleStack ? 30f : 26f, (area.height - 50f) / rows);
            float roundLength = Math.Min(140f, rowHeight * 5.2f);
            float width = roundLength + (doubleStack ? 34f : 18f);
            Rect body = new Rect(area.x + area.width * 0.5f - width * 0.5f, area.y + 18f, width, rows * rowHeight + 24f);
            Box(body, Polymer, PolymerEdge);
            Solid(new Rect(body.x - 4f, body.y - 6f, 18f, 10f), PolymerEdge);
            Solid(new Rect(body.xMax - 14f, body.y - 6f, 18f, 10f), PolymerEdge);
            Solid(new Rect(body.x + 4f, body.yMax - 10f, body.width - 8f, 6f), PolymerEdge);
            for (int i = 0; i < rows; i++)
            {
                float offset = doubleStack ? (i % 2 == 0 ? -8f : 8f) : 0f;
                Rect slot = new Rect(body.x + 9f + (doubleStack ? 8f : 0f) + offset, body.y + 8f + i * rowHeight, roundLength, rowHeight);
                if (i < sequence.Count) DrawSlot(slot, i, true);
                else DrawGhost(slot, i, true);
            }
        }

        // ---------------- Slots ----------------

        private void DrawSlot(Rect slot, int index, bool horizontal, float angle = 0f)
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
            Rect number = horizontal
                ? new Rect(slot.x - 34f, slot.y, 22f, slot.height)
                : angle != 0f ? new Rect(slot.x - 6f, slot.y + slot.height * 0.5f - 9f, slot.width + 12f, 18f)
                : new Rect(slot.x - 6f, slot.yMax + 2f, slot.width + 12f, 18f);
            if (angle == 0f || sequence.Count <= 12) Widgets.Label(number.ToGame(), (index + 1).ToString());
            if (!horizontal && angle == 0f)
            {
                Tint(Color.white);
                Widgets.Label(new Rect(slot.x - 10f, slot.yMax + 18f, slot.width + 20f, 32f).ToGame(), option?.Code ?? "?");
            }
            else if (horizontal)
            {
                Tint(Color.white); Text.Anchor = UnityEngine.TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(slot.xMax + 30f, slot.y, 140f, slot.height).ToGame(), option?.Code ?? "?");
            }
            Text.Anchor = UnityEngine.TextAnchor.UpperLeft; Tint(Color.white);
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
