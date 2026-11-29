using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish 11-24: Magma Open's backdrop made real. The kit's stylised caldera volcano (MajesticHoleKit, spawned
    /// after the hole is built) is hidden and in its place stands a procedural stratovolcano: a concave cone eroded by
    /// gullies that branch downslope, a summit crater with a glowing floor, lava rivers that meander down the gullies with
    /// cooled black halos, and the rock photo graded into basalt, ash and oxidised scoria (RealVolcano.shader). From the
    /// crater rises a billowing ash column lit by the sun above and the lava below (VolcanoSmoke.shader), and a range of
    /// lesser volcanoes stands far behind in the haze. Visual only: nothing here has a collider.
    /// GOLF_MAGMA_BACKDROP=0 keeps the kit volcano.
    public sealed class MagmaBackdrop : MonoBehaviour
    {
        public Hole hole;
        float started; bool built;
        readonly List<Object> owned = new();

        public static void Attach(GameObject model, Hole hole)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_BACKDROP") == "0") return;
            var b = model.GetComponent<MagmaBackdrop>() ?? model.AddComponent<MagmaBackdrop>();
            b.hole = hole; b.started = Time.realtimeSinceStartup;
        }

        void Update()
        {
            if (built) return;
            var kits = new List<GameObject>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == "Majestic CalderaVolcano") kits.Add(t.gameObject);
            if (kits.Count == 0 && Time.realtimeSinceStartup - started < 8f) return;
            built = true;
            Vector3 tee = HoleView.ToWorld(hole.Tee), pin = HoleView.ToWorld(hole.Pin);
            if (kits.Count == 0) Debug.Log("[MagmaBackdrop] no kit volcano on this hole");
            foreach (var kit in kits) Replace(kit, tee, pin);
            // a course's own dressing cone (hole 10's DRESS_CONE, with flat smoke cards): same footprint, real volcano
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == "DRESS_CONE" && t.GetComponent<Renderer>()) Replace(t.gameObject, tee, pin, 1f, false);
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.name.StartsWith("DRESS_SMOKE")) r.enabled = false;
            var walls = new List<GameObject>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == "Majestic CalderaWall_A" || t.name == "Majestic CalderaWall_B") walls.Add(t.gameObject);
            if (walls.Count >= 8 && System.Environment.GetEnvironmentVariable("GOLF_MAGMA_RING") != "0")
            {
                CalderaRing(walls, tee);
                // magma2: the kit's lava cascades were flat ribbons hanging off the old kit walls, now in front of the new
                // cliffs, which have their own falls through notches in the rim
                if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_KIT_CASCADES") != "1")
                    foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.name == "RESORT_LAVA_CASCADES") { r.enabled = false; Debug.Log("[MagmaBackdrop] kit lava cascades hidden (the cliffs have their own falls)"); }
            }
            Eruptions();
            // perf: LavaWorld's crater land is one 124k-triangle ring, always drawn whole; cut into sectors the camera culls
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.enabled && r.name == "Crater wall")
                {
                    // its basalt was tinted blue-grey (low .095/.12/.16): from the course it read as a cold grey band
                    // between the lake and the caldera cliffs. Warm dark basalt, like the cliffs above it.
                    var cm = r.sharedMaterial;
                    if (cm && cm.HasProperty("_LowColor")) { cm.SetColor("_LowColor", new Color(.062f, .057f, .058f)); cm.SetColor("_HighColor", new Color(.19f, .175f, .17f)); }
                    SplitSectors(r, 16);
                }
            if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_LIFE") != "0") { KitRock(); Embers(tee, pin); Steam(tee, pin); ContactShadows(tee, pin); if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_RUBBLE") != "0") Rubble(tee, pin); }
            var rev = System.Environment.GetEnvironmentVariable("GOLF_REVIEW_STILLS");
            if (!string.IsNullOrEmpty(rev)) { var rs = gameObject.AddComponent<ReviewStills>(); rs.dir = rev; rs.tee = tee; rs.pin = pin; }
            var perf = System.Environment.GetEnvironmentVariable("GOLF_PERF_PROBE");
            if (!string.IsNullOrEmpty(perf)) { var pp = gameObject.AddComponent<MagmaPerfProbe>(); pp.path = perf; pp.owned = owned; }
        }

        void Replace(GameObject kit, Vector3 tee, Vector3 pin, float grow = 1.3f, bool range = true)
        {
            var bounds = new Bounds(); bool any = false;
            foreach (var r in kit.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("_LOD2") || r.name.Contains("Impostor")) continue;
                if (r is MeshRenderer && r.sharedMaterial && r.sharedMaterial.shader.name == "GolfArcade/MajesticFX") continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!any) return;
            foreach (var lg in kit.GetComponentsInChildren<LODGroup>(true)) lg.enabled = false;
            foreach (var r in kit.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            float R = Mathf.Max(bounds.size.x, bounds.size.z) * .5f * grow, Ht = bounds.size.y * (grow > 1 ? 1.08f : 1.1f);
            var toTee = tee - foot; toTee.y = 0; var face = toTee.normalized;
            Debug.Log($"[MagmaBackdrop] volcano at {foot} radius {R:F0} yd, height {Ht:F0} yd, {toTee.magnitude:F0} yd from the tee");
            var go = Cone("Real volcano", foot - Vector3.up * Ht * .12f, R * (grow > 1 ? 1.25f : 1f), Ht * 1.18f, face, 256, 120, 3, 1);   // perf: was 320 x 140 (90k tris)
            var crater = foot + Vector3.up * Ht * .985f;
            var plume = new GameObject("Volcano ash column").AddComponent<VolcanoPlume>();
            plume.transform.position = Vector3.zero;   // a root object: under the (scaled) course model the shader's object->world shrank it
            var drift = Vector3.Cross(Vector3.up, face); if (Vector3.Dot(drift, pin - foot) > 0) drift = -drift;
            plume.Init(crater, R * .09f, Ht * 1.5f, (drift * .8f - face * .3f).normalized, R);
            owned.Add(plume.gameObject);
            var dir = System.Environment.GetEnvironmentVariable("GOLF_BACKDROP_STILLS");
            if (!string.IsNullOrEmpty(dir)) { var st = gameObject.AddComponent<BackdropStills>(); st.dir = dir; st.tee = tee; st.target = foot + Vector3.up * Ht * .55f; st.R = R; st.H = Ht; }
            // the range: lesser volcanoes far behind, either side, lost in the haze
            if (!range) return;
            var side = Vector3.Cross(Vector3.up, face);
            var rng = new System.Random(hole.Number * 31);
            for (int k = 0; k < 4; k++)
            {
                float s = k % 2 == 0 ? 1 : -1, back = 1.5f + (float)rng.NextDouble() * 1.4f;
                var at = foot - face * R * back + side * s * R * (1.6f + k * .9f + (float)rng.NextDouble() * .6f);
                float sc = .45f + (float)rng.NextDouble() * .35f;
                Cone("Distant volcano " + k, at - Vector3.up * Ht * .2f, R * sc * 1.3f, Ht * sc * 1.15f, face, 112, 40, k == 1 ? 1 : 0, 0);   // perf: was 144 x 48
            }
        }

        /// Render-only: a big ring mesh becomes n angular sectors round its centre (same material and settings), so frustum
        /// culling drops the part behind and beside the camera. The original renderer is switched off, nothing else moves.
        void SplitSectors(MeshRenderer r, int n)
        {
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || mf.sharedMesh.subMeshCount != 1) return;
            var m = mf.sharedMesh; var v = m.vertices; var nrm = m.normals; var uv0 = m.uv; var cols = m.colors; var tan = m.tangents; var t = m.triangles;
            var tr = r.transform; var c = tr.InverseTransformPoint(r.bounds.center);
            var lists = new List<int>[n]; for (int k = 0; k < n; k++) lists[k] = new List<int>();
            for (int q = 0; q < t.Length; q += 3)
            {
                var mid = (v[t[q]] + v[t[q + 1]] + v[t[q + 2]]) / 3 - c;
                int k = Mathf.Clamp((int)((Mathf.Atan2(mid.z, mid.x) / (Mathf.PI * 2) + .5f) * n), 0, n - 1);
                lists[k].Add(t[q]); lists[k].Add(t[q + 1]); lists[k].Add(t[q + 2]);
            }
            var root = new GameObject(r.name + " sectors"); root.transform.SetParent(tr.parent, false); root.transform.localPosition = tr.localPosition; root.transform.localRotation = tr.localRotation; root.transform.localScale = tr.localScale; root.layer = r.gameObject.layer; owned.Add(root);
            for (int k = 0; k < n; k++)
            {
                if (lists[k].Count == 0) continue;
                var map = new Dictionary<int, int>(); var sv = new List<Vector3>(); var sn = new List<Vector3>(); var su = new List<Vector2>(); var sc = new List<Color>(); var st = new List<Vector4>(); var ix = new List<int>(lists[k].Count);
                foreach (int o in lists[k])
                {
                    if (!map.TryGetValue(o, out int ni)) { ni = sv.Count; map[o] = ni; sv.Add(v[o]); if (nrm.Length > 0) sn.Add(nrm[o]); if (uv0.Length > 0) su.Add(uv0[o]); if (cols.Length > 0) sc.Add(cols[o]); if (tan.Length > 0) st.Add(tan[o]); }
                    ix.Add(ni);
                }
                var sm = new Mesh { name = m.name + " " + k, indexFormat = sv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                sm.SetVertices(sv); if (sn.Count > 0) sm.SetNormals(sn); if (su.Count > 0) sm.SetUVs(0, su); if (sc.Count > 0) sm.SetColors(sc); if (st.Count > 0) sm.SetTangents(st);
                sm.SetTriangles(ix, 0); sm.RecalculateBounds(); owned.Add(sm);
                var go = new GameObject(r.name + " " + k); go.layer = r.gameObject.layer; go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = sm; var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = r.sharedMaterial; mr.shadowCastingMode = r.shadowCastingMode; mr.receiveShadows = r.receiveShadows;
            }
            r.enabled = false;
            Debug.Log($"[MagmaBackdrop] {r.name}: {t.Length / 3} triangles cut into {n} culled sectors");
        }

        // ------------------------------------------------------------------ the caldera cliffs
        public static Vector3 RingCentre; public static float RingRadius, RingLakeY, RingHeight; public static readonly List<float> FallAngles = new(); public static readonly List<Vector3> Fountains = new();

        /// The kit's 24 wall slabs round the lava lake become one continuous caldera wall, built the way real ones are: a
        /// stack of old lava flows (hard beds stand proud as ledges and overhangs, soft beds are recessed), columnar
        /// jointing in the hard beds, deep chutes with scree cones at their feet, a jagged rim with spires, and lava falls
        /// spilling through notches in the rim: braided streams, a white-hot lip, a splash pool, the rock round them lit by
        /// the lava, and steam rising off the pool (vertex colours as the volcano: R hot lava, G cooled, B scoria, A lava light).
        void CalderaRing(List<GameObject> walls, Vector3 tee)
        {
            Vector3 centre = Vector3.zero; float top = float.MinValue, bottom = float.MaxValue;
            var wbs = new List<Bounds>();
            foreach (var w in walls)
            {
                Bounds wb = default; bool first = true;
                foreach (var r in w.GetComponentsInChildren<Renderer>(true)) { if (!r.enabled) continue; if (first) { wb = r.bounds; first = false; } else wb.Encapsulate(r.bounds); top = Mathf.Max(top, r.bounds.max.y); bottom = Mathf.Min(bottom, r.bounds.min.y); }
                centre += first ? w.transform.position : wb.center; wbs.Add(wb);
            }
            centre /= walls.Count; centre.y = 0; float radius = 0;   // (the vertices add lakeY themselves)
            foreach (var b0 in wbs) { var cp = b0.ClosestPoint(new Vector3(centre.x, b0.center.y, centre.z)); var d = cp - centre; d.y = 0; radius += d.magnitude; }   // the walls' inner faces
            radius /= walls.Count;
            float lakeY = bottom, Hc = top - bottom;   // the wall pivots are not at their foot: measure the meshes
            foreach (var w in walls) { foreach (var lg in w.GetComponentsInChildren<LODGroup>(true)) lg.enabled = false; foreach (var r in w.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
            RingCentre = centre; RingRadius = radius; RingLakeY = lakeY; RingHeight = Hc; FallAngles.Clear();
            var toTee = tee - centre; toTee.y = 0; float teeA = Mathf.Atan2(toTee.z, toTee.x);
            const int seg = 760, rows = 92;
            var v = new Vector3[(seg + 1) * (rows + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length];
            var rng = new System.Random(91); float R01() => (float)rng.NextDouble(); float seed = R01() * 40;
            var falls = new List<(float a, float w)>();
            for (int k = 0; k < 10; k++)
            {
                float a = k / 10f * Mathf.PI * 2 + (R01() - .5f) * .3f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, teeA * Mathf.Rad2Deg)) < 40) continue;
                falls.Add((a, radius * (.0035f + R01() * .0035f))); FallAngles.Add(a);
            }
            // bed boundaries down the face (fractions of the face), the same all round but tilted and wavy
            float[] beds = { 0, .13f, .27f, .38f, .52f, .66f, .79f, .9f, 1 };
            for (int k = 0; k <= seg; k++)
            {
                float a = k / (float)seg * Mathf.PI * 2;
                float rim = Hc * (.60f + .24f * Around(a, .5f, 5, seed) + .12f * Around(a, 1.5f, 19, seed + 3) + .07f * Around(a, 2.5f, 61, seed + 7));
                float spire = Mathf.Pow(Mathf.Max(0, Around(a, 4.5f, 120, seed + 8) - .62f) / .38f, 2) * Hc * .22f;   // crags on the skyline
                rim += spire;
                float wobble = radius * (.03f * (Around(a, .2f, 4, seed + 11) - .5f) + .01f * (Around(a, .7f, 31, seed + 13) - .5f));
                float chute = Mathf.Max(Mathf.Pow(1 - Mathf.Abs(Around(a, .3f, 34, seed + 31) * 2 - 1), 6), .7f * Mathf.Pow(1 - Mathf.Abs(Around(a, .9f, 83, seed + 37) * 2 - 1), 8));   // deep gullies down the wall (two sets)
                float ledgeBreak = Smooth(.35f, .65f, Around(a, 2.2f, 47, seed + 43));   // the hard beds' ledges run out here and there
                float fallNear = 0, fallCore = 0;
                foreach (var f in falls) { float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, f.a * Mathf.Rad2Deg) * Mathf.Deg2Rad * radius; fallNear = Mathf.Max(fallNear, Mathf.Exp(-d * d / (f.w * f.w * 12))); fallCore = Mathf.Max(fallCore, Mathf.Exp(-d * d / (f.w * f.w * 2.5f))); }
                rim -= Hc * .12f * fallNear;                                                   // the notch the falls spill through
                float tilt = .05f * Mathf.Sin(a * 2 + seed) + .03f * (Around(a, 1.1f, 9, seed + 41) - .5f);
                for (int j = 0; j <= rows; j++)
                {
                    float u = j / (float)rows; float h, rr; float hardness = 0;
                    if (u < .12f) { float q = u / .12f; h = Mathf.Lerp(rim * .5f, rim, Smooth(0, 1, q)); rr = radius * Mathf.Lerp(1.24f, 1.06f, q); }
                    else if (u < .86f)
                    {
                        float q = (u - .12f) / .74f, qt = Mathf.Clamp01(q + tilt);
                        int b = 0; while (b < beds.Length - 2 && qt > beds[b + 1]) b++;
                        float inBed = (qt - beds[b]) / (beds[b + 1] - beds[b]);
                        bool hard = (b % 2 == 0) ^ (Around(a, b * 1.7f, 6, seed + 51) > .62f);
                        hardness = hard ? 1 : 0;
                        // height falls steadily, with a short ledge at the top of each hard bed
                        float drop = q - (hard ? .012f * Smooth(0, .15f, inBed) * (1 - Smooth(.15f, .3f, inBed)) : 0);
                        h = Mathf.Lerp(rim, -Hc * .02f, Mathf.Clamp01(drop));
                        float bedOff = hard ? radius * (.010f * (1 - Smooth(.85f, 1f, inBed)) - .004f * Smooth(.0f, .1f, inBed) + .004f) * Mathf.Lerp(.25f, 1, ledgeBreak) : -radius * .006f * Mathf.Sin(inBed * Mathf.PI);
                        float colJ = 1 - Mathf.Abs(Around(a, q * .6f + b, 520, seed + 17) * 2 - 1);
                        float colJ2 = 1 - Mathf.Abs(Around(a, q * 1.4f + b, 1300, seed + 19) * 2 - 1);
                        float columns = (Mathf.Pow(colJ, 5) * .7f + Mathf.Pow(colJ2, 6) * .3f) * Hc * (hard ? .05f : .015f);
                        rr = radius * (1.06f - .055f * q) + bedOff + columns + chute * Hc * .2f * Smooth(.05f, .6f, q) + fallCore * Hc * .08f;
                    }
                    else
                    {
                        float q = (u - .86f) / .14f;
                        // scree cones at the chutes' feet spill out over the foot, then the wall drops to the lake
                        float cone = chute * (1 - q) * Hc * .25f;
                        h = Mathf.Lerp(-Hc * .02f, -Hc * 2.4f, q) + cone * .5f;
                        rr = radius * (1.0f - .012f * q) - cone * .9f;
                    }
                    rr += wobble;
                    var col0 = new Color(0, 0, 0, 0);
                    col0.b = Mathf.Clamp01((Around(a, u * 3, 13, seed + 29) - .5f) * 1.2f) * .35f;
                    float below = u > .86f ? 1 - Mathf.Clamp01((u - .86f) / .02f) : 1;
                    foreach (var f in falls)
                    {
                        float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, f.a * Mathf.Rad2Deg) * Mathf.Deg2Rad * radius;
                        float face = Mathf.Clamp01((u - .09f) / .77f);                         // 0 at the lip .. 1 at the foot
                        float spread = f.w * Mathf.Lerp(.8f, 2.1f, face);
                        // braided: the sheet splits into streams that wander a little as they fall
                        float braid = .55f + .45f * Mathf.Sin(d / f.w * 4.2f + Mathf.Sin(face * 7 + f.a * 3) * 1.6f);
                        float sheet = Mathf.Exp(-d * d / (spread * spread));
                        float hot = sheet * Mathf.Lerp(1, braid, Smooth(.05f, .3f, face)) * Smooth(.0f, .06f, u - .06f) * below;
                        if (face < .08f) hot = Mathf.Max(hot, sheet);                          // the white-hot lip
                        if (u > .8f && u < .88f) hot = Mathf.Max(hot, Mathf.Exp(-d * d / (spread * spread * 7)) * .85f * below);   // the splash pool
                        col0.r = Mathf.Max(col0.r, hot);
                        col0.g = Mathf.Max(col0.g, Mathf.Exp(-d * d / (spread * spread * 4)) * .55f * below);
                        // lava light on the rock: a wide warm falloff, stronger low down by the pool
                        col0.a = Mathf.Max(col0.a, Mathf.Exp(-d * d / (spread * spread * 14)) * Mathf.Lerp(.12f, .42f, face) * below);
                    }
                    int ix = k * (rows + 1) + j;
                    v[ix] = centre + new Vector3(Mathf.Cos(a) * rr, lakeY + h, Mathf.Sin(a) * rr);
                    c[ix] = col0; uv[ix] = new Vector2(k / (float)seg, u);
                }
            }
            // baked occlusion (UV1.x): a vertex set back from its neighbourhood (a chute, a soft bed under a hard one, the
            // rock under an overhang) sees less sky; one standing proud (a ledge lip, a buttress) sees more
            var rad = new float[v.Length]; for (int i = 0; i < v.Length; i++) { var d = v[i] - centre; d.y = 0; rad[i] = d.magnitude; }
            var ao = new Vector2[v.Length];
            for (int k = 0; k <= seg; k++)
                for (int j = 0; j <= rows; j++)
                {
                    float sum = 0, wsum = 0;
                    for (int dk = -5; dk <= 5; dk++) for (int dj = -3; dj <= 3; dj++)
                        {
                            int kk = (k + dk + seg) % seg, jj = Mathf.Clamp(j + dj, 0, rows); float w0 = 1f / (1 + dk * dk * .15f + dj * dj * .5f);
                            sum += rad[kk * (rows + 1) + jj] * w0; wsum += w0;
                        }
                    int ix = k * (rows + 1) + j; float rec = (rad[ix] - sum / wsum) / (Hc * .02f);   // + = set back
                    // under an overhang: the rows just above stand further out (smaller radius)
                    float over = 0; for (int dj = 1; dj <= 3; dj++) { int jj = Mathf.Max(0, j - dj); over = Mathf.Max(over, (rad[ix] - rad[k % (seg + 1) * (rows + 1) + jj]) / (Hc * .015f)); }
                    float u0 = j / (float)rows; float foot = u0 > .86f ? Mathf.Clamp01((u0 - .86f) / .14f) * .25f : 0;   // the deep foot by the lake
                    ao[ix] = new Vector2(Mathf.Clamp(1 - .45f * Mathf.Clamp01(rec) + .18f * Mathf.Clamp01(-rec) - .35f * Mathf.Clamp01(over) - foot, .3f, 1.15f), 0);
                }
            var tri = new int[seg * rows * 6]; int t2 = 0;
            for (int k = 0; k < seg; k++)
                for (int j = 0; j < rows; j++)
                {
                    int a0 = k * (rows + 1) + j, a1 = a0 + 1, b0 = a0 + rows + 1, b1 = b0 + 1;
                    tri[t2++] = a0; tri[t2++] = b0; tri[t2++] = a1; tri[t2++] = a1; tri[t2++] = b0; tri[t2++] = b1;
                }
            var mesh = new Mesh { name = "Caldera cliffs", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.colors = c; mesh.uv = uv; mesh.triangles = tri; mesh.RecalculateNormals();
            var probe = mesh.normals[(seg / 2) * (rows + 1) + rows / 2]; var mid = v[(seg / 2) * (rows + 1) + rows / 2] - centre; mid.y = 0;
            bool flip = Vector3.Dot(probe, mid) > 0;
            if (flip) { for (int i = 0; i < tri.Length; i += 3) { int x = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = x; } mesh.triangles = tri; mesh.RecalculateNormals(); }
            var nn = mesh.normals; for (int j = 0; j <= rows; j++) { int a0 = j, a1 = seg * (rows + 1) + j; var m = (nn[a0] + nn[a1]).normalized; nn[a0] = nn[a1] = m; }
            Object.Destroy(mesh);
            // perf 11-24 (magma2): the ring is cut into sectors so the camera culls the ~2/3 of it behind and beside the view
            var root = new GameObject("Caldera cliffs"); root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); owned.Add(root);
            var cmat = CliffMaterial();
            // the lake level: the flat lava surfaces (not the falls/cascades), else the wall foot
            float lakeTop = float.MinValue;
            foreach (var r0 in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m0 = r0.sharedMaterial;
                if (r0.enabled && m0 && m0.shader && m0.shader.name == "GolfArcade/GolfLava" && m0.GetFloat("_Cascade") < .5f && r0.bounds.size.y < 3f && r0.bounds.size.x > 60f)
                    lakeTop = Mathf.Max(lakeTop, r0.bounds.max.y);
            }
            if (lakeTop == float.MinValue) lakeTop = lakeY;
            cmat.SetFloat("_LakeY", lakeTop); cmat.SetFloat("_LakeGlow", 1.1f); cmat.SetFloat("_LakeFall", Hc * .22f);
            LakeFloor(centre, radius, lakeTop);
            const int sector = 40;
            for (int k0 = 0; k0 < seg; k0 += sector)
            {
                int k1 = Mathf.Min(seg, k0 + sector), cols = k1 - k0, nv = (cols + 1) * (rows + 1);
                var sv = new Vector3[nv]; var sc = new Color[nv]; var su = new Vector2[nv]; var sn = new Vector3[nv]; var sa = new Vector2[nv];
                System.Array.Copy(v, k0 * (rows + 1), sv, 0, nv); System.Array.Copy(c, k0 * (rows + 1), sc, 0, nv); System.Array.Copy(ao, k0 * (rows + 1), sa, 0, nv);
                System.Array.Copy(uv, k0 * (rows + 1), su, 0, nv); System.Array.Copy(nn, k0 * (rows + 1), sn, 0, nv);
                var st = new int[cols * rows * 6]; int q = 0;
                for (int k = 0; k < cols; k++)
                    for (int j = 0; j < rows; j++)
                    {
                        int a0 = k * (rows + 1) + j, a1 = a0 + 1, b0 = a0 + rows + 1, b1 = b0 + 1;
                        if (!flip) { st[q++] = a0; st[q++] = b0; st[q++] = a1; st[q++] = a1; st[q++] = b0; st[q++] = b1; }
                        else { st[q++] = a0; st[q++] = a1; st[q++] = b0; st[q++] = a1; st[q++] = b1; st[q++] = b0; }
                    }
                var sm = new Mesh { name = "Caldera cliffs " + k0, indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                sm.vertices = sv; sm.colors = sc; sm.uv = su; sm.uv2 = sa; sm.normals = sn; sm.triangles = st; sm.RecalculateBounds(); owned.Add(sm);
                var go = new GameObject("Caldera cliffs " + k0); go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = sm;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = cmat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            }
            // steam boiling off each splash pool, lit from below by the lava
            foreach (var f in falls)
            {
                var dir = new Vector3(Mathf.Cos(f.a), 0, Mathf.Sin(f.a));
                var foot = centre + dir * radius * .99f; foot.y = lakeY - Hc * .02f;
                var steam = new GameObject("Lava fall steam").AddComponent<VolcanoPlume>(); steam.transform.position = Vector3.zero;
                steam.Init(foot, f.w * 3f, Hc * 1.1f, (-dir * .3f + Vector3.Cross(Vector3.up, dir) * .5f).normalized, f.w * 14, 11, 15f, new Color(.5f, .47f, .47f), .45f, .55f);   // perf: 22 puffs
                owned.Add(steam.gameObject);
            }
            Debug.Log($"[MagmaBackdrop] caldera wall: radius {radius:F0} yd, rim {Hc:F0} yd above the lake, {falls.Count} lava falls, {seg * rows * 2} triangles (kit walls hidden: {walls.Count})");
        }

        /// Inside the caldera, between the course and the walls, the ground was the endless grey ash plain (MajesticLavaGround,
        /// 13 yd down): a dull blue-grey floor. A caldera this active holds a lava lake: a disc of the course's own crusted
        /// lava (GolfLava _RealCrust) just under the lake level fills the ring; the course's lava meshes stay on top of it.
        void LakeFloor(Vector3 centre, float radius, float lakeTop)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_LAKE_FLOOR") == "0") return;
            Material src = null; float best = 0;
            foreach (var r0 in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m0 = r0.sharedMaterial; if (!r0.enabled || !m0 || !m0.shader || m0.shader.name != "GolfArcade/GolfLava" || m0.GetFloat("_Cascade") > .5f) continue;
                Debug.Log($"[MagmaBackdrop] lava surface {r0.name} [{m0.name}] bounds {r0.bounds.center} {r0.bounds.size} crust {m0.GetFloat("_RealCrust")}");
                float area = r0.bounds.size.x * r0.bounds.size.z; if (area > best) { best = area; src = m0; }
            }
            if (!src) return;
            var mat = new Material(src) { name = "Caldera lava lake" }; mat.SetFloat("_RealCrust", 1); mat.SetFloat("_Cascade", 0); owned.Add(mat);
            const int seg = 96, rings = 6; var vs = new List<Vector3>(); var ts = new List<int>(); var us = new List<Vector2>();
            float y = lakeTop - .5f, R = radius * 1.08f;
            vs.Add(new Vector3(centre.x, y, centre.z)); us.Add(Vector2.zero);
            for (int j = 1; j <= rings; j++) for (int k = 0; k < seg; k++) { float a = k / (float)seg * Mathf.PI * 2, rr = R * j / rings; vs.Add(new Vector3(centre.x + Mathf.Cos(a) * rr, y, centre.z + Mathf.Sin(a) * rr)); us.Add(Vector2.zero); }
            for (int k = 0; k < seg; k++) { ts.Add(0); ts.Add(1 + (k + 1) % seg); ts.Add(1 + k); }
            for (int j = 1; j < rings; j++) for (int k = 0; k < seg; k++)
                {
                    int a0 = 1 + (j - 1) * seg + k, a1 = 1 + (j - 1) * seg + (k + 1) % seg, b0 = a0 + seg, b1 = a1 + seg;
                    ts.Add(a0); ts.Add(a1); ts.Add(b0); ts.Add(a1); ts.Add(b1); ts.Add(b0);
                }
            var mesh = new Mesh { name = "Caldera lava lake" }; mesh.SetVertices(vs); mesh.SetUVs(0, us); mesh.SetTriangles(ts, 0); mesh.RecalculateNormals();
            var nn = mesh.normals; if (nn[1].y < 0) { for (int i = 0; i < ts.Count; i += 3) { int x = ts[i + 1]; ts[i + 1] = ts[i + 2]; ts[i + 2] = x; } mesh.SetTriangles(ts, 0); mesh.RecalculateNormals(); }
            mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Caldera lava lake"); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); owned.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            Debug.Log($"[MagmaBackdrop] caldera lava lake: radius {R:F0} yd at y {y:F1} ({src.name})");
        }

        static Material cliffMat;
        static Material CliffMaterial()
        {
            if (cliffMat) return cliffMat;
            cliffMat = new Material(VolcanoMaterial()) { name = "Caldera cliffs" };
            cliffMat.SetFloat("_Scale", .035f); cliffMat.SetFloat("_FlowSpeed", .09f);
            cliffMat.SetColor("_Ash", new Color(.21f, .195f, .19f)); cliffMat.SetColor("_Basalt", new Color(.12f, .112f, .112f));
            cliffMat.SetFloat("_Strata", 1); cliffMat.SetFloat("_StrataHeight", 8); cliffMat.SetFloat("_Glow", 3.6f);
            return cliffMat;
        }

        // ------------------------------------------------------------------ magma2: embers, steam, contact shadows
        float LavaLevel()
        {
            float y = float.MinValue;
            foreach (var r0 in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m0 = r0.sharedMaterial;
                if (r0.enabled && m0 && m0.shader && m0.shader.name == "GolfArcade/GolfLava" && m0.GetFloat("_Cascade") < .5f && r0.bounds.size.y < 3f && r0.bounds.size.x > 60f) y = Mathf.Max(y, r0.bounds.max.y);
            }
            return y == float.MinValue ? 0 : y;
        }

        /// The kit's basalt spire and obsidian arch (hole 22/23) were faceted low-poly shapes in the kit's flat dressing
        /// colours with glowing lines: they take the course's photo basalt (GolfRock, world-mapped from three sides).
        void KitRock()
        {
            Material src = null;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (r.enabled && m && m.shader && m.shader.name == "GolfArcade/GolfRock" && m.name.EndsWith("Basalt") && m.GetFloat("_EmissionEnabled") < .5f) { src = m; break; }
            }
            if (!src) return; Material rock = null; int n = 0;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Majestic BasaltSpire" && t.name != "Majestic ObsidianArch") continue;
                if (!rock) { rock = new Material(src) { name = "Kit spire basalt" }; rock.SetFloat("_HeightStrength", .6f); rock.SetFloat("_BumpScale", 1.5f); owned.Add(rock); }
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                {
                    var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = rock; r.sharedMaterials = ms; n++;
                }
            }
            if (n > 0) Debug.Log($"[MagmaBackdrop] {n} kit spire/arch renderers on photo basalt ({src.name})");
        }

        /// magma2b: where a fairway is cut through a lava field the turf does not end in a clean line: it meets a band of
        /// broken clinker (aa) and loose blocks, and boulders sit in their own scree. Angular low-poly stones (one merged
        /// mesh, the course's photo basalt) along every edge where the game's turf ground meets other ground, and round
        /// the feet of the big rocks. Visual only: no colliders. GOLF_MAGMA_RUBBLE=0 off.
        public static Vector3 RubbleSample, RubbleAway; public static bool RubbleSampleSet;
        void Rubble(Vector3 tee, Vector3 pin)
        {
            RubbleSampleSet = false;
            Material src = null;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (r.enabled && m && m.shader && m.shader.name == "GolfArcade/GolfRock" && m.name.EndsWith("Basalt") && m.GetFloat("_EmissionEnabled") < .5f) { src = m; break; }
            }
            if (!src) return;
            var rng = new System.Random(hole.Number * 7 + 3); float R() => (float)rng.NextDouble();
            bool Turf(string n) { n = n.ToLowerInvariant(); return !n.Contains("bunker") && (n.Contains("fairway") || n.Contains("green") || n.Contains("fringe") || n.Contains("collar") || n.Contains("firstcut") || n.Contains("tee")); }
            var stones = new List<(Vector3 at, float size)>();
            // 1. the edges: a grid over the hole; ground cells (not turf) beside turf cells at about the same height
            var box = new Bounds((tee + pin) * .5f, Vector3.zero); box.Encapsulate(tee); box.Encapsulate(pin); box.Expand(new Vector3(90, 0, 90));
            const float cs = 1.25f; int nx = Mathf.CeilToInt(box.size.x / cs), nz = Mathf.CeilToInt(box.size.z / cs);
            if (nx * nz > 400000) { nx = Mathf.Min(nx, 600); nz = Mathf.Min(nz, 600); }
            var kind = new sbyte[nx * nz]; var hy = new float[nx * nz];   // 0 none, 1 turf, 2 other ground
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    var p = new Vector3(box.min.x + i * cs, box.center.y + 150, box.min.z + j * cs);
                    if (Physics.Raycast(p, Vector3.down, out var h, 400, ~(1 << 31), QueryTriggerInteraction.Ignore) && !h.collider.isTrigger)
                    { kind[j * nx + i] = (sbyte)(Turf(h.collider.name) ? 1 : 2); hy[j * nx + i] = h.point.y; }
                }
            for (int j = 1; j < nz - 1 && stones.Count < 1700; j++)
                for (int i = 1; i < nx - 1 && stones.Count < 1700; i++)
                {
                    int ix = j * nx + i; if (kind[ix] != 2) continue;
                    int turfN = -1; foreach (int o in new[] { ix - 1, ix + 1, ix - nx, ix + nx }) if (kind[o] == 1 && Mathf.Abs(hy[o] - hy[ix]) < 1.5f) { turfN = o; break; }
                    if (turfN < 0) continue;
                    var c = new Vector3(box.min.x + i * cs, hy[ix], box.min.z + j * cs);
                    var tp = new Vector3(box.min.x + (turfN % nx) * cs, hy[turfN], box.min.z + (turfN / nx) * cs);
                    var away = c - tp; away.y = 0; away = away.normalized;
                    int k = 2 + (R() < .5f ? 1 : 0);
                    for (int q = 0; q < k; q++)
                    {
                        // clinker: fist- to boulder-size, densest right at the turf, thinning outward over ~3 yd
                        float w = R(); float size = R() < .14f ? .7f + R() * .7f : .18f + R() * .4f;
                        var at1 = c + away * (.1f + w * w * 3f) + new Vector3(R() - .5f, 0, R() - .5f) * cs;
                        stones.Add((at1, size * (1.1f - .5f * w)));
                        if (!RubbleSampleSet || (at1 - (tee + pin) * .5f).sqrMagnitude < (RubbleSample - (tee + pin) * .5f).sqrMagnitude) { RubbleSample = at1; RubbleAway = away; RubbleSampleSet = true; }
                    }
                }
            int edge = stones.Count;
            // 2. scree round the feet of the big rocks on the course
            var d = pin - tee; d.y = 0; float len = d.magnitude; var f = d.normalized;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (stones.Count > 1200) break;
                var m = r.sharedMaterial; if (!r.enabled || !(r is MeshRenderer) || !m || !m.shader || m.shader.name != "GolfArcade/GolfRock" || m.name.Contains("Leaves") || m.name.Contains("Wood")) continue;
                var b = r.bounds; float foot = Mathf.Max(b.extents.x, b.extents.z); if (foot < 1f || foot > 14 || b.size.y < 1f) continue;
                var c0 = b.center - tee; c0.y = 0; float t = Mathf.Clamp(Vector3.Dot(c0, f), -40, len + 40); if ((c0 - f * t).magnitude > 90) continue;
                int k = Mathf.Clamp(Mathf.RoundToInt(foot * 5), 6, 24);
                for (int q = 0; q < k; q++)
                {
                    float a = R() * Mathf.PI * 2, rr = foot * (.85f + R() * .6f);
                    stones.Add((new Vector3(b.center.x + Mathf.Cos(a) * rr, b.min.y, b.center.z + Mathf.Sin(a) * rr), R() < .25f ? .4f + R() * .5f : .12f + R() * .3f));
                }
            }
            if (stones.Count == 0) return;
            // the stones: angular (aa clinker is broken, not rounded): an icosahedron with its corners pushed about,
            // flat faces; the larger ones subdivided once
            var vb = new List<Vector3>(); var nb = new List<Vector3>(); var ib = new List<int>(); int placed = 0;
            var ico = Icosahedron(); var ico2 = Subdivide(ico);
            foreach (var (at0, size) in stones)
            {
                var at = at0;
                if (!Physics.Raycast(new Vector3(at.x, at.y + 6, at.z), Vector3.down, out var gh, 14, ~(1 << 31), QueryTriggerInteraction.Ignore)) continue;
                if (Turf(gh.collider.name)) continue;   // never on the turf itself
                var tris = size > .6f ? ico2 : ico;
                var rot = Quaternion.Euler((R() - .5f) * 30, R() * 360, (R() - .5f) * 30);
                var scale = new Vector3(size * (.8f + R() * .5f), size * (.45f + R() * .35f), size * (.8f + R() * .5f));
                var centre = gh.point + Vector3.up * scale.y * .45f;
                float seed = R() * 100;
                Vector3 V(Vector3 u) { float j = .75f + .5f * Mathf.PerlinNoise(u.x * 2.3f + seed, u.z * 2.3f + u.y * 1.7f); return centre + rot * Vector3.Scale(u * j, scale); }
                for (int q = 0; q < tris.Length; q += 3)
                {
                    Vector3 a = V(tris[q]), b = V(tris[q + 1]), c = V(tris[q + 2]); var n = Vector3.Cross(b - a, c - a).normalized;
                    if (Vector3.Dot(n, (a + b + c) / 3 - centre) < 0) { var x = b; b = c; c = x; n = -n; }   // outward, wound for Unity's front face
                    int bi = vb.Count; vb.Add(a); vb.Add(b); vb.Add(c); nb.Add(n); nb.Add(n); nb.Add(n); ib.Add(bi); ib.Add(bi + 1); ib.Add(bi + 2);
                }
                placed++;
            }
            var mesh = new Mesh { name = "Lava rubble", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(vb); mesh.SetNormals(nb); mesh.SetTriangles(ib, 0); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Lava rubble"); owned.Add(go); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(src) { name = "Lava rubble basalt" }; mat.SetFloat("_RockScale", .5f); mat.SetFloat("_HeightStrength", .3f); owned.Add(mat);
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            Debug.Log($"[MagmaBackdrop] rubble: {placed} stones ({edge} along the turf edges), {ib.Count / 3} triangles");
        }

        static Vector3[] Icosahedron()
        {
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var v = new[] { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
            int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            var o = new Vector3[f.Length]; for (int i = 0; i < f.Length; i++) o[i] = v[f[i]].normalized; return o;
        }
        static Vector3[] Subdivide(Vector3[] t)
        {
            var o = new List<Vector3>();
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = t[i], b = t[i + 1], c = t[i + 2], ab = ((a + b) * .5f).normalized, bc = ((b + c) * .5f).normalized, ca = ((c + a) * .5f).normalized;
                o.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
            }
            return o.ToArray();
        }

        /// Sparks and embers torn off the lava, rising on the heat past the player and drifting: one world-space
        /// system over the hole, born at the lava level, stretched along their motion, cooling yellow -> red -> out.
        void Embers(Vector3 tee, Vector3 pin)
        {
            float ly = LavaLevel(); var d = pin - tee; d.y = 0; float len = d.magnitude; var f = d.normalized;
            var root = new GameObject("Magma embers"); owned.Add(root);
            root.transform.SetPositionAndRotation(new Vector3((tee.x + pin.x) * .5f, ly + .5f, (tee.z + pin.z) * .5f), Quaternion.LookRotation(f));
            var ps = root.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.loop = true; m.duration = 5; m.startLifetime = new ParticleSystem.MinMaxCurve(8f, 12f); m.startSpeed = 0;
            m.startSize = new ParticleSystem.MinMaxCurve(.05f, .14f); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 700; m.startColor = Color.white; m.gravityModifier = 0;
            m.prewarm = true;
            var e = ps.emission; e.rateOverTime = 60;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(150, 1, len + 120);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-.6f, .9f); vel.y = new ParticleSystem.MinMaxCurve(2.6f, 4.8f); vel.z = new ParticleSystem.MinMaxCurve(-.6f, .6f);
            var nz = ps.noise; nz.enabled = true; nz.strength = .9f; nz.frequency = .25f; nz.scrollSpeed = .3f; nz.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
            gr.SetKeys(new[] { new GradientColorKey(new Color(1f, .75f, .35f), 0), new GradientColorKey(new Color(1f, .38f, .07f), .35f), new GradientColorKey(new Color(.6f, .08f, .01f), 1) },
                       new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .06f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0, 1) });
            col.color = gr;
            var r = root.GetComponent<ParticleSystemRenderer>(); var add = new Material(Shader.Find("GolfArcade/ParticleAdd")) { name = "Embers" }; add.SetTexture("_MainTex", Dot()); add.SetColor("_Color", new Color(2.6f, 1.5f, .9f, 1)); owned.Add(add);
            r.sharedMaterial = add; r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .12f; r.lengthScale = 1.4f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.maxParticleSize = .02f;   // never a big blob in front of the camera
            ps.Play();
            Debug.Log($"[MagmaBackdrop] embers over {len + 120:F0} x 150 yd from the lava at y {ly:F1}");
        }

        /// Steam where the lava meets rock: along the lake's shore under the islands (where the course's rock stands at
        /// the lava level) and at the feet of the lava cascades. Thin, pale, slow plumes.
        void Steam(Vector3 tee, Vector3 pin)
        {
            float ly = LavaLevel(); var spots = new List<Vector3>();
            var box = new Bounds((tee + pin) * .5f, Vector3.zero); box.Encapsulate(tee); box.Encapsulate(pin); box.Expand(new Vector3(140, 0, 140));
            var probes = new List<GameObject>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mf = r.GetComponent<MeshFilter>(); var m = r.sharedMaterial;
                if (!r.enabled || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || !m || !m.shader) continue;
                string sn = m.shader.name; if (sn != "GolfArcade/GolfRock" && sn != "GolfArcade/MajesticLavaGround" && sn != "GolfArcade/GolfGround") continue;
                var b = r.bounds; if (b.min.y > ly + 2 || b.max.y < ly - 1 || b.size.x > 1500 || !b.Intersects(new Bounds(box.center, new Vector3(box.size.x, 1000, box.size.z)))) continue;
                var g = new GameObject("STEAM_PROBE"); g.layer = 31; g.hideFlags = HideFlags.HideAndDontSave;
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                try { g.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; } catch { }
                probes.Add(g);
            }
            Physics.SyncTransforms();
            try
            {
                for (float x = box.min.x; x <= box.max.x; x += 4)
                    for (float z = box.min.z; z <= box.max.z; z += 4)
                    {
                        var p = new Vector3(x, ly + .8f, z);
                        if (Physics.CheckSphere(p, .4f, 1 << 31) || !Physics.CheckSphere(p, 2.2f, 1 << 31)) continue;   // over the lava, rock right beside
                        bool near = false; foreach (var q in spots) if ((q - p).sqrMagnitude < 22f * 22f) { near = true; break; }
                        if (!near) spots.Add(p);
                    }
            }
            finally { foreach (var g in probes) DestroyImmediate(g); Physics.SyncTransforms(); }
            // the cascades' feet
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name != "RESORT_LAVA_CASCADES") continue; var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) break;
                var vs = mf.sharedMesh.vertices; var tr = r.transform;
                for (int i = 0; i < vs.Length; i += 3)
                {
                    var w = tr.TransformPoint(vs[i]); if (w.y > ly + 2.5f) continue;
                    bool near = false; foreach (var q in spots) if ((q - w).sqrMagnitude < 30f * 30f) { near = true; break; }
                    if (!near) spots.Add(new Vector3(w.x, ly + .6f, w.z));
                }
                break;
            }
            // not where the camera dwells: a plume beside the tee or the green fills the view (hole 23: 9 screens of overdraw)
            float Flat(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
            spots.RemoveAll(q => Flat(q, tee) < 40 || Flat(q, pin) < 40);
            var mid = (tee + pin) * .5f; spots.Sort((a, b) => (a - mid).sqrMagnitude.CompareTo((b - mid).sqrMagnitude));
            int n = Mathf.Min(16, spots.Count);
            for (int i = 0; i < n; i++)
            {
                var st = new GameObject("Lava steam").AddComponent<VolcanoPlume>(); st.transform.position = Vector3.zero;
                float s0 = .8f + (i % 3) * .3f;
                st.Init(spots[i], 1.6f * s0, 16f * s0, new Vector3(.6f, 0, .35f).normalized, 7f * s0, 7, 9f + i % 4, new Color(.66f, .63f, .63f), .7f, .26f);
                owned.Add(st.gameObject);
            }
            Debug.Log($"[MagmaBackdrop] steam: {spots.Count} places where the lava meets rock, {n} plumes");
        }

        /// Contact shadows: rocks, spires and plants on the course sat on the ground with no darkening where they meet
        /// it. A soft dark disc under each (a multiply quad on the ground, sized by its footprint).
        void ContactShadows(Vector3 tee, Vector3 pin)
        {
            var sh = Shader.Find("GolfArcade/MagmaContactShadow") ?? Resources.Load<Shader>("Course/Shaders/MagmaContactShadow"); if (!sh) return;
            var mat = new Material(sh) { name = "Contact shadow" }; owned.Add(mat);
            var d = pin - tee; d.y = 0; float len = d.magnitude; var f = d.normalized;
            var vb = new List<Vector3>(); var ub = new List<Vector2>(); var cb = new List<Color>(); var ib = new List<int>(); int count = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue; var m = r.sharedMaterial; if (!m || !m.shader) continue;
                string sn = m.shader.name; bool rock = sn == "GolfArcade/GolfRock" && !m.name.Contains("Leaves") && !m.name.Contains("Wood"); bool plant = sn.Contains("Botanical") || sn.Contains("LeafCards") || sn.Contains("Plants") || r.name.Contains("PALM");
                if (!rock && !plant) continue;
                var b = r.bounds; float foot = Mathf.Max(b.extents.x, b.extents.z); if (foot < .5f || foot > 14 || b.size.y < .6f) continue;
                if (plant && r.name.StartsWith("RESORT_LEAF_CARDS")) continue;   // the whole-hole leaf card batches
                var c = b.center - tee; c.y = 0; float t = Mathf.Clamp(Vector3.Dot(c, f), -40, len + 40); if ((c - f * t).magnitude > 90) continue;
                // the ground under it: the highest hit below its middle that is not the object itself
                RaycastHit h = default; bool got = false;
                foreach (var hh in Physics.RaycastAll(new Vector3(b.center.x, b.max.y + 2, b.center.z), Vector3.down, b.size.y + 8, ~(1 << 31), QueryTriggerInteraction.Ignore))
                {
                    if (hh.collider.transform.IsChildOf(r.transform) || hh.point.y > b.min.y + b.size.y * .5f) continue;
                    if (!got || hh.point.y > h.point.y) { h = hh; got = true; }
                }
                if (!got) continue;
                float rad = foot * (plant ? .9f : 1.35f); var up = h.normal; var t1 = Vector3.Cross(up, Vector3.forward).normalized; var t2 = Vector3.Cross(t1, up);
                int bi = vb.Count; var at = h.point + up * .03f;
                vb.Add(at - t1 * rad - t2 * rad); vb.Add(at + t1 * rad - t2 * rad); vb.Add(at + t1 * rad + t2 * rad); vb.Add(at - t1 * rad + t2 * rad);
                ub.Add(new Vector2(-1, -1)); ub.Add(new Vector2(1, -1)); ub.Add(new Vector2(1, 1)); ub.Add(new Vector2(-1, 1));
                var a = new Color(1, 1, 1, plant ? .55f : .9f); for (int k = 0; k < 4; k++) cb.Add(a);
                ib.AddRange(new[] { bi, bi + 2, bi + 1, bi, bi + 3, bi + 2 }); count++;
            }
            if (count == 0) return;
            var mesh = new Mesh { name = "Contact shadows", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(vb); mesh.SetUVs(0, ub); mesh.SetColors(cb); mesh.SetTriangles(ib, 0); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Contact shadows"); owned.Add(go); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            Debug.Log($"[MagmaBackdrop] contact shadows under {count} rocks and plants");
        }

        // ------------------------------------------------------------------ lava fountains
        static Texture2D dot;
        static Texture2D Dot()
        {
            if (dot) return dot;
            dot = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "Lava spatter", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Exp(-r * r * 9), halo = Mathf.Exp(-r * r * 2.5f) * .35f;
                    float a = Mathf.Clamp01(core + halo) * (1 - Mathf.Clamp01((r - .9f) / .1f));
                    dot.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            dot.Apply(true); return dot;
        }

        /// The course's eruption (LavaWorld: "Lava fountain" x3, "Geyser" vents, the "Plume" behind the green) was soft orange
        /// puffs. A real lava fountain is incandescent spatter thrown up in arcs that cools from white-yellow to dark red as
        /// it falls, clots of lava, a glowing vent that lights the ground, and dark gas billowing above it.
        void Eruptions()
        {
            Fountains.Clear(); int fountains = 0, plumes = 0;
            foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                var pr = ps.GetComponent<ParticleSystemRenderer>(); if (!pr) continue;
                string n = ps.name;
                if (n == "Lava fountain" || n == "Geyser")
                {
                    var main0 = ps.main; float vmax = main0.startSpeed.constantMax, g = Mathf.Max(.2f, main0.gravityModifier.constant) * 9.81f;
                    float height = Mathf.Clamp(vmax * vmax / (2 * g), 4, 60);
                    pr.enabled = false;
                    Fountain(ps.transform.position, height, n == "Geyser" ? .6f : 1f); fountains++;
                }
                else if (n == "Geyser steam") pr.enabled = false;
                else if (n == "Plume")
                {
                    var main0 = ps.main; float h = main0.startSpeed.constantMax * main0.startLifetime.constantMax * .45f, size = main0.startSize.constantMax;
                    pr.enabled = false;
                    var pl = new GameObject("Eruption gas").AddComponent<VolcanoPlume>(); pl.transform.position = Vector3.zero;
                    pl.Init(ps.transform.position, size * .2f, Mathf.Clamp(h, 60, 300), new Vector3(.7f, 0, .3f).normalized, size * .8f, 26, 24f, new Color(.32f, .29f, .29f), 1.2f, .55f);   // perf: 46 puffs
                    owned.Add(pl.gameObject); plumes++;
                }
                else if (n == "Steam vent")
                {
                    // steam, not ash: pale, thin, lit warm from below
                    var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
                    gr.SetKeys(new[] { new GradientColorKey(new Color(1f, .7f, .5f), 0), new GradientColorKey(new Color(.78f, .74f, .74f), .3f), new GradientColorKey(new Color(.62f, .6f, .62f), 1) },
                               new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.35f, .2f), new GradientAlphaKey(0, 1) });
                    col.color = gr;
                }
            }
            // perf: at most 6 fountain lights (hole 23 had 11, up to 9 in view): keep the ones nearest the line of play
            var lights = new List<Light>(); foreach (var o in owned) if (o is GameObject g && g.name == "Real lava fountain" && g.GetComponent<Light>()) lights.Add(g.GetComponent<Light>());
            if (lights.Count > 6 && hole != null)
            {
                Vector3 a = HoleView.ToWorld(hole.Tee), b = HoleView.ToWorld(hole.Pin);
                float D(Light l) { var p = l.transform.position; var ab = b - a; ab.y = 0; var ap = p - a; ap.y = 0; float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1, ab.sqrMagnitude)); return (ap - ab * t).magnitude; }
                lights.Sort((x, y) => D(x).CompareTo(D(y)));
                for (int i = 6; i < lights.Count; i++) { lights[i].enabled = false; var fl = lights[i].GetComponent<Flicker>(); if (fl) fl.enabled = false; }
            }
            Debug.Log($"[MagmaBackdrop] {fountains} lava fountains rebuilt as incandescent spatter, {plumes} eruption plumes as lit gas, {Mathf.Min(6, lights.Count)} of {lights.Count} fountain lights kept");
        }

        void Fountain(Vector3 at, float height, float scale)
        {
            Fountains.Add(at);
            var root = new GameObject("Real lava fountain"); root.transform.position = at; owned.Add(root);
            float g = 9.81f, gm = 1f, v = Mathf.Sqrt(2 * g * gm * height), life = 2 * v / (g * gm);
            float s = Mathf.Clamp(height / 18f, .4f, 3f) * scale;
            var add = new Material(Shader.Find("GolfArcade/ParticleAdd")) { name = "Lava spatter" }; add.SetTexture("_MainTex", Dot()); add.SetColor("_Color", new Color(2.3f, 1.45f, 1.0f, 1)); owned.Add(add);
            Gradient Cooling(float hold)
            {
                var gr = new Gradient();
                gr.SetKeys(new[] { new GradientColorKey(new Color(1f, .78f, .42f), 0), new GradientColorKey(new Color(1f, .45f, .09f), .12f * hold), new GradientColorKey(new Color(.85f, .17f, .02f), .45f * hold), new GradientColorKey(new Color(.28f, .03f, .01f), 1) },
                           new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.9f, .55f), new GradientAlphaKey(.0f, 1) });
                return gr;
            }
            ParticleSystem Sys(string name, float rate, Vector2 size, Vector2 speed, float angle, Gradient colour, bool stretch, int max)
            {
                var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var m = ps.main; m.loop = true; m.duration = 1; m.startLifetime = new ParticleSystem.MinMaxCurve(life * .75f, life * 1.05f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y); m.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
                m.gravityModifier = gm; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = max; m.startColor = Color.white;
                var e = ps.emission; e.rateOverTime = rate;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = angle; sh.radius = .6f * s;
                var col = ps.colorOverLifetime; col.enabled = true; col.color = colour;
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, .55f)));
                var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = add; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                if (stretch) { r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .09f; r.lengthScale = 1.1f; }
                ps.Play(); return ps;
            }
            Sys("Spatter", 200 * scale, new Vector2(.36f, .9f) * s, new Vector2(v * .55f, v), 10, Cooling(1), true, 640);   // perf: was 480/s, up to 1600
            Sys("Clots", 20 * scale, new Vector2(1.0f, 2.2f) * s, new Vector2(v * .4f, v * .85f), 14, Cooling(1.4f), true, 120);
            // the vent: a ragged pulsing core of light
            var core = Sys("Vent glow", 16, new Vector2(3.5f, 6f) * s, new Vector2(0, .6f), 25, Cooling(.5f), false, 40);
            var cm = core.main; cm.startLifetime = new ParticleSystem.MinMaxCurve(.35f, .6f); cm.gravityModifier = 0;
            // the lava lights the ground and rock round it
            var light = root.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1f, .45f, .12f); light.range = Mathf.Min(height * 1.6f + 8, 34f); light.intensity = 3.5f;   // perf: was up to ~165 yd, lighting every turf batch light.shadows = LightShadows.None;
            root.AddComponent<Flicker>().light = light;
            // gas and ash above it
            var gas = new GameObject("Lava fountain gas").AddComponent<VolcanoPlume>(); gas.transform.position = Vector3.zero;
            gas.Init(at + Vector3.up * height * 1.15f, height * .15f, height * 2.8f, new Vector3(.6f, 0, .4f).normalized, height * .7f, 12, 12f, new Color(.40f, .37f, .36f), .8f, .26f);   // magma2: thinner and higher (dark blobs drifted over the fairway on 22)   // perf: 20 puffs
            owned.Add(gas.gameObject);
        }

        // ------------------------------------------------------------------ the cone
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        /// Perlin noise round the cone without a seam at a = 2 pi.
        static float Around(float a, float v, float freq, float seed)
        {
            float u = a / (Mathf.PI * 2);
            float n0 = Mathf.PerlinNoise(u * freq + seed, v), n1 = Mathf.PerlinNoise((u - 1) * freq + seed, v);
            return Mathf.Lerp(n0, n1, u);
        }

        GameObject Cone(string name, Vector3 foot, float R, float H, Vector3 face, int seg, int rings, int flows, int craterGlow)
        {
            float sc = .075f, depth = H * .085f;
            var v = new Vector3[(seg + 1) * (rings + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length]; var ao = new Vector2[v.Length];
            float faceA = Mathf.Atan2(face.z, face.x);
            var rng = new System.Random(name.GetHashCode());
            float R01() => (float)rng.NextDouble();
            var flowA = new float[flows]; var flowLen = new float[flows]; var flowPhase = new float[flows];
            for (int f = 0; f < flows; f++)
            {
                flowA[f] = faceA + (f - (flows - 1) * .5f) * .42f + (R01() - .5f) * .2f;   // the rivers face the course
                flowLen[f] = f == 0 ? .55f + R01() * .2f : .18f + R01() * .3f; flowPhase[f] = R01() * 10;   // one long active flow, the others short
            }
            float seed = R01() * 50;
            for (int j = 0; j <= rings; j++)
            {
                float s = Mathf.Pow(j / (float)rings, 1.25f);                     // 0 the crater centre .. 1 the foot; dense up top
                for (int k = 0; k <= seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2;
                    float h, r = s * R; float occl = 1;
                    // the crater rim is breached on one side (a notch the lava river leaves through) and stands higher opposite
                    float breach = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, faceA * Mathf.Rad2Deg + 18) / 28f, 2));
                    float rimTilt = H * .025f * (Mathf.Cos(a - faceA - Mathf.PI) * .5f + .5f) - H * .035f * breach;
                    if (s < sc) { float q = s / sc; h = H - depth * (1 - q * q) + rimTilt * q * q; }  // the crater bowl
                    else
                    {
                        float t = (s - sc) / (1 - sc);
                        h = H * (.55f * Mathf.Pow(1 - t, 3.2f) + .45f * Mathf.Pow(1 - t, 1.6f));   // the concave flank: steep summit cone, long flaring apron
                        h += H * .012f * Mathf.Exp(-Mathf.Pow((s - sc) / .012f, 2));   // the rim lip
                        h += rimTilt * (1 - Smooth(0, .35f, t));                     // the tilted, breached summit
                        // gullies: ridged noise round the cone, elongated downslope, more of them lower down
                        // (no finer than ~6 mesh columns a ridge: finer aliased into rows of pyramids round the foot)
                        float freq = Mathf.Lerp(24, Mathf.Min(56, seg / 6f), t);
                        float ridge = 1 - Mathf.Abs(Around(a, s * 3.2f, freq, seed) * 2 - 1);
                        float ridge2 = 1 - Mathf.Abs(Around(a, s * 6f + 3, Mathf.Min(freq * 2.1f, seg / 6f), seed + 9) * 2 - 1);
                        float gully = Mathf.Pow(ridge, 5) * .65f + Mathf.Pow(ridge2, 6) * .35f * (1 - Smooth(.45f, .8f, t));
                        float gDepth = H * .11f * Smooth(.0f, .2f, t) * (1 - Smooth(.7f, 1f, t)) * Mathf.Lerp(1.2f, .6f, t);
                        h -= gully * gDepth;
                        occl = 1 - .55f * Mathf.Pow(Mathf.Clamp01(gully * gDepth / (H * .06f)), .7f);   // the gully floors see less sky
                        // shoulders and lumps: old flank vents, lobes of old flows
                        h += H * .05f * (Around(a, s * 1.3f, 5, seed + 21) - .5f) * Smooth(.1f, .5f, t);
                        r *= 1 + .14f * (Around(a, .3f, 2.3f, seed + 61) - .5f) + .06f * (Around(a, s * 2f, 7, seed + 33) - .5f) + .025f * (Around(a, s * 7f, 23, seed + 41) - .5f);
                        h += H * .09f * Mathf.Exp(-Mathf.Pow((t - .38f) / .1f, 2)) * Mathf.Pow(Mathf.Max(0, Mathf.Cos(a - seed)), 3);   // a parasitic shoulder on one flank
                        if (t > .88f) h -= H * .04f * (t - .88f) / .12f;           // the apron dips under the ground
                    }
                    var col = new Color(0, 0, 0, 0);
                    if (s < sc) col.a = craterGlow * Mathf.Lerp(1, .2f, s / sc);
                    // oxidised scoria round the summit, patchy
                    col.b = Mathf.Clamp01((1 - Smooth(.1f, .3f, s)) * .7f + (Around(a, s * 4, 9, seed + 55) - .55f) * .5f) * (s > sc ? 1 : .4f) * (craterGlow > 0 ? 1 : .35f);
                    for (int f = 0; f < flows; f++)
                    {
                        if (s < sc) continue;
                        float t = (s - sc) / (1 - sc);
                        float fa = flowA[f] + .16f * Mathf.Sin(t * 9 + flowPhase[f]) + .08f * Mathf.Sin(t * 23 + flowPhase[f] * 2);
                        float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, fa * Mathf.Rad2Deg) * Mathf.Deg2Rad * Mathf.Max(r, 1);   // yards across
                        float w = R * (.0026f + .0075f * t);   // magma2: thinner (a real flow is tens of yards on a mountain this size)
                        float alive = 1 - Smooth(flowLen[f] - .12f, flowLen[f], t);
                        float hot = Mathf.Exp(-(d * d) / (w * w)) * alive * Mathf.Lerp(1, .55f, t) * (f == 0 ? 1 : 1 - Smooth(.15f, .45f, t));
                        float cool = Mathf.Exp(-(d * d) / (w * w * 7)) * (1 - Smooth(flowLen[f] + .05f, flowLen[f] + .25f, t));
                        col.r = Mathf.Max(col.r, hot); col.g = Mathf.Max(col.g, cool * .9f);
                        h += H * .004f * cool;                                    // the flow stands a little proud (levees)
                    }
                    if (s > sc)
                    {
                        // old, cooled flows: dark glassy tongues down several gullies
                        float old = Mathf.Pow(Mathf.Max(0, Around(a, s * 1.6f, 18, seed + 71) - .62f) / .38f, 1.5f) * Smooth(.1f, .3f, s) * (1 - Smooth(.7f, .95f, s));
                        col.g = Mathf.Max(col.g, old * .85f);
                    }
                    int ix = j * (seg + 1) + k;
                    v[ix] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r); c[ix] = col; uv[ix] = new Vector2(k / (float)seg, s); ao[ix] = new Vector2(Mathf.Max(.35f, occl), 0);
                }
            }
            var tri = new int[seg * rings * 6]; int q2 = 0;
            for (int j = 0; j < rings; j++)
                for (int k = 0; k < seg; k++)
                {
                    int a0 = j * (seg + 1) + k, a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                    tri[q2++] = a0; tri[q2++] = a1; tri[q2++] = b0; tri[q2++] = a1; tri[q2++] = b1; tri[q2++] = b0;
                }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.colors = c; mesh.uv = uv; mesh.uv2 = ao; mesh.triangles = tri;
            mesh.RecalculateNormals();
            // the seam column shares positions with column 0: average their normals so no line shows
            var nn = mesh.normals;
            for (int j = 0; j <= rings; j++) { int a0 = j * (seg + 1), a1 = a0 + seg; var m = (nn[a0] + nn[a1]).normalized; nn[a0] = nn[a1] = m; }
            mesh.normals = nn; mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(transform, true); go.transform.SetPositionAndRotation(foot, Quaternion.identity); go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = VolcanoMaterial(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            owned.Add(go);
            return go;
        }

        static Material volcanoMat;
        static Material VolcanoMaterial()
        {
            if (volcanoMat) return volcanoMat;
            volcanoMat = new Material(Resources.Load<Shader>("Course/Shaders/RealVolcano")) { name = "Real volcano" };
            volcanoMat.SetTexture("_RockMap", Resources.Load<Texture2D>("MapPolish/WildRock_C"));
            volcanoMat.SetTexture("_RockNormal", Resources.Load<Texture2D>("MapPolish/WildRock_N"));
            return volcanoMat;
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }

    /// The eruption column: puffs born at the vent, rising, swelling and drifting downwind over their life, re-born in
    /// turn (a staggered loop), drawn as one mesh of camera-facing quads sorted back to front every frame.
    public sealed class VolcanoPlume : MonoBehaviour
    {
        int Count = 72;
        float Life = 34f;
        Vector3 vent, drift; float baseSize, height, spread, opacity = .9f;
        float[] phase, seed, spin; Vector2[] jitter;
        Mesh mesh; Vector3[] pos; Vector2[] corner, sa; Color[] col; int[] tris; int[] order; float[] depth;
        Vector3[] centre; float[] size, glow, alpha; bool trisSet;
        Material mat;

        public void Init(Vector3 vent, float baseSize, float height, Vector3 drift, float spread, int count = 72, float life = 34f, Color? ash = null, float under = 2.2f, float opacity = .9f)
        {
            this.vent = vent; this.baseSize = baseSize; this.height = height; this.drift = drift; this.spread = spread; Count = count; Life = life; this.opacity = opacity;
            phase = new float[Count]; seed = new float[Count]; spin = new float[Count]; jitter = new Vector2[Count]; order = new int[Count]; depth = new float[Count];
            var rng = new System.Random(17);
            for (int i = 0; i < Count; i++)
            {
                phase[i] = i / (float)Count; seed[i] = (float)rng.NextDouble(); spin[i] = ((float)rng.NextDouble() - .5f) * .25f;
                jitter[i] = new Vector2((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f);
            }
            pos = new Vector3[Count * 4]; corner = new Vector2[Count * 4]; sa = new Vector2[Count * 4]; col = new Color[Count * 4]; tris = new int[Count * 6];
            mesh = new Mesh { name = "Volcano ash column" }; mesh.MarkDynamic();
            var mf = gameObject.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
            mat = new Material(Resources.Load<Shader>("Course/Shaders/VolcanoSmoke")) { name = "Volcano smoke" };
            if (ash.HasValue) mat.SetColor("_Ash", ash.Value); mat.SetFloat("_UnderStrength", under);
            mat.SetTexture("_Noise", NoiseTex()); mat.SetFloat("_HasNoise", 1);
            var mr = gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            Step(0); Debug.Log($"[MagmaBackdrop] ash column: {Count} puffs, {height:F0} yd tall");
        }

        public static double CpuMs; public static int Steps;
        static Texture2D noise;
        static Texture2D NoiseTex()
        {
            if (noise) return noise;
            noise = new Texture2D(64, 64, TextureFormat.R8, false, true) { name = "Smoke value noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var rng = new System.Random(23); var px = new byte[64 * 64]; for (int i = 0; i < px.Length; i++) px[i] = (byte)rng.Next(256);
            noise.SetPixelData(px, 0); noise.Apply(false, true); return noise;
        }
        void Update() { if (!mesh) return; var sw = System.Diagnostics.Stopwatch.StartNew(); Step(Time.deltaTime); Lightning(); CpuMs += sw.Elapsed.TotalMilliseconds; Steps++; }

        // volcanic lightning: charge built by colliding ash discharges inside the lower column
        LineRenderer bolt, branch; Material boltMat; float nextBolt = 4, boltStart = -10; readonly System.Random brng = new System.Random(5);
        void Lightning()
        {
            float now = Time.time;
            if (!bolt)
            {
                var sh = Shader.Find("GolfArcade/LightningBolt"); if (!sh) return;
                boltMat = new Material(sh) { name = "Volcanic lightning" }; boltMat.SetColor("_Glow", new Color(.6f, .55f, 1f));
                LineRenderer Make(string n) { var g = new GameObject(n); g.transform.SetParent(transform, false); var l = g.AddComponent<LineRenderer>(); l.sharedMaterial = boltMat; l.useWorldSpace = true; l.textureMode = LineTextureMode.Stretch; l.shadowCastingMode = ShadowCastingMode.Off; l.enabled = false; return l; }
                bolt = Make("Volcanic lightning"); branch = Make("Volcanic lightning branch");
                nextBolt = now + 3 + (float)brng.NextDouble() * 3;
            }
            if (now >= nextBolt)
            {
                boltStart = now; nextBolt = now + 5 + (float)brng.NextDouble() * 7;
                float R() => (float)brng.NextDouble();
                var a = vent + Vector3.up * height * (.12f + R() * .25f) + drift * height * .05f + new Vector3(R() - .5f, 0, R() - .5f) * spread * .3f;
                var b = a + new Vector3(R() - .5f, -.2f - R() * .5f, R() - .5f).normalized * spread * (.25f + R() * .25f);
                Path(bolt, a, b, 14, spread * .045f, spread * .012f);
                var mid = Vector3.Lerp(a, b, .3f + R() * .4f);
                Path(branch, mid, mid + new Vector3(R() - .5f, -R() * .6f, R() - .5f).normalized * spread * .15f, 8, spread * .03f, spread * .007f);
            }
            float t = now - boltStart;
            // three flickers over a third of a second
            float on = t < .07f ? 1 : t < .12f ? .15f : t < .19f ? .85f : t < .25f ? .1f : t < .34f ? .6f : 0;
            bolt.enabled = branch.enabled = on > 0;
            if (on > 0) { boltMat.SetFloat("_Intensity", on * 2.2f); }
            mat.SetFloat("_Flash", on * .9f);
        }

        void Path(LineRenderer l, Vector3 a, Vector3 b, int n, float jag, float width)
        {
            var pts = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float f = i / (float)n; var p = Vector3.Lerp(a, b, f);
                if (i > 0 && i < n) p += new Vector3((float)brng.NextDouble() - .5f, (float)brng.NextDouble() - .5f, (float)brng.NextDouble() - .5f) * jag * 2;
                pts[i] = p;
            }
            l.positionCount = pts.Length; l.SetPositions(pts); l.widthMultiplier = width;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.4f, 1) }); l.colorGradient = g;
        }

        void Step(float dt)
        {
            var cam = Camera.main; var camPos = cam ? cam.transform.position : vent - Vector3.forward * 1000;
            // perf 11-24 (magma2): no per-frame allocations; the index buffer never changes (vertex data is written in draw order)
            if (centre == null || centre.Length != Count) { centre = new Vector3[Count]; size = new float[Count]; glow = new float[Count]; alpha = new float[Count]; }
            for (int i = 0; i < Count; i++)
            {
                phase[i] = Mathf.Repeat(phase[i] + dt / Life, 1);
                float p = phase[i];
                // magma2: the column slows as it reaches the height where it is no lighter than the air, and spreads
                // sideways into a canopy (an umbrella cloud) instead of rising as a straight pipe
                float rise = (1 - Mathf.Pow(1 - p, 1.7f)) * height;
                var bend = drift * Mathf.Pow(p, 1.8f) * height * .9f;
                var wobble = new Vector3(jitter[i].x, 0, jitter[i].y) * Mathf.Lerp(baseSize * 1.2f, spread * .35f, p) * (1 + 1.6f * Mathf.Pow(p, 2.5f));
                centre[i] = vent + Vector3.up * rise + bend + wobble;
                size[i] = Mathf.Lerp(baseSize * 1.1f, spread * .42f, Mathf.Pow(p, .75f)) * (.8f + seed[i] * .45f);
                glow[i] = Mathf.Lerp(1, 0, Mathf.Clamp01(p * 3.2f));
                alpha[i] = Mathf.Clamp01(p / .05f) * (1 - Mathf.SmoothStep(0, 1, (p - .6f) / .4f)) * opacity;
                order[i] = i; depth[i] = -(centre[i] - camPos).sqrMagnitude;
            }
            System.Array.Sort(depth, order);   // far first
            for (int o = 0; o < Count; o++)
            {
                int i = order[o], b = o * 4;
                float ang = seed[i] * 6.28f + phase[i] * spin[i] * 40;
                for (int q = 0; q < 4; q++)
                {
                    pos[b + q] = centre[i];
                    corner[b + q] = new Vector2(q == 0 || q == 3 ? -1 : 1, q < 2 ? -1 : 1);
                    sa[b + q] = new Vector2(size[i], ang);
                    col[b + q] = new Color(glow[i], seed[i], 0, alpha[i]);
                }
                int t = o * 6; tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2; tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
            }
            mesh.vertices = pos; mesh.SetUVs(0, corner); mesh.SetUVs(1, sa); mesh.colors = col;
            if (!trisSet) { mesh.triangles = tris; trisSet = true; }
            // bounds big enough for the whole column (the quads are expanded in the shader)
            mesh.bounds = new Bounds(vent + Vector3.up * height * .5f + drift * height * .45f, new Vector3(spread * 2 + height, height * 1.6f, spread * 2 + height));
        }

        void OnDestroy() { if (mesh) Destroy(mesh); if (mat) Destroy(mat); if (boltMat) Destroy(boltMat); }
    }

    /// Review stills of the backdrop (GOLF_BACKDROP_STILLS=<dir>): a long lens from the tee, and closer obliques.
    public sealed class BackdropStills : MonoBehaviour
    {
        public string dir; public Vector3 tee, target; public float R, H; int wait = 90;
        void LateUpdate()
        {
            var main = Camera.main; if (!main || --wait != 0) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Backdrop still camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false; cam.farClipPlane = 20000;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                MagmaPerfProbe.Pick(cam, System.Environment.GetEnvironmentVariable("GOLF_PICK_STILLS"), " " + name);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
            }
            var eye = tee + Vector3.up * 3;
            var to = target - eye; to.y = 0; var f = to.normalized; var side = Vector3.Cross(Vector3.up, f);
            Shot("volcano_tele", eye, target + Vector3.up * H * .35f, 22);
            Shot("volcano_mid", target - f * R * 2.2f + side * R * .7f + Vector3.up * H * .2f, target + Vector3.up * H * .1f, 50);
            Shot("volcano_close", target - f * R * 1.15f + Vector3.up * H * .45f, target + Vector3.up * H * .35f, 55);
            if (MagmaBackdrop.RingRadius > 0 && MagmaBackdrop.FallAngles.Count > 0)
            {
                // a fall seen from across the lake, and the wall face close to
                float fa = MagmaBackdrop.FallAngles[MagmaBackdrop.FallAngles.Count / 2];
                var fd = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa)); var c0 = MagmaBackdrop.RingCentre; float rr = MagmaBackdrop.RingRadius, ly = MagmaBackdrop.RingLakeY, hc = MagmaBackdrop.RingHeight;
                var fallMid = c0 + fd * rr; fallMid.y = ly + hc * .4f;
                Shot("cliff_fall", c0 + fd * rr * .45f + Vector3.up * (ly + hc * .5f - c0.y), fallMid, 40);
                var sd = Vector3.Cross(Vector3.up, fd);
                Shot("cliff_face", fallMid - fd * rr * .18f + sd * rr * .12f + Vector3.up * hc * .1f, fallMid + sd * rr * .05f, 50);
            }
            if (MagmaBackdrop.Fountains.Count > 0)
            {
                var fp = MagmaBackdrop.Fountains[0];
                Shot("fountain", fp + new Vector3(30, 14, -30), fp + Vector3.up * 10, 50);
            }
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex); enabled = false;
            Debug.Log("[MagmaBackdrop] stills written to " + dir);
        }
    }

    /// GOLF_PERF_PROBE=<file>: what the frame draws from the gameplay camera, every 2 s for 20 s: visible triangles (course vs
    /// the Magma backdrop), point lights in view, live particles, the smoke's overdraw (screen area of its quads over the
    /// screen) and the CPU time the smoke/plume meshes take per frame. Editor numbers, for comparing before/after.
    public sealed class MagmaPerfProbe : MonoBehaviour
    {
        public string path; public List<Object> owned; float next = 3; int n, lastFrame; public static bool FadeNear = true;
        /// GOLF_PICK="u,v;u,v" (viewport 0..1, origin bottom-left): which renderer and material is under each point.
        public static void Pick(Camera cam, string spec, string tag = "")
        {
            if (string.IsNullOrEmpty(spec)) return;
            var probes = new List<(GameObject g, Renderer r)>();
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || r.GetComponent<VolcanoPlume>()) continue;
                var g = new GameObject("PICK"); g.layer = 31; g.hideFlags = HideFlags.HideAndDontSave; g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                try { g.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; } catch { }
                probes.Add((g, r));
            }
            Physics.SyncTransforms();
            foreach (var pt in spec.Split(';'))
            {
                var uv = pt.Split(','); var ray = cam.ViewportPointToRay(new Vector3(float.Parse(uv[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(uv[1], System.Globalization.CultureInfo.InvariantCulture), 0));
                RaycastHit h;
                if (Physics.Raycast(ray, out h, 20000, 1 << 31, QueryTriggerInteraction.Ignore))
                {
                    var hit = probes.Find(q => q.g == h.collider.gameObject); var r = hit.r; if (!r) { Debug.Log($"[MagmaPerf] pick{tag} {pt}: {h.collider.name} (not a renderer)"); continue; } var path0 = r.name; for (var t = r.transform.parent; t && path0.Length < 160; t = t.parent) path0 = t.name + "/" + path0;
                    var mats = new System.Text.StringBuilder(); foreach (var m in r.sharedMaterials) if (m) mats.Append($"[{m.name} / {m.shader.name}]");
                    Debug.Log($"[MagmaPerf] pick{tag} {pt}: {path0} {mats} at {h.point} ({h.distance:F0} yd) bounds {r.bounds.size}");
                }
                else Debug.Log($"[MagmaPerf] pick{tag} {pt}: nothing");
                // meshes that cannot be probed (not readable): the nearest whose bounds the ray enters first
                Renderer nb = null; float nd = h.collider ? h.distance : 20000;
                foreach (var r2 in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r2.enabled || r2 is ParticleSystemRenderer || r2.GetComponent<VolcanoPlume>()) continue; var mf2 = r2.GetComponent<MeshFilter>(); if (mf2 && mf2.sharedMesh && mf2.sharedMesh.isReadable) continue;
                    if (r2.bounds.IntersectRay(ray, out float bd) && bd < nd) { nd = bd; nb = r2; }
                }
                if (nb) { var mm = nb.sharedMaterial; Debug.Log($"[MagmaPerf] pick{tag} {pt} (unreadable, by bounds): {nb.name} [{(mm ? mm.name + " / " + mm.shader.name : "-")}] {nd:F0} yd bounds {nb.bounds.size}"); }
            }
            foreach (var q in probes) Object.DestroyImmediate(q.g);
        }
        void LateUpdate()
        {
            var cam = Camera.main; if (!cam || Time.timeSinceLevelLoad < next) return; next = Time.timeSinceLevelLoad + 2; if (++n > 10) { enabled = false; return; }
            if (n == 1) Pick(cam, System.Environment.GetEnvironmentVariable("GOLF_PICK"));
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var mine = new HashSet<Transform>(); foreach (var o in owned) if (o is GameObject g) foreach (var t in g.GetComponentsInChildren<Transform>(true)) mine.Add(t);
            long triAll = 0, triMine = 0; int rAll = 0, rMine = 0, parts = 0, lightsIn = 0, lightsAll = 0; double over = 0; var top = new Dictionary<string, long>();
            float pxPerRad = Screen.height / (2 * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad));
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                long tris = 0;
                if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) for (int s0 = 0; s0 < mf.sharedMesh.subMeshCount; s0++) tris += (long)mf.sharedMesh.GetIndexCount(s0) / 3; }
                else if (r is SkinnedMeshRenderer sk && sk.sharedMesh) tris = (long)sk.sharedMesh.triangles.Length / 3;
                else if (r is ParticleSystemRenderer) { var ps = r.GetComponent<ParticleSystem>(); if (ps) { parts += ps.particleCount; tris += ps.particleCount * 2; } }
                bool isMine = false; for (var t = r.transform; t; t = t.parent) if (mine.Contains(t)) { isMine = true; break; }
                rAll++; triAll += tris; if (isMine) { rMine++; triMine += tris; }
                string key = (isMine ? "* " : "") + r.name; top[key] = (top.TryGetValue(key, out long tv) ? tv : 0) + tris;
                if (r.GetComponent<VolcanoPlume>() is VolcanoPlume vp && r.GetComponent<MeshFilter>() is MeshFilter pmf && pmf.sharedMesh)
                {
                    // each puff a quad of side 2*size (UV1.x) at its centre: its screen area over the screen's
                    var vs = pmf.sharedMesh.vertices; var uv1 = new List<Vector2>(); pmf.sharedMesh.GetUVs(1, uv1);
                    for (int i = 0; i + 3 < vs.Length && i < uv1.Count; i += 4)
                    {
                        float d = Vector3.Dot(vs[i] - cam.transform.position, cam.transform.forward); if (d < cam.nearClipPlane) continue;
                        if (uv1[i].x / (Vector3.Distance(vs[i], cam.transform.position) * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad)) >= .45f && FadeNear) continue;   // collapsed by VolcanoSmoke
                        float side = 2 * uv1[i].x / d * pxPerRad; over += Mathf.Min(side * side, Screen.width * Screen.height * 4f) / ((double)Screen.width * Screen.height);
                    }
                }
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!l.enabled || l.type != LightType.Point) continue; lightsAll++;
                if (GeometryUtility.TestPlanesAABB(planes, new Bounds(l.transform.position, Vector3.one * l.range * 2))) lightsIn++;
            }
            var heavy = new List<KeyValuePair<string, long>>(top); heavy.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new System.Text.StringBuilder(); for (int i = 0; i < Mathf.Min(10, heavy.Count); i++) sb.Append($" {heavy[i].Key}={heavy[i].Value / 1000f:F1}k;");
            double cpu = VolcanoPlume.Steps > 0 ? VolcanoPlume.CpuMs : 0; int steps = VolcanoPlume.Steps; VolcanoPlume.CpuMs = 0; VolcanoPlume.Steps = 0;
            var line = $"t {Time.timeSinceLevelLoad:F0}s cam {cam.transform.position} | visible renderers {rAll} ({rMine} backdrop) | visible tris {triAll / 1000f:F0}k ({triMine / 1000f:F0}k backdrop) | particles {parts} | point lights {lightsIn} in view / {lightsAll} | smoke overdraw {over:F2} screens | plume CPU {cpu / Mathf.Max(1, Time.frameCount - lastFrame):F3} ms a frame ({steps} plume updates over {Time.frameCount - lastFrame} frames) | heaviest:{sb}";
            lastFrame = Time.frameCount; Debug.Log("[MagmaPerf] " + line); System.IO.File.AppendAllText(path, line + "\n");
        }
    }

    /// GOLF_REVIEW_STILLS=<dir>: what the player sees, at gameplay distance: the tee, the tee floor, a chase view, the
    /// approach, from the green, and close-ups of the nearest lava edge, a boulder, a palm, a fountain and a cascade.
    /// Each still's subject (the renderer at its centre) goes to the log.
    public sealed class ReviewStills : MonoBehaviour
    {
        public string dir; public Vector3 tee, pin; int wait = 150;
        void LateUpdate()
        {
            var main = Camera.main; if (!main || --wait != 0) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false; cam.farClipPlane = 20000;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
                MagmaPerfProbe.Pick(cam, "0.5,0.5;0.5,0.25;0.2,0.4;0.8,0.4", " " + name);
            }
            float G(Vector3 p) => Physics.Raycast(p + Vector3.up * 200, Vector3.down, out var h, 400, ~(1 << 31), QueryTriggerInteraction.Ignore) ? h.point.y : float.NaN;
            var d = pin - tee; d.y = 0; var f = d.normalized; var side = Vector3.Cross(Vector3.up, f); float len = d.magnitude;
            float ty = G(tee); if (float.IsNaN(ty)) ty = tee.y;
            Shot("01_tee", tee - f * 3 + Vector3.up * (ty - tee.y + 1.7f), pin + Vector3.up * 2, 55);
            Shot("02_tee_floor", tee + side * 1.2f + Vector3.up * (ty - tee.y + 1.6f), tee + f * 3.5f + Vector3.up * (ty - tee.y), 60);
            var mid = tee + f * len * .5f;
            Shot("03_chase", mid - f * 25 + Vector3.up * 14, pin, 55);
            var ap = pin - f * 45; float ay = G(ap); if (float.IsNaN(ay)) ay = pin.y;
            Shot("04_approach", new Vector3(ap.x, ay + 1.7f, ap.z), pin + Vector3.up, 50);
            float py = G(pin); if (float.IsNaN(py)) py = pin.y;
            Shot("05_from_green", pin - f * 5 + Vector3.up * (py - pin.y + 1.7f), pin + f * 60 + Vector3.up * 8, 60);
            // the lava edge: from the fairway's middle, sideways, the first point with no ground near the course level
            foreach (float sgn in new[] { 1f, -1f })
            {
                var at = mid; float my = G(mid); if (float.IsNaN(my)) continue; Vector3 edge = Vector3.zero; bool found = false;
                for (float k = 2; k < 90; k += .5f) { var q = mid + side * sgn * k; float y = G(q); if (float.IsNaN(y) || y < my - 6) { edge = q; edge.y = my; found = true; break; } }
                if (!found) continue;
                var back = edge - side * sgn * 6; float by = G(back); if (float.IsNaN(by)) by = my;
                Shot("06_lava_edge", new Vector3(back.x, by + 2.2f, back.z), edge + side * sgn * 5 - Vector3.up * 4, 60);
                break;
            }
            // a boulder or spire near the line of play
            Renderer best = null; float bestD = 60;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !(r is MeshRenderer)) continue; var b = r.bounds; if (b.size.magnitude > 30 || b.size.magnitude < 1.2f) continue;
                var m = r.sharedMaterial; if (!m || !m.shader || m.shader.name != "GolfArcade/GolfRock" || m.name.Contains("Leaves") || m.name.Contains("Wood") || m.name.Contains("Course")) continue;
                var c = b.center - tee; c.y = 0; float t = Mathf.Clamp(Vector3.Dot(c, f), 0, len); float dd = (c - f * t).magnitude;
                if (dd < bestD) { bestD = dd; best = r; }
            }
            if (best)
            {
                var c = best.bounds.center; var toward = (mid - c); toward.y = 0; toward = toward.sqrMagnitude > .01f ? toward.normalized : -f; float sz = best.bounds.extents.magnitude;
                Shot("07_boulder", c + toward * (sz * 1.6f + 3) + Vector3.up * 1.2f, c, 55);
            }
            Renderer palm = null; float palmD = 80;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !(r.name.Contains("PALM") || r.name.Contains("Palm") || r.name.Contains("SHRUB") || r.name.Contains("Shrub"))) continue;
                if (r.bounds.size.magnitude > 40) continue; float dd = Vector3.Distance(r.bounds.center, tee); if (dd < palmD) { palmD = dd; palm = r; }
            }
            if (palm) { var c = palm.bounds.center; var toward = tee - c; toward.y = 0; toward.Normalize(); Shot("08_plant", c + toward * (palm.bounds.extents.magnitude * 1.5f + 2) + Vector3.up * .5f, c, 55); }
            if (MagmaBackdrop.Fountains.Count > 0)
            {
                var fp = MagmaBackdrop.Fountains[0]; foreach (var q in MagmaBackdrop.Fountains) if (Vector3.Distance(q, mid) < Vector3.Distance(fp, mid)) fp = q;
                var toward = mid - fp; toward.y = 0; toward.Normalize(); Shot("09_fountain", fp + toward * 22 + Vector3.up * 6, fp + Vector3.up * 6, 55);
            }
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name != "RESORT_LAVA_CASCADES") continue; var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) break;
                var vs = mf.sharedMesh.vertices; var tr = r.transform; Vector3 bestV = Vector3.zero; float bd = float.MaxValue;
                for (int i = 0; i < vs.Length; i += 7) { var w = tr.TransformPoint(vs[i]); float dd = Vector3.Distance(w, pin); if (dd < bd) { bd = dd; bestV = w; } }
                var toward = pin - bestV; toward.y = 0; toward.Normalize();
                Shot("10_cascade", bestV + toward * 45 + Vector3.up * 10, bestV, 50);
                break;
            }
            if (MagmaBackdrop.RubbleSampleSet)
            {
                // the fairway's edge where it meets the lava field, from the turf at eye height
                var e = MagmaBackdrop.RubbleSample; var aw = MagmaBackdrop.RubbleAway;
                var from = e - aw * 5 + Vector3.up * 1.7f; var side2 = Vector3.Cross(Vector3.up, aw);
                Shot("11_turf_edge", from + side2 * 2, e + aw * 2 - side2 * 1.5f, 60);
            }
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex); enabled = false;
            Debug.Log("[MagmaBackdrop] review stills written to " + dir);
        }
    }

    /// A lava fountain's light: it gutters with the spatter.
    public sealed class Flicker : MonoBehaviour
    {
        public Light light; float baseI; float seed;
        void Start() { if (light) baseI = light.intensity; seed = Random.value * 100; }
        void Update() { if (!light) return; float t = Time.time * 7 + seed; light.intensity = baseI * (.75f + .25f * Mathf.PerlinNoise(t, seed) + .1f * Mathf.Sin(t * 3.1f)); }
    }
}
