using UnityEngine;
using UnityEngine.Rendering;
using GolfArcade.Tennis;

namespace GolfArcade.Game
{
    /// One judging window: drawn frames, how many reached the screen late, and how many were heavy (their own work overran the slot).
    public struct FrameWindowResult
    {
        public int Frames, Late, Heavy, DrawRate;
        public bool TimingKnown;
        public float Seconds;
        /// 11-26: the frames' own work on average (ms, the larger of the main thread less its present wait and the GPU), and of the heavy
        /// frames how many the GPU held back and how many the CPU (the ladder skips the GPU-only steps for a CPU-bound phone).
        public float WorkMs;
        public int HeavyGpu, HeavyCpu;
        public bool CpuBound => HeavyCpu > HeavyGpu;
    }

    /// Counts drawn frames over `Seconds`. Late: the gap since the last drawn frame overran its slot by a quarter. Heavy: the frame's own work
    /// (the main thread less its wait for the present, or the GPU) took longer than the slot (FrameTimingManager; Player Settings → Frame
    /// Timing Stats). On a TV a frame can be late without being heavy: AirPlay took the picture late. A lower picture cannot cure that, so on a
    /// TV only heavy frames count against the picture (PacePolicy).
    public sealed class FrameWindow
    {
        public const float Seconds = 2f, LateFactor = 1.25f;
        /// Seconds of drawn frames still to pass before counting (loading, and after a change, when frame times are not representative).
        public float Settle;
        float sinceDrawn, elapsed; int frames, late, heavy, heavyGpu, heavyCpu, worked; double workSum; ulong lastStamp; bool timingSeen;
        readonly FrameTiming[] timing = new FrameTiming[1];

        public FrameWindow(float settle) { Settle = settle; }

        public void Reset() { sinceDrawn = elapsed = 0; frames = late = heavy = heavyGpu = heavyCpu = worked = 0; workSum = 0; }

        /// A pause (timeScale 0) or a loop-rate change: the window starts again, after `settle` seconds of grace.
        public void Restart(float settle) { Reset(); Settle = Mathf.Max(Settle, settle); }

        /// Every Update. True, with `result`, when a window is complete.
        public bool Tick(float unscaledDelta, int drawRate, out FrameWindowResult result)
        {
            result = default;
            sinceDrawn += unscaledDelta;
            if (!OnDemandRendering.willCurrentFrameRender) return false;
            float dt = sinceDrawn; sinceDrawn = 0;
            float slot = 1f / Mathf.Max(1, drawRate);
            bool isHeavy = Heavy(slot * 1000.0);
            if (Settle > 0) { Settle -= dt; return false; }
            frames++; if (dt > slot * LateFactor) late++;
            if (isHeavy) heavy++;
            elapsed += dt;
            if (elapsed < Seconds) return false;
            result = new FrameWindowResult { Frames = frames, Late = late, Heavy = heavy, DrawRate = drawRate, TimingKnown = timingSeen, Seconds = elapsed,
                WorkMs = worked > 0 ? (float)(workSum / worked) : 0, HeavyGpu = heavyGpu, HeavyCpu = heavyCpu };
            Reset();
            return true;
        }

