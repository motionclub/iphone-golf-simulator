using UnityEngine;

namespace GolfArcade.Bowling
{
    /// Reads the bowling swing from the phone's motion samples (PLAN_Bowling.md §4.3–4.5).
    ///
    /// The phone is held like the ball, in the bowling hand. Everything is measured in the
    /// world frame (CoreMotion's z-up reference), so it does not matter exactly how the phone
    /// sits in the hand:
    ///   * the arm swing is a pendulum about a horizontal axis: the horizontal part of the
    ///     angular velocity. Its direction during the backswing fixes that axis; the swing
    ///     angle is integrated about it (backswing height = potential power, forward-swing
    ///     speed = delivered power);
    ///   * at the bottom of the swing the forearm hangs vertical, so a wrist turn ("handshake")
    ///     is rotation about world up. Its angle over the last ~180 ms before the thumb lifts
    ///     sets the axis rotation (hook) and its speed the revs;
    ///   * if the swing plane turns between backswing and forward swing, that is aim: swinging through toward the right sends
    ///     the ball right, in proportion (SwingAimDeg → AimFromSwing), measured against the player's own backswing line.
    /// Pure maths (no Unity types beyond Mathf/Vector3), so it is testable offline.
    public sealed class BowlingSwingDetector
    {
        public const float ArmLength = .65f;          // shoulder to the ball, metres
        public const float FullBackswingDeg = 150;    // stance (ball at the chest) to the top of a full backswing
        public const float FlickWindow = .18f;        // (until 12-04: the wrist turn was read over this long before the thumb lift)

        // ------------------------------------------------------------------ the release, read like a bowler's (12-04)
        // Adnan: "I should be able to spin a ball like a true bowler, rn it just follows where ur phone goes on the follow thru".
        // Both readings used to hang on the thumb lift: the line was the whole forward swing up to the lift, the wrist turn was
        // whatever turned about world up in the 0.18 s before it. A thumb that came off in the follow-through (most do: nobody
        // lets go of a phone) so read the arm coming up and across the body as the aim and as the hook, and a handshake turned
        // through the bottom, as bowlers do, was mostly missed. Now both are tied to the bottom of the swing, where the ball
        // leaves the hand, and the turn is measured about the forearm, wherever the arm points: the forearm's direction in the
        // phone's own frame is learned as the arm hangs at the bottom (the phone is rigid in the hand), so neither the arm
        // rising nor its crossing the body reads as a turn. All of it is tuned here:
        /// The ball's line is the swing's direction over this arc only: from this many degrees before the arm hangs straight down
        /// to this many past it. What the arm does higher in the follow-through no longer steers.
        public const float AimArcBefore = 40, AimArcAfter = 12;
        /// The wrist turn counts from this long before the bottom of the swing (or from TurnArcBefore degrees before it, whichever
        /// comes first) to this long after it: the handshake at and just after the release. Seconds.
        public const float TurnBefore = .10f, TurnAfter = .18f;
        public const float TurnArcBefore = 25;
        /// ... and only while the arm is no more than this far (degrees) past hanging: a turn made up by the shoulder is a flourish, not the release.
        public const float TurnMaxLean = 75;
        /// The forearm's direction in the phone is learned while the arm is within this many degrees of hanging straight down.
        public const float ForearmArc = 20;
        /// The wrist counts as still turning above this spin about the forearm (rad/s, ~45 deg/s): see TurnOpen.
        public const float TurnLiveRate = .8f;
        /// Revs: a still wrist rolls the ball end over end at RevsBase rpm, and each rad/s of the turn's fastest moment adds RevsPerRate.
        public const float RevsBase = 120, RevsPerRate = 24;
        /// Most axis rotation a turn can give (degrees): past it only the revs still grow (and BowlingRelease.SideRoll caps those).
        public const float MaxAxis = 75;

        /// Slowest horizontal spin (rad/s) that teaches the swing axis. 10-27 feel pass: was 1.2, so a gentle phone swing (peaking
        /// near 1.5-2.5 rad/s) learned its axis from only a few samples, or none, and read as no swing at all.
        const float LearnRate = .7f;
        /// The arm must go this far back from the stance (degrees) before turning forward counts as the forward swing (was 30).
        const float MinBackswing = 18;

