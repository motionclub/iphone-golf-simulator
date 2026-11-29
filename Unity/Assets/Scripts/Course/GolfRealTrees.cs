using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// The species GolfRealTrees can build. Heights are yards; each has a default crown when crownRadius is 0.
    public enum RealTree
    {
        Oak, Lime, FieldMaple,                   // broadleaf, from the Meadow pass (photo leaf cards, ambientCG LeafCards_C)
        CoconutPalm, RoyalPalm, VolcanicPalm,    // palms: ringed / smooth trunks, crowns of bent frond strips
        StonePine, Cypress,                      // Mediterranean (Cliffside)
        Rainforest, Banana, Monstera,            // tropical canopy + understorey (Wild Isles)
        VolcanicScrub,                           // tough low scrub (Magma)
    }

    /// map-polish shared kit (11-24): real trees for every course, at the quality of the Meadow pass.
    ///
    ///   var kit = new GolfRealTrees(seed) { Ground = (x, z) => myGroundY };   // Ground optional: else a downward raycast
    ///   kit.Plant(RealTree.Oak, rootPosition, heightYards);                     // crownRadius 0 = species default
    ///   kit.ReplaceRenderer(kitTreeRenderer, RealTree.CoconutPalm);             // from its bounds; hides it
    ///   var root = kit.Build(parentTransform);                                  // batched meshes in 120 yd cells
    ///
    /// Every tree is built from code: a flared trunk and limbs (6-8 sided tubes on a bark scan, world triplanar GolfRock),
    /// foliage as photo cards (GolfLeafCards: alpha test, two sided, wind from the game's _GolfWind, light through leaves)
    /// laid as clumps at branch ends (broadleaf, pines), as bent V-folded strips (palm fronds, banana leaves) or as single
    /// leaves on stalks (monstera). Per-tree hue and shade. Far = fewer, bigger cards and no twigs (Plant(..., far: true) or
    /// FarFrom/FarDistance). Soft contact shadows (GolfRealTreeShadow decals) under every crown and trunk.
    /// Textures (Resources/MapPolish): LeafCards_C (ambientCG LeafSet024/005), LeafCards_RealTrees (composed from Poly Haven
    /// fern_02, island_tree_01, potted_plant_02, fir_tree_01; tools/realtrees_atlas.py), WildBark (bark_brown_02), PalmBark
    /// (palm_tree_bark), PineBark (pine_tree_01 bark). All CC0.
    public sealed class GolfRealTrees
    {
        // ------------------------------------------------------------------ public API
        /// Ground height at (x, z) for the contact shadows (null: raycast down onto any collider, else the plant's y).
        public Func<float, float, float> Ground;
        /// Trees farther than FarDistance from FarFrom are built as the cheap far version (when FarFrom is set).
        public Vector3? FarFrom; public float FarDistance = 160;
        /// Soft ground darkening under crowns and round trunks (on by default).
        public bool ContactShadows = true;
        /// Multiply every foliage tint (course grade: e.g. a drier, yellower or darker canopy).
        public Color FoliageTint = Color.white;
        /// Name prefix of the built objects.
        public string Name = "Real trees";

        public GolfRealTrees(int seed = 1) { baseSeed = seed; }

        /// Plant one tree. root = where the trunk meets the ground; height in yards (canopy top); crownRadius 0 = default.
        public void Plant(RealTree species, Vector3 root, float height, float crownRadius = 0, int seed = -1, bool? far = null)
        {
            bool isFar = far ?? (FarFrom.HasValue && Vector3.Distance(FarFrom.Value, root) > FarDistance);
            plants.Add(new Spot { kind = species, p = root, h = height, r = crownRadius, seed = seed >= 0 ? seed : baseSeed * 7919 + plants.Count * 104729, far = isFar });
        }

        /// Swap an existing low-poly tree in place: root at the bottom centre of its bounds, height = bounds height,
        /// crown = half its widest extent. Hides the renderer (keeps its collider, if any).
        public void ReplaceRenderer(Renderer r, RealTree species, int seed = -1, bool hide = true)
        {
            if (!r) return; ReplaceBounds(r.bounds, species, seed); if (hide) r.enabled = false;
        }
        public void ReplaceBounds(Bounds b, RealTree species, int seed = -1)
        {
            float crown = Mathf.Max(b.size.x, b.size.z) * .5f;
            Plant(species, new Vector3(b.center.x, b.min.y, b.center.z), b.size.y, IsPalm(species) || species == RealTree.Cypress ? 0 : crown, seed);
        }

        /// Add a soft ground shadow yourself (walls, rocks...). Strength 0..1.
        public void AddContactShadow(Vector3 centre, float radius, float strength) => shadows.Add((centre, radius, strength));

        /// Build everything planted so far under `parent` (world space). Returns the root (it owns and frees its meshes).
        public GameObject Build(Transform parent)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var s in plants) Tree(s);
            var root = new GameObject(Name); root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); root.transform.localScale = Vector3.one;
            var owner = root.AddComponent<GolfRealTreesOwner>();
            foreach (var kv in wood) foreach (var c in kv.Value.Values) Emit(root.transform, owner, Name + " wood", c, WoodMaterial(kv.Key, owner), true, false);
            foreach (var kv in foliage) foreach (var c in kv.Value.Values) Emit(root.transform, owner, Name + " foliage", c, FoliageMaterial(kv.Key, owner), true, true);
            if (ContactShadows) BuildShadows(root.transform, owner);
            Shader.SetGlobalFloat("_GolfLeafCore", 1);
            Debug.Log($"[RealTrees] {Name}: {Summary()} built in {watch.ElapsedMilliseconds} ms");
            return root;
        }

        public int Trees, FarTrees, Cards, WoodTris, ShadowQuads;
        public readonly Dictionary<RealTree, (int trees, int cards, int woodTris)> PerSpecies = new();
        public string Summary()
        {
            var sb = new System.Text.StringBuilder($"{Trees} trees ({FarTrees} far), {Cards} cards ({Cards * 2} tris), wood {WoodTris} tris, {ShadowQuads} shadow quads;");
            foreach (var kv in PerSpecies) sb.Append($" {kv.Key} {kv.Value.trees}x ~{(kv.Value.cards * 2 + kv.Value.woodTris) / Mathf.Max(1, kv.Value.trees)} tris;");
            return sb.ToString();
        }

        public static bool IsPalm(RealTree t) => t is RealTree.CoconutPalm or RealTree.RoyalPalm or RealTree.VolcanicPalm;
        /// A sensible default height (yards) for a species, for callers without one.
        public static float DefaultHeight(RealTree t) => t switch
        {
            RealTree.Oak => 12, RealTree.Lime => 13, RealTree.FieldMaple => 8, RealTree.CoconutPalm => 11, RealTree.RoyalPalm => 15,
            RealTree.VolcanicPalm => 7, RealTree.StonePine => 13, RealTree.Cypress => 14, RealTree.Rainforest => 20,
            RealTree.Banana => 5, RealTree.Monstera => 1.4f, RealTree.VolcanicScrub => 2, _ => 10,
        };

        // ------------------------------------------------------------------ internals
        struct Spot { public RealTree kind; public Vector3 p; public float h, r; public int seed; public bool far; }
        enum Wood { Bark, PaleBark, Palm, PalmGrey, PalmDark, Crownshaft, BananaStem, Pine, Coconut }
        enum Leaf { Broadleaf, Atlas }
        /// UV rects in LeafCards_RealTrees (pixels, image y down; see tools/realtrees_atlas.py)
        static readonly Dictionary<string, RectInt> Regions = new()
        {
            ["FrondA"] = new(0, 0, 256, 1024), ["FrondB"] = new(256, 0, 256, 1024), ["FrondDead"] = new(512, 0, 256, 1024), ["FrondC"] = new(768, 0, 256, 1024),
            ["BananaA"] = new(0, 1024, 256, 1024), ["BananaB"] = new(256, 1024, 256, 1024),
            ["MonsteraA"] = new(512, 1024, 512, 512), ["MonsteraB"] = new(512, 1536, 512, 512),
            ["SprayA"] = new(1024, 0, 512, 512), ["SprayB"] = new(1024, 512, 512, 512), ["PineA"] = new(1024, 1024, 512, 512), ["PineB"] = new(1024, 1536, 512, 512),
            ["CypressA"] = new(1536, 0, 512, 512), ["CypressB"] = new(1536, 512, 512, 512), ["Scrub"] = new(1536, 1024, 512, 512), ["SprayDark"] = new(1536, 1536, 512, 512),
        };
        static Rect UV(string name) { var r = Regions[name]; return new Rect(r.x / 2048f, 1 - (r.y + r.height) / 2048f, r.width / 2048f, r.height / 2048f); }

        sealed class Cell
        {
            public readonly List<Vector3> v = new(), n = new();
            public readonly List<Vector2> uv = new();
            public readonly List<Color> c = new();
            public readonly List<int> t = new();
        }
        readonly int baseSeed;
        readonly List<Spot> plants = new();
        readonly List<(Vector3 c, float r, float s)> shadows = new();
        readonly Dictionary<Wood, Dictionary<Vector2Int, Cell>> wood = new();
        readonly Dictionary<Leaf, Dictionary<Vector2Int, Cell>> foliage = new();
        System.Random rng; Spot cur; int curCards, curWood;
        float R() => (float)rng.NextDouble();
        Vector3 RU() { var p = new Vector3(R() * 2 - 1, R() * 2 - 1, R() * 2 - 1); return p.sqrMagnitude > 1e-4f ? p.normalized : Vector3.up; }
        static Cell At<K>(Dictionary<K, Dictionary<Vector2Int, Cell>> d, K key, Vector3 p)
        {
            if (!d.TryGetValue(key, out var cells)) d[key] = cells = new Dictionary<Vector2Int, Cell>();
            var k = new Vector2Int(Mathf.FloorToInt(p.x / 120f), Mathf.FloorToInt(p.z / 120f));
            if (!cells.TryGetValue(k, out var c)) cells[k] = c = new Cell();
            return c;
        }
        static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, float t) { float u = 1 - t; return u * u * a + 2 * u * t * b + t * t * c; }

        void Tree(Spot s)
        {
            rng = new System.Random(s.seed); cur = s; curCards = 0; curWood = 0;
            switch (s.kind)
            {
                case RealTree.Oak: case RealTree.Lime: case RealTree.FieldMaple: Broadleaf(s); break;
                case RealTree.Rainforest: Rainforest(s); break;
                case RealTree.StonePine: StonePine(s); break;
                case RealTree.Cypress: Cypress(s); break;
                case RealTree.CoconutPalm: case RealTree.RoyalPalm: case RealTree.VolcanicPalm: Palm(s); break;
                case RealTree.Banana: Banana(s); break;
                case RealTree.Monstera: Monstera(s); break;
                case RealTree.VolcanicScrub: Scrub(s); break;
            }
            Trees++; if (s.far) FarTrees++;
            PerSpecies.TryGetValue(s.kind, out var st); PerSpecies[s.kind] = (st.trees + 1, st.cards + curCards, st.woodTris + curWood);
        }

        // ------------------------------------------------------------------ wood
        /// A tapered tube along a quadratic curve, every triangle wound outward. bump: ring ridges (palm leaf scars).
        void Tube(Wood w, Vector3 a, Vector3 b, Vector3 c, float r0, float r1, int rings, float flare, int sides = 6, float bump = 0, float bulge = 0)
        {
            var cell = At(wood, w, a); int first = cell.v.Count;
            var axis = new Vector3[rings + 1];
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings; var p = Bez(a, b, c, t); axis[i] = p;
                var tan = (Bez(a, b, c, Mathf.Min(1, t + .02f)) - Bez(a, b, c, Mathf.Max(0, t - .02f))).normalized;
                var refv = Mathf.Abs(tan.y) > .9f ? Vector3.right : Vector3.up;
                var side = Vector3.Cross(tan, refv).normalized; var up2 = Vector3.Cross(side, tan);
                float r = Mathf.Lerp(r0, r1, t) * (i == 0 ? flare : i == 1 ? 1 + (flare - 1) * .3f : 1);
                r *= 1 + bulge * Mathf.Sin(t * Mathf.PI) + (bump > 0 && i > 1 ? bump * (i % 2) : 0);
                for (int k = 0; k < sides; k++) { float ang = k * Mathf.PI * 2 / sides; cell.v.Add(p + (side * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * r); }
            }
            for (int i = 0; i < rings; i++)
                for (int k = 0; k < sides; k++)
                {
                    int p0 = first + i * sides + k, p1 = first + i * sides + (k + 1) % sides, q0 = p0 + sides, q1 = p1 + sides;
                    var mid = (axis[i] + axis[i + 1]) * .5f; Outward(cell, p0, q0, p1, mid); Outward(cell, p1, q0, q1, mid);
                }
            int tris = rings * sides * 2; WoodTris += tris; curWood += tris;
        }
        static void Outward(Cell c, int a, int b, int d, Vector3 axis)
        {
            var n = Vector3.Cross(c.v[b] - c.v[a], c.v[d] - c.v[a]); var mid = (c.v[a] + c.v[b] + c.v[d]) / 3f;
            if (Vector3.Dot(n, mid - axis) < 0) { c.t.Add(a); c.t.Add(d); c.t.Add(b); } else { c.t.Add(a); c.t.Add(b); c.t.Add(d); }
        }
        static Mesh ico;
        void Ball(Wood w, Vector3 at, float r)
        {
            if (!ico) ico = Icosphere(1);
            var cell = At(wood, w, at); int b = cell.v.Count;
            foreach (var p in ico.vertices) cell.v.Add(at + Vector3.Scale(p, new Vector3(1, 1.15f, 1)) * r);
            foreach (int i in ico.triangles) cell.t.Add(b + i);
            int tris = ico.triangles.Length / 3; WoodTris += tris; curWood += tris;
        }

        // ------------------------------------------------------------------ foliage primitives
        /// One square card (clump leaves, tufts). light = the lighting normal (round crowns light as a volume).
        void Card(Leaf atlas, Rect uv, Vector3 p, Vector3 facing, float size, float roll, Vector3 light, Color tint)
        {
            var cell = At(foliage, atlas, p);
            var side = Vector3.Cross(facing, Mathf.Abs(facing.y) > .9f ? Vector3.right : Vector3.up).normalized; var upv = Vector3.Cross(side, facing);
            float s = size * .5f;
            var e1 = (side * Mathf.Cos(roll) + upv * Mathf.Sin(roll)) * s; var e2 = (-side * Mathf.Sin(roll) + upv * Mathf.Cos(roll)) * s;
            int b = cell.v.Count;
            cell.v.Add(p - e1 - e2); cell.v.Add(p + e1 - e2); cell.v.Add(p + e1 + e2); cell.v.Add(p - e1 + e2);
            cell.uv.Add(new Vector2(uv.xMin, uv.yMin)); cell.uv.Add(new Vector2(uv.xMax, uv.yMin)); cell.uv.Add(new Vector2(uv.xMax, uv.yMax)); cell.uv.Add(new Vector2(uv.xMin, uv.yMax));
            for (int i = 0; i < 4; i++) { cell.n.Add(light); cell.c.Add(tint * FoliageTint); }
            cell.t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            Cards++; curCards++;
        }
        /// A clump: `count` cards on a sphere of radius rc round `centre`, lit as part of the crown ellipsoid (C, cw, ch).
        void Clump(Vector3 centre, float rc, int count, float size, Vector3 C, float cw, float ch, Color treeTint, Func<Rect> uv, Leaf atlas = Leaf.Atlas, float flatten = 0)
        {
            for (int k = 0; k < count; k++)
            {
                var dir = RU(); if (dir.y < -.2f) dir.y *= .45f; dir.Normalize();
                var p = centre + Vector3.Scale(dir, new Vector3(1, 1 - flatten, 1)) * rc * (.68f + R() * .38f);
                var rel = new Vector3((p.x - C.x) / cw, (p.y - C.y) / ch, (p.z - C.z) / cw);
                float outward = Mathf.Clamp01(rel.magnitude);
                var oc = rel.sqrMagnitude > 1e-4f ? rel.normalized : Vector3.up;
                var facing = (dir * .7f + RU() * .55f + Vector3.up * flatten * 1.2f).normalized;
                var light = (oc * .55f + dir * .3f + Vector3.up * .25f).normalized;
                float hgt = Mathf.Clamp01(.5f + (p.y - C.y) / (2 * ch));
                float shade = Mathf.Lerp(.55f, 1.06f, hgt) * Mathf.Lerp(.68f, 1f, outward);
                var tint = treeTint * shade * (.92f + R() * .14f); tint.a = .55f + .45f * outward;
                Card(atlas, uv(), p, facing, size * (.75f + R() * .45f), R() * Mathf.PI * 2, light, tint);
            }
        }
        /// A bent strip leaf (palm frond, banana leaf): from `start` toward horizontal `dir` at elevation `elev`, length L,
        /// width w, drooping by `droop` (fraction of L the tip falls), V-folded along the midrib.
        void Strip(Rect uv, Vector3 start, Vector3 dir, float elev, float L, float w, float droop, int segs, Color tint, float fold = .14f, float twist = 0)
        {
            var cell = At(foliage, Leaf.Atlas, start);
            dir.y = 0; dir.Normalize(); var side = Vector3.Cross(Vector3.up, dir).normalized;
            int b = cell.v.Count;
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                var p = start + dir * (L * t * Mathf.Cos(elev)) + Vector3.up * (L * t * Mathf.Sin(elev) - droop * L * t * t);
                float wt = w * (.22f + .78f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 1.08f + .04f))), .7f)   /* sin(pi) is a hair below 0: Pow -> NaN -> the whole cell culled */);
                var tanv = (dir * Mathf.Cos(elev) + Vector3.up * (Mathf.Sin(elev) - 2 * droop * t)).normalized;
                var sd = Quaternion.AngleAxis(twist * t * 57.3f, tanv) * side;
                var nrm = Vector3.Cross(tanv, sd).normalized; if (nrm.y < 0) nrm = -nrm;
                var mid = p + nrm * fold * wt;
                var light = (nrm * .6f + Vector3.up * .4f + dir * .2f).normalized;
                var col = tint * Mathf.Lerp(.7f, 1.05f, t) * FoliageTint; col.a = Mathf.Lerp(.1f, 1f, t);
                cell.v.Add(p - sd * wt * .5f); cell.v.Add(mid); cell.v.Add(p + sd * wt * .5f);
                cell.uv.Add(new Vector2(uv.xMin, Mathf.Lerp(uv.yMin, uv.yMax, t))); cell.uv.Add(new Vector2(uv.center.x, Mathf.Lerp(uv.yMin, uv.yMax, t))); cell.uv.Add(new Vector2(uv.xMax, Mathf.Lerp(uv.yMin, uv.yMax, t)));
                for (int k = 0; k < 3; k++) { cell.n.Add(light); cell.c.Add(col); }
            }
            for (int i = 0; i < segs; i++)
            {
                int a = b + i * 3, n = a + 3;
                cell.t.AddRange(new[] { a, n, a + 1, a + 1, n, n + 1, a + 1, n + 1, a + 2, a + 2, n + 1, n + 2 });
            }
            Cards += segs * 2; curCards += segs * 2;
        }

        // ------------------------------------------------------------------ species
        /// Oak (broad, low dome), lime (tall oval), field maple (small, round): the Meadow pass builder.
        void Broadleaf(Spot s)
        {
            int kind = s.kind == RealTree.Oak ? 0 : s.kind == RealTree.Lime ? 1 : 2;
            float H = Mathf.Clamp(s.h * (kind == 2 ? .62f : 1f) * (.82f + R() * .36f), 4.5f, 17f);
            float cw = s.r > 0 ? s.r * (.9f + R() * .25f) : kind == 0 ? H * (.50f + R() * .16f) : kind == 1 ? H * (.31f + R() * .08f) : H * (.46f + R() * .12f);
            float fork = H * (kind == 1 ? .33f : kind == 0 ? .26f : .2f) * (.85f + R() * .3f);
            var tint = Color.Lerp(new Color(.94f, .95f, .70f), new Color(.74f, .90f, .92f), R()) * (.66f + R() * .2f);   // summer foliage is dark
            if (kind == 2) tint *= new Color(1.04f, 1f, .9f);
            Branching(s, H, cw, fork, kind == 0 ? .05f : .14f, kind == 0 ? 5 + rng.Next(3) : kind == 1 ? 4 + rng.Next(2) : 4,
                      kind == 0 ? .1f : kind == 1 ? .55f : .25f, kind == 0 ? .45f : kind == 1 ? .45f : .5f, kind == 1 ? .5f : .46f,
                      kind == 1 ? 1 : 2, kind != 1, tint, () => QuadrantUV(), Leaf.Broadleaf, Wood.Bark, 1.6f, 0);
        }
        Rect QuadrantUV() { int q = rng.Next(4); return new Rect((q & 1) * .5f, (q >> 1) * .5f, .5f, .5f); }

        /// Shared branching crown: flared trunk to a fork, n limbs to an ellipsoid crown (cw wide, half-height (H-fork)/2),
        /// twigs, leaf clumps at every branch end plus fill clumps.
        void Branching(Spot s, float H, float cw, float fork, float limbArch, int limbs, float elMin, float elSpan, float clumpK, int maxSubs, bool lowClump,
                       Color tint, Func<Rect> uv, Leaf atlas, Wood bark, float flare, float flatten, float chScale = .5f)
        {
            float ch = (H - fork) * chScale;
            var up = Vector3.up; var p0 = s.p;
            var lean = new Vector3(R() - .5f, 0, R() - .5f) * .07f * H;
            var F = p0 + up * fork + lean;
            var C = p0 + up * (H - ch * .98f) + lean * 1.3f;
            float r0 = .09f + .021f * H;
            Tube(bark, p0 - up * .3f, p0 + up * fork * .5f + lean * .35f, F, r0, r0 * .78f, s.far ? 1 : 3, flare);
            var ends = new List<Vector3>();
            float az0 = R() * Mathf.PI * 2;
            for (int i = 0; i < limbs; i++)
            {
                float az = az0 + (i + (R() - .5f) * .6f) * Mathf.PI * 2 / limbs;
                float el = elMin + R() * elSpan;
                var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
                var T = C + Vector3.Scale(dir, new Vector3(cw, ch, cw)) * (.6f + R() * .22f);
                var start = F + up * (R() * .3f * ch) + lean * .1f;
                var mid = Vector3.Lerp(start, T, .45f) + up * (Vector3.Distance(start, T) * limbArch);
                Tube(bark, start, mid, T, r0 * .55f, r0 * .16f, s.far ? 1 : 3, 1);
                ends.Add(T);
                if (s.far) continue;
                int subs = maxSubs <= 1 ? 1 : 1 + rng.Next(maxSubs);
                for (int j = 0; j < subs; j++)
                {
                    float t = .45f + R() * .35f; var P = Bez(start, mid, T, t);
                    float az2 = az + (R() < .5f ? -1 : 1) * (.35f + R() * .45f), el2 = Mathf.Clamp(el + (R() - .4f) * .7f, -.25f, 1.2f);
                    var d2 = new Vector3(Mathf.Cos(az2) * Mathf.Cos(el2), Mathf.Sin(el2), Mathf.Sin(az2) * Mathf.Cos(el2));
                    var T2 = C + Vector3.Scale(d2, new Vector3(cw, ch, cw)) * (.72f + R() * .25f);
                    Tube(bark, P, Vector3.Lerp(P, T2, .5f) + up * .3f, T2, r0 * .2f, .035f, 2, 1);
                    ends.Add(T2);
                }
            }
            ends.Add(C + up * ch * (.55f + R() * .25f) + new Vector3(R() - .5f, 0, R() - .5f) * cw * .4f);
            if (lowClump) ends.Add(C + up * ch * .2f + new Vector3(R() - .5f, 0, R() - .5f) * cw * .5f);
            if (!s.far) for (int f = 0; f < 3; f++) ends.Add(C + Vector3.Scale(new Vector3(R() - .5f, R() * .8f - .2f, R() - .5f), new Vector3(cw, ch, cw)) * .9f);
            foreach (var e in ends)
            {
                float rc = cw * clumpK * (.75f + R() * .45f);
                float size = Mathf.Clamp(rc * .9f, 1.1f, 3.0f) * (s.far ? 1.45f : 1);
                int count = Mathf.Clamp(Mathf.RoundToInt(rc * rc * 1.8f), 8, 26);
                if (s.far) count = Mathf.Max(6, count / 2);
                Clump(e, rc, count, size, C, cw, ch, tint, uv, atlas, flatten);
            }
            Shadow(p0, cw * 1.15f, .30f); Shadow(p0, r0 * 5f, .45f);
        }

        /// Rainforest emergent: tall straight buttressed trunk, high wide flat-topped crown of dark glossy leaf sprays.
        void Rainforest(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), 8, 30);
            float cw = s.r > 0 ? s.r : H * (.36f + R() * .12f);
            var tint = Color.Lerp(new Color(.85f, .95f, .75f), new Color(.70f, .88f, .80f), R()) * (.75f + R() * .2f);
            Branching(s, H, cw, H * (.52f + R() * .1f), .08f, 5 + rng.Next(3), .15f, .5f, .44f, 2, true, tint,
                      () => UV(R() < .45f ? "SprayDark" : R() < .5f ? "SprayA" : "SprayB"), Leaf.Atlas, Wood.PaleBark, 2.3f, .25f, .36f);
            if (!s.far)   // buttress roots: low fins round the base
                for (int i = 0, n = 3 + rng.Next(2); i < n; i++)
                {
                    float az = i * Mathf.PI * 2 / n + R() * .6f; var d = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                    float rr = .09f + .021f * H;
                    Tube(Wood.PaleBark, s.p + Vector3.up * H * .1f, s.p + d * rr * 2 + Vector3.up * .3f, s.p + d * rr * 6 - Vector3.up * .25f, rr * .55f, rr * .15f, 3, 1, 5);
                }
        }

        /// Mediterranean stone pine: a tall bare (often leaning) trunk, limbs rising to a broad flat umbrella of needle tufts.
        void StonePine(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), 6, 22);
            float cw = s.r > 0 ? s.r : H * (.48f + R() * .14f);
            var tint = Color.Lerp(new Color(.9f, .98f, .75f), new Color(.78f, .92f, .82f), R()) * (.8f + R() * .2f);
            Branching(s, H, cw, H * (.58f + R() * .12f), .18f, 5 + rng.Next(2), .35f, .5f, .4f, 2, false, tint,
                      () => UV(R() < .5f ? "PineA" : "PineB"), Leaf.Atlas, Wood.Pine, 1.35f, .55f, .30f);
        }

        /// Italian cypress: a narrow dark flame, cards on a spindle round a hidden trunk.
        void Cypress(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), 4, 24);
            float Rr = s.r > 0 ? s.r : Mathf.Max(.8f, H * (.09f + R() * .025f));
            Tube(Wood.Bark, s.p - Vector3.up * .3f, s.p + Vector3.up * H * .3f, s.p + Vector3.up * H * .6f, .12f + .01f * H, .05f, s.far ? 1 : 2, 1.3f);
            var tint = Color.Lerp(new Color(.78f, .92f, .82f), new Color(.68f, .85f, .86f), R()) * (.72f + R() * .14f);
            int count = s.far ? 60 : Mathf.Clamp(Mathf.RoundToInt(H * Rr * 15f), 90, 320);
            float size = Mathf.Clamp(Rr * (s.far ? 1.9f : 1.35f), 1f, 2.8f);
            var C = s.p + Vector3.up * H * .5f;
            for (int k = 0; k < count; k++)
            {
                float t = Mathf.Pow(R(), .85f) * .96f + .05f;
                float rad = Rr * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 1.02f))), .6f) * (1 - .25f * t) * (.55f + R() * .5f);
                float az = R() * Mathf.PI * 2; var radial = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                var p = s.p + Vector3.up * (H * t) + radial * rad;
                var facing = (radial * .8f + RU() * .45f).normalized;
                var light = (radial * .75f + Vector3.up * .3f).normalized;
                float shade = Mathf.Lerp(.6f, 1.05f, t) * Mathf.Lerp(.7f, 1f, rad / Rr);
                var col = tint * shade; col.a = .3f + .6f * t;
                Card(Leaf.Atlas, UV(R() < .5f ? "CypressA" : "CypressB"), p, facing, size * (.75f + R() * .4f), R() * 6.28f, light, col);
            }
            Shadow(s.p, Rr * 1.6f, .35f);
        }

        /// Palms: coconut (curved ringed trunk, drooping crown, coconuts, dead fronds hanging), royal (straight smooth grey
        /// trunk, green crownshaft, arching fronds), volcanic (short dark trunk, sparse half-dead crown).
        void Palm(Spot s)
        {
            bool royal = s.kind == RealTree.RoyalPalm, volcanic = s.kind == RealTree.VolcanicPalm;
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), 3, 26);
            float az = R() * Mathf.PI * 2; var lean = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            float bend = royal ? .02f * H : (.08f + R() * .1f) * H;
            var top = s.p + Vector3.up * H + lean * bend;
            var ctrl = s.p + Vector3.up * H * .45f + lean * bend * .15f;
            float r0 = royal ? .26f + .012f * H : .2f + .01f * H, r1 = royal ? .2f + .008f * H : .13f + .005f * H;
            int rings = s.far ? 4 : Mathf.Clamp(Mathf.RoundToInt(H / .45f), 8, 40);
            var trunk = royal ? Wood.PalmGrey : volcanic ? Wood.PalmDark : Wood.Palm;
            float shaft = royal ? 1.6f + H * .06f : 0;
            var shaftStart = Bez(s.p, ctrl, top, 1 - shaft / H);
            Tube(trunk, s.p - Vector3.up * .25f, ctrl, royal ? shaftStart : top, r0, r1, rings, royal ? 1.25f : 1.55f, 8, royal ? 0 : .045f, royal ? .12f : 0);
            if (royal) Tube(Wood.Crownshaft, shaftStart, Vector3.Lerp(shaftStart, top, .5f), top + Vector3.up * .2f, r1 * 1.05f, r1 * .8f, s.far ? 1 : 3, 1, 8);
            // crown
            float L = Mathf.Clamp(H * (royal ? .38f : volcanic ? .45f : .45f), 2.6f, royal ? 6.5f : 6.2f) * (s.r > 0 ? s.r / (H * .42f) : 1);
            int fronds = s.far ? 9 : royal ? 15 + rng.Next(4) : volcanic ? 8 + rng.Next(4) : 17 + rng.Next(7);
            var tint = (volcanic ? new Color(.78f, .82f, .62f) : Color.Lerp(new Color(1f, 1f, .8f), new Color(.86f, .98f, .86f), R())) * (.85f + R() * .2f);
            float a0 = R() * Mathf.PI * 2;
            for (int i = 0; i < fronds; i++)
            {
                float fa = a0 + i * 2.39996f;   // golden angle: no gaps, no rows
                var d = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa));
                float upper = (i % 3) / 2f;
                float elev = (royal ? 18 + upper * 38 : volcanic ? 5 + upper * 35 : 12 + upper * 45) * Mathf.Deg2Rad + (R() - .5f) * .2f;
                float droop = royal ? .48f + R() * .15f : .55f + R() * .25f;
                bool dead = volcanic ? R() < .4f : false;
                string region = dead ? "FrondDead" : royal ? "FrondC" : R() < .5f ? "FrondA" : "FrondB";
                var col = dead ? new Color(.95f, .9f, .78f) : tint * (.9f + R() * .2f);
                Strip(UV(region), top + d * r1 * .6f, d, elev, L * (.85f + R() * .25f), L * (royal ? .24f : .3f), droop, s.far ? 3 : 6, col, .16f, (R() - .5f) * .6f);
            }
            if (!royal && !s.far)   // dead fronds hanging against the trunk
                for (int i = 0, n = volcanic ? 3 + rng.Next(3) : 1 + rng.Next(3); i < n; i++)
                {
                    float fa = R() * Mathf.PI * 2; var d = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa));
                    Strip(UV("FrondDead"), top - Vector3.up * .2f + d * r1, d, -1.25f + R() * .3f, L * (.6f + R() * .2f), L * .22f, .05f, 4, new Color(.92f, .88f, .76f), .1f);
                }
            if (s.kind == RealTree.CoconutPalm && !s.far)
                for (int i = 0, n = 4 + rng.Next(6); i < n; i++)
                {
                    float fa = R() * Mathf.PI * 2;
                    Ball(Wood.Coconut, top - Vector3.up * (.35f + R() * .3f) + new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa)) * (r1 + .12f), .13f + R() * .03f);
                }
            Shadow(s.p, L * .9f, .25f); Shadow(s.p, r0 * 5, .4f);
        }

        /// Banana: a green-brown pseudostem and broad torn paddle leaves arching out of the top.
        void Banana(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), 1.8f, 7);
            float stem = H * .55f;
            Tube(Wood.BananaStem, s.p - Vector3.up * .2f, s.p + Vector3.up * stem * .5f, s.p + Vector3.up * stem, .17f + H * .02f, .11f + H * .012f, s.far ? 1 : 3, 1.25f, 7);
            var top = s.p + Vector3.up * stem;
            int n = s.far ? 5 : 7 + rng.Next(4); float a0 = R() * 6.28f;
            for (int i = 0; i < n; i++)
            {
                float fa = a0 + i * 2.39996f; var d = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa));
                bool old = i < 2 && R() < .7f;
                float L = H * (.5f + R() * .15f) * (old ? .85f : 1);
                var col = old ? new Color(1.05f, .95f, .62f) : new Color(.95f, 1f, .88f) * (.85f + R() * .25f);
                Strip(UV(R() < .5f ? "BananaA" : "BananaB"), top - Vector3.up * R() * .3f, d, (old ? -10 : 30 + R() * 45) * Mathf.Deg2Rad, L, L * .34f, old ? .5f : .35f + R() * .2f, s.far ? 3 : 5, col, .08f, (R() - .5f) * .8f);
            }
            Shadow(s.p, H * .55f, .32f);
        }

        /// Monstera / understorey: big split leaves on thin stalks fanning out of the ground.
        void Monstera(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.85f + R() * .3f), .5f, 3);
            int n = 8 + rng.Next(7);
            var tint = new Color(.9f, 1f, .9f) * (.85f + R() * .2f);
            for (int i = 0; i < n; i++)
            {
                float fa = R() * 6.28f; var d = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa));
                float reach = H * (.25f + R() * .45f), lift = H * (.35f + R() * .6f), size = H * (.42f + R() * .25f);
                var leafAt = s.p + d * reach + Vector3.up * lift;
                if (!s.far) Tube(Wood.BananaStem, s.p + d * .05f, s.p + d * reach * .3f + Vector3.up * lift * .9f, leafAt, .022f, .015f, 2, 1, 4);
                // the leaf hangs from its notch: face outward and up, the card's centre beyond the stalk end
                var facing = (d * .55f + Vector3.up * .8f + RU() * .25f).normalized;
                var centre = leafAt + (d * .8f - Vector3.up * .25f).normalized * size * .45f;
                var col = tint * (.85f + R() * .25f); col.a = .7f;
                Card(Leaf.Atlas, UV(R() < .5f ? "MonsteraA" : "MonsteraB"), centre, facing, size, Mathf.Atan2(d.z, d.x) + Mathf.PI * .5f + (R() - .5f) * .5f, (facing + Vector3.up * .5f).normalized, col);
            }
            Shadow(s.p, H * .9f, .35f);
        }

        /// Volcanic scrub: low, wiry, multi-stemmed, dark dusty leaf clumps.
        void Scrub(Spot s)
        {
            float H = Mathf.Clamp(s.h * (.8f + R() * .4f), .6f, 4);
            float cw = s.r > 0 ? s.r : H * (.65f + R() * .3f);
            var tint = new Color(.82f, .85f, .68f) * (.75f + R() * .2f);
            var C = s.p + Vector3.up * H * .55f;
            int stems = s.far ? 3 : 4 + rng.Next(3);
            for (int i = 0; i < stems; i++)
            {
                float az = R() * 6.28f; var d = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                var T = s.p + d * cw * (.4f + R() * .5f) + Vector3.up * H * (.55f + R() * .4f);
                if (!s.far) Tube(Wood.PalmDark, s.p, s.p + d * cw * .15f + Vector3.up * H * .3f, T, .045f + H * .01f, .02f, 2, 1.2f, 5);
                Clump(T, cw * .45f, s.far ? 6 : 10, Mathf.Clamp(cw * .55f, .5f, 1.6f), C, cw, H * .5f, tint, () => UV("Scrub"));
            }
            Clump(C + Vector3.up * H * .2f, cw * .5f, s.far ? 5 : 9, Mathf.Clamp(cw * .6f, .5f, 1.7f), C, cw, H * .5f, tint, () => UV("Scrub"));
            Shadow(s.p, cw * 1.1f, .35f);
        }

        void Shadow(Vector3 at, float r, float s) { if (ContactShadows) shadows.Add((at, r, s)); }

        // ------------------------------------------------------------------ build
        static Material Rock(string tex, float repeatsPerYard, Color tint, GolfRealTreesOwner owner)
        {
            var c = Resources.Load<Texture2D>("MapPolish/" + tex + "_C"); var n = Resources.Load<Texture2D>("MapPolish/" + tex + "_N");
            var m = new Material(GolfLook.Get("LK_ROCK")) { name = "Real tree " + tex, enableInstancing = true };
            if (c) m.SetTexture("_BaseMap", c);
            if (n) { m.SetTexture("_BumpMap", n); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.3f); }
            m.SetFloat("_Rock", 1); m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_WorldUV", 1);
            m.SetFloat("_RockScale", repeatsPerYard); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0); m.SetFloat("_WetFoot", 0);
            m.SetFloat("_HeightStrength", .35f); m.SetFloat("_GeologicalMacro", .2f); m.SetFloat("_EmissionEnabled", 0); m.SetFloat("_Smoothness", .08f);
            m.SetColor("_BaseColor", tint); owner.materials.Add(m); return m;
        }
        readonly Dictionary<Wood, Material> woodMats = new();
        Material WoodMaterial(Wood w, GolfRealTreesOwner owner)
        {
            if (woodMats.TryGetValue(w, out var m) && m) return m;
            m = w switch
            {
                Wood.Bark => Rock("WildBark", .9f, new Color(.60f, .56f, .52f), owner),
                Wood.PaleBark => Rock("WildBark", .7f, new Color(.92f, .9f, .86f), owner),
                Wood.Palm => Rock("PalmBark", 1.1f, new Color(1f, .97f, .92f), owner),
                Wood.PalmGrey => Rock("PalmBark", .8f, new Color(1.25f, 1.25f, 1.22f), owner),
                Wood.PalmDark => Rock("PalmBark", 1.1f, new Color(.48f, .45f, .44f), owner),
                Wood.Crownshaft => Rock("PalmBark", .6f, new Color(.55f, .85f, .45f), owner),
                Wood.BananaStem => Rock("PalmBark", .9f, new Color(.62f, .82f, .48f), owner),
                Wood.Pine => Rock("PineBark", .8f, new Color(1.05f, .95f, .9f), owner),
                _ => null,
            };
            if (w == Wood.Coconut)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Real tree coconut" };
                m.SetColor("_BaseColor", new Color(.42f, .40f, .18f)); m.SetFloat("_Smoothness", .35f); owner.materials.Add(m);
            }
            woodMats[w] = m; return m;
        }
        Material FoliageMaterial(Leaf l, GolfRealTreesOwner owner)
        {
            var m = new Material(Resources.Load<Shader>("Course/Shaders/GolfLeafCards")) { name = "Real tree foliage " + l };
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>(l == Leaf.Broadleaf ? "MapPolish/LeafCards_C" : "MapPolish/LeafCards_RealTrees"));
            owner.materials.Add(m); return m;
        }
        static void Emit(Transform parent, GolfRealTreesOwner owner, string name, Cell c, Material m, bool shadows, bool keepNormals)
        {
            if (c.t.Count == 0 || !m) return;
            // one NaN vertex makes the mesh bounds NaN and Unity culls the whole cell: fold any to a finite neighbour
            int bad = 0; for (int i = 0; i < c.v.Count; i++) { var q = c.v[i]; if (float.IsNaN(q.x + q.y + q.z) || float.IsInfinity(q.x + q.y + q.z)) { c.v[i] = i > 0 ? c.v[i - 1] : Vector3.zero; bad++; } }
            if (bad > 0) Debug.LogWarning($"[RealTrees] {name}: {bad} non-finite vertices folded (check the heights / radii passed to Plant)");
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(c.v); if (c.uv.Count == c.v.Count) mesh.SetUVs(0, c.uv); if (c.c.Count == c.v.Count) mesh.SetColors(c.c);
            mesh.SetTriangles(c.t, 0);
            if (keepNormals && c.n.Count == c.v.Count) mesh.SetNormals(c.n); else mesh.RecalculateNormals();
            mesh.RecalculateBounds(); owner.meshes.Add(mesh);
            if (Debug.isDebugBuild && System.Environment.GetEnvironmentVariable("GOLF_REALTREES_DEBUG") == "1")
                Debug.Log($"[RealTrees] emit {name}: {c.v.Count} verts {c.t.Count / 3} tris bounds {mesh.bounds.center} {mesh.bounds.size} mat {m.name} tex {(m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name + " " + m.GetTexture("_BaseMap").width : "-")}");
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
        }
        float GroundAt(float x, float z, float fallback)
        {
            if (Ground != null) return Ground(x, z);
            return Physics.Raycast(new Vector3(x, fallback + 40, z), Vector3.down, out var hit, 80, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : fallback;
        }
        void BuildShadows(Transform parent, GolfRealTreesOwner owner)
        {
            var shader = Resources.Load<Shader>("Course/Shaders/GolfRealTreeShadow"); if (!shader || shadows.Count == 0) return;
            var m = new Material(shader) { name = "Real tree contact shadows" }; owner.materials.Add(m);
            var c = new Cell();
            foreach (var (p, r, s) in shadows)
            {
                int b = c.v.Count;
                foreach (var (dx, dz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    float x = p.x + dx * r, z = p.z + dz * r; c.v.Add(new Vector3(x, GroundAt(x, z, p.y) + .035f, z)); c.uv.Add(new Vector2(dx, dz)); c.c.Add(new Color(0, 0, 0, s));
                }
                c.t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); ShadowQuads++;
            }
            var mesh = new Mesh { name = "Real tree contact shadows", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(c.v); mesh.SetUVs(0, c.uv); mesh.SetColors(c.c); mesh.SetTriangles(c.t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); owner.meshes.Add(mesh);
            var go = new GameObject("Real tree contact shadows"); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var rr = go.AddComponent<MeshRenderer>(); rr.sharedMaterial = m;
            rr.shadowCastingMode = ShadowCastingMode.Off; rr.receiveShadows = false;
        }
        static Mesh Icosphere(int subdiv)
        {
            float g = (1 + Mathf.Sqrt(5)) * .5f;
            var v = new List<Vector3> { new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int s = 0; s < subdiv; s++)
            {
                var mid = new Dictionary<long, int>(); var nf = new List<int>();
                int Mid(int a, int b) { long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (mid.TryGetValue(key, out int ix)) return ix; v.Add(((v[a] + v[b]) * .5f).normalized); mid[key] = v.Count - 1; return v.Count - 1; }
                for (int i = 0; i < f.Count; i += 3) { int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a); nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca }); }
                f = nf;
            }
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(f, 0); return m;
        }
    }

    /// Review tool: one of every species in a row at `origin` along `right` (facing -forward), built and rendered to
    /// stills in `dir` once a camera exists: lineup_all.jpg (whole row), lineup_a.jpg / lineup_b.jpg (halves, closer), plus
    /// lineup.json (each tree's label position per still) and the per-species cost in the log.
    public sealed class GolfRealTreesLineup : MonoBehaviour
    {
        public static readonly RealTree[] Order = { RealTree.Oak, RealTree.Lime, RealTree.FieldMaple, RealTree.StonePine, RealTree.Cypress, RealTree.Rainforest,
                                                    RealTree.CoconutPalm, RealTree.RoyalPalm, RealTree.VolcanicPalm, RealTree.Banana, RealTree.Monstera, RealTree.VolcanicScrub };
        static float Width(RealTree t) => t switch { RealTree.Oak => 15, RealTree.Lime => 10, RealTree.FieldMaple => 9, RealTree.StonePine => 16, RealTree.Cypress => 5, RealTree.Rainforest => 18,
                                                     RealTree.CoconutPalm => 11, RealTree.RoyalPalm => 10, RealTree.VolcanicPalm => 9, RealTree.Banana => 6, RealTree.Monstera => 4, _ => 5 };
        string dir; Vector3 origin, forward, right; readonly List<(RealTree t, Vector3 p)> spots = new(); int wait = 30;
        public static GolfRealTreesLineup Make(Transform parent, Vector3 origin, Vector3 forward, string dir, Func<float, float, float> ground = null)
        {
            forward.y = 0; forward.Normalize(); var right = Vector3.Cross(Vector3.up, forward);
            var kit = new GolfRealTrees(4242) { Ground = ground, Name = "Real tree line-up" };
            float total = 0; foreach (var t in Order) total += Width(t);
            float x = -total * .5f; var go = new GameObject("Real tree line-up"); go.transform.SetParent(parent, true);
            var me = go.AddComponent<GolfRealTreesLineup>(); me.dir = dir; me.origin = origin; me.forward = forward; me.right = right;
            int i = 0;
            foreach (var t in Order)
            {
                float w = Width(t); var p = origin + right * (x + w * .5f); if (ground != null) p.y = ground(p.x, p.z);
                kit.Plant(t, p, GolfRealTrees.DefaultHeight(t), 0, 1000 + i++, false); me.spots.Add((t, p)); x += w;
            }
            kit.Build(go.transform);
            Debug.Log("[RealTrees] line-up cost per tree: " + kit.Summary());
            return me;
        }
        void LateUpdate()
        {
            var main = Camera.main; if (!main || --wait > 0) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Line-up camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 2000);
            var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 }; var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            var json = new System.Text.StringBuilder("{");
            void Shot(string name, Vector3 at, float dist, float fov, int from, int to)
            {
                var pos = at - forward * dist + Vector3.up * 4.5f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(at + Vector3.up * 8 - pos)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
                json.Append($"\"{name}\":[");
                for (int i = from; i < to; i++)
                {
                    var v = cam.WorldToViewportPoint(spots[i].p);
                    string vx = v.x.ToString("F4", System.Globalization.CultureInfo.InvariantCulture), vy = v.y.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                    json.Append("{\"t\":\"" + spots[i].t + "\",\"x\":" + vx + ",\"y\":" + vy + "}" + (i < to - 1 ? "," : ""));
                }
                json.Append("],");
            }
            int half = Order.Length / 2;
            Vector3 Mid(int a, int b) => (spots[a].p + spots[b - 1].p) * .5f;
            Shot("lineup_all", Mid(0, spots.Count), 62, 50, 0, spots.Count);
            Shot("lineup_a", Mid(0, half), 38, 50, 0, half);
            Shot("lineup_b", Mid(half, spots.Count), 30, 50, half, spots.Count);
            json.Length--; json.Append("}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "lineup.json"), json.ToString());
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex); enabled = false;
            Debug.Log("[RealTrees] line-up stills written to " + dir);
        }
    }

    /// Owns a GolfRealTrees build: frees its meshes and materials with it.
    public sealed class GolfRealTreesOwner : MonoBehaviour
    {
        public readonly List<Mesh> meshes = new();
        public readonly List<Material> materials = new();
        void OnDestroy() { foreach (var m in meshes) if (m) Destroy(m); foreach (var m in materials) if (m) Destroy(m); }
    }
}
