using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish 11-24 (cliffside session): a real lighthouse in place of the Majestic kit's toy one. Built in code at
    /// the kit piece's spot and height (the kit renderers go off; its solid collider stays):
    ///   tower    a tapered whitewashed masonry cylinder with a slight concave flare, block courses, rain streaks under the
    ///            windows and the gallery, salt/algae grime at the foot, small deep-set windows and a door facing the tee
    ///   gallery  a corbelled stone deck with a black iron railing (posts + two rails)
    ///   lantern  a 12-sided glazed room (dark glass, red-painted mullions), a faintly glinting lens inside, a red
    ///            dome with a vent ball and a lightning rod
    ///   base     a rough stone plinth and, where the ground is flat enough, a keeper's cottage (whitewash, slate roof,
    ///            chimney)
    /// Materials: URP Lit with textures painted here (whitewash, slate), so there is nothing to download.
    /// GOLF_REAL_LIGHTHOUSE=0 keeps the kit lighthouse.
    public static class RealLighthouse
    {
        static Material wall, stone, glass, red, iron, lens, slate, deck;
        static Texture2D wallC, wallN, slateC;
        static int missing;
        public static void NewHole() => missing = 0;

        public static int Replace(GameObject model)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_REAL_LIGHTHOUSE") == "0") return 0;
            int n = 0;
            var found = GameObject.Find("Majestic Lighthouse");   // one per Cliffside hole (MajesticHoleKit)
            if (!found) { if (++missing == 8) OnStack(); return 0; }
            if (found)
            {
                var t = found.transform;
                if (t.Find("Real lighthouse")) return 0;
                var off = GameObject.Find("Majestic Lighthouse (real, offshore)"); if (off) Object.Destroy(off);   // the kit's came after all
                var rs = t.GetComponentsInChildren<Renderer>(true);
                Bounds b = default; bool any = false;
                foreach (var r in rs)
                {
                    if (r.name.Contains("_LOD1") || r.name.Contains("_LOD2") || r.name.Contains("Impostor") || r.name.Contains("Beam")) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (!any) return 0;
                foreach (var r in rs) r.enabled = false;
                foreach (var g in t.GetComponentsInChildren<LODGroup>(true)) g.enabled = false;
                var hv = HoleView.Current; Vector3 tee = hv ? HoleView.ToWorld(hv.Hole.Tee) : t.position - t.forward * 100;
                Build(t, new Vector3(t.position.x, b.min.y, t.position.z), b.size.y, tee);
                Debug.Log($"[RealLighthouse] replaced the kit lighthouse at {t.position:F0} (height {b.size.y:F1} yd, footprint {b.size.x:F1} x {b.size.z:F1})");
                n++;
            }
            return n;
        }

        /// Where MajesticHoleKit means the lighthouse to stand (yards from the pin along tee->pin, and to the right); when the
        /// kit finds no land there it drops it. Real coasts put such lights on a rock offshore: a broad stack in the sea.
        static readonly Dictionary<int, Vector2> KitSpot = new() { [8] = new Vector2(190, 240), [9] = new Vector2(170, 210), [15] = new Vector2(90, 250), [7] = new Vector2(120, 80) };
        static void OnStack()
        {
            var hv = HoleView.Current; if (!hv || !KitSpot.TryGetValue(hv.Hole.Number, out var spot) || !RealSeaStacks.Ready) return;
            Vector3 tee = HoleView.ToWorld(hv.Hole.Tee), pin = HoleView.ToWorld(hv.Hole.Pin); var fwd = pin - tee; fwd.y = 0; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
            var at = pin + fwd * spot.x + right * spot.y; at.y = 0;
            float rockH = 9f, H = 34f;
            var holder = new GameObject("Majestic Lighthouse (real, offshore)"); holder.transform.SetParent(hv.transform, true);
            RealSeaStacks.Stack(holder.transform, at, 15f, rockH, .05f, 777, true);
            Build(holder.transform, at + Vector3.up * (rockH + .3f), H, tee);
            Debug.Log($"[RealLighthouse] hole {hv.Hole.Number}: no kit lighthouse on land, built one offshore on a stack at {at:F0}");
        }

        static void Materials()
        {
            if (wall) return;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            PaintWall(); PaintSlate();
            Material M(string name, Color c, float smooth, Texture2D tex = null, Texture2D nrm = null, float bump = 1)
            {
                var m = new Material(lit) { name = "Real lighthouse " + name, enableInstancing = true };
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0);
                if (tex) m.SetTexture("_BaseMap", tex);
                if (nrm) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
                return m;
            }
            wall = M("whitewash", new Color(1f, 1f, .99f), .14f, wallC, wallN, 1.1f);
            stone = M("plinth", new Color(.58f, .56f, .52f), .08f, wallC, wallN, 2f);
            deck = M("gallery", new Color(.70f, .69f, .66f), .1f, wallC, wallN, 1f);
            glass = M("glass", new Color(.035f, .05f, .055f), .96f);
            red = M("red paint", new Color(.46f, .07f, .05f), .45f);
            iron = M("iron", new Color(.025f, .025f, .027f), .35f);
            slate = M("slate", new Color(.55f, .58f, .62f), .25f, slateC);
            lens = M("lens", new Color(.30f, .26f, .18f), .9f);
            lens.EnableKeyword("_EMISSION"); lens.SetColor("_EmissionColor", new Color(.9f, .72f, .40f) * .25f);
            lens.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        // ---------------------------------------------------------------- textures
        static float Hash(int x, int y) { unchecked { int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float Noise(float x, float y, int wrapX)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y); float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int x0 = ((ix % wrapX) + wrapX) % wrapX, x1 = (x0 + 1) % wrapX;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, iy), Hash(x1, iy), fx), Mathf.Lerp(Hash(x0, iy + 1), Hash(x1, iy + 1), fx), fy);
        }
        static float Fbm(float x, float y, int wrap, int oct = 5) { float s = 0, a = .5f; for (int o = 0; o < oct; o++) { s += a * Noise(x, y, wrap); x *= 2; y *= 2; wrap *= 2; a *= .5f; } return s; }

        /// Whitewashed masonry, u = once round the tower, v = foot (0) to gallery (1). The door is at u .5, windows above it.
        const int TW = 512, TH = 1024;
        static readonly float[] WindowV = { .30f, .52f, .74f };
        static void PaintWall()
        {
            var col = new Color[TW * TH]; var h = new float[TW * TH];
            const int rows = 70;
            for (int y = 0; y < TH; y++)
            {
                float v = y / (float)TH;
                int row = Mathf.FloorToInt(v * rows); float rv = v * rows - row;
                for (int x = 0; x < TW; x++)
                {
                    float u = x / (float)TW;
                    // blocks: courses with staggered joints, very soft under the lime wash
                    float bu = u * 48 + (row % 2) * .5f; int bi = Mathf.FloorToInt(bu); float fu = bu - bi;
                    float joint = Mathf.Min(Mathf.SmoothStep(0, .06f, rv) * Mathf.SmoothStep(0, .06f, 1 - rv), Mathf.SmoothStep(0, .03f, fu) * Mathf.SmoothStep(0, .03f, 1 - fu));
                    float block = Hash(bi % 48, row) * .05f;
                    float n = Fbm(u * 24, v * 48, 24);
                    float wash = .93f + (n - .5f) * .10f - block - (1 - joint) * .07f;
                    // rain streaks: thin vertical runs, stronger under the windows and the gallery
                    float streak = Fbm(u * 160, v * 3, 160, 3); streak = Mathf.Pow(Mathf.Clamp01((streak - .45f) * 2.2f), 2) * .16f;
                    float underGallery = Mathf.SmoothStep(.80f, 1f, v) * .10f;
                    float grime = streak * (.5f + .5f * v) + underGallery * (.6f + .8f * Fbm(u * 90, v * 6, 90, 3));
                    // salt and algae at the foot
                    float foot = Mathf.SmoothStep(.10f, 0f, v + (Fbm(u * 40, v * 20, 40, 3) - .5f) * .06f);
                    var c = new Color(wash, wash * .995f, wash * .975f);
                    c = Color.Lerp(c, new Color(.52f, .50f, .44f), Mathf.Clamp01(grime));
                    c = Color.Lerp(c, new Color(.36f, .38f, .30f), foot * .7f);
                    float height = joint * .6f + n * .4f;
                    // windows under each other above the door and a door at the foot (u .5)
                    float du = Mathf.Abs(u - .5f) * 48;   // in block widths
                    foreach (float wv in WindowV)
                    {
                        float dv = Mathf.Abs(v - wv) * rows;   // in courses
                        if (du < .75f && dv < 1.6f) { c = new Color(.03f, .035f, .04f); height = 0; }
                        else if (du < 1.05f && dv < 1.9f) { c *= .92f; height = .9f; }   // dressed stone surround
                        if (du < .9f && v < wv - 1.6f / rows && v > wv - 8f / rows) c = Color.Lerp(c, new Color(.48f, .45f, .38f), .25f * (1 - (wv - 1.6f / rows - v) * rows / 6.4f));   // run-off under the sill
                    }
                    if (du < 1.1f && v < 4.2f / rows) { c = du < .9f && v < 3.9f / rows ? new Color(.10f, .17f, .16f) * (.85f + .3f * Noise(u * 300, v * 30, 300)) : c * .9f; height = du < .9f ? .2f : .9f; }
                    col[y * TW + x] = c; h[y * TW + x] = height;
                }
            }
            wallC = new Texture2D(TW, TH, TextureFormat.RGBA32, true) { name = "Lighthouse whitewash", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 4 };
            wallC.SetPixels(col); wallC.Apply(true, false);
            wallN = Normal(h, TW, TH, 2.5f, "Lighthouse whitewash normal");
        }

        static void PaintSlate()
        {
            const int S = 256; var col = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S; int row = Mathf.FloorToInt(v * 16); float rv = v * 16 - row;
                    float bu = u * 10 + (row % 2) * .5f; int bi = Mathf.FloorToInt(bu); float fu = bu - bi;
                    float edge = Mathf.SmoothStep(0, .12f, rv) * Mathf.SmoothStep(0, .05f, fu) * Mathf.SmoothStep(0, .05f, 1 - fu);
                    float t = .30f + Hash(bi % 10, row % 16) * .08f + (Fbm(u * 32, v * 32, 32, 4) - .5f) * .08f;
                    t *= .55f + .45f * edge;
                    col[y * S + x] = new Color(t * .92f, t * .96f, t * 1.05f);
                }
            slateC = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "Lighthouse cottage slate", anisoLevel = 4 };
            slateC.SetPixels(col); slateC.Apply(true, false);
        }

        static Texture2D Normal(float[] h, int w, int hgt, float k, string name)
        {
            var px = new Color[w * hgt];
            for (int y = 0; y < hgt; y++)
                for (int x = 0; x < w; x++)
                {
                    float l = h[y * w + (x + w - 1) % w], r = h[y * w + (x + 1) % w], d = h[Mathf.Max(0, y - 1) * w + x], u = h[Mathf.Min(hgt - 1, y + 1) * w + x];
                    var n = new Vector3((l - r) * k, (d - u) * k, 1).normalized;
                    px[y * w + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            var t = new Texture2D(w, hgt, TextureFormat.RGBA32, true, true) { name = name, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            t.SetPixels(px); t.Apply(true, false); return t;
        }

        // ---------------------------------------------------------------- geometry
        sealed class MB
        {
            public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<int> i = new();
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(i, 0); m.RecalculateTangents(); m.RecalculateBounds(); return m;
            }
            /// A surface of revolution through (radius, height) points; uv.x round (u0 at the +Z axis), uv.y the profile's v.
            public void Lathe(IList<Vector2> prof, IList<float> pv, int seg, bool flat = false, float uScale = 1)
            {
                for (int k = 0; k < prof.Count - 1; k++)
                {
                    Vector2 a = prof[k], b = prof[k + 1];
                    for (int s = 0; s < seg; s++)
                    {
                        float t0 = s / (float)seg, t1 = (s + 1) / (float)seg;
                        Vector3 P(Vector2 q, float t) { float ang = t * Mathf.PI * 2; return new Vector3(Mathf.Sin(ang) * q.x, q.y, Mathf.Cos(ang) * q.x); }
                        Vector3 p00 = P(a, t0), p10 = P(a, t1), p01 = P(b, t0), p11 = P(b, t1);
                        int o = v.Count; v.Add(p00); v.Add(p10); v.Add(p11); v.Add(p01);
                        uv.Add(new Vector2(t0 * uScale, pv[k])); uv.Add(new Vector2(t1 * uScale, pv[k])); uv.Add(new Vector2(t1 * uScale, pv[k + 1])); uv.Add(new Vector2(t0 * uScale, pv[k + 1]));
                        Vector2 e = b - a; var pn = new Vector2(e.y, -e.x).normalized;   // profile normal (outward when going up)
                        if (pn.x < 0 && Mathf.Abs(e.y) > 1e-5f) pn = -pn;
                        if (Mathf.Abs(e.y) < 1e-5f) pn = new Vector2(0, b.x < a.x ? 1 : -1);   // a flat ring: up if it closes inward
                        Vector3 N(float t) { float ang = t * Mathf.PI * 2; return new Vector3(Mathf.Sin(ang) * pn.x, pn.y, Mathf.Cos(ang) * pn.x).normalized; }
                        if (flat) { var fn = N((t0 + t1) * .5f); n.Add(fn); n.Add(fn); n.Add(fn); n.Add(fn); }
                        else { n.Add(N(t0)); n.Add(N(t1)); n.Add(N(t1)); n.Add(N(t0)); }
                        i.Add(o); i.Add(o + 2); i.Add(o + 1); i.Add(o); i.Add(o + 3); i.Add(o + 2);
                    }
                }
            }
            public void Box(Vector3 c, Vector3 size, Quaternion rot, float uvScale = 1)
            {
                var hs = size * .5f;
                Vector3[] f = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var d in f)
                {
                    Vector3 u = Mathf.Abs(d.y) > .5f ? Vector3.right : Vector3.up, w = Vector3.Cross(d, u);
                    Vector3 cc = c + rot * Vector3.Scale(d, hs), U = rot * Vector3.Scale(u, hs), W = rot * Vector3.Scale(w, hs);
                    int o = v.Count; var nn = rot * d;
                    v.Add(cc - U - W); v.Add(cc - U + W); v.Add(cc + U + W); v.Add(cc + U - W);
                    for (int k = 0; k < 4; k++) n.Add(nn);
                    float su = (2 * U).magnitude * uvScale, sw = (2 * W).magnitude * uvScale;
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(sw, 0)); uv.Add(new Vector2(sw, su)); uv.Add(new Vector2(0, su));
                    i.Add(o); i.Add(o + 1); i.Add(o + 2); i.Add(o); i.Add(o + 2); i.Add(o + 3);
                }
            }
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                var nn = Vector3.Cross(b - a, c - a).normalized; int o = v.Count;
                v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn); uv.Add(ua); uv.Add(ub); uv.Add(uc);
                i.Add(o); i.Add(o + 1); i.Add(o + 2);
            }
        }

        static void Part(Transform parent, string name, MB mb, Material m, bool shadows = true)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.Mesh(name);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
        }

        /// The lighthouse in a unit of tower height H (yd): foot at `foot`, the door turned to the tee.
        static void Build(Transform kit, Vector3 foot, float H, Vector3 tee)
        {
            Materials();
            var root = new GameObject("Real lighthouse").transform; root.SetParent(kit, true);
            var toTee = tee - foot; toTee.y = 0;
            root.SetPositionAndRotation(foot, Quaternion.LookRotation(toTee.sqrMagnitude > 1 ? toTee.normalized : Vector3.forward));
            root.localScale = Vector3.one;
            H = Mathf.Clamp(H, 8f, 34f);   // the kit piece is scaled up for distance (53 yd by hole 9's green); a real coastal tower is ~25-35 m
            // proportions of a classic 30 m coastal tower: foot radius .105 H, gallery at .76 H
            float r0 = .105f * H, r1 = .066f * H, yG = .76f * H;

            // tower: slight concave flare at the foot (entasis), door (u .5) facing +Z = the tee
            var tower = new MB(); var prof = new List<Vector2>(); var pv = new List<float>();
            float baseY = .045f * H;
            for (int k = 0; k <= 24; k++) { float t = k / 24f; float r = Mathf.Lerp(r0, r1, Mathf.Pow(t, .8f)); prof.Add(new Vector2(r, baseY + (yG - baseY) * t)); pv.Add(t); }
            tower.Lathe(prof, pv, 48);
            // the lathe starts u at +Z (the tee); the texture's door is at u .5: turn by half a revolution
            var towerGo = new GameObject("tower"); towerGo.transform.SetParent(root, false); towerGo.transform.localRotation = Quaternion.Euler(0, 180, 0);
            Part(towerGo.transform, "Lighthouse tower", tower, wall);

            // rough stone plinth: a low stepped octagon with a battered face
            if (RealSeaStacks.Ready)
            {
                // a natural rock outcrop under the foot (low broad stack), the tower set into it
                var rockBase = RealSeaStacks.Stack(root, foot + Vector3.down * .8f, r0 * 1.3f, baseY + .8f + .01f * H, 0, 4242, false, blocks: false);   // a low outcrop (r0 x1.75 read as a big grey dome by hole 9's green)   // no fallen blocks: on hole 9 they landed on the green
                rockBase.name = "Lighthouse rock";
            }
            else
            {
            var plinth = new MB();
            plinth.Lathe(new[] { new Vector2(r0 * 1.55f, -.05f * H), new Vector2(r0 * 1.50f, .02f * H), new Vector2(r0 * 1.32f, .028f * H), new Vector2(r0 * 1.26f, baseY), new Vector2(r0 * .9f, baseY) }, new[] { 0f, .02f, .03f, .05f, .06f }, 10, true, 3);
            Part(root, "Lighthouse plinth", plinth, stone);
            }

            // gallery: corbel ring, deck slab, then the lantern pedestal
            var gal = new MB(); float rd = r1 * 1.55f, tD = .018f * H;
            gal.Lathe(new[] { new Vector2(r1 * .98f, yG - .05f * H), new Vector2(r1 * 1.12f, yG - .03f * H), new Vector2(rd * .96f, yG - tD), new Vector2(rd, yG - tD * .6f), new Vector2(rd, yG), new Vector2(r1 * .2f, yG) },
                      new[] { .80f, .84f, .88f, .9f, .92f, .95f }, 40);
            Part(root, "Lighthouse gallery", gal, deck);
            float rp = r1 * .92f, hp = .045f * H;   // lantern pedestal (watch room)
            var ped = new MB(); ped.Lathe(new[] { new Vector2(rp, yG), new Vector2(rp, yG + hp), new Vector2(rp * 1.06f, yG + hp), new Vector2(rp * 1.06f, yG + hp * 1.15f), new Vector2(rp * .2f, yG + hp * 1.15f) }, new[] { .2f, .4f, .42f, .44f, .5f }, 32);
            Part(root, "Lighthouse watch room", ped, red);

            // iron railing round the gallery
            var rail = new MB(); int posts = 28; float rr = rd * .97f, hr = .045f * H, th = .0045f * H;
            for (int k = 0; k < posts; k++)
            {
                float a = k * Mathf.PI * 2 / posts; var c = new Vector3(Mathf.Sin(a) * rr, yG + hr * .5f, Mathf.Cos(a) * rr);
                rail.Box(c, new Vector3(th, hr, th), Quaternion.Euler(0, a * Mathf.Rad2Deg, 0));
            }
            foreach (float yy in new[] { yG + hr, yG + hr * .5f })
                rail.Lathe(new[] { new Vector2(rr + th * .7f, yy - th * .6f), new Vector2(rr + th * .7f, yy + th * .6f), new Vector2(rr - th * .7f, yy + th * .6f), new Vector2(rr - th * .7f, yy - th * .6f), new Vector2(rr + th * .7f, yy - th * .6f) }, new[] { 0f, .25f, .5f, .75f, 1f }, 56);
            Part(root, "Lighthouse railing", rail, iron, false);

            // lantern room: 12 glass panes in red mullions, a lens inside
            float yL = yG + hp * 1.15f, hL = .085f * H, rl = r1 * .82f; const int sides = 12;
            var pane = new MB(); pane.Lathe(new[] { new Vector2(rl, yL), new Vector2(rl, yL + hL) }, new[] { 0f, 1f }, sides, true);
            var paneGo = new GameObject("lantern"); paneGo.transform.SetParent(root, false); paneGo.transform.localRotation = Quaternion.Euler(0, 180f / sides, 0);
            Part(paneGo.transform, "Lighthouse lantern glass", pane, glass, false);
            var mull = new MB(); float mw = .006f * H;
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2 / sides; var c = new Vector3(Mathf.Sin(a) * rl, yL + hL * .5f, Mathf.Cos(a) * rl);
                mull.Box(c, new Vector3(mw, hL, mw * 1.4f), Quaternion.Euler(0, a * Mathf.Rad2Deg, 0));
            }
            foreach (float yy in new[] { yL + hL * .02f, yL + hL * .5f, yL + hL * .98f })
                mull.Lathe(new[] { new Vector2(rl * 1.02f, yy - mw * .5f), new Vector2(rl * 1.02f, yy + mw * .5f), new Vector2(rl * .97f, yy + mw * .5f) }, new[] { 0f, .5f, 1f }, sides, true);
            var mullGo = new GameObject("mullions"); mullGo.transform.SetParent(root, false); mullGo.transform.localRotation = Quaternion.Euler(0, 180f / sides, 0);
            Part(mullGo.transform, "Lighthouse lantern frame", mull, red);
            var ln = new MB(); ln.Lathe(new[] { new Vector2(rl * .25f, yL + hL * .15f), new Vector2(rl * .42f, yL + hL * .35f), new Vector2(rl * .45f, yL + hL * .55f), new Vector2(rl * .38f, yL + hL * .78f), new Vector2(rl * .12f, yL + hL * .88f) }, new[] { 0f, .25f, .5f, .75f, 1f }, 16, true);
            Part(root, "Lighthouse lens", ln, lens, false);

            // dome roof, vent ball and lightning rod
            float yR = yL + hL; var dome = new MB(); var dp = new List<Vector2>(); var dv = new List<float>();
            dp.Add(new Vector2(rl * 1.14f, yR)); dv.Add(0);
            for (int k = 0; k <= 10; k++) { float t = k / 10f; float ang = t * Mathf.PI * .5f; dp.Add(new Vector2(Mathf.Cos(ang) * rl * 1.08f, yR + .012f * H + Mathf.Sin(ang) * .055f * H)); dv.Add(.1f + t * .9f); }
            dome.Lathe(dp, dv, 32);
            float yB = yR + .067f * H, rb = .014f * H;
            var ball = new List<Vector2>(); var bv = new List<float>();
            for (int k = 0; k <= 8; k++) { float a = -Mathf.PI * .5f + k * Mathf.PI / 8; ball.Add(new Vector2(Mathf.Max(.0005f, Mathf.Cos(a) * rb), yB + rb + Mathf.Sin(a) * rb)); bv.Add(k / 8f); }
            dome.Lathe(ball, bv, 16);
            Part(root, "Lighthouse dome", dome, red);
            var rod = new MB(); rod.Box(new Vector3(0, yB + rb * 2 + .025f * H, 0), new Vector3(.002f * H, .05f * H, .002f * H), Quaternion.identity);
            Part(root, "Lighthouse lightning rod", rod, iron, false);

            Cottage(root, foot, H, r0);
        }

        /// A keeper's cottage beside the tower, away from the tee, only where the ground under it is level with the foot.
        static void Cottage(Transform root, Vector3 foot, float H, float r0)
        {
            float L = .40f * H, W = .20f * H, hw = .11f * H, hr = .09f * H;
            foreach (float side in new[] { 1f, -1f })
            {
                var c = new Vector3(side * (r0 * 1.6f + W * .5f + .01f * H), 0, -L * .15f);   // local: beside the tower, set back from the tee
                bool level = true;
                foreach (var d in new[] { new Vector3(-W, 0, -L), new Vector3(W, 0, -L), new Vector3(-W, 0, L), new Vector3(W, 0, L), Vector3.zero })
                {
                    var w = root.TransformPoint(c + d * .5f);
                    if (!Physics.Raycast(w + Vector3.up * 40, Vector3.down, out var hit, 80, ~GolfSolidProps.Mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - foot.y) > .025f * H || hit.collider.name.Contains("Water") || hit.collider.name.Contains("WATER")) { level = false; break; }
                }
                if (!level) continue;
                var walls = new MB(); walls.Box(c + Vector3.up * (hw * .5f - .02f * H), new Vector3(W, hw + .04f * H, L), Quaternion.identity, 1f / (.25f * H));
                // gable ends
                for (int e = -1; e <= 1; e += 2)
                {
                    float z = c.z + e * L * .5f;
                    var a = new Vector3(c.x - W * .5f, hw, z); var b = new Vector3(c.x + W * .5f, hw, z); var t = new Vector3(c.x, hw + hr, z);
                    if (e > 0) walls.Tri(a, t, b, new Vector2(0, .3f), new Vector2(.5f, .4f), new Vector2(1, .3f)); else walls.Tri(a, b, t, new Vector2(0, .3f), new Vector2(1, .3f), new Vector2(.5f, .4f));
                }
                var roofGo = new MB(); float over = .02f * H;
                for (int s = -1; s <= 1; s += 2)
                {
                    var eave = new Vector3(c.x + s * (W * .5f + over), hw - over * .6f, 0); var ridge = new Vector3(c.x, hw + hr + over * .3f, 0);
                    var mid = (eave + ridge) * .5f; var dir = ridge - eave; float len = dir.magnitude;
                    var rot = Quaternion.LookRotation(Vector3.forward, Vector3.Cross(Vector3.forward, dir.normalized) * -s);
                    roofGo.Box(new Vector3(mid.x, mid.y, c.z), new Vector3(len, .012f * H, L + over * 2), Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg), 1f / (.12f * H));
                }
                roofGo.Box(c + new Vector3(W * .2f, hw + hr * .9f, L * .32f), new Vector3(.035f * H, .07f * H, .05f * H), Quaternion.identity, 1f / (.25f * H));   // chimney
                Part(root, "Keeper's cottage", walls, wall);
                Part(root, "Keeper's cottage roof", roofGo, slate);
                Debug.Log($"[RealLighthouse] keeper's cottage on the {(side > 0 ? "right" : "left")}");
                return;
            }
        }
    }
}
