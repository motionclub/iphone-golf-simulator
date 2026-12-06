using NUnit.Framework;
using UnityEngine;
using GolfArcade.Tennis;
using UnityEngine.TestTools;

namespace GolfArcade.Tests {
    /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 2, gate S-G4): on a shared TV there is one score bug for both halves, banners
    /// show once across both, and each half's own HUD keeps only its player's items at its outer edge.
    public class SplitHudTests {
        GameObject[] made;
        [TearDown] public void Clean() { if (made != null) foreach (var g in made) if (g) Object.DestroyImmediate(g); }

        static TennisHud Half(string name) {
            var canvas = new GameObject(name).AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var hud = canvas.gameObject.AddComponent<TennisHud>(); hud.Build(canvas); return hud;
        }

        [Test] public void OneScoreBugBothSidesAndEachHalfKeepsOnlyItsOwnItems() {
            // (TennisHud.Build's clear style removes a gradient with Destroy, which edit mode logs as an error; play mode is fine)
            LogAssert.ignoreFailingMessages = true;
            var shared = TennisSplitHud.Create(0, "Ada", "Kai");
            var left = Half("left"); var right = Half("right");
            made = new[] { shared.gameObject, left.gameObject, right.gameObject };
            left.Shared = right.Shared = shared;
            var meterHome = left.ServeMeterAnchor;
            left.SplitSide(0); right.SplitSide(1);
            Assert.IsFalse(left.ScoreboardShown, "the left half still draws its own scoreboard");
            Assert.IsFalse(right.ScoreboardShown, "the right half still draws its own scoreboard");
            Assert.AreEqual(1 - meterHome.x, left.ServeMeterAnchor.x, 1e-4, "the left half's serve meter is not at its outer (left) edge");
            Assert.AreEqual(meterHome.x, right.ServeMeterAnchor.x, 1e-4, "the right half's serve meter moved off its outer (right) edge");

            // the score from the left player's side: theirs on the left, the other player's on the right
            var m = TennisMatch.New(true);
            m.AwardPoint(true); m.AwardPoint(true); m.AwardPoint(false);
            shared.Visible = true; shared.Refresh(m, false);
            Assert.AreEqual("30", shared.LeftPoints); Assert.AreEqual("15", shared.RightPoints);
            Assert.AreEqual(1, Object.FindObjectsByType<TennisSplitHud>(FindObjectsSortMode.None).Length);

            // both halves are told of the rival leaving: one banner, across both halves
            left.ShowNotice("Kai disconnected", "CPU playing until they're back");
            right.ShowNotice("Kai disconnected", "CPU playing until they're back");
            Assert.AreEqual("KAI DISCONNECTED", shared.BannerText);

            // a whole screen again (the intro): each HUD has its scoreboard back where it was
            left.SplitSide(-1); right.SplitSide(-1);
            Assert.IsTrue(left.ScoreboardShown); Assert.IsTrue(right.ScoreboardShown);
            Assert.AreEqual(meterHome, left.ServeMeterAnchor);
        }
    }
}
