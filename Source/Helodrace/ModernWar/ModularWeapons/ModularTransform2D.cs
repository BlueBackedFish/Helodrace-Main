using System.Numerics;

namespace Helodrace.ModernWar
{
    public static class ModularTransform2D
    {
        // The graph uses mathematical X/Z angles; the world uses positive yaw.
        public static Vector2 RotateForWorldYaw(Vector2 value, float degrees)
        {
            Vector3 rotated = Vector3.Transform(new Vector3(value.X, 0f, value.Y),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * Mathf.Deg2Rad));
            return new Vector2(rotated.X, rotated.Z);
        }
    }
}
