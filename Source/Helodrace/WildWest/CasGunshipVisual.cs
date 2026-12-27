using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// The MH-60M DAP in flight, seen from straight above. Its Hellfires are the projectile's own texture, one per rail
    /// between the outline and the airframe, so a missile that has been fired is simply not drawn and leaves its rail
    /// bare. Sprites and the rail table come from ArtSource/MH60MLowPoly/sprite_compose.py.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class HelodCasGunshipVisual
    {
        public const string TextureRoot = "Effects/CAS/MH60M/HD_MH60M_DAP_";
        // Same metres per cell as the transport MH-60M.
        public const float DrawSize = 16f;
        public const float MuzzleForwardOffset = 3.3f;
        public const float MuzzleSideOffset = 1.35f;
        // At the level-flight scale of 1.15 this is the size the launched missile starts at (DrawFallingBomb).
        private const float MissileDrawSize = 2.28f;
        private const float MissileOutlineDrawSize = 2.85f;
        private const int RotorFrameTicks = 2;
        // The transport's rotor frames were drawn for a camera at 64 degrees; stretched back to a circle here.
        private static readonly Vector2 RotorSize = new Vector2(16f, 17.802f);
        private static readonly Vector2 RotorTextureOffset = new Vector2(-1.312f, -1.2f);
        private static readonly Vector2 RotorHub = new Vector2(0f, 1.57f);

        private struct Rail
        {
            public readonly Vector2 Offset;
            public readonly int FireIndex;

            public Rail(float side, float forward, int fireIndex)
            {
                Offset = new Vector2(side, forward);
                FireIndex = fireIndex;
            }
        }

        // Cells from the middle of the sprite (side, forward), bottom to top. The outer launchers empty first, then
        // the inner ones column by column; the sides alternate.
        private static readonly Rail[] Rails =
        {
            new Rail(-1.681f, 1.714f, 5),
            new Rail(-1.436f, 1.714f, 9),
            new Rail(1.436f, 1.714f, 8),
            new Rail(1.681f, 1.714f, 4),
            new Rail(-2.228f, 1.705f, 1),
            new Rail(-1.936f, 1.705f, 3),
            new Rail(-1.705f, 1.705f, 7),
            new Rail(-1.412f, 1.705f, 11),
            new Rail(1.412f, 1.705f, 10),
            new Rail(1.705f, 1.705f, 6),
            new Rail(1.936f, 1.705f, 2),
            new Rail(2.228f, 1.705f, 0)
        };

        private static readonly Material OutlineMaterial = Load(TextureRoot + "Outline");
        private static readonly Material BodyMaterial = Load(TextureRoot + "Body");
        private static readonly Material MissileOutlineMaterial = Load(TextureRoot + "MissileOutline");
        private static readonly Material MissileMaterial = Load("Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off");
        private static readonly Material[] RotorMaterials =
        {
            Load("Effects/Aircraft/MH60M/HD_MH60M_1Fly"), Load("Effects/Aircraft/MH60M/HD_MH60M_2Fly"),
            Load("Effects/Aircraft/MH60M/HD_MH60M_3Fly"), Load("Effects/Aircraft/MH60M/HD_MH60M_4Fly")
        };

        private static Material Load(string path) => MaterialPool.MatFrom(path, ShaderDatabase.Transparent);

        public static void Draw(HelodCasStrike strike, int now, int loadedMissiles)
        {
            if (!strike.ShouldDrawAircraft(now))
            {
                return;
            }
            Vector3 position = strike.AircraftDrawPosition(now);
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            Vector2 heading = strike.AircraftDrawDirection(now);
            float scale = strike.AircraftDrawScale(now);
            Quaternion rotation = Quaternion.AngleAxis(
                Mathf.Atan2(heading.X, heading.Y) * Mathf.Rad2Deg, Vector3.UnitY);

            int firstLoaded = Rails.Length - loadedMissiles;
            DrawMissiles(position, 0.01f, heading, rotation, scale, MissileOutlineDrawSize,
                MissileOutlineMaterial, firstLoaded);
            DrawPart(position, 0.02f, rotation, new Vector2(DrawSize, DrawSize) * scale, OutlineMaterial);
            DrawMissiles(position, 0.03f, heading, rotation, scale, MissileDrawSize, MissileMaterial, firstLoaded);
            DrawPart(position, 0.05f, rotation, new Vector2(DrawSize, DrawSize) * scale, BodyMaterial);
            // The disc spins on its own, so it keeps its orientation while the airframe turns below it.
            Vector3 rotor = position + Turned(RotorHub, heading) * scale
                + new Vector3(RotorTextureOffset.X, 0f, RotorTextureOffset.Y) * scale;
            DrawPart(rotor, 0.06f, Quaternion.Identity, RotorSize * scale,
                RotorMaterials[now / RotorFrameTicks % RotorMaterials.Length]);
        }

        /// <summary>Where the missile fired as number <paramref name="fireIndex"/> hangs, from the aircraft's position.</summary>
        public static Vector3 RailOffset(int fireIndex, Vector2 heading, float scale)
        {
            for (int i = 0; i < Rails.Length; i++)
            {
                if (Rails[i].FireIndex == fireIndex)
                {
                    return Turned(Rails[i].Offset, heading) * scale;
                }
            }
            return Vector3.Zero;
        }

        private static void DrawMissiles(Vector3 position, float altitude, Vector2 heading, Quaternion rotation,
            float scale, float size, Material material, int firstLoaded)
        {
            for (int i = 0; i < Rails.Length; i++)
            {
                if (Rails[i].FireIndex >= firstLoaded)
                {
                    DrawPart(position + Turned(Rails[i].Offset, heading) * scale, altitude + i * 0.001f, rotation,
                        new Vector2(size, size) * scale, material);
                }
            }
        }

        private static Vector3 Turned(Vector2 offset, Vector2 heading)
        {
            return new Vector3(heading.Y * offset.X + heading.X * offset.Y, 0f,
                -heading.X * offset.X + heading.Y * offset.Y);
        }

        private static void DrawPart(Vector3 position, float altitude, Quaternion rotation, Vector2 size,
            Material material)
        {
            position.Y += altitude;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position, rotation,
                new Vector3(size.X, 1f, size.Y)).ToGame(), material, 0);
        }
    }
}
