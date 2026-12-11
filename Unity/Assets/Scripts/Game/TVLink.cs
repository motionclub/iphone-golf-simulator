using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GolfArcade.Game
{
    /// The TV picture: drawn at the Graphics preset's size (1080 lines at High and Ultra, never more: a 4K TV streams 1080) at 60 fps, set
    /// when the picture moves to a TV or the player changes the preset, and never changed by what the frames do.
    ///
    /// 2026-11-30 (Adnan: "Game fps optimization works terrible, game skips a lot. Reverse what we did"): the 11-26 TV link's levels, its
    /// frame skipping, its 720-line stream, its switch to the TV's clock, its per-TV memory and its steady 30 are gone. What is left of
    /// SportsTVLink.mm only measures: every 10 s the log says how long the game waited for the TV's surfaces, for a device run to read.
    public static class TVLink
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SportsTVLinkRead(float[] values, int count);
        [DllImport("__Internal")] static extern string SportsTVLinkName(out int kind);
        [DllImport("__Internal")] static extern int SportsTVStreamLines();
#else
        static int SportsTVStreamLines() => 1080;
        static int SportsTVLinkRead(float[] values, int count) => 0;
        static string SportsTVLinkName(out int kind) { kind = 0; return "Editor"; }
#endif
        public const float SummarySeconds = 10f;

        public static bool Attached { get; private set; }
        public static int DrawnLines { get; private set; } = 1080;
        public static string TVName { get; private set; } = "";
        /// "airplay", "cable" or "unknown".
        public static string Kind { get; private set; } = "unknown";
        /// Each attach and preset change, for the app's log ("quality|reason|fps|drawn lines|kind|tv name").
        public static Action<string> OnReport;

        static int display = -1;
        static float elapsed;
        static readonly float[] native = new float[19];

        /// The picture is on display `index` (a TV) from now on.
        public static void Attach(int index)
        {
            display = index; Attached = true; elapsed = 0;
            TVName = SportsTVLinkName(out int kind) ?? "";
            Kind = kind == 1 ? "airplay" : kind == 2 ? "cable" : "unknown";
            SportsTVLinkRead(native, native.Length);   // (counters start from this attach)
            Apply("attach");
        }

        /// The player changed the preset while the picture is on the TV.
        public static void Refresh() { if (Attached && display >= 0 && display < Display.displays.Length) Apply("preset"); }

        /// The picture is back on the phone.
        public static void Detach() { Attached = false; display = -1; }

        static void Apply(string reason)
        {
            var d = Display.displays[display];
            // 12-10: over AirPlay the stream is 720 lines (SportsUnityAppController.mm); drawn at the stream's size even if the receiver
            // offered no 720 mode, so the GPU is not drawing lines the stream throws away.
            var size = GameGraphics.TVSize(GameGraphics.Quality, d.systemWidth, d.systemHeight, SportsTVStreamLines());
            if (d.renderingWidth != size.x || d.renderingHeight != size.y) d.SetRenderingResolution(size.x, size.y);
            Application.targetFrameRate = GameGraphics.Fps;
            DrawnLines = size.y;
            string message = $"{GameGraphics.Quality}|{reason}|{GameGraphics.Fps}|{size.y}|{Kind}|{TVName}";
            Debug.Log($"[TVLink] {message}: {size.x}x{size.y} on a {d.systemWidth}x{d.systemHeight} screen");
            OnReport?.Invoke(message);
        }

        /// Every frame while a match or the menu is up: only a log line every 10 s. Nothing here changes the picture.
        public static void Tick()
        {
            if (!Attached) return;
            if (display < 0 || display >= Display.displays.Length) { Detach(); return; }   // the TV went away without a hand-back
            if ((elapsed += Time.unscaledDeltaTime) < SummarySeconds) return;
            elapsed = 0;
            if (SportsTVLinkRead(native, native.Length) < 19) return;
            string stats = $"{GameGraphics.Quality} {DrawnLines} lines {GameGraphics.Fps} fps: TV frames {native[0]:0}, waits >8 ms {native[1]:0}, >25 ms {native[2]:0} (max {native[3]:0} ms), shown {native[4]:0}, thrown {native[5]:0}, gap {native[7]:0.0} ms [<12 {native[8]:0}, 12-20 {native[9]:0}, 20-28 {native[10]:0}, 28-40 {native[11]:0}, 40-70 {native[12]:0}, 70+ {native[13]:0}], in flight {native[15]:0}, TV max {native[16]:0} fps, heat {native[17]:0}";
            Debug.Log("[TVLink] " + stats);
            // 12-10: also in the phone's SportsDiagnostics.log (TVLinkMonitor), so a TV playtest leaves the stream's frame gaps behind.
            OnReport?.Invoke("stats " + stats);
        }
    }
}
