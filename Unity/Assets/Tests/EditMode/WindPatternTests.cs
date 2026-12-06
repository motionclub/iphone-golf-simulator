using System.IO;
using GolfArcade.Majestic;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// 12-04, Adnan's playtest: "There's a flashing light still from the heavens when its windy". The ground shader worked
    /// out where the grass waves and cloud shadows were as clock x speed, with the speed following the gust: every change in
    /// the gust moved the whole pattern by clock x change, so a minute into a round pale bands swept the green three times a
    /// second while a gust built or died. The travel is now added up a frame at a time (MajesticWeather.WaveDrift).
    public class WindPatternTests
    {
        const float Dt = 1f / 60;

        [Test]
        public void AGustChangesHowFastTheWavesRollNotWhereTheyAre()
        {
            // an hour into a session, the gust jumps from nothing to full between two frames
            float phase = 0; Vector2 cloud = default, patches = default; var dir = new Vector2(.6f, .8f);
            for (int i = 0; i < 60 * 600; i++) MajesticWeather.WaveDrift(Dt, 0, 1, dir, ref phase, ref cloud, ref patches);
            float before = phase;
            MajesticWeather.WaveDrift(Dt, 1, 1, dir, ref phase, ref cloud, ref patches);
            float step = Mathf.Repeat(phase - before, Mathf.PI * 2);
            Assert.AreEqual(Dt * 3.0f, step, 1e-3f, "one frame moves the waves one frame's worth, however long the session has run");
            Assert.Less(step, .06f, "(the old clock x gust moved them 960 radians here)");
        }

        [Test]
        public void TheWavesRollAtTheirDesignedPace()
        {
            float phase = 0; Vector2 cloud = default, patches = default; var dir = Vector2.up;
            float turned = 0, last = 0;
            for (int i = 0; i < 600; i++)
            {
                MajesticWeather.WaveDrift(Dt, .5f, .5f, dir, ref phase, ref cloud, ref patches);
                turned += Mathf.Repeat(phase - last, Mathf.PI * 2); last = phase;
            }
            Assert.AreEqual(10 * (1.4f + 1.6f * .5f), turned, .05f, "ten seconds at half a gust");
            Assert.AreEqual(10 * (2 + 6 * .5f) * .009f, cloud.y, 1e-3f, "cloud shadows drift down the wind at 2-8 m/s");
            Assert.AreEqual(10 * .05f, patches.y, 1e-3f);
            Assert.AreEqual(0, cloud.x, 1e-6f);
        }

        [Test]
        public void AWindThatTurnsDoesNotThrowTheShadowsAcrossTheCourse()
        {
            float phase = 0; Vector2 cloud = default, patches = default;
            for (int i = 0; i < 60 * 600; i++) MajesticWeather.WaveDrift(Dt, .3f, 1, Vector2.up, ref phase, ref cloud, ref patches);
            var was = cloud;
            MajesticWeather.WaveDrift(Dt, .3f, 1, Vector2.right, ref phase, ref cloud, ref patches);
            Assert.Less((cloud - was).magnitude, .002f, "the shadows carry on from where they are (clock x direction swung them 76 noise cells)");
        }

        [Test]
        public void TheGroundShaderReadsTheTravelAndNeverMultipliesTheClockByTheWind()
        {
            string hlsl = File.ReadAllText(Path.Combine(Application.dataPath, "Resources/Majestic/MajesticWeather.hlsl"));
            StringAssert.Contains("_MajWavePhase", hlsl);
            StringAssert.Contains("_MajDrift", hlsl);
            StringAssert.DoesNotContain("t * (1.4 + 1.6 * _MajWind.w)", hlsl);
            StringAssert.DoesNotContain("wd * t", hlsl);
        }
    }
}
