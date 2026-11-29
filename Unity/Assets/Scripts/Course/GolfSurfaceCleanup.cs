using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Course
{
    /// map-polish 11-24: the course's turf surfaces (green, fringe, tee, fairway, rough) are separate meshes laid over one
    /// another at nearly the same height; wherever a lower-ranked one rises a few centimetres above a higher-ranked one it
    /// shows through: fairway shards poking up through the green, a rough/fairway/fringe patchwork on the slopes. This is a
    /// render-only clean-up (the colliders, so the ball and the putting read, are untouched):
    ///   1. stacking: green over fringe/tee over fairway over rough; a lower layer's vertex under a higher layer drops
    ///      Sink yd beneath it, so only the higher layer's own (authored, smooth) outline shows;
    ///   2. a stray fringe piece nowhere near a green takes the rough's material (a collar is a ring round a green);
    ///   3. the rough's outer edge (where it meets the cliffs) loses its saw teeth: a boundary vertex standing above its
    ///      boundary neighbours comes down toward them.
    /// GOLF_SURFACE_CLEANUP=0 turns it off.
    public static class GolfSurfaceCleanup
    {
        static float Sink = .22f; const float Reach = .9f;
        const int Layer = 31;

        static readonly (float, float)[] Bary = { (1/3f, 1/3f), (.5f, 0), (0, .5f), (.5f, .5f), (.25f, .25f), (.5f, .25f), (.25f, .5f), (.75f, .125f), (.125f, .75f), (.125f, .125f) };
        static readonly Vector3[] Ring = MakeRing();
        static Vector3[] MakeRing() { var l = new List<Vector3>(); foreach (float r in new[] { .8f, 1.8f }) for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; l.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); } return l.ToArray(); }
        sealed class Piece { public MeshRenderer r; public MeshFilter f; public Material m; public int rank; }

        static int Rank(Material m)
        {
            if (m && m.shader && (m.shader.name == "GolfArcade/MajesticLavaGround" || m.name.EndsWith(" Ash"))) return 0;   // Magma's ash rough (swapped to the lava ground later): under the mown turf like rough
            if (!m || !m.shader || m.shader.name != "GolfArcade/GolfGround" || !m.HasProperty("_Surface")) return -1;
            float s = m.GetFloat("_Surface");
            if (s > 4.5f) return -1;                 // sand and beyond: left alone
            if (s > 1.5f && s < 2.5f) return 3;      // green
            if (s > 2.5f) return 2;                  // tee, fringe
            if (s > .5f) return 1;                   // fairway
            return 0;                                // rough
        }

        public static void Apply(GameObject model, Vector3? pin = null, float sink = .22f, bool keepFringe = false)
        {
            Sink = sink;   // Magma: a lava-ground layer lies just under the turf, so tuck only a few cm
            if (!model || System.Environment.GetEnvironmentVariable("GOLF_SURFACE_CLEANUP") == "0") return;
            var pieces = new List<Piece>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var f = r.GetComponent<MeshFilter>(); if (!r.enabled || !f || !f.sharedMesh || !f.sharedMesh.isReadable) continue;
                var mats = r.sharedMaterials;
                if (mats.Length != 1) { foreach (var mm in mats) if (Rank(mm) >= 0) { Debug.Log($"[SurfaceCleanup] skipped multi-material turf {r.name} ({mats.Length} materials) at {r.bounds.center}"); break; } continue; }
                int rank = Rank(mats[0]); if (rank < 0) continue;
                pieces.Add(new Piece { r = r, f = f, m = mats[0], rank = rank });
            }
            if (pieces.Count == 0) return;
            // 0a. upside-down turf: a triangle wound the wrong way is culled from above, so whatever lies under it shows
            // through (hole 21: a 4 yd rectangle of lava ground where the tee shot lands). Wind them face-up.
            bool magma = sink < .1f;   // Magma (11-24 magma2): the passes below are new and only proved there
            int flipped = 0; if (magma) foreach (var p in pieces) flipped += FlipDown(p);
            // 0b. render gaps the gap loops miss (hole 21: a ragged band of lava ground between two fairway meshes in front
            // of the green, where the game's own ground says fairway): a fairway patch traced round them, laid on the
            // physics ground, joined into the stacking below so the lava ground tucks under it
            if (magma && pin.HasValue && System.Environment.GetEnvironmentVariable("GOLF_TURF_PATCH") != "0") { var patch = TurfPatch(model, pieces, pin.Value); if (patch != null) pieces.Add(patch); }

            // 2. stray fringe: not within 8 yd of any green
            Material rough = null; var greens = new List<Bounds>();
            foreach (var p in pieces) { if (p.rank == 0 && !rough) rough = p.m; if (p.rank == 3) { var b = p.r.bounds; b.Expand(16f); greens.Add(b); } }
            Material fairway = null; foreach (var p in pieces) if (p.rank == 1 && !fairway) fairway = p.m;
            int stray = 0;
            foreach (var p in pieces)
            {
                if (p.rank != 2 || !rough || !p.m.name.Contains("Fringe")) continue;
                bool near = false; foreach (var g in greens) if (g.Intersects(p.r.bounds)) { near = true; break; }
                if (near) continue;
                p.r.sharedMaterial = rough; p.m = rough; p.rank = 0; stray++;
            }
            // the rest of the fringe on these holes lies in slabs on the banks, not as a collar: it takes the fairway's turf
            // (Cliffside keeps its fringe: there it is a real collar round the green)
            if (!keepFringe) foreach (var p in pieces)
                if (p.rank == 2 && fairway && p.m.name.Contains("Fringe")) { p.r.sharedMaterial = fairway; p.m = fairway; p.rank = 1; }

            // 0. notches in a green's outline (a missing triangle leaves a sharp bite of collar in the putting surface)
            int filled = 0; foreach (var p in pieces) if (p.rank == 3) filled += FillNotches(p);
            // Magma: the fairways have gaps and bites where the ash shows through. Close them, but only over ash (never over
            // a bunker or off the course): a probe of the ash pieces and the sand answers what lies under each new triangle.
            var ashProbes = new List<GameObject>(); var ashSet = new HashSet<Collider>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>(); var m = r.sharedMaterial; if (!r.enabled || !mf || !mf.sharedMesh || !m || !m.shader) continue;
                bool ash = m.shader.name == "GolfArcade/MajesticLavaGround" || m.name.EndsWith(" Ash");
                bool sand = m.shader.name == "GolfArcade/GolfGround" && m.IsKeywordEnabled("_GOLF_SAND");
                if (!ash && !sand) continue;
                if (r.bounds.size.x > 1000) continue;   // the endless ash plain far below
                var g = new GameObject("ASH_PROBE"); g.layer = Layer; g.hideFlags = HideFlags.HideAndDontSave;
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                var c = g.AddComponent<MeshCollider>(); c.sharedMesh = mf.sharedMesh; ashProbes.Add(g); if (ash) ashSet.Add(c);
            }
            if (ashSet.Count > 0)
            {
                Physics.SyncTransforms();
                bool OverAsh(Vector3 c) => Physics.Raycast(c + Vector3.up * 1.5f, Vector3.down, out var h, 4f, 1 << Layer, QueryTriggerInteraction.Ignore) && ashSet.Contains(h.collider);
                foreach (var p in pieces) if (p.rank == 1 && p.m.name.Contains("Fairway")) filled += FillNotches(p, 14, OverAsh);
            }
            foreach (var g in ashProbes) Object.DestroyImmediate(g);
            Physics.SyncTransforms();

            // 1. stacking. Each piece gets a probe collider on a scratch layer. Order: the green first, then the pieces by how
            // much of each is on top today (a layer that mostly lies hidden under the others is a base, not a cover).
            var temp = new List<GameObject>(); var tempMeshes = new List<Mesh>(); var probe = new Dictionary<Piece, MeshCollider>();
            int moved = 0, rim = 0, arch = 0; int mask = 1 << Layer;
            try
            {
                foreach (var p in pieces)
                {
                    var go = new GameObject("SURFACE_CLEANUP_PROBE"); go.layer = Layer; go.hideFlags = HideFlags.HideAndDontSave;
                    go.transform.SetPositionAndRotation(p.r.transform.position, p.r.transform.rotation); go.transform.localScale = p.r.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = p.f.sharedMesh; temp.Add(go); probe[p] = mc;
                }
                void Only(System.Func<Piece, bool> on) { foreach (var kv in probe) kv.Value.enabled = on(kv.Key); Physics.SyncTransforms(); }
                var score = new Dictionary<Piece, float>();
                foreach (var p in pieces)
                {
                    Only(q => q != p);
                    var v = p.f.sharedMesh.vertices; var tr = p.r.transform; int covered = 0, n = 0, step = Mathf.Max(1, v.Length / 1500);
                    for (int i = 0; i < v.Length; i += step)
                    {
                        var w = tr.TransformPoint(v[i]); n++;
                        if (Physics.Raycast(w + Vector3.up * Reach, Vector3.down, out var hit, Reach, mask, QueryTriggerInteraction.Ignore) && hit.point.y > w.y + .01f) covered++;
                    }
                    score[p] = (p.rank == 3 ? 10 : 0) + 1f - covered / (float)Mathf.Max(1, n);
                }
                var order = new List<Piece>(pieces);
                // the green first, rough never over mown turf, otherwise whichever is on top more today
                order.Sort((a, b) => { int ka = a.rank == 3 ? 2 : a.rank >= 1 ? 1 : 0, kb = b.rank == 3 ? 2 : b.rank >= 1 ? 1 : 0; return ka != kb ? kb.CompareTo(ka) : score[b].CompareTo(score[a]); });
                var sb = new System.Text.StringBuilder();
                foreach (var p in order) sb.Append($" {p.m.name}[{p.r.name}, {p.f.sharedMesh.triangles.Length / 3} tris]({score[p] % 10:F2})");
                Debug.Log("[SurfaceCleanup] cover order:" + sb);
                for (int k = 1; k < order.Count; k++)
                {
                    var p = order[k]; var above = new HashSet<Piece>(order.GetRange(0, k));
                    Only(q => above.Contains(q));
                    var mesh = Object.Instantiate(p.f.sharedMesh); mesh.name = p.f.sharedMesh.name + " stacked"; tempMeshes.Add(mesh);
                    var v = mesh.vertices; var tr = p.r.transform; bool changed = false;
                    // Magma's lava ground can stand a yard or more proud of the fairway (a cracked plate in the middle of it): search wider
                    bool ash = p.rank == 0 && (p.m.name.EndsWith(" Ash") || p.m.shader.name == "GolfArcade/MajesticLavaGround");
                    float reach = ash ? 3f : Reach;
                    for (int i = 0; i < v.Length; i++)
                    {
                        var w = tr.TransformPoint(v[i]); float want = float.MaxValue;
                        if (Physics.Raycast(w + Vector3.up * reach, Vector3.down, out var hit, reach * 2 + Sink, mask, QueryTriggerInteraction.Ignore)) want = hit.point.y - Sink;
                        // round a green: a vertex just outside its edge comes down flush with it too, so no sliver of a
                        // lower layer's triangle shows across the edge
                        if (want == float.MaxValue && order[0].rank == 3)
                            foreach (var d in Ring)
                                if (probe[order[0]].Raycast(new Ray(w + d + Vector3.up * Reach, Vector3.down), out var h2, Reach * 2 + Sink))
                                { want = Mathf.Min(want, h2.point.y - .05f); }
                        if (want == float.MaxValue || w.y <= want) continue;
                        if (hit.collider == null) rim++;
                        w.y = want; v[i] = tr.InverseTransformPoint(w); changed = true; moved++;
                    }
                    // a big triangle whose corners all stand off the green can still arch over its edge: test points inside
                    // every triangle against the green and drop the whole triangle until none is above it
                    if (ash)
                    {
                        // lava ground: no point inside any of its triangles may stand above the mown turf over it
                        var t = mesh.triangles; var drop = new float[v.Length];
                        Vector2? dbgAt = null; var gpe = System.Environment.GetEnvironmentVariable("GOLF_GAP_PROBE");
                        if (!string.IsNullOrEmpty(gpe)) { var xz0 = gpe.Split(','); dbgAt = new Vector2(float.Parse(xz0[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xz0[1], System.Globalization.CultureInfo.InvariantCulture)); }
                        for (int q = 0; q < t.Length; q += 3)
                        {
                            Vector3 a = tr.TransformPoint(v[t[q]]), b = tr.TransformPoint(v[t[q + 1]]), c = tr.TransformPoint(v[t[q + 2]]);
                            float need = 0;
                            // a dense grid over the triangle (they are big; the turf dips in places a few samples miss)
                            float edge = Mathf.Max((b - a).magnitude, Mathf.Max((c - b).magnitude, (a - c).magnitude));
                            int steps = Mathf.Clamp(Mathf.CeilToInt(edge / 1.5f), 3, 60);
                            for (int iu = 0; iu <= steps; iu++)
                                for (int iw = 0; iw <= steps - iu; iw++)
                                {
                                    float u = iu / (float)steps, w2 = iw / (float)steps;
                                    var sp = a + (b - a) * u + (c - a) * w2;
                                    if (Physics.Raycast(sp + Vector3.up * reach, Vector3.down, out var gh, reach * 2 + Sink, mask, QueryTriggerInteraction.Ignore))
                                        need = Mathf.Max(need, sp.y - (gh.point.y - Sink));
                                }
                            if (dbgAt.HasValue && InTri(dbgAt.Value, new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z)))
                            {
                                bool hitAt = Physics.Raycast(new Vector3(dbgAt.Value.x, a.y + reach, dbgAt.Value.y), Vector3.down, out var dh, reach * 2 + Sink, mask, QueryTriggerInteraction.Ignore);
                                Debug.Log($"[SurfaceCleanup] probe tri {q / 3} of {p.r.name}: corners y {a.y:F2} {b.y:F2} {c.y:F2} edge {edge:F1} steps {steps} need {need:F3}; turf over the probe {(hitAt ? dh.collider.name + " y " + dh.point.y.ToString("F2") : "none")}");
                            }
                            if (need <= 0) continue;
                            drop[t[q]] = Mathf.Max(drop[t[q]], need); drop[t[q + 1]] = Mathf.Max(drop[t[q + 1]], need); drop[t[q + 2]] = Mathf.Max(drop[t[q + 2]], need);
                        }
                        for (int i = 0; i < v.Length; i++)
                            if (drop[i] > 0) { var w = tr.TransformPoint(v[i]); w.y -= drop[i]; v[i] = tr.InverseTransformPoint(w); changed = true; arch++; }
                    }
                    if (order[0].rank == 3)
                    {
                        var green = probe[order[0]]; var t = mesh.triangles; var drop = new float[v.Length];
                        for (int q = 0; q < t.Length; q += 3)
                        {
                            Vector3 a = tr.TransformPoint(v[t[q]]), b = tr.TransformPoint(v[t[q + 1]]), c = tr.TransformPoint(v[t[q + 2]]);
                            var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
                            var gb = green.bounds; if (hi.x < gb.min.x - 1 || lo.x > gb.max.x + 1 || hi.z < gb.min.z - 1 || lo.z > gb.max.z + 1) continue;
                            float need = 0;
                            foreach (var (u, w2) in Bary)
                            {
                                var sp = a + (b - a) * u + (c - a) * w2;
                                if (green.Raycast(new Ray(sp + Vector3.up * Reach, Vector3.down), out var gh, Reach * 2 + Sink))
                                    need = Mathf.Max(need, sp.y - (gh.point.y - .06f));
                            }
                            if (need <= 0) continue;
                            drop[t[q]] = Mathf.Max(drop[t[q]], need); drop[t[q + 1]] = Mathf.Max(drop[t[q + 1]], need); drop[t[q + 2]] = Mathf.Max(drop[t[q + 2]], need);
                        }
                        for (int i = 0; i < v.Length; i++)
                            if (drop[i] > 0) { var w = tr.TransformPoint(v[i]); w.y -= drop[i]; v[i] = tr.InverseTransformPoint(w); changed = true; arch++; }
                    }
                    // the probe must follow: a later (lower-ranked) layer is tucked under where this one lies NOW (11-24
                    // magma2: a stale probe left hole 21's lava ground over a fairway that had been tucked 15 cm down)
                    if (changed) { mesh.vertices = v; mesh.RecalculateBounds(); p.f.sharedMesh = mesh; tempMeshes.Remove(mesh); if (magma) { probe[p].sharedMesh = null; probe[p].sharedMesh = mesh; } }
                }
            }
            finally
            {
                foreach (var g in temp) Object.DestroyImmediate(g);
                foreach (var m in tempMeshes) Object.DestroyImmediate(m);
                Physics.SyncTransforms();
            }

            // 4. a belt of shrubs where the banks round the green run into the rock walls (hides the saw-tooth seam)
            int shrubs = pin.HasValue ? CliffFoot(model, pieces, pin.Value) : 0;
            Debug.Log($"[SurfaceCleanup] {shrubs} shrubs along the cliff foot round the green");

            var gp = System.Environment.GetEnvironmentVariable("GOLF_GAP_PROBE");
            if (!string.IsNullOrEmpty(gp))
            {
                var xz = gp.Split(','); float px = float.Parse(xz[0], System.Globalization.CultureInfo.InvariantCulture), pz = float.Parse(xz[1], System.Globalization.CultureInfo.InvariantCulture);
                var sb = new System.Text.StringBuilder();
                foreach (var h in Physics.RaycastAll(new Vector3(px, 400, pz), Vector3.down, 800)) sb.Append($" [{h.collider.name} y {h.point.y:F2}]");
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var b = r.bounds; if (px < b.min.x || px > b.max.x || pz < b.min.z || pz > b.max.z) continue;
                    var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                    var go = new GameObject("P"); go.layer = Layer; go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; Physics.SyncTransforms();
                    if (mc.Raycast(new Ray(new Vector3(px, 400, pz), Vector3.down), out var hh, 800)) sb.Append($" RENDER {r.name} [{(r.sharedMaterial ? r.sharedMaterial.name : "-")}] y {hh.point.y:F2} tri {hh.triangleIndex};");
                    Object.DestroyImmediate(go);
                }
                Debug.Log($"[SurfaceCleanup] probe {px},{pz}:{sb}");
            }
            if (pin.HasValue && System.Environment.GetEnvironmentVariable("GOLF_GROUND_MAP") is string gm && gm.Length > 0) GroundMap(model, pieces, pin.Value, gm);
            // 6. gaps in the turf render meshes (the physics underneath says fairway/green; the lava ground showed through)
            int gaps = FillGaps(model, pieces);
            Debug.Log($"[SurfaceCleanup] {gaps} turf gaps filled where the ground below is turf");

            // 5. smooth shading: the turf meshes are low-poly and each facet shaded flat (a green read as plates); average the
            // normals over welded positions so the undulations shade as rolling ground. Render meshes only.
            int smoothed = 0; foreach (var p in pieces) smoothed += SmoothNormals(p.f);
            Debug.Log($"[SurfaceCleanup] {smoothed} turf vertices given smooth normals");

            // 3. the rough's saw-toothed outer edge
            int teeth = 0;
            if (System.Environment.GetEnvironmentVariable("GOLF_SURFACE_EDGE_TEETH") == "1") foreach (var p in pieces) if (p.rank == 0) teeth += SmoothEdge(p.f);   // off: it uncovered what lay behind the edge
            Debug.Log($"[SurfaceCleanup] {pieces.Count} turf pieces: {filled} notch triangles filled in the greens, {moved} vertices tucked under a higher surface ({rim} at a green edge, {arch} under arching triangles), {stray} stray fringe pieces made rough, {teeth} edge teeth lowered, {flipped} upside-down triangles turned face-up");
        }

        static int CliffFoot(GameObject model, List<Piece> pieces, Vector3 pin)
        {
            var tex = Resources.Load<Texture2D>("MapPolish/LeafCards_C"); var sh = Resources.Load<Shader>("Course/Shaders/GolfLeafCards");
            if (!tex || !sh) return 0;
            var rng = new System.Random(77); float R() => (float)rng.NextDouble();
            var spots = new List<Vector3>();
            // the rock walls are render-only: probe colliders from their meshes, on the scratch layer
            var rocks = new List<GameObject>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>(); var m = r.sharedMaterial;
                if (!r.enabled || !mf || !mf.sharedMesh || !m || !m.shader) continue;
                string sn = m.shader.name;
                if (sn == "GolfArcade/GolfGround" || sn.Contains("Leaf") || sn.Contains("Plants") || sn.Contains("Water") || sn.Contains("Ocean") || sn.Contains("Sky") || sn.Contains("Cloud")) continue;
                if (r.bounds.size.y < 1.5f) continue;   // walls, bluffs, boulders, trunks: things that stand up
                if (r.bounds.SqrDistance(pin) > 70f * 70f) continue;
                var go0 = new GameObject("CLIFF_PROBE"); go0.layer = Layer; go0.hideFlags = HideFlags.HideAndDontSave;
                go0.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go0.transform.localScale = r.transform.lossyScale;
                go0.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; rocks.Add(go0);
            }
            Physics.SyncTransforms();
            try {
            foreach (var p in pieces)
            {
                if (p.rank != 0) continue;
                var v = p.f.sharedMesh.vertices; var tr = p.r.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    var w = tr.TransformPoint(v[i]); var flat = w - pin; flat.y = 0;
                    if (flat.magnitude > 55f || w.y < pin.y + .8f) continue;   // the banks above the green
                    var outDir = flat.normalized; if (outDir.sqrMagnitude < .5f) continue;
                    bool cliff = false;
                    foreach (var d in new[] { outDir, Quaternion.Euler(0, 35, 0) * outDir, Quaternion.Euler(0, -35, 0) * outDir })
                        if (Physics.Raycast(w + Vector3.up * .6f, d, out var h, 4.5f, 1 << Layer, QueryTriggerInteraction.Ignore) && Mathf.Abs(h.normal.y) < .7f) { cliff = true; break; }
                    if (!cliff) continue;
                    bool near = false; foreach (var s0 in spots) if ((s0 - w).sqrMagnitude < 1.1f * 1.1f) { near = true; break; }
                    if (!near) spots.Add(w);
                }
            }
            var dbg = new System.Text.StringBuilder(); foreach (var sp in spots) { var f0 = sp - pin; dbg.Append($" ({f0.x:F0},{f0.y:F1},{f0.z:F0})"); }
            Debug.Log($"[SurfaceCleanup] probes {rocks.Count}; shrub spots relative to the pin:{dbg}");
            } finally { foreach (var g in rocks) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
            if (spots.Count == 0) return 0;
            var mat = new Material(sh) { name = "Cliff foot shrubs" }; mat.SetTexture("_BaseMap", tex);
            var vb = new List<Vector3>(); var nb = new List<Vector3>(); var ub = new List<Vector2>(); var cb = new List<Color>(); var ib = new List<int>();
            foreach (var at0 in spots)
            {
                float size = 2.3f + R() * 1.5f; var tint = Color.Lerp(new Color(.80f, .90f, .78f), new Color(1.0f, .98f, .84f), R()); tint.a = .35f;
                for (int k = 0; k < 14; k++)
                {
                    var dir = new Vector3(R() * 2 - 1, .3f + R() * .9f, R() * 2 - 1).normalized;
                    var at = at0 + dir * size * .45f + Vector3.up * size * .3f;
                    var face = (dir + new Vector3(R() - .5f, 0, R() - .5f)).normalized;
                    var side = Vector3.Cross(face, Vector3.up); side = side.sqrMagnitude < .01f ? Vector3.right : side.normalized;
                    var up = Vector3.Cross(side, face); float h = size * (.42f + R() * .2f);
                    int bi = vb.Count, cell = rng.Next(4); float ou = (cell & 1) * .5f, ov = (cell >> 1) * .5f;
                    vb.Add(at - side * h - up * h); vb.Add(at + side * h - up * h); vb.Add(at + side * h + up * h); vb.Add(at - side * h + up * h);
                    ub.Add(new Vector2(ou, ov)); ub.Add(new Vector2(ou + .5f, ov)); ub.Add(new Vector2(ou + .5f, ov + .5f)); ub.Add(new Vector2(ou, ov + .5f));
                    var light = (dir + Vector3.up * .6f).normalized; var c = tint * Mathf.Lerp(.68f, 1.05f, dir.y); c.a = tint.a;
                    for (int q = 0; q < 4; q++) { nb.Add(light); cb.Add(c); }
                    ib.AddRange(new[] { bi, bi + 1, bi + 2, bi, bi + 2, bi + 3 });
                }
            }
            var mesh = new Mesh { name = "Cliff foot shrubs", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vb); mesh.SetNormals(nb); mesh.SetUVs(0, ub); mesh.SetColors(cb); mesh.SetTriangles(ib, 0); mesh.RecalculateBounds();
            var go = new GameObject("CLIFF_FOOT_SHRUBS"); go.transform.SetParent(model.transform, true);   // world identity kept: the vertices are world positions
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return spots.Count;
        }

        static int FillGaps(GameObject model, List<Piece> pieces)
        {
            var turf = pieces.FindAll(p => p.rank >= 1);
            if (turf.Count == 0) return 0;
            // weld every turf triangle in world space
            var key = new Dictionary<Vector3Int, int>(); var pos = new List<Vector3>(); var owner = new List<Piece>();
            var count = new Dictionary<long, int>(); var dir = new Dictionary<long, (int a, int b, Piece p)>();
            long E(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            foreach (var p in turf)
            {
                var v = p.f.sharedMesh.vertices; var t = p.f.sharedMesh.triangles; var tr = p.r.transform; var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var w = tr.TransformPoint(v[i]); var k = new Vector3Int(Mathf.RoundToInt(w.x * 50), Mathf.RoundToInt(w.y * 20), Mathf.RoundToInt(w.z * 50));
                    if (!key.TryGetValue(k, out int g)) { g = pos.Count; key.Add(k, g); pos.Add(w); owner.Add(p); }
                    id[i] = g;
                }
                for (int q = 0; q < t.Length; q += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = id[t[q + e]], b = id[t[q + (e + 1) % 3]]; if (a == b) continue;
                        var k = E(a, b); count[k] = count.TryGetValue(k, out int n) ? n + 1 : 1; dir[k] = (a, b, p);
                    }
            }
            var next = new Dictionary<int, List<(int to, Piece p)>>();
            foreach (var kv in count) if (kv.Value == 1) { var (a, b, p) = dir[kv.Key]; if (!next.TryGetValue(a, out var l)) next[a] = l = new List<(int, Piece)>(); l.Add((b, p)); }
            // probes: the turf render meshes (is the inside already drawn?)
            var probes = new List<GameObject>();
            foreach (var p in turf)
            {
                var go = new GameObject("GAP_PROBE"); go.layer = Layer; go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetPositionAndRotation(p.r.transform.position, p.r.transform.rotation); go.transform.localScale = p.r.transform.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = p.f.sharedMesh; probes.Add(go);
            }
            Physics.SyncTransforms();
            var verts = new List<Vector3>(); var tris = new List<int>(); Material mat = null; int filled = 0;
            var used = new HashSet<long>();
            try
            {
                foreach (var start in new List<int>(next.Keys))
                {
                    foreach (var first in next[start])
                    {
                        long ek = ((long)start << 32) | (uint)first.to; if (used.Contains(ek)) continue;
                        // walk the loop
                        var loop = new List<int> { start }; var pieceVotes = new Dictionary<Piece, int>(); int cur = first.to; used.Add(ek); pieceVotes[first.p] = 1; bool closed = false;
                        for (int guard = 0; guard < 2000; guard++)
                        {
                            if (cur == start) { closed = true; break; }
                            loop.Add(cur);
                            if (!next.TryGetValue(cur, out var outs)) break;
                            (int to, Piece p) step = default; bool found = false;
                            foreach (var o in outs) { long k2 = ((long)cur << 32) | (uint)o.to; if (!used.Contains(k2)) { step = o; used.Add(k2); found = true; break; } }
                            if (!found) break;
                            pieceVotes[step.p] = pieceVotes.TryGetValue(step.p, out int pv) ? pv + 1 : 1; cur = step.to;
                        }
                        if (!closed || loop.Count < 3) continue;
                        float per = 0; for (int i = 0; i < loop.Count; i++) per += Vector3.Distance(pos[loop[i]], pos[loop[(i + 1) % loop.Count]]);
                        if (per > 160) continue;
                        // a point inside: the centroid if inside, else the middle of the first ear we find
                        var poly = new List<Vector2>(); foreach (var g in loop) poly.Add(new Vector2(pos[g].x, pos[g].z));
                        var inside = Centroid(poly); if (!Inside(poly, inside)) { inside = (poly[0] + poly[1] + poly[2]) / 3f; if (!Inside(poly, inside)) continue; }
                        float yAvg = 0; foreach (var g in loop) yAvg += pos[g].y; yAvg /= loop.Count;
                        var probeAt = new Vector3(inside.x, yAvg + 5, inside.y);
                        if (Physics.Raycast(probeAt, Vector3.down, 10, 1 << Layer, QueryTriggerInteraction.Ignore)) continue;   // already drawn: an outline, not a gap
                        // what does the game's ground say is here?
                        string ground = "";
                        foreach (var h in Physics.RaycastAll(new Vector3(inside.x, yAvg + 60, inside.y), Vector3.down, 200, ~(1 << Layer), QueryTriggerInteraction.Ignore))
                            if (!h.collider.isTrigger && h.collider.GetComponent<Rigidbody>() == null) { if (ground == "" || h.point.y > float.MinValue) { ground = h.collider.name; break; } }
                        string gl = ground.ToLowerInvariant();
                        bool turfBelow = gl.Contains("fairway") || gl.Contains("green") || gl.Contains("fringe") || gl.Contains("tee") || gl.Contains("collar");
                        Debug.Log($"[SurfaceCleanup] gap: {loop.Count} edges, {per:F0} yd round, ground below '{ground}' -> {(turfBelow ? "fill" : "keep")}");
                        if (!turfBelow) continue;
                        Piece best = null; int bv = -1; foreach (var kv in pieceVotes) if (kv.Value > bv) { bv = kv.Value; best = kv.Key; }
                        if (!mat) mat = best.m;
                        if (best.m != mat) continue;   // one patch mesh, one material (green gaps would need their own; none seen)
                        var ears = EarClip(poly); if (ears == null) continue;
                        int baseIx = verts.Count; foreach (var g in loop) verts.Add(pos[g] + Vector3.up * .01f);
                        for (int q = 0; q < ears.Count; q += 3)
                        {
                            int a = ears[q], b = ears[q + 1], c = ears[q + 2];
                            var n = Vector3.Cross(pos[loop[b]] - pos[loop[a]], pos[loop[c]] - pos[loop[a]]);
                            if (n.y < 0) { tris.Add(baseIx + a); tris.Add(baseIx + b); tris.Add(baseIx + c); } else { tris.Add(baseIx + a); tris.Add(baseIx + c); tris.Add(baseIx + b); }
                        }
                        filled++;
                    }
                }
            }
            finally { foreach (var g in probes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
            if (filled == 0 || !mat) return filled;
            var mesh = new Mesh { name = "Turf gap patches", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // Unity's front faces wind clockwise seen from the normal side: make sure the normals face up
            var nn = mesh.normals; int down = 0; foreach (var n0 in nn) if (n0.y < 0) down++;
            if (down > nn.Length / 2) { for (int i = 0; i < tris.Count; i += 3) { int x = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = x; } mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); }
            var pgo = new GameObject("TURF_GAP_PATCHES"); pgo.transform.SetParent(model.transform, true);
            pgo.AddComponent<MeshFilter>().sharedMesh = mesh; var pr = pgo.AddComponent<MeshRenderer>(); pr.sharedMaterial = mat;
            return filled;
        }

        /// GOLF_GROUND_MAP=<png path>: a top-down map round the green, 0.5 yd a pixel. Left half: what the game's physics
        /// ground is (fairway blue, green yellow, fringe/first cut magenta, tee cyan, bunker white, other ground red, none
        /// black). Right half: the top drawn surface (same colours by turf rank, lava ground orange). Pin = a white cross.
        static void GroundMap(GameObject model, List<Piece> pieces, Vector3 pin, string path)
        {
            const float px = .5f; const int W = 320, H = 360;   // 160 x 180 yd: pin -150 .. +30 along z
            var probes = new List<GameObject>(); var pieceOf = new Dictionary<Collider, Piece>(); var ashCols = new HashSet<Collider>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>(); var m = r.sharedMaterial; if (!r.enabled || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || !m || !m.shader) continue;
                var pc = pieces.Find(q => q.r == r); bool ash = m.shader.name == "GolfArcade/MajesticLavaGround" || m.name.EndsWith(" Ash");
                bool sand = m.shader.name == "GolfArcade/GolfGround" && m.IsKeywordEnabled("_GOLF_SAND");
                if (pc == null && !ash && !sand) continue; if (r.bounds.size.x > 1000) continue;
                var g = new GameObject("MAP_PROBE"); g.layer = Layer; g.hideFlags = HideFlags.HideAndDontSave;
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                var c = g.AddComponent<MeshCollider>(); c.sharedMesh = mf.sharedMesh; probes.Add(g);
                if (pc != null) pieceOf[c] = pc; if (ash) ashCols.Add(c);
            }
            Physics.SyncTransforms();
            var tex = new Texture2D(W * 2 + 4, H, TextureFormat.RGB24, false);
            Color Cls(string n) { n = n.ToLowerInvariant(); return n.Contains("bunker") || n.Contains("sand") ? Color.white : n.Contains("green") ? Color.yellow : n.Contains("firstcut") || n.Contains("fringe") || n.Contains("collar") ? Color.magenta : n.Contains("fairway") ? Color.blue : n.Contains("tee") ? Color.cyan : new Color(.7f, .1f, .1f); }
            var names = new Dictionary<string, int>();
            try
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float wx = pin.x + (x - W / 2) * px, wz = pin.z - 150 + y * px;
                        Color a = Color.black, b = Color.black;
                        if (Physics.Raycast(new Vector3(wx, pin.y + 80, wz), Vector3.down, out var ph, 200, ~(1 << Layer), QueryTriggerInteraction.Ignore))
                        { a = Cls(ph.collider.name); names[ph.collider.name] = names.TryGetValue(ph.collider.name, out int k) ? k + 1 : 1; }
                        if (Physics.Raycast(new Vector3(wx, pin.y + 80, wz), Vector3.down, out var rh, 200, 1 << Layer, QueryTriggerInteraction.Ignore))
                        {
                            if (ashCols.Contains(rh.collider)) b = new Color(1, .5f, 0);
                            else if (pieceOf.TryGetValue(rh.collider, out var pc)) b = pc.rank == 3 ? Color.yellow : pc.rank == 2 ? Color.cyan : pc.rank == 1 ? Color.blue : new Color(.7f, .1f, .1f);
                            else b = Color.white;
                        }
                        if ((Mathf.Abs(wx - pin.x) < .6f && Mathf.Abs(wz - pin.z) < 3) || (Mathf.Abs(wz - pin.z) < .6f && Mathf.Abs(wx - pin.x) < 3)) a = b = Color.white;
                        if (Mathf.Abs(wz - pin.z + 50) < .3f || Mathf.Abs(wz - pin.z + 100) < .3f) { a *= .5f; b *= .5f; }   // 50 / 100 yd short of the pin
                        tex.SetPixel(x, y, a); tex.SetPixel(W + 4 + x, y, b);
                    }
            }
            finally { foreach (var g in probes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
            tex.Apply(); System.IO.File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            var sb = new System.Text.StringBuilder(); foreach (var kv in names) sb.Append($" {kv.Key}:{kv.Value}");
            Debug.Log($"[SurfaceCleanup] ground map {path} (x {pin.x - W / 2 * px:F0}..{pin.x + W / 2 * px:F0}, z {pin.z - 150:F0}..{pin.z + 30:F0}); physics colliders:{sb}");
        }

        static bool IsTurfCollider(string n) { n = n.ToLowerInvariant(); return !n.Contains("bunker") && (n.Contains("fairway") || n.Contains("green") || n.Contains("fringe") || n.Contains("collar") || n.Contains("firstcut")); }

        static Piece TurfPatch(GameObject model, List<Piece> pieces, Vector3 pin)
        {
            Material fair = null; foreach (var p in pieces) if (p.rank == 1 && p.m.name.Contains("Fairway")) { fair = p.m; break; }
            if (!fair) return null;
            const float cs = .5f; const int G = 280;   // 140 x 140 yd round the pin
            float x0 = pin.x - G * cs * .5f, z0 = pin.z - G * cs * .5f;
            var probes = new List<GameObject>(); var turfCols = new HashSet<Collider>();
            foreach (var p in pieces)
            {
                var g = new GameObject("PATCH_PROBE"); g.layer = Layer; g.hideFlags = HideFlags.HideAndDontSave;
                g.transform.SetPositionAndRotation(p.r.transform.position, p.r.transform.rotation); g.transform.localScale = p.r.transform.lossyScale;
                var c = g.AddComponent<MeshCollider>(); c.sharedMesh = p.f.sharedMesh; probes.Add(g); if (p.rank >= 1) turfCols.Add(c);
            }
            Physics.SyncTransforms();
            int N = G + 1; var phys = new float[N * N]; var want = new float[N * N]; var drawnY = new float[N * N];
            int need = 0;
            try
            {
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        int ix = j * N + i; float wx = x0 + i * cs, wz = z0 + j * cs; phys[ix] = float.NaN; drawnY[ix] = float.NaN;
                        var top = new Vector3(wx, pin.y + 80, wz);
                        if (!Physics.Raycast(top, Vector3.down, out var ph, 200, ~(1 << Layer), QueryTriggerInteraction.Ignore) || !IsTurfCollider(ph.collider.name)) continue;
                        phys[ix] = ph.point.y;
                        bool drawn = Physics.Raycast(top, Vector3.down, out var rh, 200, 1 << Layer, QueryTriggerInteraction.Ignore) && turfCols.Contains(rh.collider) && rh.point.y > ph.point.y - .6f;
                        if (drawn) drawnY[ix] = rh.point.y; else { want[ix] = 1; need++; }
                    }
            }
            finally { foreach (var g in probes) Object.DestroyImmediate(g); Physics.SyncTransforms(); }
            if (need < 8) { Debug.Log($"[SurfaceCleanup] turf patch: {need} uncovered turf points, nothing to do"); return null; }
            // reach 1.5 yd in under the drawn turf round each gap (so the seam hides under it), then blur for a smooth outline
            var grown = (float[])want.Clone();
            for (int pass = 0; pass < 3; pass++)
            {
                var nx = (float[])grown.Clone();
                for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++) { int ix = j * N + i; if (grown[ix] > 0 || float.IsNaN(drawnY[ix])) continue; if (grown[ix - 1] > 0 || grown[ix + 1] > 0 || grown[ix - N] > 0 || grown[ix + N] > 0) nx[ix] = 1; }
                grown = nx;
            }
            var f = new float[N * N];
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                {
                    float sum = 0, w = 0;
                    for (int dj = -2; dj <= 2; dj++) for (int di = -2; di <= 2; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= N || b >= N) continue; float k = 1f / (1 + di * di + dj * dj); sum += grown[b * N + a] * k; w += k; }
                    f[j * N + i] = sum / w - .38f;
                }
            // heights: on the physics ground, a few cm under any turf drawn there (the drawn turf keeps its own outline)
            float Hgt(int ix) { float y = !float.IsNaN(phys[ix]) ? phys[ix] : float.NaN; if (!float.IsNaN(drawnY[ix])) y = (float.IsNaN(y) ? drawnY[ix] : Mathf.Min(y, drawnY[ix])) - .04f; return y; }
            var hy = new float[N * N]; for (int ix = 0; ix < N * N; ix++) hy[ix] = Hgt(ix);
            // fill heights off the turf from the nearest neighbours (the blurred outline reaches a little past it)
            for (int pass = 0; pass < 4; pass++)
                for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
                    {
                        int ix = j * N + i; if (!float.IsNaN(hy[ix])) continue; float s0 = 0; int c0 = 0;
                        foreach (int o in new[] { ix - 1, ix + 1, ix - N, ix + N }) if (!float.IsNaN(hy[o])) { s0 += hy[o]; c0++; }
                        if (c0 > 0) hy[ix] = s0 / c0;
                    }
            // marching squares on f (inside > 0), corners in order (0,0) (1,0) (1,1) (0,1), fan-triangulated
            var verts = new List<Vector3>(); var tris = new List<int>();
            var poly = new List<Vector3>(8);
            for (int j = 0; j < N - 1; j++)
                for (int i = 0; i < N - 1; i++)
                {
                    int[] c = { j * N + i, j * N + i + 1, (j + 1) * N + i + 1, (j + 1) * N + i };
                    bool any = false, all = true; foreach (int q in c) { if (f[q] > 0) any = true; else all = false; }
                    if (!any) continue;
                    bool hOk = true; foreach (int q in c) if (float.IsNaN(hy[q])) hOk = false; if (!hOk) continue;
                    Vector3 P(int q) { int qi = q % N, qj = q / N; return new Vector3(x0 + qi * cs, hy[q], z0 + qj * cs); }
                    poly.Clear();
                    for (int e = 0; e < 4; e++)
                    {
                        int a = c[e], b = c[(e + 1) % 4];
                        if (f[a] > 0) poly.Add(P(a));
                        if ((f[a] > 0) != (f[b] > 0)) { float t = f[a] / (f[a] - f[b]); poly.Add(Vector3.Lerp(P(a), P(b), t)); }
                    }
                    if (poly.Count < 3) continue;
                    int bi = verts.Count; verts.AddRange(poly);
                    // clockwise seen from above (Unity's front face): the corners run anticlockwise in x/z, so wind 0, k+1, k
                    for (int k = 1; k + 1 < poly.Count; k++) { tris.Add(bi); tris.Add(bi + k + 1); tris.Add(bi + k); }
                }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { name = "Turf patch", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var nn = mesh.normals; int down = 0; foreach (var n0 in nn) if (n0.y < 0) down++;
            if (down > nn.Length / 2) { for (int i = 0; i < tris.Count; i += 3) { int x = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = x; } mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); }
            var go = new GameObject("TURF_PATCH"); go.transform.SetParent(model.transform, true); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            go.transform.SetParent(model.transform, true);
            var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = fair; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[SurfaceCleanup] turf patch: {need} points of turf ground with no turf drawn (0.5 yd grid) -> {tris.Count / 3} fairway triangles");
            return new Piece { r = mr, f = mf, m = fair, rank = 1 };
        }

        static int FlipDown(Piece p)
        {
            var mesh = p.f.sharedMesh; var v = mesh.vertices; var tr = p.r.transform; int n = 0; var sb = new System.Text.StringBuilder();
            bool mirrored = tr.lossyScale.x * tr.lossyScale.y * tr.lossyScale.z < 0;
            var subs = new List<int[]>(); for (int sm = 0; sm < mesh.subMeshCount; sm++) subs.Add(mesh.GetTriangles(sm));
            foreach (var t in subs)
                for (int q = 0; q < t.Length; q += 3)
                {
                    Vector3 a = tr.TransformPoint(v[t[q]]), b = tr.TransformPoint(v[t[q + 1]]), c = tr.TransformPoint(v[t[q + 2]]);
                    var nn = Vector3.Cross(b - a, c - a); if (mirrored) nn = -nn;
                    if (nn.sqrMagnitude < 1e-8f || nn.normalized.y > -.3f) continue;   // Unity: clockwise seen from the front, so Cross(b-a,c-a) is the front normal
                    int x = t[q + 1]; t[q + 1] = t[q + 2]; t[q + 2] = x; n++;
                    if (n <= 6) { var m = (a + b + c) / 3; sb.Append($" ({m.x:F1},{m.y:F2},{m.z:F1})"); }
                }
            if (n == 0) return 0;
            var copy = Object.Instantiate(mesh); copy.name = mesh.name + " face-up";
            for (int sm = 0; sm < subs.Count; sm++) copy.SetTriangles(subs[sm], sm);
            copy.RecalculateNormals(); p.f.sharedMesh = copy;
            Debug.Log($"[SurfaceCleanup] {p.r.name} [{p.m.name}]: {n} upside-down triangles turned face-up, at{sb}");
            return n;
        }

        static Vector2 Centroid(List<Vector2> p) { var c = Vector2.zero; foreach (var q in p) c += q; return c / p.Count; }
        static bool Inside(List<Vector2> poly, Vector2 pt)
        {
            bool c = false; for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (((poly[i].y > pt.y) != (poly[j].y > pt.y)) && (pt.x < (poly[j].x - poly[i].x) * (pt.y - poly[i].y) / (poly[j].y - poly[i].y + 1e-9f) + poly[i].x)) c = !c;
            return c;
        }
        /// Ear clipping of a simple polygon (indices into it, triangles).
        static List<int> EarClip(List<Vector2> poly)
        {
            int n = poly.Count; var idx = new List<int>(); for (int i = 0; i < n; i++) idx.Add(i);
            float area = 0; for (int i = 0; i < n; i++) { var a = poly[i]; var b = poly[(i + 1) % n]; area += a.x * b.y - b.x * a.y; }
            if (area < 0) idx.Reverse();
            var outT = new List<int>(); int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = poly[ia], b = poly[ib], c = poly[ic];
                    if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 0) continue;   // reflex
                    bool any = false;
                    foreach (int j in idx) { if (j == ia || j == ib || j == ic) continue; if (InTri(poly[j], a, b, c)) { any = true; break; } }
                    if (any) continue;
                    outT.Add(ia); outT.Add(ib); outT.Add(ic); idx.RemoveAt(i); cut = true; break;
                }
                if (!cut) return outT.Count > 0 ? outT : null;
            }
            if (idx.Count == 3) { outT.Add(idx[0]); outT.Add(idx[1]); outT.Add(idx[2]); }
            return outT;
        }
        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y), d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y), d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0; return !(neg && pos);
        }

        static int SmoothNormals(MeshFilter f)
        {
            var src = f.sharedMesh; var v = src.vertices; var t = src.triangles; if (v.Length == 0) return 0;
            var id = new int[v.Length]; var key = new Dictionary<Vector3Int, int>(); int count = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 200), Mathf.RoundToInt(v[i].y * 200), Mathf.RoundToInt(v[i].z * 200));
                if (!key.TryGetValue(k, out int w)) { w = count++; key.Add(k, w); }
                id[i] = w;
            }
            var acc = new Vector3[count];
            for (int q = 0; q < t.Length; q += 3)
            {
                var fn = Vector3.Cross(v[t[q + 1]] - v[t[q]], v[t[q + 2]] - v[t[q]]);   // area-weighted
                acc[id[t[q]]] += fn; acc[id[t[q + 1]]] += fn; acc[id[t[q + 2]]] += fn;
            }
            var n = new Vector3[v.Length]; var old = src.normals;
            for (int i = 0; i < v.Length; i++)
            {
                var s = acc[id[i]];
                if (s.sqrMagnitude < 1e-12f) { n[i] = old.Length == v.Length ? old[i] : Vector3.up; continue; }
                s.Normalize();
                if (old.Length == v.Length && Vector3.Dot(s, old[i]) < 0) s = -s;   // keep the authored facing
                n[i] = s;
            }
            var mesh = src.name.EndsWith(" smooth") ? src : Object.Instantiate(src);
            if (mesh != src) mesh.name = src.name + " smooth";
            mesh.normals = n; mesh.RecalculateTangents(); f.sharedMesh = mesh;
            return v.Length;
        }

        /// A boundary vertex whose two boundary neighbours span a gap (the middle of the chord between them lies off the
        /// green) is the inner corner of a notch: close it with the triangle (v, a, b). A few passes, chords up to 9 yd.
        static int FillNotches(Piece p, int passes = 4, System.Func<Vector3, bool> allow = null)
        {
            var mesh = Object.Instantiate(p.f.sharedMesh); mesh.name = p.f.sharedMesh.name + " filled";
            var tr = p.r.transform; int added = 0;
            var go = new GameObject("GREEN_NOTCH_PROBE"); go.layer = Layer; go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetPositionAndRotation(tr.position, tr.rotation); go.transform.localScale = tr.lossyScale;
            var mc = go.AddComponent<MeshCollider>();
            try
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    mc.sharedMesh = null; mc.sharedMesh = mesh; Physics.SyncTransforms();
                    var v = mesh.vertices; var tris = new List<int>(mesh.triangles);
                    var id = new int[v.Length]; var key = new Dictionary<Vector3Int, int>(); var rep = new List<int>();
                    for (int i = 0; i < v.Length; i++)
                    {
                        var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 200), Mathf.RoundToInt(v[i].y * 200), Mathf.RoundToInt(v[i].z * 200));
                        if (!key.TryGetValue(k, out int w)) { w = rep.Count; key.Add(k, w); rep.Add(i); }
                        id[i] = w;
                    }
                    var count = new Dictionary<long, int>(); var dir = new Dictionary<long, (int a, int b)>();
                    long E(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    for (int t = 0; t < tris.Count; t += 3)
                        for (int e = 0; e < 3; e++)
                        {
                            int a = id[tris[t + e]], b = id[tris[t + (e + 1) % 3]]; if (a == b) continue;
                            var k = E(a, b); count[k] = count.TryGetValue(k, out int n) ? n + 1 : 1; dir[k] = (a, b);
                        }
                    var into = new Dictionary<int, int>(); var outOf = new Dictionary<int, int>();
                    foreach (var kv in count) if (kv.Value == 1) { var (a, b) = dir[kv.Key]; into[b] = a; outOf[a] = b; }
                    var used = new HashSet<int>(); int before = added;
                    foreach (var kv in into)
                    {
                        int vtx = kv.Key, a = kv.Value; if (!outOf.TryGetValue(vtx, out int b) || a == b) continue;
                        if (used.Contains(vtx) || used.Contains(a) || used.Contains(b)) continue;
                        Vector3 pa = tr.TransformPoint(v[rep[a]]), pv = tr.TransformPoint(v[rep[vtx]]), pb = tr.TransformPoint(v[rep[b]]);
                        if (Vector3.Distance(pa, pb) > 9f || Vector3.Distance(pa, pb) < .05f) continue;
                        var mid = (pa + pb) * .5f;
                        if (mc.Raycast(new Ray(mid + Vector3.up * 2, Vector3.down), out _, 4)) continue;   // the chord is on the surface: a convex corner
                        if (allow != null && !allow((pa + pv + pb) / 3f)) continue;
                        // the new triangle carries edges v->a and b->v, the far side of the two boundary edges
                        tris.Add(rep[vtx]); tris.Add(rep[a]); tris.Add(rep[b]);
                        used.Add(vtx); used.Add(a); used.Add(b); added++;
                    }
                    if (added == before) break;
                    mesh.SetTriangles(tris, 0);
                }
            }
            finally { Object.DestroyImmediate(go); }
            if (added > 0) { mesh.RecalculateBounds(); p.f.sharedMesh = mesh; } else Object.DestroyImmediate(mesh);
            return added;
        }

        /// Boundary vertices (on the position-welded mesh) that stand above the average of their two boundary neighbours
        /// come down toward it, a few passes, at most 1.4 yd.
        static int SmoothEdge(MeshFilter f)
        {
            var mesh = f.sharedMesh; var v = mesh.vertices; var tris = mesh.triangles;
            var id = new int[v.Length]; var key = new Dictionary<Vector3Int, int>(); var reps = new List<int>();
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 200), Mathf.RoundToInt(v[i].y * 200), Mathf.RoundToInt(v[i].z * 200));
                if (!key.TryGetValue(k, out int w)) { w = reps.Count; key.Add(k, w); reps.Add(i); }
                id[i] = w;
            }
            var edges = new Dictionary<long, int>();
            long E(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = id[tris[t + e]], b = id[tris[t + (e + 1) % 3]]; if (a == b) continue;
                    var k = E(a, b); edges[k] = edges.TryGetValue(k, out int n) ? n + 1 : 1;
                }
            var nbr = new Dictionary<int, List<int>>();
            foreach (var kv in edges)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                if (!nbr.TryGetValue(a, out var la)) nbr[a] = la = new List<int>(); la.Add(b);
                if (!nbr.TryGetValue(b, out var lb)) nbr[b] = lb = new List<int>(); lb.Add(a);
            }
            if (nbr.Count == 0) return 0;
            var tr = f.transform; var y = new float[reps.Count]; var y0 = new float[reps.Count];
            for (int w = 0; w < reps.Count; w++) y[w] = y0[w] = tr.TransformPoint(v[reps[w]]).y;
            int lowered = 0;
            for (int pass = 0; pass < 5; pass++)
            {
                var next = (float[])y.Clone();
                foreach (var kv in nbr)
                {
                    if (kv.Value.Count != 2) continue;
                    float avg = (y[kv.Value[0]] + y[kv.Value[1]]) * .5f;
                    if (y[kv.Key] > avg + .05f) next[kv.Key] = Mathf.Max(y0[kv.Key] - 1.4f, Mathf.Lerp(y[kv.Key], avg, .7f));
                }
                y = next;
            }
            var copy = Object.Instantiate(mesh); copy.name = mesh.name + " edge"; var cv = copy.vertices;
            for (int i = 0; i < cv.Length; i++)
            {
                int w = id[i]; if (y[w] >= y0[w] - 1e-4f) continue;
                var p = tr.TransformPoint(cv[i]); p.y = y[w]; cv[i] = tr.InverseTransformPoint(p);
            }
            for (int w = 0; w < reps.Count; w++) if (y[w] < y0[w] - 1e-4f) lowered++;
            copy.vertices = cv; copy.RecalculateBounds(); f.sharedMesh = copy;
            return lowered;
        }
    }
}
