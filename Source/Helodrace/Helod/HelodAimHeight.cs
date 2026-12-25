using System;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using Helodrace.Tactical;
using RimWorld;
using Verse;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Where a Helod holds a gun while taking aim. The game draws it level with the middle of the body, which on the short Helod
    /// body is the belly: it is raised to the shoulder, under the eye. Fanning and other fire without the sights stays at the hip.
    /// </summary>
    public static class HelodAimHeight
    {
        // Cells on an adult Helod.
        private const float Shoulder = 0.13f;
        /// <summary>The head is lowered to the stock.</summary>
        private const float HeadDrop = 0.05f;
        /// <summary>Level: aiming east or west. Upright: aiming north or south, where the gun runs along the body.</summary>
        private const float HipLevel = -0.14f, HipUpright = -0.06f;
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

        /// <summary>How far the head of a Helod on their feet is lowered to look along the gun, in cells.</summary>
        public static float HeadDropFor(Pawn pawn)
        {
            ThingWithComps gun = pawn.equipment?.Primary;
            if (gun == null || !gun.def.IsRangedWeapon || !pawn.Spawned || !HelodRace.IsHelod(pawn)) return 0f;
            float lowered = Aiming(pawn) && !FromHip(pawn, gun) ? 1f : 0f;
            lowered = SupportedFire.For(pawn)?.HeadDrop(lowered) ?? lowered;
            return lowered == 0f ? 0f : HeadDrop * lowered * Frame(pawn);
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
