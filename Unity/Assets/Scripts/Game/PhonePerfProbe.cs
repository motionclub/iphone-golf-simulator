using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GolfArcade.Game
{
    /// map-polish phone test 11-24 (snapshot only, not in Unity/): every 10 s of play, one console line with the scene,
    /// the golf hole, drawn frames and frame times (avg / p50 / p95 / p99 / max, share over 20 ms) plus the CPU main-thread
    /// and GPU times from FrameTimingManager. Also appended to <persistentDataPath>/perf_probe.txt (devicectl device copy from, appDataContainer).
    /// Timed work for the probe's line: name -> (count, total ms, max ms) since the last line.
    public static class PerfSweep
    {
        static readonly Dictionary<string, (int n, double total, double max)> work = new();
        public static void Add(string name, double ms) { work.TryGetValue(name, out var w); work[name] = (w.n + 1, w.total + ms, System.Math.Max(w.max, ms)); }
        public static string Take()
        {
            if (work.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var kv in work) sb.Append($" {kv.Key}={kv.Value.n}x/{kv.Value.total:F0}ms/max{kv.Value.max:F1}");
            work.Clear(); return sb.ToString();
        }
    }
    public sealed class PhonePerfProbe : MonoBehaviour
    {
        int gcAt;
        readonly List<float> ms = new();
        readonly FrameTiming[] timings = new FrameTiming[1];
        double cpu, gpu; int timed;
        float start;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("PhonePerfProbe"); DontDestroyOnLoad(go); go.AddComponent<PhonePerfProbe>();
            InstallPhaseTimers();
        }

        // 11-25 (tennis still froze ~1.2 s once a match): where in the frame a long one went. A timer brackets each stage of Unity's player
        // loop (EarlyUpdate, FixedUpdate = physics, Update = scripts, PreLateUpdate = LateUpdate scripts + animation, PostLateUpdate =
        // rendering); a frame over 250 ms is written out stage by stage. Nothing long in any stage = the app was held up outside Unity.
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static string[] phaseNames = new string[0];
        static double[] phaseStart = new double[0], phaseMs = new double[0];
        static double frameStart = -1;
        static int gcAtFrame;
        static void InstallPhaseTimers()
        {
            try
            {
                var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
                int n = loop.subSystemList.Length;
                phaseNames = new string[n]; phaseStart = new double[n]; phaseMs = new double[n];
                for (int i = 0; i < n; i++)
                {
                    int idx = i; var sub = loop.subSystemList[i];
                    phaseNames[i] = sub.type != null ? sub.type.Name : "phase" + i;
                    var list = new List<UnityEngine.LowLevel.PlayerLoopSystem>(sub.subSystemList ?? new UnityEngine.LowLevel.PlayerLoopSystem[0]);
                    list.Insert(0, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(PhonePerfProbe), updateDelegate = () => PhaseBegin(idx) });
                    list.Add(new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(PhonePerfProbe), updateDelegate = () => phaseMs[idx] += clock.Elapsed.TotalMilliseconds - phaseStart[idx] });
                    sub.subSystemList = list.ToArray(); loop.subSystemList[i] = sub;
                }
                UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
            }
            catch (System.Exception e) { Debug.LogWarning("[PerfProbe] phase timers: " + e.Message); }
        }
        static void PhaseBegin(int idx)
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (idx == 0)
            {
                // 12-07: every frame into the match's stall count (StallLedger), whose stages these timers measured
                if (frameStart >= 0)
                {
                    int gcNow = System.GC.CollectionCount(0);
                    StallLedger.Frame(now - frameStart, phaseNames, phaseMs, gcNow != gcAtFrame);
                    gcAtFrame = gcNow;
                }
                if (frameStart >= 0 && now - frameStart > 250)
                {
                    double inside = 0; var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < phaseMs.Length; i++) { inside += phaseMs[i]; if (phaseMs[i] >= 5) sb.Append($" {phaseNames[i]}={phaseMs[i]:F0}"); }
                    var line = $"[PerfProbe] PHASES {now - frameStart:F0}ms {System.DateTime.Now:HH:mm:ss.fff} scene={SceneManager.GetActiveScene().name}{sb} outsideUnity={now - frameStart - inside:F0}";
                    Debug.Log(line);
                    try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "perf_probe.txt"), line + "\n"); } catch { }
                }
                frameStart = now;
                for (int i = 0; i < phaseMs.Length; i++) phaseMs[i] = 0;
            }
            phaseStart[idx] = now;
        }

        void Start() { start = Time.realtimeSinceStartup; SceneManager.sceneLoaded += (_, _) => memAt = Time.realtimeSinceStartup + 5; memAt = start + 5; }
        float memAt = -1;
        /// 12-02 memory plan: one MEM line 5 s after each scene loads (PhoneMemory).
        void MemLine()
        {
            if (memAt < 0 || Time.realtimeSinceStartup < memAt) return;
            memAt = -1; var line = PhoneMemory.SceneLine();
            Debug.Log(line);
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "perf_probe.txt"), line + "\n"); } catch { }
        }

        void Update()
        {
            ms.Add(Time.unscaledDeltaTime * 1000f);
            MemLine();
            // 11-25 (Adnan: tennis "froze for a good second on the first or second point"): every frame over 250 ms, the moment it happens,
            // to line up with SportsDiagnostics.log (camera on/off, setup steps) by time
            if (Time.unscaledDeltaTime > .25f)
            {
                var hit = $"[PerfProbe] LONG {Time.unscaledDeltaTime * 1000f:F0}ms {System.DateTime.Now:HH:mm:ss.fff} scene={SceneManager.GetActiveScene().name} gc0={System.GC.CollectionCount(0)} mem={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576}MB";
                Debug.Log(hit);
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "perf_probe.txt"), hit + "\n"); } catch { }
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0) { cpu += timings[0].cpuMainThreadFrameTime; gpu += timings[0].gpuFrameTime; timed++; StallLedger.Timing(timings[0].cpuMainThreadFrameTime, timings[0].gpuFrameTime); }
            if (Time.frameCount % 60 == 0) StallLedger.Memory(PhoneMemory.FootprintBytes / 1048576);   // (the app's whole footprint, what iOS judges)
            if (Time.realtimeSinceStartup - start < 10f) return;
            var s = new List<float>(ms); s.Sort();
            float sum = 0, over = 0; foreach (var m in s) { sum += m; if (m > 20f) over++; }
            float P(float q) => s[Mathf.Clamp(Mathf.RoundToInt(q * (s.Count - 1)), 0, s.Count - 1)];
            var game = FindAnyObjectByType<GolfGame>();
            string hole = game && game.CurrentHole != null ? game.CurrentHole.Number.ToString() : "-";
            var line = $"[PerfProbe] {System.DateTime.Now:HH:mm:ss} scene={SceneManager.GetActiveScene().name} hole={hole} frames={s.Count} avg={sum / s.Count:F1}ms p50={P(.5f):F1} p95={P(.95f):F1} p99={P(.99f):F1} max={s[s.Count - 1]:F1} over20={over / s.Count * 100:F0}% cpuMain={(timed > 0 ? cpu / timed : 0):F1}ms gpu={(timed > 0 ? gpu / timed : 0):F1}ms target={Application.targetFrameRate} mem={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576}MB gc={System.GC.CollectionCount(0) - gcAt}{PhoneMemory.Line()}{PerfSweep.Take()}"; gcAt = System.GC.CollectionCount(0);
            Debug.Log(line);
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "perf_probe.txt"), line + "\n"); } catch { }
            ms.Clear(); cpu = gpu = 0; timed = 0; start = Time.realtimeSinceStartup;
        }
    }
}
