using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GolfArcade.Majestic;

namespace GolfArcade.Course
{
    /// map-polish 11-24: real foliage on the resort trees. The kit's crowns are faceted low-poly blobs; this wraps each
    /// broadleaf crown (and shrub) in alpha-tested cards cut from photographed leaves (ambientCG LeafSet024 + LeafSet005,
    /// CC0, composed into Resources/MapPolish/LeafCards_C: four leaf-cluster twigs). The blob stays inside as the dark,
    /// shaded core; the cards break the silhouette into leaves. Cards are built per tree in the dress's space (so a tall,
    /// narrow crown does not stretch its leaves), grouped in 120 yd cells so the frustum still culls them.
    /// On for Wild Isles while GOLF_REALISM is on; GOLF_LEAF_CARDS=0 turns it off.
    public sealed class GolfLeafCards
    {
        sealed class Leafy { public Vector3[] v; public int[] tri; public float[] cum; public Color[] col; public float area; public Vector3 centre; }
        sealed class Cell { public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<int> i = new(); }
        readonly Dictionary<Mesh, Leafy> leafy = new();
        readonly Dictionary<Vector2Int, Cell> cells = new();
        readonly System.Random rng;
        int cards, trees;

        public static GolfLeafCards For(Hole hole)
        {
            if (hole == null || System.Environment.GetEnvironmentVariable("GOLF_REALISM") == "0" || System.Environment.GetEnvironmentVariable("GOLF_LEAF_CARDS") == "0") return null;
            var kind = MajesticCourses.CourseOf(hole.Number);
            if (kind == MajesticCourses.Kind.None && hole.Number is not (>= 1 and <= 3)) return null;   // merged 11-24: Cliffside, Wild Isles, Magma + Meadow / lesson
            FernsToo = kind == MajesticCourses.Kind.Cliffside;   // 11-24 pass 2: Cliffside's low-poly fern cones get cards too
            return Resources.Load<Texture2D>("MapPolish/LeafCards_C") ? new GolfLeafCards(hole.Number) : null;
        }
        GolfLeafCards(int hole) { rng = new System.Random(4400 + hole); }

        public static bool FernsToo;
        public static bool Wants(string kind) =>
            kind == "CANOPY" || kind == "PINE" || kind == "OAK" || kind.StartsWith("SHRUB") || kind == "BUSH_BROAD" || (FernsToo && kind == "FERN");

        static bool Green(Color c) => c.g > c.r * 1.08f && c.g > c.b * 1.08f;

