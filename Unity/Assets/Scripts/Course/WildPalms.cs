using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 (11-24): real coconut palms on the Wild Isles (hole 19's jungle lagoon). The kit palm is a
    /// stiff column with a few broad paddle leaves; the leaf-card pass skipped palms. Each palm marker (GolfResortDress
    /// "PALM") now grows: a slender trunk that leans and bows (Poly Haven palm_tree_bark, CC0, ringed by old leaf scars),
    /// a crown of 14-20 pinnate fronds that rise, arch and droop with age, each frond a rachis carrying two rows of narrow
    /// leaflets hanging in a V (an alpha-tested leaflet comb drawn here at start-up, so no download), two or three dead
    /// brown fronds hanging against the trunk, and a cluster of coconuts. Fronds sway in the course wind (GolfLeafCards
    /// shader, its crown-normal lighting and light through the leaves). Built in 120 yd cells for culling.
    /// Visual only: the original PALM obstacle data and colliders are untouched. GOLF_WILD_PALMS=0 keeps the kit palms.
    public sealed class WildPalms : MonoBehaviour
    {
        struct Palm { public Vector3 foot; public float height, reach, angle; public bool cactus, spruce; }
        readonly List<Palm> palms = new();
        readonly List<Object> owned = new();
        bool built;

        public static bool Take(Transform model, Hole hole, string kind, Vector3 point, Vector3 scale, float angle)
        {
            if (kind == "FERN" && WildUnderstory.TakeFern(model, hole, point, scale)) return true;   // pass 2: the kit fern blob becomes a real fern
            if ((kind != "PALM" && kind != "CACTUS" && !(kind == "PINE" && hole != null && hole.Number == 17)) || hole == null || !WildIslesRealism.Enabled || System.Environment.GetEnvironmentVariable("GOLF_WILD_PALMS") == "0") return false;
            if (System.Environment.GetEnvironmentVariable("GOLF_REALISM") == "0") return false;
            if (GolfArcade.Majestic.MajesticCourses.CourseOf(hole.Number) != GolfArcade.Majestic.MajesticCourses.Kind.WildIsles) return false;
            var me = model.GetComponent<WildPalms>() ?? model.gameObject.AddComponent<WildPalms>();
            me.palms.Add(new Palm { foot = point, height = scale.y, reach = scale.x, angle = angle, cactus = kind == "CACTUS", spruce = kind == "PINE" });
            return true;
        }

        /// pass 2: the Wild Isles foliage shader (real wind about each frond's and branch's root), GolfLeafCards without it.
        internal static Shader Foliage() => System.Environment.GetEnvironmentVariable("GOLF_WILD_WIND") != "0" && Resources.Load<Shader>("Course/Shaders/WildFoliage") is Shader s && s.isSupported ? s : Resources.Load<Shader>("Course/Shaders/GolfLeafCards");

        void LateUpdate() { if (!built) { built = true; Build(); } }

        sealed class Cell { public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<int> i = new(); public readonly List<Vector4> r = new(); }

        void Build()
        {
            var rng = new System.Random(1919);
            float R() => (float)rng.NextDouble();
            var leaves = new Dictionary<Vector2Int, Cell>(); var trunks = new Dictionary<Vector2Int, Cell>();
            int fronds = 0;
            var cacti = new Dictionary<Vector2Int, Cell>(); int saguaros = 0;
            var sprays = new Dictionary<Vector2Int, Cell>(); int spruces = 0;
            // pass 2 LOD: half the fronds / sprays only near the camera (the far level keeps the other half)
            var leavesNear = new Dictionary<Vector2Int, Cell>(); var spraysNear = new Dictionary<Vector2Int, Cell>();
            foreach (var p in palms)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.foot.x / 120f), Mathf.FloorToInt(p.foot.z / 120f));
                if (p.spruce)
                {
                    if (!sprays.TryGetValue(key, out var sc)) sprays.Add(key, sc = new Cell());
                    if (!trunks.TryGetValue(key, out var stc)) trunks.Add(key, stc = new Cell());
                    if (!spraysNear.TryGetValue(key, out var snc)) spraysNear.Add(key, snc = new Cell());
                    Spruce(sc, snc, stc, p, rng); spruces++; continue;
                }
                if (p.cactus)
                {
                    if (!cacti.TryGetValue(key, out var cc)) cacti.Add(key, cc = new Cell());
                    Saguaro(cc, p, rng); saguaros++; continue;
                }
                if (!leaves.TryGetValue(key, out var lc)) leaves.Add(key, lc = new Cell());
                if (!trunks.TryGetValue(key, out var tc)) trunks.Add(key, tc = new Cell());
                // the kit marker's height is the whole tree; its reach the crown radius (yards)
                float H = Mathf.Max(3f, p.height * .86f), L = Mathf.Clamp(p.reach * 1.2f, 2.2f, 5.2f);
                float lean = (4 + R() * 14) * Mathf.Deg2Rad, leanA = p.angle * Mathf.Deg2Rad;
                var leanDir = new Vector3(Mathf.Cos(leanA), 0, Mathf.Sin(leanA));
                Vector3 TrunkAt(float t) => p.foot + Vector3.up * (H * t) + leanDir * (Mathf.Sin(lean) * H * (t * .55f + t * t * .45f));
                // trunk: 9 sides, rings every ~.6 yd, a swollen foot, bark scars rising with it
                int sides = 9, rings = Mathf.Clamp(Mathf.RoundToInt(H / .6f), 8, 22);
                int baseIx = tc.v.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float t = r / (float)rings; var c = TrunkAt(t);
                    var tan = (TrunkAt(Mathf.Min(1, t + .02f)) - TrunkAt(Mathf.Max(0, t - .02f))).normalized;
                    var s1 = Vector3.Cross(tan, Vector3.forward).normalized; var s2 = Vector3.Cross(tan, s1);
                    float rad = .16f * (1 + 1.1f * Mathf.Exp(-t * 14)) * Mathf.Lerp(1, .78f, t) * Mathf.Clamp(H / 9f, .8f, 1.3f);
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k / (float)sides * Mathf.PI * 2; var o = s1 * Mathf.Cos(a) + s2 * Mathf.Sin(a);
                        tc.v.Add(c + o * rad); tc.n.Add(o); tc.uv.Add(new Vector2(k / (float)sides * 1.5f, H * t / 1.1f)); tc.c.Add(Color.white);
                    }
                }
                for (int r = 0; r < rings; r++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a0 = baseIx + r * (sides + 1) + k, a1 = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1;
                        tc.i.Add(a0); tc.i.Add(b0); tc.i.Add(a1); tc.i.Add(a1); tc.i.Add(b0); tc.i.Add(b1);
                    }
                // crown
                var top = TrunkAt(1); var crownC = top + Vector3.up * .3f;
                var tint = Color.Lerp(new Color(.92f, .98f, .78f), new Color(.78f, .92f, .88f), R()) * (.88f + R() * .2f);
                int n = 14 + rng.Next(7); float spin = R() * 360;
                for (int f = 0; f < n; f++)
                {
                    float az = (spin + f * 137.5f) * Mathf.Deg2Rad;   // phyllotaxis
                    float age = (f + R() * 2) / (n + 1);              // 0 the youngest (upright) .. 1 the oldest (drooping)
                    float el = Mathf.Lerp(62, -18, age) * Mathf.Deg2Rad, droop = Mathf.Lerp(45, 100, age) * Mathf.Deg2Rad;
                    float len = L * Mathf.Lerp(.75f, 1.05f, Mathf.Sin(age * Mathf.PI) * .7f + .3f) * (.9f + R() * .2f);
                    var fTint = Color.Lerp(tint, new Color(.95f, .90f, .62f), age * age * .45f);
                    if (!leavesNear.TryGetValue(key, out var lnc)) leavesNear.Add(key, lnc = new Cell());
                    Frond(f % 2 == 1 ? lnc : lc, top + Vector3.up * .15f, az, el, droop, len, len * .36f, crownC, fTint, false);
                    fronds++;
                }
                // dead fronds hanging against the trunk, and the nuts
                int dead = 2 + rng.Next(2);
                for (int d = 0; d < dead; d++)
                {
                    float az = (spin + 60 + d * 140 + R() * 40) * Mathf.Deg2Rad;
                    Frond(lc, top - Vector3.up * .1f, az, -55 * Mathf.Deg2Rad, 25 * Mathf.Deg2Rad, L * .75f, L * .22f, crownC, new Color(.62f, .44f, .26f), true);
                }
                int nuts = rng.Next(3, 7);
                for (int k = 0; k < nuts; k++)
                {
                    float a = R() * Mathf.PI * 2; var at = top + new Vector3(Mathf.Cos(a), -.25f - R() * .25f, Mathf.Sin(a)) * .22f;
                    Nut(tc, at, .11f + R() * .03f);
                }
            }
            var leafMat = new Material(Foliage()) { name = "Wild palm fronds" };
            leafMat.SetTexture("_BaseMap", FrondTexture()); leafMat.SetFloat("_Cutoff", .4f); leafMat.SetFloat("_Translucency", 1.1f);
            var bark = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Wild palm bark" };
            var barkC = Resources.Load<Texture2D>("MapPolish/PalmBark_C"); var barkN = Resources.Load<Texture2D>("MapPolish/PalmBark_N");
            if (barkC) bark.SetTexture("_BaseMap", barkC);
            if (barkN) { bark.SetTexture("_BumpMap", barkN); bark.EnableKeyword("_NORMALMAP"); bark.SetFloat("_BumpScale", 1.2f); }
            bark.SetColor("_BaseColor", new Color(.86f, .80f, .74f)); bark.SetFloat("_Smoothness", .12f);
            owned.Add(leafMat); owned.Add(bark);
            int tris = 0;
            void Emit(Dictionary<Vector2Int, Cell> cells, Material m, string name, bool leaf)
            {
                foreach (var kv in cells)
                {
                    var cell = kv.Value; if (cell.v.Count == 0) continue;
                    var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(cell.v); mesh.SetNormals(cell.n); mesh.SetUVs(0, cell.uv); mesh.SetColors(cell.c); mesh.SetTriangles(cell.i, 0); if (cell.r.Count == cell.v.Count) mesh.SetUVs(1, cell.r);
                    if (!leaf) mesh.RecalculateTangents();
                    mesh.RecalculateBounds(); owned.Add(mesh); tris += cell.i.Count / 3;
                    var go = new GameObject(name); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
                    owned.Add(go);
                }
            }
            int farTris = 0;
            // a cell with a near-only half: LOD0 draws both halves, LOD1 the base half, so a far crown keeps its silhouette at half the cost
            void EmitLod(Dictionary<Vector2Int, Cell> cells, Dictionary<Vector2Int, Cell> near, Material m, string name)
            {
                var keys = new HashSet<Vector2Int>(cells.Keys); keys.UnionWith(near.Keys);
                foreach (var key in keys)
                {
                    var parent = new GameObject(name); owned.Add(parent);
                    MeshRenderer Make(Cell cell)
                    {
                        if (cell == null || cell.v.Count == 0) return null;
                        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                        mesh.SetVertices(cell.v); mesh.SetNormals(cell.n); mesh.SetUVs(0, cell.uv); mesh.SetColors(cell.c); mesh.SetTriangles(cell.i, 0); if (cell.r.Count == cell.v.Count) mesh.SetUVs(1, cell.r);
                        mesh.RecalculateBounds(); owned.Add(mesh); tris += cell.i.Count / 3;
                        var go = new GameObject(name); go.transform.SetParent(parent.transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
                        return r;
                    }
                    cells.TryGetValue(key, out var bc); near.TryGetValue(key, out var nc);
                    var b = Make(bc); var nr = Make(nc); if (bc != null) farTris += bc.i.Count / 3;
                    var lg = parent.AddComponent<LODGroup>();
                    var l0 = new List<Renderer>(); if (b) l0.Add(b); if (nr) l0.Add(nr);
                    lg.SetLODs(new[] { new LOD(.9f, l0.ToArray()), new LOD(.005f, b ? new Renderer[] { b } : new Renderer[0]) }); lg.RecalculateBounds();
                }
            }
            EmitLod(leaves, leavesNear, leafMat, "Wild palm fronds"); Emit(trunks, bark, "Wild palm trunks", false);
            if (spruces > 0)
            {
                var needles = new Material(Foliage()) { name = "Wild spruce needles" };
                needles.SetTexture("_BaseMap", SprayTexture()); needles.SetFloat("_Cutoff", .4f); needles.SetFloat("_Translucency", .35f); owned.Add(needles);
                EmitLod(sprays, spraysNear, needles, "Wild spruce sprays");
            }
            if (saguaros > 0)
            {
                var skin = new Material(Resources.Load<Shader>("Course/Shaders/GolfLeafCards")) { name = "Wild saguaro" };
                skin.SetTexture("_BaseMap", Texture2D.whiteTexture); skin.SetFloat("_Cutoff", 0); skin.SetFloat("_Translucency", 0); owned.Add(skin);
                Emit(cacti, skin, "Wild saguaros", true);
            }
            Debug.Log($"[WildPalms] {palms.Count - saguaros} coconut palms, {fronds} fronds, {saguaros} saguaros, {spruces} spruces, {tris} triangles ({farTris} in the far level of the fronds/sprays)");
        }

        /// One frond: a rachis that leaves the crown at `el` and bends down by `droop` along its length, with two half-blades
        /// of leaflets hanging from it in a V. uv.x runs along the rachis, uv.y from the rachis (0) to the leaflet tips (1).
        static void Frond(Cell cell, Vector3 start, float az, float el, float droop, float len, float width, Vector3 crown, Color tint, bool dead)
        {
            int seg = 9; var dirH = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            var pts = new Vector3[seg + 1]; var tans = new Vector3[seg + 1];
            var p = start;
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg; float e = el - droop * Mathf.Pow(t, 1.6f);
                var d = dirH * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                pts[i] = p; tans[i] = d; p += d * (len / seg);
            }
            float vAngle = (dead ? 15 : 38) * Mathf.Deg2Rad;   // how far the leaflets hang below the frond's plane
            for (int side = -1; side <= 1; side += 2)
            {
                int b = cell.v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float t = i / (float)seg;
                    var T = tans[i]; var S = Vector3.Cross(Vector3.up, T).normalized; if (S.sqrMagnitude < .5f) S = Vector3.Cross(Vector3.forward, T).normalized;
                    var D = Vector3.Cross(T, S).normalized; if (D.y > 0) D = -D;
                    float w = width * (dead ? .5f : 1f) * Mathf.Lerp(.55f, 1f, Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI * .5f + .2f)) * (1 - t * .35f);
                    var edge = pts[i] + (S * side * Mathf.Cos(vAngle) + D * Mathf.Sin(vAngle)) * w;
                    var lightN = ((pts[i] - crown).normalized * .6f + Vector3.up * .5f).normalized;
                    var c = tint; c.a = Mathf.Clamp01(.15f + t * .9f);   // wind weight: the tips move
                    var c2 = c * new Color(.96f, .97f, .92f, 1); c2.a = Mathf.Clamp01(.3f + t);
                    cell.v.Add(pts[i]); cell.uv.Add(new Vector2(t, 0)); cell.n.Add(lightN); cell.c.Add(c); cell.r.Add(new Vector4(start.x, start.y, start.z, len));
                    cell.v.Add(edge); cell.uv.Add(new Vector2(t, 1)); cell.n.Add(((edge - crown).normalized * .6f + Vector3.up * .3f).normalized); cell.c.Add(c2); cell.r.Add(new Vector4(start.x, start.y, start.z, len));
                }
                for (int i = 0; i < seg; i++)
                {
                    int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    cell.i.Add(a0); cell.i.Add(b0); cell.i.Add(a1); cell.i.Add(a1); cell.i.Add(b0); cell.i.Add(b1);
                }
            }
        }

        /// A saguaro: a fluted column (12-16 ribs as real geometry: pale crests, dark grooves), a rounded crown, a grey woody
        /// callus at the foot, and 0-3 arms that leave the trunk, elbow and turn skyward. Dusty sage green, not paint green.
        static void Saguaro(Cell cell, Palm p, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            float H = Mathf.Max(2.2f, p.height * .95f), r0 = Mathf.Clamp(p.reach * .45f, .30f, .55f);
            int ribs = 12 + rng.Next(5);
            var tint = Color.Lerp(new Color(.15f, .21f, .11f), new Color(.19f, .23f, .14f), R()) * (.9f + R() * .2f);   // linear: dusty sage green
            Tube(cell, t => p.foot + Vector3.up * (H * t), t => r0 * (t > .93f ? Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow((t - .93f) / .07f, 2))) * .9f + .1f : 1f) * (1 + .12f * Mathf.Exp(-t * 18)),
                 Mathf.Clamp(Mathf.RoundToInt(H / .35f), 8, 30), ribs, tint, H, true);
            int arms = p.reach > .6f ? rng.Next(0, 4) : rng.Next(0, 2);
            float a0 = p.angle * Mathf.Deg2Rad;
            for (int k = 0; k < arms; k++)
            {
                float az = a0 + k * 2.3f + R() * .6f; var outDir = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                float h0 = H * (.38f + R() * .25f), reach = r0 * (2.4f + R() * 1.2f), up = H * (.18f + R() * .22f), ra = r0 * (.62f + R() * .12f);
                Vector3 A = p.foot + Vector3.up * h0, B = A + outDir * reach * 1.1f, C = A + outDir * reach + Vector3.up * up;
                Vector3 Arm(float t) { if (t < .45f) { float u = t / .45f; return Vector3.Lerp(A, B, u) + Vector3.up * (u * u * up * .12f); } float v = (t - .45f) / .55f; var q = B + Vector3.up * up * .12f; return Vector3.Lerp(q, C + Vector3.up * up * .25f, v) + outDir * (-reach * .1f * v); }
                Tube(cell, Arm, t => ra * (t > .9f ? Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow((t - .9f) / .1f, 2))) * .85f + .15f : 1f), 12, ribs - 2, tint * .97f, H, false);
            }
        }

        /// A Norway spruce: a straight tapering trunk, whorls of branches every ~half a yard from a bare foot to the leader,
        /// each branch a needle spray (two rows of side shoots on a drooping twig that turns its tip up), shortest at the
        /// top so the crown is a narrow spire with a ragged edge; darker and bluer inside, fresh lighter tips.
        static void Spruce(Cell leaf, Cell leafNear, Cell trunk, Palm p, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            float H = Mathf.Max(3f, p.height), Rmax = Mathf.Clamp(p.reach * 1.05f, .9f, 3.6f);
            int bb = trunk.v.Count, sides = 7, rings = 6;
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings; var c = p.foot + Vector3.up * (H * t); float rad = Mathf.Lerp(.16f, .03f, t) * Mathf.Clamp(H / 10f, .7f, 1.4f);
                for (int k = 0; k <= sides; k++) { float a = k / (float)sides * Mathf.PI * 2; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); trunk.v.Add(c + o * rad); trunk.n.Add(o); trunk.uv.Add(new Vector2(k / (float)sides, H * t / 1.2f)); trunk.c.Add(Color.white); }
            }
            for (int r = 0; r < rings; r++) for (int k = 0; k < sides; k++) { int a0 = bb + r * (sides + 1) + k, a1 = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1; trunk.i.Add(a0); trunk.i.Add(b0); trunk.i.Add(a1); trunk.i.Add(a1); trunk.i.Add(b0); trunk.i.Add(b1); }
            var tint = Color.Lerp(new Color(.85f, .95f, .9f), new Color(.95f, 1f, .85f), R()) * (.85f + R() * .25f);
            var crownC = p.foot + Vector3.up * H * .55f;
            float step = Mathf.Clamp(H / 26f, .32f, .55f), spin = R() * 360;
            int w = 0;
            for (float h = H * .14f; h < H * .97f; h += step * (.85f + R() * .3f), w++)
            {
                float t = h / H; float env = Mathf.Pow(1 - t, .95f) * (.8f + .4f * R());
                int n = 6 + rng.Next(3);
                for (int k = 0; k < n; k++)
                {
                    float az = (spin + w * 47 + k * 360f / n + R() * 25) * Mathf.Deg2Rad;
                    float len = Mathf.Max(.25f, Rmax * env);
                    var shade = Color.Lerp(new Color(.62f, .72f, .78f), Color.white, .35f + .65f * t) * tint;
                    // GolfLeafCards' frond strip, as a flat spray: rises a little, droops, the tip turns up
                    Spray(k % 2 == 1 ? leafNear : leaf, p.foot + Vector3.up * h, az, len, Mathf.Clamp(len * .8f, .35f, 1.7f), crownC, shade);
                }
            }
            // the leader
            Spray(leaf, p.foot + Vector3.up * (H * .93f), 0, H * .09f + .2f, .25f, crownC, tint, true);
        }

        static void Spray(Cell cell, Vector3 start, float az, float len, float width, Vector3 crown, Color tint, bool leader = false)
        {
            int seg = 5; var dirH = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            var b = cell.v.Count;
            var p = start;
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg;
                float e = leader ? 1.45f : (-.35f + .25f * t * t - .25f * Mathf.Sin(t * Mathf.PI));   // droop, then the tip lifts
                var T = leader ? Vector3.up : (dirH * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e)).normalized;
                var S = leader ? new Vector3(Mathf.Cos(az + 1.57f), 0, Mathf.Sin(az + 1.57f)) : Vector3.Cross(Vector3.up, dirH).normalized;
                float wdt = width * (.45f + .55f * Mathf.Sin(Mathf.Clamp01(t * 1.1f) * Mathf.PI * .5f + .3f)) * (1 - t * .45f);
                var lightN = ((p - crown).normalized * .65f + Vector3.up * .45f).normalized;
                var c = tint; c.a = Mathf.Clamp01(.1f + t * .6f);
                // two edges: the spray is a slightly V-shaped plane (shoots hang a little)
                cell.v.Add(p - S * wdt * .5f - Vector3.up * wdt * .12f); cell.uv.Add(new Vector2(t, 0)); cell.n.Add(lightN); cell.c.Add(c); cell.r.Add(new Vector4(start.x, start.y, start.z, len));
                cell.v.Add(p + S * wdt * .5f - Vector3.up * wdt * .12f); cell.uv.Add(new Vector2(t, 1)); cell.n.Add(lightN); cell.c.Add(c); cell.r.Add(new Vector4(start.x, start.y, start.z, len));
                p += T * (len / seg);
            }
            for (int i = 0; i < seg; i++) { int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3; cell.i.Add(a0); cell.i.Add(b0); cell.i.Add(a1); cell.i.Add(a1); cell.i.Add(b0); cell.i.Add(b1); }
        }

        static Texture2D sprayTex;
        /// A spruce spray: a twig along u (v = .5) with side shoots both ways, all clothed in short dark needles; ragged
        /// outline, gaps between shoots. sRGB colours; mips keep coverage.
        static Texture2D SprayTexture()
        {
            if (sprayTex) return sprayTex;
            const int W = 256, Hh = 128; var px = new Color[W * Hh]; var rng = new System.Random(11);
            float R() => (float)rng.NextDouble();
            void Dot(float x, float y, Color c) { int ix = Mathf.RoundToInt(x), iy = Mathf.RoundToInt(y); if (ix < 0 || iy < 0 || ix >= W || iy >= Hh) return; px[iy * W + ix] = c; }
            void Line(float x0, float y0, float x1, float y1, Color c) { int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))) + 1; for (int i = 0; i <= n; i++) { float t = i / (float)n; Dot(Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), c); } }
            Color Needle() { var c = Color.Lerp(new Color(.07f, .16f, .09f), new Color(.17f, .30f, .15f), R()); c.a = 1; return c; }
            void Shoot(float x0, float y0, float ang, float len, float needleLen)
            {
                float dx = Mathf.Cos(ang), dy = Mathf.Sin(ang);
                for (float s = 0; s < len; s += 1.1f)
                {
                    float x = x0 + dx * s, y = y0 + dy * s; float nl = needleLen * (1 - s / len * .5f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float na = ang + side * (.9f + R() * .35f) - .25f;
                        Line(x, y, x + Mathf.Cos(na) * nl, y + Mathf.Sin(na) * nl, Needle());
                    }
                    var tw = new Color(.25f, .19f, .12f, 1); Dot(x, y, tw);
                }
            }
            // main twig, then side shoots out to the ragged edge
            Shoot(2, Hh * .5f, 0, W - 8, 7);
            for (float x = 8; x < W - 14; x += 5 + R() * 4)
            {
                float reach = (Hh * .46f) * Mathf.Sin(Mathf.Clamp01(x / W * 1.1f + .1f) * Mathf.PI * .55f + .5f) * (1 - x / W * .55f) * (.75f + R() * .3f);
                Shoot(x, Hh * .5f, .62f + R() * .2f, reach, 5.5f);
                Shoot(x + 3, Hh * .5f, -.62f - R() * .2f, reach, 5.5f);
            }
            sprayTex = new Texture2D(W, Hh, TextureFormat.RGBA32, 7, false) { name = "Wild spruce spray", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            sprayTex.SetPixels(px, 0);
            int w = W, h = Hh; var cur = px;
            for (int m = 1; m < 7; m++)
            {
                int w2 = Mathf.Max(1, w / 2), h2 = Mathf.Max(1, h / 2); var nxt = new Color[w2 * h2];
                for (int y = 0; y < h2; y++) for (int x = 0; x < w2; x++)
                {
                    Color s = default; float a = 0;
                    for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) { var q = cur[Mathf.Min(h - 1, y * 2 + dy) * w + Mathf.Min(w - 1, x * 2 + dx)]; s += q * q.a; a += q.a; }
                    var o = a > 0 ? s / a : default; o.a = Mathf.Clamp01(a / 4 * (1.3f + m * .15f)); nxt[y * w2 + x] = o;
                }
                sprayTex.SetPixels(nxt, m); cur = nxt; w = w2; h = h2;
            }
            sprayTex.Apply(false, true); return sprayTex;
        }

        static void Tube(Cell cell, System.Func<float, Vector3> path, System.Func<float, float> radius, int rings, int ribs, Color tint, float H, bool callus)
        {
            int sides = ribs * 2; int b = cell.v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings; var c = path(t);
                var tan = (path(Mathf.Min(1, t + .01f)) - path(Mathf.Max(0, t - .01f))).normalized;
                var s1 = Vector3.Cross(tan, Mathf.Abs(tan.y) > .9f ? Vector3.forward : Vector3.up).normalized; var s2 = Vector3.Cross(tan, s1);
                float rad = radius(t);
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2; bool crest = k % 2 == 0;
                    var o = s1 * Mathf.Cos(a) + s2 * Mathf.Sin(a);
                    cell.v.Add(c + o * rad * (crest ? 1.08f : .9f));
                    // the rib's slope: crests face out, the grooves' faces lean to the neighbouring crests
                    cell.n.Add((o + tan * 0).normalized);
                    var col = tint * (crest ? 1.12f : .72f);
                    if (callus) { float h = (c.y - path(0).y); float wood = Mathf.Clamp01(1 - h / .7f); col = Color.Lerp(col, new Color(.17f, .145f, .11f), wood * .8f); }
                    col.a = 0;   // a saguaro does not sway
                    cell.c.Add(col); cell.uv.Add(new Vector2(.5f, .5f));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < sides; k++)
                {
                    int a0 = b + r * (sides + 1) + k, a1 = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1;
                    cell.i.Add(a0); cell.i.Add(b0); cell.i.Add(a1); cell.i.Add(a1); cell.i.Add(b0); cell.i.Add(b1);
                }
        }

        static void Nut(Cell cell, Vector3 at, float r)
        {
            // an octahedron-ish lump is enough at play distance
            Vector3[] d = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int b = cell.v.Count;
            foreach (var v in d) { cell.v.Add(at + v * r * (v.y != 0 ? 1.15f : 1f)); cell.n.Add(v); cell.uv.Add(new Vector2(.5f, .5f)); cell.c.Add(new Color(.45f, .40f, .22f)); }
            int[] f = { 0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5 };
            foreach (var i in f) cell.i.Add(b + i);
        }

        static Texture2D frondTex;
        /// The leaflet comb: 44 narrow leaflets per row, angled toward the frond tip, longest mid-frond; a pale midrib on
        /// each; drier yellow-brown tips; the rachis along v = 0. Mips keep the leaflets' coverage (alpha boosted per level).
        static Texture2D FrondTexture()
        {
            if (frondTex) return frondTex;
            const int W = 512, Hh = 128; int mips = 8;
            var px = new Color[W * Hh];
            var rng = new System.Random(5);
            int count = 44;
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + .5f) / W, v = (y + .5f) / Hh;
                    Color c = new Color(0, 0, 0, 0);
                    if (v < .035f) { c = new Color(.55f, .58f, .30f, 1); }
                    else
                    {
                        // leaflet k starts at u_k on the rachis and runs toward the tip at a slant
                        float slant = .10f, best = 0; Color col = default;
                        for (int k = 0; k < count; k++)
                        {
                            float uk = (k + .5f) / count;
                            float env = Mathf.Pow(Mathf.Sin(Mathf.Clamp01(.08f + uk * .92f) * Mathf.PI), .55f) * (1 - uk * .25f);
                            if (v > env) continue;
                            float along = v / Mathf.Max(env, .01f);              // 0 at the rachis, 1 at the leaflet tip
                            float cu = uk + slant * v;                         // centre line of the leaflet at this v
                            float halfW = (.45f / count) * (1 - along * .85f) * (.85f + .3f * Mathf.Sin(k * 12.9898f));
                            float d = Mathf.Abs(u - cu);
                            float cov = Mathf.Clamp01((halfW - d) * W * .9f + .5f);
                            if (cov > best)
                            {
                                best = cov;
                                float vary = .9f + .2f * Mathf.Sin(k * 7.13f);
                                var g = new Color(.26f, .42f, .16f) * vary;
                                g = Color.Lerp(g, new Color(.40f, .50f, .22f), Mathf.Clamp01(1 - d / Mathf.Max(halfW, 1e-4f)) * .35f);   // the midrib catches light
                                g = Color.Lerp(g, new Color(.55f, .48f, .26f), Mathf.Pow(along, 6) * .7f);                             // drier tips
                                col = g;
                            }
                        }
                        if (best > 0) { c = col; c.a = best; }
                    }
                    px[y * W + x] = c;
                }
            frondTex = new Texture2D(W, Hh, TextureFormat.RGBA32, mips, false) { name = "Wild palm frond", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            frondTex.SetPixels(px, 0);
            int w = W, h = Hh; var cur = px;
            for (int m = 1; m < mips; m++)
            {
                int w2 = Mathf.Max(1, w / 2), h2 = Mathf.Max(1, h / 2); var nxt = new Color[w2 * h2];
                for (int y = 0; y < h2; y++)
                    for (int x = 0; x < w2; x++)
                    {
                        Color s = default; float a = 0;
                        for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) { var q = cur[Mathf.Min(h - 1, y * 2 + dy) * w + Mathf.Min(w - 1, x * 2 + dx)]; s += q * q.a; a += q.a; }
                        var o = a > 0 ? s / a : default; o.a = Mathf.Clamp01(a / 4 * (1.25f + m * .12f));   // keep coverage as it shrinks
                        nxt[y * w2 + x] = o;
                    }
                frondTex.SetPixels(nxt, m); cur = nxt; w = w2; h = h2;
            }
            frondTex.Apply(false, true);
            return frondTex;
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
