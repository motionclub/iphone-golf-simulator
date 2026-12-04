using System;
using GolfArcade.Course;
using GolfArcade.Shot;
using GolfArcade.Swing;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// A full swing is the whole club and the club's listed yards are what a PERFECT strike carries (Adnan 12-01: "it should be
    /// approximately accurate"); a worse strike comes up a little short, a harder swing adds nothing, and each swing
    /// scatters a little, less the purer it is (Strikes.Pure).
    public class StrikeDistanceTests
    {
        static readonly Hole Flat = new()
        {
            Number = 99, Par = 4, Centerline = new[] { new CoursePoint(0, 0), new CoursePoint(0, 500) },
            FairwayWidth = 80, GreenRadius = 15, RoughWidth = 80,
        };

        static SwingImpact Swing(double commit, double tempoSeconds = 1.0, double curve = 0) =>
            new() { Power = 1, Commit = commit, TempoSeconds = tempoSeconds, DownswingSeconds = 0.25, CurveDegrees = curve };

        static CourseShot Drive(SwingImpact impact, GolfClub club = GolfClub.Driver) => new(club, impact, 0, new CoursePoint(0, 0), Flat, 1, Wind.Calm);

        [Test]
        public void APerfectStrikeCarriesTheClubsNumber()
        {
            foreach (var club in new[] { GolfClub.Driver, GolfClub.Iron5, GolfClub.Iron, GolfClub.PitchingWedge })
            {
                double listed = club.ReferenceDistanceYards();
                var planned = Drive(new SwingImpact { Power = 1 }, club);
                Assert.AreEqual(listed, planned.Carry, 3, $"{club}: a planned full swing is the club's number");
                var perfect = Swing(1.2);
                Assert.AreEqual(StrikeGrade.Perfect, Strikes.Judge(perfect).Grade);
                for (double luck = 0; luck <= 1; luck += 0.5)
                {
                    var pure = Drive(Strikes.Pure(perfect, Strikes.Judge(perfect), luck, 0.5), club);
                    Assert.AreEqual(listed, pure.Carry, Math.Max(2, listed * 0.012), $"{club}: a perfect strike carries {pure.Carry:F0}, listed {listed:F0}");
                }
                var lashed = Swing(2.2);
                var fastest = Drive(Strikes.Pure(lashed, Strikes.Judge(lashed), 0.5, 0.5), club);
                Assert.LessOrEqual(fastest.Carry, listed + 2, $"{club}: swinging harder is not more club ({fastest.Carry:F0})");
                var sliced = Swing(1.0, 1.0, 12);
                Assert.AreNotEqual(StrikeGrade.Perfect, Strikes.Judge(sliced).Grade);
                var off = Drive(Strikes.Pure(sliced, Strikes.Judge(sliced), 1, 0.5), club);
                Assert.LessOrEqual(off.Carry, listed + 1, $"{club}: a worse strike never flies past the number");
                Assert.Greater(Drive(Strikes.Pure(sliced, Strikes.Judge(sliced), 0, 0.5), club).Carry, listed * 0.93, $"{club}: but it is still near it");
            }
        }

        [Test]
        public void NoTwoSwingsGoTheSameWay()
        {
            var swing = Swing(1.0, 1.0, 3);   // a draw: GREAT
            var report = Strikes.Judge(swing);
            Assert.AreEqual(StrikeGrade.Great, report.Grade);
            var shortest = Drive(Strikes.Pure(swing, report, 0, 0));
            var longest = Drive(Strikes.Pure(swing, report, 1, 1));
            Assert.Greater(longest.Total - shortest.Total, 4, $"the same swing lands between {shortest.Total:F0} and {longest.Total:F0} yd");
            Assert.Less(longest.Total - shortest.Total, 30, "but never wildly");
            var bonus = Strikes.Pure(swing, report, 1, 1).SpeedBonus;
            Assert.AreEqual(Strikes.GreatBonus + Strikes.SpeedScatter(StrikeGrade.Great), bonus, 1e-9);
        }
    }
}
