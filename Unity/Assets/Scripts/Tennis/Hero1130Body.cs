using System;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// BASIC HEROES 11-30: swaps the hero body for the Tripo male #6 / female #7 (Resources/Hero1130/<Sex>, built by Editor/Hero1130Install
    /// from work/heroes-swap-1130). Switch: env HERO_1130=1, or PlayerPrefs "hero_1130" = 1, or Force (tests). Off = the classic heroes.
    /// The new body has its own face and hands, so the classic-mesh chain (hand remake, arm transplant, finger rig, seam anatomy, face decals,
    /// hide lists) is skipped for it, and the classic kit is hidden (the bald base carries its painted tee/shorts until the garments land).
    /// The clips key the classic joint offsets: Hero1130Rest puts the new joints back after every clip sample (HeroFingerRig.Apply) and in LateUpdate.
    public static class Hero1130Body
    {
        public static bool? Force;
        public static bool On => Force ?? (Environment.GetEnvironmentVariable("HERO_1130") == "1" || PlayerPrefs.GetInt("hero_1130", 0) == 1);
        /// SIX HEROES 12-01 (work/heroes-swap-1130/six): which hero of each sex. ids white_male, black_male, hispanic_male, white_female, black_female,
        /// hispanic_female (Resources/Hero1130/<id>); "Male"/"Female" = the 11-30 male #6 / female #7 build. Pick: ForceId (tests), env
        /// HERO_1130_MALE / HERO_1130_FEMALE, PlayerPrefs "hero_1130_male" / "hero_1130_female"; default white_<sex>.
        public static string ForceId;
        public static readonly string[] Ids = { "white_male", "black_male", "hispanic_male", "white_female", "black_female", "hispanic_female" };
        public static string Id(bool female)
        {
            string sex = female ? "female" : "male";
            if (!string.IsNullOrEmpty(ForceId) && IsFemaleId(ForceId) == female) return ForceId;
            var e = Environment.GetEnvironmentVariable(female ? "HERO_1130_FEMALE" : "HERO_1130_MALE");
            if (!string.IsNullOrEmpty(e)) return e.Contains("_") || e == "Male" || e == "Female" ? e : e + "_" + sex;
            var p = PlayerPrefs.GetString("hero_1130_" + sex, "");
            return string.IsNullOrEmpty(p) ? "white_" + sex : p;
        }
        static bool IsFemaleId(string id) => id == "Female" || id.EndsWith("_female");

        [Serializable] class RigData { public string[] bones; public string[] names; public Vector3[] local; public Vector3 classicHips; public Vector3 hips; public string[] parts; }
        /// The new garments per hero (Top, Bottom, Socks, Shoes from work/basic-heroes-1130/garments), for MatchHeroLook's kit tint roles.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, System.Collections.Generic.List<(string part, SkinnedMeshRenderer r)>> garments =
            new System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, System.Collections.Generic.List<(string, SkinnedMeshRenderer)>>();
        public static System.Collections.Generic.List<(string part, SkinnedMeshRenderer r)> Garments(MatchHeroLook look) =>
            look && garments.TryGetValue(look, out var l) ? l : new System.Collections.Generic.List<(string, SkinnedMeshRenderer)>();

        /// SKIN PASS 12-01 A/B: false keeps the under-garment skin (submesh 1) drawn. HERO_1130_HIDE=0.
        public static bool HideCovered = Environment.GetEnvironmentVariable("HERO_1130_HIDE") != "0";
        /// MALE FACES 12-01 (work/hero-faces-1201): the hero's face map (Resources/Hero1130/<id>/Hero1130_<id>_FaceMap / _FaceDetail / _Face.json,
        /// written by Hero1130Install from the face painter) on the HeroFaceSkin material. HERO_1130_FACE=0 = off (the UV0 albedo only).
        [Serializable] class FaceData { public Vector3 center, right, up, forward; public Vector4 proj; public float residualMm, unit; }
        public static bool ApplyFace(Material skin, bool female)
        {
            if (!skin || !skin.HasProperty("_FaceMapOn") || Environment.GetEnvironmentVariable("HERO_1130_FACE") == "0") return false;
            string id = Id(female);
            var map = Resources.Load<Texture2D>($"Hero1130/{id}/Hero1130_{id}_FaceMap");
            var det = Resources.Load<Texture2D>($"Hero1130/{id}/Hero1130_{id}_FaceDetail");
            var js = Resources.Load<TextAsset>($"Hero1130/{id}/Hero1130_{id}_Face");
            if (!map || !det || !js) return false;
            var f = JsonUtility.FromJson<FaceData>(js.text);
            skin.SetTexture("_FaceMap", map); skin.SetTexture("_FaceDetail", det);
            skin.SetVector("_FaceCenter", new Vector4(f.center.x, f.center.y, f.center.z, f.unit));   // w = mesh units per metre (0 on old maps)
            skin.SetVector("_FaceAxisR", f.right); skin.SetVector("_FaceAxisU", f.up); skin.SetVector("_FaceAxisF", f.forward);
            var proj = f.proj;
            if (float.TryParse(Environment.GetEnvironmentVariable("HERO_1130_FACE_NORMAL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ns)) proj.w = ns;
            // MALE FACES 12-01 burgundy fix: the men's shadow edge keeps the skin hue (HERO_SCATTER_NEUTRAL=0..1 overrides; women unchanged)
            if (skin.HasProperty("_ScatterNeutral")) skin.SetFloat("_ScatterNeutral", float.TryParse(Environment.GetEnvironmentVariable("HERO_SCATTER_NEUTRAL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sn) ? sn : female ? 0f : 1f);
            // men only (burgundy fix 12-01): the scene grade pushed the men's skin saturation up (black_male albedo .57 -> .74 lit, .81-.88 in the
            // mid-tones and shade: a burgundy face); a little less chroma going in keeps the rendered skin brown. HERO_MALE_SAT overrides.
            if (!female && skin.HasProperty("_Saturation"))
                skin.SetFloat("_Saturation", float.TryParse(Environment.GetEnvironmentVariable("HERO_MALE_SAT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : id.StartsWith("black") ? .80f : id.StartsWith("hispanic") ? .90f : .94f);   // per hero: the darker the tone, the more the grade pushed it
            skin.SetVector("_FaceProj", proj); skin.SetFloat("_FaceMapOn", 1); if (float.TryParse(Environment.GetEnvironmentVariable("HERO_1130_FACE_DEBUG"), out var fdbg) && fdbg > 0) skin.SetFloat("_FaceDebug", fdbg);
            return true;
        }

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> covered = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
        public static bool Apply(MatchHeroLook hero)
        {
            if (!On || !hero || !hero.body) return false;
            string sex = Id(hero.female);
            var mesh = Resources.Load<Mesh>($"Hero1130/{sex}/Hero1130_{sex}_Mesh");
            var json = Resources.Load<TextAsset>($"Hero1130/{sex}/Hero1130_{sex}_Rig");
            var mat = Resources.Load<Material>($"Hero1130/{sex}/Hero1130_{sex}");
            if (!mesh || !json || !mat) { Debug.LogError("[Hero1130] missing resources for " + sex); return false; }
            var data = JsonUtility.FromJson<RigData>(json.text);
            var map = hero.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            var missing = data.bones.Where(n => !map.ContainsKey(n)).ToArray();
            if (missing.Length > 0) { Debug.LogError("[Hero1130] rig mismatch, missing " + string.Join(",", missing)); return false; }
            var body = hero.body;
            body.sharedMesh = mesh;
            body.bones = data.bones.Select(n => map[n]).ToArray();
            if (map.TryGetValue("Hips", out var hipsT)) body.rootBone = hipsT;
            body.localBounds = new Bounds(mesh.bounds.center, mesh.bounds.size * 1.6f);
            var own = new Material(mat) { name = mat.name + " (hero)" };
            body.sharedMaterials = Enumerable.Repeat(own, Mathf.Max(1, mesh.subMeshCount)).ToArray();
            body.updateWhenOffscreen = true;
            if (hero.face) { hero.face.enabled = false; hero.face.gameObject.SetActive(false); }
            hero.face = null;
            if (hero.kit != null) foreach (var r in hero.kit) if (r) r.gameObject.SetActive(false);
            hero.kit = new SkinnedMeshRenderer[0]; hero.kitV2 = false;
            var list = new System.Collections.Generic.List<(string, SkinnedMeshRenderer)>();
            if (Environment.GetEnvironmentVariable("HERO_1130_GARMENTS") != "0")
                foreach (var part in data.parts ?? new string[0])
                {
                    var gm = Resources.Load<Mesh>($"Hero1130/{sex}/Hero1130_{sex}_{part}_Mesh");
                    var gmat = Resources.Load<Material>($"Hero1130/{sex}/Hero1130_{sex}_{part}");
                    if (!gm || !gmat) { Debug.LogError("[Hero1130] missing garment " + part); continue; }
                    var node = new GameObject("Hero1130_" + part); node.transform.SetParent(body.transform.parent, false);
                    node.transform.localPosition = body.transform.localPosition; node.transform.localRotation = body.transform.localRotation; node.transform.localScale = body.transform.localScale;
                    node.layer = body.gameObject.layer;
                    var r = node.AddComponent<SkinnedMeshRenderer>();
                    r.sharedMesh = gm; r.bones = body.bones; r.rootBone = body.rootBone; r.localBounds = body.localBounds; r.updateWhenOffscreen = true; r.quality = SkinQuality.Bone4;
                    r.sharedMaterial = new Material(gmat) { name = gmat.name + " (hero)" };
                    r.shadowCastingMode = body.shadowCastingMode;
                    list.Add((part, r));
                }
            garments.Remove(hero); garments.Add(hero, list);
            // submesh 1 = body skin fully under the garments (work/heroes-swap-1130 build_rig): not drawn while they are worn (no poke-through)
            if (list.Count > 0 && mesh.subMeshCount > 1 && HideCovered)
            {
                if (!covered.TryGetValue(mesh, out var cut))
                {
                    cut = UnityEngine.Object.Instantiate(mesh); cut.name = mesh.name + " (under garments hidden)";
                    cut.SetTriangles(new int[0], 1, false); covered[mesh] = cut;
                }
                body.sharedMesh = cut;
            }
            var rest = hero.gameObject.GetComponent<Hero1130Rest>() ?? hero.gameObject.AddComponent<Hero1130Rest>();
            rest.Init(data.names.Select(n => map.TryGetValue(n, out var t) ? t : null).ToArray(), data.local, hipsT, data.hips - data.classicHips);
            rest.Restore();
            Debug.Log($"[Hero1130] {sex} body installed ({mesh.vertexCount} verts), {data.names.Length} joints at their own rest, garments [{string.Join(",", list.Select(g => g.Item1))}], hips delta {(data.hips - data.classicHips) * 1000} mm");
            return true;
        }
    }

    /// Restores the new hero's own joint offsets (the classic clips key the classic ones). Hips get the rest difference on top of the clip,
    /// once per fresh sample (a hips value this component wrote itself is not offset again).
    [DefaultExecutionOrder(-450), DisallowMultipleComponent]
    public sealed class Hero1130Rest : MonoBehaviour
    {
        Transform[] bones; Vector3[] local; Transform hips; Vector3 hipsDelta, lastHips; bool wrote;
        public void Init(Transform[] b, Vector3[] l, Transform h, Vector3 d) { bones = b; local = l; hips = h; hipsDelta = d; wrote = false; }
        public void Restore()
        {
            if (bones == null) return;
            for (int i = 0; i < bones.Length; i++) if (bones[i]) bones[i].localPosition = local[i];
            if (hips)
            {
                var p = hips.localPosition;
                if (!wrote || (p - lastHips).sqrMagnitude > 1e-12f) { p += hipsDelta; hips.localPosition = p; lastHips = p; wrote = true; }
            }
        }
        /// GOLF ADDRESS 12-01: the driver has finished its own pass over this sample (GolferView: the pose blend into the address, the post-shot
        /// steps move the hips after the clip and this hook). The hips as they are now count as written, so LateUpdate does not take that move
        /// for a fresh clip sample and add the rest offset a second time (the male golfer's hips sat ~6 cm off for the length of every blend
        /// into the address and jumped back when it ended).
        public void Keep() { if (hips) { lastHips = hips.localPosition; wrote = true; } }
        void LateUpdate() => Restore();
    }
}
