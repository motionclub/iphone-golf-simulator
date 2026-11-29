#if UNITY_EDITOR
using System; using System.Collections.Generic; using System.IO; using System.Linq;
using UnityEditor; using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
namespace GolfArcade.EditorTools
{
    /// CLOTHES REVIEW (map-polish-1123/clothes, 11-24): passive hook under any game film (tennis ClothAudit.RunTennis,
    /// golf CurrentGolfSwingFilm.Run, bowling BowlingFilm.Run). When CR_OUT is set it photographs every dressed hero in the
    /// scene with its own camera (URP post kept) at the game frames listed in CR_AT ("120,400,..."):
    ///   <out>/<tag>_<sex>_<frame>_<view>.jpg   views: full front/back/34/34b (menu/locker distance), torso front/back/34,
    ///   legs 34, feet 34 + side, head 34, hands L/R, game (the live game camera).
    /// CR_CLIP="from,to,every" also writes <out>/clip_<sex>/f_#####.jpg (3/4 orbit-free follow cam, 640 px) for an mp4.
    /// CR_VIEWS=comma list limits the views. CR_SIZE = still size (default 900).
    [InitializeOnLoad] public static class ClothesReview
    {
        static string Out => Environment.GetEnvironmentVariable("CR_OUT");
        static string Tag => Environment.GetEnvironmentVariable("CR_TAG") ?? "shot";
        static int lastFrame = -1; static HashSet<int> at; static int[] clip; static Camera cam; static HashSet<string> views; static bool swatching;
        static ClothesReview() { EditorApplication.update += Tick; }
        static void Tick()
        {
            if (string.IsNullOrEmpty(Out) || !EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (at == null)
                {
                    at = new HashSet<int>((Environment.GetEnvironmentVariable("CR_AT") ?? "").Split(',').Where(s => int.TryParse(s, out _)).Select(int.Parse));
                    var c = (Environment.GetEnvironmentVariable("CR_CLIP") ?? "").Split(',').Where(s => int.TryParse(s, out _)).Select(int.Parse).ToArray();
                    clip = c.Length == 3 ? c : null;
                    var v = Environment.GetEnvironmentVariable("CR_VIEWS"); views = string.IsNullOrEmpty(v) ? null : new HashSet<string>(v.Split(','));
                    QualitySettings.streamingMipmapsActive = false;
                    Directory.CreateDirectory(Out);
                }
                int f = Time.frameCount;
                if (at.Contains(f)) Capture(f, false);
                if (clip != null && f >= clip[0] && f <= clip[1] && (f - clip[0]) % Math.Max(1, clip[2]) == 0) Capture(f, true);
            }
            catch (Exception e) { Debug.LogException(e); }
        }
        static List<GolfArcade.Tennis.MatchHeroLook> Heroes() =>
            Object.FindObjectsByType<GolfArcade.Tennis.MatchHeroLook>(FindObjectsSortMode.None)
                .Where(l => l && l.isActiveAndEnabled && l.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.enabled && r.name.StartsWith("Kit_Top")))
                .ToList();
        static Camera Cam()
        {
            if (cam) return cam;
            cam = new GameObject("clothes review cam") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
            cam.enabled = false; cam.nearClipPlane = .02f; cam.farClipPlane = 3000; cam.clearFlags = CameraClearFlags.Skybox;
            var main = Camera.main; var d = cam.GetUniversalAdditionalCameraData();
            if (main)
            {
                cam.cullingMask = main.cullingMask;
                var md = main.GetUniversalAdditionalCameraData();
                if (md) { d.renderPostProcessing = md.renderPostProcessing; d.volumeLayerMask = md.volumeLayerMask; d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; d.renderShadows = true; }
            }
            else d.renderPostProcessing = true;
            return cam;
        }
        static void Render(Camera c, int w, int h, string file)
        {
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(x => x.enabled).ToArray(); foreach (var x in canvases) x.enabled = false;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            var keep = c.targetTexture; var active = RenderTexture.active; float aspect = c.aspect;
            c.targetTexture = rt; c.aspect = (float)w / h; c.Render(); c.Render(); c.targetTexture = keep; c.aspect = aspect;
            RenderTexture.active = rt; var img = new Texture2D(w, h, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, w, h), 0, 0); img.Apply();
            File.WriteAllBytes(file, img.EncodeToJPG(92)); Object.DestroyImmediate(img); RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            foreach (var x in canvases) x.enabled = true;
        }
        static void Capture(int frame, bool clipFrame)
        {
            var heroes = Heroes(); if (heroes.Count == 0) return;
            if (Environment.GetEnvironmentVariable("CR_DUMP") == "1" && !clipFrame)
                foreach (var l in heroes) foreach (var r in l.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Kit_")) foreach (var m in r.sharedMaterials) if (m)
                {
                    var sb = new System.Text.StringBuilder($"[ClothesReview] DUMP {l.name} {r.name} {m.name} {m.shader.name}:");
                    var sh = m.shader; for (int i = 0; i < sh.GetPropertyCount(); i++) { var n = sh.GetPropertyName(i); var t = sh.GetPropertyType(i);
                        if (t == UnityEngine.Rendering.ShaderPropertyType.Float || t == UnityEngine.Rendering.ShaderPropertyType.Range) sb.Append($" {n}={m.GetFloat(n):0.###}");
                        else if (t == UnityEngine.Rendering.ShaderPropertyType.Color) sb.Append($" {n}={m.GetColor(n)}");
                        else if (t == UnityEngine.Rendering.ShaderPropertyType.Texture) sb.Append($" {n}={(m.GetTexture(n) ? m.GetTexture(n).name : "-")}"); }
                    Debug.Log(sb.ToString());
                }
            var c = Cam(); int size = int.TryParse(Environment.GetEnvironmentVariable("CR_SIZE"), out int s) ? s : 900;
            var seen = new Dictionary<string, int>();
            foreach (var look in heroes)
            {
                Transform B(HumanBodyBones b) => look.Bone(b);
                var hips = B(HumanBodyBones.Hips); var lu = B(HumanBodyBones.LeftUpperArm); var ru = B(HumanBodyBones.RightUpperArm);
                if (!hips || !lu || !ru) continue;
                string sex = look.female ? "f" : "m"; seen.TryGetValue(sex, out int k); seen[sex] = k + 1; if (k > 0) sex += k;
                var right = Vector3.ProjectOnPlane(ru.position - lu.position, Vector3.up).normalized; var fwd = Vector3.Cross(right, Vector3.up).normalized;
                var lf = B(HumanBodyBones.LeftFoot); var rf = B(HumanBodyBones.RightFoot);
                float ground = Mathf.Min(lf ? lf.position.y : hips.position.y - .9f, rf ? rf.position.y : hips.position.y - .9f) - .09f;
                var mid = new Vector3(hips.position.x, ground, hips.position.z);
                var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? hips; var head = B(HumanBodyBones.Head);
                Vector3 Dir(float deg) => Quaternion.AngleAxis(deg, Vector3.up) * fwd;
                if (clipFrame)
                {
                    string cd = Path.Combine(Out, $"clip_{sex}"); Directory.CreateDirectory(cd);
                    var t0 = mid + Vector3.up * .88f; c.fieldOfView = 30;
                    c.transform.SetPositionAndRotation(t0 + Dir(35) * 3.6f + Vector3.up * .35f, Quaternion.LookRotation(t0 - (t0 + Dir(35) * 3.6f + Vector3.up * .35f)));
                    Render(c, 640, 640, Path.Combine(cd, $"f_{frame:00000}.jpg"));
                    continue;
                }
                void Shot(string view, Vector3 target, Vector3 dir, float dist, float lift, float fov)
                {
                    if (views != null && !views.Contains(view)) return;
                    var from = target + dir * dist + Vector3.up * lift; c.fieldOfView = fov;
                    c.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
                    Render(c, size, size, Path.Combine(Out, $"{Tag}_{sex}_{frame:00000}_{view}.jpg"));
                }
                var full = mid + Vector3.up * .86f;
                Shot("full_front", full, Dir(0), 3.6f, .25f, 32); Shot("full_back", full, Dir(180), 3.6f, .25f, 32);
                Shot("full_34", full, Dir(40), 3.6f, .25f, 32); Shot("full_34b", full, Dir(-140), 3.6f, .25f, 32);
                var torso = Vector3.Lerp(hips.position, chest.position, .6f) + Vector3.up * .02f;
                Shot("torso_front", torso, Dir(10), 1.35f, .08f, 26); Shot("torso_back", torso, Dir(190), 1.35f, .08f, 26); Shot("torso_34", torso, Dir(-45), 1.35f, .08f, 26);
                var legs = hips.position + Vector3.down * .28f; Shot("legs_34", legs, Dir(35), 1.4f, .05f, 28); Shot("legs_back", legs, Dir(200), 1.4f, .05f, 28);
                var feet = mid + Vector3.up * .1f; Shot("feet_34", feet, Dir(30), 1.05f, .22f, 26); Shot("feet_side", feet, Dir(95), 1.05f, .12f, 26);
                if (head) Shot("head_34", head.position + Vector3.up * .06f, Dir(30), .85f, .06f, 26);
                foreach (bool left in new[] { true, false })
                {
                    var h = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (!h) continue;
                    var side = left ? -right : right;
                    Shot(left ? "hand_l" : "hand_r", h.position, (side * .8f + fwd * .6f).normalized, .62f, .1f, 28);
                }
                if (Camera.main && (views == null || views.Contains("game")) && k == 0 && !look.female == !heroes[0].female)
                {
                    var m = Camera.main; c.transform.SetPositionAndRotation(m.transform.position, m.transform.rotation); c.fieldOfView = m.fieldOfView;
                    Render(c, 1280, 720, Path.Combine(Out, $"{Tag}_{frame:00000}_game.jpg"));
                }
            }
            Debug.Log($"[ClothesReview] frame {frame} {(clipFrame ? "clip" : "stills")} {heroes.Count} heroes");
            // CR_SWATCHES="name:shirt,bottom,shoes;..." at the LAST still frame: repaint every hero's kit with the game's SetKit and shoot a few views
            var sw = Environment.GetEnvironmentVariable("CR_SWATCHES");
            if (!clipFrame && !string.IsNullOrEmpty(sw) && frame == at.Max() && !swatching)
                foreach (var entry in sw.Split(';'))
                {
                    var kv = entry.Split(':'); if (kv.Length != 2) continue; var hex = kv[1].Split(',');
                    if (hex.Length != 3) continue;
                    foreach (var look in heroes) look.SetKit(hex[0], hex[1], hex[2]);
                    var keepViews = views; var keepTag = Environment.GetEnvironmentVariable("CR_TAG");
                    views = new HashSet<string> { "full_34", "torso_34", "legs_34", "feet_34" };
                    Environment.SetEnvironmentVariable("CR_TAG", (keepTag ?? "shot") + "_sw-" + kv[0]);
                    swatching = true; Capture(frame, false); swatching = false;
                    views = keepViews; Environment.SetEnvironmentVariable("CR_TAG", keepTag);
                }
        }
    }
}
#endif
