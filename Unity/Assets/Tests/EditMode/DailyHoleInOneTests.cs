using System.Linq;
using GolfArcade.Course;
using GolfArcade.Game;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// The Daily Hole in One's generator (Game/DailyHoleInOne.cs): the same holes, cups and spawns for everyone on a day (the date is
    /// the only input), new ones the next day, every spawn on a fair lie and longer each shot (100–125, 125–150, 150–175 yd: always
    /// 100–175, Adnan 12-04), the flag in view from the address camera, a gentler wind, every cup on its green and 2.5× wide, the
    /// score curve the phone also uses, and ordinary rounds' pins untouched.
    public class DailyHoleInOneTests
    {
        static readonly int[] Days = Enumerable.Range(0, 365).Select(i => System.DateTime.SpecifyKind(new System.DateTime(2026, 11, 1).AddDays(i), System.DateTimeKind.Utc))
            .Select(d => DailyHoleInOne.Today(d)).ToArray();

        [Test]
        public void ScoreCurve()
        {
            Assert.AreEqual(1000, DailyHoleInOne.Score(0, true));
            Assert.AreEqual(800, DailyHoleInOne.Score(0, false), "the best miss is 800");
            Assert.AreEqual(758, DailyHoleInOne.Score(5, false));   // = DailyHoleInOneTests.swift
            Assert.AreEqual(741, DailyHoleInOne.Score(7, false));
            Assert.AreEqual(717, DailyHoleInOne.Score(10, false));
            Assert.AreEqual(280, DailyHoleInOne.Score(75, false));
            Assert.AreEqual(2, DailyHoleInOne.Score(149, false));
            Assert.AreEqual(0, DailyHoleInOne.Score(150, false));
            Assert.AreEqual(0, DailyHoleInOne.Score(-1, false), "in a hazard");
            // every foot counts: each foot closer is worth at least 2 more, all the way out
            for (int f = 0; f < 150; f++) Assert.GreaterOrEqual(DailyHoleInOne.Score(f, false) - DailyHoleInOne.Score(f + 1, false), 2, $"{f} ft vs {f + 1} ft");
            for (double f = 0; f < 150; f += .1) Assert.GreaterOrEqual(DailyHoleInOne.Score(f, false), DailyHoleInOne.Score(f + .1, false));
        }

        [Test]
        public void TheDayIsTheOnlyInput()
        {
            foreach (int day in Days)
            {
                var a = DailyHoleInOne.CourseFor(day); var b = DailyHoleInOne.CourseFor(day);
                Assert.AreEqual(DailyHoleInOne.Shots, a.Holes.Length);
                for (int i = 0; i < a.Holes.Length; i++)
                {
                    Assert.AreEqual(a.Holes[i].Number, b.Holes[i].Number, $"{day}: hole {i}");
                    Assert.AreEqual(a.Holes[i].Pin.X, b.Holes[i].Pin.X, 0, $"{day}: cup {i}");
                    Assert.AreEqual(a.Holes[i].Pin.D, b.Holes[i].Pin.D, 0, $"{day}: cup {i}");
                    var sa = DailyHoleInOne.StartFor(day, i, a.Holes[i]); var sb = DailyHoleInOne.StartFor(day, i, b.Holes[i]);
                    Assert.AreEqual(sa.X, sb.X, 0, $"{day}: spawn {i}"); Assert.AreEqual(sa.D, sb.D, 0, $"{day}: spawn {i}");
                }
                Assert.AreEqual(a.Holes.Length, a.Holes.Select(h => h.Number).Distinct().Count(), $"{day}: three different holes");
            }
        }

        [Test]
        public void EachDayIsNew()
        {
            var lineups = Days.Select(d => string.Join(",", DailyHoleInOne.CourseFor(d).Holes.Select(h => h.Number))).ToArray();
            // 12-04: the pool is the 8 holes whose every dealt shot sees the flag (DailyHoleInOne.NoView), and two of those suit only some
            // distances, so at most 6 x 7 x 8 line-ups exist; the bar was 3/4 of the days when 12 holes were dealt. The day as a whole
            // (holes + where each cup is cut) must still be new nearly every day.
            Assert.Greater(lineups.Distinct().Count(), Days.Length * 2 / 5, "the holes change from day to day");
            var days = Days.Select(d => string.Join(";", DailyHoleInOne.CourseFor(d).Holes.Select(h => $"{h.Number}:{h.CupOffset.X:F2},{h.CupOffset.D:F2}"))).ToArray();
            Assert.Greater(days.Distinct().Count(), Days.Length * 19 / 20, "holes and cups together: nearly every day is its own");
            // the same hole on two days gets its cup cut in different places
            var cups = Days.SelectMany(d => DailyHoleInOne.CourseFor(d).Holes).GroupBy(h => h.Number)
                .Where(g => g.Count() > 1).Select(g => g.Select(h => $"{h.CupOffset.X:F2},{h.CupOffset.D:F2}").Distinct().Count());
            Assert.IsTrue(cups.All(n => n > 1), "pins move about the green");
        }

        [Test]
        public void SpawnsAreMakeable()
        {
            int fairway = 0, total = 0, inBand = 0;
            foreach (int day in Days)
            {
                var course = DailyHoleInOne.CourseFor(day);
                for (int i = 0; i < course.Holes.Length; i++)
                {
                    var hole = course.Holes[i];
                    // the cup: on the green, within 9 yd of its middle, the green itself where it always was
                    Assert.AreEqual(CourseLie.Green, hole.LieAt(hole.Pin), $"{day} hole {hole.Number}: cup on the green");
                    Assert.LessOrEqual(hole.Pin.DistanceTo(hole.GreenCenter), 9.0001);
                    Assert.AreEqual(CourseLie.Green, hole.LieAt(hole.GreenCenter));
                    var start = DailyHoleInOne.StartFor(day, i, hole);
                    double yards = start.DistanceTo(hole.Pin);
                    // the shot's band, unless nothing in it could see the flag (then anywhere 100–175: never outside that)
                    var band = DailyHoleInOne.Bands[i];
                    Assert.That(yards, Is.InRange(DailyHoleInOne.MinYards - 1e-6, DailyHoleInOne.MaxYards + 1e-6), $"{day} hole {hole.Number}: shot {i + 1} {yards:F1} yd");
                    if (yards >= band.Min - 1e-6 && yards <= band.Max + 1e-6) inBand++;
                    Assert.AreEqual(DailyHoleInOne.CupBoost, hole.CupBoost, $"{day} shot {i + 1}: the wider cup");
                    Assert.AreEqual(Hole.CupCaptureRadius * 2.5, hole.CupRadius, 1e-9);
                    var lie = hole.LieAt(start);
                    Assert.IsTrue(lie == CourseLie.Fairway || lie == CourseLie.Rough || lie == CourseLie.Tee, $"{day} hole {hole.Number}: lie {lie}");
                    Assert.IsNull(hole.HazardAt(start));
                    total++; if (lie != CourseLie.Rough) fairway++;
                }
            }
            Assert.Greater(fairway, total * 3 / 4, "mostly from the fairway");
            Assert.Greater(inBand, total * 9 / 10, "each shot longer than the last, nearly always");
        }

        /// Adnan 12-04's three gates, over a year of days: (1) the spawn is random from the day (the same on every phone, and not one
        /// fixed spot for a hole) with nothing standing across the camera's view of the flag and a fair lie under it, (2) the wind is
        /// about 60% of a round's and never over 10 mph whatever the weather, (3) every shot is 100–175 yards out.
        [Test]
        public void Gates1204_RandomClearSpawnsGentleWindHundredTo175()
        {
            Assert.AreEqual(100, DailyHoleInOne.MinYards); Assert.AreEqual(175, DailyHoleInOne.MaxYards);
            foreach (var b in DailyHoleInOne.Bands) { Assert.GreaterOrEqual(b.Min, DailyHoleInOne.MinYards); Assert.LessOrEqual(b.Max, DailyHoleInOne.MaxYards); }
            int total = 0, clear = 0, fairLie = 0;
            var spotsByHole = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<string>>();
            foreach (int day in Days)
            {
                var course = DailyHoleInOne.CourseFor(day);
                for (int i = 0; i < course.Holes.Length; i++)
                {
                    var hole = course.Holes[i];
                    var start = DailyHoleInOne.StartFor(day, i, hole);
                    double yards = start.DistanceTo(hole.Pin);
                    // gate 3: 100–175 yards, every shot of every day
                    Assert.That(yards, Is.InRange(DailyHoleInOne.MinYards - 1e-6, DailyHoleInOne.MaxYards + 1e-6), $"{day} shot {i + 1} hole {hole.Number}: {yards:F1} yd");
                    // gate 1: a clear view of the flag and a fair lie (fairway or tee), never water, lava or out of bounds
                    var lie = hole.LieAt(start);
                    Assert.IsTrue(lie != CourseLie.Water && lie != CourseLie.OutOfBounds && hole.OnLand(start) && hole.HazardAt(start) == null, $"{day} hole {hole.Number}: lie {lie}");
                    total++;
                    if (DailyHoleInOne.ViewClear(hole, start, hole.Pin)) clear++;
                    if (lie == CourseLie.Fairway || lie == CourseLie.Tee) fairLie++;
                    // the view check itself: a tree planted on the line hides the flag
                    var mid = new CoursePoint((start.X + hole.Pin.X) / 2, (start.D + hole.Pin.D) / 2);
                    var saved = hole.Obstacles;
                    hole.Obstacles = (saved ?? new Obstacle[0]).Append(Obstacle.Tree(mid.X, mid.D, 0, 12, 2, 3)).ToArray();
                    Assert.IsFalse(DailyHoleInOne.ViewClear(hole, start, hole.Pin), $"{day} hole {hole.Number}: a 12 yd tree mid-line blocks the view");
                    hole.Obstacles = saved;
                    string key = $"{hole.Number}/{i}";
                    if (!spotsByHole.TryGetValue(key, out var set)) spotsByHole[key] = set = new System.Collections.Generic.HashSet<string>();
                    set.Add($"{start.X:F1},{start.D:F1}");
                }
            }
            Assert.AreEqual(total, clear, "every spawn has a clear view of the flag");
            Assert.AreEqual(total, fairLie, "every spawn is on fairway or tee");
            // random: a hole dealt the same shot on several days is played from several spots
            foreach (var kv in spotsByHole) Assert.Greater(kv.Value.Count, 1, $"hole/shot {kv.Key}: one fixed spot all year");

            // gate 2: the wind, from every draw a round can make (and a storm's or a gusty day's push), is about 60% and at most 10 mph
            var rng = new System.Random(1204);
            for (int n = 0; n < 5000; n++)
            {
                var drawn = Wind.Random(rng);
                if (n % 3 == 1) drawn = new Wind(System.Math.Max(drawn.SpeedMPH, 10 + 8 * rng.NextDouble()), drawn.DirectionDegrees);   // a storm
                if (n % 3 == 2) drawn = new Wind(22 + 6 * rng.NextDouble(), drawn.DirectionDegrees);   // a gust's ceiling
                var daily = DailyHoleInOne.Calmer(drawn);
                Assert.LessOrEqual(daily.SpeedMPH, DailyHoleInOne.MaxWindMPH, $"{drawn.SpeedMPH:F1} mph");
                Assert.LessOrEqual(daily.SpeedMPH, drawn.SpeedMPH * .6 + .5 + 1e-9, $"{drawn.SpeedMPH:F1} mph");
                Assert.AreEqual(drawn.DirectionDegrees, daily.DirectionDegrees);
            }
            Assert.AreEqual(6, DailyHoleInOne.Calmer(new Wind(10, 0)).SpeedMPH);
            Assert.AreEqual(10, DailyHoleInOne.Calmer(new Wind(20, 0)).SpeedMPH);
        }

        [Test]
        public void OrdinaryRoundsKeepTheirPin()
        {
            foreach (var c in Course.Course.All())
                foreach (var h in c.Holes)
                {
                    Assert.AreEqual(0, h.CupOffset.X); Assert.AreEqual(0, h.CupOffset.D);
                    Assert.AreEqual(1, h.CupBoost, "a round's cup is a round's size");
                    Assert.AreEqual(h.Centerline[h.Centerline.Length - 1].X, h.Pin.X); Assert.AreEqual(h.Centerline[h.Centerline.Length - 1].D, h.Pin.D);
                }
        }

        /// The Daily Challenge's own loading tips: short enough for the card, and none said twice.
        [Test]
        public void DailyTipsFitTheirCard()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            Assert.GreaterOrEqual(GolfGame.DailyTips.Length, 4);
            foreach (var (title, text) in GolfGame.DailyTips)
            {
                Assert.That(title.Length, Is.InRange(4, 24), title);
                Assert.That(text.Length, Is.InRange(20, 130), text);
                Assert.IsTrue(seen.Add(text), "said twice: " + text);
            }
            Assert.Greater(GolfGame.DailyIntroSeconds, 2f); Assert.Less(GolfGame.DailyIntroSeconds, 4f, "an opening, not a wait");
        }

        [Test]
        public void BoardParses()
        {
            var b = HoleInOneBoard.Parse("{\"day\":20261115,\"played\":true,\"total\":2337,\"shots\":[1000,640,697],\"feet\":[0,11.6,10],\"state\":\"live\",\"note\":\"\",\"rank\":13,\"players\":100,\"percentile\":88,\"top\":13,\"hours\":5,\"minutes\":7,\"entries\":[{\"rank\":1,\"name\":\"Ann\",\"score\":2900,\"me\":false}]}");
            Assert.IsNotNull(b); Assert.IsTrue(b.Ranked); Assert.AreEqual(2337, b.total); Assert.AreEqual(3, b.shots.Length); Assert.AreEqual(11.6f, b.feet[1], 1e-4);
            Assert.AreEqual("Ann", b.entries[0].name);
            Assert.IsNull(HoleInOneBoard.Parse(""));
        }
    }
}
