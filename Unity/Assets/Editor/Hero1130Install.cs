#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace GolfArcade.EditorTools
{
    /// BASIC HEROES 11-30 (work/heroes-swap-1130): installs the Tripo male #6 / female #7 bodies (Assets/Characters/Hero1130/<Sex>/Hero1130_<Sex>.fbx,
    /// 53-bone game skeleton, joints on their own anatomy, classic bone orientations, mesh re-posed to the classic bind) as runtime data that
    /// MatchHeroLook swaps in when HERO_1130=1 (Hero1130Body):
    ///   Resources/Hero1130/<Sex>/Hero1130_<Sex>_Mesh.asset  body mesh in the classic hero body's space, classic bone order, bound at the new joints
    ///   Resources/Hero1130/<Sex>/Hero1130_<Sex>_Rig.json    bone order + each joint's own local position + the classic hips rest
    ///   Resources/Hero1130/<Sex>/Hero1130_<Sex>.mat         URP Lit with the 2K base colour
    /// The reference skeleton is the game's own hero prefab (HeroAssets.Match), posed at its body's TRUE bind (bindposes).
    ///   Unity -batchmode -projectPath Unity -executeMethod GolfArcade.EditorTools.Hero1130Install.Run   (HERO_SEX=Male,Female)
    public static class Hero1130Install
    {
        [Serializable] public class RigData { public string[] bones; public string[] names; public Vector3[] local; public Vector3 classicHips; public Vector3 hips; public string[] parts; }

        public static void Run()
        {
            try
            {
                // HERO_IDS = the six bases_6 heroes (Assets/Characters/Hero1130/<id>/Hero1130_<id>.fbx); HERO_SEX = the 11-30 Male/Female build
                var ids = Environment.GetEnvironmentVariable("HERO_IDS") ?? Environment.GetEnvironmentVariable("HERO_SEX") ?? "Male,Female";
                foreach (var sex in ids.Split(',')) Debug.Log(Install(sex.Trim()));
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        /// MALE FACES 12-01 (work/hero-faces-1201): the face painter's map (<id>_FaceMap.png sRGB albedo + weight, _FaceDetail.png linear normal/AO/
        /// smoothness, _FaceFrame.json = projection frame + head sample points in Blender metres). The frame is carried into this mesh's space by
        /// matching the sample points (signed axis permutation + scale + translation, then a similarity refit on nearest vertices).
        [Serializable] class FaceFrameSrc { public float[] center, right, up, forward; public float AZ_deg, EL_deg, maxR; public float[] samples; public float[] bmin, bmax; }
        [Serializable] class FaceData { public Vector3 center, right, up, forward; public Vector4 proj; public float residualMm, unit; }
        static string InstallFace(string id, Mesh mesh, string dirSrc, string dirRes)
        {
            string frPath = $"{dirSrc}/Hero1130_{id}_FaceFrame.json";
            if (!File.Exists(frPath)) { foreach (var k in new[] { "FaceMap.png", "FaceDetail.png", "Face.json" }) AssetDatabase.DeleteAsset($"{dirRes}/Hero1130_{id}_{k}"); return ", no face map"; }
            var fr = JsonUtility.FromJson<FaceFrameSrc>(File.ReadAllText(frPath));
            Vector3 V3(float[] a, int i = 0) => new Vector3(a[i], a[i + 1], a[i + 2]);
            var S = new List<Vector3>(); for (int i = 0; i + 2 < fr.samples.Length; i += 3) S.Add(V3(fr.samples, i));
            var verts = mesh.vertices;
            var vb = new Bounds(verts[0], Vector3.zero); foreach (var v in verts) vb.Encapsulate(v);
            Vector3 bmin = V3(fr.bmin), bmax = V3(fr.bmax), bsize = bmax - bmin, bctr = (bmin + bmax) / 2;
            // head-only vertex subset for the nearest-neighbour search (top 20 % of the body height)
            int up = 0; { var sz = vb.size; up = sz.x > sz.y ? (sz.x > sz.z ? 0 : 2) : (sz.y > sz.z ? 1 : 2); }
            var headV = verts.Where(v => v[up] > vb.min[up] + .78f * vb.size[up] || v[up] < vb.min[up] + .22f * vb.size[up]).ToArray();
            float Nearest(Vector3 p) { float best = float.MaxValue; foreach (var v in headV) { float d = (v - p).sqrMagnitude; if (d < best) best = d; } return Mathf.Sqrt(best); }
            Matrix4x4 bestM = Matrix4x4.identity; float bestS = 1, bestRes = float.MaxValue; Vector3 bestT = Vector3.zero;
            int[][] perms = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
            foreach (var pm in perms)
                for (int sg = 0; sg < 8; sg++)
                {
                    var M = Matrix4x4.zero; M[3, 3] = 1;
                    for (int r = 0; r < 3; r++) M[r, pm[r]] = ((sg >> r) & 1) == 1 ? -1 : 1;
                    var ms = M.MultiplyVector(bsize); ms = new Vector3(Mathf.Abs(ms.x), Mathf.Abs(ms.y), Mathf.Abs(ms.z));
                    float s = vb.size[up] / Mathf.Max(ms[up], 1e-6f);
                    if (Mathf.Abs(ms.x * s - vb.size.x) + Mathf.Abs(ms.y * s - vb.size.y) + Mathf.Abs(ms.z * s - vb.size.z) > .25f * vb.size[up]) continue;
                    var t = vb.center - s * M.MultiplyVector(bctr);
                    float res = 0; int n = 0; for (int i = 0; i < S.Count; i += 4) { res += Nearest(s * M.MultiplyVector(S[i]) + t); n++; }
                    res /= Mathf.Max(n, 1);
                    if (res < bestRes) { bestRes = res; bestM = M; bestS = s; bestT = t; }
                }
            // refine translation + scale on nearest pairs (axes stay exact)
            for (int it = 0; it < 4; it++)
            {
                Vector3 acc = Vector3.zero; foreach (var p0 in S) { var p = bestS * bestM.MultiplyVector(p0) + bestT; Vector3 nv = p; float bd = float.MaxValue; foreach (var v in headV) { float d = (v - p).sqrMagnitude; if (d < bd) { bd = d; nv = v; } } acc += nv - p; }
                bestT += acc / S.Count;
            }
            float resid = 0; foreach (var p0 in S) resid += Nearest(bestS * bestM.MultiplyVector(p0) + bestT); resid /= S.Count;
            float unitMm = 1000f / bestS;   // mesh units -> mm (Blender is metres)
            if (resid * unitMm > 3f) throw new Exception($"{id}: face frame match failed, mean residual {resid * unitMm:F1} mm");
            var fd = new FaceData
            {
                center = bestS * bestM.MultiplyVector(V3(fr.center)) + bestT,
                right = bestM.MultiplyVector(V3(fr.right)).normalized, up = bestM.MultiplyVector(V3(fr.up)).normalized, forward = bestM.MultiplyVector(V3(fr.forward)).normalized,
                proj = new Vector4(fr.AZ_deg * Mathf.Deg2Rad, fr.EL_deg * Mathf.Deg2Rad, fr.maxR * bestS, 1), residualMm = resid * unitMm, unit = bestS,
            };
            File.WriteAllText($"{dirRes}/Hero1130_{id}_Face.json", JsonUtility.ToJson(fd, true));
            foreach (var (k, srgb) in new[] { ("FaceMap", true), ("FaceDetail", false) })
            {
                string src = $"{dirSrc}/Hero1130_{id}_{k}.png", dst = $"{dirRes}/Hero1130_{id}_{k}.png";
                if (!File.Exists(src)) throw new FileNotFoundException(src);
                File.Copy(src, dst, true); AssetDatabase.ImportAsset(dst);
                var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = srgb; ti.alphaIsTransparency = false; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 4096   /* face maps are 2480x1536 (+-115 deg) */; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.anisoLevel = 4; ti.mipMapBias = -0.2f; ti.npotScale = TextureImporterNPOTScale.None;
                foreach (var plat in new[] { "Standalone", "iPhone" })
                { var ps = ti.GetPlatformTextureSettings(plat); ps.overridden = true; ps.maxTextureSize = 4096; ps.textureCompression = TextureImporterCompression.CompressedHQ; if (plat == "iPhone") ps.format = TextureImporterFormat.ASTC_4x4; ti.SetPlatformTextureSettings(ps); }
                ti.SaveAndReimport();
            }
            AssetDatabase.ImportAsset($"{dirRes}/Hero1130_{id}_Face.json");
            return $", face map frame matched (axes {bestM.GetRow(0)}/{bestM.GetRow(1)}/{bestM.GetRow(2)}, scale {bestS:F4}, residual {resid * unitMm:F2} mm)";
        }

        public static string Install(string sex)
        {
            bool female = sex == "Female" || sex.EndsWith("_female");
            string dirSrc = $"Assets/Characters/Hero1130/{sex}";
            string src = $"{dirSrc}/Hero1130_{sex}.fbx";
            var imp = (ModelImporter)AssetImporter.GetAtPath(src);
            if (imp == null) throw new FileNotFoundException(src);
            imp.animationType = ModelImporterAnimationType.Generic; imp.importAnimation = false; imp.maxBonesPerVertex = 4;
            imp.optimizeGameObjects = false; imp.isReadable = true; imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.importNormals = ModelImporterNormals.Import; imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.SaveAndReimport();
            var ti = (TextureImporter)AssetImporter.GetAtPath($"{dirSrc}/Hero1130_{sex}_BaseColor.png");
            ti.sRGBTexture = true; ti.maxTextureSize = 4096; /* six heroes: atlas heroes bake 4K (head = right half) */ ti.mipmapEnabled = true; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.mipMapBias = -0.3f; ti.anisoLevel = 4;
            // the project's Standalone/iOS overrides capped these at 2048 (the 4K atlas halved, the head at ~1K): 4096 on every platform
            foreach (var plat in new[] { "Standalone", "iPhone" })
            { var ps = ti.GetPlatformTextureSettings(plat); ps.overridden = true; ps.maxTextureSize = 4096; ps.textureCompression = TextureImporterCompression.CompressedHQ; if (plat == "iPhone") ps.format = TextureImporterFormat.ASTC_4x4; ti.SetPlatformTextureSettings(ps); }
            ti.SaveAndReimport();

            var prefab = Resources.Load<GameObject>(GolfArcade.Game.HeroAssets.Match(female));
            var fittedGo = AssetDatabase.LoadAssetAtPath<GameObject>(src);
            var fitted = fittedGo.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name.StartsWith("HeroBody"));
            var fm = fitted.sharedMesh;
            var fittedBones = fittedGo.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());

            var go = UnityEngine.Object.Instantiate(prefab); go.name = "Hero1130Ref"; go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            var look = go.GetComponentInChildren<GolfArcade.Tennis.MatchHeroLook>(true);
            var body = look.body;
            var classicT = go.GetComponentsInChildren<Transform>(true);
            var bindOf = new Dictionary<string, Matrix4x4>();
            for (int i = 0; i < body.bones.Length; i++) if (body.bones[i]) bindOf[body.bones[i].name] = body.sharedMesh.bindposes[i];
            foreach (var t in classicT)
                if (bindOf.TryGetValue(t.name, out var bp)) { var W = body.transform.localToWorldMatrix * bp.inverse; t.SetPositionAndRotation(W.GetPosition(), W.rotation); }
            var hips = classicT.First(t => t.name == "Hips");
            var classicHips = hips.localPosition;
            float maxMove = 0; int moved = 0; string far = "";
            foreach (var t in classicT)   // parents first
            {
                if (!bindOf.ContainsKey(t.name) || t.name == "Root") continue;
                if (!fittedBones.TryGetValue(t.name, out var ft)) throw new Exception($"{sex}: bone {t.name} missing in {src}");
                var rot = t.rotation;
                var p = go.transform.TransformPoint(fittedGo.transform.InverseTransformPoint(ft.position));
                float d = (p - t.position).magnitude; if (d > maxMove) { maxMove = d; far = t.name; }
                t.position = p; t.rotation = rot; moved++;
            }
            if (maxMove > .25f) throw new Exception($"{sex}: a joint moved {maxMove:F3} m ({far}): export not in the hero root space");
            // orientation check: each fitted bone's world rotation should equal the classic bind rotation (fix_rig in Blender)
            float maxAng = 0; string angName = "";
            foreach (var t in classicT)
                if (bindOf.ContainsKey(t.name) && fittedBones.TryGetValue(t.name, out var ft2))
                {
                    var q = go.transform.rotation * Quaternion.Inverse(fittedGo.transform.rotation) * ft2.rotation;
                    float a = Quaternion.Angle(q, t.rotation); if (a > maxAng) { maxAng = a; angName = t.name; }
                }

            var classicIndex = new Dictionary<string, int>();
            for (int i = 0; i < body.bones.Length; i++) if (body.bones[i]) classicIndex[body.bones[i].name] = i;
            var bindposes = body.bones.Select(b => b.worldToLocalMatrix * body.transform.localToWorldMatrix).ToArray();
            Mesh Convert(SkinnedMeshRenderer src, string name)
            {
                var sm = src.sharedMesh;
                var toBody = body.transform.worldToLocalMatrix * go.transform.localToWorldMatrix * fittedGo.transform.worldToLocalMatrix * src.transform.localToWorldMatrix;
                var m = UnityEngine.Object.Instantiate(sm); m.name = name;
                m.vertices = sm.vertices.Select(v => toBody.MultiplyPoint3x4(v)).ToArray();
                m.normals = sm.normals.Select(n => toBody.MultiplyVector(n).normalized).ToArray();
                if (sm.tangents.Length == sm.vertexCount)
                    m.tangents = sm.tangents.Select(tg => { var v = toBody.MultiplyVector(new Vector3(tg.x, tg.y, tg.z)).normalized; return new Vector4(v.x, v.y, v.z, tg.w); }).ToArray();
                var map = src.bones.Select(b => b && classicIndex.TryGetValue(b.name, out var k) ? k : throw new Exception($"{sex}: bone {b?.name} not on the hero body")).ToArray();
                var per = sm.GetBonesPerVertex(); var all = sm.GetAllBoneWeights();
                var w = all.Select(x => new BoneWeight1 { boneIndex = map[x.boneIndex], weight = x.weight }).ToArray();
                var pa = new Unity.Collections.NativeArray<byte>(per.ToArray(), Unity.Collections.Allocator.Temp);
                var wa = new Unity.Collections.NativeArray<BoneWeight1>(w, Unity.Collections.Allocator.Temp);
                m.SetBoneWeights(pa, wa); pa.Dispose(); wa.Dispose();
                m.bindposes = bindposes;
                m.RecalculateBounds();
                return m;
            }
            var mesh = Convert(fitted, $"Hero1130_{sex}");
            // SIX HEROES 12-01: UV0 also in channel 1, so MatchHeroLook.WithBindPose moves it to channel 4 (HeroSkinV2's skin-map layout = UV0 here)
            { var uv0 = new List<Vector2>(); mesh.GetUVs(0, uv0); mesh.SetUVs(1, uv0); }
            var cb = body.sharedMesh.bounds; var nb = mesh.bounds;
            if (Vector3.Distance(cb.center, nb.center) > .15f || Mathf.Abs(cb.size.magnitude - nb.size.magnitude) > .3f)
                throw new Exception($"{sex}: body not in the hero mesh space: classic {cb}, new {nb}");

            string dir = $"Assets/Resources/Hero1130/{sex}";
            Directory.CreateDirectory(dir);
            string meshPath = $"{dir}/Hero1130_{sex}_Mesh.asset";
            AssetDatabase.DeleteAsset(meshPath); AssetDatabase.CreateAsset(mesh, meshPath);
            var parts = new List<string>();
            foreach (var g in fittedGo.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r != fitted))
            {
                string part = g.name;
                var gm = Convert(g, $"Hero1130_{sex}_{part}");
                string gp = $"{dir}/Hero1130_{sex}_{part}_Mesh.asset"; AssetDatabase.DeleteAsset(gp); AssetDatabase.CreateAsset(gm, gp);
                string texPath = $"{dirSrc}/Hero1130_{sex}_{part}.png";
                var gti = (TextureImporter)AssetImporter.GetAtPath(texPath);
                if (gti != null) { gti.sRGBTexture = true; gti.maxTextureSize = 2048; gti.textureCompression = TextureImporterCompression.CompressedHQ; gti.SaveAndReimport(); }
                string gmPath = $"{dir}/Hero1130_{sex}_{part}.mat";
                var gmat = AssetDatabase.LoadAssetAtPath<Material>(gmPath);
                if (!gmat) { gmat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(gmat, gmPath); }
                gmat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath)); gmat.SetColor("_BaseColor", Color.white);
                gmat.SetFloat("_Metallic", 0); gmat.SetFloat("_Smoothness", part == "Shoes" ? .35f : .15f); EditorUtility.SetDirty(gmat);
                parts.Add(part);
            }
            var rig = new RigData { bones = body.bones.Select(b => b.name).ToArray(), classicHips = classicHips, hips = hips.localPosition, parts = parts.ToArray() };
            var movedT = classicT.Where(t => bindOf.ContainsKey(t.name) && t.name != "Root" && t.name != "Hips").ToArray();
            rig.names = movedT.Select(t => t.name).ToArray(); rig.local = movedT.Select(t => t.localPosition).ToArray();
            File.WriteAllText($"{dir}/Hero1130_{sex}_Rig.json", JsonUtility.ToJson(rig, true));
            string matPath = $"{dir}/Hero1130_{sex}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dirSrc}/Hero1130_{sex}_BaseColor.png")); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0); mat.SetFloat("_Smoothness", .32f);
            // SIX HEROES 12-01: sculpt normal (baked full-res -> game mesh) and skin mask (AO, curvature, thinness, oil) for HeroSkinV2
            Texture2D Map(string kind, bool normal)
            {
                string path = $"{dirSrc}/Hero1130_{sex}_{kind}.png";
                var mi = (TextureImporter)AssetImporter.GetAtPath(path); if (mi == null) return null;
                mi.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; mi.sRGBTexture = false; mi.mipmapEnabled = true;
                mi.maxTextureSize = 4096; mi.textureCompression = TextureImporterCompression.CompressedHQ; mi.alphaIsTransparency = false;
                foreach (var plat in new[] { "Standalone", "iPhone" })
                { var ps = mi.GetPlatformTextureSettings(plat); ps.overridden = true; ps.maxTextureSize = 4096; ps.textureCompression = TextureImporterCompression.CompressedHQ; if (plat == "iPhone") ps.format = TextureImporterFormat.ASTC_4x4; mi.SetPlatformTextureSettings(ps); }
                mi.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            var nmap = Map("Normal", true); var mmap = Map("Mask", false);
            mat.SetTexture("_BumpMap", nmap); mat.SetTexture("_OcclusionMap", mmap);
            EditorUtility.SetDirty(mat);
            string faceNote = InstallFace(sex, mesh, dirSrc, dir);
            var hipsNow = hips.localPosition;
            UnityEngine.Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            return $"[Hero1130Install] {sex}: {mesh.vertexCount} verts, {mesh.triangles.Length / 3} tris, {moved} joints placed (max move {maxMove * 1000:F0} mm at {far}), " +
                   $"max orientation error {maxAng:F2} deg ({angName}), hips {hipsNow} vs classic {classicHips}, bounds {nb} (classic {cb}){faceNote}";
        }
    }
}
#endif
