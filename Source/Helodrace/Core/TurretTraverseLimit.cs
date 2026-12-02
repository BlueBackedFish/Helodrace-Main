using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Limits a fixed weapon to the traverse its mount allows without being
    /// re-laid. Angles are measured from the laid mount direction
    /// (CompTurretMount, else the building's facing); left is
    /// counter-clockwise on the map.
    /// </summary>
    public class TurretTraverseLimit : DefModExtension
    {
        public float leftDegrees = 180f;
        public float rightDegrees = 180f;

        public bool Unlimited => leftDegrees + rightDegrees >= 360f;
    }

    public static class TurretTraverseUtility
    {
        private static readonly AccessTools.FieldRef<TurretTop, Building_Turret> ParentTurret =
            AccessTools.FieldRefAccess<TurretTop, Building_Turret>("parentTurret");
        private static readonly Action<Building_TurretGun> ResetCurrentTarget =
            AccessTools.MethodDelegate<Action<Building_TurretGun>>(AccessTools.Method(typeof(Building_TurretGun), "ResetCurrentTarget"));
        private static readonly Action<Building_TurretGun> ResetForcedTarget =
            AccessTools.MethodDelegate<Action<Building_TurretGun>>(AccessTools.Method(typeof(Building_TurretGun), "ResetForcedTarget"));

        public static TurretTraverseLimit LimitFor(ThingDef def)
        {
            TurretTraverseLimit limit = def?.GetModExtension<TurretTraverseLimit>();
            return limit == null || limit.Unlimited ? null : limit;
        }

        /// <summary>Signed angle from <paramref name="from"/> to <paramref name="to"/>, clockwise positive, in (-180, 180].</summary>
        public static float DeltaAngle(float from, float to)
        {
            float delta = (to - from) % 360f;
            if (delta > 180f) delta -= 360f;
            if (delta <= -180f) delta += 360f;
            return delta;
        }

        /// <summary>Map heading of <paramref name="offset"/>: 0 is north, 90 is east.</summary>
        public static float Heading(Vector3 offset)
        {
            return offset.X == 0f && offset.Z == 0f ? 0f : MathF.Atan2(offset.X, offset.Z) * (180f / MathF.PI);
        }

        public static float Normalize(float degrees)
        {
            degrees %= 360f;
            return degrees < 0f ? degrees + 360f : degrees;
        }

        /// <summary>The arc currently in force, or null when the weapon may traverse freely.</summary>
        public static TurretTraverseLimit ActiveLimit(Thing turret, out float center)
        {
            CompTurretMount mount = CompTurretMount.For(turret);
            center = mount?.MountAngle ?? turret?.Rotation.AsAngle ?? 0f;
            return mount?.FreeTraverse == true ? null : LimitFor(turret?.def);
        }

        /// <summary>
        /// The mount is changing between free and fixed traverse, or is lifted
        /// off the ground to be re-laid, and cannot fire.
        /// </summary>
        public static bool Switching(Thing turret)
        {
            CompTurretMount mount = CompTurretMount.For(turret);
            return mount != null && (mount.Switching || mount.Lifted);
        }

        public static bool InArc(Thing turret, LocalTargetInfo target)
        {
            TurretTraverseLimit limit = ActiveLimit(turret, out float center);
            if (limit == null || !target.IsValid)
            {
                return true;
            }

            Vector3 offset = target.CenterVector3.ToNative() - turret.TrueCenter().ToNative();
            float delta = DeltaAngle(center, Heading(offset));
            return delta >= -limit.leftDegrees && delta <= limit.rightDegrees;
        }

        /// <summary>
        /// Clears the turret's current and forced targets. Returns false when
        /// the turret class offers no way to do so.
        /// </summary>
        public static bool ResetTargets(Thing turret)
        {
            if (turret is Building_TurretGun vanilla)
            {
                // Clear the current target first: resetting the forced target may
                // immediately pick a new target, which must stay selected.
                ResetCurrentTarget(vanilla);
                ResetForcedTarget(vanilla);
                return true;
            }

            if (turret is ITurretTargetReset other)
            {
                other.ResetTargets();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Automatic targeting filter: true when the target must be rejected
        /// because it lies outside the arc or the mount cannot fire.
        /// </summary>
        public static bool RejectsTarget(Thing turret, LocalTargetInfo target)
        {
            return Switching(turret) || !InArc(turret, target);
        }

        /// <summary>
        /// Checks a player attack order. Shows the rejection message and
        /// returns false when the order must be refused.
        /// </summary>
        public static bool AllowOrderAttack(Thing turret, LocalTargetInfo target)
        {
            if (Switching(turret))
            {
                string key = CompTurretMount.For(turret).Lifted ? "HD_TurretMount_Lifted" : "HD_TurretMount_Switching";
                Messages.Message(key.Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            if (InArc(turret, target))
            {
                return true;
            }

            Messages.Message("HD_TurretTargetOutsideTraverse".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }

        /// <summary>Selection overlay: the edges of the arc currently in force.</summary>
        public static void DrawSelectionArc(Thing turret)
        {
            TurretTraverseLimit limit = ActiveLimit(turret, out float facing);
            DrawArc(limit, turret.TrueCenter().ToNative(), facing, ArcLength(turret.def));
        }

        public static void ClampTop(TurretTop top)
        {
            Building_Turret turret = ParentTurret(top);
            if (turret == null)
            {
                return;
            }

            bool switching = Switching(turret);
            TurretTraverseLimit limit = ActiveLimit(turret, out float facing);
            if (limit == null && !switching)
            {
                return;
            }

            LocalTargetInfo target = turret.CurrentTarget;
            if (target.IsValid && (switching || !InArc(turret, target)))
            {
                ResetTargets(turret);
            }

            if (limit == null)
            {
                return;
            }

            float delta = DeltaAngle(facing, top.CurRotation);
            float clamped = Math.Clamp(delta, -limit.leftDegrees, limit.rightDegrees);
            if (clamped != delta)
            {
                top.CurRotation = facing + clamped;
            }
        }

        /// <summary>Draws the two edges of the field of fire from the building center.</summary>
        public static void DrawArc(TurretTraverseLimit limit, Vector3 center, float facing, float length)
        {
            if (limit == null || length <= 0f)
            {
                return;
            }

            DrawHeading(center, facing - limit.leftDegrees, length, SimpleColor.Orange);
            DrawHeading(center, facing + limit.rightDegrees, length, SimpleColor.Orange);
        }

        public static void DrawHeading(Vector3 center, float heading, float length, SimpleColor color)
        {
            float radians = heading * (MathF.PI / 180f);
            Vector3 end = center + new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians)) * length;
            GenDraw.DrawLineBetween(center.ToGame(), end.ToGame(), color);
        }

        public static float ArcLength(ThingDef def)
        {
            VerbProperties verb = def?.building?.turretGunDef?.Verbs?.Count > 0 ? def.building.turretGunDef.Verbs[0] : null;
            return verb == null ? 0f : Math.Min(verb.range, 60f);
        }
    }

    [HarmonyPatch(typeof(Building_TurretGun), "IsValidTarget")]
    public static class Patch_BuildingTurretGun_IsValidTarget_Traverse
    {
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Building_TurretGun __instance, Thing t, ref bool __result)
        {
            if (__result && TurretTraverseUtility.RejectsTarget(__instance, t))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack))]
    public static class Patch_BuildingTurretGun_OrderAttack_Traverse
    {
        public static bool Prefix(Building_TurretGun __instance, LocalTargetInfo targ)
        {
            return TurretTraverseUtility.AllowOrderAttack(__instance, targ);
        }
    }

    [HarmonyPatch(typeof(TurretTop), nameof(TurretTop.TurretTopTick))]
    public static class Patch_TurretTop_TurretTopTick_Traverse
    {
        public static void Postfix(TurretTop __instance) => TurretTraverseUtility.ClampTop(__instance);
    }

    [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.DrawExtraSelectionOverlays))]
    public static class Patch_BuildingTurretGun_DrawExtraSelectionOverlays_Traverse
    {
        public static void Postfix(Building_TurretGun __instance) => TurretTraverseUtility.DrawSelectionArc(__instance);
    }
}
