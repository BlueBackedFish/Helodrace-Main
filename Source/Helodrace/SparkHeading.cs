using System.Numerics;

namespace Helodrace
{
    /// <summary>
    /// Spark textures (Textures/Effects/Spark) are streaks pointing up the texture at zero rotation, not dots. Anything
    /// drawn with one turns to the way it moves on the screen, the drawn height included (a falling streak points down
    /// the screen). Standing still keeps the last heading. <see cref="FleckFallingSpark"/> uses the same convention.
    /// </summary>
    public static class SparkHeading
    {
        /// <summary>Smallest on-screen move, cells, that changes the heading.</summary>
        public const float MinMove = 0.0005f;

        /// <summary>
        /// Heading, degrees as RimWorld rotations (<see cref="SpatialMath.FlatAngle"/>), of the on-screen move
        /// <paramref name="move"/> (X, Z); <paramref name="previous"/> when the move is too small to tell.
        /// </summary>
        public static float Of(Vector3 move, float previous)
        {
            move.Y = 0f;
            return move.X * move.X + move.Z * move.Z < MinMove * MinMove ? previous : SpatialMath.FlatAngle(move);
        }

        /// <summary>Heading of the on-screen move from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public static float Toward(Vector3 from, Vector3 to, float previous) => Of(to - from, previous);

        /// <summary>Rotation of a flat mesh on the screen plane turned to <paramref name="degrees"/>.</summary>
        public static Quaternion Rotation(float degrees)
            => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * (System.MathF.PI / 180f));
    }
}