        /// The newest finished frame's own work against `slotMs` (frame timings arrive a few frames late; each frame is judged once).
        bool Heavy(double slotMs)
        {
            if (!FrameTimingManager.IsFeatureEnabled()) return false;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) == 0) return false;
            var t = timing[0];
            if (t.frameStartTimestamp == lastStamp || t.cpuMainThreadFrameTime <= 0) return false;
            lastStamp = t.frameStartTimestamp; timingSeen = true;
            double cpu = t.cpuMainThreadFrameTime - t.cpuMainThreadPresentWaitTime, gpu = t.gpuFrameTime;
            double work = System.Math.Max(cpu, gpu);
            if (Settle <= 0) { workSum += work; worked++; }
            if (work <= slotMs) return false;
            if (Settle <= 0) { if (gpu >= cpu) heavyGpu++; else heavyCpu++; }
            return true;
        }
    }

    /// When to act on late frames (2026-11-22, "a smooth gaming experience consistent for everyone"). A window is bad when 2 % of its frames
    /// are late (was 10 %, which let about six judders a second through for good); two bad windows in a row act, so one hitch (a load, a
    /// first-time effect) never lowers the picture. On a TV with frame timings, late frames count only when the phone's own work was heavy
    /// too; without timings a TV keeps the old 10 % rule (a late TV frame may be AirPlay's, not ours). Above 60 (a ProMotion phone at 120)
    /// the first action is the drop to 60, then the picture steps.
    public sealed class PacePolicy
    {
        public const int BadPercent = 2, BlindTvPercent = 10, WindowsToAct = 2;
        public enum Decision { Hold, DropRate, StepDown }
        int badWindows;
        /// Windows whose late frames were not the phone's doing (TV: the picture reached AirPlay late).
        public int Stalls { get; private set; }

        public static bool Bad(in FrameWindowResult w, bool tv)
        {
            if (w.Frames <= 0) return false;
            bool late = w.Late * 100 >= w.Frames * BadPercent;
            if (!tv) return late;
            if (!w.TimingKnown) return w.Late * 100 >= w.Frames * BlindTvPercent;
            return late && w.Heavy * 100 >= w.Frames * BadPercent;
        }

        public Decision Observe(in FrameWindowResult w, bool tv)
        {
            bool bad = Bad(w, tv);
            if (!bad && tv && w.TimingKnown && w.Late * 100 >= w.Frames * BadPercent) Stalls++;
            badWindows = bad ? badWindows + 1 : 0;
            if (badWindows < WindowsToAct) return Decision.Hold;
            badWindows = 0;
            return w.DrawRate > 60 ? Decision.DropRate : Decision.StepDown;
        }

        public void Reset() => badWindows = 0;
    }

    /// The one frame governor at work (tennis, golf's Luminous Coast, bowling): whichever registers first acts, so two never step twice.
    public static class FramePace
    {
        static Object owner;
        static float lastStallLog = -100;
        /// 11-26: the try back up from 30 fps: after `thirtyUpAfter` calm seconds whose frames took under `ThirtyHeadroomMs`.
        public const float ThirtyHeadroomMs = 12f, BaseThirtyUpAfter = 20f, MaxThirtyUpAfter = 160f, ThirtyProbe = 10f;
        static float atThirtyCalm, thirtyUpAfter = BaseThirtyUpAfter, leftThirtyAt = -100;
        static bool floorReported;
        /// A phone that cannot hold 30 fps even at 720 lines with every effect off (NativeSportsSession sends it to the app's log).
        public static System.Action<string> OnFloor;
        /// Each ladder step and each try back up (the app's diagnostics log).
        public static System.Action<string> OnStep;

        /// A governor that is not judging lets go, so another one can (the menu's lives on through every match).
        public static void Release(Object self) { if (owner == self) owner = null; }

        /// A new match or menu: the frame-rate ladder's tries and its floor report start again.
        public static void NewSession() { atThirtyCalm = 0; thirtyUpAfter = BaseThirtyUpAfter; leftThirtyAt = -100; floorReported = false; }

        public static string Describe()
        {
            int panel = Mathf.Min(Screen.width, Screen.height);
            string lines = NativeSportsSession.OnTV && TVLink.Attached ? $"TV {TVLink.DrawnLines} lines" : $"{TennisQuality.PhoneDrawnLines(panel)} lines";
            return $"{lines}, {Application.targetFrameRate} fps, effects -{TennisQuality.Reductions}, resolution -{TennisQuality.ResolutionSteps}{(TennisQuality.Thirty ? ", 30 fps floor" : "")}";
        }

        /// The ladder changed the frame rate or the TV's drawing size: apply it (TV: the TV link; phone: 30, or back to 60).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { TennisQuality.Changed -= ApplyLadder; TennisQuality.Changed += ApplyLadder; }
        static void ApplyLadder()
        {
            if (TennisQuality.Thirty) InputRate.Stop();
            if (NativeSportsSession.OnTV && TVLink.Attached) { TVLink.Refresh(); return; }
            if (TennisQuality.Thirty) Application.targetFrameRate = PhoneClass.MinFps;
            else if (Application.targetFrameRate < 60) Application.targetFrameRate = 60;
        }

        /// Every Update of a governor. `calm` counts seconds without a bad window (a minute marks the level as one this phone holds).
        public static void Govern(Object self, FrameWindow window, PacePolicy policy, ref float calm, ref int generation, string who, bool menu = false)
        {
            // (a match's governor judges the match, the menu's the menu: golf's scene also sits behind the menu at boot, and a loading stall
            // is not the phone's level. One that is not judging lets go, so the other can.)
            bool judging = menu ? NativeSportsSession.MenuUp : !NativeSportsSession.Embedded || NativeSportsSession.InMatch;
            if (!judging) { Release(self); window.Restart(1); policy.Reset(); return; }
            if (owner && owner != self) return;
            owner = self;
            if (Time.timeScale == 0) { window.Restart(1); policy.Reset(); return; }
            if (generation != InputRate.Generation) { generation = InputRate.Generation; window.Restart(1); policy.Reset(); }
            int drawRate = Mathf.Max(1, Application.targetFrameRate / Mathf.Max(1, OnDemandRendering.renderFrameInterval));
            if (!window.Tick(Time.unscaledDeltaTime, drawRate, out var w)) return;
            bool tv = NativeSportsSession.OnTV;
            int stalls = policy.Stalls;
            switch (policy.Observe(w, tv))
            {
                case PacePolicy.Decision.DropRate:
                    // the phone's own screen at 120 that cannot hold it: 60 for the rest of the match, and the next few launches of the sport
                    InputRate.Stop(); OnDemandRendering.renderFrameInterval = 1; Application.targetFrameRate = 60; PhoneRate.Dropped();
                    window.Restart(4); calm = 0;
                    Debug.Log($"[FramePace] {who}: {w.Late}/{w.Frames} late, {w.Heavy} heavy at {w.DrawRate} fps: 60 fps from now on");
                    return;
                case PacePolicy.Decision.StepDown:
                    bool wasThirty = TennisQuality.Thirty;
                    if (TennisQuality.StepDown(w.CpuBound))
                    {
                        window.Restart(4); calm = 0; atThirtyCalm = 0;
                        // back to 30 soon after a try at 60: the next try waits twice as long
                        if (!wasThirty && TennisQuality.Thirty && Time.realtimeSinceStartup - leftThirtyAt < ThirtyProbe) thirtyUpAfter = Mathf.Min(MaxThirtyUpAfter, thirtyUpAfter * 2);
                        string stepped = $"{who}: {w.Late}/{w.Frames} late, {w.Heavy} heavy ({(w.CpuBound ? "CPU" : "GPU")}-bound, {w.WorkMs:0.0} ms of work): stepped down ({Describe()})";
                        Debug.Log("[FramePace] " + stepped);
                        OnStep?.Invoke(stepped);
                    }
                    else if (!floorReported)
                    {
                        floorReported = true;
                        string line = $"{PhoneClass.Model} ({PhoneClass.Current}) cannot hold {PhoneClass.MinFps} fps at the lowest picture in {who}: {w.Late}/{w.Frames} late, {w.WorkMs:0.0} ms of work, {(w.CpuBound ? "CPU" : "GPU")}-bound ({Describe()})";
                        Debug.Log("[FramePace] floor: " + line);
                        OnFloor?.Invoke(line);
                    }
                    return;
            }
            // at 30, a phone whose frames now take well under a 60 fps slot tries 60 again (after a while, longer after each failed try)
            if (TennisQuality.Thirty && w.TimingKnown && w.WorkMs > 0 && w.WorkMs < ThirtyHeadroomMs && !PacePolicy.Bad(w, tv))
            {
                if ((atThirtyCalm += w.Seconds) >= thirtyUpAfter && TennisQuality.LeaveThirty())
                {
                    atThirtyCalm = 0; leftThirtyAt = Time.realtimeSinceStartup; window.Restart(4); calm = 0;
                    string up = $"{who}: {w.WorkMs:0.0} ms of work at 30: trying 60 ({Describe()})";
                    Debug.Log("[FramePace] " + up);
                    OnStep?.Invoke(up);
                    return;
                }
            }
            else atThirtyCalm = 0;
            if (policy.Stalls > stalls && Time.realtimeSinceStartup - lastStallLog > 10)
            {
                lastStallLog = Time.realtimeSinceStartup;
                Debug.Log($"[FramePace] TV picture late, not the phone's work: {w.Late}/{w.Frames} late, {w.Heavy} heavy (stalls so far {policy.Stalls})");
            }
            if (!PacePolicy.Bad(w, tv) && (calm += w.Seconds) >= 60) TennisQuality.MarkHeld();
        }
    }

    /// The phone's own screen at 120 (Settings → Phone frame rate: Auto on a ProMotion phone with an A17 Pro or newer, or 120): a sport this
    /// phone could not hold at 120 starts at 60 for its next `Penalty` launches, then tries 120 again (a phone that was only hot that day).
    public static class PhoneRate
    {
        const string Key = "rate.v1.";
        public const int Penalty = 5;
        static string sport;

        /// The loop rate for a match on the phone's own screen.
        public static int Choose(string forSport, int requested, double panelHz)
        {
            sport = forSport;
            int fps = FrameRate.Target(requested, panelHz);
            if (fps <= 60 || Application.isEditor || string.IsNullOrEmpty(sport)) return fps;
            int left = PlayerPrefs.GetInt(Key + sport, 0);
            if (left <= 0) return fps;
            PlayerPrefs.SetInt(Key + sport, left - 1);
            Debug.Log($"[FramePace] {sport}: 60 fps this launch ({left - 1} more), as 120 did not hold last time");
            return 60;
        }

        public static void Dropped()
        {
            if (!Application.isEditor && !string.IsNullOrEmpty(sport)) PlayerPrefs.SetInt(Key + sport, Penalty);
        }
    }

    /// The menu's governor (11-26: the menu has to hold 30 at 720 lines on a slow phone too). It judges only while the menu is up and lets
    /// a match's governor act during matches (FramePace.Govern's `menu`).
    public sealed class MenuFrameGovernor : MonoBehaviour
    {
        readonly FrameWindow window = new FrameWindow(4);
        readonly PacePolicy policy = new PacePolicy();
        float calm; int generation = -1;
        void Update() { if (!Application.isEditor) FramePace.Govern(this, window, policy, ref calm, ref generation, "menu", menu: true); }
    }

    /// Test flags for the ladder on a fast phone (11-26): `-sportsLoadMs 25` spends that long on the main thread every frame (a slow CPU);
    /// `-sportsGpuLoad 1.8` draws the 3D at that many times its size (a slow GPU; the logged lines stay the ladder's own).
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