        Leafy Scan(Mesh m)
        {
            if (leafy.TryGetValue(m, out var l)) return l;
            l = new Leafy { v = m.vertices, col = m.colors };
            var tris = m.triangles; var keep = new List<int>(); var cum = new List<float>(); float sum = 0; Vector3 c = Vector3.zero; int cn = 0;
            if (l.col != null && l.col.Length == l.v.Length)
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], d = tris[t + 2];
                    if (!Green(l.col[a]) || !Green(l.col[b]) || !Green(l.col[d])) continue;
                    float ar = Vector3.Cross(l.v[b] - l.v[a], l.v[d] - l.v[a]).magnitude * .5f; if (ar <= 1e-8f) continue;
                    keep.Add(a); keep.Add(b); keep.Add(d); sum += ar; cum.Add(sum); c += l.v[a] + l.v[b] + l.v[d]; cn += 3;
                }
            l.tri = keep.ToArray(); l.cum = cum.ToArray(); l.area = sum; l.centre = cn > 0 ? c / cn : Vector3.zero;
            leafy.Add(m, l); return l;
        }

        float R() => (float)rng.NextDouble();
        Vector3 RU() { var p = new Vector3(R() * 2 - 1, R() * 2 - 1, R() * 2 - 1); return p.sqrMagnitude > 1e-4f ? p.normalized : Vector3.up; }

        /// One tree: `matrix` takes the painted asset into the dress's space; `scale` is (crown radius, height, radius) in yards.
        public void Add(string kind, Mesh asset, Matrix4x4 matrix, Vector3 scale)
        {
            var l = Scan(asset); if (l.tri.Length == 0) return;
            bool shrub = !(kind == "CANOPY" || kind == "PINE" || kind == "OAK");
            float radius = Mathf.Max(.3f, scale.x);
            float w = shrub ? Mathf.Clamp(radius * 1.0f, .5f, 1.8f) : Mathf.Clamp(radius * .85f, 1.2f, 4.2f);
            // world leaf area from the local area and the matrix's axis lengths
            float ax = matrix.GetColumn(0).magnitude, ay = matrix.GetColumn(1).magnitude, az = matrix.GetColumn(2).magnitude;
            float area = l.area * (ax * ay + ay * az + ax * az) / 3f;
            int count = Mathf.Clamp(Mathf.RoundToInt(area / (w * w) * 5.5f), shrub ? 8 : 40, shrub ? 60 : 320);
            var centre = matrix.MultiplyPoint3x4(l.centre);
            var cellKey = new Vector2Int(Mathf.FloorToInt(centre.x / 120f), Mathf.FloorToInt(centre.z / 120f));
            if (!cells.TryGetValue(cellKey, out var cell)) cells.Add(cellKey, cell = new Cell());
            // per tree: sun-yellowed to cool blue-green, and lighter/darker
            float hue = R(), val = .86f + R() * .22f;
            var treeTint = Color.Lerp(new Color(.98f, .97f, .76f), new Color(.80f, .92f, .96f), hue) * val;
            float crownH = Mathf.Max(.5f, scale.y * .5f);
            for (int k = 0; k < count; k++)
            {
                // a point on the crown surface, chosen by area
                float pick = R() * l.area; int lo = 0, hi = l.cum.Length - 1;
                while (lo < hi) { int mid = (lo + hi) >> 1; if (l.cum[mid] < pick) lo = mid + 1; else hi = mid; }
                int t = lo * 3; float u = R(), v = R(); if (u + v > 1) { u = 1 - u; v = 1 - v; }
                Vector3 a = matrix.MultiplyPoint3x4(l.v[l.tri[t]]), b = matrix.MultiplyPoint3x4(l.v[l.tri[t + 1]]), c = matrix.MultiplyPoint3x4(l.v[l.tri[t + 2]]);
                var p = a + (b - a) * u + (c - a) * v;
                var n = Vector3.Cross(b - a, c - a).normalized;
                var outward = p - centre; outward.y *= .6f; outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
                if (Vector3.Dot(n, outward) < 0) n = -n;
                float wind = l.col[l.tri[t]].a * (1 - u - v) + l.col[l.tri[t + 1]].a * u + l.col[l.tri[t + 2]].a * v;
                // card: mostly facing out of the crown, tilted at random, pushed a little out (some sit inside)
                var facing = (n * .7f + RU() * .55f).normalized;
                var side = Vector3.Cross(facing, Mathf.Abs(facing.y) > .9f ? Vector3.right : Vector3.up).normalized;
                var up = Vector3.Cross(side, facing);
                float roll = R() * Mathf.PI * 2, s = w * (.75f + R() * .45f) * .5f;
                var e1 = (side * Mathf.Cos(roll) + up * Mathf.Sin(roll)) * s; var e2 = (-side * Mathf.Sin(roll) + up * Mathf.Cos(roll)) * s;
                var at = p + n * (w * (R() * .42f - .05f));
                // lighting normal: the round crown, with a bit of the local surface
                var light = (outward * .7f + n * .3f + Vector3.up * .25f).normalized;
                // depth shade: lower and inner cards darker (the crown shades itself)
                float hgt = Mathf.Clamp01(.5f + (at.y - centre.y) / (2 * crownH));
                float shade = Mathf.Lerp(.62f, 1.06f, hgt) * Mathf.Lerp(.8f, 1f, Mathf.Clamp01(Vector3.Dot(at - centre, outward) / Mathf.Max(.3f, radius)));
                var tint = treeTint * shade * (.92f + R() * .14f); tint.a = wind;
                int cellIx = rng.Next(4); float ou = (cellIx & 1) * .5f, ov = (cellIx >> 1) * .5f;
                int baseIx = cell.v.Count;
                cell.v.Add(at - e1 - e2); cell.v.Add(at + e1 - e2); cell.v.Add(at + e1 + e2); cell.v.Add(at - e1 + e2);
                cell.uv.Add(new Vector2(ou, ov)); cell.uv.Add(new Vector2(ou + .5f, ov)); cell.uv.Add(new Vector2(ou + .5f, ov + .5f)); cell.uv.Add(new Vector2(ou, ov + .5f));
                for (int q = 0; q < 4; q++) { cell.n.Add(light); cell.c.Add(tint); }
                cell.i.Add(baseIx); cell.i.Add(baseIx + 1); cell.i.Add(baseIx + 2); cell.i.Add(baseIx); cell.i.Add(baseIx + 2); cell.i.Add(baseIx + 3);
                cards++;
            }
            trees++;
        }

        public void Build(Transform parent, List<Mesh> meshes, List<Material> materials)
        {
            if (cards == 0) return;
            var mat = new Material(Resources.Load<Shader>("Course/Shaders/GolfLeafCards")) { name = "Golf leaf cards" };
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("MapPolish/LeafCards_C")); materials.Add(mat);
            int ix = 0;
            foreach (var cell in cells.Values)
            {
                if (cell.v.Count == 0) continue;
                var mesh = new Mesh { name = "Golf leaf cards", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(cell.v); mesh.SetNormals(cell.n); mesh.SetUVs(0, cell.uv); mesh.SetColors(cell.c); mesh.SetTriangles(cell.i, 0); mesh.RecalculateBounds(); meshes.Add(mesh);
                var go = new GameObject("RESORT_LEAF_CARDS_" + ix++); go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
            }
            Shader.SetGlobalFloat("_GolfLeafCore", 1);
            // 12-04: leaves nearer the lens than 2.2 yd are cut away, fading in to whole at 4 yd (GOLF_LEAF_NEAR=0 = before)
            Shader.SetGlobalVector("_GolfLeafNear", System.Environment.GetEnvironmentVariable("GOLF_LEAF_NEAR") == "0" ? Vector4.zero : new Vector4(2.2f, 4f, 0, 0));
            Debug.Log($"[LeafCards] {trees} crowns, {cards} photo leaf-cluster cards ({cards * 2} triangles) in {cells.Count} cells");
        }
    }
}
