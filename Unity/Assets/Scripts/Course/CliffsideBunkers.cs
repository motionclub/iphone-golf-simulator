using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish 11-24 pass 3 (cliffside session): real sunken bunkers. The course lays each bunker as a flat sand plate on top
    /// of continuous turf. Render-only (colliders and the ball's lie are untouched):
    ///   1. every turf render mesh is cut under the sand: triangles over a bunker are split (adaptively, down to ~0.35 yd near the
    ///      outline) and the pieces lying more than a rim's width inside the sand are dropped
    ///   2. the sand plate keeps only its rim (an apron ~0.6 yd wide at the old height, which hides the cut's small steps)
    ///   3. a new sand bowl fills the inside: a 0.4 yd grid following the old sand surface, dug deepest mid-bunker (up to ~0.6 yd,
    ///      a fifth of its inner width), smooth into the rim; it uses the bunker's own (world-mapped photo sand) material
    /// GOLF_BUNKER_REAL=0 keeps the old plates.
    public static class CliffsideBunkers
    {
        const int Layer = 30;
        const float Margin = .6f;   // rim apron width (yd)
        sealed class Bunker { public MeshRenderer r; public Material mat; public Bounds box; public List<(Vector2 a, Vector2 b)> rim = new(); public MeshCollider probe; public float inner; public bool flushTo; }
        static readonly List<Mesh> owned = new();

        public static void Apply(GameObject model)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_BUNKER_REAL") == "0" || !model) return;
            foreach (var m in owned) if (m) Object.Destroy(m); owned.Clear();
            var bunkers = new List<Bunker>(); var probes = new List<GameObject>();
            try
            {
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
                    if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !m.IsKeywordEnabled("_GOLF_SAND") || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                    // one bunker per connected piece of the sand mesh (a batch can hold several)
                    foreach (var piece in Pieces(mf.sharedMesh, r.transform))
                    {
                        var g = new GameObject("BUNKER_PROBE") { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
                        var pm = new Mesh(); pm.SetVertices(piece.v); pm.SetTriangles(piece.t, 0); pm.RecalculateBounds(); owned.Add(pm);
                        var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = pm; probes.Add(g);
                        var b = new Bunker { r = r, mat = m, box = pm.bounds, probe = mc, rim = piece.rim };
                        bunkers.Add(b);
                    }
                }
                if (bunkers.Count == 0) return;
                Physics.SyncTransforms();
                foreach (var b in bunkers)
                {
                    // inner width: the deepest point's distance from the rim, sampled on a coarse grid
                    float best = 0;
                    for (float x = b.box.min.x; x <= b.box.max.x; x += .5f)
                        for (float z = b.box.min.z; z <= b.box.max.z; z += .5f)
                            if (Inside(b, new Vector2(x, z))) best = Mathf.Max(best, RimDist(b, new Vector2(x, z)));
                    b.inner = best;
                }
                bunkers.RemoveAll(b => b.inner < Margin + .5f);   // slivers: leave them
                if (bunkers.Count == 0) return;

                int cut = 0, turfMeshes = 0;
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
                    if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || r.sharedMaterials.Length != 1) continue;
                    bool sand = m.IsKeywordEnabled("_GOLF_SAND"); if (!sand && (!m.HasProperty("_Surface") || m.GetFloat("_Surface") > 4.5f)) continue;
                    var near = new List<Bunker>(); foreach (var b in bunkers) { var bb = b.box; bb.Expand(1f); if (bb.Intersects(r.bounds)) near.Add(b); }
                    if (near.Count == 0) continue;
                    var mesh = Cut(mf.sharedMesh, r.transform, near, sand ? Margin : Margin * .8f, out int dropped);
                    if (dropped == 0) { Object.Destroy(mesh); continue; }
                    mf.sharedMesh = mesh; owned.Add(mesh); cut += dropped; turfMeshes++;
                }
                // the sand's rim apron sat proud of the turf (a visible plate edge): with the turf and sand now finely cut round the
                // rim, the apron (and the bowl's edge) comes down flush onto the turf
                if (System.Environment.GetEnvironmentVariable("GOLF_BUNKER_FLUSH_RIM") == "1") Flush(model, bunkers);   // off: it bared the cut's staircase as terraces
                var holder = new GameObject("Cliffside bunker bowls"); holder.transform.SetParent(model.transform, true);   // keep world space: the course model is scaled (yd per m)
                foreach (var b in bunkers) Bowl(b, holder.transform);
                Debug.Log($"[CliffsideBunkers] {bunkers.Count} bunkers sunk: {cut} turf/sand pieces cut out of {turfMeshes} meshes, bowls up to {MaxDepth(bunkers):F2} yd deep");
            }
            finally { foreach (var g in probes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
        }

        static void Flush(GameObject model, List<Bunker> bs)
        {
            const int TL = 27; var probes = new List<GameObject>(); var sands = new List<MeshFilter>();
            try
            {
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>(); if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !mf || !mf.sharedMesh) continue;
                    if (m.IsKeywordEnabled("_GOLF_SAND")) { if (mf.sharedMesh.name.EndsWith("(bunkers cut)")) sands.Add(mf); continue; }
                    if (!m.HasProperty("_Surface") || m.GetFloat("_Surface") > 4.5f) continue;
                    var g = new GameObject("BUNKER_TURF_PROBE") { layer = TL, hideFlags = HideFlags.HideAndDontSave };
                    g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                    g.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; probes.Add(g);
                }
                Physics.SyncTransforms();
                int lowered = 0;
                foreach (var mf in sands)
                {
                    var mesh = mf.sharedMesh; var v = mesh.vertices; var tr = mf.transform; bool ch = false;
                    for (int i = 0; i < v.Length; i++)
                    {
                        var w = tr.TransformPoint(v[i]);
                        if (Physics.Raycast(w + Vector3.up * .5f, Vector3.down, out var h, 1.2f, 1 << TL, QueryTriggerInteraction.Ignore) && w.y > h.point.y + .02f)
                        { w.y = h.point.y + .015f; v[i] = tr.InverseTransformPoint(w); ch = true; lowered++; }
                    }
                    if (ch) { mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds(); }
                }
                foreach (var b in bs) b.flushTo = true;
                Debug.Log($"[CliffsideBunkers] sand rim flush onto the turf: {lowered} vertices");
            }
            finally { foreach (var g in probes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
        }

        static float Depth(Bunker b) => Mathf.Clamp((b.inner - Margin) * .22f, .3f, .75f);
        static float MaxDepth(List<Bunker> bs) { float d = 0; foreach (var b in bs) d = Mathf.Max(d, Depth(b)); return d; }

        sealed class Piece { public List<Vector3> v = new(); public List<int> t = new(); public List<(Vector2, Vector2)> rim = new(); }
        static List<Piece> Pieces(Mesh mesh, Transform tr)
        {
            var v = mesh.vertices; var t = mesh.triangles; var w = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) w[i] = tr.TransformPoint(v[i]);
            var weld = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(w[i] * 100); if (!weld.TryGetValue(k, out int j)) weld[k] = j = weld.Count; id[i] = j; }
            var pos = new Vector3[weld.Count]; for (int i = 0; i < v.Length; i++) pos[id[i]] = w[i];
            var par = new int[weld.Count]; for (int i = 0; i < par.Length; i++) par[i] = i;
            int F(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
            for (int q = 0; q < t.Length; q += 3) { int a = F(id[t[q]]), b = F(id[t[q + 1]]), c = F(id[t[q + 2]]); par[b] = a; par[F(c)] = a; }
            var edges = new Dictionary<long, int>();
            for (int q = 0; q < t.Length; q += 3) for (int e = 0; e < 3; e++) { int a = id[t[q + e]], b = id[t[q + (e + 1) % 3]]; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1; }
            var pieces = new Dictionary<int, Piece>();
            for (int q = 0; q < t.Length; q += 3)
            {
                int root = F(id[t[q]]); if (!pieces.TryGetValue(root, out var p)) pieces[root] = p = new Piece();
                for (int e = 0; e < 3; e++) { p.t.Add(p.v.Count); p.v.Add(pos[id[t[q + e]]]); }
            }
            foreach (var kv in edges)
            {
                if (kv.Value != 1) continue; int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                if (pieces.TryGetValue(F(a), out var p)) p.rim.Add((new Vector2(pos[a].x, pos[a].z), new Vector2(pos[b].x, pos[b].z)));
            }
            var list = new List<Piece>(); foreach (var p in pieces.Values) if (p.rim.Count >= 3) list.Add(p); return list;
        }

        static bool Inside(Bunker b, Vector2 p) => b.probe.Raycast(new Ray(new Vector3(p.x, b.box.max.y + 5, p.y), Vector3.down), out _, b.box.size.y + 10);
        static bool SandHeight(Bunker b, Vector2 p, out float y) { y = 0; if (b.probe.Raycast(new Ray(new Vector3(p.x, b.box.max.y + 5, p.y), Vector3.down), out var h, b.box.size.y + 10)) { y = h.point.y; return true; } return false; }
        static float RimDist(Bunker b, Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var (a, c) in b.rim) { var ab = c - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f)); best = Mathf.Min(best, (a + ab * t - p).sqrMagnitude); }
            return Mathf.Sqrt(best);
        }
        /// well inside some bunker (beyond the rim apron)?
        static bool Deep(List<Bunker> bs, Vector3 w, float margin)
        {
            var p = new Vector2(w.x, w.z);
            foreach (var b in bs) { if (p.x < b.box.min.x || p.x > b.box.max.x || p.y < b.box.min.z || p.y > b.box.max.z) continue; if (Inside(b, p) && RimDist(b, p) > margin) return true; }
            return false;
        }

        static bool Out(List<Bunker> bs, Vector3 w)
        {
            var p = new Vector2(w.x, w.z);
            foreach (var b in bs) { if (p.x < b.box.min.x - .5f || p.x > b.box.max.x + .5f || p.y < b.box.min.z - .5f || p.y > b.box.max.z + .5f) continue; if (Inside(b, p) || RimDist(b, p) < .5f) return false; }
            return true;
        }

        /// The mesh with every piece of it lying deep inside a bunker removed, splitting triangles near bunkers so the cut follows
        /// the outline to ~0.35 yd.
        struct V { public Vector3 p, n; public Vector2 uv; public Color c; }
        static Mesh Cut(Mesh src, Transform tr, List<Bunker> bs, float margin, out int dropped)
        {
            dropped = 0;
            var sv = src.vertices; var sn = src.normals; var suv = src.uv; var sc = src.colors; var st = src.triangles;
            bool hasN = sn != null && sn.Length == sv.Length, hasUV = suv != null && suv.Length == sv.Length, hasC = sc != null && sc.Length == sv.Length;
            var outV = new List<V>(); var outT = new List<int>();
            V Get(int i) => new V { p = sv[i], n = hasN ? sn[i] : Vector3.up, uv = hasUV ? suv[i] : Vector2.zero, c = hasC ? sc[i] : Color.white };
            V Mid(V a, V b) => new V { p = (a.p + b.p) * .5f, n = (a.n + b.n).normalized, uv = (a.uv + b.uv) * .5f, c = Color.Lerp(a.c, b.c, .5f) };
            int drop = 0;
            void Emit(V a, V b, V c) { int o = outV.Count; outV.Add(a); outV.Add(b); outV.Add(c); outT.Add(o); outT.Add(o + 1); outT.Add(o + 2); }
            bool Near(Vector3 wa, Vector3 wb, Vector3 wc)
            {
                var lo = Vector3.Min(wa, Vector3.Min(wb, wc)); var hi = Vector3.Max(wa, Vector3.Max(wb, wc));
                // near in plan AND at the sand's height (terrain shells far below a raised bunker are not cut)
                foreach (var b in bs) if (hi.x >= b.box.min.x - .3f && lo.x <= b.box.max.x + .3f && hi.z >= b.box.min.z - .3f && lo.z <= b.box.max.z + .3f && hi.y >= b.box.min.y - 1.5f && lo.y <= b.box.max.y + 1.5f) return true;
                return false;
            }
            void Rec(V a, V b, V c, int depth)
            {
                Vector3 wa = tr.TransformPoint(a.p), wb = tr.TransformPoint(b.p), wc = tr.TransformPoint(c.p);
                if (!Near(wa, wb, wc)) { Emit(a, b, c); return; }
                var centre = (wa + wb + wc) / 3f;
                bool d0 = Deep(bs, wa, margin), d1 = Deep(bs, wb, margin), d2 = Deep(bs, wc, margin), d3 = Deep(bs, centre, margin),
                     d4 = Deep(bs, (wa + wb) * .5f, margin), d5 = Deep(bs, (wb + wc) * .5f, margin), d6 = Deep(bs, (wc + wa) * .5f, margin);
                if (d0 && d1 && d2 && d3 && d4 && d5 && d6) { drop++; return; }
                float size = Mathf.Max((wa - wb).magnitude, Mathf.Max((wb - wc).magnitude, (wc - wa).magnitude));
                // only triangles that straddle the deep zone are split; one with no deep sample and too small to hide a bunker's
                // inside stays whole (rim bands round the bunkers were split for nothing)
                bool anyDeep = d0 || d1 || d2 || d3 || d4 || d5 || d6;
                if (!anyDeep && size < 3f) { Emit(a, b, c); return; }
                if (size < .5f || depth > 14) { Emit(a, b, c); return; }
                V ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                Rec(a, ab, ca, depth + 1); Rec(ab, b, bc, depth + 1); Rec(ca, bc, c, depth + 1); Rec(ab, bc, ca, depth + 1);
            }
            for (int q = 0; q < st.Length; q += 3) Rec(Get(st[q]), Get(st[q + 1]), Get(st[q + 2]), 0);
            dropped = drop;
            Debug.Log($"[CliffsideBunkers] cut {src.name}: {st.Length / 3} -> {outT.Count / 3} triangles ({drop} dropped)");
            var m = new Mesh { name = src.name + " (bunkers cut)", indexFormat = IndexFormat.UInt32 };
            var pv = new List<Vector3>(outV.Count); var pn = new List<Vector3>(outV.Count); var pu = new List<Vector2>(outV.Count); var pc = new List<Color>(outV.Count);
            foreach (var x in outV) { pv.Add(x.p); pn.Add(x.n); pu.Add(x.uv); pc.Add(x.c); }
            m.SetVertices(pv); m.SetNormals(pn); if (hasUV) m.SetUVs(0, pu); if (hasC) m.SetColors(pc); m.SetTriangles(outT, 0); m.RecalculateBounds();
            return m;
        }

        /// The sand bowl: a 0.4 yd grid over the bunker's inside, on the old sand surface, dug in.
        static void Bowl(Bunker b, Transform parent)
        {
            const float S = .4f; float depth = Depth(b), reach = Mathf.Clamp((b.inner - Margin) * .3f, .9f, 1.6f);   // steep faces near the lip, a flatter floor
            int nx = Mathf.CeilToInt(b.box.size.x / S) + 2, nz = Mathf.CeilToInt(b.box.size.z / S) + 2;
            var idx = new int[nx, nz]; var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    idx[i, k] = -1; var p = new Vector2(b.box.min.x - S + i * S, b.box.min.z - S + k * S);
                    if (!SandHeight(b, p, out float y)) continue;
                    float d = RimDist(b, p); if (d < .15f) continue;   // from just inside the rim, so the bowl meets the apron with no gap
                    float dig = (b.flushTo ? .06f : .012f) + depth * Mathf.SmoothStep(0, 1, Mathf.Clamp01((d - Margin * .6f) / reach));   // flushed rim: start a little lower so the bowl edge tucks under it
                    idx[i, k] = v.Count; v.Add(new Vector3(p.x, y - dig, p.y));
                }
            for (int i = 0; i < nx - 1; i++)
                for (int k = 0; k < nz - 1; k++)
                {
                    int a = idx[i, k], c = idx[i + 1, k], e = idx[i, k + 1], f = idx[i + 1, k + 1];
                    if (a >= 0 && e >= 0 && f >= 0) { t.Add(a); t.Add(e); t.Add(f); }
                    if (a >= 0 && f >= 0 && c >= 0) { t.Add(a); t.Add(f); t.Add(c); }
                    else if (a < 0 && c >= 0 && e >= 0 && f >= 0) { t.Add(c); t.Add(e); t.Add(f); }
                    else if (f < 0 && a >= 0 && c >= 0 && e >= 0) { t.Add(a); t.Add(e); t.Add(c); }
                }
            int filled = 0; foreach (var x in idx) if (x >= 0) filled++;
            Debug.Log($"[CliffsideBunkers] bowl: grid {nx}x{nz}, {filled} points on the sand, {t.Count / 3} triangles, inner {b.inner:F2} yd, box {b.box.center:F1} {b.box.size:F1}");
            if (t.Count == 0) return;
            var m = new Mesh { name = "Bunker bowl", indexFormat = IndexFormat.UInt32 }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals();
            // two-sided: from a low camera the steep near face looks away and was culled, baring the sea / rock under the island
            // top; its back is drawn as sand too
            { var nv = m.normals; int c0 = v.Count; var v2 = new List<Vector3>(v); v2.AddRange(v); var n2 = new List<Vector3>(nv); foreach (var x in nv) n2.Add(-x);
              var t2 = new List<int>(t); for (int q = 0; q < t.Count; q += 3) { t2.Add(t[q] + c0); t2.Add(t[q + 2] + c0); t2.Add(t[q + 1] + c0); }
              m.SetVertices(v2); m.SetNormals(n2); m.SetTriangles(t2, 0); }
            m.RecalculateBounds(); owned.Add(m);
            var go = new GameObject("Bunker bowl"); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = b.mat; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; r.lightProbeUsage = LightProbeUsage.Off;
        }
    }
}
