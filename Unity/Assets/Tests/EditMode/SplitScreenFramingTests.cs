using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    /// The split screen shows the whole court to each player in half of the TV. A half is nearly square, so the camera has to be placed
    /// to keep the court's width and both players in view; these tests check that for every shape of half a display can give, with no
    /// Unity (they use only the pure framing math).
    public class SplitScreenFramingTests {
        // 12-05 (step 4): every shape a half can have: from 4:3's (TennisSplitCamera.MinHalf; a narrower display gets bars and keeps
        // that shape) to a 2.8:1 display's. Was 0.60-1.20.
        static float[] Shapes() { var list = new System.Collections.Generic.List<float>(); for (float a = TennisSplitCamera.MinHalf; a <= TennisSplitCamera.MaxDisplay * .5f + 1e-4f; a += .02f) list.Add(a); return list.ToArray(); }

        [Test] public void EveryShapeOfHalfKeepsTheWholeCourtAndBothPlayersInViewForBothPlayers() {
            foreach (float aspect in Shapes())
                for (int seat = 0; seat < 2; seat++) {
                    var camera = TennisSplitCamera.For(seat, aspect);
                    foreach (var near in TennisSplitCamera.MustFit) {
                        // Seat 1's picture must hold the same set as seen from its own end: the set is turned with the camera.
                        var point = seat == 0 ? near : new Vector3(-near.x, near.y, -near.z);
                        Assert.IsTrue(TennisSplitCamera.Project(camera, aspect, point, out float x, out float y, out float depth), $"seat {seat}, shape {aspect:F2}: {point.x},{point.y},{point.z} is behind the camera");
                        Assert.LessOrEqual(Math.Abs(x), 1 - TennisSplitCamera.Margin + 1e-4f, $"seat {seat}, shape {aspect:F2}: x {x:F3} for {point.x},{point.y},{point.z}");
                        Assert.LessOrEqual(Math.Abs(y), 1 - TennisSplitCamera.Margin + 1e-4f, $"seat {seat}, shape {aspect:F2}: y {y:F3} for {point.x},{point.y},{point.z}");
                    }
                }
        }

        [Test] public void TheFarPlayersCameraIsTheNearOnesTurnedHalfWayRound() {
            foreach (float aspect in Shapes()) {
                var a = TennisSplitCamera.For(0, aspect); var b = TennisSplitCamera.For(1, aspect);
                Assert.AreEqual(-a.position.z, b.position.z, 1e-4); Assert.AreEqual(-a.position.x, b.position.x, 1e-4); Assert.AreEqual(a.position.y, b.position.y, 1e-4);
                Assert.AreEqual(a.fov, b.fov, 1e-4);
                // A point seen from one end, turned half way round, lands at the same place in the other camera's picture.
                foreach (var p in TennisSplitCamera.MustFit) {
                    TennisSplitCamera.Project(a, aspect, p, out float x0, out float y0, out _);
                    TennisSplitCamera.Project(b, aspect, new Vector3(-p.x, p.y, -p.z), out float x1, out float y1, out _);
                    Assert.AreEqual(x0, x1, 1e-3); Assert.AreEqual(y0, y1, 1e-3);
                }
            }
        }

        [Test] public void TheCourtIsBigEnoughToPlayOnAndTheCameraIsNeverLowOrSilly() {
            foreach (float aspect in Shapes().Where(a => a >= .75f && a <= 1.0f)) {
                var c = TennisSplitCamera.For(0, aspect);
                Assert.GreaterOrEqual(c.position.y, TennisSplitCamera.MinHeight - 1e-4f); Assert.LessOrEqual(c.position.y, TennisSplitCamera.MaxHeight + 1e-4f);
                // The near baseline of the singles court should span more than half of the picture's width...
                TennisSplitCamera.Project(c, aspect, new Vector3(TennisRules.CourtHalfWidth, 0, -TennisRules.CourtHalfLength), out float nearX, out float nearY, out _);
                Assert.GreaterOrEqual(nearX, .5f, $"shape {aspect:F2}: the court's near edge is only {nearX:F2} of half the width");
                // ...and the court should use at least a third of the picture's height.
                TennisSplitCamera.Project(c, aspect, new Vector3(TennisRules.CourtHalfWidth, 0, TennisRules.CourtHalfLength), out _, out float farY, out _);
                Assert.GreaterOrEqual(farY - nearY, .6f, $"shape {aspect:F2}: the court is only {(farY - nearY) / 2:P0} of the height");
            }
        }

        // 12-05 (PLAN_SplitScreen_Tennis_1205.md, gate S-G1): the halves look like the motion tennis games' (Switch Sports, Mario
        // Tennis Fever / Aces): the net about a third down, the near singles court across the picture, your own player big, little
        // sky, the camera never steeper than 45°.
        static float FromTop(TennisSplitCamera.Placement c, float aspect, Vector3 p) { TennisSplitCamera.Project(c, aspect, p, out _, out float y, out _); return (1 - y) / 2; }
        static float FromBottom(TennisSplitCamera.Placement c, float aspect, Vector3 p) { TennisSplitCamera.Project(c, aspect, p, out _, out float y, out _); return (1 + y) / 2; }
        static float Tall(TennisSplitCamera.Placement c, float aspect, float z) => FromTop(c, aspect, new Vector3(0, 0, z)) - FromTop(c, aspect, new Vector3(0, 1.8f, z));

        [Test] public void EveryHalfLooksLikeTheMotionTennisGamesSplit() {
            foreach (float aspect in Shapes()) {
                var c = TennisSplitCamera.For(0, aspect);
                string at = $"shape {aspect:F2}";
                bool tall = aspect < .8f;   // (an iPad's halves: the court's width forces the camera up)
                Assert.LessOrEqual(TennisSplitCamera.Pitch(c), TennisSplitCamera.MaxPitch + 1e-3f, $"{at}: pitch {TennisSplitCamera.Pitch(c):F0}°");
                float net = FromTop(c, aspect, new Vector3(0, .914f, 0));
                Assert.That(net, Is.InRange(.27f, .40f), $"{at}: the net is {net:P0} from the top");
                TennisSplitCamera.Project(c, aspect, new Vector3(TennisRules.CourtHalfWidth, 0, -TennisRules.CourtHalfLength), out float singles, out _, out _);
                Assert.GreaterOrEqual(singles, .88f, $"{at}: the near singles baseline spans only {singles:P0} of the width");
                float sky = FromTop(c, aspect, new Vector3(0, 1.8f, TennisRules.CourtHalfLength));
                Assert.LessOrEqual(sky, .12f, $"{at}: {sky:P0} of the half is above the far player's head");
                float near = Tall(c, aspect, -12f), far = Tall(c, aspect, TennisRules.CourtHalfLength);
                Assert.GreaterOrEqual(near, tall ? .065f : .115f, $"{at}: your own player is {near:P1} of the height");
                Assert.GreaterOrEqual(far, .055f, $"{at}: the far player is {far:P1} of the height");
                float feet = FromBottom(c, aspect, new Vector3(0, 0, -TennisRules.CourtHalfLength - .3f));
                Assert.LessOrEqual(feet, .14f, $"{at}: the near player's feet are {feet:P0} up from the bottom");
            }
        }

        [Test] public void TheDriftKeepsAPlayerOutWideInViewAndTheFarEndInThePicture() {
            foreach (float aspect in Shapes())
                foreach (float playerX in new[] { -5.5f, -3f, 0f, 3f, 5.5f }) {
                    float drift = TennisSplitCamera.DriftFor(playerX);
                    Assert.LessOrEqual(Math.Abs(drift), TennisSplitCamera.Drift + 1e-4f);
                    var c = TennisSplitCamera.For(0, aspect, drift);
                    string at = $"shape {aspect:F2}, player at x {playerX}";
                    // the near player's head and feet at their baseline, the far court's corners and the far players' heads out wide
                    foreach (var p in new[] { new Vector3(playerX, TennisSplitCamera.HeadHeight, -12.4f), new Vector3(playerX, 0, -12.4f),
                                              new Vector3(-TennisSplitCamera.HalfWidth, 0, TennisSplitCamera.HalfLength), new Vector3(TennisSplitCamera.HalfWidth, 0, TennisSplitCamera.HalfLength),
                                              new Vector3(-TennisSplitCamera.PlayerReach, TennisSplitCamera.HeadHeight, TennisSplitCamera.HalfLength), new Vector3(TennisSplitCamera.PlayerReach, TennisSplitCamera.HeadHeight, TennisSplitCamera.HalfLength) }) {
                        Assert.IsTrue(TennisSplitCamera.Project(c, aspect, p, out float x, out float y, out _), at);
                        Assert.LessOrEqual(Math.Abs(x), 1f, $"{at}: x {x:F2} for {p}"); Assert.LessOrEqual(Math.Abs(y), 1f, $"{at}: y {y:F2} for {p}");
                    }
                    // the far half drifts in its own frame: the far camera is still the near one turned round
                    var f = TennisSplitCamera.For(1, aspect, drift);
                    Assert.AreEqual(-c.position.x, f.position.x, 1e-4); Assert.AreEqual(-c.position.z, f.position.z, 1e-4);
                }
        }

        [Test] public void TheNumbersForTheShapesATVActuallyGives() {
            // 16:9 TV, a half is 960x1080 (0.89); 16:10 (a MacBook over AirPlay) 720x900 (0.8); a window nearly square (1.0).
            // 12-05 phone casting: a phone in landscape (19.5:9) gives 1.08 halves, an iPad 0.72 (11"/13") or 0.67 (4:3)
            foreach (var (name, aspect) in new[] { ("16:9 half", 960f / 1080), ("16:10 half", 720f / 900), ("square", 1f), ("phone 19.5:9 half", 1.083f), ("iPad half", .715f), ("iPad 4:3 half", .667f) }) {
                var c = TennisSplitCamera.Near(aspect);
                TestContext.Progress.WriteLine($"{name} ({aspect:F3}): height {c.position.y:F1} m, {(-c.position.z - TennisSplitCamera.HalfLength):F1} m behind the baseline, looking at z {c.look.z:F0}, fov {c.fov:F0}, pitch {TennisSplitCamera.Pitch(c):F0}°, court area {c.courtArea:F2}, net {FromTop(c, aspect, new Vector3(0, .914f, 0)):P0} from the top, sky {FromTop(c, aspect, new Vector3(0, 1.8f, TennisRules.CourtHalfLength)):P0}");
                Assert.IsTrue(TennisSplitCamera.Fits(c, aspect));
            }
        }
    }
}
