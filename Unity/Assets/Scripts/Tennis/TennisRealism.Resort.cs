using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Tennis
{
    /// The resort made real: coconut palms grown as real palms (curved ringed trunks on the Poly Haven palm_tree_bark scan,
    /// pinnate fronds of hanging leaflets, dead fronds, coconuts), broadleaf crowns and shrubs wrapped in photographed
    /// leaf-cluster cards (the golf GolfLeafCards set), the toy bunting/blossom dressing removed, photo materials on the
    /// lawn, paving, clubhouse and sea. TENNIS_REAL_PALMS=0 / TENNIS_REAL_LEAVES=0 per part.
    public sealed partial class TennisRealism
    {
        struct PalmSpot { public Vector3 foot; public float height, radius, yaw; }
        static readonly List<PalmSpot> palmSpots = new();
        struct Plant { public string kind; public Mesh mesh; public Matrix4x4 matrix; public Vector3 scale; }
        static readonly List<Plant> planted = new();

        static bool ResortTrees => Enabled && Part("VENUE") && TennisVenue.Current == TennisVenueKind.Resort;

        /// Called by the botanical batch for every plant: the palms are taken (built here instead).
        internal static bool TakePlant(string kind, Vector3 p, float radius, float height, float yaw)
        {
            if (kind != "PALM" || !ResortTrees || !Part("PALMS")) return false;
            if (new Vector2(p.x, p.z).magnitude > 170) return false;   // far palms stay the kit's (a few pixels tall)
            palmSpots.Add(new PalmSpot { foot = p, height = height, radius = radius, yaw = yaw });
            return true;
        }

        /// Called by the botanical batch for every placed crown (near mesh): broadleaf crowns get photo leaf cards.
        internal static void Planted(string kind, Mesh mesh, Matrix4x4 matrix, Vector3 scale)
        {
            if (!ResortTrees || !Part("LEAVES") || !mesh) return;
            if (!(kind == "CANOPY" || kind == "BUSH_BROAD" || kind.StartsWith("SHRUB"))) return;
            // budget: photo leaves where a player can see leaves (within ~110 m of the court); the island beyond keeps its crowns
            var at = matrix.GetColumn(3);
            if (new Vector2(at.x, at.z * .8f).magnitude > 110) return;
            planted.Add(new Plant { kind = kind, mesh = mesh, matrix = matrix, scale = scale });
        }

        partial void ResortParts()
        {
            Palms();
            LeafCards();
            ResortSurfaces();
        }

        partial void VenueSweep()
        {
            if (venue == TennisVenueKind.Resort) ResortSweep();
            else if (venue == TennisVenueKind.Skyscraper) RooftopSweep();
            else CraterSweep();
        }

        bool karstHazed;
        void ResortSweep()
        {
            // Majestic's party dressing: pennant bunting and candy blossoms (the gulls and boats stay)
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r.enabled && (r.name == "Majestic bunting" || r.name == "Majestic blossoms")) r.enabled = false;
                // the karst islands 1-6 km out: air between us and them (fog is off game-wide), softer shadows, less streak paint
                else if (!karstHazed && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "GolfArcade/DistantScenery")
                {
                    var m = r.sharedMaterial;
                    if (m.HasProperty("_Tint")) m.SetColor("_Tint", new Color(.80f, .87f, .96f));
                    if (m.HasProperty("_AmbientScale")) m.SetFloat("_AmbientScale", 1.25f);
                    if (m.HasProperty("_SunScale")) m.SetFloat("_SunScale", .85f);
                    if (m.HasProperty("_Streaks")) m.SetFloat("_Streaks", .15f);
                    karstHazed = true;
                }
            }
        }

        // =================================================================================== palms
        static Texture2D frondTex;
        /// A pinnate frond's leaflet comb: rows of narrow leaflets leaving the rachis (v = 0) and slanting toward the tip.
        /// Mips keep the leaflets' coverage (each level's alpha is boosted) so a palm across the court keeps its fronds.
        static Texture2D FrondTexture()
        {
            if (frondTex) return frondTex;
            const int W = 256, H = 128, N = 14;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Palm leaflet comb", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            tex.wrapModeV = TextureWrapMode.Clamp;
            var px = new Color[W * H];
            var rng = new System.Random(7);
            var len = new float[N]; var shade = new float[N]; var split = new float[N];
            for (int k = 0; k < N; k++) { len[k] = .78f + (float)rng.NextDouble() * .22f; shade[k] = .82f + (float)rng.NextDouble() * .3f; split[k] = (float)rng.NextDouble(); }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + .5f) / W, v = (y + .5f) / H;
                    Color c = new Color(0, 0, 0, 0);
                    for (int k = 0; k < N; k++)
                    {
                        // the leaflet's centre line slants forward (toward +u) and bows slightly
                        float u0 = (k + .5f) / N + .42f * v + .05f * v * v;
                        float du = Mathf.Repeat(u - u0 + .5f, 1) - .5f;
                        if (v > len[k]) continue;
                        float t = v / len[k];
                        float half = .021f * Mathf.Sin(Mathf.Clamp01(t * 1.15f + .05f) * Mathf.PI) * (1 - t * .25f) + .0015f;
                        float d = Mathf.Abs(du);
                        if (d > half) continue;
                        float mid = 1 - d / half;                                   // 1 on the leaflet's own midrib
                        float a = Mathf.Clamp01((half - d) * W * .9f);
                        // colour: deep glossy green, paler midrib, yellowing and a dry tip on some
                        var g = new Color(.10f, .21f, .045f) * shade[k];
                        g = Color.Lerp(g, new Color(.24f, .33f, .09f), Mathf.Pow(mid, 6) * .6f);
                        g = Color.Lerp(g, new Color(.36f, .32f, .12f), Mathf.Clamp01((t - .82f) / .18f) * (split[k] > .6f ? .8f : .25f));
                        g *= .85f + .15f * Mathf.Sin(t * 40 + k);                // fine longitudinal veins
                        g.a = a;
                        if (a > c.a) c = g;
                    }
                    // the rachis itself along v = 0
                    if (v < .035f) { var r = new Color(.30f, .30f, .13f, 1); c = r; }
                    px[y * W + x] = c;
                }
            tex.SetPixels(px, 0);
            // coverage-keeping mips
            int mw = W, mh = H; var prev = px;
            for (int level = 1; level < tex.mipmapCount; level++)
            {
                int nw = Mathf.Max(1, mw / 2), nh = Mathf.Max(1, mh / 2);
                var next = new Color[nw * nh];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                    {
                        Color s = Color.clear; float aw = 0;
                        for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                            {
                                var q = prev[Mathf.Min(mh - 1, y * 2 + dy) * mw + Mathf.Min(mw - 1, x * 2 + dx)];
                                s.r += q.r * q.a; s.g += q.g * q.a; s.b += q.b * q.a; aw += q.a;
                            }
                        float a = aw / 4;
                        var o = aw > 0 ? new Color(s.r / aw, s.g / aw, s.b / aw, 0) : Color.clear;
                        o.a = Mathf.Clamp01(a * 1.55f);
                        next[y * nw + x] = o;
                    }
                tex.SetPixels(next, level); prev = next; mw = nw; mh = nh;
            }
            tex.Apply(false, true);
            return frondTex = tex;
        }

        void Palms()
        {
            if (palmSpots.Count == 0) return;
            var spots = palmSpots.ToArray(); palmSpots.Clear();
            var leafShader = Resources.Load<Shader>("Course/Shaders/GolfLeafCards");
            var fronds = new Material(leafShader) { name = "Real palm fronds" }; owned.Add(fronds);
            fronds.SetTexture("_BaseMap", FrondTexture()); fronds.SetFloat("_Cutoff", .42f); fronds.SetFloat("_Translucency", .9f);
            var bark = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Real palm bark" }; owned.Add(bark);
            var barkC = Resources.Load<Texture2D>("MapPolish/PalmBark_C"); var barkN = Resources.Load<Texture2D>("MapPolish/PalmBark_N");
            if (barkC) bark.SetTexture("_BaseMap", barkC);
            if (barkN) { bark.SetTexture("_BumpMap", barkN); bark.SetFloat("_BumpScale", 1.2f); bark.EnableKeyword("_NORMALMAP"); }
            bark.SetColor("_BaseColor", new Color(.78f, .74f, .68f)); bark.SetFloat("_Smoothness", .12f);
            var nut = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Coconuts" }; owned.Add(nut);
            nut.SetColor("_BaseColor", new Color(.30f, .27f, .09f)); nut.SetFloat("_Smoothness", .35f);

            var cells = new Dictionary<Vector2Int, (MeshBuild trunk, MeshBuild leaf, MeshBuild nuts)>();
            var rng = new System.Random(2411);
            float R() => (float)rng.NextDouble();
            int frondCount = 0;
            foreach (var s in spots)
            {
                var key = new Vector2Int(Mathf.FloorToInt(s.foot.x / 30f), Mathf.FloorToInt(s.foot.z / 30f));
                if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = (new MeshBuild(), new MeshBuild(), new MeshBuild());
                float h = s.height * (.92f + R() * .16f);
                // the trunk leans away from the court and bows back up toward the light
                float leanA = s.yaw * Mathf.Deg2Rad + R() * 6.28f;
                var away = new Vector3(s.foot.x, 0, s.foot.z).normalized; if (away.sqrMagnitude < .1f) away = new Vector3(Mathf.Cos(leanA), 0, Mathf.Sin(leanA));
                var leanDir = (away * .7f + new Vector3(Mathf.Cos(leanA), 0, Mathf.Sin(leanA)) * .5f).normalized;
                float lean = h * (.07f + R() * .1f);
                Vector3 P(float t) => s.foot + Vector3.up * (h * t) + leanDir * (lean * (1.6f * t - .75f * t * t)) + Vector3.Cross(Vector3.up, leanDir) * (h * .02f * Mathf.Sin(t * 3.1f + leanA));
                const int rings = 14, sides = 8;
                int start = cell.trunk.V.Count; float vAcc = 0; Vector3 prevC = P(0);
                for (int j = 0; j <= rings; j++)
                {
                    float t = j / (float)rings; var c = P(t);
                    var fwd = (P(Mathf.Min(1, t + .02f)) - P(Mathf.Max(0, t - .02f))).normalized;
                    var a1 = Vector3.Cross(fwd, Vector3.right).normalized; var a2 = Vector3.Cross(fwd, a1);
                    float r = Mathf.Lerp(.23f, .15f, t) + .14f * Mathf.Exp(-t * 18) + .012f * Mathf.Sin(t * h * 9.5f);   // bole at the foot, leaf-scar rings
                    if (t > .95f) r *= 1.15f;                                                                              // the crown shaft
                    vAcc += (c - prevC).magnitude; prevC = c;
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k / (float)sides * Mathf.PI * 2;
                        var o = a1 * Mathf.Cos(a) + a2 * Mathf.Sin(a);
                        cell.trunk.V.Add(c + o * r); cell.trunk.U.Add(new Vector2(k / (float)sides * 2, vAcc / 1.1f)); cell.trunk.C.Add(Color.white);
                    }
                }
                for (int j = 0; j < rings; j++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a0 = start + j * (sides + 1) + k, a1i = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1;
                        cell.trunk.T.Add(a0); cell.trunk.T.Add(b0); cell.trunk.T.Add(b1); cell.trunk.T.Add(a0); cell.trunk.T.Add(b1); cell.trunk.T.Add(a1i);
                    }
                var crown = P(1) + Vector3.up * .15f;
                // fronds: young ones up, old ones drooping; a few dead ones hang against the trunk
                int n = 16 + rng.Next(6);
                float crownR = Mathf.Clamp(s.radius * .95f, 3.4f, 5.2f);
                for (int f = 0; f < n; f++)
                {
                    float az = (f + R() * .6f) / n * Mathf.PI * 2 + leanA;
                    float age = R();
                    float elev = Mathf.Lerp(55, -38, age) * Mathf.Deg2Rad;
                    float L = crownR * (.8f + R() * .3f) * (age < .15f ? .75f : 1);
                    Frond(cell.leaf, crown, az, elev, L, age, R(), false);
                    frondCount++;
                }
                for (int d = 0; d < 2 + rng.Next(2); d++)
                    Frond(cell.leaf, crown - Vector3.up * .25f, R() * 6.28f, -72 * Mathf.Deg2Rad, crownR * .55f, 1, R(), true);
                // coconuts under the crown
                int nuts = 3 + rng.Next(5);
                for (int k = 0; k < nuts; k++)
                {
                    float a = R() * 6.28f; var at = crown - Vector3.up * (.25f + R() * .2f) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (.2f + R() * .1f);
                    Sphere(cell.nuts, at, .11f + R() * .03f);
                }
            }
            int tris = 0;
            foreach (var kv in cells)
            {
                var g = new GameObject("Real palms " + kv.Key).transform; g.SetParent(root, false);
                Piece(g, "Palm trunks", kv.Value.trunk.Mesh("Palm trunks"), bark, true);
                Piece(g, "Palm fronds", kv.Value.leaf.MeshKeepNormals("Palm fronds"), fronds, true);
                Piece(g, "Coconuts", kv.Value.nuts.Mesh("Coconuts"), nut, true);
                tris += (kv.Value.trunk.T.Count + kv.Value.leaf.T.Count + kv.Value.nuts.T.Count) / 3;
            }
            Debug.Log($"[TennisRealism] {spots.Length} real palms, {frondCount} fronds, {tris} triangles in {cells.Count} cells");
        }

        /// One frond: the rachis arcs out from the crown and sags under its weight; two rows of leaflets hang from it in a V.
        static void Frond(MeshBuild m, Vector3 crown, float az, float elev, float length, float age, float seed, bool dead)
        {
            var dirH = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            var d0 = (dirH * Mathf.Cos(elev) + Vector3.up * Mathf.Sin(elev)).normalized;
            float sag = dead ? .15f : Mathf.Lerp(.35f, .9f, age);
            const int segs = 8;
            var pts = new Vector3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                pts[i] = crown + d0 * (length * t) - Vector3.up * (sag * length * t * t * .55f);
            }
            // leaflet colour per frond: younger fronds a fresher green, old ones dull/yellowing, dead ones brown
            Color tint = dead ? new Color(.95f, .62f, .32f, 1) : Color.Lerp(new Color(1.05f, 1.08f, .95f), new Color(1.1f, .98f, .72f), age * age) * (.9f + seed * .2f);
            if (dead) tint = new Color(1.6f, 1.15f, .70f, 1);
            float droop = dead ? 80 : Mathf.Lerp(28, 48, age);      // the V of the leaflets below the rachis
            for (int side = -1; side <= 1; side += 2)
            {
                int start = m.V.Count;
                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    var fwd = (pts[Mathf.Min(segs, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                    var lateral = Vector3.Cross(Vector3.up, fwd).normalized * side;
                    var leafDir = Quaternion.AngleAxis(-droop * side, fwd) * lateral;     // hang down and out
                    float w = (dead ? .45f : .95f) * Mathf.Sin(Mathf.Clamp01(t * 1.1f + .06f) * Mathf.PI) * (1 - t * .35f) + .05f;
                    var nrm = Vector3.Cross(fwd, leafDir).normalized * side; if (nrm.y < 0) nrm = -nrm;
                    var lightN = (nrm * .6f + Vector3.up * .5f + lateral * .2f).normalized;
                    float windW = Mathf.Clamp01(t * 1.2f);
                    var c0 = tint; c0.a = windW * .6f; var c1 = tint; c1.a = windW;
                    m.V.Add(pts[i]); m.U.Add(new Vector2(t * length / 1.1f, 0)); m.C.Add(c0); m.N.Add(lightN);
                    m.V.Add(pts[i] + leafDir * w); m.U.Add(new Vector2(t * length / 1.1f, 1)); m.C.Add(c1); m.N.Add(lightN);
                }
                for (int i = 0; i < segs; i++)
                {
                    int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
                    m.T.Add(a); m.T.Add(b); m.T.Add(d); m.T.Add(a); m.T.Add(d); m.T.Add(c);
                }
            }
        }

        static void Sphere(MeshBuild m, Vector3 c, float r)
        {
            const int lat = 5, lon = 8; int start = m.V.Count;
            for (int i = 0; i <= lat; i++)
                for (int j = 0; j <= lon; j++)
                {
                    float th = i / (float)lat * Mathf.PI, ph = j / (float)lon * Mathf.PI * 2;
                    var n = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    m.V.Add(c + Vector3.Scale(n, new Vector3(r, r * 1.12f, r))); m.U.Add(new Vector2(j / (float)lon, i / (float)lat)); m.C.Add(Color.white);
                }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = start + i * (lon + 1) + j, b = a + 1, d = a + lon + 1, e = d + 1;
                    m.T.Add(a); m.T.Add(b); m.T.Add(e); m.T.Add(a); m.T.Add(e); m.T.Add(d);
                }
        }

        // =================================================================================== leaf cards
        void LeafCards()
        {
            if (planted.Count == 0) return;
            var list = planted.ToArray(); planted.Clear();
            // GolfLeafCards is the golf session's builder (ambientCG LeafSet024 + LeafSet005 photo twigs); its constructor is
            // keyed to a hole, so it is made here by reflection with a fixed seed.
            object cards = null;
            try { cards = System.Activator.CreateInstance(typeof(GolfArcade.Course.GolfLeafCards), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new object[] { 77 }, null); }
            catch (System.Exception e) { Debug.LogWarning("[TennisRealism] leaf cards unavailable: " + e.Message); }
            if (cards == null || !Resources.Load<Texture2D>("MapPolish/LeafCards_C")) return;
            var lc = (GolfArcade.Course.GolfLeafCards)cards;
            foreach (var p in list) lc.Add(p.kind == "CANOPY" ? "CANOPY" : "SHRUB_0", p.mesh, p.matrix, p.scale);
            var meshes = new List<Mesh>(); var mats = new List<Material>();
            var parent = new GameObject("Real leaf cards").transform; parent.SetParent(root, false);
            lc.Build(parent, meshes, mats);
            owned.AddRange(meshes); owned.AddRange(mats);
            // the faceted crowns stay inside as the shaded core: darker so they read as depth, not as a second skin
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial && r.sharedMaterial.name == "Tennis spatial botanical vertex palette")
                { r.sharedMaterial.SetColor("_BaseColor", new Color(.62f, .66f, .6f)); break; }
            Debug.Log($"[TennisRealism] leaf cards on {list.Length} crowns and shrubs");
        }

        // =================================================================================== surfaces (lawn, paving, clubhouse, sea)
        void ResortSurfaces()
        {
            var lawn = PhotoMat("Real lawn", "Turf008", new Color(.133f, .236f, .026f), new Color(.105f, .20f, .045f), .42f, .14f, .9f);
            lawn.SetFloat("_TopOnly", 1); lawn.SetFloat("_Stripes", 2.6f); lawn.SetVector("_StripeDir", new Vector4(0, 1, 0, 0)); lawn.SetFloat("_Variation", .25f);
            var paving = PhotoMat("Real limestone pavers", "TennisPavers", new Color(.21f, .195f, .161f), new Color(.46f, .44f, .39f), .5f, .22f, .9f);
            paving.SetFloat("_TopOnly", 1);
            var stone = PhotoMat("Real cut limestone", "TennisStucco", new Color(.681f, .652f, .629f), new Color(.70f, .67f, .60f), .55f, .2f, 1.1f);
            // timber: pergola, benches, teak (Poly Haven brown_planks_09, CC0, via the bowling session)
            var timber = PhotoMat("Real weathered teak", "TennisPlanks", new Color(.333f, .248f, .159f), new Color(.30f, .19f, .11f), .9f, .25f, .8f);
            int n = SwapWhere(m => m == "Resort timber" || m == "Crafted resort oiled teak", timber)
                  + SwapWhere(m => m == "Bleacher limestone" || m == "Crafted resort ashlar walls" || m == "Resort walkway cut limestone", stone)
                  + SwapWhere(m => m.StartsWith("TropicalV3_009"), lawn)
                  + SwapWhere(m => m.StartsWith("TropicalV3_010"), paving)
                  + SwapWhere(m => m.StartsWith("TropicalV3_027") || m.StartsWith("TropicalV3_019") || m == "Resort cut stone" || m == "Crafted resort limestone", stone);
            // the sea: the photographed sky in a calmer, deeper water
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                    if (m && m.name == "Resort sea" && !seaDone)
                    {
                        seaDone = true;
                        m.SetColor("_Shallow", new Color(.03f, .36f, .38f)); m.SetColor("_Deep", new Color(.012f, .10f, .20f));
                        m.SetColor("_Sky", new Color(.45f, .58f, .70f));
                        if (refl) { m.SetTexture("_SkyMap", refl); m.SetFloat("_ReflectionWeight", .42f); }
                        m.SetFloat("_Sparkle", .8f); m.SetFloat("_SunSheen", 1.1f);
                    }
            // the clubhouse: lime-washed stucco walls and clay pantile roof (Poly Haven white_stucco / clay_roof_tiles, CC0)
            var stucco = PhotoMat("Real clubhouse stucco", "TennisStucco", new Color(.681f, .652f, .629f), new Color(.86f, .83f, .76f), .9f, .12f, 1.2f);
            var tiles = PhotoMat("Real clubhouse roof tiles", "TennisRoof", new Color(.115f, .038f, .014f), new Color(.42f, .17f, .09f), .9f, .18f, 1.3f);
            // which slot is the roof: the sub-mesh that sits highest (the clubhouse is one renderer, a sub-mesh per role)
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mats = r.sharedMaterials; var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || mats.Length < 4 || !System.Array.Exists(mats, m => m && m.name.StartsWith("Clubhouse role "))) continue;
                var mesh = mf.sharedMesh; int roof = -1; float best = float.MinValue;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
                {
                    if (!mats[i] || !mats[i].name.StartsWith("Clubhouse role ")) continue;
                    var lb = mesh.GetSubMesh(i).bounds; var l2w = r.transform.localToWorldMatrix;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = l2w.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2 & 1) * 2 - 1)));
                        lo = Mathf.Min(lo, corner.y); hi = Mathf.Max(hi, corner.y);
                    }
                    sb.Append($" {mats[i].name.Substring(15)}:{lo:F1}-{hi:F1}");
                    if (mats[i].name == "Clubhouse role 7") continue;
                    if (lo > best && hi - lo > .8f) { best = lo; roof = i; }
                }
                Debug.Log("[TennisRealism] clubhouse sub-mesh heights" + sb + " -> roof " + (roof >= 0 ? mats[roof].name : "none"));
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue; string nm = mats[i].name;
                    if (i == roof) { mats[i] = tiles; n++; }
                    else if (nm == "Clubhouse role 3" || nm == "Clubhouse role 11" || nm == "Clubhouse role 12" || nm == "Clubhouse role 15" || nm == "Clubhouse role 1") { mats[i] = stucco; n++; }
                }
                r.sharedMaterials = mats;
            }
            Debug.Log($"[TennisRealism] resort surfaces: {n} material slots on photo materials");
        }
        bool seaDone;

        Material PhotoMat(string name, string photo, Color mean, Color tint, float scale, float smooth, float normal)
        {
            var m = new Material(Resources.Load<Shader>("Tennis/Shaders/TennisRealSurface")) { name = name }; owned.Add(m);
            m.SetTexture("_Albedo", Resources.Load<Texture2D>("MapPolish/" + photo + "_C"));
            m.SetTexture("_Normal", Resources.Load<Texture2D>("MapPolish/" + photo + "_N"));
            m.SetColor("_Mean", mean); m.SetColor("_Tint", tint); m.SetFloat("_Scale", scale); m.SetFloat("_Smoothness", smooth); m.SetFloat("_NormalStrength", normal);
            return m;
        }

        int SwapWhere(System.Func<string, bool> match, Material to)
        {
            int count = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] && match(mats[i].name)) { mats[i] = to; changed = true; count++; }
                if (changed) r.sharedMaterials = mats;
            }
            return count;
        }

        /// TENNIS_REAL_CENSUS=1: every visible material, its shader, how many renderers and where (to pick targets).
        partial void LateCensus()
        {
            if (Env("TENNIS_REAL_CENSUS") != "1") return;
            var map = new SortedDictionary<string, (int n, Bounds b, string shader)>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) continue;
                    var key = m.name + " | " + r.name;
                    if (key.Length > 90) key = key.Substring(0, 90);
                    if (map.TryGetValue(key, out var e)) { e.b.Encapsulate(r.bounds); map[key] = (e.n + 1, e.b, e.shader); }
                    else map[key] = (1, r.bounds, m.shader ? m.shader.name : "-");
                }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in map) sb.Append($"  {kv.Key} x{kv.Value.n} [{kv.Value.shader}] centre {kv.Value.b.center:F0} size {kv.Value.b.size:F0}\n");
            Debug.Log("[TennisRealism] census:\n" + sb);
        }
    }
}
