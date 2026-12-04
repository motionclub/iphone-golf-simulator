using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;

namespace GolfArcade.Tests
{
    /// The phone's chip from its model identifier (PhoneClass). Since 11-30 it only feeds the first-load Graphics preset (GameGraphicsTests).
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
