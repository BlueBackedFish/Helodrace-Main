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
        internal const PawnRenderFlags StillPictures = PawnRenderFlags.Portrait | PawnRenderFlags.Cache | PawnRenderFlags.Statue;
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
        /// <summary>Lying seen from the side: the head is held up on the neck, and the gun lies in the shoulder under the eye.</summary>
        private const float SideHeadLift = 0.1f, SideHeadDraw = 0.07f, SideShoulder = 0.3f, SideGunHeight = -0.13f;
        /// <summary>The body lies at an angle to the gun, turned about the shoulders or, from the back, the head over the gun: degrees seen from the side and from the back.</summary>
        private const float SideSkew = 36f, BackSkew = 10f, SidePivot = 0.25f, BackPivot = 0.45f;
        /// <summary>Seen from the back, the head is drawn in toward the shoulders.</summary>
        private const float BackHeadDraw = 0.08f;
        /// <summary>How far past the diagonal the aim turns before the body is shown from another side.</summary>
        private const float ViewSlack = 5f;
        private const float CoverLean = 0.14f, CoverReach = 0.08f, CoverDrop = 0.02f;
        private const float CrouchHeight = 0.9f;

        public SupportedFireKind Kind { get; private set; }
        /// <summary>0 standing, 1 settled.</summary>
        public float Amount { get; private set; }
        /// <summary>Where the shooter faces, degrees clockwise from north.</summary>
        public float Angle { get; private set; }
        /// <summary>From a wall the shooter lies to the open side of it: which way, in cells.</summary>
        private Vector3 side;
        /// <summary>The side a shooter lying down is seen from: their own side aiming east or west, else their back.</summary>
        private Rot4 view = Rot4.North;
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

            if (Kind == SupportedFireKind.None && wanted != SupportedFireKind.None) { Kind = wanted; Angle = angle; side = open; view = Rot4.FromAngleFlat(angle); }
            if (Kind == SupportedFireKind.None) return;
            // From one position to the other the shooter gets up first.
            if (wanted == Kind && (side == open || Amount <= 0f))
            {
                side = open;
                Amount = Math.Min(1f, Amount + 1f / SettleTicks);
                float turn = Mathf.DeltaAngle(Angle, angle);
                Angle = Mathf.Repeat(Angle + Math.Clamp(turn, -TurnPerTick, TurnPerTick), 360f);
                if (Math.Abs(Mathf.DeltaAngle(view.AsAngle, Angle)) > 45f + ViewSlack) view = Rot4.FromAngleFlat(Angle);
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

        /// <summary>Turn of the body from the line of the gun, clockwise: the legs lie toward the viewer, or to the left of the gun.</summary>
        private float Skew => view == Rot4.East ? -SideSkew : view == Rot4.West ? SideSkew : BackSkew;

        /// <summary>What to add to the game's own position of the aimed gun; <paramref name="standing"/> is that for a shooter on their feet.</summary>
        public Vector3 GunOffset(Pawn pawn, float aimAngle, Vector3 standing)
        {
            Vector3 settled = Kind == SupportedFireKind.Cover
                ? standing + BodyShift(pawn) + Toward(aimAngle) * CoverReach - new Vector3(0f, 0f, CoverDrop)
                : view.IsHorizontal
                    ? BodyShift(pawn) + (Toward(aimAngle) * SideShoulder + new Vector3(0f, 0f, SideGunHeight)) * Size(pawn)
                    : BodyShift(pawn) + Toward(aimAngle) * (ProneShoulder * Size(pawn));
            return Vector3.Lerp(standing, settled, Eased);
        }

        /// <summary>
        /// Lying down, the head looks along the gun, held up when seen from the side: its turn against the body, and its move
        /// in the body's own plane.
        /// </summary>
        public bool TryTurnHead(Pawn pawn, out float turn, out Vector3 move)
        {
            turn = 0f;
            move = Vector3.Zero;
            if (Kind != SupportedFireKind.Prone) return false;
            turn = -Skew * Eased;
            if (!view.IsHorizontal)
            {
                move = new Vector3(0f, 0f, -BackHeadDraw * Size(pawn) * Eased);
                return true;
            }
            float back = view == Rot4.East ? -1f : 1f;
            move = Vector3.Transform(new Vector3(back * SideHeadLift * Size(pawn) * Eased, 0f, 0f), HelodAppendageAnimation.RotationAboutUp(turn))
                - new Vector3(0f, 0f, SideHeadDraw * Size(pawn) * Eased);
            turn += 90f * back * Eased;
            return true;
        }

        /// <summary>How much of the standing shooter's hold on the gun shows, <paramref name="standing"/> being that without a rest.</summary>
        public float Shouldered(float standing) => Kind == SupportedFireKind.Cover ? Math.Max(standing, Eased) : standing * (1f - Eased);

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
                turned = (Mathf.DeltaAngle(0f, Angle) + Skew) * eased;
                shift += (Toward(Angle) - Toward(Angle + Skew)) 
                    * ((view.IsHorizontal ? SidePivot : BackPivot) * Size(pawn) * eased);
                // On the belly: seen from the side, or from the back once they are nearly down.
                if (view.IsHorizontal) parms.facing = view;
                else if (Amount >= 0.5f) parms.facing = Rot4.North;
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

    /// <summary>Hair, ears, face and headgear hang off the head and follow it.</summary>
    [HarmonyPatch(typeof(PawnRenderNodeWorker_Head))]
    public static class Patch_PawnRenderNodeWorker_Head_SupportedFire
    {
        private static bool TryTurn(PawnDrawParms parms, out float turn, out Vector3 move)
        {
            turn = 0f;
            move = Vector3.Zero;
            if ((parms.flags & SupportedFire.StillPictures) != 0 || parms.posture != PawnPosture.Standing || parms.swimming || parms.pawn == null) return false;
            Vector3 standing = HelodAimHeight.HeadMove(parms.pawn, parms.facing);
            bool turned = SupportedFire.For(parms.pawn)?.TryTurnHead(parms.pawn, out turn, out move) == true;
            move += standing;
            return turned || standing != Vector3.Zero;
        }

        // Engine contract: the worker returns the game's vector and quaternion.
        [HarmonyPostfix, HarmonyPatch(nameof(PawnRenderNodeWorker_Head.OffsetFor))]
        public static void Offset(PawnDrawParms parms, ref UnityEngine.Vector3 __result)
        {
            if (TryTurn(parms, out _, out Vector3 move)) __result = (__result.ToNative() + move).ToGame();
        }

        [HarmonyPostfix, HarmonyPatch(nameof(PawnRenderNodeWorker_Head.RotationFor))]
        public static void Rotation(PawnDrawParms parms, ref UnityEngine.Quaternion __result)
        {
            if (TryTurn(parms, out float turn, out _) && turn != 0f) __result *= HelodAppendageAnimation.RotationAboutUp(turn).ToGame();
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
        public static void Postfix(Pawn ___pawn, ref PawnDrawParms __result)
        {
            if ((__result.flags & SupportedFire.StillPictures) != 0 || __result.posture != PawnPosture.Standing || __result.swimming) return;
            SupportedFire.For(___pawn)?.Apply(___pawn, ref __result);
        }
    }
}
