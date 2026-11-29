using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using GolfArcade.Majestic;

namespace GolfArcade.Course
{
    /// map-polish meadow 11-24: the realism pass for the procedural Meadow Run holes (1-3) and the golf lesson (its hole 2).
    /// GolfHoleRealism gives them the photo sky (Poly Haven kloofendal_48d_partly_cloudy_puresky, CC0), photo turf and
    /// sand; this adds what an unthemed hole lacks:
    ///   light   a summer late-morning sun from the front right (40 deg up), sky-blue fill, soft ground bounce
    ///   grade   neutral tone map, natural saturation (the old lime green came from the default grade + flat palette)
    ///   land    the hills beyond the rough on GolfMeadowLand: photo grass near the course, a field/hedgerow patchwork
    ///           further out, aerial perspective computed in the shader (no fog)
    /// GOLF_REALISM=0 turns it off with the rest of the pass.
    [DefaultExecutionOrder(10060)]   // after DreamEnvironment and GolfHoleRealism
    public sealed partial class GolfMeadowRealism : MonoBehaviour
    {
        Hole hole;
        /// Aerial perspective (linear): the photo sky's horizon, a touch darker (the air in front of sunlit land).
        static readonly Color Haze = new Color(.43f, .48f, .58f); const float HazeYards = 1600, HazeMax = .62f;
        static readonly int AerialId = Shader.PropertyToID("_GolfAerial"), AerialMaxId = Shader.PropertyToID("_GolfAerialMax");
        Volume volume;
        VolumeProfile profile;
        Material land;
        float yaw;
        static readonly MajesticLook Look = new()
        {
            ToSun = MajesticLook.Dir(62, 40),
            SunColor = new Color(1f, .955f, .88f), SunIntensity = 2.2f, ShadowStrength = .78f,
            AmbientSky = new Color(.50f, .60f, .80f), AmbientEquator = new Color(.60f, .64f, .60f), AmbientGround = new Color(.26f, .28f, .19f),
            Exposure = -.05f, Contrast = 16, Saturation = -6, Temperature = 3, Tint = 1,
            Filter = new Color(1f, .995f, .975f),
            Shadows = new Vector4(.97f, .99f, 1.07f, .0f), Midtones = new Vector4(1f, 1f, .995f, 0), Highlights = new Vector4(1.03f, 1f, .96f, 0),
            BloomThreshold = .95f, BloomIntensity = .35f, BloomScatter = .7f, BloomTint = new Color(1f, .95f, .86f),
            Vignette = .14f,
        };

        public static void Attach(GameObject model, Hole hole)
        {
            if (!model || model.GetComponent<GolfMeadowRealism>()) return;
            var me = model.AddComponent<GolfMeadowRealism>(); me.hole = hole;
            grounds.Remove(hole);
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_BUNKERS") != "0") me.Bunkers();
            me.Collar();
            var tee = HoleView.ToWorld(hole.Tee); var pin = HoleView.ToWorld(hole.Pin); var f = pin - tee; f.y = 0;
            me.yaw = f.sqrMagnitude > 1 ? Quaternion.LookRotation(f).eulerAngles.y : 0;
        }

        void Start()
        {
            var go = new GameObject("Meadow realism grade"); go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 60;
            profile = Look.Grade(); volume.profile = profile;
            Countryside();
            Turf();
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_EDGES") != "0") Ribbons();
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_STONE") != "0") { Walls(); Boulders(); }
            Clubhouse();
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_NATURE") != "0") Nature();   // pass 2: trees, meadow grass, contact shadows, ridges (GolfMeadowNature.cs)
            // the same air over the trees and the course turf (GolfLeafCards / GolfBotanical / GolfGround GolfAerial)
            Shader.SetGlobalVector(AerialId, new Vector4(Haze.r, Haze.g, Haze.b, HazeYards)); Shader.SetGlobalFloat(AerialMaxId, HazeMax);
            Light();
            var lineup = System.Environment.GetEnvironmentVariable("GOLF_REALTREES_LINEUP");   // shared kit review: every species in a row on the fairway
            if (!string.IsNullOrEmpty(lineup))
            {
                var at = new CoursePoint(hole.Tee.X + (hole.Centerline[1].X - hole.Tee.X) * .5, hole.Tee.D + (hole.Centerline[1].D - hole.Tee.D) * .5);
                var o = new Vector3((float)at.X, 0, (float)at.D); var f = new Vector3((float)(hole.Centerline[1].X - hole.Tee.X), 0, (float)(hole.Centerline[1].D - hole.Tee.D));
                GolfRealTreesLineup.Make(transform, o, -f, lineup, (x, z) => (float)HoleView.GroundHeight(new CoursePoint(x, z)));
            }
            var stills = System.Environment.GetEnvironmentVariable("GOLF_MEADOW_STILLS");
            if (!string.IsNullOrEmpty(stills)) gameObject.AddComponent<MeadowStills>().Init(stills, hole);
        }

