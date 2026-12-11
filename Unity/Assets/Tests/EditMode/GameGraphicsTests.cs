using System.Linq;
using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Tests
{
    /// Settings → Graphics (2026-11-30): a fixed preset at 60 fps, picked from the phone's model on first load, the player's choice wins,
    /// and nothing adapts it mid-game. GraphicsSettingsTests.swift checks the app's copy of the same table.
    public sealed class GameGraphicsTests
    {
        static GraphicsQuality Auto(string model) => GameGraphics.AutoFor(PhoneClass.ForModel(model));

        [Test]
        public void TheFirstLoadPickFollowsThePhonesModel()
        {
            Assert.AreEqual(GraphicsQuality.Ultra, Auto("iPhone18,2"), "17 Pro Max (A19 Pro, the measured phone)");
            Assert.AreEqual(GraphicsQuality.Ultra, Auto("iPhone18,1"), "17 Pro");
            Assert.AreEqual(GraphicsQuality.Ultra, Auto("iPhone19,1"), "a newer phone");
            Assert.AreEqual(GraphicsQuality.High, Auto("iPhone18,4"), "Air (A19 Pro, 5-core GPU)");
            Assert.AreEqual(GraphicsQuality.High, Auto("iPhone18,3"), "17 (A19)");
            Assert.AreEqual(GraphicsQuality.High, Auto("iPhone17,1"), "16 Pro (A18 Pro)");
            Assert.AreEqual(GraphicsQuality.Medium, Auto("iPhone17,3"), "16 (A18)");
            Assert.AreEqual(GraphicsQuality.Medium, Auto("iPhone16,2"), "15 Pro Max (A17 Pro)");
            Assert.AreEqual(GraphicsQuality.Medium, Auto("iPhone15,4"), "15 (A16)");
            Assert.AreEqual(GraphicsQuality.Medium, Auto("iPhone15,2"), "14 Pro (A16)");
            Assert.AreEqual(GraphicsQuality.Low, Auto("iPhone17,5"), "16e (A18, 4-core GPU)");
            Assert.AreEqual(GraphicsQuality.Low, Auto("iPhone14,7"), "14 (A15)");
            Assert.AreEqual(GraphicsQuality.Low, Auto("iPhone14,5"), "13 (A15, 4-core GPU)");
            Assert.AreEqual(GraphicsQuality.Low, Auto("iPhone13,2"), "12 (A14)");
            Assert.AreEqual(GraphicsQuality.Low, Auto("iPhone12,1"), "11 (A13)");
            Assert.AreEqual(GraphicsQuality.High, Auto("MacBookAir10,1"), "the Editor, the simulator, a Mac");
            Assert.AreEqual(GraphicsQuality.High, Auto(""));
        }

        [Test]
        public void AFasterChipNeverGetsALowerPreset()
        {
            var fastestFirst = new[] { Chip.Newer, Chip.A19Pro, Chip.A19ProSmall, Chip.A18Pro, Chip.A19, Chip.A18, Chip.A17Pro, Chip.A16,
                Chip.A18Small, Chip.A15, Chip.A15Small, Chip.A14, Chip.A13, Chip.A12OrOlder };
            for (int i = 1; i < fastestFirst.Length; i++)
                Assert.LessOrEqual((int)GameGraphics.AutoFor(fastestFirst[i]), (int)GameGraphics.AutoFor(fastestFirst[i - 1]), fastestFirst[i].ToString());
        }

        [Test]
        public void PresetsAreADrawingSizeAndAnEffectsTier()
        {
            Assert.AreEqual(720, GameGraphics.Lines(GraphicsQuality.Low));
            Assert.AreEqual(900, GameGraphics.Lines(GraphicsQuality.Medium));
            Assert.AreEqual(1080, GameGraphics.Lines(GraphicsQuality.High));
            Assert.AreEqual(1080, GameGraphics.Lines(GraphicsQuality.Ultra));
            Assert.AreEqual(TennisQuality.Tier.Low, GameGraphics.Effects(GraphicsQuality.Low));
            Assert.AreEqual(TennisQuality.Tier.Standard, GameGraphics.Effects(GraphicsQuality.Medium));
            Assert.AreEqual(TennisQuality.Tier.Standard, GameGraphics.Effects(GraphicsQuality.High));
            Assert.AreEqual(TennisQuality.Tier.High, GameGraphics.Effects(GraphicsQuality.Ultra));
        }

        [Test]
        public void ThePhonesScreenIsDrawnAtThePresetsLines()
        {
            Assert.AreEqual(1080f / 1320, GameGraphics.PhoneRenderScale(GraphicsQuality.Ultra, 1320), 1e-5, "17 Pro Max: 1080 of its 1320 lines");
            Assert.AreEqual(900f / 1179, GameGraphics.PhoneRenderScale(GraphicsQuality.Medium, 1179), 1e-5);
            Assert.AreEqual(720f / 1170, GameGraphics.PhoneRenderScale(GraphicsQuality.Low, 1170), 1e-5);
            Assert.AreEqual(1f, GameGraphics.PhoneRenderScale(GraphicsQuality.High, 750), "never above the panel's own");
            Assert.AreEqual(1f, GameGraphics.PhoneRenderScale(GraphicsQuality.High, 0));
        }

        [Test]
        public void ATvIsDrawnAt1080AtMostAtThePresetsSize()
        {
            Assert.AreEqual(new Vector2Int(1920, 1080), GameGraphics.TVSize(GraphicsQuality.High, 1920, 1080));
            Assert.AreEqual(new Vector2Int(1920, 1080), GameGraphics.TVSize(GraphicsQuality.Ultra, 3840, 2160), "4K: 1080");
            Assert.AreEqual(new Vector2Int(1600, 900), GameGraphics.TVSize(GraphicsQuality.Medium, 1920, 1080));
            Assert.AreEqual(new Vector2Int(1280, 720), GameGraphics.TVSize(GraphicsQuality.Low, 1920, 1080));
            Assert.AreEqual(new Vector2Int(1280, 720), GameGraphics.TVSize(GraphicsQuality.Ultra, 1280, 720), "a 720 screen");
            Assert.AreEqual(new Vector2Int(1280, 720), GameGraphics.TVSize(GraphicsQuality.Ultra, 1920, 1080, 720), "AirPlay: a 720-line stream");
            Assert.AreEqual(new Vector2Int(1920, 1080), GameGraphics.TVSize(GraphicsQuality.Ultra, 1920, 1080, 1080), "cable: 1080");
        }

        [Test]
        public void ThePlayersChoiceWinsAndAutoFallsBackToTheTable()
        {
            var auto = GameGraphics.AutoFor(PhoneClass.Current);
            try
            {
                GameGraphics.Set("ultra"); Assert.AreEqual(GraphicsQuality.Ultra, GameGraphics.Quality); Assert.IsTrue(GameGraphics.FromApp);
                GameGraphics.Set("Low"); Assert.AreEqual(GraphicsQuality.Low, GameGraphics.Quality);
                GameGraphics.Set("auto"); Assert.AreEqual(auto, GameGraphics.Quality); Assert.IsFalse(GameGraphics.FromApp);
                GameGraphics.Set("medium"); GameGraphics.Set(null); Assert.AreEqual(auto, GameGraphics.Quality, "no preset sent: the table's");
                GameGraphics.Set("nonsense"); Assert.AreEqual(auto, GameGraphics.Quality);
                Assert.IsFalse(GameGraphics.Set("nonsense"), "the same preset again is no change");
            }
            finally { GameGraphics.Set(null); }
        }

        [Test]
        public void ApplyingAPresetRunsAtSixtyAndKeepsThePreset()
        {
            int fps = Application.targetFrameRate, vsync = QualitySettings.vSyncCount, aa = QualitySettings.antiAliasing;
            float shadow = QualitySettings.shadowDistance, lod = QualitySettings.lodBias;
            try
            {
                foreach (var name in new[] { "low", "medium", "high", "ultra" })
                    foreach (bool tv in new[] { false, true })
                    {
                        Application.targetFrameRate = 30; QualitySettings.vSyncCount = 1;
                        GameGraphics.Set(name);
                        var chosen = GameGraphics.Quality;
                        GameGraphics.Apply(tv);
                        Assert.AreEqual(60, Application.targetFrameRate, $"{name} {(tv ? "TV" : "phone")}");
                        Assert.AreEqual(0, QualitySettings.vSyncCount);
                        Assert.AreEqual(1, OnDemandRendering.renderFrameInterval, "every frame drawn");
                        Assert.AreEqual(chosen, GameGraphics.Quality, "applying never changes the preset");
                        Assert.AreEqual(GameGraphics.Effects(chosen), TennisQuality.Current);
                        Assert.AreEqual(TennisQuality.For(GameGraphics.Effects(chosen)).Msaa, QualitySettings.antiAliasing);
                    }
            }
            finally
            {
                GameGraphics.Set(null);
                Application.targetFrameRate = fps; QualitySettings.vSyncCount = vsync; QualitySettings.antiAliasing = aa;
                QualitySettings.shadowDistance = shadow; QualitySettings.lodBias = lod;
            }
        }

        [Test]
        public void NothingAdaptsThePictureMidGame()
        {
            // the 11-22/11-26 governors, ladders and the 120 Hz loop are gone for good
            var gone = new[] { "FramePace", "PacePolicy", "FrameWindow", "PhoneRate", "MenuFrameGovernor", "InputRate", "TVLinkPolicy", "TVLevels",
                "TennisFrameGovernor", "LuminousCoastFrameBudget" };
            var types = typeof(GameGraphics).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
            foreach (var name in gone) Assert.IsFalse(types.Contains(name), name + " is back");
            foreach (var name in new[] { "StepDown", "Ladder", "StepResolution", "StepThirty", "LeaveThirty", "BeginMenu", "MarkHeld" })
                Assert.IsNull(typeof(TennisQuality).GetMethod(name), "TennisQuality." + name + " is back");
        }
    }
}
