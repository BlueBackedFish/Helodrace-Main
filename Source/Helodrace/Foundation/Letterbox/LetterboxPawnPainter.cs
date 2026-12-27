using System;
using RimWorld;
using Verse;
using Color = Waylith.Math.Color;
using GUI = UnityEngine.GUI;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>
    /// Draws a living pawn into a scene. The body is the game's own portrait, so clothes, hair, wounds and race parts are what the
    /// pawn has right now; the portrait leaves out the weapon, which is laid over it from its current item icon.
    /// </summary>
    internal static class LetterboxPawnPainter
    {
        // The portrait camera sees two cells each way at zoom 1, with the middle of the body in the centre.
        private const float FrameCells = 2f;
        // The pictures come in few sizes: the game keeps every size it has ever made until the save is closed.
        private static readonly int[] PictureSizes = { 256, 512, 768, 1024 };

        internal static void Draw(Pawn pawn, LetterboxPawnSlot slot, LetterboxStage stage, Vector2 at)
        {
            Vector2 middle = stage.Point(at);
            // Facing away, the pawn has the gun on the far side.
            bool behind = slot.facing == Rot4.North;
            if (behind) DrawWeapon(pawn, slot, middle, stage.Cell);
            float side = FrameCells * stage.Cell;
            GUI.color = Color.white.ToGame();
            GUI.DrawTexture(stage.Square(at, FrameCells).ToGame(), Picture(pawn, side, slot.facing));
            if (!behind) DrawWeapon(pawn, slot, middle, stage.Cell);
            GUI.color = Color.white.ToGame();
        }

        /// <summary>Head and shoulders of whoever speaks.</summary>
        internal static void DrawBust(Pawn pawn, Rect rect, float alpha)
        {
            GUI.color = new Color(1f, 1f, 1f, alpha).ToGame();
            GUI.DrawTextureWithTexCoords(rect.ToGame(), Picture(pawn, rect.width / 0.36f, Rot4.South), new Rect(0.32f, 0.44f, 0.36f, 0.36f).ToGame());
            GUI.color = Color.white.ToGame();
        }

        private static UnityEngine.Texture Picture(Pawn pawn, float side, Rot4 facing)
            => PortraitsCache.Get(pawn, new UnityEngine.Vector2(PictureSize(side), PictureSize(side)), facing,
                supersample: false, compensateForUIScale: false, healthStateOverride: PawnHealthState.Mobile);

        private static int PictureSize(float side)
        {
            float pixels = side * Prefs.UIScale;
            foreach (int size in PictureSizes)
                if (pixels <= size) return size;
            return PictureSizes[PictureSizes.Length - 1];
        }

        private static void DrawWeapon(Pawn pawn, LetterboxPawnSlot slot, Vector2 middle, float cell)
        {
            ThingWithComps weapon = pawn.equipment?.Primary;
            if (weapon == null || slot.hold == LetterboxHold.None) return;

            // Toward the right; mirrored for a pawn facing left.
            bool left = slot.facing == Rot4.West, side = slot.facing.IsHorizontal;
            // PawnRenderUtility: DrawEquipmentAiming puts the gun 0.4 cells ahead, DrawCarriedWeapon hangs it at the hip.
            (Vector2 at, float angle) = slot.hold == LetterboxHold.Aimed
                ? (side ? new Vector2(0.4f, 0f) : new Vector2(0f, slot.facing == Rot4.North ? -0.4f : 0.4f), side ? 0f : slot.facing == Rot4.North ? -90f : 90f)
                : (slot.facing == Rot4.North ? new Vector2(0f, 0.11f) : new Vector2(side ? 0.22f : 0f, 0.22f), 53f);
            at += slot.weaponOffset.ToNative();
            angle += weapon.def.equippedAngleOffset + slot.weaponAngle;
            if (left)
            {
                at.X = -at.X;
                angle = -angle;
            }

            // Also gives a modular rifle as it is now built, through Patch_GraphWeaponIcon.
            UnityEngine.Texture picture = Widgets.GetIconFor(weapon, new UnityEngine.Vector2(cell, cell), null, false,
                out _, out _, out UnityEngine.Vector2 proportions, out UnityEngine.Color color, out UnityEngine.Material material);
            if (picture == null) return;
            Vector2 size = proportions.ToNative() * cell, centre = middle + at * cell;
            var rect = new Rect(centre.X - size.X * 0.5f, centre.Y - size.Y * 0.5f, size.X, size.Y);
            GUI.color = color;
            Widgets.DrawTextureFitted(rect.ToGame(), picture, 1f, proportions,
                (left ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f)).ToGame(), angle, material);
        }
    }
}
