using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GolfArcade.Majestic;

namespace GolfArcade.Course
{
    /// A raised tee mound (map-polish 11-23): a level, rounded-rectangle platform 1.3 yd above the highest ground under it,
    /// built when the hole is built (before the ball, golfer and camera are placed: they all find the ground by raycast, so
    /// the mound's collider lifts them). One build per course type:
    ///   Cliffside   dressed limestone retaining wall with a capstone lip, stone steps, a flagstone terrace and rope rail
    ///   Wild Isles  a grassy mound with soft slopes, a sand toe ring and stepping slabs set into the back slope
    ///   Magma       a plinth of hexagonal basalt columns (some standing proud of the rim), a glowing lava seam at the toe,
    ///               basalt steps and obsidian markers with ember caps
    /// GOLF_TEE_MOUND=1 turns it on (off by default while it is a prototype).
    public static class GolfTeeMound
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_TEE_MOUND") != "0";   // 11-24 merge: on in the game
        /// 11-23 round 2: clearly raised (was 1.3). 11-24: Wild Isles is a 4.2 yd rock stack, narrower, so its faces show in the tee view.
        public static float Height { get; private set; } = 2.4f;
        static float HalfW = 5.5f, Front = 3.0f, Back = 5.0f, Corner = 2.0f;
        static float HalfD => (Front + Back) * .5f;   // the outline is centred: its back edge is HalfD behind the centre
        /// The built mound's top centre and forward (CameraRig pulls the address camera back over it); null when there is none.
        public static Vector3? TopCentre { get; private set; }
        public static Vector3 Forward { get; private set; }
        public static float TallFrame { get; private set; }   // 0 = keep the old address camera, 1 = frame the drop

        sealed class Ctx
        {
            public Transform root; public Vector3 c, right, fwd; public float y, groundFallback;
            public List<Vector2> outline = new(); public List<Vector2> normal = new();
            public Vector3 W(float x, float z) => c + right * x + fwd * z;
            public Vector3 W(Vector2 p) => W(p.x, p.y);
        }

        public static void Apply(GameObject model, Hole hole)
        {
            if (!Enabled || !model || hole == null) return;
            var kind = MajesticCourses.CourseOf(hole.Number);
            var tee = HoleView.ToWorld(hole.Tee);
            var aim = HoleView.ToWorld(hole.RecommendedTarget(hole.Tee));
            var fwd = aim - tee; fwd.y = 0; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            TopCentre = null;
            bool meadow = hole.Number is >= 1 and <= 3;   // 11-24: Meadow Run / the lesson (procedural, flat)
            if (kind == MajesticCourses.Kind.WildIsles) { Height = 4.2f; HalfW = 4.2f; Front = 2.6f; Back = 4.6f; Corner = 1.6f; TallFrame = 1; }
            else if (meadow) { Height = .55f; HalfW = 5.2f; Front = 3.4f; Back = 5.0f; Corner = 2.6f; TallFrame = 0; }
            else { Height = 2.4f; HalfW = 5.5f; Front = 3.0f; Back = 5.0f; Corner = 2.0f; TallFrame = 0; }
            var x = new Ctx { fwd = fwd, right = right, groundFallback = tee.y };
            x.c = tee + fwd * ((Front - Back) * .5f); x.c.y = tee.y;
            Outline(x);
            float top = Ground(x.c, tee.y);
            foreach (var p in x.outline) top = Mathf.Max(top, Ground(x.W(p), tee.y));
            x.y = top + Height;
            var go = new GameObject("Tee mound (" + kind + ")"); go.transform.SetParent(model.transform, true);
            x.root = go.transform;
            switch (kind)
            {
                case MajesticCourses.Kind.Magma: Magma(x); break;
                case MajesticCourses.Kind.Cliffside: Cliff(x); break;
                case MajesticCourses.Kind.WildIsles: Isle(x); break;
                default: if (meadow) Meadow(x, hole); else Grass(x); break;
            }
            TopCentre = new Vector3(tee.x, x.y, tee.z); Forward = fwd;
            var ahead = new System.Text.StringBuilder();
            foreach (float d in new[] { 4f, 8f, 15f, 25f, 40f, 70f, 110f }) ahead.Append($" {d}yd:{Ground(tee + fwd * d, tee.y) - x.y:F1}");
            Debug.Log($"[TeeMound] ground ahead of the tee relative to its top:{ahead}"); 
            Markers(x, kind);
            var dir = System.Environment.GetEnvironmentVariable("GOLF_TEE_STILLS");
            if (!string.IsNullOrEmpty(dir)) { var st = go.AddComponent<MoundStills>(); st.dir = dir; st.c = x.c; st.c.y = x.y; st.fwd = x.fwd; st.right = x.right; }
            Debug.Log($"[TeeMound] hole {hole.Number} ({kind}): top {x.y:F2} yd, {Height} yd above the highest ground under it");
        }

