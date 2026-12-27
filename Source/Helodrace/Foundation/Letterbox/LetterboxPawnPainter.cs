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
        // From the middle of the body down, in cells.
        private const float Feet = 0.55f, Knees = 0.42f, Hips = 0.27f;
        // The pictures come in few sizes: the game keeps every size it has ever made until the save is closed.
        private static readonly int[] PictureSizes = { 256, 512, 768, 1024 };

        internal static void Draw(Pawn pawn, LetterboxPawnSlot slot, LetterboxStage stage, Vector2 shift)
        {
            float cell = slot.cellSize * stage.Scale;
            float below = slot.pose switch
            {
                LetterboxPose.Seated => Hips,
                LetterboxPose.Kneeling => Knees,
                LetterboxPose.Lying => 0f,
                _ => Feet,
            };
            Vector2 middle = stage.Point(slot.position.ToNative() + shift) - new Vector2(0f, below * cell);
            Color tint = slot.color.ToNative();

            // Walking away, the pawn has the gun on the far side.
            bool behind = slot.facing == Rot4.North;
            if (behind) DrawWeapon(pawn, slot, middle, cell, tint);
            DrawBody(pawn, slot, middle, cell, below, tint);
            if (!behind) DrawWeapon(pawn, slot, middle, cell, tint);
            GUI.color = Color.white.ToGame();
        }

        private static void DrawBody(Pawn pawn, LetterboxPawnSlot slot, Vector2 middle, float cell, float below, Color tint)
        {
            float side = FrameCells * cell;
            UnityEngine.Texture picture = PortraitsCache.Get(pawn, new UnityEngine.Vector2(PictureSize(side), PictureSize(side)), slot.facing,
                supersample: false, compensateForUIScale: false, healthStateOverride: PawnHealthState.Mobile);
            var frame = new Rect(middle.X - side * 0.5f, middle.Y - side * 0.5f, side, side);
            GUI.color = tint.ToGame();
            if (slot.pose == LetterboxPose.Lying)
            {
                Widgets.DrawTextureRotated(frame.ToGame(), picture, slot.facing == Rot4.West ? -90f : 90f);
                return;
            }
            float shown = slot.pose == LetterboxPose.Standing ? 1f : 0.5f + below / FrameCells;
            GUI.DrawTextureWithTexCoords(new Rect(frame.x, frame.y, side, side * shown).ToGame(), picture, new Rect(0f, 1f - shown, 1f, shown).ToGame());
        }

        private static int PictureSize(float side)
        {
            float pixels = side * Prefs.UIScale;
            foreach (int size in PictureSizes)
                if (pixels <= size) return size;
            return PictureSizes[PictureSizes.Length - 1];
        }

        private static void DrawWeapon(Pawn pawn, LetterboxPawnSlot slot, Vector2 middle, float cell, Color tint)
        {
            ThingWithComps weapon = pawn.equipment?.Primary;
            LetterboxHold hold = slot.hold != LetterboxHold.Default ? slot.hold
                : slot.pose == LetterboxPose.Seated ? LetterboxHold.Upright
                : slot.pose == LetterboxPose.Lying ? LetterboxHold.None : LetterboxHold.Carried;
            if (weapon == null || hold == LetterboxHold.None) return;
            if (hold == LetterboxHold.Upright && (!weapon.def.IsRangedWeapon || HandgunStanceExtension.For(weapon.def) != HandgunStance.None)) return;

            // Toward the right; mirrored for a pawn facing left.
            bool left = slot.facing == Rot4.West, side = slot.facing.IsHorizontal;
            (Vector2 at, float angle) = hold switch
            {
                LetterboxHold.Aimed => (new Vector2(side ? 0.4f : 0.12f, side ? -0.1f : -0.06f), 0f),
                LetterboxHold.Upright => (new Vector2(side ? 0.24f : 0.2f, -0.02f), -78f),
                // PawnRenderUtility.DrawCarriedWeapon.
                _ => (slot.facing == Rot4.North ? new Vector2(0f, 0.11f) : new Vector2(side ? 0.22f : 0f, 0.22f), 53f),
            };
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
            GUI.color = (color.ToNative() * tint).ToGame();
            Widgets.DrawTextureFitted(rect.ToGame(), picture, 1f, proportions,
                (left ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f)).ToGame(), angle, material);
        }
    }
}
