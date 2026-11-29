using GolfArcade.Game;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// TVLink (2026-11-26): the TV picture stays at 60 through every level but the last, every guarded level keeps Unity's own buffer
    /// (so the TV can never make the game wait), and 30 fps is reached only by a TV that keeps making the game wait at 720 lines.
    public sealed class TVLinkTests
    {
        static TVLinkWindow Window(int frames = 120, int waits8 = 0, int waits25 = 0, int skipped = 0, int thrown = 0, int[] gaps = null,
            int late = 0, int heavy = 0, bool network = false, int thermal = 0, int rate = 60, bool handlers = true)
        {
            gaps ??= new[] { 0, frames, 0, 0, 0, 0 };
            int shown = 0; foreach (var g in gaps) shown += g;
            return new TVLinkWindow
            {
                Seconds = 2, Acquires = frames, Waits8 = waits8, Waits25 = waits25, Skipped = skipped, ThrownAway = thrown,
                Shown = shown, Gaps = gaps, Frames = frames, Late = late, Heavy = heavy, HandlersSeen = handlers,
                NetworkUnstable = network, Thermal = thermal, DrawRate = rate,
            };
        }
        static TVLinkWindow Waiting() => Window(waits8: 20, waits25: 3);
        /// Frames shown in bursts: a third of the gaps over 70 ms (the LG UP7070's Wi-Fi, 11-26).
        static TVLinkWindow Bursty(bool network) => Window(gaps: new[] { 40, 40, 0, 0, 0, 40 }, network: network);

        [Test]
        public void LevelsOnA1080ScreenKeepTheAspectAndStepDown()
        {
            var expect = new[] { new Vector2Int(1920, 1080), new Vector2Int(1798, 1012), new Vector2Int(1600, 900), new Vector2Int(1280, 720), new Vector2Int(1280, 720) };
            for (int level = 0; level < TVLevels.Count; level++) Assert.AreEqual(expect[level], TVLevels.Size(level, 1920, 1080), TVLevels.Names[level]);
        }

        [Test]
        public void A4KScreenIsDrawnAt1080AtMost() => Assert.AreEqual(new Vector2Int(1920, 1080), TVLevels.Size(TVLevels.Full, 3840, 2160));

        [Test]
        public void EveryGuardedLevelDrawsAtASizeOtherThanTheScreens()
        {
            // the only way Unity keeps a buffer of its own, which is what lets SportsTVLink.mm skip a frame instead of waiting
            var screens = new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1440, 900), new Vector2Int(1512, 982), new Vector2Int(3840, 2160), new Vector2Int(1024, 768) };
            foreach (var s in screens)
                for (int level = TVLevels.Guarded; level < TVLevels.Count; level++)
                {
                    var size = TVLevels.Size(level, s.x, s.y);
                    Assert.AreNotEqual(s, size, $"{TVLevels.Names[level]} on {s}");
                    // never under 720 lines (11-26); where 94 % of the screen would be, a guarded level draws a little over it instead
                    if (s.y >= PhoneClass.MinLines) Assert.GreaterOrEqual(size.y, PhoneClass.MinLines, $"{TVLevels.Names[level]} on {s} is never under 720 lines");
                    if (s.y * .94f >= PhoneClass.MinLines) Assert.LessOrEqual(size.y, Mathf.Min(s.y, 1080), $"{TVLevels.Names[level]} on {s} draws no more lines than the full level");
                    Assert.AreEqual(s.x / (float)s.y, size.x / (float)size.y, .01f, $"{TVLevels.Names[level]} on {s} keeps the aspect");
                }
        }

        [Test]
        public void SixtyHoldsThroughEveryLevelButTheLast()
        {
            for (int level = 0; level < TVLevels.Steady30; level++) Assert.AreEqual(60, TVLevels.Fps(level, 60));
            Assert.AreEqual(30, TVLevels.Fps(TVLevels.Steady30, 60));
            Assert.AreEqual(50, TVLevels.Fps(TVLevels.Lean, 50), "a 50 Hz TV runs at 50");
        }

        [Test]
        public void ACleanTVStaysFull()
        {
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 60; i++) Assert.AreEqual(TVLinkPolicy.Decision.Hold, p.Observe(Window()));
            Assert.AreEqual(TVLevels.Full, p.Level);
        }

        [Test]
        public void TheFirstWaitGuardsAtOnce()
        {
            var p = new TVLinkPolicy(0);
            Assert.AreEqual(TVLinkPolicy.Decision.Down, p.Observe(Waiting()));
            Assert.AreEqual(TVLevels.Guarded, p.Level);
            Assert.AreEqual("waits", p.Reason);
        }

        [Test]
        public void ThirtyOnlyAfterLeanKeepsWaiting()
        {
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 7; i++) p.Observe(Waiting());   // full -> guarded (1), light (2 more), lean (2 more), then 2 at lean
            Assert.AreEqual(TVLevels.Lean, p.Level, "two bad windows at lean are not enough for 30");
            p.Observe(Waiting());
            Assert.AreEqual(TVLevels.Steady30, p.Level, "the third is");
        }

        [Test]
        public void AWiFiThatDropsOutNeverCostsTheSixty()
        {
            // bursts cannot be cured by a lower frame rate: the picture gets lighter (less to send), the 60 stays
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 40; i++) p.Observe(Bursty(network: true));
            Assert.AreEqual(TVLevels.Lean, p.Level);
            Assert.AreEqual(60, TVLevels.Fps(p.Level, 60));
            Assert.IsFalse(p.ClockTried, "a network fault is not the clock's");
        }

        [Test]
        public void HeavyWindowsAreThePhonesNotTheTVs()
        {
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 10; i++) p.Observe(Window(waits8: 20, waits25: 3, late: 20, heavy: 20));
            Assert.AreEqual(TVLevels.Full, p.Level);
        }

        [Test]
        public void FromThirtyTheTryBackToSixtyComesFirst()
        {
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 8; i++) p.Observe(Waiting());
            Assert.AreEqual(TVLevels.Steady30, p.Level);
            TVLinkPolicy.Decision d = TVLinkPolicy.Decision.Hold;
            for (int i = 0; i < 8 && d != TVLinkPolicy.Decision.Up; i++) d = p.Observe(Window(rate: 30, gaps: new[] { 0, 0, 0, 60, 0, 0 }));
            Assert.AreEqual(TVLinkPolicy.Decision.Up, d, "15 calm seconds at 30 try 60 again");
            Assert.AreEqual(TVLevels.Lean, p.Level);
        }

        [Test]
        public void AFailedTryGoesBackAndWaitsLonger()
        {
            var p = new TVLinkPolicy(TVLevels.Light);
            int windows = 0; TVLinkPolicy.Decision d = TVLinkPolicy.Decision.Hold;
            while (d != TVLinkPolicy.Decision.Up && windows < 100) { d = p.Observe(Window()); windows++; }
            Assert.AreEqual(TVLevels.Guarded, p.Level);
            Assert.AreEqual(15, windows, "30 calm seconds");
            Assert.AreEqual(TVLinkPolicy.Decision.Down, p.Observe(Waiting()));
            Assert.AreEqual(TVLevels.Light, p.Level, "back where it held");
            int again = 0; d = TVLinkPolicy.Decision.Hold;
            while (d != TVLinkPolicy.Decision.Up && again < 100) { d = p.Observe(Window()); again++; }
            Assert.AreEqual(30, again, "then twice as long");
        }

        [Test]
        public void AWarmPhoneGetsALighterPictureNotThirty()
        {
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 10; i++) p.Observe(Window(thermal: 2));
            Assert.AreEqual(TVLevels.Light, p.Level);
            Assert.AreEqual(60, TVLevels.Fps(p.Level, 60));
        }

        [Test]
        public void UnevenFramesOnACalmLoopTryTheTVsClockOnce()
        {
            var p = new TVLinkPolicy(0);
            Assert.AreEqual(TVLinkPolicy.Decision.TryClock, p.Observe(Bursty(network: false)));
            Assert.AreEqual(TVLinkPolicy.Decision.Hold, p.Observe(Bursty(false)));
            Assert.AreEqual(TVLinkPolicy.Decision.Hold, p.Observe(Bursty(false)));
            Assert.AreEqual(TVLinkPolicy.Decision.UndoClock, p.Observe(Bursty(false)), "no better on the TV's clock: back");
            Assert.IsTrue(p.ClockTried);
            Assert.AreNotEqual(TVLinkPolicy.Decision.TryClock, p.Observe(Bursty(false)), "only once per connection");
        }

        [Test]
        public void TheTVsClockStaysWhenItEvensTheFrames()
        {
            var p = new TVLinkPolicy(0);
            Assert.AreEqual(TVLinkPolicy.Decision.TryClock, p.Observe(Bursty(network: false)));
            p.Observe(Window()); p.Observe(Window());
            Assert.AreEqual(TVLinkPolicy.Decision.KeepClock, p.Observe(Window()));
            Assert.IsTrue(p.OnTVClock);
        }

        [Test]
        public void ThrownAwayFramesCount()
        {
            var p = new TVLinkPolicy(0);
            Assert.AreEqual(TVLinkPolicy.Decision.Down, p.Observe(Window(thrown: 10)));
            Assert.AreEqual("dropped", p.Reason);
        }

        [Test]
        public void WithoutPresentedHandlersTheLoopsLateFramesDecide()
        {
            var p = new TVLinkPolicy(0);
            Assert.AreEqual(TVLinkPolicy.Decision.Down, p.Observe(Window(late: 10, handlers: false, gaps: new[] { 0, 0, 0, 0, 0, 0 })));
            Assert.AreEqual("late", p.Reason);
        }

        [Test]
        public void AnAirPlayScreenThatReportsNoShownTimesIsNotDroppingFrames()
        {
            // the LG UP7070, 11-26, every window: shown 0, thrown 120, no waits, loop on time. That screen gives no timings at all.
            var p = new TVLinkPolicy(0);
            for (int i = 0; i < 20; i++)
                Assert.AreEqual(TVLinkPolicy.Decision.Hold, p.Observe(Window(thrown: 120, gaps: new[] { 0, 0, 0, 0, 0, 0 })));
            Assert.AreEqual(TVLevels.Full, p.Level);
            Assert.AreEqual(TVLinkPolicy.Decision.Down, p.Observe(Window(waits8: 20, waits25: 3, thrown: 120, gaps: new[] { 0, 0, 0, 0, 0, 0 })), "a TV that makes the game wait still counts");
        }

        [Test]
        public void ANewConnectionNeverStartsAtThirty() => Assert.AreEqual(TVLevels.Lean, new TVLinkPolicy(TVLevels.Steady30).Level);

        [Test]
        public void TheSameTVMovingFromMenuToMatchCarriesOn() => Assert.AreEqual(TVLevels.Steady30, TVLinkPolicy.Resume(TVLevels.Steady30).Level);
    }
}
