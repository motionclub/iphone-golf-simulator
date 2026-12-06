using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GolfArcade.Bowling;
using GolfArcade.Game;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GolfArcade.PlayTests
{
    /// ARM-TORSO 12-02 proof films (work/armtorso-1202), one sex per run (ARMT_SEX=male|female):
    ///   CloseUps: the hero (ARMT_ID, default white_<sex>) plays each listed clip twice through the real frame (driver Sample + every LateUpdate
    ///             pass), HeroArmTorsoGuard off then on (its live 60 Hz smoothing), from her right / front / back: frames ARMT_FILM/<id>/<clip>/<off|on>/<view>_#####.jpg.
    ///             Bowling clips (ARMT_BOWL) the same way on the bowling hero. ARMT_STILLS "id:clip:t|..." = single before/after stills (other heroes).
    ///   LivePoint: the live Tennis match (AutoPlay, seeded, 60 Hz) recorded twice, guard off then on: gameplay camera + a close side camera on the
    ///             player, and a per-tick trace (ball, contacts, both heroes' hands / racket sweet spot, swivels) for the identical-contact gate.
    public class ArmTorsoFilmTests
    {
        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
        /// BAKE 12-03: ARMT_SEX may list both sexes (female,male: one launch); any setting may be given per sex as <KEY>_<sex> (ARMT_FCLIPS_male ...).
        static string Sex = "female";
        static string SEnv(string k, string d) => Env(k + "_" + Sex, Env(k, d));
        static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
        static string Q(Quaternion q) => $"{F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)}";
        const int W = 800, H = 600;

        static Camera cam; static RenderTexture rt; static Texture2D tex;
        static void Shoot(string path, Vector3 eye, Vector3 at, float fov = 30)
        {
            if (!cam) { cam = new GameObject("armtorso cam", typeof(Camera)).GetComponent<Camera>(); cam.enabled = false; cam.nearClipPlane = .05f; rt = new RenderTexture(W, H, 24) { antiAliasing = 4 }; tex = new Texture2D(W, H, TextureFormat.RGB24, false); }
            cam.targetTexture = rt; cam.fieldOfView = fov; cam.transform.position = eye; cam.transform.LookAt(at);
            cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, tex.EncodeToJPG(85));
        }
        static readonly (string name, float yaw, float dist, float up)[] Views = { ("right", 90, 1.55f, .05f), ("front", 25, 1.9f, .1f), ("back", 180, 1.6f, .1f) };
        static void ShootViews(MatchHeroLook look, Vector3 fwd, string dir, int frame, string[] views)
        {
            var chest = look.Bone(HumanBodyBones.UpperChest) ? look.Bone(HumanBodyBones.UpperChest) : look.Bone(HumanBodyBones.Chest);
            var at = chest.position + Vector3.down * .08f;
            foreach (var v in Views)
            {
                if (!views.Contains(v.name)) continue;
                var d = Quaternion.AngleAxis(v.yaw, Vector3.up) * fwd;   // + yaw = toward the hero's right
                float k = float.TryParse(Env("ARMT_DIST", "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var kk) ? kk : 1;   // 60FPS 12-05: wider shots (whole racket)
                Shoot($"{dir}/{v.name}_{frame:00000}.jpg", at + d * v.dist * k + Vector3.up * v.up * k, at + Vector3.down * .12f * (k - 1));
            }
        }

        static (TennisGame game, HeroTennisDriver driver) Hero(TennisGame game, string id)
        {
            bool female = id.EndsWith("_female");
            Hero1130Body.Force = true; Hero1130Body.ForceId = id; Hero1130Body.ForceSport = "tennis";
            game.SelectCharacter(!female); game.SelectCharacter(female);
            Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
            return (game, game.Player.GetComponentInChildren<HeroTennisDriver>());
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator CloseUps() { foreach (var sx in Env("ARMT_SEX", "female").Split(',')) { Sex = sx; yield return CloseUpsFor(sx); } }
        IEnumerator CloseUpsFor(string sex)
        {
            LogAssert.ignoreFailingMessages = true;
            string root = Env("ARMT_FILM", "Library/Captures/armtorso_film");
            string id = SEnv("ARMT_ID", "white_" + sex);
            var clips = SEnv("ARMT_FCLIPS", "BackhandWide,Backhand,Forehand,ForehandOpen,ForehandWide,VolleyBackhand,Serve,Smash").Split(',');
            var views = Env("ARMT_VIEWS", "right,front,back").Split(',');
            Time.captureFramerate = 60;
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
            var game = Object.FindFirstObjectByType<TennisGame>();
            while (!game || !game.Initialized) { yield return null; game = Object.FindFirstObjectByType<TennisGame>(); }
            game.ManualSimulation = true; game.enabled = false;
            IEnumerator Tennis(string hid, string[] list, string stills)
            {
                var (_, driver) = Hero(game, hid); yield return null; yield return null;
                var look = driver.matchLook; driver.enabled = false;
                var guard = HeroArmTorsoGuard.Attach(look, null, mix => mix.AddRange(driver.BakeMix));   // (the driver is off: its own provider is silent)
                for (float w = 0; guard.SolverNow() == null && w < 30; w += Time.unscaledDeltaTime) yield return null;
                var fwd = Vector3.ProjectOnPlane(look.transform.forward, Vector3.up).normalized;
                foreach (var name in list)
                {
                    if (!System.Enum.TryParse<HeroTennisDriver.Clip>(name, out var c) || driver.LengthOf(c) <= 0) continue;
                    float len = driver.LengthOf(c);
                    foreach (bool on in new[] { false, true })
                    {
                        HeroArmTorsoGuard.Enabled = on; HeroArmTorsoBake.Enabled = on; HeroArmTorsoGuard.ForceShare = 1; guard.Applied[0] = guard.Applied[1] = 0;
                        // lead-in: the clip's first pose held 45 frames (every garment pass with state settles the same way before both passes) (the guard settles as in the game, where the stroke starts from the take-back)
                        for (int f = -45; f * (1 / 60f) <= len + 1e-4f; f++)
                        {
                            yield return null;   // Update phase: pose now, then every LateUpdate pass (guard included) and the frame's skinning
                            driver.Sample(c, Mathf.Max(0, f) / 60f);
                            yield return new WaitForEndOfFrame();
                            if (f >= 0) ShootViews(look, fwd, $"{root}/{hid}/{name}/{(on ? "on" : "off")}", f, views);
                        }
                    }
                }
                foreach (var st in stills.Split('|').Where(x => x.Length > 0))
                {
                    var p = st.Split(':'); if (p[0] != hid || !System.Enum.TryParse<HeroTennisDriver.Clip>(p[1], out var c)) continue;
                    float t = float.Parse(p[2], CultureInfo.InvariantCulture);
                    foreach (bool on in new[] { false, true })
                    {
                        HeroArmTorsoGuard.Enabled = on; HeroArmTorsoBake.Enabled = on; HeroArmTorsoGuard.ForceShare = 1; guard.Applied[0] = guard.Applied[1] = 0;
                        for (int f = -20; f <= 0; f++) { yield return null; driver.Sample(c, Mathf.Max(0, t + f / 60f)); yield return new WaitForEndOfFrame(); }   // the 20 frames before it (the live smoothing)
                        ShootViews(look, fwd, $"{root}/stills/{hid}_{p[1]}_{p[2]}/{(on ? "on" : "off")}", 0, views);
                    }
                }
                HeroArmTorsoGuard.Enabled = true; HeroArmTorsoBake.Enabled = true; HeroArmTorsoGuard.ForceShare = -1;
            }
            yield return Tennis(id, clips, SEnv("ARMT_STILLS", ""));
            foreach (var other in Hero1130Body.Ids.Where(x => x.EndsWith("_" + sex) && x != id))
                yield return Tennis(other, new string[0], SEnv("ARMT_STILLS", ""));

            // ---- bowling: the bowling hero in its kit, the Bowl_* clips through HubHeroAnimator
            var bowl = SEnv("ARMT_BOWL", "BowlClapSeated,BowlCheerSeated").Split(',').Where(x => x.Length > 0).ToArray();
            var bstills = SEnv("ARMT_BSTILLS", "");
            if (bowl.Length > 0 || bstills.Length > 0)
            {
                yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);   // (the court's light and sky as the studio)
                game = Object.FindFirstObjectByType<TennisGame>();
                while (!game || !game.Initialized) { yield return null; game = Object.FindFirstObjectByType<TennisGame>(); }
                game.ManualSimulation = true; game.enabled = false;
                var spot = game.Player.transform.position;
                foreach (var a in Object.FindObjectsByType<TennisActor>(FindObjectsSortMode.None)) a.gameObject.SetActive(false);
                foreach (var hid in Hero1130Body.Ids.Where(x => x.EndsWith("_" + sex)))
                {
                    bool mine = hid == id; if (!mine && !bstills.Contains(hid)) continue;
                    Hero1130Body.Force = true; Hero1130Body.ForceId = hid; Hero1130Body.ForceSport = "bowling";
                    var hero = BowlingHero.Spawn(null, sex == "female", spot, 0);
                    Hero1130Body.Force = null; Hero1130Body.ForceId = null; Hero1130Body.ForceSport = null;
                    yield return null;
                    var look = hero.Look; var anim = hero.Anim; var guard = HeroArmTorsoGuard.Attach(look, null);
                    for (float w = 0; guard.SolverNow() == null && w < 30; w += Time.unscaledDeltaTime) yield return null;
                    var fwd = Vector3.ProjectOnPlane(look.transform.forward, Vector3.up).normalized;
                    IEnumerator PlayBowl(string cid, float from, float to, string dir)
                    {
                        foreach (bool on in new[] { false, true })
                        {
                            HeroArmTorsoGuard.Enabled = on; HeroArmTorsoBake.Enabled = on; HeroArmTorsoGuard.ForceShare = 1; guard.Applied[0] = guard.Applied[1] = 0;
                            anim.Hold(cid, from); for (int i = 0; i < 45; i++) yield return null;
                            for (int f = 0; from + f / 60f <= to + 1e-4f; f++)
                            {
                                anim.Hold(cid, from + f / 60f); yield return new WaitForEndOfFrame();
                                if (dir != null) ShootViews(look, fwd, $"{dir}/{(on ? "on" : "off")}", f, views);
                                yield return null;
                            }
                            if (dir == null) ShootViews(look, fwd, $"{root}/stills/{hid}_{cid}_{to:0.00}/{(on ? "on" : "off")}", 0, views);
                            anim.Stop();
                        }
                    }
                    if (mine)
                        foreach (var cid in bowl)
                        {
                            if (!anim.Has(cid)) continue;
                            var key = BowlingClips.Frames.Keys.FirstOrDefault(k => BowlingClips.Id(k) == cid); float len = key != null ? (BowlingClips.Frames[key] - 1) / 60f : 2;
                            yield return PlayBowl(cid, 0, len, $"{root}/{hid}/{cid}");
                        }
                    foreach (var st in bstills.Split('|').Where(x => x.Length > 0))
                    {
                        var p = st.Split(':'); if (p[0] != hid) continue; float t = float.Parse(p[2], CultureInfo.InvariantCulture);
                        yield return PlayBowl(p[1], Mathf.Max(0, t - .33f), t, null);
                    }
                    HeroArmTorsoGuard.Enabled = true; HeroArmTorsoBake.Enabled = true; HeroArmTorsoGuard.ForceShare = -1;
                    Object.Destroy(hero.gameObject); yield return null;
                }
            }
            Time.captureFramerate = 0;
        }

        [UnityTest, Timeout(36000000)]
        public IEnumerator LivePoint() { foreach (var sx in Env("ARMT_SEX", "female").Split(',')) { Sex = sx; yield return LivePointFor(sx); } }
        IEnumerator LivePointFor(string sex)
        {
            LogAssert.ignoreFailingMessages = true;
            string root = Env("ARMT_FILM", "Library/Captures/armtorso_film");
            string id = SEnv("ARMT_ID", "white_" + sex);
            int ticks = int.Parse(SEnv("ARMT_TICKS", "1500")); int seed = int.Parse(SEnv("ARMT_SEED", "1202"));
            // ARMT_LIVE_MODES (default off,on): the passes; a repeated mode gets a number (off,off -> off/ off2/: the determinism control). ARMT_LIVE_SHOOT=0: trace only.
            var modes = SEnv("ARMT_LIVE_MODES", "off,on").Split(','); bool shoot = Env("ARMT_LIVE_SHOOT", "1") != "0"; var seen = new Dictionary<string, int>();
            foreach (var mode in modes)
            {
                bool on = mode == "on"; seen[mode] = seen.TryGetValue(mode, out int nm) ? nm + 1 : 1; string label = seen[mode] == 1 ? mode : mode + seen[mode];
                HeroArmTorsoGuard.Enabled = on; HeroArmTorsoBake.Enabled = on; HeroArmTorsoGuard.ForceShare = -1; HeroArmTorsoGuard.MaxHandShift = HeroArmTorsoGuard.MaxHandTurn = 0;
                Time.captureFramerate = 60;
                yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single);
                var game = Object.FindFirstObjectByType<TennisGame>();
                while (!game || !game.Initialized) { yield return null; game = Object.FindFirstObjectByType<TennisGame>(); }
                TennisGame.AutoPlayTimingJitter = .20f;
                game.ManualSimulation = false; game.AutoPlay = false; game.NativeControlled = true; game.SetControllerSetup(false);
                var pres = game.GetComponent<TennisPresentation>(); if (pres) pres.Finish();
                Hero(game, id);
                for (int i = 0; i < 20; i++) yield return null;
                Random.InitState(seed);
                game.Refeed();
                for (int warm = 0; warm < 30; warm++) yield return null;
                Random.InitState(seed + 1);
                game.AutoPlayLean = true; game.AutoPlay = true;
                string dir = $"{root}/live_{id}/{label}"; Directory.CreateDirectory(dir);
                var trace = new List<string> { "tick,phase,shots,ballX,ballY,ballZ,ballVX,ballVY,ballVZ,pSweetX,pSweetY,pSweetZ,pSweetQx,pSweetQy,pSweetQz,pSweetQw,oSweetX,oSweetY,oSweetZ,pHandLX,pHandLY,pHandLZ,pHandRX,pHandRY,pHandRZ,pQRx,pQRy,pQRz,pQRw,oHandRX,oHandRY,oHandRZ,pClip,pClipT,share,swL,swR,needL,needR,depthL,depthR,ms,handShift,handTurn,event" };
                var events = new List<string>();
                System.Action<Vector2, Timing, bool> onContact = (face, timing, ok) => events.Add($"contact {F(face.x)} {F(face.y)} {timing} {ok}");
                System.Action onWhiff = () => events.Add("whiff");
                TennisGame.ContactMade += onContact; TennisGame.Whiffed += onWhiff;
                var pd = game.Player.GetComponentInChildren<HeroTennisDriver>(); var od = game.Opponent.GetComponentInChildren<HeroTennisDriver>();
                var look = pd.matchLook; var guard = look.GetComponent<HeroArmTorsoGuard>();
                var probe = new HeroArmTorso(look);
                try
                {
                    for (int tick = 0; tick < ticks; tick++)
                    {
                        yield return new WaitForEndOfFrame();
                        var pl = look.Bone(HumanBodyBones.LeftHand); var pr = look.Bone(HumanBodyBones.RightHand); var orh = od.matchLook.Bone(HumanBodyBones.RightHand);
                        var dl = probe.Ready ? probe.Measure(0).skin : 0; var dr = probe.Ready ? probe.Measure(1).skin : 0;
                        trace.Add(string.Join(",", tick, game.Flow, game.RallyShots, V(game.BallPosition), V(game.BallVelocity), V(game.Player.SweetSpot.position), Q(game.Player.SweetSpot.rotation),
                            V(game.Opponent.SweetSpot.position), V(pl.position), V(pr.position), Q(pr.rotation), V(orh.position), pd.PlayingClip, F(pd.PlayingClipTime),
                            F(guard ? guard.Share : 0), F(guard ? guard.Applied[0] : 0), F(guard ? guard.Applied[1] : 0), F(guard ? guard.Needed[0] : 0), F(guard ? guard.Needed[1] : 0), F(dl), F(dr), F(guard ? (float)guard.LastMs : 0), F(guard ? guard.LastHandShift : 0), F(guard ? guard.LastHandTurn : 0), string.Join(";", events)));
                        events.Clear();
                        if (shoot && tick % 2 == 1)
                        {
                            int fr = tick / 2;
                            GameCapture.Save($"{dir}/game_{fr:00000}.jpg", 960, 540);
                            var fwd = Vector3.ProjectOnPlane(look.transform.forward, Vector3.up).normalized;
                            ShootViews(look, fwd, $"{dir}/close", fr, new[] { "front", "right" });
                        }
                    }
                }
                finally { TennisGame.ContactMade -= onContact; TennisGame.Whiffed -= onWhiff; }
                File.WriteAllLines($"{dir}/trace.csv", trace);
                Debug.Log($"[ArmTorso] live {label} peak guard ms {HeroArmTorsoGuard.PeakMs:0.000} max hand/racket shift {HeroArmTorsoGuard.MaxHandShift * 1000:0.0000} mm {HeroArmTorsoGuard.MaxHandTurn:0.0000} deg"); HeroArmTorsoGuard.PeakMs = 0;
                Time.captureFramerate = 0;
            }
            HeroArmTorsoGuard.Enabled = true; HeroArmTorsoBake.Enabled = true;
        }
    }
}
