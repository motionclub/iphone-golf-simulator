using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace GolfArcade.Tennis
{
    /// 12-02 memory: the hero mesh caches (outfit cuts, bind-pose copies, thumb weights, unpinned garments) keep every mesh they make
    /// for the life of the app — after a sport is left, and when a later step replaces the mesh on the renderer. The probe
    /// (Tests/PlayMode/HeroMemoryProbe) found ~60 MB of them on a golf round with nothing drawing them. Each cache records here what
    /// it made and from what; Purge frees every recorded mesh that no renderer, collider or filter uses and that nothing in use was
    /// made from (those stay: they are the caches' keys for the next hero). It runs when a scene unloads, a few seconds after one
    /// loads, and on a memory warning. The caches rebuild anything freed if it is wanted again (their entries check for a freed mesh).
    public static class HeroMeshCache
    {
        /// Mesh made -> the mesh it was made from (null: from an asset).
        static readonly Dictionary<Mesh, Mesh> made = new();
        public static bool Enabled = System.Environment.GetEnvironmentVariable("HERO_MESH_PURGE") != "0";

        /// Records a mesh a cache made (and what from); returns it.
        public static Mesh Track(Mesh mesh, Mesh from = null) { if (mesh) made[mesh] = from; return mesh; }
        public static int Tracked => made.Count;

        /// Frees what nothing uses; the bytes freed.
        public static long Purge()
        {
            if (!Enabled || made.Count == 0) return 0;
            var keep = new HashSet<Mesh>();
            // every loaded user, inactive ones included (a hidden hero still owns its meshes)
            foreach (var f in Resources.FindObjectsOfTypeAll<MeshFilter>()) if (f.sharedMesh) keep.Add(f.sharedMesh);
            foreach (var s in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()) if (s.sharedMesh) keep.Add(s.sharedMesh);
            foreach (var c in Resources.FindObjectsOfTypeAll<MeshCollider>()) if (c.sharedMesh) keep.Add(c.sharedMesh);
            // and what those were made from, so a cache keyed on them still finds its result
            foreach (var m in new List<Mesh>(keep))
            {
                var at = m; int guard = 0;
                while (at && made.TryGetValue(at, out var from) && from && guard++ < 16) { keep.Add(from); at = from; }
            }
            long bytes = 0; var gone = new List<Mesh>();
            foreach (var kv in new List<KeyValuePair<Mesh, Mesh>>(made))
            {
                if (!kv.Key) { gone.Add(kv.Key); continue; }
                if (keep.Contains(kv.Key)) continue;
                bytes += Profiler.GetRuntimeMemorySizeLong(kv.Key);
                // at once, not at the end of the frame: a sport's heroes can be built in the same frame the last one unloads, and a
                // cache must not hand a hero a mesh that is about to go (12-02: a doubles match after a scene change lost its body)
                gone.Add(kv.Key); Object.DestroyImmediate(kv.Key);
            }
            foreach (var m in gone) made.Remove(m);
            if (bytes > 0) Debug.Log($"[HeroMeshCache] freed {gone.Count} unused hero meshes, {bytes / 1048576f:0.0} MB ({made.Count} kept)");
            return bytes;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneUnloaded += _ => Purge();
            SceneManager.sceneLoaded += (_, _) => Later.Run(3f);
        }

        /// Runs the purge a moment after a scene loads, when its heroes are built.
        sealed class Later : MonoBehaviour
        {
            static Later instance; float at = -1;
            public static void Run(float delay)
            {
                if (!Application.isPlaying) return;
                if (!instance) { var go = new GameObject("HeroMeshCache purge") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); instance = go.AddComponent<Later>(); }
                instance.at = Time.realtimeSinceStartup + delay;
            }
            void Update() { if (at > 0 && Time.realtimeSinceStartup >= at) { at = -1; Purge(); } }
        }
    }
}
