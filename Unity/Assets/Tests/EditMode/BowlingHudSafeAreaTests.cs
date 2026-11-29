using GolfArcade.Bowling;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// 11-26 (Adnan: "when phone only, bowling scorecard gets cut off needs to be visible"): the score sheet keeps clear of the notch /
    /// Dynamic Island and the rounded corners on the phone's own screen.
    public sealed class BowlingHudSafeAreaTests
    {
        [Test]
        public void UprightThePhonesTopInsetPushesTheSheetDown()
        {
            // iPhone 17 Pro Max upright (1320 x 2868 px, safe area from y 102 to 2691 px), handheld: the game is the top 75 % of the screen
            var camera = new Rect(0, 2868 * .25f, 1320, 2868 * .75f);
            var safe = new Rect(0, 102, 1320, 2691 - 102);
            var inset = BowlingHud.SafeInsets(camera, safe, 1320f / 1920f);
            Assert.AreEqual(0, inset.x, 1e-3, "no left inset upright");
            Assert.AreEqual(0, inset.y, 1e-3, "no right inset upright");
            Assert.AreEqual((2868 - 2691) / (1320f / 1920f), inset.z, 1e-2, "the status bar and island above the sheet");
            Assert.AreEqual(0, inset.w, 1e-3, "the deck below the game, not the screen's edge");
        }

        [Test]
        public void SidewaysTheIslandsSideIsKeptClear()
        {
            var camera = new Rect(0, 0, 2868, 1320);
            var safe = new Rect(186, 63, 2868 - 372, 1320 - 63);
            var inset = BowlingHud.SafeInsets(camera, safe, 1.25f);
            Assert.AreEqual(186 / 1.25f, inset.x, 1e-3);
            Assert.AreEqual(186 / 1.25f, inset.y, 1e-3);
            Assert.AreEqual(0, inset.z, 1e-3);
            Assert.AreEqual(63 / 1.25f, inset.w, 1e-3);
        }

        [Test]
        public void AScreenWithNoNotchChangesNothing()
        {
            var r = new Rect(0, 0, 1920, 1080);
            Assert.AreEqual(Vector4.zero, BowlingHud.SafeInsets(r, r, 1));
        }
    }
}
