#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfArcade.Game;
using GolfArcade.Tennis;
using UnityEditor;
using UnityEngine;

namespace GolfArcade.EditorTools
{
    /// OG MOVES 12-02 (work/og-moves-install-1202): turns the hand-built OG-style clips (work/tripo-anims-1201/og, copied to
    /// Assets/Characters/OgMoves/<Sex>/) into clips the game's own Animator / Playables play directly.
    /// The source FBXs have the armature as their file root (Unity paths Root/Hips/..., a x100 root scale), while the hero prefabs nest
    /// Rig_Male/Root/Hips under the Animator. Each clip is sampled on its own skeleton, every bone's WORLD rotation (and the hips position) is
    /// copied onto the match hero prefab, and the hero's local values are keyed with the hero's own paths into
    /// Resources/HeroMovesOG/<Sex>/Og_<clip>.anim. Hips are keyed in the classic convention (the white hero's rest offset taken off),
    /// as every other clip is: Hero1130Rest adds the playing hero's own offset back on.
    /// Run: Unity -batchmode -projectPath . -executeMethod GolfArcade.EditorTools.OgMovesBake.Run -quit
    public static class OgMovesBake
    {
        const string Src = "Assets/Characters/OgMoves", Dst = "Assets/Resources/HeroMovesOG";
        [System.Serializable] class Info { public string name; public float seconds; public bool loop; public float natural_speed_mps; public string hold; public float end_yaw_deg; public float exit_jog_phase; public float[] travel_m; }
        [System.Serializable] class Table { public List<Info> clips = new List<Info>(); public float facing_yaw_vs_heromoves; }
        [System.Serializable] class RigData { public Vector3 classicHips; public Vector3 hips; }

        public static void Run()
        {
            int imported = 0, baked = 0;
            foreach (var sex in new[] { "Male", "Female" })
            {
                string dir = $"{Src}/{sex}";
                if (!Directory.Exists(dir)) { Debug.LogError("OG_MOVES no source " + dir); continue; }
                foreach (var f in Directory.GetFiles(dir, "*.fbx"))
                {
                    string p = f.Replace('\\', '/');
                    var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                    if (mi == null) { AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport); mi = AssetImporter.GetAtPath(p) as ModelImporter; }
                    if (mi == null) continue;
                    if (mi.animationType != ModelImporterAnimationType.Generic || mi.avatarSetup != ModelImporterAvatarSetup.NoAvatar || mi.animationCompression != ModelImporterAnimationCompression.Off)
                    {
                        mi.importAnimation = true; mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                        mi.animationCompression = ModelImporterAnimationCompression.Off; mi.resampleCurves = true;
                        mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false; mi.materialImportMode = ModelImporterMaterialImportMode.None;
                        mi.SaveAndReimport();
                    }
                    imported++;
                }
                baked += Bake(sex);
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log($"OG_MOVES_BAKED imported={imported} baked={baked}");
        }

