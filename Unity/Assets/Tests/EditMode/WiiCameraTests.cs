using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    /// 12-05: tennis's camera is Wii Sports' (TennisWiiCamera), on every screen and every split half. Measured from 1080p Wii Sports
    /// footage by fitting a camera to the court lines: split half (0.89 wide) 6.06-6.58 m up, 9.1-10.4 m behind the player, 19.9-20.7°
    /// down, lens 31-31.8°; whole 16:9 screen 6.4 m, 9.9 m, 19.8°, 29.2°.
    public class WiiCameraTests {
        static float Down(TennisSplitCamera.Placement c, float aspect, Vector3 p) { TennisSplitCamera.Project(c, aspect, p, out _, out float y, out _); return (1 - y) / 2; }
        static float Across(TennisSplitCamera.Placement c, float aspect, Vector3 p) { TennisSplitCamera.Project(c, aspect, p, out float x, out _, out _); return x; }
        // The measured-Wii tests below check the rig itself: following, not backed up. The shipped camera has its own test.
        [SetUp] public void Rig() { TennisWiiCamera.Centered = false; TennisWiiCamera.ExtraBack = 0; }
        [TearDown] public void Shipped() { TennisWiiCamera.Centered = TennisWiiCamera.ShippedCentered; TennisWiiCamera.ExtraBack = TennisWiiCamera.ShippedExtraBack; }

        [Test] public void TheShippedCameraIsCentredBackedUpAndHoldsEveryoneOnEveryPicture() {
            Shipped();
            var fails = new List<string>();
            foreach (var (name, aspect) in Pictures()) {
                var c = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), aspect);
                // still while the player is in the middle: moving forward and back or a metre sideways changes nothing
                var moved = TennisWiiCamera.Behind(new Vector2(1, -6), aspect);
                if (moved.position != c.position || moved.look != c.look) fails.Add($"{name}: the camera moved with a player in the middle");
                var rig = Rigged(aspect);
                if (Mathf.Abs((rig.position.z - c.position.z) - 3.5f) > 1e-3f || Mathf.Abs(c.position.x) > 1e-4f) fails.Add($"{name}: not centred 3.5 m further back");
                foreach (float x in new[] { -5.5f, 5.5f })
                    foreach (var p in new[] { new Vector3(x, 0, -12.4f), new Vector3(x, 1.8f, -12.4f), new Vector3(x, 0, 12.4f), new Vector3(x, 1.8f, 12.4f) })
                        if (!TennisSplitCamera.Project(p.z < 0 ? TennisWiiCamera.Behind(new Vector2(x, -12.4f), aspect) : c, aspect, p, out float px, out float py, out _) || Mathf.Abs(px) > 1 || Mathf.Abs(py) > 1)
                            fails.Add($"{name}: a player at {p} is outside the picture");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
        static TennisSplitCamera.Placement Rigged(float aspect) {
            bool c = TennisWiiCamera.Centered; float b = TennisWiiCamera.ExtraBack;
            TennisWiiCamera.Centered = false; TennisWiiCamera.ExtraBack = 0;
            var r = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), aspect);
            TennisWiiCamera.Centered = c; TennisWiiCamera.ExtraBack = b; return r;
        }
        static float Pitch(TennisSplitCamera.Placement c) => TennisSplitCamera.Pitch(c);

        /// Every picture shape tennis is drawn in: whole screens (TV, phone, iPad, Mac) and every split half (TennisSplitCamera.HalfAspect).
        static IEnumerable<(string, float)> Pictures() {
            foreach (var (name, display) in SplitScreenShapeTests.Screens) {
                yield return ($"{name} whole", display);
                yield return ($"{name} split half", TennisSplitCamera.HalfAspect(display));
            }
            for (float d = TennisSplitCamera.MinDisplay; d <= TennisSplitCamera.MaxDisplay + 1e-4f; d += .1f) yield return ($"window {d:F1} half", TennisSplitCamera.HalfAspect(d));
        }

        [Test] public void ItIsWiiSportsCameraOnWiisOwnShapes() {
            var half = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), 960f / 1080);
            TestContext.Out.WriteLine($"Wii half: {half.position.y:F2} m up, {TennisWiiCamera.PlayerZ - half.position.z:F2} m back, {Pitch(half):F1}°, lens {half.fov:F1}");
            Assert.That(half.position.y, Is.InRange(5.9f, 6.7f));
            Assert.That(TennisWiiCamera.PlayerZ - half.position.z, Is.InRange(8.9f, 10.5f));
            Assert.That(Pitch(half), Is.InRange(19f, 21.5f));
            Assert.That(half.fov, Is.InRange(30.5f, 32f));
            var whole = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), 16f / 9);
            TestContext.Out.WriteLine($"Wii 16:9: {whole.position.y:F2} m up, {TennisWiiCamera.PlayerZ - whole.position.z:F2} m back, {Pitch(whole):F1}°, lens {whole.fov:F1}");
            Assert.That(whole.position.y, Is.InRange(5.9f, 6.8f));
            Assert.That(TennisWiiCamera.PlayerZ - whole.position.z, Is.InRange(8.9f, 10.5f));
            Assert.That(Pitch(whole), Is.InRange(19f, 21.5f));
            Assert.That(whole.fov, Is.InRange(29f, 31f));
        }

        [Test] public void EveryPictureFramesTheCourtLikeWiiSports() {
            var fails = new List<string>();
            foreach (var (name, aspect) in Pictures()) {
                var c = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), aspect);
                float feet = Down(c, aspect, new Vector3(0, 0, TennisWiiCamera.PlayerZ)), net = Down(c, aspect, new Vector3(0, .914f, 0));
                float far = Down(c, aspect, new Vector3(0, 0, TennisRules.CourtHalfLength)), head = Down(c, aspect, new Vector3(0, 1.8f, TennisRules.CourtHalfLength));
                float left = Across(c, aspect, new Vector3(-5.485f, 0, TennisRules.CourtHalfLength)), right = Across(c, aspect, new Vector3(5.485f, 0, TennisRules.CourtHalfLength));
                TestContext.Out.WriteLine($"{name,-34} {aspect:F3}: {c.position.y:F2} m up, {TennisWiiCamera.PlayerZ - c.position.z:F2} back, {Pitch(c):F1}°, lens {c.fov:F1} | feet {feet:P0} net {net:P0} far baseline {far:P0} far player {far - head:P1} far alleys {left:+0.00;-0.00}..{right:+0.00;-0.00}");
                if (Mathf.Abs(feet - TennisWiiCamera.FeetDown) > .01f || Mathf.Abs(net - TennisWiiCamera.NetDown) > .01f || Mathf.Abs(far - TennisWiiCamera.FarBaselineDown) > .01f)
                    fails.Add($"{name}: feet {feet:P1}, net {net:P1}, far baseline {far:P1} (Wii: 92 / 30 / 20 %)");
                if (far - head < .07f) fails.Add($"{name}: far player only {far - head:P1} of the height");
                if (left < -.98f || right > .98f) fails.Add($"{name}: the far end's alleys are cut ({left:F2}..{right:F2})");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test] public void TheCameraRidesWithItsPlayerWhoNeverLeavesThePicture() {
            var fails = new List<string>();
            foreach (var (name, aspect) in Pictures())
                foreach (float x in new[] { -5.5f, -3f, 0f, 3f, 5.5f })
                    foreach (float z in new[] { -15f, -12.4f, -9f, -6f, -3f }) {
                        var c = TennisWiiCamera.Behind(new Vector2(x, z), aspect);
                        foreach (var p in new[] { new Vector3(x, 0, z), new Vector3(x, 1.8f, z), new Vector3(x - .8f, 1f, z), new Vector3(x + .8f, 1f, z) })
                            if (!TennisSplitCamera.Project(c, aspect, p, out float px, out float py, out _) || Mathf.Abs(px) > .97f || Mathf.Abs(py) > .97f)
                                fails.Add($"{name}: player at ({x}, {z}) has {p} outside the picture");
                        // the shot moves with the player: same height, tilt and distance behind them, sideways FollowX of their move
                        var centred = TennisWiiCamera.Behind(new Vector2(0, TennisWiiCamera.PlayerZ), aspect);
                        if (Mathf.Abs(c.position.y - centred.position.y) > 1e-4f || Mathf.Abs((c.position.z - z) - (centred.position.z - TennisWiiCamera.PlayerZ)) > 1e-4f
                            || Mathf.Abs(c.position.x - TennisWiiCamera.FollowX * x) > 1e-4f || Mathf.Abs(c.fov - centred.fov) > 1e-4f)
                            fails.Add($"{name}: the camera for a player at ({x}, {z}) is not the same shot moved with them");
                    }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test] public void WhileYouAreInsideTheSinglesCourtTheFarSinglesCourtIsInView() {
            var fails = new List<string>();
            foreach (var (name, aspect) in Pictures())
                foreach (float x in new[] { -4.115f, -2f, 0, 2f, 4.115f }) {
                    var c = TennisWiiCamera.Behind(new Vector2(x, TennisWiiCamera.PlayerZ), aspect);
                    foreach (float side in new[] { -4.115f, 4.115f }) {
                        float ax = Across(c, aspect, new Vector3(side, 0, TennisRules.CourtHalfLength));
                        if (Mathf.Abs(ax) > 1) fails.Add($"{name}: player at x {x}: far singles corner {side} at {ax:F2}");
                    }
                }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test] public void TheOtherEndSeesTheSameShotFromItsSideAndTheFollowEases() {
            var a = TennisWiiCamera.For(0, new Vector2(1.5f, -11f), .89f);
            var b = TennisWiiCamera.For(1, new Vector2(1.5f, -11f), .89f);
            Assert.AreEqual(-a.position.x, b.position.x, 1e-4); Assert.AreEqual(a.position.y, b.position.y, 1e-4); Assert.AreEqual(-a.position.z, b.position.z, 1e-4);
            Assert.AreEqual(new Vector2(-2, -9), TennisWiiCamera.OwnFrame(new Vector3(2, 0, 9), true));
            // eased, not jumping: a 4 m sprint is followed over about a second
            var at = TennisWiiCamera.Ease(Vector2.zero, new Vector2(4, 0), 1 / 60f, false);
            Assert.That(at.x, Is.InRange(.1f, .4f));
            for (int i = 0; i < 60; i++) at = TennisWiiCamera.Ease(at, new Vector2(4, 0), 1 / 60f, false);
            Assert.That(at.x, Is.GreaterThan(3.7f));
            Assert.AreEqual(new Vector2(4, -3), TennisWiiCamera.Ease(Vector2.zero, new Vector2(4, -3), 1 / 60f, true));
        }
    }
}
