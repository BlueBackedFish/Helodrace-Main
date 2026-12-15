using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helodrace;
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

        private static void Postfix(CompGraphModularWeapon comp, Thing equipment, System.Numerics.Vector3 drawLoc, float aimAngle)
        {
            // Show Me Your Hands draws the hands a hair above or below the reported position; the rifle's parts are stacked
            // above its draw position by layer, so the hands are reported at its top to lie over the rifle, not under it.
            float top = GraphWeaponWorldRenderer.TopAltitude(comp);
            // Show Me Your Hands' contract: the draw position as UnityEngine.Vector3, made here at the boundary only.
            SaveLocation(equipment, new UnityEngine.Vector3(drawLoc.X, drawLoc.Y + top, drawLoc.Z), aimAngle);
            if (!PawnRenderer_DrawEquipmentAiming.WasWeaponDrawn(equipment)) PawnRenderer_DrawEquipmentAiming.RecordWeaponDraw(equipment);
        }
    }

    /// <summary>
    /// Show Me Your Hands sizes its hands for vanilla weapon pictures, which are drawn far larger than a pawn holds a graph
    /// rifle; on a graph rifle the hands are drawn smaller, to sit around its grip and handguard.
    /// </summary>
    [HarmonyPatch(typeof(ShowMeYourHandsMain), nameof(ShowMeYourHandsMain.GetMeshFromPawn))]
    internal static class GraphRifleHandSizePatch
    {
        /// <summary>Hand size on a graph rifle, as a share of Show Me Your Hands' own.</summary>
        private const float GraphRifleScale = 0.6f;
        private static readonly System.Collections.Generic.Dictionary<(float, bool), UnityEngine.Mesh> meshes =
            new System.Collections.Generic.Dictionary<(float, bool), UnityEngine.Mesh>();

        private static void Postfix(Pawn pawn, bool flipped, ref UnityEngine.Mesh __result)
        {
            if (__result == null || pawn?.equipment?.Primary?.TryGetComp<CompGraphModularWeapon>()?.Frame == null) return;
            float size = __result.bounds.size.x * GraphRifleScale;
            size = (float)Math.Round(size, 3);
            if (!meshes.TryGetValue((size, flipped), out UnityEngine.Mesh mesh))
            {
                mesh = MeshMakerPlanes.NewPlaneMesh(size, flipped);
                meshes[(size, flipped)] = mesh;
            }
            __result = mesh;
        }
    }

    /// <summary>
    /// Show Me Your Hands tints its hands with the pawn's skin color. A Helod's skin color is held white so that its painted
    /// skin textures are not tinted, which would draw white hands: bare Helod hands take the tone of the skin gene instead.
    /// Gloves and artificial hands keep their own colors.
    /// </summary>
    [HarmonyPatch(typeof(HandDrawer), "getHandColor")]
    internal static class HelodHandColorPatch
    {
        private static void Postfix(Pawn pawn, ref bool hasGloves, ref UnityEngine.Color secondColor, ref UnityEngine.Color __result)
        {
            if (hasGloves || !HelodRace.IsHelod(pawn)) return;
            UnityEngine.Color tone = HelodSkin.Tone(pawn);
            if (IsWhite(__result)) __result = tone;
            if (IsWhite(secondColor)) secondColor = tone;
        }

        private static bool IsWhite(UnityEngine.Color color) => color.r > 0.99f && color.g > 0.99f && color.b > 0.99f;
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
