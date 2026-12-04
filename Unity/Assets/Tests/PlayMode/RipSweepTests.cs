#if UNITY_EDITOR   // uses the editor-only Hero1130Audit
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
    /// RIP SWEEP 12-02 (work/sport-outfits-install-1202/round3): every hero x outfit x clip x view through Hero1130Audit (poke / hole pixels).
    ///   sets: match (Assets/Characters/MatchHeroes/<Sex>/*.fbx: strokes, runs, emotes, intros), og (Resources/HeroMovesOG/<Sex>),
    ///         moves (Resources/HeroMoves/<Sex>: bowling + plaza), golf (the golfer rig, Resources/Hero/golfer_<m|f> takes)
    ///   env RIP_DIR, RIP_IDS (default white_male,white_female), RIP_OUTFITS (tennis,golf,bowling,kit), RIP_SETS (match,og,moves,golf),
    ///       RIP_STEP (s, default .15), RIP_CLIPS (name filter, comma list of substrings), RIP_VIS (worst samples saved per clip, default 2)
    /// Out: RIP_DIR/sweep.csv (one row per hero, outfit, set, clip), RIP_DIR/vis/<id>_<outfit>_<clip>_<t>_<view>.png
    public class RipSweepTests
    {
        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
        static readonly (string name, float yaw, float up, float dist, bool close)[] Views =
            { ("front", 0, .15f, 3.0f, false), ("back", 180, .15f, 3.0f, false), ("left", 90, .15f, 3.0f, false), ("right", -90, .15f, 3.0f, false), ("chest", 0, .05f, 1.25f, true) };

        static IEnumerable<AnimationClip> ClipsOf(string set, bool female)
        {
            string sex = female ? "Female" : "Male";
            switch (set)
            {
                case "match":
#if UNITY_EDITOR
                    foreach (var p in Directory.GetFiles($"Assets/Characters/MatchHeroes/{sex}", "*.fbx").OrderBy(x => x))
                    {
                        var c = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview"));
                        if (c) yield return c;
                    }
#endif
                    break;
                case "og": foreach (var c in Resources.LoadAll<AnimationClip>($"HeroMovesOG/{sex}").OrderBy(c => c.name)) yield return c; break;
                case "moves": foreach (var c in Resources.LoadAll<AnimationClip>($"HeroMoves/{sex}").Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name)) yield return c; break;
                case "perf":   // menu / match performance clips (ReadyIdle60 = the tennis menu pose, Idle, Matched)
                    foreach (var c in Resources.LoadAll<AnimationClip>("Tennis/Performance").Where(c => c.name.StartsWith(sex + "_")).OrderBy(c => c.name)) yield return c; break;
                case "golf": foreach (var c in Resources.LoadAll<AnimationClip>(HeroGolfer.PathFor(female)).Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name)) yield return c; break;
            }
        }

        static GameObject SpawnMatch(string outfit, bool female, string id)
        {
            Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = outfit;
            var h = Object.Instantiate(Resources.Load<GameObject>(HeroAssets.Match(female)), Vector3.zero, Quaternion.identity); h.name = id;
            Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
            foreach (var d in h.GetComponentsInChildren<HeroTennisDriver>(true)) d.enabled = false;
            foreach (var an in h.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            return h;
        }

        static (GameObject root, MatchHeroLook look) SpawnGolfer(string outfit, bool female, string id, Transform parent)
        {
            Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = outfit;
            HeroGolfer g = null;
            try { g = HeroGolfer.Build(parent, new HeroLook { Female = female }); }
            finally { Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null; }
            if (g == null || !g.Root) return (null, null);
            g.Root.transform.localPosition = Vector3.zero; g.Root.transform.localRotation = Quaternion.identity;
            foreach (var an in g.Root.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            return (g.Root, g.Root.GetComponent<MatchHeroLook>());
        }

        static readonly bool GamePass = System.Environment.GetEnvironmentVariable("RIP_GAME") != "0";
        static void GameFinish(MatchHeroLook look, HeroPoseSafety safety, HeroTennisDriver.ClipSlot? slotN, float t)
        {
            if (slotN is HeroTennisDriver.ClipSlot slot)
            {
                var c = slot.id; bool stroke = slot.contact > 0;
                safety.Apply(stroke || c == HeroTennisDriver.Clip.Ready, c == HeroTennisDriver.Clip.Serve,
                    stroke ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .28f, Mathf.Abs(t - slot.contact))) : 0,
                    c == HeroTennisDriver.Clip.Backhand || c == HeroTennisDriver.Clip.BackhandWide || c == HeroTennisDriver.Clip.Return || c == HeroTennisDriver.Clip.VolleyBackhand);
            }
            else safety.Apply(false);
            look.body?.GetComponent<HeroArmSkinning>()?.Apply();
            look.GetComponent<HeroShoulderDeformation>()?.Apply();
            look.GetComponent<HeroGarmentPoseCorrectives>()?.Apply();
            look.GetComponent<TailoredPoloDeformation>()?.Apply();
        }

        /// BAND 12-03 PROOF: beauty stills of chosen clip moments on the heroes, lit like the outfit films, the sweep's game pass applied.
        /// PROOF_SPEC = "outfit|set|clip|t1,t2|view1,view2;..." (set as RIP_SETS, views front/back/left/right/front34/close),
        /// PROOF_IDS (default all six), PROOF_DIR. Out: PROOF_DIR/<id>/<outfit>_<clip>_<t>_<view>.png (960 x 1200).
        [UnityTest, Timeout(36000000)]
        public IEnumerator ProofStills()
        {
            LogAssert.ignoreFailingMessages = true;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            string dir = Env("PROOF_DIR", "Library/Captures/proof"); Directory.CreateDirectory(dir);
            var ids = Env("PROOF_IDS", string.Join(",", Hero1130Body.Ids)).Split(',');
            var spec = Env("PROOF_SPEC", "tennis|match|Serve|0.6,1.0|front").Split(';').Where(x => x.Length > 0).Select(x => x.Split('|')).ToArray();
            var scene = SceneManager.CreateScene("ProofStills"); SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>(); cam.tag = "MainCamera";
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            TennisLook.LightScene(key); TennisLook.SetupPost(cam);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true; acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; floor.GetComponent<Renderer>().material.color = new Color(.30f, .45f, .62f);
            var holder = new GameObject("holder").transform;
            GameCapture.Save($"{dir}/_warmup.png", 480, 600); yield return null;
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female"); Directory.CreateDirectory($"{dir}/{id}");
                foreach (var e in spec)
                {
                    string outfit = e[0], set = e[1], cn = e[2]; var times = e[3].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)); var views = e[4].Split(',');
                    var clip = ClipsOf(set, female).FirstOrDefault(c => c.name == cn || c.name.EndsWith("_" + cn));
                    if (!clip) { Debug.LogWarning($"[Proof] no clip {cn} in {set}"); continue; }
                    GameObject h; MatchHeroLook look;
                    if (set == "golf") (h, look) = SpawnGolfer(outfit, female, id, holder);
                    else { h = SpawnMatch(outfit, female, id); look = h.GetComponentInChildren<MatchHeroLook>(true); }
                    foreach (var r in h.GetComponentsInChildren<Renderer>(true))
                        if (set != "golf" && outfit != "tennis" && (r.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent && r.transform.parent.name.IndexOf("Racket", System.StringComparison.OrdinalIgnoreCase) >= 0))) r.enabled = false;
                    yield return null;
                    HeroPoseSafety safety = null; HeroTennisDriver.ClipSlot? slot = null;
                    if (GamePass && set != "golf")
                    {
                        safety = new HeroPoseSafety(look);
                        for (float w = 0; safety.clearance != null && !safety.clearance.Ready && w < 20; w += Time.unscaledDeltaTime) yield return null;
                        var drv = h.GetComponentInChildren<HeroTennisDriver>(true);
                        if (drv) { drv.ResolvePerformanceClips(); foreach (var sl in drv.slots) if (sl.clip && sl.clip.name == clip.name) slot = sl; }
                    }
                    foreach (var t in times)
                    {
                        if (safety != null) { safety.clearance?.Reset(); yield return null; }
                        var p = h.transform.position; clip.SampleAnimation(h, Mathf.Min(t, clip.length)); h.transform.position = p; h.transform.rotation = Quaternion.identity;
                        if (set != "golf") HeroFingerRig.Apply(look);
                        if (safety != null) GameFinish(look, safety, slot, t);
                        look.body.forceMatrixRecalculationPerRender = true;
                        yield return null;
                        var hips = look.Bone(HumanBodyBones.Hips); var chest = look.Bone(HumanBodyBones.UpperChest) ?? hips;
                        var fwd = Vector3.ProjectOnPlane(hips.forward, Vector3.up); if (fwd.sqrMagnitude < .01f) fwd = Vector3.forward; fwd.Normalize();
                        foreach (var v in views)
                        {
                            float yaw = v == "back" ? 180 : v == "left" ? -90 : v == "right" ? 90 : v == "front34" ? 35 : 0; bool close = v == "close";
                            var at = close ? chest.position + Vector3.up * .05f : look.body.bounds.center;
                            cam.transform.position = at + Quaternion.AngleAxis(yaw, Vector3.up) * fwd * (close ? 1.3f : 3.6f) + Vector3.up * (close ? .1f : .15f);
                            cam.transform.LookAt(at); cam.fieldOfView = close ? 34 : 32; cam.nearClipPlane = .05f;
                            yield return null;
                            GameCapture.Save($"{dir}/{id}/{outfit}_{cn}_{t:0.00}_{v}.png", 960, 1200);
                        }
                    }
                    Object.Destroy(h); yield return null;
                }
            }
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator RipSweep()
        {
            LogAssert.ignoreFailingMessages = true;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // BAND 12-03: a placeholder-shaded first frame read as "0 px of everything"
#endif
            string dir = Env("RIP_DIR", "Library/Captures/rip"); Directory.CreateDirectory(dir); Directory.CreateDirectory($"{dir}/vis");
            var scene = SceneManager.CreateScene("RipSweep"); SceneManager.SetActiveScene(scene);
            var ids = Env("RIP_IDS", "white_male,white_female").Split(',');
            var outfits = Env("RIP_OUTFITS", "tennis,golf,bowling,kit").Split(',');
            var sets = Env("RIP_SETS", "match,og,moves,perf,golf").Split(',');
            float step = float.Parse(Env("RIP_STEP", ".15"), System.Globalization.CultureInfo.InvariantCulture);
            var filt = Env("RIP_CLIPS", "").Split(',').Where(x => x.Length > 0).ToArray();
            int visPer = int.Parse(Env("RIP_VIS", "2"));
            var csv = new StreamWriter($"{dir}/sweep.csv", false) { AutoFlush = true };
            csv.WriteLine("id,outfit,set,clip,samples,renders,poke_px_max,poke_blobs_max,hole_px_max,hole_blobs_max,fail_samples,worst_t,worst_view,worst_kind,enclosed_px_max,enclosed_blobs_max,hero_px_min,safety_ready");
            using var audit = new Hero1130Audit(512);
            var holder = new GameObject("holder").transform;
            int total = 0, fails = 0;
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                foreach (var outfit in outfits)
                    foreach (var set in sets)
                    {
                        GameObject h; MatchHeroLook look;
                        if (set == "golf") (h, look) = SpawnGolfer(outfit, female, id, holder);
                        else { h = SpawnMatch(outfit, female, id); look = h.GetComponentInChildren<MatchHeroLook>(true); }
                        if (!h || !look || !look.IsHero1130) { csv.WriteLine($"{id},{outfit},{set},SPAWN_FAILED,0,0,0,0,0,0,0,,,"); if (h) Object.Destroy(h); continue; }
                        yield return null;
                        string wornNote = Hero1130Body.Worn(look) ?? "kit";
                        // BAND 12-02 GAME PASS (RIP_GAME=0 = raw clips): what the game does after the animation every frame, so the sweep
                        // judges the pose the player sees: the arm clearance solve (HeroPoseSafety: hands / forearms / upper arms out of the
                        // body and the clothes, with HeroTennisDriver.Sample's lock / freedom / two-hand rules for its own clips, Apply(false)
                        // as HubHeroAnimator for the plaza, bowling and menu clips), then the garment post-passes the driver and the hub run.
                        HeroPoseSafety safety = null; var slotOf = new Dictionary<string, HeroTennisDriver.ClipSlot>();
                        if (GamePass && set != "golf")
                        {
                            safety = new HeroPoseSafety(look);
                            for (float w = 0; safety.clearance != null && !safety.clearance.Ready && w < 20; w += Time.unscaledDeltaTime) yield return null;
                            var drv = h.GetComponentInChildren<HeroTennisDriver>(true);
                            if (drv) { drv.ResolvePerformanceClips(); foreach (var sl in drv.slots) if (sl.clip && !slotOf.ContainsKey(sl.clip.name)) slotOf[sl.clip.name] = sl; }
                        }
                        foreach (var clip in ClipsOf(set, female))
                        {
                            if (filt.Length > 0 && !filt.Any(f => clip.name.Contains(f))) continue;
                            int samples = 0, renders = 0, pokeMax = 0, pokeBMax = 0, holeMax = 0, holeBMax = 0, failS = 0, vis = 0, encMax = 0, encBMax = 0; float wt = -1; string wv = "", wk = ""; int heroMin = int.MaxValue;
                            for (float t = 0; t <= clip.length + 1e-4f; t += step)
                            {
                                if (safety != null) { safety.clearance?.Reset(); yield return null; }   // a frame gap: the solve starts from scratch (dt 0, the diagnostic path), never eased from the last sample
                                var p = h.transform.position; clip.SampleAnimation(h, t); h.transform.position = p; h.transform.rotation = Quaternion.identity;
                                if (set != "golf") HeroFingerRig.Apply(look);
                                if (safety != null) GameFinish(look, safety, slotOf.TryGetValue(clip.name, out var sl0) ? sl0 : (HeroTennisDriver.ClipSlot?)null, t);
                                look.body.forceMatrixRecalculationPerRender = true;
                                yield return null;
                                samples++; bool fail = false;
                                var hips = look.Bone(HumanBodyBones.Hips); var chest = look.Bone(HumanBodyBones.UpperChest) ?? hips;
                                var fwd = Vector3.ProjectOnPlane(hips.forward, Vector3.up); if (fwd.sqrMagnitude < .01f) fwd = Vector3.forward; fwd.Normalize();
                                var bc = look.body.bounds.center;
                                foreach (var v in Views)
                                {
                                    var at = v.close ? chest.position + Vector3.up * .05f : bc;
                                    var dirv = Quaternion.AngleAxis(v.yaw, Vector3.up) * fwd;
                                    var eye = at + dirv * v.dist + Vector3.up * v.up;
                                    string visPath = vis < visPer ? $"{dir}/vis/{id}_{outfit}_{set}_{clip.name}_{t:0.00}_{v.name}.png" : null;
                                    var r = audit.Measure(look, eye, at, v.close ? 40 : 42, visPath); renders++; heroMin = Mathf.Min(heroMin, r.heroPx);
                                    encMax = Mathf.Max(encMax, r.enclosed); encBMax = Mathf.Max(encBMax, r.enclosedBlobs);
                                    if (r.pokeBlobs > 0 || r.holeBlobs > 0 || r.enclosedBlobs > 0)
                                    {
                                        fail = true; if (visPath != null) vis++;
                                        if (r.poke + r.hole > pokeMax + holeMax) { wt = t; wv = v.name; wk = r.pokeBlobs > 0 ? "poke" : r.holeBlobs > 0 ? "hole" : "enclosed"; }
                                    }
                                    pokeMax = Mathf.Max(pokeMax, r.poke); pokeBMax = Mathf.Max(pokeBMax, r.pokeBlobs); holeMax = Mathf.Max(holeMax, r.hole); holeBMax = Mathf.Max(holeBMax, r.holeBlobs);
                                }
                                if (fail) failS++;
                            }
                            total++; if (failS > 0) fails++;
                            csv.WriteLine($"{id},{outfit},{set},{clip.name},{samples},{renders},{pokeMax},{pokeBMax},{holeMax},{holeBMax},{failS},{(wt >= 0 ? wt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "")},{wv},{wk},{encMax},{encBMax},{(heroMin == int.MaxValue ? 0 : heroMin)},{(safety == null ? -1 : safety.clearance != null && safety.clearance.Ready ? 1 : 0)}");
                        }
                        Debug.Log($"[RipSweep] {id} {outfit} ({wornNote}) {set} done, cells {total}, failing {fails}");
                        Object.Destroy(h); yield return null;
                    }
            }
            csv.Close();
            Debug.Log($"[RipSweep] DONE cells {total}, failing {fails} -> {dir}/sweep.csv");
        }
    }
}

#endif
