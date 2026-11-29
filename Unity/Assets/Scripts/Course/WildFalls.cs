using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): the course's own waterfalls (18's cliff fall, 19's temple fall) were a flat
    /// glowing strip ("Course NN Fall"). Each now keeps its authored sheet (it hugs the rock) but is drawn as a real fall
    /// (RealFalls: white aerated streaks racing down, thinning to spray), with the rock around it dark and wet, a churned
    /// foam pool where it lands (WildFoam) and a mist plume boiling up off the pool (RealMist).
    /// GOLF_WILD_FALLS=0 off. Also hosts WildContact (below): contact shadows / ambient occlusion on the ground.
    public sealed class WildFalls : MonoBehaviour
    {
        public Hole hole; int wait; bool built;
        readonly List<Object> owned = new();

        public static void Attach(GameObject model, Hole hole)
        {
            if (!WildIslesRealism.Enabled || hole == null) return;
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_FALLS") != "0") { var f = model.GetComponent<WildFalls>() ?? model.AddComponent<WildFalls>(); f.hole = hole; }
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_CONTACT") != "0") { var c = model.GetComponent<WildContact>() ?? model.AddComponent<WildContact>(); c.hole = hole; }
        }

        void LateUpdate() { if (built || ++wait < 3) return; built = true; foreach (var r in GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("WATER_FALL") && r.enabled) Real(r); }

        void Real(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>(); var src = mf ? mf.sharedMesh : null;
            if (!src || !src.isReadable) { Debug.Log($"[WildFalls] {r.name}: mesh not readable, left as authored"); return; }
            var v = src.vertices; var M = r.localToWorldMatrix; var wv = new Vector3[v.Length];
            float top = float.MinValue, bot = float.MaxValue; Vector2 c = Vector2.zero;
            for (int i = 0; i < v.Length; i++) { wv[i] = M.MultiplyPoint3x4(v[i]); top = Mathf.Max(top, wv[i].y); bot = Mathf.Min(bot, wv[i].y); c += new Vector2(wv[i].x, wv[i].z); }
            c /= Mathf.Max(1, v.Length);
            // the sheet's width runs along the principal horizontal axis of its vertices
            float sxx = 0, sxz = 0, szz = 0;
            foreach (var p in wv) { float dx = p.x - c.x, dz = p.z - c.y; sxx += dx * dx; sxz += dx * dz; szz += dz * dz; }
            float ang = .5f * Mathf.Atan2(2 * sxz, sxx - szz); var a = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in wv) { float s = (p.x - c.x) * a.x + (p.z - c.y) * a.y; lo = Mathf.Min(lo, s); hi = Mathf.Max(hi, s); }
            float width = Mathf.Max(.5f, hi - lo), drop = Mathf.Max(1, top - bot);
            var uv = new Vector2[v.Length]; var uv2 = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) { float s = (wv[i].x - c.x) * a.x + (wv[i].z - c.y) * a.y; uv[i] = new Vector2((s - lo) / width, top - wv[i].y); uv2[i] = new Vector2(drop, 0); }
            var mesh = Object.Instantiate(src); mesh.name = src.name + " (real fall)"; mesh.uv = uv; mesh.uv2 = uv2; owned.Add(mesh);
            mf.sharedMesh = mesh;
            var mat = new Material(Resources.Load<Shader>("Course/Shaders/RealFalls")) { name = "Wild course fall" };
            mat.SetFloat("_Speed", Mathf.Clamp(drop * .55f, 5, 11)); mat.SetFloat("_Haze", 9000); mat.SetFloat("_HazeMax", .12f); owned.Add(mat);
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            // which way it faces: across the sheet, toward the pin
            var across = new Vector3(-a.y, 0, a.x); var pin = HoleView.ToWorld(hole.Pin); var mid = new Vector3(c.x, bot, c.y);
            if (Vector3.Dot(pin - mid, across) < 0) across = -across;
            var foot = mid + across * Mathf.Min(1.5f, width * .2f) + Vector3.up * .05f;
            // wet rock: a darker, wider halo behind the sheet, strongest low down where the spray soaks it
            var wet = new Mesh { name = "Wild fall wet rock" }; owned.Add(wet);
            var hv = new List<Vector3>(); var huv = new List<Vector2>(); var hc = new List<Color>(); var ht = new List<int>();
            int rows = 8, cols = 6; var aw = new Vector3(a.x, 0, a.y);
            for (int j = 0; j <= rows; j++)
                for (int k = 0; k <= cols; k++)
                {
                    float fy = j / (float)rows, fx = k / (float)cols;
                    float s = Mathf.Lerp(lo - width * .45f, hi + width * .45f, fx);
                    hv.Add(new Vector3(c.x, 0, c.y) + aw * s + Vector3.up * Mathf.Lerp(bot, top - drop * .04f, fy) - across * .25f);
                    huv.Add(new Vector2((fx - .5f) * 2, 0)); var col = new Color(.42f, .43f, .45f, Mathf.Lerp(.75f, .35f, fy)); hc.Add(col);
                }
            for (int j = 0; j < rows; j++) for (int k = 0; k < cols; k++) { int i0 = j * (cols + 1) + k, i1 = i0 + 1, i2 = i0 + cols + 1, i3 = i2 + 1; ht.Add(i0); ht.Add(i2); ht.Add(i1); ht.Add(i1); ht.Add(i2); ht.Add(i3); }
            wet.SetVertices(hv); wet.SetUVs(0, huv); wet.SetColors(hc); wet.SetTriangles(ht, 0); wet.RecalculateBounds();
            Add("Wild fall wet rock", wet, Shade());
            // the foam pool and the plume
            float pool = width * .9f + drop * .1f + 1.5f;
            Add("Wild fall foam", Disc(foot, pool, .95f), FoamMat());
            Add("Wild fall mist", MistMesh(foot + Vector3.up * .3f, Mathf.Max(1.6f, width * .55f), Mathf.Max(3, drop * .45f), 26, (int)(c.x * 7 + c.y * 13)), MistMat());
            Debug.Log($"[WildFalls] {r.name}: {drop:F1} yd drop, {width:F1} yd wide, pool {pool:F1} yd at {foot}");
        }

        void Add(string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, true); owned.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        Mesh Disc(Vector3 at, float radius, float strength)
        {
            int seg = 32; var vs = new List<Vector3> { at }; var uvs = new List<Vector2> { Vector2.zero }; var cs = new List<Color> { new(1, 1, 1, strength) }; var t = new List<int>();
            for (int i = 0; i <= seg; i++) { float an = i / (float)seg * Mathf.PI * 2; var d = new Vector2(Mathf.Cos(an), Mathf.Sin(an)); vs.Add(at + new Vector3(d.x, 0, d.y) * radius); uvs.Add(d); cs.Add(new Color(1, 1, 1, strength)); }
            for (int i = 1; i <= seg; i++) { t.Add(0); t.Add(i + 1); t.Add(i); }
            var m = new Mesh { name = "Wild fall foam" }; m.SetVertices(vs); m.SetUVs(0, uvs); var r2 = new List<Vector2>(); for (int i = 0; i < vs.Count; i++) r2.Add(new Vector2(radius, 0)); m.SetUVs(1, r2); m.SetColors(cs); m.SetTriangles(t, 0); m.RecalculateBounds(); owned.Add(m);
            return m;
        }

        internal static Mesh MistMesh(Vector3 at, float size, float rise, int n, int seed)
        {
            var rng = new System.Random(seed);
            var verts = new Vector3[n * 4]; var uv = new Vector2[n * 4]; var uv2 = new Vector2[n * 4]; var uv3 = new Vector2[n * 4]; var tri = new int[n * 6];
            Vector2[] corners = { new(-1, -1), new(1, -1), new(-1, 1), new(1, 1) };
            for (int i = 0; i < n; i++)
            {
                var p = at + new Vector3((float)rng.NextDouble() - .5f, 0, (float)rng.NextDouble() - .5f) * size;
                for (int k = 0; k < 4; k++)
                {
                    verts[i * 4 + k] = p; uv[i * 4 + k] = corners[k];
                    uv2[i * 4 + k] = new Vector2(i / (float)n, size * (.8f + (float)rng.NextDouble() * .6f));
                    uv3[i * 4 + k] = new Vector2(rise * (.6f + (float)rng.NextDouble() * .6f), size * 1.5f);
                }
                int b = i * 4; tri[i * 6] = b; tri[i * 6 + 1] = b + 2; tri[i * 6 + 2] = b + 1; tri[i * 6 + 3] = b + 1; tri[i * 6 + 4] = b + 2; tri[i * 6 + 5] = b + 3;
            }
            var mesh = new Mesh { name = "Wild fall mist" }; mesh.vertices = verts; mesh.uv = uv; mesh.uv2 = uv2; mesh.SetUVs(2, uv3); mesh.triangles = tri;
            mesh.bounds = new Bounds(at + Vector3.up * rise * .5f, new Vector3(size * 6, rise * 2 + size * 4, size * 6));
            return mesh;
        }

        static Material shade, foam, mist;
        internal static Material Shade() => shade ? shade : shade = new Material(Resources.Load<Shader>("Course/Shaders/WildShade")) { name = "Wild shade" };
        static Material FoamMat() => foam ? foam : foam = new Material(Resources.Load<Shader>("Course/Shaders/WildFoam")) { name = "Wild fall foam" };
        static Material MistMat()
        {
            if (mist) return mist;
            mist = new Material(Resources.Load<Shader>("Course/Shaders/RealMist")) { name = "Wild fall mist" };
            mist.SetFloat("_Life", 6); mist.SetFloat("_Opacity", .5f); mist.SetFloat("_Haze", 9000); mist.SetFloat("_HazeMax", .1f);
            return mist;
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }

    /// map-polish wildisles2 pass 2 (11-24): contact shadows and ambient occlusion. Nothing on the Wild Isles touched the
    /// ground: a tree, a rock or a hut stood on bright lit turf with only the sun's cast shadow (and none at all on the
    /// shaded side). Each tree gets a tight dark ring at its trunk and a broad soft pool of occlusion under its crown;
    /// rocks, bushes and walls a darkening where they meet the ground. Soft multiplied splats draped on the ground,
    /// merged into 60 yd cells (WildShade).
    public sealed class WildContact : MonoBehaviour
    {
        public Hole hole; int wait; bool built; readonly List<Object> owned = new();
        sealed class Cell { public readonly List<Vector3> v = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<int> i = new(); }

        void LateUpdate() { if (built || ++wait < 5) return; built = true; Build(); }

        void Build()
        {
            var cells = new Dictionary<Vector2Int, Cell>(); int splats = 0;
            float Ground(float x, float z, float near)
            {
                // the lowest surface under the point (the ground, not the rock or crown standing on it), near the foot's height
                var hits = Physics.RaycastAll(new Vector3(x, near + 30, z), Vector3.down, 80, ~0, QueryTriggerInteraction.Ignore);
                float best = float.NaN;
                foreach (var h in hits) { if (h.normal.y < .35f) continue; if (float.IsNaN(best) || h.point.y < best) best = h.point.y; }
                return best;
            }
            void Splat(float x, float z, float baseY, float R, Color col)
            {
                if (hole.LieAt(new CoursePoint(x, z)) == CourseLie.Water) return;
                var key = new Vector2Int(Mathf.FloorToInt(x / 60f), Mathf.FloorToInt(z / 60f));
                if (!cells.TryGetValue(key, out var cell)) cells.Add(key, cell = new Cell());
                int g = R > 3 ? 5 : 3, b = cell.v.Count;   // pass 3: a 3x3 drape is enough for a small splat
                for (int j = 0; j <= g; j++)
                    for (int k = 0; k <= g; k++)
                    {
                        float u = k / (float)g * 2 - 1, w = j / (float)g * 2 - 1;
                        float px = x + u * R, pz = z + w * R; float y = Ground(px, pz, baseY);
                        if (float.IsNaN(y)) y = baseY;
                        cell.v.Add(new Vector3(px, y + .03f, pz)); cell.uv.Add(new Vector2(u, w)); cell.c.Add(col);
                    }
                for (int j = 0; j < g; j++) for (int k = 0; k < g; k++) { int i0 = b + j * (g + 1) + k, i1 = i0 + 1, i2 = i0 + g + 1, i3 = i2 + 1; cell.i.Add(i0); cell.i.Add(i2); cell.i.Add(i1); cell.i.Add(i1); cell.i.Add(i2); cell.i.Add(i3); }
                splats++;
            }
            foreach (var o in hole.Obstacles)
            {
                float x = (float)o.X, z = (float)o.D, y0 = (float)o.Base, R = (float)o.Radius;
                switch (o.Kind)
                {
                    case ObstacleKind.Tree:
                        Splat(x, z, y0, Mathf.Clamp(R * .95f, 1.5f, 6f), new Color(.62f, .66f, .58f, .55f));             // the crown's occlusion
                        Splat(x, z, y0, Mathf.Clamp((float)o.TrunkRadius * 6f, .7f, 1.6f), new Color(.36f, .38f, .33f, .7f));   // the trunk's foot
                        break;
                    case ObstacleKind.Bush: Splat(x, z, y0, Mathf.Clamp(R * 1.25f, .6f, 4f), new Color(.45f, .48f, .42f, .7f)); break;
                    case ObstacleKind.Rock: Splat(x, z, y0, Mathf.Clamp(R * 1.3f, .5f, 9f), new Color(.40f, .42f, .40f, .7f)); break;
                    case ObstacleKind.Wall: Splat(x, z, y0, Mathf.Clamp(R * 1.18f, .8f, 12f), new Color(.48f, .50f, .48f, .6f)); break;
                }
            }
            int tris = 0;
            foreach (var kv in cells)
            {
                var cell = kv.Value; if (cell.v.Count == 0) continue;
                var mesh = new Mesh { name = "Wild contact shade", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(cell.v); mesh.SetUVs(0, cell.uv); mesh.SetColors(cell.c); mesh.SetTriangles(cell.i, 0); mesh.RecalculateBounds(); owned.Add(mesh); tris += cell.i.Count / 3;
                var go = new GameObject("Wild contact shade"); go.transform.SetParent(transform, true); owned.Add(go);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = WildFalls.Shade(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            }
            Debug.Log($"[WildContact] hole {hole.Number}: {splats} contact splats, {tris} triangles");
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
