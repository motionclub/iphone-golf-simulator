using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// 11-28 (Adnan: rallies "super repetitive, only way to score points is if the other person just mistimes extremely bad"):
    /// pressure, risk and sitters (TennisRules). Rally model before/after: work/tennis-rally-skill-1128/README.md.
    public sealed class TennisRallySkillTests
    {
        [Test]
        public void AFastBallOrOneDashedForLeavesLessRoomAndASitterMore()
        {
            float normal = TennisRules.Pressure(TennisFlight.MiddlePace, false, false, false);
            float fast = TennisRules.Pressure(TennisFlight.FastPace * 1.2f, false, false, false);
            float dashed = TennisRules.Pressure(TennisFlight.FastPace * 1.2f, true, false, false);
            Assert.AreEqual(1f, normal, 1e-4f);
            Assert.Greater(fast, normal); Assert.Greater(dashed, fast);
            Assert.Less(TennisRules.Pressure(TennisFlight.FastPace, true, true, false), 1f, "a sitter is easier to time");
            Assert.AreEqual(1f, TennisRules.Pressure(40, true, false, true), 1e-4f, "a serve return keeps the serve's own rules");
        }

        [Test]
        public void ASitterIsSlowOrShortWithoutPaceNotACleanAngle()
        {
            Assert.IsTrue(TennisRules.AttackBall(TennisRules.MistimedLobPace, 9), "a mistimed lob sits up");
            Assert.IsTrue(TennisRules.AttackBall(TennisFlight.SlowPace + 1, TennisRules.ServiceLine + .5f), "a soft short ball sits up");
            Assert.IsFalse(TennisRules.AttackBall(TennisFlight.FastPace, TennisFlight.SideLanding), "a fast angle is the attack, not a sitter");
            Assert.IsFalse(TennisRules.AttackBall(TennisFlight.MiddlePace, 10), "a deep rally ball");
        }

        [Test]
        public void AHardSwingNeedsTheTimingToStayInASoftOneNeverGoesOut()
        {
            foreach (float aim in new[] { -.9f, 0f, .9f })
            {
                var clean = TennisRules.SwingPlacement(aim, .9f, 0, 0, 1f);
                var poor = TennisRules.SwingPlacement(aim, .5f, 0, 0, 1f);
                var soft = TennisRules.SwingPlacement(aim, .3f, 0, 0, .3f);
                Assert.IsTrue(In(clean), $"a clean hard hit stays in ({aim}): {clean}");
                Assert.IsFalse(In(poor), $"a poorly timed hard hit goes out ({aim}): {poor}");
                Assert.IsTrue(In(soft), $"a soft swing is safe ({aim}): {soft}");
            }
            var hardDeep = TennisRules.SwingPlacement(0, .9f, 0, 0, 1f).z;
            Assert.Greater(hardDeep, TennisRules.SwingPlacement(0, .9f, 0, 0, .6f).z, "a hard swing goes deeper");
            Assert.Greater(TennisRules.TimingPace(.9f, 1f, 1), TennisRules.TimingPace(.9f, .3f, 1) * 1.1f, "and faster");
        }

        static bool In(Vector3 p) => Mathf.Abs(p.x) <= TennisRules.CourtHalfWidth && p.z <= TennisRules.CourtHalfLength;
    }
}
