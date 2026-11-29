using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): the layers between the rough and the trees. The Wild Isles went straight
    /// from a mown lawn to a few trees standing on more lawn; a real tropical island's edge is a wall of depth: grass
    /// tussocks where the mowing stops, then ferns, then broad-leaved herbs (banana, heliconia, elephant ear) under the
    /// palms. Each hole gets its own biome:
    ///   14, 19  tropical: tussocks at the rough edge, ferns, broadleaf clumps, thickening with distance from play
    ///   17      alpine: tussocks of dry grass and low creeping dwarf pine
    ///   18      desert: dry bunch grass and twiggy brittlebush/creosote scrub
    ///   20      polder: reeds along every water edge, tussocks in the rough's outer edge
    /// Plants grow only out of play (beyond the rough; tussocks in the rough's outer 6 yd), on land, off the tees and
    /// greens, on slopes a plant can hold, never inside a collider (props, rocks, houses), and in clumps with gaps (noise).
    /// The leaves are drawn here at start-up into one atlas (no download), on the WildFoliage shader: each clump flexes
    /// about its own base in the breeze, its leaves flutter, and the base of every leaf is shaded (vertex ambient occlusion)
    /// so a clump sits in its own shadow. Built in 40 yd cells, each culled when small on screen (LODGroup).
    /// Visual only: no colliders, and the ball's lie/out-of-bounds is unchanged. GOLF_WILD_UNDER=0 off.
    public sealed class WildUnderstory : MonoBehaviour
    {
        public Hole hole; int wait; bool built, grid;
        readonly List<Object> owned = new();

        public static void Attach(GameObject model, Hole hole)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_UNDER") == "0" || !WildIslesRealism.Enabled || hole == null) return;
            var u = model.GetComponent<WildUnderstory>() ?? model.AddComponent<WildUnderstory>();
            u.hole = hole; u.grid = true; u.wait = 0;
        }

        Hole fernHole; bool fernsBuilt;
        void LateUpdate()
        {
            ++wait;
            // the kit's ferns (GolfResortDress may run before or after GolfHoleRealism attaches the layers)
            if (!fernsBuilt && ferns.Count > 0 && wait >= 4 && (hole ?? fernHole) != null) { fernsBuilt = true; Build(hole ?? fernHole, false, true); }
            if (grid && !built && wait >= 4 && hole != null) { built = true; Build(hole, true, false); }
        }

        /// The kit's FERN markers (GolfResortDress): a real fern clump instead of the blob (the marker's height kept).
        readonly List<(Vector3 at, float height)> ferns = new();
        public static bool TakeFern(Transform model, Hole hole, Vector3 point, Vector3 scale)
        {
            if (hole == null || System.Environment.GetEnvironmentVariable("GOLF_WILD_UNDER") == "0" || !WildIslesRealism.Enabled || System.Environment.GetEnvironmentVariable("GOLF_REALISM") == "0") return false;
            if (GolfArcade.Majestic.MajesticCourses.CourseOf(hole.Number) != GolfArcade.Majestic.MajesticCourses.Kind.WildIsles) return false;
            var u = model.GetComponent<WildUnderstory>() ?? model.gameObject.AddComponent<WildUnderstory>();
            u.fernHole = hole;
            u.ferns.Add((point, Mathf.Max(.4f, scale.y)));
            return true;
        }

        sealed class Cell { public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<Vector4> r = new(); public readonly List<int> i = new(); }

        enum Kind { Tuft, Fern, Broad, Scrub, Creeper, Reed }

        void Build(Hole hole, bool doGrid, bool doFerns)
        {
            int n = hole.Number;
            var cl = hole.Centerline;
            float minX = float.MaxValue, maxX = float.MinValue, minD = float.MaxValue, maxD = float.MinValue;
            foreach (var p in cl) { minX = Mathf.Min(minX, (float)p.X); maxX = Mathf.Max(maxX, (float)p.X); minD = Mathf.Min(minD, (float)p.D); maxD = Mathf.Max(maxD, (float)p.D); }
            float edge = (float)(hole.FairwayWidth / 2 + hole.RoughWidth), reach = 46;
            // these are island holes: the drawn land mostly ends with the rough, so the layers grow in the rough's outer part
            // (never within 9 yd of the fairway, where balls land) and thickest under and around the tree lines
            float inPlay = (float)(hole.FairwayWidth / 2) + 9;
            var trees = new Dictionary<Vector2Int, List<Obstacle>>();
            foreach (var o in hole.Obstacles)
                if (o.Kind == ObstacleKind.Tree) { var k = new Vector2Int(Mathf.FloorToInt((float)o.X / 12f), Mathf.FloorToInt((float)o.D / 12f)); if (!trees.TryGetValue(k, out var l)) trees.Add(k, l = new List<Obstacle>()); l.Add(o); }
            float UnderCanopy(float x, float z)   // 1 under a crown, falling to 0 a few yards outside it
            {
                var k = new Vector2Int(Mathf.FloorToInt(x / 12f), Mathf.FloorToInt(z / 12f)); float best = 0;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                    if (trees.TryGetValue(new Vector2Int(k.x + i, k.y + j), out var l))
                        foreach (var o in l) { float d = Mathf.Sqrt((x - (float)o.X) * (x - (float)o.X) + (z - (float)o.D) * (z - (float)o.D)); best = Mathf.Max(best, 1 - Smooth((float)o.Radius * .8f, (float)o.Radius * 1.6f + 2.5f, d)); }
                return best;
            }
            float pad = edge + reach;
            minX -= pad; maxX += pad; minD -= pad; maxD += pad;
            if (!doGrid) maxX = minX;   // the kit's ferns only
            var tee = hole.Tee; var green = hole.GreenCenter; float gr = (float)hole.GreenRadius;
            var rng = new System.Random(2000 + n);
            float R() => (float)rng.NextDouble();
            bool tropical = n == 14 || n == 19, alpine = n == 17, desert = n == 18, polder = n == 20;
            var cells = new Dictionary<Vector2Int, Cell>(); var far = new Dictionary<Vector2Int, Cell>();
            // LOD: every plant goes in its cell's near level; 4 in 10 (not the tussocks) also in the far level, a little larger
            void Put(Vector2Int key, Kind kind, Vector3 at, Vector3 nrm0, float sc)
            {
                if (!cells.TryGetValue(key, out var c0)) cells.Add(key, c0 = new Cell());
                int seed = rng.Next(); Plant(c0, kind, at, nrm0, sc, new System.Random(seed), n);
                if (kind != Kind.Tuft && kind != Kind.Reed && (seed % 100) < 40) { if (!far.TryGetValue(key, out var f0)) far.Add(key, f0 = new Cell()); Plant(f0, kind, at, nrm0, sc * 1.12f, new System.Random(seed), n); }
            }
            var counts = new Dictionary<Kind, int>();
            int skipped = 0; var names = new Dictionary<string, int>(); var lies = new int[16]; var rej = new int[8];
            // real water: the drawn water surfaces (the hole's Shore polygon stops at the rough; the land beyond it is
            // scenery the rules call water, so the rules' lie can't say where the sea is)
            var waters = WaterSurfaces();
            var hm = doGrid ? WildHeightMap.Capture(minX, maxX, minD, maxD, .5f, hole) : null;
            var temp = doGrid && hm == null ? TempGround() : new List<Collider>();
            bool Water(double x, double d) => Underwater(waters, (float)x, (float)d, hm);
            bool NearWater(double x, double d, double r)
            {
                for (int k = 0; k < 8; k++) { double a = k * Mathf.PI / 4; if (Water(x + System.Math.Cos(a) * r, d + System.Math.Sin(a) * r)) return true; }
                return false;
            }
            float step = 1.7f;
            for (float x = minX; x < maxX; x += step)
                for (float d = minD; d < maxD; d += step)
                {
                    float px = x + (R() - .5f) * step * .9f, pd = d + (R() - .5f) * step * .9f;
                    var cp = new CoursePoint(px, pd);
                    var lie = hole.LieAt(cp); lies[(int)lie]++;
                    if (lie != CourseLie.OutOfBounds && lie != CourseLie.Rough && lie != CourseLie.Water) { rej[0]++; continue; }
                    if (lie == CourseLie.Water && hole.HazardAt(cp) != null) { rej[0]++; continue; }   // a lake or a lava hazard
                    if (cp.DistanceTo(tee) < 14 || cp.DistanceTo(green) < gr + 9) { rej[1]++; continue; }
                    float off = (float)hole.DistanceFromCenterline(cp), depth = off - edge;   // yards beyond the rough (negative: in it)
                    if (off < inPlay || depth > reach) { rej[2]++; continue; }
                    // the ground, its kind and its slope: the top-down height capture (the scenery has no colliders)
                    Vector3 foot, nrm;
                    if (hm != null)
                    {
                        if (!hm.Sample(px, pd, out var gy, out var gc)) { rej[3]++; continue; }
                        if (gc < .55f) { rej[4]++; continue; }   // rock, not soil
                        foot = new Vector3(px, gy, pd); nrm = hm.Normal(px, pd);
                    }
                    else
                    {
                        if (!Physics.Raycast(new Vector3(px, 400, pd), Vector3.down, out var hit, 800, ~0, QueryTriggerInteraction.Ignore)) { rej[3]++; continue; }
                        var up = (hit.collider ? hit.collider.name : "").ToUpperInvariant();
                        if (up.Contains("ROCK") || up.Contains("STONE") || up.Contains("CLIFF") || up.Contains("COLLIDER") || up.Contains("BUNKER") || up.Contains("SAND") || up.Contains("PATH") || up.Contains("WATER")) { rej[4]++; continue; }
                        foot = hit.point; nrm = hit.normal;
                    }
                    if (nrm.y < .72f) { rej[5]++; continue; }
                    if (UnderwaterAt(waters, foot)) { rej[6]++; continue; }
                    // clumps and glades: two octaves of noise
                    float clump = Mathf.PerlinNoise(px * .055f + n * 3.1f, pd * .055f) * .7f + Mathf.PerlinNoise(px * .19f + 11, pd * .19f - n) * .3f;
                    Kind kind; float scale;
                    if (polder)
                    {
                        if (NearWater(px, pd, 2.6)) { kind = Kind.Reed; scale = .8f + R() * .5f; }
                        else if (off > inPlay + 4 && R() < .3f * Smooth(.35f, .65f, clump)) { kind = Kind.Tuft; scale = .8f + R() * .4f; }
                        else continue;
                    }
                    else
                    {
                        float canopy = UnderCanopy(px, pd);
                        float edgeIn = Smooth(inPlay, inPlay + 8, off);                // thin at the play side of the rough
                        float dens = depth < 0 ? (.16f + .7f * canopy) * edgeIn : Smooth(0, 10, depth) * .75f + .25f;
                        dens *= (Smooth(.28f, .55f, clump) * .85f + .15f + canopy * .3f) * .62f;   // iPhone budget: ~150k triangles on the densest hole
                        if (R() > dens) continue;
                        float pick = R();
                        float grow = Mathf.Lerp(.75f, 1.25f, Mathf.Max(canopy, Smooth(0, 25, depth)));
                        if (tropical)
                        {
                            if (pick < .30f - canopy * .2f) { kind = Kind.Tuft; scale = .8f + R() * .5f; }
                            else if (pick < .72f) { kind = Kind.Fern; scale = (.75f + R() * .5f) * grow; }
                            else if (canopy > .3f || depth > 2) { kind = Kind.Broad; scale = (.7f + R() * .6f) * Mathf.Lerp(.8f, 2.1f, Mathf.Max(canopy * .7f, Smooth(4, 30, depth))); }   // banana/heliconia under the trees: the middle storey
                            else { kind = Kind.Fern; scale = (.7f + R() * .4f) * grow; }
                        }
                        else if (alpine) { if (pick < .55f - canopy * .3f) { kind = Kind.Tuft; scale = .6f + R() * .4f; } else { kind = Kind.Creeper; scale = (.7f + R() * .6f) * grow; } }
                        else if (desert) { if (R() > .55f) continue; if (pick < .5f) { kind = Kind.Tuft; scale = .6f + R() * .5f; } else { kind = Kind.Scrub; scale = (.6f + R() * .6f) * grow; } }
                        else continue;
                    }
                    // the beach: no jungle within a few yards of the water, only beach grass
                    if (!polder && kind != Kind.Tuft && NearWater(px, pd, 3.2)) { if (R() < .3f) { kind = Kind.Tuft; scale = .7f + R() * .4f; } else continue; }
                    // never inside a prop, rock, wall or house: a sphere at waist height must be free
                    float probe = kind == Kind.Broad ? 1.0f : .6f;
                    if (Physics.CheckSphere(foot + Vector3.up * (probe + .45f), probe, ~0, QueryTriggerInteraction.Ignore)) { skipped++; continue; }
                    var key = new Vector2Int(Mathf.FloorToInt(px / 40f), Mathf.FloorToInt(pd / 40f));
                    Put(key, kind, foot, nrm, scale);
                    counts[kind] = counts.TryGetValue(kind, out var c0) ? c0 + 1 : 1;
                }
            DropTempGround(temp);
            if (doFerns) foreach (var f in ferns)
            {
                var key = new Vector2Int(Mathf.FloorToInt(f.at.x / 40f), Mathf.FloorToInt(f.at.z / 40f));
                // the kit drops "ferns" on every hole: in the desert they are scrub, on the snow creeping dwarf pine
                var fk = n == 18 ? Kind.Scrub : n == 17 ? Kind.Creeper : Kind.Fern;
                Put(key, fk, f.at, Vector3.up, f.height / .9f);
                counts[fk] = counts.TryGetValue(fk, out var c1) ? c1 + 1 : 1;
            }
            var mat = new Material(WildPalms.Foliage()) { name = "Wild understory" };
            mat.SetTexture("_BaseMap", Atlas()); mat.SetFloat("_Cutoff", .42f); mat.SetFloat("_Translucency", .9f);
            if (mat.HasProperty("_Flex")) { mat.SetFloat("_Flex", .07f); mat.SetFloat("_Flutter", .6f); mat.SetFloat("_Stiff", 1.4f); }
            owned.Add(mat);
            int tris = 0, farTris = 0, renderers = 0;
            MeshRenderer Make(Cell cell, Transform parent)
            {
                if (cell == null || cell.v.Count == 0) return null;
                var mesh = new Mesh { name = "Wild understory", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(cell.v); mesh.SetNormals(cell.n); mesh.SetUVs(0, cell.uv); mesh.SetUVs(1, cell.r); mesh.SetColors(cell.c); mesh.SetTriangles(cell.i, 0);
                mesh.RecalculateBounds(); owned.Add(mesh);
                var go = new GameObject("Wild understory"); go.transform.SetParent(parent, true); owned.Add(go);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
                return r;
            }
            foreach (var kv in cells)
            {
                if (kv.Value.v.Count == 0) continue;
                var root = new GameObject("Wild understory cell"); root.transform.SetParent(transform, true); owned.Add(root);
                far.TryGetValue(kv.Key, out var fc);
                var nearR = Make(kv.Value, root.transform); var farR = Make(fc, root.transform);
                tris += kv.Value.i.Count / 3; if (fc != null) farTris += fc.i.Count / 3; renderers++;
                // a 40 yd cell: the full layer within ~75 yd of the camera, the 4-in-10 far level to ~450 yd, nothing past
                var lg = root.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(.55f, new Renderer[] { nearR }), new LOD(.09f, farR ? new Renderer[] { farR } : new Renderer[0]) }); lg.RecalculateBounds();
            }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in counts) sb.Append(kv.Key).Append(' ').Append(kv.Value).Append(", ");
            var nb = new System.Text.StringBuilder(); foreach (var kv in names) if (kv.Value > 5) nb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            Debug.Log($"[WildUnder] hole {n} ({(doGrid ? "layers" : "kit ferns")}): {sb}{tris} triangles near, {farTris} far, in {renderers} cells ({skipped} spots inside props skipped, {temp.Count} scenery ground meshes probed); lies {string.Join(",", lies)}; rejected lie/teegreen/depth/ray/name/slope/sea {string.Join(",", rej)}; box {minX:F0}..{maxX:F0} x {minD:F0}..{maxD:F0}");
        }

        /// The scenery beyond the rough is drawn but has no collider (the rules end at the rough), so a ray finds no ground
        /// there. For the build only: every turf/terrain mesh (GolfGround) without a collider gets a temporary MeshCollider,
        /// removed again before the frame ends.
        internal static List<Collider> TempGround()
        {
            var added = new List<Collider>(); var shaders = new Dictionary<string, int>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!m || !m.shader || !r.enabled || m.renderQueue >= 2450) continue;
                var sn = m.shader.name;
                if (sn.Contains("Ocean") || sn.Contains("Ice") || sn.Contains("Leaf") || sn.Contains("Foliage") || sn.Contains("Botanical") || sn.Contains("Plants") || sn.Contains("Wild") || sn.Contains("Real") || sn.Contains("Sky")) continue;
                var b = r.bounds; if (b.size.y > .45f * Mathf.Max(b.size.x, b.size.z) || Mathf.Max(b.size.x, b.size.z) < 8) continue;   // ground is broad and flat-ish
                if (r.GetComponent<Collider>()) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; added.Add(mc);
                shaders[sn] = shaders.TryGetValue(sn, out var k) ? k + 1 : 1;
            }
            Physics.SyncTransforms();
            var sb = new System.Text.StringBuilder(); foreach (var kv in shaders) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            Debug.Log($"[WildUnder] temporary ground probes: {sb}");
            return added;
        }
        internal static void DropTempGround(List<Collider> added) { foreach (var c in added) if (c) Object.DestroyImmediate(c); }

        /// The water surfaces drawn on the hole (GolfOcean / GolfIce renderers): their bounds and top.
        internal static List<Bounds> WaterSurfaces()
        {
            var list = new List<Bounds>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!m || !m.shader || !r.enabled) continue;
                if (m.shader.name == "GolfArcade/GolfOcean" || m.shader.name == "GolfArcade/GolfIce") list.Add(r.bounds);
            }
            return list;
        }
        /// Is the ground at (x, z) under a water surface?
        internal static bool Underwater(List<Bounds> waters, float x, float z, WildHeightMap hm = null)
        {
            if (hm != null) return !hm.Sample(x, z, out var gy, out _) || UnderwaterAt(waters, new Vector3(x, gy, z));
            if (!Physics.Raycast(new Vector3(x, 400, z), Vector3.down, out var hit, 800, ~0, QueryTriggerInteraction.Ignore)) return true;
            return UnderwaterAt(waters, hit.point);
        }
        internal static bool UnderwaterAt(List<Bounds> waters, Vector3 p)
        {
            foreach (var b in waters) if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z && p.y < b.max.y + .05f) return true;
            return false;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        // atlas cells (u = cell/4 + across/4, v = along the leaf from its base)
        const int FernCell = 0, BroadCell = 1, BladeCell = 2, TwigCell = 3;

        void Plant(Cell cell, Kind kind, Vector3 foot, Vector3 nrm, float s, System.Random rng, int hole)
        {
            float R() => (float)rng.NextDouble();
            float spin = R() * 360;
            Color tint; int count; float len, wid, elLo, elHi, droop; int atlas;
            switch (kind)
            {
                case Kind.Fern:
                    count = 5 + rng.Next(4); len = .95f * s; wid = .46f; elLo = 35; elHi = 70; droop = 95; atlas = FernCell;
                    tint = Color.Lerp(new Color(.95f, 1f, .9f), new Color(.85f, .95f, .75f), R()); break;
                case Kind.Broad:
                    count = 4 + rng.Next(4); len = 1.75f * s; wid = .58f; elLo = 45; elHi = 80; droop = 70; atlas = BroadCell;
                    tint = Color.Lerp(new Color(1f, 1f, 1f), new Color(.85f, .95f, .8f), R()); break;
                case Kind.Scrub:
                    count = 6 + rng.Next(4); len = .85f * s; wid = .9f; elLo = 40; elHi = 75; droop = 25; atlas = TwigCell;
                    tint = Color.Lerp(new Color(.95f, .92f, .82f), new Color(.85f, .88f, .78f), R()); break;
                case Kind.Creeper:
                    count = 7 + rng.Next(4); len = .9f * s; wid = .75f; elLo = 8; elHi = 28; droop = 20; atlas = TwigCell;
                    tint = Color.Lerp(new Color(.42f, .62f, .44f), new Color(.36f, .52f, .40f), R()); break;
                case Kind.Reed:
                    count = 5 + rng.Next(4); len = 1.55f * s; wid = .55f; elLo = 72; elHi = 86; droop = 18; atlas = BladeCell;
                    tint = Color.Lerp(new Color(.80f, .86f, .62f), new Color(.92f, .86f, .62f), R()); break;
                default:   // tussock
                    count = 4 + rng.Next(3); len = .6f * s; wid = .75f; elLo = 55; elHi = 82; droop = 30; atlas = BladeCell;
                    tint = hole == 17 || hole == 18 ? Color.Lerp(new Color(1.05f, .95f, .72f), new Color(.95f, .9f, .7f), R())
                                                    : Color.Lerp(new Color(.82f, .92f, .66f), new Color(.95f, .95f, .70f), R()); break;
            }
            float height = len * Mathf.Sin(elHi * Mathf.Deg2Rad) + .1f;
            var root = new Vector4(foot.x, foot.y, foot.z, Mathf.Max(.3f, len));
            var centre = foot + Vector3.up * height * .5f;
            for (int k = 0; k < count; k++)
            {
                float az = (spin + k * (360f / count) + (R() - .5f) * 40) * Mathf.Deg2Rad;
                float el = Mathf.Lerp(elLo, elHi, R()) * Mathf.Deg2Rad;
                float L = len * (.7f + R() * .45f);
                var start = foot + new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az)) * (.04f + R() * .08f) * s;
                Strip(cell, start, az, el, droop * Mathf.Deg2Rad * (.7f + R() * .5f), L, L * wid, atlas, tint * (.9f + R() * .2f), centre, root);
            }
        }

        /// One leaf/frond/blade card: leaves the base at elevation `el`, bends down by `droop` along its length (gravity),
        /// slightly cupped. The base is shaded (ambient occlusion), the tip catches the sky; the tip flutters.
        static void Strip(Cell cell, Vector3 start, float az, float el, float droop, float len, float width, int atlas, Color tint, Vector3 centre, Vector4 root)
        {
            int seg = len > 1.2f ? 4 : 3; var dirH = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
            var S = Vector3.Cross(Vector3.up, dirH).normalized;
            float u0 = atlas * .25f, u1 = u0 + .25f;
            int b = cell.v.Count; var p = start;
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg;
                float e = el - droop * Mathf.Pow(t, 1.5f);
                var T = dirH * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                var D = Vector3.Cross(T, S).normalized; if (D.y < 0) D = -D;
                float cup = width * .12f;
                var nrm = ((p - centre).normalized * .55f + Vector3.up * .6f).normalized;
                float ao = Mathf.Lerp(.42f, 1f, Mathf.Pow(t, .7f));
                var c = tint * ao; c.a = t;
                cell.v.Add(p - S * width * .5f - D * cup); cell.uv.Add(new Vector2(u0 + .002f, t)); cell.n.Add(nrm); cell.c.Add(c); cell.r.Add(root);
                cell.v.Add(p + S * width * .5f - D * cup); cell.uv.Add(new Vector2(u1 - .002f, t)); cell.n.Add(nrm); cell.c.Add(c); cell.r.Add(root);
                p += T * (len / seg);
            }
            for (int i = 0; i < seg; i++) { int a0 = b + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3; cell.i.Add(a0); cell.i.Add(b0); cell.i.Add(a1); cell.i.Add(a1); cell.i.Add(b0); cell.i.Add(b1); }
        }

        static Texture2D atlasTex;
        /// Four leaf shapes, each a column 256 wide (across the leaf) by 512 (along it, base at the bottom): a fern frond
        /// (rachis, ~20 pairs of slanted pinnae, each lobed), a broad banana/heliconia leaf on a petiole (midrib, side veins,
        /// a few wind tears), a tussock of seven grass blades, and a twig with small leaves. sRGB colours; mips keep coverage.
        static Texture2D Atlas()
        {
            if (atlasTex) return atlasTex;
            const int CW = 256, H = 512, W = CW * 4; int mips = 9;
            var px = new Color[W * H];
            float Hash(float a) { float h = Mathf.Sin(a * 127.1f + 311.7f) * 43758.5453f; return h - Mathf.Floor(h); }
            // 0 fern
            for (int y = 0; y < H; y++)
                for (int x = 0; x < CW; x++)
                {
                    float ay = y / (float)H, ax = (x + .5f) / CW, dx = Mathf.Abs(ax - .5f);
                    float w = .47f * Mathf.Pow(Mathf.Sin(Mathf.Clamp01(ay * 1.04f + .02f) * Mathf.PI), .75f) * (1 - ay * .2f);
                    if (ay < .12f) w *= ay / .12f * .4f;   // bare stipe at the base
                    Color c = default;
                    if (dx < .014f && ay < .97f) c = new Color(.30f, .34f, .16f, 1);
                    else if (dx < w)
                    {
                        float q = (ay - dx * .55f) * 24f; int j = Mathf.FloorToInt(q); float u = q - j;
                        float half = .36f * Mathf.Sqrt(Mathf.Max(0, 1 - dx / w));
                        float lobe = .07f * Mathf.Sin(dx * 210f);
                        if (Mathf.Abs(u - .5f) < half + lobe && ay > .1f)
                        {
                            float v = .88f + .24f * Hash(j + (ax > .5f ? 50 : 0));
                            c = Color.Lerp(new Color(.15f, .30f, .09f), new Color(.27f, .44f, .14f), Mathf.Clamp01(.3f + dx / w * .8f)) * v;
                            c = Color.Lerp(c, new Color(.36f, .48f, .17f), Mathf.Pow(ay, 4) * .6f); c.a = 1;
                        }
                    }
                    px[y * W + x] = c;
                }
            // 1 broad leaf on a petiole
            for (int y = 0; y < H; y++)
                for (int x = 0; x < CW; x++)
                {
                    float ay = y / (float)H, ax = (x + .5f) / CW, dx = Mathf.Abs(ax - .5f);
                    Color c = default;
                    if (ay < .30f) { if (dx < .022f + (.30f - ay) * .03f) c = new Color(.24f, .38f, .12f, 1); }
                    else
                    {
                        float t = (ay - .28f) / .72f;
                        float w = .48f * Mathf.Pow(Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI), .62f) * (1 - .18f * t);
                        if (dx < w)
                        {
                            float vein = Mathf.Abs(Mathf.Sin((t * 3.2f - dx * 1.9f) * 34f));
                            bool tear = dx > .07f && Hash(Mathf.Floor((t - dx * .32f) * 17f)) > .82f && Mathf.Abs(Mathf.Sin((t - dx * .32f) * 17f * Mathf.PI)) < .06f;
                            if (!tear)
                            {
                                c = Color.Lerp(new Color(.13f, .31f, .07f), new Color(.24f, .46f, .12f), .45f + .35f * vein * (1 - dx / w));
                                if (dx < .016f) c = new Color(.42f, .55f, .24f);
                                c = Color.Lerp(c, c * .7f, Mathf.Pow(dx / w, 6));                   // darker rolled edge
                                c = Color.Lerp(c, new Color(.42f, .40f, .18f), Mathf.Pow(dx / w, 14) * .6f);   // dry margin
                                c.a = 1;
                            }
                        }
                    }
                    px[y * W + CW + x] = c;
                }
            // 2 grass tussock: seven blades fanning from the base
            for (int k = 0; k < 7; k++)
            {
                float x0 = .5f + (k - 3) * .03f, x1 = .5f + (k - 3) * .12f + (Hash(k) - .5f) * .1f, lk = .62f + Hash(k + 9) * .37f;
                for (int y = 0; y < H; y++)
                {
                    float ay = y / (float)H; if (ay > lk) break;
                    float f = ay / lk; float xc = x0 + (x1 - x0) * Mathf.Pow(f, 1.4f); float wd = .028f * (1 - f * .92f);
                    int xa = Mathf.FloorToInt((xc - wd) * CW), xb = Mathf.CeilToInt((xc + wd) * CW);
                    for (int x = Mathf.Max(0, xa); x < Mathf.Min(CW, xb); x++)
                    {
                        var c = Color.Lerp(new Color(.20f, .33f, .12f), new Color(.46f, .48f, .24f), Mathf.Pow(f, 1.5f) * (.6f + .4f * Hash(k + 3)));
                        c *= .9f + .2f * Hash(k * 3 + 1); c.a = 1; px[y * W + CW * 2 + x] = c;
                    }
                }
            }
            // 3 twig with small leaves
            {
                var rng = new System.Random(3);
                float Rr() => (float)rng.NextDouble();
                void Dot(float fx, float fy, float rad, Color c)
                {
                    int cx = Mathf.RoundToInt(fx * CW), cy = Mathf.RoundToInt(fy * H); int rr = Mathf.CeilToInt(rad * CW);
                    for (int yy = -rr; yy <= rr; yy++) for (int xx = -rr; xx <= rr; xx++)
                        { if (xx * xx + yy * yy > rr * rr) continue; int X = cx + xx, Y = cy + yy; if (X < 0 || Y < 0 || X >= CW || Y >= H) continue; px[Y * W + CW * 3 + X] = c; }
                }
                void Twig(float x0, float y0, float ang, float len, int depth)
                {
                    float dx = Mathf.Cos(ang), dy = Mathf.Sin(ang); int steps = Mathf.CeilToInt(len * H);
                    for (int s2 = 0; s2 < steps; s2++)
                    {
                        float f = s2 / (float)steps; float x = x0 + dx * len * f * .5f, y = y0 + dy * len * f;
                        Dot(x, y, .006f * (1 - f * .6f) + .002f, new Color(.30f, .24f, .17f, 1));
                        if (f > .2f && Rr() < .22f) { float la = ang + (Rr() - .5f) * 2.4f; var lc = Color.Lerp(new Color(.30f, .38f, .20f), new Color(.46f, .52f, .30f), Rr()); lc.a = 1; Dot(x + Mathf.Cos(la) * .018f, y + Mathf.Sin(la) * .01f, .012f + Rr() * .008f, lc); }
                    }
                    if (depth < 3) for (int b = 0; b < 3; b++) { float f = .25f + Rr() * .6f; Twig(x0 + dx * len * f * .5f, y0 + dy * len * f, ang + (Rr() > .5f ? 1 : -1) * (.4f + Rr() * .5f), len * (.35f + Rr() * .3f), depth + 1); }
                }
                Twig(.5f, .0f, Mathf.PI * .5f, .95f, 0);
            }
            atlasTex = new Texture2D(W, H, TextureFormat.RGBA32, mips, false) { name = "Wild understory atlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            atlasTex.SetPixels(px, 0);
            int w0 = W, h0 = H; var cur = px;
            for (int m = 1; m < mips; m++)
            {
                int w2 = Mathf.Max(1, w0 / 2), h2 = Mathf.Max(1, h0 / 2); var nxt = new Color[w2 * h2];
                for (int y = 0; y < h2; y++)
                    for (int x = 0; x < w2; x++)
                    {
                        Color sum = default; float a = 0;
                        for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) { var q = cur[Mathf.Min(h0 - 1, y * 2 + dy) * w0 + Mathf.Min(w0 - 1, x * 2 + dx)]; sum += q * q.a; a += q.a; }
                        var o = a > 0 ? sum / a : default; o.a = Mathf.Clamp01(a / 4 * (1.3f + m * .12f));
                        nxt[y * w2 + x] = o;
                    }
                atlasTex.SetPixels(nxt, m); cur = nxt; w0 = w2; h0 = h2;
            }
            atlasTex.Apply(false, true);
            return atlasTex;
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