        // Ring of the recent motion, for the wrist turn's window around the bottom: the phone's own rotation rate (rad/s, device
        // frame), the spin about the forearm as the swing's plane has it (the fallback until the forearm is learned) and how far
        // the arm was past hanging (degrees; NoLean before the forward swing). 1.28 s at CoreMotion's 100 Hz.
        const int Ring = 128;
        const float NoLean = -999;
        readonly double[] ringTime = new double[Ring];
        readonly float[] ringYaw = new float[Ring], ringLean = new float[Ring];
        readonly Vector3[] ringRate = new Vector3[Ring];
        int ringHead, ringCount;
        Vector3 forearmSum;            // the forearm (hand to shoulder) in the phone's frame, summed while the arm hangs (ForearmArc)
        float leanSeen;                // the furthest the arm has been past hanging on this forward swing (degrees): the line and the
                                       // forearm are read on the way through the bottom only, not when the arm comes back down after

        bool active;
        double lastTime, topTime = -1, bottomTime = -1, crossTime = -1;
        float lastRate;
        Vector3 axisSum;               // accumulated swing axis (horizontal, world)
        Vector3 backAxis, forwardAxis;
        Vector3 backLine;              // the backswing's own axis, weighted by the arm's own rate going back (12-05)
        float angle, minAngle, peakForward, peakSpeed, backPeak, backPeakAngle; double peakTime;
        bool forwardPhase;

        public bool Active => active;
        /// Swing angle in degrees since Ready: 0 = stance, negative = back, positive = forward.
        public float AngleDeg => angle;
        /// How far back the swing went, 0..1 of a full backswing.
        public float Load => Mathf.Clamp01(-minAngle / FullBackswingDeg);
        public float PeakForwardRate => peakForward;
        /// Where the forward swing is heading so far against the backswing's line, degrees (+ = toward the bowler's right).
        public float SwingAimDeg => forwardPhase ? Heading(backAxis, forwardAxis) : 0;
        /// The backswing has started (the arm went back past ~15° from the stance).
        public bool InBackswing => angle < -15 || forwardPhase;
        /// The arm turned forward from the top of the backswing.
        public bool ForwardSwing => forwardPhase;
        /// Self-timed release (PLAN_PhonePlay §5): the arm is a pendulum, fastest where it hangs straight down (the bottom). The
        /// backswing passes the bottom too, at its fastest backward rate, so that angle is this swing's own bottom (whatever the
        /// stance and grip). On the forward swing the arm is past the bottom once it is beyond that angle, or once the rate has
        /// fallen back from its peak.
        public bool PastBottom => bottomTime >= 0 || (forwardPhase && angle >= BottomAngle);
        public double BottomTime => bottomTime;
        public double TopTime => topTime;
        /// The swing angle where the arm hangs straight down: measured on the backswing; without a real backswing, ~47 % of the way
        /// back (the stance holds the ball ~70° forward of hanging, a full backswing is 150° behind the stance).
        public float BottomAngle => backPeak > 2f ? backPeakAngle : minAngle * .47f;
        /// Forward-swing progress from the top of the backswing (0) to the bottom (1).
        public float ForwardProgress => !forwardPhase ? 0 : PastBottom ? 1 : Mathf.Clamp01((angle - minAngle) / Mathf.Max(1, BottomAngle - minAngle));
        /// Seconds since the arm passed the bottom at `now` (negative: still to go). Only meaningful on the forward swing.
        public float SinceBottom(double now)
        {
            if (!forwardPhase) return -1;
            float extra = (float)(now - lastTime);
            if (bottomTime >= 0) return (float)(now - bottomTime);
            return (angle - BottomAngle) * Mathf.Deg2Rad / Mathf.Max(1.5f, lastRate) + extra;
        }
        /// Seconds until the arm reaches the bottom (0 once past; -1 before the forward swing).
        public float BottomIn => !forwardPhase ? -1 : Mathf.Max(0, -SinceBottom(lastTime));

        public void Begin(double time)
        {
            active = true; lastTime = time;
            axisSum = Vector3.zero; backAxis = forwardAxis = forearmSum = backLine = Vector3.zero;
            angle = minAngle = peakForward = peakSpeed = backPeak = backPeakAngle = 0; forwardPhase = false; topTime = bottomTime = crossTime = -1; lastRate = 0;
            ringHead = ringCount = 0; leanSeen = NoLean;
        }

