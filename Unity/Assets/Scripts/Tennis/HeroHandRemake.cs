using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// THE REMADE HANDS (2026-11-23, Adnan: "Yes, build them" — the hand remake reference, ArtDir/hero/hand-remake-reference-2026-11-23).
    /// Both heroes' hands are replaced at load by the reference sculpt of their sex (the RELAXED sculpt, taken to about 4,900 triangles and
    /// weighted to an anatomical hand skeleton in Blender: work/hand-remake-1123/build_hand.py -> Resources/Tennis/Hands/HeroHand_*.json,
    /// a right hand, mirrored for the left).
    /// Fitting it to a hero:
    ///   - the palm is the best affine fit of the sculpt's wrist and four knuckles onto the hero's (kept the hero's palm-size thick);
    ///   - each finger bone is posed onto the hero's bone (its joint, its direction, its length; the twist carried from the bone before),
    ///     so the hand comes out in the hero's bind pose (the racket-ready curl) and bends about the hero's own joints;
    ///   - the thumb's metacarpal starts where the palm puts the sculpt's thumb root and reaches the hero's thumb knuckle (the rigs' thumb
    ///     roots are not anatomical: his sits beside the index knuckle), so the thumb web stays continuous;
    ///   - what the palm and the knuckles still disagree on is smoothed over the palm.
    /// The hero's own hand (everything of the arm past a plane 12 mm above the wrist) is dropped; its vertices stay (every index kept
    /// elsewhere is still valid) and sit on the new surface; the new hand is appended and closed onto the forearm with a strip.
    /// Texture coordinates come from projecting onto the old hand's surface. HERO_HAND_REMAKE=0 (Editor) switches it off.
    public static class HeroHandRemake
    {
        [Serializable] sealed class Data { public string sex, pose, side; public float cut; public string[] bones, jointNames; public float[] joints, v, n, ww; public int[] t, wi; }
        static readonly Dictionary<Mesh, Mesh> cache = new Dictionary<Mesh, Mesh>();
        /// Remade body mesh name -> the bones whose joints it moved (HeroFingerRig re-places them every frame).
        public static readonly Dictionary<string, HashSet<string>> Moved = new Dictionary<string, HashSet<string>>();
        public static bool Rebind
        {
            get
            {
#if UNITY_EDITOR
                return Environment.GetEnvironmentVariable("HERO_HAND_REBIND") != "0";
#else
                return true;
#endif
            }
        }
        public static bool AnatomicalThumb
        {
            get
            {
#if UNITY_EDITOR
                return Environment.GetEnvironmentVariable("HERO_THUMB_ANATOMICAL") != "0";
#else
                return true;
#endif
            }
        }
        static readonly Dictionary<bool, Data> data = new Dictionary<bool, Data>();
        public static int SmoothSteps = 30;
        public static float Radial = 1f;
        /// How far past the cut (metres, at the hero's palm size) the new wrist eases from the forearm's width into its own.
        public static float Feather = .045f, Gap = .0015f, CutOffset = -.032f;   // (11-24: the cut sits above the old wrist bulge, so the sculpt supplies the whole wrist)
        /// Half-width (metres at the hero's palm size) of the zone either side of the cut where shape, weights and normals are blended as one surface.
        public static float SeamZone = .06f;
        /// The natural taper: how far above the cut it starts (metres at the hero's palm size), and how strongly the section follows it.
        public static float TaperAbove = .06f, TaperStrength = .85f;
        public static int SeamSteps = 14;
        public static bool FillHoles = false;
        public static bool FlattenCut = false;
        public static float WeightZoneShare = .4f;
        public static bool BandCopies = false;
        /// The forearm's girth toward the wrist against the authored one (his / hers, after the 11-23 forearm on her).
        public static float ForearmSlimMale = .88f, ForearmSlimFemale = .74f;
        public static int NormalSteps = 6; public static float NormalZone = .012f;
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };

        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                if (float.TryParse(Environment.GetEnvironmentVariable("HERO_FOREARM_SLIM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fs)) { ForearmSlimMale = fs; ForearmSlimFemale = fs; }
                if (float.TryParse(Environment.GetEnvironmentVariable("HERO_TAPER_ABOVE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ta)) TaperAbove = ta;
                if (float.TryParse(Environment.GetEnvironmentVariable("HERO_SEAM_FEATHER"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sf)) Feather = sf;
                if (int.TryParse(Environment.GetEnvironmentVariable("HERO_SEAM_STEPS"), out var ss)) SeamSteps = ss;
                if (float.TryParse(Environment.GetEnvironmentVariable("HERO_SEAM_ZONE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sz)) SeamZone = sz;
                if (float.TryParse(Environment.GetEnvironmentVariable("HERO_HAND_RADIAL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r)) Radial = r;
                return Environment.GetEnvironmentVariable("HERO_HAND_REMAKE") != "0";
#else
                return true;
#endif
            }
        }

        static Data Load(bool female)
        {
            if (data.TryGetValue(female, out var d)) return d;
            var ta = Resources.Load<TextAsset>("Tennis/Hands/HeroHand_" + (female ? "Female" : "Male"));
            d = ta ? JsonUtility.FromJson<Data>(ta.text) : null; data[female] = d; return d;
        }

        public static Mesh Prepare(SkinnedMeshRenderer body, bool female)
        {
            var src = body ? body.sharedMesh : null;
            if (!Enabled || !src || !src.isReadable || src.name.Contains("(hand remake)")) return src;
            if (cache.TryGetValue(src, out var ready) && ready) return ready;
            var d = Load(female); if (d == null || d.v == null) { Debug.LogWarning("[HeroHandRemake] no hand data"); return src; }
            try
            {
                var t0 = Time.realtimeSinceStartup; var made = Build(body, src, d, female);
                if (made) { cache[src] = made; Debug.Log($"[HeroHandRemake] {(female ? "female" : "male")} built in {(Time.realtimeSinceStartup - t0) * 1000:0} ms"); }
                return made ? made : src;
            }
            catch (Exception e) { Debug.LogException(e); return src; }
        }

        static Mesh Build(SkinnedMeshRenderer body, Mesh src, Data d, bool female)
        {
            var bones = body.bones; var bind = src.bindposes; var moved = new HashSet<string>();
            var index = new Dictionary<string, int>(); for (int i = 0; i < bones.Length; i++) if (bones[i] && !index.ContainsKey(bones[i].name)) index[bones[i].name] = i;
            bool Has(string n) => index.TryGetValue(n, out var i) && i < bind.Length;
            Vector3 H(string n) => bind[index[n]].inverse.GetColumn(3);
            Vector3[] V0 = src.vertices, N0 = src.normals; BoneWeight[] W0 = src.boneWeights; int n0 = V0.Length;
            if (W0.Length != n0) return null;
            var newV = new List<Vector3>(V0); var newN = new List<Vector3>(N0 != null && N0.Length == n0 ? N0 : new Vector3[n0]); var newW = new List<BoneWeight>(W0);
            var tris = new List<int>[src.subMeshCount]; for (int s = 0; s < tris.Length; s++) tris[s] = new List<int>(src.GetTriangles(s));
            var appended = new List<(int sub, int a, int b, int c)>();
            var proj = new List<(int a, int b, int c, Vector3 w)>();
            int dv = d.v.Length / 3, added = 0, dropped = 0;
            var log = new System.Text.StringBuilder();
            Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
            (Vector3Int, Vector3Int) EK(Vector3 a, Vector3 b) { var ka = K(a); var kb = K(b); return ka.x < kb.x || ka.x == kb.x && (ka.y < kb.y || ka.y == kb.y && ka.z <= kb.z) ? (ka, kb) : (kb, ka); }

            foreach (var side in new[] { "Left", "Right" })
            {
                string Sd(string n) => side + n;
                if (!Has(Sd("LowerArm")) || !Has(Sd("Hand")) || Fingers.Any(f => !Has(Sd(f + "Proximal")))) continue;
                // SLIMMER FOREARMS (11-24, Adnan: "forearms look way too fat"): measured from elbow to wrist, his forearm is about as wide as
                // his palm and hers (his forearm, carried onto her on 11-23) ~40 % wider than her own was. Each forearm point's distance from the
                // forearm's centre line (slice centroids) is scaled toward ForearmSlim, eased in from the elbow (which keeps meeting the upper
                // arm) and weighted by the point's forearm weight. HERO_FOREARM_SLIM=1 (Editor) leaves them.
                {
                    float k = female ? ForearmSlimFemale : ForearmSlimMale;
                    if (k < .999f)
                    {
                        Vector3 e0 = H(Sd("LowerArm")), w0 = H(Sd("Hand")); var dir = (w0 - e0).normalized; float len = (w0 - e0).magnitude; int lo = index[Sd("LowerArm")];
                        float WL(BoneWeight w) => (w.boneIndex0 == lo ? w.weight0 : 0) + (w.boneIndex1 == lo ? w.weight1 : 0) + (w.boneIndex2 == lo ? w.weight2 : 0) + (w.boneIndex3 == lo ? w.weight3 : 0);
                        var csum = new Vector3[12]; var cnum = new int[12];
                        for (int v = 0; v < newV.Count; v++)
                        {
                            if (WL(newW[v]) < .5f) continue; var q = newV[v] - e0; float u = Vector3.Dot(q, dir) / len; if (u < 0 || u > 1.1f) continue;
                            if (Vector3.ProjectOnPlane(q, dir).magnitude > .09f) continue; int b = Mathf.Clamp((int)(u * 10), 0, 11); csum[b] += newV[v]; cnum[b]++;
                        }
                        Vector3 Ctr(float u)
                        {
                            float x = Mathf.Clamp(u * 10, 0, 11); int b0 = Mathf.FloorToInt(x), b1 = Mathf.Min(11, b0 + 1);
                            Vector3 C(int b) { if (cnum[b] > 0) return csum[b] / cnum[b]; for (int d2 = 1; d2 < 12; d2++) { if (b - d2 >= 0 && cnum[b - d2] > 0) return csum[b - d2] / cnum[b - d2]; if (b + d2 < 12 && cnum[b + d2] > 0) return csum[b + d2] / cnum[b + d2]; } return e0 + dir * len * u; }
                            var c = Vector3.Lerp(C(b0), C(b1), x - b0); return c - dir * Vector3.Dot(c - (e0 + dir * len * u), dir);
                        }
                        int slimmed = 0;
                        for (int v = 0; v < newV.Count; v++)
                        {
                            float wl = WL(newW[v]); if (wl <= 0) continue; var q = newV[v] - e0; float u = Vector3.Dot(q, dir) / len; if (u < -.05f || u > 1.15f) continue;
                            var c = Ctr(u); var radial = Vector3.ProjectOnPlane(newV[v] - c, dir); if (radial.magnitude > .09f) continue;
                            float s = Mathf.Lerp(1, k, Mathf.SmoothStep(0, 1, Mathf.Clamp01(u / .35f))); s = Mathf.Lerp(1, s, Mathf.Clamp01(wl * 1.5f));
                            newV[v] += radial * (s - 1); slimmed++;
                        }
                        log.Append($"{side}: forearm slimmed x{k:0.00} ({slimmed} points); ");
                    }
                }
                bool mirror = side != d.side;
                // ---- the sculpt for this side
                var dV = new Vector3[dv]; var dN = new Vector3[dv];
                for (int i = 0; i < dv; i++) { dV[i] = new Vector3(mirror ? -d.v[3 * i] : d.v[3 * i], d.v[3 * i + 1], d.v[3 * i + 2]); dN[i] = new Vector3(mirror ? -d.n[3 * i] : d.n[3 * i], d.n[3 * i + 1], d.n[3 * i + 2]); }
                var dT = (int[])d.t.Clone(); if (mirror) for (int i = 0; i < dT.Length; i += 3) { var x = dT[i + 1]; dT[i + 1] = dT[i + 2]; dT[i + 2] = x; }
                var J = new Dictionary<string, Vector3>();
                for (int i = 0; i < d.jointNames.Length; i++) J[d.jointNames[i]] = new Vector3(mirror ? -d.joints[3 * i] : d.joints[3 * i], d.joints[3 * i + 1], d.joints[3 * i + 2]);

                // ---- frames and the palm fit
                Vector3 hW = H(Sd("Hand")), hE = H(Sd("LowerArm")), hMid = H(Sd("MiddleProximal")), hAcr = H(Sd("IndexProximal")) - H(Sd("LittleProximal"));
                Vector3 jW = J["Hand"], jMid = J["MiddleProximal"], jAcr = J["IndexProximal"] - J["LittleProximal"];
                Quaternion Frame(Vector3 f, Vector3 a) => Quaternion.LookRotation(f, Vector3.ProjectOnPlane(a, f));
                var rHand = Frame(hMid - hW, hAcr) * Quaternion.Inverse(Frame(jMid - jW, jAcr));
                float kr = (hMid - hW).magnitude / Mathf.Max(1e-5f, (jMid - jW).magnitude) * Radial;
                Matrix4x4 A;
                {
                    var hp = new List<Vector3> { jW }; var hq = new List<Vector3> { hW };
                    foreach (var f in Fingers) { hp.Add(J[f + "Proximal"]); hq.Add(H(Sd(f + "Proximal"))); }
                    Vector3 jn = Vector3.Cross(jMid - jW, jAcr).normalized, hn = Vector3.Cross(hMid - hW, hAcr).normalized;
                    foreach (var (pj, ph) in new[] { (jW, hW), (jMid, hMid) }) { hp.Add(pj + jn * .02f); hq.Add(ph + hn * .02f * kr); hp.Add(pj - jn * .02f); hq.Add(ph - hn * .02f * kr); }
                    A = Fit(hp, hq);
                    float err = 0; for (int k = 0; k < hp.Count; k++) err = Mathf.Max(err, (A.MultiplyPoint3x4(hp[k]) - hq[k]).magnitude);
                    log.Append($"{side}: palm fit worst {err * 1000:0.0} mm, size x{kr:0.00}; ");
                }
                Matrix4x4 Lin(Quaternion r, Vector3 dir, float ka, float krr)
                {
                    var S = Matrix4x4.identity;
                    for (int a = 0; a < 3; a++) for (int c = 0; c < 3; c++) S[a, c] = (a == c ? krr : 0) + (ka - krr) * dir[a] * dir[c];
                    return Matrix4x4.Rotate(r) * S;
                }
                Matrix4x4 Place(Vector3 to, Matrix4x4 lin, Vector3 from) => Matrix4x4.Translate(to) * lin * Matrix4x4.Translate(-from);
                // the hero's end bone's direction at bind: its parent's bone axis (in the parent's own space) carried by its own bind rotation
                Vector3 EndDir(string parent, string end)
                {
                    var axisLocal = bind[index[parent]].MultiplyVector(H(end) - H(parent)).normalized;
                    return bind[index[end]].inverse.MultiplyVector(axisLocal).normalized;
                }
                var map = new Dictionary<string, Matrix4x4> { ["Hand"] = A, ["LowerArm"] = A };
                var rebind = new Dictionary<string, (Vector3 joint, Quaternion q)>();
                foreach (var f in Fingers)
                {
                    var rP = rHand;
                    string[] seg = { "Proximal", "Intermediate", "Distal" };
                    for (int j = 0; j < 3; j++)
                    {
                        string b = f + seg[j]; if (!Has(Sd(b)) || !J.ContainsKey(b)) break;
                        Vector3 jHead = J[b], jEnd = j < 2 ? J[f + seg[j + 1]] : J[f + "Tip"], jD = jEnd - jHead;
                        Vector3 hHead = H(Sd(b)), hD; float ka;
                        if (j < 2 && Has(Sd(f + seg[j + 1]))) { hD = H(Sd(f + seg[j + 1])) - hHead; ka = hD.magnitude / Mathf.Max(1e-5f, jD.magnitude); }
                        else { hD = EndDir(Sd(f + seg[j - 1]), Sd(b)); ka = kr; }
                        var rB = Quaternion.FromToRotation(rP * jD, hD) * rP;
                        map[b] = Place(hHead, Lin(rB, jD.normalized, Mathf.Clamp(ka, .6f, 1.5f), kr), jHead);
                        rebind[b] = (jHead, rHand * Quaternion.Inverse(rB));
                        rP = rB;
                    }
                }
                // ANATOMICAL THUMB (11-23, Adnan: "fix the thumbs, they should not be attached like they are webbed"): both rigs put the thumb's
                // first knuckle at the index knuckle's height (his 98 mm, her 88 mm from the wrist; a hand's is about 60), so the thumb's base
                // was stretched up the side of the index into a web. Its three joints now sit where the sculpt's are: the root where the palm
                // fit puts it, each bone the sculpt's length along the rig's own bind direction (so every clip bends it by the same angles).
                // The new bind poses go with the mesh; HeroFingerRig re-places the joints after each driver's clips (they key the old ones).
                if (AnatomicalThumb && Has(Sd("ThumbProximal")) && Has(Sd("ThumbIntermediate")) && Has(Sd("ThumbDistal")))
                {
                    Vector3 o0 = H(Sd("ThumbProximal")), o1 = H(Sd("ThumbIntermediate")), o2 = H(Sd("ThumbDistal"));
                    Vector3 p0 = A.MultiplyPoint3x4(J["ThumbProximal"]);
                    Vector3 p1 = p0 + (o1 - o0).normalized * (J["ThumbIntermediate"] - J["ThumbProximal"]).magnitude * kr;
                    Vector3 p2 = p1 + (o2 - o1).normalized * (J["ThumbDistal"] - J["ThumbIntermediate"]).magnitude * kr;
                    foreach (var (b, to) in new[] { ("ThumbProximal", p0), ("ThumbIntermediate", p1), ("ThumbDistal", p2) })
                    { int bi = index[Sd(b)]; var dlt = to - H(Sd(b)); bind[bi] = bind[bi] * Matrix4x4.Translate(-dlt); moved.Add(Sd(b)); }
                    log.Append($"thumb joints moved {(p0 - o0).magnitude * 1000:0}/{(p1 - o1).magnitude * 1000:0}/{(p2 - o2).magnitude * 1000:0} mm; ");
                }
                // thumb: the metacarpal from where the palm puts the sculpt's thumb root to the hero's thumb knuckle, then the hero's joints
                if (Has(Sd("ThumbIntermediate")) && Has(Sd("ThumbDistal")))
                {
                    Vector3 root = A.MultiplyPoint3x4(J["ThumbProximal"]), jD0 = J["ThumbIntermediate"] - J["ThumbProximal"], hD0 = H(Sd("ThumbIntermediate")) - root;
                    var r0 = Quaternion.FromToRotation(rHand * jD0, hD0) * rHand;
                    map["ThumbProximal"] = Place(root, Lin(r0, jD0.normalized, Mathf.Clamp(hD0.magnitude / jD0.magnitude, .5f, 1.8f), kr), J["ThumbProximal"]);
                    rebind["ThumbProximal"] = (J["ThumbProximal"], rHand * Quaternion.Inverse(r0));
                    Vector3 jD1 = J["ThumbDistal"] - J["ThumbIntermediate"], hD1 = H(Sd("ThumbDistal")) - H(Sd("ThumbIntermediate"));
                    var r1 = Quaternion.FromToRotation(r0 * jD1, hD1) * r0;
                    map["ThumbIntermediate"] = Place(H(Sd("ThumbIntermediate")), Lin(r1, jD1.normalized, Mathf.Clamp(hD1.magnitude / jD1.magnitude, .6f, 1.5f), kr), J["ThumbIntermediate"]);
                    rebind["ThumbIntermediate"] = (J["ThumbIntermediate"], rHand * Quaternion.Inverse(r1));
                    Vector3 jD2 = J["ThumbTip"] - J["ThumbDistal"], hD2 = EndDir(Sd("ThumbIntermediate"), Sd("ThumbDistal"));
                    var r2 = Quaternion.FromToRotation(r1 * jD2, hD2) * r1;
                    map["ThumbDistal"] = Place(H(Sd("ThumbDistal")), Lin(r2, jD2.normalized, kr, kr), J["ThumbDistal"]);
                    rebind["ThumbDistal"] = (J["ThumbDistal"], rHand * Quaternion.Inverse(r2));
                    log.Append($"thumb root {(root - H(Sd("ThumbProximal"))).magnitude * 1000:0} mm from the rig's; ");
                }
                // REBIND (11-24, Adnan: "pinkie and ring finger in between looks a bit webbed, thumb and pointer finger in between looks
                // fucked up"): the rigs are bound in the racket grip's curl, and the relaxed sculpt was bent into that curl at load, so every
                // open or relaxed pose had to un-bend it and stretched the skin between the fingers and at the thumb's base into webs.
                // Now the sculpt is placed by the palm fit alone (unbent) and each finger and thumb bone gets a new bind pose ON the sculpt's
                // own joint, turned to the sculpt's direction: the bones' rest is the sculpt's relaxed hand. Clips set the same rotations as
                // before, so the grip curls exactly as it did; relaxed and open hands are now close to the clean sculpt. HeroFingerRig puts
                // the joints where the new bind poses say (the clips key the old positions). HERO_HAND_REBIND=0 (Editor) bends it at load as before.
                if (Rebind)
                {
                    foreach (var kv in rebind)
                    {
                        string b = Sd(kv.Key); if (!Has(b)) continue; int bi = index[b];
                        var head = H(b); var to = A.MultiplyPoint3x4(kv.Value.joint);
                        var world = bind[bi].inverse;
                        var virt = Matrix4x4.Translate(to) * Matrix4x4.Rotate(kv.Value.q) * Matrix4x4.Translate(-head) * world;
                        bind[bi] = virt.inverse; moved.Add(b); map[kv.Key] = A;
                    }
                    log.Append($"rebound {rebind.Count} finger bones; ");
                }
                var mapN = map.ToDictionary(q => q.Key, q => q.Value.inverse.transpose);

                // ---- the hero's hand: arm-region triangles past the cut plane
                Vector3 fore = (hW - hE).normalized, planeP = hW + fore * (CutOffset * kr);
                bool Arm(BoneWeight w)
                {
                    float s = 0;
                    void Add(int i, float x) { if (x > 0 && i >= 0 && i < bones.Length && bones[i] && bones[i].name.StartsWith(side) && (bones[i].name == Sd("LowerArm") || bones[i].name == Sd("Hand") || bones[i].name.Contains("Thumb") || Fingers.Any(f => bones[i].name.Contains(f)))) s += x; }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    return s >= .5f;
                }
                int cur = newV.Count; var inR = new bool[cur]; var arm = new bool[cur];
                for (int v = 0; v < cur; v++) { arm[v] = Arm(newW[v]); inR[v] = Vector3.Dot(newV[v] - planeP, fore) > 0 && arm[v]; }
                // (11-24 v4) the forearm is CUT along the plane: a triangle across it is split and its near part kept, with new vertices
                // exactly on the plane (their texture, weights and normals interpolated along the edge), so the forearm ends in a clean
                // ring instead of a sawtooth of whole triangles (the jagged crown that made the hand look separate)
                var rt = new List<int>(); var subCount = new int[tris.Length];
                var cutEdges = new List<(Vector3Int, Vector3Int)>(); var cutRep = new Dictionary<Vector3Int, int>(); var onEdge = new Dictionary<(int, int), int>();
                float Tp(int v) => Vector3.Dot(newV[v] - planeP, fore);
                int Cut(int x, int y)
                {
                    var key = x < y ? (x, y) : (y, x); if (onEdge.TryGetValue(key, out var nv)) return nv;
                    float tx = Tp(x), ty = Tp(y), u = Mathf.Clamp01(tx / (tx - ty));
                    nv = newV.Count; newV.Add(Vector3.Lerp(newV[x], newV[y], u)); newN.Add(Vector3.Slerp(newN[x], newN[y], u).normalized);
                    var dw = new Dictionary<int, float>();
                    void Acc(BoneWeight w, float f) { void A1(int i, float q) { if (q > 0) { dw.TryGetValue(i, out var z); dw[i] = z + q * f; } } A1(w.boneIndex0, w.weight0); A1(w.boneIndex1, w.weight1); A1(w.boneIndex2, w.weight2); A1(w.boneIndex3, w.weight3); }
                    Acc(newW[x], 1 - u); Acc(newW[y], u);
                    var top = dw.OrderByDescending(q => q.Value).Take(4).ToArray(); float sm = top.Sum(q => q.Value); var o = new BoneWeight();
                    if (top.Length > 0) { o.boneIndex0 = top[0].Key; o.weight0 = top[0].Value / sm; }
                    if (top.Length > 1) { o.boneIndex1 = top[1].Key; o.weight1 = top[1].Value / sm; }
                    if (top.Length > 2) { o.boneIndex2 = top[2].Key; o.weight2 = top[2].Value / sm; }
                    if (top.Length > 3) { o.boneIndex3 = top[3].Key; o.weight3 = top[3].Value / sm; }
                    newW.Add(o); proj.Add((x, y, x, new Vector3(1 - u, u, 0)));
                    onEdge[key] = nv; cutRep[K(newV[nv])] = nv; return nv;
                }
                for (int s = 0; s < tris.Length; s++)
                {
                    var t = tris[s]; var keep = new List<int>(t.Count);
                    for (int i = 0; i < t.Count; i += 3)
                    {
                        int a = t[i], b = t[i + 1], c = t[i + 2];
                        bool armTri = a < cur && b < cur && c < cur && (arm[a] || arm[b] || arm[c]);
                        bool da = Tp(a) > 0, db = Tp(b) > 0, dc = Tp(c) > 0; int nd = (da ? 1 : 0) + (db ? 1 : 0) + (dc ? 1 : 0);
                        if (!armTri || nd == 0) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                        rt.Add(a); rt.Add(b); rt.Add(c); dropped++; subCount[s]++;
                        if (nd == 3) continue;
                        // rotate so the odd corner is first (winding kept)
                        int p0 = a, p1 = b, p2 = c; bool d0 = da, d1 = db, d2 = dc;
                        bool odd0 = nd == 1 ? d0 : !d0, odd1 = nd == 1 ? d1 : !d1;
                        if (odd1) { p0 = b; p1 = c; p2 = a; var x0 = d0; d0 = d1; d1 = d2; d2 = x0; } else if (!odd0) { p0 = c; p1 = a; p2 = b; var x0 = d0; d0 = d2; d2 = d1; d1 = x0; }
                        int e1 = Cut(p0, p1), e2 = Cut(p2, p0);
                        if (nd == 1) { keep.Add(e1); keep.Add(p1); keep.Add(p2); keep.Add(e1); keep.Add(p2); keep.Add(e2); }   // the odd corner is past the cut: keep the quad
                        else { keep.Add(p0); keep.Add(e1); keep.Add(e2); }                                                      // only the odd corner is near: keep its tip
                        var k1 = K(newV[e1]); var k2 = K(newV[e2]); if (k1 != k2) cutEdges.Add((k1, k2));
                    }
                    tris[s] = keep;
                }
                if (rt.Count == 0) continue;
                int subMost = 0; for (int s = 1; s < subCount.Length; s++) if (subCount[s] > subCount[subMost]) subMost = s;
                var used = new bool[cur]; foreach (var l in tris) foreach (int v in l) if (v < cur) used[v] = true;
                // the forearm's cut edge, walked in its own order (a zig-zag edge sorted by angle left holes in the band)
                var heroEdges = new List<(Vector3Int, Vector3Int)>(); var heroRep = new Dictionary<Vector3Int, int>();
                // (each corner's vertex is taken from the KEPT triangle: the dropped triangle's copy of it may be unused, and unused vertices are moved onto the new hand)
                heroEdges.AddRange(cutEdges); foreach (var kv in cutRep) heroRep[kv.Key] = kv.Value;
                var heroRing = heroRep.Values.Distinct().ToList();

                // ---- the sculpt onto the hero
                int first = newV.Count; var fromD = new int[dv];
                for (int i = 0; i < dv; i++)
                {
                    Vector3 p = Vector3.zero, nr = Vector3.zero; float tot = 0; var hw = new Dictionary<int, float>();
                    for (int k = 0; k < 4; k++)
                    {
                        float w = d.ww[4 * i + k]; if (w <= 0) continue; string bn = d.bones[d.wi[4 * i + k]];
                        if (!map.TryGetValue(bn, out var M)) { M = A; }
                        var MN = mapN.TryGetValue(bn, out var mn) ? mn : mapN["Hand"];
                        p += M.MultiplyPoint3x4(dV[i]) * w; nr += MN.MultiplyVector(dN[i]).normalized * w; tot += w;
                        if (Has(Sd(bn))) { int hi = index[Sd(bn)]; hw.TryGetValue(hi, out var x); hw[hi] = x + w; }
                    }
                    if (tot <= 0) { p = A.MultiplyPoint3x4(dV[i]); nr = mapN["Hand"].MultiplyVector(dN[i]); hw[index[Sd("Hand")]] = 1; tot = 1; } else p /= tot;
                    // skin above the wrist joint goes with the forearm (the stub's heat weights gave it half the hand, so the band folded
                    // when the wrist bent); across the joint it eases into the hand
                    {
                        float tj = Vector3.Dot(p - hW, (hW - hE).normalized), fj = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.012f * kr, .006f * kr, tj));
                        int lo = index[Sd("LowerArm")]; float moved2 = 0;
                        foreach (var key in hw.Keys.ToList()) if (key != lo) { moved2 += hw[key] * (1 - fj); hw[key] *= fj; }
                        if (moved2 > 0) { hw.TryGetValue(lo, out var x0); hw[lo] = x0 + moved2; }
                    }
                    var top = hw.OrderByDescending(q => q.Value).Take(4).ToArray(); float sum = top.Sum(q => q.Value); var o = new BoneWeight();
                    if (top.Length > 0) { o.boneIndex0 = top[0].Key; o.weight0 = top[0].Value / sum; }
                    if (top.Length > 1) { o.boneIndex1 = top[1].Key; o.weight1 = top[1].Value / sum; }
                    if (top.Length > 2) { o.boneIndex2 = top[2].Key; o.weight2 = top[2].Value / sum; }
                    if (top.Length > 3) { o.boneIndex3 = top[3].Key; o.weight3 = top[3].Value / sum; }
                    fromD[i] = newV.Count; newV.Add(p); newN.Add(nr.sqrMagnitude > 1e-12f ? nr.normalized : Vector3.up); newW.Add(o); proj.Add((0, 0, 0, Vector3.right)); added++;
                }
                int firstTri = appended.Count;
                // palm smoothing (the knuckle and thumb-root disagreement spread over the palm)
                {
                    var palmBones = new HashSet<string> { "Hand", "LowerArm", "ThumbProximal", "IndexProximal", "MiddleProximal", "RingProximal", "LittleProximal" };
                    var nb = new Dictionary<int, HashSet<int>>();
                    void Link(int x, int y) { if (!nb.TryGetValue(x, out var l)) nb[x] = l = new HashSet<int>(); l.Add(y); }
                    for (int i = 0; i < dT.Length; i += 3) { int a = dT[i], b = dT[i + 1], c = dT[i + 2]; Link(a, b); Link(b, a); Link(b, c); Link(c, b); Link(c, a); Link(a, c); }
                    var disp = new Vector3[dv]; var free = new bool[dv];
                    for (int i = 0; i < dv; i++)
                    {
                        disp[i] = newV[fromD[i]] - A.MultiplyPoint3x4(dV[i]); float pw = 0;
                        for (int k = 0; k < 4; k++) if (palmBones.Contains(d.bones[d.wi[4 * i + k]])) pw += d.ww[4 * i + k];
                        free[i] = pw > .5f && Vector3.Dot(dV[i] - jW, (jMid - jW).normalized) > .01f;   // (the wrist ring itself stays on the palm fit)
                    }
                    for (int it = 0; it < SmoothSteps; it++)
                    {
                        var next = (Vector3[])disp.Clone();
                        for (int i = 0; i < dv; i++) { if (!free[i] || !nb.TryGetValue(i, out var l)) continue; var sum = Vector3.zero; foreach (int u in l) sum += disp[u]; next[i] = disp[i] * .5f + sum / l.Count * .5f; }
                        disp = next;
                    }
                    for (int i = 0; i < dv; i++) if (free[i]) newV[fromD[i]] = A.MultiplyPoint3x4(dV[i]) + disp[i];
                }
                // (11-24 v5) the sculpt is cut HERE, along the forearm's own plane (moved Gap past it), exactly as the forearm was: its stub is
                // exported long (45 mm) and a triangle across the plane is split. Cut in Blender across the hand's axis instead, its edge was
                // tilted from the forearm's by the wrist's rest bend (8-23 degrees), and snapping that edge onto the plane squashed the first
                // row of hand triangles into a ledge.
                var dPlane = planeP + fore * (Gap * kr);
                float Td(int v) => Vector3.Dot(newV[v] - dPlane, fore);
                var handEdges = new List<(Vector3Int, Vector3Int)>(); var handRep = new Dictionary<Vector3Int, int>(); var dEdge = new Dictionary<(int, int), int>();
                var donorAll = new List<int>(fromD); var donorUsed = new HashSet<int>();
                int DCut(int x, int y)
                {
                    var key = x < y ? (x, y) : (y, x); if (dEdge.TryGetValue(key, out var nv)) return nv;
                    float tx = Td(x), ty = Td(y), u = Mathf.Clamp01(tx / (tx - ty));
                    nv = newV.Count; newV.Add(Vector3.Lerp(newV[x], newV[y], u)); newN.Add(Vector3.Slerp(newN[x], newN[y], u).normalized);
                    var dw = new Dictionary<int, float>();
                    void Acc(BoneWeight w, float f) { void A1(int i2, float q) { if (q > 0) { dw.TryGetValue(i2, out var z); dw[i2] = z + q * f; } } A1(w.boneIndex0, w.weight0); A1(w.boneIndex1, w.weight1); A1(w.boneIndex2, w.weight2); A1(w.boneIndex3, w.weight3); }
                    Acc(newW[x], 1 - u); Acc(newW[y], u);
                    var top = dw.OrderByDescending(q => q.Value).Take(4).ToArray(); float sm = top.Sum(q => q.Value); var o = new BoneWeight();
                    if (top.Length > 0) { o.boneIndex0 = top[0].Key; o.weight0 = top[0].Value / sm; }
                    if (top.Length > 1) { o.boneIndex1 = top[1].Key; o.weight1 = top[1].Value / sm; }
                    if (top.Length > 2) { o.boneIndex2 = top[2].Key; o.weight2 = top[2].Value / sm; }
                    if (top.Length > 3) { o.boneIndex3 = top[3].Key; o.weight3 = top[3].Value / sm; }
                    newW.Add(o); proj.Add((0, 0, 0, Vector3.right)); dEdge[key] = nv; donorAll.Add(nv); handRep[K(newV[nv])] = nv; return nv;
                }
                for (int i = 0; i < dT.Length; i += 3)
                {
                    int a = fromD[dT[i]], b = fromD[dT[i + 1]], c = fromD[dT[i + 2]];
                    bool pa = Td(a) <= 0, pb = Td(b) <= 0, pc = Td(c) <= 0; int np = (pa ? 1 : 0) + (pb ? 1 : 0) + (pc ? 1 : 0);   // near (forearm) side
                    if (np == 0) { appended.Add((subMost, a, b, c)); donorUsed.Add(a); donorUsed.Add(b); donorUsed.Add(c); continue; }
                    if (np == 3) continue;
                    int p0 = a, p1 = b, p2 = c; bool q0 = pa, q1 = pb, q2 = pc;
                    bool odd0 = np == 1 ? q0 : !q0, odd1 = np == 1 ? q1 : !q1;
                    if (odd1) { p0 = b; p1 = c; p2 = a; var x0 = q0; q0 = q1; q1 = q2; q2 = x0; } else if (!odd0) { p0 = c; p1 = a; p2 = b; var x0 = q0; q0 = q2; q2 = q1; q1 = x0; }
                    int e1 = DCut(p0, p1), e2 = DCut(p2, p0);
                    if (np == 1) { appended.Add((subMost, e1, p1, p2)); appended.Add((subMost, e1, p2, e2)); donorUsed.Add(p1); donorUsed.Add(p2); }   // the odd corner is on the forearm's side: keep the far quad
                    else { appended.Add((subMost, p0, e1, e2)); donorUsed.Add(p0); }
                    donorUsed.Add(e1); donorUsed.Add(e2);
                    var k1 = K(newV[e1]); var k2 = K(newV[e2]); if (k1 != k2) handEdges.Add((k1, k2));
                }
                var handRing = handRep.Values.Distinct().ToList();
                // a clean wrist: both rings laid on the cut plane, and the new wrist's width eased into the forearm's, angle by angle, over Feather
                if (heroRing.Count >= 3 && handRing.Count >= 3)
                {
                    var ringKeys = new HashSet<Vector3Int>(heroRing.Select(v => K(newV[v])));   // every copy of a ring vertex (texture seams split them) moves together
                    if (FlattenCut) for (int v = 0; v < cur; v++) if (used[v] && ringKeys.Contains(K(newV[v]))) newV[v] -= fore * Vector3.Dot(newV[v] - planeP, fore);   // (off: flattening the zig-zag edge flipped small forearm triangles into see-through specks; the band and the seam blend join it as it is)
                    var ctr = Vector3.zero; foreach (int v in heroRing) ctr += newV[v]; ctr /= heroRing.Count;
                    var rx = Vector3.Cross(fore, Mathf.Abs(fore.y) < .9f ? Vector3.up : Vector3.right).normalized; var ry = Vector3.Cross(fore, rx);
                    float Th(Vector3 q) { var r = Vector3.ProjectOnPlane(q - ctr, fore); return Mathf.Atan2(Vector3.Dot(r, ry), Vector3.Dot(r, rx)); }
                    float Rad(Vector3 q) => Vector3.ProjectOnPlane(q - ctr, fore).magnitude;
                    Func<float, float> Profile(List<int> ring)
                    {
                        var pts = ring.Select(v => (a: Th(newV[v]), r: Rad(newV[v]))).OrderBy(q => q.a).ToList();
                        return th =>
                        {
                            for (int k = 0; k < pts.Count; k++)
                            {
                                var p0 = pts[k]; var p1 = k + 1 < pts.Count ? pts[k + 1] : (a: pts[0].a + 2 * Mathf.PI, r: pts[0].r);
                                float t = th; if (t < pts[0].a) t += 2 * Mathf.PI;
                                if (t >= p0.a && t <= p1.a) return Mathf.Lerp(p0.r, p1.r, (t - p0.a) / Mathf.Max(1e-5f, p1.a - p0.a));
                            }
                            return pts[0].r;
                        };
                    }
                    var rh = Profile(heroRing); var rdn = Profile(handRing); float feather = Feather * kr; int eased = 0;
                    foreach (int v in donorUsed)
                    {
                        float t = Mathf.Max(0, Td(v)); if (t > feather) continue;
                        float th = Th(newV[v]), want = rh(th), have = rdn(th); if (have < 1e-4f) continue;
                        float f = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / feather)); float k2 = Mathf.Lerp(want / have, 1, f);
                        var radial = Vector3.ProjectOnPlane(newV[v] - ctr, fore); newV[v] += radial * (k2 - 1); eased++;
                    }
                    { float mh = heroRing.Average(v => Rad(newV[v])), md = handRing.Average(v => Rad(newV[v])); float worst = 0; foreach (int v in handRing) worst = Mathf.Max(worst, Mathf.Abs(Rad(newV[v]) - rh(Th(newV[v]))));
                      float axH = heroRing.Average(v => Vector3.Dot(newV[v] - planeP, fore)), axD = handRing.Average(v => Vector3.Dot(newV[v] - planeP, fore));
                      log.Append($"rings radius forearm {mh * 1000:0.0} / hand {md * 1000:0.0} mm (worst {worst * 1000:0.0}), axial {axH * 1000:0.0}/{axD * 1000:0.0} mm, ctr off {(ctr - planeP).magnitude * 1000:0.0}; "); }
                    log.Append($"wrist eased {eased}; ");
                }
                // texture coordinates from the old hand's surface; a triangle across a texture seam gets its own vertex copies
                var uf = new int[cur]; for (int v = 0; v < cur; v++) uf[v] = v;
                int Find(int x) { while (uf[x] != x) { uf[x] = uf[uf[x]]; x = uf[x]; } return x; }
                for (int t = 0; t < rt.Count; t += 3) { uf[Find(rt[t + 1])] = Find(rt[t]); uf[Find(rt[t + 2])] = Find(rt[t]); }
                var surf = new HeroArmTransplant.Surface(newV.Take(cur).ToArray(), rt, t => Find(rt[3 * t]));
                foreach (int v in donorAll) proj[v - n0] = surf.Closest(newV[v], -1, out _);
                var dup = new Dictionary<(int, int), int>(); int split = 0;
                for (int i = firstTri; i < appended.Count; i++)
                {
                    var (sub, a, b, c) = appended[i];
                    int ca = Find(proj[a - n0].a), cb = Find(proj[b - n0].a), cc = Find(proj[c - n0].a);
                    if (ca == cb && cb == cc) continue;
                    int target = ca == cb || ca == cc ? ca : cb == cc ? cb : ca;
                    int Fix(int v, int comp)
                    {
                        if (Find(proj[v - n0].a) == comp) return v;
                        if (dup.TryGetValue((v, comp), out var q)) return q;
                        q = newV.Count; newV.Add(newV[v]); newN.Add(newN[v]); newW.Add(newW[v]); proj.Add(surf.Closest(newV[v], comp, out _)); dup[(v, comp)] = q; split++; return q;
                    }
                    appended[i] = (sub, Fix(a, target), Fix(b, target), Fix(c, target));
                }
                // the hero's dropped vertices sit on the new hand (and take its weights)
                var grid = new HeroArmTransplant.Grid(newV, donorUsed.ToList());
                for (int v = 0; v < cur; v++) if (inR[v] && !used[v]) { int q = grid.Nearest(newV[v]); if (q >= 0) { newV[v] = newV[q]; newN[v] = newN[q]; newW[v] = newW[q]; } }
                // the strip between the forearm's ring and the hand's
                int bridged = 0; var strip = new List<(int a, int b, int c)>(); var bandVerts = new HashSet<int>(); var capStrip = new List<(int a, int b, int c)>();
                if (heroRing.Count >= 3 && handRing.Count >= 3)
                {
                    var refv = Vector3.Cross(fore, Mathf.Abs(fore.y) < .9f ? Vector3.up : Vector3.right).normalized; var refw = Vector3.Cross(fore, refv);
                    var bandCtr = heroRing.Aggregate(Vector3.zero, (acc, v) => acc + newV[v]) / Mathf.Max(1, heroRing.Count); bandCtr -= fore * Vector3.Dot(bandCtr - planeP, fore);   // (angles about the edge's own centre: about the bone line, an off-centre, uneven edge doubled back and the zipper skipped spans)
                    float Ang(int v) { var q = newV[v] - bandCtr; return Mathf.Atan2(Vector3.Dot(q, refw), Vector3.Dot(q, refv)); }
                    // every open edge on either side gets a triangle to the nearest-in-angle vertex across the band (a walked loop missed the
                    // branches of a zig-zag cut edge and left holes; edge by edge, nothing on either side stays open)
                    var hAll = heroRep.Values.Distinct().ToList(); var dAll = handRep.Values.Distinct().ToList();
                    int Across(List<int> pool, float th) { int best = pool[0]; float bd = float.MaxValue; foreach (int v in pool) { float dd = Mathf.Abs(Mathf.DeltaAngle(Ang(v) * Mathf.Rad2Deg, th * Mathf.Rad2Deg)); if (dd < bd) { bd = dd; best = v; } } return best; }
                    float MidAng(int x, int y) { var q = (newV[x] + newV[y]) / 2 - bandCtr; return Mathf.Atan2(Vector3.Dot(q, refw), Vector3.Dot(q, refv)); }
                    void Tri(int a, int b, int c) { if (a == b || b == c || a == c) return; if (K(newV[a]) == K(newV[b]) || K(newV[b]) == K(newV[c]) || K(newV[a]) == K(newV[c])) return; strip.Add((a, b, c)); bridged++; }   // (only truly degenerate ones are skipped: dropping tiny ones next to a near-vertex cut left pinholes)
                    // (11-24) the main band is a zipper along both edges in their walked order (closed by construction); only the forearm
                    // edges the walk did not take (branches) get a triangle to the nearest hand-edge vertex
                    var hLoop = Walk(heroEdges, heroRep); var dLoop = Walk(handEdges, handRep);
                    float a0 = hLoop.Count > 0 ? hLoop.Min(Ang) : 0;
                    float U(int v) { float a = Ang(v) - a0; while (a < 0) a += 2 * Mathf.PI; while (a >= 2 * Mathf.PI) a -= 2 * Mathf.PI; return a; }
                    List<(int v, float a)> Param(List<int> loop)
                    {
                        int st = 0; for (int k = 1; k < loop.Count; k++) if (U(loop[k]) < U(loop[st])) st = k;
                        var l = loop.Skip(st).Concat(loop.Take(st)).ToList();
                        float tot = 0; for (int k = 1; k < l.Count; k++) tot += Mathf.DeltaAngle(Ang(l[k - 1]) * Mathf.Rad2Deg, Ang(l[k]) * Mathf.Rad2Deg);
                        if (tot < 0) l = new[] { l[0] }.Concat(l.Skip(1).Reverse()).ToList();
                        var r = new List<(int v, float a)>(); float acc = U(l[0]); r.Add((l[0], acc));
                        for (int k = 1; k < l.Count; k++) { acc += Mathf.DeltaAngle(Ang(l[k - 1]) * Mathf.Rad2Deg, Ang(l[k]) * Mathf.Rad2Deg) * Mathf.Deg2Rad; r.Add((l[k], acc)); }
                        r.Add((l[0], U(l[0]) + 2 * Mathf.PI)); return r;
                    }
                    if (hLoop.Count >= 3 && dLoop.Count >= 3)
                    {
                        var Ra = Param(hLoop); var Rb = Param(dLoop);
                        int i = 0, j = 0, na = Ra.Count - 1, nbb = Rb.Count - 1;
                        while (i < na || j < nbb)
                        {
                            bool advA = j >= nbb || (i < na && Ra[i + 1].a <= Rb[j + 1].a);
                            Tri(Ra[i].v, Rb[j].v, advA ? Ra[i + 1].v : Rb[j + 1].v);
                            if (advA) i++; else j++;
                        }
                    }
                    var walked = new HashSet<(int, int)>(); for (int k = 0; k < hLoop.Count; k++) { int x = hLoop[k], y = hLoop[(k + 1) % hLoop.Count]; walked.Add((x, y)); walked.Add((y, x)); }
                    foreach (var (ka, kb) in heroEdges) { int x = heroRep[ka], y = heroRep[kb]; if (!walked.Contains((x, y))) Tri(x, y, Across(dAll, MidAng(x, y))); }
                    // the hand's cut edges the walk did not take: a branch next to the forearm's edge is stitched to it; a separate small loop
                    // (where the plane grazes the thumb's pad) is capped
                    {
                        var walkedD = new HashSet<(Vector3Int, Vector3Int)>();
                        for (int k = 0; k < dLoop.Count; k++) { var x = K(newV[dLoop[k]]); var y = K(newV[dLoop[(k + 1) % dLoop.Count]]); walkedD.Add((x, y)); walkedD.Add((y, x)); }
                        var rest = handEdges.Where(e => !walkedD.Contains(e)).ToList(); int capped = 0, stitched = 0;
                        while (rest.Count > 0)
                        {
                            var loop = Walk(rest, handRep); if (loop.Count < 2) break;
                            var inLoop = new HashSet<Vector3Int>(loop.Select(v => K(newV[v])));
                            var mine = rest.Where(e => inLoop.Contains(e.Item1) && inLoop.Contains(e.Item2)).ToList();
                            rest = rest.Where(e => !(inLoop.Contains(e.Item1) && inLoop.Contains(e.Item2))).ToList();
                            float near = loop.Average(v => hAll.Min(h => (newV[h] - newV[v]).magnitude));
                            if (near < .008f * kr) { foreach (var (ka, kb) in mine) { int x = handRep[ka], y = handRep[kb]; Tri(x, y, Across(hAll, MidAng(x, y))); stitched++; } }
                            else if (loop.Count >= 3) { for (int k = 1; k + 1 < loop.Count; k++) { capStrip.Add((loop[0], loop[k], loop[k + 1])); } capped++; }
                            if (mine.Count == 0) break;
                        }
                        log.Append($"hand edge: {stitched} stitched, {capped} loops capped; ");
                    }
                    { float mx = 0; int lng = 0; foreach (var (a, b, c) in strip) { float e = Mathf.Max((newV[a] - newV[b]).magnitude, Mathf.Max((newV[b] - newV[c]).magnitude, (newV[c] - newV[a]).magnitude)); mx = Mathf.Max(mx, e); if (e > .015f * kr) lng++; } log.Append($"band longest edge {mx * 1000:0} mm, {lng} over 15 mm; "); }
                    // the band's texture: its own vertex copies, each triangle projected inside ONE texture island of the forearm next to it
                    var nearT = new List<int>();
                    foreach (var l in tris) for (int q = 0; q < l.Count; q += 3)
                        {
                            int a = l[q], b = l[q + 1], c = l[q + 2]; if (a >= cur || b >= cur || c >= cur) continue;
                            if (Mathf.Abs(Vector3.Dot((newV[a] + newV[b] + newV[c]) / 3 - planeP, fore)) < .03f && Arm(newW[a])) { nearT.Add(a); nearT.Add(b); nearT.Add(c); }
                        }
                    if (nearT.Count > 0)
                    {
                        var uf2 = new int[cur]; for (int v = 0; v < cur; v++) uf2[v] = v;
                        int F2(int x) { while (uf2[x] != x) { uf2[x] = uf2[uf2[x]]; x = uf2[x]; } return x; }
                        for (int q = 0; q < nearT.Count; q += 3) { uf2[F2(nearT[q + 1])] = F2(nearT[q]); uf2[F2(nearT[q + 2])] = F2(nearT[q]); }
                        var band = new HeroArmTransplant.Surface(newV.Take(cur).ToArray(), nearT, q => F2(nearT[3 * q]));
                        foreach (var (a, b, c) in strip)
                        {
                            int hero = a < cur ? a : b < cur ? b : c; band.Closest(newV[hero], -1, out _);
                            var home = band.Closest(newV[hero], -1, out _); int isl = F2(home.a);
                            // (each corner takes the texture point of a forearm-edge vertex of that island: the edge's own, or for a hand corner the
                            //  nearest one; a closest-point lookup could land on the island's border, whose texels are dark)
                            // (v4: the forearm's corners are the new cut vertices, whose texture point is already interpolated along their
                            //  edge; a hand corner takes the nearest cut vertex's)
                            int Copy(int v)
                            {
                                if (!BandCopies) return v;   // (11-24: the band shares the cut edges' own vertices, so every later normal pass sees one surface; its own copies left a hairline)
                                int src = cutRep.TryGetValue(K(newV[v]), out var cv) ? cv : -1;
                                if (src < 0) { float bd = float.MaxValue; foreach (var kv2 in cutRep) { float dd = (newV[kv2.Value] - newV[v]).sqrMagnitude; if (dd < bd) { bd = dd; src = kv2.Value; } } }
                                int q = newV.Count; newV.Add(newV[v]); newN.Add(newN[v]); newW.Add(newW[v]); bandVerts.Add(q);
                                proj.Add(src >= n0 ? proj[src - n0] : src >= 0 ? (src, src, src, new Vector3(1, 0, 0)) : band.Closest(newV[v], isl, out _)); return q;
                            }
                            int ca = Copy(a), cb = Copy(b), cc = Copy(c);
                            var fn = Vector3.Cross(newV[cb] - newV[ca], newV[cc] - newV[ca]); var ow = Vector3.ProjectOnPlane((newV[ca] + newV[cb] + newV[cc]) / 3 - planeP, fore);
                            if (Vector3.Dot(fn, ow) >= 0) appended.Add((subMost, ca, cb, cc)); else appended.Add((subMost, ca, cc, cb));   // (v4: one side, facing out: the band is a clean short tube now)
                        }
                    }
                    else foreach (var (a, b, c) in strip) appended.Add((subMost, a, b, c));
                    foreach (var (a, b, c) in capStrip) { appended.Add((subMost, a, b, c)); appended.Add((subMost, a, c, b)); }   // (a cap's facing is unknown: both sides)
                }
                // anything still open near the wrist (where the cut edge branched): each leftover loop of open edges is filled
                // (off since the clean cuts of 11-24 v5: the zipper closes by construction, and the filler made edges with three triangles)
                if (FillHoles)
                {
                    var near = new List<(int a, int b, int c)>();
                    bool Near(int x) => (newV[x] - planeP).sqrMagnitude < .06f * .06f;
                    foreach (var l in tris) for (int q = 0; q < l.Count; q += 3) if (Near(l[q]) || Near(l[q + 1]) || Near(l[q + 2])) near.Add((l[q], l[q + 1], l[q + 2]));
                    for (int q = firstTri; q < appended.Count; q++) { var x = appended[q]; if (Near(x.a) || Near(x.b) || Near(x.c)) near.Add((x.a, x.b, x.c)); }
                    var half = new Dictionary<(Vector3Int, Vector3Int), int>(); var at = new Dictionary<Vector3Int, int>();
                    foreach (var (a, b, c) in near) foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) }) { var k = (K(newV[x]), K(newV[y])); half.TryGetValue(k, out var nn); half[k] = nn + 1; at[k.Item1] = x; at[k.Item2] = y; }
                    var next = new Dictionary<Vector3Int, List<Vector3Int>>();
                    foreach (var kv in half) { var (x, y) = kv.Key; if (half.ContainsKey((y, x))) continue; if (!next.TryGetValue(x, out var l)) next[x] = l = new List<Vector3Int>(); l.Add(y); }   // open: no triangle on the other side
                    var usedHalf = new HashSet<(Vector3Int, Vector3Int)>(); int filled = 0, holes = 0;
                    foreach (var startK in next.Keys.ToList())
                        foreach (var firstK in next[startK].ToList())
                        {
                            if (usedHalf.Contains((startK, firstK))) continue;
                            var loop = new List<Vector3Int> { startK }; var curK = startK; var nx = firstK; bool closed = false;
                            for (int guard = 0; guard < 200; guard++)
                            {
                                usedHalf.Add((curK, nx)); if (nx == startK) { closed = true; break; }
                                loop.Add(nx); curK = nx; if (!next.TryGetValue(curK, out var outs)) break;
                                var pick = outs.FirstOrDefault(o2 => !usedHalf.Contains((curK, o2))); if (pick == default && !outs.Contains(default)) break; nx = pick;
                            }
                            if (!closed || loop.Count < 3 || loop.Count > 40) continue;
                            holes++; int c0 = at[loop[0]];
                            for (int q = 1; q + 1 < loop.Count; q++) { int b1 = at[loop[q]], b2 = at[loop[q + 1]]; appended.Add((subMost, c0, b2, b1)); appended.Add((subMost, c0, b1, b2)); filled++; }
                        }
                    log.Append($"holes filled {holes} ({filled} tris); ");
                }
                // A NATURAL TAPER (11-24, Adnan: "still the wrist ... looks disconnected"): his forearm kept its full girth right up to the cut and
                // the whole narrowing to the wrist happened in the 2-3 cm after it; that ring of skin faced down, caught less light and read as a
                // sweatband with a hard top edge. From TaperAbove past the cut down to the wrist joint, each point's distance from the arm's centre
                // line is eased toward one smooth profile (per angle round the arm) running from the forearm's section at the top to the wrist's at
                // the bottom, strongest mid-way, so the arm narrows gradually like a real forearm.
                if (TaperAbove > 0)
                {
                    float tTop = -TaperAbove * kr, tBot = -CutOffset * kr;
                    float Tf(Vector3 q) => Vector3.Dot(q - planeP, fore);
                    var cand = new List<int>();
                    for (int v = 0; v < newV.Count; v++) { float t = Tf(newV[v]); if (t < tTop - .004f || t > tBot + .004f) continue; if (v >= cur || arm[v]) cand.Add(v); }
                    Vector3 CenterAt(float t, out bool ok)
                    {
                        var acc = Vector3.zero; int nn = 0;
                        foreach (int v in cand) { if (Mathf.Abs(Tf(newV[v]) - t) < .004f) { acc += newV[v]; nn++; } }
                        ok = nn > 6; if (!ok) return planeP + fore * t; var c0 = acc / nn; return c0 - fore * (Vector3.Dot(c0 - planeP, fore) - t);
                    }
                    var cTop = CenterAt(tTop, out var okT); var cBot = CenterAt(tBot, out var okB);
                    if (okT && okB)
                    {
                        var rx2 = Vector3.Cross(fore, Mathf.Abs(fore.y) < .9f ? Vector3.up : Vector3.right).normalized; var ry2 = Vector3.Cross(fore, rx2);
                        const int Bins = 24;
                        float Theta(Vector3 r) => Mathf.Atan2(Vector3.Dot(r, ry2), Vector3.Dot(r, rx2));
                        float[] Profile2(float t, Vector3 c)
                        {
                            var sum = new float[Bins]; var num = new int[Bins];
                            foreach (int v in cand)
                            {
                                if (Mathf.Abs(Tf(newV[v]) - t) > .004f) continue; var r = Vector3.ProjectOnPlane(newV[v] - c, fore);
                                int bi = Mathf.Clamp((int)((Theta(r) + Mathf.PI) / (2 * Mathf.PI) * Bins), 0, Bins - 1); sum[bi] += r.magnitude; num[bi]++;
                            }
                            var res = new float[Bins]; for (int b = 0; b < Bins; b++) res[b] = num[b] > 0 ? sum[b] / num[b] : -1;
                            for (int pass = 0; pass < Bins; pass++) for (int b = 0; b < Bins; b++) if (res[b] < 0) { float l = res[(b + Bins - 1) % Bins], r2 = res[(b + 1) % Bins]; res[b] = l >= 0 && r2 >= 0 ? (l + r2) / 2 : Mathf.Max(l, r2); }
                            return res;
                        }
                        var pTop = Profile2(tTop, cTop); var pBot = Profile2(tBot, cBot);
                        float Sample(float[] pr, float th) { float x = (th + Mathf.PI) / (2 * Mathf.PI) * Bins - .5f; int b0 = Mathf.FloorToInt(x); float u = x - b0; return Mathf.Lerp(pr[((b0 % Bins) + Bins) % Bins], pr[(((b0 + 1) % Bins) + Bins) % Bins], u); }
                        int moved2 = 0; var done = new Dictionary<Vector3Int, Vector3>();
                        foreach (int v in cand)
                        {
                            var key = K(newV[v]); if (done.TryGetValue(key, out var np)) { newV[v] = np; continue; }
                            float t = Tf(newV[v]); float u = Mathf.Clamp01((t - tTop) / (tBot - tTop));
                            var c = Vector3.Lerp(cTop, cBot, u); var r = Vector3.ProjectOnPlane(newV[v] - c, fore); float rm = r.magnitude;
                            float target = Mathf.Lerp(Sample(pTop, Theta(r)), Sample(pBot, Theta(r)), Mathf.SmoothStep(0, 1, u));
                            if (rm < 1e-4f || target <= 0 || Mathf.Abs(rm - target) > .02f * kr) { done[key] = newV[v]; continue; }   // (not the arm's own surface)
                            float w = Mathf.Sin(Mathf.PI * u) * TaperStrength;
                            var p2 = newV[v] + r / rm * ((target - rm) * w); done[key] = p2; newV[v] = p2; moved2++;
                        }
                        log.Append($"taper {moved2} points; ");
                    }
                }
#if UNITY_EDITOR
                if (Environment.GetEnvironmentVariable("HERO_HAND_DIAG") == "1")
                {
                    var cnt = new Dictionary<(Vector3Int, Vector3Int), int>(); var at2 = new Dictionary<(Vector3Int, Vector3Int), (int, int, string)>();
                    void E2(int x, int y, string who) { var kx = K(newV[x]); var ky = K(newV[y]); var key = kx.x < ky.x || kx.x == ky.x && (kx.y < ky.y || kx.y == ky.y && kx.z <= ky.z) ? (kx, ky) : (ky, kx); cnt.TryGetValue(key, out var c0); cnt[key] = c0 + 1; at2[key] = (x, y, who); }
                    foreach (var l in tris) for (int q = 0; q < l.Count; q += 3) { if ((newV[l[q]] - planeP).sqrMagnitude > .01f) continue; E2(l[q], l[q + 1], "kept"); E2(l[q + 1], l[q + 2], "kept"); E2(l[q + 2], l[q], "kept"); }
                    for (int q = firstTri; q < appended.Count; q++) { var x = appended[q]; string who = bandVerts.Contains(x.a) ? "band" : "hand"; E2(x.a, x.b, who); E2(x.b, x.c, who); E2(x.c, x.a, who); }
                    foreach (var kv in cnt) if (kv.Value == 1) { var (x, y, who) = at2[kv.Key]; var m = (newV[x] + newV[y]) / 2; if ((m - planeP).magnitude > .08f) continue; log.Append($"[open {who} t={Vector3.Dot(m - planeP, fore) * 1000:0}mm r={Vector3.ProjectOnPlane(m - planeP, fore).magnitude * 1000:0} {(x >= cur ? "new" : "old")}/{(y >= cur ? "new" : "old")}] "); }
                }
#endif
                // ONE ARM (11-23, Adnan: "the wrists and forearm ... look separate"): across a zone either side of the cut the forearm and the new
                // hand are treated as one surface (vertices welded by position): the shape is smoothed (Taubin: no shrinking), the bone
                // weights are averaged (so it bends as one piece) and the normals are rebuilt from the faces (so it shades as one piece),
                // each by a falloff that is full at the cut and nothing at the zone's edge.
                if (SeamZone > 0)
                {
                    float Z = SeamZone * kr;
                    float Tz(Vector3 q) => Vector3.Dot(q - planeP, fore);
                    bool InZ(int v) => Mathf.Abs(Tz(newV[v])) < Z && (v >= cur || arm[v]);
                    var zt = new List<(int a, int b, int c)>();
                    foreach (var l in tris) for (int q = 0; q < l.Count; q += 3) if (InZ(l[q]) || InZ(l[q + 1]) || InZ(l[q + 2])) zt.Add((l[q], l[q + 1], l[q + 2]));
                    for (int q = firstTri; q < appended.Count; q++) { var x = appended[q]; if (InZ(x.a) || InZ(x.b) || InZ(x.c)) zt.Add((x.a, x.b, x.c)); }
                    var members = new Dictionary<Vector3Int, List<int>>();
                    void Mem(int v) { var k0 = K(newV[v]); if (!members.TryGetValue(k0, out var l)) members[k0] = l = new List<int>(); if (!l.Contains(v)) l.Add(v); }
                    foreach (var (a, b, c) in zt) { Mem(a); Mem(b); Mem(c); }
                    var keyOf = new Dictionary<int, Vector3Int>(); foreach (var kv in members) foreach (int v in kv.Value) keyOf[v] = kv.Key;
                    var nb2 = new Dictionary<Vector3Int, HashSet<Vector3Int>>();
                    foreach (var (a, b, c) in zt) foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) }) { var kx = keyOf[x]; var ky = keyOf[y]; if (kx == ky) continue; if (!nb2.TryGetValue(kx, out var l1)) nb2[kx] = l1 = new HashSet<Vector3Int>(); l1.Add(ky); if (!nb2.TryGetValue(ky, out var l2)) nb2[ky] = l2 = new HashSet<Vector3Int>(); l2.Add(kx); }
                    var pos = members.ToDictionary(kv => kv.Key, kv => newV[kv.Value[0]]);
                    var fall = members.ToDictionary(kv => kv.Key, kv => { float t = Mathf.Abs(Tz(newV[kv.Value[0]])) / Z; return t >= 1 ? 0 : 1 - Mathf.SmoothStep(0, 1, t); });
                    // shape: Taubin smoothing (+0.5 then -0.53), weighted by the falloff (11-24: a radius-only smoother was tried and roughened the
                    // hand's base into streaks)
                    for (int it = 0; it < SeamSteps * 2; it++)
                    {
                        float lam = it % 2 == 0 ? .5f : -.53f; var next = new Dictionary<Vector3Int, Vector3>(pos);
                        foreach (var kv in pos)
                        {
                            float f = fall[kv.Key]; if (f <= 0 || !nb2.TryGetValue(kv.Key, out var l) || l.Count == 0) continue;
                            var avg = Vector3.zero; foreach (var u in l) avg += pos[u]; avg /= l.Count;
                            next[kv.Key] = kv.Value + (avg - kv.Value) * lam * f;
                        }
                        pos = next;
                    }
                    // weights: averaged over the neighbours (by bone), weighted by the falloff
                    var wts = members.ToDictionary(kv => kv.Key, kv => { var w = newW[kv.Value[0]]; var dct = new Dictionary<int, float>(); void A2(int i, float x) { if (x > 0) { dct.TryGetValue(i, out var y); dct[i] = y + x; } } A2(w.boneIndex0, w.weight0); A2(w.boneIndex1, w.weight1); A2(w.boneIndex2, w.weight2); A2(w.boneIndex3, w.weight3); return dct; });
                    // (narrower than the shape blend: spreading the hand's weight 35 mm up the forearm creased the forearm when the wrist bent)
                    var fallW = members.ToDictionary(kv => kv.Key, kv => { float t = Mathf.Abs(Tz(newV[kv.Value[0]])) / (Z * WeightZoneShare); return t >= 1 ? 0 : 1 - Mathf.SmoothStep(0, 1, t); });
                    for (int it = 0; it < 4; it++)
                    {
                        var next = new Dictionary<Vector3Int, Dictionary<int, float>>();
                        foreach (var kv in wts)
                        {
                            float f = fallW[kv.Key]; if (f <= 0 || !nb2.TryGetValue(kv.Key, out var l) || l.Count == 0) { next[kv.Key] = kv.Value; continue; }
                            var acc = new Dictionary<int, float>();
                            foreach (var u in l) foreach (var bw in wts[u]) { acc.TryGetValue(bw.Key, out var y); acc[bw.Key] = y + bw.Value / l.Count; }
                            var mix = new Dictionary<int, float>();
                            foreach (var bw in kv.Value) mix[bw.Key] = bw.Value * (1 - .5f * f);
                            foreach (var bw in acc) { mix.TryGetValue(bw.Key, out var y); mix[bw.Key] = y + bw.Value * .5f * f; }
                            next[kv.Key] = mix;
                        }
                        wts = next;
                    }
                    // normals from the faces as they are wound; the two-sided band counted once, facing out from the arm's axis
                    // (forcing every face outward darkened the thumb web, whose faces really point in)
                    var nrm = members.Keys.ToDictionary(k0 => k0, k0 => Vector3.zero);
                    foreach (var (a, b, c) in zt)
                    {
                        bool bandTri = bandVerts.Contains(a) && bandVerts.Contains(b) && bandVerts.Contains(c);
                        Vector3 pa = pos[keyOf[a]], pb = pos[keyOf[b]], pc = pos[keyOf[c]]; var fn = Vector3.Cross(pb - pa, pc - pa);
                        if (bandTri) { var outw = Vector3.ProjectOnPlane((pa + pb + pc) / 3 - planeP, fore); if (Vector3.Dot(fn, outw) < 0) continue; }
                        nrm[keyOf[a]] += fn; nrm[keyOf[b]] += fn; nrm[keyOf[c]] += fn;
                    }
                    // the face normals smoothed over their neighbours close to the cut (a sub-millimetre crease left there still drew a hairline)
                    for (int it = 0; it < NormalSteps; it++)
                    {
                        var nx = new Dictionary<Vector3Int, Vector3>(nrm);
                        foreach (var kv in nrm)
                        {
                            float tz = Mathf.Abs(Tz(pos[kv.Key])) / (NormalZone * kr); if (tz >= 1 || !nb2.TryGetValue(kv.Key, out var l)) continue;
                            var acc = kv.Value.normalized; foreach (var u in l) acc += nrm[u].normalized;
                            nx[kv.Key] = Vector3.Lerp(kv.Value.normalized, acc.normalized, 1 - Mathf.SmoothStep(0, 1, tz));
                        }
                        nrm = nx;
                    }
                    int blended = 0;
                    foreach (var kv in members)
                    {
                        float f = fall[kv.Key]; if (f <= 0) continue; blended++;
                        var top = wts[kv.Key].OrderByDescending(q => q.Value).Take(4).ToArray(); float sum = top.Sum(q => q.Value); var o = new BoneWeight();
                        if (top.Length > 0) { o.boneIndex0 = top[0].Key; o.weight0 = top[0].Value / sum; }
                        if (top.Length > 1) { o.boneIndex1 = top[1].Key; o.weight1 = top[1].Value / sum; }
                        if (top.Length > 2) { o.boneIndex2 = top[2].Key; o.weight2 = top[2].Value / sum; }
                        if (top.Length > 3) { o.boneIndex3 = top[3].Key; o.weight3 = top[3].Value / sum; }
                        var fnm = nrm[kv.Key].normalized;
                        foreach (int v in kv.Value)
                        {
                            newV[v] = pos[kv.Key]; newW[v] = o;
                            var keep = newN[v]; if (Vector3.Dot(keep, fnm) < 0 && v >= cur) keep = -keep;   // (a band copy's own normal may face in)
                            newN[v] = Vector3.Slerp(keep, fnm, Mathf.Clamp01(f * 1.5f)).normalized;
                        }
                    }
                    log.Append($"seam blended {blended} points; ");
                }
                log.Append($"rings {heroRing.Count}/{handRing.Count}, strip {bridged}, seam split {split}, islands {surf.Islands}. ");
            }
            if (added == 0) return null;
            int total = newV.Count;
            var made = UnityEngine.Object.Instantiate(src); made.name = src.name + " (hand remake)"; made.hideFlags = HideFlags.DontSave;
            var shapes = new List<(string, float, Vector3[], Vector3[], Vector3[])>();
            for (int sh = 0; sh < src.blendShapeCount; sh++) for (int fr = 0; fr < src.GetBlendShapeFrameCount(sh); fr++)
                {
                    var a = new Vector3[n0]; var b = new Vector3[n0]; var c = new Vector3[n0]; src.GetBlendShapeFrameVertices(sh, fr, a, b, c);
                    Array.Resize(ref a, total); Array.Resize(ref b, total); Array.Resize(ref c, total); shapes.Add((src.GetBlendShapeName(sh), src.GetBlendShapeFrameWeight(sh, fr), a, b, c));
                }
            made.ClearBlendShapes();
            for (int s = 0; s < made.subMeshCount; s++) made.SetTriangles(new int[0], s, false);
            if (total > 65535) made.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            made.SetVertices(newV); made.SetNormals(newN);
            Vector4 At(IList<Vector4> l, (int a, int b, int c, Vector3 w) q) => l[q.a] * q.w.x + l[q.b] * q.w.y + l[q.c] * q.w.z;
            var tan = src.tangents; if (tan != null && tan.Length == n0) { var t = new List<Vector4>(tan); foreach (var q in proj) { var x = At(tan, q); var dd = ((Vector3)x).normalized; t.Add(new Vector4(dd.x, dd.y, dd.z, tan[q.a].w)); } made.SetTangents(t); }
            for (int ch = 0; ch < 8; ch++)
            {
                var attr = (UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch); if (!src.HasVertexAttribute(attr)) continue;
                var l = new List<Vector4>(); src.GetUVs(ch, l); if (l.Count != n0) continue;
                foreach (var q in proj) l.Add(At(l, q));
                int dim = src.GetVertexAttributeDimension(attr);
                if (dim == 2) made.SetUVs(ch, l.Select(q => (Vector2)q).ToList()); else if (dim == 3) made.SetUVs(ch, l.Select(q => (Vector3)q).ToList()); else made.SetUVs(ch, l);
            }
            var col = src.colors; if (col != null && col.Length == n0) { var c = new List<Color>(col); foreach (var q in proj) c.Add(col[q.a] * q.w.x + col[q.b] * q.w.y + col[q.c] * q.w.z); made.SetColors(c); }
            made.boneWeights = newW.ToArray(); made.bindposes = bind;
            if (moved.Count > 0) Moved[made.name] = moved;
            foreach (var (sub, a, b, c) in appended) { tris[sub].Add(a); tris[sub].Add(b); tris[sub].Add(c); }
            made.subMeshCount = tris.Length; for (int s = 0; s < tris.Length; s++) made.SetTriangles(tris[s], s, false);
            foreach (var (nm, w, a, b, c) in shapes) made.AddBlendShapeFrame(nm, w, a, b, c);
            made.RecalculateBounds();
            if (HeroHandShape.Subdivided.TryGetValue(n0, out var prev)) HeroHandShape.Subdivided[total] = prev;
            else HeroHandShape.Subdivided[total] = (n0, new int[0], new int[0]);
            Debug.Log($"[HeroHandRemake] {(female ? "female" : "male")}: dropped {dropped} triangles, added {added} vertices / {appended.Count} triangles. {log}");
            return made;
        }

        static string LastLoops = "";
        /// The longest closed run of edges, as a vertex list in order (keys: welded positions; rep: a vertex at each).
        static List<int> Walk(List<(Vector3Int, Vector3Int)> edges, Dictionary<Vector3Int, int> rep)
        {
            var adj = new Dictionary<Vector3Int, List<Vector3Int>>();
            void Add(Vector3Int a, Vector3Int b) { if (!adj.TryGetValue(a, out var l)) adj[a] = l = new List<Vector3Int>(); if (!l.Contains(b)) l.Add(b); }
            foreach (var (a, b) in edges) { if (a == b) continue; Add(a, b); Add(b, a); }
            var seen = new HashSet<Vector3Int>(); var best = new List<Vector3Int>(); var loops = new System.Text.StringBuilder();
            foreach (var start in adj.Keys)
            {
                if (seen.Contains(start)) continue;
                var loop = new List<Vector3Int> { start }; seen.Add(start); var cur = start;
                while (true)
                {
                    Vector3Int? next = null; foreach (var nb in adj[cur]) if (!seen.Contains(nb)) { next = nb; break; }
                    if (next == null) break; loop.Add(next.Value); seen.Add(next.Value); cur = next.Value;
                }
                if (loop.Count > best.Count) best = loop;
                loops.Append(loop.Count).Append(' ');
            }
            LastLoops = loops.ToString();
            return best.Select(k => rep[k]).ToList();
        }

        /// Least-squares affine map taking the points p onto q.
        static Matrix4x4 Fit(List<Vector3> p, List<Vector3> q)
        {
            var M = new double[4, 4]; var N = new double[3, 4];
            for (int k = 0; k < p.Count; k++)
            {
                double[] pp = { p[k].x, p[k].y, p[k].z, 1 };
                for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) M[r, c] += pp[r] * pp[c];
                for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) N[r, c] += q[k][r] * pp[c];
            }
            var Mm = new Matrix4x4(); for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) Mm[r, c] = (float)M[r, c];
            var Mi = Mm.inverse; var A = Matrix4x4.identity;
            for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) { double x = 0; for (int k = 0; k < 4; k++) x += N[r, k] * Mi[k, c]; A[r, c] = (float)x; }
            return A;
        }
    }
}
