#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using GolfArcade.Game;
using GolfArcade.Tennis;
using GolfArcade.Capture;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace GolfArcade.EditorTools
{
    /// LOADING SHOTS 12-05 (work/loading-shots-1205): stills for the boot loading screen from real play with the six heroes.
    /// Adnan: "use our new characters" + "characters dont know where to look when swinging, half the time they look in the opposite
    /// direction". Real rallies / swings / deliveries play; around contact the hero's neck and head are turned onto the ball (ShotGaze,
    /// capture only — the game's clips are untouched) and a hero camera frames them on the right third, clear of the wordmark.
    ///   SHOT_SPORT=tennis HERO_VENUE=resort SHOT_OUT=<dir> SHOT_HEROES=white_male,black_female  -executeMethod ...LoadingShotCapture.Run
    /// Output: <dir>/<sport>_<venue>_<hero>_<n>_<cam>.jpg (2560x1440) and gaze.csv (face-to-ball angle before / after the turn).
    [InitializeOnLoad]
    public static class LoadingShotCapture
    {
        const string Flag = "LoadingShotCapture";
        const int W = 2560, H = 1440;
        static IEnumerator script; static int lastFrame = -1;
        static readonly BindingFlags NP = BindingFlags.Instance | BindingFlags.NonPublic;
        static string Env(string k, string d) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
        static string Out => Path.GetFullPath(Env("SHOT_OUT", "../work/loading-shots-1205/raw"));
        static string Sport => Env("SHOT_SPORT", "tennis");
        static string[] Heroes => Env("SHOT_HEROES", string.Join(",", Hero1130Body.Ids)).Split(',');
        static int PerHero => int.Parse(Env("SHOT_PER_HERO", "4"));
        static readonly List<string> csv = new List<string>();

        static LoadingShotCapture() { EditorApplication.update += Tick; }
        public static void Run()
        {
            script = null; lastFrame = -1; csv.Clear();
            string scene = Sport == "golf" ? "Golf" : Sport == "bowling" ? "Bowling" : "Tennis";
            EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity");
            SessionState.SetBool(Flag, true); EditorApplication.isPlaying = true;
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Flag, false) || !EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (script == null)
                {
                    if (Sport == "tennis") { var g = Object.FindFirstObjectByType<TennisGame>(); if (!g || !g.Initialized) return; script = Tennis(g); }
                    else if (Sport == "golf") { var g = Object.FindFirstObjectByType<GolfGame>(); if (!g || g.Swing == null || !GolfArcade.Course.HoleView.Current) return; script = Golf(g); }
                    else { script = Bowling(); }
                    Directory.CreateDirectory(Out); Quality();
                }
                if (!script.MoveNext()) Done(0);
            }
            catch (Exception e) { Debug.LogException(e); Directory.CreateDirectory(Out); File.WriteAllText(Path.Combine(Out, Sport + "_error.txt"), e.ToString()); Done(1); }
        }
        static void Done(int code)
        {
            if (csv.Count > 0) File.AppendAllLines(Path.Combine(Out, "gaze.csv"), csv);
            SessionState.SetBool(Flag, false); Time.captureFramerate = 0;
            if (Application.isBatchMode) EditorApplication.Exit(code); else EditorApplication.isPlaying = false;
        }

        /// Full-size render for stills: render scale 1, top hero LOD (CHARACTER_LOD_FORCE=0 from the shell), far LODs held.
        static void Quality()
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) { urp.renderScale = 1; urp.msaaSampleCount = 4; }
            QualitySettings.lodBias = 4; QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 60);
        }

        // ------------------------------------------------------------------ camera

        /// Render `cam` from `from`, aimed at `at`, then yawed so `at` sits at `xFrac` of the frame's width; restores the camera.
        static void Shoot(Camera cam, Vector3 from, Vector3 at, float fov, float xFrac, string file)
        {
            var p = cam.transform.position; var q = cam.transform.rotation; float f = cam.fieldOfView, aspect = cam.aspect; var target = cam.targetTexture; var rect = cam.rect;
            cam.aspect = (float)W / H; cam.rect = new Rect(0, 0, 1, 1); cam.fieldOfView = fov;
            var rot = Quaternion.LookRotation(at - from);
            float hfov = Camera.VerticalToHorizontalFieldOfView(fov, cam.aspect);
            float yaw = Mathf.Atan((xFrac - .5f) * 2 * Mathf.Tan(hfov * .5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            rot = Quaternion.AngleAxis(-yaw, Vector3.up) * rot;
            cam.transform.SetPositionAndRotation(from, rot);
            var hidden = new List<Canvas>();   // no HUD in a loading picture
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.enabled) { c.enabled = false; hidden.Add(c); }
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 8);
            var active = RenderTexture.active;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = target;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(Out, file + ".jpg"), tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
            foreach (var c in hidden) if (c) c.enabled = true;
            cam.transform.SetPositionAndRotation(p, q); cam.fieldOfView = f; cam.aspect = aspect; cam.rect = rect;
        }

        static string F(float v) => v.ToString("F1", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ tennis

        static IEnumerator Tennis(TennisGame game)
        {
            Time.captureFramerate = 60;
            string venue = Env("HERO_VENUE", "resort");
            var presentation = game.GetComponent<TennisPresentation>();
            if (presentation) presentation.Finish();
            foreach (var id in Heroes)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                game.SelectCharacter(female);
                string rival = female ? "Viktor" : "Nadia";
                game.ConfigureMatch(TennisGame.Mode.Campaign, rival, rival, "ROUND");
                if (presentation) presentation.Finish();
                for (int n = 0; n < 40; n++) yield return null;
                var look = game.Player.GetComponentInChildren<MatchHeroLook>();
                if (!look) throw new Exception("no MatchHeroLook on the player for " + id);
                foreach (var s in look.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;
                var gaze = ShotGaze.Attach(look); gaze.MaxUp = 50;
                // face axis: the ready stance looks across the net (a touch down)
                Vector3 net = Vector3.ProjectOnPlane(game.Opponent.transform.position - game.Player.transform.position, Vector3.up).normalized;
                gaze.Calibrate(Quaternion.AngleAxis(8, Vector3.Cross(net, Vector3.up)) * net);
                game.AutoPlay = true; game.AutoPlayLean = true;
                var ball = game.BallView;
                gaze.Target = () => ball ? ball.position : (Vector3?)null;
                int got = 0; float lastShot = -10; int frames = 0;
                while (got < PerHero && frames++ < 60 * 90)
                {
                    yield return null;
                    var a = game.Player;
                    gaze.Weight = a.Swinging ? Mathf.Clamp01(1 - Mathf.Abs(a.SignedTimeToContact) * 2.2f) * 1f : 0;
                    if (!a.Swinging || Time.time - lastShot < .6f) continue;
                    float ttc = a.SignedTimeToContact;
                    if (ttc > .02f || ttc < -.012f) continue;
                    if (!ball || (ball.position - gaze.Eye).magnitude > 2.4f) continue;
                    lastShot = Time.time;
                    // the gaze the frame was drawn with (LateUpdate ran before this editor tick)
                    csv.Add($"tennis,{venue},{id},{got},{F(ttc * 1000)},{F(gaze.ErrorBefore)},{F(gaze.ErrorAfter)}");
                    var root = a.transform.position; var head = gaze.Eye; var bp = ball.position;
                    float side = Mathf.Sign(Vector3.Dot(bp - root, Vector3.Cross(Vector3.up, net)));
                    Vector3 right = Vector3.Cross(Vector3.up, net);
                    Vector3 mid = Vector3.Lerp(head, bp, .35f) + Vector3.down * .25f;
                    var cam = game.GameplayCamera ? game.GameplayCamera : Camera.main;
                    string baseName = $"tennis_{venue}_{id}_{got}";
                    // A: low 3/4 front on the ball's side (face + ball + racket);  B: wider, more side-on, court behind
                    Shoot(cam, root + net * 3.3f + right * side * 1.9f + Vector3.up * .75f, mid, 38, .66f, baseName + "_a");
                    // B: behind the shoulder on the ball's side, looking past the hero to the net, the rival and the stands
                    Vector3 past = Vector3.Lerp(head, bp, .5f) + net * 1.2f + Vector3.down * .35f;
                    Shoot(cam, root - net * 2.7f + right * side * 2.1f + Vector3.up * 1.35f, past, 42, .64f, baseName + "_b");
                    Shoot(cam, root - net * 4.2f + right * side * 1.2f + Vector3.up * 1.9f, past + net * 2f, 40, .62f, baseName + "_c");
                    got++;
                }
                game.AutoPlay = false;
                Object.Destroy(gaze);
                Debug.Log($"[LoadingShotCapture] tennis {venue} {id}: {got} shots");
            }
        }

        // ------------------------------------------------------------------ golf

        static IEnumerator Golf(GolfGame game)
        {
            Time.captureFramerate = 60;
            string course = Env("FILM_COURSE", "cliffside"); int hole = int.Parse(Env("FILM_HOLE", "12"));
            game.Demo = true; game.ChooseHoles(0, course); game.Play();
            foreach (var id in Heroes)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                GolferStyle.Body = female ? GolferStyle.BodyKind.Female : GolferStyle.BodyKind.Male;
                game.JumpToHole(hole); game.DropBall(game.CurrentHole.Tee);
                for (int n = 0; n < 240 && game.Current != GolfGame.State.Aim; n++) yield return null;
                game.RestyleGolfer();
                for (int n = 0; n < 60; n++) yield return null;
                var view = (GolferView)typeof(GolfGame).GetField("golfer", NP).GetValue(game);
                var hero = view ? view.Hero : null;
                var look = hero != null && hero.Root ? hero.Root.GetComponent<MatchHeroLook>() : null;
                if (!look) throw new Exception("no golfer hero for " + id);
                foreach (var s in look.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;
                var ballGo = GameObject.Find("Ball"); var ball = ballGo ? ballGo.transform : null;
                var gaze = ShotGaze.Attach(look);
                gaze.Calibrate((ball.position - gaze.Eye).normalized);   // address: the clip looks at the ball
                Vector3 teeBall = ball.position;
                Transform B(HumanBodyBones b) => look.Bone(b);
                var hips = B(HumanBodyBones.Hips).position;
                Vector3 right = Vector3.ProjectOnPlane(B(HumanBodyBones.RightUpperArm).position - B(HumanBodyBones.LeftUpperArm).position, Vector3.up).normalized;
                Vector3 fwd = Vector3.Cross(right, Vector3.up);          // golfer to ball
                Vector3 toTarget = -right;                                 // a right-hander's lead side faces the target
                var cam = Camera.main;
                // backswing then the real strike
                gaze.Target = () => teeBall;
                for (int w = 1; w <= 54; w++) { game.ShowBackswing(.9 * Mathf.SmoothStep(0, 1, w / 54f)); yield return null; }
                {   // the top of the backswing, eyes on the ball
                    Vector3 at0 = Vector3.Lerp(hips, gaze.Eye, .45f);
                    csv.Add($"golf,{course},{id},top,0,{F(gaze.ErrorBefore)},{F(gaze.ErrorAfter)}");
                    Shoot(cam, hips + fwd * 3.0f + toTarget * 1.6f + Vector3.up * .35f, at0, 40, .64f, $"golf_{course}_{id}_top_a");
                    Shoot(cam, hips - toTarget * 3.2f + fwd * 1.2f + Vector3.up * .5f, at0, 40, .64f, $"golf_{course}_{id}_top_b");
                }
                for (int w = 0; w < 12; w++) yield return null;
                var target = game.GreenTarget(5, 18, 7);
                if (!target.HasValue) { var h = game.CurrentHole; double d = Math.Min(h.Length * .7, 195), ang = h.Tee.HeadingTo(h.Pin) * Math.PI / 180; target = new GolfArcade.Course.CoursePoint(h.Tee.X + Math.Sin(ang) * d, h.Tee.D + Math.Cos(ang) * d); }
                game.StrikeToward(target.Value);
                // gaze: on the ball until it leaves, then a beat later up the flight line
                bool left = false; int after = 0, shot = 0;
                gaze.Target = () => left && after > 12 && ball ? ball.position : teeBall;
                for (int n = 0; n < 60 * 6 && shot < 3; n++)
                {
                    yield return null;
                    if (!left && ball && (ball.position - teeBall).magnitude > .3f) left = true;
                    if (left) after++;
                    gaze.Weight = left ? Mathf.Clamp01((after - 6) / 18f) * .9f + .1f : 1;
                    bool impact = left && after == 1, finish = after == 34 || after == 50;
                    if (!impact && !finish) continue;
                    csv.Add($"golf,{course},{id},{shot},{after},{F(gaze.ErrorBefore)},{F(gaze.ErrorAfter)}");
                    string baseName = $"golf_{course}_{id}_{shot}";
                    Vector3 head = gaze.Eye;
                    Vector3 at = Vector3.Lerp(hips, head, .45f);
                    // face-on from the target side (face, club, and the hole behind on the left); then a lower, closer variant
                    Shoot(cam, hips + fwd * 3.0f + toTarget * 1.6f + Vector3.up * .35f, at, 40, .64f, baseName + "_a");
                    Shoot(cam, hips + fwd * 2.3f + toTarget * 2.4f + Vector3.up * .1f, at + Vector3.up * .15f, 46, .66f, baseName + "_b");
                    // C: down the line from behind, the hole ahead (the ball's flight on the finish frames)
                    Shoot(cam, hips - toTarget * 3.4f + fwd * 1.3f + Vector3.up * .6f, at + toTarget * 1.5f, 40, .66f, baseName + "_c");
                    shot++;
                }
                for (int n = 0; n < 600 && game.Current != GolfGame.State.Aim; n++) { if (game.ResultCanContinue) game.ContinueShotResult(); yield return null; }
                Object.Destroy(gaze);
                Debug.Log($"[LoadingShotCapture] golf {course} {id}: {shot} shots");
            }
        }

        // ------------------------------------------------------------------ bowling

        static IEnumerator Bowling()
        {
            Time.captureFramerate = 60;
            GolfArcade.Bowling.BowlingGame game = null;
            while (!(game = Object.FindFirstObjectByType<GolfArcade.Bowling.BowlingGame>()) || !game.Initialized) yield return null;
            string venue = GolfArcade.Bowling.BowlingVenue.Current.ToString().ToLowerInvariant();
            foreach (var id in Heroes)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                game.CpuSkill.Clear(); game.CpuSkill.Add(.85f);
                game.PlayerFemale.Clear(); game.PlayerFemale.Add(female);
                game.NewGame(new[] { "Maya" });
                for (int n = 0; n < 30; n++) { game.SkipWalks(); yield return null; }
                int shot = 0, frames = 0; ShotGaze gaze = null; GolfArcade.Bowling.BowlingHero bowler = null;
                int sinceRoll = -1, sinceApproach = -1, sinceRelease = -1, setupFrames = 0, approachAgo = 9999; bool calibrated = false;
                while (shot < PerHero * 2 && frames++ < 60 * 120)
                {
                    yield return null;
                    var heroes = game.Heroes; bowler = game.Current < heroes.Count ? heroes[game.Current] : null;
                    if (!bowler || !bowler.Look) continue;
                    if (!gaze || gaze.gameObject != bowler.Look.gameObject)
                    {
                        if (gaze) Object.Destroy(gaze);
                        foreach (var s in bowler.Look.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;
                        gaze = ShotGaze.Attach(bowler.Look);
                        calibrated = false; setupFrames = 0;
                        var b = bowler;
                        // eyes on the target arrows (about 4.6 m past the foul line) on the bowler's own board, then down the ball's path
                        gaze.Target = () => game.BallView && game.Flow == GolfArcade.Bowling.BowlingGame.Phase.Rolling ? game.BallView.transform.position + Vector3.forward * 3f
                                                                                                                         : new Vector3(b.Position.x, 0, GolfArcade.Bowling.BowlingApproach.SlideZ + 4.6f);
                    }
                    // face axis: standing at the setup spot a while, looking down the lane at the pins (not at the ball in the hands)
                    if (!calibrated && game.Flow == GolfArcade.Bowling.BowlingGame.Phase.Setup && ++setupFrames == 12)
                    { gaze.Calibrate(bowler.transform.forward + Vector3.down * .08f); calibrated = true; }
                    if (!calibrated) { gaze.Weight = 0; continue; }
                    if (game.Flow == GolfArcade.Bowling.BowlingGame.Phase.Approach) { sinceApproach++; approachAgo = 0; } else { sinceApproach = -1; approachAgo++; }
                    if (game.Flow == GolfArcade.Bowling.BowlingGame.Phase.Rolling) sinceRoll++; else sinceRoll = -1;
                    gaze.Weight = sinceApproach >= 0 || (sinceRoll >= 0 && sinceRoll < 90) ? 1 : 0;
                    // only once the ball is clear of the hand and on its way
                    bool released = game.BallView && game.BallView.activeInHierarchy && game.BallView.transform.position.z > bowler.Position.z + .7f;
                    sinceRelease = released && sinceRoll >= 0 ? sinceRelease + 1 : -1;
                    bool take = approachAgo < 40 && (sinceRelease == 1 || sinceRelease == 12);
                    if (!take) continue;
                    csv.Add($"bowling,{venue},{id},{shot},{sinceRelease},{F(gaze.ErrorBefore)},{F(gaze.ErrorAfter)}");
                    var cam = Camera.main;
                    var hp = bowler.Look.Bone(HumanBodyBones.Hips).position; var head = gaze.Eye;
                    var at = Vector3.Lerp(hp, head, .4f);
                    string baseName = $"bowling_{venue}_{id}_{shot}";
                    GolfArcade.Bowling.BowlingLaneMirror.RenderNow();
                    // A: low front 3/4 from down the lane on the ball side (face, ball, lane edge); B: side-on from the ball side
                    float side = bowler.Ball && Vector3.Dot(bowler.Ball.position - hp, Vector3.right) < 0 ? -1 : 1;
                    Shoot(cam, hp + new Vector3(side * 1.5f, .1f, 3.2f), at, 40, .64f, baseName + "_a");
                    Shoot(cam, hp + new Vector3(side * 3.4f, .5f, .9f), at, 42, .64f, baseName + "_b");
                    shot++;
                }
                if (gaze) Object.Destroy(gaze);
                Debug.Log($"[LoadingShotCapture] bowling {venue} {id}: {shot} shots");
            }
        }
    }

}
#endif