        public void Cancel() => active = false;

        /// One motion sample: CoreMotion attitude quaternion (device → reference, right-handed),
        /// rotation rate in the device frame (rad/s).
        public void Ingest(double time, float qx, float qy, float qz, float qw, float rx, float ry, float rz)
        {
            if (!active) return;
            float dt = (float)(time - lastTime);
            lastTime = time;
            if (dt <= 0 || dt > .1f) return;
            Vector3 w = Rotate(qx, qy, qz, qw, new Vector3(rx, ry, rz));   // world angular velocity, z up

            // Swing axis: horizontal angular velocity. Its sign is chosen so the backswing is negative.
            var horizontal = new Vector3(w.x, w.y, 0);
            float hMag = horizontal.magnitude;
            if (!forwardPhase)
            {
                if (hMag > LearnRate) axisSum += horizontal * dt;
            }
            Vector3 axis = axisSum.sqrMagnitude > 1e-6f ? axisSum.normalized : Vector3.zero;
            // Positive = the backswing direction while we learn it, flipped so back is negative.
            float rate = -Vector3.Dot(horizontal, axis);
            // (12-04: the mean of this sample's rate and the last one's. Adding each sample's own rate ran the angle ~4° ahead by
            // the bottom of a normal swing at 100 Hz, and with it the forearm's lean, which is what tells a wrist turn from the aim)
            angle += (rate + lastRate) * .5f * dt * Mathf.Rad2Deg;
            if (angle < minAngle) minAngle = angle;
            // Forward phase starts once the arm turns forward from the top of the backswing.
            // The line the swing's aim is measured from (12-05): the backswing's axis where the arm itself is moving back, weighted
            // by that rate. A bowler who means to spin the ball winds the wrist back at the top and into the downswing; up there
            // the forearm is near level, so that wind is a horizontal spin along the swing's line. Summed evenly up to the start of
            // the forward swing (axisSum) it tilted this line 5-8°, and the ball was sent that far to the right of the swing.
            if (!forwardPhase && rate < 0 && hMag > LearnRate) backLine += horizontal * (-rate * dt);
            if (!forwardPhase && minAngle < -MinBackswing && angle > minAngle + 10)
            {
                forwardPhase = true; topTime = time;
                backAxis = backLine.sqrMagnitude > 1e-8f ? backLine.normalized : axis;
            }
            lastRate = rate;
            // the backswing's fastest moment is the arm hanging straight down: remember that angle as the bottom
            if (!forwardPhase && -rate > backPeak) { backPeak = -rate; backPeakAngle = angle; }
            float roll = w.z, leanDeg = NoLean;
            if (forwardPhase)
            {
                if (rate > peakForward) { peakForward = rate; peakTime = time; }
                if (crossTime < 0 && angle >= BottomAngle) crossTime = time;   // the arm hangs straight down, by its angle
                // A wrist turn spins about the forearm. Off the bottom the forearm leans (by the arm's angle from hanging, along the
                // swing's line), so part of that spin is horizontal and points along the line: it would read as the swing turning.
                // Its vertical part is measured (w.z), so the leaning part is w.z·tan(lean): take it back out. Only near the bottom,
                // where the wrist turns: high in the swing a turn about vertical is the whole arm changing its line (that is aim).
                float lean = (angle - BottomAngle) * Mathf.Deg2Rad, near = Mathf.InverseLerp(50, 30, Mathf.Abs(lean) * Mathf.Rad2Deg);
                var line = new Vector3(backAxis.y, -backAxis.x, 0);   // the backswing's forward direction (up x forward-swing axis)
                // The wrist turn (12-04): spin about the forearm itself, which leans `lean` forward of hanging along the swing's own
                // line (the forward swing's once it is read, so a swing aimed off the backswing's line does not read as a turn).
                // Hanging, that is world up; in the follow-through it is not, and there the arm crossing the body turns about
                // world up without the wrist turning at all.
                Vector3 fwd = forwardAxis - backAxis * .5f; float fMag = Mathf.Sqrt(fwd.x * fwd.x + fwd.y * fwd.y);
                Vector3 along = fMag > 1e-5f ? new Vector3(-fwd.y / fMag, fwd.x / fMag, 0) : line;
                var forearm = new Vector3(-along.x * Mathf.Sin(lean), -along.y * Mathf.Sin(lean), Mathf.Cos(lean));   // hand to shoulder, world
                roll = Vector3.Dot(w, forearm);
                leanDeg = lean * Mathf.Rad2Deg;
                if (leanDeg > leanSeen) leanSeen = leanDeg;
                // ... and where that is in the phone's own frame, learned while the arm hangs (the plane's model is at its best
                // there). The phone is rigid in the hand, so from then on the spin about that one direction is the wrist turn,
                // even when the arm leaves the swing's plane (Read).
                if (Mathf.Abs(leanDeg) <= ForearmArc && leanSeen <= ForearmArc) forearmSum += Rotate(-qx, -qy, -qz, qw, forearm);
                horizontal += line * (w.z * Mathf.Tan(lean) * near);
                hMag = horizontal.magnitude;
                // the hand's speed: the whole horizontal spin (a swing aimed off the backswing line is not slower for it)
                if (rate > 0 && hMag > peakSpeed) peakSpeed = hMag;
                // past the bottom: the rate has fallen 15 % from a real swing's peak (or the arm is already well past the bottom angle)
                if (bottomTime < 0 && peakForward > 1.8f && (rate < peakForward * .85f || angle > BottomAngle + 25)) bottomTime = peakTime;
                // the forward swing's line, weighted toward its fast part: the arm hangs near vertical there, so a wrist turn (about
                // the forearm) barely tilts it, and that is where the ball leaves the hand. 12-04: only over the arc through the
                // bottom (AimArcBefore..AimArcAfter); it used to run on until the thumb lifted, so the follow-through steered the ball
                if (hMag > LearnRate && rate > 0 && leanDeg >= -AimArcBefore && leanSeen <= AimArcAfter) forwardAxis += horizontal * (hMag * dt);
            }

            ringTime[ringHead] = time; ringYaw[ringHead] = roll; ringLean[ringHead] = leanDeg; ringRate[ringHead] = new Vector3(rx, ry, rz);
            ringHead = (ringHead + 1) % Ring; ringCount = Mathf.Min(ringCount + 1, Ring);
        }

