using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GolfArcade.Game
{
    /// One TV window (two seconds): what the phone saw of the TV picture (SportsTVLink.mm) and of its own loop (FrameWindow).
    public struct TVLinkWindow
    {
        public float Seconds;
        /// TV frames asked for; of those, how many waited more than 8 / 25 ms for a free surface, and the longest wait.
        public int Acquires, Waits8, Waits25; public float MaxWaitMs;
        /// TV frames shown, thrown away by the system, and skipped by the phone (the TV still held its surfaces).
        public int Shown, ThrownAway, Skipped;
        /// Gaps between shown TV frames: under 12, 12-20, 20-28, 28-40, 40-70, over 70 ms.
        public int[] Gaps;
        /// The phone's own loop: frames drawn, late, and heavy (its own work overran the slot). Heavy windows are FramePace's to judge.
        public int Frames, Late, Heavy;
        /// The TV's presented handlers fire (without them the gaps and the skipping are blind).
        public bool HandlersSeen;
        /// The app's network check: the TV's Wi-Fi drops out (TVLinkMonitor.swift).
        public bool NetworkUnstable;
        /// 0 nominal, 1 fair, 2 serious, 3 critical.
        public int Thermal;
        public int DrawRate;
    }

    /// The TV picture's levels, best first. Every level but the full one draws at a size other than the TV's screen, so Unity draws into
    /// its own buffer and the TV's surface is only asked for at present, which lets SportsTVLink.mm skip a frame the TV is not ready for
    /// instead of making the whole game wait. 60 frames a second holds through every level but the last: a steady 30 is the last resort.
    public static class TVLevels
    {
        public const int Full = 0, Guarded = 1, Light = 2, Lean = 3, Steady30 = 4, Count = 5;
        /// Drawn lines at each level on a 1080-line TV screen; on a 720-line screen, capped at 720.
        static readonly int[] Lines = { 1080, 1012, 900, 720, 720 };
        public static readonly string[] Names = { "full", "guarded", "light", "lean", "steady30" };
        /// A TV that needed this level (or lower) on a 1080-line stream streams 720 lines from its next connection (half the pixels to
        /// encode, send and decode); one that then holds the full level for `StreamUpAfter` seconds goes back to 1080 the time after.
        public const int StreamLeanFrom = Lean;
        public const float StreamDownAfter = 30f, StreamUpAfter = 120f;

        /// The drawing size for `level` on a screen of `screenW` x `screenH`.
        public static Vector2Int Size(int level, int screenW, int screenH)
        {
            level = Mathf.Clamp(level, 0, Count - 1);
            screenW = Mathf.Max(2, screenW); screenH = Mathf.Max(2, screenH);
            // 4K (or any screen over 1080 lines) is drawn at 1080 at most, as before
            int top = Mathf.Min(screenH, 1080);
            int lines = Mathf.Min(top, Lines[level]);
            // a guarded level must not land on the screen's own size (then there is no buffer of Unity's own to keep the TV from blocking):
            // 94 % of the screen's lines, or, where that would be under 720 (a 720-line stream), a little over the screen's (never under 720)
            if (level > Full && lines >= screenH)
                lines = Mathf.RoundToInt(screenH * .94f) >= PhoneClass.MinLines ? Mathf.RoundToInt(screenH * .94f) : Mathf.RoundToInt(screenH * 1.0625f);
            if (level == Full) lines = top;
            int width = Mathf.RoundToInt(lines * (float)screenW / screenH);
            return new Vector2Int(width & ~1, lines & ~1);
        }

        public static int Fps(int level, int sixty) => level >= Steady30 ? Mathf.Min(30, sixty) : sixty;
    }

    /// When to change levels (pure: EditMode tests drive it). A window is bad for the TV when the TV made the game wait, skipped,
    /// dropped or unevenly showed frames while the phone's own work was light. Heavy windows are the phone's (FramePace lowers its effects).
    ///
    /// - Down: the first bad window at the full level goes to guarded at once (cheap, and it turns on the skipping); further down needs two
    ///   bad windows in a row. Lean (720 lines at 60) to steady 30 needs three, and only for waits or skips: a TV whose Wi-Fi drops out
    ///   (NetworkUnstable) shows bursts at any frame rate, so its uneven gaps alone never cost the 60.
    /// - Up: after `UpAfter` calm seconds a level tries the one above. A try that fails within `ProbeSeconds` goes back and waits twice as
    ///   long next time (up to `MaxUpAfter`). From steady 30 the try back to 60 comes soonest.
    /// - Clock: uneven gaps with no waits, no skips and a calm loop look like the phone's clock beating against the TV's: the policy asks
    ///   once per TV connection to pace the loop by the TV (TryClock), and back (UndoClock) if the gaps got no better.
    public sealed class TVLinkPolicy
    {
        public enum Decision { Hold, Down, Up, TryClock, KeepClock, UndoClock }
        public const int BadPercent = 3, UnevenPercent = 5, LeanToThirtyWindows = 3;
        public const float ProbeSeconds = 10f, MaxUpAfter = 240f;
        static readonly float[] BaseUpAfter = { 0, 20, 30, 30, 15 };
        public int Level { get; private set; }
        public string Reason { get; private set; } = "";
        public bool ClockTried { get; private set; }
        public bool OnTVClock { get; private set; }
        readonly float[] upAfter = (float[])BaseUpAfter.Clone();
        int badWindows; float calm; float probing = -1; int probeFrom = -1;
        int clockWindows; float unevenBefore, unevenDuring;

        public TVLinkPolicy(int startLevel) { Level = Mathf.Clamp(startLevel, 0, TVLevels.Lean); }
        /// The same TV's picture moving on within a run (menu to match): the level it was at, 30 included.
        public static TVLinkPolicy Resume(int level) { var p = new TVLinkPolicy(0); p.Level = Mathf.Clamp(level, 0, TVLevels.Count - 1); return p; }

        public static float Uneven(in TVLinkWindow w, int drawRate)
        {
            if (w.Gaps == null || w.Gaps.Length < 6 || w.Shown <= 0) return 0;
            // at 60 a shown gap over 28 ms is a frame shown twice; at 30, over 40 ms
            int from = drawRate > 45 ? 3 : 4, late = 0;
            for (int i = from; i < w.Gaps.Length; i++) late += w.Gaps[i];
            return late / (float)w.Shown;
        }

        static bool Pct(int part, int whole, int percent) => whole > 0 && part * 100 >= whole * percent;

        /// The TV's reason a window was bad, or null. A heavy window is never the TV's.
        public static string Bad(in TVLinkWindow w, out bool waitsOrSkips)
        {
            waitsOrSkips = false;
            if (Pct(w.Heavy, w.Frames, BadPercent)) return null;
            int asked = Mathf.Max(1, w.Acquires + w.Skipped);
            if (w.Waits25 > 0 || Pct(w.Waits8, asked, BadPercent)) { waitsOrSkips = true; return "waits"; }
            if (Pct(w.Skipped, asked, BadPercent)) { waitsOrSkips = true; return "skips"; }
            // Shown-frame times are only real when some frames have one. An AirPlay screen reports none: every frame reads 0 there (the LG
            // UP7070 on 11-26: "shown 0 thrown 120" in every window while the picture was up), which is no timing, not every frame dropped.
            bool timed = w.HandlersSeen && w.Shown > 0;
            if (timed && Pct(w.ThrownAway, w.Shown + w.ThrownAway, BadPercent)) return "dropped";
            if (timed && Uneven(w, w.DrawRate) * 100 >= UnevenPercent) return w.NetworkUnstable ? "network" : "uneven";
            // no timings: the loop's own late frames are all there is to go on (a TV that made the game wait shows up here)
            if (!timed && Pct(w.Late, w.Frames, BadPercent)) return "late";
            return null;
        }

        public Decision Observe(in TVLinkWindow w)
        {
            // the phone's own work overran (FramePace and the phone's ladder act on it): not a calm window to try a better picture in
            if (Pct(w.Heavy, w.Frames, BadPercent)) { badWindows = 0; return Decision.Hold; }
            string reason = Bad(w, out bool hard);
            // a hot phone: a lighter picture keeps 60 (iOS itself caps the loop when critical)
            if (reason == null && w.Thermal >= 2 && Level < TVLevels.Light) { reason = "thermal"; hard = false; }
            bool bad = reason != null;

            if (OnTVClock && clockWindows < 3)
            {
                clockWindows++; unevenDuring += Uneven(w, w.DrawRate);
                if (clockWindows < 3) return Decision.Hold;
                OnTVClock = unevenDuring / 3 <= unevenBefore * .5f;
                if (OnTVClock) return Decision.KeepClock;
                return Decision.UndoClock;
            }

            if (probing >= 0)
            {
                if (bad)
                {
                    // the try failed: back where it held, and a longer wait before the next try
                    Level = probeFrom; probing = -1; badWindows = 0; calm = 0;
                    upAfter[Level] = Mathf.Min(MaxUpAfter, Mathf.Max(upAfter[Level], 10) * 2);
                    Reason = "try failed: " + reason;
                    return Decision.Down;
                }
                probing += w.Seconds;
                if (probing >= ProbeSeconds) { probing = -1; upAfter[probeFrom] = BaseUpAfter[probeFrom]; }
            }

            if (!bad)
            {
                badWindows = 0; calm += w.Seconds;
                if (Level > TVLevels.Full && probing < 0 && calm >= upAfter[Level] && w.Thermal < 2)
                {
                    probeFrom = Level; Level--; probing = 0; calm = 0; Reason = "trying " + TVLevels.Names[Level];
                    return Decision.Up;
                }
                return Decision.Hold;
            }

            calm = 0; badWindows++;
            if (reason == "uneven" && !ClockTried && !hard && !Pct(w.Late, w.Frames, BadPercent))
            {
                ClockTried = true; OnTVClock = true; clockWindows = 0; unevenDuring = 0; unevenBefore = Uneven(w, w.DrawRate);
                Reason = "uneven: trying the TV's clock";
                return Decision.TryClock;
            }
            if (Level == TVLevels.Full) { Level = TVLevels.Guarded; badWindows = 0; Reason = reason; return Decision.Down; }
            if (Level >= TVLevels.Steady30) return Decision.Hold;
            if (Level == TVLevels.Lean)
            {
                // 30 is the last resort: only for a TV that keeps making the game wait or skip at 720 lines
                if (!hard || badWindows < LeanToThirtyWindows) return Decision.Hold;
            }
            else if (badWindows < 2) return Decision.Hold;
            Level++; badWindows = 0; Reason = reason;
            return Decision.Down;
        }
    }

    /// The TV picture, kept as good as each TV allows (2026-11-26: "trying our best to stay at 60 fps, thats the key. 30fps should be last
    /// resort", "make sure every single reason an airplay connection would struggle is covered"). NativeSportsSession attaches it when a
    /// match or the menu moves to a TV and ticks it every frame; it reads SportsTVLink.mm every two seconds, moves between TVLevels by
    /// TVLinkPolicy, and remembers per TV which level held, so the next connection starts there (never at 30).
    /// Off with the launch flag `-sportsTVLink NO`: then a TV is 1080p60 as before.
    public static class TVLink
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SportsTVLinkRead(float[] values, int count);
        [DllImport("__Internal")] static extern string SportsTVLinkName(out int kind);
        [DllImport("__Internal")] static extern int SportsTVLinkEnabled();
        [DllImport("__Internal")] static extern int SportsTVLinkClock(int tv);
        [DllImport("__Internal")] static extern void SportsTVLinkSetLines(int lines);
#else
        static int SportsTVLinkRead(float[] values, int count) => 0;
        static string SportsTVLinkName(out int kind) { kind = 0; return "Editor"; }
        static int SportsTVLinkEnabled() => 1;
        static int SportsTVLinkClock(int tv) => 0;
        static void SportsTVLinkSetLines(int lines) { }
#endif
        const string Key = "tvlink.v1.";
        public const float WindowSeconds = 2f, AttachSettle = 4f, ChangeSettle = 3f;

        /// The game's loop rate on the TV: 60, or the TV's own rate when it reports less (50 Hz sets), or 30 at the last level.
        public static int TargetFps => GolfArcade.Tennis.TennisQuality.CapFps(Attached ? TVLevels.Fps(EffectiveLevel, sixty) : 60);
        public static bool Attached { get; private set; }
        public static int Level => Attached ? EffectiveLevel : 0;
        /// 11-26: the level the phone's own work needs (its chip's start plus the resolution steps the phone's ladder took, TennisQuality),
        /// never past lean (720 lines). The TV picture is the lower of that and the TV's own level.
        public static int PhoneFloorLevel => Mathf.Min(TVLevels.Lean, ChipStartLevel(PhoneClass.Current) + GolfArcade.Tennis.TennisQuality.ResolutionSteps);
        static int EffectiveLevel => Mathf.Max(policy.Level, PhoneFloorLevel);
        public static int ChipStartLevel(Chip chip) => PhoneClass.StartLines(chip) switch { >= 1080 => TVLevels.Full, >= 900 => TVLevels.Guarded, >= 810 => TVLevels.Light, _ => TVLevels.Lean };
        /// The phone's ladder can still lower the TV's drawing size.
        public static bool CanLowerForPhone => Attached && EffectiveLevel < TVLevels.Lean;
        public static int DrawnLines => drawnLines;
        /// The phone's ladder moved (resolution or 30 fps): the TV picture follows.
        public static void Refresh() { if (Attached && display >= 0 && display < Display.displays.Length) Apply("phone"); }
        public static string TVName { get; private set; } = "";
        /// "airplay", "cable" or "unknown".
        public static string Kind { get; private set; } = "unknown";
        /// Each level change and each summary, for the app ("level|reason|fps|drawn lines|stream lines|tv name").
        public static Action<string> OnReport;

        static TVLinkPolicy policy = new TVLinkPolicy(0);
        static readonly float[] native = new float[19];
        static readonly FrameWindow loop = new FrameWindow(AttachSettle);
        static int display = -1, sixty = 60, streamLines = 1080, bestHeld;
        static float settle, elapsed, heldFor, summaryAt;
        static bool networkUnstable;
        static int acquires, waits8, waits25, shown, thrownAway, skipped; static float maxWait; static readonly int[] gaps = new int[6];
        static bool handlers; static int thermal;

        static string Slot(string name) => Key + (string.IsNullOrEmpty(name) ? "screen" : name.Replace('|', '/'));

        /// Before the TV's screen is set up (SportsPrepareExternalDisplay): a TV that needed the lean level last time streams 720 lines.
        public static void BeforePrepare()
        {
            if (SportsTVLinkEnabled() == 0) { SportsTVLinkSetLines(1080); return; }
            string name = SportsTVLinkName(out _);
            streamLines = PlayerPrefs.GetInt(Slot(name) + ".lines", 1080) == 720 ? 720 : 1080;
            SportsTVLinkSetLines(streamLines);
        }

        /// The picture is on display `index` (a TV) from now on.
        public static void Attach(int index)
        {
            var d = Display.displays[index];
            if (SportsTVLinkEnabled() == 0)
            {
                Attached = false; display = index;
                var plain = TVLevels.Size(TVLevels.Full, d.systemWidth, d.systemHeight);
                if (plain.y < d.systemHeight) d.SetRenderingResolution(plain.x, plain.y);
                return;
            }
            // set up again while already on a TV (the menu moving into a match, a match into the next): the same TV carries on
            if (Attached) { liveName = TVName; liveLevel = policy.Level; }
            TVName = SportsTVLinkName(out int kind) ?? "";
            Kind = kind == 1 ? "airplay" : kind == 2 ? "cable" : "unknown";
            int held = PlayerPrefs.GetInt(Slot(TVName), 0);
            // the same TV again in this run (the menu moving into a match): carry on at the level it was at; otherwise the remembered
            // level, but never 30 at the start of a connection: every connection gets to try 60 first
            policy = TVName == liveName && liveLevel >= 0 ? TVLinkPolicy.Resume(liveLevel) : new TVLinkPolicy(Mathf.Min(held, TVLevels.Lean));
            bestHeld = held;
            display = index; Attached = true; networkUnstable = false; handlers = false; streamHeld = 0;
            streamLines = d.systemHeight <= 720 ? 720 : 1080;
            settle = AttachSettle; elapsed = 0; heldFor = 0; summaryAt = 0; Clear();
            loop.Restart(AttachSettle);
            sixty = 60;
            if (SportsTVLinkRead(native, native.Length) >= 19 && native[16] >= 24 && native[16] < 59) sixty = Mathf.RoundToInt(native[16]);
            Clear();
            Apply("attach");
        }

        /// The picture is back on the phone.
        public static void Detach()
        {
            if (Attached) { liveName = TVName; liveLevel = policy.Level; }
            if (Attached && policy.OnTVClock) SportsTVLinkClock(0);
            Attached = false; display = -1;
        }
        static string liveName; static int liveLevel = -1;

        /// The app's network check (TVLinkMonitor.swift): the TV's Wi-Fi keeps dropping out.
        public static void SetNetwork(bool unstable)
        {
            if (networkUnstable == unstable) return;
            networkUnstable = unstable;
            Debug.Log($"[TVLink] network to the TV: {(unstable ? "drops out" : "steady")}");
        }

        /// Every frame while a match or the menu is up.
        public static void Tick()
        {
            if (!Attached) return;
            if (display < 0 || display >= Display.displays.Length) { Detach(); return; }   // the TV went away without a hand-back
            float dt = Time.unscaledDeltaTime;
            int drawRate = Mathf.Max(1, Application.targetFrameRate / Mathf.Max(1, UnityEngine.Rendering.OnDemandRendering.renderFrameInterval));
            if (loop.Tick(dt, drawRate, out var own)) { lastOwn = own; ownReady = true; }
            if (Time.timeScale == 0) { settle = Mathf.Max(settle, 1); }
            elapsed += dt;
            if (elapsed < WindowSeconds) return;
            float seconds = elapsed; elapsed = 0;
            Accumulate();
            if (settle > 0) { settle -= seconds; Clear(); ownReady = false; return; }
            var w = new TVLinkWindow
            {
                Seconds = seconds, Acquires = acquires, Waits8 = waits8, Waits25 = waits25, MaxWaitMs = maxWait,
                Shown = shown, ThrownAway = thrownAway, Skipped = skipped, Gaps = (int[])gaps.Clone(),
                Frames = ownReady ? lastOwn.Frames : 0, Late = ownReady ? lastOwn.Late : 0, Heavy = ownReady ? lastOwn.Heavy : 0,
                HandlersSeen = handlers, NetworkUnstable = networkUnstable, Thermal = thermal, DrawRate = drawRate,
            };
            Clear(); ownReady = false;
            Judge(w);
        }
        static FrameWindowResult lastOwn; static bool ownReady;

        static void Judge(in TVLinkWindow w)
        {
            int before = policy.Level;
            var decision = policy.Observe(w);
            string line = $"shown {w.Shown} thrown {w.ThrownAway} skipped {w.Skipped} waits {w.Waits8}/{w.Waits25} (max {w.MaxWaitMs:0} ms) gaps {string.Join(",", w.Gaps)} loop {w.Late}/{w.Frames} late {w.Heavy} heavy net {(w.NetworkUnstable ? "drops" : "ok")} heat {w.Thermal}";
            switch (decision)
            {
                case TVLinkPolicy.Decision.TryClock:
                    if (SportsTVLinkClock(1) == 0) Debug.Log("[TVLink] TV clock not available");
                    Report("clock-try", line); return;
                case TVLinkPolicy.Decision.KeepClock: Report("clock-kept", line); return;
                case TVLinkPolicy.Decision.UndoClock: SportsTVLinkClock(0); Report("clock-undone", line); return;
                case TVLinkPolicy.Decision.Down:
                case TVLinkPolicy.Decision.Up:
                    if (policy.Level != before) { heldFor = 0; Apply(policy.Reason); }   // (the TV's own level; the phone's floor still applies)
                    Debug.Log($"[TVLink] {TVLevels.Names[before]} -> {TVLevels.Names[policy.Level]} ({policy.Reason}): {line}");
                    return;
            }
            heldFor += w.Seconds;
            // the stream size for this TV's next connection
            bool lean = policy.Level >= TVLevels.StreamLeanFrom, full = policy.Level == TVLevels.Full;
            streamHeld = (streamLines == 1080 && lean) || (streamLines == 720 && full) ? streamHeld + w.Seconds : 0;
            if (streamLines == 1080 && lean && streamHeld >= TVLevels.StreamDownAfter) RememberStream(720);
            if (streamLines == 720 && full && streamHeld >= TVLevels.StreamUpAfter) RememberStream(1080);
            // a level that held a minute is remembered for this TV (the best one: a lower level that held does not undo a better one)
            if (heldFor >= 60 && (policy.Level < bestHeld || !PlayerPrefs.HasKey(Slot(TVName))))
            {
                bestHeld = policy.Level; PlayerPrefs.SetInt(Slot(TVName), bestHeld); PlayerPrefs.Save();
                Debug.Log($"[TVLink] {TVName}: {TVLevels.Names[bestHeld]} holds, remembered");
            }
            else if (heldFor >= 120 && policy.Level > bestHeld)
            {
                // a TV that needs more help than it used to (a new spot, worse Wi-Fi): remember that too, after two minutes
                bestHeld = policy.Level; PlayerPrefs.SetInt(Slot(TVName), bestHeld); PlayerPrefs.Save(); heldFor = 0;
            }
            if ((summaryAt += w.Seconds) >= 10) { summaryAt = 0; Debug.Log($"[TVLink] {TVLevels.Names[EffectiveLevel]} {TargetFps} fps: {line}"); }
        }

        static float streamHeld;
        static void RememberStream(int lines)
        {
            string key = Slot(TVName) + ".lines";
            streamHeld = 0;
            if (PlayerPrefs.GetInt(key, 1080) == lines) return;
            PlayerPrefs.SetInt(key, lines); PlayerPrefs.Save();
            Debug.Log($"[TVLink] {TVName}: streams {lines} lines from its next connection");
        }

        static void Apply(string reason)
        {
            var d = Display.displays[display];
            var size = TVLevels.Size(EffectiveLevel, d.systemWidth, d.systemHeight);
            if (d.renderingWidth != size.x || d.renderingHeight != size.y) d.SetRenderingResolution(size.x, size.y);
            int fps = TargetFps;
            if (fps != 60) InputRate.Stop();
            if (!InputRate.Fast) Application.targetFrameRate = fps;
            settle = Mathf.Max(settle, ChangeSettle); loop.Restart(ChangeSettle);
            drawnLines = size.y;
            Report(reason, $"{size.x}x{size.y} on a {d.systemWidth}x{d.systemHeight} screen");
        }

        static int drawnLines = 1080;
        static void Report(string reason, string detail)
        {
            string message = $"{TVLevels.Names[EffectiveLevel]}|{reason}|{TargetFps}|{drawnLines}|{streamLines}|{Kind}|{TVName}";
            Debug.Log($"[TVLink] {message}: {detail}");
            OnReport?.Invoke(message);
        }

        static void Accumulate()
        {
            if (SportsTVLinkRead(native, native.Length) < 19) return;
            acquires += (int)native[0]; waits8 += (int)native[1]; waits25 += (int)native[2]; maxWait = Mathf.Max(maxWait, native[3]);
            shown += (int)native[4]; thrownAway += (int)native[5]; skipped += (int)native[6];
            for (int i = 0; i < 6; i++) gaps[i] += (int)native[8 + i];
            handlers |= native[14] > 0; thermal = (int)native[17];
        }

        static void Clear()
        {
            acquires = waits8 = waits25 = shown = thrownAway = skipped = 0; maxWait = 0;
            Array.Clear(gaps, 0, gaps.Length);
        }
    }
}
