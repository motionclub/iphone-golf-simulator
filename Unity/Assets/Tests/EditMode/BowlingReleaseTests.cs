using System;
using System.Collections.Generic;
using GolfArcade.Bowling;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// The release, read like a bowler's (12-04, Adnan: "I should be able to spin a ball like a true bowler, rn it just follows
    /// where ur phone goes on the follow thru"). The ball's line is the swing's direction through the bottom of the arc; the hook
    /// is the wrist turn about the forearm at and just after the release; neither hangs on when the thumb lifts or on what the
    /// arm does in the follow-through. Before the fix a thumb lifted 0.22 s past the bottom read this file's 35° drift across the
    /// body as a 5.5° swing to the left and a 5° wrist turn (4 boards at the pins; 8.6 boards at 0.35 s), and a 45° handshake as
    /// 27° (clean lift), 22° (late) or nothing at all (thumb still on at 0.35 s).
    ///
    /// Synthetic phone swings at CoreMotion's 100 Hz (integrated at 1 kHz). World: z up, +y down the lane, +x the bowler's right.
    /// The arm is a pendulum about the shoulder (stance 70° forward of hanging, drop, backswing, forward swing of quarter period
    /// `Q`, follow-through); the phone's z axis runs up the forearm.
    public class BowlingReleaseTests
    {
        bool onWas, easyWas;
        [SetUp] public void SkillOn() { onWas = BowlingSkill.On; easyWas = BowlingSkill.EasyLanes; BowlingSkill.On = true; BowlingSkill.EasyLanes = false; }
        [TearDown] public void SkillBack() { BowlingSkill.On = onWas; BowlingSkill.EasyLanes = easyWas; }

        struct Q4
        {
            public double x, y, z, w;
            public Q4(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; }
            public static Q4 Axis(double ax, double ay, double az, double a) { double s = Math.Sin(a / 2); return new Q4(ax * s, ay * s, az * s, Math.Cos(a / 2)); }
            public static Q4 operator *(Q4 a, Q4 b) => new Q4(a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
            public Q4 Conj => new Q4(-x, -y, -z, w);
            public Q4 Norm { get { double n = Math.Sqrt(x * x + y * y + z * z + w * w); return new Q4(x / n, y / n, z / n, w / n); } }
            public double[] Rot(double[] v) { var p = this * new Q4(v[0], v[1], v[2], 0) * Conj; return new[] { p.x, p.y, p.z }; }
        }

        sealed class Swing
        {
            public double Back = 70, Q = .36, Follow = 100;
            /// The swing's plane turns this far (+ = right) during the first 60 % of the downswing.
            public double AimDeg;
            /// The wrist turns this far about the forearm (+ = a right-hander's handshake), over TwistFrom..TwistTo seconds from the bottom.
            public double TwistDeg, TwistFrom = -.06, TwistTo = .14;
            /// The hand's path bends this far sideways (+ = right) from 0.03 s past the bottom to the top of the follow-through,
            /// with no turn about the forearm (DriftRoll 0) or with the shoulder's own roll (±1: tan(lean/2) of the sideways rate).
            public double DriftDeg, DriftRoll;
            /// The thumb lifts this long after the bottom (the clean release is ReleaseAfterBottom).
            public double Lift = BowlingGame.ReleaseAfterBottom;
            /// The ball leaves the hand this long after the lift (the bowler's beat). Negative: the beat is the lift itself, so the
            /// ball waits only while the wrist still turns, SpinWait at most (the game's HeldDue: the least the detector ever hears).
            public double Beat = -1;
            /// After the follow-through the arm drops back to 20° and the phone is turned this far (the player looks at it).
            public double FidgetDeg;
            public float Board = 20;
            /// The wrist winds the other way first (cupped behind the ball) by this much, from 0.30 to 0.12 s before the bottom.
            public double WindDeg;
            /// How the phone sits in the hand. 0: its z runs up the forearm. The rest are a phone gripped like a ball, its long
            /// axis down the forearm toward the fingers: 1 screen on the palm, 2 screen in toward the body, 3 screen out.
            public int Grip;
        }

        /// The phone's axes (the images of its x, y, z) in the forearm's frame: x the bowler's right, y down the lane, z hand to
        /// shoulder, as the arm hangs.
        static Q4 GripOf(int grip)
        {
            double h = Math.Sqrt(.5);
            switch (grip)
            {
                case 1: return new Q4(-h, 0, 0, h);          // x -> x, y -> -z, z -> +y: a quarter turn about x
                case 2: return new Q4(.5, .5, -.5, -.5);     // x -> +y, y -> -z, z -> -x
                case 3: return new Q4(.5, -.5, .5, -.5);     // x -> -y, y -> -z, z -> +x
                default: return new Q4(0, 0, 0, 1);
            }
        }

        struct Result
        {
            public BowlingSwingDetector.Reading AtLift, Final;
            public BowlingThrow Throw; public BallState End;
            public float Arrows, At45Ft, Head, FurthestRight;
            public bool TurnOpenAtLift, ActiveAfterRead;
        }

        static double S(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        static Result Run(Swing sp)
        {
            double q = sp.Q, back = sp.Back;
            double q1 = q * .62, q2 = q1 * back / 35, q4 = q * sp.Follow / back, tDrop = .45, tBack = tDrop + q1, tTop = tBack + q2, bottom = tTop + q;
            double lift = bottom + sp.Lift;
            bool inStep = sp.Beat < 0; double readAt = lift + (inStep ? BowlingGame.SpinWait : sp.Beat);
            double Phi(double t)
            {
                if (t < tDrop) { double u = t / tDrop; return 70 - 35 * u * u * (3 - 2 * u); }
                if (t < tBack) return 35 * Math.Cos(Math.PI / 2 * (t - tDrop) / q1);
                if (t < tTop) return -back * Math.Sin(Math.PI / 2 * (t - tBack) / q2);
                if (t < bottom) return -back * Math.Cos(Math.PI / 2 * (t - tTop) / q);
                if (sp.FidgetDeg != 0 && t > bottom + q4) return sp.Follow + (20 - sp.Follow) * S((t - bottom - q4) / .3);
                return sp.Follow * Math.Sin(Math.PI / 2 * Math.Min(1, (t - bottom) / q4));
            }
            double Yaw(double t) => t < tTop ? 0 : sp.AimDeg * S((t - tTop) / (q * .6));
            double Twist(double t) => sp.TwistDeg * S((t - (bottom + sp.TwistFrom)) / (sp.TwistTo - sp.TwistFrom)) + sp.FidgetDeg * S((t - bottom - q4) / .3)
                - sp.WindDeg * S((t - (bottom - .30)) / .18);
            Q4 grip = GripOf(sp.Grip);
            double Drift(double t) => sp.DriftDeg * S((t - (bottom + .03)) / Math.Max(.01, q4 - .03));

            var d = new BowlingSwingDetector(); d.Begin(0);
            const double h = .001;
            var att = Q4.Axis(1, 0, 0, Phi(0) * Math.PI / 180);
            var res = new Result();
            bool lifted = false, done = false;
            int n = (int)Math.Round((readAt + .02) / h);
            for (int i = 1; i <= n && !done; i++)
            {
                double t = i * h, tm = t - h / 2;
                double D(Func<double, double> f) => (f(tm + h / 2) - f(tm - h / 2)) / h * Math.PI / 180;
                // the arm (shoulder to hand), the swing's axis square to it, and the sideways axis (turning about it moves the hand
                // along the swing's axis with no roll about the forearm)
                var a = att.Rot(new[] { 0.0, 0, -1 });
                double yaw = -Yaw(tm) * Math.PI / 180;
                var s0 = new[] { Math.Cos(yaw), Math.Sin(yaw), 0 };
                double sa = Dot(s0, a); var s = new[] { s0[0] - sa * a[0], s0[1] - sa * a[1], s0[2] - sa * a[2] };
                double sn = Math.Sqrt(Dot(s, s)); s = new[] { s[0] / sn, s[1] / sn, s[2] / sn };
                var side = Cross(a, s);
                double dPhi = D(Phi), dYaw = -D(Yaw), dDr = D(Drift);
                double dTw = D(Twist) - sp.DriftRoll * dDr * Math.Tan(Math.Max(0, Phi(tm)) * Math.PI / 360);
                var w = new[] { s[0] * dPhi + side[0] * dDr - a[0] * dTw, s[1] * dPhi + side[1] * dDr - a[1] * dTw, s[2] * dPhi + side[2] * dDr - a[2] * dTw + dYaw };
                double wn = Math.Sqrt(Dot(w, w));
                if (wn > 1e-12) att = (Q4.Axis(w[0] / wn, w[1] / wn, w[2] / wn, wn * h) * att).Norm;
                if (i % 10 != 0) continue;
                // what CoreMotion hands over (SportsMotion.swift consume → SportsSample q, r): the phone's attitude, device → reference
                // with z up, and its rotation rate about its own axes
                var dev = (att * grip).Norm;
                var r = dev.Conj.Rot(w);
                d.Ingest(t, (float)dev.x, (float)dev.y, (float)dev.z, (float)dev.w, (float)r[0], (float)r[1], (float)r[2]);
                if (!lifted && t >= lift - 1e-6)
                {
                    lifted = true;
                    res.AtLift = d.Read(t); res.TurnOpenAtLift = d.TurnOpen(t); res.ActiveAfterRead = d.Active;
                }
                if (lifted && (t >= readAt - 1e-6 || (inStep && !d.TurnOpen(t)))) { res.Final = d.Measure(t); done = true; }
            }
            Assert.IsTrue(done, "the swing was read");
            // the game's own resolve (BowlingGame.Release / FinishHeld): the pace from the lift, the turn and the line from the last
            // read, a clean release (the grade's own pull and scatter are not what is under test)
            res.Throw = BowlingRelease.Resolve(new BowlingSwing
            {
                Board = sp.Board, Speed = res.AtLift.BallSpeed, RevRpm = res.Final.RevRpm, AxisDeg = res.Final.AxisDeg,
                AimDeg = res.Final.AimDeg, TimingError = 0, Seed = 1,
            });
            var path = new List<BallState>();
            res.End = BowlingBall.Roll(res.Throw.Launch(), OilPattern.House, path, 1);
            res.Arrows = BoardAt(path, BowlingLane.ArrowsFar - .31f);   // 15 ft
            res.At45Ft = BoardAt(path, 13.72f);
            var read = BowlingShotRead.From(res.Throw, res.End);
            res.Head = read.Valid ? read.HeadBoard : float.NaN;
            res.FurthestRight = float.MaxValue;
            foreach (var p in path) res.FurthestRight = Mathf.Min(res.FurthestRight, BowlingLane.XBoard(p.Position.x));
            return res;
        }

        static float BoardAt(List<BallState> path, float z)
        {
            for (int i = 1; i < path.Count; i++)
                if (path[i].Position.z >= z)
                    return BowlingLane.XBoard(Mathf.Lerp(path[i - 1].Position.x, path[i].Position.x, Mathf.InverseLerp(path[i - 1].Position.z, path[i].Position.z, z)));
            return float.NaN;
        }

        static string Line(string name, Result r) =>
            FormattableString.Invariant($"RELEASE {name}: swing line {r.Final.SwingAimDeg:0.0} launch {r.Throw.LaunchDeg:0.00} wrist turn {r.Final.TwistDeg:0.0} axis {r.Throw.AxisDeg:0.0} rpm {r.Throw.RevRpm:0} mph {r.Throw.Speed * 2.237f:0.0} | board at arrows {r.Arrows:0.0} at 45 ft {r.At45Ft:0.0} at head pin {r.Head:0.0}");

        /// When the thumb lifts, seconds after the bottom: the clean release, late, and still on deep in the follow-through.
        static readonly double[] Lifts = { BowlingGame.ReleaseAfterBottom, .22, .35 };

        // ------------------------------------------------------------------ the five swings

        [Test]
        public void StraightSwingNoTurnIsAStraightBall()
        {
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { Lift = lift });
                TestContext.WriteLine(Line($"1 straight, no turn, lift +{lift:0.00}", r));
                Assert.AreEqual(0, r.Final.AimDeg, .01f, $"launch, lift +{lift}");
                Assert.AreEqual(0, r.Final.AxisDeg, .01f, $"axis, lift +{lift}");
                Assert.That(r.Final.RevRpm, Is.LessThanOrEqualTo(160));
                Assert.That(Mathf.Abs(r.Head - 20), Is.LessThan(.2f), "it stays on its board");
            }
        }

        [Test]
        public void HandshakeTurnAtTheReleaseHooksWheneverTheThumbLifts()
        {
            float first = 0;
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { TwistDeg = 45, Lift = lift });
                TestContext.WriteLine(Line($"2 straight + handshake 45, lift +{lift:0.00}", r));
                Assert.That(r.Final.TwistDeg, Is.EqualTo(45f).Within(4f), $"the whole turn is read, lift +{lift}");
                Assert.That(r.Throw.AxisDeg, Is.GreaterThan(30));
                Assert.That(r.Throw.RevRpm, Is.GreaterThan(230));
                Assert.That(Mathf.Abs(r.Final.AimDeg), Is.LessThan(.05f), "the wrist turn is not the aim: it starts straight");
                Assert.That(Mathf.Abs(r.Arrows - 20), Is.LessThan(.3f), "straight over the arrows");
                Assert.That(r.Head - 20, Is.GreaterThan(5f), "and curves back: more than 5 boards left at the pins");
                if (first == 0) first = r.Final.TwistDeg;
                Assert.That(r.Final.TwistDeg, Is.EqualTo(first).Within(1f), "the same hook however long the thumb stays on");
            }
        }

        [Test]
        public void HookSkidsThroughTheOilAndHooksAtTheBackEnd()
        {
            var r = Run(new Swing { TwistDeg = 45 });
            float hook = r.Head - 20;
            Assert.That(r.At45Ft - 20, Is.LessThan(hook * .25f), "three quarters of the hook comes in the last 15 ft");
            Assert.That(r.At45Ft - 20, Is.GreaterThanOrEqualTo(0));
        }

        [TestCase(-35)] [TestCase(35)] [TestCase(-50)]
        public void FollowThroughDriftWithNoWristTurnDoesNotSteer(double drift)
        {
            var straight = Run(new Swing());
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { DriftDeg = drift, Lift = lift });
                TestContext.WriteLine(Line($"3 straight + drift {drift} across, no turn, lift +{lift:0.00}", r));
                Assert.That(Mathf.Abs(r.Final.SwingAimDeg), Is.LessThan(1.5f), $"the swing's line, lift +{lift}");
                Assert.AreEqual(0, r.Final.AimDeg, .01f, $"launch, lift +{lift}");
                Assert.That(Mathf.Abs(r.Final.TwistDeg), Is.LessThan(2f), $"no wrist turn is read, lift +{lift}");
                Assert.AreEqual(0, r.Final.AxisDeg, .01f, $"axis, lift +{lift}");
                Assert.That(Mathf.Abs(r.Head - straight.Head), Is.LessThan(.2f), "the same ball as with no drift");
            }
        }

        [TestCase(1)] [TestCase(-1)]
        public void DriftWithTheShouldersOwnRollBarelyMovesTheBall(double roll)
        {
            // a real arm swept across the body may roll a little with the shoulder: at most a touch of spin, under a board at the pins
            var straight = Run(new Swing());
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { DriftDeg = -35, DriftRoll = roll, Lift = lift });
                Assert.AreEqual(0, r.Final.AimDeg, .01f);
                Assert.That(Mathf.Abs(r.Final.TwistDeg), Is.LessThan(6f));
                Assert.That(Mathf.Abs(r.Head - straight.Head), Is.LessThan(1f));
            }
        }

        [Test]
        public void SwingAimedRightWithATurnGoesOutRightAndHooksBack()
        {
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { AimDeg = 12, TwistDeg = 45, Lift = lift });
                TestContext.WriteLine(Line($"4b aimed 12 right + handshake 45, lift +{lift:0.00}", r));
                Assert.That(r.Final.SwingAimDeg, Is.EqualTo(12f).Within(2f), "the swing's line through the bottom");
                Assert.That(r.Final.AimDeg, Is.InRange(.8f, 1.4f), "launch, degrees right");
                Assert.That(r.Final.TwistDeg, Is.EqualTo(45f).Within(4f));
                Assert.That(r.Arrows, Is.LessThan(18f), "right of where it started at the arrows");
                Assert.That(r.Head - r.FurthestRight, Is.GreaterThan(2f), "then back to the left");
            }
            // 3° off the backswing's line is inside the aim's dead zone (nobody swings a phone dead straight): it starts straight
            var three = Run(new Swing { AimDeg = 3, TwistDeg = 45 });
            TestContext.WriteLine(Line("4 aimed 3 right + handshake 45", three));
            Assert.That(three.Final.SwingAimDeg, Is.EqualTo(3f).Within(1.5f));
            Assert.That(Mathf.Abs(three.Final.AimDeg), Is.LessThan(.1f));
            Assert.That(three.Final.TwistDeg, Is.EqualTo(45f).Within(4f));
        }

        [Test]
        public void ReverseTurnIsABackUpBall()
        {
            foreach (double lift in Lifts)
            {
                var r = Run(new Swing { TwistDeg = -35, Lift = lift });
                TestContext.WriteLine(Line($"5 straight + reverse turn 35, lift +{lift:0.00}", r));
                Assert.That(r.Final.TwistDeg, Is.EqualTo(-35f).Within(4f));
                Assert.That(r.Throw.AxisDeg, Is.LessThan(-25));
                Assert.That(Mathf.Abs(r.Final.AimDeg), Is.LessThan(.05f));
                Assert.That(20 - r.Head, Is.GreaterThan(3f), "it curves to the right");
            }
        }

        // ------------------------------------------------------------------ how it scales

        [Test]
        public void MoreTurnIsMoreHookUpToACap()
        {
            float last = -1, lastHead = 0;
            foreach (int turn in new[] { 0, 10, 20, 30, 45, 60, 75, 90 })
            {
                var r = Run(new Swing { TwistDeg = turn });
                TestContext.WriteLine(Line($"turn {turn}", r));
                float hook = r.Head - 20;
                Assert.That(hook, Is.GreaterThan(last), $"{turn}° hooks more than the turn before it");
                last = hook; lastHead = r.Head;
            }
            Assert.That(last, Is.InRange(9f, 17f), "a 90° turn: a big hook, still on the lane from the middle");
            Assert.That(Run(new Swing { TwistDeg = 20 }).Head - 20, Is.InRange(1.5f, 4.5f), "a small turn is a small hook");
            // far more turn than a wrist has: the axis, the revs and the side roll stop at their caps
            var wild = Run(new Swing { TwistDeg = 170 });
            Assert.That(wild.Final.AxisDeg, Is.LessThanOrEqualTo(BowlingSwingDetector.MaxAxis));
            Assert.That(wild.Final.RevRpm, Is.LessThanOrEqualTo(500));
            float side = wild.Throw.RevRpm * 2 * Mathf.PI / 60 * Mathf.Sin(wild.Throw.AxisDeg * Mathf.Deg2Rad);
            Assert.That(side, Is.LessThanOrEqualTo(BowlingRelease.SideRollCeiling));
            Assert.That(lastHead, Is.LessThan(BowlingLane.Boards));
        }

        [Test]
        public void AFasterTurnPutsMoreRevsOn()
        {
            var slow = Run(new Swing { TwistDeg = 45, TwistFrom = -.10, TwistTo = .18 });
            var fast = Run(new Swing { TwistDeg = 45, TwistFrom = -.02, TwistTo = .10 });
            Assert.That(slow.Final.TwistDeg, Is.EqualTo(45f).Within(4f));
            Assert.That(fast.Final.TwistDeg, Is.EqualTo(45f).Within(4f));
            Assert.That(fast.Final.RevRpm, Is.GreaterThan(slow.Final.RevRpm + 50));
            Assert.That(fast.Head, Is.GreaterThan(slow.Head), "and it hooks more");
        }

        [Test]
        public void ATurnWellBeforeOrAfterTheReleaseIsNotTheRelease()
        {
            // halfway down the downswing, or up in the follow-through: not the handshake at the release
            Assert.That(Mathf.Abs(Run(new Swing { TwistDeg = 45, TwistFrom = -.34, TwistTo = -.16, Beat = .5 }).Final.TwistDeg), Is.LessThan(8f));
            Assert.That(Mathf.Abs(Run(new Swing { TwistDeg = 45, TwistFrom = .25, TwistTo = .45, Beat = .5 }).Final.TwistDeg), Is.LessThan(4f));
            // the arm drops after the swing and the phone is turned to look at it while the bowler has yet to let go
            var looked = Run(new Swing { FidgetDeg = 80, Beat = .8 });
            Assert.AreEqual(0, looked.Final.AxisDeg, .01f);
            Assert.AreEqual(0, looked.Final.AimDeg, .01f);
            var hooked = Run(new Swing { TwistDeg = 45, FidgetDeg = 80, Beat = .8 });
            Assert.That(hooked.Final.TwistDeg, Is.EqualTo(45f).Within(4f));
        }

        [Test]
        public void TheWristTurnDoesNotMoveTheLine()
        {
            foreach (int turn in new[] { -60, -35, 45, 75 })
            {
                var r = Run(new Swing { TwistDeg = turn });
                Assert.That(Mathf.Abs(r.Final.SwingAimDeg), Is.LessThan(BowlingSwingDetector.AimDeadZone), $"turn {turn}: swing line {r.Final.SwingAimDeg:0.0}");
                Assert.AreEqual(0, r.Final.AimDeg, .01f);
            }
        }

        [TestCase(30, .50)] [TestCase(45, .42)] [TestCase(70, .36)] [TestCase(95, .22)]
        public void EveryTempoReadsTheTurnAndIgnoresTheDrift(double back, double q)
        {
            var hook = Run(new Swing { Back = back, Q = q, TwistDeg = 45, DriftDeg = -35, Lift = .22 });
            Assert.That(hook.Final.TwistDeg, Is.EqualTo(45f).Within(5f));
            Assert.AreEqual(0, hook.Final.AimDeg, .01f);
            var straight = Run(new Swing { Back = back, Q = q, DriftDeg = -35, Lift = .22 });
            Assert.AreEqual(0, straight.Final.AxisDeg, .01f);
            Assert.AreEqual(0, straight.Final.AimDeg, .01f);
        }

        // ------------------------------------------------------------------ really trying to spin it (12-05)

        /// Adnan, on the shipped build: "when i try to spin it it just goes to the right". A right-hander's spin attempt is not a
        /// tidy handshake at the bottom: the forearm turn starts just before the bottom and runs on through a follow-through that
        /// comes up (the elbow folds: 150° past hanging) and across the body, and the thumb is often still on. The old reading
        /// summed the swing's line until the thumb lifted, and up there a turn about the leaning forearm is a horizontal spin
        /// along the line: it read as a swing 7-12° to the right (up to 12 boards right of a straight ball).
        [Test]
        public void ARealSpinAttemptHooksLeftAndIsNotPushedRight([Values(.06, .22, .35, .45)] double lift, [Values(0, 1, 2, 3)] int grip)
        {
            var still = Run(new Swing { Follow = 150, Lift = lift });
            var spin = Run(new Swing { Follow = 150, DriftDeg = -30, TwistDeg = 60, TwistFrom = -.04, TwistTo = .36, Lift = lift, Grip = grip });
            TestContext.WriteLine(Line($"spin attempt 60 over 0.40 s, up and across, lift +{lift:0.00}, grip {grip}", spin));
            Assert.That(Mathf.Abs(spin.Final.SwingAimDeg), Is.LessThan(1.5f), "the turn is not read as the swing's line");
            Assert.AreEqual(0, spin.Final.AimDeg, .01f, "so the ball starts straight");
            Assert.That(spin.Final.TwistDeg, Is.GreaterThan(28f), "the part of the turn made through the release is read as a hook");
            Assert.That(spin.Throw.AxisDeg, Is.GreaterThan(25f));
            Assert.That(spin.Head - still.Head, Is.GreaterThan(3f), "it finishes left of the same swing with a still wrist");
            Assert.That(spin.FurthestRight, Is.GreaterThan(19.5f), "and never wanders right of its board on the way");
        }

        /// The wind-up: the wrist cupped back (clockwise) at the top and into the downswing before it turns through the ball. The
        /// forearm is near level there, so the wind is a horizontal spin along the swing's line; it used to tilt the backswing's
        /// line (the one the aim is measured from) and the ball left 5-8° to the right of the swing, 13-25° before 12-04.
        [TestCase(30, 60, .06)] [TestCase(30, 60, .35)] [TestCase(45, 90, .06)] [TestCase(45, 90, .35)]
        public void WindingTheWristBackFirstDoesNotPushTheBallRight(double wind, double turn, double lift)
        {
            foreach (int grip in new[] { 0, 1, 2, 3 })
            {
                var still = Run(new Swing { Follow = 150, Lift = lift });
                var spin = Run(new Swing { Follow = 150, DriftDeg = -30, WindDeg = wind, TwistDeg = turn, TwistFrom = -.08, TwistTo = .24, Lift = lift, Grip = grip });
                TestContext.WriteLine(Line($"wind {wind} then turn {turn}, lift +{lift:0.00}, grip {grip}", spin));
                Assert.That(Mathf.Abs(spin.Final.SwingAimDeg), Is.LessThan(2.5f), "inside the aim's dead zone");
                Assert.AreEqual(0, spin.Final.AimDeg, .01f, "the ball starts straight");
                Assert.That(spin.Final.TwistDeg, Is.GreaterThan(turn * .6), "the wind-up is not counted against the turn");
                Assert.That(spin.Head - still.Head, Is.GreaterThan(4f), "it hooks left");
            }
        }

        /// The reading is made in the room's frame (attitude x rate), so how the phone lies in the hand changes nothing.
        [Test]
        public void TheGripDoesNotChangeTheReading()
        {
            var first = Run(new Swing { AimDeg = 10, TwistDeg = 45, DriftDeg = -35, Lift = .22 });
            for (int grip = 1; grip <= 3; grip++)
            {
                var r = Run(new Swing { AimDeg = 10, TwistDeg = 45, DriftDeg = -35, Lift = .22, Grip = grip });
                Assert.AreEqual(first.Final.SwingAimDeg, r.Final.SwingAimDeg, .05f, $"line, grip {grip}");
                Assert.AreEqual(first.Final.TwistDeg, r.Final.TwistDeg, .05f, $"turn, grip {grip}");
                Assert.AreEqual(first.Final.HandSpeed, r.Final.HandSpeed, .01f, $"pace, grip {grip}");
            }
        }

        /// Both still matter (Adnan: "its not that i dont want wrist direction to matter"): the swing's direction through the
        /// bottom aims the ball, the turn hooks it, and neither leaks into the other.
        [Test]
        public void TheSwingAimsAndTheTurnHooksTogether()
        {
            var right = Run(new Swing { AimDeg = 12, TwistDeg = 60, TwistFrom = -.04, TwistTo = .36, Follow = 150, DriftDeg = -30, Lift = .35, Grip = 1 });
            var left = Run(new Swing { AimDeg = -12, TwistDeg = 60, TwistFrom = -.04, TwistTo = .36, Follow = 150, DriftDeg = -30, Lift = .35, Grip = 1 });
            var none = Run(new Swing { AimDeg = 12, Follow = 150, Lift = .35, Grip = 1 });
            TestContext.WriteLine(Line("aimed 12 right + spin attempt", right));
            TestContext.WriteLine(Line("aimed 12 left + spin attempt", left));
            Assert.That(right.Final.SwingAimDeg, Is.EqualTo(12f).Within(1.5f));
            Assert.That(left.Final.SwingAimDeg, Is.EqualTo(-12f).Within(1.5f));
            Assert.That(right.Final.AimDeg, Is.EqualTo(BowlingSwingDetector.AimFromSwing(12)).Within(.2f), "about 1.1° of launch to the right");
            Assert.That(left.Final.AimDeg, Is.EqualTo(BowlingSwingDetector.AimFromSwing(-12)).Within(.2f));
            Assert.That(right.Arrows, Is.LessThan(18f), "out to the right over the arrows");
            Assert.That(right.Head - none.Head, Is.GreaterThan(3f), "and hooked back left of the same aim with a still wrist");
            // (a turn this slow is still going when its window closes 0.18 s past the bottom, and the swing's fastest moment, one
            // of the two marks of the bottom, falls a few hundredths later on a swing aimed left: it reads ~46° there, ~35° aimed right)
            Assert.That(right.Final.TwistDeg, Is.GreaterThan(28f), "a hook whichever way the swing points");
            Assert.That(left.Final.TwistDeg, Is.GreaterThan(28f));
            Assert.That(left.Final.TwistDeg, Is.EqualTo(right.Final.TwistDeg).Within(15f));
        }

        // ------------------------------------------------------------------ the game's two reads

        [Test]
        public void TheLiftReadsThePaceAndTheBallWaitsOnlyForATurningWrist()
        {
            // a still wrist: nothing to wait for, the ball goes on its beat
            var still = Run(new Swing());
            Assert.IsFalse(still.TurnOpenAtLift);
            Assert.IsTrue(still.ActiveAfterRead, "Read leaves the detector listening");
            // a handshake under way as the thumb lifts: the lift alone hears part of it, the ball waits (SpinWait at most) for the rest
            var turning = Run(new Swing { TwistDeg = 45 });
            Assert.IsTrue(turning.TurnOpenAtLift);
            Assert.That(turning.AtLift.TwistDeg, Is.LessThan(35f), "at the lift the turn is not over");
            Assert.That(turning.Final.TwistDeg, Is.EqualTo(45f).Within(4f), "as the ball leaves it is");
            Assert.AreEqual(turning.AtLift.BallSpeed, still.AtLift.BallSpeed, .2f, "the pace is the swing's, turn or no turn");
            // a bowler well ahead of the beat is read whole too
            Assert.That(Run(new Swing { TwistDeg = 45, Beat = .6 }).Final.TwistDeg, Is.EqualTo(45f).Within(4f));
            // a lift right at the bottom (still a good release) with the beat on it: SpinWait hears nearly all of the turn
            Assert.That(Run(new Swing { TwistDeg = 45, Lift = 0 }).Final.TwistDeg, Is.GreaterThan(38f));
        }
    }
}
