using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Bowling
{
    /// map-polish 11-24: each open-air venue's surroundings made real (BowlingRealism runs these after the kit pass).
    /// The alley's own dressing (promenade, planters, bars, lounge, light poles) gets photographed surfaces and real finishes;
    /// the borrowed tennis world is re-finished or tidied where it read as a toy.
    public static class BowlingRealismWorld
    {
        const float SlabHalfX = 13.6f, SlabHalfZ = 20.0f;

        // ------------------------------------------------------------------ helpers

        static Material Photo(string set, Color tint, float smooth, float normal = 1, float coat = 0)
        {
            var c = Resources.Load<Texture2D>("MapPolish/" + set + "_C"); var n = Resources.Load<Texture2D>("MapPolish/" + set + "_N");
            var m = BowlingRealism.Coat(tint, smooth, 0, coat, .9f, c, Vector2.one, n, normal);
            m.name = "Real " + set;
            return m;
        }

        /// Replaces a floor quad's material, tiled `metres` per repeat over its size.
        static void Refloor(Renderer r, Material m, float metres)
        {
            var inst = new Material(m);
            var s = r.transform.lossyScale;
            inst.SetTextureScale("_BaseMap", new Vector2(s.x / metres, s.y / metres));
            r.sharedMaterial = inst;
        }

        /// Replaces a box's material, tiled by its top face (x, z) in `metres` per repeat.
        static void Retop(Renderer r, Material m, float metres)
        {
            var inst = new Material(m);
            var s = r.bounds.size;
            inst.SetTextureScale("_BaseMap", new Vector2(s.x / metres, s.z / metres));
            r.sharedMaterial = inst;
        }

        static IEnumerable<Renderer> Named(Transform t, System.Func<string, bool> pick)
        {
            if (!t) yield break;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) if (pick(r.name)) yield return r;
        }

        /// Shrubs as photographed leaf-cluster cards (the golf GolfLeafCards shader and atlas) filling a box.
        sealed class Shrubs
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color> c = new List<Color>(); readonly List<int> i = new List<int>();
            readonly System.Random rng = new System.Random(77);
            float R() => (float)rng.NextDouble();
            public int Cards => v.Count / 4;

            /// A mound of foliage over `b` (world): cards on a squashed ellipsoid, darker low and inside.
            public void Mound(Bounds b, float cardSize = .32f, float density = 26, Color? tint = null)
            {
                var centre = b.center; var ext = b.extents;
                float area = 4 * Mathf.PI * (ext.x * ext.y + ext.y * ext.z + ext.x * ext.z) / 3;
                int count = Mathf.Clamp(Mathf.RoundToInt(area * density / (cardSize * cardSize * 4)), 20, 900);
                var baseTint = tint ?? new Color(.86f, .92f, .80f);
                for (int k = 0; k < count; k++)
                {
                    var d = new Vector3(R() * 2 - 1, R() * .9f + .1f, R() * 2 - 1);
                    if (d.sqrMagnitude < 1e-4f) d = Vector3.up;
                    d.Normalize();
                    float depth = Mathf.Lerp(.72f, 1.04f, R());
                    var p = centre + Vector3.Scale(d, ext) * depth;
                    var outward = Vector3.Scale(d, new Vector3(1 / Mathf.Max(.05f, ext.x), 1 / Mathf.Max(.05f, ext.y), 1 / Mathf.Max(.05f, ext.z))).normalized;
                    var facing = (outward * .7f + new Vector3(R() - .5f, R() - .5f, R() - .5f)).normalized;
                    var side = Vector3.Cross(facing, Mathf.Abs(facing.y) > .9f ? Vector3.right : Vector3.up).normalized;
                    var up = Vector3.Cross(side, facing);
                    float roll = R() * Mathf.PI * 2, s = cardSize * (.75f + R() * .5f);
                    var e1 = (side * Mathf.Cos(roll) + up * Mathf.Sin(roll)) * s; var e2 = (-side * Mathf.Sin(roll) + up * Mathf.Cos(roll)) * s;
                    var light = (outward * .7f + Vector3.up * .35f).normalized;
                    float shade = Mathf.Lerp(.6f, 1.05f, Mathf.Clamp01(.5f + d.y * .6f)) * Mathf.Lerp(.75f, 1, (depth - .72f) / .32f);
                    var t = baseTint * shade * (.9f + R() * .16f); t.a = .3f + R() * .2f;
                    int cellIx = rng.Next(4); float ou = (cellIx & 1) * .5f, ov = (cellIx >> 1) * .5f;
                    int b0 = v.Count;
                    v.Add(p - e1 - e2); v.Add(p + e1 - e2); v.Add(p + e1 + e2); v.Add(p - e1 + e2);
                    uv.Add(new Vector2(ou, ov)); uv.Add(new Vector2(ou + .5f, ov)); uv.Add(new Vector2(ou + .5f, ov + .5f)); uv.Add(new Vector2(ou, ov + .5f));
                    for (int q = 0; q < 4; q++) { n.Add(light); c.Add(t); }
                    i.Add(b0); i.Add(b0 + 1); i.Add(b0 + 2); i.Add(b0); i.Add(b0 + 2); i.Add(b0 + 3);
                }
            }

            /// Photographed leaf cards over the green (leaf) triangles of a vertex-coloured tree mesh, in world space: the blob
            /// stays inside as the shaded core, the cards break its outline into leaves. Returns the cards added.
            public int Wrap(Mesh mesh, Matrix4x4 toWorld, float cardSize, float density, int cap)
            {
                if (!mesh || !mesh.isReadable) return 0;
                var verts = mesh.vertices; var cols = mesh.colors; var tris = mesh.triangles;
                if (cols == null || cols.Length != verts.Length) return 0;
                bool Green(Color q) => q.g > q.r * 1.08f && q.g > q.b * 1.08f;
                var keep = new List<int>(); var cum = new List<float>(); float sum = 0;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], d = tris[t + 2];
                    if (!Green(cols[a]) || !Green(cols[b]) || !Green(cols[d])) continue;
                    Vector3 pa = toWorld.MultiplyPoint3x4(verts[a]), pb = toWorld.MultiplyPoint3x4(verts[b]), pd = toWorld.MultiplyPoint3x4(verts[d]);
                    float ar = Vector3.Cross(pb - pa, pd - pa).magnitude * .5f; if (ar <= 1e-6f) continue;
                    keep.Add(t); sum += ar; cum.Add(sum);
                }
                if (keep.Count == 0) return 0;
                int count = Mathf.Min(cap, Mathf.RoundToInt(sum * density / (cardSize * cardSize)));
                for (int k = 0; k < count; k++)
                {
                    float pick = R() * sum; int lo = 0, hi = cum.Count - 1;
                    while (lo < hi) { int mid = (lo + hi) >> 1; if (cum[mid] < pick) lo = mid + 1; else hi = mid; }
                    int t = keep[lo];
                    Vector3 a = toWorld.MultiplyPoint3x4(verts[tris[t]]), b = toWorld.MultiplyPoint3x4(verts[tris[t + 1]]), c2 = toWorld.MultiplyPoint3x4(verts[tris[t + 2]]);
                    float u = R(), w = R(); if (u + w > 1) { u = 1 - u; w = 1 - w; }
                    var p = a + (b - a) * u + (c2 - a) * w;
                    var nrm = Vector3.Cross(b - a, c2 - a).normalized;
                    var col = cols[tris[t]] * (1 - u - w) + cols[tris[t + 1]] * u + cols[tris[t + 2]] * w;
                    var facing = (nrm * .7f + new Vector3(R() - .5f, R() - .5f, R() - .5f) * 1.1f).normalized;
                    var side = Vector3.Cross(facing, Mathf.Abs(facing.y) > .9f ? Vector3.right : Vector3.up).normalized;
                    var up = Vector3.Cross(side, facing);
                    float roll = R() * Mathf.PI * 2, s = cardSize * (.7f + R() * .55f) * .5f;
                    var e1 = (side * Mathf.Cos(roll) + up * Mathf.Sin(roll)) * s; var e2 = (-side * Mathf.Sin(roll) + up * Mathf.Cos(roll)) * s;
                    p += nrm * cardSize * (R() * .35f - .05f);
                    var light = (nrm * .75f + Vector3.up * .3f).normalized;
                    // the palette's own light and dark (its baked shading) on photographed leaves: normalised so the cards keep their photo colour
                    float lum = Mathf.Clamp(col.r * .3f + col.g * .59f + col.b * .11f, .05f, 1);
                    float shade = Mathf.Clamp(lum / .32f, .55f, 1.15f);
                    var tint = new Color(.9f, .95f, .82f) * shade * (.9f + R() * .16f); tint.a = .35f + R() * .25f;
                    int cellIx = rng.Next(4); float ou = (cellIx & 1) * .5f, ov = (cellIx >> 1) * .5f;
                    int b0 = v.Count;
                    v.Add(p - e1 - e2); v.Add(p + e1 - e2); v.Add(p + e1 + e2); v.Add(p - e1 + e2);
                    uv.Add(new Vector2(ou, ov)); uv.Add(new Vector2(ou + .5f, ov)); uv.Add(new Vector2(ou + .5f, ov + .5f)); uv.Add(new Vector2(ou, ov + .5f));
                    for (int q = 0; q < 4; q++) { n.Add(light); c.Add(tint); }
                    i.Add(b0); i.Add(b0 + 1); i.Add(b0 + 2); i.Add(b0); i.Add(b0 + 2); i.Add(b0 + 3);
                }
                return count;
            }

            public void Build(Transform parent, string name)
            {
                if (v.Count == 0) return;
                var shader = Resources.Load<Shader>("Course/Shaders/GolfLeafCards");
                if (!shader) { Debug.LogWarning("[BowlingRealism] leaf card shader missing"); return; }
                var mat = new Material(shader) { name = "Bowling leaf cards" };
                mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("MapPolish/LeafCards_C"));
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(i, 0); mesh.RecalculateBounds();
                var go = new GameObject(name); go.transform.SetParent(parent, false);
                // the vertices are world positions: undo the parent's transform
                go.transform.localPosition = Vector3.zero;
                var p = parent.localToWorldMatrix.inverse;
                var verts = new List<Vector3>(v.Count); foreach (var w in v) verts.Add(p.MultiplyPoint3x4(w));
                mesh.SetVertices(verts); mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On;
                Debug.Log($"[BowlingRealism] {name}: {Cards} leaf cards");
            }
        }

        /// Frameless glass balustrade with a steel cap rail round a slab edge (world rect), 1.1 m high.
        static void Balustrade(Transform parent, Vector3 centre, float hx, float hz, float y, float inset = .25f)
        {
            var glass = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Balustrade glass" };
            glass.SetFloat("_Surface", 1); glass.SetFloat("_Blend", 0);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.SetInt("_SrcBlend", (int)BlendMode.One); glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); glass.SetInt("_ZWrite", 0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.renderQueue = (int)RenderQueue.Transparent;
            glass.SetColor("_BaseColor", new Color(.55f, .66f, .66f, .14f)); glass.SetFloat("_Smoothness", .96f);
            var rail = BowlingRealism.Brushed(new Color(.74f, .76f, .78f), .8f);
            var shoe = BowlingRealism.Coat(new Color(.12f, .12f, .13f), .5f, 1, 0);
            float h = 1.1f, ax = hx - inset, az = hz - inset;
            void Side(Vector3 c, Vector3 size)
            {
                var g = BowlingClubLanes.Box(parent, "Balustrade glass", c + Vector3.up * (y + h / 2), size + Vector3.up * h, glass);
                g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                BowlingClubLanes.Box(parent, "Balustrade rail", c + Vector3.up * (y + h + .025f), new Vector3(Mathf.Max(size.x, .05f) + .01f, .05f, Mathf.Max(size.z, .05f) + .01f), rail);
                BowlingClubLanes.Box(parent, "Balustrade shoe", c + Vector3.up * (y + .05f), new Vector3(Mathf.Max(size.x, .08f), .1f, Mathf.Max(size.z, .08f)), shoe);
            }
            Side(centre + new Vector3(0, 0, az), new Vector3(2 * ax, 0, .02f));
            Side(centre + new Vector3(0, 0, -az), new Vector3(2 * ax, 0, .02f));
            Side(centre + new Vector3(ax, 0, 0), new Vector3(.02f, 0, 2 * az));
            Side(centre + new Vector3(-ax, 0, 0), new Vector3(.02f, 0, 2 * az));
        }

        // ------------------------------------------------------------------ rooftop

        public static void Rooftop(Transform alley, Transform world)
        {
            var pavers = Photo("BowlPavers", new Color(.92f, .92f, .94f), .32f, .8f);
            foreach (var r in Named(alley, n => n == "Promenade")) Refloor(r, pavers, 1.8f);
            var planter = BowlingRealism.Coat(new Color(.17f, .17f, .18f), .35f, 0, 0);
            var shrubs = new Shrubs();
            foreach (var r in Named(alley, n => n == "Planter")) r.sharedMaterial = planter;
            foreach (var r in Named(alley, n => n == "PlanterShrub"))
            {
                var b = r.bounds; r.enabled = false;
                b.Expand(new Vector3(.1f, .5f, .1f)); b.center += Vector3.up * .12f;
                shrubs.Mound(b, .3f);
            }
            shrubs.Build(alley, "Rooftop planting");
            var bar = BowlingRealism.Coat(new Color(.10f, .10f, .11f), .55f, 0, .6f);
            var marble = BowlingRealism.Coat(Color.white, .9f, 0, 1, .97f, BowlingAlleyKit.Tex("MarbleDark_Albedo"), new Vector2(1.5f, 1.5f));
            foreach (var r in Named(alley, n => n == "Bar")) r.sharedMaterial = bar;
            foreach (var r in Named(alley, n => n == "BarTop")) r.sharedMaterial = marble;
            var concrete = Photo("BowlPavers", new Color(.82f, .82f, .84f), .3f, .5f);
            foreach (var r in Named(alley, n => n == "GalleryTier")) Retop(r, concrete, 1.8f);
            foreach (var r in Named(alley, n => n == "StringLightPoles")) r.sharedMaterial = BowlingRealism.Coat(new Color(.06f, .06f, .065f), .45f, .6f, 0);
            if (world)
            {
                // the deck slab and its coping in real concrete pavers; the coral band becomes a dark metal fascia
                foreach (var r in Named(world, n => n == "Rooftop deck")) Retop(r, pavers, 1.8f);
                foreach (var r in Named(world, n => n.StartsWith("Band "))) r.sharedMaterial = BowlingRealism.Coat(new Color(.08f, .085f, .09f), .6f, .8f, 0);
                foreach (var r in Named(world, n => n.StartsWith("Coping"))) r.sharedMaterial = BowlingRealism.Coat(new Color(.72f, .72f, .73f), .3f, 0, 0);
                Balustrade(world, Vector3.zero, SlabHalfX, SlabHalfZ, 0);   // in the world root's own space (its origin is the slab top centre)
                int fi = 0;
                foreach (var (fx, fz) in new[] { (-1f, 1f), (1f, 1f), (-1f, -1f), (1f, -1f) })
                    BowlingFlag.Plant(world, world.position + new Vector3(fx * (SlabHalfX - .7f), 0, fz * (SlabHalfZ - .7f)), 6.5f, 200, fi % 2 == 0 ? new Color(.08f, .1f, .2f) : new Color(.72f, .72f, .74f), fi++);
                // the towers' glass mirrors the photographed sky (its sun where the key light is), polished like real curtain
                // walls; the window lamps are a few warm offices at dusk, not orange tiles
                var skyTex = Resources.Load<Texture2D>("MapPolish/BowlRooftopSky");
                var sun = RenderSettings.sun; float phi = sun ? Mathf.Atan2(-sun.transform.forward.z, -sun.transform.forward.x) * Mathf.Rad2Deg : 0;
                var done = new HashSet<Material>();
                var (glassC, glassE) = CurtainWall();
                foreach (var r in world.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        if (!m || !done.Add(m) || m.shader.name != "GolfArcade/TennisTowerAtmosphere") continue;
                        if (skyTex) { m.SetTexture("_SkyPanorama", skyTex); m.SetFloat("_SkyRotation", 360f * (.6045f - .5f) - phi); }
                        // every family becomes a glass curtain wall (the family keeps a faint cast of its old colour)
                        m.SetTexture("_BaseMap", glassC); m.SetTexture("_EmissionMap", glassE);
                        var t = m.GetColor("_BaseColor"); float l = t.r * .3f + t.g * .59f + t.b * .11f;
                        m.SetColor("_BaseColor", Color.Lerp(new Color(l, l, l), t, .25f));
                        m.SetColor("_EmissionColor", new Color(1f, .78f, .52f) * .9f);
                        m.SetFloat("_Smoothness", .9f); m.SetFloat("_Metallic", .35f);
                    }
                if (System.Environment.GetEnvironmentVariable("BOWL_ROOF_KIT") != "0") TowerTops(world);
                // the towers' painted crowns and trims in metal and stone; the observation tower in concrete
                var steel = BowlingRealism.Brushed(new Color(.55f, .57f, .6f), .7f);
                var stone = BowlingRealism.Coat(new Color(.62f, .61f, .6f), .3f, 0, 0);
                foreach (var r in world.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.name;
                    if (n == "Saucer shaft") r.sharedMaterial = stone;
                    else if (n == "Tower teal" || n == "Tower gold" || n == "Tower coral" || n == "Deck tower fins" || n == "Deck tower bands") r.sharedMaterial = steel;
                    else if (n == "Tower trim" || n == "Deck tower ledges") r.sharedMaterial = stone;
                }
            }
        }

        /// Real skyline roofs: every skyline tower's flat top (found from the facade meshes: the highest vertices per 8 m cell,
        /// kept where no neighbour cell is higher) gets a mechanical penthouse, a few plant boxes and, on some, an antenna
        /// mast with a red aircraft light. Two combined meshes (concrete/steel + lamp) for the whole skyline.
        static void TowerTops(Transform world)
        {
            // pass 1: the highest vertex per 8 m cell; pass 2: the centroid of the vertices at that height (the roof itself)
            var top = new Dictionary<Vector2Int, float>(); var sum = new Dictionary<Vector2Int, Vector3>();
            const float Cell = 8;
            var towers = new List<MeshRenderer>();
            foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true))
                if (r.enabled && (r.name.StartsWith("Towers ") || r.name == "Deck tower") && r.GetComponent<MeshFilter>()?.sharedMesh && r.GetComponent<MeshFilter>().sharedMesh.isReadable) towers.Add(r);
            Vector2Int KeyOf(Vector3 wp) => new Vector2Int(Mathf.FloorToInt(wp.x / Cell), Mathf.FloorToInt(wp.z / Cell));
            foreach (var r in towers)
                foreach (var lv in r.GetComponent<MeshFilter>().sharedMesh.vertices)
                {
                    var wp = r.transform.TransformPoint(lv); var k = KeyOf(wp);
                    if (!top.TryGetValue(k, out var y) || wp.y > y) top[k] = wp.y;
                }
            foreach (var r in towers)
                foreach (var lv in r.GetComponent<MeshFilter>().sharedMesh.vertices)
                {
                    var wp = r.transform.TransformPoint(lv); var k = KeyOf(wp);
                    if (wp.y < top[k] - .6f) continue;
                    sum.TryGetValue(k, out var a); sum[k] = a + new Vector3(wp.x, wp.z, 1);
                }
            var cube = BowlingVenue.Primitive(PrimitiveType.Cube); var cyl = BowlingVenue.Primitive(PrimitiveType.Cylinder);
            var solid = new List<CombineInstance>(); var lamps = new List<CombineInstance>();
            var rng = new System.Random(23); float R() => (float)rng.NextDouble();
            var alley = world.position; int roofs = 0; var placed = new List<Vector3>();
            foreach (var kv in top)
            {
                var k = kv.Key; float y = kv.Value;
                if (y < -15) continue;   // below the cloud tops
                bool peak = true;
                for (int dz = -1; dz <= 1 && peak; dz++) for (int dx = -1; dx <= 1; dx++)
                    if ((dx != 0 || dz != 0) && top.TryGetValue(new Vector2Int(k.x + dx, k.y + dz), out var ny) && ny > y + .01f) { peak = false; break; }
                if (!peak) continue;
                var sk = sum[k]; var c = new Vector3(sk.x / sk.z, y, sk.y / sk.z);   // on the roof, not the cell centre
                if (new Vector2(c.x - alley.x, c.z - alley.z).magnitude < 26) continue;   // not on the alley's own tower
                bool dup = false;   // a flat roof is many equal "peaks": one dressing per roof
                foreach (var o in placed) if (new Vector2(o.x - c.x, o.z - c.z).sqrMagnitude < 18 * 18 && Mathf.Abs(o.y - c.y) < 2.5f) { dup = true; break; }
                if (dup) continue;
                placed.Add(c); roofs++;
                var q = Quaternion.Euler(0, R() * 90, 0);
                // the penthouse (lift motor room / plant room), then plant boxes and ducts round it
                var ph = new Vector3(2.5f + R() * 2.5f, 2.2f + R() * 1.8f, 2.5f + R() * 2.5f);
                solid.Add(BowlingVenue.Part(cube, c + q * new Vector3(R() - .5f, 0, R() - .5f) + Vector3.up * ph.y / 2, q, ph));
                int boxes = 2 + rng.Next(4);
                for (int b = 0; b < boxes; b++)
                {
                    var bs = new Vector3(.8f + R() * 1.6f, .6f + R() * 1.1f, .8f + R() * 1.4f);
                    solid.Add(BowlingVenue.Part(cube, c + q * new Vector3((R() - .5f) * 4f, 0, (R() - .5f) * 4f) + Vector3.up * bs.y / 2, q, bs));
                }
                if (R() < .55f)
                {
                    float mh = 6 + R() * 12; var at = c + q * new Vector3((R() - .5f) * 3, 0, (R() - .5f) * 3) + Vector3.up * ph.y;
                    solid.Add(BowlingVenue.Part(cyl, at + Vector3.up * mh / 2, Quaternion.identity, new Vector3(.35f, mh / 2, .35f)));
                    solid.Add(BowlingVenue.Part(cyl, at + Vector3.up * mh * .35f, Quaternion.identity, new Vector3(.9f, .08f, .9f)));   // a dish ring
                    lamps.Add(BowlingVenue.Part(cube, at + Vector3.up * (mh + .25f), Quaternion.Euler(45, 45, 0), Vector3.one * .5f));   // a lit cube reads as the same dot at 100+ m, at 12 triangles not 768
                }
            }
            if (solid.Count > 0)
            {
                var concrete = BowlingRealism.Coat(new Color(.34f, .35f, .37f), .35f, .3f, 0);
                var go = BowlingVenue.Combine(world, "Skyline rooftop plant", solid, concrete, false);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // the parts are in world space
                if (lamps.Count > 0)
                {
                    var red = BowlingClubLanes.Glow(new Color(1f, .08f, .05f), 4.5f);
                    var lg = BowlingVenue.Combine(world, "Skyline aircraft lights", lamps, red, false);
                    lg.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                }
            }
            Debug.Log($"[BowlingRealism] skyline roofs dressed: {roofs} ({solid.Count} parts, {lamps.Count} aircraft lights)");
        }

        static Texture2D curtainC, curtainE;
        /// A glass curtain wall for the skyline: 4 x 6 panes per tile (the facade families' modules), thin aluminium mullions,
        /// a dark spandrel at each floor slab, glass from blue-grey to slate with a little per-pane variation (alpha = glass for
        /// the tower shader's sky reflection), and a few warm offices still lit at dusk.
        static (Texture2D, Texture2D) CurtainWall()
        {
            if (curtainC) return (curtainC, curtainE);
            const int w = 256, h = 512, cols = 4, rows = 6;
            curtainC = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Curtain wall", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            curtainE = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Curtain wall lamps", wrapMode = TextureWrapMode.Repeat };
            var pc = new Color[w * h]; var pe = new Color[w * h];
            var rng = new System.Random(41); var lit = new bool[cols * rows]; var tone = new float[cols * rows];
            for (int k = 0; k < lit.Length; k++) { lit[k] = rng.NextDouble() < .07; tone[k] = (float)rng.NextDouble(); }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float fu = x / (float)w * cols, fv = y / (float)h * rows; int cx = (int)fu, cy = (int)fv; float u = fu - cx, v = fv - cy;
                    bool mull = u < .03f || u > .97f, spandrel = v < .14f, transom = Mathf.Abs(v - .62f) < .012f;
                    int k = cy * cols + cx; Color c, e = Color.black;
                    if (mull || transom) c = new Color(.62f, .64f, .67f, 0);
                    else if (spandrel) c = new Color(.16f, .17f, .19f, 0) * (.9f + .1f * Mathf.PerlinNoise(x * .3f, y * .3f));
                    else
                    {
                        float g = (1 - v) * .5f + tone[k] * .35f;   // brighter low in the pane (sky reflected at grazing)
                        c = Color.Lerp(new Color(.10f, .13f, .17f), new Color(.24f, .30f, .36f), g); c.a = 1;
                        if (lit[k]) { e = new Color(.9f, .72f, .48f) * (.55f + .45f * (1 - v)); c = Color.Lerp(c, new Color(.5f, .42f, .32f, 1), .35f); }
                    }
                    pc[y * w + x] = c; pe[y * w + x] = e;
                }
            curtainC.SetPixels(pc); curtainC.Apply(true); curtainE.SetPixels(pe); curtainE.Apply(true);
            return (curtainC, curtainE);
        }

        // ------------------------------------------------------------------ beach court

        public static void Beach(Transform alley, Transform world)
        {
            var deck = Photo("BowlDeck", new Color(1.05f, .98f, .9f), .35f, .8f);
            foreach (var r in Named(alley, n => n == "Promenade")) Refloor(r, deck, 2.2f);
            foreach (var r in Named(alley, n => n == "CourtLine")) r.enabled = false;
            var limewash = BowlingRealism.Coat(new Color(.90f, .88f, .83f), .3f, 0, 0);
            var teak = BowlingRealism.Coat(new Color(.62f, .44f, .30f), .6f, 0, .7f, .9f, BowlingAlleyKit.Tex("Teak_Albedo"), new Vector2(.5f, .5f), BowlingAlleyKit.Tex("Teak_Normal"), .5f);
            foreach (var r in Named(alley, n => n == "Bar" || n == "GalleryTier")) r.sharedMaterial = limewash;
            foreach (var r in Named(alley, n => n == "BarTop")) r.sharedMaterial = teak;
            foreach (var r in Named(alley, n => n == "StringLightPoles")) r.sharedMaterial = teak;
            var linen = BowlingRealism.Coat(new Color(.78f, .75f, .69f), .15f, 0, 0, .9f, null, new Vector2(6, 6), BowlingAlleyKit.Tex("Rattan_Normal"), .35f);
            linen.SetTextureScale("_BaseMap", new Vector2(6, 6));
            foreach (var r in Named(alley, n => n == "GalleryTier")) Retop(r, deck, 1.6f);
            foreach (var r in Named(alley, n => n == "Settee" || n == "SetteeBack")) r.sharedMaterial = linen;
            if (!world) return;
            // the resort's blob trees: photographed leaf-cluster cards over every crown (the blob stays as the shaded core)
            var leaves = new Shrubs(); int trees = 0, budget = 84000;
            var crowns = new List<MeshRenderer>();
            foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true))
                if (r.enabled && (r.name.StartsWith("Tennis trees") || r.name.StartsWith("Tennis foliage near"))) crowns.Add(r);
            // nearest first: the cards go where the cameras look
            var c0 = alley.position;
            crowns.Sort((a, b) => (a.bounds.center - c0).sqrMagnitude.CompareTo((b.bounds.center - c0).sqrMagnitude));
            foreach (var r in crowns)
            {
                if (budget <= 0) break;
                var mf = r.GetComponent<MeshFilter>(); if (!mf) continue;
                int got = leaves.Wrap(mf.sharedMesh, r.localToWorldMatrix, .75f, 1.5f, Mathf.Min(budget, 2200));
                if (got > 0) { trees++; budget -= got; }
            }
            leaves.Build(world, "Resort leaf cards");
            // resort flags at the bank's far corners and by the lounge, rippling in the sea breeze
            float bx0 = BowlingAlleyKit.BankLeft - 2.2f, bx1 = BowlingAlleyKit.BankRight + 2.2f; int fj = 0;
            foreach (var (fx, fz) in new[] { (bx0, 21.5f), (bx1, 21.5f), (bx0, -14f), (bx1, -14f) })
                BowlingFlag.Plant(world, new Vector3(fx, BowlingAlleyKit.SetteeFloor, fz), 6f, 200, fj++ % 2 == 0 ? new Color(.9f, .88f, .82f) : new Color(.05f, .35f, .38f), fj);
            Debug.Log("[BowlingRealism] beach: leaf cards on " + trees + " tree cells");
        }

        // ------------------------------------------------------------------ crater

        public static void Crater(Transform alley, Transform world)
        {
            var basalt = BowlingRealism.Coat(new Color(.42f, .40f, .41f), .4f, 0, 0, .9f, BowlingAlleyKit.Tex("Basalt_Albedo"), Vector2.one, BowlingAlleyKit.Tex("Basalt_Normal"), 1);
            foreach (var r in Named(alley, n => n == "Promenade")) Refloor(r, basalt, 2.2f);
            var obsidian = BowlingRealism.Coat(new Color(.045f, .042f, .046f), .85f, 0, 1, .96f);
            foreach (var r in Named(alley, n => n == "Bar")) r.sharedMaterial = obsidian;
            foreach (var r in Named(alley, n => n == "BarTop" || n == "GalleryTier")) r.sharedMaterial = basalt;
            if (!world) return;
            if (System.Environment.GetEnvironmentVariable("BOWL_CRATER_SCULPT") != "0") SculptBowl(world);
            // the crater's smooth painted walls, keel, ledges and islands in photographed rock (the golf GolfRock triplanar scan)
            var rock = Rock(new Color(.10f, .09f, .088f), .028f);
            rock.SetFloat("_BumpScale", 2.2f); rock.SetFloat("_HeightStrength", .85f); rock.SetFloat("_GeologicalMacro", .8f); rock.SetFloat("_StrataStrength", .07f);
            int walls = 0;
            foreach (var r in Named(world, n => n.StartsWith("Bowl ") || n == "Rock keel" || n == "Ledge rocks" || n == "Basalt islands"))
            {
                var mats = r.sharedMaterials; for (int k = 0; k < mats.Length; k++) mats[k] = rock; r.sharedMaterials = mats; walls++;
            }
            // the eruption: the golf Magma ash column (billowing, sun-lit top, lava-lit underside, volcanic lightning) for the particle plume
            foreach (var ps in world.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name != "Plume") continue;
                var pr = ps.GetComponent<ParticleSystemRenderer>(); if (pr) pr.enabled = false;
                var vent = ps.transform.position;
                var away = vent - alley.position; away.y = 0; away = away.sqrMagnitude > 1 ? away.normalized : Vector3.forward;
                var drift = (Vector3.Cross(Vector3.up, away) * .8f + away * .4f).normalized;
                var plume = new GameObject("Bowling ash column").AddComponent<GolfArcade.Course.VolcanoPlume>();
                plume.Init(vent, 11, 190, drift, 110);
            }
            // the lava: the golf Magma "real crust" (drifting black crust plates, glowing seams, open churning pools; falls with a hot core)
            var golfLava = Shader.Find("GolfArcade/GolfLava"); int lavas = 0;
            var crustShader = Resources.Load<Shader>("Bowling/Shaders/BowlingLavaCrust"); Material crustMat = null;
            var swapped = new Dictionary<Material, Material>();
            if (golfLava)
                foreach (var r in world.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials; bool any = false;
                    for (int k = 0; k < mats.Length; k++)
                    {
                        var m = mats[k]; if (!m || m.shader.name != "GolfArcade/TennisLava") continue;
                        if ((r.name == "Lava lake" || r.name == "Lavafall landing pools") && crustShader)
                        {
                            crustMat ??= new Material(crustShader) { name = "Bowling lava crust" };
                            mats[k] = crustMat; any = true; continue;
                        }
                        if (!swapped.TryGetValue(m, out var g))
                        {
                            g = new Material(golfLava) { name = m.name + " (real crust)" };
                            g.CopyPropertiesFromMaterial(m);
                            g.SetFloat("_RealCrust", 1); g.SetFloat("_HotBoost", 2.4f);
                            g.SetFloat("_Cascade", r.name == "Lavafalls" ? 1 : 0);
                            g.SetColor("_Deep", new Color(.16f, .04f, .02f)); g.SetColor("_Crust", new Color(.30f, .07f, .02f));
                            // the seams and the melt a deep red-orange (thin dull cracks, not a yellow lattice); the falls stay hotter
                            bool fall = r.name == "Lavafalls";
                            g.SetColor("_Flow", fall ? new Color(.85f, .22f, .03f) : new Color(.50f, .07f, .012f));
                            g.SetColor("_Hot", fall ? new Color(1.1f, .42f, .08f) : new Color(.90f, .22f, .03f));
                            g.SetFloat("_HotBoost", fall ? 2f : 1.35f);
                            swapped[m] = g;
                        }
                        mats[k] = g; any = true;
                    }
                    if (any) { r.sharedMaterials = mats; lavas++; }
                }
            // the ember sprites read as big yellow bokeh balls at bowling distance
            foreach (var r in Named(world, n => n == "Embers" || n == "Lava fountain")) r.enabled = false;
            var obsidianDeck = BowlingRealism.Coat(new Color(.03f, .028f, .032f), .9f, 0, 1, .97f);
            foreach (var r in Named(world, n => n == "Obsidian deck" || n == "Obsidian pylons" || n == "Channel kerbs" || n.StartsWith("Melt ") || n == "Brazier bowl" || n == "Brazier stand"))
                r.sharedMaterial = obsidianDeck;
            // steam boiling off where the falls land (the golf ash column as pale, thin steam)
            int steams = 0;
            foreach (var r in Named(world, n => n == "Lavafall landing pools"))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var cells = new Dictionary<Vector2Int, (Vector3 sum, int n)>();
                foreach (var lv in mf.sharedMesh.vertices)
                {
                    var wp = r.transform.TransformPoint(lv); var key = new Vector2Int(Mathf.FloorToInt(wp.x / 18), Mathf.FloorToInt(wp.z / 18));
                    cells.TryGetValue(key, out var c); cells[key] = (c.sum + wp, c.n + 1);
                }
                var pools = new List<Vector3>(); foreach (var c in cells.Values) if (c.n >= 6) pools.Add(c.sum / c.n);
                pools.Sort((a, b) => (a - alley.position).sqrMagnitude.CompareTo((b - alley.position).sqrMagnitude));
                foreach (var at in pools)
                {
                    if (steams >= 5) break;
                    var steam = new GameObject("Lava pool steam").AddComponent<GolfArcade.Course.VolcanoPlume>();
                    steam.Init(at, 6, 55, new Vector3(.6f, 0, .4f).normalized, 18, 22, 16, new Color(.78f, .74f, .72f), .9f, .32f);
                    steams++;
                }
            }
            Debug.Log("[BowlingRealism] crater: rock on " + walls + " wall pieces, real-crust lava on " + lavas + ", steam columns " + steams);
        }

        /// The tennis crater's bowl is a smooth lathe (256 segments round the lake): carve it into a real caldera wall. Ridged
        /// noise pushes buttresses out and cuts gullies in (radially, up to ~7 m), finer crags on top, and lava-flow benches
        /// across it; the displacement fades out within a few degrees of every lava fall (the falls are ribbons laid on the
        /// old surface) and toward the lake shore. Visual only (the bowl has no collider).
        static void SculptBowl(Transform world)
        {
            var lake = world.TransformPoint(new Vector3(0, -46, 0));
            // where the falls run: their angles round the lake, 1-degree bins
            var near = new float[360]; for (int k = 0; k < 360; k++) near[k] = 999;
            foreach (var r in Named(world, n => n == "Lavafalls"))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                foreach (var lv in mf.sharedMesh.vertices)
                {
                    var wp = r.transform.TransformPoint(lv);
                    int a = ((int)Mathf.Round(Mathf.Atan2(wp.z - lake.z, wp.x - lake.x) * Mathf.Rad2Deg) + 360) % 360;
                    for (int d = -10; d <= 10; d++) { int k = (a + d + 360) % 360; near[k] = Mathf.Min(near[k], Mathf.Abs(d)); }
                }
            }
            float Ridge(float x, float y) => 1 - Mathf.Abs(Mathf.PerlinNoise(x, y) * 2 - 1);
            int moved = 0;
            foreach (var r in Named(world, n => n.StartsWith("Bowl ")))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var mesh = mf.sharedMesh; var v = mesh.vertices; var tf = r.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    var wp = tf.TransformPoint(v[i]);
                    var d = new Vector3(wp.x - lake.x, 0, wp.z - lake.z); float rad = d.magnitude; if (rad < 1) continue;
                    var dir = d / rad;
                    float ang = Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg, arc = ang * Mathf.Deg2Rad * rad;   // metres round the wall
                    int bin = ((int)Mathf.Round(ang) + 360) % 360;
                    float fallKeep = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.5f, 7f, near[bin]));
                    float h = wp.y - lake.y;
                    float shore = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(4, 22, h));
                    // buttresses and gullies running down the wall (stretched vertically), crags on them, benches across
                    float big = Ridge(arc / 34f, h / 70f) * 1.0f + Ridge(arc / 15f + 7, h / 34f) * .55f;
                    float crag = (Mathf.PerlinNoise(arc / 5.5f + 3, h / 4.5f) - .5f) * 1.6f + (Mathf.PerlinNoise(arc / 2.2f, h / 2.2f) - .5f) * .6f;
                    float bench = Mathf.SmoothStep(0, 1, Mathf.Abs(Mathf.Repeat(h / 13f + Mathf.PerlinNoise(arc / 40f, 9) * .8f, 1) - .5f) * 2) * 1.4f;
                    float disp = ((big - .78f) * -9.5f + crag * 1.7f + bench * 1.5f - 1.1f) * fallKeep * shore;
                    wp += dir * disp + Vector3.up * crag * .35f * fallKeep * shore;
                    v[i] = tf.InverseTransformPoint(wp); moved++;
                }
                mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            }
            Debug.Log("[BowlingRealism] crater bowl sculpted: " + moved + " vertices");
        }

        /// Photographed rock (Resources/MapPolish/WildRock, Poly Haven rock_face_03) through the golf GolfRock triplanar
        /// shader, tinted to `target` (linear) from the scan's own mean.
        static Material Rock(Color target, float repeatsPerMetre)
        {
            var shader = Shader.Find("GolfArcade/GolfRock");
            var c = Resources.Load<Texture2D>("MapPolish/WildRock_C"); var nm = Resources.Load<Texture2D>("MapPolish/WildRock_N");
            if (!shader || !c) return BowlingRealism.Coat(target.gamma, .2f, 0, 0);
            var m = new Material(shader) { name = "Bowling photographed rock" };
            var mean = new Vector3(.2302f, .1437f, .0825f);
            var tint = new Color(Mathf.Min(4, target.r / mean.x), Mathf.Min(4, target.g / mean.y), Mathf.Min(6, target.b / mean.z));
            m.SetTexture("_BaseMap", c); m.SetColor("_BaseColor", tint.gamma);
            if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.4f); }
            m.SetFloat("_Rock", 1); m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_WorldUV", 0);
            m.SetFloat("_RockScale", repeatsPerMetre); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", .12f); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0);
            m.SetFloat("_HeightStrength", .55f); m.SetFloat("_GeologicalMacro", .6f); m.SetFloat("_Smoothness", .12f);
            return m;
        }
    }

    /// A cloth flag on a pole that ripples in the wind (a 13 x 9 vertex grid re-shaped every frame on the CPU: ~100 verts).
    public sealed class BowlingFlag : MonoBehaviour
    {
        Mesh mesh; Vector3[] rest, v; float phase, gust;
        const int Nx = 13, Ny = 9; const float W = 1.6f, H = 1.0f;

        public static void Plant(Transform parent, Vector3 foot, float height, float yaw, Color cloth, int seed)
        {
            var pole = BowlingRealism.Brushed(new Color(.78f, .79f, .8f), .75f);
            var local = parent.InverseTransformPoint(foot);   // `foot` is in world space; the boxes are placed in the parent's
            var p = BowlingClubLanes.Box(parent, "Flagpole", local + Vector3.up * height / 2, new Vector3(.06f, height, .06f), pole);
            p.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            BowlingClubLanes.Box(parent, "Flagpole finial", local + Vector3.up * (height + .04f), new Vector3(.1f, .08f, .1f), pole);
            var go = new GameObject("Flag"); go.transform.SetParent(parent, false);
            go.transform.position = foot + Vector3.up * (height - .08f); go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var f = go.AddComponent<BowlingFlag>(); f.phase = seed * 1.7f;
            var m = BowlingRealism.Coat(cloth, .12f, 0, 0); m.SetFloat("_Cull", 0); m.name = "Flag cloth";
            f.Build(m);
        }

        void Build(Material m)
        {
            rest = new Vector3[Nx * Ny]; v = new Vector3[rest.Length]; var uv = new Vector2[rest.Length]; var tri = new List<int>();
            for (int y = 0; y < Ny; y++) for (int x = 0; x < Nx; x++)
                { int i = y * Nx + x; rest[i] = new Vector3(x / (float)(Nx - 1) * W, -y / (float)(Ny - 1) * H, 0); uv[i] = new Vector2(x / (float)(Nx - 1), 1 - y / (float)(Ny - 1)); }
            for (int y = 0; y < Ny - 1; y++) for (int x = 0; x < Nx - 1; x++)
                { int i = y * Nx + x; tri.AddRange(new[] { i, i + Nx, i + 1, i + 1, i + Nx, i + Nx + 1 }); }
            mesh = new Mesh { name = "Flag" }; mesh.MarkDynamic(); mesh.vertices = rest; mesh.uv = uv; mesh.SetTriangles(tri, 0);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.TwoSided;
            Step(0);
        }

        void Update() => Step(Time.time);

        void Step(float t)
        {
            if (mesh == null) return;
            gust = .75f + .25f * Mathf.PerlinNoise(t * .3f, phase);
            for (int i = 0; i < rest.Length; i++)
            {
                var r = rest[i]; float u = r.x / W, w = -r.y / H;
                float wave = Mathf.Sin(t * 5.2f + phase - u * 7.5f + w * .9f) * .5f + Mathf.Sin(t * 8.1f + phase * 2 - u * 13f) * .18f;
                float sag = (1 - gust) * u * u * .35f;   // a lull lets the fly end droop
                v[i] = new Vector3(r.x * (.96f + .04f * gust), r.y - sag, wave * .16f * u * gust);
            }
            mesh.vertices = v; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
    }
}
