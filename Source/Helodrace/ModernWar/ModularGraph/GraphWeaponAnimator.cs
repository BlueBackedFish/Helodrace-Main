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

        /// <summary>The last round was fired and the carrier sits on the bolt catch.</summary>
        public bool BoltHeldOpen { get; private set; }
        private int holdOpenCycle = -1;
        private double releaseStart = double.NegativeInfinity;
        private const double ReleaseSeconds = 0.12;
        public int RoundsLoaded { get; set; } = -1;
        public int ShotsFired { get; private set; }
        public float SlowMotion { get; set; } = 4f;

        public bool Busy(double now)
            => now < triggerReleaseAt || now < chargeStart + ChargeSeconds * SlowMotion / 4f
               || now < releaseStart + ReleaseSeconds * SlowMotion / 4f
               || (cycleStarts.Count > 0 && now < cycleStarts[cycleStarts.Count - 1] + cycleSeconds);

        /// <summary>Pulls the trigger for one burst (automatic triggers fire <paramref name="autoRounds"/>).</summary>
        public void Fire(double now, GraphWeaponPerformance stats, Vector2 ejectionPort, int autoRounds = 6, bool ejectOnReloadOnly = false)
        {
            if (Busy(now)) return;
            triggerPressAt = now;
            if (!stats.CanFire || Stoppage == GraphStoppage.FailureToFeed || hammerDown)
            {
                // Dead trigger: it moves, nothing else does.
                triggerReleaseAt = now + 0.25 * SlowMotion / 4f;
                return;
            }
            if (RoundsLoaded == 0 || BoltHeldOpen)
            {
                Stoppage = GraphStoppage.Empty;
                triggerReleaseAt = now + 0.25 * SlowMotion / 4f;
                return;
            }
            float rpm = stats.SelfLoading ? Mathf.Max(200f, stats.RoundsPerMinute) : 600f;
            cycleSeconds = 60.0 / rpm * SlowMotion;
            int rounds = !stats.SelfLoading ? 1 : stats.Burst <= 0 ? autoRounds : stats.Burst;
            if (RoundsLoaded > 0) rounds = Math.Min(rounds, RoundsLoaded);
            cycleStarts.Clear();
            ejected.Clear();
            stuckCycle = -1;
            holdOpenCycle = -1;
            for (int i = 0; i < rounds; i++)
            {
                double start = now + 0.06 * SlowMotion / 4f + i * cycleSeconds;
                cycleStarts.Add(start);
                if (!stats.HasGas) break;
                if (stats.HasFault && random.NextDouble() > stats.CycleChance)
                {
                    // This cycle short-strokes: the carrier stops partway and the next round is not fed.
                    stuckCycle = i;
                    stuckTravel = 0.35f + (float)random.NextDouble() * 0.3f;
                    break;
                }
            }
            // The magazine runs dry on the last cycle: its follower lifts the bolt catch.
            if (stats.HasGas && stuckCycle < 0 && RoundsLoaded > 0 && cycleStarts.Count == RoundsLoaded)
                holdOpenCycle = cycleStarts.Count - 1;
            this.ejectionPort = ejectionPort;
            hasGas = stats.SelfLoading;
            openBolt = stats.OpenBolt;
            this.ejectOnReloadOnly = ejectOnReloadOnly;
            triggerReleaseAt = cycleStarts[cycleStarts.Count - 1] + cycleSeconds * 0.55;
            Stoppage = GraphStoppage.None;
        }

        private int stuckCycle = -1;
        private Vector2 ejectionPort;
        private bool hasGas = true;
        private bool openBolt;
        private bool ejectOnReloadOnly;
        private readonly HashSet<double> ejected = new HashSet<double>();

        /// <summary>Throws <paramref name="count"/> spent casings out of <paramref name="origin"/> during a revolver reload.</summary>
        public void EjectSpentCases(double now, Vector2 origin, int count, double intervalSeconds = 0.05)
        {
            for (int i = 0; i < count; i++)
                casings.Add(new Casing { start = now + i * intervalSeconds * SlowMotion / 4f, origin = origin, spin = RandomSpin() });
        }

        /// <summary>Pulls the charging handle: clears a stoppage and cocks the hammer.</summary>
        public void Charge(double now, Vector2 ejectionPort)
        {
            if (Busy(now)) return;
            chargeStart = now;
            this.ejectionPort = ejectionPort;
            if (Stoppage == GraphStoppage.FailureToFeed || (!hasGas && hammerDown))
                casings.Add(new Casing { start = now + HandleEjectFraction * ChargeSeconds * SlowMotion / 4f, origin = ejectionPort, spin = RandomSpin() });
            Stoppage = GraphStoppage.None;
            hammerDown = false;
            hammerChangedAt = now;
            cycleStarts.Clear();
            stuckCycle = -1;
            holdOpenCycle = -1;
            chargeFromHold = BoltHeldOpen;
            BoltHeldOpen = false;
        }

        private bool chargeFromHold;

        /// <summary>Locks the carrier back on the bolt catch, as after the last round (the window opens on an empty rifle).</summary>
        public void HoldOpen()
        {
            BoltHeldOpen = true;
            cycleStarts.Clear();
            holdOpenCycle = -1;
        }

        /// <summary>Presses the bolt catch: a held carrier runs forward, strips the top round and locks.</summary>
        public void ReleaseBolt(double now)
        {
            if (!BoltHeldOpen || Busy(now)) return;
            BoltHeldOpen = false;
            releaseStart = now;
            Stoppage = GraphStoppage.None;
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
                double ejectAt = start + cycleSeconds * EjectFraction;
                if (hasGas && !ejectOnReloadOnly && !stuck && now >= ejectAt && !ejected.Contains(-ejectAt))
                {
                    ejected.Add(-ejectAt);
                    casings.Add(new Casing { start = ejectAt, origin = ejectionPort, spin = RandomSpin() });
                }
                if (stuck && now >= start + cycleSeconds * 0.5) Stoppage = GraphStoppage.FailureToFeed;
                if (i == holdOpenCycle && now >= start + cycleSeconds) BoltHeldOpen = true;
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
                holdOpenCycle = -1;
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

        /// <summary>Normalized trigger pull (0..1) from a trigger angle in degrees, used by straight-pull triggers.</summary>
        public static float TriggerPullRatio(float triggerAngle) => Mathf.Clamp01(triggerAngle / 14f);

        /// <summary>Grip safety depression (0 out at rest, 1 depressed into the frame while gripping to fire).</summary>
        public float GripSafetyAmount(double now)
        {
            float press = Ramp(now, triggerPressAt, 0.03 * SlowMotion / 4f);
            float release = Ramp(now, triggerReleaseAt + 0.08 * SlowMotion / 4f, 0.08 * SlowMotion / 4f);
            return press * (1f - release);
        }

        /// <summary>
        /// The hammer image is drawn decocked, fallen on the firing pin. A cocked hammer is that image
        /// turned 90 degrees counterclockwise, and it falls clockwise onto the drawn position.
        /// <paramref name="fall"/> is <see cref="HammerAngle"/> (0 cocked, 38 fallen); the result is the
        /// clockwise rotation of the image (-90 cocked, 0 fallen).
        /// </summary>
        public const float HammerFallen = 38f;

        // Direct-impingement cycle, as fractions of one shot interval (Docs/ModularWeapon_GraphPartAnimations.md, 발사 주기).
        /// <summary>Bullet passes the gas port and the gas reaches the carrier key; the carrier has not moved yet.</summary>
        public const float GasDelay = 0.04f;
        /// <summary>The carrier's free travel and the cam pin turning the bolt out of its locking lugs end here.</summary>
        public const float UnlockEnd = 0.1f;
        /// <summary>Carrier travel taken up by free travel and bolt rotation (about 7 mm of 89 mm).</summary>
        public const float UnlockTravel = 0.08f;
        /// <summary>The carrier bottoms in the buffer tube.</summary>
        public const float BufferBottom = 0.36f;
        /// <summary>The buffer spring starts driving the carrier forward again.</summary>
        public const float ReturnStart = 0.42f;
        /// <summary>The bolt face seats the round in the chamber and stops; the carrier keeps going.</summary>
        public const float ChamberAt = 0.84f;
        /// <summary>The carrier has turned the bolt into its lugs and is back in battery.</summary>
        public const float LockAt = 0.9f;
        /// <summary>Carrier travel at which the extracted case clears the port and the ejector throws it out.</summary>
        public const float EjectTravel = 0.6f;
        /// <summary>
        /// Carrier travel held by the bolt catch: the bolt face (canvas x 1149 forward) rests against the catch's front
        /// edge (x 988 on the AR-15 lower), 161 of the 190 px stroke back.
        /// </summary>
        public const float HoldOpenTravel = 0.85f;

        /// <summary>
        /// Carrier travel through the last cycle of a magazine: the full rearward stroke, then forward only until the bolt
        /// face meets the raised bolt catch.
        /// </summary>
        public static float HoldOpenAt(float t) => t < ReturnStart ? RearStroke(t) : Math.Max(CarrierAt(t), HoldOpenTravel);

        /// <summary>
        /// Carrier travel at the fraction <paramref name="t"/> of a bolt release: the spring drives the carrier from the catch,
        /// gathering speed, the bolt seats the round, and the carrier turns it shut in the last few millimetres.
        /// </summary>
        public static float ReleaseAt(float t)
        {
            const float chamber = 0.85f;
            if (t < chamber)
            {
                float x = Ramp01(t / chamber);
                return UnlockTravel + (HoldOpenTravel - UnlockTravel) * (1f - x * x);
            }
            return UnlockTravel * (1f - Ramp01((t - chamber) / (1f - chamber)));
        }

        /// <summary>
        /// How far the gas has blown the carrier back, 0 to 1, at the fraction <paramref name="t"/> of a firing
        /// cycle: no movement until the gas arrives, a short unlocking stroke, then the main stroke that slows as
        /// the buffer spring compresses until the carrier bottoms in the tube.
        /// </summary>
        public static float RearStroke(float t)
        {
            if (t <= GasDelay) return 0f;
            if (t < UnlockEnd) return UnlockTravel * Ramp01((t - GasDelay) / (UnlockEnd - GasDelay));
            float x = Ramp01((t - UnlockEnd) / (BufferBottom - UnlockEnd));
            return UnlockTravel + (1f - UnlockTravel) * (1f - (1f - x) * (1f - x));
        }

        /// <summary>
        /// Carrier travel at <paramref name="t"/> for an open-bolt blowback cycle: starts cocked on the sear (1),
        /// slams forward into battery (0) to fire, dwells briefly, then blows back (1) to catch on the sear again.
        /// </summary>
        public static float OpenBoltAt(float t)
        {
            if (t < 0.25f)
            {
                float x = Ramp01(t / 0.25f);
                return 1f - x * x;
            }
            if (t < 0.30f) return 0f;
            if (t < 0.85f)
            {
                float x = Ramp01((t - 0.30f) / 0.55f);
                return 1f - (1f - x) * (1f - x);
            }
            return 1f;
        }

        /// <summary>
        /// Carrier travel at <paramref name="t"/>: the rearward stroke, a short rest against the buffer, the spring
        /// driving it forward through feeding, and the last few millimetres where the stopped bolt is turned shut.
        /// </summary>
        public static float CarrierAt(float t)
        {
            if (t < ReturnStart) return RearStroke(t);
            if (t < ChamberAt)
            {
                // Spring-driven: it gathers speed, is slowed briefly while the bolt strips the next round, and
                // runs into the chamber.
                float x = Ramp01((t - ReturnStart) / (ChamberAt - ReturnStart));
                float eased = x * x * (3f - 2f * x);
                return UnlockTravel + (1f - UnlockTravel) * (1f - eased);
            }
            return UnlockTravel * (1f - Ramp01((t - ChamberAt) / (LockAt - ChamberAt)));
        }

        /// <summary>Cycle fraction at which the case is thrown out: the rearward stroke reaching <see cref="EjectTravel"/>.</summary>
        public static readonly float EjectFraction = FirstRearTravel(EjectTravel);

        private static float FirstRearTravel(float travel)
        {
            for (float t = 0f; t <= BufferBottom; t += 0.0005f)
                if (RearStroke(t) >= travel) return t;
            return BufferBottom;
        }

        /// <summary>
        /// Hammer fall in degrees (0 cocked, 38 fallen) at <paramref name="t"/>: it falls as the round fires and is
        /// then pushed back by the carrier, turning with the carrier's travel until it is cocked. A carrier that
        /// stops short (<paramref name="travelScale"/> below 1) cocks it only part of the way.
        /// </summary>
        public static float HammerFall(float t, float travelScale = 1f)
        {
            // Down on the firing pin before the gas reaches the carrier.
            float fall = Ramp01(t / GasDelay);
            float pushed = Ramp01((RearStroke(t) * travelScale - 0.05f) / 0.4f);
            return HammerFallen * fall * (1f - pushed);
        }

        public static float HammerDrawAngle(float fall, float swing = 0f)
            => (fall / HammerFallen - 1f) * (swing != 0f ? swing : 90f);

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
            return HandleAt((float)((now - chargeStart) / chargeLength));
        }

        private const float HandlePullEnd = 0.5f, HandleReleaseAt = 0.62f, HandleChamberAt = 0.76f, HandleLockAt = 0.8f;

        /// <summary>Charge fraction after which a carrier charged off the bolt catch follows the handle home (it is let go).</summary>
        private const float HandleHoldReleased = HandleReleaseAt;

        /// <summary>
        /// Charging handle travel at the fraction <paramref name="t"/> of a charge: pulled back by hand, held, then let
        /// go so the buffer spring snaps it forward (gathering speed), and the bolt is turned shut in the last few
        /// millimetres.
        /// </summary>
        public static float HandleAt(float t)
        {
            if (t < HandlePullEnd) return Smooth(t / HandlePullEnd);
            if (t < HandleReleaseAt) return 1f;
            if (t < HandleChamberAt)
            {
                float x = Ramp01((t - HandleReleaseAt) / (HandleChamberAt - HandleReleaseAt));
                return UnlockTravel + (1f - UnlockTravel) * (1f - x * x);
            }
            return UnlockTravel * (1f - Ramp01((t - HandleChamberAt) / (HandleLockAt - HandleChamberAt)));
        }

        /// <summary>Charge fraction at which the pulled handle draws the case clear of the port.</summary>
        public static readonly float HandleEjectFraction = FirstHandleTravel(EjectTravel);

        private static float FirstHandleTravel(float travel)
        {
            for (float t = 0f; t <= HandlePullEnd; t += 0.0005f)
                if (HandleAt(t) >= travel) return t;
            return HandlePullEnd;
        }

        /// <summary>Carrier travel from battery: 0 forward, 1 fully back.</summary>
        public float CarrierTravel(double now)
        {
            if (openBolt)
            {
                double chargeLength = ChargeSeconds * SlowMotion / 4f;
                if (now < chargeStart + chargeLength)
                {
                    float chargeT = (float)((now - chargeStart) / chargeLength);
                    return chargeT < HandlePullEnd ? HandleAt(chargeT) : 1f;
                }
                if (Stoppage == GraphStoppage.FailureToFeed) return stuckTravel;
                for (int i = cycleStarts.Count - 1; i >= 0; i--)
                {
                    double t = (now - cycleStarts[i]) / cycleSeconds;
                    if (t < 0 || t > 1) continue;
                    return (i == stuckCycle ? stuckTravel : 1f) * OpenBoltAt((float)t);
                }
                return RoundsLoaded == 0 ? 0f : 1f;
            }
            if (now < chargeStart + ChargeSeconds * SlowMotion / 4f)
                return chargeFromHold ? Math.Max(HandleTravel(now), now < chargeStart + HandleHoldReleased * ChargeSeconds * SlowMotion / 4f ? HoldOpenTravel : 0f)
                    : HandleTravel(now);
            double releaseLength = ReleaseSeconds * SlowMotion / 4f;
            if (now >= releaseStart && now < releaseStart + releaseLength) return ReleaseAt((float)((now - releaseStart) / releaseLength));
            if (Stoppage == GraphStoppage.FailureToFeed) return stuckTravel;
            for (int i = cycleStarts.Count - 1; i >= 0; i--)
            {
                double t = (now - cycleStarts[i]) / cycleSeconds;
                if (t < 0 || t > 1) continue;
                if (!hasGas) return 0f;
                bool stuck = i == stuckCycle;
                if (stuck) return RearStroke((float)t) * stuckTravel;
                return i == holdOpenCycle ? HoldOpenAt((float)t) : CarrierAt((float)t);
            }
            return BoltHeldOpen ? HoldOpenTravel : 0f;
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
