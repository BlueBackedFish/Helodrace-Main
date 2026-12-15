using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Damped physical pendulum simulation for hinged sling swivels (<see cref="GraphPartMotion.SlingSwivel"/>).
    /// Each swivel hangs vertically under gravity relative to the weapon's current tilt and reacts to
    /// weapon rotation, linear movement, and firing recoil impulses.
    /// </summary>
    public static class GraphSlingPhysics
    {
        private const float BaseNaturalFrequency = 15.5f;   // rad/s (~2.5 Hz for a ~3.5 cm steel swivel)
        private const float DampingRatio = 0.24f;
        private const float MaxAngleDeg = 72f;
        private const float StopBounce = 0.25f;
        private const float MaxDt = 0.05f;

        private sealed class SwivelState
        {
            public float angleDeg;
            public float angularVelocityDeg;
            public float lastWeaponAngleDeg;
            public Vector2 lastPos;
            public float lastVelX;
            public float lastVelY;
            public float lastCarrierTravel;
            public int lastShotsFired;
            public double lastTime = double.NegativeInfinity;
            public bool initialized;
        }

        private static readonly ConditionalWeakTable<object, Dictionary<GraphPartLayer, SwivelState>> table =
            new ConditionalWeakTable<object, Dictionary<GraphPartLayer, SwivelState>>();

        private static readonly Dictionary<(GraphRect rect, int tw, int th, bool flipped), Mesh> subMeshes =
            new Dictionary<(GraphRect, int, int, bool), Mesh>();

        /// <summary>
        /// Steps and returns the local clockwise swing angle (degrees) for a swivel drawn on the map.
        /// </summary>
        public static float SampleWorld(CompGraphModularWeapon comp, GraphPartLayer layer, Vector3 origin,
            float bodyAngleDeg, bool flipped, float animWeaponRotDeg, Vector2 animWeaponOffset,
            float carrierTravel, double now)
        {
            if (comp == null || layer == null) return 0f;
            float sign = flipped ? -1f : 1f;
            float totalTilt = sign * bodyAngleDeg + animWeaponRotDeg;
            Vector2 pos = new Vector2(origin.X * 140f + animWeaponOffset.X * 0.25f, origin.Z * 140f + animWeaponOffset.Y * 0.25f);
            return Step(comp, layer, totalTilt, pos, 0, carrierTravel, now, linearGain: 0.42f, recoilKickDegPerSec: 360f);
        }

        /// <summary>
        /// Steps and returns the local clockwise swing angle (degrees) for a swivel drawn in the modding window.
        /// </summary>
        public static float SamplePreview(object owner, GraphPartLayer layer, Vector2 viewPan, float weaponRotDeg,
            int shotsFired, float carrierTravel, double now)
        {
            if (owner == null || layer == null) return 0f;
            return Step(owner, layer, weaponRotDeg, viewPan, shotsFired, carrierTravel, now, linearGain: 0.22f, recoilKickDegPerSec: 460f);
        }

        private static float Step(object owner, GraphPartLayer layer, float weaponAngleDeg, Vector2 pos,
            int shotsFired, float carrierTravel, double now, float linearGain, float recoilKickDegPerSec)
        {
            Dictionary<GraphPartLayer, SwivelState> byLayer = table.GetOrCreateValue(owner);
            if (!byLayer.TryGetValue(layer, out SwivelState s))
            {
                s = new SwivelState();
                byLayer[layer] = s;
            }
            if (!s.initialized)
            {
                s.initialized = true;
                s.lastTime = now;
                s.lastWeaponAngleDeg = weaponAngleDeg;
                s.lastPos = pos;
                s.lastCarrierTravel = carrierTravel;
                s.lastShotsFired = shotsFired;
                s.angleDeg = ClampAngle(-NormalizeDelta(weaponAngleDeg));
                return s.angleDeg;
            }

            float dt = (float)(now - s.lastTime);
            if (dt <= 0.0001f) return s.angleDeg;
            if (dt > 0.35f)
            {
                // Long pause or off-screen gap: reset cleanly to hanging rest.
                s.lastTime = now;
                s.lastWeaponAngleDeg = weaponAngleDeg;
                s.lastPos = pos;
                s.lastVelX = 0f;
                s.lastVelY = 0f;
                s.lastCarrierTravel = carrierTravel;
                s.lastShotsFired = shotsFired;
                s.angularVelocityDeg = 0f;
                s.angleDeg = ClampAngle(-NormalizeDelta(weaponAngleDeg));
                return s.angleDeg;
            }
            s.lastTime = now;

            // Slightly different natural frequency per swivel position so front and rear swivels swing organically.
            float pivotSalt = layer.pivot != null ? ((layer.pivot.x * 0.0013f) % 1f) : 0f;
            float omega = BaseNaturalFrequency * (0.94f + 0.16f * pivotSalt);

            // Weapon angular kick (rotation of the rifle imparts opposite inertia to the hanging swivel).
            float dWeaponAngle = NormalizeDelta(weaponAngleDeg - s.lastWeaponAngleDeg);
            s.lastWeaponAngleDeg = weaponAngleDeg;
            if (MathF.Abs(dWeaponAngle) > 0.001f)
                s.angularVelocityDeg -= dWeaponAngle * 6.5f;

            // Linear acceleration kick (walking, panning, reload slap).
            float stepDt = MathF.Min(dt, MaxDt);
            float vx = (pos.X - s.lastPos.X) / stepDt;
            float vy = (pos.Y - s.lastPos.Y) / stepDt;
            s.lastPos = pos;
            float ax = Math.Clamp((vx - s.lastVelX) / stepDt, -1800f, 1800f);
            float ay = Math.Clamp((vy - s.lastVelY) / stepDt, -1800f, 1800f);
            s.lastVelX = vx;
            s.lastVelY = vy;
            float rad = (s.angleDeg + weaponAngleDeg) * (MathF.PI / 180f);
            s.angularVelocityDeg += (-ax * MathF.Cos(rad) + ay * MathF.Sin(rad)) * linearGain * stepDt;

            // Recoil / bolt-cycle impulse.
            bool shotKick = shotsFired > s.lastShotsFired;
            bool carrierKick = carrierTravel > 0.12f && s.lastCarrierTravel <= 0.12f;
            bool slamKick = carrierTravel < 0.08f && s.lastCarrierTravel >= 0.18f;
            s.lastShotsFired = shotsFired;
            s.lastCarrierTravel = carrierTravel;
            if (shotKick || carrierKick)
                s.angularVelocityDeg += recoilKickDegPerSec * (0.85f + 0.3f * pivotSalt);
            else if (slamKick)
                s.angularVelocityDeg -= recoilKickDegPerSec * 0.45f;

            // Gravity target in weapon-local coordinates: straight down.
            float targetDeg = ClampAngle(-NormalizeDelta(weaponAngleDeg));

            // Semi-implicit Euler substeps for unconditional stability.
            int substeps = dt > 0.016f ? 3 : 2;
            float h = MathF.Min(dt, MaxDt) / substeps;
            for (int i = 0; i < substeps; i++)
            {
                float displacement = s.angleDeg - targetDeg;
                float accel = -omega * omega * displacement - 2f * DampingRatio * omega * s.angularVelocityDeg;
                s.angularVelocityDeg += accel * h;
                s.angleDeg += s.angularVelocityDeg * h;
                if (s.angleDeg > MaxAngleDeg)
                {
                    s.angleDeg = MaxAngleDeg;
                    if (s.angularVelocityDeg > 0f) s.angularVelocityDeg *= -StopBounce;
                }
                else if (s.angleDeg < -MaxAngleDeg)
                {
                    s.angleDeg = -MaxAngleDeg;
                    if (s.angularVelocityDeg < 0f) s.angularVelocityDeg *= -StopBounce;
                }
            }
            return s.angleDeg;
        }

        private static float ClampAngle(float deg) => Math.Clamp(deg, -MaxAngleDeg, MaxAngleDeg);

        private static float NormalizeDelta(float deg)
        {
            while (deg > 180f) deg -= 360f;
            while (deg < -180f) deg += 360f;
            return deg;
        }

        /// <summary>Normalized Unity GUI texCoords (y bottom-up) for a pixel <see cref="GraphRect"/> (y top-down).</summary>
        public static UnityEngine.Rect GuiTexCoords(GraphRect rect, Texture texture)
        {
            if (rect == null || texture == null || texture.width <= 0 || texture.height <= 0)
                return new UnityEngine.Rect(0f, 0f, 1f, 1f);
            float tw = texture.width, th = texture.height;
            return new UnityEngine.Rect(rect.x / tw, 1f - (rect.y + rect.h) / th, rect.w / tw, rect.h / th);
        }

        /// <summary>Cached 1x1 XZ plane mesh with UVs cropped to <see cref="GraphPartLayer.sourceRect"/>.</summary>
        public static Mesh SubMesh(GraphPartLayer layer, Texture texture, bool flipped)
        {
            if (layer?.sourceRect == null || texture == null || texture.width <= 0 || texture.height <= 0)
                return null;
            var key = (layer.sourceRect, texture.width, texture.height, flipped);
            if (subMeshes.TryGetValue(key, out Mesh cached)) return cached;

            float tw = texture.width, th = texture.height;
            float u0 = layer.sourceRect.x / tw;
            float u1 = (layer.sourceRect.x + layer.sourceRect.w) / tw;
            float v0 = 1f - (layer.sourceRect.y + layer.sourceRect.h) / th;
            float v1 = 1f - layer.sourceRect.y / th;
            if (flipped) { float tmp = u0; u0 = u1; u1 = tmp; }

            var mesh = new Mesh
            {
                name = "HDG_SubRectQuad",
                vertices = new[]
                {
                    new UnityEngine.Vector3(-0.5f, 0f, -0.5f),
                    new UnityEngine.Vector3(-0.5f, 0f,  0.5f),
                    new UnityEngine.Vector3( 0.5f, 0f,  0.5f),
                    new UnityEngine.Vector3( 0.5f, 0f, -0.5f),
                },
                uv = new[]
                {
                    new UnityEngine.Vector2(u0, v0),
                    new UnityEngine.Vector2(u0, v1),
                    new UnityEngine.Vector2(u1, v1),
                    new UnityEngine.Vector2(u1, v0),
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            subMeshes[key] = mesh;
            return mesh;
        }
    }
}
