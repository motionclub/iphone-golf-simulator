using System.Collections.Generic;
using System.Linq;
using GolfArcade.Bowling;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// 11-27: local bowling drew every bowler as the same hero; players with no look (or a copy of an earlier player's) get a random one.
    public sealed class BowlingLookTests
    {
        [Test]
        public void PassThePhoneFriendsAreAllDifferent()
        {
            var looks = BowlingGame.BowlerLooks(4, new List<bool> { false }, new List<(string, string, string, string)> { ("F3C9A6", "", "", "") }, 7);
            Assert.AreEqual(4, looks.Count);
            Assert.AreEqual(("F3C9A6", "", "", ""), looks[0].look, "the phone's own player keeps their locker look");
            Assert.IsFalse(looks[0].female);
            Assert.AreEqual(4, looks.Select(l => $"{l.female}{l.look}").Distinct().Count(), "every bowler looks different");
            Assert.IsTrue(looks.Skip(1).All(l => !string.IsNullOrEmpty(l.look.shirt) && !string.IsNullOrEmpty(l.look.skin)));
        }

        [Test]
        public void DefaultLoadoutsOnSeveralPhonesAreSplitUpTheSameOnEveryPhone()
        {
            var female = new List<bool> { false, false, true };
            var same = ("", "", "", "");
            var given = new List<(string, string, string, string)> { same, same, same };
            var a = BowlingGame.BowlerLooks(3, female, given, 12345);
            var b = BowlingGame.BowlerLooks(3, female, given, 12345);
            CollectionAssert.AreEqual(a, b, "the same match seed draws the same bowlers on every phone");
            Assert.AreEqual(same, a[0].look, "the first keeps their own (default) look");
            Assert.AreNotEqual(same, a[1].look);
            Assert.AreEqual(female, a.Select(l => l.female).ToList(), "a player's own male/female choice is kept");
        }

        [Test]
        public void ChosenDistinctLooksAreKept()
        {
            var given = new List<(string, string, string, string)> { ("F3C9A6", "E8483F", "24365E", ""), ("603924", "2F5FE0", "2A2A30", "F4F7FB") };
            var looks = BowlingGame.BowlerLooks(2, new List<bool> { false, true }, given, 1);
            Assert.AreEqual(given[0], looks[0].look); Assert.AreEqual(given[1], looks[1].look);
        }
    }
}
