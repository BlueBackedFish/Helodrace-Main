using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using ShowMeYourHands;
using Verse;

namespace HelodraceHands
{
    [StaticConstructorOnStartup]
    internal static class GraphRifleHandsBootstrap
    {
        static GraphRifleHandsBootstrap()
        {
            new Harmony("BlueBackedFish.Helodrace.Hands").PatchAll(typeof(GraphRifleHandsBootstrap).Assembly);
        }
    }

    /// <summary>
    /// Show Me Your Hands draws hands only on a weapon whose vanilla aiming draw it saw this frame, at the place that draw
    /// reported. A graph rifle is drawn by its own renderer in place of the vanilla draw, so it reports the draw itself.
    /// </summary>
    [HarmonyPatch(typeof(GraphWeaponWorldRenderer), nameof(GraphWeaponWorldRenderer.DrawAiming))]
    internal static class GraphRifleDrawReportPatch
    {
        private static readonly Func<Thing, UnityEngine.Vector3, float, bool> SaveLocation =
            AccessTools.MethodDelegate<Func<Thing, UnityEngine.Vector3, float, bool>>(
                AccessTools.Method(typeof(PawnRenderer_DrawEquipmentAiming), "TrySaveWeaponLocation"));

        private static void Postfix(Thing equipment, System.Numerics.Vector3 drawLoc, float aimAngle)
        {
            // Show Me Your Hands' contract: the draw position as UnityEngine.Vector3, made here at the boundary only.
            SaveLocation(equipment, new UnityEngine.Vector3(drawLoc.X, drawLoc.Y, drawLoc.Z), aimAngle);
            if (!PawnRenderer_DrawEquipmentAiming.WasWeaponDrawn(equipment)) PawnRenderer_DrawEquipmentAiming.RecordWeaponDraw(equipment);
        }
    }

    /// <summary>
    /// Show Me Your Hands copies a weapon def's hand offsets into the pawn's <see cref="HandDrawer"/> and then draws
    /// them in this overload. A graph rifle's hands depend on its parts: the firing hand on the fitted pistol grip, the
    /// support hand where its hold puts it (a foregrip, the magazine well, the stock on a bipod). Its offsets are
    /// x toward the muzzle and z up, in units of the weapon's draw size, with y the layer: the firing hand over the
    /// rifle, the support hand under it.
    /// </summary>
    [HarmonyPatch]
    internal static class GraphRifleHandsPatch
    {
        private const float FiringLayer = 0.1f, SupportLayer = -0.1f;
        // Private members of HandDrawer, in Show Me Your Hands' own types.
        private static readonly AccessTools.FieldRef<HandDrawer, UnityEngine.Vector3> MainHand =
            AccessTools.FieldRefAccess<HandDrawer, UnityEngine.Vector3>("MainHand");
        private static readonly AccessTools.FieldRef<HandDrawer, UnityEngine.Vector3> OffHand =
            AccessTools.FieldRefAccess<HandDrawer, UnityEngine.Vector3>("OffHand");
        private static readonly Func<Thing, UnityEngine.Vector2> WeaponDrawSize =
            AccessTools.MethodDelegate<Func<Thing, UnityEngine.Vector2>>(AccessTools.Method(typeof(HandDrawer), "getWeaponDrawSize"));

        private static MethodBase TargetMethod()
            => AccessTools.GetDeclaredMethods(typeof(HandDrawer)).First(m => m.Name == "DrawHandsOnWeapon" && m.GetParameters().Length == 6);

        private static void Prefix(HandDrawer __instance, Thing mainHandWeapon)
        {
            CompGraphModularWeapon graph = mainHandWeapon?.TryGetComp<CompGraphModularWeapon>();
            if (graph == null || !graph.TryGetHands(out System.Numerics.Vector2 firing, out System.Numerics.Vector2? support)) return;
            // The hands are placed at offset times this size; the rifle is drawn in cells.
            UnityEngine.Vector2 size = WeaponDrawSize(mainHandWeapon);
            float sx = Math.Abs(size.x) > 0.001f ? size.x : 1f, sy = Math.Abs(size.y) > 0.001f ? size.y : 1f;
            MainHand(__instance) = new UnityEngine.Vector3(firing.X / sx, FiringLayer, firing.Y / sy);
            OffHand(__instance) = support.HasValue
                ? new UnityEngine.Vector3(support.Value.X / sx, SupportLayer, support.Value.Y / sy)
                : UnityEngine.Vector3.zero;
        }
    }
}
