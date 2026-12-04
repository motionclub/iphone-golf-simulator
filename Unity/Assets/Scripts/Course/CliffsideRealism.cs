using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Course
{
    /// map-polish 11-24 (cliffside session): the Cliffside holes (7, 8, 9, 12, 15) brought to the realism standard
    /// beyond what GolfHoleRealism does on every course. Called from GolfHoleRealism.Apply on Cliffside only.
    /// GOLF_CLIFFSIDE_REAL=0 turns these extras off (the shared realism pass stays).
    public static class CliffsideRealism
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_REAL") != "0";

        public static void Apply(GameObject model, Hole hole)
        {
            if (!Enabled || !model || hole == null) return;
            // pass 2: the fairway/rough/tee turf a little more varied (patches, clumps, dry/lush tint scale with _RealTurf)
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                foreach (var m in r.sharedMaterials)
                    if (m && m.shader && m.shader.name == "GolfArcade/GolfGround" && m.HasProperty("_RealTurf") && m.GetFloat("_RealTurf") > .5f && m.GetFloat("_RealTurf") < 1.2f)
                    { float sf = m.GetFloat("_Surface"); if (sf < 1.5f || sf > 2.5f) m.SetFloat("_RealTurf", 1.35f); }
            // a new hole: the last hole's stacks go (they hang off its model) and the stack material follows this hole's cliffs
            stacked.Clear(); trimmed.Clear(); CliffsideLife.Occluders.Clear(); RealSeaStacks.Reset(); RealLighthouse.NewHole(); sweeps = 0;
            stackRoot = new GameObject("Cliffside real stacks").transform; stackRoot.SetParent(model.transform, true);
            Census(model, hole);
            if (System.Environment.GetEnvironmentVariable("GOLF_REAL_SEA") != "0") Shader.SetGlobalFloat("_RealSeaOn", 1);   // GolfOcean RealSea: reflects the photo sky
            PlantCards(model, hole);
            if (System.Environment.GetEnvironmentVariable("GOLF_BUNKER_REAL") != "0") CliffsideBunkers.Apply(model);   // pass 3: turf cut + dug bowl
            else if (System.Environment.GetEnvironmentVariable("GOLF_BUNKER_BOWLS") != "0") BunkerBowls(model);
            if (System.Environment.GetEnvironmentVariable("GOLF_ROCK_EMBED") != "0") EmbedRocks(model);
            hummocked.Clear();
        }

        /// The postcard plants (LK_PLANTS, GolfPlants: low-poly blobs coloured from a palette atlas, batched by
        /// GolfPlantInstances, which keeps each plant's pivot in UV3) get the photo leaf-cluster cards the resort trees
        /// have (GolfLeafCards): one crown per original plant, its leafy (green-atlas) triangles as the surface.
        static readonly List<Mesh> owned = new(); static readonly List<Material> ownedMats = new();
        static readonly List<Bounds> needleFeet = new();
        static void PlantCards(GameObject model, Hole hole)
        {
            foreach (var m in owned) if (m) Object.Destroy(m); owned.Clear();
            var cards = GolfLeafCards.For(hole); if (cards == null) return;
            CliffsideGround.Begin(model);
            try { PlantCardsIn(model, cards); } finally { CliffsideGround.End(); }
        }
        static void PlantCardsIn(GameObject model, GolfLeafCards cards)
        {
            needleFeet.Clear();
            foreach (var t in model.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("ROCK_NEEDLE")) { var rr = t.GetComponentInChildren<Renderer>(); if (rr) needleFeet.Add(rr.bounds); }
            Texture2D atlas = null; int crowns = 0, floating = 0, coneCount = 0; var coneVerts = new HashSet<int>(); bool coneCards = System.Environment.GetEnvironmentVariable("GOLF_CONE_CARDS") == "1"; int tussocks = 0;
            var temp = new List<Mesh>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.name.StartsWith("GOLF_PLANT_BATCH_") || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh || !mesh.isReadable) continue;
                if (!atlas) atlas = Readable(r.sharedMaterial ? r.sharedMaterial.GetTexture("_BaseMap") : null);
                if (!atlas) return;
                var tint = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
                var v = mesh.vertices; var uv = new List<Vector2>(); mesh.GetUVs(0, uv); var piv = new List<Vector3>(); mesh.GetUVs(3, piv);
                if (uv.Count != v.Length || piv.Count != v.Length) continue;
                var tris = mesh.triangles; var l2w = r.transform.localToWorldMatrix;
                var groups = new Dictionary<Vector2Int, List<int>>();
                for (int t = 0; t < tris.Length; t += 3)
                {
                    var pv = piv[tris[t]]; var key = new Vector2Int(Mathf.RoundToInt(pv.x * 20), Mathf.RoundToInt(pv.y * 20));
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
                    list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]);
                }
                // pass 2: plants whose root has no land under it (they dressed the old toy rocks, which are gone) float over the
                // sea: take them out of the batch
                var orphans = new HashSet<Vector2Int>();
                foreach (var kv in groups)
                {
                    // tufts that dressed a ROCK_NEEDLE (rebuilt as a thicker stack): they would cut through it as green slivers
                    var pxz = new Vector2(kv.Key.x / 20f, kv.Key.y / 20f); bool onNeedle = false;
                    foreach (var nb in needleFeet) if ((pxz - new Vector2(nb.center.x, nb.center.z)).magnitude < Mathf.Max(nb.extents.x, nb.extents.z) * 1.6f + 1.5f) { onNeedle = true; break; }
                    if (onNeedle) { orphans.Add(kv.Key); continue; }
                    float low = float.MaxValue; foreach (int i in kv.Value) low = Mathf.Min(low, l2w.MultiplyPoint3x4(v[i]).y);
                    // nothing to stand on within 6 yd below its lowest point (its rock was a toy rock that is now rebuilt, or it
                    // never had any): it floats
                    if (!CliffsideGround.Height(new Vector3(kv.Key.x / 20f, 0, kv.Key.y / 20f), out float gy, low + 4, low - 6)) orphans.Add(kv.Key);
                }
                // 12-02 memory: the batch is GolfPlantInstances' own runtime mesh, so it is trimmed in place; a copy left the original
                // (16 MB on Cliffside) held in memory with nothing drawing it
                bool ours = mesh.name == GolfPlantInstances.BatchName;
                if (orphans.Count > 0)
                {
                    var keep = new List<int>(tris.Length);
                    for (int t = 0; t < tris.Length; t += 3) { var pv = piv[tris[t]]; if (!orphans.Contains(new Vector2Int(Mathf.RoundToInt(pv.x * 20), Mathf.RoundToInt(pv.y * 20)))) { keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]); } }
                    var cut = ours ? mesh : Object.Instantiate(mesh);
                    if (!ours) { cut.name = mesh.name + " (no orphans)"; mf.sharedMesh = cut; owned.Add(cut); }
                    cut.SetTriangles(keep, 0);
                    foreach (var k in orphans) groups.Remove(k);
                    floating += orphans.Count;
                }
                // a plant renderer can be a whole cluster (a rough dressing of dozens of shrubs): one crown per connected piece
                var pieces = new List<List<int>>();
                foreach (var g0 in groups.Values)
                {
                    var par = new Dictionary<int, int>();
                    int F(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
                    foreach (int i in g0) if (!par.ContainsKey(i)) par[i] = i;
                    for (int q = 0; q < g0.Count; q += 3) { int a = F(g0[q]), b = F(g0[q + 1]), c = F(g0[q + 2]); par[b] = a; par[F(c)] = a; }
                    var comp = new Dictionary<int, List<int>>();
                    for (int q = 0; q < g0.Count; q += 3) { int root = F(g0[q]); if (!comp.TryGetValue(root, out var l)) comp[root] = l = new List<int>(); l.Add(g0[q]); l.Add(g0[q + 1]); l.Add(g0[q + 2]); }
                    if (comp.Count > 400) { pieces.Add(g0); continue; }   // leaf soup: keep it whole
                    pieces.AddRange(comp.Values);
                }
                // low-poly cone / pyramid shrubs (a handful of vertices with one apex): cartoon primitives; cut from the batch, carded
                var cones = new HashSet<int>(); int ci = 0;
                foreach (var g in pieces)
                {
                    var uniq = new HashSet<int>(g);
                    if (coneCards && uniq.Count <= 14 && g.Count >= 9)   // off: it took ~11k leaf fragments on hole 12 for cones
                    {
                        var cb = new Bounds(l2w.MultiplyPoint3x4(v[g[0]]), Vector3.zero); foreach (int i in uniq) cb.Encapsulate(l2w.MultiplyPoint3x4(v[i]));
                        var col = atlas.GetPixelBilinear(uv[g[0]].x, uv[g[0]].y);
                        if (cb.size.y > .3f && col.g > col.r * 1.05f && col.g > col.b * 1.05f) { cones.Add(ci); foreach (int i in g) coneVerts.Add(i); }
                    }
                    else
                    {
                        // dry tussocks: yellow-tan rounded blobs (cartoon hay balls); no real counterpart on a links rough
                        var col = atlas.GetPixelBilinear(uv[g[0]].x, uv[g[0]].y);
                        if (col.r > col.g * .85f && col.g > col.b * 1.35f && col.r > .35f && uniq.Count > 18)
                        {
                            var cb = new Bounds(l2w.MultiplyPoint3x4(v[g[0]]), Vector3.zero); foreach (int i in uniq) cb.Encapsulate(l2w.MultiplyPoint3x4(v[i]));
                            if (cb.size.y < 1.4f && cb.size.x > .4f && Mathf.Max(cb.size.x, cb.size.z) < 3.5f) { cones.Add(ci); foreach (int i in g) coneVerts.Add(i); tussocks++; }
                        }
                    }
                    ci++;
                }
                if (cones.Count > 0)
                {
                    var cur = mf.sharedMesh; var ct = cur.triangles; var keep = new List<int>(ct.Length);
                    for (int t = 0; t < ct.Length; t += 3) if (!coneVerts.Contains(ct[t])) { keep.Add(ct[t]); keep.Add(ct[t + 1]); keep.Add(ct[t + 2]); }
                    bool copy = cur == mesh && !ours;
                    var cut = copy ? Object.Instantiate(mesh) : cur; cut.SetTriangles(keep, 0); if (copy) { mf.sharedMesh = cut; owned.Add(cut); }
                    coneCount += cones.Count;
                }
                coneVerts.Clear(); ci = 0;
                foreach (var g in pieces)
                {
                    bool cone = cones.Contains(ci++);
                    if (cone && !coneCards) continue;   // a removed dry tussock
                    var map = new Dictionary<int, int>(); var gv = new List<Vector3>(); var gc = new List<Color>(); var gi = new List<int>();
                    var b = new Bounds(); bool first = true;
                    foreach (int i in g)
                    {
                        if (!map.TryGetValue(i, out int j))
                        {
                            j = gv.Count; map[i] = j; var w = l2w.MultiplyPoint3x4(v[i]); gv.Add(w);
                            var c = atlas.GetPixelBilinear(uv[i].x, uv[i].y) * tint; c.a = .5f; gc.Add(c);
                            if (first) { b = new Bounds(w, Vector3.zero); first = false; } else b.Encapsulate(w);
                        }
                        gi.Add(j);
                    }
                    if (b.size.y > .5f && b.min.y > .6f) CliffsideLife.Occluders.Add((new Vector3(b.center.x, b.min.y + .5f, b.center.z), Mathf.Max(b.extents.x, b.extents.z) * .9f, .55f));
                    // ground-hugging tufts and the long low border strips along the edges (cards there float like garlands)
                    if (!cone && (b.size.y < .8f || b.min.y < .8f || (Mathf.Max(b.size.x, b.size.z) < 1.3f && b.size.y > 1.2f) || Mathf.Max(b.size.x, b.size.z) > 4.5f * Mathf.Max(.5f, Mathf.Min(b.size.x, b.size.z)))) continue;
                    var tm = new Mesh { indexFormat = gv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    tm.SetVertices(gv); tm.SetColors(gc); tm.SetTriangles(gi, 0); temp.Add(tm);
                    float radius = Mathf.Max(b.extents.x, b.extents.z);
                    cards.Add(radius > 2.2f ? "CANOPY" : "SHRUB", tm, Matrix4x4.identity, new Vector3(radius, b.size.y, radius));
                    crowns++;
                }
            }
            var holder = new GameObject("Cliffside plant leaf cards"); holder.transform.SetParent(model.transform, true);   // keep world space: the course model is scaled (yd per m)
            cards.Build(holder.transform, owned, ownedMats);
            foreach (var tm in temp) Object.Destroy(tm);
            if (atlas) Object.Destroy(atlas);
            Debug.Log($"[CliffsideReal] {crowns} postcard plants wrapped in photo leaf cards, {floating} plants floating over the sea removed, {coneCount} low-poly cone shrubs replaced by cards, {tussocks} dry tussock blobs removed");
        }

        /// Pass 2: the bunkers were flat sand plates lying on the turf. Each sand mesh is dug into a bowl, deepest in the
        /// middle (up to ~0.5 yd, a fifth of its inner width) and flush at the rim, wherever no turf lies under the sand (where
        /// a course laid the sand over continuous turf, the sand stays as it was so nothing disappears). Render-only: the
        /// ball's colliders are untouched.
        static void BunkerBowls(GameObject model)
        {
            const int Layer = 30;
            var turfProbes = new List<GameObject>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
                if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || m.IsKeywordEnabled("_GOLF_SAND") || !mf || !mf.sharedMesh || !m.HasProperty("_Surface") || m.GetFloat("_Surface") > 4.5f) continue;
                var g = new GameObject("BUNKER_TURF_PROBE") { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; turfProbes.Add(g);
            }
            Physics.SyncTransforms();
            int dug = 0, kept = 0, bunkers = 0; bool flush = System.Environment.GetEnvironmentVariable("GOLF_BUNKER_FLUSH") == "1";   // off: flush sand let the turf punch through
            try
            {
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
                    if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !m.IsKeywordEnabled("_GOLF_SAND") || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                    var mesh = Object.Instantiate(mf.sharedMesh); var v = mesh.vertices; var t = mesh.triangles; var tr = r.transform;
                    // boundary: edges of one triangle, on welded positions
                    var weld = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
                    for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 200); if (!weld.TryGetValue(k, out int j)) weld[k] = j = weld.Count; id[i] = j; }
                    var edges = new Dictionary<long, int>();
                    for (int q = 0; q < t.Length; q += 3) for (int e = 0; e < 3; e++) { int a = id[t[q + e]], b = id[t[q + (e + 1) % 3]]; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1; }
                    var third = new Dictionary<long, int>();
                    for (int q = 0; q < t.Length; q += 3) for (int e = 0; e < 3; e++) { int a = id[t[q + e]], b = id[t[q + (e + 1) % 3]]; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; third[key] = id[t[q + (e + 2) % 3]]; }
                    var rim = new List<Vector2>(); var onRim = new HashSet<int>();
                    var anyOf = new Vector3[weld.Count]; for (int i = 0; i < v.Length; i++) anyOf[id[i]] = tr.TransformPoint(v[i]);
                    foreach (var kv in edges) if (kv.Value == 1) { int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff); onRim.Add(a); onRim.Add(b); }
                    foreach (int a in onRim) rim.Add(new Vector2(anyOf[a].x, anyOf[a].z));
                    if (rim.Count < 3) continue;
                    foreach (var kv in edges)
                    {
                        if (kv.Value != 1) continue;
                        Vector3 A = anyOf[(int)(kv.Key >> 32)], B = anyOf[(int)(kv.Key & 0xffffffff)], C = anyOf[third[kv.Key]];
                        var along = B - A; along.y = 0; if (along.sqrMagnitude < 1e-4f) continue;
                        var inward = Vector3.Cross(Vector3.up, along.normalized); if (Vector3.Dot(inward, C - A) < 0) inward = -inward;
                        lipEdges.Add((A, B, inward));
                    }
                    var inner = new float[v.Length]; float maxIn = 0;
                    for (int i = 0; i < v.Length; i++)
                    {
                        var w = tr.TransformPoint(v[i]); float d = float.MaxValue;
                        foreach (var p in rim) d = Mathf.Min(d, (p - new Vector2(w.x, w.z)).sqrMagnitude);
                        inner[i] = onRim.Contains(id[i]) ? 0 : Mathf.Sqrt(d); maxIn = Mathf.Max(maxIn, inner[i]);
                    }
                    float depth = Mathf.Clamp(maxIn * .2f, .15f, .55f); bool changed = false;
                    for (int i = 0; i < v.Length; i++)
                    {
                        var w = tr.TransformPoint(v[i]);
                        if (inner[i] <= 0)
                        {
                            if (flush && Physics.Raycast(w + Vector3.up * .6f, Vector3.down, out var hr, 1.4f, 1 << Layer, QueryTriggerInteraction.Ignore) && w.y > hr.point.y + .025f)
                            { w.y = hr.point.y + .02f; v[i] = tr.InverseTransformPoint(w); changed = true; }
                            continue;
                        }
                        // turf under this point? then the sand must stay on top
                        if (Physics.Raycast(w + Vector3.up * .6f, Vector3.down, out var h, 1.4f, 1 << Layer, QueryTriggerInteraction.Ignore))
                        {
                            // sand laid over continuous turf: keep it on top, but flush (2 cm), so no raised plate edge shows
                            if (flush && w.y > h.point.y + .025f) { w.y = h.point.y + .02f; v[i] = tr.InverseTransformPoint(w); changed = true; }
                            kept++; continue;
                        }
                        float k2 = Mathf.SmoothStep(0, 1, Mathf.Clamp01(inner[i] / Mathf.Max(1.2f, maxIn * .55f)));
                        w.y -= depth * k2; v[i] = tr.InverseTransformPoint(w); dug++; changed = true;
                    }
                    if (!changed) { Object.Destroy(mesh); continue; }
                    mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds(); mf.sharedMesh = mesh; owned.Add(mesh); bunkers++;
                }
            }
            finally { foreach (var g in turfProbes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
            Lips(model);
            Debug.Log($"[CliffsideReal] bunker bowls: {bunkers} bunkers dug ({dug} sand vertices lowered, {kept} kept over turf)");
        }

        /// Pass 2: the small boulders strewn on the rough (LK_ROCK, batched) are smooth balls sitting on the grass. Each one
        /// (a connected piece under 5 yd) sinks a third of its height into the ground and gets a blocky, fractured relief, so it
        /// reads as bedrock breaking the turf. Render-only.
        static float H3(Vector3 p) { unchecked { int h = Mathf.FloorToInt(p.x) * 73856093 ^ Mathf.FloorToInt(p.y) * 19349663 ^ Mathf.FloorToInt(p.z) * 83492791; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float N3(Vector3 p) { var i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z)); var f = p - i; f = new Vector3(f.x * f.x * (3 - 2 * f.x), f.y * f.y * (3 - 2 * f.y), f.z * f.z * (3 - 2 * f.z));
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(H3(i), H3(i + Vector3.right), f.x), L(H3(i + Vector3.up), H3(i + new Vector3(1, 1, 0)), f.x), f.y), L(L(H3(i + Vector3.forward), H3(i + new Vector3(1, 0, 1)), f.x), L(H3(i + new Vector3(0, 1, 1)), H3(i + Vector3.one), f.x), f.y), f.z); }
        static void EmbedRocks(GameObject model)
        {
            int rocks = 0;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
                if (!r.enabled || !m || m.name != "LK_ROCK" || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var mesh = Object.Instantiate(mf.sharedMesh); var v = mesh.vertices; var t = mesh.triangles; var tr = r.transform;
                var w = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) w[i] = tr.TransformPoint(v[i]);
                var weld = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(w[i] * 100); if (!weld.TryGetValue(k, out int j)) weld[k] = j = weld.Count; id[i] = j; }
                var par = new int[weld.Count]; for (int i = 0; i < par.Length; i++) par[i] = i;
                int F(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
                for (int q = 0; q < t.Length; q += 3) { int a = F(id[t[q]]), b = F(id[t[q + 1]]), c = F(id[t[q + 2]]); par[b] = a; par[F(c)] = a; }
                var lo = new Dictionary<int, Bounds>();
                for (int i = 0; i < v.Length; i++) { int g = F(id[i]); if (lo.TryGetValue(g, out var bb)) { bb.Encapsulate(w[i]); lo[g] = bb; } else lo[g] = new Bounds(w[i], Vector3.zero); }
                bool changed = false;
                for (int i = 0; i < v.Length; i++)
                {
                    var b = lo[F(id[i])]; if (b.size.magnitude > 8 || b.size.y < .2f) continue;
                    float h = b.size.y, rel = (w[i].y - b.min.y) / h;
                    var p = w[i];
                    // fractured relief: a few flat-ish facets from a coarse noise, stronger high up
                    float n = N3(p * (2.2f / Mathf.Max(.6f, h))) - .5f;
                    var outward = p - b.center; outward.y *= .5f; outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
                    p += outward * n * h * .35f;
                    p.y = b.min.y + (p.y - b.min.y) * .78f - h * .34f;   // lower and squatter: a third under the turf
                    v[i] = tr.InverseTransformPoint(p); changed = true;
                }
                if (!changed) { Object.Destroy(mesh); continue; }
                mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds(); mf.sharedMesh = mesh; owned.Add(mesh); rocks += lo.Count;
            }
            Debug.Log($"[CliffsideReal] {rocks} small rocks embedded and fractured");
        }

        /// Pass 2: hole 9's rough carries sharp grass pyramids (low-poly mounds with pointed peaks). The rough's render mesh is
        /// relaxed a few times, only ever lowering a vertex toward its neighbours, so peaks round off into gentle hummocks and
        /// nothing rises; the outline (boundary vertices) stays put. Render-only (the ball still meets the authored ground).
        static readonly HashSet<MeshFilter> hummocked = new();
        static readonly HashSet<int> MoundHoles = new() { 9 };   // where the course's rough carries tall cone mounds
        static void Hummocks(GameObject model)
        {
            // only where the rough carries the cone mounds: elsewhere lowering rough crests could open slits at the fairway edges
            if (!MoundHoles.Contains(HoleView.Current ? HoleView.Current.Hole.Number : 0)) return;
            int moved = 0, meshes = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                { var f0 = r.GetComponent<MeshFilter>(); if (!f0 || hummocked.Contains(f0)) continue; hummocked.Add(f0); }
                var mf = r.GetComponent<MeshFilter>(); var mats = r.sharedMaterials;
                if (!r.enabled || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                bool Rough(Material mm) => mm && mm.shader && mm.shader.name == "GolfArcade/GolfGround" && mm.HasProperty("_Surface") && mm.GetFloat("_Surface") < .5f && !mm.IsKeywordEnabled("_GOLF_SAND");
                // which sub-meshes are rough (multi-material TERRAIN: rough top + rock sides; the sides stay as they are)
                var roughSub = new bool[mf.sharedMesh.subMeshCount]; bool any = false;
                for (int sm = 0; sm < roughSub.Length; sm++) { roughSub[sm] = Rough(mats[Mathf.Min(sm, mats.Length - 1)]); any |= roughSub[sm]; }
                if (!any) continue;
                var mesh = Object.Instantiate(mf.sharedMesh); var v = mesh.vertices;
                var tl = new List<int>(); var pinned = new HashSet<int>();
                for (int sm = 0; sm < roughSub.Length; sm++) { var st = mesh.GetTriangles(sm); if (roughSub[sm]) tl.AddRange(st); else foreach (int i in st) pinned.Add(i); }
                var t = tl.ToArray();
                var weld = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 100); if (!weld.TryGetValue(k, out int j)) weld[k] = j = weld.Count; id[i] = j; }
                int n = weld.Count; var pos = new Vector3[n]; for (int i = 0; i < v.Length; i++) pos[id[i]] = v[i];
                var nb = new HashSet<int>[n]; for (int i = 0; i < n; i++) nb[i] = new HashSet<int>();
                var edges = new Dictionary<long, int>();
                for (int q = 0; q < t.Length; q += 3) for (int e = 0; e < 3; e++)
                {
                    int a = id[t[q + e]], b = id[t[q + (e + 1) % 3]]; if (a == b) continue; nb[a].Add(b); nb[b].Add(a);
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1;
                }
                var boundary = new bool[n]; foreach (var kv in edges) if (kv.Value == 1) { boundary[(int)(kv.Key >> 32)] = true; boundary[(int)(kv.Key & 0xffffffff)] = true; }
                foreach (int i in pinned) boundary[id[i]] = true;
                var pinnedW = new HashSet<int>(); foreach (int i in pinned) pinnedW.Add(id[i]);
                // world heights: the batched course meshes are stored rotated (Blender's z-up: local y is world z)
                var tr0 = r.transform; var wpos = new Vector3[n]; for (int i = 0; i < n; i++) wpos[i] = tr0.TransformPoint(pos[i]);
                var y = new float[n]; for (int i = 0; i < n; i++) y[i] = wpos[i].y;
                var y0 = (float[])y.Clone();
                for (int it = 0; it < 8; it++)
                {
                    var ny = (float[])y.Clone();
                    for (int i = 0; i < n; i++)
                    {
                        if (boundary[i] || nb[i].Count < 3) continue;
                        float mean = 0; foreach (int j in nb[i]) mean += y[j]; mean /= nb[i].Count;
                        if (mean < y[i]) ny[i] = Mathf.Lerp(y[i], mean, .6f);
                    }
                    y = ny;
                }
                // topology-free spike filter as well (pyramids built from unwelded faces escape the relax): a vertex standing
                // more than 1.2 yd above the median of the rough within 4 yd comes down to near it
                var wp = new Vector3[n]; for (int i = 0; i < n; i++) wp[i] = new Vector3(wpos[i].x, y[i], wpos[i].z);
                var grid = new Dictionary<Vector2Int, List<float>>();
                for (int i = 0; i < n; i++) { if (nb[i].Count == 0) continue; var k = new Vector2Int(Mathf.FloorToInt(wp[i].x / 4), Mathf.FloorToInt(wp[i].z / 4)); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<float>(); l.Add(wp[i].y); }
                var tmp = new List<float>(64);
                for (int i = 0; i < n; i++)
                {
                    if (nb[i].Count == 0 || pinnedW.Contains(i)) continue;   // open edges allowed: unwelded pyramids are all "boundary"
                    var k = new Vector2Int(Mathf.FloorToInt(wp[i].x / 4), Mathf.FloorToInt(wp[i].z / 4)); tmp.Clear();
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (grid.TryGetValue(new Vector2Int(k.x + dx, k.y + dz), out var l)) tmp.AddRange(l);
                    if (tmp.Count < 6) continue; tmp.Sort(); float med = tmp[tmp.Count / 2];
                    if (wp[i].y > med + 1.2f) { float ny = med + .3f + (wp[i].y - med - 1.2f) * .1f; y[i] = Mathf.Min(y[i], ny); }
                }
                // pass 3: hole 9's mounds are dense smooth cones ~3 yd tall (hundreds of vertices each), so relaxing only rounds
                // their tips. Compress them toward the local base (10th percentile of the rough within ~12 yd): a third of the
                // height stays as a gentle hummock
                if (MoundHoles.Contains(HoleView.Current ? HoleView.Current.Hole.Number : 0))
                {
                    var g2 = new Dictionary<Vector2Int, List<float>>();
                    for (int i = 0; i < n; i++) { if (nb[i].Count == 0) continue; var k = new Vector2Int(Mathf.FloorToInt(wp[i].x / 4), Mathf.FloorToInt(wp[i].z / 4)); if (!g2.TryGetValue(k, out var l)) g2[k] = l = new List<float>(); l.Add(wp[i].y); }
                    var tmp2 = new List<float>(256);
                    for (int i = 0; i < n; i++)
                    {
                        if (nb[i].Count == 0 || pinnedW.Contains(i)) continue;
                        var k = new Vector2Int(Mathf.FloorToInt(wp[i].x / 4), Mathf.FloorToInt(wp[i].z / 4)); tmp2.Clear();
                        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (g2.TryGetValue(new Vector2Int(k.x + dx, k.y + dz), out var l)) tmp2.AddRange(l);
                        if (tmp2.Count < 8) continue; tmp2.Sort(); float b10 = tmp2[tmp2.Count / 10];
                        float above = wp[i].y - b10; if (above < .35f) continue;
                        float ny = b10 + .35f + (above - .35f) * .3f;
                        y[i] = Mathf.Min(y[i], ny);
                    }
                }
                bool changed = false;
                for (int i = 0; i < v.Length; i++) { float ny = y[id[i]]; if (y0[id[i]] - ny > .02f) { var w = tr0.TransformPoint(v[i]); w.y = ny; v[i] = tr0.InverseTransformPoint(w); changed = true; moved++; } }
                { float b0 = -999, b1 = -999; for (int i = 0; i < n; i++) { if (nb[i].Count == 0) continue; b0 = Mathf.Max(b0, y0[i]); b1 = Mathf.Max(b1, y[i]); }
                  Debug.Log($"[CliffsideReal] hummocks {r.name}: {n} welded verts, top {b0:F2} -> {b1:F2}, changed {changed}"); }
                if (!changed) { Object.Destroy(mesh); continue; }
                mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds(); mf.sharedMesh = mesh; owned.Add(mesh); meshes++;
                Debug.Log($"[CliffsideReal] hummocks assigned mesh id {mesh.GetInstanceID()} to {r.name}");
                Debug.Log($"[CliffsideReal] rough hummocks on {r.name} ({mats[0].name})");
            }
            Debug.Log($"[CliffsideReal] rough hummocks: {moved} peak vertices relaxed in {meshes} meshes");
            // the pointed grass mounds that are their own (imported, non-readable) renderers on the rough material: hidden
            // (render-only; the ball's ground is the course collider); and the course's ROCK_SEASTACK rocks carry grass-ledge
            // strips in a rough slot that read as bright slivers across the rock: that slot takes the rock's own material
            int mounds = 0, ledges = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled) continue; var mats = r.sharedMaterials; var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                bool Rough(Material mm) => mm && mm.shader && mm.shader.name == "GolfArcade/GolfGround" && mm.HasProperty("_Surface") && mm.GetFloat("_Surface") < .5f && !mm.IsKeywordEnabled("_GOLF_SAND");
                var p = r.transform.parent;
                if (p && p.name.StartsWith("ROCK_SEASTACK"))
                {
                    Material rockMat = null; foreach (var mm in mats) if (mm && mm.shader && mm.shader.name == "GolfArcade/GolfRock") { rockMat = mm; break; }
                    if (rockMat) { bool ch = false; for (int i = 0; i < mats.Length; i++) if (Rough(mats[i])) { mats[i] = rockMat; ch = true; } if (ch) { r.sharedMaterials = mats; ledges++; } }
                    continue;
                }
                if (mats.Length == 1 && Rough(mats[0]) && !mf.sharedMesh.isReadable)
                {
                    var b = r.bounds; if (b.size.y > .8f && Mathf.Max(b.size.x, b.size.z) < 12f) { r.enabled = false; mounds++; }
                }
            }
            Debug.Log($"[CliffsideReal] {mounds} pointed grass mounds hidden, {ledges} seastack grass ledges on rock");
        }

        /// Bunker faces: a grass collar raised round each bunker's rim, overhanging the sand a hand's width (the hole's own rough
        /// turf), and a soft shadow on the sand under it, so the sand reads as sunk below the turf instead of laid on it.
        static readonly List<(Vector3 a, Vector3 b, Vector3 inward)> lipEdges = new();
        static Material lipShadow;
        static void Lips(GameObject model)
        {
            if (lipEdges.Count == 0) return;
            Material grass = null;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.sharedMaterial; if (!m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !m.HasProperty("_Surface")) continue;
                float sf = m.GetFloat("_Surface"); if (sf < .5f) { grass = m; break; } if (!grass && sf > 3.5f && sf < 4.5f) grass = m;
            }
            if (!grass) { lipEdges.Clear(); return; }
            if (!lipShadow)
            {
                var sh = Resources.Load<Shader>("Tennis/Shaders/TennisShadowBlob");
                var tex = new Texture2D(32, 4, TextureFormat.RGBA32, false) { name = "Bunker lip shadow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color[128]; for (int y = 0; y < 4; y++) for (int x = 0; x < 32; x++) { float a = Mathf.Pow(1 - x / 31f, 1.6f); px[y * 32 + x] = new Color(a, a, a, a); }
                tex.SetPixels(px); tex.Apply(false, true);
                if (sh) { lipShadow = new Material(sh) { name = "Bunker lip shadow" }; lipShadow.SetTexture("_MainTex", tex); lipShadow.SetFloat("_Strength", .55f); }
            }
            var gv = new List<Vector3>(); var gi = new List<int>(); var sv = new List<Vector3>(); var su = new List<Vector2>(); var si = new List<int>();
            var rnd = new System.Random(77);
            foreach (var (a0, b0, inward) in lipEdges)
            {
                var a = a0; var b = b0; if (Vector3.Cross(inward, b - a).y < 0) { a = b0; b = a0; }   // upward-facing winding
                // the collar: outer foot on the turf, crest just above the rim, lip overhanging the sand a little; ragged by edge
                float lift = .10f + (float)rnd.NextDouble() * .06f, over = .12f + (float)rnd.NextDouble() * .1f, foot = .75f + (float)rnd.NextDouble() * .3f;
                int o = gv.Count;
                gv.Add(a - inward * foot + Vector3.down * .03f); gv.Add(b - inward * foot + Vector3.down * .03f);
                gv.Add(a + Vector3.up * lift); gv.Add(b + Vector3.up * lift);
                gv.Add(a + inward * over + Vector3.up * (lift * .6f)); gv.Add(b + inward * over + Vector3.up * (lift * .6f));
                gv.Add(a + inward * (over + .05f) + Vector3.down * .05f); gv.Add(b + inward * (over + .05f) + Vector3.down * .05f);
                for (int k = 0; k < 3; k++) { int r0 = o + k * 2; gi.Add(r0); gi.Add(r0 + 2); gi.Add(r0 + 1); gi.Add(r0 + 1); gi.Add(r0 + 2); gi.Add(r0 + 3); }
                // the shadow on the sand below the lip
                int so = sv.Count; float w = 1.1f;
                sv.Add(a + Vector3.up * .035f); sv.Add(b + Vector3.up * .035f); sv.Add(a + inward * w + Vector3.up * .035f); sv.Add(b + inward * w + Vector3.up * .035f);
                su.Add(new Vector2(0, 0)); su.Add(new Vector2(0, 1)); su.Add(new Vector2(1, 0)); su.Add(new Vector2(1, 1));
                si.Add(so); si.Add(so + 2); si.Add(so + 1); si.Add(so + 1); si.Add(so + 2); si.Add(so + 3);
            }
            var holder = new GameObject("Cliffside bunker lips"); holder.transform.SetParent(model.transform, true);   // keep world space: the course model is scaled (yd per m)
            var lm = new Mesh { name = "Bunker lips", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; lm.SetVertices(gv); lm.SetTriangles(gi, 0); lm.RecalculateNormals(); lm.RecalculateBounds(); owned.Add(lm);
            if (System.Environment.GetEnvironmentVariable("GOLF_BUNKER_LIP_GRASS") == "1")   // off: the collar read as a bright plastic ribbon
            {
                var lg = new GameObject("Bunker lips"); lg.transform.SetParent(holder.transform, false); lg.AddComponent<MeshFilter>().sharedMesh = lm;
                var lr = lg.AddComponent<MeshRenderer>(); lr.sharedMaterial = grass; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            if (lipShadow)
            {
                var smsh = new Mesh { name = "Bunker lip shadow", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; smsh.SetVertices(sv); smsh.SetUVs(0, su); smsh.SetTriangles(si, 0); smsh.RecalculateBounds(); owned.Add(smsh);
                var sg = new GameObject("Bunker lip shadow"); sg.transform.SetParent(holder.transform, false); sg.AddComponent<MeshFilter>().sharedMesh = smsh;
                var sr = sg.AddComponent<MeshRenderer>(); sr.sharedMaterial = lipShadow; sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Debug.Log($"[CliffsideReal] bunker lips on {lipEdges.Count} rim edges");
            lipEdges.Clear();
        }

        /// A CPU-readable copy of a (GPU-only) texture.
        static Texture2D Readable(Texture tex)
        {
            if (!tex) return null;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt); var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, false); t.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); t.Apply(false);
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        /// Every second while the hole is up (GolfHoleRealism's sweep): pieces the Majestic kit and the dressers build late.
        public static void Sweep()
        {
            if (!Enabled) return;
            Stacks();   // first: it readies the stack material the lighthouse's rock base uses
            RealLighthouse.Replace(null);
            Surf();
            Props();
            if (sweeps == 1 && System.Environment.GetEnvironmentVariable("GOLF_ROUGH_HUMMOCKS") != "0") Hummocks(null);   // late: the rough batches are final by now
            if (++sweeps == 3 && stackRoot) CliffsideLife.Attach(stackRoot, HoleView.Current ? HoleView.Current.Hole : null);
            if (sweeps == 10) Stills();
        }
        static int sweeps;

        /// The Majestic kit's toy garden props (a white gazebo by hole 15's green, balustrades and planters on old tee
        /// spots, now under the raised tee mound): flat vertex-coloured cartoon pieces with no real counterpart here.
        static void Props()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_PROPS") == "1") return;
            foreach (var name in new[] { "Majestic StoneGazebo", "Majestic Balustrade", "Majestic Planter" })
                for (var g = GameObject.Find(name); g; g = GameObject.Find(name)) { g.SetActive(false); Debug.Log("[CliffsideReal] hid " + name); }
        }

        /// GolfSurf "LK_SURF" sheets: painted teal/white wave cards laid over the shallows; the real sea draws its own
        /// shore foam, so they go (the waterfall LK_FALL and its mist stay). GOLF_CLIFFSIDE_SURF=1 keeps them.
        static void Surf()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_SURF") == "1" || System.Environment.GetEnvironmentVariable("GOLF_REAL_SEA") == "0") return;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!r.enabled || !m || !m.shader || m.shader.name != "GolfArcade/GolfSurf") continue;
                if (m.name == "LK_SURF" || m.name.EndsWith(" Surf") || r.name.StartsWith("WATER_FOAM")) r.enabled = false;   // not the falls / mist
            }
            // pass 2: the shallow-shelf sheets drew polygon edges against the open sea (the open sea below shades the depth
            // itself), and the Majestic shore ring was a hard white cartoon outline (the real sea draws broken lace by depth)
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!r.enabled || !m || !m.shader) continue;
                if ((m.shader.name == "GolfArcade/GolfOcean" && (r.name.StartsWith("WATER_SHELF") || r.name.StartsWith("WATER_SHALLOW") || m.name.Contains("Shallow") || m.name.Contains("SHALLOW")))
                    || (m.shader.name == "GolfArcade/MajesticFoam" && r.name == "Majestic shore")) r.enabled = false;
            }
        }

        /// GOLF_CLIFF_STILLS=<dir>: review stills of the lighthouse and the stacks from a free camera (once per hole).
        static void Stills()
        {
            var dir = System.Environment.GetEnvironmentVariable("GOLF_CLIFF_STILLS"); var hv = HoleView.Current;
            if (string.IsNullOrEmpty(dir) || !hv) return;
            System.IO.Directory.CreateDirectory(dir);
            var cam = new GameObject("Cliff stills cam").AddComponent<Camera>(); cam.enabled = false;
            var main = Camera.main; if (main) { cam.CopyFrom(main); cam.enabled = false; }
            cam.fieldOfView = 40; cam.farClipPlane = 20000;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt;
            void Shot(string name, Vector3 at, Vector3 from)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.Render();
                var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); RenderTexture.active = was;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"h{hv.Hole.Number}_{name}.jpg"), t.EncodeToJPG(90)); Object.Destroy(t);
                if (name == "edge_left" || name == "chase_mid") Pick(cam, name, name == "chase_mid" ? new[] { new Vector2(.067f, .18f), new Vector2(.16f, .29f), new Vector2(.127f, .23f) } : new[] { new Vector2(.64f, .596f), new Vector2(.866f, .59f), new Vector2(.62f, .61f) });
                if (name.StartsWith("edge") || name.StartsWith("chase") || name.StartsWith("rock_close"))
                {
                    // what lies along a few rays of this shot (bounds test, smallest first): to name the pieces in the stills
                    foreach (var vp in new[] { new Vector2(.5f, .5f), new Vector2(.3f, .55f), new Vector2(.7f, .55f), new Vector2(.5f, .62f), new Vector2(.64f, .596f), new Vector2(.866f, .59f), new Vector2(.23f, .585f), new Vector2(.467f, .756f), new Vector2(.333f, .104f) })
                    {
                        var ray = cam.ViewportPointToRay(vp); var hits = new List<(float, Renderer)>();
                        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            if (r.enabled && r.sharedMaterial && r.bounds.size.magnitude < 400 && r.bounds.IntersectRay(ray)) hits.Add((r.bounds.size.magnitude, r));
                        hits.Sort((a, b) => a.Item1.CompareTo(b.Item1));
                        var sb = new System.Text.StringBuilder();
                        for (int i = 0; i < Mathf.Min(6, hits.Count); i++) sb.Append($" | {hits[i].Item2.name}<{(hits[i].Item2.transform.parent ? hits[i].Item2.transform.parent.name : "-")}>[{hits[i].Item2.sharedMaterial.name}/{hits[i].Item2.sharedMaterial.shader.name}] {hits[i].Item1:F0}");
                        Debug.Log($"[CliffsideReal] shot {name} ray {vp}:{sb}");
                    }
                }
            }
            Vector3 tee = HoleView.ToWorld(hv.Hole.Tee), pin = HoleView.ToWorld(hv.Hole.Pin);
            foreach (var lh in new[] { GameObject.Find("Majestic Lighthouse"), GameObject.Find("Majestic Lighthouse (real, offshore)") })
            {
                if (!lh) continue; var rs = lh.GetComponentsInChildren<Renderer>(); Bounds b = default; bool any = false;
                foreach (var r in rs) if (r.enabled) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                if (!any) continue;
                var toward = tee - b.center; toward.y = 0; toward.Normalize(); var side = Vector3.Cross(Vector3.up, toward);
                float d = b.size.y * 1.6f;
                Shot("lighthouse", b.center, b.center + toward * d + side * d * .35f + Vector3.up * b.size.y * .1f);
                Shot("lighthouse_close", b.center + Vector3.up * b.size.y * .3f, b.center + toward * d * .45f + side * d * .2f + Vector3.up * b.size.y * .35f);
            }
            if (stackRoot)
            {
                int k = 0;
                foreach (Transform s in stackRoot)
                {
                    if (k >= 3) break; var r = s.GetComponent<Renderer>(); if (!r) continue; var b = r.bounds;
                    var toward = tee - b.center; toward.y = 0; toward.Normalize();
                    Shot($"stack{k++}", b.center, b.center + toward * Mathf.Max(b.size.y, b.size.x) * 1.8f + Vector3.up * b.size.y * .15f);
                }
            }
            var g = (pin - tee).normalized; var rt3 = Vector3.Cross(Vector3.up, g);
            float Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 300, Vector3.down, out var h, 600, ~GolfSolidProps.Mask, QueryTriggerInteraction.Ignore) ? h.point.y : p.y;
            Vector3 Eye(Vector3 p, float up) { p.y = Ground(p) + up; return p; }
            Shot("green_low", pin, pin - g * 22 + Vector3.up * 3.5f + rt3 * 6);
            Shot("tee_back", tee + g * 60, tee - g * 14 + Vector3.up * 9);
            // second pass: every distance the player sees
            var mid = Vector3.Lerp(tee, pin, .45f);
            Shot("chase_mid", pin, Eye(mid - g * 30, 22));
            Shot("approach_eye", pin, Eye(pin - g * 70, 1.7f));
            Shot("green_eye", pin + g * 40, Eye(pin - g * 6 + rt3 * 4, 1.6f));
            Shot("green_back", tee, Eye(pin + g * 10, 1.7f));
            Shot("green_fringe_close", pin + rt3 * 14, Eye(pin + rt3 * 6, 1.2f));
            Shot("horizon_left", pin - rt3 * 400 + Vector3.up * 5, Eye(pin, 1.7f));
            Shot("horizon_right", pin + rt3 * 400 + Vector3.up * 5, Eye(pin, 1.7f));
            int bk = 0;
            foreach (var hz in hv.Hole.Hazards)
            {
                if (hz.Kind != HazardKind.Bunker || bk >= 2) continue;
                var c = HoleView.ToWorld(new CoursePoint(hz.X, hz.Distance)); var toward = (tee - c); toward.y = 0; toward.Normalize();
                Shot($"bunker{bk++}_lip", c, Eye(c + toward * (float)(hz.Length * .5 + 6), 1.7f));
            }
            // a boulder, a path, a plant clump, a cliff face at gameplay distance
            Renderer Nearest(System.Func<Renderer, bool> f) { Renderer best = null; float bd = float.MaxValue; foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.enabled && r.sharedMaterial && f(r)) { float d = (r.bounds.center - mid).sqrMagnitude; if (d < bd) { bd = d; best = r; } } return best; }
            var rock = Nearest(r => r.sharedMaterial.name.StartsWith("LK_ROCK") && r.bounds.size.magnitude < 60);
            if (rock) Shot("rock_close", rock.bounds.center, Eye(rock.bounds.center - g * 12 + rt3 * 4, 2));
            var path = Nearest(r => r.sharedMaterial.name.StartsWith("LK_PATH"));
            if (path) { var pc = path.bounds.ClosestPoint(tee + g * 30); Shot("path_close", pc + g * 6, Eye(pc - g * 4, 1.7f)); }
            foreach (var side in new[] { -1f, 1f })
            {
                var edge = mid + rt3 * side * 25; var from = Eye(mid, 1.7f);
                Shot(side < 0 ? "edge_left" : "edge_right", edge + rt3 * side * 30 + Vector3.down * 4, from);
            }
            rt.Release(); Object.Destroy(cam.gameObject);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.name == "Bunker bowl") Debug.Log($"[CliffsideBunkers] bowl renderer enabled {r.enabled} active {r.gameObject.activeInHierarchy} layer {r.gameObject.layer} bounds {r.bounds.center:F1} {r.bounds.size:F1} mat {(r.sharedMaterial ? r.sharedMaterial.name : "-")} mesh tris {(r.GetComponent<MeshFilter>().sharedMesh ? r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3 : -1)}");
            Cost(hv, tee, pin);
            Debug.Log("[CliffsideReal] review stills in " + dir);
        }

        /// Mesh-accurate pick: a temporary MeshCollider on every renderer whose bounds the ray crosses; logs the renderer, its
        /// parent, the sub-mesh's material, the mesh name and whether it is readable, for the nearest real hit.
        static void Pick(Camera cam, string shot, Vector2[] points)
        {
            const int L = 28; var temp = new List<GameObject>(); var map = new Dictionary<Collider, Renderer>();
            try
            {
                foreach (var vp in points)
                {
                    var ray = cam.ViewportPointToRay(vp);
                    foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy || !r.bounds.IntersectRay(ray)) continue;
                        var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                        bool seen = false; foreach (var kv in map) if (kv.Value == r) { seen = true; break; } if (seen) continue;
                        var g = new GameObject("PICK") { layer = L, hideFlags = HideFlags.HideAndDontSave };
                        g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                        try { var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; map[mc] = r; } catch (System.Exception e) { Debug.Log($"[Pick] no collider for {r.name}: {e.Message}"); }
                        temp.Add(g);
                    }
                    Physics.SyncTransforms();
                    var hits = Physics.RaycastAll(ray, 5000, 1 << L, QueryTriggerInteraction.Ignore); System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < Mathf.Min(3, hits.Length); i++)
                    {
                        if (!map.TryGetValue(hits[i].collider, out var r)) continue; var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                        int sub = 0; if (mesh.isReadable) { int tri = hits[i].triangleIndex * 3, acc = 0; for (int sm = 0; sm < mesh.subMeshCount; sm++) { int n = (int)mesh.GetIndexCount(sm); if (tri < acc + n) { sub = sm; break; } acc += n; } }
                        var mats = r.sharedMaterials; var mat = mats.Length > 0 ? mats[Mathf.Min(sub, mats.Length - 1)] : null;
                        sb.Append($"\n    #{i} {r.name} <{(r.transform.parent ? r.transform.parent.name : "-")}> mesh '{mesh.name}' id {mesh.GetInstanceID()} readable {mesh.isReadable} tris {(mesh.isReadable ? mesh.triangles.Length / 3 : -1)} sub {sub} [{(mat ? mat.name + " / " + mat.shader.name : "-")}] at {hits[i].point:F1} d {hits[i].distance:F0}");
                    }
                    if (hits.Length > 0 && map.TryGetValue(hits[0].collider, out var r0))
                    {
                        // the ground around the hit: heights of the hit renderer's vertices within 3 yd, and the hit triangle
                        var mesh0 = r0.GetComponent<MeshFilter>().sharedMesh;
                        if (mesh0.isReadable)
                        {
                            var vv = mesh0.vertices; var tt = mesh0.triangles; var tr0 = r0.transform; float lo = 999, hi = -999; int n3 = 0;
                            foreach (var lv in vv) { var w = tr0.TransformPoint(lv); if ((new Vector2(w.x, w.z) - new Vector2(hits[0].point.x, hits[0].point.z)).magnitude < 3) { lo = Mathf.Min(lo, w.y); hi = Mathf.Max(hi, w.y); n3++; } }
                            int ti = hits[0].triangleIndex * 3;
                            sb.Append($"\n    near: {n3} verts within 3 yd, y {lo:F2}..{hi:F2}; hit tri {tr0.TransformPoint(vv[tt[ti]]):F2} {tr0.TransformPoint(vv[tt[ti + 1]]):F2} {tr0.TransformPoint(vv[tt[ti + 2]]):F2}");
                        }
                    }
                    Debug.Log($"[Pick] {shot} {vp}:{sb}");
                }
            }
            finally { foreach (var g in temp) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
        }

        /// What the tee camera draws: triangles and renderer x material pairs (draw-call proxy) in its frustum, and the
        /// part of that this realism layer added (stacks, lighthouse, plant leaf cards). For the iPhone budget.
        static void Cost(HoleView hv, Vector3 tee, Vector3 pin)
        {
            var main = Camera.main; if (!main) return;
            var planes = GeometryUtility.CalculateFrustumPlanes(main);
            long tris = 0, ours = 0; int draws = 0, ourDraws = 0;
            var by = new Dictionary<string, long>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                long t = 0; for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) t += mf.sharedMesh.GetIndexCount(i) / 3;
                tris += t; draws += r.sharedMaterials.Length;
                string key = r.transform.root.name + "/" + (r.sharedMaterial ? r.sharedMaterial.shader.name : "-");
                bool mine = false; for (var p = r.transform; p; p = p.parent) if (p.name.StartsWith("Cliffside") || p.name.StartsWith("Real lighthouse") || p.name.StartsWith("Majestic Lighthouse (real")) { mine = true; break; }
                if (mine) { ours += t; ourDraws += r.sharedMaterials.Length; key = "[realism] " + key; }
                by[key] = (by.TryGetValue(key, out var v) ? v : 0) + t;
            }
            var sb = new System.Text.StringBuilder();
            var list = new List<KeyValuePair<string, long>>(by); list.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Mathf.Min(14, list.Count); i++) sb.Append($"    {list[i].Value,9} {list[i].Key}\n");
            var tall = new System.Text.StringBuilder();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.gameObject.activeInHierarchy && r.bounds.size.y > 12 && (r.bounds.center - tee).sqrMagnitude < 220 * 220)
                    tall.Append($"    {r.name} <{(r.transform.parent ? r.transform.parent.name : "-")}> [{(r.sharedMaterial ? r.sharedMaterial.name : "-")}] centre {r.bounds.center:F0} size {r.bounds.size:F0}\n");
            Debug.Log($"[CliffsideReal] tall things near the tee:\n{tall}");
            Debug.Log($"[CliffsideReal] COST hole {hv.Hole.Number} tee view: {tris} tris, ~{draws} draws; realism-layer share {ours} tris, ~{ourDraws} draws\n{sb}");
        }

        /// The toy rocks round the hole, rebuilt as real stacks and arches (RealSeaStacks): DreamWorldArt's combined
        /// "Sculpted stone" / "Weathered edges" meshes (the smooth cones and the doughnut arch; split into their separate
        /// rocks here) and the course's ROCK_NEEDLE spikes. Built once per hole, after those pieces exist.
        static readonly HashSet<Renderer> stacked = new(), trimmed = new();
        static Transform stackRoot;
        static void Stacks()
        {
            if (!RealSeaStacks.Enabled || System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_ROCK") == "0") return;
            if (!stackRoot) return;
            if (!RealSeaStacks.Ready)
            {
                Material rough = null, rockM = null;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    var m = r.sharedMaterial; if (!m) continue;
                    if (!rockM && m.shader.name == "GolfArcade/GolfRock" && (m.name.EndsWith(" Cliff") || m.name.Contains("chalk") || m.name.StartsWith("LK_ROCK"))) rockM = m;   // hole 12's cliffs are "Coastal 12 authored chalk"
                    if (!rough && m.name.EndsWith(" Rough") && m.shader.name == "GolfArcade/GolfGround") rough = m;
                }
                if (!rockM) return;
                var stack = new Material(rockM) { name = "Real sea stack limestone" };
                // pass 2: a tileable rock scan (Poly Haven rock_face_03, already in MapPolish) instead of the whole-cliff photo, whose
                // big features mirrored into kaleidoscope patterns on the round stacks; tinted to the cliffs' sunlit limestone
                var wc = Resources.Load<Texture2D>("MapPolish/WildRock_C"); var wn = Resources.Load<Texture2D>("MapPolish/WildRock_N");
                if (wc)
                {
                    stack.SetTexture("_BaseMap", wc); if (wn) { stack.SetTexture("_BumpMap", wn); stack.SetFloat("_NormalEnabled", 1); stack.SetFloat("_TriplanarNormals", 1); stack.SetFloat("_BumpScale", 1.5f); }
                    stack.SetFloat("_PaletteMode", 0); stack.SetFloat("_AuthoredUV", 0); stack.SetFloat("_RockMipBias", 0); stack.SetFloat("_StrataStrength", .06f);
                    stack.SetColor("_BaseColor", new Color(.30f / .2302f, .285f / .1437f, .25f / .0825f).gamma);   // rock_face_03 linear mean (.23,.14,.08) -> weathered limestone (.30,.29,.25); (.46,.43,.38) read as wax
                }
                stack.SetFloat("_RockScale", .11f); stack.SetFloat("_WetFoot", .8f); stack.SetFloat("_GeologicalMacro", .65f); stack.SetFloat("_HeightStrength", .8f);
                stack.SetFloat("_Smoothness", .12f); stack.SetFloat("_Cap", 0);   // thin bright grass bands on the ledges read as paint
                RealSeaStacks.Materials(stack, rough);
            }
            int built = 0, seed = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (stacked.Contains(r)) { if (r.enabled) r.enabled = false; continue; }   // hole 12 turns its dream rocks back on
                if (!r.enabled) continue;
                var m = r.sharedMaterial; if (!m) continue;
                var parent = r.transform.parent;
                bool dream = r.name.StartsWith("Dream catalogue") && (m.name == "Sculpted stone" || m.name == "Weathered edges");
                bool needle = parent && parent.name.StartsWith("ROCK_NEEDLE");
                if (!dream && !needle) continue;
                stacked.Add(r);
                if (needle)
                {
                    var b = r.bounds; float rad = Mathf.Max(b.extents.x, b.extents.z) * 1.45f;
                    RealSeaStacks.Stack(stackRoot, new Vector3(b.center.x, Mathf.Max(0, b.min.y), b.center.z), rad, b.size.y * 1.05f, .72f, 101 + seed++, false);
                    r.enabled = false; built++; continue;
                }
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                foreach (var part in Parts(mf.sharedMesh, r.transform.localToWorldMatrix))
                {
                    var b = part.bounds; if (b.size.y < 3) continue;
                    if (part.arch)
                    {
                        bool alongX = b.size.x > b.size.z; var half = alongX ? new Vector3(b.extents.x * .82f, 0, 0) : new Vector3(0, 0, b.extents.z * .82f);
                        float th = Mathf.Min(alongX ? b.size.z : b.size.x, b.size.y * .5f) * .9f;
                        RealSeaStacks.Arch(stackRoot, new Vector3(b.center.x, 0, b.center.z) - half, new Vector3(b.center.x, 0, b.center.z) + half, Mathf.Max(3, b.size.y - th), th, 202 + seed++);
                    }
                    else
                    {
                        float rad = (b.extents.x + b.extents.z) * .5f * .82f, h = b.max.y - Mathf.Max(0, b.min.y);
                        float slender = Mathf.Clamp01((h / Mathf.Max(rad, 1) - 2f) / 4f) * .8f;
                        RealSeaStacks.Stack(stackRoot, new Vector3(b.center.x, Mathf.Max(0, b.min.y), b.center.z), rad, h, slender, 303 + seed++, true);
                    }
                    built++;
                }
                r.enabled = false;
            }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || trimmed.Contains(r) || r.name != "DREAM_Stone") continue;
                trimmed.Add(r);
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var mesh = mf.sharedMesh; var parts = Parts(mesh, r.transform.localToWorldMatrix); var roots = lastRoots;
                var drop = new HashSet<int>();
                foreach (var part in parts)
                {
                    var b = part.bounds; float rad = (b.extents.x + b.extents.z) * .5f;
                    Debug.Log($"[CliffsideReal] {r.name} part centre {b.center:F0} size {b.size:F0} arch {part.arch}");
                    // a smooth cone standing in the sea: grounded, tall, about as tall as it is wide, not an arch
                    if (part.arch || b.min.y > 2f || b.size.y < 15f || b.size.y > rad * 3.5f) continue;
                    drop.Add(part.root);
                    RealSeaStacks.Stack(stackRoot, new Vector3(b.center.x, Mathf.Max(0, b.min.y), b.center.z), rad * .82f, b.max.y - Mathf.Max(0, b.min.y), .1f, 505 + built, true);
                    built++;
                }
                if (drop.Count == 0) continue;
                var copy = Object.Instantiate(mesh); copy.name = mesh.name + " (cones out)";
                for (int sm = 0; sm < copy.subMeshCount; sm++)
                {
                    var t = copy.GetTriangles(sm); var keep = new List<int>(t.Length);
                    for (int q = 0; q < t.Length; q += 3) if (!drop.Contains(roots[t[q]])) { keep.Add(t[q]); keep.Add(t[q + 1]); keep.Add(t[q + 2]); }
                    copy.SetTriangles(keep, sm);
                }
                mf.sharedMesh = copy;
                Debug.Log($"[CliffsideReal] {drop.Count} smooth cones taken out of {r.name} (its floating islands and arches stay)");
            }
            if (built > 0) Debug.Log($"[CliffsideReal] {built} toy rocks rebuilt as real limestone stacks/arches");
        }

        struct Part { public Bounds bounds; public bool arch; public int root; }
        /// Connected pieces of a combined mesh (vertices welded at 1 cm), each with its world bounds; a piece is an arch
        /// when nothing of it stands over the middle of its footprint low down (the opening).
        static int[] lastRoots;
        static List<Part> Parts(Mesh mesh, Matrix4x4 l2w)
        {
            var v = mesh.vertices; var t = mesh.triangles; var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) w[i] = l2w.MultiplyPoint3x4(v[i]);
            var weld = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(w[i] * 100); if (!weld.TryGetValue(k, out int j)) weld[k] = j = weld.Count; id[i] = j; }
            var par = new int[weld.Count]; for (int i = 0; i < par.Length; i++) par[i] = i;
            int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
            for (int q = 0; q < t.Length; q += 3) { int a = Find(id[t[q]]), b = Find(id[t[q + 1]]), c = Find(id[t[q + 2]]); par[b] = a; par[Find(c)] = a; }
            lastRoots = new int[v.Length]; for (int i = 0; i < v.Length; i++) lastRoots[i] = Find(id[i]);
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < v.Length; i++) { int g = Find(id[i]); if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<int>(); l.Add(i); }
            var res = new List<Part>();
            foreach (var l in groups.Values)
            {
                var b = new Bounds(w[l[0]], Vector3.zero); foreach (int i in l) b.Encapsulate(w[i]);
                // the opening: no vertex in the middle fifth of the long axis below 40 % height
                bool alongX = b.size.x > b.size.z; int low = 0;
                foreach (int i in l)
                {
                    var p = w[i]; float along = alongX ? (p.x - b.center.x) / b.extents.x : (p.z - b.center.z) / Mathf.Max(b.extents.z, .01f);
                    if (Mathf.Abs(along) < .2f && p.y < b.min.y + b.size.y * .4f) low++;
                }
                float aspect = Mathf.Max(b.size.x, b.size.z) / Mathf.Max(.1f, Mathf.Min(b.size.x, b.size.z));
                res.Add(new Part { bounds = b, arch = low == 0 && aspect > 1.6f && l.Count > 30, root = lastRoots[l[0]] });
            }
            return res;
        }

        /// The course's own cliffs ("Course N Cliff"), boulders (LK_ROCK, the darker wet LK_ROCK_WET at the waterline) and
        /// masonry onto the grey limestone scan hole 12's cliffs use (Course/Resort/ReferenceCliff02, real colour, real
        /// normal map, triplanar so the tall faces do not stretch), lifted to sunlit chalk like hole 12 (CliffTint).
        static readonly Color Chalk = new Color(1.42f, 1.38f, 1.30f), Wet = new Color(.62f, .62f, .60f), Masonry = new Color(1.25f, 1.20f, 1.10f);
        public static bool Rock(Material m)
        {
            if (!Enabled || System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_ROCK") == "0") return false;
            string n = m.name; bool cliff = n.EndsWith(" Cliff") || n.Contains(" Cliff "), wet = n.StartsWith("LK_ROCK_WET"), rock = !wet && n.StartsWith("LK_ROCK"), mas = n.StartsWith("LK_MASONRY");
            int wood = n.IndexOf(" Wood:");
            if (wood > 0 && ColorUtility.TryParseHtmlString("#" + n.Substring(wood + 6, Mathf.Min(6, n.Length - wood - 6)), out var authored))
            {
                // stairs, decks and rails in painted orange/tan: weathered timber (half the saturation, a little darker)
                Color.RGBToHSV(authored, out float h, out float sat, out float val);
                var target = Color.HSVToRGB(h, sat * .45f, val * .82f);
                var k = new Color(target.r / Mathf.Max(.02f, authored.r), target.g / Mathf.Max(.02f, authored.g), target.b / Mathf.Max(.02f, authored.b));
                var bc = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(bc.r * k.r, bc.g * k.g, bc.b * k.b, bc.a));
                m.SetFloat("_Smoothness", .08f);
                Debug.Log($"[CliffsideReal] weathered timber: {n}");
                return true;
            }
            if (!cliff && !wet && !rock && !mas) return false;
            var c = Resources.Load<Texture2D>("Course/Resort/ReferenceCliff02_C"); var nm = Resources.Load<Texture2D>("Course/Resort/ReferenceCliff02_N");
            if (!c) return false;
            if ((rock || wet) && Resources.Load<Texture2D>("MapPolish/WildRock_C"))
            {
                // pass 2: boulders on the tileable rock scan (rock_face_03), tinted to the limestone; the cliff photo's big
                // features stretched into zig-zag chevrons on their slanted faces
                m.SetTexture("_BaseMap", Resources.Load<Texture2D>("MapPolish/WildRock_C"));
                var wn = Resources.Load<Texture2D>("MapPolish/WildRock_N"); if (wn) { m.SetTexture("_BumpMap", wn); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.4f); }
                m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_RockScale", .25f); m.SetFloat("_RockMipBias", 0);
                m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0); m.SetFloat("_HeightStrength", .7f); m.SetFloat("_GeologicalMacro", .3f);
                var lime = wet ? new Color(.16f, .16f, .15f) : new Color(.30f, .285f, .25f);
                m.SetColor("_BaseColor", new Color(lime.r / .2302f, lime.g / .1437f, lime.b / .0825f).gamma);
                m.SetFloat("_Smoothness", wet ? .4f : .1f);
                if (m.HasProperty("_EmissionEnabled")) m.SetFloat("_EmissionEnabled", 0);
                Debug.Log($"[CliffsideReal] boulders on the tileable rock scan: {n}");
                return true;
            }
            m.SetTexture("_BaseMap", c);
            if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", cliff ? 1.2f : 1f); }
            m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0);
            m.SetFloat("_RockScale", cliff ? .045f : mas ? .25f : .12f); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0);
            m.SetFloat("_HeightStrength", .25f); m.SetFloat("_GeologicalMacro", cliff ? .35f : .2f);
            if (m.HasProperty("_WetFoot")) m.SetFloat("_WetFoot", cliff ? .6f : 0);
            m.SetColor("_BaseColor", wet ? Wet : mas ? Masonry : Chalk);
            m.SetFloat("_Smoothness", wet ? .38f : .1f);
            if (m.HasProperty("_EmissionEnabled")) m.SetFloat("_EmissionEnabled", 0);
            Debug.Log($"[CliffsideReal] rock on the limestone scan: {n}");
            return true;
        }

        /// One log line per (shader / material) on the hole with renderer count, triangles and a sample renderer name.
        static void Census(GameObject model, Hole hole)
        {
            var rows = new SortedDictionary<string, (int n, long tris, string sample, Bounds b)>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); long tris = mf && mf.sharedMesh ? mf.sharedMesh.triangles.LongLength / 3 : 0;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader) continue;
                    string key = m.shader.name + " / " + m.name;
                    if (rows.TryGetValue(key, out var row)) { row.b.Encapsulate(r.bounds); rows[key] = (row.n + 1, row.tris + tris, row.sample, row.b); }
                    else rows[key] = (1, tris, r.name, r.bounds);
                }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in rows) sb.Append($"  {kv.Key}: {kv.Value.n} renderers, {kv.Value.tris} tris, e.g. '{kv.Value.sample}', bounds {kv.Value.b.center:F0} {kv.Value.b.size:F0}\n");
            Debug.Log($"[CliffsideReal] hole {hole.Number} census:\n{sb}");
        }
    }
}
