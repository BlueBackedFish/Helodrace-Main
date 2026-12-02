// Stand-ins for Main types the CROWS sources reference but these checks do not exercise:
// the placement ghost, the mixed belt and the mass stat.
using System.Collections.Generic;
using Verse;
using Vector3 = System.Numerics.Vector3;
using NativeColor = Waylith.Math.Color;

namespace Helodrace
{
    public interface ITurretGhostLayers { void DrawGhostLayers(ThingDef def, Vector3 center, Rot4 rot, NativeColor ghostCol); }
    public static class TurretGhostUtility { public static void DrawLayer(ref Vector3 pos, string texPath, float angleDegrees, float size, NativeColor ghostCol) { } }
    public sealed class MixedBeltExtension : DefModExtension { public List<ThingDef> defaultSequence = new List<ThingDef>(); }
    public static class MixedAmmoUtility { public static ThingDef At(List<ThingDef> sequence, int index) => sequence == null || sequence.Count == 0 ? null : sequence[index % sequence.Count]; }
    public sealed class CompMixedBelt : ThingComp { public ThingDef CurrentProjectile(ThingDef gun) => null; public void NotifyShotFired() { } }
}
namespace RimWorld
{
    public class StatDef : Def { }
}
namespace Helodrace
{
    public sealed class CompTurretMount { public float AccuracyFactor => 1f; public static CompTurretMount For(Verse.Thing thing) => null; }
}
