using System;
using System.Collections.Generic;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// The path of one fired case of a graph rifle, from the chamber to rest on the ground. The case first moves
    /// with the bolt: the extractor draws it straight back along the bore, then the ejector swings its mouth out of
    /// the port about the extractor claw. Released, it flies to the rifle's right and up, strikes the case
    /// deflector behind the port if the upper has one (which turns it forward), falls, bounces and skids to a stop.
    /// Positions are world ground coordinates (x east, y north); height above the ground is drawn as a northward
    /// (screen up) offset, the way the game draws things in the air. Angles are degrees, clockwise on screen.
    /// </summary>
    public sealed class GraphCasingFlight
    {
        /// <summary>Where the case starts and what moves it, in cells, seconds and degrees.</summary>
        public struct Setup
        {
            /// <summary>Case centre in the chamber, on the drawn rifle (world x, z).</summary>
            public Vector2 chamberCenter;
            /// <summary>Unit vector forward along the bore (world x, z).</summary>
            public Vector2 bore;
            /// <summary>Drawn rotation of the rifle.</summary>
            public float bodyAngle;
            public float caseLength;
            /// <summary>Full rearward stroke of the bolt carrier.</summary>
            public float carrierTravel;
            /// <summary>One firing cycle.</summary>
            public float cycleSeconds;
            /// <summary>Front face of the case deflector along the bore, from the chambered case's head (negative: behind it).</summary>
            public float? deflector;
            /// <summary>No chamber point: the case appears in the port already thrown.</summary>
            public bool fromPort;
            /// <summary>Gravity drop from an open breech (M203/M79 40mm case): softer toss and heavier tumble than a rifle ejector.</summary>
            public bool drop;
            /// <summary>Upward spring-loaded pop of an empty en-bloc clip (M1 Garand).</summary>
            public bool clipPop;
            /// <summary>Dedicated ejection direction and trajectory style.</summary>
            public GraphEjectionStyle ejectionStyle;
        }

        public struct Sample
        {
            /// <summary>Drawn centre (world x, z), height included.</summary>
            public Vector2 position;
            public float yaw;
            /// <summary>Still inside the receiver, under the receiver's image.</summary>
            public bool inReceiver;
            /// <summary>Has touched the ground once: drawn at ground level from then on.</summary>
            public bool landed;
        }

        /// <summary>Height of the held rifle above the ground under it.</summary>
        public const float GunHeight = 0.35f;
        /// <summary>Gravity in cells per second squared (a cell is taken as about 1.5 m).</summary>
        public const float Gravity = 6.5f;
        /// <summary>Carrier stroke, as a fraction of full travel, at which the ejector lets go of the swung-out case.</summary>
        public const float ReleaseTravel = 0.9f;
        /// <summary>How far the ejector swings the case's mouth out about the extractor before it lets go.</summary>
        public const float PivotDegrees = 55f;
        /// <summary>How far out from the port side the deflector catches the head of a case swinging out (about 45 mm).</summary>
        public const float DeflectorReach = 0.03f;
        private const float Step = 1f / 200f, MaxFlight = 3f;

        private readonly Setup setup;
        private readonly Vector2 right;
        private readonly float ejectAt, releaseAt;
        private readonly List<Sample> flight = new List<Sample>();

        /// <summary>Seconds from the shot until the case lies still.</summary>
        public float RestAt { get; }
        /// <summary>Whether the case struck the deflector.</summary>
        public bool Deflected { get; private set; }

        public GraphCasingFlight(Setup setup, Random random)
        {
            this.setup = setup;
            right = Clockwise(setup.bore, setup.ejectionStyle == GraphEjectionStyle.SideLeft ? -90f : 90f);
            if (setup.fromPort) ejectAt = releaseAt = 0f;
            else
            {
                ejectAt = GraphWeaponAnimator.EjectFraction * setup.cycleSeconds;
                releaseAt = Math.Max(ejectAt + 0.001f, FirstRearTravel(ReleaseTravel) * setup.cycleSeconds);
            }
            Simulate(random);
            RestAt = releaseAt + (flight.Count - 1) * Step;
        }

        /// <summary>The case <paramref name="seconds"/> after the shot.</summary>
        public Sample At(float seconds)
        {
            float half = setup.caseLength * 0.5f;
            if (seconds < releaseAt)
            {
                float stroke = GraphWeaponAnimator.CarrierAt(seconds / setup.cycleSeconds) * setup.carrierTravel;
                Vector2 head = setup.chamberCenter - setup.bore * (half + stroke);
                if (seconds < ejectAt)
                    return new Sample { position = head + setup.bore * half, yaw = setup.bodyAngle, inReceiver = true };
                float swing = PivotDegrees * Smooth((seconds - ejectAt) / (releaseAt - ejectAt));
                return new Sample { position = head + Clockwise(setup.bore, swing) * half, yaw = setup.bodyAngle + swing };
            }
            int index = (int)((seconds - releaseAt) / Step);
            if (index >= flight.Count - 1) return flight[flight.Count - 1];
            Sample a = flight[index], b = flight[index + 1];
            float f = (seconds - releaseAt) / Step - index;
            return new Sample { position = Vector2.Lerp(a.position, b.position, f), yaw = a.yaw + (b.yaw - a.yaw) * f, landed = a.landed };
        }

        private void Simulate(Random random)
        {
            float half = setup.caseLength * 0.5f;
            float swing = setup.fromPort ? 0f : PivotDegrees;
            // Release state: the head is still on the bolt face, the case swung out about it.
            float strokeAtRelease = setup.fromPort ? 0f : GraphWeaponAnimator.CarrierAt(releaseAt / setup.cycleSeconds) * setup.carrierTravel;
            Vector2 head = setup.chamberCenter - setup.bore * (half + strokeAtRelease);
            Vector2 center = head + Clockwise(setup.bore, swing) * half;
            // Bore frame on the ground: u along the bore from the chambered case's head, r out to the right.
            Vector2 ground = center - new Vector2(0f, GunHeight);
            Vector2 boreOrigin = setup.chamberCenter - setup.bore * half - new Vector2(0f, GunHeight);
            float height = GunHeight;
            float bolt = setup.fromPort ? 0f : BoltSpeed(releaseAt);
            float vu, vr, vh, spin;
            if (setup.clipPop)
            {
                vu = 0.2f + 0.25f * (float)random.NextDouble();
                vr = 0.45f + 0.35f * (float)random.NextDouble();
                vh = 1.65f + 0.35f * (float)random.NextDouble();
                spin = 520f + 360f * (float)random.NextDouble();
            }
            else if (setup.drop)
            {
                vu = -(0.12f + 0.28f * (float)random.NextDouble());
                vr = 0.25f + 0.35f * (float)random.NextDouble();
                vh = 0.05f + 0.18f * (float)random.NextDouble();
                spin = (240f + 240f * (float)random.NextDouble()) * (random.Next(2) == 0 ? -1f : 1f);
            }
            else
            {
                switch (setup.ejectionStyle)
                {
                    case GraphEjectionStyle.TopUp:
                        vu = -(0.18f + 0.22f * (float)random.NextDouble());
                        vr = 0.25f + 0.30f * (float)random.NextDouble();
                        vh = 1.35f + 0.40f * (float)random.NextDouble();
                        spin = 540f + 420f * (float)random.NextDouble();
                        break;
                    case GraphEjectionStyle.TopForwardRight:
                        vu = 0.55f + 0.40f * (float)random.NextDouble();
                        vr = 1.05f + 0.38f * (float)random.NextDouble();
                        vh = 0.95f + 0.38f * (float)random.NextDouble();
                        spin = 680f + 520f * (float)random.NextDouble();
                        break;
                    case GraphEjectionStyle.ManualRight:
                        vu = -(0.12f + 0.20f * (float)random.NextDouble());
                        vr = 0.85f + 0.35f * (float)random.NextDouble();
                        vh = 0.65f + 0.30f * (float)random.NextDouble();
                        spin = 440f + 320f * (float)random.NextDouble();
                        break;
                    default:
                        vu = -(0.7f * bolt + 0.2f * (float)random.NextDouble());
                        vr = 1.3f + 0.4f * (float)random.NextDouble();
                        vh = 0.5f + 0.4f * (float)random.NextDouble();
                        spin = 700f + 600f * (float)random.NextDouble();
                        break;
                }
            }
            float yaw = setup.bodyAngle + swing;
            bool landed = false, resting = false;
            flight.Add(new Sample { position = center, yaw = yaw });
            for (float t = 0f; t < MaxFlight; t += Step)
            {
                if (!resting)
                {
                    vh -= Gravity * Step;
                    height += vh * Step;
                }
                Vector2 offset = ground - boreOrigin;
                float u = Vector2.Dot(offset, setup.bore), r = Vector2.Dot(offset, right);
                float relative = (yaw - setup.bodyAngle) * (MathF.PI / 180f);
                float headU = u - half * MathF.Cos(relative), headR = r - half * MathF.Sin(relative);
                if (setup.deflector != null && !Deflected && !landed && vu < 0f && headU <= setup.deflector.Value && headR <= DeflectorReach)
                {
                    // The head strikes the deflector: the rearward throw turns forward, the case tumbles the other way.
                    Deflected = true;
                    vu = 0.25f * -vu + 0.2f;
                    vr *= 0.85f;
                    spin = -spin * (0.4f + 0.3f * (float)random.NextDouble());
                }
                if (height <= 0f && !resting)
                {
                    height = 0f;
                    landed = true;
                    if (vh < -0.35f)
                    {
                        vh = -vh * 0.3f;
                        vu *= 0.6f;
                        vr *= 0.6f;
                        spin *= -0.6f;
                    }
                    else { vh = 0f; resting = true; }
                }
                if (resting)
                {
                    // Skids on its side and stops.
                    float speed = MathF.Sqrt(vu * vu + vr * vr);
                    float slowed = Math.Max(0f, speed - 5f * Step);
                    if (speed > 0f) { vu *= slowed / speed; vr *= slowed / speed; }
                    spin *= MathF.Exp(-8f * Step);
                }
                ground += (setup.bore * vu + right * vr) * Step;
                yaw += spin * Step;
                flight.Add(new Sample { position = ground + new Vector2(0f, height), yaw = yaw, landed = landed });
                if (resting && vu * vu + vr * vr < 0.0004f && Math.Abs(spin) < 10f) break;
            }
        }

        /// <summary>Carrier speed in cells per second at <paramref name="seconds"/> after the shot.</summary>
        private float BoltSpeed(float seconds)
        {
            float dt = 0.002f * setup.cycleSeconds;
            float a = GraphWeaponAnimator.CarrierAt((seconds - dt) / setup.cycleSeconds);
            float b = GraphWeaponAnimator.CarrierAt((seconds + dt) / setup.cycleSeconds);
            return Math.Abs(b - a) * setup.carrierTravel / (2f * dt);
        }

        /// <summary>Cycle fraction at which the rearward stroke first reaches <paramref name="travel"/> of full travel.</summary>
        private static float FirstRearTravel(float travel)
        {
            for (float t = 0f; t <= GraphWeaponAnimator.ReturnStart; t += 0.0005f)
                if (GraphWeaponAnimator.CarrierAt(t) >= travel) return t;
            return GraphWeaponAnimator.BufferBottom;
        }

        /// <summary>Rotates a ground vector clockwise on screen (east turns to south).</summary>
        public static Vector2 Clockwise(Vector2 v, float degrees)
        {
            float a = degrees * (MathF.PI / 180f);
            float c = MathF.Cos(a), s = MathF.Sin(a);
            return new Vector2(v.X * c + v.Y * s, -v.X * s + v.Y * c);
        }

        private static float Smooth(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        /// <summary>Ground position (x, z) to world space at <paramref name="altitude"/>.</summary>
        public static Vector3 World(Vector2 ground, float altitude) => new Vector3(ground.X, altitude, ground.Y);
    }
}
