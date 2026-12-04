using System.Collections;
using System.Linq;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.PlayTests
{
    /// 12-02 memory: HeroMeshCache frees the hero meshes nothing draws when a scene unloads. Coming back, the caches must rebuild
    /// them: every hero whole again (the same meshes by name, none missing), with nothing freed that a hero still wears.
    public class HeroMeshCacheTests
    {
        static (string name, int verts)[] Bodies() => Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)
            .Where(s => s.GetComponentInParent<TennisActor>()).Select(s => (s.sharedMesh ? s.sharedMesh.name : "<none>", s.sharedMesh ? s.sharedMesh.vertexCount : 0))
            .OrderBy(x => x.Item1).ToArray();
        static IEnumerator Tennis(bool doubles)
        {
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
            var game = Object.FindFirstObjectByType<TennisGame>();
            float end = Time.realtimeSinceStartup + 60; while (!game.Initialized && Time.realtimeSinceStartup < end) yield return null;
            game.SetDoubles(doubles); game.ConfigureMatch(TennisGame.Mode.Exhibition, "", "", "", 1, 3);
            for (int i = 0; i < 20; i++) yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HeroesComeBackWholeAfterTheirMeshesWereFreed()
        {
            yield return Tennis(true);
            var first = Bodies();
            Assert.Greater(first.Length, 8, "four heroes on court");
            Assert.True(first.All(b => b.verts > 0), "every hero part has its mesh");
            // a purge with the heroes on court frees nothing they wear
            HeroMeshCache.Purge();
            yield return null;
            CollectionAssert.AreEqual(first, Bodies(), "a purge never takes a mesh a hero wears");

            // leave: the tennis heroes are gone, their meshes freed (sceneUnloaded)
            var empty = SceneManager.CreateScene("Empty between sports");
            SceneManager.SetActiveScene(empty); yield return null;
            yield return SceneManager.UnloadSceneAsync("Tennis");
            for (int i = 0; i < 5; i++) yield return null;
            int left = HeroMeshCache.Tracked;

            // and back: the caches rebuild what was freed
            yield return Tennis(true);
            var again = Bodies();
            Debug.Log($"[HeroMeshCacheTests] {first.Length} hero parts, tracked after leaving {left}, parts again {again.Length}");
            CollectionAssert.AreEqual(first, again, "the same heroes, the same meshes by name and size");
            Assert.LessOrEqual(left, 0, "everything the tennis heroes wore was freed when tennis was left");
            Object.FindFirstObjectByType<TennisGame>().SetDoubles(false);
        }

        /// A sport loaded straight over another (the usual single-scene load): the old heroes' meshes are freed and the new heroes
        /// built in the same frame — none of them may be handed a mesh that is being freed.
        [UnityTest, Timeout(600000)]
        public IEnumerator HeroesBuiltInTheFrameTheLastSportUnloadsKeepTheirMeshes()
        {
            yield return Tennis(true);
            var first = Bodies();
            yield return Tennis(true);   // Tennis over Tennis: unload and build back to back
            for (int i = 0; i < 30; i++) yield return null;
            CollectionAssert.AreEqual(first, Bodies(), "every hero still wears its meshes");
            Object.FindFirstObjectByType<TennisGame>().SetDoubles(false);
        }
    }
}
