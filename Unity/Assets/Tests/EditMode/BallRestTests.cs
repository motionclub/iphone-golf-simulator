using System;
using GolfArcade.Course;
using GolfArcade.EnvironmentArt;
using GolfArcade.Shot;
using GolfArcade.Swing;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// 12-04, Adnan's playtest. "There's a few maps that have slopes that move balls extremely extremely slow so it looks
    /// like the game froze but it still considers the ball moving": a ball on a slope that nearly balanced the grass crept
    /// a fifth of an inch a second until the shot's 30 s ran out (CourseShot.AtRest). And "One magma map is broken with a
    /// pass through mountain": the Magma Open's big landmarks keep out of the line of play (DreamWorldArt.Landmarks).
    public class BallRestTests
    {
        const double Dt = 1.0 / 240;
        static readonly Func<CoursePoint, double> Level = _ => 0;   // only where the ball is across the ground is read

        static Hole Green(ISurface surface) => new()
        {
            Number = 1, Par = 3, Centerline = new[] { new CoursePoint(0, -100), new CoursePoint(0, 0) },
            FairwayWidth = 40, GreenRadius = 30, Surface = surface,
        };

        static Hole HoleOn(Func<CoursePoint, double> ground)
        {
            var hole = new Hole
            {
                Number = 97, Par = 4,
                Centerline = new[] { new CoursePoint(0, 0), new CoursePoint(0, 420) },
                FairwayWidth = 80, GreenRadius = 10, RoughWidth = 60,
            };
            hole.Ground = ground;
            return hole;
        }

        static SwingImpact Impact(double power) => new() { Power = power, StartLineDegrees = 0, CurveDegrees = 0 };
        static double MeterFor(double yards) => Math.Pow(yards / GolfClub.Putter.ReferenceDistanceYards(), 1 / GolfClub.Putter.MeterExponent());

        /// The longest stretch, seconds, the drawn ball spends moving but slower than `pace` yards/s after it lands.
        static double LongestCrawl(CourseShot shot, double pace = 0.3)
        {
            double worst = 0, run = 0;
            var prev = shot.WorldAt(shot.LandingTime, Level);
            for (double t = shot.LandingTime + 1.0 / 60; t <= shot.Duration + 1e-9; t += 1.0 / 60)
            {
                var w = shot.WorldAt(t, Level);
                double speed = Math.Sqrt((w.x - prev.x) * (w.x - prev.x) + (w.d - prev.d) * (w.d - prev.d)) * 60;
                run = speed < pace ? run + 1.0 / 60 : 0;
                worst = Math.Max(worst, run);
                prev = w;
            }
            return worst;
        }

        [Test]
        public void TheGrassHoldsAStoppedBallUnlessTheSlopeIsClearlySteeper()
        {
            double green = CourseShot.RollingDeceleration(CourseLie.Green, PlayRules.Standard);
            Assert.IsTrue(CourseShot.AtRest(0.01, 0, green, Dt), "stopped on the level");
            Assert.IsTrue(CourseShot.AtRest(0.01, green * 0.95, green, Dt), "stopped on a slope that all but balances the grass (it used to creep)");
            Assert.IsTrue(CourseShot.AtRest(0.01, green + CourseShot.RestartPull - 0.01, green, Dt), "just under the pull that sets it off");
            Assert.IsFalse(CourseShot.AtRest(0.01, green + CourseShot.RestartPull + 0.01, green, Dt), "a steeper face sets it rolling again");
            Assert.IsFalse(CourseShot.AtRest(0.5, 0, green, Dt), "a moving ball is not at rest");
            double sand = CourseShot.RollingDeceleration(CourseLie.Bunker, PlayRules.Standard);
            Assert.IsTrue(CourseShot.AtRest(sand * Dt, sand * 0.95, sand, Dt), "sand stops in one step more than 0.02 yd/s: that is still stopped");
        }

        [Test]
        public void APuttThatDiesOnATiltedGreenStopsInsteadOfCreepingBack()
        {
            // Slab's green (hole 21): a tilt whose pull is 95% of the green's hold. A putt up it stops, and used to creep back
            // down at 0.006 yd/s until the 30 s cap.
            var uphill = Green(new Contours { TiltD = 0.134 });
            var shot = new CourseShot(GolfClub.Putter, Impact(MeterFor(8)), 0, new CoursePoint(4, -20), uphill);
            Assert.Less(shot.Duration, 6, "the putt is over when the ball stops");
            Assert.Less(LongestCrawl(shot), 1.6, "no long crawl at the end");
            Assert.Greater(shot.Rest.D, -20 + 1, "it went up the slope and stayed there");
        }

        [Test]
        public void ABallLandingOnABankComesToRestInSeconds()
        {
            // A fairway bank whose pull is 95% of the fairway's hold, climbing away from the tee, then one falling away.
            foreach (double tilt in new[] { 0.32, -0.32 })
            {
                Func<CoursePoint, double> ground = p => p.D > 60 ? (p.D - 60) * tilt : 0;
                var shot = new CourseShot(GolfClub.Wedge, new SwingImpact { Power = 0.8 }, 0, new CoursePoint(0, 0), HoleOn(ground));
                Assert.Less(shot.Duration - shot.LandingTime, 22, $"tilt {tilt}: the roll ends well inside the cap");
                Assert.Less(LongestCrawl(shot), 2.5, $"tilt {tilt}: the ball does not crawl");
            }
        }

        [Test]
        public void ASteepFaceStillCarriesTheBallAway()
        {
            var steep = Green(new Contours { TiltD = -0.2 });
            var shot = new CourseShot(GolfClub.Putter, Impact(MeterFor(2)), 0, new CoursePoint(4, -20), steep);
            Assert.Greater(shot.Total, 10, "it runs away down the slope");
            Assert.LessOrEqual(shot.Duration, 30.5, "and the shot still ends");
        }

        [Test]
        public void OrdinaryPuttsAreNotChanged()
        {
            var flat = Green(FlatSurface.Instance);
            var from = new CoursePoint(5, -12);
            foreach (double yards in new[] { 3.0, 8.0, 15.0 })
            {
                var putt = new CourseShot(GolfClub.Putter, Impact(MeterFor(yards)), 0, from, flat);
                double pace = Math.Sqrt(2 * 1.5 * putt.Total);   // v² = 2ad on the green's 1.5 yd/s²
                Assert.AreEqual(yards, putt.Total, 1.0, $"{yards} yd putt on the level");
                Assert.AreEqual(pace / 1.5, putt.Duration - putt.LandingTime, 0.35, $"{yards} yd putt takes the time friction says");
                Assert.AreEqual(from.X, putt.Rest.X, 0.05);
            }
            var tilted = Green(new Contours { TiltX = -0.02 });
            var broken = new CourseShot(GolfClub.Putter, Impact(MeterFor(12)), 0, from, tilted);
            Assert.Greater(broken.Rest.X - from.X, 0.5, "a side slope still breaks the putt");
            Assert.Less(broken.Duration, 8);
        }

        [Test]
        public void TheMagmaOpensLandmarksStandClearOfTheLineOfPlay()
        {
            foreach (var hole in Course.Course.Magma().Holes)
                foreach (var (i, at) in DreamWorldArt.Landmarks(hole))
                {
                    float reach = DreamWorldArt.LandmarkReach(hole, i);
                    Assert.IsTrue(DreamWorldArt.ClearOfPlay(hole, at, reach), $"hole {hole.Number} landmark {i} at ({at.x:0},{at.z:0})");
                    Assert.IsFalse(hole.OnLand(new CoursePoint(at.x, at.z)), $"hole {hole.Number} landmark {i} stands on the hole's land");
                    Assert.Greater(hole.DistanceFromCenterline(new CoursePoint(at.x, at.z)), reach + DreamWorldArt.LandmarkGap - 0.01, $"hole {hole.Number} landmark {i}");
                }
            // Caldera Crown's horseshoe: the spire that stood on the fairway at (116, 162) and the one in the lagoon at (32, 122)
            var crown = Catalogue.Hole(23);
            Assert.IsFalse(DreamWorldArt.ClearOfPlay(crown, new Vector3(116, 0, 162), 34), "the old spot on the fairway is not clear");
            Assert.IsFalse(DreamWorldArt.ClearOfPlay(crown, new Vector3(31.5f, 0, 121.7f), 24), "the old spot in the lagoon is in the carry's way");
        }

        [Test]
        public void TheOtherCoursesLandmarksStayWhereTheyWere()
        {
            foreach (int number in new[] { 8, 9, 12, 15, 14, 17, 18, 19, 20 })
            {
                var h = Catalogue.Hole(number);
                float length = (float)h.Tee.DistanceTo(h.Pin), heading = (float)h.Tee.HeadingTo(h.Pin);
                var rot = Quaternion.Euler(0, heading, 0);
                var centre = new Vector3((float)(h.Tee.X + h.Pin.X) * .5f, 0, (float)(h.Tee.D + h.Pin.D) * .5f);
                var marks = DreamWorldArt.Landmarks(h);
                Assert.AreEqual(number == 12 ? 2 : 2 + number % 3, marks.Count, $"hole {number}");
                foreach (var (i, at) in marks)
                {
                    float side = (i + number) % 2 == 0 ? 1 : -1;
                    var was = centre + rot * new Vector3(side * (100 + 18 * i + number % 3 * 10), 0, (i - .8f) * length * .30f);
                    Assert.Less((at - was).magnitude, 0.001f, $"hole {number} landmark {i}");
                }
            }
        }
    }
}
