using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): the course's stone spires ("Dream catalogue NN Sculpted stone": every Wild Isles
    /// hole has a ring of them 100-400 yd out) were smooth cones and domes; re-coloured in pass 1, they still read as
    /// cartoon pyramids. Each one is rebuilt in place, at its own footprint and height, as rock: a karst/alpine horn on
    /// 14, 17, 19, 20 (fluted, buttressed, stepped by bedding ledges that catch vegetation or snow, a crooked summit) and a
    /// sandstone butte on 18 (sheer walls on a talus skirt, ledges, a flat cap). Low wide ones become weathered domes.
    /// Same RealIsland material as before. Visual only. GOLF_WILD_SPIRES=0 keeps the cones.
    public static class WildSpires
    {
        public static bool Replace(MeshRenderer r, Material mat, int hole)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_SPIRES") == "0") return false;
            var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null;
            if (!m || !m.isReadable) { Debug.Log("[WildSpires] " + r.name + ": not readable"); return false; }
            var v = m.vertices; var tri = m.triangles; var M = r.localToWorldMatrix;
            // connected pieces (union-find over shared vertices, then welded by position)
            var parent = new int[v.Length]; for (int i = 0; i < v.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 200); if (weld.TryGetValue(k, out var j)) Union(i, j); else weld.Add(k, i); }
            for (int t = 0; t < tri.Length; t += 3) { Union(tri[t], tri[t + 1]); Union(tri[t], tri[t + 2]); }
            var pieces = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                var w = M.MultiplyPoint3x4(v[i]); int root = Find(i);
                if (pieces.TryGetValue(root, out var b)) { b.Encapsulate(w); pieces[root] = b; } else pieces.Add(root, new Bounds(w, Vector3.zero));
            }
            var V = new List<Vector3>(); var I = new List<int>(); int spires = 0;
            var rng = new System.Random(hole * 31 + v.Length);
            foreach (var b in pieces.Values)
            {
                float R = Mathf.Max(b.size.x, b.size.z) * .5f, H = b.size.y;
                if (R < .5f || H < .5f) continue;
                var foot = new Vector3(b.center.x, b.min.y, b.center.z);
                Rock(V, I, foot, R, H, H / R > 1.1f ? (hole == 18 ? Shape.Butte : Shape.Horn) : Shape.Dome, rng);
                spires++;
            }
            if (spires == 0) return false;
            var mesh = new Mesh { name = "Wild spires", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(V); mesh.SetTriangles(I, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // a root object (world space), destroyed with the renderer it replaces
            var go = new GameObject("Wild spires");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
            var tether = r.gameObject.AddComponent<Tether>(); tether.go = go; tether.mesh = mesh;
            r.enabled = false;
            Debug.Log($"[WildSpires] {r.name}: {spires} rocks rebuilt, {I.Count / 3} triangles");
            return true;
        }

        sealed class Tether : MonoBehaviour { public GameObject go; public Mesh mesh; void OnDestroy() { if (go) Destroy(go); if (mesh) Destroy(mesh); } }

        enum Shape { Horn, Butte, Dome }

        static void Rock(List<Vector3> V, List<int> I, Vector3 foot, float R, float H, Shape shape, System.Random rng)
        {
            float seed = (float)rng.NextDouble() * 100;
            int seg = shape == Shape.Dome ? 28 : 44, rings = shape == Shape.Dome ? 14 : 34;
            var lean = new Vector2((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * R * (shape == Shape.Horn ? .7f : .08f);
            float strata = 5 + (float)rng.NextDouble() * 5;
            int b0 = V.Count;
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float prof = shape switch
                {
                    Shape.Horn => Mathf.Pow(1 - t, .8f) * (1 + .35f * Mathf.Exp(-t * 7)),
                    Shape.Butte => t < .12f ? 1.25f - t * 1.6f : t < .92f ? 1.02f - .1f * t : Mathf.Lerp(.93f, .0f, (t - .92f) / .08f),
                    _ => Mathf.Sqrt(Mathf.Max(0, 1 - t * t)) * (1 + .1f * Mathf.Exp(-t * 6)),
                };
                // bedding ledges: the radius steps in at each layer (a flat bench, then a face)
                float layer = t * strata; float lf = layer - Mathf.Floor(layer);
                float step = shape == Shape.Dome ? 0 : (lf < .3f ? -.13f * (1 - lf / .3f) : 0);
                float y = foot.y + H * (shape == Shape.Butte && t > .92f ? .97f + (t - .92f) * .02f / .08f : t);
                var wob = shape == Shape.Horn ? new Vector2(Mathf.PerlinNoise(seed, t * 3) - .5f, Mathf.PerlinNoise(seed + 9, t * 3) - .5f) * R * .35f * t : Vector2.zero;
                var c = new Vector3(foot.x + lean.x * t * t + wob.x, y, foot.z + lean.y * t * t + wob.y);
                for (int k = 0; k <= seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2; float u = k / (float)seg;
                    // fluting (vertical runnels), buttresses (a few big lobes), crags (ridged noise that grows with height on a
                    // horn) and broad lumps; the seam wraps (k = seg is k = 0)
                    float flute = Mathf.Abs(Mathf.Sin(a * 9 + Noise(u, t, 3, seed) * 3f)) * .12f;
                    float butt = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 2.5f + seed)), 3) * .22f;
                    float crag = (1 - Mathf.Abs(Noise(u, t * 3.1f, 6, seed + 11) * 2 - 1)) * (shape == Shape.Horn ? .18f + .3f * t : .12f);
                    float n1 = (Noise(u, t * 1.6f, 3, seed + 7) - .5f) * .7f + (Noise(u, t * 6, 11, seed + 3) - .5f) * .16f;
                    float rr = R * Mathf.Max(0, prof * (1 + flute + butt + crag + n1 + step));
                    if (shape == Shape.Horn && j == rings) rr = 0;
                    V.Add(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rr);
                }
            }
            int w = seg + 1;
            for (int j = 0; j < rings; j++) for (int k = 0; k < seg; k++) { int a0 = b0 + j * w + k, a1 = a0 + 1, c0 = a0 + w, c1 = c0 + 1; I.Add(a0); I.Add(c0); I.Add(a1); I.Add(a1); I.Add(c0); I.Add(c1); }
            if (shape != Shape.Horn)
            {
                // cap: a fan to the top centre
                int top = V.Count; V.Add(new Vector3(foot.x + lean.x, foot.y + H * (shape == Shape.Butte ? .99f : 1f), foot.z + lean.y));
                for (int k = 0; k < seg; k++) { I.Add(b0 + rings * w + k); I.Add(top); I.Add(b0 + rings * w + k + 1); }
            }
        }

        // tileable around u (the circumference): Perlin on a circle
        static float Noise(float u, float t, float freq, float seed)
        {
            float a = u * Mathf.PI * 2; float r = freq / (Mathf.PI * 2);
            return Mathf.PerlinNoise(seed + Mathf.Cos(a) * r + 50, Mathf.Sin(a) * r + t * freq * .5f + 50);
        }
    }
}
