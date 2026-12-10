using System.Collections.Generic;
using System.Text;

namespace GolfArcade.Game
{
    /// 12-07 (players' match_performance: golf ~37 frames over 50 ms a minute against ~4 in tennis and bowling, on every phone): why a
    /// match stalls, counted for the whole match and sent to the app (NativeSportsSession "stalls" → SportsSession → match_performance).
    ///
    /// PhonePerfProbe's player-loop timers give each frame's time per stage; a frame over 50 ms (the app's hitch line) is put down to the
    /// stage that took most of it: scripts (Update), physics (FixedUpdate), animation (PreLateUpdate: LateUpdate scripts and animators),
    /// rendering (PostLateUpdate: culling, shadows, draw submission), waiting on the GPU (TimeUpdate), another stage, or time outside Unity's loop
    /// (the app's own work on the main thread, the OS). `gc` counts the stalls with a garbage collection inside them, whatever the stage.
    /// `Moment` (the game's state: "Flight", "Loading", "rally") tells which part of the game they happen in.
    public static class StallLedger
    {
        public const double StallMs = 50;
        /// The game's state for the stall being counted; set by NativeSportsSession.
        public static System.Func<string> Moment;

        static int frames, stalls, gcStalls, gcCount, timed;
        static double cpuMs, gpuMs, worstMs, seconds;
        static long memPeakMb;
        static readonly Dictionary<string, int> byStage = new(), byMoment = new();

        public static void Reset()
        {
            frames = stalls = gcStalls = gcCount = timed = 0; cpuMs = gpuMs = worstMs = seconds = 0; memPeakMb = 0;
            byStage.Clear(); byMoment.Clear();
        }

        /// The stage a phase timer's name stands for (PlayerLoop's top-level system names).
        public static string Stage(string phase) => phase switch
        {
            "Update" => "scripts",
            "FixedUpdate" => "physics",
            "PreLateUpdate" => "animation",
            "PostLateUpdate" => "render",
            "TimeUpdate" => "gpu_wait",   // (Unity 6: waiting for the last frame to be presented, i.e. the GPU behind)
            _ => "other",
        };

        /// One frame: its length, the milliseconds each stage took (names as PlayerLoop's), and whether a collection ran inside it.
        public static void Frame(double frameMs, string[] phases, double[] phaseMs, bool collected)
        {
            frames++; seconds += frameMs / 1000.0;
            if (collected) gcCount++;
            if (frameMs <= StallMs || frameMs > 1000) return;   // (over a second: the app in the background, not a stall)
            stalls++; if (frameMs > worstMs) worstMs = frameMs;
            if (collected) gcStalls++;
            double inside = 0, most = 0; string stage = "outside";
            for (int i = 0; i < phases.Length && i < phaseMs.Length; i++)
            {
                inside += phaseMs[i];
                if (phaseMs[i] > most) { most = phaseMs[i]; stage = Stage(phases[i]); }
            }
            if (frameMs - inside > most) stage = "outside";
            Bump(byStage, stage);
            string moment = null;
            try { moment = Moment?.Invoke(); } catch { }
            Bump(byMoment, string.IsNullOrEmpty(moment) ? "-" : moment);
        }

        public static void Timing(double cpuMainMs, double gpuFrameMs)
        {
            if (cpuMainMs <= 0 && gpuFrameMs <= 0) return;
            cpuMs += cpuMainMs; gpuMs += gpuFrameMs; timed++;
        }

        public static void Memory(long mb) { if (mb > memPeakMb) memPeakMb = mb; }

        static void Bump(Dictionary<string, int> d, string key) { d.TryGetValue(key, out int n); d[key] = n + 1; }

        /// The match so far, as the app's analytics fields ("key=value;…"); empty before anything was measured.
        public static string Summary()
        {
            if (frames == 0) return "";
            var sb = new StringBuilder();
            sb.Append("unity_stalls=").Append(stalls);
            sb.Append(";unity_stalls_per_min=").Append((seconds > 0 ? stalls / seconds * 60 : 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            foreach (var stage in new[] { "scripts", "physics", "animation", "render", "gpu_wait", "other", "outside" })
                sb.Append(";stall_").Append(stage).Append('=').Append(byStage.TryGetValue(stage, out int n) ? n : 0);
            sb.Append(";stall_gc=").Append(gcStalls);
            sb.Append(";stall_worst_ms=").Append((int)worstMs);
            sb.Append(";stall_at=").Append(Top(byMoment, 4));
            sb.Append(";gc_per_min=").Append((seconds > 0 ? gcCount / seconds * 60 : 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            if (timed > 0)
            {
                sb.Append(";cpu_ms=").Append((cpuMs / timed).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(";gpu_ms=").Append((gpuMs / timed).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            }
            if (memPeakMb > 0) sb.Append(";mem_peak_mb=").Append(memPeakMb);
            return sb.ToString();
        }

        /// "Flight:12,Address:3" — the most common first.
        static string Top(Dictionary<string, int> d, int count)
        {
            var list = new List<KeyValuePair<string, int>>(d);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count && i < count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(list[i].Key.Replace(",", " ").Replace(";", " ").Replace(":", " ").Replace("=", " ")).Append(':').Append(list[i].Value);
            }
            return sb.ToString();
        }
    }
}
