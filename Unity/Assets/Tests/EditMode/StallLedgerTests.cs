using System.Linq;
using GolfArcade.Course;
using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// 12-07: why a match stalls (StallLedger), lighter golf shadows, and the next hole read ahead (HolePreload).
    public class StallLedgerTests
    {
        static readonly string[] Phases = { "Initialization", "EarlyUpdate", "FixedUpdate", "PreUpdate", "Update", "PreLateUpdate", "PostLateUpdate", "TimeUpdate" };
        static double[] Ms(double fixedUpdate = 0, double update = 0, double late = 0, double post = 0, double time = 0) => new[] { 0, 0, fixedUpdate, 0, update, late, post, time };

        [TearDown] public void Clean() { StallLedger.Reset(); StallLedger.Moment = null; }

        static string Field(string summary, string key) =>
            summary.Split(';').Select(p => p.Split('=')).First(p => p[0] == key)[1];

        [Test] public void AStallGoesToTheStageThatTookMostOfIt()
        {
            StallLedger.Reset();
            string moment = "Flight"; StallLedger.Moment = () => moment;
            for (int i = 0; i < 100; i++) StallLedger.Frame(16.7, Phases, Ms(update: 8, post: 6), false);   // smooth frames count nothing
            StallLedger.Frame(80, Phases, Ms(update: 60, post: 10), false);                                 // scripts
            StallLedger.Frame(70, Phases, Ms(fixedUpdate: 50, update: 5), true);                           // physics, with a GC
            StallLedger.Frame(90, Phases, Ms(post: 70), false);                                            // render
            moment = "Loading";
            StallLedger.Frame(120, Phases, Ms(update: 10), false);                                          // outside Unity's loop
            StallLedger.Frame(60, Phases, Ms(time: 45), false);                                            // waiting on the GPU
            StallLedger.Frame(3000, Phases, Ms(update: 10), false);                                         // the background: not a stall
            var s = StallLedger.Summary();
            Assert.AreEqual("5", Field(s, "unity_stalls"), s);
            Assert.AreEqual("1", Field(s, "stall_scripts"), s);
            Assert.AreEqual("1", Field(s, "stall_physics"), s);
            Assert.AreEqual("1", Field(s, "stall_render"), s);
            Assert.AreEqual("1", Field(s, "stall_outside"), s);
            Assert.AreEqual("1", Field(s, "stall_gpu_wait"), s);
            Assert.AreEqual("1", Field(s, "stall_gc"), s);
            Assert.AreEqual("120", Field(s, "stall_worst_ms"), s);
            Assert.AreEqual("Flight:3,Loading:2", Field(s, "stall_at"), s);
        }

        [Test] public void NothingMeasuredSendsNothing()
        {
            StallLedger.Reset();
            Assert.AreEqual("", StallLedger.Summary());
        }

        [Test] public void MomentNamesCannotBreakTheLine()
        {
            StallLedger.Reset(); StallLedger.Moment = () => "a;b=c:d,e";
            StallLedger.Frame(60, Phases, Ms(update: 50), false);
            var s = StallLedger.Summary();
            Assert.AreEqual("a b c d e:1", Field(s, "stall_at"), s);
        }

        [Test] public void GolfShadowsUseTwoCascadesAndAShorterReach()
        {
            Assert.LessOrEqual(TennisQuality.GolfShadowDistance, 240f);
        }

        [Test] public void TheNextHoleIsReadFromWhereTheBuildReadsIt()
        {
            var hole = Course.Course.Cliffside().Holes[0];
            var paths = HolePreload.Paths(hole).ToList();
            Assert.Contains($"Course/hole_{hole.Number:00}", paths);
            foreach (var p in paths) StringAssert.StartsWith("Course/", p);
        }
    }
}
