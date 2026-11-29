using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish meadow pass 2 (11-24): depth at every distance on Meadow Run / the lesson (GOLF_MEADOW_NATURE=0 = off).
    ///   trees    branching deciduous trees (trunk, limbs, twigs on the bark scan) whose crowns are clumps of photo leaf
    ///            cards at the branch ends, so silhouettes have lobes, gaps and low limbs: oak, lime and field-maple shapes,
    ///            replacing the kit OAK lollipops; hedgerow trees and copses out on the farmland (cheaper far versions)
    ///   grass    photo grass tufts in the rough (short, sparse, folded away round the ball) and a knee-high meadow with
    ///            dandelions, daisies and knapweed beyond the playable edge (GolfMeadowGrass: wind, distance thinning)
    ///   shadows  soft multiply decals (GolfMeadowAO) under crowns, round trunk bases and boulders, along the wall feet
    ///   distance three ridge lines (to ~3.8 km or the camera's far plane) on the land shader, deep in the aerial haze
    ///   wind     _GolfWind every frame (gusting), so leaves, crowns and grass move
    /// Leaf cards: ambientCG LeafSet024/005 (LeafCards_C). Grass atlas: Poly Haven grass_medium_01/02 + dandelion_01 (CC0),
    /// composed by work/map-polish-1123/meadow/tools/grass_atlas.py into MapPolish/MeadowGrass_C.
    public sealed partial class GolfMeadowRealism
    {
        struct TreeSpot { public Vector3 p; public float h, r; public bool far; }
        static readonly Dictionary<int, List<TreeSpot>> treeSpots = new();
        public static void BeginTrees(int hole) => treeSpots[hole] = new List<TreeSpot>();
        public static void RecordTree(int hole, Vector3 p, float h, float r)
        {
            if (!treeSpots.TryGetValue(hole, out var l)) treeSpots[hole] = l = new List<TreeSpot>();
            l.Add(new TreeSpot { p = p, h = h, r = r });
        }

        readonly List<(Vector3 p, Vector3 across)> wallFeet = new();
        readonly List<(Vector3 at, float r)> boulderFeet = new();
        readonly List<(Vector3 c, float r, float s)> aoSpots = new();
        Transform ball; float nextBallLook;
        int grassTufts, aoQuads, ridgeTris;
        static readonly int WindId = Shader.PropertyToID("_GolfWind"), BallId = Shader.PropertyToID("_MeadowBall");

        sealed class Cell
        {
            public readonly List<Vector3> v = new(), n = new(), uv2 = new();
            public readonly List<Vector2> uv = new(), uv3 = new();
            public readonly List<Color> c = new();
            public readonly List<int> t = new();
        }
        readonly Dictionary<Vector2Int, Cell> grass = new();
        static Cell At(Dictionary<Vector2Int, Cell> d, Vector3 p, float size)
        {
            var k = new Vector2Int(Mathf.FloorToInt(p.x / size), Mathf.FloorToInt(p.z / size));
            if (!d.TryGetValue(k, out var c)) d[k] = c = new Cell();
            return c;
        }

        void Nature()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var rng = new System.Random(hole.Number * 7717 + 3);
            // trees: the shared kit (GolfRealTrees.cs, work/map-polish-1123/shared/realtrees): oak / lime / field maple here
            var kit = new GolfRealTrees(hole.Number * 7717 + 3) { Ground = (x, z) => GolfMeadowWorld.Height(hole, x, z), Name = "Meadow trees" };
            if (treeSpots.TryGetValue(hole.Number, out var spots))
            {
                foreach (var s in Naturalize(spots, rng)) kit.Plant(Broadleaf(rng, s.far), s.p, s.h, 0, rng.Next(), s.far);
                treeSpots.Remove(hole.Number);
            }
            Farmland(rng, kit);
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_PATH") != "0") CartPath();
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_FURNITURE") != "0") TeeFurniture();
            Grass(rng);
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_POND") != "0") Pond(rng);
            MeadowGround();
            ContactShadows();
            Ridges();
            // meshes
            kit.Build(transform);
            var grassMat = new Material(Resources.Load<Shader>("Course/Shaders/GolfMeadowGrass")) { name = "Meadow grass" };
            grassMat.SetTexture("_BaseMap", Resources.Load<Texture2D>("MapPolish/MeadowGrass_C")); mats.Add(grassMat);
            foreach (var c in grass.Values) Build("Meadow grass", c, grassMat, false, true);
            Debug.Log($"[MeadowNature] hole {hole.Number}: trees (kit) {kit.Summary()} {grassTufts} grass tufts ({grassTufts * 4} tris), {aoQuads} contact-shadow quads, ridges {ridgeTris} tris, built in {watch.ElapsedMilliseconds} ms");
        }

        void Build(string name, Cell c, Material m, bool shadows, bool keepNormals)
        {
            if (c.t.Count == 0) return;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(c.v); if (c.uv.Count == c.v.Count) mesh.SetUVs(0, c.uv); if (c.uv2.Count == c.v.Count) mesh.SetUVs(1, c.uv2);
            if (c.c.Count == c.v.Count) mesh.SetColors(c.c);
            if (c.uv3.Count == c.v.Count) mesh.SetUVs(2, c.uv3);
            mesh.SetTriangles(c.t, 0);
            if (keepNormals && c.n.Count == c.v.Count) mesh.SetNormals(c.n); else mesh.RecalculateNormals();
            mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
        }

        void NatureTick()
        {
            // (the wind itself, _GolfWind, is the game's: GolfWindSway follows the hole's real wind every frame)
            if (!ball && Time.unscaledTime > nextBallLook) { nextBallLook = Time.unscaledTime + 1; var b = GameObject.Find("Ball"); if (b) ball = b.transform; }
            Shader.SetGlobalVector(BallId, ball && ball.gameObject.activeInHierarchy ? new Vector4(ball.position.x, ball.position.y, ball.position.z, 1.1f) : Vector4.zero);
            // the pond reflects the same photo sky, turned as the skybox is turned (GolfHoleRealism.Point)
            if (pondMat && RenderSettings.skybox && RenderSettings.skybox.HasProperty("_Rotation")) pondMat.SetFloat("_SkyRotation", RenderSettings.skybox.GetFloat("_Rotation"));
        }

        // ------------------------------------------------------------------ farmland trees (same fields as GolfMeadowLand)
        static float Fr(float x) => x - Mathf.Floor(x);
        static float H2(Vector2 p) { p = new Vector2(Fr(p.x * .1031f), Fr(p.y * .1030f)); float d = Vector2.Dot(p, new Vector2(p.y, p.x) + Vector2.one * 33.33f); p += Vector2.one * d; return Fr((p.x + p.y) * p.x); }
        static Vector2 H22(Vector2 p)
        {
            var q = new Vector3(Fr(p.x * .1031f), Fr(p.y * .1030f), Fr(p.x * .0973f));
            float d = Vector3.Dot(q, new Vector3(q.y, q.z, q.x) + Vector3.one * 33.33f); q += Vector3.one * d;
            return new Vector2(Fr((q.x + q.y) * q.z), Fr((q.x + q.z) * q.y));
        }
        /// Distance (yd) to the nearest field boundary, as GolfMeadowLand draws its hedgerows (field size 120 yd).
        static float HedgeDistance(Vector2 w)
        {
            const float Size = 120; var g = w / Size; var gi = new Vector2(Mathf.Floor(g.x), Mathf.Floor(g.y)); var gf = g - gi;
            float d1 = 9; Vector2 m1 = Vector2.zero;
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                { var o = new Vector2(x, y); var sd = o + Vector2.one * .15f + .7f * H22(gi + o); var r = sd - gf; float d = Vector2.Dot(r, r); if (d < d1) { d1 = d; m1 = r; } }
            float edge = 9;
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++)
                { var o = new Vector2(x, y); var sd = o + Vector2.one * .15f + .7f * H22(gi + o); var r = sd - gf; var dd = r - m1; if (dd.sqrMagnitude > 1e-5f) edge = Mathf.Min(edge, Vector2.Dot(.5f * (m1 + r), dd.normalized)); }
            return edge * Size;
        }
        static RealTree Broadleaf(System.Random rng, bool far) { float r = (float)rng.NextDouble(); return far ? (r < .6f ? RealTree.Oak : RealTree.Lime) : r < .5f ? RealTree.Oak : r < .8f ? RealTree.Lime : RealTree.FieldMaple; }
        void Farmland(System.Random rng, GolfRealTrees kit)
        {
            float R() => (float)rng.NextDouble();
            double edge = hole.FairwayWidth * .5 + hole.RoughWidth;
            float minX = 1e9f, maxX = -1e9f, maxZ = 0; foreach (var c in hole.Centerline) { minX = Mathf.Min(minX, (float)c.X); maxX = Mathf.Max(maxX, (float)c.X); maxZ = Mathf.Max(maxZ, (float)c.D); }
            var club = ClubSpot();
            var picks = new List<(float d, Vector3 p, float h)>();
            for (float z = -400; z < maxZ + 650; z += 7)
                for (float x = minX - 650; x < maxX + 650; x += 7)
                {
                    float jx = x + (R() - .5f) * 5, jz = z + (R() - .5f) * 5; var w = new Vector2(jx, jz);
                    float away = (float)hole.DistanceFromCenterline(new CoursePoint(jx, jz));
                    if (away < edge + 80 || away > 760) continue;
                    if (club.HasValue && Vector2.Distance(w, club.Value) < 45) continue;
                    bool hedge = HedgeDistance(w) < 2.6f && Mathf.PerlinNoise(jx / 40f + 2, jz / 40f) > .18f && R() < .16f;
                    bool copse = Mathf.PerlinNoise(jx * .0075f + 41, jz * .0075f + 13) > .70f && R() < .55f;
                    if (!hedge && !copse) continue;
                    picks.Add((away, new Vector3(jx, GolfMeadowWorld.Height(hole, jx, jz) - .15f, jz), copse ? 10 + R() * 6 : 8 + R() * 5));
                }
            picks.Sort((a, b) => a.d.CompareTo(b.d));
            int max = 300;
            for (int i = 0; i < picks.Count && i < max; i++)
                kit.Plant(Broadleaf(rng, picks[i].d > edge + 140), picks[i].p, picks[i].h, 0, rng.Next(), picks[i].d > edge + 140);
        }
        Vector2? ClubSpot()
        {
            var line = hole.Centerline; if (line.Length < 2) return null;
            var pin = hole.Pin; var before = line[line.Length - 2];
            var along = new Vector2((float)(pin.X - before.X), (float)(pin.D - before.D)).normalized; var right = new Vector2(along.y, -along.x);
            return new Vector2((float)pin.X, (float)pin.D) + along * 80 - right * 60;
        }

        // ------------------------------------------------------------------ meadow grass
        static readonly Vector2[] cellUV = MakeCellUV();
        static Vector2[] MakeCellUV() { var a = new Vector2[8]; for (int i = 0; i < 8; i++) a[i] = new Vector2((i % 4) * .25f, 1 - (i / 4 + 1) * .5f); return a; }
        void Grass(System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            double fw = hole.FairwayWidth * .5, edge = fw + hole.RoughWidth;
            float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
            foreach (var c in hole.Centerline) { minX = Mathf.Min(minX, (float)c.X); maxX = Mathf.Max(maxX, (float)c.X); minZ = Mathf.Min(minZ, (float)c.D); maxZ = Mathf.Max(maxZ, (float)c.D); }
            float pad = (float)edge + 36; var pin = new Vector2((float)hole.Pin.X, (float)hole.Pin.D); var tee = new Vector2((float)hole.Tee.X, (float)hole.Tee.D);
            const float Step = 1.0f;
            for (float z = minZ - pad; z < maxZ + pad; z += Step)
                for (float x = minX - pad; x < maxX + pad; x += Step)
                {
                    float px = x + (R() - .5f) * Step, pz = z + (R() - .5f) * Step; var w = new Vector2(px, pz);
                    double d = hole.DistanceFromCenterline(new CoursePoint(px, pz));
                    if (d < fw + 3.6 || Vector2.Distance(w, pin) < hole.GreenRadius + 3.5f || Vector2.Distance(w, tee) < 11) continue;
                    bool inBunker = false;
                    foreach (var hz in hole.Hazards) { double dx = (px - hz.X) / (hz.Width * .5 + 3.5), dz = (pz - hz.Distance) / (hz.Length * .5 + 3.5); if (dx * dx + dz * dz < 1) { inBunker = true; break; } }
                    if (inBunker) continue;
                    float pathD = PathDistance(px, pz);
                    if (pathD < 1.5f || InPond(px, pz, PondClear(px, pz)) || NearFurniture(px, pz)) continue;
                    float patch = Mathf.PerlinNoise(px * .045f + 7, pz * .045f + 3), drift = Mathf.PerlinNoise(px * .03f + 51, pz * .03f + 17);
                    bool meadow = d > edge - 4;
                    float p = meadow ? Mathf.Lerp(.35f, .95f, Mathf.InverseLerp((float)edge - 4, (float)edge + 3, (float)d)) * Mathf.Lerp(1, .45f, Mathf.InverseLerp((float)edge + 26, (float)edge + 36, (float)d))
                                     : Mathf.Lerp(.05f, .30f, Mathf.InverseLerp((float)fw + 4, (float)edge - 4, (float)d));
                    p *= Mathf.Lerp(.55f, 1.25f, patch);
                    if (R() > p) continue;
                    float y = GolfMeadowWorld.Height(hole, px, pz);
                    int cell; float h, wd;
                    if (!meadow) { cell = rng.Next(5); h = .11f + R() * .14f; wd = h * 1.9f; }
                    else
                    {
                        float k = R(); bool flowers = drift > .55f;
                        if (flowers && k < .3f) { cell = drift > .66f ? 7 : 6; h = .4f + R() * .28f; wd = h * 1.2f; }
                        else if (k < .85f) { cell = rng.Next(5); h = .32f + R() * .28f; wd = h * 2.0f; }
                        else { cell = 5; h = .5f + R() * .35f; wd = h * 1.0f; }
                    }
                    // a meadow tuft is one card facing back toward the course (where every camera is), +-40 deg
                    var near = hole.Centerline[0]; float best = 1e9f; foreach (var cp in hole.Centerline) { float dd = Vector2.Distance(w, new Vector2((float)cp.X, (float)cp.D)); if (dd < best) { best = dd; near = cp; } }
                    float face = Mathf.Atan2((float)near.D - pz, (float)near.X - px) + Mathf.PI * .5f + (R() - .5f) * 1.4f;
                    Tuft(new Vector3(px, y, pz), cell, h, wd, meadow, rng, d > edge - 1, meadow ? 1 : 2, face);
                }
        }
        void Tuft(Vector3 root, int cell, float h, float wd, bool meadow, System.Random rng, bool dry, int quads, float face)
        {
            float R() => (float)rng.NextDouble();
            var c = At(grass, root, 60); float rnd = R(); float yaw = quads == 1 ? face : R() * Mathf.PI;
            var tint = Color.Lerp(new Color(.86f, .98f, .80f), new Color(1.02f, 1.0f, .74f), dry ? .2f + R() * .45f : R() * .3f) * (.78f + R() * .28f);
            if (cell == 5) tint *= new Color(.82f, .96f, .74f);   // the tall seed grass atlas cell is straw-pale: green it up
            var uv0 = cellUV[cell];
            for (int q = 0; q < quads; q++)
            {
                float a = yaw + q * Mathf.PI * .5f; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * wd * .5f;
                var lean = new Vector3(R() - .5f, 0, R() - .5f) * h * .15f;
                int b = c.v.Count;
                c.v.Add(root - dir - Vector3.up * .02f); c.v.Add(root + dir - Vector3.up * .02f); c.v.Add(root + dir + Vector3.up * h + lean); c.v.Add(root - dir + Vector3.up * h + lean);
                c.uv.Add(uv0); c.uv.Add(uv0 + new Vector2(.25f, 0)); c.uv.Add(uv0 + new Vector2(.25f, .5f)); c.uv.Add(uv0 + new Vector2(0, .5f));
                var nrm = (Vector3.up * .8f + Vector3.Cross(dir.normalized, Vector3.up) * .2f).normalized;
                for (int i = 0; i < 4; i++) { c.n.Add(nrm); var col = tint; col.a = i < 2 ? 0 : 1; c.c.Add(col); c.uv2.Add(new Vector3(rnd, meadow ? 1 : 0, h)); c.uv3.Add(new Vector2(root.x, root.z)); }
                c.t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            grassTufts++;
        }

        /// The ground under the meadow band (edge-5 .. edge+22): long seeding grass on the land shader (the hills' own
        /// material and tone, so it runs on into them), its inner edge wandering; held under any bunker.
        void MeadowGround()
        {
            if (!land) return;
            var pts = new List<Vector2>(); foreach (var cp in hole.Centerline) pts.Add(new Vector2((float)cp.X, (float)cp.D));
            for (int it = 0; it < 4; it++)
            {
                var nx = new List<Vector2> { pts[0] };
                for (int i = 0; i < pts.Count - 1; i++) { nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .25f)); nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .75f)); }
                nx.Add(pts[pts.Count - 1]); pts = nx;
            }
            var path = new List<Vector2>();
            var d0 = (pts[1] - pts[0]).normalized; path.Add(pts[0] - d0 * 40);
            for (int i = 1; i < pts.Count; i++) { var a = pts[i - 1]; var b = pts[i]; float len = Vector2.Distance(a, b); for (float s = 0; s < len; s += 2) path.Add(Vector2.Lerp(a, b, s / len)); }
            var dn = (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized; path.Add(pts[pts.Count - 1]); path.Add(pts[pts.Count - 1] + dn * 40);
            float edge = (float)(hole.FairwayWidth * .5 + hole.RoughWidth);
            float[] across = { -5, -3, 2, 10, 22 };
            var rough = new Color(.085f, .135f, .035f, 0); var meadowC = new Color(.095f, .115f, .032f, 0);
            var c = new Cell();
            foreach (int side in new[] { -1, 1 })
            {
                int first = c.v.Count; float walked = 0;
                for (int i = 0; i < path.Count; i++)
                {
                    if (i > 0) walked += Vector2.Distance(path[i - 1], path[i]);
                    var d = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized; var right = new Vector2(d.y, -d.x) * side;
                    float wob = (Mathf.PerlinNoise(walked * .05f + side * 31, hole.Number) - .5f) * 5f;
                    for (int k = 0; k < across.Length; k++)
                    {
                        var q = path[i] + right * (edge + across[k] + (k == 0 ? wob : k == 1 ? wob * .6f : 0));
                        float y = Mathf.Max(GolfMeadowWorld.Height(hole, q.x, q.y), 0) + .015f;
                        // never over a bunker, the green or the tee
                        foreach (var hz in hole.Hazards) { double bx = (q.x - hz.X) / (hz.Width * .5 + 4), bz = (q.y - hz.Distance) / (hz.Length * .5 + 4); if (bx * bx + bz * bz < 1) y = -.06f; }
                        if (Vector2.Distance(q, new Vector2((float)hole.Pin.X, (float)hole.Pin.D)) < hole.GreenRadius + 3 || Vector2.Distance(q, new Vector2((float)hole.Tee.X, (float)hole.Tee.D)) < 12) y = -.06f;
                        c.v.Add(new Vector3(q.x, y, q.y)); c.c.Add(k == 0 ? rough : Color.Lerp(rough, meadowC, k / 2f));
                    }
                }
                int n = across.Length;
                for (int i = 0; i < path.Count - 1; i++)
                    for (int k = 0; k < n - 1; k++) { int a = first + i * n + k, b = a + n; Up(c, a, b, a + 1); Up(c, b, b + 1, a + 1); }
            }
            var mesh = new Mesh { name = "Meadow long-grass ground", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(c.v); mesh.SetColors(c.c); mesh.SetTriangles(c.t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject("Meadow long-grass ground"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = land; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ contact shadows
        void ContactShadows()
        {
            var shader = Resources.Load<Shader>("Course/Shaders/GolfMeadowAO"); if (!shader) return;
            var m = new Material(shader) { name = "Meadow contact shadows" }; mats.Add(m);
            var c = new Cell();
            foreach (var (p, r, s) in aoSpots) Disc(c, p, r, s);
            foreach (var (at, r) in boulderFeet) Disc(c, at, r * 1.9f, .5f);
            foreach (var (p, across) in wallFeet)
            {
                var along = new Vector3(-across.z, 0, across.x) * .65f;
                foreach (int side in new[] { -1, 1 })
                {
                    var a0 = p + across * side * .42f; var a1 = p + across * side * 1.35f; int b = c.v.Count;
                    foreach (var q in new[] { a0 - along, a0 + along, a1 + along, a1 - along }) c.v.Add(new Vector3(q.x, GolfMeadowWorld.Height(hole, q.x, q.z) + .03f, q.z));
                    c.uv.Add(new Vector2(0, 0)); c.uv.Add(new Vector2(0, 0)); c.uv.Add(new Vector2(1, 0)); c.uv.Add(new Vector2(1, 0));
                    for (int i = 0; i < 4; i++) c.c.Add(new Color(0, 0, 0, .42f));
                    Up(c, b, b + 1, b + 2); Up(c, b, b + 2, b + 3); aoQuads++;
                }
            }
            Build("Meadow contact shadows", c, m, false, false);
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) if (r.name == "Meadow contact shadows") r.receiveShadows = false;
        }
        void Disc(Cell c, Vector3 p, float r, float s)
        {
            int b = c.v.Count; var ex = new Vector3(r, 0, 0); var ez = new Vector3(0, 0, r);
            foreach (var (q, u) in new[] { (p - ex - ez, new Vector2(-1, -1)), (p + ex - ez, new Vector2(1, -1)), (p + ex + ez, new Vector2(1, 1)), (p - ex + ez, new Vector2(-1, 1)) })
            { c.v.Add(new Vector3(q.x, GolfMeadowWorld.Height(hole, q.x, q.z) + .035f, q.z)); c.uv.Add(u); c.c.Add(new Color(0, 0, 0, s)); }
            Up(c, b, b + 1, b + 2); Up(c, b, b + 2, b + 3); aoQuads++;
        }
        static void Up(Cell c, int a, int b, int d)
        {
            if (Vector3.Cross(c.v[b] - c.v[a], c.v[d] - c.v[a]).y < 0) { c.t.Add(a); c.t.Add(d); c.t.Add(b); } else { c.t.Add(a); c.t.Add(b); c.t.Add(d); }
        }

        // ------------------------------------------------------------------ layered distance
        /// Three ridge lines round the hole at ~1.6, 2.6 and 3.6 km (pulled in to fit the camera's far plane), each a ring
        /// of rolling summits on the land shader (fields, woods), so the hazed layers step back to the horizon.
        void Ridges()
        {
            if (!land) return;
            float far = Camera.main ? Camera.main.farClipPlane : 5000;
            var centre = new Vector3((float)(hole.Tee.X + hole.Pin.X) * .5f, 0, (float)(hole.Tee.D + hole.Pin.D) * .5f);
            var c = new Cell(); int layer = 0;
            foreach (var (dist, height) in new[] { (1650f, 150f), (2650f, 260f), (3650f, 380f) })
            {
                float D = Mathf.Min(dist, far * (.55f + .14f * layer)); float Hh = height * D / dist; layer++;
                const int N = 240; int first = c.v.Count;
                for (int i = 0; i <= N; i++)
                {
                    float a = i * Mathf.PI * 2 / N; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float u = i / (float)N * 37 + layer * 11;
                    float prof = .55f * Mathf.PerlinNoise(u * .35f, layer * 3.1f) + .3f * Mathf.PerlinNoise(u * 1.1f, layer * 7.7f) + .15f * Mathf.PerlinNoise(u * 3.3f, layer * 1.3f);
                    float top = Hh * Mathf.Lerp(.35f, 1.15f, prof);
                    c.v.Add(centre + dir * (D - D * .14f) + Vector3.down * 30);
                    c.v.Add(centre + dir * (D - D * .05f) + Vector3.up * top * .72f);
                    c.v.Add(centre + dir * D + Vector3.up * top);
                    c.v.Add(centre + dir * (D + D * .12f) + Vector3.up * top * .55f);
                    var col = new Color(.10f, .14f, .05f, 1);
                    for (int k = 0; k < 4; k++) c.c.Add(col);
                }
                for (int i = 0; i < N; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        int a0 = first + i * 4 + k, b0 = first + (i + 1) * 4 + k;
                        int x0 = a0, x1 = b0, x2 = a0 + 1, x3 = b0 + 1;
                        // facing the centre (the camera side)
                        var nrm = Vector3.Cross(c.v[x1] - c.v[x0], c.v[x2] - c.v[x0]); var toC = centre - c.v[x0];
                        if (Vector3.Dot(nrm, toC) < 0) { c.t.AddRange(new[] { x0, x2, x1, x1, x2, x3 }); } else { c.t.AddRange(new[] { x0, x1, x2, x1, x3, x2 }); }
                        ridgeTris += 2;
                    }
            }
            var mesh = new Mesh { name = "Meadow distant ridges", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(c.v); mesh.SetColors(c.c); mesh.SetTriangles(c.t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject("Meadow distant ridges"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = land; r.shadowCastingMode = ShadowCastingMode.Off;
            Debug.Log($"[MeadowNature] camera far plane {far:F0} yd; ridges at {Mathf.Min(1650, far * .55f):F0}/{Mathf.Min(2650, far * .69f):F0}/{Mathf.Min(3650, far * .83f):F0} yd");
        }


        // ------------------------------------------------------------------ pass 3: natural tree groups, path, pond, tee furniture
        /// The trees just beyond the rough came from a row every 14 yd (HoleView.PlantTrees) and read as an orchard: break the
        /// row into groups with open stretches (noise), jitter each tree along and out, vary heights, add companions.
        List<TreeSpot> Naturalize(List<TreeSpot> spots, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            float edge = (float)(hole.FairwayWidth * .5 + hole.RoughWidth);
            var outl = new List<TreeSpot>();
            foreach (var s in spots)
            {
                float away = (float)hole.DistanceFromCenterline(new CoursePoint(s.p.x, s.p.z));
                if (InPond(s.p.x, s.p.z, 4)) continue;
                if (away > edge + 70) { outl.Add(s); continue; }   // the grove behind the green and the far ones stay
                bool row = away < edge + 16;
                if (Mathf.PerlinNoise(s.p.x * .022f + 7.3f, s.p.z * .022f + 3.1f) < (row ? .40f : .28f)) continue;   // open stretches
                var (tan, outw) = Frame(s.p);
                var p = s.p + tan * (R() - .5f) * (row ? 12f : 18f) + outw * (row ? R() * 15f - 1f : (R() - .5f) * 16f);
                if ((float)hole.DistanceFromCenterline(new CoursePoint(p.x, p.z)) < edge + 2) p += outw * 3f;
                if (InPond(p.x, p.z, 4)) continue;   // (after the jitter: a tree must never end up standing in the water)
                p.y = GolfMeadowWorld.Height(hole, p.x, p.z) - .12f;
                var n = s; n.p = p; n.h = s.h * (.72f + R() * .55f); outl.Add(n);
                if (R() < .3f)
                {
                    float a = R() * 6.28f; var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (3.5f + R() * 3f);
                    if ((float)hole.DistanceFromCenterline(new CoursePoint(q.x, q.z)) > edge + 2 && !InPond(q.x, q.z, 4))
                    { q.y = GolfMeadowWorld.Height(hole, q.x, q.z) - .12f; var c = s; c.p = q; c.h = s.h * (.6f + R() * .35f); outl.Add(c); }
                }
            }
            return outl;
        }
        /// Along the hole and outward (away from the centreline) at a point.
        (Vector3 tan, Vector3 outw) Frame(Vector3 p)
        {
            var line = hole.Centerline; float best = 1e9f; Vector2 tan = Vector2.up, foot = Vector2.zero; var w = new Vector2(p.x, p.z);
            for (int i = 1; i < line.Length; i++)
            {
                var a = new Vector2((float)line[i - 1].X, (float)line[i - 1].D); var b = new Vector2((float)line[i].X, (float)line[i].D); var d = b - a; float len = d.magnitude; if (len < 1e-3f) continue; d /= len;
                var f = a + d * Mathf.Clamp(Vector2.Dot(w - a, d), 0, len); float dist = Vector2.Distance(w, f); if (dist < best) { best = dist; tan = d; foot = f; }
            }
            var o = (w - foot).sqrMagnitude > 1e-4f ? (w - foot).normalized : new Vector2(tan.y, -tan.x);
            return (new Vector3(tan.x, 0, tan.y), new Vector3(o.x, 0, o.y));
        }
        int PathSide()
        {
            // the side with fewer bunkers near the fairway carries the cart path; the pond goes on the other side
            int left = 0, right = 0;
            foreach (var hz in hole.Hazards) { var (tan, outw) = Frame(new Vector3((float)hz.X, 0, (float)hz.Distance)); var side = Vector3.Cross(tan, outw).y; if (side > 0) left++; else right++; }
            return left <= right ? 1 : -1;   // +1 = the side where cross(tan, out).y > 0
        }

        // cart path ------------------------------------------------------
        readonly List<Vector3> pathPts = new();
        readonly Dictionary<Vector2Int, List<Vector3>> pathGrid = new();
        float PathDistance(float x, float z)
        {
            if (pathPts.Count == 0) return 1e9f;
            var k = new Vector2Int(Mathf.FloorToInt(x / 8), Mathf.FloorToInt(z / 8)); float best = 1e9f;
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                if (pathGrid.TryGetValue(new Vector2Int(k.x + i, k.y + j), out var l)) foreach (var p in l) best = Mathf.Min(best, Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z)));
            return best;
        }
        /// A golf-cart path: 2.4 yd of photo gravel (Poly Haven gravel_road, desaturated), in the rough on the bunker-free
        /// side, meandering, pushed round bunkers and the green, from beside the tee to beside the green. Render only.
        void CartPath()
        {
            int sideSign = PathSide();
            var pts = new List<Vector2>(); foreach (var cp in hole.Centerline) pts.Add(new Vector2((float)cp.X, (float)cp.D));
            for (int it = 0; it < 4; it++)
            {
                var nx = new List<Vector2> { pts[0] };
                for (int i = 0; i < pts.Count - 1; i++) { nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .25f)); nx.Add(Vector2.Lerp(pts[i], pts[i + 1], .75f)); }
                nx.Add(pts[pts.Count - 1]); pts = nx;
            }
            float fw = (float)hole.FairwayWidth * .5f; var pin = new Vector2((float)hole.Pin.X, (float)hole.Pin.D);
            float walked = 0; var raw = new List<Vector3>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) walked += Vector2.Distance(pts[i - 1], pts[i]);
                var d = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized; var right = new Vector2(d.y, -d.x);
                var probe = new Vector3(pts[i].x + right.x, 0, pts[i].y + right.y); var (tan, outw) = Frame(probe);
                float s = Vector3.Cross(tan, new Vector3(right.x, 0, right.y)).y > 0 ? 1 : -1; var side = right * (s == sideSign ? 1 : -1);
                float lat = fw + 7.5f + 2.6f * Mathf.Sin(walked / 41f + hole.Number) + 1.2f * Mathf.Sin(walked / 13f);
                var q = pts[i] + side * lat;
                for (int guard = 0; guard < 40; guard++)
                {
                    bool bad = Vector2.Distance(q, pin) < hole.GreenRadius + 6;
                    foreach (var hz in hole.Hazards) { double bx = (q.x - hz.X) / (hz.Width * .5 + 4.5), bz = (q.y - hz.Distance) / (hz.Length * .5 + 4.5); if (bx * bx + bz * bz < 1) bad = true; }
                    if (!bad) break; q += side * 1f;
                }
                if (walked > 6 && Vector2.Distance(q, pin) < hole.GreenRadius + 14 && i > pts.Count / 2 && Vector2.Distance(pts[i], pin) < hole.GreenRadius + 2) break;   // ends beside the green
                raw.Add(new Vector3(q.x, 0, q.y));
            }
            // smooth (the bunker pushes make kinks), then resample every 1.5 yd along a Catmull-Rom curve
            for (int pass = 0; pass < 3; pass++) for (int i = 1; i < raw.Count - 1; i++) raw[i] = (raw[i - 1] + raw[i] * 2 + raw[i + 1]) * .25f;
            var fine = new List<Vector3>();
            for (int i = 0; i < raw.Count - 1; i++)
            {
                Vector3 p0 = raw[Mathf.Max(i - 1, 0)], p1 = raw[i], p2 = raw[i + 1], p3 = raw[Mathf.Min(i + 2, raw.Count - 1)];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 1.5f));
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    fine.Add(.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
                }
            }
            if (raw.Count > 0) fine.Add(raw[raw.Count - 1]);
            raw = fine;
            var c = new Cell(); float half = 1.2f;
            for (int i = 0; i < raw.Count; i++)
            {
                var d = (raw[Mathf.Min(i + 1, raw.Count - 1)] - raw[Mathf.Max(i - 1, 0)]); d.y = 0; d.Normalize(); var right = new Vector3(d.z, 0, -d.x);
                var p = raw[i]; p.y = Mathf.Max(GolfMeadowWorld.Height(hole, p.x, p.z), 0) + .009f;
                pathPts.Add(p); var key = new Vector2Int(Mathf.FloorToInt(p.x / 8), Mathf.FloorToInt(p.z / 8)); if (!pathGrid.TryGetValue(key, out var l)) pathGrid[key] = l = new List<Vector3>(); l.Add(p);
                float wob = (Mathf.PerlinNoise(p.x * .3f, p.z * .3f) - .5f) * .25f;
                c.v.Add(p - right * (half + wob)); c.v.Add(p + right * (half - wob));
                if (i > 0) { int b = (i - 1) * 2; Up(c, b, b + 2, b + 1); Up(c, b + 1, b + 2, b + 3); }
            }
            if (c.t.Count == 0) return;
            var m = Stone("CartPath", .55f, new Color(1.05f, 1.03f, 1f)); m.SetFloat("_Smoothness", .12f);
            var mesh = new Mesh { name = "Meadow cart path", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(c.v); mesh.SetTriangles(c.t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var go = new GameObject("Meadow cart path"); go.transform.SetParent(transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
            // overgrown edges: short tufts creeping onto both verges
            var rng = new System.Random(hole.Number * 61);
            for (int i = 0; i < pathPts.Count; i += 1)
                foreach (int sd in new[] { -1, 1 })
                {
                    if (rng.NextDouble() > .55) continue;
                    var d = (pathPts[Mathf.Min(i + 1, pathPts.Count - 1)] - pathPts[Mathf.Max(i - 1, 0)]).normalized; var right = new Vector3(d.z, 0, -d.x);
                    var at = pathPts[i] + right * sd * (1.15f + (float)rng.NextDouble() * .5f); at.y -= .009f;
                    float h = .1f + (float)rng.NextDouble() * .12f;
                    Tuft(at, rng.Next(5), h, h * 1.9f, false, rng, false, 2, 0);
                }
            PathShot = pathPts.Count > 8 ? pathPts[pathPts.Count / 3] : (Vector3?)null;
            Debug.Log($"[MeadowNature] hole {hole.Number}: cart path ~{pathPts.Count * 1.5f:F0} yd on side {sideSign}");
        }

        // pond -----------------------------------------------------------
        /// review-still targets (MeadowStills)
        public static Vector3? PondShot, PathShot, FurnitureShot;
        bool pondSet; Vector2 pondC, pondAlong; float pondA, pondB; int pondSeed;
        void PondSpot()
        {
            if (pondSet) return; pondSet = true;
            if (System.Environment.GetEnvironmentVariable("GOLF_MEADOW_POND") == "0") { pondA = 0; return; }
            int sideSign = -PathSide();
            float edge = (float)(hole.FairwayWidth * .5 + hole.RoughWidth);
            var line = hole.Centerline; double total = hole.Length, target = total * .5, walked = 0;
            for (int i = 1; i < line.Length; i++)
            {
                double len = line[i - 1].DistanceTo(line[i]);
                if (walked + len >= target)
                {
                    double t = (target - walked) / len; var p = new Vector2((float)(line[i - 1].X + (line[i].X - line[i - 1].X) * t), (float)(line[i - 1].D + (line[i].D - line[i - 1].D) * t));
                    var d = new Vector2((float)(line[i].X - line[i - 1].X), (float)(line[i].D - line[i - 1].D)).normalized; var right = new Vector2(d.y, -d.x);
                    var (tan, outw) = Frame(new Vector3(p.x + right.x, 0, p.y + right.y));
                    float s = Vector3.Cross(tan, new Vector3(right.x, 0, right.y)).y > 0 ? 1 : -1;
                    pondC = p + right * (s == sideSign ? 1 : -1) * (edge + 17); PondShot = new Vector3(pondC.x, 0, pondC.y); pondAlong = d; pondA = 13 + hole.Number % 3; pondB = 8f; pondSeed = hole.Number * 13;
                    return;
                }
                walked += len;
            }
        }
        /// grass is kept back from the shore: 4.5 yd on the course side (so the water shows), 1.2 yd beyond
        float PondClear(float x, float z) { PondSpot(); if (pondA <= 0) return 0; var o = PondOut(); return Vector2.Dot(new Vector2(x, z) - pondC, o) < 0 ? 4.5f : 1.2f; }
        Vector2 PondOut() { var (tan, outw) = Frame(new Vector3(pondC.x, 0, pondC.y)); return new Vector2(outw.x, outw.z); }
        float PondR(float ang) => 1 + .14f * Mathf.Sin(ang * 3 + pondSeed) + .08f * Mathf.Sin(ang * 5 + pondSeed * .7f);
        bool InPond(float x, float z, float margin)
        {
            PondSpot(); if (pondA <= 0) return false;
            var rel = new Vector2(x, z) - pondC; var side = new Vector2(pondAlong.y, -pondAlong.x);
            float u = Vector2.Dot(rel, pondAlong), v = Vector2.Dot(rel, side); float ang = Mathf.Atan2(v / pondB, u / pondA);
            float k = PondR(ang); float ea = pondA * k + margin, eb = pondB * k + margin;
            return (u * u) / (ea * ea) + (v * v) / (eb * eb) < 1;
        }
        Material pondMat;
        /// A farm pond in the meadow on the side away from the path: dark water that reflects the photo sky (MeadowPond
        /// shader, ripples, Fresnel, sun glint), a mud margin (Poly Haven brown_mud_02) and reeds round most of it.
        void Pond(System.Random rng)
        {
            PondSpot(); if (pondA <= 0) return;
            float y = Mathf.Max(GolfMeadowWorld.Height(hole, pondC.x, pondC.y), 0) + .03f;
            var side = new Vector2(pondAlong.y, -pondAlong.x);
            const int N = 64; var water = new Cell(); var mud = new Cell();
            water.v.Add(new Vector3(pondC.x, y, pondC.y)); water.c.Add(new Color(1, 1, 1, 1));
            for (int i = 0; i <= N; i++)
            {
                float ang = i * Mathf.PI * 2 / N, k = PondR(ang);
                var e = pondC + pondAlong * Mathf.Cos(ang) * pondA * k + side * Mathf.Sin(ang) * pondB * k;
                water.v.Add(new Vector3(e.x, y, e.y)); water.c.Add(new Color(1, 1, 1, 0));
                if (i > 0) Up(water, 0, i, i + 1);
                // mud margin: from just under the water's edge out 1.8 yd, up to the meadow ground
                var o = pondC + pondAlong * Mathf.Cos(ang) * (pondA * k + 1.8f) + side * Mathf.Sin(ang) * (pondB * k + 1.8f);
                var inner = pondC + pondAlong * Mathf.Cos(ang) * (pondA * k - .6f) + side * Mathf.Sin(ang) * (pondB * k - .6f);
                mud.v.Add(new Vector3(inner.x, y - .02f, inner.y)); mud.v.Add(new Vector3(o.x, Mathf.Max(GolfMeadowWorld.Height(hole, o.x, o.y), 0) + .02f, o.y));
                if (i > 0) { int b = (i - 1) * 2; Up(mud, b, b + 2, b + 1); Up(mud, b + 1, b + 2, b + 3); }
            }
            var shader = Resources.Load<Shader>("Course/Shaders/GolfMeadowPond");
            if (shader)
            {
                pondMat = new Material(shader) { name = "Meadow pond" }; mats.Add(pondMat);
                pondMat.SetTexture("_SkyTex", Resources.Load<Texture2D>("MapPolish/MeadowSky"));
                var mesh = new Mesh { name = "Meadow pond" }; mesh.SetVertices(water.v); mesh.SetColors(water.c); mesh.SetTriangles(water.t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
                var go = new GameObject("Meadow pond"); go.transform.SetParent(transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = pondMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
            }
            var mm = Stone("PondMud", .6f, new Color(.95f, .92f, .88f));
            var mmesh = new Mesh { name = "Meadow pond margin" }; mmesh.SetVertices(mud.v); mmesh.SetTriangles(mud.t, 0); mmesh.RecalculateNormals(); mmesh.RecalculateBounds(); meshes.Add(mmesh);
            var mg = new GameObject("Meadow pond margin"); mg.transform.SetParent(transform, false); mg.AddComponent<MeshFilter>().sharedMesh = mmesh;
            var mr = mg.AddComponent<MeshRenderer>(); mr.sharedMaterial = mm; mr.shadowCastingMode = ShadowCastingMode.Off;
            // reeds and rushes round ~70% of the margin, thickest on the far side
            int reeds = 0;
            for (int i = 0; i < 520; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2;
                float k = PondR(ang), r0 = (float)rng.NextDouble() * 1.6f - .4f;
                var e = pondC + pondAlong * Mathf.Cos(ang) * (pondA * k + r0) + side * Mathf.Sin(ang) * (pondB * k + r0);
                bool near = Vector2.Dot(e - pondC, PondOut()) < -1f;   // the course side: sparse and low, so the water shows
                if (near && rng.NextDouble() < .75) continue;
                float h = near ? .25f + (float)rng.NextDouble() * .25f : .7f + (float)rng.NextDouble() * .6f;
                var root = new Vector3(e.x, y - .03f, e.y);
                Tuft(root, rng.NextDouble() < .65 ? 5 : rng.Next(5), h, h * (rng.NextDouble() < .65 ? .9f : 1.6f), true, rng, false, 1, (float)rng.NextDouble() * 6.28f); reeds++;
            }
            Debug.Log($"[MeadowNature] hole {hole.Number}: pond {pondA * 2:F0}x{pondB * 2:F0} yd at {pondC}, {reeds} reed clumps");
        }

        // tee furniture ----------------------------------------------------
        bool furnitureSet; Vector2 furnitureC;
        bool NearFurniture(float x, float z) => furnitureSet && Vector2.Distance(new Vector2(x, z), furnitureC) < 3.2f;
        /// A plank bench, a ball washer on a green post and the hole sign, beside the tee on the side away from the gallery.
        void TeeFurniture()
        {
            var tee = GolfTeeMound.TopCentre ?? HoleView.ToWorld(hole.Tee); var fwd = GolfTeeMound.TopCentre.HasValue ? GolfTeeMound.Forward : (HoleView.ToWorld(hole.Centerline[1]) - HoleView.ToWorld(hole.Tee)).normalized;
            fwd.y = 0; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
            var at = tee + right * 10.8f - fwd * 1.5f; at.y = Mathf.Max(GolfMeadowWorld.Height(hole, at.x, at.z), 0);
            furnitureSet = true; furnitureC = new Vector2(at.x, at.z); FurnitureShot = at;
            var wood = Stone("Planks", 1.6f, new Color(.95f, .9f, .85f));
            var paint = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Meadow painted metal" }; paint.SetColor("_BaseColor", new Color(.06f, .17f, .09f)); paint.SetFloat("_Smoothness", .45f); paint.SetFloat("_Metallic", .3f); mats.Add(paint);
            var plaque = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Meadow hole sign" }; plaque.SetColor("_BaseColor", new Color(.05f, .07f, .06f)); plaque.SetFloat("_Smoothness", .3f); mats.Add(plaque);
            var root = new GameObject("Meadow tee furniture").transform; root.SetParent(transform, true);
            var face = Quaternion.LookRotation(-right);   // the bench faces the tee
            void Box(Vector3 local, Vector3 size, Material m, PrimitiveType type = PrimitiveType.Cube, Quaternion? rot = null)
            {
                var g = GameObject.CreatePrimitive(type); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, true); g.transform.SetPositionAndRotation(at + face * local, face * (rot ?? Quaternion.identity)); g.transform.localScale = size;
                g.GetComponent<Renderer>().sharedMaterial = m;
            }
            // bench: two plank legs, three seat slats, two back slats on posts
            foreach (float x in new[] { -.75f, .75f }) { Box(new Vector3(x, .22f, 0), new Vector3(.08f, .44f, .45f), wood); Box(new Vector3(x, .62f, -.2f), new Vector3(.08f, .5f, .07f), wood); }
            for (int i = 0; i < 3; i++) Box(new Vector3(0, .46f, -.15f + i * .15f), new Vector3(1.75f, .045f, .13f), wood);
            for (int i = 0; i < 2; i++) Box(new Vector3(0, .62f + i * .17f, -.23f), new Vector3(1.75f, .12f, .04f), wood, PrimitiveType.Cube, Quaternion.Euler(-10, 0, 0));
            // ball washer: green post, paddle box, towel ring
            Box(new Vector3(-2.2f, .5f, .4f), new Vector3(.07f, .5f, .07f), paint, PrimitiveType.Cylinder);
            Box(new Vector3(-2.2f, 1.07f, .4f), new Vector3(.24f, .3f, .2f), paint);
            Box(new Vector3(-2.2f, 1.3f, .4f), new Vector3(.05f, .14f, .05f), plaque, PrimitiveType.Cylinder);
            // hole sign: a wooden post and a dark slate plaque leaning back
            Box(new Vector3(2.3f, .45f, .6f), new Vector3(.1f, .9f, .1f), wood);
            Box(new Vector3(2.3f, .92f, .6f), new Vector3(.62f, .42f, .05f), plaque, PrimitiveType.Cube, Quaternion.Euler(-18, 0, 0));
            Box(new Vector3(2.3f, .92f, .62f), new Vector3(.66f, .46f, .03f), wood, PrimitiveType.Cube, Quaternion.Euler(-18, 0, 0));
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
        }
    }
}
