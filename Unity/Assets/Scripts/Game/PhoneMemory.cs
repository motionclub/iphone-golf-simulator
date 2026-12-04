using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace GolfArcade.Game
{
    /// 12-02 memory plan, phase 1: the numbers iOS kills the app on, in perf_probe.txt.
    ///   - every probe line (10 s): foot= the process footprint iOS checks its per-process limit against, left= what is left
    ///     before that limit (os_proc_available_memory), peak= the highest footprint since launch;
    ///   - 5 s after each scene loads, a MEM line; in a development build it also breaks the loaded assets down by kind
    ///     (Profiler sizes are 0 in a release build) and names the five biggest meshes and textures.
    /// The editor and the simulator have no limit: left=-1 there.
    public static class PhoneMemory
    {
#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern long GolfMemory_Footprint();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern long GolfMemory_Available();
#else
        static long GolfMemory_Footprint() => Profiler.GetTotalReservedMemoryLong();
        static long GolfMemory_Available() => -1;
#endif
        static long peak;
        public static long FootprintBytes { get { long f = GolfMemory_Footprint(); if (f > peak) peak = f; return f; } }
        public static long AvailableBytes => GolfMemory_Available();
        public static long PeakBytes => peak;
        static long MB(long b) => b < 0 ? -1 : b / 1048576;

        /// The part of the probe line: " foot=…MB left=…MB peak=…MB".
        public static string Line() { long f = FootprintBytes; return $" foot={MB(f)}MB left={MB(AvailableBytes)}MB peak={MB(peak)}MB"; }

        /// The MEM line for the scene now loaded (the breakdown only in a development build).
        public static string SceneLine()
        {
            var s = new System.Text.StringBuilder($"[PerfProbe] MEM {System.DateTime.Now:HH:mm:ss} scene={SceneManager.GetActiveScene().name}{Line()}");
            s.Append($" heroCache={GolfArcade.Tennis.HeroMeshCache.Tracked}");
            if (Debug.isDebugBuild)
            {
                void Kind<T>(string label) where T : Object
                {
                    var all = Resources.FindObjectsOfTypeAll<T>();
                    s.Append($" {label}={all.Length}/{MB(all.Sum(o => Profiler.GetRuntimeMemorySizeLong(o)))}MB");
                }
                Kind<Mesh>("meshes"); Kind<Texture2D>("textures"); Kind<RenderTexture>("rts"); Kind<AnimationClip>("clips"); Kind<Material>("materials");
                foreach (var big in Resources.FindObjectsOfTypeAll<Mesh>().Cast<Object>().Concat(Resources.FindObjectsOfTypeAll<Texture2D>())
                    .OrderByDescending(o => Profiler.GetRuntimeMemorySizeLong(o)).Take(5))
                    s.Append($" | {big.GetType().Name} {big.name} {Profiler.GetRuntimeMemorySizeLong(big) / 1048576f:0.0}MB");
            }
            return s.ToString();
        }
    }
}
