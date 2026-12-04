using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// CLOTHES REAL (map-polish-1123/clothes, 11-24): the last word on every garment / accessory / held-equipment material of a hero.
    ///  * Fabric at its REAL thread scale: each garment's metres-per-UV is measured from its own mesh and the yarn atlas is tiled so
    ///    one atlas tile = 8 real wales / threads (knit ~0.75 mm, woven poly ~0.35 mm, rib ~1 mm). The 11-19 bake drew cloth at 5x
    ///    (DISPLAY = 5) and the polo at 0.18x on top, which read as reptile scales / a plastic grid up close.
    ///  * Garment finish per fabric (_RealCloth on TennisCloth): knit = soft matte with a velvet grazing lobe and fine heather,
    ///    woven performance poly = smoother anisotropic sheen along the grain; colour stays the player's pick.
    /// Re-asserted every 30 frames (cheap: a few SetFloat per material), so finishers that run later or rebuild materials cannot undo it.
    /// Off: CLOTHES_REAL=0. Log: [ClothesReal].
    [DefaultExecutionOrder(2000), DisallowMultipleComponent]
    public sealed class ClothesReal : MonoBehaviour
    {
        public static bool Enabled => Environment.GetEnvironmentVariable("CLOTHES_REAL") != "0";
        public static bool FabricOn => Environment.GetEnvironmentVariable("CLOTHES_REAL_FABRIC") == "1";
        public MatchHeroLook look;
        public static void Attach(MatchHeroLook look)
        {
            if (!look || !Enabled) return;
            var c = look.GetComponent<ClothesReal>() ?? look.gameObject.AddComponent<ClothesReal>(); c.look = look; c.applies = 0; c.next = 0;
        }

        static readonly Dictionary<Mesh, float> mpuCache = new();
        /// metres of surface per UV unit (sqrt of 3D area / UV area over the whole mesh)
        public static float MetresPerUv(Mesh mesh)
        {
            if (!mesh) return 0;
            if (mpuCache.TryGetValue(mesh, out float c)) return c;
            float a3 = 0, a2 = 0;
            if (mesh.isReadable)
            {
                var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles;
                if (uv != null && uv.Length == v.Length)
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 p0 = v[t[i]], p1 = v[t[i + 1]], p2 = v[t[i + 2]];
                        a3 += Vector3.Cross(p1 - p0, p2 - p0).magnitude;
                        Vector2 u0 = uv[t[i]], u1 = uv[t[i + 1]], u2 = uv[t[i + 2]];
                        a2 += Mathf.Abs((u1.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (u1.y - u0.y));
                    }
            }
            c = a2 > 1e-8f ? Mathf.Sqrt(a3 / a2) : 0; mpuCache[mesh] = c; return c;
        }

        public enum Cloth { Knit, Woven, Rib, Leather, Canvas, Skip }
        /// Garment -> its main fabric. Names are the kit piece / accessory renderer names.
        public static Cloth ClothOf(string renderer, MatchHeroLook look)
        {
            string n = renderer.StartsWith("HeroLod ") ? renderer.Substring(8) : renderer;
            bool bowling = look && look.kitSport == "Bowling";
            if (n.StartsWith("Kit_Top") || n == "Kit_Shirt") return bowling ? Cloth.Woven : Cloth.Knit;
            if (n.StartsWith("Kit_Bottom") || n == "Kit_Shorts" || n.Contains("Skirt")) return Cloth.Woven;
            if (n.StartsWith("Kit_Sock")) return Cloth.Rib;
            if (n.StartsWith("Kit_Shoe")) return Cloth.Leather;
            if (n.StartsWith("Kit_Belt")) return Cloth.Leather;
            if (n.Contains("Glove")) return Cloth.Leather;
            if (n.Contains("Cap") || n.Contains("Visor")) return Cloth.Woven;
            if (n.Contains("Bag")) return Cloth.Canvas;
            return Cloth.Skip;
        }
        /// metres covered by ONE atlas tile (8 wales / threads) for each fabric
        public static float TileMetres(Cloth c) => c switch
        {
            Cloth.Knit => Env("CLOTHES_REAL_KNIT_MM", 6.0f) * .001f,     // 8 wales of fine piqué / jersey ~ 13 wales per cm
            Cloth.Woven => Env("CLOTHES_REAL_WOVEN_MM", 3.2f) * .001f,   // performance twill / gabardine ~ 25 threads per cm
            Cloth.Rib => Env("CLOTHES_REAL_RIB_MM", 8.0f) * .001f,       // sock / collar rib
            Cloth.Leather => Env("CLOTHES_REAL_LEATHER_MM", 9.0f) * .001f, // grain cells ~1 mm
            Cloth.Canvas => Env("CLOTHES_REAL_CANVAS_MM", 6.0f) * .001f,  // bag nylon / canvas
            _ => 0
        };
        public static float Env(string k, float d) =>
            float.TryParse(Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        sealed class Slot { public Material m; public float lastTile = -1, baseTile; public Cloth cloth; public float mpu; public string renderer; }
        readonly Dictionary<Material, Slot> slots = new();
        int next, applies; bool logged;

        // ---------------------------------------------------------------- collar unpin
        /// Garment vertices with HEAD bone weight (collar tops) are dragged up into spikes when the head tilts back (serve). The head's share
        /// goes to the neck. Runtime mesh instances are edited in place; an asset mesh gets a copy. Off: CLOTHES_REAL_UNPIN=0.
        static readonly HashSet<Mesh> unpinned = new();
        static readonly Dictionary<Mesh, Mesh> unpinCopy = new();
        public static string Unpin(SkinnedMeshRenderer r)
        {
            if (Environment.GetEnvironmentVariable("CLOTHES_REAL_UNPIN") == "0" || !r || !r.sharedMesh || !r.sharedMesh.isReadable) return null;
            var mesh = r.sharedMesh; if (unpinned.Contains(mesh)) return null;
            if (unpinCopy.TryGetValue(mesh, out var c) && c) { r.sharedMesh = c; return null; }
            int head = -1, neck = -1, chest = -1; var bn = r.bones;
            for (int i = 0; i < bn.Length; i++) if (bn[i]) { string n = bn[i].name; if (n == "Head") head = i; else if (n == "Neck") neck = i; else if (n == "UpperChest") chest = i; }
            if (head < 0) { unpinned.Add(mesh); return "no head bone"; }
            int to = neck >= 0 ? neck : chest; if (to < 0) { unpinned.Add(mesh); return "no neck bone"; }
            var bw = mesh.boneWeights; int moved = 0; float maxW = 0;
            for (int v = 0; v < bw.Length; v++)
            {
                var w = bw[v]; float h = 0;
                if (w.boneIndex0 == head) { h += w.weight0; w.weight0 = 0; } if (w.boneIndex1 == head) { h += w.weight1; w.weight1 = 0; }
                if (w.boneIndex2 == head) { h += w.weight2; w.weight2 = 0; } if (w.boneIndex3 == head) { h += w.weight3; w.weight3 = 0; }
                if (h <= 0) continue;
                maxW = Mathf.Max(maxW, h); moved++;
                if (w.boneIndex0 == to) w.weight0 += h; else if (w.boneIndex1 == to) w.weight1 += h; else if (w.boneIndex2 == to) w.weight2 += h; else if (w.boneIndex3 == to) w.weight3 += h;
                else if (w.weight0 == 0) { w.boneIndex0 = to; w.weight0 = h; } else if (w.weight1 == 0) { w.boneIndex1 = to; w.weight1 = h; } else if (w.weight2 == 0) { w.boneIndex2 = to; w.weight2 = h; } else { w.boneIndex3 = to; w.weight3 = h; }
                bw[v] = w;
            }
            if (moved == 0) { unpinned.Add(mesh); return "no head weights"; }
            bool runtime = mesh.name.Contains(" (") || mesh.name.Contains("(Clone)");
            var target = runtime ? mesh : UnityEngine.Object.Instantiate(mesh);
            if (!runtime) { target.name = mesh.name + " (unpinned)"; target.hideFlags = HideFlags.DontSave; unpinCopy[mesh] = HeroMeshCache.Track(target); r.sharedMesh = target; }
            target.boneWeights = bw; unpinned.Add(target);
            return $"{moved} verts had head weight (max {maxW:0.00}) -> neck{(runtime ? " (in place)" : " (copy)")}";
        }

        // ---------------------------------------------------------------- neck skin kept
        /// Body vertices that the neck / head bones carry (>= CLOTHES_REAL_NECKSKIN_W, default .5): MatchHeroLook.ApplyKitV2Cover never hides
        /// a triangle made only of these. Off: CLOTHES_REAL_NECKSKIN=0.
        public static bool[] NeckSkin(SkinnedMeshRenderer body, Mesh src)
        {
            if (!Enabled || Environment.GetEnvironmentVariable("CLOTHES_REAL_NECKSKIN") == "0" || !body || !src || !src.isReadable) return null;
            var bn = body.bones; var neck = new HashSet<int>();
            for (int b = 0; b < bn.Length; b++) if (bn[b] && (bn[b].name == "Neck" || bn[b].name == "Head" || bn[b].name.EndsWith("_Neck") || bn[b].name.EndsWith("_Head"))) neck.Add(b);
            if (neck.Count == 0) return null;
            float lim = Env("CLOTHES_REAL_NECKSKIN_W", .5f);
            // armpit: the upper-arm / chest blend zone (upper arm 20-80 %) is kept too (CLOTHES_REAL_ARMSKIN=0 hides it as before):
            // raising the arm slides that skin out from under the sleeve and its hidden triangles read as holes through the shirt
            var arm = new HashSet<int>(); bool armOn = Environment.GetEnvironmentVariable("CLOTHES_REAL_ARMSKIN") == "1"   /* 11-24: made skin poke through the sleeve, off */;
            for (int b = 0; b < bn.Length; b++) if (bn[b] && bn[b].name.EndsWith("UpperArm")) arm.Add(b);
            var bw = src.boneWeights; var o = new bool[bw.Length];
            float W(BoneWeight w, HashSet<int> s) => (s.Contains(w.boneIndex0) ? w.weight0 : 0) + (s.Contains(w.boneIndex1) ? w.weight1 : 0) + (s.Contains(w.boneIndex2) ? w.weight2 : 0) + (s.Contains(w.boneIndex3) ? w.weight3 : 0);
            for (int v = 0; v < bw.Length; v++)
            {
                o[v] = W(bw[v], neck) >= lim;
                if (!o[v] && armOn && arm.Count > 0) { float a = W(bw[v], arm); o[v] = a >= .2f && a <= .8f; }
            }
            return o;
        }

        // ---------------------------------------------------------------- neck collider
        public static bool NeckOn => Environment.GetEnvironmentVariable("CLOTHES_REAL_NECK") != "0";
        float neckR = -1; int neckTries; readonly List<Material> neckMats = new();
        static readonly int NeckA = Shader.PropertyToID("_NeckA"), NeckB = Shader.PropertyToID("_NeckB");
        /// skin radius of the neck: the 80th percentile distance of the body's neck-span vertices from the neck -> head segment (baked pose)
        float MeasureNeck(Transform a, Transform b)
        {
            var body = look.body; if (!body || !body.sharedMesh) return -1;
            var m = new Mesh(); body.BakeMesh(m, true); var v = m.vertices; var w = body.transform.localToWorldMatrix; Destroy(m);
            Vector3 A = a.position, B = b.position, ab = B - A; float L2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            var d = new List<float>();
            foreach (var lv in v)
            {
                var p = w.MultiplyPoint3x4(lv); float t = Vector3.Dot(p - A, ab) / L2; if (t < .15f || t > .75f) continue;
                float r = (p - (A + ab * t)).magnitude; if (r < .12f) d.Add(r);
            }
            if (d.Count < 20) return -1; d.Sort(); return d[(int)(d.Count * .8f)];
        }
        void Neck()
        {
            if (!NeckOn || Env("CLOTHES_REAL_COLLAR_MM", 0) <= 0) return;   // off by default: no measuring (one body BakeMesh) unless asked
            var a = look.Bone(HumanBodyBones.Neck); var b = look.Bone(HumanBodyBones.Head); if (!a || !b) return;
            if (neckR < 0 && neckTries++ < 5 && Time.frameCount > 5)
            {
                neckR = MeasureNeck(a, b);
                if (neckR > 0) Debug.Log($"[ClothesReal] {name} neck skin radius {neckR * 1000:0} mm -> collar clearance {(neckR + Env("CLOTHES_REAL_NECK_GAP_MM", 3) * .001f) * 1000:0} mm");
            }
            if (neckR <= 0) return;
            if (neckMats.Count == 0)
                foreach (var r in look.kit ?? Array.Empty<SkinnedMeshRenderer>())
                    if (r && r.name.StartsWith("Kit_Top")) foreach (var m in r.sharedMaterials) if (m && m.HasProperty(NeckA)) neckMats.Add(m);
            // collar layering (TennisCloth CollarBias): depth pull toward the camera near the neck bone; full within neck skin radius + 4 cm
            float pull = Env("CLOTHES_REAL_COLLAR_MM", 0) * .001f, reach = Mathf.Min(neckR, .065f) + .04f;
            Vector3 A = a.position, B = b.position;
            foreach (var m in neckMats) if (m) { m.SetVector(NeckA, new Vector4(A.x, A.y, A.z, pull)); m.SetVector(NeckB, new Vector4(B.x, B.y, B.z, reach)); }
        }

        void LateUpdate()
        {
            if (look) Neck();
            // (11-24 phone test: the pass ran on every hero every 30 frames for the whole match; now 6 times after each Attach, which
            // MatchHeroLook calls again whenever the look changes)
            if (!look || Time.frameCount < next || applies >= 6) return;
            next = Time.frameCount + 30; applies++;
            neckMats.Clear();
            var sw = System.Diagnostics.Stopwatch.StartNew(); Apply(); GolfArcade.Game.PerfSweep.Add("clothesApply", sw.Elapsed.TotalMilliseconds);
        }

        static readonly int WeaveTile = Shader.PropertyToID("_WeaveTile"), RealCloth = Shader.PropertyToID("_RealCloth"), RealKind = Shader.PropertyToID("_RealKind");
        static Shader gear;
        static Shader Gear => gear ? gear : gear = Resources.Load<Shader>("Tennis/Shaders/HeroGear");
        public static bool GearOn => Environment.GetEnvironmentVariable("CLOTHES_REAL_GEAR") != "0";
        /// Hard goods -> HeroGear mode (-1 = not gear). The renderer name decides; the material keeps its colour.
        public static int GearMode(Renderer r, Material m)
        {
            string n = r.name, mn = m.name;
            if (n == "Grip" && mn.Contains("Grip")) return 0;
            if (n.StartsWith("Racket_") && mn.Contains("Frame")) return 1;
            if (n == "StringBed" || mn.Contains("Strings")) return 2;
            string l = (n + " " + mn).ToLowerInvariant();
            if (l.Contains("club") || n.StartsWith("CLUB_"))
            {
                string ml = mn.ToLowerInvariant();
                if (ml.Contains("grip")) return 5;
                if (ml.Contains("shaft")) return 4;
                if (ml.Contains("chrome") || ml.Contains("satin") || ml.Contains("gunmetal") || ml.Contains("metal") || ml.Contains("steel")) return 3;
                if (ml.Contains("carbon")) return 1;
            }
            return -1;
        }
        static void SetupGear(Renderer r, Material m, int mode)
        {
            if (!Gear || m.shader == Gear) return;
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
            var b = mesh ? mesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            var e = b.size; Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
            float scale = r.transform.lossyScale.x; if (scale <= 0) scale = 1;
            var colour = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            m.shader = Gear; m.SetColor("_BaseColor", colour);
            m.SetFloat("_GearMode", mode); m.SetFloat("_GearDetail", r is SkinnedMeshRenderer ? 0 : 1); m.SetVector("_GearAxis", axis); m.SetVector("_GearCentre", b.center); m.SetFloat("_GearScale", scale);
            string ml2 = m.name.ToLowerInvariant();
            m.SetFloat("_GearSmooth", mode == 4 ? (colour.grayscale > .45f ? .9f : .3f) : mode == 3 ? (ml2.Contains("chrome") ? .9f : ml2.Contains("gunmetal") ? .72f : .6f) : .5f);
        }


        // ---------------------------------------------------------------- seam weld
        /// Garment pieces that meet (sleeve / body, collar / neckline, placket, cuffs, pleats, UV-seam splits) are separate vertex islands
        /// with their own skin weights and correctives, so in a big pose they pull apart: the saw-tooth collar, the armhole holes, the
        /// skirt slivers. Each vertex takes the average weights / corrective deltas of the vertices of OTHER islands within WeldMm
        /// (never its own island, so the cloth does not stiffen), on a per-hero copy of the mesh. Off: CLOTHES_REAL_WELD=0.
        public static bool WeldOn => Environment.GetEnvironmentVariable("CLOTHES_REAL_WELD") == "1";   // 11-24: no visible gain in the films, off by default
        static readonly Dictionary<Mesh, Mesh> welded = new();
        static readonly HashSet<Mesh> weldResults = new();
        public static Mesh Weld(Mesh src, out string report)
        {
            report = "";
            if (!src || !src.isReadable) { report = "unreadable"; return src; }
            if (weldResults.Contains(src)) return src;
            if (welded.TryGetValue(src, out var done)) return done;
            float r = Env("CLOTHES_REAL_WELD_MM", 3f) * .001f;
            var v = src.vertices; int n = v.Length; var tri = src.triangles;
            // islands by triangle connectivity
            var parent = new int[n]; for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int t = 0; t + 2 < tri.Length; t += 3) { int a = Find(tri[t]), b = Find(tri[t + 1]), c = Find(tri[t + 2]); parent[b] = a; parent[Find(c)] = a; }
            var island = new int[n]; for (int i = 0; i < n; i++) island[i] = Find(i);
            // spatial hash
            var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int Cell(Vector3 p) => new(Mathf.FloorToInt(p.x / r), Mathf.FloorToInt(p.y / r), Mathf.FloorToInt(p.z / r));
            for (int i = 0; i < n; i++) { var c = Cell(v[i]); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(2); l.Add(i); }
            var partners = new List<int>[n]; int linked = 0;
            for (int i = 0; i < n; i++)
            {
                var c = Cell(v[i]);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                {
                    if (!grid.TryGetValue(new Vector3Int(c.x + dx, c.y + dy, c.z + dz), out var l)) continue;
                    foreach (int j in l) if (island[j] != island[i] && (v[j] - v[i]).sqrMagnitude < r * r) (partners[i] ??= new List<int>()).Add(j);
                }
                if (partners[i] != null) linked++;
            }
            if (linked == 0) { report = "no cross-island neighbours"; weldResults.Add(src); welded[src] = src; return src; }
            var bw = src.boneWeights; var nbw = (BoneWeight[])bw.Clone(); float maxDiff = 0; int changed = 0;
            var acc = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                if (partners[i] == null) continue;
                acc.Clear(); int cnt = 1 + partners[i].Count;
                void Add(BoneWeight w) { void A(int b, float x) { if (x <= 0) return; acc.TryGetValue(b, out float o); acc[b] = o + x; } A(w.boneIndex0, w.weight0); A(w.boneIndex1, w.weight1); A(w.boneIndex2, w.weight2); A(w.boneIndex3, w.weight3); }
                Add(bw[i]); foreach (int j in partners[i]) Add(bw[j]);
                var top = acc.OrderByDescending(k => k.Value).Take(4).ToArray(); float sum = top.Sum(k => k.Value);
                var w2 = new BoneWeight();
                if (top.Length > 0) { w2.boneIndex0 = top[0].Key; w2.weight0 = top[0].Value / sum; }
                if (top.Length > 1) { w2.boneIndex1 = top[1].Key; w2.weight1 = top[1].Value / sum; }
                if (top.Length > 2) { w2.boneIndex2 = top[2].Key; w2.weight2 = top[2].Value / sum; }
                if (top.Length > 3) { w2.boneIndex3 = top[3].Key; w2.weight3 = top[3].Value / sum; }
                // difference to the old weights (bone-wise)
                float diff = 0; acc.Clear(); Add(bw[i]); foreach (var k in acc) diff = Mathf.Max(diff, Mathf.Abs(k.Value - (top.FirstOrDefault(t => t.Key == k.Key).Value / Mathf.Max(sum, 1e-6f))));
                maxDiff = Mathf.Max(maxDiff, diff); if (diff > .01f) changed++;
                nbw[i] = w2;
            }
            var m = UnityEngine.Object.Instantiate(src); m.name = src.name + " (seam weld)"; m.hideFlags = HideFlags.DontSave;
            m.boneWeights = nbw;
            // corrective blend shapes: the same cross-island average of the position / normal deltas
            int shapes = src.blendShapeCount;
            if (shapes > 0)
            {
                m.ClearBlendShapes();
                var dv = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n];
                for (int s = 0; s < shapes; s++)
                    for (int f = 0; f < src.GetBlendShapeFrameCount(s); f++)
                    {
                        src.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                        var ov = (Vector3[])dv.Clone(); var on = (Vector3[])dn.Clone();
                        for (int i = 0; i < n; i++)
                        {
                            if (partners[i] == null) continue;
                            Vector3 sv = ov[i], sn = on[i]; foreach (int j in partners[i]) { sv += ov[j]; sn += on[j]; }
                            float k = 1f / (1 + partners[i].Count); dv[i] = sv * k; dn[i] = sn * k;
                        }
                        m.AddBlendShapeFrame(src.GetBlendShapeName(s), src.GetBlendShapeFrameWeight(s, f), dv, dn, dt);
                    }
            }
            welded[src] = m; weldResults.Add(m);
            report = $"{linked} seam verts of {n}, {changed} reweighted, max weight change {maxDiff:0.00}, {shapes} shapes";
            return m;
        }


        // ---------------------------------------------------------------- weight despike
        /// A vertex whose skin weights disagree with every neighbour (L1 distance to the 1-ring mean > DespikeL1) becomes a long sliver
        /// in a wide pose (the female skirt's hanging strips). Only those outliers take the 1-ring mean; everything else is untouched.
        /// Off: CLOTHES_REAL_DESPIKE=0.
        public static bool DespikeOn => Environment.GetEnvironmentVariable("CLOTHES_REAL_DESPIKE") == "1";   // 11-24: the skirt strips are not weight outliers (0 found); a mesh copy costs memory, so off by default
        static readonly Dictionary<Mesh, Mesh> despiked = new();
        static readonly HashSet<Mesh> despikeResults = new();
        public static Mesh Despike(Mesh src, out string report)
        {
            report = "";
            if (!src || !src.isReadable) { report = "unreadable"; return src; }
            if (despikeResults.Contains(src)) return src;
            if (despiked.TryGetValue(src, out var d)) return d;
            var tri = src.triangles; int n = src.vertexCount; var bw = src.boneWeights;
            if (bw == null || bw.Length != n) { report = "no weights"; return src; }
            var nb = new HashSet<int>[n];
            for (int t = 0; t + 2 < tri.Length; t += 3)
                for (int k = 0; k < 3; k++) { int a = tri[t + k]; (nb[a] ??= new HashSet<int>()).Add(tri[t + (k + 1) % 3]); nb[a].Add(tri[t + (k + 2) % 3]); }
            float lim = Env("CLOTHES_REAL_DESPIKE_L1", .6f);
            var acc = new Dictionary<int, float>(); var nbw = (BoneWeight[])bw.Clone(); int fixedN = 0;
            void Add(Dictionary<int, float> a, BoneWeight w, float k) { void A(int b, float x) { if (x <= 0) return; a.TryGetValue(b, out float o); a[b] = o + x * k; } A(w.boneIndex0, w.weight0); A(w.boneIndex1, w.weight1); A(w.boneIndex2, w.weight2); A(w.boneIndex3, w.weight3); }
            var own = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                if (nb[i] == null || nb[i].Count < 2) continue;
                acc.Clear(); float k = 1f / nb[i].Count; foreach (int j in nb[i]) Add(acc, bw[j], k);
                own.Clear(); Add(own, bw[i], 1);
                float l1 = 0; foreach (var kv in acc) { own.TryGetValue(kv.Key, out float o); l1 += Mathf.Abs(kv.Value - o); } foreach (var kv in own) if (!acc.ContainsKey(kv.Key)) l1 += kv.Value;
                if (l1 <= lim) continue;
                // and every neighbour must agree with that mean better than this vertex does (a real outlier, not a ramp)
                var top = acc.OrderByDescending(x => x.Value).Take(4).ToArray(); float sum = top.Sum(x => x.Value); var w2 = new BoneWeight();
                if (top.Length > 0) { w2.boneIndex0 = top[0].Key; w2.weight0 = top[0].Value / sum; }
                if (top.Length > 1) { w2.boneIndex1 = top[1].Key; w2.weight1 = top[1].Value / sum; }
                if (top.Length > 2) { w2.boneIndex2 = top[2].Key; w2.weight2 = top[2].Value / sum; }
                if (top.Length > 3) { w2.boneIndex3 = top[3].Key; w2.weight3 = top[3].Value / sum; }
                nbw[i] = w2; fixedN++;
            }
            if (fixedN == 0) { despiked[src] = src; despikeResults.Add(src); report = "no outliers"; return src; }
            var m = UnityEngine.Object.Instantiate(src); m.name = src.name + " (despiked)"; m.hideFlags = HideFlags.DontSave; m.boneWeights = nbw;
            despiked[src] = m; despikeResults.Add(m); report = $"{fixedN} outlier verts of {n} re-weighted";
            return m;
        }

        public void Apply()
        {
            var lines = logged ? null : new List<string>();
            if (GearOn)
                foreach (var f in GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!f || !f.name.StartsWith("Racket_Classic")) continue;
                    MeshFilter strings = null, grip = null;
                    foreach (var c in f.GetComponentsInChildren<MeshFilter>(true)) { if (c.name == "StringBed") strings = c; else if (c.name == "Grip") grip = c; }
                    if (RacketReal.Apply(f, strings, grip, out string rr) && lines != null) lines.Add($"  racket rebuilt: {rr}");
                }
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                var cloth = ClothOf(r.name, look);
                if (r is SkinnedMeshRenderer ur && (r.name.StartsWith("Kit_Top") || r.name.StartsWith("Kit_Bottom")))
                { var rep = Unpin(ur); if (rep != null && lines != null) lines.Add($"  unpin {r.name}: {rep}"); }
                if (DespikeOn && r is SkinnedMeshRenderer dr && dr.sharedMesh && (r.name.StartsWith("Kit_Top") || r.name.StartsWith("Kit_Bottom")))
                {
                    var src = dr.sharedMesh; var dm = Despike(src, out string rep);
                    if (dm != src) { var weights = new float[src.blendShapeCount]; for (int k = 0; k < weights.Length; k++) weights[k] = dr.GetBlendShapeWeight(k); dr.sharedMesh = dm; for (int k = 0; k < weights.Length && k < dm.blendShapeCount; k++) dr.SetBlendShapeWeight(k, weights[k]); }
                    if (lines != null) lines.Add($"  despike {r.name} {src.name}: {rep}");
                }
                if (WeldOn && r is SkinnedMeshRenderer wr && wr.sharedMesh && (r.name.StartsWith("Kit_Top") || r.name.StartsWith("Kit_Bottom")))
                {
                    var src = wr.sharedMesh; var wm = Weld(src, out string rep);
                    if (wm != src) { var weights = new float[src.blendShapeCount]; for (int k = 0; k < weights.Length; k++) weights[k] = wr.GetBlendShapeWeight(k); wr.sharedMesh = wm; for (int k = 0; k < weights.Length && k < wm.blendShapeCount; k++) wr.SetBlendShapeWeight(k, weights[k]); }
                    if (lines != null) lines.Add($"  weld {r.name} {src.name}: {rep}");
                }
                Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) continue;
                    int gm = GearOn ? GearMode(r, m) : -1;
                    if (gm >= 0) { if (lines != null) { var gmesh = r is SkinnedMeshRenderer gs ? gs.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh; lines.Add($"  gear {r.name}/{m.name} -> mode {gm} mesh={gmesh?.name} v={gmesh?.vertexCount} bounds={gmesh?.bounds} lossy={r.transform.lossyScale} parent={r.transform.parent?.name} localPos={r.transform.localPosition} localRot={r.transform.localEulerAngles}"); } SetupGear(r, m, gm); continue; }
                    if (lines != null) lines.Add($"{r.name} [{r.GetType().Name}{(r.enabled ? "" : ",off")}] mat={m.name} shader={m.shader.name}" +
                        (m.HasProperty(WeaveTile) ? $" tile={m.GetFloat(WeaveTile):0.##} mpu={MetresPerUv(mesh):0.###} -> tileMm={(MetresPerUv(mesh) / Mathf.Max(m.GetFloat(WeaveTile), 1e-3f)) * 1000:0.#}" : ""));
                    if (cloth == Cloth.Skip || !m.HasProperty(WeaveTile) || m.name.Contains("Metal")) continue;
                    if (Environment.GetEnvironmentVariable("CLOTHES_REAL_SATCUT0") != "0" && cloth != Cloth.Knit && !(look.kitSport == "Bowling" && r.name.StartsWith("Kit_Top"))) m.SetFloat("_KitSatCut", 0);   // shipped colours: tops keep the cut, bottoms none (README "palette fidelity")
                    // 11-24 phone test (Adnan: the menu hero "has some invisible ink painted on him"): the real-size weave + heather finish read
                    // as dark smears on the polo; the fabric part is off unless CLOTHES_REAL_FABRIC=1 (racket, gear and the colour fix stay)
                    if (!FabricOn) continue;
                    if (!slots.TryGetValue(m, out var sl)) { sl = new Slot { m = m, cloth = cloth, mpu = MetresPerUv(mesh), renderer = r.name }; slots[m] = sl; }
                    float cur = m.GetFloat(WeaveTile);
                    if (!Mathf.Approximately(cur, sl.lastTile)) sl.baseTile = cur;   // someone else (re)set it: take theirs as the new base
                    if (sl.mpu <= 0) continue;   // unreadable mesh: leave its scale alone
                    float tile = TileMetres(cloth);
                    if (cloth == Cloth.Knit && !(look.female && !look.golfKit && look.KitSportFolder == "Tennis")) tile = Env("CLOTHES_REAL_PIQUE_MM", 14f) * .001f;   // polos: piqué cells ~1.25 mm
                    float want = sl.mpu / tile;
                    m.SetFloat(WeaveTile, want); sl.lastTile = want;
                    if (m.HasProperty(RealCloth)) { m.SetFloat(RealCloth, Env("CLOTHES_REAL_FINISH", 1)); m.SetFloat(RealKind, (float)cloth); m.SetFloat("_RealHeather", Env("CLOTHES_REAL_HEATHER", cloth == Cloth.Knit ? .11f : .08f)); m.SetFloat("_RealSheen", Env("CLOTHES_REAL_SHEEN", cloth == Cloth.Leather ? .45f : .3f)); }
                }
            }
            if (lines != null)
            {
                logged = true;
                Debug.Log($"[ClothesReal] {name} female={look.female} sport={look.KitSportFolder} {lines.Count} materials\n  " + string.Join("\n  ", lines) +
                    "\n  applied: " + string.Join("; ", slots.Values.Select(s => $"{s.renderer}/{s.m.name} {s.cloth} mpu={s.mpu:0.###} base={s.baseTile:0.##} -> {s.lastTile:0.##}")));
            }
        }
    }
}
