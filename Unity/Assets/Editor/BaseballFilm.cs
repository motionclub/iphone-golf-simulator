#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using GolfArcade.Baseball;
using GolfArcade.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GolfArcade.EditorTools
{
    /// Proof stills of baseball (PLAN_Baseball.md gate V1): the computer plays both sides at the game's own 30 fps clock while the
    /// script forces a few moments worth seeing (a home run, a grounder, the pitcher's view with the meter run by taps). Batch:
    ///   -executeMethod GolfArcade.EditorTools.BaseballFilm.Run   BB_FILM_OUT=<dir>   [BB_FILM_FRAMES=1: every 3rd frame too]
    /// Output: <dir>/NN_name.jpg, <dir>/log.txt.
    /// BB_FILM_VIDEO=1: the demo instead: every frame (<dir>/frames/f_NNNNN.jpg, 30 fps) and the game's sound (<dir>/sound.wav,
    /// AudioRenderer), with captions naming each feature; the phone's side is played by the script (SUPER, the swing, DIVE, the meter).
    [InitializeOnLoad]
    public static class BaseballFilm
    {
        const string Flag = "BaseballFilm";
        public const string ScenePath = "Assets/Scenes/Baseball.unity";
        static IEnumerator script;
        static readonly System.Collections.Generic.Stack<IEnumerator> stack = new System.Collections.Generic.Stack<IEnumerator>();
        static int lastFrame = -1, shot;
        static bool video; static int videoFrame;
        static readonly System.Collections.Generic.List<float> audio = new System.Collections.Generic.List<float>();
        static Text caption; static float captionAt;
        // the soundtrack: every sound the game started (frame, clip file, volume); the code-made ones are written out as WAVs
        static readonly System.Text.StringBuilder sounds = new System.Text.StringBuilder();
        static readonly System.Collections.Generic.Dictionary<AudioClip, string> soundFiles = new System.Collections.Generic.Dictionary<AudioClip, string>();
        static string SoundFile(AudioClip clip)
        {
            if (soundFiles.TryGetValue(clip, out var f)) return f;
            var asset = AssetDatabase.GetAssetPath(clip);
            if (!string.IsNullOrEmpty(asset)) f = Path.GetFullPath(asset);
            else
            {
                // made in code (the crack, the pop, the whoosh...): its samples to a WAV
                f = Path.Combine(output, "sounds", clip.name + ".wav"); Directory.CreateDirectory(Path.GetDirectoryName(f));
                var data = new float[clip.samples * clip.channels]; clip.GetData(data, 0);
                using (var w = new BinaryWriter(File.Create(f)))
                {
                    int bytes = data.Length * 2;
                    w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                    w.Write(16); w.Write((short)1); w.Write((short)clip.channels); w.Write(clip.frequency); w.Write(clip.frequency * clip.channels * 2); w.Write((short)(clip.channels * 2)); w.Write((short)16);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                    foreach (var v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767), -32768, 32767));
                }
            }
            return soundFiles[clip] = f;
        }
        static void Heard(AudioClip clip, float volume) { if (video && clip) sounds.AppendLine($"{videoFrame}\t{volume.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}\t{SoundFile(clip)}"); }
        static string output;
        static System.Text.StringBuilder log;

        static BaseballFilm() { EditorApplication.update += Tick; }

        /// Creates the Baseball scene: one GameObject with BaseballGame, which builds everything.
        public static void EnsureScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Baseball").AddComponent<BaseballGame>();
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            // in the build, after the other sports
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == ScenePath)) { scenes.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = scenes.ToArray(); }
            AssetDatabase.SaveAssets();
        }

        public static void MakeScene() { EnsureScene(); if (Application.isBatchMode) EditorApplication.Exit(0); }

        public static void Run()
        {
            script = null; stack.Clear(); lastFrame = -1; shot = 0;
            BaseballGame.RequireAimLock = false;   // (no phone to lock the aim: the films throw straight from the set)
            if (!File.Exists(ScenePath)) EnsureScene();
            EditorSceneManager.OpenScene(ScenePath);
            EditorUtility.audioMasterMute = true;
            SessionState.SetBool(Flag, true); EditorApplication.isPlaying = true;
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Flag, false) || !EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            var game = Object.FindFirstObjectByType<BaseballGame>();
            if (!game || !game.Initialized) return;
            try
            {
                if (script == null) { script = Environment.GetEnvironmentVariable("BB_FILM_VIDEO") == "1" ? Demo(game) : Record(game); stack.Clear(); stack.Push(script); }
                if (!Step()) Finish(0);
                else if (video) VideoFrame();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "error.txt"), e.ToString());
                Finish(1);
            }
        }

        /// One frame of the script: runs the innermost coroutine; a yielded IEnumerator runs to its end before its caller goes on.
        static bool Step()
        {
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator inner) { stack.Push(inner); continue; }
                return true;
            }
            return false;
        }

        /// A still from a camera placed here (the game's camera is put back after).
        static void CloseUp(BaseballGame game, string name, Vector3 pos, Vector3 look, float fov = 30)
        {
            var cam = game.GameplayCamera; var (p, r, f) = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos)); cam.fieldOfView = fov;
            Still(name);
            cam.transform.SetPositionAndRotation(p, r); cam.fieldOfView = f;
        }

        static void Finish(int code)
        {
            if (log != null && output != null) File.WriteAllText(Path.Combine(output, "log.txt"), log.ToString());
            if (video)
            {
                AudioRenderer.Stop(); WriteWav(Path.Combine(output, "sound.wav")); video = false;
                BaseballAudio.Heard -= Heard;
                var game = Object.FindFirstObjectByType<BaseballGame>(); var a = game ? game.GetComponent<BaseballAudio>() : null;
                if (a && a.Bed) sounds.Insert(0, $"bed\t{a.BedVolume.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}\t{SoundFile(a.Bed)}\n");
                File.WriteAllText(Path.Combine(output, "sounds.tsv"), sounds.ToString());
            }
            SessionState.SetBool(Flag, false); Time.captureFramerate = 0;
            if (Application.isBatchMode) EditorApplication.Exit(code); else EditorApplication.isPlaying = false;
        }

        static void Still(string name)
        {
            GameCapture.Save(Path.Combine(output, $"{++shot:00}_{name}.jpg"), 1280, 720);
            Log($"still {shot:00}_{name}");
            // the cut-in's portrait camera, as it drew (to check what the face window shows)
            var portrait = Object.FindFirstObjectByType<BaseballPortrait>();
            if (portrait && portrait.Showing && portrait.Texture)
            {
                var rt = RenderTexture.active; RenderTexture.active = portrait.Texture;
                var tex = new Texture2D(portrait.Texture.width, portrait.Texture.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); tex.Apply(); RenderTexture.active = rt;
                File.WriteAllBytes(Path.Combine(output, $"{shot:00}_{name}_portrait.jpg"), tex.EncodeToJPG(90)); Object.Destroy(tex);
            }
        }
        static void Log(string line) { log.AppendLine($"[{Time.time:0.00}] {line}"); Debug.Log("[BaseballFilm] " + line); }

        static IEnumerator Wait(float seconds) { float until = Time.time + seconds; while (Time.time < until) yield return null; }
        static IEnumerator Until(Func<bool> done, float max = 30) { float until = Time.time + max; while (!done() && Time.time < until) yield return null; }

        /// The TV menu's sport card art (Resources/Club/club-baseball.png, a rendered object like the others): ball, bat and glove,
        /// rendered on black and on white so the alpha comes out of the difference (URP's post stack does not keep it).
        static void RenderArt(string path)
        {
            const int size = 512, big = 1024;   // rendered at twice the size and boxed down (a multisampled target reads back black)
            var root = new GameObject("ArtRig"); root.transform.position = new Vector3(0, -400, 0);
            var bat = BaseballArt.Bat(root.transform);
            bat.transform.localPosition = new Vector3(-.30f, -.40f, .06f);
            bat.transform.localRotation = Quaternion.LookRotation(new Vector3(.52f, .85f, -.05f).normalized, Vector3.back);
            var glove = BaseballArt.Glove(root.transform, false);
            glove.transform.localPosition = new Vector3(.12f, -.10f, .10f); glove.transform.localScale = Vector3.one * 1.45f;
            glove.transform.localRotation = Quaternion.Euler(-70, -20, 10);
            var ball = BaseballArt.Ball(root.transform); ball.GetComponent<TrailRenderer>().enabled = false;
            ball.transform.localPosition = new Vector3(.10f, -.14f, -.06f); ball.transform.localScale = Vector3.one * .19f; ball.transform.localRotation = Quaternion.Euler(25, 60, 15);
            var lightGo = new GameObject("ArtKey"); lightGo.transform.SetParent(root.transform, false);
            var key = lightGo.AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.4f; key.color = new Color(1, .96f, .9f); lightGo.transform.rotation = Quaternion.Euler(35, -30, 0);
            var cam = new GameObject("ArtCam").AddComponent<Camera>(); cam.transform.SetParent(root.transform, false);
            cam.transform.localPosition = new Vector3(0, 0, -2.1f); cam.transform.LookAt(root.transform.position);
            cam.fieldOfView = 27; cam.nearClipPlane = .05f; cam.farClipPlane = 10; cam.clearFlags = CameraClearFlags.SolidColor; cam.cullingMask = ~0;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None;
            Color32[] Shoot(Color background)
            {
                cam.backgroundColor = background;
                var rt = RenderTexture.GetTemporary(big, big, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var t = new Texture2D(big, big, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, big, big), 0, 0); t.Apply(); RenderTexture.active = null;
                cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt); var px = t.GetPixels32(); Object.DestroyImmediate(t);
                var half = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int r = 0, g = 0, b = 0;
                        for (int k = 0; k < 4; k++) { var c = px[(2 * y + k / 2) * big + 2 * x + k % 2]; r += c.r; g += c.g; b += c.b; }
                        half[y * size + x] = new Color32((byte)(r / 4), (byte)(g / 4), (byte)(b / 4), 255);
                    }
                return half;
            }
            var onBlack = Shoot(Color.black); var onWhite = Shoot(Color.white);
            var outPx = new Color32[size * size];
            for (int i = 0; i < outPx.Length; i++)
            {
                float a = 1 - ((onWhite[i].r - onBlack[i].r) + (onWhite[i].g - onBlack[i].g) + (onWhite[i].b - onBlack[i].b)) / (3f * 255f);
                a = Mathf.Clamp01(a);
                var c = a > .004f ? new Color(onBlack[i].r / 255f / a, onBlack[i].g / 255f / a, onBlack[i].b / 255f / a, a) : Color.clear;
                outPx[i] = c;
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false); tex.SetPixels32(outPx); tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.Destroy(root);
            Log("art " + path);
        }

        /// BB_FILM_BATTER=1: the swing frozen at ten points (ForcedSwing), each from the plate side, the pitcher's side and behind,
        /// for judging the stance, the grip and the swing (sheet.jpg is put together afterwards).
        static IEnumerator BatterSheet(BaseballGame game)
        {
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch);
            yield return Wait(.3f);
            game.SetPaused(true);
            var b = game.BatterHero; var c = game.FielderHero(1);
            if (c) c.gameObject.SetActive(false);
            float[] points = { 0, .14f, .28f, .36f, .44f, .5f, .56f, .66f, .8f, 1f };
            var views = new[]
            {
                ("plate", new Vector3(1.7f, 1.2f, .5f), new Vector3(-.9f, 1.0f, .35f)),
                ("pitcher", new Vector3(-.4f, 1.35f, 4.4f), new Vector3(-.95f, 1.0f, .3f)),
                ("behind", new Vector3(-.3f, 1.45f, -3.4f), new Vector3(-.95f, 1.0f, .45f)),
            };
            for (int i = 0; i < points.Length; i++)
            {
                b.ForcedSwing = points[i]; b.MeetHeight = .85f; b.LookAt = new Vector3(0, 1.6f, Diamond.RubberZ);
                yield return null; yield return null;
                foreach (var (name, pos, look) in views) CloseUp(game, $"swing{i:00}_{points[i]:0.00}_{name}", pos, look, 42);
            }
            b.ForcedSwing = float.NaN; if (c) c.gameObject.SetActive(true);
            game.SetPaused(false);
        }

        // ---------------------------------------------------------------- every move, alone on the grass
        /// BB_FILM_POSES=1: every move on one hero standing alone on the outfield grass, frame by frame (15 fps) from two or three
        /// sides: <dir>/NNN_<move>_<view>_FFF.jpg (sheets and clips are put together afterwards). BB_FILM_ONLY=swing,dive picks
        /// moves; BB_FILM_FEMALE=1 films the female hero.
        static IEnumerator PoseFilm(BaseballGame game)
        {
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            yield return Wait(3f);   // (the PLAY BALL banner gone first)
            game.SetPaused(true);
            foreach (var h0 in Object.FindObjectsByType<BaseballHero>(FindObjectsSortMode.None)) h0.gameObject.SetActive(false);
            foreach (Transform c in game.transform) if (c.name == "Bat" || c.name == "Baseball") c.gameObject.SetActive(false);
            var only = (Environment.GetEnvironmentVariable("BB_FILM_ONLY") ?? "").Split(',');
            bool Want(string m) => only.Length == 0 || only[0] == "" || Array.IndexOf(only, m) >= 0;
            bool female = Environment.GetEnvironmentVariable("BB_FILM_FEMALE") == "1";
            var stage = new GameObject("PoseStage").transform;
            var spot = new Vector3(0, 0, 40);
            var ball = BaseballArt.Ball(stage); ball.SetActive(false);
            var basis = Quaternion.identity;
            BaseballHero Make(bool catcher)
            {
                var h = BaseballHero.Spawn(stage, female, "PoseHero");
                h.Glove = BaseballArt.Glove(h.transform, catcher);
                h.Dress(game.TeamShirt[0], game.TeamPants[0], new Color(.10f, .10f, .12f), null);
                h.Place(spot, 0);
                return h;
            }
            var views3 = new[] { ("front", new Vector3(.4f, 1.15f, 3.8f)), ("left", new Vector3(-3.8f, 1.15f, .3f)), ("back", new Vector3(2.4f, 1.5f, -2.9f)) };
            var views2 = new[] { ("front", new Vector3(.4f, 1.15f, 3.8f)), ("right", new Vector3(3.8f, 1.15f, .3f)) };
            IEnumerator Act(string name, BaseballHero h, float seconds, Action<float> drive, (string, Vector3)[] views)
            {
                int frame = 0;
                for (float t = 0; t <= seconds; t += 1f / 30, frame++)
                {
                    drive(t);
                    yield return null;
                    if (frame % 2 == 0)
                    {
                        var at = new Vector3(h.Position.x, 0, h.Position.z) + Vector3.up * .85f;
                        foreach (var (v, off) in views) CloseUp(game, $"{name}_{v}_{frame:000}", at - Vector3.up * .85f + basis * off, at, 34);
                    }
                }
            }

            if (Want("swing") || Want("take"))
            {
                var h = Make(false);
                var bat = BaseballArt.Bat(stage); h.Bat = bat; h.Mode = BaseballHero.Move.Batter; h.MeetHeight = .85f; h.WearHelmet(true);
                var swoosh = BaseballFx.SwingTrail(bat.transform);
                h.LookAt = spot + new Vector3(-18, 1.6f, 0);
                // stance, the load as the pitcher comes through, the stride held, the swing (launch to contact .13 s, through .35 s), back
                float Swing(float t, bool swing)
                {
                    if (t < .5f) return -1;
                    if (t < .85f) return Mathf.Lerp(0, .2f, (t - .5f) / .35f);
                    if (t < 1.15f) return Mathf.Min(.28f, .2f + (t - .85f) * .3f);
                    if (!swing) return -1;
                    float s = t - 1.15f;
                    if (s < .13f) return Mathf.Lerp(.28f, .5f, s / .13f);
                    if (s < .48f) return .5f + (s - .13f) / .35f * .5f;
                    return s < 1.0f ? 1 : -1;
                }
                if (Want("swing")) yield return Act("swing", h, 3.0f, t => { h.Swing = Swing(t, true); swoosh.emitting = h.Swing > .3f && h.Swing < .9f; }, views3);
                h.Swing = -1; for (int i = 0; i < 20; i++) yield return null;
                if (Want("take")) yield return Act("take", h, 2.0f, t => h.Swing = Swing(t, false), new[] { views3[0] });
                h.MeetHeight = .5f;
                if (Want("swing")) yield return Act("lowswing", h, 2.4f, t => h.Swing = Swing(t, true), new[] { views3[1] });
                Object.Destroy(h.gameObject); Object.Destroy(bat);
            }
            if (Want("pitch"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Pitcher; h.HoldsBall = true; h.BallInHand = ball.transform; ball.SetActive(true);
                h.Glove.SetActive(true); h.LookAt = spot + new Vector3(0, 1, 18);
                yield return Act("pitch", h, 2.4f, t => { h.Delivery = t < .3f ? -1 : t - .3f; h.HoldsBall = t - .3f < BaseballPitch.Windup; if (!h.HoldsBall) ball.SetActive(false); }, new[] { ("right", new Vector3(3.8f, 1.15f, .6f)), ("front", new Vector3(.4f, 1.3f, 4.5f)) });
                ball.SetActive(false); Object.Destroy(h.gameObject);
            }
            if (Want("catcher"))
            {
                var h = Make(true); h.Mode = BaseballHero.Move.Catcher; h.Glove.SetActive(true); h.LookAt = spot + new Vector3(0, 1, 18);
                yield return Act("catcher", h, 2.6f, t =>
                {
                    h.GloveAt = spot + (t < .7f ? new Vector3(0, .75f, .6f) : t < 1.2f ? new Vector3(-.2f, .45f, .6f) : new Vector3(.2f, 1.0f, .6f));
                    h.Throwing = t > 1.7f && t < 1.95f ? (t - 1.7f) / .25f * .7f : -1;
                }, views2);
                Object.Destroy(h.gameObject);
            }
            if (Want("catches"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Fielder; h.Glove.SetActive(true); h.Ready = 1;
                Vector3[] targets = { new Vector3(-.15f, .08f, .65f), new Vector3(-.25f, .45f, .55f), new Vector3(-.1f, 1.15f, .45f), new Vector3(-.15f, 1.95f, .35f), new Vector3(-.75f, .9f, .3f) };
                yield return Act("catches", h, 5f, t =>
                {
                    int i = Mathf.Min(targets.Length - 1, (int)(t / 1f)); float u = t - i;
                    bool reach = u > .25f && u < .8f;
                    h.GloveAt = reach ? spot + targets[i] : (Vector3?)null;
                    ball.SetActive(reach); if (reach) ball.transform.position = spot + targets[i] + Vector3.forward * .05f;
                    h.LookAt = spot + targets[i];
                }, views2);
                ball.SetActive(false); Object.Destroy(h.gameObject);
            }
            if (Want("throw"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Fielder; h.Glove.SetActive(true); h.Ready = .2f; h.BallInHand = ball.transform; h.LookAt = spot + new Vector3(0, 1.4f, 25);
                yield return Act("throw", h, 1.8f, t =>
                {
                    h.HoldsBall = t < .3f + .65f * BaseballHero.ThrowRelease; ball.SetActive(h.HoldsBall);
                    h.Throwing = t >= .3f && t < .95f ? (t - .3f) / .65f : -1;
                }, new[] { ("right", new Vector3(3.8f, 1.15f, .6f)), ("front", new Vector3(.4f, 1.3f, 4.5f)), ("left", new Vector3(-3.8f, 1.15f, .6f)) });
                ball.SetActive(false); Object.Destroy(h.gameObject);
            }
            if (Want("dive"))
            {
                foreach (bool caught in new[] { true, false })
                {
                    var h = Make(false); h.Mode = BaseballHero.Move.Fielder; h.Glove.SetActive(true); h.Ready = .2f;
                    // he runs at 6.5 m/s; the ball is caught (or not) 3.2 m ahead of where he takes off, 0.25 m off the grass
                    var from = spot + Vector3.back * 3; float T = 1.0f, t0 = T - .32f;
                    var takeoff = from + Vector3.forward * 6.5f * t0; var at = takeoff + Vector3.forward * 3.2f + Vector3.right * .2f;
                    var land = new Vector3(at.x, 0, at.z) - Vector3.forward * BaseballPlay.DiveGloveReach; var rest = land + Vector3.forward * BaseballPlay.DiveSlide;
                    h.Place(from, 0);
                    yield return Act(caught ? "dive" : "divemiss", h, 2.6f, t =>
                    {
                        h.Dive = 0; h.DiveRise = 0; h.GloveAt = null;
                        ball.SetActive(true); ball.transform.position = !caught || t < T ? new Vector3(at.x - (T - t) * 3, at.y + .25f, at.z + (T - t) * 8) : h.Glove.transform.position;
                        h.LookAt = ball.transform.position;
                        if (t < t0) { h.Drive(from + Vector3.forward * 6.5f * t, 0, 6.5f); return; }
                        float down = caught ? .35f : .25f, rise = (t - T - down) / (BaseballPlay.DiveRecover - .25f);
                        var root = t < T ? Vector3.Lerp(takeoff, land, (t - t0) / .32f) : Vector3.Lerp(land, rest, 1 - Mathf.Pow(1 - Mathf.Clamp01((t - T) / .25f), 2));
                        h.Drive(root, 0, t < T ? (land - takeoff).magnitude / .32f : 0);
                        if (rise >= 1) return;
                        h.Dive = Mathf.Clamp01((t - t0) / .32f); h.DiveRise = Mathf.Clamp01(rise);
                        if (t < T + .05f) h.GloveAt = ball.transform.position;
                    }, new[] { ("right", new Vector3(4.6f, 1.0f, 0)), ("front", new Vector3(1.2f, 1.2f, 5f)) });
                    ball.SetActive(false); Object.Destroy(h.gameObject);
                }
            }
            if (Want("leap"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Fielder; h.Glove.SetActive(true);
                yield return Act("leap", h, 1.6f, t =>
                {
                    float k = (t - .2f) / 1f; h.LeapT = k > 0 && k < 1 ? k : 0; h.GloveAt = null;
                    float air = (k - .2f) / .66f; h.Lift = air > 0 && air < 1 ? Mathf.Sin(air * Mathf.PI) * 1.05f : 0;
                    h.Drive(spot, 0, 0);
                    var top = spot + new Vector3(-.1f, 3.2f, .5f);
                    if (k > .2f && k < .8f) h.GloveAt = top;
                    ball.SetActive(true); ball.transform.position = top + new Vector3(0, (.6f - k) * 4, (.6f - k) * 6); h.LookAt = ball.transform.position;
                }, views2);
                ball.SetActive(false); Object.Destroy(h.gameObject);
            }
            if (Want("umpire"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Umpire; h.Glove.SetActive(false);
                yield return Act("umpire", h, 4.6f, t =>
                {
                    h.Ready = Mathf.Clamp01(t / .4f);
                    string sig = t < .8f ? "" : t < 2.1f ? "strike" : t < 3.3f ? "out" : "safe";
                    if (sig != h.Signal) { h.Signal = sig; h.SignalT = 0; }
                    h.SignalT += 1f / 30;
                }, new[] { views3[0] });
                Object.Destroy(h.gameObject);
            }
            if (Want("run"))
            {
                var h = Make(false); h.Mode = BaseballHero.Move.Free;
                yield return Act("run", h, 1.4f, t => h.Drive(spot + Vector3.forward * (t < .3f ? 3.5f * t * t / .6f : 3.5f * .15f + 7 * (t - .3f)), 0, Mathf.Min(7, t / .3f * 7)), new[] { ("right", new Vector3(5f, 1.1f, 0)) });
                Object.Destroy(h.gameObject);
            }
            game.SetPaused(false);
        }

        /// A batted ball off the forced pitch that gives the fielders a clutch chance (a dive, or a leap at the wall), found by search.
        static BaseballHit? ClutchHit(BaseballGame game, BaseballPitch.Thrown pitch, bool leap, bool throwChance = false)
        {
            if (throwChance)
            {
                // a close play on a runner taking an extra base: the outfielder's throw chance
                var c = BaseballPitch.Arrive(pitch).Contact.P;
                for (float spray = -30; spray <= 30; spray += 3)
                    for (float launch = 6; launch <= 26; launch += 2)
                        for (float mph = 80; mph <= 106; mph += 2)
                        {
                            var hit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = mph, launch = launch, spray = spray, backspin = BaseballContact.Backspin(launch), quality = .8f };
                            var p = BaseballPlay.Resolve(hit, c, game.Rules.Bases, game.Rules.Outs);
                            if (p.Clutch.HasValue && p.Clutch.Value.Throw) return hit;
                        }
                return null;
            }
            var at = BaseballPitch.Arrive(pitch).Contact.P;
            for (float spray = -24; spray <= 24; spray += 3)
                for (float launch = leap ? 20 : 9; launch <= (leap ? 32 : 20); launch += 1)
                    for (float mph = leap ? 98 : 74; mph <= (leap ? 116 : 96); mph += 2)
                    {
                        var hit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = mph, launch = launch, spray = spray, backspin = BaseballContact.Backspin(launch), quality = .8f };
                        var p = BaseballPlay.Resolve(hit, at, game.Rules.Bases, game.Rules.Outs);
                        if (p.Clutch.HasValue && p.Clutch.Value.Leap == leap && !p.Clutch.Value.Throw && (leap || p.Clutch.Value.Fielder >= 6)) return hit;
                    }
            return null;
        }

        /// BB_FILM_BOX=1 (12-10, Wii Sports feel): the batting camera in the batter's box (stance, the pitch coming, a late swing a
        /// person still hits, an on-time swing at contact), then a pitch picked on the phone's card (slider) thrown straight overhand.
        static IEnumerator BoxFilm(BaseballGame game)
        {
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            int bat = game.Rules.Batting, field = game.Rules.Fielding;
            game.Control[bat] = BaseballGame.Side.Human; game.MotionInput = false;
            yield return Wait(BaseballGame.WalkUpTime + .4f); Still("box_stance");
            float[] lates = { BaseballContact.WindowFor(85) * 1.35f, 0f };
            string[] names = { "late", "ontime" };
            for (int k = 0; k < 2; k++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
                game.ForcePitch = new BaseballPitch.Thrown { type = 0, tx = .05f, ty = .8f, grade = 0, mph = 85 };
                yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 12);
                yield return Wait(.22f); Still($"box_{names[k]}_pitch_coming");
                float late = lates[k];
                yield return Until(() => game.ContactTime > 0 && Time.timeAsDouble >= game.ContactTime + late - .06 - 1 / 60.0, 3);
                game.PlayerSwingTap();
                yield return null; Still($"box_{names[k]}_contact");
                Log($"{names[k]} swing ({late * 1000:0} ms; computer window ±{BaseballContact.WindowFor(85) * 1000:0} ms, a person's ±{BaseballContact.WindowFor(85) * BaseballContact.HumanAssist * 1000:0}): {game.LastHit.Kind} {game.LastHit.exitMph:0} mph {game.LastHit.launch:0} deg");
                yield return Wait(.5f); Still($"box_{names[k]}_after");
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch || game.Flow == BaseballGame.Phase.Switch, 20);
            }
            game.Control[bat] = BaseballGame.Side.Cpu;
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 30);
            field = game.Rules.Fielding;
            game.Control[field] = BaseballGame.Side.Human; game.MotionInput = true;
            game.SelectPitch((int)PitchType.Slider); game.SetAim(.4f, -.3f);
            yield return Wait(1.6f); Still("box_pitch_picked_slider");
            var over = new Vector3(1, 0, 0); double t1 = Time.timeAsDouble;
            for (int i = 0; i < 18 && !game.MeterThrown; i++)
            {
                double t = t1 + i / 60.0;
                float rate = 14f * Mathf.Sin(Mathf.Clamp01((float)(t - t1) / .3f) * Mathf.PI) + .5f;   // a relaxed throw (14 rad/s)
                var w = over * rate; game.NativeMotion(t, 0, 0, 0, 1, w.x, w.y, w.z);
                if (i % 2 == 1) yield return null;
            }
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 4);
            yield return Wait(.3f); Still("box_pitch_picked_flight");
            Log($"picked pitch: {game.LastPitch.Type} {game.LastPitch.mph:0} mph grade {game.LastPitch.Grade} miss ({game.LastPitch.mx:0.000}, {game.LastPitch.my:0.000})");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 15);
            game.Control[field] = BaseballGame.Side.Cpu;
        }

        /// BB_FILM_STEAL=1 (12-11): the hot and cold zones on the pitcher's target, a walk, a steal (RUNNER GOING!, the throw), then
        /// a steal the pitcher throws over on. This phone plays both sides by touch.
        static IEnumerator StealFilm(BaseballGame game)
        {
            BaseballZones.RevealAt = 1;
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            int bat = game.Rules.Batting, field = game.Rules.Fielding;
            game.MotionInput = false;
            game.Control[field] = BaseballGame.Side.Human;
            yield return Wait(BaseballGame.WalkUpTime + .4f);
            game.SetAim(.9f, .9f);
            yield return Wait(.3f); Still("zones_pitcher_target");
            Log($"zones {string.Join("", System.Array.ConvertAll(game.BatterZones, z => z > 0 ? "h" : z < 0 ? "c" : "."))} known={game.ZonesKnown}");
            // walk him: way outside until he is on
            for (int i = 0; i < 10 && !game.Rules.On(1); i++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
                game.SetAim(1, 1); game.PlayerThrow(true);
                yield return Until(() => game.Flow == BaseballGame.Phase.Result || game.Flow == BaseballGame.Phase.Play, 12);
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch || game.Flow == BaseballGame.Phase.Switch, 20);
            }
            Log($"runner on first: {game.Rules.On(1)} (bases {game.Rules.Bases}, {game.Rules.Outs} out)");
            game.Control[bat] = BaseballGame.Side.Human;
            for (int k = 0; k < 2; k++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
                yield return Wait(.6f);
                if (game.StealableFrom == 0) { Log("no runner to send"); break; }
                game.PlayerSteal();
                yield return Wait(.35f); Still($"steal{k}_runner_going");
                Log($"steal from {game.StealFrom}");
                if (k == 1)
                {
                    game.PlayerPickoff();
                    yield return Wait(.3f); Still("pickoff_result");
                    Log($"pickoff: {game.Sticker} {game.PlayText} (bases {game.Rules.Bases}, {game.Rules.Outs} out)");
                    break;
                }
                game.SetAim(.9f, .9f); game.PlayerThrow(true);
                yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 8);
                yield return Wait(.25f); Still($"steal{k}_on_the_pitch");
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 12);
                yield return Wait(.3f); Still($"steal{k}_result");
                Log($"steal result: {game.Sticker} / {game.PlayText} (bases {game.Rules.Bases}, {game.Rules.Outs} out)");
            }
            yield return Wait(1.5f);
        }

        /// BB_FILM_BAT=1 (12-10): the bat on the phone. Made-up phone samples: held up like a bat and wiggled (the bat follows), a
        /// half swing during a pitch (a check swing), then held flat (squared to bunt) and the bunt put down.
        static IEnumerator BatFilm(BaseballGame game)
        {
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            int bat = game.Rules.Batting;
            game.Control[bat] = BaseballGame.Side.Human; game.MotionInput = true;
            yield return Wait(BaseballGame.WalkUpTime + .3f);
            // a phone's sample: held up like a bat (rotated 90° about x: its long axis up), tipped by `tip` (radians about z / x)
            void Feed(double t, float upright, float tipX, float tipZ, Vector3 rate)
            {
                var q = Quaternion.Euler(tipX * Mathf.Rad2Deg, 0, tipZ * Mathf.Rad2Deg) * Quaternion.AngleAxis(upright * 90, Vector3.right);
                game.NativeMotion(t, q.x, q.y, q.z, q.w, rate.x, rate.y, rate.z);
            }
            double t0 = Time.timeAsDouble;
            for (int i = 0; i < 90; i++) { Feed(Time.timeAsDouble, 1, 0, 0, Vector3.zero); yield return null; }
            Still("bat_upright");
            for (int i = 0; i < 40; i++) { Feed(Time.timeAsDouble, 1, 0, -.35f * Mathf.Clamp01(i / 12f), Vector3.zero); yield return null; }
            Still("bat_wiggle_toward_plate"); Log($"wiggle {game.BatWiggle}");
            for (int i = 0; i < 40; i++) { Feed(Time.timeAsDouble, 1, .3f * Mathf.Clamp01(i / 12f), .3f * Mathf.Clamp01(i / 12f), Vector3.zero); yield return null; }
            Still("bat_wiggle_back"); Log($"wiggle {game.BatWiggle}");
            // a check swing during a pitch: a short, soft turn
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            game.ForcePitch = new BaseballPitch.Thrown { type = 0, tx = .3f, ty = .6f, grade = 0, mph = 85 };
            while (game.Flow != BaseballGame.Phase.Pitch && Time.timeAsDouble - t0 < 40) { Feed(Time.timeAsDouble, 1, 0, 0, Vector3.zero); yield return null; }
            yield return Wait(.15f);
            double c0 = Time.timeAsDouble;
            for (int i = 0; i < 14; i++)
            {
                double t = Time.timeAsDouble; float r = 8f * Mathf.Sin(Mathf.Clamp01((float)(t - c0) / .16f) * Mathf.PI) + .3f;
                Feed(t, 1, 0, 0, new Vector3(0, 0, r)); if (i == 6) Still("check_swing_half"); yield return null;
            }
            for (int i = 0; i < 6; i++) { Feed(Time.timeAsDouble, 1, 0, 0, Vector3.zero); yield return null; }
            yield return Until(() => game.Flow == BaseballGame.Phase.Result, 6);
            Log($"check swing: {game.Sticker} (swung? {game.LastHit.Kind})");
            // squared to bunt: the phone held flat
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            game.ForcePitch = new BaseballPitch.Thrown { type = 0, tx = .05f, ty = .75f, grade = 0, mph = 85 };
            for (int i = 0; i < 40; i++) { Feed(Time.timeAsDouble, 0, 0, 0, Vector3.zero); yield return null; }
            Still("bunt_squared"); Log($"bunting {game.Bunting}");
            while (game.Flow != BaseballGame.Phase.Play && game.Flow != BaseballGame.Phase.Result && Time.timeAsDouble - t0 < 60) { Feed(Time.timeAsDouble, 0, 0, 0, Vector3.zero); if (game.Flow == BaseballGame.Phase.Pitch && game.ContactTime > 0 && Time.timeAsDouble > game.ContactTime - .12 && Time.timeAsDouble < game.ContactTime - .08) Still("bunt_ball_coming"); yield return null; }
            Log($"bunt: {game.LastHit.Kind} {game.LastHit.exitMph:0} mph {game.LastHit.launch:0} deg spray {game.LastHit.spray:0} -> {game.LastPlay?.Description}");
            yield return Wait(.25f); Still("bunt_after");
            yield return Wait(1.2f); Still("bunt_play");
        }

        /// BB_FILM_MOTION=1: motion pitching (the pitch list teaching the throws, the pitcher set at the top, a curveball read from a
        /// throw that turns the wrist over: the phone's samples are made up here) and an outfielder's throw chance.
        static IEnumerator MotionFilm(BaseballGame game)
        {
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            yield return Wait(BaseballGame.WalkUpTime + .3f);
            int field = game.Rules.Fielding;
            game.Control[field] = BaseballGame.Side.Human; game.MotionInput = true; game.SetAim(.3f, -.2f);
            yield return Wait(1.0f); Still("motion_prepitch");
            game.PlayerThrow(true); yield return Wait(.12f); game.PlayerThrow(false);   // (12-09: a tap, not a hold, still pitches)
            yield return Wait(BaseballPitch.Windup + .5f); Still("motion_set_throw");
            Log($"set at the top: {game.SetAtTop} flow {game.Flow}");
            // the throw: the phone (held upright) turning through the arm's arc and rolling over with it, a curveball
            var axis = new Vector3(1, .8f, 0).normalized;
            double t0 = Time.timeAsDouble;
            for (int i = 0; i < 18 && !game.MeterThrown; i++)
            {
                double t = t0 + i / 60.0;
                float rate = 20f * Mathf.Sin(Mathf.Clamp01((float)(t - t0) / .3f) * Mathf.PI) + .5f;
                var w = axis * rate;
                game.NativeMotion(t, 0, 0, 0, 1, w.x, w.y, w.z);
                if (i % 2 == 1) yield return null;
            }
            yield return Wait(.12f); Still("motion_curve_thrown");
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 3);
            yield return Wait(.35f); Still("motion_curve_flight");
            Log($"motion pitch: {game.LastPitch.Type} {game.LastPitch.mph:0} mph grade {game.LastPitch.Grade}");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 15);
            // (12-09) no button at all: the throw in the set is the pitch
            yield return Wait(1.6f);
            int before = game.PitchNumber;
            var over = new Vector3(1, 0, 0); double t1 = Time.timeAsDouble;
            for (int i = 0; i < 18 && !game.MeterThrown; i++)
            {
                double t = t1 + i / 60.0;
                float rate = 20f * Mathf.Sin(Mathf.Clamp01((float)(t - t1) / .3f) * Mathf.PI) + .5f;
                var w = over * rate; game.NativeMotion(t, 0, 0, 0, 1, w.x, w.y, w.z);
                if (i % 2 == 1) yield return null;
            }
            Log($"buttonless throw: flow {game.Flow} thrown {game.MeterThrown}");
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch && game.PitchNumber > before || game.Flow == BaseballGame.Phase.Pitch, 4);
            Log($"buttonless pitch: flow {game.Flow} {game.LastPitch.Type} {game.LastPitch.mph:0} mph grade {game.LastPitch.Grade}");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 15);
            game.Control[field] = BaseballGame.Side.Cpu;

            // ---- the throw chance (the computer fields it here: it makes it, ForceClutch)
            var middle = new BaseballPitch.Thrown { type = 0, tx = .02f, ty = .85f, grade = 0, mph = 94 };
            for (int tries = 0; tries < 3; tries++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 15);
                var hit = ClutchHit(game, middle, false, throwChance: true);
                Log("throw chance hit: " + (hit.HasValue ? $"{hit.Value.exitMph:0} mph {hit.Value.launch:0} deg spray {hit.Value.spray:0}" : "none"));
                if (!hit.HasValue) continue;
                game.ForcePitch = middle; game.ForceSwing = new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 };
                game.ForceHit = hit; game.ForceClutch = true;
                yield return Until(() => game.CurrentShot == BaseballGame.Shot.Clutch || game.Flow == BaseballGame.Phase.Result, 20);
                yield return Wait(.12f); Still("throw_chance_slowmo");
                { var cm = Camera.main; var c = game.LastPlay.Clutch; Log($"camera {cm.transform.position} fwd {cm.transform.forward} fov {cm.fieldOfView} | chance at {(c.HasValue ? c.Value.At.ToString() : "-")} T {(c.HasValue ? c.Value.T : -1):0.00} fielder {(c.HasValue ? c.Value.Fielder : -1)} shot {game.CurrentShot}"); }
                yield return Until(() => game.Clutch == BaseballGame.ClutchState.Caught || game.Flow != BaseballGame.Phase.Play, 10);
                yield return Wait(.5f); Still("throw_chance_throw");
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 12); Still("throw_chance_result");
                Log("throw chance: " + game.LastPlay?.Description + " | " + game.Sticker);
                break;
            }
        }

        /// BB_FILM_CHASE=1 (12-09): the fielding chase. A routine fly the player steers under (caught), then one in the gap he
        /// lets drop (no touch, the jog) and one he runs at full tilt (caught, or a dive).
        static IEnumerator ChaseFilm(BaseballGame game)
        {
            var middle = new BaseballPitch.Thrown { type = 0, tx = .02f, ty = .85f, grade = 0, mph = 94 };
            game.ForceChase = true;
            string[] names = { "routine", "gap_jog", "gap_run" };
            for (int n = 0; n < 3; n++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 25);
                yield return Wait(BaseballGame.WalkUpTime + .3f);
                var hit = ChaseHit(game, middle, n == 0);
                if (!hit.HasValue) { Log("chase: no hit found for " + names[n]); continue; }
                Log($"chase {names[n]}: {hit.Value.exitMph:0} mph {hit.Value.launch:0} deg spray {hit.Value.spray:0}");
                game.ForcePitch = middle; game.ForceSwing = new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 };
                game.ForceHit = hit;
                yield return Until(() => game.Flow == BaseballGame.Phase.Play, 12);
                bool steer = n != 1; int shots = 0; float started = Time.time;
                while (game.Flow == BaseballGame.Phase.Play && game.Chase == BaseballGame.ChaseState.Running && Time.time - started < 12)
                {
                    var p = game.LastPlay;
                    var fwd = new Vector3(p.LandAt.x, 0, p.LandAt.z).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                    var d = new Vector3(p.LandAt.x, 0, p.LandAt.z) - game.ChasePosition;
                    var pad = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, fwd));
                    if (steer) game.SetChaseInput(pad.normalized.x, pad.normalized.y); else game.SetChaseInput(0, 0);
                    if (n == 2 && d.magnitude < 4.5f) game.PlayerDive();
                    if (game.CurrentShot == BaseballGame.Shot.Field && Time.time - started > .5f + shots * .9f && shots < 3) { Still($"chase_{names[n]}_{shots}"); shots++; }
                    yield return null;
                }
                Log($"chase {names[n]}: {game.Chase} | time scale {Time.timeScale:0.00} | {game.LastPlay?.Description} | {game.Sticker}");
                yield return Wait(.4f); Still($"chase_{names[n]}_end");
                yield return Until(() => game.Flow != BaseballGame.Phase.Play, 15);
                Log($"chase {names[n]} result: {game.LastPlay?.Description} | outs {game.Rules.Outs}");
            }
        }

        /// BB_FILM_TWOVIEW=1 (12-11): two people on one TV. The batter's view fills the TV and the pitcher's sits in the inset with
        /// the pitcher's target, first for this phone's own pitcher, then for the other phone's (its "aim" packets).
        static IEnumerator TwoViewFilm(BaseballGame game)
        {
            BaseballGame.ForceSharedTv = true;
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 25);
            yield return Wait(BaseballGame.WalkUpTime + .3f);
            int field = game.Rules.Fielding, bat = game.Rules.Batting;
            game.Control[field] = BaseballGame.Side.Human; game.Control[bat] = BaseballGame.Side.Human; game.MotionInput = false;
            game.SetAim(.6f, .5f);
            yield return Wait(.8f); Still("two_prepitch_own_aim");
            Log($"two views: one tv {game.TwoPeopleOneTv} inset {game.PitcherInsetShown} shot {game.CurrentShot} target on batter view {game.ShowsTarget}");
            game.PlayerThrow(true); yield return Wait(.12f); game.PlayerThrow(false);
            yield return Wait(.5f); Still("two_windup");
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 4);
            yield return Wait(.2f); Still("two_pitch_coming");
            Log($"pitch: inset {game.PitcherInsetShown} shot {game.CurrentShot}");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 20);
            // the other phone pitches: its aim arrives as packets
            game.Control[field] = BaseballGame.Side.Remote;
            yield return Wait(BaseballGame.WalkUpTime + .3f);
            game.ReceiveNetwork(JsonUtility.ToJson(new BaseballGame.NetMsg { kind = "aim", number = game.PitchNumber, x = -.18f, z = .55f, caught = true, from = 2 }));
            yield return Wait(.5f); Still("two_prepitch_their_aim");
            Log($"their aim: inset {game.PitcherInsetShown} shot {game.CurrentShot}");
            game.Control[field] = BaseballGame.Side.Cpu; game.Control[bat] = BaseballGame.Side.Cpu;
            BaseballGame.ForceSharedTv = false;
            yield return Wait(.5f); Still("two_back_to_one_view");
            Log($"after: one tv {game.TwoPeopleOneTv} inset {game.PitcherInsetShown}");
        }

        /// BB_FILM_FIELD=1 (12-11): the player's fielding. A grounder to short with a runner on first: the stick runs the shortstop
        /// to the ring, he picks it up, the play holds for the throw pick, then each base in turn (four takes of the same ball).
        static IEnumerator FieldFilm(BaseballGame game)
        {
            var middle = new BaseballPitch.Thrown { type = 0, tx = .02f, ty = .85f, grade = 0, mph = 94 };
            game.ForceChase = true;
            int[] picks = { 1, 2, 3, 0 };
            for (int n = 0; n < picks.Length; n++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 25);
                yield return Wait(.6f);
                game.ForcePitch = middle; game.ForceSwing = new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 };
                game.ForceHit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = 80, launch = -6, spray = -16, backspin = BaseballContact.Backspin(-6), quality = .7f };
                yield return Until(() => game.Flow == BaseballGame.Phase.Play, 12);
                float started = Time.time; bool shot = false;
                while (game.Flow == BaseballGame.Phase.Play && game.Chase == BaseballGame.ChaseState.Running && Time.time - started < 10)
                {
                    var d = game.ChaseTargetPoint - game.ChasePosition;
                    var fwd = game.ChaseTargetPoint.sqrMagnitude > 1 ? new Vector3(game.ChaseTargetPoint.x, 0, game.ChaseTargetPoint.z).normalized : Vector3.forward;
                    var right = Vector3.Cross(Vector3.up, fwd);
                    var pad = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, fwd));
                    if (pad.magnitude > .3f) game.SetChaseInput(pad.normalized.x, pad.normalized.y); else game.SetChaseInput(0, 0);
                    if (!shot && Time.time - started > .5f) { Still($"field{n}_running"); shot = true; }
                    yield return null;
                }
                Log($"field {n}: {game.Chase} pick={game.ThrowPick} (bases {game.Rules.Bases}, {game.Rules.Outs} out)");
                game.SetChaseInput(0, 0);
                if (game.ThrowPick)
                {
                    yield return Wait(.4f); Still($"field{n}_throw_pick");
                    game.PlayerThrowTo(picks[n]);
                    yield return Wait(.8f); Still($"field{n}_throw_{picks[n]}");
                }
                yield return Until(() => game.Flow != BaseballGame.Phase.Play, 15);
                Log($"field {n} throw to {picks[n]}: {game.PlayText} | {game.Sticker} | bases {game.Rules.Bases}, {game.Rules.Outs} out");
                if (game.Rules.Outs >= 2 || game.Flow == BaseballGame.Phase.Switch) break;
            }
        }

        /// A fly ball the player can chase: one the computer catches (routine) or one that drops for a hit.
        static BaseballHit? ChaseHit(BaseballGame game, BaseballPitch.Thrown pitch, bool routine)
        {
            var at = BaseballPitch.Arrive(pitch).Contact.P;
            for (float spray = -20; spray <= 20; spray += 4)
                for (float launch = 16; launch <= 40; launch += 2)
                    for (float mph = 78; mph <= 100; mph += 2)
                    {
                        var hit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = mph, launch = launch, spray = spray, backspin = BaseballContact.Backspin(launch), quality = .8f };
                        var p = BaseballPlay.Resolve(hit, at, game.Rules.Bases, game.Rules.Outs);
                        if (!BaseballPlay.ChaseBall(p) || p.Caught != routine) continue;
                        BaseballPlay.ChaseFielder(p.LandAt, out float need);
                        if (need > p.LandT / BaseballPlay.ChaseHustle + 1.0f) continue;
                        if (!routine && (need < p.LandT + .15f || p.Clutch.HasValue)) continue;   // a real chase: a step or two past where the computer gets
                        if (routine && Mathf.Abs(spray) < 8) continue;
                        return hit;
                    }
            return null;
        }

        // ---------------------------------------------------------------- the demo video
        static void VideoFrame()
        {
            Directory.CreateDirectory(Path.Combine(output, "frames"));
            if (caption)
            {
                float a = Mathf.Clamp01((Time.time - captionAt) / .3f);
                caption.transform.parent.localScale = new Vector3(1, Mathf.Lerp(.6f, 1, a), 1);
                caption.transform.parent.gameObject.SetActive(caption.text.Length > 0);
            }
            GameCapture.Save(Path.Combine(output, "frames", $"f_{videoFrame++:00000}.jpg"), 1280, 720);
            int n = AudioRenderer.GetSampleCountForCaptureFrame();
            int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            if (n > 0)
            {
                using (var buf = new Unity.Collections.NativeArray<float>(n * ch, Unity.Collections.Allocator.Temp))
                {
                    AudioRenderer.Render(buf);
                    for (int i = 0; i < buf.Length; i++) audio.Add(buf[i]);
                }
            }
        }

        static void WriteWav(string path)
        {
            int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2, rate = AudioSettings.outputSampleRate;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = audio.Count * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var f in audio) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(f * 32767), -32768, 32767));
            }
            Log($"sound {audio.Count / Mathf.Max(1, ch) / (float)rate:0.0} s at {rate} Hz, {ch} ch");
        }

        /// The caption across the top of the picture: what this part of the demo shows.
        static void Caption(string text)
        {
            if (!caption)
            {
                var go = new GameObject("DemoCaption"); var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
                var scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
                var plate = new GameObject("Plate", typeof(RectTransform), typeof(Image)); plate.transform.SetParent(go.transform, false);
                var pr = (RectTransform)plate.transform; pr.anchorMin = pr.anchorMax = new Vector2(.5f, 1); pr.pivot = new Vector2(.5f, 1); pr.anchoredPosition = new Vector2(330, -34); pr.sizeDelta = new Vector2(1160, 84);
                plate.GetComponent<Image>().color = new Color(.95f, .45f, .10f, .96f);
                var t = new GameObject("Text", typeof(RectTransform), typeof(Text)); t.transform.SetParent(plate.transform, false);
                var tr = (RectTransform)t.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(24, 0); tr.offsetMax = new Vector2(-24, 0);
                caption = t.GetComponent<Text>();
                caption.font = MotionClub.Brand.BrandFonts.ExtraBoldItalic(GolfArcade.UI.UiKit.Display); caption.fontSize = 36; caption.alignment = TextAnchor.MiddleCenter; caption.color = Color.white;
                caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            caption.text = text; captionAt = Time.time;
            Log("caption: " + text);
        }

        /// The demo: the new arcade layer and cinematics, with this phone's player batting, fielding and pitching for some of it.
        static IEnumerator Demo(BaseballGame game)
        {
            output = Environment.GetEnvironmentVariable("BB_FILM_OUT");
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath("../proof/baseball/demo");
            Directory.CreateDirectory(output);
            log = new System.Text.StringBuilder();
            Time.captureFramerate = 30;
            EditorUtility.audioMasterMute = false;
            AudioRenderer.Start(); audio.Clear(); videoFrame = 0; video = true;
            sounds.Clear(); soundFiles.Clear(); BaseballAudio.Heard -= Heard; BaseballAudio.Heard += Heard;
            game.Clock = () => Time.timeAsDouble;
            game.Control[0] = BaseballGame.Side.Cpu; game.Control[1] = BaseballGame.Side.Cpu;
            game.CpuSkill = .6f; game.MotionInput = false;
            game.Innings = 1;
            game.NewGame();
            game.SnapCamera();
            var middle = new BaseballPitch.Thrown { type = 0, tx = .02f, ty = .85f, grade = 0, mph = 94 };

            Caption("BASEBALL: THE ARCADE UPDATE");
            yield return Wait(2.8f);
            Caption("The opening: both teams on the lines, then PLAY BALL");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch);
            Caption("Walk-up: every new batter gets a close-up, a practice swing and today's line");
            yield return Wait(1.7f);

            // ---- you bat: SUPER armed, the swing on time -> the super swing and the home-run show
            int bat = game.Rules.Batting;
            game.Control[bat] = BaseballGame.Side.Human; game.Stars[bat] = 3; game.PlayerSuper(true);
            Caption("SUPER SWING: spend a star (SUPER on the phone), then swing");
            game.ForcePitch = middle;
            game.ForceHit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = 116, launch = 27, spray = -8, backspin = BaseballContact.Backspin(27), quality = .95f, power = 2 };
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 12);
            yield return Until(() => game.ContactTime > 0 && Time.timeAsDouble >= game.ContactTime - .06 - 1 / 60.0, 3);
            game.PlayerSwingTap();
            yield return Until(() => game.Flow == BaseballGame.Phase.Play, 3);
            Caption("Contact: hit-stop, sparks, flash, slow motion from a low camera");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Wall || game.Flow != BaseballGame.Phase.Play, 12);
            Caption("Home run: fireworks over the seats");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Trot || game.CurrentShot == BaseballGame.Shot.Plate || game.Flow != BaseballGame.Phase.Play, 12);
            Caption("The trot home, and the team waiting at the plate");
            yield return Until(() => game.Flow == BaseballGame.Phase.Result, 25);
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 10);
            game.Control[bat] = BaseballGame.Side.Cpu;

            // ---- the charged swing (you, holding CHARGE)
            game.Control[bat] = BaseballGame.Side.Human;
            Caption("CHARGED SWING: hold CHARGE while you swing for more power (smaller window)");
            game.PlayerCharge(true);
            game.ForcePitch = new BaseballPitch.Thrown { type = 3, tx = -.05f, ty = .7f, grade = 0, mph = 84 };
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 12);
            yield return Until(() => game.ContactTime > 0 && Time.timeAsDouble >= game.ContactTime - .06 - 1 / 60.0, 3);
            game.PlayerSwingTap(); game.PlayerCharge(false);
            yield return Until(() => game.Flow == BaseballGame.Phase.Result, 25);
            Log("charged: " + game.LastPlay?.Description + " " + game.Sticker);
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 10);
            game.Control[bat] = BaseballGame.Side.Cpu;

            // ---- a super pitch
            game.Stars[game.Rules.Fielding] = 3;
            Caption("SUPER PITCHES: the ZIGZAG weaves on its way in");
            game.ForcePitch = new BaseballPitch.Thrown { type = 2, tx = .1f, ty = .7f, grade = 0, mph = 86, super = true };
            game.ForceSwing = new BaseballSwing { swung = true, timing = .09f, speed = .9f };
            yield return Until(() => game.Flow == BaseballGame.Phase.Result, 15);

            // ---- strikeout looking
            Caption("Strikeouts: the umpire's punch-out");
            for (int k = 0; k < 4; k++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 12);
                game.ForcePitch = new BaseballPitch.Thrown { type = 0, tx = -.1f, ty = .75f, grade = 0, mph = 93 };
                game.ForceSwing = BaseballSwing.Take;
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 12);
                if (game.Rules.LastCall == "CALLED THIRD STRIKE") break;
            }
            yield return Wait(1.4f);

            // ---- you field: the clutch dive and the leap at the wall (DIVE / LEAP as the ring closes)
            foreach (bool leap in new[] { false, true })
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 12);
                var hit = ClutchHit(game, middle, leap);
                if (!hit.HasValue) { Log("no clutch ball found"); continue; }
                int field = game.Rules.Fielding;
                game.ForcePitch = middle; game.ForceSwing = new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 }; game.ForceHit = hit;
                yield return Until(() => game.Flow == BaseballGame.Phase.Play, 12);
                game.Control[field] = BaseballGame.Side.Human;
                Caption(leap ? "CLUTCH: a home run just over the wall... LEAP as the ring closes" : "CLUTCH CATCH: slow motion, a ring closes on the fielder: tap DIVE");
                yield return Until(() => game.ClutchPrompt.Length > 0 || game.Flow != BaseballGame.Phase.Play, 12);
                yield return Until(() => game.ClutchRing <= .02f || game.Flow != BaseballGame.Phase.Play, 6);
                game.PlayerDive();
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 15);
                Log("clutch: " + game.LastPlay?.Description);
                yield return Wait(.6f);
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch || game.Flow == BaseballGame.Phase.Switch || game.Flow == BaseballGame.Phase.GameOver, 12);
                game.Control[field] = BaseballGame.Side.Cpu;
            }

            // ---- you pitch: The Show's meter with a super ROCKET
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 15);
            int pitch = game.Rules.Fielding;
            game.Control[pitch] = BaseballGame.Side.Human; game.Stars[pitch] = 2;
            Caption("Pitching: pick a pitch, set the target, SUPER, then THROW on the meter");
            game.SelectPitch(0); game.SetAim(-.35f, -.45f); game.PlayerSuper(true);
            yield return Wait(2.2f);
            game.PlayerThrow(true);
            yield return Wait(BaseballPitch.MeterTop); game.PlayerThrow(true);
            yield return Wait(BaseballPitch.Windup - BaseballPitch.MeterTop); game.PlayerThrow(true);
            Caption("The ROCKET: 8 mph more, on fire");
            yield return Until(() => game.Flow == BaseballGame.Phase.Result || game.Flow == BaseballGame.Phase.Play, 10);
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch || game.Flow == BaseballGame.Phase.Switch || game.Flow == BaseballGame.Phase.GameOver, 25);
            game.Control[pitch] = BaseballGame.Side.Cpu;

            // ---- the rest of the game, then the end
            Caption("The computer plays the rest of the inning");
            float end = Time.time + 150;
            while (Time.time < end && game.Flow != BaseballGame.Phase.GameOver)
            {
                if (game.Flow == BaseballGame.Phase.Switch) Caption("Change of sides: the crane shot, the new side jogs out");
                else if (game.Flow == BaseballGame.Phase.PrePitch && caption && caption.text.StartsWith("Change")) Caption("");
                yield return null;
            }
            Caption("The end: the winners mob the mound, Player of the Game");
            yield return Wait(7f);
            Log("final " + game.Rules.Fingerprint);
        }

        static IEnumerator Record(BaseballGame game)
        {
            output = Environment.GetEnvironmentVariable("BB_FILM_OUT");
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath("../proof/baseball/film");
            Directory.CreateDirectory(output);
            log = new System.Text.StringBuilder();
            Time.captureFramerate = 30;
            game.Clock = () => Time.timeAsDouble;
            game.Control[0] = BaseballGame.Side.Cpu; game.Control[1] = BaseballGame.Side.Cpu;
            game.CpuSkill = .6f;
            game.Innings = int.Parse(Environment.GetEnvironmentVariable("BB_FILM_INNINGS") ?? "3");
            game.NewGame();
            game.SnapCamera();
            if (Enum.TryParse(Environment.GetEnvironmentVariable("BB_FILM_CAM") ?? "", out BaseballGame.CamStyle camStyle)) BaseballGame.CameraStyle = camStyle;
            if (Environment.GetEnvironmentVariable("BB_FILM_BATTER") == "1") { yield return BatterSheet(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_POSES") == "1") { yield return PoseFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_MOTION") == "1") { yield return MotionFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_CHASE") == "1") { yield return ChaseFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_BOX") == "1") { yield return BoxFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_FIELD") == "1") { yield return FieldFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_TWOVIEW") == "1") { yield return TwoViewFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_STEAL") == "1") { yield return StealFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_BAT") == "1") { yield return BatFilm(game); yield break; }
            if (Environment.GetEnvironmentVariable("BB_FILM_ART") == "1") RenderArt(Path.Combine(output, "club-baseball.png"));
            var middle = new BaseballPitch.Thrown { type = 0, tx = .02f, ty = .85f, grade = 0, mph = 94 };

            // ---- the opening: the flyover, the teams on the lines, PLAY BALL
            yield return Wait(1.3f); Still("intro_flyover");
            yield return Until(() => game.PhaseTime > 3.9f); Still("intro_lineup");
            yield return Until(() => game.PhaseTime > 5.7f); Still("intro_play_ball");
            // ---- the walk-up
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch);
            yield return Wait(.55f); Still("walkup_practice_swing");
            yield return Wait(.6f); Still("walkup_card");

            // ---- a super swing: the low camera in slow motion, the wall and the fireworks, the welcome at the plate
            int batting = game.Rules.Batting;
            game.Stars[batting] = 3;
            game.Control[batting] = BaseballGame.Side.Human; game.MotionInput = false;
            yield return Wait(.25f);
            game.PlayerSuper(true);
            yield return Wait(.42f); Still("super_swing_cutin");
            game.ForcePitch = middle;
            game.ForceHit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = 116, launch = 27, spray = -8, backspin = BaseballContact.Backspin(27), quality = .95f, power = 2 };
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 12);
            yield return Wait(.2f); Still("super_swing_waiting");
            yield return Until(() => game.ContactTime > 0 && Time.timeAsDouble >= game.ContactTime - .06 - 1 / 60.0, 3);
            game.PlayerSwingTap();
            yield return Until(() => game.Flow == BaseballGame.Phase.Play, 3);
            game.Control[batting] = BaseballGame.Side.Cpu;
            Log($"super hit: {game.LastHit.exitMph:0} mph {game.LastHit.launch:0} deg -> {game.LastPlay?.Description}");
            Still("contact_hitstop");
            yield return Wait(.05f); Still("contact_low_camera");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Crane || game.Flow != BaseballGame.Phase.Play, 12);
            yield return Wait(.5f); Still("homerun_chase");
            yield return Wait(.6f); Still("homerun_chase_late");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Wall || game.Flow != BaseballGame.Phase.Play, 12);
            yield return Wait(.9f); Still("homerun_wall");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Trot || game.Flow != BaseballGame.Phase.Play, 12);
            yield return Wait(1.5f); Still("homerun_trot");
            yield return Until(() => game.CurrentShot == BaseballGame.Shot.Plate || game.Flow != BaseballGame.Phase.Play, 25);
            yield return Wait(.8f); Still("homerun_welcome");
            yield return Until(() => game.Flow == BaseballGame.Phase.Result, 20); Still("homerun_result");

            // ---- a super pitch: the zigzag on its way in
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 10);
            game.Stars[game.Rules.Fielding] = 3;
            game.ForcePitch = new BaseballPitch.Thrown { type = 2, tx = .1f, ty = .7f, grade = 0, mph = 86, super = true };
            game.ForceSwing = BaseballSwing.Take;
            yield return Until(() => game.Flow == BaseballGame.Phase.Pitch, 12);
            yield return Wait(.12f); Still("super_zigzag");
            yield return Wait(.12f); Still("super_zigzag_late");

            // ---- a strikeout looking: the umpire's punch-out
            for (int k = 0; k < 4; k++)
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 12);
                game.ForcePitch = new BaseballPitch.Thrown { type = 0, tx = -.1f, ty = .75f, grade = 0, mph = 93 };
                game.ForceSwing = BaseballSwing.Take;
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 12);
                if (game.Rules.LastCall == "CALLED THIRD STRIKE") break;
            }
            yield return Wait(.55f); Still("strikeout_umpire");
            yield return Wait(.75f); Still("strikeout_pitcher");

            // ---- a clutch dive, made; then a home run robbed at the wall
            foreach (bool leap in new[] { false, true })
            {
                yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 12);
                var hit = ClutchHit(game, middle, leap);
                Log($"clutch {(leap ? "leap" : "dive")}: {(hit.HasValue ? $"{hit.Value.exitMph:0} mph {hit.Value.launch:0} deg spray {hit.Value.spray:0}" : "none found")}");
                if (!hit.HasValue) continue;
                game.ForcePitch = middle; game.ForceSwing = new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 };
                game.ForceHit = hit; game.ForceClutch = true;
                yield return Until(() => game.CurrentShot == BaseballGame.Shot.Clutch || game.Flow == BaseballGame.Phase.Result, 20);
                yield return Wait(.12f); Still(leap ? "clutch_leap_slowmo" : "clutch_dive_slowmo");
                yield return Until(() => game.Clutch == BaseballGame.ClutchState.Caught || game.Flow != BaseballGame.Phase.Play, 10);
                yield return Wait(.12f); Still(leap ? "clutch_leap_caught" : "clutch_dive_caught");
                yield return Until(() => game.Flow == BaseballGame.Phase.Result, 12); Still(leap ? "clutch_leap_result" : "clutch_dive_result");
                Log("clutch: " + game.LastPlay?.Description);
            }

            // ---- the pitcher's view: this phone's player pitches (taps run The Show meter: start, the top, the yellow line)
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 10);
            game.Control[game.Rules.Fielding] = BaseballGame.Side.Human; game.MotionInput = false;
            game.Stars[game.Rules.Fielding] = 2;
            game.SelectPitch(0); game.SetAim(-.35f, -.45f);
            yield return Wait(1.9f); game.PlayerSuper(true);
            yield return Wait(.45f); Still("pitcher_super_cutin");
            yield return Wait(1.0f); Still("pitcher_view_super_ready");
            game.PlayerThrow(true);
            yield return Wait(BaseballPitch.MeterTop); game.PlayerThrow(true);
            yield return Wait(BaseballPitch.Windup - BaseballPitch.MeterTop); game.PlayerThrow(true);
            yield return Wait(.15f); Still("pitcher_view_rocket");
            Log($"pitch: {game.LastPitch.Type} {(game.LastPitch.super ? "SUPER " : "")}{game.LastPitch.mph:0} mph grade {game.LastPitch.Grade}");
            yield return Until(() => game.Flow == BaseballGame.Phase.PrePitch, 10);
            game.Control[0] = BaseballGame.Side.Cpu; game.Control[1] = BaseballGame.Side.Cpu;

            // ---- then the computer plays on; stills at the changes of sides and the plays, and the end
            bool frames = Environment.GetEnvironmentVariable("BB_FILM_FRAMES") == "1";
            float end = Time.time + float.Parse(Environment.GetEnvironmentVariable("BB_FILM_SECONDS") ?? "150", System.Globalization.CultureInfo.InvariantCulture);
            float nextStill = Time.time + 6; int frame = 0; var lastFlow = game.Flow;
            while (Time.time < end && game.Flow != BaseballGame.Phase.GameOver)
            {
                if (frames && (frame++ % 3 == 0)) { Directory.CreateDirectory(Path.Combine(output, "frames")); GameCapture.Save(Path.Combine(output, "frames", $"f_{frame:00000}.jpg"), 960, 540); }
                if (game.Flow != lastFlow)
                {
                    if (game.Flow == BaseballGame.Phase.Result) Log($"{game.Rules.InningLabel} {game.Sticker} | {game.PlayText} | stars {game.Stars[0]:0.00}/{game.Stars[1]:0.00} | {game.Rules.Fingerprint}");
                    if (game.Flow == BaseballGame.Phase.Switch) { yield return Wait(1.2f); Still("switch"); }
                    lastFlow = game.Flow;
                }
                if (Time.time > nextStill && game.Flow == BaseballGame.Phase.Play) { nextStill = Time.time + 14; Still("play"); }
                yield return null;
            }
            if (game.Flow == BaseballGame.Phase.GameOver) { yield return Wait(1.0f); Still("game_over"); yield return Wait(2.5f); Still("game_over_celebration"); }
            Log("final " + game.Rules.Fingerprint);
        }
    }
}
#endif
