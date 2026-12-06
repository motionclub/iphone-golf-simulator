using System;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// BASIC HEROES 11-30: swaps the hero body for the Tripo male #6 / female #7 (Resources/Hero1130/<Sex>, built by Editor/Hero1130Install
    /// from work/heroes-swap-1130). On by default since 12-02; HERO_1130=0, or PlayerPrefs "hero_1130" = 0, or Force (tests) = the classic heroes.
    /// The new body has its own face and hands, so the classic-mesh chain (hand remake, arm transplant, finger rig, seam anatomy, face decals,
    /// hide lists) is skipped for it, and the classic kit is hidden (the bald base carries its painted tee/shorts until the garments land).
    /// The clips key the classic joint offsets: Hero1130Rest puts the new joints back after every clip sample (HeroFingerRig.Apply) and in LateUpdate.
    public static class Hero1130Body
    {
        public static bool? Force;
        /// DEFAULT ON 12-02 (Adnan: "install all"): the six heroes are the game's heroes. HERO_1130=0 (or PlayerPrefs "hero_1130" = 0) = classic.
        public static bool On => Force ?? (Environment.GetEnvironmentVariable("HERO_1130") is string e && e.Length > 0 ? e != "0" : PlayerPrefs.GetInt("hero_1130", 1) == 1);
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
            ApplyLook(skin, id);
            skin.SetVector("_FaceProj", proj); skin.SetFloat("_FaceMapOn", 1); if (float.TryParse(Environment.GetEnvironmentVariable("HERO_1130_FACE_DEBUG"), out var fdbg) && fdbg > 0) skin.SetFloat("_FaceDebug", fdbg);
            return true;
        }

        /// PORT 12-06 (work/char-quality-1205/port, Adnan "new faces skin ... put in the game fully"): the approved look-dev skin
        /// (Resources/Hero1130/<id>/Hero1130_<id>_Look.png + _Look.json from port/tools/port_hero.py): hair matte lobe, eye-zone /
        /// throat spec cut, per-hero highlight level, tint, roughness and scatter. HERO_1130_LOOK=0 = off.
        [Serializable] class LookData { public float specTintMix, scatterWeight, roughMult = 1, specLevel = .62f, hairSpec = .26f; public int rimAO; }
        static void ApplyLook(Material skin, string id)
        {
            if (!skin.HasProperty("_LookOn") || Environment.GetEnvironmentVariable("HERO_1130_LOOK") == "0") return;
            var tex = Resources.Load<Texture2D>($"Hero1130/{id}/Hero1130_{id}_Look");
            var js = Resources.Load<TextAsset>($"Hero1130/{id}/Hero1130_{id}_Look");
            if (!tex || !js) return;
            var d = JsonUtility.FromJson<LookData>(js.text);
            skin.SetTexture("_LookMap", tex);
            skin.SetVector("_LookParams", new Vector4(d.specTintMix, d.roughMult, d.hairSpec, d.rimAO));
            if (skin.HasProperty("_SkinSpecular")) skin.SetFloat("_SkinSpecular", skin.GetFloat("_SkinSpecular") * d.specLevel / .62f);
            if (skin.HasProperty("_SkinScatter")) skin.SetFloat("_SkinScatter", skin.GetFloat("_SkinScatter") * d.scatterWeight / .30f);
            skin.SetFloat("_LookOn", 1);
        }
        /// PORT 12-06: the real eyeballs (FBX parts Eye_L / Eye_R, weighted to Head) are worn with every outfit.
        public static bool IsEye(string part) => part != null && part.StartsWith("Eye_");

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> covered = new System.Collections.Generic.Dictionary<Mesh, Mesh>();

        /// SPORT OUTFITS 12-02 (work/sport-outfits-install-1202, Adnan "M1 and F1 all around", "install all"): each hero wears that sport's outfit
        /// in tennis, golf and bowling (Resources/Hero1130/<id>/Hero1130_<id>_<sport>_Outfit.json from Editor/Hero1130Install.InstallOutfits; the
        /// Top/Bottom meshes are shared per sex, Shoes/Socks are the hero's own kit pieces). Missing set = today's plain kit.
        /// Sport: ForceSport (tests) or env HERO_1130_SPORT (tennis|golf|bowling|kit); else the golf kit hero = golf, the bowling kit hero = bowling,
        /// a hero under a TennisActor (tennis match) = tennis, the local plaza hero (under HubPlayer) = the locker sport (HubPlayer already loads
        /// the golf / bowling kit prefab for those, so it lands here as tennis only for the tennis locker sport); everything else (remote / NPC
        /// plaza heroes, menu) keeps the plain kit. HERO_1130_OUTFITS=0 = the plain kit everywhere.
        public static string ForceSport;
        public static bool OutfitsOn => Environment.GetEnvironmentVariable("HERO_1130_OUTFITS") != "0";
        public static string Sport(MatchHeroLook hero)
        {
            var f = !string.IsNullOrEmpty(ForceSport) ? ForceSport : Environment.GetEnvironmentVariable("HERO_1130_SPORT");
            if (!string.IsNullOrEmpty(f)) return f == "kit" ? null : f.ToLowerInvariant();
            if (!hero) return null;
            if (hero.golfKit) return "golf";
            if (hero.kitSport == "Bowling") return "bowling";
            if (hero.GetComponentInParent<TennisActor>(true)) return "tennis";
            if (hero.GetComponentInParent<GolfArcade.Hub.HubPlayer>(true)) return "tennis";
            return null;
        }
        [Serializable] class OutfitData { public string sport; public string[] parts; public string shared; public string[] sharedParts; public int[] hidden; public int hiddenTris, bodyTris; public int[] tuckIdx; public float[] tuck; }
        /// ROUND 3 (rip pass): skin drawn under the cloth near its openings is pulled inward (OutfitData.tuck, mesh units along the bind
        /// normal; small at the coverage edge) so it stays under the cloth in a pose. HERO_1130_TUCK=0 = off.
        public static bool TuckOn = Environment.GetEnvironmentVariable("HERO_1130_TUCK") != "0";
        static OutfitData Outfit(string id, string sport)
        {
            if (string.IsNullOrEmpty(sport)) return null;
            var js = Resources.Load<TextAsset>($"Hero1130/{id}/Hero1130_{id}_{sport}_Outfit");
            return js ? JsonUtility.FromJson<OutfitData>(js.text) : null;
        }

        /// MENU FACES 12-02 (work/menu-lod-1202): an outfit's `hidden` list is body-vertex INDICES into the body it was installed on
        /// (Hero1130Install.InstallOutfits). The 21:33 body reinstall kept Blender's topology but Unity split the vertices differently
        /// (white_male 20599 -> 20164), and an outfit file from before it cut random triangles out of the new body: holes over the men's faces
        /// (the inside of the head and the visor trim showing through: dark blue / black / green blotches on the menu) and the skin under the
        /// women's dress left drawn (poking through it: a ragged, torn-looking top). So the list must prove it belongs to this body before
        /// it cuts anything: every index inside the mesh, and the triangle counts the installer wrote (bodyTris = all triangles, hiddenTris =
        /// those with all three corners hidden) found again on this mesh. A list that does not fit is not used: the hero wears the plain kit
        /// (as with a missing outfit) and the log says so, until the outfit is re-installed on the current body.
        static readonly System.Collections.Generic.Dictionary<(Mesh, string), string> outfitFit = new System.Collections.Generic.Dictionary<(Mesh, string), string>();
        static string Mismatch(Mesh mesh, OutfitData o)
        {
            if (o?.hidden == null || o.hidden.Length == 0) return null;
            if (!mesh.isReadable) return "body mesh not readable";
            int n = mesh.vertexCount; var hid = new bool[n];
            foreach (var i in o.hidden) { if (i < 0 || i >= n) return $"hidden vertex {i} is outside the body's {n} vertices"; hid[i] = true; }
            if (o.bodyTris <= 0) return null;   // a file without the install counts: the range check only
            int tris = 0, full = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s); tris += t.Length / 3;
                for (int k = 0; k + 2 < t.Length; k += 3) if (hid[t[k]] && hid[t[k + 1]] && hid[t[k + 2]]) full++;
            }
            if (tris != o.bodyTris || full != o.hiddenTris) return $"hidden triangles {full}/{tris} on this body, the install had {o.hiddenTris}/{o.bodyTris}";
            return null;
        }
        /// Null when `id`'s `sport` outfit fits `mesh` (or there is none); else why not (tests, Hero1130OutfitFitTests).
        public static string OutfitMismatch(Mesh mesh, string id, string sport) => mesh ? Mismatch(mesh, Outfit(id, sport)) : "no mesh";
        static bool OutfitFits(Mesh mesh, string id, OutfitData o)
        {
            var key = (mesh, id + "/" + o.sport);
            if (!outfitFit.TryGetValue(key, out var why))
            {
                why = Mismatch(mesh, o); outfitFit[key] = why;
                if (why != null) Debug.LogError($"[Hero1130] {id} {o.sport} outfit does not fit the installed body ({mesh.name}, {mesh.vertexCount} verts): {why}. Wearing the plain kit; re-install the outfit on this body.");
            }
            return why == null;
        }
        /// The sport this hero is dressed for (null = the plain kit), for tests and proof films.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, string> worn = new System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, string>();
        public static string Worn(MatchHeroLook look) => look && worn.TryGetValue(look, out var s) ? s : null;
        /// RIP AUDIT 12-02 (editor tests): which hero a look was built as, and its outfit's hidden / tucked body vertices.
        sealed class Built { public string id; public int[] hidden, tuckIdx; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, Built> built = new System.Runtime.CompilerServices.ConditionalWeakTable<MatchHeroLook, Built>();
        public static string IdOf(MatchHeroLook look) => look && built.TryGetValue(look, out var b) ? b.id : null;
        public static (int[] hidden, int[] tuckIdx) MasksOf(MatchHeroLook look) => look && built.TryGetValue(look, out var b) ? (b.hidden, b.tuckIdx) : (null, null);
        /// ROUND 3 quality pass: each shared outfit garment's construction maps (Resources/Hero1130/Outfits/<sex>/<..>_<part>_Normal / _Mask, baked
        /// by work/sport-outfits-install-1202/tools/bake_garment_maps.py on the garment's own unwrap). MatchHeroLook.ClothSurface takes them like the
        /// classic kit's construction maps. HERO_1130_GARMENT_MAPS=0 = off.
        static readonly System.Collections.Generic.Dictionary<Mesh, (Texture2D normal, Texture2D mask)> garmentMaps = new System.Collections.Generic.Dictionary<Mesh, (Texture2D, Texture2D)>();
        public static (Texture2D normal, Texture2D mask) MapsFor(Mesh m) => m && garmentMaps.TryGetValue(m, out var t) ? t : (null, null);
        static readonly System.Collections.Generic.Dictionary<(Mesh, string), Mesh> outfitCut = new System.Collections.Generic.Dictionary<(Mesh, string), Mesh>();
        /// The body without the skin under the outfit: every submesh's triangles whose three vertices are hidden are dropped (submesh 0 keeps the rest).
        static Mesh OutfitCut(Mesh mesh, string sport, int[] hidden, int[] tuckIdx = null, float[] tuck = null)
        {
            if (outfitCut.TryGetValue((mesh, sport), out var cut) && cut) return cut;
            var hid = new bool[mesh.vertexCount]; foreach (var i in hidden) if (i >= 0 && i < hid.Length) hid[i] = true;
            var keep = new System.Collections.Generic.List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int k = 0; k < t.Length; k += 3) if (!(hid[t[k]] && hid[t[k + 1]] && hid[t[k + 2]])) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
            }
            cut = UnityEngine.Object.Instantiate(mesh); cut.name = mesh.name + " (under " + sport + " outfit hidden)";
            if (TuckOn && tuckIdx != null && tuck != null && tuckIdx.Length == tuck.Length && tuck.Length > 0)
            {
                var v = cut.vertices; var nrm = cut.normals;
                for (int k = 0; k < tuckIdx.Length; k++) { int i = tuckIdx[k]; if (i >= 0 && i < v.Length && i < nrm.Length) v[i] -= nrm[i] * tuck[k]; }
                cut.vertices = v; cut.RecalculateBounds();
            }
            cut.SetTriangles(keep, 0, false);
            for (int s = 1; s < cut.subMeshCount; s++) cut.SetTriangles(new int[0], s, false);
            outfitCut[(mesh, sport)] = HeroMeshCache.Track(cut); return cut;
        }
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
            // ROUND 3: no sport = the plain kit as an outfit ("kit": re-weighted to the skin, its own hidden list + tuck); missing = the old kit path
            var outfit = OutfitsOn ? Outfit(sex, Sport(hero) ?? "kit") : null;
            if (outfit != null && !OutfitFits(mesh, sex, outfit)) outfit = null;   // a hidden list from another body: plain kit, never random holes
            worn.Remove(hero); if (outfit != null) worn.Add(hero, outfit.sport);
            built.Remove(hero); built.Add(hero, new Built { id = sex, hidden = outfit?.hidden, tuckIdx = outfit?.tuckIdx });
            if (Environment.GetEnvironmentVariable("HERO_1130_GARMENTS") != "0")
                foreach (var part in (outfit?.parts ?? data.parts ?? new string[0]).Where(p => !IsEye(p)).Concat((data.parts ?? new string[0]).Where(IsEye)))
                {
                    bool sharedPart = !IsEye(part) && outfit != null && outfit.sharedParts != null && Array.IndexOf(outfit.sharedParts, part) >= 0;
                    var gm = sharedPart ? Resources.Load<Mesh>($"{outfit.shared}_{part}_Mesh") : Resources.Load<Mesh>($"Hero1130/{sex}/Hero1130_{sex}_{part}_Mesh");
                    var gmat = sharedPart ? Resources.Load<Material>($"{outfit.shared}_{part}") : Resources.Load<Material>($"Hero1130/{sex}/Hero1130_{sex}_{part}");
                    if (!gm || !gmat) { Debug.LogError("[Hero1130] missing garment " + part); continue; }
                    if (sharedPart && !garmentMaps.ContainsKey(gm) && Environment.GetEnvironmentVariable("HERO_1130_GARMENT_MAPS") != "0")
                    {
                        var nm = Resources.Load<Texture2D>($"{outfit.shared}_{part}_Normal"); var mk = Resources.Load<Texture2D>($"{outfit.shared}_{part}_Mask");
                        if (nm && mk) garmentMaps[gm] = (nm, mk);
                    }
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
            if (list.Count > 0 && outfit != null && outfit.hidden != null && HideCovered)
            {
                body.sharedMesh = OutfitCut(mesh, outfit.sport, outfit.hidden, outfit.tuckIdx, outfit.tuck);
                Hero1130Lining.Add(body, mesh, outfit.sport, outfit.hidden, list, outfit.tuckIdx, outfit.tuck, hero.female);   // GARMENT LINING 12-04: the covered skin near an opening as the garment's inner layer (no see-through gap)
            }
            else if (list.Count > 0 && mesh.subMeshCount > 1 && HideCovered)
            {
                if (!covered.TryGetValue(mesh, out var cut) || !cut)
                {
                    cut = UnityEngine.Object.Instantiate(mesh); cut.name = mesh.name + " (under garments hidden)";
                    cut.SetTriangles(new int[0], 1, false); covered[mesh] = HeroMeshCache.Track(cut);
                }
                body.sharedMesh = cut;
            }
            var rest = hero.gameObject.GetComponent<Hero1130Rest>() ?? hero.gameObject.AddComponent<Hero1130Rest>();
            rest.Init(data.names.Select(n => map.TryGetValue(n, out var t) ? t : null).ToArray(), data.local, hipsT, data.hips - data.classicHips);
            rest.Restore();
            Debug.Log($"[Hero1130] {sex} body installed ({mesh.vertexCount} verts), {data.names.Length} joints at their own rest, garments [{string.Join(",", list.Select(g => g.Item1))}]{(outfit != null ? " (" + outfit.sport + " outfit)" : "")}, hips delta {(data.hips - data.classicHips) * 1000} mm");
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
