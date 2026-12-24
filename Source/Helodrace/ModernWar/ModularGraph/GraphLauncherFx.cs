using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Effects of 40mm launchers: a graph launcher (M79, M32), or the underbarrel launcher of a graph rifle. The launcher fires through its own verb, whose
    /// sound is the project's 40mm launcher report (the M79's <c>Shot_IncendiaryLauncher</c>); the rifle's generated
    /// report, casing and bolt cycle do not play for it. Its flash and smoke come from the launcher barrel's muzzle.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GraphLauncherFx
    {
        /// <summary>A short 40x46mm tube: low pressure, so a small flash and a soft smoke puff rather than a rifle's.</summary>
        private static readonly GraphMuzzleSettings Settings = new GraphMuzzleSettings { barrelInches = 12f, energy = 0.18f };

        // The vanilla flash is drawn at the pawn, not at the launcher; the generated one replaces it.
        static GraphLauncherFx()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.Verbs == null || def.GetCompProperties<CompProperties_GraphModularWeapon>() == null) continue;
                foreach (VerbProperties verb in def.Verbs)
                    if (verb.verbClass == typeof(Verb_ShootModularUnderbarrel) || verb.verbClass == typeof(Verb_ShootM79)) verb.muzzleFlashScale = 0f;
            }
        }

        public static void Shot(CompGraphModularWeapon comp, Map map, GraphAimPose pose) => Shot(comp, map, pose, comp.Assembly.LauncherMuzzle);

        public static void Shot(CompGraphModularWeapon comp, Map map, GraphAimPose pose, Vector2? muzzle)
        {
            if (muzzle == null) return;
            Vector3 at = GraphWeaponWorldRenderer.CanvasToWorld(comp, muzzle.Value, pose);
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.Muzzle(GraphMuzzleFx.For(Settings), at, pose);
        }
    }
}