        /// When the arm was (or will be) at the bottom of the forward swing, two ways: its fastest moment (what the release is
        /// timed against) and its angle passing straight down. A pendulum's agree; a real arm's differ a little, so the wrist
        /// turn's window (TurnBefore/TurnAfter) is laid around both.
        void Bottom(double now, out double first, out double last)
        {
            double fast = bottomTime >= 0 ? bottomTime : crossTime >= 0 ? crossTime : now - SinceBottom(now);
            double hang = crossTime >= 0 ? crossTime : fast;
            first = System.Math.Min(fast, hang); last = System.Math.Max(fast, hang);
        }

        /// The wrist is still turning through the release at `now`: the arm is on its forward swing, not yet TurnAfter seconds
        /// (or TurnMaxLean degrees) past the bottom, and the phone is spinning about the forearm right now (TurnLiveRate over the
        /// last three samples). The game holds the ball that little longer, so a handshake turned through the release counts
        /// whole (BowlingGame.SpinWait); a still wrist never waits.
        public bool TurnOpen(double now)
        {
            if (!active || !forwardPhase || ringCount < 4) return false;
            Bottom(now, out _, out double last);
            if (now >= last + TurnAfter || angle - BottomAngle > TurnMaxLean) return false;
            Vector3 arm = Forearm; float sum = 0;
            for (int i = 0; i < 3; i++) sum += Roll((ringHead - 1 - i + Ring) % Ring, arm);
            return Mathf.Abs(sum) > TurnLiveRate * 3;
        }

        /// The forearm (hand to shoulder) in the phone's own frame, once the arm has hung near the bottom of the forward swing; zero before.
        Vector3 Forearm => forearmSum.sqrMagnitude > 1e-6f ? forearmSum.normalized : Vector3.zero;
        /// Sample k's spin about the forearm (rad/s): the phone's own rate about the learned forearm, or the plane's model until it is learned.
        float Roll(int k, Vector3 arm) => arm.sqrMagnitude > .5f ? Vector3.Dot(ringRate[k], arm) : ringYaw[k];