        /// The hills (GolfMeadowWorld "RESORT_MEADOW_COUNTRYSIDE"): vertex colour = the rough's tone, alpha = how far into
        /// the farmland (0 at the playing area's edge, 1 from ~150 yd beyond it), on GolfMeadowLand.
        void Countryside()
        {
            var shader = Resources.Load<Shader>("Course/Shaders/GolfMeadowLand");
            if (!shader) { Debug.LogWarning("[MeadowRealism] GolfMeadowLand shader missing"); return; }
            land = new Material(shader) { name = "Meadow countryside (photo grass + fields)" };
            var grass = Resources.Load<Texture2D>("MapPolish/Turf004_C");
            if (grass) land.SetTexture("_BaseMap", grass);
            land.SetColor("_HazeColor", Haze); land.SetFloat("_HazeYards", HazeYards); land.SetFloat("_HazeMax", HazeMax);
            double edge = hole.FairwayWidth * .5 + hole.RoughWidth;
            int n = 0;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name != "RESORT_MEADOW_COUNTRYSIDE" || !mf.sharedMesh) continue;
                var mesh = mf.sharedMesh; var v = mesh.vertices; var col = new Color[v.Length];
                var tr = mf.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    var w = tr.TransformPoint(v[i]);
                    float away = (float)hole.DistanceFromCenterline(new CoursePoint(w.x, w.z));
                    float farm = Mathf.SmoothStep(0, 1, Mathf.InverseLerp((float)edge + 45, (float)edge + 190, away));
                    // the rough's photo turf tone (linear), a little drier on the rises
                    var c = Color.Lerp(new Color(.085f, .135f, .035f), new Color(.12f, .15f, .05f), Mathf.Clamp01(w.y / 30f));
                    // pass 2: under the knee-high meadow band (to ~edge+36) the ground is long, seeding grass: warmer, a touch darker
                    float meadowBand = Mathf.InverseLerp((float)edge + 10, (float)edge + 18, away) * (1 - Mathf.InverseLerp((float)edge + 34, (float)edge + 60, away));
                    c = Color.Lerp(c, new Color(.095f, .115f, .032f), meadowBand * .8f);
                    c.a = farm; col[i] = c;
                }
                mesh.colors = col;
                mf.GetComponent<MeshRenderer>().sharedMaterial = land;
                n++;
            }
            Debug.Log($"[MeadowRealism] hole {hole.Number}: {n} countryside meshes on GolfMeadowLand (fields + hedgerows + aerial perspective)");
        }

        /// The photo turf keeps the old palette's average (GolfHoleRealism.PhotoTurf), and the unthemed palette is lime
        /// (fairway measured sRGB ~150,197,94 in the film): bring each cut to real summer turf (~105,145,60 fairway, a
        /// little darker rough, a cooler green) and give the fairway and green soft mowing stripes.
        void Turf()
        {
            var done = new HashSet<Material>(); int n = 0;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !done.Add(m) || m.shader.name != "GolfArcade/GolfGround" || !m.HasProperty("_Surface") || m.IsKeywordEnabled("_GOLF_SAND")) continue;
                    float s = m.GetFloat("_Surface"); if (s > 4.5f) continue;
                    bool rough = s < .5f, fairway = s > .5f && s < 1.5f, green = s > 1.5f && s < 2.5f;
                    var k = rough ? new Color(.50f, .52f, .46f) : green ? new Color(.52f, .55f, .50f) : new Color(.52f, .54f, .46f);
                    var c = m.GetColor("_BaseColor").linear; c = new Color(c.r * k.r, c.g * k.g, c.b * k.b); m.SetColor("_BaseColor", c.gamma);
                    if (m.HasProperty("_Bands")) m.SetFloat("_Bands", fairway ? .055f : green ? .025f : s > 2.5f && s < 3.5f ? .03f : 0);
                    if (m.HasProperty("_StripeWidth") && fairway) m.SetFloat("_StripeWidth", 9f);
                    // stronger broad patches and clumps than the coastal courses: an inland meadow course in summer is never one flat green
                    if (m.HasProperty("_RealTurf") && m.GetFloat("_RealTurf") > .001f) m.SetFloat("_RealTurf", rough ? 1.8f : green ? 1.15f : 1.6f);
                    n++;
                }
            Debug.Log($"[MeadowRealism] hole {hole.Number}: {n} turf materials toned to real summer turf");
        }

        /// The fairway and its first cut are constant-width ribbons with ruler edges. Rebuild their render meshes on a
        /// smoothed centreline (corners cut) whose edges wander slowly (fairway +-1.4 yd, the first cut 1.6-3.6 yd beyond
        /// it), with round ends. Lie and physics still use the hole's own lines (render only, nothing has a collider).
        void Ribbons()
        {
            var pts = new List<Vector2>(); foreach (var c in hole.Centerline) pts.Add(new Vector2((float)c.X, (float)c.D));
            for (int it = 0; it < 4; it++)
            {
                var nx = new List<Vector2> { pts[0] };
                for (int i = 0; i < pts.Count - 1; i++) { nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .25f)); nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .75f)); }
                nx.Add(pts[pts.Count - 1]); pts = nx;
            }
            // resample every yard
            var path = new List<Vector2> { pts[0] }; float carry = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i]; float len = Vector2.Distance(a, b);
                for (float s = 1 - carry; s <= len; s += 1) path.Add(Vector2.Lerp(a, b, s / len));
                carry = (carry + len) % 1;
            }
            if (Vector2.Distance(path[path.Count - 1], pts[pts.Count - 1]) > .1f) path.Add(pts[pts.Count - 1]);
            float half = (float)hole.FairwayWidth * .5f; int seed = hole.Number * 31;
            float Wob(float s, int k, float amp) => (Mathf.PerlinNoise(s * .021f + k * 13.7f + seed, k * 3.1f) - .5f) * 2 * amp + (Mathf.PerlinNoise(s * .07f + k * 5.3f, seed) - .5f) * amp * .5f;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                bool fringe = r.name == "Fairway fringe"; if (!fringe && r.name != "Fairway") continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf) continue;
                var v = new List<Vector3>(); var t = new List<int>();
                float walked = 0; var L = new List<float>(); var R = new List<float>();
                for (int i = 0; i < path.Count; i++)
                {
                    if (i > 0) walked += Vector2.Distance(path[i - 1], path[i]);
                    float l = half + Wob(walked, 1, 1.4f), rr = half + Wob(walked, 2, 1.4f);
                    if (fringe) { l += 1.6f + (Mathf.PerlinNoise(walked * .03f + 7, seed) * 2.0f); rr += 1.6f + (Mathf.PerlinNoise(walked * .03f + 19, seed) * 2.0f); }
                    L.Add(l); R.Add(rr);
                    var d = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized; var right = new Vector2(d.y, -d.x);
                    var pl = path[i] - right * l; var pr = path[i] + right * rr;
                    v.Add(new Vector3(pl.x, 0, pl.y)); v.Add(new Vector3(pr.x, 0, pr.y));
                    if (i > 0) { int a = (i - 1) * 2; t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
                }
                // round ends: half discs behind the tee and beyond the pin
                foreach (int end in new[] { 0, path.Count - 1 })
                {
                    var d = (end == 0 ? path[1] - path[0] : path[end] - path[end - 1]).normalized; if (end == 0) d = -d;
                    var right = new Vector2(d.y, -d.x); float rad = (L[end] + R[end]) * .5f; int c0 = v.Count;
                    v.Add(new Vector3(path[end].x, 0, path[end].y));
                    for (int k = 0; k <= 24; k++)
                    {
                        float a = Mathf.PI * k / 24; var p = path[end] + (right * Mathf.Cos(a) + d * Mathf.Sin(a)) * rad;
                        v.Add(new Vector3(p.x, 0, p.y)); if (k > 0) t.AddRange(new[] { c0, c0 + k, c0 + k + 1 });
                    }
                }
                for (int i = 0; i < t.Count; i += 3)   // every triangle faces up
                {
                    var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                    if (Vector3.Cross(b - a, c - a).y < 0) { int s = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = s; }
                }
                var mesh = new Mesh { name = r.name + " (natural edge)", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
                mf.sharedMesh = mesh;
            }
        }

        // ------------------------------------------------------------------ ground shapes (flat holes have no terrain)
        static readonly Dictionary<Hole, List<Func<CoursePoint, double>>> grounds = new();
        /// A raised shape on a flat procedural hole (bunker lips, the tee): the hole's ground becomes the highest shape
        /// at a point (0 elsewhere), so physics, the ball, the golfer and the camera all stand on what is drawn.
        public static void AddGround(Hole hole, Func<CoursePoint, double> shape)
        {
            if (!grounds.TryGetValue(hole, out var list)) grounds[hole] = list = new List<Func<CoursePoint, double>>();
            list.Add(shape);
            hole.Ground = p => { double h = 0; foreach (var s in list) h = Math.Max(h, s(p)); return h; };
        }

        // ------------------------------------------------------------------ bunkers
        /// The hazard stays the exact flat ellipse (lie, physics in the sand unchanged). Round it: a sand face rising on the
        /// side away from the tee (the face the golfer sees, ~0.6 yd at the back, ~0.1 at the front), a wavy sand line,
        /// a turf lip that crests and rolls down into the grass. Offsets are scaled ellipses (a+s, b+s), so a point's
        /// height can be found again exactly (bisection on s) for Hole.Ground.
        sealed class Bunk { public float cx, cz, a, b, size, p1, p2, p3, gr; public Vector2 away, pin; }
        static float FaceH(Bunk k, float th)
        {
            var n = new Vector2(Mathf.Cos(th) / k.a, Mathf.Sin(th) / k.b).normalized;
            float f = Vector2.Dot(n, k.away);
            float h = Mathf.Lerp(.10f, .62f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.3f, .95f, f)));
            return h * k.size * (1 + .16f * Mathf.Sin(3 * th + k.p1) + .09f * Mathf.Sin(7 * th + k.p2));
        }
        static float SandRun(Bunk k, float th) => FaceH(k, th) * 2.5f + .35f + .45f * (.5f + .5f * Mathf.Sin(5 * th + k.p3));
        static float LipRun(Bunk k, float th) => 1.7f + FaceH(k, th) * 3.4f;
        static float Height(Bunk k, float th, float s)
        {
            if (s <= 0) return 0;
            float h = FaceH(k, th), sf = SandRun(k, th), run = LipRun(k, th);
            if (s <= sf) return .012f + (h - .012f) * Mathf.Pow(s / sf, 1.6f);
            float u = (s - sf) / run; if (u >= 1) return 0;
            float crest = h + .07f * k.size;
            if (u < .18f) return Mathf.Lerp(h, crest, Mathf.Sin(u / .18f * Mathf.PI * .5f));
            return crest * (1 - Mathf.SmoothStep(0, 1, (u - .18f) / .82f));
        }
        static double GroundAt(Bunk k, CoursePoint p)
        {
            float dx = (float)p.X - k.cx, dz = (float)p.D - k.cz;
            if ((dx * dx) / (k.a * k.a) + (dz * dz) / (k.b * k.b) <= 1) return 0;
            const float Max = 8.5f;
            float F(float s) => (dx * dx) / ((k.a + s) * (k.a + s)) + (dz * dz) / ((k.b + s) * (k.b + s)) - 1;
            if (F(Max) > 0) return 0;
            float lo = 0, hi = Max;
            for (int i = 0; i < 20; i++) { float m = (lo + hi) * .5f; if (F(m) > 0) lo = m; else hi = m; }
            float sAt = (lo + hi) * .5f, th = Mathf.Atan2(dz / (k.b + sAt), dx / (k.a + sAt));
            if (Vector2.Distance(new Vector2((float)p.X, (float)p.D), k.pin) < k.gr) return 0;   // the green wins where they meet
            return Height(k, th, sAt);
        }
        void Bunkers()
        {
            Material sand = null, lip = null;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "Bunker" && !sand) sand = r.sharedMaterial;
                if (r.name == "Fairway fringe" && !lip) lip = r.sharedMaterial;
            }
            if (!sand || !lip || hole.Hazards == null) return;
            var tee = new Vector2((float)hole.Tee.X, (float)hole.Tee.D);
            int count = 0, tris = 0;
            foreach (var hz in hole.Hazards)
            {
                if (hz.Kind != HazardKind.Bunker) continue;
                var k = new Bunk { cx = (float)hz.X, cz = (float)hz.Distance, a = (float)hz.Width * .5f, b = (float)hz.Length * .5f };
                var rng = new System.Random(hole.Number * 131 + count * 17);
                k.p1 = (float)rng.NextDouble() * 6.28f; k.p2 = (float)rng.NextDouble() * 6.28f; k.p3 = (float)rng.NextDouble() * 6.28f;
                k.size = Mathf.Clamp(Mathf.Min(k.a, k.b) / 7f, .75f, 1.1f);
                k.away = (new Vector2(k.cx, k.cz) - tee).normalized;
                k.pin = new Vector2((float)hole.Pin.X, (float)hole.Pin.D); k.gr = (float)hole.GreenRadius + .4f;
                const int M = 120, SandRings = 6, LipRings = 9;
                var v = new List<Vector3>(); var sandTris = new List<int>(); var lipTris = new List<int>();
                int per = SandRings + LipRings + 1;
                for (int i = 0; i <= M; i++)
                {
                    float th = i * Mathf.PI * 2 / M, sf = SandRun(k, th), run = LipRun(k, th), c = Mathf.Cos(th), sn = Mathf.Sin(th);
                    for (int j = 0; j < per; j++)
                    {
                        float s = j <= SandRings ? sf * j / SandRings : sf + run * (j - SandRings) / LipRings;
                        float y = j == per - 1 ? -.03f : Height(k, th, s);
                        var at = new Vector3(k.cx + (k.a + s) * c, y, k.cz + (k.b + s) * sn);
                        if (j > 0 && Vector2.Distance(new Vector2(at.x, at.z), k.pin) < k.gr) at.y = -.03f;   // tucked under the green
                        v.Add(at);
                    }
                }
                for (int i = 0; i < M; i++)
                    for (int j = 0; j < per - 1; j++)
                    {
                        int a = i * per + j, b = (i + 1) * per + j;
                        var list = j < SandRings ? sandTris : lipTris;
                        list.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });   // clockwise from above
                    }
                var mesh = new Mesh { name = "Meadow bunker face", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.subMeshCount = 2; mesh.SetTriangles(sandTris, 0); mesh.SetTriangles(lipTris, 1);
                mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
                var go = new GameObject("Meadow bunker face"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { sand, lip };
                mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                var kk = k; AddGround(hole, p => GroundAt(kk, p));
                count++; tris += (sandTris.Count + lipTris.Count) / 3;
            }
            Debug.Log($"[MeadowRealism] hole {hole.Number}: {count} bunkers with faces and turf lips ({tris} triangles), shapes in Hole.Ground");
        }

        /// A first-cut collar round the green (the procedural green is a disc laid straight on the fairway or rough).
        void Collar()
        {
            Material fringe = null; Transform green = null;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                // pass 2: the collar is the fairway's own turf a shade deeper, unstriped (the lighter first cut made a bullseye)
                if (r.name == "Fairway" && !fringe) { fringe = new Material(r.sharedMaterial) { name = "Meadow green collar" }; if (fringe.HasProperty("_Bands")) fringe.SetFloat("_Bands", 0); fringe.SetColor("_BaseColor", fringe.GetColor("_BaseColor") * new Color(.93f, .95f, .93f)); mats.Add(fringe); }
                if (r.name == "Green" && !green) green = r.transform;
            }
            if (!fringe || !green) return;
            const int M = 120; float r0 = (float)hole.GreenRadius - .05f, r1 = (float)hole.GreenRadius + 1.7f;
            var v = new List<Vector3>(); var t = new List<int>(); var c = green.position; c.y = .0105f;
            for (int i = 0; i <= M; i++)
            {
                float th = i * Mathf.PI * 2 / M, w = 1 + .12f * Mathf.Sin(4 * th + 1.3f);
                v.Add(c + new Vector3(Mathf.Cos(th) * r0, 0, Mathf.Sin(th) * r0));
                v.Add(c + new Vector3(Mathf.Cos(th) * (r0 + (r1 - r0) * w), 0, Mathf.Sin(th) * (r0 + (r1 - r0) * w)));
            }
            for (int i = 0; i < M; i++) { int a = i * 2; t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            var mesh = new Mesh { name = "Meadow green collar" }; mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject("Meadow green collar"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = fringe; mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        readonly List<Mesh> meshes = new();
        readonly List<Material> mats = new();

        // ------------------------------------------------------------------ stone (render only, beyond the playable rough)
        /// Photo stone on GolfRock, world triplanar: Poly Haven stacked_stone_wall (desaturated to weathered limestone) for
        /// the walls, rock_boulder_dry for the field boulders (both CC0).
        Material Stone(string key, float repeatsPerYard, Color tint)
        {
            var c = Resources.Load<Texture2D>("MapPolish/" + key + "_C"); var n = Resources.Load<Texture2D>("MapPolish/" + key + "_N");
            var m = new Material(GolfLook.Get("LK_ROCK")) { name = "Meadow " + key, enableInstancing = true };
            if (c) m.SetTexture("_BaseMap", c);
            if (n) { m.SetTexture("_BumpMap", n); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.3f); }
            m.SetFloat("_Rock", 1); m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_WorldUV", 1);
            m.SetFloat("_RockScale", repeatsPerYard); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0); m.SetFloat("_WetFoot", 0);
            m.SetFloat("_HeightStrength", .35f); m.SetFloat("_GeologicalMacro", .25f);
            m.SetFloat("_EmissionEnabled", 0); m.SetFloat("_Smoothness", .08f);
            m.SetColor("_BaseColor", tint);
            mats.Add(m); return m;
        }
        void Emit(string name, List<Vector3> v, List<int> t, Material m)
        {
            if (t.Count == 0) return;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
        }
        static float N3(Vector3 p) => Mathf.PerlinNoise(p.x + p.z * .37f, p.y + p.z * .71f) * .5f + Mathf.PerlinNoise(p.y * 1.3f - p.x * .4f + 17, p.z * 1.1f + 5) * .5f;

        /// Dry-stone field walls on both sides, ~35-50 yd beyond the rough, following the hole and the hills, with gaps
        /// where a gate would be. The section tapers (a batter) to a row of irregular cope stones.
        void Walls()
        {
            var m = Stone("DryStoneWall", .62f, new Color(1f, 1f, 1f));
            var v = new List<Vector3>(); var t = new List<int>();
            double edge = hole.FairwayWidth * .5 + hole.RoughWidth;
            Vector2[] section = { new(-.46f, -.25f), new(-.44f, .15f), new(-.36f, .62f), new(-.27f, .80f), new(-.18f, .95f), new(0, 1.02f), new(.18f, .95f), new(.27f, .80f), new(.36f, .62f), new(.44f, .15f), new(.46f, -.25f) };
            var rng = new System.Random(hole.Number * 977);
            foreach (int side in new[] { -1, 1 })
            {
                double off = edge + (side < 0 ? 34 : 47);
                // the path: the centreline offset sideways, from 45 yd behind the tee to 35 past the pin
                var path = new List<Vector3>();
                var line = hole.Centerline;
                var first = line[0]; var dir0 = new Vector2((float)(line[1].X - first.X), (float)(line[1].D - first.D)).normalized;
                var lastA = line[line.Length - 2]; var lastB = line[line.Length - 1]; var dirN = new Vector2((float)(lastB.X - lastA.X), (float)(lastB.D - lastA.D)).normalized;
                var pts = new List<Vector2> { new Vector2((float)first.X, (float)first.D) - dir0 * 45 };
                foreach (var c in line) pts.Add(new Vector2((float)c.X, (float)c.D));
                pts.Add(new Vector2((float)lastB.X, (float)lastB.D) + dirN * 35);
                for (int i = 1; i < pts.Count; i++)
                {
                    var a = pts[i - 1]; var b = pts[i]; var d = (b - a); float len = d.magnitude; if (len < 1) continue; d /= len;
                    var nrm = new Vector2(-d.y, d.x) * side;
                    for (float s = 0; s < len; s += .6f)
                    {
                        var q = a + d * s + nrm * (float)off;
                        // lazy curves, as a wall laid by hand along a field boundary
                        q += nrm * (Mathf.PerlinNoise(q.x * .012f, q.y * .012f + side * 9) - .5f) * 14f;
                        if (hole.DistanceFromCenterline(new CoursePoint(q.x, q.y)) < off - 8) continue;   // an inner corner loops back
                        path.Add(new Vector3(q.x, 0, q.y));
                    }
                }
                // walk the path, a gap every 90-160 yd
                float walked = 0, nextGap = 60 + (float)rng.NextDouble() * 80; bool open = false; int start = -1;
                for (int i = 0; i < path.Count; i++)
                {
                    if (i > 0) walked += Vector3.Distance(path[i - 1], path[i]);
                    bool gap = walked > nextGap && walked < nextGap + 5;
                    if (walked > nextGap + 5) nextGap = walked + 90 + (float)rng.NextDouble() * 70;
                    if (gap || i == path.Count - 1 || (i > 0 && Vector3.Distance(path[i - 1], path[i]) > 3))
                    { if (open) { Strip(path, start, i, section, v, t); open = false; } continue; }
                    if (!open) { open = true; start = i; }
                }
            }
            Emit("Meadow dry-stone walls", v, t, m);
            Debug.Log($"[MeadowRealism] hole {hole.Number}: dry-stone walls, {t.Count / 3} triangles");
        }
        void Strip(List<Vector3> path, int from, int to, Vector2[] section, List<Vector3> v, List<int> t)
        {
            if (to - from < 2) return;
            int baseIx = v.Count, n = section.Length;
            for (int i = from; i <= to; i++)
            {
                var p = path[i]; var fwd = (path[Mathf.Min(i + 1, to)] - path[Mathf.Max(i - 1, from)]); fwd.y = 0; fwd.Normalize();
                var across = new Vector3(fwd.z, 0, -fwd.x);
                float ground = GolfMeadowWorld.Height(hole, p.x, p.z);
                float h = .95f + (N3(p * .08f) - .5f) * .25f;   // the wall's height wanders a little
                if ((i - from) % 2 == 0) wallFeet.Add((new Vector3(p.x, ground, p.z), across));
                for (int k = 0; k < n; k++)
                {
                    var s = section[k];
                    float top = Mathf.InverseLerp(.6f, 1.02f, s.y);
                    // cope stones: a sharp irregular rhythm along the top; the faces bulge stone by stone
                    float cope = top * (Mathf.PerlinNoise(p.x * 2.1f + p.z * 1.7f, k * .3f) - .5f) * .16f;
                    float bulge = (1 - top) * (Mathf.PerlinNoise(p.x * 1.3f + k, p.z * 1.3f) - .5f) * .07f;
                    v.Add(new Vector3(p.x, ground, p.z) + across * (s.x + Mathf.Sign(s.x) * bulge) + Vector3.up * (s.y * h + cope));
                }
            }
            int rows = to - from;
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < n - 1; k++)
                {
                    int a = baseIx + i * n + k, b = a + n;
                    t.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });   // outward faces (Unity: normal = cross(b-a, c-a))
                }
            // end caps (a fan over the section)
            foreach (int row in new[] { 0, rows })
            {
                int c0 = baseIx + row * n;
                for (int k = 1; k < n - 1; k++) { if (row == 0) t.AddRange(new[] { c0, c0 + k, c0 + k + 1 }); else t.AddRange(new[] { c0, c0 + k + 1, c0 + k }); }
            }
        }

        /// The country club (GolfMeadowWorld bakes the MeadowClub model into one vertex-colour mesh): split it back by its
        /// palette colour and give each part a photo surface - Poly Haven clay_roof_tiles, white_stucco (CC0), the wall
        /// stone, bark-brown timber, dark glass.
        void Clubhouse()
        {
            MeshFilter club = null;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true)) if (mf.name == "RESORT_MEADOW_COUNTRY_CLUB" && mf.sharedMesh) club = mf;
            if (!club) return;
            var src = club.sharedMesh; var col = src.colors; var tri = src.triangles;
            if (col == null || col.Length != src.vertexCount) return;
            // GolfMeadowWorld.ClubColor, linear: roof, glass, trim, wood, stone, walls
            Color[] keys = { new Color(.43f, .18f, .12f).linear, new Color(.09f, .24f, .29f).linear, new Color(.83f, .80f, .68f).linear, new Color(.34f, .22f, .13f).linear, new Color(.46f, .48f, .43f).linear, new Color(.73f, .71f, .60f).linear };
            var groups = new List<int>[keys.Length]; for (int i = 0; i < groups.Length; i++) groups[i] = new List<int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                var c = col[tri[i]]; int best = 0; float bd = 9;
                for (int k = 0; k < keys.Length; k++) { float d = Mathf.Abs(c.r - keys[k].r) + Mathf.Abs(c.g - keys[k].g) + Mathf.Abs(c.b - keys[k].b); if (d < bd) { bd = d; best = k; } }
                groups[best].AddRange(new[] { tri[i], tri[i + 1], tri[i + 2] });
            }
            var mesh = Instantiate(src); mesh.name = "Meadow country club (photo surfaces)"; mesh.subMeshCount = keys.Length;
            for (int k = 0; k < keys.Length; k++) mesh.SetTriangles(groups[k], k);
            meshes.Add(mesh);
            var glass = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Meadow club glass" };
            glass.SetColor("_BaseColor", new Color(.05f, .08f, .09f)); glass.SetFloat("_Smoothness", .88f); glass.SetFloat("_Metallic", .1f); mats.Add(glass);
            var stucco = Stone("ClubStucco", .45f, new Color(1.02f, .98f, .90f));
            var trim = Stone("ClubStucco", .45f, new Color(1.12f, 1.11f, 1.08f));
            var timber = Stone("WildBark", .6f, new Color(.62f, .55f, .50f));
            club.sharedMesh = mesh;
            club.GetComponent<MeshRenderer>().sharedMaterials = new[] { Stone("ClubRoof", .7f, new Color(1.05f, .95f, .92f)), glass, trim, timber, Stone("DryStoneWall", .62f, Color.white), stucco };
            Debug.Log($"[MeadowRealism] country club on photo surfaces: {string.Join(",", System.Array.ConvertAll(groups, g => g.Count / 3))} triangles roof/glass/trim/wood/stone/walls");
        }

        /// Field boulders: a few half-sunk glacial erratics in small groups just beyond the rough and out in the fields.
        void Boulders()
        {
            var m = Stone("FieldBoulder", .55f, new Color(.92f, .92f, .90f));
            var v = new List<Vector3>(); var t = new List<int>();
            var rng = new System.Random(hole.Number * 313 + 7);
            double edge = hole.FairwayWidth * .5 + hole.RoughWidth;
            var line = hole.Centerline; int groups = 0, stones = 0;
            for (int i = 1; i < line.Length; i++)
            {
                var a = line[i - 1]; var b = line[i]; double len = a.DistanceTo(b); if (len < 1) continue;
                double dx = (b.X - a.X) / len, dz = (b.D - a.D) / len;
                for (double s = 25 + rng.NextDouble() * 30; s < len; s += 55 + rng.NextDouble() * 50)
                {
                    int side = rng.NextDouble() < .5 ? -1 : 1; double lat = edge + 7 + rng.NextDouble() * 22;
                    float gx = (float)(a.X + dx * s - dz * side * lat), gz = (float)(a.D + dz * s + dx * side * lat);
                    if (hole.DistanceFromCenterline(new CoursePoint(gx, gz)) < edge + 6) continue;
                    int count = 1 + rng.Next(3); groups++;
                    for (int k = 0; k < count; k++)
                    {
                        float r = .45f + (float)rng.NextDouble() * (k == 0 ? 1.0f : .5f);
                        var at = new Vector3(gx + (float)(rng.NextDouble() - .5) * 4, 0, gz + (float)(rng.NextDouble() - .5) * 4);
                        at.y = GolfMeadowWorld.Height(hole, at.x, at.z);
                        if (InPond(at.x, at.z, 3)) continue;
                        Boulder(at, r, (float)rng.NextDouble() * 360, rng.Next(1000), v, t); stones++; boulderFeet.Add((at, r));
                    }
                }
            }
            Emit("Meadow field boulders", v, t, m);
            Debug.Log($"[MeadowRealism] hole {hole.Number}: {stones} field boulders in {groups} groups");
        }
        static Mesh ico;
        static void Boulder(Vector3 at, float r, float yawDeg, int seed, List<Vector3> v, List<int> t)
        {
            if (!ico) ico = Ico(3);
            var src = ico.vertices; var tri = ico.triangles; int baseIx = v.Count;
            var rot = Quaternion.Euler(0, yawDeg, 0); var o = new Vector3(seed * .37f, seed * .11f, seed * .73f);
            var stretch = new Vector3(1 + (seed % 7) * .06f, .62f + (seed % 5) * .05f, 1 - (seed % 3) * .07f);
            foreach (var p in src)
            {
                float d = 1 + (N3(p * 1.4f + o) - .5f) * .42f + (N3(p * 3.7f + o * 2) - .5f) * .12f;
                // flatter underneath, a few planar fracture faces
                var q = p * d; q.y = q.y < 0 ? q.y * .4f : q.y;
                q = Vector3.Scale(q, stretch) * r;
                v.Add(at + rot * q + Vector3.down * r * .22f);
            }
            foreach (int i in tri) t.Add(baseIx + i);
        }
        static Mesh Ico(int subdiv)
        {
            float g = (1 + Mathf.Sqrt(5)) * .5f;
            var v = new List<Vector3> { new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int s = 0; s < subdiv; s++)
            {
                var mid = new Dictionary<long, int>(); var nf = new List<int>();
                int Mid(int a, int b) { long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (mid.TryGetValue(key, out int ix)) return ix; v.Add(((v[a] + v[b]) * .5f).normalized); mid[key] = v.Count - 1; return v.Count - 1; }
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                f = nf;
            }
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(f, 0); return m;
        }

        void LateUpdate() { Light(); NatureTick(); }

        void Light()
        {
            var sun = RenderSettings.sun;
            if (sun)
            {
                var toSun = Quaternion.Euler(0, yaw, 0) * Look.ToSun;
                sun.transform.rotation = Quaternion.LookRotation(-toSun);
                sun.color = Look.SunColor; sun.intensity = Look.SunIntensity; sun.shadowStrength = Look.ShadowStrength;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Look.AmbientSky; RenderSettings.ambientEquatorColor = Look.AmbientEquator; RenderSettings.ambientGroundColor = Look.AmbientGround;
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector(AerialId, Vector4.zero);
            if (profile) Destroy(profile);
            if (land) Destroy(land);
            foreach (var m in meshes) if (m) Destroy(m);
            foreach (var m in mats) if (m) Destroy(m);
        }
    }

    /// Review stills of a Meadow hole at every distance (GOLF_MEADOW_STILLS=<dir>): tee, turf close-up, rough edge, trees,
    /// high chase view, approach, green, bunker, wall, boulders, far hills (telephoto) and the horizon.
    public sealed class MeadowStills : MonoBehaviour
    {
        string dir; Hole hole; int wait = -1;
        public void Init(string d, Hole h) { dir = d; hole = h; }
        static Vector3 W(CoursePoint p, float up) => new((float)p.X, HoleView.GroundHeight(p) is var g ? (float)g + up : up, (float)p.D);
        CoursePoint Along(double yards)
        {
            var line = hole.Centerline; double left = yards;
            for (int i = 1; i < line.Length; i++) { double d = line[i - 1].DistanceTo(line[i]); if (left <= d) { double t = left / d; return new CoursePoint(line[i - 1].X + (line[i].X - line[i - 1].X) * t, line[i - 1].D + (line[i].D - line[i - 1].D) * t); } left -= d; }
            return line[line.Length - 1];
        }
        CoursePoint Side(CoursePoint at, double ahead, double lateral)
        {
            var b = Along(Mathf.Min((float)hole.Length, (float)(Distance(at) + 1))); var dx = b.X - at.X; var dz = b.D - at.D; var l = System.Math.Sqrt(dx * dx + dz * dz); if (l < 1e-3) { dx = 0; dz = 1; l = 1; }
            dx /= l; dz /= l; return new CoursePoint(at.X + dx * ahead + dz * lateral, at.D + dz * ahead - dx * lateral);
        }
        double Distance(CoursePoint p) { double best = 0, bd = 1e9, walked = 0; var line = hole.Centerline; for (int i = 1; i < line.Length; i++) { double len = line[i - 1].DistanceTo(line[i]); for (double s = 0; s <= len; s += 1) { var q = new CoursePoint(line[i - 1].X + (line[i].X - line[i - 1].X) * s / len, line[i - 1].D + (line[i].D - line[i - 1].D) * s / len); double d = q.DistanceTo(p); if (d < bd) { bd = d; best = walked + s; } } walked += len; } return best; }
        void LateUpdate()
        {
            var main = Camera.main; if (!main) return;
            if (wait < 0) { if ((main.transform.position - HoleView.ToWorld(hole.Tee)).magnitude < 40) wait = 20; return; }
            if (--wait != 0) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Meadow still camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"h{hole.Number}_{name}.jpg"), tex.EncodeToJPG(88));
            }
            double edge = hole.FairwayWidth * .5 + hole.RoughWidth, len = hole.Length;
            var tee = hole.Tee; var pin = hole.Pin; var mid = Along(len * .5);
            Shot("01_tee", W(Side(tee, -9, 0), 3.2f), W(Along(Mathf.Min(150, (float)len * .6f)), 0), 52);
            Shot("02_turf_close", W(Side(tee, 14, 2), 1.5f), W(Side(tee, 19, 2), 0), 55);
            Shot("03_rough_edge", W(Side(mid, 0, hole.FairwayWidth * .5 + 2), 1.6f), W(Side(mid, 10, edge + 25), 1.5f), 55);
            Shot("04_rough_close", W(Side(mid, 0, edge - 6), 1.3f), W(Side(mid, 5, edge - 2), 0), 55);
            Shot("05_trees", W(Side(mid, -10, -(edge - 4)), 1.7f), W(Side(mid, 10, -(edge + 30)), 4f), 55);
            Shot("06_chase_high", W(Side(Along(len * .35), 0, 0), 38), W(pin, 0), 50);
            Shot("07_approach", W(Along(System.Math.Max(0, len - 60)), 1.6f), W(pin, 1), 50);
            Shot("08_green", W(Side(pin, -5, 3), 1.3f), W(Side(pin, 40, -8), 4), 55);
            Shot("09_behind_green", W(Side(pin, 32, 0), 2.5f), W(Along(len * .5), 0), 55);
            foreach (var hz in hole.Hazards) { var c = new CoursePoint(hz.X, hz.Distance); var from = Side(c, -hz.Length * .5 - 9, 4); Shot("10_bunker", W(from, 1.6f), W(c, 0), 55); break; }
            Shot("11_wall", W(Side(mid, 0, -(edge + 26)), 1.6f), W(Side(mid, 12, -(edge + 36)), .6f), 55);
            Shot("12_far_tele", W(tee, 2), W(Side(Along(len), 600, -250), 30), 16);
            Shot("13_horizon", W(Side(mid, 0, 0), 1.7f), W(Side(mid, 0, 900), 40), 60);
            Shot("14_back_to_tee", W(Side(Along(len * .7), 0, 10), 1.8f), W(tee, 3), 55);
            if (GolfMeadowRealism.PondShot is Vector3 pd) { var pc = new CoursePoint(pd.x, pd.z); var mid2 = Along(Distance(pc)); var dir = new Vector3(pd.x - (float)mid2.X, 0, pd.z - (float)mid2.D).normalized; Shot("15_pond", pd - dir * 30 + Vector3.up * 3.4f, pd, 50); }
            if (GolfMeadowRealism.FurnitureShot is Vector3 fu) Shot("16_tee_furniture", fu + (HoleView.ToWorld(tee) - fu).normalized * -6f + Vector3.up * 1.6f + Vector3.Cross(Vector3.up, (HoleView.ToWorld(tee) - fu).normalized) * 3, fu + Vector3.up * .6f, 55);
            if (GolfMeadowRealism.PathShot is Vector3 pa) Shot("17_cart_path", pa + Vector3.up * 1.7f + (HoleView.ToWorld(tee) - pa).normalized * 6, pa + (pa - HoleView.ToWorld(tee)).normalized * 25, 55);
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex); enabled = false;
            Debug.Log("[MeadowStills] written to " + dir);
        }
    }
}
