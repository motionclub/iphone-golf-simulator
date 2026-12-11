using UnityEngine;
using UnityEngine.Rendering;
using GolfArcade.Tennis;

namespace GolfArcade.Game
{
    /// Settings → Graphics → Quality. Each preset is a drawing size (lines across the short side of the phone's screen, or the TV's height)
    /// and an effects tier (TennisQuality.Settings).
    public enum GraphicsQuality { Low = 0, Medium = 1, High = 2, Ultra = 3 }

    /// The game's picture, fixed for as long as it is shown (2026-11-30, Adnan: "Game fps optimization works terrible, game skips a lot.
    /// Reverse what we did to this, just have fps and quality settings in game, we auto set it once someone loads in and they can change it
    /// themselves, should always be 60fps no matter what and try our best to be at 1080p 60 fps").
    ///
    /// Nothing here measures frames or adapts mid-game. The app (GraphicsSettings.swift) picks the preset from the phone's model the first
    /// time and sends it with every menu and match load, and again when the player changes it in Settings; the player's own choice persists
    /// and wins. When no preset arrives (the Editor, a bench run, an older app), the same table picks one here (AutoFor).
    /// The frame rate is 60 on the phone's own screen, in handheld play and on a TV.
    public static class GameGraphics
    {
        public const int Fps = 60;

        public static GraphicsQuality Quality { get; private set; } = AutoFor(PhoneClass.Current);
        /// True once the app has said which preset to use (otherwise the phone-model table's).
        public static bool FromApp { get; private set; }

        /// Lines drawn across the short side (phone) or the height (TV) for `quality`; never more than the screen has.
        public static int Lines(GraphicsQuality quality) => quality switch
        {
            GraphicsQuality.Low => 720,
            GraphicsQuality.Medium => 900,
            _ => 1080,
        };

        public static TennisQuality.Tier Effects(GraphicsQuality quality) => quality switch
        {
            GraphicsQuality.Low => TennisQuality.Tier.Low,
            GraphicsQuality.Ultra => TennisQuality.Tier.High,
            _ => TennisQuality.Tier.Standard,
        };

        /// The first-load pick, by chip (PhoneClass.GpuShare: the chip's GPU against the A19 Pro's, whose iPhone 17 Pro Max measured bowling
        /// at 14.9 of its 16.7 ms at 1080 lines with the full effects). Each phone gets the best preset projected to stay inside a 60 fps
        /// frame in the heaviest sport. Keep in step with GraphicsSettings.swift's `autoQuality` (GraphicsSettingsTests checks the same rows).
        public static GraphicsQuality AutoFor(Chip chip)
        {
            if (chip == Chip.Unknown) return GraphicsQuality.High;          // the Editor, the simulator, a Mac
            float share = PhoneClass.GpuShare(chip);
            if (share >= .95f) return GraphicsQuality.Ultra;                 // A19 Pro (17 Pro, 17 Pro Max) and newer
            if (share >= .7f) return GraphicsQuality.High;                   // A18 Pro (16 Pro), A19 (17), A19 Pro 5-core (Air)
            if (share >= .5f) return GraphicsQuality.Medium;                 // A16 (14 Pro, 15), A17 Pro (15 Pro), A18 (16)
            return GraphicsQuality.Low;                                       // A18 4-core (16e), A15 (13, 14) and older
        }

        public static bool TryParse(string name, out GraphicsQuality quality)
        {
            quality = GraphicsQuality.High;
            if (string.IsNullOrEmpty(name) || name == "auto") return false;
            return System.Enum.TryParse(name, true, out quality) && System.Enum.IsDefined(typeof(GraphicsQuality), quality);
        }

        /// The preset the app sent ("low", "medium", "high", "ultra"; "" or "auto": the phone-model table's). Returns whether it changed.
        public static bool Set(string name)
        {
            var before = Quality;
            if (TryParse(name, out var chosen)) { Quality = chosen; FromApp = true; }
            else { Quality = AutoFor(PhoneClass.Current); FromApp = false; }
            return Quality != before;
        }

        /// Pure (tests): the 3D's render scale on a phone screen whose short side is `panelLines`.
        public static float PhoneRenderScale(GraphicsQuality quality, int panelLines) =>
            panelLines <= 0 ? 1f : Mathf.Min(1f, Mathf.Min(panelLines, Lines(quality)) / (float)panelLines);

        /// Pure (tests): the TV's drawing size for `quality` on a screen of `screenW` x `screenH` (4K is drawn at 1080 at most).
        /// `streamLines`: the most the TV link carries (720 over AirPlay since 12-10, 1080 on a cable).
        public static Vector2Int TVSize(GraphicsQuality quality, int screenW, int screenH, int streamLines = 1080)
        {
            screenW = Mathf.Max(2, screenW); screenH = Mathf.Max(2, screenH);
            int lines = Mathf.Min(screenH, Mathf.Min(Mathf.Clamp(streamLines, 720, 1080), Lines(quality)));
            int width = Mathf.RoundToInt(lines * (float)screenW / screenH);
            return new Vector2Int(width & ~1, lines & ~1);
        }

        /// The whole picture for the screen it is about to be drawn on: effects, the frame rate and (phone) the render scale; a TV's drawing
        /// size is TVLink's. Called when a menu or match loads, when the picture moves between the phone and a TV, and when the player
        /// changes the preset. Never from a frame measurement.
        public static void Apply(bool external)
        {
            TennisQuality.Apply(Effects(Quality));
            GolfArcade.Bowling.BowlingLaneMirror.Divisor = Quality == GraphicsQuality.Low ? 4 : 2;
            Application.targetFrameRate = Fps;
            QualitySettings.vSyncCount = 0;
            OnDemandRendering.renderFrameInterval = 1;
            TennisQuality.FitScreen(external);
            if (external) TVLink.Refresh();
        }

        public static string Describe(bool external)
        {
            int lines = external && TVLink.Attached ? TVLink.DrawnLines : Mathf.Min(Mathf.Min(Screen.width, Screen.height), Lines(Quality));
            return $"{Quality} ({(FromApp ? "app" : "auto")}), {lines} lines, {Fps} fps, effects {Effects(Quality)}, {(external ? "TV" : "phone")}";
        }
    }

    /// Test flags for a fast phone (11-26): `-sportsLoadMs 25` spends that long on the main thread every frame (a slow CPU);
    /// `-sportsGpuLoad 1.8` draws the 3D at that many times its size (a slow GPU).
    public sealed class LoadTest : MonoBehaviour
    {
        public static float GpuScale { get; private set; } = 1f;
        static float burnMs;
        public static void Install(GameObject host)
        {
            if (float.TryParse(PhoneClass.Flag("sportsLoadMs"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ms) && ms > 0)
                burnMs = Mathf.Min(ms, 80);
            if (float.TryParse(PhoneClass.Flag("sportsGpuLoad"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gpu) && gpu > 1)
                GpuScale = Mathf.Min(gpu, 2f);
            if (burnMs > 0 && !host.GetComponent<LoadTest>()) host.AddComponent<LoadTest>();
            if (burnMs > 0 || GpuScale > 1) Debug.Log($"[LoadTest] {burnMs:0} ms main-thread load, GPU x{GpuScale:0.0}");
        }
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        void Update() { clock.Restart(); while (clock.Elapsed.TotalMilliseconds < burnMs) { } }
    }
}
