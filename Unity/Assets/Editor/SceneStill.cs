#if UNITY_EDITOR
using System;
using System.IO;
using GolfArcade.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GolfArcade.EditorTools
{
    /// map-polish weather 11-24: stills of a scene as it plays (the Hub = menus + plaza), for the no-fog before/after.
    /// STILL_SCENE=Hub (Assets/Scenes/<name>.unity)  STILL_OUT=<dir>  STILL_AT="240,420,600" (frames)
    [InitializeOnLoad]
    public static class SceneStill
    {
        const string Flag = "SceneStill.Active";
        static SceneStill() { EditorApplication.update += Boot; }
        static string Env(string k, string d) => Environment.GetEnvironmentVariable(k) ?? d;
        public static void Run() { EditorSceneManager.OpenScene($"Assets/Scenes/{Env("STILL_SCENE", "Hub")}.unity"); SessionState.SetBool(Flag, true); EditorApplication.isPlaying = true; }
        static void Boot()
        {
            if (!SessionState.GetBool(Flag, false) || !EditorApplication.isPlaying || Object.FindFirstObjectByType<SceneStillRunner>()) return;
            new GameObject("Scene still").AddComponent<SceneStillRunner>();
        }
        public static void End(int code) { SessionState.SetBool(Flag, false); Time.captureFramerate = 0; if (Application.isBatchMode) EditorApplication.Exit(code); else EditorApplication.isPlaying = false; }
    }

    public sealed class SceneStillRunner : MonoBehaviour
    {
        int frame; int[] at; string dir;
        void Start()
        {
            Time.captureFramerate = 60;
            dir = Path.GetFullPath(Environment.GetEnvironmentVariable("STILL_OUT") ?? "stills"); Directory.CreateDirectory(dir);
            at = Array.ConvertAll((Environment.GetEnvironmentVariable("STILL_AT") ?? "240,420,600").Split(','), int.Parse);
        }
        void LateUpdate()
        {
            frame++;
            if (Array.IndexOf(at, frame) >= 0)
            {
                // every live camera drawing to the screen, in depth order (the Hub has no MainCamera tag)
                var cams = new System.Collections.Generic.List<Camera>();
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                    if (c.enabled && c.gameObject.activeInHierarchy && c.targetDisplay == 0 && !c.targetTexture) cams.Add(c);
                cams.Sort((x, y) => x.depth.CompareTo(y.depth));
                var rt = RenderTexture.GetTemporary(1280, 720, 24);
                string names = "";
                foreach (var c in cams) { float aspect = c.aspect; c.targetTexture = rt; c.aspect = 1280f / 720; c.Render(); c.targetTexture = null; c.aspect = aspect; c.ResetAspect(); names += c.name + "/" + c.clearFlags + " "; }
                var was = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
                RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes(Path.Combine(dir, $"still_{frame:D4}.jpg"), t.EncodeToJPG(88)); Object.Destroy(t);
                Debug.Log($"[SceneStill] frame {frame} cams {names} fog-after-render {RenderSettings.fog} mode {RenderSettings.fogMode} {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance}");
            }
            if (frame > at[at.Length - 1] + 2) SceneStill.End(0);
            if (frame > 5000) SceneStill.End(1);
        }
    }
}
#endif
