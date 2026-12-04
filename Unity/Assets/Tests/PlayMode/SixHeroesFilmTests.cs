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
    /// SIX HEROES 12-01 (work/heroes-swap-1130/six): the three heroes of a sex (white, black, hispanic; one shared body) side by side on the game's
    /// hero prefab through the full MatchHeroLook path, playing the in-game tennis clips at 30 fps, plus per-hero portraits and racket close-ups.
    /// Frames: HERO_FILM_DIR/<sex>/f#####.png; stills HERO_FILM_DIR/<id>_{front,34,back,face,grip}.png. HERO_SEX filters.
    public class SixHeroesFilmTests
    {
        static string Dir => System.Environment.GetEnvironmentVariable("HERO_FILM_DIR") is { Length: > 0 } d ? d : "Library/Captures/six";
        static readonly string[] Clips =
        {
            "ReadyIdle", "Forehand", "Backhand", "Serve", "VolleyForehand", "Overhead", "RunForward", "ForehandWide", "SliceApproach",
            "VolleyBackhand", "Walk", "Intro_Wave", "Emote_FistPump",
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

        static GameObject Spawn(bool female, string id, Vector3 at)
        {
            Hero1130Body.Force = true; Hero1130Body.ForceId = id;
            var h = Object.Instantiate(Resources.Load<GameObject>(HeroAssets.Match(female)), at, Quaternion.identity);
            h.name = id;
            Hero1130Body.Force = null; Hero1130Body.ForceId = null;
            foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
            foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            return h;
        }

        static void Pose(GameObject h, AnimationClip c, float t)
        {
            var p = h.transform.position; c.SampleAnimation(h, t); h.transform.position = p;
            HeroFingerRig.Apply(h.GetComponentInChildren<MatchHeroLook>(true));
        }

        static Transform Bone(GameObject h, string n) => h.GetComponentsInChildren<Transform>(true).First(t => t.name == n);

        /// SKIN PASS 12-01: the dark smudge on the collarbone inside the shirt strap: one chest framing, one thing switched off per shot,
        /// so the shot where it disappears names the cause. HERO_FILM_IDS picks heroes (default the three men). Stills HERO_FILM_DIR/ab/<id>_<k>_<tag>.png
        [UnityTest, Timeout(3600000)]
        public IEnumerator SkinChestAB()
        {
            LogAssert.ignoreFailingMessages = true;
            var scene = SceneManager.CreateScene("SkinChestAB"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>(); cam.tag = "MainCamera";
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            GolfArcade.Tennis.TennisLook.LightScene(key); GolfArcade.Tennis.TennisLook.SetupPost(cam);
            var keyShadows = key.shadows;
            cam.clearFlags = RenderSettings.skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true; acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            string dir = Dir + "/ab"; Directory.CreateDirectory(dir);
            var idEnv = System.Environment.GetEnvironmentVariable("HERO_FILM_IDS");
            var ids = string.IsNullOrEmpty(idEnv) ? new[] { "white_male", "black_male", "hispanic_male" } : idEnv.Split(',');
            GameCapture.Save($"{dir}/_warmup.png", 1920, 1080); yield return null; yield return null;
            var neutralMask = new Texture2D(1, 1, TextureFormat.RGBA32, false, true); neutralMask.SetPixel(0, 0, new Color(1, .5f, 0, .35f)); neutralMask.Apply();
            bool tuck0 = KitTuck.Enabled, hide0 = Hero1130Body.HideCovered;
            // one fresh hero per shot: (tag, before spawn, after spawn on the hero)
            var shots = new List<(string tag, System.Action pre, System.Action<GameObject, SkinnedMeshRenderer, Material[]> post)>
            {
                ("normal", null, null),
                ("tuck_off", () => KitTuck.Enabled = false, null),
                ("hide_off", () => Hero1130Body.HideCovered = false, null),
                ("top_off", null, (h, body, mats) => { foreach (var r in h.GetComponentsInChildren<Renderer>(true)) if (r.name.Contains("Top")) r.enabled = false; }),
                ("mask_off", null, (h, body, mats) => { foreach (var m in mats) { if (m.HasProperty("_SkinMaskMap")) m.SetTexture("_SkinMaskMap", neutralMask); if (m.HasProperty("_SkinAO")) m.SetFloat("_SkinAO", 0); } }),
                ("normals_off", null, (h, body, mats) => { foreach (var m in mats) { if (m.HasProperty("_MacroScale")) m.SetFloat("_MacroScale", 0); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0); } }),
                ("facemap_off", null, (h, body, mats) => { foreach (var m in mats) if (m.HasProperty("_FaceMapOn")) m.SetFloat("_FaceMapOn", 0); }),
                ("albedo_white", null, (h, body, mats) => { foreach (var m in mats) if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.whiteTexture); }),
                ("shadows_off", () => key.shadows = LightShadows.None, null),
            };
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female"); int k = 0;
                foreach (var (tag, pre, post) in shots)
                {
                    pre?.Invoke();
                    var h = Spawn(female, id, Vector3.zero);
                    var ready = Clip(female, "ReadyIdle");
                    Pose(h, ready, 0); yield return null; Pose(h, ready, 0); yield return null;
                    foreach (var r in h.GetComponentsInChildren<Renderer>(true)) if (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0)) r.enabled = false;
                    var sk = h.GetComponentsInChildren<SkinnedMeshRenderer>(true); var body = sk.FirstOrDefault(r => r.sharedMaterial && r.sharedMaterial.shader.name.Contains("HeroFaceSkin")) ?? sk.OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
                    var mats = body.materials;
                    post?.Invoke(h, body, mats); body.materials = mats;
                    var look = Vector3.Lerp(Bone(h, "Neck").position, Bone(h, "UpperChest").position, .55f) + h.transform.forward * .07f;
                    cam.transform.position = look + h.transform.forward * .75f + Vector3.up * .04f; cam.transform.LookAt(look); cam.fieldOfView = 30; cam.nearClipPlane = .02f;
                    yield return null; yield return null;
                    GameCapture.Save($"{dir}/{id}_{k++}_{tag}.png", 1920, 1080);
                    var pickEnv = System.Environment.GetEnvironmentVariable("HERO_AB_PICK");   // "x,y" pixel in the 1920x1080 still: which body triangle is there
                    if (tag == "normal" && !string.IsNullOrEmpty(pickEnv))
                    {
                        var pp = pickEnv.Split(',').Select(float.Parse).ToArray();
                        var baked = new Mesh(); body.BakeMesh(baked, true);
                        var pg = new GameObject("pick"); pg.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
                        var mc = pg.AddComponent<MeshCollider>(); mc.sharedMesh = baked; Physics.queriesHitBackfaces = true; Physics.SyncTransforms();
                        cam.aspect = 1920f / 1080f; var lines = new List<string>();
                        var tris = baked.triangles; int[] subStart = Enumerable.Range(0, baked.subMeshCount).Select(sm => (int)baked.GetSubMesh(sm).indexStart / 3).ToArray();
                        for (int dy = -12; dy <= 12; dy += 4) for (int dx = -12; dx <= 12; dx += 4)
                        {
                            var ray = cam.ViewportPointToRay(new Vector3((pp[0] + dx) / 1920f, 1 - (pp[1] + dy) / 1080f, 0));
                            var hits = Physics.RaycastAll(ray, 5f).OrderBy(hh => hh.distance).ToArray();
                            lines.Add($"px {pp[0] + dx},{pp[1] + dy}: " + string.Join(" | ", hits.Take(3).Select(hh => { int t = hh.triangleIndex; int sm = subStart.Count(st => st <= t) - 1;
                                var v = new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] }; return $"tri {t} sub {sm} back {(Vector3.Dot(hh.normal, ray.direction) > 0 ? 1 : 0)} d {hh.distance:F4} v {v[0]},{v[1]},{v[2]} uv {hh.textureCoord.x:F5},{hh.textureCoord.y:F5} local {pg.transform.InverseTransformPoint(hh.point).x:F4},{pg.transform.InverseTransformPoint(hh.point).y:F4},{pg.transform.InverseTransformPoint(hh.point).z:F4}"; })));
                        }
                        File.WriteAllLines($"{dir}/{id}_pick.txt", lines); Object.Destroy(pg); Physics.queriesHitBackfaces = false;
                    }
                    if (tag == "normal") File.WriteAllLines($"{dir}/{id}_renderers.txt", h.GetComponentsInChildren<Renderer>(true).Select(r => $"{r.name} enabled={r.enabled} sub={(r is SkinnedMeshRenderer sr && sr.sharedMesh ? sr.sharedMesh.name + ' ' + sr.sharedMesh.subMeshCount : "")} mats={string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))}"));
                    Object.Destroy(h); yield return null;
                    KitTuck.Enabled = tuck0; Hero1130Body.HideCovered = hide0; key.shadows = keyShadows;
                }
            }
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator SixHeroesInMotion()
        {
            LogAssert.ignoreFailingMessages = true;
            var scene = SceneManager.CreateScene("SixHeroesFilm"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera"; cam.fieldOfView = 26;
            // exactly the game's tennis look: TennisLook.LightScene (sun, hero fill, hero rim, trilight ambient, haze, sky) and
            // TennisLook.SetupPost (the match camera's post-processing); SMAA high as AA
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            GolfArcade.Tennis.TennisLook.LightScene(key);
            GolfArcade.Tennis.TennisLook.SetupPost(cam);
            cam.clearFlags = RenderSettings.skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing; acd.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; floor.GetComponent<Renderer>().material.color = new Color(.30f, .45f, .62f);   // court blue
            string only = System.Environment.GetEnvironmentVariable("HERO_SEX");
            Directory.CreateDirectory(Dir);
            foreach (bool female in new[] { false, true })
            {
                string sex = female ? "female" : "male";
                if (!string.IsNullOrEmpty(only) && !only.ToLower().Split(',').Contains(sex)) continue;
                Directory.CreateDirectory($"{Dir}/{sex}");
                var ids = new[] { "white_" + sex, "black_" + sex, "hispanic_" + sex };
                var idEnv = System.Environment.GetEnvironmentVariable("HERO_FILM_IDS");   // e.g. pretrap_male,nowtrap_male (variants for side-by-sides)
                if (!string.IsNullOrEmpty(idEnv)) { ids = idEnv.Split(',').Where(i => i.EndsWith("_" + sex)).ToArray(); if (ids.Length == 0) continue; }
                var heroes = ids.Select((id, i) => Spawn(female, id, new Vector3((i - (ids.Length - 1) * .5f) * 1.45f, 0, 0))).ToArray();
                foreach (var h in heroes) Assert.IsTrue(h.GetComponentInChildren<MatchHeroLook>(true).IsHero1130, h.name + ": new body not installed");
                yield return null;
                var ready = Clip(female, "ReadyIdle");
                GameCapture.Save($"{Dir}/_warmup.png", 1920, 1080); yield return null; yield return null;   // MALE FACES 12-01: the first capture of a run came out empty
                // portraits (ReadyIdle start, others hidden)
                foreach (var h in heroes)
                {
                    foreach (var o in heroes) o.SetActive(o == h);
                    Pose(h, ready, 0); yield return null; Pose(h, ready, 0); yield return null; yield return null;
                    var x = h.transform.position;
                    var head = Bone(h, "Head").position;
                    var face = head + h.transform.forward * .08f + Vector3.up * .06f;   // between the eyes
                    var chest = Bone(h, "UpperChest").position;
                    foreach (var (tag, eye, look, fov) in new[] {
                        ("face", face + h.transform.forward * .62f, face, 30f),                                            // 1080p face, front
                        ("face34", face + Quaternion.Euler(0, 35, 0) * h.transform.forward * .62f + Vector3.up * .02f, face, 30f),
                        ("bust", chest + Quaternion.Euler(0, 25, 0) * h.transform.forward * 1.55f + Vector3.up * .10f, chest + Vector3.up * .12f, 30f),
                        ("side", chest + h.transform.right * 1.55f + Vector3.up * .12f, chest + Vector3.up * .14f, 30f),                  // neck + traps in profile
                        ("backbust", chest + Quaternion.Euler(0, 155, 0) * h.transform.forward * 1.55f + Vector3.up * .16f, chest + Vector3.up * .14f, 30f),
                        ("neck", Bone(h, "Neck").position + Quaternion.Euler(0, 50, 0) * h.transform.forward * .75f + Vector3.down * .04f, Bone(h, "Neck").position, 30f),   // SKIN PASS 12-01: throat + under-ear
                        ("neckL", Bone(h, "Neck").position + Quaternion.Euler(0, -50, 0) * h.transform.forward * .75f + Vector3.down * .04f, Bone(h, "Neck").position, 30f),
                        ("arms", chest + h.transform.forward * 2.6f + Vector3.down * .15f, chest + Vector3.down * .15f, 30f),          // both arms, front
                        ("armsback", chest - h.transform.forward * 2.6f + Vector3.down * .15f, chest + Vector3.down * .15f, 30f),
                        ("full", x + new Vector3(0, 1.0f, 4.4f), x + new Vector3(0, .88f, 0), 26f) })
                    {
                        bool faceShot = tag.StartsWith("face");   // the racket sits in front of the face in ReadyIdle: off for the face close-ups
                        foreach (var r in h.GetComponentsInChildren<Renderer>(true)) if (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0)) r.enabled = !faceShot;
                        cam.transform.position = eye; cam.transform.LookAt(look); cam.fieldOfView = fov; cam.nearClipPlane = .02f;
                        yield return null;
                        GameCapture.Save($"{Dir}/{h.name}_{tag}.png", 1920, 1080);
                    }
                    var fh = Clip(female, "Forehand");
                    if (fh)
                    {
                        Pose(h, fh, .45f * fh.length); yield return null;
                        var hand = Bone(h, "RightHand"); var target = hand.position + hand.up * .06f;
                        cam.transform.position = target + new Vector3(.15f, .12f, .45f); cam.transform.LookAt(target); yield return null;
                        GameCapture.Save($"{Dir}/{h.name}_grip.png", 1920, 1080);
                    }
                }
                if (System.Environment.GetEnvironmentVariable("HERO_FILM_PORTRAITS") == "1") { foreach (var h in heroes) Object.Destroy(h); yield return null; continue; }   // MALE FACES 12-01: stills only
                foreach (var o in heroes) o.SetActive(true);
                cam.fieldOfView = 26; cam.transform.position = new Vector3(0, 1.3f, 8.2f); cam.transform.LookAt(new Vector3(0, .9f, 0));
                int frame = 0; var log = new List<string>();
                var only2 = System.Environment.GetEnvironmentVariable("HERO_FILM_CLIPS");
            foreach (var clipName in string.IsNullOrEmpty(only2) ? Clips : only2.Split(','))
                {
                    var c = Clip(female, clipName);
                    if (!c) { log.Add($"{clipName}: MISSING"); continue; }
                    int n = Mathf.Max(1, Mathf.RoundToInt(c.length * 30));
                    log.Add($"{clipName}: frames {frame}-{frame + n - 1}");
                    for (int i = 0; i < n; i++)
                    {
                        foreach (var h in heroes) Pose(h, c, i / 30f);
                        yield return null;
                        GameCapture.Save($"{Dir}/{sex}/f{frame++:D5}.png", 1920, 1080);
                    }
                }
                File.WriteAllLines($"{Dir}/{sex}/clips.txt", log);
                foreach (var h in heroes) Object.Destroy(h);
                yield return null;
            }
        }
    }
}
