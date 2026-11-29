using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GolfArcade.Tennis
{
    /// map-polish 11-24 (tennis): every venue pushed toward a photograph. Render-only; no collider, rule or camera changes.
    ///   sky    a photographed Poly Haven sky (CC0) on Skybox/Panoramic per venue, its sun turned onto the key light,
    ///          the rendered sky's billboard clouds hidden
    ///   court  TennisRealCourt: acrylic grit, coats, wear, shoe streaks, ball marks, run-off dust, satin sky sheen, net shadow
    ///   net    a real knotted net (TennisRealNet), white tape with stitching, centre strap, round posts with a winder
    ///   venue  per venue (TennisRealism.Resort/Rooftop/Crater.cs)
    /// TENNIS_REAL=0 = the game as it was. Per part: TENNIS_REAL_SKY / _COURT / _NET / _VENUE = 0.
    [DefaultExecutionOrder(10060)]
    public sealed partial class TennisRealism : MonoBehaviour
    {
        public static bool Enabled => Env("TENNIS_REAL") != "0";
        static string Env(string k) => Environment.GetEnvironmentVariable(k);
        static bool Part(string k) => Env("TENNIS_REAL_" + k) != "0";

        TennisVenueKind venue; GameObject arena; Light sun; Camera cam;
        Material sky; float sunU; Texture2D refl;
        readonly List<Object> owned = new();
        Transform root;

        public static void Attach(GameObject host, GameObject arena, Light sun, Camera cam)
        {
            if (!Enabled || !arena) return;
            var r = host.GetComponent<TennisRealism>() ?? host.AddComponent<TennisRealism>();
            r.arena = arena; r.sun = sun; r.cam = cam; r.venue = TennisVenue.Current;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            r.Build();
            Debug.Log($"[TennisRealism] {r.venue} built in {clock.ElapsedMilliseconds} ms");
            r.Cost();
        }

        void Build()
        {
            root = new GameObject("Tennis realism").transform; root.SetParent(arena.transform, true);
            if (Part("SKY")) Sky();
            if (Part("COURT")) Court();
            if (Part("NET")) Net();
            if (Part("VENUE"))
                switch (venue)
                {
                    case TennisVenueKind.Resort: Resort(); break;
                    case TennisVenueKind.Skyscraper: Rooftop(); break;
                    case TennisVenueKind.Volcano: Crater(); break;
                }
            RenderPipelineManager.beginContextRendering += BeforeRender;
        }

        /// What this layer adds for the phone: triangles and draw calls it built, triangles it switched off.
        void Cost()
        {
            int tris = 0, draws = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<Renderer>(); if (!r || !r.enabled || !mf.sharedMesh) continue;
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) tris += (int)mf.sharedMesh.GetIndexCount(i) / 3;
                draws += mf.sharedMesh.subMeshCount;
            }
            Debug.Log($"[TennisRealism] cost {venue}: +{tris} triangles in {draws} draws under 'Tennis realism' (leaf cards / ash column counted at their own roots)");
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= BeforeRender;
            Shader.SetGlobalFloat("_GolfHideRenderedClouds", 0);
            foreach (var o in owned) if (o) Destroy(o);
        }

        float nextSweep; int sweeps;
        void LateUpdate()
        {
            if (Time.unscaledTime < nextSweep) return;
            nextSweep = Time.unscaledTime + (++sweeps < 30 ? .1f : sweeps < 60 ? .5f : 5f);   // 11-24 phone test ("there is a freeze in tennis that happens a lot"): a sweep is a few scene-wide searches (82 ms at the start, 2-3 ms after on a Mac, several times that on a phone); it ran every frame for 240 frames, then each second. Now 3 s at 10 Hz, 15 s at 2 Hz, then every 5 s; the cloud cards are dropped in their shader instead
            var sw = System.Diagnostics.Stopwatch.StartNew(); Sweep(); GolfArcade.Game.PerfSweep.Add("tennisSweep", sw.Elapsed.TotalMilliseconds);
        }

        /// Things other systems re-enable or build late (the rendered sky's cloud cards, weather dressing).
        void Sweep()
        {
            // after the first ~20 s everything late has been built: keep only the grade (cheap), no scene-wide searches mid-match
            if (sweeps > 60) { Photographic(); return; }
            // DreamWorldArt's fantasy catalogue (giant sculpted cones, glowing minerals) has no place in a photograph
            if (Env("TENNIS_REAL_DECLUTTER") != "0")
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (r.enabled && r.name.StartsWith("Dream catalogue")) r.enabled = false;
            if (sky) Shader.SetGlobalFloat("_GolfHideRenderedClouds", 1);   // (RenderedClouds draws nothing: no scene search for its cards)
            Photographic();
            VenueSweep();
            if (sweeps == 30) LateCensus();
        }
        partial void VenueSweep();
        partial void LateCensus();

        // =================================================================================== sky
        static (string tex, string refl, float sunU, float elevation, float exposure) SkyFor(TennisVenueKind v) => v switch
        {
            TennisVenueKind.Skyscraper => ("TennisRooftopSky", "TennisReflRooftop", .5997f, 9f, 1f),
            TennisVenueKind.Volcano => ("MagmaSky", "TennisReflCrater", .6038f, 6f, 1f),
            _ => ("TennisResortSky", "TennisReflResort", .6005f, 43f, 1f),
        };

        void Sky()
        {
            var s = SkyFor(venue);
            var photo = Resources.Load<Texture2D>("MapPolish/" + s.tex);
            refl = Resources.Load<Texture2D>("MapPolish/" + s.refl);
            var shader = Shader.Find("Skybox/Panoramic");
            if (!photo || !shader) { Debug.LogWarning("[TennisRealism] sky photo missing: " + s.tex); return; }
            sky = new Material(shader) { name = "Tennis photographed sky " + venue }; owned.Add(sky);
            sky.SetTexture("_MainTex", photo);
            sky.SetFloat("_Mapping", 1); sky.SetFloat("_ImageType", 0); sky.SetFloat("_MirrorOnBack", 0);
            sky.SetFloat("_Exposure", s.exposure); sky.SetColor("_Tint", new Color(.5f, .5f, .5f));
            sunU = s.sunU;
            if (sun)
            {
                // keep the venue's sun azimuth (shadows fall where the design put them), take the photo's elevation
                var to = -sun.transform.forward; var flat = new Vector3(to.x, 0, to.z).normalized;
                float e = s.elevation * Mathf.Deg2Rad;
                var dir = flat * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
                sun.transform.rotation = Quaternion.LookRotation(-dir);
            }
            if (cam) cam.clearFlags = CameraClearFlags.Skybox;
            Point();
            Sweep();
        }

        void BeforeRender(ScriptableRenderContext context, List<Camera> cameras) { KeyLight(); Point(); }

        /// The photographed sun is where the key light comes from: Majestic / DreamEnvironment set the light in
        /// LateUpdate, so the elevation (and a photographic, less golden colour) is put back right before drawing.
        void KeyLight()
        {
            var s = RenderSettings.sun ? RenderSettings.sun : sun;
            if (!s || !sky || Env("TENNIS_REAL_LIGHT") == "0") return;
            var spec = SkyFor(venue);
            if (venue == TennisVenueKind.Skyscraper)
            {
                // dusk sky light from the photo (cool blue above, the warm horizon at eye level), not violet
                RenderSettings.ambientSkyColor = new Color(.25f, .31f, .45f);
                RenderSettings.ambientEquatorColor = new Color(.36f, .33f, .32f);
                RenderSettings.ambientGroundColor = new Color(.15f, .15f, .16f);
            }
            if (venue == TennisVenueKind.Resort)
            {
                var to = -s.transform.forward; var flat = new Vector3(to.x, 0, to.z);
                if (flat.sqrMagnitude < 1e-4f) return;
                flat.Normalize(); float e = spec.elevation * Mathf.Deg2Rad;
                s.transform.rotation = Quaternion.LookRotation(-(flat * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e)));
                s.color = Color.Lerp(s.color, new Color(1f, .955f, .90f), .8f);
                s.shadowStrength = Mathf.Max(s.shadowStrength, .82f);
            }
        }

        /// Majestic's grade was made for a toy-bright look (saturation +40 at the resort): a photograph's grade instead.
        Volume grade;
        void Photographic()
        {
            if (Env("TENNIS_REAL_GRADE") == "0") return;
            if (!grade) { var go = GameObject.Find("Majestic grade"); if (go) grade = go.GetComponent<Volume>(); }
            if (!grade || !grade.profile) return;
            if (grade.profile.TryGet(out UnityEngine.Rendering.Universal.ColorAdjustments ca))
            {
                float sat = venue == TennisVenueKind.Resort ? 6 : venue == TennisVenueKind.Skyscraper ? 4 : 10;
                ca.saturation.Override(sat); ca.contrast.Override(venue == TennisVenueKind.Volcano ? 16 : 12);
            }
            if (grade.profile.TryGet(out UnityEngine.Rendering.Universal.WhiteBalance wb))
            {
                if (venue == TennisVenueKind.Resort) wb.temperature.Override(3);
                else if (venue == TennisVenueKind.Skyscraper) { wb.temperature.Override(2); wb.tint.Override(-2); }   // no violet cast on concrete
            }
        }

        /// Panoramic samples u = .5 - (phi - rotation)/2pi for a world direction of azimuth phi = atan2(z, x):
        /// put the photo's sun on the key light, every frame (other systems set the skybox late).
        float skyRot;
        void Point()
        {
            if (!sky) return;
            RenderSettings.skybox = sky;
            var s = RenderSettings.sun ? RenderSettings.sun : sun;
            if (!s) return;
            var toSun = -s.transform.forward;
            float phi = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
            skyRot = Mathf.Repeat(360f * (sunU - .5f) + phi, 360f);
            sky.SetFloat("_Rotation", skyRot);
            foreach (var m in skyReflectors) if (m) m.SetFloat("_SkyRot", skyRot);
        }
        readonly List<Material> skyReflectors = new();

        // =================================================================================== court
        /// The venue's acrylic, as a photo of a resurfaced court reads: a little deeper and less saturated than the
        /// game's flat colour, same hue (so a player's chosen court colour still reads as that colour).
        static Color Acrylic(Color c, float depth, float sat)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Clamp01(s * sat), Mathf.Clamp01(v * depth));
        }

        Bounds runoffBounds; bool haveRunoff;

        void Court()
        {
            var shader = Resources.Load<Shader>("Tennis/Shaders/TennisRealCourt");
            if (!shader) { Debug.LogWarning("[TennisRealism] TennisRealCourt missing"); return; }
            var grit = Resources.Load<Texture2D>("Tennis/Premium/AcrylicAggregate");
            var made = new Dictionary<Material, Material>();
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial && r.sharedMaterial.name.StartsWith("TropicalV3_011") && r.enabled)
                { if (!haveRunoff) { runoffBounds = r.bounds; haveRunoff = true; } else runoffBounds.Encapsulate(r.bounds); }
            var ext = haveRunoff ? new Vector4(runoffBounds.extents.x, runoffBounds.extents.z, 0, 0) : new Vector4(10, 19.5f, 0, 0);
            int swapped = 0;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (!m) continue;
                    int kind = m.name.StartsWith("TropicalV3_002") ? 0 : m.name.StartsWith("TropicalV3_011") ? 1 : m.name.StartsWith("TropicalV3_003") ? 2 : -1;
                    if (kind < 0) continue;
                    if (!made.TryGetValue(m, out var real))
                    {
                        real = new Material(shader) { name = "Real acrylic " + (kind == 0 ? "court" : kind == 1 ? "run-off" : "line") }; owned.Add(real);
                        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.grey;
                        if (kind == 2) c = venue == TennisVenueKind.Volcano ? new Color(.80f, .79f, .76f) : new Color(.84f, .85f, .83f);
                        else c = CourtTone(c, kind);
                        real.SetColor("_BaseColor", c);
                        real.SetFloat("_Kind", kind);
                        if (grit) real.SetTexture("_MicroMap", grit);
                        if (refl) real.SetTexture("_SkyMap", refl);
                        real.SetFloat("_SkyGain", venue == TennisVenueKind.Resort ? .7f : venue == TennisVenueKind.Skyscraper ? .75f : .6f);
                        real.SetFloat("_Gloss", kind == 2 ? .40f : venue == TennisVenueKind.Volcano ? .48f : .40f);
                        real.SetVector("_Extents", ext);
                        real.SetVector("_Net", NetShape);
                        real.SetFloat("_Marks", venue == TennisVenueKind.Volcano ? .7f : 1);
                        real.SetFloat("_Lift", venue == TennisVenueKind.Skyscraper ? .42f : venue == TennisVenueKind.Volcano ? .25f : 0);   // floodlit at dusk
                        made[m] = real; skyReflectors.Add(real);
                    }
                    mats[i] = real; changed = true; swapped++;
                }
                if (changed) { r.sharedMaterials = mats; r.receiveShadows = true; }
            }
            Debug.Log($"[TennisRealism] court: {swapped} slots on real acrylic, run-off {ext.x:F1} x {ext.y:F1}");
        }

        Color CourtTone(Color c, int kind)
        {
            if (TennisVenue.CourtColorOverride.HasValue) return Acrylic(c, .86f, .86f);
            switch (venue)
            {
                case TennisVenueKind.Resort:
                    // championship hard court: deep blue inside, green outside
                    return kind == 0 ? new Color(.012f, .17f, .37f) : new Color(.036f, .19f, .068f);
                case TennisVenueKind.Skyscraper:
                    return kind == 0 ? new Color(.015f, .15f, .34f) : new Color(.03f, .12f, .23f);
                default:
                    return kind == 0 ? new Color(.075f, .072f, .075f) : new Color(.052f, .048f, .05f);
            }
        }

        // =================================================================================== net
        /// x = half width at the posts, y = post top, z = centre top, w = tape depth (shared with the court's net shadow).
        Vector4 NetShape = new Vector4(6.4f, 1.07f, .95f, .065f);
        Vector3 netCentre;

        void Net()
        {
            Bounds net = default, posts = default; bool haveNet = false, havePosts = false;
            var hide = new List<Renderer>();
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.sharedMaterial) continue;
                string n = r.sharedMaterial.name;
                if (n.StartsWith("TropicalV3_012") && r.bounds.size.x > 5) { if (!haveNet) { net = r.bounds; haveNet = true; } else net.Encapsulate(r.bounds); hide.Add(r); }
                else if (n.StartsWith("TropicalV3_008") && r.enabled && Mathf.Abs(r.bounds.center.z) < 1.5f) { if (!havePosts) { posts = r.bounds; havePosts = true; } else posts.Encapsulate(r.bounds); hide.Add(r); }
                else if (r.name == "Woven ivory net tape") hide.Add(r);
            }
            if (!haveNet) { Debug.LogWarning("[TennisRealism] no kit net found"); return; }
            float ground = TennisVenue.RenderedCourtHeight;
            float half = havePosts ? posts.extents.x - .04f : net.extents.x + .05f;
            float postTop = Mathf.Max(1.02f, net.max.y - ground);
            NetShape = new Vector4(half, postTop, Mathf.Max(.94f, postTop - .1f), .065f);
            netCentre = new Vector3(net.center.x, ground, net.center.z);
            Debug.Log($"[TennisRealism] kit net {net.center} size {net.size}, posts {(havePosts ? posts.size.ToString() : "none")}, ground {ground:F3} -> half {half:F2} top {postTop:F2}");
            foreach (var r in hide) r.enabled = false;

            var parent = new GameObject("Real net").transform; parent.SetParent(root, false); parent.position = netCentre;
            float hx = half, top = NetShape.y, mid = NetShape.z, tape = NetShape.w;
            float Top(float x) => Mathf.Lerp(mid, top, Mathf.Pow(Mathf.Clamp01(Mathf.Abs(x) / hx), 1.6f));

            // the cord panel: columns every 25 cm plus the lacing bands at each end, rows up to under the tape
            var xs = new List<float> { -hx, -hx + .045f };
            for (float x = -hx + .25f; x < hx - .2f; x += .25f) xs.Add(x);
            xs.Add(hx - .045f); xs.Add(hx);
            float[] vs = { .0f, .055f, .25f, .5f, .75f, .9f, 1f };   // fraction of the height under the tape
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color>(); var tris = new List<int>();
            for (int j = 0; j < vs.Length; j++)
                foreach (var x in xs)
                {
                    float h = (Top(x) - tape * .5f) * vs[j] + .012f;
                    verts.Add(new Vector3(x, h, 0)); uvs.Add(new Vector2(x + hx, h));
                    float free = Mathf.Sin(vs[j] * Mathf.PI) * Mathf.Clamp01((hx - Mathf.Abs(x)) / 1.2f) * Mathf.Clamp01(Mathf.Abs(x) / .4f);
                    bool band = j == 0 || Mathf.Abs(x) > hx - .01f;   // the binding: bottom row and the end lacing fade in over one row/column
                    cols.Add(new Color(free, band ? 1 : 0, 0, 1));
                }
            int w = xs.Count;
            for (int j = 0; j < vs.Length - 1; j++)
                for (int k = 0; k < w - 1; k++)
                {
                    int a = j * w + k, b = a + 1, c = a + w + 1, d = a + w;
                    tris.AddRange(new[] { a, d, c, a, c, b });
                }
            var panel = new Mesh { name = "Real net panel" };
            panel.SetVertices(verts); panel.SetUVs(0, uvs); panel.SetColors(cols); panel.SetTriangles(tris, 0); panel.RecalculateBounds(); panel.RecalculateNormals();
            owned.Add(panel);
            var netMat = new Material(Resources.Load<Shader>("Tennis/Shaders/TennisRealNet")) { name = "Real knotted net" }; owned.Add(netMat);
            if (venue == TennisVenueKind.Volcano) netMat.SetColor("_Colour", new Color(.03f, .028f, .03f, 1));
            Piece(parent, "Net cord", panel, netMat, false);

            // tape: double canvas over the headline cable, stitched along both edges
            var tapeMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Net tape canvas" }; owned.Add(tapeMat);
            tapeMat.SetTexture("_BaseMap", TapeTexture()); tapeMat.SetColor("_BaseColor", new Color(.86f, .86f, .84f)); tapeMat.SetFloat("_Smoothness", .22f);
            var tm = new MeshBuild();
            int segs = 48;
            for (int s = 0; s < segs; s++)
            {
                float x0 = Mathf.Lerp(-hx - .02f, hx + .02f, s / (float)segs), x1 = Mathf.Lerp(-hx - .02f, hx + .02f, (s + 1) / (float)segs);
                float t0 = Top(Mathf.Clamp(x0, -hx, hx)), t1 = Top(Mathf.Clamp(x1, -hx, hx));
                float th = .0095f;
                // front, back and the rounded top over the cable
                tm.Quad(new Vector3(x0, t0 - tape, -th), new Vector3(x1, t1 - tape, -th), new Vector3(x1, t1, -th * .6f), new Vector3(x0, t0, -th * .6f), x0 * 8, x1 * 8, 0, 1);
                tm.Quad(new Vector3(x1, t1 - tape, th), new Vector3(x0, t0 - tape, th), new Vector3(x0, t0, th * .6f), new Vector3(x1, t1, th * .6f), x1 * 8, x0 * 8, 0, 1);
                tm.Quad(new Vector3(x0, t0, -th * .6f), new Vector3(x1, t1, -th * .6f), new Vector3(x1, t1 + .006f, 0), new Vector3(x0, t0 + .006f, 0), x0 * 8, x1 * 8, .98f, 1);
                tm.Quad(new Vector3(x1, t1, th * .6f), new Vector3(x0, t0, th * .6f), new Vector3(x0, t0 + .006f, 0), new Vector3(x1, t1 + .006f, 0), x1 * 8, x0 * 8, .98f, 1);
                tm.Quad(new Vector3(x0, t0 - tape, -th), new Vector3(x1, t1 - tape, -th), new Vector3(x1, t1 - tape, th), new Vector3(x0, t0 - tape, th), 0, 0, 0, 0);
            }
            // centre strap: 5 cm canvas down both faces to the anchor
            float sw = .025f;
            tm.Quad(new Vector3(-sw, 0, -.012f), new Vector3(sw, 0, -.012f), new Vector3(sw, mid - tape + .01f, -.0115f), new Vector3(-sw, mid - tape + .01f, -.0115f), 0, .4f, 0, 1);
            tm.Quad(new Vector3(sw, 0, .012f), new Vector3(-sw, 0, .012f), new Vector3(-sw, mid - tape + .01f, .0115f), new Vector3(sw, mid - tape + .01f, .0115f), 0, .4f, 0, 1);
            Piece(parent, "Net tape and strap", tm.Mesh("Net tape"), tapeMat, true);

            // posts: round enamelled steel, cap, base flange, and the winder box with its crank on one side
            var postMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Net post enamel" }; owned.Add(postMat);
            postMat.SetColor("_BaseColor", venue == TennisVenueKind.Volcano ? new Color(.035f, .033f, .035f) : new Color(.018f, .055f, .045f));
            postMat.SetFloat("_Smoothness", .62f); postMat.SetFloat("_Metallic", .35f);
            var steelMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Net post steel" }; owned.Add(steelMat);
            steelMat.SetColor("_BaseColor", new Color(.55f, .55f, .56f)); steelMat.SetFloat("_Smoothness", .7f); steelMat.SetFloat("_Metallic", .9f);
            var pm = new MeshBuild(); var sm = new MeshBuild();
            float pr = .038f, px = hx + pr;
            for (int side = -1; side <= 1; side += 2)
            {
                var b = new Vector3(side * px, 0, 0);
                pm.Cylinder(b, pr, top + .025f, 20, true);
                pm.Cylinder(b + Vector3.up * (top + .02f), pr + .007f, .028f, 20, true);
                pm.Cylinder(b, pr + .03f, .012f, 20, true);                          // flange on the court
                if (side > 0)
                {
                    pm.Box(b + new Vector3(.0f, .80f, -.055f), new Vector3(.06f, .11f, .05f));   // winder housing
                    sm.Cylinder(b + new Vector3(.0f, .80f, -.085f), .006f, .03f, 8, true, Vector3.back);   // spindle
                    sm.Box(b + new Vector3(.045f, .80f, -.115f), new Vector3(.10f, .012f, .012f));      // crank arm
                    sm.Cylinder(b + new Vector3(.095f, .80f, -.12f), .009f, .045f, 10, true, Vector3.back); // handle
                }
                sm.Cylinder(b + new Vector3(0, top - .01f, 0) - Vector3.right * side * pr, .004f, .02f, 6, true, Vector3.right * side); // cable eye
            }
            Piece(parent, "Net posts", pm.Mesh("Net posts"), postMat, true);
            Piece(parent, "Net hardware", sm.Mesh("Net hardware"), steelMat, true);
            // anchor plate under the strap
            var anchor = new MeshBuild(); anchor.Box(new Vector3(0, .004f, 0), new Vector3(.09f, .008f, .05f));
            Piece(parent, "Strap anchor", anchor.Mesh("Strap anchor"), steelMat, false);
        }

        static Texture2D tapeTex;
        static Texture2D TapeTexture()
        {
            if (tapeTex) return tapeTex;
            const int W = 64, H = 32;
            tapeTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Net tape stitching", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + .5f) / H;
                    float weave = .96f + .04f * ((x + y) % 2);
                    bool stitchRow = Mathf.Abs(v - .14f) < .03f || Mathf.Abs(v - .86f) < .03f;
                    bool dash = (x / 4) % 2 == 0;
                    float c = weave * (stitchRow && dash ? .62f : 1f);
                    float grime = 1 - .06f * Mathf.Clamp01(1 - v * 3);   // the lower edge picks up court dust
                    px[y * W + x] = new Color(c * grime, c * grime, c * grime * .985f, 1);
                }
            tapeTex.SetPixels(px); tapeTex.Apply(true, true);
            return tapeTex;
        }

        GameObject Piece(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; mr.receiveShadows = true;
            owned.Add(mesh);
            return go;
        }

        /// Small mesh accumulator with real normals.
        internal sealed class MeshBuild
        {
            public readonly List<Vector3> V = new(), N = new(); public readonly List<Vector2> U = new(); public readonly List<int> T = new(); public readonly List<Color> C = new();
            public Color Tint = Color.white;
            public int Count => V.Count;
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1)
            {
                int i = V.Count; V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                U.Add(new Vector2(u0, v0)); U.Add(new Vector2(u1, v0)); U.Add(new Vector2(u1, v1)); U.Add(new Vector2(u0, v1));
                for (int k = 0; k < 4; k++) C.Add(Tint);
                T.Add(i); T.Add(i + 2); T.Add(i + 1); T.Add(i); T.Add(i + 3); T.Add(i + 2);
            }
            public void Box(Vector3 c, Vector3 s)
            {
                var h = s * .5f;
                Vector3 P(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), 0, s.x, 0, s.y);
                Quad(P(1, -1, 1), P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), 0, s.x, 0, s.y);
                Quad(P(-1, -1, 1), P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), 0, s.z, 0, s.y);
                Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), 0, s.z, 0, s.y);
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), 0, s.x, 0, s.z);
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1), 0, s.x, 0, s.z);
            }
            /// A capped cylinder from `b` along `axis` (default up), smooth sides.
            public void Cylinder(Vector3 b, float r, float h, int sides, bool cap, Vector3? axis = null)
            {
                var ax = (axis ?? Vector3.up).normalized;
                var t1 = Vector3.Cross(ax, Mathf.Abs(ax.y) > .9f ? Vector3.right : Vector3.up).normalized; var t2 = Vector3.Cross(ax, t1);
                int start = V.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2; var o = (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
                    V.Add(b + o); U.Add(new Vector2(k / (float)sides, 0)); C.Add(Tint);
                    V.Add(b + o + ax * h); U.Add(new Vector2(k / (float)sides, h)); C.Add(Tint);
                }
                for (int k = 0; k < sides; k++)
                {
                    int a0 = start + k * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    T.Add(a0); T.Add(b1); T.Add(a1); T.Add(a0); T.Add(b0); T.Add(b1);
                }
                if (!cap) return;
                int centre = V.Count; V.Add(b + ax * h); U.Add(new Vector2(.5f, .5f)); C.Add(Tint);
                int ring = V.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2; var o = (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
                    V.Add(b + o + ax * h); U.Add(new Vector2(.5f + Mathf.Cos(a) * .5f, .5f + Mathf.Sin(a) * .5f)); C.Add(Tint);
                }
                for (int k = 0; k < sides; k++) { T.Add(centre); T.Add(ring + k); T.Add(ring + k + 1); }
            }
            public Mesh MeshKeepNormals(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetUVs(0, U); m.SetColors(C); m.SetTriangles(T, 0);
                if (N.Count == V.Count) m.SetNormals(N); else m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetUVs(0, U); m.SetColors(C); m.SetTriangles(T, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
        }

        partial void ResortParts();
        void Resort() => ResortParts();
        partial void RooftopParts();
        void Rooftop() => RooftopParts();
        partial void CraterParts();
        void Crater() => CraterParts();
    }
}