        // ------------------------------------------------------------------ shape
        static void Outline(Ctx x)
        {
            float cz = (Front + Back) * .5f;   // half depth about the centre
            var centres = new[] { new Vector2(HalfW - Corner, cz - Corner), new Vector2(-(HalfW - Corner), cz - Corner), new Vector2(-(HalfW - Corner), -(cz - Corner)), new Vector2(HalfW - Corner, -(cz - Corner)) };
            for (int k = 0; k < 4; k++)
                for (int s = 0; s <= 10; s++)
                {
                    float a = (k * 90 + s * 9) * Mathf.Deg2Rad;
                    var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    x.outline.Add(centres[k] + n * Corner); x.normal.Add(n);
                }
        }

        static float Ground(Vector3 p, float fallback)
        {
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 60, Vector3.down, 200f))
                if (!h.collider.isTrigger && !h.collider.name.StartsWith("TEE_BOX_MOUND") && h.collider.GetComponent<Rigidbody>() == null) return h.point.y;
            return fallback;
        }

        // ------------------------------------------------------------------ mesh helpers
        sealed class MeshBuild
        {
            public readonly List<Vector3> v = new(); public readonly List<Vector2> uv = new(); public readonly List<List<int>> subs = new();
            public MeshBuild(int submeshes) { for (int i = 0; i < submeshes; i++) subs.Add(new List<int>()); }
            public int V(Vector3 p, Vector2 t) { v.Add(p); uv.Add(t); return v.Count - 1; }
            public void Quad(int s, int a, int b, int c, int d) { subs[s].AddRange(new[] { a, c, b, b, c, d }); }   // a b on top, c d below
            public void Tri(int s, int a, int b, int c) { subs[s].AddRange(new[] { a, b, c }); }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = subs.Count;
                for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
                m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); return m;
            }
        }

        static GameObject Emit(Ctx x, string name, Mesh mesh, Material[] mats, bool collider, bool shadows = true)
        {
            var g = new GameObject(name); g.transform.SetParent(x.root, true);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterials = mats; r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) { var c = new GameObject("TEE_BOX_MOUND"); c.transform.SetParent(g.transform, false); c.AddComponent<MeshCollider>().sharedMesh = mesh; }
            return g;
        }

        /// The level turf top (fan from the centre), inset by `inset` from the outline.
        static void Top(Ctx x, MeshBuild b, int sub, float inset, float lift = 0)
        {
            int centre = b.V(new Vector3(x.c.x, x.y + lift, x.c.z), Vector2.zero);
            int first = b.v.Count;
            for (int i = 0; i < x.outline.Count; i++) { var p = x.W(x.outline[i] - x.normal[i] * inset); p.y = x.y + lift; b.V(p, Vector2.zero); }
            for (int i = 0; i < x.outline.Count; i++) b.Tri(sub, centre, first + (i + 1) % x.outline.Count, first + i);
        }

        /// A skirt from the outline (offset `from`, at height yTop) out by `run` down to the ground (minus `sink`).
        static void Skirt(Ctx x, MeshBuild b, int sub, float from, float run, float yTop, float sink, float uvScale)
        {
            int n = x.outline.Count, first = b.v.Count; float along = 0;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n; var o = x.outline[k]; var nn = x.normal[k];
                var a = x.W(o + nn * from); a.y = yTop;
                var g = x.W(o + nn * (from + run)); g.y = Ground(g, x.groundFallback) - sink;
                if (i > 0) along += Vector3.Distance(a, b.v[b.v.Count - 2]);
                b.V(a, new Vector2(along * uvScale, a.y * uvScale)); b.V(g, new Vector2(along * uvScale, g.y * uvScale));
            }
            for (int i = 0; i < n; i++) { int a = first + i * 2; b.Quad(sub, a, a + 2, a + 1, a + 3); b.Quad(sub, a + 2, a, a + 3, a + 1); }
        }

        /// A flat ring band on the ground from offset r0 to r1 (sand toe, lava seam).
        static void GroundRing(Ctx x, MeshBuild b, int sub, float r0, float r1, float lift)
        {
            int n = x.outline.Count, first = b.v.Count;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n; var o = x.outline[k]; var nn = x.normal[k];
                var a = x.W(o + nn * r0); a.y = Ground(a, x.groundFallback) + lift;
                var g = x.W(o + nn * r1); g.y = Ground(g, x.groundFallback) + lift;
                b.V(a, Vector2.zero); b.V(g, Vector2.zero);
            }
            for (int i = 0; i < n; i++) { int a = first + i * 2; b.Quad(sub, a, a + 2, a + 1, a + 3); }
        }

        // ------------------------------------------------------------------ materials
        static Material Turf(float shade)
        {
            Material fairway = null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials) if (m && m.shader.name == "GolfArcade/GolfGround" && m.name.Contains("Fairway")) { fairway = m; break; }
            var t = fairway ? new Material(fairway) { name = "Tee mound cut" } : Lit("Tee mound cut", new Color(.25f, .45f, .2f), .1f);
            if (fairway)
            {
                t.SetFloat("_FollowCourse", 0); t.SetFloat("_StripeWidth", .9f); t.SetFloat("_Bands", .10f);
                t.SetColor("_BaseColor", t.GetColor("_BaseColor") * new Color(.93f * shade, .97f * shade, .98f * shade));
            }
            return t;
        }
        static Material Rough()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials) if (m && m.shader.name == "GolfArcade/GolfGround" && m.name.Contains("Rough")) return m;
            return Turf(.9f);
        }
        static Material Sand()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials) if (m && m.IsKeywordEnabled("_GOLF_SAND")) return m;
            return Lit("Tee mound sand", new Color(.86f, .78f, .58f), .1f);
        }
        static Material Lit(string name, Color c, float smooth, float metal = 0, Texture tex = null, Vector2? tile = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (tex) { m.SetTexture("_BaseMap", tex); if (tile.HasValue) m.SetTextureScale("_BaseMap", tile.Value); }
            return m;
        }
        static Material Glow(Color c, float strength)
        {
            var m = Lit("Lava seam", c * .3f, .2f);
            m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c * strength); return m;
        }
        static Texture Limestone => Resources.Load<Texture2D>("Course/Resort/ReferenceCliff02_C");

        static GameObject Box(Ctx x, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material m, PrimitiveType type = PrimitiveType.Cube, bool collider = false)
        {
            var g = GameObject.CreatePrimitive(type); g.name = name;
            if (!collider) Object.Destroy(g.GetComponent<Collider>()); else g.GetComponent<Collider>().name = "TEE_BOX_MOUND step";
            g.transform.SetParent(x.root, true); g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m; return g;
        }

        static void Steps(Ctx x, Material m, float width, bool collider, float stepRise = .2f)
        {
            var backN = -x.fwd; var start = x.W(0, -HalfD); var rot = Quaternion.LookRotation(x.fwd);
            float ground = Ground(start + backN * 1.6f, x.groundFallback), rise = x.y - ground;
            int count = Mathf.Max(3, Mathf.CeilToInt(rise / stepRise)); float h = rise / count, depth = .38f;
            for (int k = 0; k < count; k++)
            {
                float topY = x.y - (k + 1) * h + h;   // the k-th step down from the rim
                var p = start + backN * (depth * (k + .5f)); float bottom = Ground(p, ground) - .1f;
                float hh = Mathf.Max(.05f, topY - bottom);
                Box(x, "Tee steps", new Vector3(p.x, bottom + hh * .5f, p.z), rot, new Vector3(width, hh, depth + .02f), m, PrimitiveType.Cube, collider);
            }
        }

        // ------------------------------------------------------------------ Wild Isles: grassy mound
        static void Grass(Ctx x)
        {
            var b = new MeshBuild(3);
            Top(x, b, 0, 0);
            Skirt(x, b, 1, 0, 3.6f, x.y, .03f, .2f);           // a 34-ish degree grass bank
            GroundRing(x, b, 2, 3.55f, 4.4f, .015f);          // a sand toe where the mower stops
            Emit(x, "Tee mound", b.Build("Tee mound grass"), new[] { Turf(1f), Rough(), Sand() }, true, false);
            var slab = Lit("Tee slab", new Color(1.5f, 1.45f, 1.35f), .2f, 0, Limestone, new Vector2(.2f, .2f));
            // stepping slabs set into the back slope
            var rot = Quaternion.LookRotation(x.fwd);
            float foot = Ground(x.W(0, -HalfD - 3.6f), x.groundFallback);
            for (int k = 0; k < 6; k++)
            {
                float f = (k + .6f) / 6.2f;
                var p = x.W(0, -HalfD - 3.6f * f); float y = Mathf.Lerp(x.y, foot, f) + .03f;
                Box(x, "Stepping slab", new Vector3(p.x, y, p.z), rot * Quaternion.Euler(-33, k * 7 - 14, 0), new Vector3(1.1f, .09f, .5f), slab);
            }
        }

        // ------------------------------------------------------------------ Meadow (11-24): a parkland teeing ground
        /// A low, level, closely mown tee (~0.55 yd) whose banks roll down into the rough on a soft S-curve, as on an
        /// inland parkland course. The procedural holes are flat and have no terrain collider (HoleView.GroundHeight is 0),
        /// so the mound's shape is also handed to Hole.Ground: the ball, the golfer and the camera stand on it, and a ball
        /// that comes back onto the bank rolls off it.
        const float MeadowRun = 2.8f;
        static void Meadow(Ctx x, Hole hole)
        {
            var b = new MeshBuild(2);
            Top(x, b, 0, 0);
            // the bank: rows on a smoothstep profile, the top row turned over a little (a mown shoulder, not an edge)
            int n = x.outline.Count, rows = 7, first = b.v.Count;
            float along = 0;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n; var o = x.outline[k]; var nn = x.normal[k];
                for (int r = 0; r <= rows; r++)
                {
                    float t = r / (float)rows;
                    var p = x.W(o + nn * (MeadowRun * t)); float g = Ground(p, x.groundFallback);
                    p.y = Mathf.Lerp(x.y, g - .03f, Mathf.SmoothStep(0, 1, t));
                    if (r == 0 && i > 0) along += Vector3.Distance(p, b.v[first + (i - 1) * (rows + 1)]);
                    b.V(p, new Vector2(along * .2f, t));
                }
            }
            for (int i = 0; i < n; i++)
                for (int r = 0; r < rows; r++) { int a = first + i * (rows + 1) + r, c = first + (i + 1) * (rows + 1) + r; b.Quad(1, a, a + 1, c, c + 1); }
            Emit(x, "Tee mound", b.Build("Tee mound parkland"), new[] { Turf(1f), Bank() }, true, true);
            // the shape as ground: level top, the same smoothstep bank, the flat course beyond
            {
                Vector3 c = x.c, right = x.right, fwd = x.fwd; float top = x.y, hw = HalfW, hd = HalfD, cr = Corner;
                GolfMeadowRealism.AddGround(hole, p =>
                {
                    var d3 = new Vector3((float)p.X, 0, (float)p.D) - c;
                    float u = Mathf.Abs(Vector3.Dot(d3, right)) - (hw - cr), v = Mathf.Abs(Vector3.Dot(d3, fwd)) - (hd - cr);
                    float outside = new Vector2(Mathf.Max(u, 0), Mathf.Max(v, 0)).magnitude + Mathf.Min(Mathf.Max(u, v), 0) - cr;
                    if (outside >= MeadowRun) return 0;
                    if (outside <= 0) return top;
                    return Mathf.Lerp(top, 0, Mathf.SmoothStep(0, 1, outside / MeadowRun));
                });
                Debug.Log($"[TeeMound] Meadow hole {hole.Number}: the tee's shape is the hole's ground (top {top:F2} yd)");
            }
        }
        /// The bank: the rough's turf (longer grass than the tee top), a shade darker where it faces away.
        static Material Bank()
        {
            var m = Turf(.97f); m.name = "Tee mound bank";   // the tee's own turf, unstriped and a shade deeper (a darker rough read as a painted ring)
            if (m.HasProperty("_Bands")) m.SetFloat("_Bands", 0);
            return m;
        }

        // ------------------------------------------------------------------ Wild Isles (11-24): a volcanic rock stack
        /// The outline walked at an even spacing (the corner arcs alone leave long straight edges with no vertices).
        static void Even(Ctx x, float step, List<Vector2> pts, List<Vector2> nrm)
        {
            int n = x.outline.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = x.outline[i], b = x.outline[(i + 1) % n], na = x.normal[i], nb = x.normal[(i + 1) % n];
                int k = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / step));
                for (int j = 0; j < k; j++) { float t = j / (float)k; pts.Add(Vector2.Lerp(a, b, t)); nrm.Add(Vector2.Lerp(na, nb, t).normalized); }
            }
        }

        /// A rough rock face from the rim down past the ground: rows bulge in and out with 3D noise, leaning out a little.
        static void RockFace(Ctx x, MeshBuild b, int sub, float inset, float lean, float sink, float uv)
        {
            var pts = new List<Vector2>(); var nrm = new List<Vector2>(); Even(x, .4f, pts, nrm);
            int n = pts.Count, rows = 9, first = b.v.Count;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n; var o = pts[k]; var nn = nrm[k];
                var g = x.W(o + nn * lean); float ground = Ground(g, x.groundFallback) - sink;
                for (int r = 0; r <= rows; r++)
                {
                    float t = r / (float)rows;   // 0 at the rim, 1 below the ground
                    float y = Mathf.Lerp(x.y - inset, ground, t);
                    var flat = o + nn * (lean * t);
                    var w = x.W(flat); w.y = y;
                    float nz = Mathf.PerlinNoise(w.x * .55f + w.z * .21f, w.y * .7f) * .9f + Mathf.PerlinNoise(w.x * 1.7f - w.z * .9f, w.y * 1.9f + 7) * .45f;
                    float bulge = (nz - .6f) * .85f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 1.1f + .05f));
                    var dn = x.right * nn.x + x.fwd * nn.y; w += dn * bulge;
                    b.V(w, new Vector2(i * .4f * uv, y * uv));
                }
            }
            for (int i = 0; i < n; i++)
                for (int r = 0; r < rows; r++)
                {
                    int a = first + i * (rows + 1) + r, c = first + (i + 1) * (rows + 1) + r;
                    b.Quad(sub, a, c, a + 1, c + 1);
                }
        }

        static Mesh Boulder(int seed)
        {
            var src = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            var m = Object.Instantiate(src); m.name = "Tee boulder"; var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var d = v[i].normalized;
                float f = 1 + (Mathf.PerlinNoise(d.x * 1.6f + seed, d.y * 1.6f + d.z) - .5f) * .7f + (Mathf.PerlinNoise(d.z * 4f + seed, d.x * 4f) - .5f) * .2f;
                v[i] = d * .5f * f; if (v[i].y < -.2f) v[i].y = -.2f;
            }
            m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        static Material RockMat(string name, Color tint)
        {
            var m = Lit(name, tint, .14f, 0, Limestone, new Vector2(1, 1));   // the cliff photo in grey; the Wild Isles rock relief
            var nm = Resources.Load<Texture2D>("MapPolish/WildRock_N");
            if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1.4f); m.EnableKeyword("_NORMALMAP"); }
            return m;
        }

        static void Isle(Ctx x)
        {
            var rock = RockMat("Tee basalt face", new Color(.78f, .80f, .84f));
            var rim = Lit("Tee rim stone", new Color(1.6f, 1.55f, 1.45f), .2f, 0, Limestone, new Vector2(.5f, .5f));
            var b = new MeshBuild(3);
            Top(x, b, 0, .3f);
            // a pale weathered rim of rock round the turf: the edge, and so the height, reads from the tee camera
            int n0 = x.outline.Count, lipFirst = b.v.Count;
            for (int i = 0; i <= n0; i++)
            {
                int k = i % n0; var o = x.outline[k]; var nn = x.normal[k];
                var a = x.W(o - nn * .3f); a.y = x.y + .02f; var c = x.W(o + nn * .12f); c.y = x.y + .07f;
                b.V(a, new Vector2(i * .3f, 0)); b.V(c, new Vector2(i * .3f, .3f));
            }
            for (int i = 0; i < n0; i++) { int a = lipFirst + i * 2; b.Quad(1, a, a + 2, a + 1, a + 3); b.Quad(1, a + 2, a, a + 3, a + 1); }
            RockFace(x, b, 2, -.07f, 2.0f, .6f, .33f);   // leans out 2 yd to its foot: from the raised tee camera both faces show
            Emit(x, "Tee mound", b.Build("Tee mound isle"), new[] { Turf(1f), rim, rock }, true);
            // boulders heaped at the foot, bigger at the back corners
            var rng = new System.Random(14); float R01() => (float)rng.NextDouble();
            var boulderRock = RockMat("Tee boulder", new Color(.72f, .74f, .78f));
            var pts = new List<Vector2>(); var nrm = new List<Vector2>(); Even(x, 1.1f, pts, nrm);
            for (int i = 0; i < pts.Count; i++)
            {
                if (R01() < .35f) continue;
                var q = pts[i] + nrm[i] * (2.1f + R01() * 1.3f); var p = x.W(q); p.y = Ground(p, x.groundFallback) - .1f;
                if (q.y < -HalfD && Mathf.Abs(q.x) < 1.6f) continue;   // keep the steps clear
                float s = .6f + R01() * 1.3f; if (q.y < -HalfD) s *= 1.3f;
                var g = new GameObject("Tee boulder"); g.transform.SetParent(x.root, true);
                g.transform.SetPositionAndRotation(p, Quaternion.Euler(R01() * 20 - 10, R01() * 360, R01() * 20 - 10));
                g.transform.localScale = new Vector3(s * (1 + R01() * .6f), s * (.55f + R01() * .5f), s * (1 + R01() * .4f));
                g.AddComponent<MeshFilter>().sharedMesh = Boulder(i);
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = boulderRock;
            }
            // jungle undergrowth at the foot: photo leaf clumps (the same leaf cards as the trees)
            var leafTex = Resources.Load<Texture2D>("MapPolish/LeafCards_C"); var leafShader = Resources.Load<Shader>("Course/Shaders/GolfLeafCards");
            if (leafTex && leafShader)
            {
                var leaf = new Material(leafShader) { name = "Tee undergrowth" }; leaf.SetTexture("_BaseMap", leafTex);
                var lb = new List<Vector3>(); var ln = new List<Vector3>(); var lu = new List<Vector2>(); var lc = new List<Color>(); var li = new List<int>();
                for (int i = 0; i < pts.Count; i++)
                {
                    if (R01() < .3f) continue;
                    var basePt = x.W(pts[i] + nrm[i] * (2.0f + R01() * 1.6f)); basePt.y = Ground(basePt, x.groundFallback);
                    float size = .9f + R01() * .9f; var tint = Color.Lerp(new Color(.85f, .95f, .8f), new Color(1.05f, 1f, .85f), R01()); tint.a = .4f;
                    for (int k = 0; k < 7; k++)
                    {
                        var dir = new Vector3(R01() * 2 - 1, .4f + R01() * .9f, R01() * 2 - 1).normalized;
                        var at = basePt + dir * size * .45f + Vector3.up * size * .25f;
                        var face = (dir + new Vector3(R01() - .5f, 0, R01() - .5f)).normalized;
                        var side = Vector3.Cross(face, Vector3.up).normalized; if (side.sqrMagnitude < .01f) side = x.right;
                        var up = Vector3.Cross(side, face); float h = size * (.4f + R01() * .25f);
                        int bi = lb.Count; int cell = rng.Next(4); float ou = (cell & 1) * .5f, ov = (cell >> 1) * .5f;
                        lb.Add(at - side * h - up * h); lb.Add(at + side * h - up * h); lb.Add(at + side * h + up * h); lb.Add(at - side * h + up * h);
                        lu.Add(new Vector2(ou, ov)); lu.Add(new Vector2(ou + .5f, ov)); lu.Add(new Vector2(ou + .5f, ov + .5f)); lu.Add(new Vector2(ou, ov + .5f));
                        var light = (dir + Vector3.up * .5f).normalized; var sh = tint * Mathf.Lerp(.7f, 1.05f, dir.y);
                        for (int q = 0; q < 4; q++) { ln.Add(light); lc.Add(sh); }
                        li.AddRange(new[] { bi, bi + 1, bi + 2, bi, bi + 2, bi + 3 });
                    }
                }
                var mesh = new Mesh { name = "Tee undergrowth", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(lb); mesh.SetNormals(ln); mesh.SetUVs(0, lu); mesh.SetColors(lc); mesh.SetTriangles(li, 0); mesh.RecalculateBounds();
                var ug = new GameObject("Tee undergrowth"); ug.transform.SetParent(x.root, true);
                ug.AddComponent<MeshFilter>().sharedMesh = mesh; ug.AddComponent<MeshRenderer>().sharedMaterial = leaf;
            }
        }

        // ------------------------------------------------------------------ Cliffside: limestone retaining wall
        static void Cliff(Ctx x)
        {
            var b = new MeshBuild(3);
            Top(x, b, 0, .3f);                                // turf inside the capstones
            Skirt(x, b, 1, .25f, .18f, x.y + .05f, .15f, .55f);   // the wall: near vertical, dressed limestone
            // capstone lip: a flat ring from inside the wall to a slight overhang
            int n = x.outline.Count, first = b.v.Count;
            for (int i = 0; i <= n; i++)
            {
                int k = i % n; var o = x.outline[k]; var nn = x.normal[k];
                var a = x.W(o - nn * .3f); a.y = x.y + .06f; var c = x.W(o + nn * .3f); c.y = x.y + .06f;
                b.V(a, new Vector2(i * .5f, 0)); b.V(c, new Vector2(i * .5f, .6f));
            }
            for (int i = 0; i < n; i++) { int a = first + i * 2; b.Quad(2, a, a + 2, a + 1, a + 3); }
            var wall = Lit("Tee wall limestone", new Color(1.55f, 1.5f, 1.4f), .18f, 0, Limestone, new Vector2(1f, 1f));
            var cap = Lit("Tee capstone", new Color(1.95f, 1.9f, 1.8f), .25f, 0, Limestone, new Vector2(1f, 1f));
            Emit(x, "Tee mound", b.Build("Tee mound wall"), new[] { Turf(1f), wall, cap }, true);
            Steps(x, cap, 1.8f, true);
            // flagstone terrace behind the steps and a timber post-and-rope rail round it
            var rng = new System.Random(5); float R01() => (float)rng.NextDouble();
            var rot = Quaternion.LookRotation(x.fwd);
            for (int row = 0; row < 3; row++)
                for (float sx = -3.5f + (row % 2) * .5f; sx < 3.5f; sx += 1.0f)
                {
                    var p = x.W(sx + .5f, -HalfD - 5.4f - row * .66f); p.y = Ground(p, x.groundFallback) + .03f;
                    Box(x, "Terrace flagstone", p, rot * Quaternion.Euler(R01() - .5f, R01() * 2 - 1, R01() - .5f), new Vector3(.95f, .07f, .61f), cap);
                }
            var timber = Lit("Rail timber", new Color(.34f, .25f, .17f), .22f);
            var rope = Lit("Rail rope", new Color(.70f, .62f, .47f), .1f);
            Vector3 prev = default;
            for (int k = 0; k < 5; k++)
            {
                float sx = -4.4f + k * 2.2f; var p = x.W(sx, -HalfD - 7.6f); float y = Ground(p, x.groundFallback);
                Box(x, "Rail post", new Vector3(p.x, y + .45f, p.z), rot, new Vector3(.12f, .9f, .12f), timber);
                var top = new Vector3(p.x, y + .82f, p.z);
                if (k > 0) foreach (float drop in new[] { 0f, .36f })
                    {
                        var a = prev - Vector3.up * drop; var c = top - Vector3.up * drop; var m = (a + c) * .5f - Vector3.up * .06f;
                        foreach (var (u, w) in new[] { (a, m), (m, c) })
                            Box(x, "Rail rope", (u + w) * .5f, Quaternion.FromToRotation(Vector3.up, (w - u).normalized), new Vector3(.035f, (w - u).magnitude * .5f, .035f), rope, PrimitiveType.Cylinder);
                    }
                prev = top;
            }
        }

        // ------------------------------------------------------------------ Magma: basalt columns and a lava seam
        static Mesh hexPrism;
        static Mesh HexPrism()
        {
            if (hexPrism) return hexPrism;
            var b = new MeshBuild(1);
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * 60 * Mathf.Deg2Rad, a1 = (i + 1) * 60 * Mathf.Deg2Rad;
                var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                int t0 = b.V(p0 + Vector3.up, new Vector2(i / 6f, 1)), t1 = b.V(p1 + Vector3.up, new Vector2((i + 1) / 6f, 1));
                int u0 = b.V(p0, new Vector2(i / 6f, 0)), u1 = b.V(p1, new Vector2((i + 1) / 6f, 0));
                b.Quad(0, t0, t1, u0, u1);
                int c = b.V(Vector3.up, new Vector2(.5f, .5f)), e0 = b.V(p0 + Vector3.up, new Vector2(.5f + p0.x * .5f, .5f + p0.z * .5f)), e1 = b.V(p1 + Vector3.up, new Vector2(.5f + p1.x * .5f, .5f + p1.z * .5f));
                b.Tri(0, c, e1, e0);
            }
            return hexPrism = b.Build("Basalt column");
        }

        static void Magma(Ctx x)
        {
            bool real = GolfHoleRealism.Enabled;   // 11-24: photo basalt, embers instead of a lit grid
            var basalt = real ? RockMat("Tee basalt", new Color(.30f, .30f, .33f)) : Lit("Tee basalt", new Color(.10f, .095f, .09f), .42f);
            var basaltTop = real ? RockMat("Tee basalt cap", new Color(.40f, .40f, .43f)) : Lit("Tee basalt cap", new Color(.16f, .15f, .14f), .3f);
            var cut = real ? RockMat("Tee basalt cut", new Color(.42f, .42f, .45f)) : Lit("Tee basalt cut", new Color(.13f, .12f, .115f), .55f);    // the polished faces players stand on
            var cut2 = real ? RockMat("Tee basalt cut dark", new Color(.34f, .34f, .37f)) : Lit("Tee basalt cut dark", new Color(.085f, .08f, .078f), .5f);
            // magma2: a cut basalt pavement has dark joints, not molten ones (the glowing grid read as a game tile)
            bool dark = real && System.Environment.GetEnvironmentVariable("GOLF_MAGMA_TEE_GLOW") != "1";
            var magma = dark ? Lit("Tee basalt joints", new Color(.022f, .02f, .02f), .15f) : real ? Glow(new Color(1f, .20f, .03f), .7f) : Glow(new Color(1f, .30f, .05f), 4.5f);
            var cut3 = dark ? RockMat("Tee basalt cut worn", new Color(.38f, .37f, .38f)) : cut; var cut4 = dark ? RockMat("Tee basalt cut rust", new Color(.40f, .35f, .33f)) : cut2;
            var b = new MeshBuild(2);
            Top(x, b, 0, .2f, -.09f);                           // a molten bed under the cut stones: it shows in the seams
            Skirt(x, b, 1, -.2f, .05f, x.y - .02f, .3f, .3f);   // a hidden core wall under the rim columns
            GroundRing(x, b, 1, .55f, 1.0f, .01f);              // black ash apron
            Emit(x, "Tee mound", b.Build("Tee mound basalt"), new[] { magma, basalt }, false);
            // the walking surface's collider: a flat top just at the stones' height, with sides
            var c = new MeshBuild(1); Top(x, c, 0, 0, .012f); Skirt(x, c, 0, 0, .05f, x.y + .012f, .3f, 1f);
            var colGo = new GameObject("TEE_BOX_MOUND"); colGo.transform.SetParent(x.root, true); colGo.AddComponent<MeshCollider>().sharedMesh = c.Build("Tee mound basalt collider");
            var seam = new MeshBuild(1); GroundRing(x, seam, 0, 1.0f, 1.22f, .02f);
            Emit(x, "Tee mound lava seam", seam.Build("Tee mound lava seam"), new[] { dark ? Lit("Tee mound ash toe", new Color(.05f, .047f, .046f), .1f) : real ? Glow(new Color(1f, .25f, .04f), 2.2f) : Glow(new Color(1f, .35f, .08f), 5f) }, false, false);
            var rng = new System.Random(10); float R01() => (float)rng.NextDouble();
            var prism = HexPrism();
            // the floor: cut hexagonal column tops, hairline seams of magma between them
            const float r = .5f; float dx = 1.5f * r, dz = Mathf.Sqrt(3) * r;
            for (int ix = -12; ix <= 12; ix++)
                for (int iz = -8; iz <= 8; iz++)
                {
                    var q = new Vector2(ix * dx, iz * dz + ((ix & 1) != 0 ? dz * .5f : 0));
                    float ex = Mathf.Max(Mathf.Abs(q.x) - (HalfW - Corner), 0), ez = Mathf.Max(Mathf.Abs(q.y) - (HalfD - Corner), 0);
                    if (Mathf.Sqrt(ex * ex + ez * ez) > Corner - .45f) continue;
                    var p = x.W(q); float topY = x.y + R01() * (dark ? .035f : .02f), bottom = x.y - .5f;
                    var g = new GameObject("Basalt floor"); g.transform.SetParent(x.root, true);
                    g.transform.SetPositionAndRotation(new Vector3(p.x, bottom, p.z), Quaternion.LookRotation(x.fwd));
                    g.transform.localScale = new Vector3(r * (real ? .975f : .93f), topY - bottom, r * (real ? .975f : .93f));
                    g.AddComponent<MeshFilter>().sharedMesh = prism;
                    float pick = R01(); g.AddComponent<MeshRenderer>().sharedMaterial = pick < .35f ? cut : pick < .65f ? cut2 : pick < .88f ? cut3 : cut4;
                }
            // the rim: columns shoulder to shoulder, uneven heights; a few stand proud at the back corners
            int n = x.outline.Count; float walked = 0;
            for (int i = 0; i < n; i++)
            {
                var o = x.outline[i]; var nn = x.normal[i]; var o1 = x.outline[(i + 1) % n];
                float seg = (o1 - o).magnitude;
                for (float t = (walked > 0 ? .78f - walked : 0); t < seg; t += .78f)
                {
                    var q = Vector2.Lerp(o, o1, t / seg) + nn * .22f; var p = x.W(q);
                    float ground = Ground(p, x.groundFallback) - .3f;
                    bool backCorner = q.y < -HalfD + Corner && Mathf.Abs(q.x) > HalfW - Corner - .5f;
                    float proud = backCorner && R01() < .6f ? .5f + R01() * 1.1f : R01() * .18f + .02f;
                    float h = x.y + proud - ground;
                    var g = new GameObject("Basalt column"); g.transform.SetParent(x.root, true);
                    g.transform.SetPositionAndRotation(new Vector3(p.x, ground, p.z), Quaternion.Euler(0, R01() * 60, 0));
                    float rr = .42f + R01() * .08f; g.transform.localScale = new Vector3(rr, h, rr);
                    g.AddComponent<MeshFilter>().sharedMesh = prism;
                    g.AddComponent<MeshRenderer>().sharedMaterial = proud > .3f ? basalt : basaltTop;
                }
                walked = (seg + walked) % .78f;
            }
            Steps(x, basaltTop, 1.6f, true);
        }

        // ------------------------------------------------------------------ markers on the top
        static void Markers(Ctx x, MajesticCourses.Kind kind)
        {
            Material body, cap; Vector3 size;
            if (kind == MajesticCourses.Kind.Magma) { body = Lit("Tee marker obsidian", new Color(.05f, .05f, .06f), .85f); cap = Glow(new Color(1f, .42f, .1f), 3f); size = new Vector3(.2f, .16f, .2f); }
            else { body = Lit("Tee marker limestone", new Color(1.9f, 1.85f, 1.75f), .2f, 0, Limestone, new Vector2(.12f, .12f)); cap = Lit("Tee marker brass", new Color(.86f, .66f, .34f), .55f, .35f); size = new Vector3(.22f, .13f, .22f); }
            var rot = Quaternion.LookRotation(x.fwd);
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != "Tee marker L" && t.name != "Tee marker R") continue;
                var flat = t.position - x.c; flat.y = 0; if (flat.magnitude > 12f || !t.gameObject.activeSelf) continue;
                var mk = t.gameObject;
                var p = mk.transform.position;
                foreach (var mr in mk.GetComponentsInChildren<Renderer>(true)) mr.enabled = false;   // HoleView.ShowTeeMarkers re-activates the object each shot
                Box(x, "Tee marker", new Vector3(p.x, x.y + size.y * .5f, p.z), rot * Quaternion.Euler(0, 8, 0), size, body);
                Box(x, "Tee marker cap", new Vector3(p.x, x.y + size.y + .003f, p.z), rot, new Vector3(size.x * .6f, .006f, size.z * .6f), cap, PrimitiveType.Cylinder);
            }
        }
    }

    /// Two close views of the mound for review (GOLF_TEE_STILLS=<dir>): three-quarter from the side, and low from behind.
    public sealed class MoundStills : MonoBehaviour
    {
        public string dir; public Vector3 c, fwd, right; int wait = -1;
        void LateUpdate()
        {
            var main = Camera.main; if (!main) return;
            if (wait < 0) { if ((main.transform.position - c).magnitude < 40) wait = 10; return; }
            if (--wait != 0) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Mound still camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
            }
            Shot("mound_side", c + right * 15f - fwd * 6f + Vector3.up * 2.2f, c - Vector3.up * .6f, 50);
            Shot("mound_back", c - fwd * 16f - right * 5f + Vector3.up * 1.6f, c - Vector3.up * .3f, 48);
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex); enabled = false;
            Debug.Log("[TeeMound] stills written to " + dir);
        }
    }
}
