using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// GARMENT LINING 12-04 (work/menu-poses-1204; Adnan 12-03: "the tennis serve from the front you can see the shoulder ripping"): a
    /// garment-only rip corrective for the six heroes' outfits. The skin an outfit covers is not drawn while it is worn (Hero1130Body's hidden
    /// list), so wherever the cloth lifts off the body at an opening (the serve and golf-finish armpit / shoulder, a skirt hem in a crouch) the
    /// viewer looked past the sleeve into nothing: a see-through gap (the rip audit's "hole"). The lining is that covered surface as the
    /// garment's own inner layer: the hidden triangles near an opening, 1 mm out from the skin, on the skin's own bone weights (it never
    /// parts from the body), drawn in the covering garment's material, colour and locker tint (registered as that garment's part, so
    /// MatchHeroLook dresses and recolours it with it). A gap now shows the inside of the shirt, as a real one does.
    /// Body, face and skin assets, the hidden list and the rig are untouched. Built once per body mesh x outfit (cached); only the hidden
    /// triangles within Reach (geodesic, from the drawn skin) of an opening: the middle of a panel can never be seen.
    /// HERO_1130_LINING=0 = off; HERO_1130_LINING_MM (offset, default 1), HERO_1130_LINING_CM (reach, default 16).
    public static class Hero1130Lining
    {
        public static bool On = Environment.GetEnvironmentVariable("HERO_1130_LINING") != "0";
        public static float Offset = Env("HERO_1130_LINING_MM", 1f) / 1000f;
        public static float Reach = Env("HERO_1130_LINING_CM", 16f) / 100f;
        /// Also line the TUCK band (skin drawn under the cloth at its openings, pulled in by the outfit's tuck): where that skin would push out
        /// through the cloth in a pose, the lining over it (at its rest place, out of the tuck) shows cloth. HERO_1130_LINING_TUCK=0 = hidden skin only.
        public static bool Tuck = Environment.GetEnvironmentVariable("HERO_1130_LINING_TUCK") != "0";
        public const string Prefix = "Hero1130_Lining_";
        static readonly Dictionary<(Mesh, string, bool), List<(string part, Mesh mesh)>> cache = new();

        static float Env(string k, float d) => float.TryParse(Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;

        /// Adds the lining pieces under `body` next to its garments (and to `garments`, as the covering part). `full` = the body mesh before the cut.
        public static void Add(SkinnedMeshRenderer body, Mesh full, string sport, int[] hidden, List<(string part, SkinnedMeshRenderer r)> garments, int[] tuckIdx = null)
        {
            if (!On || !body || !full || hidden == null || hidden.Length == 0 || garments == null || garments.Count == 0) return;
            var pieces = Build(full, sport, hidden, Tuck ? tuckIdx : null, garments);
            if (pieces == null) return;
            foreach (var (part, mesh) in pieces)
            {
                SkinnedMeshRenderer src = null; foreach (var g in garments) if (g.part == part && g.r) { src = g.r; break; }
                if (!src || !mesh) continue;
                var node = new GameObject(Prefix + part); node.transform.SetParent(body.transform.parent, false);
                node.transform.localPosition = body.transform.localPosition; node.transform.localRotation = body.transform.localRotation; node.transform.localScale = body.transform.localScale;
                node.layer = body.gameObject.layer;
                var r = node.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = mesh; r.bones = body.bones; r.rootBone = body.rootBone; r.localBounds = body.localBounds; r.updateWhenOffscreen = true; r.quality = SkinQuality.Bone4;
                r.sharedMaterial = new Material(src.sharedMaterial) { name = src.sharedMaterial.name.Replace(" (hero)", "") + " lining (hero)" };
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // inside the garment: its shadow is the garment's
                garments.Add((part, r));
            }
        }

        static List<(string, Mesh)> Build(Mesh full, string sport, int[] hidden, int[] tuckIdx, List<(string part, SkinnedMeshRenderer r)> garments)
        {
            if (cache.TryGetValue((full, sport, tuckIdx != null), out var hit)) { bool ok = true; foreach (var p in hit) ok &= p.mesh; if (ok) return hit; }
            int nv = full.vertexCount; var v = full.vertices; var nrm = full.normals;
            if (nrm == null || nrm.Length != nv) return null;
            var hid = new bool[nv]; foreach (var i in hidden) if (i >= 0 && i < nv) hid[i] = true;
            var lin = (bool[])hid.Clone(); if (tuckIdx != null) foreach (var i in tuckIdx) if (i >= 0 && i < nv) lin[i] = true;
            // welded vertex ids (UV seams split the skin): the geodesic walk crosses seams
            var weld = new int[nv]; var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < nv; i++) { var k = Vector3Int.RoundToInt(v[i] * 10000f); if (!at.TryGetValue(k, out var w)) at[k] = w = i; weld[i] = w; }
            var tris = new List<int>(); for (int s = 0; s < full.subMeshCount; s++) tris.AddRange(full.GetTriangles(s));
            var adj = new Dictionary<int, List<int>>();
            void Link(int a, int b) { if (!adj.TryGetValue(a, out var l)) adj[a] = l = new List<int>(4); l.Add(b); }
            for (int k = 0; k + 2 < tris.Count; k += 3)
                for (int j = 0; j < 3; j++) { int a = weld[tris[k + j]], b = weld[tris[k + (j + 1) % 3]]; Link(a, b); Link(b, a); }
            // geodesic distance from the drawn skin (multi-source Dijkstra over the welded skin)
            var drawnW = new HashSet<int>(); for (int i = 0; i < nv; i++) if (!hid[i]) drawnW.Add(weld[i]);
            var dist = new Dictionary<int, float>(); var open = new SortedSet<(float d, int i)>();
            foreach (var w in drawnW) { dist[w] = 0; open.Add((0, w)); }
            while (open.Count > 0)
            {
                var (d, i) = open.Min; open.Remove(open.Min);
                if (d > Reach) break;
                if (!adj.TryGetValue(i, out var l)) continue;
                foreach (var j in l)
                {
                    float nd = d + (v[i] - v[j]).magnitude;
                    if (dist.TryGetValue(j, out var od)) { if (nd >= od) continue; open.Remove((od, j)); }
                    dist[j] = nd; open.Add((nd, j));
                }
            }
            float D(int i) => dist.TryGetValue(weld[i], out var x) ? x : float.MaxValue;
            // covering garment per triangle: the nearest garment vertex (garment meshes share the body's mesh space: same node transform)
            const float cell = .04f; var grid = new Dictionary<Vector3Int, List<(Vector3 p, int part)>>(); var parts = new List<string>();
            Vector3Int C(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            foreach (var (part, r) in garments)
            {
                if (!r || !r.sharedMesh || parts.Contains(part)) continue;
                int pi = parts.Count; parts.Add(part);
                foreach (var p in r.sharedMesh.vertices) { var c = C(p); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<(Vector3, int)>(); l.Add((p, pi)); }
            }
            if (parts.Count == 0) return null;
            var byPart = new List<int>[parts.Count]; for (int i = 0; i < byPart.Length; i++) byPart[i] = new List<int>();
            for (int k = 0; k + 2 < tris.Count; k += 3)
            {
                int a = tris[k], b = tris[k + 1], c = tris[k + 2];
                if (!(lin[a] && lin[b] && lin[c])) continue;
                if (Mathf.Min(D(a), Mathf.Min(D(b), D(c))) > Reach) continue;
                var m = (v[a] + v[b] + v[c]) / 3f; var cc = C(m); int best = -1; float bd = float.MaxValue;
                for (int rr = 1; rr <= 3 && best < 0; rr++)
                    for (int x = -rr; x <= rr; x++) for (int y = -rr; y <= rr; y++) for (int z = -rr; z <= rr; z++)
                        if (grid.TryGetValue(new Vector3Int(cc.x + x, cc.y + y, cc.z + z), out var l)) foreach (var g in l) { float dd = (g.p - m).sqrMagnitude; if (dd < bd) { bd = dd; best = g.part; } }
                if (best < 0) continue;
                byPart[best].Add(a); byPart[best].Add(b); byPart[best].Add(c);
            }
            var bpv = full.GetBonesPerVertex(); var all = full.GetAllBoneWeights(); var start = new int[nv + 1];
            for (int i = 0; i < nv; i++) start[i + 1] = start[i] + bpv[i];
            var uv = full.uv; bool hasUv = uv != null && uv.Length == nv;
            var result = new List<(string, Mesh)>(); int total = 0;
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var t = byPart[pi]; if (t.Count == 0) continue;
                var map = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>();
                var counts = new List<byte>(); var weights = new List<BoneWeight1>(); var idx = new int[t.Count];
                for (int k = 0; k < t.Count; k++)
                {
                    int s = t[k];
                    if (!map.TryGetValue(s, out var o))
                    {
                        o = map[s] = pv.Count; pv.Add(v[s] + nrm[s] * Offset); pn.Add(nrm[s]); if (hasUv) pu.Add(uv[s]);
                        counts.Add(bpv[s]); for (int w = start[s]; w < start[s + 1]; w++) weights.Add(all[w]);
                    }
                    idx[k] = o;
                }
                var mesh = new Mesh { name = $"{full.name} lining {parts[pi]} ({sport})" };
                if (pv.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(pv); mesh.SetNormals(pn); if (hasUv) mesh.SetUVs(0, pu);
                mesh.SetTriangles(idx, 0, true);
                using (var nc = new Unity.Collections.NativeArray<byte>(counts.ToArray(), Unity.Collections.Allocator.Temp))
                using (var nw = new Unity.Collections.NativeArray<BoneWeight1>(weights.ToArray(), Unity.Collections.Allocator.Temp))
                    mesh.SetBoneWeights(nc, nw);
                mesh.bindposes = full.bindposes;
                if (hasUv) mesh.RecalculateTangents();
                result.Add((parts[pi], HeroMeshCache.Track(mesh, full))); total += t.Count / 3;
            }
            cache[(full, sport, tuckIdx != null)] = result;
            Debug.Log($"[Hero1130Lining] {full.name} {sport}{(tuckIdx != null ? " +tuck band" : "")}: {total} lining triangles within {Reach * 100:0} cm of an opening ({string.Join(", ", result.ConvertAll(p => p.Item1 + " " + p.Item2.triangles.Length / 3))}), {Offset * 1000:0.#} mm out");
            return result;
        }
    }
}
