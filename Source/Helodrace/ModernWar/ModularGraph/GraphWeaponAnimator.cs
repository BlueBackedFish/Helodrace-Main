using System;
using System.Collections.Generic;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    public enum GraphStoppage
    {
        None,
        /// <summary>The carrier did not travel far enough to strip the next round.</summary>
        FailureToFeed,
        /// <summary>The rifle has no gas system; it is worked by hand.</summary>
        ManualCycle,
        Empty,
    }

    /// <summary>
    /// Real-time pose of the moving parts in the modding window: trigger pull, hammer fall,
    /// carrier travel, ejected casings and muzzle flash. Times use real seconds so the window
    /// animates while the game is paused.
    /// </summary>
    public sealed class GraphWeaponAnimator
    {
        public sealed class Casing
        {
            public double start;
            public Vector2 origin;
            public float spin;
        }

        private const double ChargeSeconds = 0.9;
        private readonly Random random = new Random();
        private readonly List<double> cycleStarts = new List<double>();
        private double cycleSeconds = 0.3;
        private double triggerReleaseAt = double.NegativeInfinity;
        private double triggerPressAt = double.NegativeInfinity;
        private double chargeStart = double.NegativeInfinity;
        private double flashAt = double.NegativeInfinity;
        private bool hammerDown;
        private double hammerChangedAt = double.NegativeInfinity;
        private float stuckTravel;
        public readonly List<Casing> casings = new List<Casing>();

        public GraphStoppage Stoppage { get; private set; }
        public int RoundsLoaded { get; set; } = -1;
        public int ShotsFired { get; private set; }
        public float SlowMotion { get; set; } = 4f;

        public bool Busy(double now)
            => now < triggerReleaseAt || now < chargeStart + ChargeSeconds * SlowMotion / 4f
               || (cycleStarts.Count > 0 && now < cycleStarts[cycleStarts.Count - 1] + cycleSeconds);

        /// <summary>Pulls the trigger for one burst (automatic triggers fire <paramref name="autoRounds"/>).</summary>
        public void Fire(double now, GraphWeaponPerformance stats, Vector2 ejectionPort, int autoRounds = 6)
        {
            if (Busy(now)) return;
            triggerPressAt = now;
            if (!stats.CanFire || Stoppage == GraphStoppage.FailureToFeed || hammerDown)
            {
                // Dead trigger: it moves, nothing else does.
                triggerReleaseAt = now + 0.25 * SlowMotion / 4f;
                return;
            }
            if (RoundsLoaded == 0)
            {
                Stoppage = GraphStoppage.Empty;
                triggerReleaseAt = now + 0.25 * SlowMotion / 4f;
                return;
            }
            float rpm = stats.HasGas ? Mathf.Max(200f, stats.RoundsPerMinute) : 600f;
            cycleSeconds = 60.0 / rpm * SlowMotion;
            int rounds = !stats.HasGas ? 1 : stats.Burst <= 0 ? autoRounds : stats.Burst;
            if (RoundsLoaded > 0) rounds = Math.Min(rounds, RoundsLoaded);
            cycleStarts.Clear();
            ejected.Clear();
            stuckCycle = -1;
            for (int i = 0; i < rounds; i++)
            {
                double start = now + 0.06 * SlowMotion / 4f + i * cycleSeconds;
                cycleStarts.Add(start);
                if (!stats.HasGas) break;
                if (random.NextDouble() > stats.CycleChance)
                {
                    // This cycle short-strokes: the carrier stops partway and the next round is not fed.
                    stuckCycle = i;
                    stuckTravel = 0.35f + (float)random.NextDouble() * 0.3f;
                    break;
                }
            }
            this.ejectionPort = ejectionPort;
            hasGas = stats.HasGas;
            triggerReleaseAt = cycleStarts[cycleStarts.Count - 1] + cycleSeconds * 0.55;
            Stoppage = GraphStoppage.None;
        }

        private int stuckCycle = -1;
        private Vector2 ejectionPort;
        private bool hasGas = true;
        private readonly HashSet<double> ejected = new HashSet<double>();

        /// <summary>Pulls the charging handle: clears a stoppage and cocks the hammer.</summary>
        public void Charge(double now, Vector2 ejectionPort)
        {
            if (Busy(now)) return;
            chargeStart = now;
            this.ejectionPort = ejectionPort;
            if (Stoppage == GraphStoppage.FailureToFeed || (!hasGas && hammerDown))
                casings.Add(new Casing { start = now + 0.3 * SlowMotion / 4f, origin = ejectionPort, spin = RandomSpin() });
            Stoppage = GraphStoppage.None;
            hammerDown = false;
            hammerChangedAt = now;
            cycleStarts.Clear();
            stuckCycle = -1;
        }

        /// <summary>Advances casings and stoppage state; call once per frame.</summary>
        public void Update(double now)
        {
            for (int i = 0; i < cycleStarts.Count; i++)
            {
                double start = cycleStarts[i];
                bool stuck = i == stuckCycle;
                if (now >= start && !ejected.Contains(start))
                {
                    ejected.Add(start);
                    ShotsFired++;
                    if (RoundsLoaded > 0) RoundsLoaded--;
                    flashAt = start;
                }
                double ejectAt = start + cycleSeconds * 0.2;
                if (hasGas && !stuck && now >= ejectAt && !ejected.Contains(-ejectAt))
                {
                    ejected.Add(-ejectAt);
                    casings.Add(new Casing { start = ejectAt, origin = ejectionPort, spin = RandomSpin() });
                }
                if (stuck && now >= start + cycleSeconds * 0.5) Stoppage = GraphStoppage.FailureToFeed;
            }
            if (!hasGas && cycleStarts.Count > 0 && now >= cycleStarts[0])
            {
                hammerDown = true;
                Stoppage = GraphStoppage.ManualCycle;
            }
            if (cycleStarts.Count > 0 && now > cycleStarts[cycleStarts.Count - 1] + cycleSeconds * 2)
            {
                cycleStarts.Clear();
                ejected.Clear();
            }
            casings.RemoveAll(casing => now - casing.start > CasingSeconds);
        }

        public float CasingSeconds => 0.9f * SlowMotion / 4f;

        private float RandomSpin() => (float)(random.NextDouble() * 2.0 - 1.0) * 900f;

        /// <summary>Trigger rotation in degrees.</summary>
        public float TriggerAngle(double now)
        {
            float press = Ramp(now, triggerPressAt, 0.05 * SlowMotion / 4f);
            float release = Ramp(now, triggerReleaseAt, 0.06 * SlowMotion / 4f);
            return 14f * press * (1f - release);
        }

        /// <summary>
        /// The hammer image is drawn decocked, fallen on the firing pin. A cocked hammer is that image
        /// turned 90 degrees counterclockwise, and it falls clockwise onto the drawn position.
        /// <paramref name="fall"/> is <see cref="HammerAngle"/> (0 cocked, 38 fallen); the result is the
        /// clockwise rotation of the image (-90 cocked, 0 fallen).
        /// </summary>
        public const float HammerFallen = 38f;

        /// <summary>
        /// How far the gas has blown the carrier back, 0 to 1, at the fraction <paramref name="t"/> of a firing
        /// cycle: a quick stroke that starts the moment the round leaves (an impulse, so it eases out).
        /// </summary>
        public static float RearStroke(float t)
        {
            float x = Ramp01((t - 0.06f) / 0.14f);
            return 1f - (1f - x) * (1f - x);
        }

        /// <summary>Carrier travel at <paramref name="t"/>: the fast stroke back, then the spring returns it.</summary>
        public static float CarrierAt(float t) => RearStroke(t) * (1f - Smooth((t - 0.32f) / 0.4f));

        /// <summary>
        /// Hammer fall in degrees (0 cocked, 38 fallen) at <paramref name="t"/>: it falls as the round fires and is
        /// then pushed back by the carrier, turning with the carrier's travel until it is cocked. A carrier that
        /// stops short (<paramref name="travelScale"/> below 1) cocks it only part of the way.
        /// </summary>
        public static float HammerFall(float t, float travelScale = 1f)
        {
            float fall = Ramp01(t / 0.06f);
            float pushed = Ramp01((RearStroke(t) * travelScale - 0.05f) / 0.4f);
            return HammerFallen * fall * (1f - pushed);
        }

        public static float HammerDrawAngle(float fall) => (fall / 38f - 1f) * 90f;

        /// <summary>Hammer fall in degrees: 0 cocked, 38 fallen on the firing pin (see <see cref="HammerDrawAngle"/> for the drawn rotation).</summary>
        public float HammerAngle(double now)
        {
            const float fallen = HammerFallen;
            if (hammerDown) return fallen * Ramp(now, cycleStarts.Count > 0 ? cycleStarts[0] : hammerChangedAt, 0.02 * SlowMotion);
            if (now < chargeStart + ChargeSeconds * SlowMotion / 4f)
                return 0f;
            for (int i = cycleStarts.Count - 1; i >= 0; i--)
            {
                double t = (now - cycleStarts[i]) / cycleSeconds;
                if (t < 0) continue;
                // The carrier pushes the hammer back as it goes: the hammer follows the carrier's travel.
                return HammerFall((float)t, i == stuckCycle ? stuckTravel : 1f);
            }
            return 0f;
        }

        /// <summary>
        /// Charging handle travel: it only moves when pulled by hand; firing leaves it forward
        /// while the carrier slides back underneath.
        /// </summary>
        public float HandleTravel(double now)
        {
            double chargeLength = ChargeSeconds * SlowMotion / 4f;
            if (now >= chargeStart + chargeLength) return 0f;
            float t = (float)((now - chargeStart) / chargeLength);
            if (t < 0.55f) return Smooth(t / 0.55f);
            if (t < 0.7f) return 1f;
            return 1f - Smooth((t - 0.7f) / 0.3f);
        }

        /// <summary>Carrier travel from battery: 0 forward, 1 fully back.</summary>
        public float CarrierTravel(double now)
        {
            if (now < chargeStart + ChargeSeconds * SlowMotion / 4f) return HandleTravel(now);
            if (Stoppage == GraphStoppage.FailureToFeed) return stuckTravel;
            for (int i = cycleStarts.Count - 1; i >= 0; i--)
            {
                double t = (now - cycleStarts[i]) / cycleSeconds;
                if (t < 0 || t > 1) continue;
                if (!hasGas) return 0f;
                bool stuck = i == stuckCycle;
                if (stuck) return RearStroke((float)t) * stuckTravel;
                return CarrierAt((float)t);
            }
            return 0f;
        }

        /// <summary>When the latest round left the muzzle.</summary>
        public double LastFlashAt => flashAt;

        private static float Ramp(double now, double start, double length)
            => length <= 0 ? (now >= start ? 1f : 0f) : Ramp01((float)((now - start) / length));

        private static float Ramp01(float t) => Mathf.Clamp01(t);

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
