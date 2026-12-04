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
    /// ARM-TORSO BAKE 12-03 (work/armtorso-1202/tools/bake.py): the offline scorer. Every frame (60 Hz) of every affected clip, on each body of the
    /// sex, the game's own sampled pose (HeroTennisDriver.Sample / the bowling animator frame) is scored for a grid of fixes: upper-torso yaw x
    /// roll (HeroArmTorso.ApplyFix: wrists and hands kept) x each arm's elbow swivel. Out (ARMB_DIR): <id>__<clip>.bin, float32
    /// [frame][yaw][roll][pro][arm][swivel][cost, skin] (cost 1e6 = a wrist out of reach), + manifest.jsonl (one line per id x clip).
    ///   env ARMB_DIR, ARMB_IDS (default the three women), ARMB_TENNIS / ARMB_BOWLING (clip ids, comma; "-" none),
    ///   ARMB_YAW / ARMB_ROLL / ARMB_SW ("lo:hi:step" deg)
    public class ArmTorsoBakeTests
    {
        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
        static float[] Grid(string spec)
        {
            var p = spec.Split(':').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); var l = new List<float>();
            for (float v = p[0]; v <= p[1] + 1e-3f; v += p[2]) l.Add(Mathf.Abs(v) < 1e-4f ? 0 : v);
            return l.ToArray();
        }
        static string Arr(float[] a) => "[" + string.Join(",", a.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture))) + "]";

        static float[] Y, R, S, P;
        /// grids (deg, "lo:hi:step"); ARMB_<YAW|ROLL|PRO|SW>_<clip id> overrides one clip (e.g. her SliceApproach: a straight arm across the chest)
        static void Grids(string clip = "")
        {
            string G(string k, string d) => Env($"ARMB_{k}_{clip}", Env($"ARMB_{k}", d));
            Y = Grid(G("YAW", "-18:18:3")); R = Grid(G("ROLL", "-4:4:4")); S = Grid(G("SW", "-64:64:4")); P = Grid(G("PRO", "0:0:1"));
        }
        /// frames scored: within WINDOW frames of one where an arm is inside the torso or closer than NEAR m (the rest: NaN = clear, the fix may only pass through)
        static int Window => int.Parse(Env("ARMB_WINDOW", "20")); static float Near => float.Parse(Env("ARMB_NEAR", "0.01"), CultureInfo.InvariantCulture);
        static bool[] Pick(float[] baseDepth) { var r = new bool[baseDepth.Length]; for (int f = 0; f < r.Length; f++) if (baseDepth[f] > -Near) for (int g = Mathf.Max(0, f - Window); g <= Mathf.Min(r.Length - 1, f + Window); g++) r[g] = true; return r; }
        static void Skip(float[] buf, int off, int per) { for (int i = 0; i < per; i++) buf[off + i] = float.NaN; }

        /// Scores the pose now into `buf` at frame offset (Y x R x 2 x S x 2 floats). The pose is restored.
        static void ScoreFrame(HeroArmTorso solver, float[] buf, int off)
        {
            var basePose = solver.Snapshot();
            var avoid = new[] { solver.AvoidNow(0, true), solver.AvoidNow(1, true) };
            var cost = new float[S.Length]; var skin = new float[S.Length];
            int k = off;
            for (int yi = 0; yi < Y.Length; yi++)
                for (int ri = 0; ri < R.Length; ri++)
                for (int pi = 0; pi < P.Length; pi++)
                {
                    solver.Restore(basePose);
                    bool ok = solver.ApplyFix(Y[yi], R[ri], 0, 0, P[pi]);
                    for (int arm = 0; arm < 2; arm++)
                    {
                        if (ok) solver.ScoreSwivels(arm, S, avoid[arm], cost, skin, true);
                        for (int si = 0; si < S.Length; si++) { buf[k++] = ok ? cost[si] : 1e6f; buf[k++] = ok ? skin[si] : 1; }
                    }
                }
            solver.Restore(basePose);
        }

        static void Write(string dir, string id, string sport, string clip, float fps, int frames, float[] buf, float ms)
        {
            var bytes = new byte[buf.Length * 4]; System.Buffer.BlockCopy(buf, 0, bytes, 0, bytes.Length);
            File.WriteAllBytes($"{dir}/{id}__{clip}.bin", bytes);
            File.AppendAllText($"{dir}/manifest.jsonl", $"{{\"id\":\"{id}\",\"sport\":\"{sport}\",\"clip\":\"{clip}\",\"fps\":{fps.ToString(CultureInfo.InvariantCulture)},\"frames\":{frames},\"yaw\":{Arr(Y)},\"roll\":{Arr(R)},\"sw\":{Arr(S)},\"pro\":{Arr(P)},\"ms_per_frame\":{ms.ToString("0.0", CultureInfo.InvariantCulture)}}}\n");
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator ScoreTennis()
        {
            LogAssert.ignoreFailingMessages = true; Grids();
            string dir = Env("ARMB_DIR", "Library/Captures/armtorso_bake"); Directory.CreateDirectory(dir);
            var ids = Env("ARMB_IDS", "white_female,black_female,hispanic_female").Split(',');
            var want = Env("ARMB_TENNIS", "Forehand,Backhand,ForehandWide,ForehandShort,BackhandWide,SliceApproach,Return,Volley,VolleyBackhand");
            if (want == "-") yield break;
            var clips = want.Split(',').Select(x => (HeroTennisDriver.Clip)System.Enum.Parse(typeof(HeroTennisDriver.Clip), x)).ToArray();
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
            var game = Object.FindFirstObjectByType<TennisGame>();
            while (!game || !game.Initialized) { yield return null; game = Object.FindFirstObjectByType<TennisGame>(); }
            game.ManualSimulation = true; game.enabled = false;
            Time.captureFramerate = 60;
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = "tennis";
                game.SelectCharacter(!female); yield return null;
                game.SelectCharacter(female); yield return null; yield return null;
                Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
                var driver = game.Player.GetComponentInChildren<HeroTennisDriver>();
                var look = driver.matchLook; driver.enabled = false;
                var guard = look.GetComponent<HeroArmTorsoGuard>(); if (guard) guard.enabled = false;
                var solver = new HeroArmTorso(look);
                for (float w = 0; !solver.Ready && w < 30; w += Time.unscaledDeltaTime) yield return null;
                foreach (var c in clips)
                {
                    float len = driver.LengthOf(c); if (len <= 0) continue;
                    if (File.Exists($"{dir}/{id}__{driver.ClipName(c)}.bin")) continue;   // (resume: already scored)
                    Grids(c.ToString());
                    int frames = Mathf.FloorToInt(len * 60 + 1e-3f) + 1, per = Y.Length * R.Length * P.Length * 2 * S.Length * 2;
                    var buf = new float[frames * per]; var sw = System.Diagnostics.Stopwatch.StartNew();
                    // played as the game plays it: one sample per rendered frame at 60 Hz (HeroPoseSafety's forearm clearance smooths from frame to
                    // frame; several samples inside one frame give poses the game never shows), after a lead-in on the first pose
                    var depth = new float[frames];
                    for (int i = 0; i < 10; i++) { yield return null; driver.Sample(c, 0); }
                    for (int f = 0; f < frames; f++) { yield return null; driver.Sample(c, f / 60f); depth[f] = Mathf.Max(solver.Measure(0).skin, solver.Measure(1).skin); }
                    var pick = Pick(depth); int scored = 0;
                    for (int i = 0; i < 10; i++) { yield return null; driver.Sample(c, 0); }
                    for (int f = 0; f < frames; f++)
                    {
                        yield return null; driver.Sample(c, f / 60f);
                        if (!pick[f]) { Skip(buf, f * per, per); continue; }
                        ScoreFrame(solver, buf, f * per); scored++;
                    }
                    Write(dir, id, "tennis", driver.ClipName(c), 60, frames, buf, (float)sw.Elapsed.TotalMilliseconds / frames);
                    Debug.Log($"[ArmTorsoBake] scored {id} {driver.ClipName(c)} {scored}/{frames} frames {sw.Elapsed.TotalSeconds:0.0} s, base max {depth.Max() * 100:0.0} cm");
                    yield return null;
                }
            }
        }

        /// After the scoring (tests run in name order): tools/bake.py solves the tracks into ARMB_BAKE_OUT and the rest of the launch (films, gate
        /// sweeps) plays them (ARM_TORSO_BAKE_DIR). env ARMB_BAKE_PY = the script; unset = skip.
        [UnityTest, Timeout(3600000)]
        public IEnumerator ZSolve()
        {
            var py = Env("ARMB_BAKE_PY", ""); if (py.Length == 0) yield break;
            string dir = Env("ARMB_DIR", "Library/Captures/armtorso_bake"), outDir = Env("ARMB_BAKE_OUT", dir + "/tracks"); Directory.CreateDirectory(outDir);
            var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/env", $"python3 \"{py}\" \"{dir}\" \"{outDir}\" --report \"{outDir}/report.txt\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            var p = System.Diagnostics.Process.Start(psi);
            while (!p.HasExited) yield return null;
            Debug.Log($"[ArmTorsoBake] solve exit {p.ExitCode}\n{p.StandardOutput.ReadToEnd()}\n{p.StandardError.ReadToEnd()}");
            Assert.AreEqual(0, p.ExitCode, "bake.py failed");
            System.Environment.SetEnvironmentVariable("ARM_TORSO_BAKE_DIR", outDir); HeroArmTorsoBake.Reload();
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator ScoreBowling()
        {
            LogAssert.ignoreFailingMessages = true; Grids();
            string dir = Env("ARMB_DIR", "Library/Captures/armtorso_bake"); Directory.CreateDirectory(dir);
            var ids = Env("ARMB_BIDS", Env("ARMB_IDS", "white_female,black_female,hispanic_female")).Split(',');
            // the clips whose arms are the clip's own in game (the release family's arm is BowlingHero's pendulum while ArmDeg is set)
            var want = Env("ARMB_BOWLING", "BowlPickup,BowlPickupLow,BowlWalkBack,BowlReactSplit,BowlReactWin,BowlReactMiss,BowlReactGutter,BowlReactConvertedSplit,BowlReactStrike,BowlReactStrike2,BowlReactStrike3,BowlReactSpare,BowlReactSpare2,BowlReactTurkey,BowlReactSevenTen,BowlReactFoul,BowlReactLose,BowlCheerSeated,BowlClapSeated");
            if (want == "-") yield break;
            var list = want.Split(',');
            var scene = SceneManager.CreateScene("ArmTorsoBake"); SceneManager.SetActiveScene(scene); Time.captureFramerate = 60;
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
                foreach (var cid in list)
                {
                    if (!anim.Has(cid) || File.Exists($"{dir}/{id}__{cid}.bin")) continue;   // (resume: already scored)
                    Grids(cid);
                    var key = BowlingClips.Frames.Keys.FirstOrDefault(k => BowlingClips.Id(k) == cid); if (key == null) continue;
                    int frames = BowlingClips.Frames[key]; int per = Y.Length * R.Length * P.Length * 2 * S.Length * 2;
                    var buf = new float[frames * per]; var sw = System.Diagnostics.Stopwatch.StartNew();
                    anim.Hold(cid, 0); for (int i = 0; i < 12; i++) yield return null;
                    var depth = new float[frames];
                    for (int f = 0; f < frames; f++) { anim.Hold(cid, f / 60f); yield return new WaitForEndOfFrame(); depth[f] = Mathf.Max(solver.Measure(0).skin, solver.Measure(1).skin); }
                    var pick = Pick(depth); int scored = 0;
                    for (int f = 0; f < frames; f++)
                    {
                        if (!pick[f]) { Skip(buf, f * per, per); continue; }
                        anim.Hold(cid, f / 60f);
                        yield return new WaitForEndOfFrame();
                        ScoreFrame(solver, buf, f * per); scored++;
                    }
                    anim.Stop();
                    Write(dir, id, "bowling", cid, 60, frames, buf, (float)sw.Elapsed.TotalMilliseconds / frames);
                    Debug.Log($"[ArmTorsoBake] scored {id} {cid} {scored}/{frames} frames {sw.Elapsed.TotalSeconds:0.0} s, base max {depth.Max() * 100:0.0} cm");
                }
                Object.Destroy(hero.gameObject); yield return null;
            }
        }
    }
}
