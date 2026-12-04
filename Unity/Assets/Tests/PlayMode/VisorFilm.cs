using System.Collections;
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
    /// TENNIS VISOR 12-02 (work/tennis-visor-1202): the six heroes with the tennis visor, on the game's hero prefab through the full
    /// MatchHeroLook path in the game's tennis light (TennisLook). Stills VISOR_OUT/<id>_{face,face34,side,back,top,low}.png and
    /// motion frames VISOR_OUT/motion/<id>_<clip>_<k>.png (head close-up through Serve, Overhead, RunForward, Forehand, FistPump, Wave).
    /// VISOR_IDS picks heroes; VISOR_MOTION=0 skips the motion frames. ACC_DEFAULTS=0 gives the bare-headed "before".
    public class VisorFilm
    {
        static string Out => System.Environment.GetEnvironmentVariable("VISOR_OUT");
        static readonly string[] MotionClips = { "Serve", "Overhead", "RunForward", "Forehand", "Backhand", "Emote_FistPump", "Intro_Wave" };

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

        static void Pose(GameObject h, AnimationClip c, float t)
        {
            var p = h.transform.position; var r = h.transform.rotation; c.SampleAnimation(h, t); h.transform.position = p; h.transform.rotation = r;
            var look = h.GetComponentInChildren<MatchHeroLook>(true);
            HeroFingerRig.Apply(look);
            var rest = h.GetComponentInChildren<Hero1130Rest>(true); if (rest) rest.Restore();
        }
        static Transform Bone(GameObject h, string n) => h.GetComponentsInChildren<Transform>(true).First(t => t.name == n);

        [UnityTest, Timeout(3600000)]
        public IEnumerator Visor()
        {
            if (string.IsNullOrEmpty(Out)) { Assert.Ignore("VISOR_OUT not set"); yield break; }
            LogAssert.ignoreFailingMessages = true; AudioListener.volume = 0;
            var scene = SceneManager.CreateScene("VisorFilm"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera"; cam.fieldOfView = 26;
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            TennisLook.LightScene(key); TennisLook.SetupPost(cam);
            cam.clearFlags = RenderSettings.skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing; acd.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; floor.GetComponent<Renderer>().material.color = new Color(.30f, .45f, .62f);
            Directory.CreateDirectory(Out); Directory.CreateDirectory(Out + "/motion");
            var ids = Hero1130Body.Ids;
            var idEnv = System.Environment.GetEnvironmentVariable("VISOR_IDS"); if (!string.IsNullOrEmpty(idEnv)) ids = idEnv.Split(',');
            bool motion = System.Environment.GetEnvironmentVariable("VISOR_MOTION") != "0";
            GameCapture.Save($"{Out}/_warmup.png", 640, 360); yield return null; yield return null;
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                var h = Object.Instantiate(Resources.Load<GameObject>(HeroAssets.Match(female)), Vector3.zero, Quaternion.identity);
                h.name = id; Hero1130Body.Force = null; Hero1130Body.ForceId = null;
                foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
                foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
                var look = h.GetComponentInChildren<MatchHeroLook>(true);
                yield return null;
                var acc = HeroAccessories.For(look);
                Debug.Log($"[VisorFilm] {id}: hero1130 {look.IsHero1130}, headwear {acc.Item(AccessorySlot.Headwear) ?? "none"}, body mesh {look.body.sharedMesh.name}");
                foreach (var r in h.GetComponentsInChildren<Renderer>(true)) if (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0)) r.enabled = false;
                var ready = Clip(female, "ReadyIdle");
                Pose(h, ready, 0); yield return null; Pose(h, ready, 0); yield return null; yield return null;
                var head = Bone(h, "Head");
                cam.transform.position = head.position + h.transform.forward * .7f; cam.transform.LookAt(head.position); yield return null;
                GameCapture.Save($"{Out}/_warm_{id}.png", 640, 360); yield return null;
                var c = head.position + h.transform.forward * .05f + Vector3.up * .08f;   // between the brows and the band
                var fw = h.transform.forward;
                foreach (var (tag, dir, up, dist, fov) in new[] {
                    ("face", fw, 0f, .70f, 30f), ("face34", Quaternion.Euler(0, 35, 0) * fw, .02f, .70f, 30f), ("side", Quaternion.Euler(0, 90, 0) * fw, .02f, .70f, 30f),
                    ("back", Quaternion.Euler(0, 180, 0) * fw, .05f, .70f, 30f), ("back34", Quaternion.Euler(0, -140, 0) * fw, .08f, .70f, 30f),
                    ("top", Quaternion.Euler(0, 20, 0) * fw, .55f, .70f, 30f), ("low", fw, -.22f, .75f, 30f) })
                {
                    cam.transform.position = c + dir * dist + Vector3.up * up; cam.transform.LookAt(c); cam.fieldOfView = fov; cam.nearClipPlane = .02f;
                    yield return null;
                    GameCapture.Save($"{Out}/{id}_{tag}.png", 1920, 1080);
                }
                if (motion)
                    foreach (var name in MotionClips)
                    {
                        var clip = Clip(female, name); if (!clip) continue;
                        for (int k = 0; k < 6; k++)
                        {
                            float t = clip.length * (k + .5f) / 6f;
                            Pose(h, clip, t); yield return null;
                            var hp = head.position + Vector3.up * .06f;
                            var f2 = Vector3.ProjectOnPlane(head.forward, Vector3.up); if (f2.sqrMagnitude < 1e-4f) f2 = fw; f2.Normalize();
                            cam.transform.position = hp + Quaternion.Euler(0, 30, 0) * f2 * .95f + Vector3.up * .10f; cam.transform.LookAt(hp); cam.fieldOfView = 34;
                            yield return null;
                            GameCapture.Save($"{Out}/motion/{id}_{name}_{k}.png", 960, 540);
                        }
                    }
                Object.Destroy(h); yield return null;
            }
        }

        /// TENNIS VISOR 12-02 motion check: every MatchHeroes clip sampled at 15 Hz; per sample, the body vertices, the garments and the racket that come
        /// within 1 cm of the visor's bounds are written in Head space (VISOR_CLIP_OUT/<id>.bin: per sample [clip, t, n, n x (source, index, x, y, z)]);
        /// py/clipcheck.py tests them against the visor solid. Source 0 = body, 1 = garments, 2 = racket.
        [UnityTest, Timeout(3600000)]
        public IEnumerator VisorClipCheck()
        {
            var outDir = System.Environment.GetEnvironmentVariable("VISOR_CLIP_OUT");
            if (string.IsNullOrEmpty(outDir)) { Assert.Ignore("VISOR_CLIP_OUT not set"); yield break; }
            LogAssert.ignoreFailingMessages = true; Directory.CreateDirectory(outDir);
            var scene = SceneManager.CreateScene("VisorClip"); SceneManager.SetActiveScene(scene);
            var ids = Hero1130Body.Ids; var idEnv = System.Environment.GetEnvironmentVariable("VISOR_IDS"); if (!string.IsNullOrEmpty(idEnv)) ids = idEnv.Split(',');
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female"); string sex = female ? "Female" : "Male";
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                var h = Object.Instantiate(Resources.Load<GameObject>(HeroAssets.Match(female)), Vector3.zero, Quaternion.identity);
                h.name = id; Hero1130Body.Force = null; Hero1130Body.ForceId = null;
                foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
                foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
                var look = h.GetComponentInChildren<MatchHeroLook>(true);
                yield return null; yield return null;
                var visor = h.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == HeroVisor.Renderer);
                Assert.IsNotNull(visor, id + ": no visor");
                var vb = visor.sharedMesh.bounds; vb.Expand(.02f);
                var head = Bone(h, "Head");
                var skinned = h.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && r != visor && r.sharedMesh && !r.name.StartsWith("Acc_")).ToArray();
                var rigid = h.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh && (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0))).ToArray();
                var baked = new Mesh();
                using (var fs = new FileStream(Path.Combine(outDir, id + ".bin"), FileMode.Create))
                using (var w = new BinaryWriter(fs))
                {
                    string[] clipNames = { "ReadyIdle", "Forehand", "ForehandOpen", "ForehandShort", "ForehandWide", "Backhand", "BackhandWide", "Serve", "Overhead", "Return", "SliceApproach",
                        "VolleyForehand", "VolleyBackhand", "RunForward", "RunLeft", "RunRight", "RecoverCenter", "SplitToBackhand", "SplitToForehand", "Walk",
                        "Intro_BringIt", "Intro_Pushups", "Intro_Wave", "Emote_Defeat", "Emote_FistPump", "Emote_JumpJoy", "Emote_Scuba", "Emote_Shock", "Emote_Slump",
                        "Emote_Spike", "Emote_Stomp", "Emote_Thrust", "Emote_Victory" };
                    for (int ci = 0; ci < clipNames.Length; ci++)
                    {
                        var clip = Clip(female, clipNames[ci]); if (!clip) continue;
                        int n = Mathf.Max(2, Mathf.CeilToInt(clip.length * 15));
                        for (int k = 0; k < n; k++)
                        {
                            float t = clip.length * k / (n - 1);
                            Pose(h, clip, t);
                            var toHead = head.worldToLocalMatrix;
                            var recs = new System.Collections.Generic.List<(byte, int, Vector3)>();
                            for (int si = 0; si < skinned.Length; si++)
                            {
                                var r = skinned[si]; r.BakeMesh(baked, false);
                                var m = toHead * r.transform.localToWorldMatrix; var vs = baked.vertices;
                                byte src = (byte)(r == look.body ? 0 : 1);
                                for (int i = 0; i < vs.Length; i++) { var p = m.MultiplyPoint3x4(vs[i]); if (vb.Contains(p)) recs.Add((src, i, p)); }
                            }
                            foreach (var r in rigid)
                            {
                                var vs = r.GetComponent<MeshFilter>().sharedMesh.vertices; var m = toHead * r.transform.localToWorldMatrix;
                                for (int i = 0; i < vs.Length; i++) { var p = m.MultiplyPoint3x4(vs[i]); if (vb.Contains(p)) recs.Add((2, i, p)); }
                            }
                            w.Write(ci); w.Write(t); w.Write(recs.Count);
                            foreach (var (src, i, p) in recs) { w.Write(src); w.Write(i); w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                        }
                        if (ci % 6 == 0) yield return null;
                    }
                }
                Debug.Log($"[VisorClip] {id}: written ({skinned.Length} skinned, {rigid.Length} racket parts)");
                Object.Destroy(baked); Object.Destroy(h); yield return null;
            }
        }
    }
}
