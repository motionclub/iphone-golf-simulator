#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GolfArcade.Course;
using GolfArcade.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GolfArcade.EditorTools
{
    /// map-polish weather 11-24: every weather on several holes in ONE editor launch (CurrentGolfSwingFilm films one shot per launch).
    /// WX_OUT=<dir>  WX_PLAN="12:Clear,12:Rain,12:Storm,21:Rain,12:Rain@Snow,12:Clearing" (hole:weather[@sky]; Clearing = rain that clears:
    /// sunbeams + rainbow). Per item: <dir>/<hole>_<weather>/tee.jpg (address view), flash.jpg (storms: a strike), flight_NN.jpg,
    /// and f_*.jpg frames for a short clip (WX_CLIP=0 skips them). Wind: WX_WIND_MPH (default 0; Gusty 16).
    [InitializeOnLoad]
    public static class WeatherFilm
    {
        const string Flag = "WeatherFilm.Active";
        static WeatherFilm() { EditorApplication.update += Boot; }
        public static void Run() { EditorSceneManager.OpenScene("Assets/Scenes/Golf.unity"); SessionState.SetBool(Flag, true); EditorApplication.isPlaying = true; }
        static void Boot()
        {
            if (!SessionState.GetBool(Flag, false) || !EditorApplication.isPlaying || Object.FindFirstObjectByType<WeatherFilmRunner>()) return;
            var g = Object.FindFirstObjectByType<GolfGame>(); if (!g || !HoleView.Current) return;
            try { new GameObject("Weather film").AddComponent<WeatherFilmRunner>().Begin(g); } catch (Exception e) { Debug.LogException(e); End(1); }
        }
        public static void End(int code)
        {
            SessionState.SetBool(Flag, false); Time.captureFramerate = 0; Time.timeScale = 1; Weathers.ForcedSky = null;
            if (Application.isBatchMode) EditorApplication.Exit(code); else EditorApplication.isPlaying = false;
        }
    }

    [DefaultExecutionOrder(10001)]
    public sealed class WeatherFilmRunner : MonoBehaviour
    {
        struct Item { public int hole; public string weather; public Sky? sky; public bool meadow; }
        readonly List<Item> plan = new();
        GolfGame game; string root, dir; int index = -1, stage, tick, frames, flightShots; bool clip;
        static int W => int.Parse(Env("FILM_W", "1280")); static int H => int.Parse(Env("FILM_H", "720"));
        static string Env(string k, string d) => Environment.GetEnvironmentVariable(k) ?? d;

        public void Begin(GolfGame g)
        {
            game = g; root = Path.GetFullPath(Env("WX_OUT", "wx")); Directory.CreateDirectory(root);
            clip = Env("WX_CLIP", "1") != "0";
            foreach (var s in Env("WX_PLAN", "12:Clear,12:Rain,12:Storm").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = s.Split('@'); var hw = at[0].Split(':');
                bool m = hw[0].StartsWith("m");   // m2 = the Meadow practice course's hole 2
                plan.Add(new Item { hole = int.Parse(m ? hw[0].Substring(1) : hw[0]), meadow = m, weather = hw[1], sky = at.Length > 1 && Enum.TryParse<Sky>(at[1], true, out var k) ? k : null });
            }
            Time.captureFramerate = 60; Time.timeScale = 1; UnityEngine.Random.InitState(3108);
            game.Demo = true; game.CompressRunout = true; game.ChooseHoles(0); game.Play();
            Next();
        }

        WeatherView View => game.WeatherShown;

        void Next()
        {
            index++;
            if (index >= plan.Count) { Debug.Log("[WeatherFilm] done " + plan.Count); WeatherFilm.End(0); enabled = false; return; }
            var it = plan[index];
            Weathers.ForcedSky = it.sky;
            string wx = it.weather == "Clearing" ? "Rain" : it.weather.Split('>')[0];
            Environment.SetEnvironmentVariable("DREAM_WEATHER", wx);
            dir = Path.Combine(root, $"{(it.meadow ? "m" : "")}{it.hole}_{it.weather.Replace('>', '-')}{(it.sky.HasValue ? "_" + it.sky : "")}"); Directory.CreateDirectory(dir);
            if (it.meadow) typeof(GolfGame).GetField("course", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, GolfArcade.Course.Course.Meadow());
            game.JumpToHole(it.hole);
            double mph = double.Parse(Env("WX_WIND_MPH", wx == "Gusty" ? "16" : wx == "Storm" ? "14" : wx == "Rain" ? "6" : "0"), System.Globalization.CultureInfo.InvariantCulture);
            game.SetWind(new Wind(mph, double.Parse(Env("WX_WIND_DEGREES", "60"), System.Globalization.CultureInfo.InvariantCulture)));
            stage = 0; tick = 0; frames = 0; flightShots = 0;
            Debug.Log($"[WeatherFilm] {index + 1}/{plan.Count} hole {it.hole} {it.weather} sky {(it.sky?.ToString() ?? "own")} -> {dir}");
        }

        void Shot(string name) => GameCapture.Save(Path.Combine(dir, name + ".jpg"), W, H);

        void LateUpdate()
        {
            if (index < 0 || index >= plan.Count) return;
            try { Step(); } catch (Exception e) { Debug.LogException(e); WeatherFilm.End(1); enabled = false; }
        }

        void Step()
        {
            var it = plan[index];
            var cam = Camera.main; if (cam) { cam.aspect = (float)W / H; cam.rect = new Rect(0, 0, 1, 1); }
            tick++;
            if (stage == 0) { if (game.Current == GolfGame.State.Aim && tick > 30) { stage = 1; tick = 0; GolfArcade.Majestic.MajesticWeather.Current?.Snap(); } return; }
            if (stage == 1)
            {
                // settle (weather snapped, particles fill the air)
                if (tick == 5) GolfArcade.Majestic.MajesticWeather.Current?.Snap();
                if (tick < 150) return;
                Shot("tee");
                if (Env("WX_REVIEW", "0") != "0") { stage = 6; tick = 0; pose = 0; return; }
                stage = 7; tick = 0; return;
            }
            if (stage == 6) { Review(it); return; }
            if (stage == 7)
            {
                if (it.weather == "Storm" && View) { View.Strike(); stage = 2; tick = 0; return; }
                if (it.weather == "Clearing" && View) { View.Change(Weather.Clear); View.Rainbow(game.CurrentHole.Pin); stage = 3; tick = 0; return; }
                if (it.weather.Contains(">") && View && Enum.TryParse<Weather>(it.weather.Split('>')[1], out var to)) { View.Change(to); stage = 3; tick = 0; return; }
                stage = 4; tick = 0; return;
            }
            if (stage == 2)
            {
                if (tick == 2 || tick == 5 || tick == 15) Shot("flash_" + tick);
                if (tick >= 40) { stage = 4; tick = 0; }
                return;
            }
            if (stage == 3)
            {
                Frame();   // the change itself, as a clip
                if (tick % 120 == 0) Shot("turn_" + tick);
                if (it.weather.Contains(">") && tick >= 600) { stage = 4; tick = 0; return; }
                if (tick == 300) Shot("clearing_5s");
                if (tick >= 720) { Shot("clearing"); stage = 4; tick = 0; }
                return;
            }
            if (stage == 4)
            {
                if (Env("WX_SWING", "1") == "0") { Next(); return; }   // review only: no shot
                if (tick <= 54) { game.ShowBackswing(.9 * Mathf.SmoothStep(0, 1, tick / 54f)); Frame(); return; }
                if (tick < 66) { Frame(); return; }
                var target = game.GreenTarget(5, 18, 7);
                if (!target.HasValue) { var h = game.CurrentHole; double a = h.Tee.HeadingTo(h.Pin) * Math.PI / 180; double d = Math.Min(h.Length * .7, 195); target = new CoursePoint(h.Tee.X + Math.Sin(a) * d, h.Tee.D + Math.Cos(a) * d); }
                game.StrikeToward(target.Value); stage = 5; tick = 0; return;
            }
            if (stage == 5)
            {
                if (tick < int.Parse(Env("WX_FLIGHT_TICKS", "300"))) Frame();
                if (tick == 60 || tick == 140 || tick == 240) Shot("flight_" + (flightShots++));
                if ((tick >= int.Parse(Env("WX_FLIGHT_TICKS", "300")) && game.Current != GolfGame.State.Flight) || tick > 1500) { Next(); }
            }
        }

        // ---- review stills (WX_REVIEW=1): the game camera itself is moved (the rain / snow layers ride on it) to the distances the
        // player sees: near (on the turf round the ball), mid (fairway, trees, cliffs), far (horizon) and sky; storms flash on far.
        int pose;
        static readonly string[] Poses = { "r_near", "r_mid", "r_far", "r_sky" };
        void Review(Item it)
        {
            var cam = Camera.main; if (!cam) { stage = 7; tick = 0; return; }
            var ball = HoleView.ToWorld(game.BallAt, .1);
            float a = (float)game.AimHeading * Mathf.Deg2Rad;
            var f = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); var r = Vector3.Cross(Vector3.up, f);
            Vector3 from, at; float fov;
            switch (pose)
            {
                case 0: from = ball - f * 1.7f + r * .6f + Vector3.up * .55f; at = ball + f * 4.5f; fov = 58; break;
                case 1: from = ball - f * 2f + Vector3.up * 5f; at = ball + f * 110f; at.y = (float)HoleView.GroundHeight(HoleView.ToCourse(at)) + 3; fov = 50; break;
                case 2: from = ball + Vector3.up * 3f; at = from + f * 1000f + Vector3.up * 25f; fov = 55; break;
                default: from = ball + Vector3.up * 2f; at = from + f * 600f + Vector3.up * 330f; fov = 65; break;
            }
            if (pose == 0) { var g = (float)HoleView.GroundHeight(HoleView.ToCourse(from)); if (from.y < g + .35f) from.y = g + .35f; }
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov;
            if (it.weather == "Storm" && pose == 2 && tick == 26 && View) View.Strike();
            if (tick == 28 && it.weather == "Storm" && pose == 2) Render(cam, "r_far_flash");
            if (tick < 30) return;
            Render(cam, Poses[pose]);
            pose++; tick = 0;
            if (pose >= Poses.Length) { stage = 7; tick = 0; }
        }

        void Render(Camera cam, string name)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24); float aspect = cam.aspect;
            cam.targetTexture = rt; cam.aspect = (float)W / H; cam.Render(); cam.targetTexture = null; cam.aspect = aspect;
            var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply();
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), t.EncodeToJPG(90)); Destroy(t);
        }

        void Frame()
        {
            if (!clip || tick % 2 != 0) return;
            GameCapture.Save(Path.Combine(dir, $"f_{frames++:D5}.jpg"), W, H);
        }
    }
}
#endif
