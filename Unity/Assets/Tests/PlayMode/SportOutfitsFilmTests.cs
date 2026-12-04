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
    /// SPORT OUTFITS 12-02 (work/sport-outfits-install-1202): the three heroes of a sex side by side in each sport's outfit (tennis / golf / bowling,
    /// on that sport's hero prefab, the game's MatchHeroLook path and tennis match light), stills + three colourways, then the in-game tennis clips
    /// (idle + strokes) as a motion stress test with two numbers per hero per sampled frame:
    ///   poke  = drawn body vertices inside a garment's cloth volume or lying over a garment (rays along +-normal against the baked garments)
    ///   tear  = garment edges stretched past 1.6x / 2.0x of their idle length (skinning tears)
    /// Out: OUTFIT_FILM_DIR (default Library/Captures/outfits): <sport>_<sex>_{front,34,back,side,cw1..3,close_*}.png, <sport>_<sex>/f#####.png,
    /// metrics.json. OUTFIT_SPORTS / HERO_SEX / OUTFIT_CLIPS narrow it; OUTFIT_FRAMES=0 = stills only.
    public class SportOutfitsFilmTests
    {
        static string Dir => System.Environment.GetEnvironmentVariable("OUTFIT_FILM_DIR") is { Length: > 0 } d ? d : "Library/Captures/outfits";
        static readonly string[] Clips = { "ReadyIdle", "Forehand", "Serve", "ForehandWide" };
        const int MaskLayer = 31;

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

        static string PrefabPath(string sport, bool female) => sport == "golf" ? HeroAssets.GolfKitPrefab(female) : sport == "bowling" ? HeroAssets.Bowling(female) : HeroAssets.Match(female);

        static GameObject Spawn(string sport, bool female, string id, Vector3 at)
        {
            Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = sport;
            var h = Object.Instantiate(Resources.Load<GameObject>(PrefabPath(sport, female)), at, Quaternion.identity);
            h.name = id;
            Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
            foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
            foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            foreach (var r in h.GetComponentsInChildren<Renderer>(true))
                if (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0)) r.enabled = false;
            return h;
        }

        static void Pose(GameObject h, AnimationClip c, float t)
        {
            var p = h.transform.position; c.SampleAnimation(h, t); h.transform.position = p;
            HeroFingerRig.Apply(h.GetComponentInChildren<MatchHeroLook>(true));
        }

        /// per-hero measuring state
        sealed class Probe
        {
            public MatchHeroLook look; public List<(string part, SkinnedMeshRenderer r)> garments;
            public Mesh bodyBaked = new Mesh(); public int[] drawn;
            public List<(Mesh baked, MeshCollider col, int[] e, float[] rest)> g = new List<(Mesh, MeshCollider, int[], float[])>();
            public int pokeMax, tear16Max, tear20Max, frames; public long pokeSum; public float stretchMax; public int pokeWorstFrame = -1;
            public HashSet<int> idlePoke;   // vertices already flagged in the idle reference frame (skin inside shoes / socks, hands): not counted
        }

        static Matrix4x4 W(Transform t) => Matrix4x4.TRS(t.position, t.rotation, Vector3.one);

        static Probe MakeProbe(GameObject h)
        {
            var look = h.GetComponentInChildren<MatchHeroLook>(true);
            var p = new Probe { look = look, garments = Hero1130Body.Garments(look) };
            var bm = look.body.sharedMesh; var set = new HashSet<int>();
            for (int s = 0; s < bm.subMeshCount; s++) foreach (var i in bm.GetTriangles(s)) set.Add(i);
            p.drawn = set.ToArray();
            foreach (var (part, r) in p.garments)
            {
                var go = new GameObject("probe_" + part) { layer = MaskLayer }; var col = go.AddComponent<MeshCollider>();
                col.cookingOptions = MeshColliderCookingOptions.None;
                var t = r.sharedMesh.triangles; var e = new List<int>(); var seen = new HashSet<long>();
                for (int k = 0; k < t.Length; k += 3)
                    for (int j = 0; j < 3; j++)
                    {
                        int a = t[k + j], b = t[k + (j + 1) % 3]; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        if (seen.Add(key)) { e.Add(a); e.Add(b); }
                    }
                p.g.Add((new Mesh(), col, e.ToArray(), null));
            }
            return p;
        }

        static void Measure(Probe p, int frame)
        {
            // bake the garments into world colliders + stretch vs the idle frame
            int t16 = 0, t20 = 0; float smax = 0;
            for (int i = 0; i < p.g.Count; i++)
            {
                var (baked, col, e, rest) = p.g[i]; var r = p.garments[i].r;
                r.BakeMesh(baked, true); var v = baked.vertices; var M = W(r.transform);
                for (int k = 0; k < v.Length; k++) v[k] = M.MultiplyPoint3x4(v[k]);
                baked.vertices = v; baked.RecalculateBounds();
                col.sharedMesh = null; col.sharedMesh = baked;
                var len = new float[e.Length / 2];
                for (int k = 0; k < len.Length; k++) len[k] = (v[e[2 * k]] - v[e[2 * k + 1]]).magnitude;
                if (rest == null) { p.g[i] = (baked, col, e, len); continue; }
                for (int k = 0; k < len.Length; k++)
                {
                    if (rest[k] < .002f) continue;   // shell rim edges (1.5 mm)
                    float s = len[k] / rest[k]; if (s > smax) smax = s; if (s > 1.6f) t16++; if (s > 2f) t20++;
                }
            }
            Physics.SyncTransforms();
            // drawn body vertices inside a cloth volume or lying over a garment
            var body = p.look.body; body.BakeMesh(p.bodyBaked, true); var bv = p.bodyBaked.vertices; var bn = p.bodyBaked.normals; var BM = W(body.transform);
            bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true; int mask = 1 << MaskLayer, poke = 0;
            var flagged = new HashSet<int>();
            foreach (var i in p.drawn)
            {
                var x = BM.MultiplyPoint3x4(bv[i]); var n = BM.MultiplyVector(bn[i]).normalized;
                if (Physics.Raycast(x + n * .0005f, n, out var hit, .015f, mask) && Dot(hit, n) > 0) { flagged.Add(i); continue; }   // inside the cloth sheet's back side
                if (Physics.Raycast(x + n * .0005f, -n, out hit, .008f, mask) && Dot(hit, n) > 0) flagged.Add(i);                     // skin over the cloth
            }
            if (p.idlePoke == null) p.idlePoke = flagged;
            foreach (var i in flagged) if (!p.idlePoke.Contains(i)) poke++;
            Physics.queriesHitBackfaces = back;
            if (p.frames > 0 || frame > 0)
            {
                p.frames++; p.pokeSum += poke; if (poke > p.pokeMax) { p.pokeMax = poke; p.pokeWorstFrame = frame; }
                p.tear16Max = Mathf.Max(p.tear16Max, t16); p.tear20Max = Mathf.Max(p.tear20Max, t20); p.stretchMax = Mathf.Max(p.stretchMax, smax);
            }
        }

        /// the face normal of the hit triangle (front side), from the baked collider mesh
        static float Dot(RaycastHit hit, Vector3 n)
        {
            var mc = hit.collider as MeshCollider; if (!mc || hit.triangleIndex < 0) return Vector3.Dot(hit.normal, n);
            var m = mc.sharedMesh; var t = m.triangles; var v = m.vertices; int k = hit.triangleIndex * 3;
            var fn = Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]);
            return Vector3.Dot(fn, n);
        }

        /// RIP ROUND 12-02: front close-ups of the shoulders through the serve / overhead (Adnan: "the tennis serve from the front: the
        /// shoulder ripping"), each hero alone, every 2nd frame. CLOSE_DIR/<sport>_<id>/<clip>_f###.png. OUTFIT_SPORTS, HERO_FILM_IDS, CLOSE_CLIPS narrow it.
        [UnityTest, Timeout(3600000)]
        public IEnumerator ShoulderCloseups()
        {
            LogAssert.ignoreFailingMessages = true;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            string dir = System.Environment.GetEnvironmentVariable("CLOSE_DIR") is { Length: > 0 } d ? d : "Library/Captures/close";
            var scene = SceneManager.CreateScene("ShoulderClose"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>(); cam.tag = "MainCamera";
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            TennisLook.LightScene(key); TennisLook.SetupPost(cam);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true; acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var sports = (System.Environment.GetEnvironmentVariable("OUTFIT_SPORTS") is { Length: > 0 } ss ? ss : "tennis").Split(',');
            var idEnv = System.Environment.GetEnvironmentVariable("HERO_FILM_IDS");
            var ids = string.IsNullOrEmpty(idEnv) ? Hero1130Body.Ids : idEnv.Split(',');
            var clips = (System.Environment.GetEnvironmentVariable("CLOSE_CLIPS") is { Length: > 0 } cc ? cc : "Serve,Overhead").Split(',');
            GameCapture.Save($"{dir}/_warmup.png", 960, 960); yield return null;
            foreach (var sport in sports)
                foreach (var id in ids)
                {
                    bool female = id.EndsWith("_female");
                    var h = Spawn(sport, female, id, Vector3.zero); yield return null;
                    var look = h.GetComponentInChildren<MatchHeroLook>(true);
                    Directory.CreateDirectory($"{dir}/{sport}_{id}");
                    foreach (var cn in clips)
                    {
                        var c = Clip(female, cn); if (!c) continue;
                        int n = Mathf.Max(1, Mathf.RoundToInt(c.length * 30));
                        int stepF = int.TryParse(System.Environment.GetEnvironmentVariable("CLOSE_STEP"), out var sf) && sf > 0 ? sf : 2;
                        for (int i = 0; i < n; i += stepF)
                        {
                            Pose(h, c, i / 30f); yield return null;
                            var chest = look.Bone(HumanBodyBones.UpperChest).position; var fwd = Vector3.ProjectOnPlane(look.Bone(HumanBodyBones.Hips).forward, Vector3.up).normalized;
                            if (fwd.sqrMagnitude < .1f) fwd = Vector3.forward;
                            // BAND 12-02: CLOSE_VIEWS = front,back,left,right (default front): the rip sweep's failing views
                            foreach (var view in (System.Environment.GetEnvironmentVariable("CLOSE_VIEWS") is { Length: > 0 } cv ? cv : "front").Split(','))
                            {
                                float yaw = view == "back" ? 180 : view == "left" ? -90 : view == "right" ? 90 : 0;
                                var dv = Quaternion.AngleAxis(yaw, Vector3.up) * fwd;
                                cam.transform.position = chest + dv * 1.25f + Vector3.up * .12f; cam.transform.LookAt(chest + Vector3.up * .12f); cam.fieldOfView = 34; cam.nearClipPlane = .05f;
                                yield return null;
                                GameCapture.Save($"{dir}/{sport}_{id}/{cn}_f{i:D3}{(view == "front" ? "" : "_" + view)}.png", 960, 960);
                            }
                        }
                    }
                    Object.Destroy(h); yield return null;
                }
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator SportOutfitsOnSixHeroes()
        {
            LogAssert.ignoreFailingMessages = true;
#if UNITY_EDITOR
            bool asyncWas = UnityEditor.ShaderUtil.allowAsyncCompilation; UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // first-use cloth variants drew nothing
#endif
            var scene = SceneManager.CreateScene("SportOutfitsFilm"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera"; cam.fieldOfView = 26;
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            TennisLook.LightScene(key); TennisLook.SetupPost(cam);
            cam.clearFlags = RenderSettings.skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing; acd.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; floor.GetComponent<Renderer>().material.color = new Color(.30f, .45f, .62f);
            Directory.CreateDirectory(Dir);
            var sports = (System.Environment.GetEnvironmentVariable("OUTFIT_SPORTS") is { Length: > 0 } ss ? ss : "tennis,golf,bowling").Split(',');
            string only = System.Environment.GetEnvironmentVariable("HERO_SEX");
            bool frames = System.Environment.GetEnvironmentVariable("OUTFIT_FRAMES") != "0";
            var clipNames = System.Environment.GetEnvironmentVariable("OUTFIT_CLIPS") is { Length: > 0 } cs ? cs.Split(',') : Clips;
            var metrics = new List<string>(); var failures = new List<string>();
            GameCapture.Save($"{Dir}/_warmup.png", 1920, 1080); yield return null; yield return null;
            foreach (var sport in sports)
                foreach (bool female in new[] { false, true })
                {
                    string sex = female ? "female" : "male";
                    if (!string.IsNullOrEmpty(only) && !only.ToLower().Split(',').Contains(sex)) continue;
                    var ids = new[] { "white_" + sex, "black_" + sex, "hispanic_" + sex };
                    var heroes = ids.Select((id, i) => Spawn(sport, female, id, new Vector3((i - 1) * 1.45f, 0, 0))).ToArray();
                    yield return null;
                    foreach (var h in heroes)
                    {
                        var look = h.GetComponentInChildren<MatchHeroLook>(true);
                        var parts = string.Join(",", Hero1130Body.Garments(look).Select(g => g.part).OrderBy(x => x));
                        var cull = string.Join(",", Hero1130Body.Garments(look).Where(g => g.part == "Top" || g.part == "Bottom")
                            .Select(g => $"{g.part}:{g.r.sharedMaterial.shader.name}:cull={(g.r.sharedMaterial.HasProperty("_Cull") ? g.r.sharedMaterial.GetFloat("_Cull") : -1)}"));
                        parts += " | " + cull;
                        string worn = Hero1130Body.Worn(look);
                        metrics.Add($"{{\"sport\":\"{sport}\",\"id\":\"{h.name}\",\"hero1130\":{(look.IsHero1130 ? "true" : "false")},\"worn\":\"{worn}\",\"parts\":\"{parts}\"}}");
                        if (!look.IsHero1130 || worn != sport) failures.Add($"{sport} {h.name}: hero1130={look.IsHero1130} worn={worn}");
                    }
                    var ready = Clip(female, "ReadyIdle");
                    bool bind = System.Environment.GetEnvironmentVariable("OUTFIT_DEBUG_BIND") == "1";
                    if (System.Environment.GetEnvironmentVariable("OUTFIT_DEBUG_NOBODY") == "1") foreach (var h in heroes) h.GetComponentInChildren<MatchHeroLook>(true).body.enabled = false;
                    if (!bind) foreach (var h in heroes) Pose(h, ready, 0);
                    yield return null; if (!bind) foreach (var h in heroes) Pose(h, ready, 0); yield return null;
                    var mid = new Vector3(0, .88f, 0);
                    foreach (var (tag, eye) in new[] { ("front", new Vector3(0, 1.0f, 7.6f)), ("34", Quaternion.Euler(0, 35, 0) * new Vector3(0, 1.0f, 7.6f)),
                                                       ("back", new Vector3(0, 1.0f, -7.6f)), ("side", new Vector3(7.6f, 1.0f, 0)) })
                    {
                        cam.transform.position = eye; cam.transform.LookAt(mid); cam.fieldOfView = 26; cam.nearClipPlane = .05f; yield return null;
                        GameCapture.Save($"{Dir}/{sport}_{sex}_{tag}.png", 1920, 1080);
                    }
                    // close-ups on the white hero: neckline, waist / hem, legs / hems
                    var w = heroes[0]; var wl = w.GetComponentInChildren<MatchHeroLook>(true);
                    var neck = wl.Bone(HumanBodyBones.Neck).position; var hips = wl.Bone(HumanBodyBones.Hips).position; var knee = wl.Bone(HumanBodyBones.LeftLowerLeg).position;
                    foreach (var (tag, at, dist) in new[] { ("close_neck", neck + Vector3.down * .10f, .75f), ("close_waist", hips + Vector3.up * .05f, 1.0f), ("close_legs", knee + Vector3.down * .12f, 1.15f) })
                        foreach (var (side, yaw) in new[] { ("f", 20f), ("b", 200f) })
                        {
                            cam.transform.position = at + Quaternion.Euler(0, yaw, 0) * Vector3.forward * dist + Vector3.up * .05f; cam.transform.LookAt(at); cam.fieldOfView = 30; yield return null;
                            GameCapture.Save($"{Dir}/{sport}_{sex}_{tag}_{side}.png", 1920, 1080);
                        }
                    // colourways (locker picks: light, dark, saturated) + the colour gate
                    var cws = new[] { (new Color(.93f, .93f, .92f), new Color(.10f, .12f, .20f)), (new Color(.08f, .09f, .12f), new Color(.55f, .45f, .30f)), (new Color(.85f, .12f, .15f), new Color(.10f, .55f, .30f)) };
                    cam.transform.position = new Vector3(0, 1.0f, 7.6f); cam.transform.LookAt(mid); cam.fieldOfView = 26;
                    for (int k = 0; k < cws.Length; k++)
                    {
                        foreach (var h in heroes)
                        {
                            var look = h.GetComponentInChildren<MatchHeroLook>(true);
                            look.SetKit(cws[k].Item1, cws[k].Item2, new Color(0, 0, 0, 0));
                            foreach (var (part, r) in Hero1130Body.Garments(look))
                            {
                                if (part != "Top" && part != "Bottom") continue;
                                var c = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : r.sharedMaterial.color;
                                var want = part == "Top" ? cws[k].Item1 : cws[k].Item2;
                                bool ok = Mathf.Abs((c.r - c.b) - (want.r - want.b)) < .35f && Mathf.Abs(c.grayscale - want.grayscale) < .35f;
                                if (!ok) failures.Add($"{sport} {h.name} {part} colourway {k + 1}: material {c} vs pick {want}");
                            }
                        }
                        yield return null;
                        GameCapture.Save($"{Dir}/{sport}_{sex}_cw{k + 1}.png", 1920, 1080);
                    }
                    foreach (var h in heroes) h.GetComponentInChildren<MatchHeroLook>(true).SetKit(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0));
                    if (frames)
                    {
                        Directory.CreateDirectory($"{Dir}/{sport}_{sex}");
                        cam.fieldOfView = 26; cam.transform.position = new Vector3(0, 1.3f, 8.2f); cam.transform.LookAt(new Vector3(0, .9f, 0));
                        var probes = heroes.Select(MakeProbe).ToArray();
                        foreach (var h in heroes) Pose(h, ready, 0); yield return null;
                        foreach (var p in probes) Measure(p, 0);   // idle edge lengths
                        int frame = 0; var log = new List<string>();
                        foreach (var clipName in clipNames)
                        {
                            var c = Clip(female, clipName);
                            if (!c) { log.Add($"{clipName}: MISSING"); continue; }
                            int n = Mathf.Max(1, Mathf.RoundToInt(c.length * 30));
                            log.Add($"{clipName}: frames {frame}-{frame + n - 1}");
                            for (int i = 0; i < n; i++)
                            {
                                foreach (var h in heroes) Pose(h, c, i / 30f);
                                yield return null;
                                GameCapture.Save($"{Dir}/{sport}_{sex}/f{frame:D5}.png", 1920, 1080);
                                if (frame % 2 == 1) foreach (var p in probes) Measure(p, frame);
                                frame++;
                            }
                        }
                        File.WriteAllLines($"{Dir}/{sport}_{sex}/clips.txt", log);
                        foreach (var p in probes)
                        {
                            metrics.Add($"{{\"sport\":\"{sport}\",\"id\":\"{p.look.transform.root.name}\",\"frames\":{p.frames},\"poke_max\":{p.pokeMax},\"poke_worst_frame\":{p.pokeWorstFrame},\"poke_mean\":{(p.frames > 0 ? p.pokeSum / (float)p.frames : 0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)},\"drawn_verts\":{p.drawn.Length},\"edges_over_1_6x_max\":{p.tear16Max},\"edges_over_2x_max\":{p.tear20Max},\"stretch_max\":{p.stretchMax.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}, \"idle_flagged\":{(p.idlePoke?.Count ?? 0)}}}");
                            foreach (var g in p.g) { if (g.col) Object.Destroy(g.col.gameObject); Object.Destroy(g.baked); }
                        }
                    }
                    foreach (var h in heroes) Object.Destroy(h);
                    yield return null;
                }
            File.WriteAllText($"{Dir}/metrics.json", "[\n" + string.Join(",\n", metrics) + "\n]\n");
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = asyncWas;
#endif
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }
}
