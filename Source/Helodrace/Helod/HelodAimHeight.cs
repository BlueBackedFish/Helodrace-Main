using System;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using Helodrace.Tactical;
using RimWorld;
using Verse;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    public enum HandgunStance : byte
    {
        /// <summary>Not a handgun: the stock is at the shoulder.</summary>
        None,
        /// <summary>Upright, the arm straight out.</summary>
        OneHanded,
        /// <summary>Both arms out, the body leaning into the gun.</summary>
        Isosceles,
    }

    /// <summary>On a weapon def: how the handgun is aimed (Patches/HandgunStances.xml).</summary>
    public sealed class HandgunStanceExtension : DefModExtension
    {
        public HandgunStance stance;

        public static HandgunStance For(ThingDef gun) => gun.GetModExtension<HandgunStanceExtension>()?.stance ?? HandgunStance.None;
    }

    /// <summary>
    /// Where a Helod holds a gun while taking aim. The game draws it level with the middle of the body, which on the short Helod
    /// body is the belly: it is raised to the shoulder, under the eye. Fanning and other fire without the sights stays at the hip.
    /// </summary>
    public static class HelodAimHeight
    {
        // Cells on an adult Helod.
        private const float Shoulder = 0.13f;
        /// <summary>The head is lowered to the stock; seen from the side it comes forward to it instead.</summary>
        private const float HeadDrop = 0.05f, SideHeadDrop = 0.02f, SideHeadForward = 0.03f;
        /// <summary>Seen from the side the body leans into the gun, in degrees.</summary>
        private const float SideLean = 2.5f;
        /// <summary>Level: aiming east or west. Upright: aiming north or south, where the gun runs along the body.</summary>
        private const float HipLevel = -0.14f, HipUpright = -0.06f;
        /// <summary>A handgun has no stock: it is held out from the body, its sights at the eye.</summary>
        private const float OneHandedEye = 0.32f, IsoscelesEye = 0.27f, OneHandedReach = 0.2f, IsoscelesReach = 0.12f;
        /// <summary>Toward the viewer the arms are seen end on, so the handgun stays before the chest.</summary>
        private const float FrontRaise = 0.27f;
        /// <summary>From the hip the gun is held in against the body.</summary>
        private const float HipPull = 0.1f;

        /// <summary>Size of the drawn body against an adult Helod's.</summary>
        public static float Frame(Pawn pawn)
            => HumanlikeMeshPoolUtility.HumanlikeBodyWidthForPawn(pawn) / 1.5f * HelodBodyScale.DrawScaleFactor(pawn) * HelodRace.ChildScale(pawn);

        /// <summary>The gun is fired from the hip: a fanned revolver, point shooting, or a sudden burst.</summary>
        public static bool FromHip(Pawn pawn, ThingWithComps weapon)
        {
            CompSharpshooterWeapon mode = weapon.GetComp<CompSharpshooterWeapon>();
            if (mode != null && mode.altModeActive && mode.HasAlternateMode && mode.CanUseSharpshooterMode
                && (mode.Source is CompGraphModularWeapon graph ? graph.FireMode?.fromHip == true : mode.Props.altModeFromHip)) return true;
            return pawn.stances?.curStance is Stance_Busy busy && TacticalSuddenFireUtility.IsActive(busy.verb);
        }

        /// <summary>What to add to the game's own position of an aimed gun: the height a Helod holds it at, and a rest under it.</summary>
        public static Vector3 Offset(Pawn pawn, Thing weapon, float aimAngle)
        {
            Vector3 standing = StandingOffset(pawn, weapon, aimAngle);
            SupportedFire rest = weapon != null && pawn?.equipment?.Primary == weapon ? SupportedFire.For(pawn) : null;
            return rest == null ? standing : rest.GunOffset(pawn, aimAngle, standing);
        }

        /// <summary>How the head of a Helod on their feet is moved to look along the gun, in cells.</summary>
        public static Vector3 HeadMove(Pawn pawn, Rot4 facing)
        {
            float amount = Shouldered(pawn);
            if (amount == 0f) return Vector3.Zero;
            // There is no stock to bring the head down to.
            if (!facing.IsHorizontal && HandgunStanceExtension.For(pawn.equipment.Primary.def) != HandgunStance.None) return Vector3.Zero;
            Vector3 move = facing.IsHorizontal ? new Vector3(facing == Rot4.East ? SideHeadForward : -SideHeadForward, 0f, -SideHeadDrop)
                : new Vector3(0f, 0f, -HeadDrop);
            return move * (amount * Frame(pawn));
        }

        /// <summary>Lean of a Helod on their feet into the gun, in degrees clockwise.</summary>
        public static float Lean(Pawn pawn, Rot4 facing)
            => !facing.IsHorizontal ? 0f : Shouldered(pawn) * (facing == Rot4.East ? SideLean : -SideLean);

        /// <summary>The gun is aimed in one hand, the other hanging free.</summary>
        public static bool InOneHand(Pawn pawn)
            => pawn?.equipment?.Primary is ThingWithComps gun && HandgunStanceExtension.For(gun.def) == HandgunStance.OneHanded
                && pawn.Spawned && HelodRace.IsHelod(pawn) && Aiming(pawn) && !FromHip(pawn, gun);

        /// <summary>1 for a Helod on their feet who bends to the gun, 0 otherwise: a handgun aimed in one hand comes up to the eye.</summary>
        private static float Shouldered(Pawn pawn)
        {
            ThingWithComps gun = pawn.equipment?.Primary;
            if (gun == null || !gun.def.IsRangedWeapon || !pawn.Spawned || !HelodRace.IsHelod(pawn)
                || HandgunStanceExtension.For(gun.def) == HandgunStance.OneHanded) return 0f;
            float held = Aiming(pawn) && !FromHip(pawn, gun) ? 1f : 0f;
            return SupportedFire.For(pawn)?.Shouldered(held) ?? held;
        }

        private static Vector3 StandingOffset(Pawn pawn, Thing weapon, float aimAngle)
        {
            if (pawn == null || !(weapon is ThingWithComps gun) || !gun.def.IsRangedWeapon || !HelodRace.IsHelod(pawn)) return Vector3.Zero;
            float east = MathF.Sin(aimAngle * (MathF.PI / 180f)), north = MathF.Cos(aimAngle * (MathF.PI / 180f));
            Vector3 offset = new Vector3(0f, 0f, Shoulder);
            if (FromHip(pawn, gun))
            {
                // Aiming north the gun is behind the body, and pulling it in would hide it.
                float pull = HipPull * Math.Min(1f, 1f - north);
                offset = new Vector3(-east * pull, 0f, HipUpright + (HipLevel - HipUpright) * east * east - north * pull);
            }
            else
            {
                HandgunStance stance = HandgunStanceExtension.For(gun.def);
                if (stance != HandgunStance.None)
                {
                    bool one = stance == HandgunStance.OneHanded;
                    float reach = one ? OneHandedReach : IsoscelesReach, front = Math.Max(0f, -north);
                    offset = new Vector3(east * reach, 0f, (one ? OneHandedEye : IsoscelesEye) + north * reach + FrontRaise * front * front);
                }
            }
            return offset * Frame(pawn);
        }

        internal static bool Aiming(Pawn pawn)
            => pawn.stances?.curStance is Stance_Busy busy && !busy.neverAimWeapon && busy.focusTarg.IsValid;
    }

    /// <summary>After the tactical aim turns the gun about the pawn, and before the modular guns draw themselves.</summary>
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    public static class Patch_DrawEquipmentAiming_HelodAimHeight
    {
        [HarmonyPrefix, HarmonyPriority(Priority.HigherThanNormal)]
        public static void Prefix(Thing eq, ref UnityEngine.Vector3 drawLoc, ref float aimAngle)
        {
            Pawn pawn = (eq?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            if (pawn == null) return;
            bool aiming = HelodAimHeight.Aiming(pawn);
            SupportedFire rest = pawn.equipment.Primary == eq ? SupportedFire.For(pawn) : null;
            if (rest == null && !aiming) return;
            if (rest != null)
            {
                // Settled with nothing in the sights yet, the gun already points ahead instead of across the body.
                if (!aiming) aimAngle = rest.Angle;
                // The game's position follows the drawn body; the rest places the gun from where the pawn stands.
                float reach = (0.4f + eq.def.equippedDistanceOffset) * (pawn.ageTracker?.CurLifeStage?.equipmentDrawDistanceFactor ?? 1f);
                Vector3 aimed = pawn.DrawPos.ToNative() + SpatialMath.RotateAroundY(new Vector3(0f, 0f, reach), aimAngle);
                aimed.Y = drawLoc.y;
                drawLoc = aimed.ToGame();
            }
            drawLoc = (drawLoc.ToNative() + HelodAimHeight.Offset(pawn, eq, aimAngle)).ToGame();
        }
    }
}
