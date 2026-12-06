using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 3, gate S-G5): a shared TV leaves the split for one camera (game, set, match) and
    /// comes back behind shutters, never with a cut you can see; an ace or winner cuts in on the scorer's half only; the seam is a
    /// thin dark line.
    public class SplitMomentTests {
        GameObject[] made;
        [TearDown] public void Clean() { if (made != null) foreach (var g in made) if (g) Object.DestroyImmediate(g); }

        [Test] public void TheLayoutChangesOnlyBehindClosedShuttersAndTheWipeTakesAQuarterSecond() {
            var s = new SplitLayoutSwitch();
            Assert.IsTrue(s.Step(true, 0), "the first frame takes the wanted layout");
            Assert.IsTrue(s.Step(false, 0), "the layout cut without shutters");   // (still the halves: the switch starts behind the shutters)
            Assert.AreEqual(0, s.Cover, 1e-4);
            float t = 0; bool sawClosed = false;
            while (t < .4f) {
                bool was = s.Split; s.Step(false, 1 / 60f); t += 1 / 60f;
                if (was != s.Split) Assert.Greater(s.Cover, .95f, $"the layout changed at {t:F2} s with the shutters only {s.Cover:P0} closed");
                if (s.Cover > .95f) sawClosed = true;
            }
            Assert.IsTrue(sawClosed); Assert.IsFalse(s.Split); Assert.IsFalse(s.Switching); Assert.AreEqual(0, s.Cover, 1e-4);
            // back to the halves: 0.25 s from the moment it is wanted to the shutters open again
            int frames = 0; s.Step(true, 1 / 60f);
            while (s.Switching && frames < 100) { s.Step(true, 1 / 60f); frames++; }
            Assert.IsTrue(s.Split);
            Assert.That(frames / 60f, Is.InRange(SplitLayoutSwitch.Length - .03f, SplitLayoutSwitch.Length + .03f));
            // a change of mind before the shutters meet: they open on the layout that was there
            s.Step(false, 1 / 60f); s.Step(false, 1 / 60f); s.Step(true, 1 / 60f);
            for (int i = 0; i < 30; i++) s.Step(true, 1 / 60f);
            Assert.IsTrue(s.Split); Assert.IsFalse(s.Switching);
            s.Reset(false); Assert.IsFalse(s.Split); Assert.AreEqual(0, s.Cover); Assert.IsFalse(s.Switching);
        }

        static void InFrame(TennisSplitCamera.Placement c, float aspect, Vector3 p, string at) {
            Assert.IsTrue(TennisSplitCamera.Project(c, aspect, p, out float x, out float y, out _), $"{at}: {p} is behind the camera");
            Assert.LessOrEqual(Mathf.Abs(x), .92f, $"{at}: x {x:F2} for {p}"); Assert.LessOrEqual(Mathf.Abs(y), .92f, $"{at}: y {y:F2} for {p}");
        }

        [Test] public void TheWinnersFillTheirShotFromEitherEndSinglesAndDoubles() {
            foreach (var (aspect, tight, name) in new[] { (16f / 9, false, "whole TV"), (.89f, true, "TV half cut-in"), (1.08f, true, "phone half cut-in"), (.72f, true, "iPad half cut-in") })
                foreach (bool near in new[] { true, false })
                    foreach (var team in new[] { new[] { new Vector3(1.5f, 0, -12.2f) }, new[] { new Vector3(-2.5f, 0, -11.5f), new Vector3(2.8f, 0, -4f) }, new[] { new Vector3(-4.2f, 0, -12f), new Vector3(4.4f, 0, -12f) } }) {
                        var ps = new Vector3[team.Length];
                        for (int i = 0; i < team.Length; i++) ps[i] = near ? team[i] : new Vector3(-team[i].x, 0, -team[i].z);
                        var c = TennisSplitShots.Winners(ps[0], ps.Length > 1 ? ps[1] : (Vector3?)null, near, aspect, tight);
                        string at = $"{name}, {(near ? "near" : "far")} end, {team.Length} player(s)";
                        foreach (var p in ps) { InFrame(c, aspect, p + Vector3.up * .05f, at + " feet"); InFrame(c, aspect, p + Vector3.up * 1.8f, at + " head"); }
                        // the camera is in front of them (between them and the net side), never behind them
                        Assert.Greater(near ? c.position.z - ps[0].z : ps[0].z - c.position.z, 2f, at);
                        // a singles winner is big: at least 35 % of the picture's height
                        if (ps.Length == 1) {
                            TennisSplitCamera.Project(c, aspect, ps[0], out _, out float y0, out _); TennisSplitCamera.Project(c, aspect, ps[0] + Vector3.up * 1.8f, out _, out float y1, out _);
                            Assert.GreaterOrEqual((y1 - y0) / 2, .35f, $"{at}: the winner is only {(y1 - y0) / 2:P0} of the height");
                        }
                    }
        }

        [Test] public void AnAceCutsInOnTheScorersHalfOnlyAndTheBannerOutlastsTheHalves() {
            LogAssert.ignoreFailingMessages = true;
            var shared = TennisSplitHud.Create(0, "Ada", "Kai");
            made = new[] { shared.gameObject };
            shared.Visible = true;
            shared.CutIn(1, "Ace!", "Kai");
            Assert.AreEqual(1, shared.CutInSide); Assert.AreEqual("ACE!", shared.CutInTitle);
            var halves = shared.GetComponentsInChildren<RectTransform>(true);
            int on = 0; foreach (var r in halves) if (r.name.EndsWith("cut-in") && r.gameObject.activeSelf) { on++; Assert.AreEqual("Right cut-in", r.name); }
            Assert.AreEqual(1, on, "the cut-in is on more than the scorer's half");
            shared.CutIn(-1, null, null);
            Assert.AreEqual(-1, shared.CutInSide);
            // a banner shown in the halves stays up when one camera takes the whole screen
            shared.Banner("Game", "Game Ada");
            shared.Visible = false;
            Assert.AreEqual("GAME", shared.BannerText);
            var banner = System.Array.Find(halves, r => r.name == "Banner");
            Assert.IsTrue(banner && banner.GetComponentInParent<CanvasGroup>() == null, "the banner is under the halves' group and fades with them");
        }

        [Test] public void TheSeamIsAThinDarkLineWithEachPlayersColourTab() {
            var line = new GameObject("Divider").AddComponent<Image>();
            made = new[] { line.gameObject };
            TennisSplitHud.StyleSeam(line);
            Assert.LessOrEqual(line.rectTransform.sizeDelta.x, 4f);
            Color.RGBToHSV(line.color, out _, out _, out float v);
            Assert.Less(v, .25f, "the seam is a bright line");
            Assert.AreEqual(2, line.transform.childCount, "a colour tab each side");
        }
    }
}
