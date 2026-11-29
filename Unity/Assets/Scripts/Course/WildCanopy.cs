using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): the broadleaf crowns (GolfLeafCards' photo leaf cards around the kit's blob)
    /// on the Wild Isles. Up close the cards were too sparse: the smooth dark blob inside showed through as flat green
    /// patches, and nothing moved. Each crown's cards are doubled (a second card at every leaf cluster, turned and pushed
    /// out, so the blob is buried in leaves), and the crown moves in the wind as a whole, bending about a point down its
    /// trunk while its leaves flutter (WildFoliage). GolfLeafCards itself is untouched. GOLF_WILD_CANOPY=0 off.
    public sealed class WildCanopy : MonoBehaviour
    {
        Hole hole; float t0; readonly HashSet<MeshRenderer> done = new(); readonly List<Object> owned = new(); Material mat;

        public static void Attach(GameObject model, Hole hole)
        {
            if (!WildIslesRealism.Enabled || System.Environment.GetEnvironmentVariable("GOLF_WILD_CANOPY") == "0") return;
            var c = model.GetComponent<WildCanopy>() ?? model.AddComponent<WildCanopy>(); c.t0 = Time.realtimeSinceStartup; c.hole = hole;
        }

        void LateUpdate()
        {
            if (Time.realtimeSinceStartup - t0 > 12) { enabled = false; return; }
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (done.Contains(r)) continue;
                if (r.name.StartsWith("RESORT_LEAF_CARDS_")) { done.Add(r); Thicken(r); }
                else if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "GolfArcade/GolfBotanical") { done.Add(r); Core(r); }
            }
        }

        void Thicken(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>(); var src = mf ? mf.sharedMesh : null; if (!src || !src.isReadable) return;
            var v = src.vertices; var n = src.normals; var uv = src.uv; var c = src.colors; int cards = v.Length / 4;
            if (cards == 0 || c.Length != v.Length) return;
            var M = r.localToWorldMatrix; var Mi = r.worldToLocalMatrix;
            // crowns: each card belongs to the tree or bush (the hole's obstacles) whose crown it sits in; the crown bends
            // about a point low on that trunk. A card with no obstacle under it bends about a point 2 yd below itself.
            var grid = new Dictionary<Vector2Int, List<int>>(); var obs = hole != null ? hole.Obstacles : new Obstacle[0];
            for (int o = 0; o < obs.Length; o++)
            {
                if (obs[o].Kind != ObstacleKind.Tree && obs[o].Kind != ObstacleKind.Bush) continue;
                var key = new Vector2Int(Mathf.FloorToInt((float)obs[o].X / 10f), Mathf.FloorToInt((float)obs[o].D / 10f));
                if (!grid.TryGetValue(key, out var l)) grid.Add(key, l = new List<int>()); l.Add(o);
            }
            var roots = new Vector4[cards]; int matched = 0; var crowns = new HashSet<int>();
            for (int k = 0; k < cards; k++)
            {
                var ctr = M.MultiplyPoint3x4((v[k * 4] + v[k * 4 + 2]) * .5f);
                int best = -1; float bd = float.MaxValue;
                var kc = new Vector2Int(Mathf.FloorToInt(ctr.x / 10f), Mathf.FloorToInt(ctr.z / 10f));
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                    if (grid.TryGetValue(new Vector2Int(kc.x + dx, kc.y + dz), out var l))
                        foreach (int o in l) { float ex = ctr.x - (float)obs[o].X, ez = ctr.z - (float)obs[o].D; float d = ex * ex + ez * ez; float lim = (float)obs[o].Radius + 2.5f; if (d < lim * lim && d < bd) { bd = d; best = o; } }
                if (best >= 0)
                {
                    var ob = obs[best]; matched++; crowns.Add(best);
                    float py = ob.Kind == ObstacleKind.Tree ? (float)(ob.Base + (ob.CrownBase - ob.Base) * .35) : (float)ob.Base;
                    roots[k] = new Vector4((float)ob.X, py, (float)ob.D, Mathf.Max(1.5f, (float)ob.Top - py));
                }
                else roots[k] = new Vector4(ctr.x, ctr.y - 2, ctr.z, 2.5f);
            }
            var rng = new System.Random(src.vertexCount);
            float R() => (float)rng.NextDouble();
            var V0 = new List<Vector3>(v.Length); var N0 = new List<Vector3>(v.Length); var U0 = new List<Vector2>(v.Length); var C0 = new List<Color>(v.Length); var RT0 = new List<Vector4>(v.Length); var I0 = new List<int>(cards * 6);
            var extra = new Dictionary<Vector2Int, Ex>();
            for (int k = 0; k < cards; k++)
            {
                var root = roots[k];
                for (int copy = 0; copy < 2; copy++)
                {
                    // the second card (the thickening) goes to a near-only layer in 40 yd cells: it is what you see up close
                    List<Vector3> V = copy == 0 ? V0 : null, N = copy == 0 ? N0 : null; List<Vector2> U = copy == 0 ? U0 : null; List<Color> C = copy == 0 ? C0 : null; List<Vector4> RT = copy == 0 ? RT0 : null; List<int> I = copy == 0 ? I0 : null;
                    if (copy == 1)
                    {
                        var wc = M.MultiplyPoint3x4((v[k * 4] + v[k * 4 + 2]) * .5f); var ek = new Vector2Int(Mathf.FloorToInt(wc.x / 40f), Mathf.FloorToInt(wc.z / 40f));
                        if (!extra.TryGetValue(ek, out var ex)) extra.Add(ek, ex = new Ex()); V = ex.v; N = ex.n; U = ex.uv; C = ex.c; RT = ex.r; I = ex.i;
                    }
                    int b = V.Count; var cc = (v[k * 4] + v[k * 4 + 2]) * .5f;
                    var q = copy == 0 ? Quaternion.identity : Quaternion.AngleAxis(60 + R() * 240, (v[k * 4 + 1] - v[k * 4]).normalized + Random3(R) * .6f);
                    var outward = Mi.MultiplyVector(M.MultiplyPoint3x4(cc) - new Vector3(root.x, M.MultiplyPoint3x4(cc).y - .3f, root.z)); outward.y *= .5f; outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
                    var push = copy == 0 ? Vector3.zero : outward * (R() * .35f + .05f) * (v[k * 4 + 2] - v[k * 4]).magnitude * .5f;
                    for (int q4 = 0; q4 < 4; q4++)
                    {
                        var pv = cc + q * (v[k * 4 + q4] - cc) + push; var nv = n.Length == v.Length ? n[k * 4 + q4] : Vector3.up;
                        if (copy == 1) { pv = M.MultiplyPoint3x4(pv); nv = M.MultiplyVector(nv).normalized; }
                        V.Add(pv); N.Add(nv); U.Add(uv[k * 4 + q4]);
                        var col = c[k * 4 + q4]; if (copy == 1) col *= new Color(.94f, .97f, .94f, 1); C.Add(col); RT.Add(root);
                    }
                    I.Add(b); I.Add(b + 1); I.Add(b + 2); I.Add(b); I.Add(b + 2); I.Add(b + 3);
                }
            }
            var mesh = new Mesh { name = src.name + " (wild canopy)", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(V0); mesh.SetNormals(N0); mesh.SetUVs(0, U0); mesh.SetUVs(1, RT0); mesh.SetColors(C0); mesh.SetTriangles(I0, 0); mesh.RecalculateBounds(); owned.Add(mesh);
            mf.sharedMesh = mesh;
            if (!mat)
            {
                mat = new Material(WildPalms.Foliage()) { name = "Wild canopy cards" }; owned.Add(mat);
                mat.SetTexture("_BaseMap", r.sharedMaterial ? r.sharedMaterial.GetTexture("_BaseMap") : Resources.Load<Texture2D>("MapPolish/LeafCards_C"));
                mat.SetFloat("_Cutoff", r.sharedMaterial && r.sharedMaterial.HasProperty("_Cutoff") ? r.sharedMaterial.GetFloat("_Cutoff") : .45f);
                mat.SetFloat("_Translucency", .8f);
                if (mat.HasProperty("_Flex")) { mat.SetFloat("_Flex", .022f); mat.SetFloat("_Flutter", .5f); mat.SetFloat("_Stiff", 1.8f); }
            }
            r.sharedMaterial = mat;
            int extraTris = 0;
            foreach (var kv in extra)
            {
                var ex = kv.Value; if (ex.v.Count == 0) continue;
                var em = new Mesh { name = "Wild canopy thickening", indexFormat = IndexFormat.UInt32 };
                em.SetVertices(ex.v); em.SetNormals(ex.n); em.SetUVs(0, ex.uv); em.SetUVs(1, ex.r); em.SetColors(ex.c); em.SetTriangles(ex.i, 0); em.RecalculateBounds(); owned.Add(em);
                var go = new GameObject("Wild canopy thickening"); owned.Add(go); go.AddComponent<MeshFilter>().sharedMesh = em;
                var er = go.AddComponent<MeshRenderer>(); er.sharedMaterial = mat; er.shadowCastingMode = ShadowCastingMode.Off; er.receiveShadows = true;
                // a 40 yd cell: drawn within ~85 yd of the camera, where the blob would show between the cards
                var lg = go.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(.5f, new Renderer[] { er }) }); lg.RecalculateBounds();
                extraTris += ex.i.Count / 3;
            }
            Sleeves(crowns);
            Debug.Log($"[WildCanopy] {r.name}: {crowns.Count} crowns ({matched}/{cards} cards on an obstacle), doubled to {cards * 2} (the second card in {extra.Count} near-only cells, {extraTris} triangles)");
        }

        /// The kit crown blob (GolfBotanical, green vertices) pulled 22% in toward its crown's middle, so the leaf cards
        /// around it cover it and it reads as the shaded inside of the crown instead of a smooth green skin.
        void Core(MeshRenderer r)
        {
            if (hole == null || System.Environment.GetEnvironmentVariable("GOLF_WILD_CORE") == "0") return;
            var mf = r.GetComponent<MeshFilter>(); var src = mf ? mf.sharedMesh : null; if (!src || !src.isReadable) return;
            var v = src.vertices; var col = src.colors; if (col == null || col.Length != v.Length) return;
            var M = r.localToWorldMatrix; var Mi = r.worldToLocalMatrix; var obs = hole.Obstacles;
            var grid = new Dictionary<Vector2Int, List<int>>();
            for (int o = 0; o < obs.Length; o++)
            {
                if (obs[o].Kind != ObstacleKind.Tree && obs[o].Kind != ObstacleKind.Bush) continue;
                var key = new Vector2Int(Mathf.FloorToInt((float)obs[o].X / 10f), Mathf.FloorToInt((float)obs[o].D / 10f));
                if (!grid.TryGetValue(key, out var l)) grid.Add(key, l = new List<int>()); l.Add(o);
            }
            int moved = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var c = col[i]; if (!(c.g > c.r * 1.08f && c.g > c.b * 1.08f)) continue;
                var w = M.MultiplyPoint3x4(v[i]); var kc = new Vector2Int(Mathf.FloorToInt(w.x / 10f), Mathf.FloorToInt(w.z / 10f));
                int best = -1; float bd = float.MaxValue;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                    if (grid.TryGetValue(new Vector2Int(kc.x + dx, kc.y + dz), out var l))
                        foreach (int o in l) { float ex = w.x - (float)obs[o].X, ez = w.z - (float)obs[o].D; float d = ex * ex + ez * ez; float lim = (float)obs[o].Radius + 1.5f; if (d < lim * lim && d < bd && w.y > obs[o].Base + .2) { bd = d; best = o; } }
                if (best < 0) continue;
                var ob = obs[best]; float cy = ob.Kind == ObstacleKind.Tree ? (float)((ob.CrownBase + ob.Top) * .5) : (float)((ob.Base + ob.Top) * .5);
                if (ob.Kind == ObstacleKind.Tree && w.y < ob.CrownBase - .3) continue;   // the trunk stays
                var centre = new Vector3((float)ob.X, cy, (float)ob.D);
                v[i] = Mi.MultiplyPoint3x4(Vector3.Lerp(w, centre, .34f)); moved++;
            }
            if (moved == 0) return;
            var mesh = Object.Instantiate(src); mesh.name = src.name + " (wild core)"; mesh.vertices = v; mesh.RecalculateBounds(); owned.Add(mesh);
            mf.sharedMesh = mesh;
            Debug.Log($"[WildCanopy] {r.name}: {moved} crown-blob vertices pulled in");
        }

        /// The kit's broadleaf trunks are smooth brown cylinders. Each tree whose crown carries leaf cards gets a bark sleeve
        /// over its trunk (Poly Haven bark on WildBark, the course's existing scan): a root flare into the ground, a slight
        /// lean and wobble, rising into the crown. One mesh for the hole. GOLF_WILD_BARK=0 off.
        readonly HashSet<int> sleeved = new(); Material barkMat;
        void Sleeves(HashSet<int> crowns)
        {
            if (hole == null || System.Environment.GetEnvironmentVariable("GOLF_WILD_BARK") == "0") return;
            var obs = hole.Obstacles; var v = new List<Vector3>(); var nn = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            foreach (int o in crowns)
            {
                if (!sleeved.Add(o)) continue;
                var ob = obs[o]; if (ob.Kind != ObstacleKind.Tree || ob.Cone) continue;
                float baseY = (float)ob.Base - .15f, topY = (float)(ob.CrownBase + (ob.Top - ob.CrownBase) * .3); if (topY - baseY < .8f) continue;
                float r0 = Mathf.Max(.2f, (float)ob.TrunkRadius * 1.25f); var foot = new Vector3((float)ob.X, baseY, (float)ob.D);
                float seed = o * 1.37f; var lean = new Vector2(Mathf.PerlinNoise(seed, 1) - .5f, Mathf.PerlinNoise(seed, 7) - .5f) * .5f;
                int sides = 10, rings = Mathf.Clamp(Mathf.CeilToInt((topY - baseY) / .5f), 4, 16), b0 = v.Count;
                for (int j = 0; j <= rings; j++)
                {
                    float t = j / (float)rings, y = Mathf.Lerp(baseY, topY, t);
                    var c = foot + new Vector3(lean.x * t * t, y - baseY, lean.y * t * t) + new Vector3(Mathf.PerlinNoise(seed + t * 2, 3) - .5f, 0, Mathf.PerlinNoise(seed + t * 2, 9) - .5f) * .12f;
                    float rad = r0 * (1 + .9f * Mathf.Exp(-t * (topY - baseY) * 3.2f)) * Mathf.Lerp(1, .72f, t);
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k / (float)sides * Mathf.PI * 2; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        float buttress = 1 + .35f * Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 2.5f + seed)), 4) * Mathf.Exp(-t * 6);
                        v.Add(c + d * rad * buttress); nn.Add(d); uv.Add(new Vector2(k / (float)sides * 1.5f, (y - baseY) / 1.3f));
                    }
                }
                for (int j = 0; j < rings; j++) for (int k = 0; k < sides; k++) { int a0 = b0 + j * (sides + 1) + k, a1 = a0 + 1, c0 = a0 + sides + 1, c1 = c0 + 1; tri.Add(a0); tri.Add(c0); tri.Add(a1); tri.Add(a1); tri.Add(c0); tri.Add(c1); }
            }
            if (tri.Count == 0) return;
            if (!barkMat)
            {
                barkMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Wild kit bark" }; owned.Add(barkMat);
                var bc = Resources.Load<Texture2D>("MapPolish/WildBark_C"); var bn = Resources.Load<Texture2D>("MapPolish/WildBark_N");
                if (bc) barkMat.SetTexture("_BaseMap", bc);
                if (bn) { barkMat.SetTexture("_BumpMap", bn); barkMat.EnableKeyword("_NORMALMAP"); barkMat.SetFloat("_BumpScale", 1.3f); }
                barkMat.SetColor("_BaseColor", new Color(.78f, .74f, .70f)); barkMat.SetFloat("_Smoothness", .08f);
            }
            var mesh = new Mesh { name = "Wild kit bark", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetNormals(nn); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateTangents(); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Wild kit bark"); owned.Add(go); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = barkMat; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
            Debug.Log($"[WildCanopy] bark sleeves: {tri.Count / 3} triangles");
        }

        sealed class Ex { public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<Vector4> r = new(); public readonly List<int> i = new(); }

        static Vector3 Random3(System.Func<float> R) => new(R() * 2 - 1, R() * 2 - 1, R() * 2 - 1);

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