        public struct Reading
        {
            public float HandSpeed, BallSpeed, Load, TwistDeg, TwistRate, RevRpm, AxisDeg, DriftDeg;
            /// The forward swing's direction against the backswing's line (degrees, + = right), and the launch it aims (AimFromSwing).
            public float SwingAimDeg, AimDeg;
        }

        /// The swing as measured at `time`, and the reading ends (the ball has left the hand).
        public Reading Measure(double time)
        {
            var r = Read(time);
            active = false;
            return r;
        }

        /// The swing as read so far at `now`; the detector keeps listening. The game reads at the thumb lift (the timing and the
        /// pace) and once more as the ball leaves the hand (Measure: the wrist turn and the line, by then whole).
        public Reading Read(double now)
        {
            var r = new Reading { Load = Load };
            r.HandSpeed = Mathf.Max(0, peakForward, peakSpeed) * ArmLength;
            r.BallSpeed = BallSpeed(r.HandSpeed, r.Load);

            // Wrist turn about the forearm through the bottom of the forward swing (TurnBefore..TurnAfter). Positive
            // (counter-clockwise seen from the shoulder; from above while the arm hangs) is a right-hander's handshake turn: the hook.
            float twist = 0, peak = 0;
            if (forwardPhase)
            {
                Bottom(now, out double first, out double last);
                double from = first - TurnBefore, to = last + TurnAfter;
                Vector3 arm = Forearm;
                for (int i = 0; i + 1 < ringCount; i++)
                {
                    int k = (ringHead - 1 - i + Ring) % Ring;
                    int prev = (k - 1 + Ring) % Ring;
                    double t = ringTime[k];
                    float lean = ringLean[k];
                    if (lean <= NoLean) break;                          // back at the top of the backswing
                    if (t > to || t > now + .02) continue;
                    if (t < from && lean < -TurnArcBefore) break;       // too early by the clock and by the arm's angle
                    if (lean > TurnMaxLean) continue;                   // high in the follow-through
                    float step = (float)(ringTime[k] - ringTime[prev]);
                    if (step <= 0 || step > .1f) continue;
                    float roll = Roll(k, arm);
                    twist += roll * step;
                    if (Mathf.Abs(roll) > Mathf.Abs(peak)) peak = roll;
                }
            }
            r.TwistDeg = twist * Mathf.Rad2Deg;
            r.TwistRate = peak;
            (r.RevRpm, r.AxisDeg) = Spin(r.TwistDeg, peak);

            r.SwingAimDeg = forwardPhase ? Heading(backAxis, forwardAxis) : 0;
            r.DriftDeg = Mathf.Abs(r.SwingAimDeg);
            r.AimDeg = AimFromSwing(r.SwingAimDeg);
            return r;
        }

        /// Phone hand speed → ball speed (m/s): a soft curve, so a flailing phone cannot throw
        /// an absurd ball and a gentle swing still reaches the pins. Shorter backswings cap it a little.
        /// 10-27 (Adnan: "make it easier to get velocity, way more sensitivity"): was 4 + 5.5 (1 - e^(-v/3.5)) x 0.75-1 by load
        /// (a full phone swing ~16 mph, an easy one ~12), then 5.2 + 4.6 (1 - e^(-v/2.2)) x 0.9-1.
        /// 10-27 feel pass (Adnan: "make sure it's easy to put a good amount of power"): the curve rises sooner and flattens below
        /// the top, so the speed is mostly made by any real swing, not by swinging harder (BowlingSkill.On = false). Peak rate at the bottom → mph:
        /// a lazy 1.5 rad/s ~16.5, a gentle 2.5 ~18.3, a normal 4 ~19.8, a brisk 6 ~20.7, a hard 9 ~21.1 (the top is 21.25);
        /// a short backswing costs at most 5 %.
        /// 11-21 skill pass (BowlingSkill.On; Adnan: "ball speed ... doesn't matter"): the curve above packs a normal-to-hard swing
        /// into 19.8-21 mph, so how hard you swing barely moved the ball. Now it spreads over the whole human range, a normal swing
        /// still gets a good pace: lazy 1.5 rad/s ~14 mph, gentle 2.5 ~16, normal 4 ~18.4, brisk 6 ~20.6, hard 9 ~22.5 (top 23.5),
        /// and a short backswing costs up to 10 %. On the house pattern each mph moves a hook ball ~1.5 boards at the pins.
        public static float BallSpeed(float handSpeed, float load)
        {
            if (BowlingSkill.On)
            {
                float k = 4.5f + 6.55f * (1 - Mathf.Exp(-handSpeed / 3.1f));
                return Mathf.Clamp(k * Mathf.Lerp(.9f, 1f, Mathf.Clamp01(load / .5f)), BowlingRelease.MinSpeed, BowlingRelease.MaxSpeed);
            }
            float s = 5.25f + 4.25f * (1 - Mathf.Exp(-handSpeed / 1.4f));
            return Mathf.Clamp(s * Mathf.Lerp(.95f, 1f, Mathf.Clamp01(load / .4f)), BowlingRelease.MinSpeed, BowlingRelease.MaxSpeed);
        }