        static int Bake(string sex)
        {
            bool female = sex == "Female";
            var prefab = Resources.Load<GameObject>(HeroAssets.Match(female));
            if (!prefab) { Debug.LogError("OG_MOVES no hero prefab " + HeroAssets.Match(female)); return 0; }
            var hero = Object.Instantiate(prefab); hero.name = "og_bake_" + sex;
            var look = hero.GetComponent<MatchHeroLook>();
            var animRoot = look && look.animator ? look.animator.transform : hero.transform;
            var all = hero.GetComponentsInChildren<Transform>(true);
            var hips = all.First(t => t.name == "Hips"); var rootBone = hips.parent; var rigNode = rootBone.parent;
            var bones = rootBone.GetComponentsInChildren<Transform>(true).Where(t => t != rootBone).ToArray();   // pre-order: parents first
            Debug.Log($"OG_MOVES {sex} rig {AnimationUtility.CalculateTransformPath(rigNode, animRoot)} hips path {AnimationUtility.CalculateTransformPath(hips, animRoot)} bones {bones.Length}");
            foreach (var other in new[] { HeroAssets.GolfKitPrefab(female), HeroAssets.Bowling(female), HeroAssets.MatchGolfRig(female) })
            {
                var o = Resources.Load<GameObject>(other); if (!o) continue;
                var oh = o.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hips");
                var oa = o.GetComponentInChildren<Animator>(true);
                Debug.Log($"OG_MOVES {sex} {other}: hips path {(oh ? AnimationUtility.CalculateTransformPath(oh, oa ? oa.transform : o.transform) : "none")}");
            }
            // the white hero's own hips rest vs the classic (the OG clips were built on the white skeletons)
            var rigJson = Resources.Load<TextAsset>($"Hero1130/white_{sex.ToLower()}/Hero1130_white_{sex.ToLower()}_Rig");
            var rig = rigJson ? JsonUtility.FromJson<RigData>(rigJson.text) : null;
            var hipsDelta = rig != null ? rig.hips - rig.classicHips : Vector3.zero;
            Debug.Log($"OG_MOVES {sex} hips delta (taken off) {hipsDelta * 1000} mm");

            string outDir = $"{Dst}/{sex}"; Directory.CreateDirectory(outDir);
            var table = new Table(); int n = 0;
            // 60FPS 12-05: OG_ONLY=jog,... re-bakes just those clips; every other clip and its OgMoves.json row stay as they are
            var only = System.Environment.GetEnvironmentVariable("OG_ONLY") is { Length: > 0 } onlyList ? new HashSet<string>(onlyList.Split(',')) : null;
            var kept = only != null && File.Exists($"{outDir}/OgMoves.json") ? JsonUtility.FromJson<Table>(File.ReadAllText($"{outDir}/OgMoves.json")) : null;
            if (only != null && kept == null) { Debug.LogError("OG_MOVES OG_ONLY needs the existing " + outDir + "/OgMoves.json"); return 0; }
            foreach (var f in Directory.GetFiles($"{Src}/{sex}", "*.fbx").OrderBy(x => x))
            {
                string p = f.Replace('\\', '/'); string name = Path.GetFileNameWithoutExtension(p);
                if (only != null && !only.Contains(name)) continue;
                var src = AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview"));
                var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (!src || !srcGo) { Debug.LogError("OG_MOVES no clip in " + p); continue; }
                var info = File.Exists(Path.ChangeExtension(p, ".json")) ? JsonUtility.FromJson<Info>(File.ReadAllText(Path.ChangeExtension(p, ".json"))) : new Info { name = name };
                info.name = name;
                var proxy = Object.Instantiate(srcGo);
                var pb = proxy.GetComponentsInChildren<Transform>(true).GroupBy(x => x.name).ToDictionary(g => g.Key, g => g.First());
                // 60FPS 12-05: keys at the source FBX's own rate (the jog is exported at 60; the rest are still 30)
                float fps = src.frameRate > 1 ? Mathf.Round(src.frameRate) : 30; int frames = Mathf.RoundToInt(src.length * fps) + 1;
                var rot = new Dictionary<Transform, Quaternion[]>(); foreach (var b in bones) if (pb.ContainsKey(b.name)) rot[b] = new Quaternion[frames];
                var hp = new Vector3[frames];
                var keepRot = bones.ToDictionary(b => b, b => b.localRotation); var keepHips = hips.localPosition;
                for (int i = 0; i < frames; i++)
                {
                    float t = Mathf.Min(i / fps, src.length);
                    src.SampleAnimation(proxy, t);
                    proxy.transform.SetPositionAndRotation(rigNode.position, rigNode.rotation);
                    foreach (var b in bones)
                    {
                        if (!pb.TryGetValue(b.name, out var s)) continue;
                        if (b == hips) b.position = s.position;
                        b.rotation = s.rotation;
                    }
                    foreach (var b in rot.Keys)
                    {
                        var q = b.localRotation;
                        if (i > 0 && Quaternion.Dot(q, rot[b][i - 1]) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        rot[b][i] = q;
                    }
                    hp[i] = hips.localPosition - hipsDelta;
                }
                // a looping clip closes exactly (the authored last frame = the first)
                if (info.loop) { foreach (var b in rot.Keys) { var a = rot[b]; a[frames - 1] = Quaternion.Dot(a[0], a[frames - 2]) < 0 ? new Quaternion(-a[0].x, -a[0].y, -a[0].z, -a[0].w) : a[0]; } hp[frames - 1] = hp[0]; }
                var clip = new AnimationClip { name = "Og_" + name, frameRate = fps };
                void Curve(string path, string prop, float[] v)
                {
                    var keys = new Keyframe[v.Length];
                    for (int i = 0; i < v.Length; i++)
                    {
                        // tangents from the neighbours (a loop wraps), so the keys play smoothly
                        float prev = i > 0 ? v[i - 1] : info.loop && v.Length > 2 ? v[v.Length - 2] : v[i];
                        float next = i < v.Length - 1 ? v[i + 1] : info.loop && v.Length > 2 ? v[1] : v[i];
                        float slope = (next - prev) / ((i > 0 && i < v.Length - 1) || info.loop ? 2 / fps : 1 / fps);
                        keys[i] = new Keyframe(i / fps, v[i], slope, slope);
                    }
                    clip.SetCurve(path, typeof(Transform), prop, new AnimationCurve(keys));
                }
                foreach (var kv in rot)
                {
                    string path = AnimationUtility.CalculateTransformPath(kv.Key, animRoot); var q = kv.Value;
                    Curve(path, "localRotation.x", q.Select(x => x.x).ToArray()); Curve(path, "localRotation.y", q.Select(x => x.y).ToArray());
                    Curve(path, "localRotation.z", q.Select(x => x.z).ToArray()); Curve(path, "localRotation.w", q.Select(x => x.w).ToArray());
                }
                string hpath = AnimationUtility.CalculateTransformPath(hips, animRoot);
                Curve(hpath, "localPosition.x", hp.Select(x => x.x).ToArray()); Curve(hpath, "localPosition.y", hp.Select(x => x.y).ToArray()); Curve(hpath, "localPosition.z", hp.Select(x => x.z).ToArray());
                clip.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = info.loop; AnimationUtility.SetAnimationClipSettings(clip, settings);
                string asset = $"{outDir}/Og_{name}.anim";
                AssetDatabase.DeleteAsset(asset); AssetDatabase.CreateAsset(clip, asset);
                info.seconds = clip.length;
                // OG_ONLY: the existing table keeps every other row (some clips have no source FBX here); this clip's row is replaced in place
                int at = only != null ? kept.clips.FindIndex(c => c.name == name) : -1;
                if (at >= 0) kept.clips[at] = info; else table.clips.Add(info);
                foreach (var b in bones) b.localRotation = keepRot[b]; hips.localPosition = keepHips;
                Object.DestroyImmediate(proxy); n++;
            }
            // facing: the OG idle's hips forward against the standard set's Walk (both on this hero, flattened)
            var og = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{outDir}/Og_idle.anim");
            var std = Resources.LoadAll<AnimationClip>("HeroMoves/" + sex).FirstOrDefault(c => c.name == "Walk");
            if (og && std)
            {
                Vector3 Fwd() { var l = all.First(t => t.name == "LeftUpperLeg").position; var r = all.First(t => t.name == "RightUpperLeg").position; return Vector3.Cross(r - l, Vector3.up).normalized; }
                std.SampleAnimation(hero, 0); var a = Fwd(); og.SampleAnimation(hero, 0); var b2 = Fwd();
                table.facing_yaw_vs_heromoves = Vector3.SignedAngle(a, b2, Vector3.up);
                Debug.Log($"OG_MOVES {sex} facing: OG idle vs HeroMoves Walk {table.facing_yaw_vs_heromoves:0.0} deg (hips rest y {hips.localPosition.y:0.000})");
            }
            if (only != null) { foreach (var c in table.clips) kept.clips.Add(c); kept.facing_yaw_vs_heromoves = table.facing_yaw_vs_heromoves; table = kept; }
            File.WriteAllText($"{outDir}/OgMoves.json", JsonUtility.ToJson(table, true));
            AssetDatabase.ImportAsset($"{outDir}/OgMoves.json");
            Object.DestroyImmediate(hero);
            Debug.Log($"OG_MOVES {sex} baked {n} clips into {outDir}");
            return n;
        }
    }
}
#endif
