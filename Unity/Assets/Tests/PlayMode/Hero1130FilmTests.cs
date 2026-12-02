using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GolfArcade.PlayTests
{
    /// BASIC HEROES 11-30: the game's own hero prefab twice, classic (left, HERO_1130 off) and the new Tripo body (right, Hero1130Body.Force),
    /// both through the full MatchHeroLook path (grip polish, racket seat), playing the 11-29 film clip list frame by frame at 30 fps.
    /// Frames: HERO_FILM_DIR/<sex>/f#####.png, hand close-ups hand_*.png.
    public class Hero1130FilmTests
    {
        static string Dir => System.Environment.GetEnvironmentVariable("HERO_FILM_DIR") is { Length: > 0 } d ? d : "Library/Captures/hero1130";
        static readonly (string clip, int loops)[] Clips =
        {
            ("ReadyIdle", 1), ("Forehand", 1), ("Backhand", 1), ("Serve", 1), ("VolleyForehand", 1), ("Overhead", 1), ("RunForward", 3), ("ForehandWide", 1),
            ("BackhandWide", 1), ("SliceApproach", 1), ("Return", 1), ("VolleyBackhand", 1), ("ForehandOpen", 1), ("SplitToBackhand", 1), ("RecoverCenter", 1),
            ("Walk", 1), ("Intro_Wave", 1), ("Emote_FistPump", 1),
        };

        static AnimationClip Clip(bool female, string name)
        {
            string sex = female ? "Female" : "Male";
#if UNITY_EDITOR
            var c = UnityEditor.AssetDatabase.LoadAllAssetsAtPath($"Assets/Characters/MatchHeroes/{sex}/{sex}_{name}.fbx").OfType<AnimationClip>()
                .FirstOrDefault(a => !a.name.StartsWith("__preview"));
            if (c) return c;
#endif
            return Resources.FindObjectsOfTypeAll<AnimationClip>().FirstOrDefault(a => a.name == sex + "_" + name);
        }

        static AnimationClip ReadyClip(bool female) => Clip(female, "ReadyIdle");
        static GameObject Spawn(bool female, bool hero1130, Vector3 at)
        {
            Hero1130Body.Force = hero1130;
            var h = Object.Instantiate(Resources.Load<GameObject>(HeroAssets.Match(female)), at, Quaternion.identity);
            Hero1130Body.Force = null;
            foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
            foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            return h;
        }

        static void Pose(GameObject h, AnimationClip c, float t)
        {
            var p = h.transform.position; c.SampleAnimation(h, t); h.transform.position = p;
            HeroFingerRig.Apply(h.GetComponentInChildren<MatchHeroLook>(true));
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator ClassicAndHero1130InMotion()
        {
            LogAssert.ignoreFailingMessages = true;
            var scene = SceneManager.CreateScene("Hero1130Film"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera"; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f); cam.fieldOfView = 26;
            var key = new GameObject("Key", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.25f; key.transform.rotation = Quaternion.Euler(35, -30, 0); key.shadows = LightShadows.Soft;
            var fill = new GameObject("Fill", typeof(Light)).GetComponent<Light>(); fill.type = LightType.Directional; fill.intensity = .45f; fill.transform.rotation = Quaternion.Euler(15, 150, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .56f, .6f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 2; floor.GetComponent<Renderer>().material.color = new Color(.62f, .66f, .62f);
            string only = System.Environment.GetEnvironmentVariable("HERO_SEX");
            bool handsOnly = System.Environment.GetEnvironmentVariable("HERO_FILM_HANDS_ONLY") == "1";
            foreach (bool female in new[] { false, true })
            {
                string sex = female ? "female" : "male";
                if (!string.IsNullOrEmpty(only) && !only.ToLower().Contains(sex)) continue;
                Directory.CreateDirectory($"{Dir}/{sex}");
                var classic = Spawn(female, false, new Vector3(-.85f, 0, 0));
                var hero = Spawn(female, true, new Vector3(.85f, 0, 0));
                Assert.IsTrue(hero.GetComponentInChildren<MatchHeroLook>(true).IsHero1130, "new body not installed");
                yield return null;
                cam.transform.position = new Vector3(1.6f, 1.25f, 4.9f); cam.transform.LookAt(new Vector3(0, .85f, 0));
                int frame = 0; var log = new List<string>();
                if (!handsOnly)
                foreach (var (clipName, loops) in Clips)
                {
                    var c = Clip(female, clipName);
                    if (!c) { log.Add($"{clipName}: MISSING"); continue; }
                    int n = Mathf.Max(1, Mathf.RoundToInt(c.length * 30));
                    log.Add($"{clipName}: frames {frame}-{frame + n * loops - 1}");
                    for (int l = 0; l < loops; l++)
                    for (int i = 0; i < n; i++)
                    {
                        float t = i / 30f;
                        Pose(classic, c, t); Pose(hero, c, t);
                        yield return null;
                        GameCapture.Save($"{Dir}/{sex}/f{frame++:D5}.png", 960, 540);
                    }
                }
                File.WriteAllLines($"{Dir}/{sex}/clips.txt", log);
                int k = 0;
                foreach (var (clipName, u) in new[] { ("ReadyIdle", 0f), ("Forehand", .45f), ("Forehand", .55f), ("Backhand", .5f), ("Serve", .62f), ("VolleyForehand", .5f) })
                {
                    var c = Clip(female, clipName); if (!c) continue;
                    foreach (var (h, tag) in new[] { (hero, "new"), (classic, "classic") })
                    foreach (var (side, view) in new[] { (1f, "a"), (-1f, "b") })
                    {
                        Pose(classic, c, u * c.length); Pose(hero, c, u * c.length);
                        yield return null;
                        var hand = h.GetComponentsInChildren<Transform>(true).First(t => t.name == "RightHand");
                        var target = hand.position + hand.up * .06f;
                        cam.transform.position = target + (Vector3.forward * .45f * side + Vector3.up * .12f + Vector3.right * .15f * side);
                        cam.transform.LookAt(target);
                        yield return null;
                        GameCapture.Save($"{Dir}/{sex}/hand_{k:D2}_{clipName}_{view}_{tag}.png", 600, 600);
                    }
                    k++;
                }
                // locker tint: the new tee / shorts / shoes take the kit colours (light, dark, saturated) through MatchHeroLook.SetKit
                var rc = ReadyClip(female);
                Pose(classic, rc, 0); Pose(hero, rc, 0);
                cam.transform.position = new Vector3(.85f, 1.0f, 3.2f); cam.transform.LookAt(new Vector3(.85f, .9f, 0));
                int ti = 0;
                foreach (var (sh, bo, so) in new[] { ("", "", ""), ("D62828", "1F2B57", "FFFFFF"), ("1E1E1E", "F2F2F2", "E8C547"), ("2E9E5B", "6A2C91", "FF7A00") })
                {
                    hero.GetComponentInChildren<MatchHeroLook>(true).SetKit(sh, bo, so);
                    yield return null; yield return null;
                    GameCapture.Save($"{Dir}/{sex}/tint_{ti++}.png", 600, 800);
                }
                cam.transform.position = new Vector3(1.6f, 1.25f, 4.9f); cam.transform.LookAt(new Vector3(0, .85f, 0));
                Object.Destroy(classic); Object.Destroy(hero); yield return null;
            }
        }
    }
}
