using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 4, gate S-G1): the split screen at every screen it can be shown on. Each display
    /// shape gives its halves a different shape (a TV's are a bit taller than wide, a phone's in landscape a bit wider, an iPad's
    /// tall), and a Mac window can be any shape at all; the halves are always side by side, and at every shape each half must hold:
    ///  - the court with its alleys across at least 90 % of the half's width at the near baseline;
    ///  - at most 15 % of the half above the far player's head (sky and backdrop);
    ///  - the far player at least 7 % of the half's height;
    ///  - every MustFit point inside the 4 % margin, from both ends, and nobody outside the half while the camera drifts.
    /// A display narrower than 4:3 (a Mac window near square) keeps 4:3's halves between navy bars (TennisSplitCamera.MinHalf).
    public class SplitScreenShapeTests {
        /// The real screens (display width over height) and the shape each gives a half.
        public static readonly (string name, float display)[] Screens = {
            ("TV 16:9", 16f / 9), ("TV 4:3", 4f / 3), ("TV / monitor 21:9", 21f / 9), ("MacBook 16:10 (AirPlay)", 16f / 10),
            ("iPhone landscape 19.5:9", 19.5f / 9), ("Android landscape 20:9", 20f / 9), ("iPhone SE landscape 16:9", 16f / 9),
            ("iPad 11\"/13\" (1.43)", 1.43f), ("iPad 4:3", 4f / 3), ("iPad mini (1.52)", 1.52f),
        };
        /// A Mac window can be any shape: every display shape from nearly square to very wide.
        static IEnumerable<float> Windows() { for (float d = TennisSplitCamera.MinDisplay; d <= TennisSplitCamera.MaxDisplay + 1e-4f; d += .05f) yield return d; }

        const float DoublesHalfWidth = 5.485f;
        static float FromTop(TennisSplitCamera.Placement c, float aspect, Vector3 p) { TennisSplitCamera.Project(c, aspect, p, out _, out float y, out _); return (1 - y) / 2; }

        struct Measure { public float alleys, sky, far; public string worstFit; public float fitSlack; }
        static Measure Measured(float half) {
            var m = new Measure { fitSlack = 9 };
            var c = TennisSplitCamera.For(0, half);
            TennisSplitCamera.Project(c, half, new Vector3(-DoublesHalfWidth, 0, -TennisRules.CourtHalfLength), out float xl, out _, out _);
            TennisSplitCamera.Project(c, half, new Vector3(DoublesHalfWidth, 0, -TennisRules.CourtHalfLength), out float xr, out _, out _);
            m.alleys = (Mathf.Min(1, xr) - Mathf.Max(-1, xl)) / 2;
            m.sky = FromTop(c, half, new Vector3(0, 1.8f, TennisRules.CourtHalfLength));
            m.far = FromTop(c, half, new Vector3(0, 0, TennisRules.CourtHalfLength)) - FromTop(c, half, new Vector3(0, 1.8f, TennisRules.CourtHalfLength));
            // every MustFit point from both ends (the set is wide enough at the far end for the drift either way)...
            foreach (int seat in new[] { 0, 1 }) {
                var cam = TennisSplitCamera.For(seat, half);
                foreach (var near in TennisSplitCamera.MustFit) Fit(ref m, cam, half, seat == 0 ? near : new Vector3(-near.x, near.y, -near.z), $"seat {seat} ({near.x:0.0},{near.y:0.0},{near.z:0.0})");
            }
            // ...and nobody cut while the camera drifts with its own player out wide: their head and feet, the far court's corners
            // and the far players' heads at their widest
            foreach (float playerX in new[] { -5.5f, -3f, 0f, 3f, 5.5f }) {
                float drift = TennisSplitCamera.DriftFor(playerX);
                var cam = TennisSplitCamera.For(0, half, drift);
                foreach (var p in new[] { new Vector3(playerX, TennisSplitCamera.HeadHeight, -12.4f), new Vector3(playerX, 0, -12.4f),
                                          new Vector3(-DoublesHalfWidth, 0, TennisRules.CourtHalfLength), new Vector3(DoublesHalfWidth, 0, TennisRules.CourtHalfLength),
                                          new Vector3(-TennisSplitCamera.PlayerReach, TennisSplitCamera.HeadHeight, TennisSplitCamera.HalfLength), new Vector3(TennisSplitCamera.PlayerReach, TennisSplitCamera.HeadHeight, TennisSplitCamera.HalfLength) })
                    Fit(ref m, cam, half, p, $"player at x {playerX:+0.0;-0.0;0}, drift {drift:+0.0;-0.0;0}: ({p.x:0.0},{p.y:0.0},{p.z:0.0})", 0);   // (gate S-G3: inside the half)
            }
            return m;
        }

        static void Fit(ref Measure m, TennisSplitCamera.Placement cam, float half, Vector3 p, string what, float margin = TennisSplitCamera.Margin) {
            float slack = TennisSplitCamera.Project(cam, half, p, out float x, out float y, out _) ? 1 - margin - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) : -9;
            if (slack < m.fitSlack) { m.fitSlack = slack; m.worstFit = what; }
        }

        static void Gate(string name, float display, List<string> fails) {
            float half = TennisSplitCamera.HalfAspect(display);
            var m = Measured(half);
            string line = $"{name,-26} display {display:F2}  half {half:F3}  alleys {m.alleys:P0}  sky {m.sky:P1}  far player {m.far:P1}  fit slack {m.fitSlack:+0.000;-0.000}";
            TestContext.Out.WriteLine(line);
            if (m.alleys < .90f) fails.Add($"{name}: alleys span {m.alleys:P0} of the near baseline");
            if (m.sky > .15f) fails.Add($"{name}: {m.sky:P1} of the half above the far player");
            if (m.far < .07f) fails.Add($"{name}: far player {m.far:P1} of the height");
            if (m.fitSlack < -1e-4f) fails.Add($"{name}: {m.worstFit} outside the margin by {-m.fitSlack:F3}");
        }

        [Test] public void EveryRealScreenPassesTheFramingGate() {
            var fails = new List<string>();
            foreach (var (name, display) in Screens) Gate(name, display, fails);
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test] public void EveryMacWindowShapePassesTheFramingGate() {
            var fails = new List<string>();
            foreach (float d in Windows()) Gate($"window {d:F2}", d, fails);
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test] public void ADisplayNarrowerThan4By3KeepsTheHalvesAt4By3BetweenNavyBars() {
            foreach (float d in new[] { 4f / 3, 1.5f, 16f / 9, 2.17f }) Assert.AreEqual(0, TennisSplitCamera.BarFraction(d), 1e-5, $"bars at display {d:F2}");
            foreach (float d in new[] { 1f, 1.1f, 1.2f, 1.3f }) {
                var r = TennisSplitCamera.HalfRect(0, d);
                Assert.AreEqual(TennisSplitCamera.MinHalf, TennisSplitCamera.HalfAspect(d), 1e-5);
                Assert.AreEqual(TennisSplitCamera.MinHalf, d * r.width / r.height, 1e-4, $"display {d:F2}: the half drawn is not 4:3's shape");
                Assert.AreEqual(TennisSplitCamera.BarFraction(d), r.y, 1e-5); Assert.AreEqual(1, r.yMax + TennisSplitCamera.BarFraction(d), 1e-5, "the halves are not centred between the bars");
            }
        }

        [Test] public void TheHalvesAreAlwaysSideBySideAndMeetAtTheMiddle() {
            foreach (float d in Windows().Concat(Screens.Select(s => s.display)).Concat(new[] { 1f, 3f })   /* (landscape only: phones and iPads show the split sideways) */) {
                var left = TennisSplitCamera.HalfRect(0, d); var right = TennisSplitCamera.HalfRect(1, d);
                string at = $"display {d:F2}";
                // side by side, never top and bottom: each half is the screen's full height
                Assert.AreEqual(left.y, right.y, 1e-5, at); Assert.AreEqual(left.height, right.height, 1e-5, at);
                Assert.Greater(left.height, .5f, at);
                Assert.Less(left.x, right.x, at);
                Assert.AreEqual(left.width, right.width, 1e-5, at);
                // the halves meet at the middle, and between them cover the picture's width (no gap, no overlap)
                Assert.AreEqual(.5f, left.xMax, 1e-5, at); Assert.AreEqual(.5f, right.xMin, 1e-5, at);
                // what the camera is told the half's shape is matches the rectangle it draws into, and from 4:3 up the halves are the
                // screen's whole height
                Assert.AreEqual(d * left.width / left.height, TennisSplitCamera.HalfAspect(d), 1e-4, at);
                if (d >= 4f / 3 - 1e-4f) Assert.AreEqual(1, left.height, 1e-5, at);
            }
        }
    }
}
