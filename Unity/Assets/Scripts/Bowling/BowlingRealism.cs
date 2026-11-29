using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GolfArcade.Bowling
{
    /// map-polish 11-24 (Adnan: real-alley, premium, Wii Sports level and beyond; "super lazy" was the verdict on the old alleys).
    /// Runs on the built venue before static batching (BowlingVenue.Build) and turns the stylised kit into a real centre:
    ///   * lanes: GolfArcade/BowlingLane `_Real` (pale maple / amber pine, 39 boards with glue lines and butt joints, a house oil
    ///     pattern that mirrors sharply in the heads and goes satin on the dry backend, the ball track, a scuffed slide zone);
    ///   * the kit's fixtures in real finishes (gutters, cappings, kickbacks, masking, ball return, consoles) per venue;
    ///   * a photographed sky (Poly Haven CC0, Skybox/Panoramic) turned so its sun sits on the key light, the ambient and the
    ///     lane reflection probe taken from it, a filmic grade instead of the saturated one;
    ///   * the venue's own world cleaned up (BowlingRealism.World*).
    /// BOWL_REALISM=0 = the venue as it was.
    public static class BowlingRealism
    {
        public static bool On => System.Environment.GetEnvironmentVariable("BOWL_REALISM") != "0";

        sealed class Look
        {
            public string Sky, Mask, Prefix; public float SunU; public float SkyExposure = 1;
            public Vector3 ToSun; public Color SunColor; public float SunIntensity;
            public float AmbientScale = 1;
            public Material Gutter, Capping, CappingTrim, Kickback, MaskingFrame, Pit, Step, ReturnBody, ReturnTrim, ReturnDark, ConsoleBody, ConsoleTrim, MonitorFrame, Ink;
            public Color Maple = new Color(1.02f, .99f, .95f), Pine = new Color(1.0f, .93f, .84f), Approach = new Color(1.0f, .97f, .92f);
            public float WoodSat = .9f;
            public BowlingClubLanes.PostLook Post;
        }

        // ------------------------------------------------------------------ materials

        static Shader complexLit;
        /// A lacquered / clear-coated finish (URP Complex Lit), plain Lit if it is missing.
        public static Material Coat(Color c, float smooth, float metallic = 0, float coat = 1, float coatSmooth = .95f, Texture albedo = null, Vector2? tiling = null, Texture normal = null, float normalScale = 1)
        {
            complexLit ??= Shader.Find("Universal Render Pipeline/Complex Lit");
            var m = new Material(complexLit ? complexLit : Shader.Find("Universal Render Pipeline/Lit")) { name = "Real coat" };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metallic);
            if (albedo) { m.SetTexture("_BaseMap", albedo); m.SetTextureScale("_BaseMap", tiling ?? Vector2.one); }
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            if (complexLit && coat > 0) { m.SetFloat("_ClearCoatMask", coat); m.SetFloat("_ClearCoatSmoothness", coatSmooth); m.EnableKeyword("_CLEARCOAT"); }
            m.SetFloat("_EnvironmentReflections", 1); m.SetFloat("_SpecularHighlights", 1);
            m.enableInstancing = true;
            return m;
        }

        /// Brushed metal: fine scratches along the lane (z) in a normal map.
        public static Material Brushed(Color c, float smooth = .72f) => Coat(c, smooth, 1, 0, .9f, null, new Vector2(1, 1), BrushedNormal(), .35f);

        static Texture2D brushed;
        static Texture2D BrushedNormal()
        {
            if (brushed) return brushed;
            const int n = 256;
            brushed = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "Brushed normal", wrapMode = TextureWrapMode.Repeat };
            var h = new float[n * n]; var rng = new System.Random(5);
            var col = new float[n];
            for (int x = 0; x < n; x++) col[x] = (float)rng.NextDouble();
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) h[y * n + x] = col[x] * .7f + .3f * Mathf.PerlinNoise(x * .9f, y * .02f);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n];
                    var v = new Vector3(-dx * 1.5f, 0, 1).normalized;
                    px[y * n + x] = new Color(v.x * .5f + .5f, v.y * .5f + .5f, v.z * .5f + .5f, 1);
                }
            brushed.SetPixels(px); brushed.Apply(true);
            return brushed;
        }

        static Texture2D Kit(string tex) => BowlingAlleyKit.Tex(tex);

        /// The pit's heavy black curtain (the kit's Pit slot: the back cushion, the pit floor and the shadow-box roof): dark
        /// fabric hanging in irregular vertical folds (a generated normal map, box UVs in metres), so the deck light picks out
        /// the folds instead of a flat black void behind the pins.
        static Material Curtain()
        {
            if (!curtain)
            {
                const int w = 256, h = 8;
                curtain = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { name = "Curtain folds", wrapMode = TextureWrapMode.Repeat };
                var rng = new System.Random(9); var hgt = new float[w];
                // folds of uneven width: a sum of a few sines with random phases, sharpened at the crests
                float p1 = (float)rng.NextDouble() * 6, p2 = (float)rng.NextDouble() * 6, p3 = (float)rng.NextDouble() * 6;
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w * Mathf.PI * 2;
                    hgt[x] = Mathf.Sin(u * 7 + p1) + .6f * Mathf.Sin(u * 11 + p2) + .35f * Mathf.Sin(u * 19 + p3);
                }
                var px = new Color[w * h];
                for (int x = 0; x < w; x++)
                {
                    float dx = (hgt[(x + 1) % w] - hgt[(x + w - 1) % w]) * 3.5f;
                    var n = new Vector3(-dx, 0, 1).normalized;
                    for (int y = 0; y < h; y++) px[y * w + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
                curtain.SetPixels(px); curtain.Apply(true);
            }
            var m = Coat(new Color(.075f, .072f, .078f), .38f, 0, 0, .9f, null, Vector2.one, curtain, 1.4f);
            m.SetTextureScale("_BaseMap", new Vector2(.9f, .9f));   // ~8 folds a metre
            m.name = "Pit curtain";
            return m;
        }
        static Texture2D curtain;

        // ------------------------------------------------------------------ per venue

        static Look For(BowlingVenueKind kind)
        {
            var chrome = Coat(new Color(.92f, .93f, .95f), .93f, 1, 0);
            var rubber = Coat(new Color(.035f, .035f, .04f), .35f, 0, 0);
            var glossBlack = Coat(new Color(.02f, .02f, .025f), .9f, 0, 1, .97f);
            var ink = Coat(new Color(.07f, .045f, .03f), .9f, 0, 0);
            switch (kind)
            {
                case BowlingVenueKind.BeachCourtLanes:
                {
                    var teak = Kit("Teak_Albedo"); var teakN = Kit("Teak_Normal");
                    return new Look
                    {
                        Sky = "BowlBeachSky", Mask = "BowlMaskBeach", Prefix = "Beach", SunU = .6118f, ToSun = new Vector3(-.70f, .20f, .68f), SunColor = new Color(1f, .78f, .56f), SunIntensity = 2.6f, AmbientScale = 1.0f,
                        Gutter = Coat(new Color(.055f, .055f, .06f), .86f, 0, 1, .95f),
                        Capping = Coat(new Color(.74f, .55f, .38f), .55f, 0, 1, .93f, teak, new Vector2(.4f, 6), teakN, .6f),
                        CappingTrim = Brushed(new Color(.80f, .78f, .74f)),
                        Kickback = Coat(new Color(.93f, .90f, .84f), .45f, 0, .6f, .85f, teak, new Vector2(.5f, 2.5f), teakN, .5f),
                        MaskingFrame = Coat(new Color(.93f, .91f, .86f), .5f, 0, .5f, .85f),
                        Pit = Curtain(),
                        Step = Coat(new Color(.80f, .62f, .44f), .5f, 0, .8f, .9f, teak, new Vector2(2, .5f), teakN, .5f),
                        ReturnBody = Coat(new Color(.045f, .30f, .33f), .7f, 0, 1, .96f), ReturnTrim = chrome, ReturnDark = rubber,
                        ConsoleBody = Coat(new Color(.92f, .91f, .88f), .65f, 0, 1, .95f), ConsoleTrim = chrome, MonitorFrame = glossBlack, Ink = ink,
                        Post = new BowlingClubLanes.PostLook
                        {
                            BloomThreshold = 1.15f, BloomIntensity = .45f, BloomScatter = .6f, BloomTint = new Color(1f, .9f, .78f),
                            Exposure = .35f, Contrast = 10, Saturation = 2, Temperature = 6, Vignette = .2f, VignetteColor = new Color(.1f, .06f, .05f),
                            Shadows = new Color(.47f, .49f, .55f), Highlights = new Color(.53f, .50f, .47f),
                        },
                    };
                }
                case BowlingVenueKind.CraterLanes:
                {
                    var basalt = Kit("Basalt_Albedo"); var basaltN = Kit("Basalt_Normal");
                    return new Look
                    {
                        Maple = new Color(1.05f, .98f, .84f), Pine = new Color(1.03f, .92f, .76f), Approach = new Color(1.04f, .97f, .86f),
                        Sky = "MagmaSky", Mask = "BowlMaskCrater", Prefix = "Crater", SunU = .6038f, ToSun = new Vector3(-.62f, .30f, .72f), SunColor = new Color(1f, .62f, .40f), SunIntensity = 1.9f, AmbientScale = 1.1f,
                        Gutter = Coat(new Color(.03f, .03f, .032f), .88f, 0, 1, .96f),
                        Capping = Coat(new Color(.30f, .29f, .30f), .7f, 0, 1, .96f, basalt, new Vector2(.5f, 8), basaltN, .8f),
                        CappingTrim = Brushed(new Color(.72f, .45f, .30f), .75f),
                        Kickback = Coat(new Color(.26f, .25f, .26f), .45f, 0, .5f, .9f, basalt, new Vector2(1, 3), basaltN, 1),
                        MaskingFrame = Coat(new Color(.05f, .048f, .05f), .8f, 0, 1, .95f),
                        Pit = Curtain(),
                        Step = Coat(new Color(.3f, .29f, .3f), .55f, 0, .5f, .9f, basalt, new Vector2(2, .5f), basaltN, .8f),
                        ReturnBody = Coat(new Color(.06f, .055f, .06f), .75f, 0, 1, .97f), ReturnTrim = Brushed(new Color(.75f, .48f, .32f), .8f), ReturnDark = rubber,
                        ConsoleBody = Coat(new Color(.06f, .055f, .06f), .75f, 0, 1, .97f), ConsoleTrim = Brushed(new Color(.75f, .48f, .32f), .8f), MonitorFrame = glossBlack, Ink = ink,
                        Post = new BowlingClubLanes.PostLook
                        {
                            BloomThreshold = 1.05f, BloomIntensity = .6f, BloomScatter = .65f, BloomTint = new Color(1f, .75f, .55f),
                            Exposure = .15f, Contrast = 12, Saturation = 0, Temperature = 3, Vignette = .22f, VignetteColor = new Color(.08f, .03f, .02f),
                        },
                    };
                }
                default:   // rooftop
                {
                    return new Look
                    {
                        Sky = "BowlRooftopSky", Mask = "BowlMaskRooftop", Prefix = "Rooftop", SkyExposure = .78f, SunU = .6045f, ToSun = new Vector3(-.66f, .24f, .71f), SunColor = new Color(1f, .74f, .56f), SunIntensity = 2.3f, AmbientScale = 1.0f,
                        Gutter = Brushed(new Color(.56f, .58f, .61f), .74f),
                        Capping = Coat(new Color(.86f, .86f, .87f), .7f, 0, 1, .96f),
                        CappingTrim = Brushed(new Color(.66f, .68f, .71f)),
                        Kickback = Coat(new Color(.075f, .08f, .095f), .62f, 0, 1, .92f),
                        MaskingFrame = Coat(new Color(.06f, .065f, .08f), .7f, 0, 1, .94f),
                        Pit = Curtain(),
                        Step = Coat(new Color(.62f, .62f, .64f), .5f, 0, .3f, .85f),
                        ReturnBody = Coat(new Color(.10f, .10f, .13f), .75f, 0, 1, .97f), ReturnTrim = chrome, ReturnDark = rubber,
                        ConsoleBody = Coat(new Color(.10f, .10f, .13f), .75f, 0, 1, .97f), ConsoleTrim = chrome, MonitorFrame = glossBlack, Ink = ink,
                        Post = new BowlingClubLanes.PostLook
                        {
                            BloomThreshold = 1.1f, BloomIntensity = .45f, BloomScatter = .62f, BloomTint = new Color(1f, .88f, .85f),
                            Exposure = .25f, Contrast = 10, Saturation = 0, Temperature = 2, Vignette = .2f, VignetteColor = new Color(.08f, .06f, .12f),
                            Shadows = new Color(.48f, .48f, .54f), Highlights = new Color(.53f, .50f, .48f),
                        },
                    };
                }
            }
        }

        // ------------------------------------------------------------------ apply

        public static void Apply(BowlingClubLanes.Venue venue, BowlingVenueKind kind, Transform parent, Camera camera)
        {
            var look = For(kind);
            Lanes(venue.Root, look);
            Fixtures(venue.Root, look);
            Masking(venue, look.Mask);
            Monitors(venue.Root, look.Prefix);
            HouseBalls(venue.Root, look.Prefix);
            // the pin deck under the masking light: bright, not blown out
            foreach (var l in venue.Root.GetComponentsInChildren<Light>(true)) if (l.name == "PinDeckSpot") l.intensity *= .8f;
            var key = venue.Root.Find("Key")?.GetComponent<Light>();
            if (key)
            {
                key.transform.rotation = Quaternion.LookRotation(-look.ToSun.normalized);
                key.color = look.SunColor; key.intensity = look.SunIntensity; key.shadowStrength = .85f;
                RenderSettings.sun = key;
            }
            var sky = SkyMaterial(look);
            if (sky)
            {
                var driver = venue.Root.gameObject.AddComponent<BowlingRealismSky>();
                driver.Sky = sky; driver.SunU = look.SunU;
                driver.Point();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.name == "Rendered clouds") r.enabled = false;
                if (camera) camera.clearFlags = CameraClearFlags.Skybox;
                // the rendered sky's own pieces (billboard clouds) belong to the painted look
                var rs = GolfArcade.EnvironmentArt.RenderedSky.Current;
                if (rs) foreach (var r in rs.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = look.AmbientScale;
                DynamicGI.UpdateEnvironment();
                if (venue.Probe) { venue.Probe.clearFlags = ReflectionProbeClearFlags.Skybox; venue.Probe.intensity = 1; }
            }
            // the weather pass is taking fog out of the game: the look must stand without it
            if (System.Environment.GetEnvironmentVariable("BOWL_REALISM_FOG") != "1") RenderSettings.fog = false;
            if (venue.Post) Object.Destroy(venue.Post.gameObject);
            venue.Post = BowlingClubLanes.Post(venue.Root, camera, look.Post);
            var world = FindWorld(parent, venue.Root);
            switch (kind)
            {
                case BowlingVenueKind.RooftopLanes: BowlingRealismWorld.Rooftop(venue.Root, world); break;
                case BowlingVenueKind.BeachCourtLanes: BowlingRealismWorld.Beach(venue.Root, world); break;
                case BowlingVenueKind.CraterLanes: BowlingRealismWorld.Crater(venue.Root, world); break;
            }
            venue.Root.gameObject.AddComponent<BowlingRealismPins>();
            var dump = System.Environment.GetEnvironmentVariable("BOWL_REALISM_DUMP");
            if (dump == "1") Dump(world, venue.Root);
            if (dump == "2") venue.Root.gameObject.AddComponent<BowlingRealismDump>();
            Debug.Log("[BowlingRealism] " + kind + " applied, sky " + (sky ? look.Sky : "missing"));
        }

        static Transform FindWorld(Transform parent, Transform root)
        {
            foreach (Transform t in parent) if (t != root && t.name.Contains("world")) return t;
            return null;
        }

        /// The lane materials are shared instances made by BowlingOutdoorVenues.Alley: switch them to the real lane.
        static void Lanes(Transform root, Look look)
        {
            var done = new HashSet<Material>();
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string slot = Slot(mr.name);
                if (slot != "LaneMaple" && slot != "LanePine" && slot != "Approach" && slot != "Divider") continue;
                var m = mr.sharedMaterial;
                if (!m || !m.HasProperty("_Real") || !done.Add(m)) continue;
                m.SetFloat("_Real", 1);
                m.SetColor("_BaseColor", Color.white);
                m.SetColor("_WoodTint", slot == "LanePine" ? look.Pine : slot == "LaneMaple" ? look.Maple : look.Approach);
                m.SetFloat("_WoodSat", look.WoodSat);
                m.SetFloat("_BumpScale", .25f);
                m.SetFloat("_Mirror", 1);
                m.SetFloat("_AO", System.Environment.GetEnvironmentVariable("BOWL_REALISM_AO") == "0" ? 0 : 1);
                if (slot == "Divider") { m.SetColor("_WoodTint", look.Approach * .72f); }
                if (System.Environment.GetEnvironmentVariable("BOWL_REALISM_OILDEBUG") == "1") m.SetFloat("_DebugOil", 1);
            }
        }

        static string Slot(string n) { int cut = n.IndexOf("__", System.StringComparison.Ordinal); return cut >= 0 ? n.Substring(cut + 2) : n; }

        static void Fixtures(Transform root, Look look)
        {
            var map = new Dictionary<string, Material>
            {
                ["Gutter"] = look.Gutter, ["Capping"] = look.Capping, ["CappingTrim"] = look.CappingTrim, ["Kickback"] = look.Kickback,
                ["MaskingFrame"] = look.MaskingFrame, ["Pit"] = look.Pit, ["Step"] = look.Step, ["ReturnBody"] = look.ReturnBody,
                ["ReturnTrim"] = look.ReturnTrim, ["ReturnDark"] = look.ReturnDark, ["ConsoleBody"] = look.ConsoleBody, ["ConsoleTrim"] = look.ConsoleTrim,
                ["MonitorFrame"] = look.MonitorFrame, ["MonitorMount"] = look.ConsoleTrim, ["SofaBase"] = look.ConsoleTrim, ["TableBase"] = look.ConsoleTrim, ["Ink"] = look.Ink,
            };
            int n = 0;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                if (map.TryGetValue(Slot(mr.name), out var m) && m) { mr.sharedMaterial = m; n++; }
            // the masking art is a backlit print, not a neon sign; the return's accent a small LED; the monitors LCDs behind glass
            var touched = new HashSet<Material>();
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = mr.sharedMaterial; if (!m || !touched.Add(m)) continue;
                var s = Slot(mr.name);
                float k = s == "ReturnAccent" ? .4f : s == "Screen" ? .3f : 1;
                if (k == 1 || !m.HasProperty("_EmissionColor")) continue;
                m.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * k);
                if (s == "Screen") m.SetFloat("_Smoothness", .92f);
            }
            Debug.Log("[BowlingRealism] fixtures re-finished: " + n);
        }

        /// The masking units as one backlit photographic print across the bank (a band of the venue's own sky round the sun),
        /// instead of the neon art. The strike flash keeps working on the new print.
        static void Masking(BowlingClubLanes.Venue venue, string mask)
        {
            var tex = string.IsNullOrEmpty(mask) ? null : Resources.Load<Texture2D>("MapPolish/" + mask);
            if (!tex) return;
            Material panel = null;
            foreach (var mr in venue.Root.GetComponentsInChildren<MeshRenderer>(true))
                if (Slot(mr.name) == "MaskingPanel" && mr.sharedMaterial) { panel = mr.sharedMaterial; break; }
            if (!panel) return;
            panel.SetTexture("_EmissionMap", tex); panel.SetTexture("_BaseMap", tex);
            panel.SetTextureScale("_BaseMap", Vector2.one); panel.SetTextureOffset("_BaseMap", Vector2.zero);
            var glow = Color.white * .95f;
            panel.SetColor("_EmissionColor", glow); panel.SetColor("_BaseColor", Color.white * .04f); panel.SetFloat("_Smoothness", .9f);
            // BowlingVenueFx re-writes the flash materials' emission from what it stored at build time: store the print's
            var field = typeof(BowlingVenueFx).GetField("flashes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (venue.Fx && field?.GetValue(venue.Fx) is List<(Material m, Color baseColor)> list)
                for (int k = 0; k < list.Count; k++) if (list[k].m == panel) list[k] = (panel, glow);
        }

        /// The overhead score monitors (twin LCDs per lane pair, kit.py monitors()) as real screens: the neighbours show
        /// games in progress (Resources/MapPolish/BowlScore<venue>0..3, bowling2/screens.py), the game's own pair the venue's
        /// attract page, so nothing on them contradicts the real score on the HUD. LCD quads 6 mm in front of the kit screens.
        static void Monitors(Transform root, string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return;
            var home = Resources.Load<Texture2D>("MapPolish/BowlScore" + prefix + "Home");
            var pages = new Texture2D[4]; for (int k = 0; k < 4; k++) pages[k] = Resources.Load<Texture2D>("MapPolish/BowlScore" + prefix + k);
            if (!home || !pages[0]) return;
            var mats = new Dictionary<Texture2D, Material>();
            Material For(Texture2D t)
            {
                if (mats.TryGetValue(t, out var m)) return m;
                m = BowlingAlleyKit.Emissive(Color.white, .95f, t); m.SetFloat("_Smoothness", .92f); m.name = "LCD " + t.name;
                return mats[t] = m;
            }
            int n = 0;
            for (int p = 0; p < BowlingAlleyKit.PairX.Length; p++)
                foreach (float s in new[] { -1f, 1f })
                {
                    var t = p == 3 ? home : pages[(p * 2 + (s > 0 ? 1 : 0)) % 4];
                    var q = BowlingClubLanes.Quad(root, "Score LCD", new Vector3(BowlingAlleyKit.PairX[p] + s * .62f, 3.05f, -.645f), new Vector3(1.1f, .6f, 1), For(t));
                    q.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; n++;
                }
            Debug.Log("[BowlingRealism] score monitors: " + n);
        }

        /// The house balls on the returns: marbled resin with three finger holes (BowlBall<venue>0..3).
        static void HouseBalls(Transform root, string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return;
            var mats = new Material[4];
            for (int k = 0; k < 4; k++)
            {
                var t = Resources.Load<Texture2D>("MapPolish/BowlBall" + prefix + k); if (!t) return;
                mats[k] = Coat(Color.white, .9f, 0, 1, .98f, t, Vector2.one); mats[k].name = "House ball " + k;
            }
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var s = Slot(mr.name);
                if (s.Length == 5 && s.StartsWith("Ball") && char.IsDigit(s[4])) mr.sharedMaterial = mats[(s[4] - '0') % 4];
            }
        }

        static Material SkyMaterial(Look look)
        {
            var tex = Resources.Load<Texture2D>("MapPolish/" + look.Sky);
            var shader = Shader.Find("Skybox/Panoramic");
            if (!tex || !shader) { Debug.LogWarning("[BowlingRealism] sky missing: " + look.Sky); return null; }
            var sky = new Material(shader) { name = "Bowling photographed sky " + look.Sky };
            sky.SetTexture("_MainTex", tex);
            sky.SetFloat("_Mapping", 1); sky.SetFloat("_ImageType", 0); sky.SetFloat("_MirrorOnBack", 0);
            sky.SetFloat("_Exposure", look.SkyExposure); sky.SetColor("_Tint", new Color(.5f, .5f, .5f));
            return sky;
        }

        /// What the borrowed world is made of (BOWL_REALISM_DUMP=1): the biggest renderers by name, material and size.
        static void Dump(Transform world, Transform root)
        {
            var rows = new List<(float, string)>();
            foreach (var t in new[] { world, root })
            {
                if (!t) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds;
                    rows.Add((b.size.magnitude, $"{r.name} | {(r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "-")} | c {b.center:F1} s {b.size:F1} | parent {r.transform.parent?.name}"));
                }
            }
            rows.Sort((a, b) => b.Item1.CompareTo(a.Item1));
            var sb = new System.Text.StringBuilder("[BowlingRealism] dump " + rows.Count + "\n");
            foreach (var (_, s) in rows) sb.Append(s).Append('\n');
            Debug.Log(sb.ToString());
        }
    }

    /// The photographed sky, set right before every camera draws and turned so the photo's sun sits on the key light.
    public sealed class BowlingRealismSky : MonoBehaviour
    {
        public Material Sky; public float SunU;
        void OnEnable() => RenderPipelineManager.beginContextRendering += Before;
        void OnDisable() => RenderPipelineManager.beginContextRendering -= Before;
        void Before(ScriptableRenderContext c, List<Camera> cams) => Point();
        float born = -1;
        void Update()
        {
            // the painted backdrop's billboard clouds (RenderedBackdrop.Clouds) are no part of a photographed sky; they can be built late
            if (born < 0) born = Time.time;
            if (Time.time - born > 3) return;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.enabled && r.name == "Rendered clouds") r.enabled = false;
        }

        public void Point()
        {
            if (!Sky) return;
            RenderSettings.skybox = Sky;
            var sun = RenderSettings.sun;
            if (!sun) return;
            var toSun = -sun.transform.forward;
            float phi = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
            Sky.SetFloat("_Rotation", Mathf.Repeat(360f * (SunU - .5f) + phi, 360f));
        }
    }

    /// The pins (built by BowlingGame after the venue) in a real finish: ivory lacquer under a hard clear coat, the red neck
    /// bands, rubber smears and nicks round the belly where the ball strikes, a worn base (Resources/MapPolish/BowlPin_C,
    /// made from the pin's own colour strip by work/map-polish-1123/bowling2/pin_tex.py).
    public sealed class BowlingRealismPins : MonoBehaviour
    {
        Material real; int frames;
        void Update()
        {
            if (++frames > 90) { enabled = false; return; }
            if (frames % 10 != 2) return;   // the pins appear a frame or two after the venue: look a few times, not every frame
            if (!real)
            {
                var tex = Resources.Load<Texture2D>("MapPolish/BowlPin_C"); if (!tex) { enabled = false; return; }
                real = BowlingRealism.Coat(new Color(.93f, .92f, .9f), .86f, 0, 1, .97f, tex, Vector2.one);
                real.name = "Real pin";
            }
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m && m != real && m.mainTexture && m.mainTexture.name == "Pin_Albedo") r.sharedMaterial = real;
            }
        }
    }

    /// BOWL_REALISM_DUMP=2: two seconds in, every enabled renderer in the scene within 120 m of the alley, by size.
    public sealed class BowlingRealismDump : MonoBehaviour
    {
        float t0 = -1;
        void Update()
        {
            if (t0 < 0) t0 = Time.time;
            if (Time.time - t0 < 2) return;
            enabled = false;
            var rows = new List<(float, string)>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds; if ((b.center - transform.position).magnitude > 120) continue;
                string path = r.name; var t = r.transform.parent; for (int k = 0; k < 3 && t; k++, t = t.parent) path = t.name + "/" + path;
                rows.Add((b.size.magnitude, $"{path} | {(r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "-")} | c {b.center:F1} s {b.size:F1}"));
            }
            rows.Sort((a, b) => b.Item1.CompareTo(a.Item1));
            var sb = new System.Text.StringBuilder("[BowlingRealism] scene dump " + rows.Count + "\n");
            foreach (var (_, s) in rows) sb.Append(s).Append('\n');
            Debug.Log(sb.ToString());
        }
    }
}
