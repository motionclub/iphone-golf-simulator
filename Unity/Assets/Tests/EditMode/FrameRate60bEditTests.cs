using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GolfArcade.Tests
{
    /// FRAME_RATE_60B: nothing asks for a frame rate under 60 (11-30: and nothing steps the picture down mid-game).
    public class FrameRate60bEditTests
    {
        [Test] public void EveryTargetIsAtLeastSixty()
        {
            Assert.That(GameGraphics.Fps, Is.EqualTo(60));
            int old = Application.targetFrameRate;
            try { Application.targetFrameRate = -1; FrameRate.Lift(); Assert.That(Application.targetFrameRate, Is.EqualTo(60));
                  Application.targetFrameRate = 30; FrameRate.Lift(); Assert.That(Application.targetFrameRate, Is.EqualTo(60));
                  Application.targetFrameRate = 120; FrameRate.Lift(); Assert.That(Application.targetFrameRate, Is.EqualTo(120)); }
            finally { Application.targetFrameRate = old; }
        }
    }
}
