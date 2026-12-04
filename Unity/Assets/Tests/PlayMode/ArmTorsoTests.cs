using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GolfArcade.Bowling;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GolfArcade.PlayTests
{
    /// ARM-TORSO 12-02 (work/armtorso-1202): upper arm / elbow depth inside the torso, every frame (60 Hz) of every tennis clip the match
    /// driver plays (HeroTennisDriver.Sample: the game's own post-animation passes) and every bowling Bowl_* clip (the real BowlingHero +
    /// HubHeroAnimator frame), all six heroes, before and after HeroArmTorsoGuard (its live smoothing at 60 Hz). Also the hands', the racket
    /// grip's and the elbows' world paths (identical-contact and pop gates).
    ///   env ARMT_DIR (out), ARMT_IDS (default all six), ARMT_CLIPS (name substrings), ARMT_STEP (bowling, s; default 1/30)
    /// Out: ARMT_DIR/tennis.csv, bowling.csv (one row per hero x clip x frame).
    public class ArmTorsoTests
    {
        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
        static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
        const string Head = "id,clip,t,share,bLs,bLo,bRs,bRo,aLs,aLo,aRs,aRo,swL,swR,needL,needR,whereL,whereR,dHandL,dHandR,dRotL,dRotR,dGrip,dGripRot,bElL_x,bElL_y,bElL_z,bElR_x,bElR_y,bElR_z,aElL_x,aElL_y,aElL_z,aElR_x,aElR_y,aElR_z,yaw,roll,bakeL,bakeR,netL,netR,pro";

        struct Snap { public Vector3 hl, hr, g, el, er; public Quaternion ql, qr, qg; }
        static Snap Take(MatchHeroLook look)
        {
            var s = new Snap();
            var l = look.Bone(HumanBodyBones.LeftHand); var r = look.Bone(HumanBodyBones.RightHand);
            s.hl = l.position; s.ql = l.rotation; s.hr = r.position; s.qr = r.rotation;
            s.el = look.Bone(HumanBodyBones.LeftLowerArm).position; s.er = look.Bone(HumanBodyBones.RightLowerArm).position;
            if (look.racketGrip) { s.g = look.racketGrip.position; s.qg = look.racketGrip.rotation; } else s.qg = Quaternion.identity;
            return s;
        }
        /// Exact small turn (deg) between two rotations: the largest chord of the rotated axes (Quaternion.Angle reads 0.16 deg for a 1e-6 dot round-off).
        static float Turn(Quaternion a, Quaternion b) => 2 * Mathf.Asin(Mathf.Min(1, Mathf.Max(Vector3.Distance(a * Vector3.right, b * Vector3.right), Mathf.Max(Vector3.Distance(a * Vector3.up, b * Vector3.up), Vector3.Distance(a * Vector3.forward, b * Vector3.forward))) * .5f)) * Mathf.Rad2Deg;
        static string Row(string id, string clip, float t, float share, HeroArmTorso.ArmDepth bl, HeroArmTorso.ArmDepth br, HeroArmTorso.ArmDepth al, HeroArmTorso.ArmDepth ar, float[] app, float[] need, Snap b, Snap a, HeroArmTorsoBake.Fix fx = default)
            => string.Join(",", id, clip, F(t), F(share), F(bl.skin), F(bl.outer), F(br.skin), F(br.outer), F(al.skin), F(al.outer), F(ar.skin), F(ar.outer),
                F(app[0] + fx.swL), F(app[1] + fx.swR), F(need[0]), F(need[1]), bl.where.Replace(",", ";"), br.where.Replace(",", ";"),
                F(Vector3.Distance(b.hl, a.hl)), F(Vector3.Distance(b.hr, a.hr)), F(Turn(b.ql, a.ql)), F(Turn(b.qr, a.qr)),
                F(Vector3.Distance(b.g, a.g)), F(Turn(b.qg, a.qg)), V(b.el), V(b.er), V(a.el), V(a.er), F(fx.yaw), F(fx.roll), F(fx.swL), F(fx.swR), F(app[0]), F(app[1]), F(fx.pro));
        /// BAKE 12-03: the baked fix of the pose now (the pose is restored when a wrist would be out of reach).
        static HeroArmTorsoBake.Fix Bake(HeroArmTorso solver, HeroArmTorsoBake.Fix fx)
        {
            if (!fx.Any) return fx;
            float k = solver.ApplyFixSafe(fx.yaw, fx.roll, fx.swL, fx.swR, fx.pro);
            if (k < 1) Debug.LogWarning($"[ArmTorso] bake: wrist out of reach, torso part x{k}");
            fx.yaw *= Mathf.Max(0, k); fx.roll *= Mathf.Max(0, k); fx.pro *= Mathf.Max(0, k); if (k < 0) fx.swL = fx.swR = 0;
            return fx;
        }

        static readonly HeroTennisDriver.Clip[] TennisClips =
        {
            HeroTennisDriver.Clip.Forehand, HeroTennisDriver.Clip.Backhand, HeroTennisDriver.Clip.ForehandWide, HeroTennisDriver.Clip.ForehandShort,
            HeroTennisDriver.Clip.BackhandWide, HeroTennisDriver.Clip.ForehandOpen, HeroTennisDriver.Clip.SliceApproach, HeroTennisDriver.Clip.Return,
            HeroTennisDriver.Clip.Volley, HeroTennisDriver.Clip.VolleyBackhand, HeroTennisDriver.Clip.Serve, HeroTennisDriver.Clip.Smash,
            HeroTennisDriver.Clip.Ready, HeroTennisDriver.Clip.Idle, HeroTennisDriver.Clip.Walk, HeroTennisDriver.Clip.RunForward, HeroTennisDriver.Clip.RunRight,
            HeroTennisDriver.Clip.RunLeft, HeroTennisDriver.Clip.SplitToForehand, HeroTennisDriver.Clip.SplitToBackhand, HeroTennisDriver.Clip.RecoverCenter,
        };
        static bool IsStroke(HeroTennisDriver.Clip c) => c <= HeroTennisDriver.Clip.Smash ? c >= HeroTennisDriver.Clip.Forehand && c != HeroTennisDriver.Clip.RunForward
            : c >= HeroTennisDriver.Clip.ForehandWide && c <= HeroTennisDriver.Clip.ForehandOpen;

        [UnityTest, Timeout(36000000)]
        public IEnumerator TennisSweep()
        {
            LogAssert.ignoreFailingMessages = true;
            string dir = Env("ARMT_DIR", "Library/Captures/armtorso"); Directory.CreateDirectory(dir);
            var ids = Env("ARMT_IDS", string.Join(",", Hero1130Body.Ids)).Split(',');
            var filt = Env("ARMT_CLIPS", "").Split(',').Where(x => x.Length > 0).ToArray();
            using var csv = new StreamWriter($"{dir}/tennis.csv", false) { AutoFlush = true }; csv.WriteLine(Head);
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
            var game = Object.FindFirstObjectByType<TennisGame>();
            while (!game || !game.Initialized) { yield return null; game = Object.FindFirstObjectByType<TennisGame>(); }
            game.ManualSimulation = true; game.enabled = false; Time.captureFramerate = 60;
            string valT = Env("ARMT_VALIDATE", "white_female:BackhandWide:0.4");
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                foreach (var set in female && Env("ARMT_RAW", "0") == "1" ? new[] { "game", "raw" } : new[] { "game" })
                {
                    // raw: the women's own match clips (HERO_MATCHED_CLIPS=0: what the outfit rip sweep sampled) through the same driver
                    System.Environment.SetEnvironmentVariable("HERO_MATCHED_CLIPS", set == "raw" ? "0" : null);
                    Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = "tennis";
                    game.SelectCharacter(!female); yield return null;   // (a real rebuild for the next pick)
                    game.SelectCharacter(female); yield return null; yield return null;
                    Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
                    var driver = game.Player.GetComponentInChildren<HeroTennisDriver>();
                    var look = driver.matchLook; driver.enabled = false;
                    var guard = look.GetComponent<HeroArmTorsoGuard>(); if (guard) guard.enabled = false;
                    var solver = new HeroArmTorso(look);
                    for (float w = 0; !solver.Ready && w < 30; w += Time.unscaledDeltaTime) yield return null;
                    Debug.Log($"[ArmTorso] tennis {id} {set} worn {Hero1130Body.Worn(look)} solver {solver.Ready}");
                    foreach (var c in TennisClips)
                    {
                        if (filt.Length > 0 && !filt.Any(f => c.ToString().Contains(f))) continue;
                        float len = driver.LengthOf(c); if (len <= 0) continue;
                        float share = IsStroke(c) ? 1 : 0; string name = (set == "raw" ? "raw:" : "") + c;
                        var app = new float[2]; var need = new float[2];
                        // BAKE 12-03: played as the game plays it (one sample per rendered frame at 60 Hz: HeroPoseSafety's clearance smooths frame to frame)
                        for (int i = 0; i < 10; i++) { yield return null; driver.Sample(c, 0); }
                        for (int f = 0; f * (1 / 60f) <= len + 1e-4f; f++)
                        {
                            float t = f / 60f;
                            yield return null; driver.Sample(c, t);
                            var bl = solver.Measure(0); var br = solver.Measure(1); var b = Take(look);
                            bool val = valT == $"{id}:{c}:{t:0.0#}" || valT.Split('|').Contains($"{id}:{c}:{t.ToString("0.0#", CultureInfo.InvariantCulture)}");
                            if (val) { yield return new WaitForEndOfFrame(); Validate(look, solver, $"{dir}/validate_{id}_{set}_{c}_{t:0.00}_before"); }   // (the frame skinned this pose)
                            var fx = Bake(solver, HeroArmTorsoBake.Mix(female, driver.BakeMix));
                            solver.Step(share, f == 0 ? 0 : 1 / 60f, app, need);
                            if (val) { yield return null; yield return new WaitForEndOfFrame(); Validate(look, solver, $"{dir}/validate_{id}_{set}_{c}_{t:0.00}_after"); }
                            var al = solver.Measure(0); var ar = solver.Measure(1); var a = Take(look);
                            csv.WriteLine(Row(id, name, t, share, bl, br, al, ar, app, need, b, a, fx));
                        }
                        yield return null;
                    }
                }
                System.Environment.SetEnvironmentVariable("HERO_MATCHED_CLIPS", null);
            }
        }

        /// Probe check: the arm skin nodes the measure uses, drawn on the hero (red inside the torso skin, yellow < 1 cm gap, green clear), from her right and from behind.
        static void Validate(MatchHeroLook look, HeroArmTorso solver, string path)
        {
            var dots = new List<GameObject>();
            var sh = Shader.Find("Universal Render Pipeline/Unlit"); var mats = new Dictionary<int, Material>();
            Material M(int k) { if (!mats.TryGetValue(k, out var m)) { m = new Material(sh); var col = k == 0 ? Color.red : k == 1 ? Color.yellow : Color.green; m.SetColor("_BaseColor", col); m.color = col; mats[k] = m; } return m; }
            for (int s = 0; s < 2; s++)
                foreach (var (p, d) in solver.SkinNodes(s))
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(g.GetComponent<Collider>());
                    g.transform.position = p; g.transform.localScale = Vector3.one * .007f; g.GetComponent<Renderer>().sharedMaterial = M(d > 0 ? 0 : d > -.01f ? 1 : 2); dots.Add(g);
                }
            var chest = look.Bone(HumanBodyBones.UpperChest) ? look.Bone(HumanBodyBones.UpperChest) : look.Bone(HumanBodyBones.Chest);
            var rt = new RenderTexture(900, 900, 24); var cam = new GameObject("val cam", typeof(Camera)).GetComponent<Camera>();
            cam.targetTexture = rt; cam.fieldOfView = 35; cam.nearClipPlane = .05f;
            var fw = Vector3.ProjectOnPlane(look.transform.forward, Vector3.up).normalized; var rightv = Vector3.Cross(Vector3.up, fw);
            foreach (var (name, dirv) in new[] { ("right", rightv), ("back", -fw), ("front", fw) })
            {
                cam.transform.position = chest.position + dirv * 1.3f + Vector3.up * .05f; cam.transform.LookAt(chest.position);
                foreach (var smr in look.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.forceMatrixRecalculationPerRender = true;
                cam.Render(); RenderTexture.active = rt; var tex = new Texture2D(900, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); tex.Apply();
                File.WriteAllBytes($"{path}_{name}.png", tex.EncodeToPNG()); Object.Destroy(tex); RenderTexture.active = null;
            }
            Object.Destroy(cam.gameObject); rt.Release();
            foreach (var g in dots) Object.DestroyImmediate(g);
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator BowlingSweep()
        {
            LogAssert.ignoreFailingMessages = true;
            string dir = Env("ARMT_DIR", "Library/Captures/armtorso"); Directory.CreateDirectory(dir);
            var ids = Env("ARMT_IDS", string.Join(",", Hero1130Body.Ids)).Split(',');
            var filt = Env("ARMT_CLIPS", "").Split(',').Where(x => x.Length > 0).ToArray();
            float step = float.Parse(Env("ARMT_STEP", (1 / 30f).ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            using var csv = new StreamWriter($"{dir}/bowling.csv", false) { AutoFlush = true }; csv.WriteLine(Head);
            var scene = SceneManager.CreateScene("ArmTorsoBowling"); SceneManager.SetActiveScene(scene); Time.captureFramerate = 60;
            new GameObject("cam", typeof(Camera)).transform.position = new Vector3(0, 1.2f, 4);
            var holder = new GameObject("holder").transform;
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = "bowling";
                var hero = BowlingHero.Spawn(holder, female, Vector3.zero, 0);
                Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
                yield return null;
                var look = hero.Look; var anim = hero.Anim;
                var guard = look.GetComponent<HeroArmTorsoGuard>(); if (guard) guard.enabled = false;
                var solver = new HeroArmTorso(look);
                for (float w = 0; !solver.Ready && w < 30; w += Time.unscaledDeltaTime) yield return null;
                Debug.Log($"[ArmTorso] bowling {id} worn {Hero1130Body.Worn(look)} solver {solver.Ready}");
                var names = BowlingClips.Frames.Keys.Select(BowlingClips.Id).Where(anim.Has).ToList();
                foreach (var cid in names)
                {
                    if (filt.Length > 0 && !filt.Any(f => cid.Contains(f))) continue;
                    float len = 0; BowlingClips.Frames.TryGetValue(BowlingClips.Frames.Keys.First(k => BowlingClips.Id(k) == cid), out int frames); len = (frames - 1) / 60f;
                    var app = new float[2]; var need = new float[2];
                    // settle into the clip (fade in) before recording
                    anim.Hold(cid, 0); for (int i = 0; i < 12; i++) yield return null;
                    for (int f = 0; f * step <= len + 1e-4f; f++)
                    {
                        float t = f * step;
                        anim.Hold(cid, t);
                        yield return new WaitForEndOfFrame();   // the animator's LateUpdate (clip + HeroPoseSafety + PoseArms) has run
                        var bl = solver.Measure(0); var br = solver.Measure(1); var b = Take(look);
                        var fx = new HeroArmTorsoBake.Fix(); HeroArmTorsoBake.Get(female, cid, t, 1, ref fx); fx = Bake(solver, fx);
                        solver.Step(1, f == 0 ? 0 : step, app, need);
                        var al = solver.Measure(0); var ar = solver.Measure(1); var a = Take(look);
                        csv.WriteLine(Row(id, cid, t, 1, bl, br, al, ar, app, need, b, a, fx));
                    }
                    anim.Stop();
                }
                Object.Destroy(hero.gameObject); yield return null;
            }
        }
    }
}
