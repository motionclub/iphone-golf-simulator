using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// HER FOREARM + HAND REBUILT (2026-11-23, work/everyday-audit-1123/hands/HANDS_DIAGNOSIS.md; Adnan: "rebuild ... the female's arm").
    /// Her authored forearm and hand cannot bend: about a quarter of his vertices, a lopsided elbow blend 3 cm off the joint, the wrist bend
    /// zone a centimetre up the forearm and different left and right, the bone 14 mm off the forearm's centre, fingers half his radius
    /// with joints between edge loops (a plain 45 degree hinge bend crumples them; his curl into a fist).
    /// His forearm and hand skin (the structure that bends well) is carried onto HER bones at load: every vertex goes through the bind pose
    /// of each bone that moves it (his bone space -> scaled to her proportions -> her bone space), so it lands on her skeleton, takes her
    /// bones by name, and follows her clips. Her own forearm and hand triangles are dropped; their vertices stay (every index other data
    /// keeps is still valid) but sit on the new surface; the new ones are APPENDED and the gap at her elbow is closed with a strip between
    /// her elbow ring and his. Per-vertex data comes from her nearest arm vertex. FEMALE_ARM_TRANSPLANT=0 (Editor) switches it off.
    public static class HeroArmTransplant
    {
        static readonly Dictionary<Mesh, Mesh> cache = new Dictionary<Mesh, Mesh>();
        /// His forearm / hand / fingers across the bone on her (along it: her bone lengths).
        public static float RadialFore = .80f, RadialHand = .86f, RadialFinger = .84f;
        /// Rounds of smoothing that spread her thumb / knuckle placement over the palm (0: none).
        public static int SmoothSteps = 30;
        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Little" };
        static readonly string[] Segs = { "Proximal", "Intermediate", "Distal" };

        static float Env(string n, float d) => float.TryParse(Environment.GetEnvironmentVariable(n), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return Environment.GetEnvironmentVariable("FEMALE_ARM_TRANSPLANT") != "0";
#else
                return true;
#endif
            }
        }

        static bool ArmBone(string n, string side) => n.StartsWith(side) && (n == side + "LowerArm" || n == side + "Hand" || Digits.Any(d => n.Contains(d)));

        public static Mesh Prepare(SkinnedMeshRenderer body, bool female)
        {
            var her = body ? body.sharedMesh : null;
            if (!female || !Enabled || !her || !her.isReadable || her.name.Contains("(his forearm + hand)")) return her;
            if (cache.TryGetValue(her, out var ready) && ready) return ready;
            var prefab = Resources.Load<GameObject>(GolfArcade.Game.HeroAssets.Match(false));
            var mlook = prefab ? prefab.GetComponentInChildren<MatchHeroLook>(true) : null;
            var mbody = mlook ? mlook.body : null;
            var his = mbody ? HeroHandWeights.Prepare(mbody, false) : null;   // his hand as the game wears it (thumb-root weights)
            if (!his || !his.isReadable) { Debug.LogWarning("[HeroArmTransplant] his body mesh is not readable"); return her; }
#if UNITY_EDITOR
            RadialFore = Env("ARM_TRANSPLANT_FORE", RadialFore); RadialHand = Env("ARM_TRANSPLANT_HAND", RadialHand); RadialFinger = Env("ARM_TRANSPLANT_FINGER", RadialFinger); SmoothSteps = (int)Env("ARM_TRANSPLANT_SMOOTH", SmoothSteps);
#endif
            try
            {
                var t0 = Time.realtimeSinceStartup;
                var made = Build(body, her, mbody, his);
                if (made) { cache[her] = made; Debug.Log($"[HeroArmTransplant] built in {(Time.realtimeSinceStartup - t0) * 1000:F0} ms"); }
                return made ? made : her;
            }
            catch (Exception e) { Debug.LogException(e); return her; }
        }

        /// Nearest point lookup on a 1.5 cm grid.
        internal sealed class Grid
        {
            const float Cell = .015f;
            readonly Dictionary<Vector3Int, List<int>> cells = new Dictionary<Vector3Int, List<int>>();
            readonly IList<Vector3> pts;
            public Grid(IList<Vector3> p, IEnumerable<int> ids)
            {
                pts = p;
                foreach (int i in ids) { var k = Key(p[i]); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>(); l.Add(i); }
            }
            static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
            public int Nearest(Vector3 q)
            {
                var k = Key(q); int best = -1; float bd = float.MaxValue;
                for (int r = 1; r <= 8 && best < 0; r++)
                    for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                                if (cells.TryGetValue(new Vector3Int(k.x + x, k.y + y, k.z + z), out var l))
                                    foreach (int i in l) { float d = (pts[i] - q).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                return best;
            }
        }

        /// Closest point on a set of triangles (her old arm), optionally inside one texture island; returns its corners and barycentric weights.
        internal sealed class Surface
        {
            const float Cell = .015f;
            readonly Dictionary<Vector3Int, List<int>> cells = new Dictionary<Vector3Int, List<int>>();
            readonly Vector3[] v; readonly List<int> t; readonly int[] comp;
            public int Islands => comp.Distinct().Count();
            public Surface(Vector3[] verts, List<int> tris, Func<int, int> island)
            {
                v = verts; t = tris; comp = new int[tris.Count / 3];
                for (int i = 0; i < comp.Length; i++)
                {
                    comp[i] = island(i);
                    Vector3 a = v[t[3 * i]], b = v[t[3 * i + 1]], c = v[t[3 * i + 2]];
                    var lo = Key(Vector3.Min(a, Vector3.Min(b, c))); var hi = Key(Vector3.Max(a, Vector3.Max(b, c)));
                    for (int x = lo.x; x <= hi.x; x++) for (int y = lo.y; y <= hi.y; y++) for (int z = lo.z; z <= hi.z; z++)
                            { var k = new Vector3Int(x, y, z); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>(); l.Add(i); }
                }
            }
            static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
            public (int a, int b, int c, Vector3 w) Closest(Vector3 p, int island, out float dist)
            {
                var k = Key(p); int best = -1; float bd = float.MaxValue; Vector3 bw = Vector3.right; int found = -1;
                var seen = new HashSet<int>();
                for (int r = 0; r <= 10; r++)
                {
                    for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                            {
                                if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != r) continue;
                                if (!cells.TryGetValue(new Vector3Int(k.x + x, k.y + y, k.z + z), out var l)) continue;
                                foreach (int i in l)
                                {
                                    if (island >= 0 && comp[i] != island || !seen.Add(i)) continue;
                                    var w = Bary(p, v[t[3 * i]], v[t[3 * i + 1]], v[t[3 * i + 2]], out var q); float d = (q - p).sqrMagnitude;
                                    if (d < bd) { bd = d; best = i; bw = w; }
                                }
                            }
                    if (best >= 0 && found < 0) found = r;
                    if (found >= 0 && r >= found + 1) break;
                }
                if (best < 0) { dist = float.MaxValue; for (int i = 0; i < comp.Length; i++) if (island < 0 || comp[i] == island) { var w = Bary(p, v[t[3 * i]], v[t[3 * i + 1]], v[t[3 * i + 2]], out var q); float d = (q - p).sqrMagnitude; if (d < bd) { bd = d; best = i; bw = w; } } }
                dist = Mathf.Sqrt(bd);
                return best < 0 ? (0, 0, 0, Vector3.right) : (t[3 * best], t[3 * best + 1], t[3 * best + 2], bw);
            }
            /// Closest point on triangle abc (Ericson, Real-Time Collision Detection 5.1.5), as barycentric weights.
            static Vector3 Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 q)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0 && d2 <= 0) { q = a; return new Vector3(1, 0, 0); }
                Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0 && d4 <= d3) { q = b; return new Vector3(0, 1, 0); }
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0) { float x = d1 / (d1 - d3); q = a + x * ab; return new Vector3(1 - x, x, 0); }
                Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0 && d5 <= d6) { q = c; return new Vector3(0, 0, 1); }
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0 && d2 >= 0 && d6 <= 0) { float x = d2 / (d2 - d6); q = a + x * ac; return new Vector3(1 - x, 0, x); }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { float x = (d4 - d3) / ((d4 - d3) + (d5 - d6)); q = b + x * (c - b); return new Vector3(0, 1 - x, x); }
                float den = 1 / (va + vb + vc), vv = vb * den, ww = vc * den; q = a + ab * vv + ac * ww; return new Vector3(1 - vv - ww, vv, ww);
            }
        }

        static Mesh Build(SkinnedMeshRenderer body, Mesh her, SkinnedMeshRenderer mbody, Mesh his)
        {
            string[] fName = body.bones.Select(b => b ? b.name : "").ToArray(), mName = mbody.bones.Select(b => b ? b.name : "").ToArray();
            var fIndex = new Dictionary<string, int>(); for (int i = 0; i < fName.Length; i++) if (fName[i] != "" && !fIndex.ContainsKey(fName[i])) fIndex[fName[i]] = i;
            var mIndex = new Dictionary<string, int>(); for (int i = 0; i < mName.Length; i++) if (mName[i] != "" && !mIndex.ContainsKey(mName[i])) mIndex[mName[i]] = i;
            Matrix4x4[] fBind = her.bindposes, mBind = his.bindposes;
            bool FHas(string n) => fIndex.TryGetValue(n, out var i) && i < fBind.Length;
            bool MHas(string n) => mIndex.TryGetValue(n, out var i) && i < mBind.Length;
            Vector3 FP(string n) => fBind[fIndex[n]].inverse.GetColumn(3);
            Vector3 MP(string n) => mBind[mIndex[n]].inverse.GetColumn(3);

            Vector3[] fV = her.vertices, mV = his.vertices, fN = her.normals, mN = his.normals;
            BoneWeight[] fW = her.boneWeights, mW = his.boneWeights;
            int n0 = fV.Length, m0 = mV.Length;
            if (fW.Length != n0 || mW.Length != m0) return null;
            var newV = new List<Vector3>(fV); var newN = new List<Vector3>(fN != null && fN.Length == n0 ? fN : new Vector3[n0]); var newW = new List<BoneWeight>(fW);
            var tris = new List<int>[her.subMeshCount]; for (int s = 0; s < her.subMeshCount; s++) tris[s] = new List<int>(her.GetTriangles(s));
            var appended = new List<(int sub, int a, int b, int c)>();
            var proj = new List<(int a, int b, int c, Vector3 w)>();   // for each appended vertex: the point of her old arm surface its UVs / colours / tangent come from
            int dropped = 0, added = 0, bridged = 0;
            Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
            (Vector3Int, Vector3Int) EK(Vector3 a, Vector3 b)
            {
                var ka = K(a); var kb = K(b);
                return ka.x < kb.x || ka.x == kb.x && (ka.y < kb.y || ka.y == kb.y && ka.z <= kb.z) ? (ka, kb) : (kb, ka);
            }

            foreach (string side in new[] { "Left", "Right" })
            {
                if (!FHas(side + "LowerArm") || !FHas(side + "Hand") || !MHas(side + "LowerArm") || !MHas(side + "Hand")) continue;
                // ---- per bone: his mesh space -> his bone space -> scaled to her proportions -> her mesh space
                var chain = new List<string> { side + "LowerArm", side + "Hand" };
                foreach (var d in Digits) foreach (var sg in Segs) chain.Add(side + d + sg);
                // Per bone: his mesh space -> hers. 11-23 v2: placed by joint POSITIONS and bone DIRECTIONS only (each bone's twist comes from
                // its parent), so neighbouring bones agree on the skin they share. (v1 used each rig's own bone frames: her thumb bones are
                // turned 80-126 degrees from his, which tore the thumb base and laid his thumb on its side.)
                var map = new Dictionary<string, Matrix4x4>();
                Matrix4x4 Lin(Quaternion r, Vector3 dir, float ka, float kr)   // r * (kr across dir, ka along it)
                {
                    var S = Matrix4x4.identity;
                    for (int rr = 0; rr < 3; rr++) for (int c = 0; c < 3; c++) S[rr, c] = (rr == c ? kr : 0) + (ka - kr) * dir[rr] * dir[c];
                    return Matrix4x4.Rotate(r) * S;
                }
                Matrix4x4 Place(Vector3 her0, Matrix4x4 lin, Vector3 his0) => Matrix4x4.Translate(her0) * lin * Matrix4x4.Translate(-his0);
                Quaternion Frame(Vector3 fwd, Vector3 acr) => Quaternion.LookRotation(fwd, Vector3.ProjectOnPlane(acr, fwd));
                Vector3 hisElbow = MP(side + "LowerArm"), hisWrist = MP(side + "Hand"), herElbow = FP(side + "LowerArm"), herWrist = FP(side + "Hand");
                bool Both(string n) => FHas(side + n) && MHas(side + n);
                if (!Both("MiddleProximal") || !Both("IndexProximal") || !Both("LittleProximal")) continue;
                Vector3 hisAcr = MP(side + "IndexProximal") - MP(side + "LittleProximal"), herAcr = FP(side + "IndexProximal") - FP(side + "LittleProximal");
                // forearm
                var rFore = Frame(herWrist - herElbow, herAcr) * Quaternion.Inverse(Frame(hisWrist - hisElbow, hisAcr));
                map[side + "LowerArm"] = Place(herElbow, Lin(rFore, (hisWrist - hisElbow).normalized, (herWrist - herElbow).magnitude / (hisWrist - hisElbow).magnitude, RadialFore), hisElbow);
                var elbowRigid = Place(herElbow, Matrix4x4.Rotate(rFore), hisElbow);   // any other bone at the elbow (the upper arm's share)
                // hand: the best affine fit of his wrist, knuckles and thumb root onto hers, kept RadialHand thick across the palm
                var rHand = Frame(FP(side + "MiddleProximal") - herWrist, herAcr) * Quaternion.Inverse(Frame(MP(side + "MiddleProximal") - hisWrist, hisAcr));
                {
                    var hp = new List<Vector3>(); var hq = new List<Vector3>();
                    foreach (var n in new[] { "Hand", "IndexProximal", "MiddleProximal", "RingProximal", "LittleProximal", "ThumbProximal" }) if (Both(n)) { hp.Add(MP(side + n)); hq.Add(FP(side + n)); }
                    Vector3 hisNrm = Vector3.Cross(MP(side + "MiddleProximal") - hisWrist, hisAcr).normalized, herNrm = Vector3.Cross(FP(side + "MiddleProximal") - herWrist, herAcr).normalized;
                    float thick = .02f * RadialHand;
                    foreach (var n in new[] { "Hand", "MiddleProximal" }) { hp.Add(MP(side + n) + hisNrm * .02f); hq.Add(FP(side + n) + herNrm * thick); hp.Add(MP(side + n) - hisNrm * .02f); hq.Add(FP(side + n) - herNrm * thick); }
                    var M = new double[4, 4]; var N = new double[3, 4];
                    for (int k = 0; k < hp.Count; k++)
                    {
                        double[] pp = { hp[k].x, hp[k].y, hp[k].z, 1 };
                        for (int r2 = 0; r2 < 4; r2++) { for (int c = 0; c < 4; c++) M[r2, c] += pp[r2] * pp[c]; }
                        for (int r2 = 0; r2 < 3; r2++) for (int c = 0; c < 4; c++) N[r2, c] += hq[k][r2] * pp[c];
                    }
                    var Mm = new Matrix4x4(); for (int r2 = 0; r2 < 4; r2++) for (int c = 0; c < 4; c++) Mm[r2, c] = (float)M[r2, c];
                    var Mi = Mm.inverse; var A = Matrix4x4.identity;
                    for (int r2 = 0; r2 < 3; r2++) for (int c = 0; c < 4; c++) { double x = 0; for (int k = 0; k < 4; k++) x += N[r2, k] * Mi[k, c]; A[r2, c] = (float)x; }
                    map[side + "Hand"] = A;
                    float err = 0; for (int k = 0; k < hp.Count; k++) err = Mathf.Max(err, (A.MultiplyPoint3x4(hp[k]) - hq[k]).magnitude);
                    Debug.Log($"[HeroArmTransplant] {side} hand fit: worst joint {err * 1000:0.0} mm");
                }
                // fingers and thumb: each along her bone, its twist carried from the bone before it
                var lengths = new System.Text.StringBuilder();
                foreach (var dg in Digits)
                {
                    var rP = rHand;
                    for (int j = 0; j < 3; j++)
                    {
                        string b = side + dg + Segs[j]; if (!FHas(b) || !MHas(b)) break;
                        string nx = j < 2 ? side + dg + Segs[j + 1] : null, pv = j > 0 ? side + dg + Segs[j - 1] : null;
                        Vector3 mD, fD;
                        if (nx != null && FHas(nx) && MHas(nx)) { mD = MP(nx) - MP(b); fD = FP(nx) - FP(b); }
                        else if (pv != null) { mD = MP(b) - MP(pv); fD = FP(b) - FP(pv); }
                        else break;
                        var rB = Quaternion.FromToRotation(rP * mD, fD) * rP;
                        map[b] = Place(FP(b), Lin(rB, mD.normalized, Mathf.Clamp(fD.magnitude / Mathf.Max(1e-5f, mD.magnitude), .6f, 1.4f), dg == "Thumb" ? RadialFinger * 1.05f : RadialFinger), MP(b));
                        rP = rB; lengths.Append($"{dg}{j} {fD.magnitude / Mathf.Max(1e-5f, mD.magnitude):0.00} ");
                    }
                }
                // how far each child's map is from its parent's at the joint they share (a large gap folds the skin there)
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var dg in Digits) for (int j = 0; j < 3; j++)
                        {
                            string b = side + dg + Segs[j], par = j == 0 ? side + "Hand" : side + dg + Segs[j - 1];
                            if (!map.ContainsKey(b) || !map.ContainsKey(par)) continue;
                            sb.Append($"{dg}{j} {(map[par].MultiplyPoint3x4(MP(b)) - map[b].MultiplyPoint3x4(MP(b))).magnitude * 1000:0}mm ");
                        }
                    Debug.Log($"[HeroArmTransplant] {side} joint gaps: {sb}");
                    Debug.Log($"[HeroArmTransplant] {side} her/his bone lengths: {lengths}  knuckle span {herAcr.magnitude / hisAcr.magnitude:0.00}  palm {(FP(side + "MiddleProximal") - herWrist).magnitude / (MP(side + "MiddleProximal") - hisWrist).magnitude:0.00}  forearm {(herWrist - herElbow).magnitude / (hisWrist - hisElbow).magnitude:0.00}");
                }
                bool InRegion(BoneWeight w, string[] names)
                {
                    float s = 0;
                    void Add(int i, float x) { if (x > 0 && i >= 0 && i < names.Length && ArmBone(names[i], side)) s += x; }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    return s >= .5f;
                }
                // ---- her region: drop its triangles; the elbow ring = vertices on edges shared with a kept triangle
                var fIn = new bool[n0]; for (int v = 0; v < n0; v++) fIn[v] = InRegion(fW[v], fName);
                var regionEdges = new Dictionary<(Vector3Int, Vector3Int), (int a, int b)>(); var keptEdges = new HashSet<(Vector3Int, Vector3Int)>();
                var subCount = new int[tris.Length]; var rt = new List<int>();
                for (int s = 0; s < tris.Length; s++)
                {
                    var t = tris[s]; var keep = new List<int>(t.Count);
                    for (int i = 0; i < t.Count; i += 3)
                    {
                        int a = t[i], b = t[i + 1], c = t[i + 2];
                        if (a < n0 && b < n0 && c < n0 && fIn[a] && fIn[b] && fIn[c])
                        {
                            regionEdges[EK(fV[a], fV[b])] = (a, b); regionEdges[EK(fV[b], fV[c])] = (b, c); regionEdges[EK(fV[c], fV[a])] = (c, a);
                            dropped++; subCount[s]++; rt.Add(a); rt.Add(b); rt.Add(c); continue;
                        }
                        keptEdges.Add(EK(newV[a], newV[b])); keptEdges.Add(EK(newV[b], newV[c])); keptEdges.Add(EK(newV[c], newV[a]));
                        keep.Add(a); keep.Add(b); keep.Add(c);
                    }
                    tris[s] = keep;
                }
                var keptUse = new bool[n0];
                for (int s = 0; s < tris.Length; s++) foreach (int v in tris[s]) if (v < n0) keptUse[v] = true;
                int subMost = 0; for (int s = 1; s < subCount.Length; s++) if (subCount[s] > subCount[subMost]) subMost = s;
                var fRing = new List<int>(); var seen = new HashSet<Vector3Int>();
                foreach (var kv in regionEdges) if (keptEdges.Contains(kv.Key)) foreach (int v in new[] { kv.Value.a, kv.Value.b }) if (seen.Add(K(fV[v]))) fRing.Add(v);
                var fRegion = Enumerable.Range(0, n0).Where(v => fIn[v]).ToArray();
                var unused = fRegion.Where(v => !keptUse[v]).ToArray();
                // ---- his region onto her bones
                var mIn = new bool[m0]; for (int v = 0; v < m0; v++) mIn[v] = InRegion(mW[v], mName);
                var mTris = his.triangles; var use = new Dictionary<int, int>();
                var mRegionEdges = new Dictionary<(Vector3Int, Vector3Int), (int a, int b)>(); var mKeptEdges = new HashSet<(Vector3Int, Vector3Int)>();
                var mSel = new List<int>();
                for (int i = 0; i < mTris.Length; i += 3)
                {
                    int a = mTris[i], b = mTris[i + 1], c = mTris[i + 2];
                    if (mIn[a] && mIn[b] && mIn[c])
                    {
                        mSel.Add(a); mSel.Add(b); mSel.Add(c);
                        mRegionEdges[EK(mV[a], mV[b])] = (a, b); mRegionEdges[EK(mV[b], mV[c])] = (b, c); mRegionEdges[EK(mV[c], mV[a])] = (c, a);
                    }
                    else { mKeptEdges.Add(EK(mV[a], mV[b])); mKeptEdges.Add(EK(mV[b], mV[c])); mKeptEdges.Add(EK(mV[c], mV[a])); }
                }
                var mapN = map.ToDictionary(q => q.Key, q => q.Value.inverse.transpose);
                int Map(int mv)
                {
                    if (use.TryGetValue(mv, out var nv)) return nv;
                    var w = mW[mv]; Vector3 p = Vector3.zero, nrm = Vector3.zero; float tot = 0; var fw = new Dictionary<int, float>();
                    void Add(int bi, float bw)
                    {
                        if (bw <= 0 || bi < 0 || bi >= mName.Length) return; string bn = mName[bi];
                        if (!FHas(bn) || !MHas(bn)) return;
                        Matrix4x4 M, MN;
                        if (!map.TryGetValue(bn, out M)) { M = elbowRigid; MN = M.inverse.transpose; } else MN = mapN[bn];   // (an upper-arm share at the elbow: rigid about the elbow)
                        p += M.MultiplyPoint3x4(mV[mv]) * bw; if (mN != null && mN.Length == m0) nrm += MN.MultiplyVector(mN[mv]).normalized * bw; tot += bw;
                        int fi = fIndex[bn]; fw.TryGetValue(fi, out var x); fw[fi] = x + bw;
                    }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    if (tot <= 0) return -1;
                    p /= tot; nv = newV.Count; newV.Add(p); newN.Add(nrm.sqrMagnitude > 1e-12f ? nrm.normalized : Vector3.up);
                    var top = fw.OrderByDescending(q => q.Value).Take(4).ToArray(); float sum = top.Sum(q => q.Value); var o = new BoneWeight();
                    if (top.Length > 0) { o.boneIndex0 = top[0].Key; o.weight0 = top[0].Value / sum; }
                    if (top.Length > 1) { o.boneIndex1 = top[1].Key; o.weight1 = top[1].Value / sum; }
                    if (top.Length > 2) { o.boneIndex2 = top[2].Key; o.weight2 = top[2].Value / sum; }
                    if (top.Length > 3) { o.boneIndex3 = top[3].Key; o.weight3 = top[3].Value / sum; }
                    newW.Add(o); use[mv] = nv; proj.Add((0, 0, 0, Vector3.right)); added++;
                    return nv;
                }
                int firstHis = appended.Count;
                for (int i = 0; i < mSel.Count; i += 3)
                {
                    int a = Map(mSel[i]), b = Map(mSel[i + 1]), c = Map(mSel[i + 2]);
                    if (a >= 0 && b >= 0 && c >= 0) appended.Add((subMost, a, b, c));
                }
                // 11-23 v2: her rig's thumb root and knuckles are up to 4 cm from where her hand's proportions put them (left and right
                // differ), so the hand and the thumb maps disagree by that much on the skin they share. That difference is spread over the
                // palm (the displacement from the hand's own map is smoothed along his mesh for SmoothSteps rounds) instead of tearing at
                // the thenar crease. The forearm, the elbow and every finger past its knuckle keep their own map.
                if (map.TryGetValue(side + "Hand", out var handMap) && SmoothSteps > 0)
                {
                    var nb = new Dictionary<int, HashSet<int>>();
                    void Link(int x, int y) { if (!nb.TryGetValue(x, out var l)) nb[x] = l = new HashSet<int>(); l.Add(y); }
                    for (int i = firstHis; i < appended.Count; i++) { var (_, a, b2, c) = appended[i]; Link(a, b2); Link(b2, a); Link(b2, c); Link(c, b2); Link(c, a); Link(a, c); }
                    var free = new HashSet<int>(); var disp = new Dictionary<int, Vector3>();
                    string[] palmBones = { side + "Hand", side + "ThumbProximal", side + "IndexProximal", side + "MiddleProximal", side + "RingProximal", side + "LittleProximal", side + "ThumbIntermediate" };
                    foreach (var kv in use)
                    {
                        var w = mW[kv.Key]; float pw = 0;
                        void Acc(int bi, float x) { if (x > 0 && bi >= 0 && bi < mName.Length && System.Array.IndexOf(palmBones, mName[bi]) >= 0) pw += x; }
                        Acc(w.boneIndex0, w.weight0); Acc(w.boneIndex1, w.weight1); Acc(w.boneIndex2, w.weight2); Acc(w.boneIndex3, w.weight3);
                        disp[kv.Value] = newV[kv.Value] - handMap.MultiplyPoint3x4(mV[kv.Key]);
                        if (pw > .5f) free.Add(kv.Value);
                    }
                    for (int it = 0; it < SmoothSteps; it++)
                    {
                        var next = new Dictionary<int, Vector3>(disp);
                        foreach (int v in free) { if (!nb.TryGetValue(v, out var l) || l.Count == 0) continue; var sum = Vector3.zero; foreach (int u in l) sum += disp[u]; next[v] = disp[v] * .5f + sum / l.Count * .5f; }
                        disp = next;
                    }
                    foreach (var kv in use) if (free.Contains(kv.Value)) newV[kv.Value] = handMap.MultiplyPoint3x4(mV[kv.Key]) + disp[kv.Value];
                }
                var mRing = new List<int>(); var seenM = new HashSet<Vector3Int>();
                foreach (var kv in mRegionEdges) if (mKeptEdges.Contains(kv.Key)) foreach (int v in new[] { kv.Value.a, kv.Value.b }) if (use.ContainsKey(v) && seenM.Add(K(mV[v]))) mRing.Add(use[v]);
                // ---- per-vertex data from her nearest arm vertex; her dropped vertices sit on the new surface (and take its weights)
                // her old surface, in texture islands (vertices shared by index: Unity splits a vertex at every UV / normal seam)
                var uf = new int[n0]; for (int v = 0; v < n0; v++) uf[v] = v;
                int Find(int x) { while (uf[x] != x) { uf[x] = uf[uf[x]]; x = uf[x]; } return x; }
                for (int t = 0; t < rt.Count; t += 3) { uf[Find(rt[t + 1])] = Find(rt[t]); uf[Find(rt[t + 2])] = Find(rt[t]); }
                var surf = new Surface(fV, rt, t => Find(rt[3 * t]));
                foreach (var kv in use) proj[kv.Value - n0] = surf.Closest(newV[kv.Value], -1, out _);
                // a triangle across an island seam gets its own copies of the odd vertices, projected inside the island of the others
                var dup = new Dictionary<(int, int), int>(); int split = 0;
                for (int i = firstHis; i < appended.Count; i++)
                {
                    var (sub, a, b, c) = appended[i];
                    int ca = Find(proj[a - n0].a), cb = Find(proj[b - n0].a), cc = Find(proj[c - n0].a);
                    if (ca == cb && cb == cc) continue;
                    int target = ca == cb || ca == cc ? ca : cb == cc ? cb : ca;
                    int Fix(int v, int comp)
                    {
                        if (Find(proj[v - n0].a) == comp) return v;
                        if (dup.TryGetValue((v, comp), out var d)) return d;
                        d = newV.Count; newV.Add(newV[v]); newN.Add(newN[v]); newW.Add(newW[v]); proj.Add(surf.Closest(newV[v], comp, out _)); dup[(v, comp)] = d; split++;
                        return d;
                    }
                    appended[i] = (sub, Fix(a, target), Fix(b, target), Fix(c, target));
                }
                Debug.Log($"[HeroArmTransplant] {side}: {surf.Islands} texture islands on her old arm, {split} seam vertices split");
                var newGrid = new Grid(newV, use.Values.ToList());
                foreach (int v in unused)
                {
                    int q = newGrid.Nearest(fV[v]); if (q < 0) continue;
                    newV[v] = newV[q]; newN[v] = newN[q]; newW[v] = newW[q];
                }
                // ---- the strip between her elbow ring and his, both in order round her forearm's axis
                if (fRing.Count >= 3 && mRing.Count >= 3)
                {
                    Vector3 E = FP(side + "LowerArm"), Wr = FP(side + "Hand"); var ax = (Wr - E).normalized;
                    var refv = Vector3.Cross(ax, Mathf.Abs(ax.y) < .9f ? Vector3.up : Vector3.right).normalized; var refw = Vector3.Cross(ax, refv);
                    float Ang(int v) { var d = newV[v] - E; return Mathf.Atan2(Vector3.Dot(d, refw), Vector3.Dot(d, refv)); }
                    float a0 = fRing.Min(Ang);
                    float U(int v) { float a = Ang(v) - a0; while (a < 0) a += 2 * Mathf.PI; while (a >= 2 * Mathf.PI) a -= 2 * Mathf.PI; return a; }
                    var A = fRing.OrderBy(U).Select(v => (v, a: U(v))).ToList(); var B = mRing.OrderBy(U).Select(v => (v, a: U(v))).ToList();
                    A.Add((A[0].v, A[0].a + 2 * Mathf.PI)); B.Add((B[0].v, B[0].a + 2 * Mathf.PI));
                    int i = 0, j = 0, na = A.Count - 1, nb = B.Count - 1;
                    while (i < na || j < nb)
                    {
                        bool advA = j >= nb || (i < na && A[i + 1].a <= B[j + 1].a);
                        int a = A[i].v, b = B[j].v, c = advA ? A[i + 1].v : B[j + 1].v;
                        var nrm = Vector3.Cross(newV[b] - newV[a], newV[c] - newV[a]); var mid = (newV[a] + newV[b] + newV[c]) / 3; var outw = Vector3.ProjectOnPlane(mid - E, ax);
                        if (nrm.sqrMagnitude > 1e-14f) { if (Vector3.Dot(nrm, outw) >= 0) appended.Add((subMost, a, b, c)); else appended.Add((subMost, a, c, b)); bridged++; }
                        if (advA) i++; else j++;
                    }
                }
                {   // diagnostic: split vertices (same place) whose normals disagree = hard edges in the shading
                    var byPos = new Dictionary<Vector3Int, List<int>>();
                    foreach (var v in use.Values) { var k2 = K(newV[v]); if (!byPos.TryGetValue(k2, out var l)) byPos[k2] = l = new List<int>(); l.Add(v); }
                    int groups = 0, hard = 0; foreach (var l in byPos.Values) { if (l.Count < 2) continue; groups++; float mx = 0; for (int x = 1; x < l.Count; x++) mx = Mathf.Max(mx, Vector3.Angle(newN[l[0]], newN[l[x]])); if (mx > 15) hard++; }
                    Debug.Log($"[HeroArmTransplant] {side}: {use.Count} vertices at {byPos.Count} places, {groups} split, {hard} with normals > 15 deg apart");
                }
                Debug.Log($"[HeroArmTransplant] {side}: her ring {fRing.Count}, his ring {mRing.Count}, his vertices {use.Count}, her dropped vertices {unused.Length}");
            }
            if (added == 0) return null;
            int total = newV.Count;
            var made = UnityEngine.Object.Instantiate(her); made.name = her.name + " (his forearm + hand)"; made.hideFlags = HideFlags.DontSave;
            var shapes = new List<(string name, float w, Vector3[] d, Vector3[] dn, Vector3[] dt)>();   // the appended vertices do not move with a blend shape
            for (int sh = 0; sh < her.blendShapeCount; sh++) for (int fr = 0; fr < her.GetBlendShapeFrameCount(sh); fr++)
                {
                    var d = new Vector3[n0]; var dn = new Vector3[n0]; var dt = new Vector3[n0]; her.GetBlendShapeFrameVertices(sh, fr, d, dn, dt);
                    Array.Resize(ref d, total); Array.Resize(ref dn, total); Array.Resize(ref dt, total); shapes.Add((her.GetBlendShapeName(sh), her.GetBlendShapeFrameWeight(sh, fr), d, dn, dt));
                }
            made.ClearBlendShapes();
            for (int s = 0; s < made.subMeshCount; s++) made.SetTriangles(new int[0], s, false);
            if (total > 65535) made.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            made.SetVertices(newV); made.SetNormals(newN);
            Vector4 At(IList<Vector4> l, (int a, int b, int c, Vector3 w) q) => l[q.a] * q.w.x + l[q.b] * q.w.y + l[q.c] * q.w.z;
            var tan = her.tangents; if (tan != null && tan.Length == n0) { var t = new List<Vector4>(tan); foreach (var q in proj) { var x = At(tan, q); var d = ((Vector3)x).normalized; t.Add(new Vector4(d.x, d.y, d.z, tan[q.a].w)); } made.SetTangents(t); }
            for (int ch = 0; ch < 8; ch++)
            {
                var attr = (UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch); if (!her.HasVertexAttribute(attr)) continue;
                var l = new List<Vector4>(); her.GetUVs(ch, l); if (l.Count != n0) continue;
                foreach (var q in proj) l.Add(At(l, q));
                int dim = her.GetVertexAttributeDimension(attr);
                if (dim == 2) made.SetUVs(ch, l.Select(q => (Vector2)q).ToList()); else if (dim == 3) made.SetUVs(ch, l.Select(q => (Vector3)q).ToList()); else made.SetUVs(ch, l);
            }
            var col = her.colors; if (col != null && col.Length == n0) { var c = new List<Color>(col); foreach (var q in proj) c.Add(col[q.a] * q.w.x + col[q.b] * q.w.y + col[q.c] * q.w.z); made.SetColors(c); }
            made.boneWeights = newW.ToArray(); made.bindposes = her.bindposes;
            foreach (var (sub, a, b, c) in appended) { tris[sub].Add(a); tris[sub].Add(b); tris[sub].Add(c); }
            made.subMeshCount = tris.Length; for (int s = 0; s < tris.Length; s++) made.SetTriangles(tris[s], s, false);
            foreach (var sh in shapes) made.AddBlendShapeFrame(sh.name, sh.w, sh.d, sh.dn, sh.dt);
            made.RecalculateBounds();
            // other data keyed by her authored vertex count / index triplets: the appended vertices come after them
            if (HeroHandShape.Subdivided.TryGetValue(n0, out var prev)) HeroHandShape.Subdivided[total] = prev;
            else HeroHandShape.Subdivided[total] = (n0, new int[0], new int[0]);
            Debug.Log($"[HeroArmTransplant] her forearms + hands: dropped {dropped} triangles, added {added} vertices, {appended.Count} triangles ({bridged} in the elbow strips); radial {RadialFore}/{RadialHand}/{RadialFinger}");
            return made;
        }
    }
}
