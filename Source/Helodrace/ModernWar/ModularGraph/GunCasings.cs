using Verse;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The empty case an ordinary gun throws: a thrown mote that arcs out to the shooter's right and fades.</summary>
    public static class GunCasings
    {
        /// <summary>Cases thrown since startup (any gun, any launcher).</summary>
        public static int Thrown { get; private set; }

        /// <summary>Counts a case thrown by a launcher (see <see cref="Thrown"/>).</summary>
        public static void CountThrown() => Thrown++;

        public static void Throw(Map map, ThingDef moteDef, Vector3 at, float angle)
        {
            if (map == null || moteDef == null) return;
            MoteThrown casing = ThingMaker.MakeThing(moteDef) as MoteThrown;
            if (casing == null) return;
            casing.exactPosition = (at + new Vector3(0f, 0f, 0.05f)).ToGame();
            casing.exactRotation = Rand.Range(0f, 360f);
            casing.rotationRate = Rand.Range(-540f, 540f);
            casing.SetVelocity(angle + Rand.Range(-20f, 20f), Rand.Range(1.2f, 2f));
            GenSpawn.Spawn(casing, at.ToGame().ToIntVec3(), map);
            Thrown++;
        }
    }
}
