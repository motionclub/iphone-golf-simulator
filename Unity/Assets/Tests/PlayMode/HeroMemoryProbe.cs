using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GolfArcade.Game;
using GolfArcade.Multiplayer;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.PlayTests
{
    /// 12-02 memory plan (Adnan: "find a fix to the memory problem ... make sure it doesnt break"): what each hero on court costs. Runs only
    /// with HERO_MEM_PROBE=<report file>; measures in the editor (absolute numbers run high there; the deltas and the duplicate meshes are
    /// what count).
    public class HeroMemoryProbe
    {
        struct Item { public string Type, Name; public long Bytes; }
        static Dictionary<int, Item> Objects()
        {
            var d = new Dictionary<int, Item>();
            void Add<T>() where T : Object { foreach (var o in Resources.FindObjectsOfTypeAll<T>()) d[o.GetInstanceID()] = new Item { Type = typeof(T).Name, Name = o.name, Bytes = Profiler.GetRuntimeMemorySizeLong(o) }; }
            Add<Mesh>(); Add<Texture2D>(); Add<RenderTexture>(); Add<Material>(); Add<AnimationClip>(); Add<Avatar>(); Add<Shader>();
            return d;
        }
        static string MB(long b) => (b / 1048576f).ToString("0.0") + " MB";
        static string Totals() => $"allocated {MB(Profiler.GetTotalAllocatedMemoryLong())} reserved {MB(Profiler.GetTotalReservedMemoryLong())} mono {MB(Profiler.GetMonoUsedSizeLong())} gfx {MB(Profiler.GetAllocatedMemoryForGraphicsDriver())}";
        static void Diff(StringBuilder r, string label, Dictionary<int, Item> before, Dictionary<int, Item> after)
        {
            var added = after.Where(kv => !before.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
            r.AppendLine($"## {label}: {added.Count} new objects, {MB(added.Sum(i => i.Bytes))}");
            foreach (var g in added.GroupBy(i => i.Type).OrderByDescending(g => g.Sum(i => i.Bytes)))
                r.AppendLine($"   {g.Key,-14} {g.Count(),5}  {MB(g.Sum(i => i.Bytes))}");
            r.AppendLine("   biggest:");
            foreach (var g in added.GroupBy(i => i.Type + " | " + i.Name).OrderByDescending(g => g.Sum(i => i.Bytes)).Take(25))
                r.AppendLine($"     {MB(g.Sum(i => i.Bytes)),9}  x{g.Count()}  {g.Key}");
        }
        /// The heroes' own meshes: how many renderers, how many distinct meshes, and how many of those are copies made per hero.
        static void Heroes(StringBuilder r, string label)
        {
            var skinned = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None).Where(s => s.sharedMesh).ToArray();
            var meshes = skinned.Select(s => s.sharedMesh).Distinct().ToArray();
            long bytes = meshes.Sum(m => Profiler.GetRuntimeMemorySizeLong(m));
            static long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i); return n / 3; }
            long tris = skinned.Where(s => s.enabled && s.gameObject.activeInHierarchy && !s.forceRenderingOff).Sum(s => Tris(s.sharedMesh));
            var copies = meshes.GroupBy(m => System.Text.RegularExpressions.Regex.Replace(m.name, @"\s*\(.*$", "")).Where(g => g.Count() > 1).OrderByDescending(g => g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)));
            r.AppendLine($"## {label}: {skinned.Length} skinned renderers, {meshes.Length} distinct meshes {MB(bytes)}, {tris / 1000}k skinned tris drawn, readable {meshes.Count(m => m.isReadable)}");
            foreach (var g in copies.Take(12)) r.AppendLine($"     same mesh {g.Count()} times: {g.Key}  {MB(g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)))}");
            var mats = skinned.SelectMany(s => s.sharedMaterials).Where(m => m).Distinct().ToArray();
            r.AppendLine($"   materials on them: {mats.Length} distinct, textures {mats.SelectMany(m => m.GetTexturePropertyNameIDs().Select(m.GetTexture)).Where(t => t).Distinct().Count()} distinct");
        }
        /// Runtime-made meshes nothing draws, skins or collides with: copies kept after they were used (merge inputs), caches that
        /// outlived their heroes, leaks. Grouped by name with the bytes they hold.
        static void Orphans(StringBuilder r, string label)
        {
            var used = new HashSet<Mesh>();
            foreach (var f in Resources.FindObjectsOfTypeAll<MeshFilter>()) if (f.sharedMesh) used.Add(f.sharedMesh);
            foreach (var s in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()) if (s.sharedMesh) used.Add(s.sharedMesh);
            foreach (var c in Resources.FindObjectsOfTypeAll<MeshCollider>()) if (c.sharedMesh) used.Add(c.sharedMesh);
            foreach (var p in Resources.FindObjectsOfTypeAll<ParticleSystemRenderer>()) if (p.mesh) used.Add(p.mesh);
            var orphans = Resources.FindObjectsOfTypeAll<Mesh>().Where(m => !used.Contains(m)
#if UNITY_EDITOR
                && !UnityEditor.AssetDatabase.Contains(m)
#endif
                ).ToArray();
            r.AppendLine($"## {label}: {orphans.Length} runtime meshes nobody uses, {MB(orphans.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)))}");
            foreach (var g in orphans.GroupBy(m => System.Text.RegularExpressions.Regex.Replace(m.name, @"\.\d+", "")).OrderByDescending(g => g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m))).Take(20))
                r.AppendLine($"     {MB(g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m))),9}  x{g.Count()}  {g.Key}");
            var users = Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>().Where(s => s.sharedMesh && s.sharedMesh.name.Contains("Hero1130")).GroupBy(s => s.sharedMesh);
            r.AppendLine("   hero body meshes in use (mesh id: renderers):");
            foreach (var g in users) r.AppendLine($"     {g.Key.GetInstanceID()} {g.Key.name}: {g.Count()} ({string.Join(", ", g.Select(s => s.transform.root.name).Distinct().Take(4))})");
        }
        static IEnumerator Settle() { for (int i = 0; i < 30; i++) yield return null; Resources.UnloadUnusedAssets(); GC.Collect(); for (int i = 0; i < 10; i++) yield return null; }

        [UnityTest, Timeout(900000)]
        public IEnumerator WhatEachHeroCosts()
        {
            string path = Environment.GetEnvironmentVariable("HERO_MEM_PROBE");
            if (string.IsNullOrEmpty(path)) { Assert.Ignore("set HERO_MEM_PROBE=<file>"); yield break; }
            var r = new StringBuilder($"# Hero memory probe {DateTime.Now:yyyy-MM-dd HH:mm}  ({Application.platform}, target {Application.unityVersion})\n");

            // tennis: singles, then doubles (two more heroes)
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
            var game = Object.FindFirstObjectByType<TennisGame>();
            float end = Time.realtimeSinceStartup + 60; while (!game.Initialized && Time.realtimeSinceStartup < end) yield return null;
            game.ConfigureMatch(TennisGame.Mode.Exhibition, "", "", "", 1, 3);
            yield return Settle();
            r.AppendLine("tennis singles: " + Totals()); Heroes(r, "tennis singles heroes");
            var singles = Objects();
            game.SetDoubles(true); game.ConfigureMatch(TennisGame.Mode.Exhibition, "", "", "", 1, 3);
            yield return Settle();
            r.AppendLine("tennis doubles: " + Totals()); Heroes(r, "tennis doubles heroes"); Orphans(r, "tennis doubles");
            Diff(r, "added by doubles (two heroes)", singles, Objects());
            game.SetDoubles(false);

            // golf, eight together (you + seven bots)
            var root = new GameObject("Native multiplayer golf"); Object.DontDestroyOnLoad(root); var bridge = root.AddComponent<NativeSportsSession>();
            var before = Objects(); string beforeTotals = Totals();
            var c = new NetworkConfiguration
            {
                lobbyID = "party", matchID = "probe", hostID = "a", localID = "a", sport = "golf", venue = "cliffside", seed = 11, together = true,
                participants = Enumerable.Range(0, 8).Select(s => s == 0 ? new NetworkParticipant { id = "a", name = "You", seat = 0 }
                    : new NetworkParticipant { id = "bot-" + s, name = "Bot" + s, seat = s, controllerID = "a", bot = true, connected = true,
                        loadout = new NetworkEmoteLoadout { skinHex = new[] { "F2D0AF", "D5A17C", "A8704E", "754B37" }[s % 4], shirtHex = "78C5E8", shortsHex = "23344D" } }).ToArray(),
            };
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "probe", action = "start", sport = "golf", course = "cliffside", touch = true, network = JsonUtility.ToJson(c) }));
            for (int f = 0; f < 900 && !bridge.Ready; f++) yield return null;
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "probe", action = "resume" }));
            var net = SportsMultiplayer.Instance;
            net.Receive(JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.hostID, kind = "run" }));
            var golf = (GolfGame)null; end = Time.realtimeSinceStartup + 120;
            while (Time.realtimeSinceStartup < end && !(net && net.GolfState != null && net.GolfState.phase == "play" && (golf = Object.FindFirstObjectByType<GolfGame>()) && golf.NativeShotReady)) yield return null;
            yield return Settle();
            r.AppendLine("tennis (before golf): " + beforeTotals);
            r.AppendLine("golf together x8: " + Totals()); Heroes(r, "golf together heroes (8 golfers)");
            Diff(r, "golf scene with 8 golfers, vs tennis", before, Objects());
            Orphans(r, "golf together");
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "probe", action = "end" }));
            SportsMultiplayer.Shutdown(); if (SportsMultiplayer.Instance) Object.DestroyImmediate(SportsMultiplayer.Instance.gameObject); Object.DestroyImmediate(root);

            System.IO.File.WriteAllText(path, r.ToString());
            Debug.Log("[HeroMemoryProbe]\n" + r);
        }
    }
}
