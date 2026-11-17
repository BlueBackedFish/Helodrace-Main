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
    /// re-laid. Angles are measured from the building's facing; left is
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

        public static bool InArc(Thing turret, LocalTargetInfo target)
        {
            TurretTraverseLimit limit = LimitFor(turret?.def);
            if (limit == null || !target.IsValid)
            {
                return true;
            }

            Vector3 offset = target.CenterVector3.ToNative() - turret.TrueCenter().ToNative();
            float delta = DeltaAngle(turret.Rotation.AsAngle, Heading(offset));
            return delta >= -limit.leftDegrees && delta <= limit.rightDegrees;
        }

        public static void ClampTop(TurretTop top)
        {
            if (!(ParentTurret(top) is Building_TurretGun turret))
            {
                return;
            }

            TurretTraverseLimit limit = LimitFor(turret.def);
            if (limit == null)
            {
                return;
            }

            if (turret.CurrentTarget.IsValid && !InArc(turret, turret.CurrentTarget))
            {
                // Clear the current target first: resetting the forced target may
                // immediately pick a new target, which must stay selected.
                ResetCurrentTarget(turret);
                ResetForcedTarget(turret);
            }

            float facing = turret.Rotation.AsAngle;
            float delta = DeltaAngle(facing, top.CurRotation);
            float clamped = Math.Clamp(delta, -limit.leftDegrees, limit.rightDegrees);
            if (clamped != delta)
            {
                top.CurRotation = facing + clamped;
            }
        }

        /// <summary>Draws the two edges of the field of fire from the building center.</summary>
        public static void DrawArc(ThingDef def, Vector3 center, Rot4 rot, float length)
        {
            TurretTraverseLimit limit = LimitFor(def);
            if (limit == null || length <= 0f)
            {
                return;
            }

            DrawEdge(center, rot.AsAngle - limit.leftDegrees, length);
            DrawEdge(center, rot.AsAngle + limit.rightDegrees, length);
        }

        private static void DrawEdge(Vector3 center, float heading, float length)
        {
            float radians = heading * (MathF.PI / 180f);
            Vector3 end = center + new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians)) * length;
            GenDraw.DrawLineBetween(center.ToGame(), end.ToGame(), SimpleColor.Orange);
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
            if (__result && !TurretTraverseUtility.InArc(__instance, t))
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
            if (TurretTraverseUtility.InArc(__instance, targ))
            {
                return true;
            }

            Messages.Message("HD_TurretTargetOutsideTraverse".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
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
        public static void Postfix(Building_TurretGun __instance)
        {
            TurretTraverseUtility.DrawArc(__instance.def, __instance.TrueCenter().ToNative(), __instance.Rotation,
                TurretTraverseUtility.ArcLength(__instance.def));
        }
    }
}
