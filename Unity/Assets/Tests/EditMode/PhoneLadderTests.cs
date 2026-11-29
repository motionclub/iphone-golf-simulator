using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// The phone's ladder (2026-11-26: "we are not allowing anything under 30 fps. we can degrade quality to the worst at 720p, nothing
    /// worse than that. also make sure phone only mode and airplayed mode works for the phone @ 720p and 30fps minimum").
    public sealed class PhoneLadderTests
    {
        [Test]
        public void ModelIdentifiersMapToTheirChips()
        {
            Assert.AreEqual(Chip.A12OrOlder, PhoneClass.ForModel("iPhone11,8"));   // XR
            Assert.AreEqual(Chip.A13, PhoneClass.ForModel("iPhone12,1"));          // 11
            Assert.AreEqual(Chip.A13, PhoneClass.ForModel("iPhone12,8"));          // SE (2nd)
            Assert.AreEqual(Chip.A14, PhoneClass.ForModel("iPhone13,2"));          // 12
            Assert.AreEqual(Chip.A15Small, PhoneClass.ForModel("iPhone14,5"));     // 13
            Assert.AreEqual(Chip.A15Small, PhoneClass.ForModel("iPhone14,6"));     // SE (3rd)
            Assert.AreEqual(Chip.A15, PhoneClass.ForModel("iPhone14,2"));          // 13 Pro
            Assert.AreEqual(Chip.A15, PhoneClass.ForModel("iPhone14,7"));          // 14
            Assert.AreEqual(Chip.A16, PhoneClass.ForModel("iPhone15,2"));          // 14 Pro
            Assert.AreEqual(Chip.A16, PhoneClass.ForModel("iPhone15,4"));          // 15
            Assert.AreEqual(Chip.A17Pro, PhoneClass.ForModel("iPhone16,2"));       // 15 Pro Max
            Assert.AreEqual(Chip.A18Pro, PhoneClass.ForModel("iPhone17,1"));       // 16 Pro
            Assert.AreEqual(Chip.A18, PhoneClass.ForModel("iPhone17,3"));          // 16
            Assert.AreEqual(Chip.A18Small, PhoneClass.ForModel("iPhone17,5"));     // 16e
            Assert.AreEqual(Chip.A19Pro, PhoneClass.ForModel("iPhone18,2"));       // 17 Pro Max (the measured phone)
            Assert.AreEqual(Chip.A19ProSmall, PhoneClass.ForModel("iPhone18,4"));  // Air
            Assert.AreEqual(Chip.A19, PhoneClass.ForModel("iPhone18,3"));          // 17
            Assert.AreEqual(Chip.Newer, PhoneClass.ForModel("iPhone19,1"));
            Assert.AreEqual(Chip.Unknown, PhoneClass.ForModel("MacBookAir10,1"));
            Assert.AreEqual(Chip.Unknown, PhoneClass.ForModel("iPhone"));
        }

        [Test]
        public void SlowerChipsStartWithFewerLinesButNeverUnder720()
        {
            Assert.AreEqual(1080, PhoneClass.StartLines(Chip.A19Pro));
            Assert.AreEqual(1080, PhoneClass.StartLines(Chip.Unknown), "a phone we do not know starts as before");
            int last = int.MaxValue;
            foreach (var chip in new[] { Chip.A19Pro, Chip.A18Pro, Chip.A18, Chip.A16, Chip.A15, Chip.A15Small, Chip.A14, Chip.A13, Chip.A12OrOlder })
            {
                int lines = PhoneClass.StartLines(chip);
                Assert.GreaterOrEqual(lines, PhoneClass.MinLines, chip.ToString());
                Assert.LessOrEqual(lines, last, $"{chip} starts no sharper than a faster chip");
                last = lines;
            }
        }

        [Test]
        public void ThePhonesDrawingSizeStepsTenPercentAndStopsAt720()
        {
            Assert.AreEqual(1080, TennisQuality.DrawnLines(1320, 1080, 0), "the 17 Pro Max: 1080 lines of its 1320, as before");
            Assert.AreEqual(972, TennisQuality.DrawnLines(1320, 1080, 1));
            Assert.AreEqual(875, TennisQuality.DrawnLines(1320, 1080, 2));
            for (int steps = 0; steps < 30; steps++)
                foreach (int panel in new[] { 750, 1080, 1170, 1179, 1206, 1290, 1320 })
                {
                    int lines = TennisQuality.DrawnLines(panel, 1080, steps);
                    Assert.GreaterOrEqual(lines, PhoneClass.MinLines, $"panel {panel}, {steps} steps");
                    Assert.LessOrEqual(lines, panel);
                }
            Assert.AreEqual(720, TennisQuality.DrawnLines(1170, 1080, 5), "the floor");
        }

        [Test]
        public void OnATVThePhonesFloorNeverPassesLean()
        {
            Assert.AreEqual(TVLevels.Full, TVLink.ChipStartLevel(Chip.A19Pro));
            Assert.AreEqual(TVLevels.Guarded, TVLink.ChipStartLevel(Chip.A16));
            Assert.AreEqual(TVLevels.Light, TVLink.ChipStartLevel(Chip.A15));
            Assert.AreEqual(TVLevels.Lean, TVLink.ChipStartLevel(Chip.A13));
            // lean and steady30 draw 720 lines on a 1080 TV: the floor
            Assert.AreEqual(720, TVLevels.Size(TVLevels.Lean, 1920, 1080).y);
            Assert.AreEqual(720, TVLevels.Size(TVLevels.Steady30, 1920, 1080).y);
        }

        [Test]
        public void NothingIsEverSlowerThanThirty()
        {
            Assert.AreEqual(30, PhoneClass.MinFps);
            for (int level = 0; level < TVLevels.Count; level++) Assert.GreaterOrEqual(TVLevels.Fps(level, 60), PhoneClass.MinFps);
            Assert.AreEqual(60, TennisQuality.CapFps(60), "no 30 cap until the ladder's last step");
        }

        [Test]
        public void TierFollowsTheGpu()
        {
            Assert.AreEqual(TennisQuality.Tier.High, PhoneClass.Tier(Chip.A19Pro));
            Assert.AreEqual(TennisQuality.Tier.High, PhoneClass.Tier(Chip.A18Pro));
            Assert.AreEqual(TennisQuality.Tier.Standard, PhoneClass.Tier(Chip.A17Pro));
            Assert.AreEqual(TennisQuality.Tier.Standard, PhoneClass.Tier(Chip.A16));
            Assert.AreEqual(TennisQuality.Tier.Low, PhoneClass.Tier(Chip.A15));
            Assert.AreEqual(TennisQuality.Tier.Low, PhoneClass.Tier(Chip.A13));
        }
    }
}