        /// The wrist turn before the lift → revs and axis rotation. A still wrist rolls the ball end over end (~120 rpm); a sharp
        /// flick adds revs; the turn's angle tilts the axis (the hook). Below the dead zone the ball goes straight.
        /// Skill pass: dead zone 8° → 4° (a still wrist is a choice: the spare ball), revs reach 500 instead of 450.
        public static (float rpm, float axis) Spin(float twistDeg, float twistRate)
        {
            bool skill = BowlingSkill.On;
            float rpm = Mathf.Clamp(RevsBase + Mathf.Abs(twistRate) * RevsPerRate, 0, skill ? 500 : 450);
            float axis = Mathf.Clamp(twistDeg, -MaxAxis, MaxAxis);
            if (Mathf.Abs(twistDeg) < (skill ? StraightWristSkill : StraightWrist)) { axis = 0; rpm = Mathf.Min(rpm, 160); }
            return (rpm, axis);
        }

        public const float StraightWrist = 8, StraightWristSkill = 4;

        /// Swing aim: degrees the forward swing turns off the backswing's line that change nothing (nobody swings a phone dead
        /// straight), the launch turn per degree past that, and the most it can turn the ball. 1° of launch is ~32 cm at the head
        /// pin (12 boards): a 10° swing to the right moves the ball ~8 boards right, a 20° one ~15; 2.5° (the cap) is gutter to pocket.
        public const float AimDeadZone = 3, AimPerDeg = .12f, MaxSwingAim = 2.5f;

        /// Launch angle (degrees, + = right) for a forward swing `swingDeg` off the backswing's line: proportional past a small
        /// dead zone, continuous (no jump at its edge), capped.
        public static float AimFromSwing(float swingDeg)
        {
            float past = Mathf.Max(0, Mathf.Abs(swingDeg) - AimDeadZone);
            return Mathf.Sign(swingDeg) * Mathf.Min(MaxSwingAim, past * AimPerDeg);
        }

        /// Signed turn (degrees, + = clockwise seen from above: toward the bowler's right) from the backswing's line to the forward
        /// swing's. backAxis is the backswing's spin axis (horizontal); forward is the summed forward-swing spin, which turns the
        /// other way, so the backswing's forward direction is -backAxis. z is up (CoreMotion), so counter-clockwise is +, hence the minus.
        static float Heading(Vector3 backAxis, Vector3 forward)
        {
            if (backAxis.sqrMagnitude < 1e-8f || forward.sqrMagnitude < 1e-8f) return 0;
            Vector3 a = -backAxis.normalized, b = forward.normalized;
            return -Mathf.Atan2(a.x * b.y - a.y * b.x, a.x * b.x + a.y * b.y) * Mathf.Rad2Deg;
        }

        /// Rotates a vector by a right-handed unit quaternion (Hamilton product q v q*).
        public static Vector3 Rotate(float x, float y, float z, float w, Vector3 v)
        {
            // t = 2 * cross(q.xyz, v); v' = v + w t + cross(q.xyz, t)
            float tx = 2 * (y * v.z - z * v.y), ty = 2 * (z * v.x - x * v.z), tz = 2 * (x * v.y - y * v.x);
            return new Vector3(v.x + w * tx + (y * tz - z * ty), v.y + w * ty + (z * tx - x * tz), v.z + w * tz + (x * ty - y * tx));
        }
    }
}
