using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>Lays out the terrain, props, dust and pawns of a scene and draws them from the ground up.</summary>
    internal sealed class LetterboxScenery
    {
        /// <summary>Cells covered by one repeat of a terrain texture, as in Shaders/Map/MapEdgeTerrain.frag.glsl.</summary>
        private const float TerrainTile = 16f;
        private const int FadeSteps = 4;
        private static readonly Rect Whole = new Rect(0f, 0f, 1f, 1f);

        private sealed class Item
        {
            internal float order;
            internal Vector2 at;
            internal bool travels;
            internal float sway;
            // A pawn, or a picture.
            internal int slot = -1;
            internal Texture2D[] frames;
            internal float frameSeconds, angle;
            internal Vector2 size;
            internal Rect uv = Whole;
            internal Color color;
        }

        private readonly LetterboxSceneDef def;
        private readonly Pawn[] filled;
        private readonly List<Item> items = new List<Item>();
        private readonly Texture2D[] ground, puffs;
        /// <summary>Items and puffs in drawing order; an item is its index, puffs are the complement of theirs.</summary>
        private readonly int[] drawOrder;

        internal LetterboxScenery(LetterboxSceneDef def, Pawn[] filled)
        {
            this.def = def;
            this.filled = filled;
            ground = def.ground.Select(patch => Picture(patch.terrain.texturePath)).ToArray();
            puffs = def.puffs.Select(puff => Picture(puff.texPath)).ToArray();
            for (int i = 0; i < def.props.Count; i++) Place(def.props[i], i);
            for (int i = 0; i < def.slots.Count; i++)
            {
                LetterboxPawnSlot slot = def.slots[i];
                if (filled[i] != null && !slot.aboard) items.Add(new Item { slot = i, order = slot.order, at = slot.at.ToNative(), travels = slot.travels });
            }
            drawOrder = Enumerable.Range(0, items.Count).Concat(Enumerable.Range(0, puffs.Length).Select(i => ~i))
                .OrderBy(i => i < 0 ? def.puffs[~i].order : items[i].order).ThenByDescending(i => i < 0 ? 0f : items[i].at.Y).ToArray();
        }

        private void Place(LetterboxProp prop, int seed)
        {
            Texture2D[] pictures = prop.frames.Select(Picture).ToArray();
            GraphicData graphic = prop.def?.graphicData;
            bool linked = false, random = false;
            Color color = prop.color.ToNative();
            if (pictures.Length == 0)
            {
                linked = graphic.linkType != LinkDrawerType.None;
                random = graphic.graphicClass == typeof(Graphic_Random);
                pictures = random ? Folder(graphic.texPath)
                    : new[] { Picture(graphic.graphicClass == typeof(Graphic_Multi) ? graphic.texPath + Side(prop.facing) : graphic.texPath) };
                color *= (prop.stuff != null ? prop.def.GetColorForStuff(prop.stuff) : graphic.color).ToNative();
            }

            if (pictures.Length == 0) return;
            for (int i = 0; i < prop.count; i++)
            {
                float Roll(int salt) => LetterboxMotion.Scatter(i + 1, seed * 7 + salt);
                Rect area = prop.scatter.ToNative();
                var item = new Item
                {
                    order = prop.order, travels = prop.travels, sway = prop.sway, angle = prop.angle, color = color, frameSeconds = prop.frameSeconds,
                    frames = random ? new[] { pictures[(int)(Roll(3) * pictures.Length) % pictures.Length] } : pictures,
                    at = area.width > 0f ? new Vector2(area.x + Roll(1) * area.width, area.y + Roll(2) * area.height) : prop.at.ToNative() + prop.step.ToNative() * i,
                    size = new Vector2(prop.size, prop.size),
                };
                if (prop.def?.plant is { } plant)
                {
                    if (prop.size <= 0f) item.size = Vector2.One * plant.visualSizeRange.LerpThroughRange(0.6f + 0.4f * Roll(4));
                    // A plant grows up from the bottom of its cell (Plant.Print).
                    item.at.Y += Math.Max(0f, item.size.Y - 1f) * 0.5f;
                }
                else if (prop.size <= 0f && !linked)
                {
                    item.size = graphic.drawSize.ToNative();
                    if (prop.facing.IsHorizontal && graphic.graphicClass == typeof(Graphic_Multi)) item.size = new Vector2(item.size.Y, item.size.X);
                }
                else if (prop.size <= 0f)
                {
                    item.size = Vector2.One;
                }
                if (linked) item.uv = Link(prop, i);
                if (prop.flip || graphic?.graphicClass == typeof(Graphic_Multi) && prop.facing == Rot4.West) item.uv = new Rect(item.uv.x + item.uv.width, item.uv.y, -item.uv.width, item.uv.height);
                items.Add(item);
            }
        }

        private static Texture2D Picture(string path) => ContentFinder<Texture2D>.Get(path);

        /// <summary>The pictures Graphic_Random picks from.</summary>
        private static Texture2D[] Folder(string path)
            => ContentFinder<Texture2D>.GetAllInFolder(path).Where(picture => !picture.name.EndsWith("_m")).OrderBy(picture => picture.name).ToArray();

        private static string Side(Rot4 facing) => facing == Rot4.North ? "_north" : facing.IsHorizontal ? "_east" : "_south";

        /// <summary>The part of a 4 x 4 link atlas for one of a row, laid out as in Verse.MaterialAtlasPool.</summary>
        private static Rect Link(LetterboxProp prop, int index)
        {
            Vector2 step = prop.step.ToNative();
            int links = 0;
            void Join(Vector2 to)
            {
                if (to == new Vector2(0f, 1f)) links |= 1;
                else if (to == new Vector2(1f, 0f)) links |= 2;
                else if (to == new Vector2(0f, -1f)) links |= 4;
                else if (to == new Vector2(-1f, 0f)) links |= 8;
            }
            if (index > 0) Join(-step);
            if (index < prop.count - 1) Join(step);
            return new Rect(links % 4 * 0.25f + 0.03125f, links / 4 * 0.25f + 0.03125f, 0.1875f, 0.1875f);
        }

        internal void Draw(LetterboxStage stage, float time)
        {
            Vector2 shake = LetterboxMotion.Shake(def, time) * Prefs.ScreenShakeIntensity;
            Widgets.BeginGroup(stage.View.ToGame());
            try
            {
                for (int i = 0; i < ground.Length; i++) DrawGround(def.ground[i], ground[i], stage, time);
                foreach (int index in drawOrder)
                {
                    if (index < 0) DrawPuffs(def.puffs[~index], puffs[~index], ~index, stage, time);
                    else DrawItem(items[index], stage, time, shake);
                }
            }
            finally
            {
                GUI.color = UnityEngine.Color.white;
                Widgets.EndGroup();
            }
        }

        private void DrawGround(LetterboxGround patch, Texture2D picture, LetterboxStage stage, float time)
        {
            Color color = patch.terrain.color.ToNative();
            Rect area = patch.area.ToNative();
            // From the widest, faintest skirt in to the solid middle.
            for (int i = patch.fade > 0f ? FadeSteps : 0; i >= 0; i--)
            {
                float grow = patch.fade * i / FadeSteps;
                GUI.color = new Color(color.r, color.g, color.b, i == 0 ? 1f : 1f / (i + 1)).ToGame();
                DrawTiles(new Rect(area.x - grow, area.y - grow, area.width + grow * 2f, area.height + grow * 2f), picture, stage, time);
            }
        }

        // The interface clamps textures at their edges, so repeats are laid side by side.
        private void DrawTiles(Rect area, Texture2D picture, LetterboxStage stage, float time)
        {
            Vector2 northWest = stage.Point(new Vector2(area.x, area.y + area.height)), southEast = stage.Point(new Vector2(area.x + area.width, area.y));
            float left = Math.Max(0f, northWest.X), top = Math.Max(0f, northWest.Y);
            float right = Math.Min(stage.View.width, southEast.X), bottom = Math.Min(stage.View.height, southEast.Y);
            if (right <= left || bottom <= top) return;
            float tile = TerrainTile * stage.Cell;
            Vector2 origin = stage.Point(new Vector2(-def.travel * time % TerrainTile, 0f));
            Widgets.BeginGroup(new Rect(left, top, right - left, bottom - top).ToGame());
            for (float y = origin.Y - top - MathF.Ceiling((origin.Y - top) / tile) * tile; y < bottom - top; y += tile)
                for (float x = origin.X - left - MathF.Ceiling((origin.X - left) / tile) * tile; x < right - left; x += tile)
                    GUI.DrawTexture(new Rect(x, y, tile, tile).ToGame(), picture);
            Widgets.EndGroup();
        }

        private void DrawItem(Item item, LetterboxStage stage, float time, Vector2 shake)
        {
            Vector2 at = item.at + shake * item.sway;
            if (!item.travels && def.travel != 0f)
            {
                float loop = def.loopLength, x = (at.X - def.travel * time + loop * 0.5f) % loop;
                at.X = (x < 0f ? x + loop : x) - loop * 0.5f;
            }
            if (item.slot >= 0)
            {
                LetterboxPawnPainter.Draw(filled[item.slot], def.slots[item.slot], stage, at);
                return;
            }
            Texture2D picture = item.frames.Length == 1 ? item.frames[0] : item.frames[(int)(time / item.frameSeconds) % item.frames.Length];
            Paint(stage.Box(at, item.size), picture, item.uv, item.angle, item.color);
        }

        /// <summary>Every puff is worked out from the time alone; the older ones lie below.</summary>
        private void DrawPuffs(LetterboxPuffs puff, Texture2D picture, int seed, LetterboxStage stage, float time)
        {
            // As if they had been rising before the scene began.
            float now = time + puff.life;
            for (int beat = (int)((now - puff.life) / puff.every) + 1; beat * puff.every <= now; beat++)
            {
                float age = now - beat * puff.every, share = age / puff.life;
                float across = LetterboxMotion.Scatter(beat, seed + 50) * 2f - 1f, along = LetterboxMotion.Scatter(beat, seed + 90) * 2f - 1f;
                float turn = LetterboxMotion.Scatter(beat, seed + 130) * MathF.Tau;
                Vector2 at = puff.at.ToNative() + puff.spread.ToNative() * new Vector2(across, along)
                    + (puff.speed.ToNative() + new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * puff.outward - new Vector2(def.travel, 0f)) * age;
                Color color = puff.color.ToNative();
                color.a *= Math.Min(1f, share * 6f) * (1f - share);
                Paint(stage.Square(at, puff.size + (puff.grownSize - puff.size) * share), picture, Whole, turn * 180f / MathF.PI, color);
            }
        }

        private static void Paint(Rect rect, Texture2D picture, Rect uv, float angle, Color color)
        {
            GUI.color = color.ToGame();
            if (angle == 0f) GUI.DrawTextureWithTexCoords(rect.ToGame(), picture, uv.ToGame());
            else Widgets.DrawTextureFitted(rect.ToGame(), picture, 1f, new UnityEngine.Vector2(rect.width, rect.height), uv.ToGame(), angle);
        }
    }
}
