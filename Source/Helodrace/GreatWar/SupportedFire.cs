using System;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using Helodrace.Tactical;
using RimWorld;
using Verse;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    public enum SupportedFireKind : byte
    {
        None,
        /// <summary>Standing low behind cover, the gun laid on top of it.</summary>
        Cover,
        /// <summary>Lying down behind the gun: in the open, or beside a wall too high to shoot over.</summary>
        Prone,
    }

    /// <summary>
    /// How the wielder of a gun rests it while a sharpshooter mode that asks for it is on (<see cref="CompSharpshooterWeapon.UsesSupportedFire"/>).
    /// Settled, the shooter hits more often, and one lying down is harder to hit from a distance. The state moves with the
    /// game's ticks; drawing, which may run in parallel, only reads it.
    /// </summary>
    public sealed class SupportedFire
    {
        private const int SettleTicks = 24, RiseTicks = 10;
        /// <summary>An undrafted shooter keeps the position this long after the last shot.</summary>
        private const int HoldTicks = 180;
        private const float TurnPerTick = 9f;
        /// <summary>Cover lower than this does not carry a gun.</summary>
        private const float LowestCover = 0.2f;

        /// <summary>Hit chance of a settled shooter, over the mode's own.</summary>
        public const float AccuracyFactor = 1.1f;
        /// <summary>Chance to hit a shooter lying down, from <see cref="ProneFromDistance"/> cells on.</summary>
        public const float ProneIncomingFactor = 0.7f, ProneFromDistance = 4.5f;

        // Cells, on an adult.
        private const float ProneBack = 0.2f, ProneShoulder = 0.55f, WallSide = 0.62f, WallBack = 0.38f;
        private const float CoverLean = 0.14f, CoverReach = 0.08f, CoverDrop = 0.06f;
        private const float CrouchHeight = 0.9f;

        public SupportedFireKind Kind { get; private set; }
        /// <summary>0 standing, 1 settled.</summary>
        public float Amount { get; private set; }
        /// <summary>Where the shooter faces, degrees clockwise from north.</summary>
        public float Angle { get; private set; }
        /// <summary>From a wall the shooter lies to the open side of it: which way, in cells.</summary>
        private Vector3 side;
        private int lastAimTick = -HoldTicks - 1;

        public bool Settled => Kind != SupportedFireKind.None && Amount >= 1f;

        public bool Active => Kind != SupportedFireKind.None && Amount > 0f;

        public void Reset() { Kind = SupportedFireKind.None; Amount = 0f; side = Vector3.Zero; lastAimTick = -HoldTicks - 1; }

        /// <summary>The position <paramref name="pawn"/> is in with the gun in hand, or null when standing as usual.</summary>
        public static SupportedFire For(Pawn pawn)
        {
            SupportedFire fire = pawn?.equipment?.Primary?.GetComp<CompSharpshooterWeapon>()?.Supported;
            return fire != null && fire.Active && pawn.Spawned && !pawn.Downed && !pawn.Dead ? fire : null;
        }

        public void Tick(Pawn pawn, CompSharpshooterWeapon weapon, int tick)
        {
            if (!pawn.Spawned || pawn.Downed || pawn.Dead) { Reset(); return; }
            SupportedFireKind wanted = SupportedFireKind.None;
            Vector3 open = Vector3.Zero;
            float angle = Angle;
            if (weapon.altModeActive && weapon.UsesSupportedFire && weapon.CanUseSharpshooterMode && pawn.pather?.MovingNow != true
                && pawn.GetPosture() == PawnPosture.Standing && !pawn.Swimming && !TacticalHighSpeedMovementUtility.IsSliding(pawn)
                && TryAim(pawn, weapon, tick, ref angle))
                wanted = Choose(pawn, angle, out open);

            if (Kind == SupportedFireKind.None && wanted != SupportedFireKind.None) { Kind = wanted; Angle = angle; side = open; }
            if (Kind == SupportedFireKind.None) return;
            // From one position to the other the shooter gets up first.
            if (wanted == Kind && (side == open || Amount <= 0f))
            {
                side = open;
                Amount = Math.Min(1f, Amount + 1f / SettleTicks);
                float turn = Mathf.DeltaAngle(Angle, angle);
                Angle = Mathf.Repeat(Angle + Math.Clamp(turn, -TurnPerTick, TurnPerTick), 360f);
                return;
            }
            Amount = Math.Max(0f, Amount - 1f / RiseTicks);
            if (Amount <= 0f) Kind = SupportedFireKind.None;
        }

        private bool TryAim(Pawn pawn, CompSharpshooterWeapon weapon, int tick, ref float angle)
        {
            if (pawn.stances?.curStance is Stance_Busy busy && busy.focusTarg.IsValid && weapon.IsModeVerb(busy.verb))
            {
                Vector3 to = (busy.focusTarg.HasThing ? busy.focusTarg.Thing.DrawPos : busy.focusTarg.Cell.ToVector3Shifted()).ToNative()
                    - pawn.DrawPos.ToNative();
                if (to.X * to.X + to.Z * to.Z > 0.001f) angle = Mathf.Repeat(MathF.Atan2(to.X, to.Z) * (180f / MathF.PI), 360f);
                lastAimTick = tick;
                return true;
            }
            if (TacticalAimUtility.IsAiming(pawn)) { angle = TacticalAimUtility.VisualAimAngle(pawn); return true; }
            if (Kind == SupportedFireKind.None) angle = pawn.Rotation.AsAngle;
            // Someone at everyday work with the mode left on stays on their feet.
            return pawn.Drafted || tick - lastAimTick <= HoldTicks;
        }

        /// <summary>What there is to rest the gun on toward <paramref name="angle"/>.</summary>
        public static SupportedFireKind Choose(Pawn pawn, float angle, out Vector3 open)
        {
            open = Vector3.Zero;
            Map map = pawn.Map;
            Vector3 toward = Toward(angle);
            IntVec3 ahead = new IntVec3((int)MathF.Round(toward.X), 0, (int)MathF.Round(toward.Z)), straight = Rot4.FromAngleFlat(angle).FacingCell;
            if (Carries(pawn.Position + ahead, map) || Carries(pawn.Position + straight, map)) return SupportedFireKind.Cover;
            if (pawn.Position.GetTerrain(map)?.IsWater == true) return SupportedFireKind.None;
            if (Wall(pawn.Position + straight, map))
            {
                // The side the target is on first, then the other.
                float across = Mathf.DeltaAngle(Rot4.FromAngleFlat(angle).AsAngle, angle);
                IntVec3 right = Rot4.FromAngleFlat(angle).Rotated(RotationDirection.Clockwise).FacingCell;
                IntVec3 near = across >= 0f ? right : IntVec3.Zero - right, far = IntVec3.Zero - near;
                if (Clear(pawn.Position, near, straight, map)) open = new Vector3(near.x, 0f, near.z);
                else if (Clear(pawn.Position, far, straight, map)) open = new Vector3(far.x, 0f, far.z);
            }
            return SupportedFireKind.Prone;
        }

        private static bool Clear(IntVec3 from, IntVec3 beside, IntVec3 ahead, Map map)
            => (from + beside).InBounds(map) && (from + beside).Standable(map) && !Wall(from + beside + ahead, map);

        private static bool Carries(IntVec3 cell, Map map)
        {
            Thing cover = cell.InBounds(map) ? cell.GetCover(map) : null;
            return cover != null && cover.def.category != ThingCategory.Plant && cover.def.category != ThingCategory.Pawn
                && cover.def.Fillage == FillCategory.Partial && cover.def.fillPercent >= LowestCover;
        }

        private static bool Wall(IntVec3 cell, Map map)
            => cell.InBounds(map) && cell.GetEdifice(map) is Building building && building.def.Fillage == FillCategory.Full
                && !(building is Building_Door door && door.Open);

        private static Vector3 Toward(float angle)
            => new Vector3(MathF.Sin(angle * (MathF.PI / 180f)), 0f, MathF.Cos(angle * (MathF.PI / 180f)));

        private static float Size(Pawn pawn) => HelodRace.IsHelod(pawn) ? HelodAimHeight.Frame(pawn) : 1f;

        private float Eased => Amount * Amount * (3f - 2f * Amount);

        /// <summary>How far the middle of the settled body is from where the pawn stands.</summary>
        private Vector3 BodyShift(Pawn pawn)
        {
            if (Kind == SupportedFireKind.Cover) return Toward(Angle) * CoverLean;
            Vector3 shift = Toward(Angle) * -(side == Vector3.Zero ? ProneBack : WallBack);
            return shift * Size(pawn) + side * WallSide;
        }

        /// <summary>What to add to the game's own position of the aimed gun; <paramref name="standing"/> is that for a shooter on their feet.</summary>
        public Vector3 GunOffset(Pawn pawn, float aimAngle, Vector3 standing)
        {
            Vector3 settled = Kind == SupportedFireKind.Cover
                ? standing + BodyShift(pawn) + Toward(aimAngle) * CoverReach - new Vector3(0f, 0f, CoverDrop)
                : BodyShift(pawn) + Toward(aimAngle) * (ProneShoulder * Size(pawn));
            return Vector3.Lerp(standing, settled, Eased);
        }

        /// <summary>Lays the standing body down, or leans it on the cover.</summary>
        public void Apply(Pawn pawn, ref PawnDrawParms parms)
        {
            float eased = Eased;
            Vector3 at = parms.matrix.Position().ToNative(), shift = BodyShift(pawn) * eased;
            float turned = 0f;
            var scale = Vector3.One;
            Vector3 pivot = at;
            if (Kind == SupportedFireKind.Prone)
            {
                turned = Mathf.DeltaAngle(0f, Angle) * eased;
                // Face down, seen from the back, once they are nearly down.
                if (Amount >= 0.5f) parms.facing = Rot4.North;
            }
            else
            {
                scale.Z = 1f + (CrouchHeight - 1f) * eased;
                pivot.Z -= Patch_PawnRenderer_GetDrawParms_HelodBody.Feet * Size(pawn);
            }
            Quaternion turn = HelodAppendageAnimation.RotationAboutUp(turned);
            Vector3 move = pivot + shift - Vector3.Transform(pivot * scale, turn);
            // Engine contract: PawnDrawParms.matrix is a game matrix.
            parms.matrix = SpatialMath.CreateTransform(move, turn, scale).ToGame() * parms.matrix;
        }
    }

    /// <summary>Shots at a shooter lying down. Up close it makes no difference.</summary>
    [HarmonyPatch(typeof(ShotReport))]
    public static class Patch_ShotReport_ProneTarget
    {
        private static readonly AccessTools.StructFieldRef<ShotReport, TargetInfo> Target = AccessTools.StructFieldRefAccess<ShotReport, TargetInfo>("target");
        private static readonly AccessTools.StructFieldRef<ShotReport, float> Distance = AccessTools.StructFieldRefAccess<ShotReport, float>("distance");

        private static bool Applies(ref ShotReport report)
            => Target(ref report).Thing is Pawn pawn && Distance(ref report) >= SupportedFire.ProneFromDistance
                && SupportedFire.For(pawn) is SupportedFire { Settled: true, Kind: SupportedFireKind.Prone };

        [HarmonyPostfix, HarmonyPatch("get_AimOnTargetChance_StandardTarget")]
        public static void Chance(ShotReport __instance, ref float __result)
        {
            if (Applies(ref __instance)) __result *= SupportedFire.ProneIncomingFactor;
        }

        [HarmonyPostfix, HarmonyPatch(nameof(ShotReport.GetTextReadout))]
        public static void Readout(ShotReport __instance, ref string __result)
        {
            if (Applies(ref __instance))
                __result += "\n" + "HD_SupportedFire_ProneTarget".Translate(SupportedFire.ProneIncomingFactor.ToStringPercent()).Resolve();
        }
    }

    [HarmonyPatch(typeof(PawnRenderer), "GetDrawParms")]
    public static class Patch_PawnRenderer_GetDrawParms_SupportedFire
    {
        private const PawnRenderFlags StillPictures = PawnRenderFlags.Portrait | PawnRenderFlags.Cache | PawnRenderFlags.Statue;

        public static void Postfix(Pawn ___pawn, ref PawnDrawParms __result)
        {
            if ((__result.flags & StillPictures) != 0 || __result.posture != PawnPosture.Standing || __result.swimming) return;
            SupportedFire.For(___pawn)?.Apply(___pawn, ref __result);
        }
    }
}
