using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GolfArcade.Course;
using GolfArcade.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.Tests
{
    /// DAILY HOLE IN ONE "clear view" sweep on the BUILT holes (12-04, work/final-1204/hole-in-one). Skipped unless HIO_OUT (an
    /// output folder) is set, so an ordinary test run never pays for it.
    ///
    /// What it deals: the next HIO_DAYS days (default 14) in full, then, from a year of days (pure data, nothing built), enough extra
    /// days that every (hole, shot) pair the year ever deals is built at least HIO_PER_PAIR times (default 2). So every hole the
    /// challenge can deal is checked on every shot it can be dealt as, not only the ones the next fortnight happens to draw.
    ///
    /// What it checks, per dealt shot, with the spot the game itself picks (DailyHoleInOne.StartFor with HoleView.GroundNameAt and
    /// GolfGame.DailyLinesClear, as GolfGame.StartHole calls it):
    ///   distance  100–175 yd from the cup (gate), and inside the shot's own band (reported)
    ///   lie       fairway or tee (reported; rough is a soft miss, water / out of bounds a gate failure)
    ///   view      the game's two checks (ViewClear + DailyLinesClear), and an independent one from where the address camera really
    ///             stands (CameraRig.FrameAddress, TV framing): a thin ray to the flag top hits nothing of the hole's, no tree / rock
    ///             / wall of the course data stands in it, and the flag top is on screen
    ///   same      a second pick gives the same spot
    /// One picture per (hole, shot) pair from that camera, the flag top boxed, plus one for every failure.
    public class DailyHoleInOneViewSweepTests
    {
        static string Dir => Environment.GetEnvironmentVariable("HIO_OUT");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static int Day(int offset) => DailyHoleInOne.Today(new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc).AddDays(offset));
        static int Env(string key, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(key), out var n) ? n : fallback;

        [UnityTest, Timeout(3000000)] public IEnumerator Sweep()
        {
            if (string.IsNullOrEmpty(Dir)) { Assert.Ignore("HIO_OUT not set"); yield break; }
            Directory.CreateDirectory(Dir); AudioListener.volume = 0; LogAssert.ignoreFailingMessages = true;
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Golf", UnityEngine.SceneManagement.LoadSceneMode.Single);
            yield return null;
            // the scene's own game stands still: only the hole this sweep builds is in the world
            foreach (var g in Object.FindObjectsByType<GolfGame>(FindObjectsSortMode.None)) g.enabled = false;
            foreach (var v in Object.FindObjectsByType<HoleView>(FindObjectsSortMode.None)) Object.DestroyImmediate(v.gameObject);

            // the year, from the data alone: which (hole, shot) pairs are ever dealt, and on which days
            int year = Env("HIO_YEAR", 365), first = Env("HIO_DAYS", 14), perPair = Env("HIO_PER_PAIR", 2);
            var dealtOn = new SortedDictionary<int, List<int>>();   // hole * 10 + shot index → day offsets
            var names = new Dictionary<int, string>();
            for (int d = 0; d < year; d++)
            {
                var c = DailyHoleInOne.CourseFor(Day(d));
                for (int i = 0; i < c.Holes.Length; i++)
                {
                    int key = c.Holes[i].Number * 10 + (c.Holes[i].Ordinal - 1);
                    if (!dealtOn.TryGetValue(key, out var list)) dealtOn[key] = list = new List<int>();
                    list.Add(d); names[c.Holes[i].Number] = c.Holes[i].Name;
                }
            }
            var todo = new List<(int offset, int shot)>(); var seen = new HashSet<long>(); var count = new Dictionary<int, int>();
            void Add(int offset, int shot, int key) { if (seen.Add(offset * 10L + shot)) { todo.Add((offset, shot)); count[key] = count.TryGetValue(key, out var n) ? n + 1 : 1; } }
            for (int d = 0; d < first; d++)
            {
                var c = DailyHoleInOne.CourseFor(Day(d));
                for (int i = 0; i < c.Holes.Length; i++) Add(d, c.Holes[i].Ordinal - 1, c.Holes[i].Number * 10 + (c.Holes[i].Ordinal - 1));
            }
            foreach (var kv in dealtOn)
                foreach (int d in kv.Value) { if (count.TryGetValue(kv.Key, out var n) && n >= perPair) break; Add(d, kv.Key % 10, kv.Key); }
            var pool = new List<string>();
            foreach (var kv in dealtOn) pool.Add(string.Format(Inv, "{{\"hole\":{0},\"name\":\"{1}\",\"shot\":{2},\"daysDealtInYear\":{3},\"swept\":{4}}}", kv.Key / 10, names[kv.Key / 10], kv.Key % 10 + 1, kv.Value.Count, count.TryGetValue(kv.Key, out var n2) ? n2 : 0));
            File.WriteAllText(Path.Combine(Dir, "pool.json"), "[\n" + string.Join(",\n", pool) + "\n]");

            var rows = new List<string>(); var fails = new List<string>(); var soft = new List<string>();
            var pictured = new HashSet<int>();
            var parent = new GameObject("HIO sweep").transform;
            foreach (var (offset, shot) in todo)
            {
                int day = Day(offset);
                var course = DailyHoleInOne.CourseFor(day);
                Hole hole = null; int index = -1;
                for (int i = 0; i < course.Holes.Length; i++) if (course.Holes[i].Ordinal - 1 == shot) { hole = course.Holes[i]; index = i; }
                if (hole == null) continue;
                var view = HoleView.Build(hole, parent);
                Physics.SyncTransforms();
                yield return null;
                // (the game passes the hole's place in the day's course, which is its shot)
                var spot = DailyHoleInOne.StartFor(day, index, hole, HoleView.GroundNameAt, GolfGame.DailyLinesClear);
                var again = DailyHoleInOne.StartFor(day, index, hole, HoleView.GroundNameAt, GolfGame.DailyLinesClear);
                var cup = hole.Pin;
                double yards = spot.DistanceTo(cup);
                var lie = hole.LieAt(spot);
                string turf = HoleView.GroundNameAt(spot);
                var band = DailyHoleInOne.BandFor(index);
                bool inRange = yards >= DailyHoleInOne.MinYards - 1e-6 && yards <= DailyHoleInOne.MaxYards + 1e-6;
                bool inBand = yards >= band.Min - 1e-6 && yards <= band.Max + 1e-6;
                bool dry = hole.HazardAt(spot) == null && hole.OnLand(spot) && lie != CourseLie.Water && lie != CourseLie.OutOfBounds;
                bool fair = dry && (lie == CourseLie.Fairway || lie == CourseLie.Tee);
                bool view1 = DailyHoleInOne.ViewClear(hole, spot, cup), view2 = GolfGame.DailyLinesClear(spot, cup);
                bool same = spot.X == again.X && spot.D == again.D;

                // the address camera as the game frames it on the TV (CameraRig.FrameAddress, landscape), aimed at the pin
                var ball = HoleView.ToWorld(spot); var pin = HoleView.ToWorld(cup);
                var aim = pin - ball; aim.y = 0; aim.Normalize();
                var right = Vector3.Cross(Vector3.up, aim);
                var eye = Floor(ball - aim * 3.85f + right * .55f + Vector3.up * 2.05f);
                var lookAt = ball + aim * 3f + Vector3.up * .95f;
                var flag = pin + Vector3.up * (float)DailyHoleInOne.FlagUp;
                string blocker = Blocker(eye, flag, hole, view.transform);
                // the handheld (portrait) framing stands a little farther back and higher: reported, not gated
                string blockerTall = Blocker(Floor(ball - aim * 4.65f - right * .2f + Vector3.up * 2.45f), flag, hole, view.transform);

                try { view.ShowFlag(true); } catch { }
                var cam = new GameObject("HIO sweep camera").AddComponent<Camera>();
                // (as CameraRig.Create makes the game's)
                cam.fieldOfView = 60; cam.nearClipPlane = .05f; cam.farClipPlane = HoleAtmosphere.FarClip; cam.aspect = 16f / 9f;
                cam.clearFlags = CameraClearFlags.Skybox; cam.backgroundColor = new Color(.55f, .78f, .95f);
                cam.transform.position = eye; cam.transform.LookAt(lookAt);
                var vp = cam.WorldToViewportPoint(flag);
                bool onScreen = vp.z > 0 && vp.x > .02f && vp.x < .98f && vp.y > .02f && vp.y < .98f;
                bool seen2 = blocker == null && onScreen;

                bool pass = inRange && dry && view1 && view2 && seen2 && same;
                string name = string.Format(Inv, "hole{0:00}_shot{1}_{2}{3}", hole.Number, index + 1, day, pass ? "" : "_FAIL");
                int pair = hole.Number * 10 + index;
                bool picture = !pass || pictured.Add(pair);
                if (picture) Shot(cam, vp, Path.Combine(Dir, name + ".jpg"));
                Object.DestroyImmediate(cam.gameObject);

                rows.Add(string.Format(Inv, "{{\"day\":{0},\"shot\":{1},\"hole\":{2},\"name\":\"{3}\",\"yards\":{4:0.0},\"inRange\":{5},\"inBand\":{6},\"lie\":\"{7}\",\"turf\":\"{8}\",\"viewData\":{9},\"viewColliders\":{10},\"cameraRay\":{11},\"cameraRayPortrait\":{12},\"flagOnScreen\":{13},\"same\":{14},\"pass\":{15},\"img\":{16}}}",
                    day, index + 1, hole.Number, hole.Name, yards, B(inRange), B(inBand), lie, turf, B(view1), B(view2), blocker == null ? "true" : "\"" + blocker + "\"", blockerTall == null ? "true" : "\"" + blockerTall + "\"", B(onScreen), B(same), B(pass), picture ? "\"" + name + ".jpg\"" : "null"));
                string who = $"{day} shot {index + 1} hole {hole.Number} {hole.Name}";
                if (!inRange) fails.Add($"{who}: {yards:F1} yd");
                if (!dry) fails.Add($"{who}: lie {lie}");
                if (!view1 || !view2) fails.Add($"{who}: view data {view1} colliders {view2}");
                if (!seen2) fails.Add($"{who}: address camera {(blocker ?? "clear")}, flag on screen {onScreen} {vp}");
                if (!same) fails.Add($"{who}: not deterministic");
                if (!inBand && inRange) soft.Add($"{who}: {yards:F1} yd is outside its own band {band.Min:F0}-{band.Max:F0}");
                if (dry && !fair) soft.Add($"{who}: lie {lie}");
                if (blockerTall != null) soft.Add($"{who}: portrait camera {blockerTall}");
                Object.DestroyImmediate(view.gameObject);
                yield return null;
                if (rows.Count % 10 == 0)
                {
                    File.WriteAllText(Path.Combine(Dir, "sweep.json"), "[\n" + string.Join(",\n", rows) + "\n]");
                    File.WriteAllText(Path.Combine(Dir, "sweep_fails.txt"), string.Join("\n", fails));
                    yield return Resources.UnloadUnusedAssets();
                }
            }
            File.WriteAllText(Path.Combine(Dir, "sweep.json"), "[\n" + string.Join(",\n", rows) + "\n]");
            File.WriteAllText(Path.Combine(Dir, "sweep_fails.txt"), string.Join("\n", fails));
            File.WriteAllText(Path.Combine(Dir, "sweep_soft.txt"), string.Join("\n", soft));
            File.WriteAllText(Path.Combine(Dir, "sweep_done.txt"), $"{rows.Count} dealt shots, {fails.Count} failures, {soft.Count} soft notes");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        static string B(bool b) => b ? "true" : "false";

        /// CameraRig.ClearGround: the camera never sits lower than .65 yd over the ground under it.
        static Vector3 Floor(Vector3 eye)
        {
            eye.y = Mathf.Max(eye.y, (float)HoleView.GroundHeight(new CoursePoint(eye.x, eye.z)) + .65f);
            return eye;
        }

        /// What stands between `eye` and the flag top: one of the hole's colliders on a thin ray (stopping 1.5 yd short, at the
        /// flagstick's own green) or one of the course data's trees, rocks and walls; null when the line is clear.
        static string Blocker(Vector3 eye, Vector3 flag, Hole hole, Transform root)
        {
            var to = flag - eye; float length = to.magnitude;
            foreach (var h in Physics.RaycastAll(eye, to / length, length - 1.5f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(root)) return $"{h.collider.name} at {h.distance:F0}/{length:F0} yd";
            if (hole.Obstacles != null)
                for (int k = 1; k < 120; k++)
                {
                    var p = Vector3.Lerp(eye, flag, k / 120f); var at = new CoursePoint(p.x, p.z);
                    if (at.DistanceTo(hole.Pin) < 3) continue;
                    foreach (var o in hole.Obstacles)
                        if (new CoursePoint(o.X, o.D).DistanceTo(at) < Math.Max(o.Radius, o.TrunkRadius) && p.y > o.Base && p.y < o.Top) return $"{o.Kind} at {o.X:F0},{o.D:F0}";
                }
            return null;
        }

        /// The camera's picture at 1600×900 with the flag top boxed (yellow), so it can be found 175 yd out.
        static void Shot(Camera cam, Vector3 vp, string path)
        {
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            var t = new Texture2D(W, H, TextureFormat.RGB24, false); RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
            if (vp.z > 0)
            {
                int cx = Mathf.RoundToInt(vp.x * W), cy = Mathf.RoundToInt(vp.y * H); const int R = 26;
                var c = new Color(1f, .9f, 0f);
                for (int k = -R; k <= R; k++)
                    for (int w = 0; w < 3; w++)
                    {
                        Put(t, cx + k, cy - R - w, c); Put(t, cx + k, cy + R + w, c); Put(t, cx - R - w, cy + k, c); Put(t, cx + R + w, cy + k, c);
                    }
            }
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToJPG(85));
            Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt);
        }
        static void Put(Texture2D t, int x, int y, Color c) { if (x >= 0 && y >= 0 && x < t.width && y < t.height) t.SetPixel(x, y, c); }
    }
}
