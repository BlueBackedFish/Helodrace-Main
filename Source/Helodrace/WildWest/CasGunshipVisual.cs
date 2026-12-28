using System;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// The MH-60M DAP in flight: from its side while it heads roughly east or west, otherwise from straight above. Its
    /// Hellfires are the projectile's own texture, one per rail between the outline and the airframe, so a missile that
    /// has been fired is simply not drawn and leaves its rail bare. Sprites and the rail table come from
    /// ArtSource/MH60MLowPoly/sprite_compose.py.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class HelodCasGunshipVisual
    {
        public const string TextureRoot = "Effects/CAS/MH60M/HD_MH60M_DAP_";
        // Same metres per cell as the transport MH-60M.
        public const float DrawSize = 16f;
        public const float MuzzleForwardOffset = 3.3f;
        private const float MuzzleSideOffset = 1.35f;
        private const float MuzzleHeight = -0.14f;
        // Cosine of the 30 degrees off due east or west within which the side sprites are used. They are turned with the
        // heading, and further round the helicopter would look as if it were climbing or diving.
        private const float SideViewMinimumEast = 0.866f;
        // Sine and cosine of the 45 degrees above the horizon that the side sprites are seen from.
        private const float SideViewSlope = 0.7071f;
        // At the level-flight scale of 1.15 this is the size the launched missile starts at (DrawFallingBomb).
        private const float MissileDrawSize = 2.28f;
        private const float MissileOutlineDrawSize = 2.85f;
        private const int RotorFrameTicks = 2;
        // The rotor frames share the canvas of the transport's, drawn for a camera at 64 degrees; stretched back to a
        // circle here.
        private static readonly Vector2 RotorSize = new Vector2(16f, 17.802f);
        private static readonly Vector2 RotorTextureOffset = new Vector2(-1.312f, -1.2f);
        private static readonly Vector2 SideRotorSize = new Vector2(16f, 12.588f);
        private static readonly Vector2 SideRotorTextureOffset = new Vector2(-1.312f, -0.848f);
        // Cells to starboard, up and toward the nose, like the rails.
        private static readonly Vector3 RotorHub = new Vector3(0f, 1.492f, 1.57f);
        // The tail rotor turns on the starboard side, canted 20 degrees: one round picture that each view flattens.
        private static readonly Vector3 TailRotorHub = new Vector3(0.291f, 1.562f, -6.478f);
        private static readonly Vector2 TailRotorSize = new Vector2(0.94f, 2.748f);
        private static readonly Vector2 EastTailRotorSize = new Vector2(2.748f, 2.491f);
        private static readonly Vector2 WestTailRotorSize = new Vector2(2.748f, 1.161f);

        private struct Rail
        {
            public readonly Vector3 Offset;
            public readonly int FireIndex;

            public Rail(float side, float forward, float height, int fireIndex)
            {
                Offset = new Vector3(side, height, forward);
                FireIndex = fireIndex;
            }
        }

        // Cells from the middle of the aircraft (side, forward, height), bottom to top. The outer launchers empty first, then
        // the inner ones column by column; the sides alternate.
        private static readonly Rail[] Rails =
        {
            new Rail(-1.681f, 1.714f, -0.747f, 5),
            new Rail(-1.436f, 1.714f, -0.747f, 9),
            new Rail(1.436f, 1.714f, -0.747f, 8),
            new Rail(1.681f, 1.714f, -0.747f, 4),
            new Rail(-2.228f, 1.705f, -0.468f, 1),
            new Rail(-1.936f, 1.705f, -0.468f, 3),
            new Rail(-1.705f, 1.705f, -0.468f, 7),
            new Rail(-1.412f, 1.705f, -0.468f, 11),
            new Rail(1.412f, 1.705f, -0.468f, 10),
            new Rail(1.705f, 1.705f, -0.468f, 6),
            new Rail(1.936f, 1.705f, -0.468f, 2),
            new Rail(2.228f, 1.705f, -0.468f, 0)
        };

        private static readonly Material OutlineMaterial = Load(TextureRoot + "Outline");
        private static readonly Material BodyMaterial = Load(TextureRoot + "Body");
        private static readonly Material EastOutlineMaterial = Load(TextureRoot + "EastOutline");
        private static readonly Material EastBodyMaterial = Load(TextureRoot + "EastBody");
        private static readonly Material EastNearMaterial = Load(TextureRoot + "EastNear");
        private static readonly Material WestOutlineMaterial = Load(TextureRoot + "WestOutline");
        private static readonly Material WestBodyMaterial = Load(TextureRoot + "WestBody");
        private static readonly Material WestNearMaterial = Load(TextureRoot + "WestNear");
        private static readonly Material MissileOutlineMaterial = Load(TextureRoot + "MissileOutline");
        private static readonly Material MissileMaterial = Load("Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off");
        private static readonly Material[] RotorMaterials =
        {
            Load(TextureRoot + "Rotor1"), Load(TextureRoot + "Rotor2"),
            Load(TextureRoot + "Rotor3"), Load(TextureRoot + "Rotor4")
        };
        private static readonly Material[] TailRotorMaterials =
        {
            Load(TextureRoot + "TailRotor1"), Load(TextureRoot + "TailRotor2"),
            Load(TextureRoot + "TailRotor3"), Load(TextureRoot + "TailRotor4")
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
            Quaternion noseUp = Turn(heading);
            Vector2 size = new Vector2(DrawSize, DrawSize) * scale;
            int firstLoaded = Rails.Length - loadedMissiles;
            int rotorFrame = now / RotorFrameTicks % RotorMaterials.Length;
            Material rotor = RotorMaterials[rotorFrame];
            Material tailRotor = TailRotorMaterials[rotorFrame];
            Vector3 hub = position + Offset(RotorHub, heading) * scale;
            Vector3 tailHub = position + Offset(TailRotorHub, heading) * scale;

            DrawMissiles(position, 0.01f, heading, noseUp, scale, MissileOutlineDrawSize, MissileOutlineMaterial,
                firstLoaded, true, true);
            if (!IsSideView(heading))
            {
                DrawPart(position, 0.025f, noseUp, size, OutlineMaterial);
                DrawMissiles(position, 0.03f, heading, noseUp, scale, MissileDrawSize, MissileMaterial, firstLoaded,
                    true, true);
                DrawPart(position, 0.05f, noseUp, size, BodyMaterial);
                DrawPart(tailHub, 0.08f, noseUp, TailRotorSize * scale, tailRotor);
                // Seen from above the disc spins on its own and keeps its orientation while the airframe turns below it.
                DrawPart(hub + new Vector3(RotorTextureOffset.X, 0f, RotorTextureOffset.Y) * scale, 0.09f,
                    Quaternion.Identity, RotorSize * scale, rotor);
                return;
            }
            // The side sprites are drawn level, so they only turn by the angle between the heading and due east or west.
            bool east = heading.X > 0f;
            Vector2 up = SideViewUp(heading);
            Quaternion level = Turn(up);
            DrawPart(position, 0.025f, level, size, east ? EastOutlineMaterial : WestOutlineMaterial);
            DrawMissiles(position, 0.03f, heading, noseUp, scale, MissileDrawSize, MissileMaterial, firstLoaded,
                true, false);
            // On the way west the fin hides part of the tail rotor.
            DrawPart(tailHub, east ? 0.055f : 0.045f, level, (east ? EastTailRotorSize : WestTailRotorSize) * scale,
                tailRotor);
            DrawPart(position, 0.05f, level, size, east ? EastBodyMaterial : WestBodyMaterial);
            DrawMissiles(position, 0.06f, heading, noseUp, scale, MissileDrawSize, MissileMaterial, firstLoaded,
                false, true);
            DrawPart(position, 0.08f, level, size, east ? EastNearMaterial : WestNearMaterial);
            DrawPart(hub + Turned(SideRotorTextureOffset, up) * scale, 0.09f, level, SideRotorSize * scale, rotor);
        }

        public static bool IsSideView(Vector2 heading) => Math.Abs(heading.X) >= SideViewMinimumEast;

        /// <summary>Where the missile fired as number <paramref name="fireIndex"/> hangs, from the aircraft's position.</summary>
        public static Vector3 RailOffset(int fireIndex, Vector2 heading, float scale)
        {
            for (int i = 0; i < Rails.Length; i++)
            {
                if (Rails[i].FireIndex == fireIndex)
                {
                    return Offset(Rails[i].Offset, heading) * scale;
                }
            }
            return Vector3.Zero;
        }

        /// <summary>Muzzle of one of the two door guns, from the aircraft's position.</summary>
        public static Vector3 MuzzleOffset(bool starboard, Vector2 heading)
        {
            return Offset(new Vector3(starboard ? MuzzleSideOffset : -MuzzleSideOffset, MuzzleHeight,
                MuzzleForwardOffset), heading);
        }

        private static void DrawMissiles(Vector3 position, float altitude, Vector2 heading, Quaternion rotation,
            float scale, float size, Material material, int firstLoaded, bool farSide, bool nearSide)
        {
            for (int i = 0; i < Rails.Length; i++)
            {
                // Starboard faces the camera on the way east, port on the way west.
                bool near = Rails[i].Offset.X > 0f == heading.X > 0f;
                if (Rails[i].FireIndex >= firstLoaded && (near ? nearSide : farSide))
                {
                    DrawPart(position + Offset(Rails[i].Offset, heading) * scale, altitude + i * 0.001f, rotation,
                        new Vector2(size, size) * scale, material);
                }
            }
        }

        /// <summary>A point of the aircraft (cells to starboard, up, toward the nose) as the sprite in use shows it.</summary>
        private static Vector3 Offset(Vector3 point, Vector2 heading)
        {
            if (!IsSideView(heading))
            {
                return Turned(new Vector2(point.X, point.Z), heading);
            }
            float side = heading.X > 0f ? 1f : -1f;
            return Turned(new Vector2(point.Z * side, (point.Y - point.X * side) * SideViewSlope), SideViewUp(heading));
        }

        // Up in a side sprite: a quarter turn from the heading, on the northern side.
        private static Vector2 SideViewUp(Vector2 heading)
        {
            return heading.X > 0f ? new Vector2(-heading.Y, heading.X) : new Vector2(heading.Y, -heading.X);
        }

        private static Quaternion Turn(Vector2 up)
        {
            return Quaternion.AngleAxis(Mathf.Atan2(up.X, up.Y) * Mathf.Rad2Deg, Vector3.UnitY);
        }

        // An offset in a sprite (right, up) whose upper edge points along up.
        private static Vector3 Turned(Vector2 offset, Vector2 up)
        {
            return new Vector3(up.Y * offset.X + up.X * offset.Y, 0f,
                -up.X * offset.X + up.Y * offset.Y);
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
