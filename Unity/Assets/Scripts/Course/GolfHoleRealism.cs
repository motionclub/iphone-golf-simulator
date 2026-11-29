using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// Realism pass for Cliffside hole 12 (map-polish 11-23): real surfaces and a photographed sky on the same layout.
    ///   cliffs   the hole's own photo scan (ReferenceCliff02 / CoastalCliffScan) in its real colours, not remapped
    ///            into a two-colour beige palette (and now imported at 2048 with a real normal map)
    ///   bunkers  Poly Haven coast_sand_01 (CC0): scanned sand albedo + normal, world-mapped
    ///   turf     GolfGround _RealTurf: multi-scale colour patches, view-dependent mowing stripes, grazing sheen
    ///   sky      Poly Haven table_mountain_2_puresky (CC0) on Skybox/Panoramic, turned every frame so its sun sits
    ///            where the key light comes from; the rendered sky's billboard clouds are hidden behind it
    /// GOLF_REALISM=0 switches it off (the before shots).
    [DefaultExecutionOrder(10050)]   // after DreamEnvironment / RenderedSky / MajesticVenue (10002) set the skybox
    public sealed class GolfHoleRealism : MonoBehaviour
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_REALISM") != "0";
        /// Where the sun is in the photo (equirect u, measured from the HDR: elevation ~7 deg).
        float SunU = .6382f;   // per course sky (set in Apply)
        string skyName = "CliffsideSky";
        static readonly Color CliffTint = new Color(1.42f, 1.38f, 1.30f);   // the scan is grey limestone at ~.35; lift it to sunlit chalk
        /// CoastalCliffScan is orange sandstone (linear mean .317/.175/.112); this brings it to the main cliffs' limestone
        /// (ReferenceCliff02 mean x CliffTint) so the floating rock and the cliffs read as one geology.
        static readonly Color FloatTint = new Color(.59f, .90f, .82f).gamma;
        static readonly Color SandTint = new Color(1.22f, 1.17f, 1.08f);    // beach scan is darker than bunker sand

        Material sky;
        static RenderTexture reflSky;
        float nextSweep; int sweeps;

        public static void Apply(GameObject model, Hole hole)
        {
            Shader.SetGlobalFloat("_RealSeaOn", 0);   // CliffsideRealism turns the real sea on for its holes
            Shader.SetGlobalFloat("_GolfHideRenderedClouds", 0);
            Shader.SetGlobalFloat("_MagmaLavaUp", 0); Shader.SetGlobalFloat("_FoliageDusk", 0); Shader.SetGlobalFloat("_TurfDusk", 0);   // magma2: Magma's only
            if (!Enabled || !model || hole == null) return;
            var course = GolfArcade.Majestic.MajesticCourses.CourseOf(hole.Number);
            bool wild = course == GolfArcade.Majestic.MajesticCourses.Kind.WildIsles, magma = course == GolfArcade.Majestic.MajesticCourses.Kind.Magma;
            bool cliff = course == GolfArcade.Majestic.MajesticCourses.Kind.Cliffside;
            bool meadow = hole.Number is >= 1 and <= 3;   // Meadow Run + the golf lesson (procedural holes, 11-24)
            if (!cliff && !wild && !magma && !meadow) return;   // merged 11-24: every Cliffside hole, Wild Isles, Magma, the Meadow
            cliffHole = cliff;
            // 11-24 (Adnan: "some flashing thing ... as if theres clouds moving at lightspeed"): the rendered sky's cloud cards were only
            // hidden once a second, so cards made or re-shown in between flashed across the photographed sky. Now the shader drops them.
            Shader.SetGlobalFloat("_GolfHideRenderedClouds", 1);
            WildIslesRealism.SetHole(wild ? hole.Number : 0);   // wildisles2: the per-hole fixes for 17-20 (and the scree global)
            if (wild) WildIslesBackdrop.Attach(model, hole);   // wildisles2: the far island and its falls made real
            if (wild) WildReview.Attach(model, hole);   // wildisles2 pass 2: GOLF_WILD_REVIEW=<dir> review stills
            if (wild) { WildUnderstory.Attach(model, hole); WildFalls.Attach(model, hole); WildCanopy.Attach(model, hole); WildShore.Attach(model, hole); }   // wildisles2 pass 2: understory layers, real course falls, contact shade
            Surfaces();
            if (cliff || wild || magma) GolfSurfaceCleanup.Apply(model, HoleView.ToWorld(hole.Pin), magma ? .05f : .22f, keepFringe: cliff);   // (not the Meadow: built without it)
            if (cliff) CliffsideRealism.Apply(model, hole);
            magmaHole = magma;
            if (magma) { MagmaSurfaces(); MagmaBackdrop.Attach(model, hole); }   // 11-24: no fairway shards through the greens, no turf patchwork on the slopes
            var me = model.GetComponent<GolfHoleRealism>() ?? model.AddComponent<GolfHoleRealism>();
            // Wild Isles: Poly Haven kloppenheim_06_puresky (CC0), a blue-to-gold late afternoon, sun 4.6 deg up at u .6118
            if (wild) { me.skyName = "WildIslesSky"; me.SunU = .6118f; }
            // Magma: Poly Haven qwantani_dusk_2_puresky (CC0), violet dusk with the sun just under the horizon at u .6038
            if (magma) { me.skyName = "MagmaSky"; me.SunU = .6038f; }
            // Meadow: Poly Haven kloofendal_48d_partly_cloudy_puresky (CC0), summer cumulus, sun 48 deg up at u .5951
            if (meadow) { me.skyName = "MeadowSky"; me.SunU = .5951f; GolfMeadowRealism.Attach(model, hole); }
            if (GolfTeeDesign.Style != "" && !model.GetComponent<GolfTeeDesign>()) model.AddComponent<GolfTeeDesign>();   // tee prototypes (GOLF_TEE_STYLE)
        }

        /// Magma (11-24): real lava. The lakes: a black cooled crust over most of the surface with glowing channels (GolfLava
        /// cooling plates, deeper stops); the falls keep their hot core; the ash rough round the greens (MajesticLavaGround)
        /// becomes cooled basalt on a rock photo with only a few hot cracks; the crater basalt takes the rock scan in charcoal.
        static void MagmaSurfaces()
        {
            var rockC = Resources.Load<Texture2D>("MapPolish/WildRock_C"); var rockN = Resources.Load<Texture2D>("MapPolish/WildRock_N");
            int lava = 0, ground = 0, rock = 0;
            var seen = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader || !seen.Add(m)) continue;
                    string s = m.shader.name;
                    if (s == "GolfArcade/GolfLava")
                    {
                        bool cascade = m.HasProperty("_Cascade") && m.GetFloat("_Cascade") > .5f;
                        Debug.Log($"[Realism] lava {m.name}: cooling {m.GetFloat("_Cooling")} cascade {cascade} hot {m.GetColor("_Hot")} flow {m.GetColor("_Flow")}");
                        // deeper orange-red instead of cartoon yellow; the authored flow pattern stays
                        m.SetColor("_Flow", new Color(.86f, .24f, .04f)); m.SetColor("_Hot", new Color(1f, .50f, .13f));
                        if (m.HasProperty("_RealCrust") && System.Environment.GetEnvironmentVariable("GOLF_MAGMA_BACKDROP") != "0") { m.SetFloat("_RealCrust", 1); m.SetFloat("_HotBoost", 2.4f); }
                        lava++;
                    }
                    else if (s == "GolfArcade/GolfBasaltColumns" && rockC && System.Environment.GetEnvironmentVariable("GOLF_MAGMA_ROCK2") != "0")
                    {
                        m.SetFloat("_Real", 1); m.SetTexture("_RockMap", rockC); if (rockN) m.SetTexture("_RockNormal", rockN); rock++;   // magma2: hole 10's column cliffs
                    }
                    else if (s == "GolfArcade/MajesticLavaGround" && rockC)
                    {
                        m.SetFloat("_Real", 1); m.SetTexture("_RockMap", rockC); if (rockN) m.SetTexture("_RockNormal", rockN);
                        m.SetFloat("_Glow", m.GetFloat("_Glow") * .8f); ground++;
                    }
                    else if (s == "GolfArcade/GolfRock" && MagmaRock(m)) rock++;
                    else if (s == "GolfArcade/GolfRock" && rockC && System.Environment.GetEnvironmentVariable("GOLF_MAGMA_BASALT_PHOTO") == "1" && (m.name.Contains("Basalt") || m.name.Contains("basalt")))   // off: LavaWorld copies this material for the crater wall, which then went desert-tan
                    {
                        m.SetTexture("_BaseMap", rockC);
                        if (rockN) { m.SetTexture("_BumpMap", rockN); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.5f); }
                        m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_RockScale", .12f); m.SetFloat("_RockMipBias", 0);
                        m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0);
                        m.SetColor("_BaseColor", new Color(.24f, .27f, .38f).gamma);   // the brown scan to cool charcoal basalt (a grey tint left it desert tan)
                        m.SetFloat("_EmissionEnabled", 0);   // the old map's alpha marked the glowing fissures; the photo's alpha is solid, so it lit the whole rock
                        rock++;
                    }
                }
            Debug.Log($"[Realism] magma: {lava} lava, {ground} lava-ground, {rock} basalt materials made real");
            if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_ROCK2") != "0")
            {
                Shader.SetGlobalFloat("_MagmaLavaY", .1f); Shader.SetGlobalFloat("_MagmaLavaUp", 1.6f); Shader.SetGlobalFloat("_MagmaLavaFall", 7f);
                Shader.SetGlobalColor("_MagmaLavaColor", new Color(1f, .36f, .08f));
                Shader.SetGlobalFloat("_FoliageDusk", .42f); Shader.SetGlobalColor("_FoliageDuskTint", new Color(.95f, 1f, .78f));   // ash-dusted, dusk-lit leaves
                Shader.SetGlobalFloat("_TurfDusk", .3f); Shader.SetGlobalColor("_TurfDuskTint", new Color(.85f, 1.05f, .7f));
            }
        }

        static readonly HashSet<Material> lavaGround = new();
        /// MajesticLavaGround swaps its material in after the hole is built: catch it in the sweep.
        static void LateLavaGround()
        {
            var rockC = Resources.Load<Texture2D>("MapPolish/WildRock_C"); if (!rockC) return;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m && m.shader && m.shader.name == "GolfArcade/MajesticLavaGround" && lavaGround.Add(m))
                {
                    m.SetFloat("_Real", 1); m.SetTexture("_RockMap", rockC);
                    var rockN = Resources.Load<Texture2D>("MapPolish/WildRock_N"); if (rockN) m.SetTexture("_RockNormal", rockN);
                    m.SetFloat("_Glow", m.GetFloat("_Glow") * .8f);
                    Debug.Log("[Realism] lava ground on cooled basalt: " + m.name);
                }
        }

        static void Surfaces()
        {
            var sandC = Resources.Load<Texture2D>("MapPolish/CoastSand_C");
            var sandN = Resources.Load<Texture2D>("MapPolish/CoastSand_N");
            var barkC = Resources.Load<Texture2D>("MapPolish/PalmBark_C");
            var barkN = Resources.Load<Texture2D>("MapPolish/PalmBark_N");
            var done = new HashSet<Material>();
            int cliffs = 0, sands = 0, turfs = 0, barks = 0, retoned = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !done.Add(m)) continue;
                    if (WildIslesRealism.Surface(m)) { retoned++; continue; }
                    var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null; string name = t ? t.name : "";
                    if (name == "ReferenceCliff02_C" || name.StartsWith("CoastalCliffScan"))
                    {
                        m.SetFloat("_PaletteMode", 0);
                        m.SetColor("_BaseColor", CliffTint);
                        if (name == "ReferenceCliff02_C") { m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", 1f); }
                        cliffs++;
                    }
                    else if (m.HasProperty("_Retone") && (m.name.Contains("Bloom") || m.name.Contains("Leaf") || m.name.Contains("Gold")))
                    {
                        // the garden's painted cherry trees, foliage and gilded trunks/rails, re-toned to natural colour
                        if (m.name.Contains("Bloom")) { m.SetColor("_RetoneColor", new Color(.93f, .80f, .84f)); m.SetFloat("_Retone", .8f); }
                        else if (m.name.Contains("Leaf")) { m.SetColor("_RetoneColor", new Color(.36f, .48f, .26f)); m.SetFloat("_Retone", .75f); }
                        else { m.SetColor("_RetoneColor", new Color(.52f, .40f, .30f)); m.SetFloat("_Retone", 1f); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", .14f); }
                        retoned++;
                    }
                    else if (m.HasProperty("_Real") && m.shader.name == "GolfArcade/DreamWaterfall") { m.SetFloat("_Real", 1f); retoned++; }
                    else if (m.HasProperty("_RockColour") && m.name.Contains("Stone"))   // not Plaster: that is the lighthouse
                    {
                        m.SetFloat("_RockColour", 1f);   // floating islands and arches: real stone
                        m.SetColor("_RockTint", FloatTint);
                        m.SetFloat("_Detail", 1);
                        cliffs++;
                    }
                    else if (barkC && System.Environment.GetEnvironmentVariable("GOLF_REALISM_DECK_BARK") == "1" && m.shader.name == "GolfArcade/GolfRock" && m.name.Contains("Course 12 Wood:C7975E"))   // off: that is the tee deck, not a trunk
                    {
                        // the palm trunks (tan "Wood" role, flat colour + stylised grain): Poly Haven palm_tree_bark (CC0)
                        m.SetTexture("_BaseMap", barkC);
                        if (barkN) { m.SetTexture("_BumpMap", barkN); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.2f); }
                        m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0);
                        m.SetFloat("_RockScale", .9f); m.SetFloat("_RockMipBias", 0);
                        m.SetFloat("_StrataStrength", 0); m.SetFloat("_GeologicalMacro", 0); m.SetFloat("_HeightStrength", 0);
                        m.SetColor("_BaseColor", new Color(1f, .98f, .95f));
                        barks++;
                    }
                    else if (m.shader.name == "GolfArcade/GolfRock" && (cliffHole ? CliffsideRealism.Rock(m) : WildScan(m))) { retoned++; }
                    else if (m.HasProperty("_RealLeaf") && m.shader.name == "GolfArcade/GolfBotanical")
                    {
                        var leaf = Resources.Load<Texture2D>("MapPolish/WildLeaves_C");
                        if (leaf) { m.SetTexture("_LeafMap", leaf); m.SetTexture("_LeafNormal", Resources.Load<Texture2D>("MapPolish/WildLeaves_N")); m.SetFloat("_LeafScale", 1.1f); m.SetFloat("_RealLeaf", 1f); retoned++; }
                    }
                    else if (sandC && m.shader.name == "GolfArcade/GolfGround" && m.IsKeywordEnabled("_GOLF_SAND"))
                    {
                        m.SetTexture("_BaseMap", sandC);
                        if (sandN) { m.SetTexture("_BumpMap", sandN); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", 1f); }
                        m.SetFloat("_PaletteMode", 0);
                        m.SetFloat("_WorldUV", 1); m.SetFloat("_TileYards", 2.6f);
                        m.SetColor("_BaseColor", SandTint);
                        sands++;
                    }
                    else if (m.shader.name == "GolfArcade/GolfGround" && m.HasProperty("_RealTurf") && m.GetFloat("_Surface") < 4.5f
                             && System.Environment.GetEnvironmentVariable("GOLF_REALISM_TURF") != "0")
                    {
                        m.SetFloat("_RealTurf", 1);   // patches, mowing direction, grazing sheen (GolfGround.shader)
                        if (m.HasProperty("_Bands")) m.SetFloat("_Bands", m.GetFloat("_Bands") * .45f);   // 11-24: real mowing stripes are a soft sheen, not paint
                        if (System.Environment.GetEnvironmentVariable("GOLF_REALISM_PHOTO_TURF") != "0") PhotoTurf(m);
                        turfs++;
                    }
                }
            var dream = new System.Text.StringBuilder();
            foreach (var m in done) if (m && m.HasProperty("_RockColour")) dream.Append(m.name).Append(" | ");
            Debug.Log("[Realism] dream-surface materials: " + dream);
            Debug.Log($"[Realism] hole 12: {cliffs} cliff materials on the real scan, {sands} sand materials on coast_sand_01, {turfs} turf materials on the realistic turf layer, {barks} trunk materials on palm bark, {retoned} garden/waterfall materials re-toned");
        }

        /// ambientCG Grass008 (fine short turf: fairway, tee, fringe, green) and Grass004 (dense: rough), CC0.
        /// The photo replaces the drawn blade atlas and its two-colour remap; a tint keeps each surface's average colour
        /// (palette mid x the old tint, in linear) so the art direction holds and only the detail becomes real.
        static readonly Vector3 Mean008 = new Vector3(.1290f, .2303f, .0244f), Mean004 = new Vector3(.1219f, .1561f, .0320f);
        static void PhotoTurf(Material m)
        {
            float surface = m.GetFloat("_Surface");
            bool rough = surface < .5f, green = surface > 1.5f && surface < 2.5f, fringe = surface > 3.5f;
            var c = Resources.Load<Texture2D>(rough ? "MapPolish/Turf004_C" : "MapPolish/Turf008_C");
            var n = Resources.Load<Texture2D>(rough ? "MapPolish/Turf004_N" : "MapPolish/Turf008_N");
            if (!c) return;
            Color low = m.GetColor("_LowColor").linear, high = m.GetColor("_HighColor").linear, tint = m.GetColor("_BaseColor").linear;
            var mean = rough ? Mean004 : Mean008;
            var target = new Vector3((low.r + high.r) * .5f * tint.r, (low.g + high.g) * .5f * tint.g, (low.b + high.b) * .5f * tint.b);
            if (WildIslesRealism.TurfTarget(m, out var wildTarget)) target = wildTarget;   // wildisles2: hole 14's turf on every Wild Isles hole
            var k = new Color(Mathf.Min(4, target.x / mean.x), Mathf.Min(4, target.y / mean.y), Mathf.Min(4, target.z / mean.z));
            m.SetColor("_BaseColor", k.gamma);
            m.SetTexture("_BaseMap", c);
            if (n) { m.SetTexture("_BumpMap", n); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", rough ? .9f : green ? .35f : .6f); }
            m.SetFloat("_PaletteMode", 0);
            m.SetFloat("_WorldUV", 1);
            m.SetFloat("_TileYards", rough ? 1.5f : green ? .9f : fringe ? 1.2f : 1.6f);   // the photos cover about a metre of turf
        }

        /// Wild Isles (map-polish 11-23): the faceted tree canopies ("Course N Leaves:<hex>"), the trunks ("Wood:704A2E") and the
        /// rock ("Course N Cliff/Rock") take Poly Haven scans (leafy_grass, bark_brown_02, rock_face_03; CC0), tinted so each
        /// keeps its own average colour: the course palette holds, the surface becomes real leaf, bark and stone. Strong
        /// triplanar normals and luminance relief break the big flat facets into leaf clusters.
        static readonly Vector3 LeafMean = new(.3125f, .2302f, .1017f), BarkMean = new(.1212f, .0990f, .0588f), RockMean = new(.2302f, .1437f, .0825f);
        static bool WildScan(Material m)
        {
            string n = m.name; bool leaves = n.Contains(" Leaves:"), bark = n.Contains(" Wood:704A2E"), rock = n.EndsWith(" Cliff") || n.EndsWith(" Rock") || n.Contains(" Cliff ") || n.Contains(" Rock ");
            if (!leaves && !bark && !rock) return false;
            string key = leaves ? "WildLeaves" : bark ? "WildBark" : "WildRock";
            var c = Resources.Load<Texture2D>("MapPolish/" + key + "_C"); var nm = Resources.Load<Texture2D>("MapPolish/" + key + "_N");
            if (!c) return false;
            Color target;
            int colon = n.IndexOf(':');
            if (colon > 0 && ColorUtility.TryParseHtmlString("#" + n.Substring(colon + 1, 6), out var authored)) target = authored.linear * (leaves ? .95f : .9f);
            else target = rock ? new Color(.21f, .19f, .16f) : new Color(.12f, .10f, .07f);
            var mean = leaves ? LeafMean : bark ? BarkMean : RockMean;
            var tint = new Color(Mathf.Min(4, target.r / mean.x), Mathf.Min(4, target.g / mean.y), Mathf.Min(6, target.b / mean.z));
            m.SetTexture("_BaseMap", c);
            if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); }
            m.SetFloat("_BumpScale", leaves ? 3.2f : bark ? 1.6f : 1.4f);
            m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0);
            m.SetFloat("_RockScale", leaves ? 1.1f : bark ? .9f : .09f); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0);
            m.SetFloat("_HeightStrength", leaves ? .9f : .4f); m.SetFloat("_GeologicalMacro", leaves ? .45f : .3f);
            m.SetColor("_BaseColor", tint.gamma);
            return true;
        }

        void Start()
        {
            var hdri = Resources.Load<Texture2D>("MapPolish/" + skyName);
            // map-polish weather 11-24: the same photo through GolfArcade/WeatherPhotoSky (Panoramic's mapping + the weather's own sky blended in)
            var shader = (GolfArcade.Majestic.WeatherRealism.V2 ? Resources.Load<Shader>("MapPolish/WeatherPhotoSky") : null) ?? Shader.Find("Skybox/Panoramic");
            if (!hdri || !shader) { Debug.LogWarning("[Realism] photographed sky missing"); return; }
            sky = new Material(shader) { name = "Cliffside photographed sky" };
            sky.SetTexture("_MainTex", hdri);
            // the sea's reflection: the photo at 1024x512 with mips (the sky PNG has none, so a rough sea would alias)
            if (!reflSky) { reflSky = new RenderTexture(1024, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Real sea sky", useMipMap = true, autoGenerateMips = true, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; reflSky.Create(); }
            Graphics.Blit(hdri, reflSky);
            Shader.SetGlobalTexture("_RealSkyTex", reflSky);
            sky.SetFloat("_Mapping", 1); sky.SetFloat("_ImageType", 0); sky.SetFloat("_MirrorOnBack", 0);
            sky.SetFloat("_Exposure", 1f);   // the PNG is the photo already exposed and tone-shouldered (work/map-polish-1123/realism)
            sky.SetColor("_Tint", new Color(.5f, .5f, .5f));   // Panoramic's neutral tint is grey .5
            Shader.SetGlobalTexture("_WildSkyMap", hdri);   // wildisles2: real water and ice reflect this photo
            HideCloudCards(); HideFantasy(); LateStone(); NaturalBloom();
            Debug.Log($"[Realism] sky {hdri.width}x{hdri.height} {hdri.format} graphicsFormat {hdri.graphicsFormat}");
            // set right before every camera draws: other systems (and frame captures) run in LateUpdate
            RenderPipelineManager.beginContextRendering += BeforeRender;
        }

        void BeforeRender(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras) => Point();

        int probeFrames;
        void LateUpdate()
        {
            if (++probeFrames >= 60 && probeFrames < 100000 && Camera.main && System.Environment.GetEnvironmentVariable("GOLF_REALISM_PROBE") == "1")
            {
                probeFrames = 100000;   // once per hole (Camera.main can be missing on the 60th frame between holes)
                var cam = Camera.main;
                var xy = System.Environment.GetEnvironmentVariable("GOLF_PROBE_XY"); if (string.IsNullOrEmpty(xy)) xy = ".07,.7";
                foreach (var pt in xy.Split(';'))   // several points: "x,y;x,y"
                {
                    var pp = pt.Split(','); var vp = new Vector3(float.Parse(pp[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(pp[1], System.Globalization.CultureInfo.InvariantCulture), 0);
                    var ray = cam.ViewportPointToRay(vp);
                    var hits = new List<(float v, Renderer r)>();
                    foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        if (r.enabled && r.sharedMaterial && r.bounds.IntersectRay(ray)) { var e = r.bounds.size; hits.Add((e.x * e.y * e.z, r)); }
                    hits.Sort((x, y) => x.v.CompareTo(y.v));
                    var sb = new System.Text.StringBuilder();
                    foreach (var (v, r) in hits) sb.Append($"  {r.name} <{(r.transform.parent ? r.transform.parent.name : "-")}> [{r.sharedMaterial.name} / {r.sharedMaterial.shader.name}] size={r.bounds.size} centre={r.bounds.center}\n");
                    Debug.Log($"[Realism] ray through {pt}, smallest first:\n" + sb);
                }
                var census = new System.Text.StringBuilder(); var seen = new HashSet<Material>();
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m && seen.Add(m) && m.shader && !m.shader.name.StartsWith("Hidden") && (m.shader.name.Contains("Foliage") || m.shader.name.Contains("Botanical") || m.shader.name.Contains("Plant") || m.shader.name.Contains("Pine") || m.shader.name.Contains("Majestic") || m.name.Contains("Tree") || m.name.Contains("Leaf") || m.name.Contains("Canopy")))
                    {
                        var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                        census.Append($"  {m.name} / {m.shader.name} / {(t ? t.name : "-")} colour {(m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-")}\n");
                    }
                Debug.Log("[Realism] foliage census:\n" + census);
                // every material a scene renderer draws, grouped by shader (what is this course made of)
                var byShader = new SortedDictionary<string, SortedSet<string>>();
                foreach (var rr in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    foreach (var m in rr.sharedMaterials)
                        if (m && m.shader) { if (!byShader.TryGetValue(m.shader.name, out var set)) byShader[m.shader.name] = set = new SortedSet<string>(); if (set.Count < 14) set.Add(m.name); }
                var all = new System.Text.StringBuilder();
                foreach (var kv in byShader) all.Append($"  {kv.Key}: {string.Join(" | ", kv.Value)}\n");
                Debug.Log("[Realism] scene materials by shader:\n" + all);
            }

            Point();
            // 11-24 phone test: each sweep is several scene-wide searches; it ran every second for the whole hole. Now each second for the
            // first 20 s of a hole (late-built dressing), then every 5 s. The cloud cards are dropped in their shader (_GolfHideRenderedClouds).
            if (Time.unscaledTime >= nextSweep) { nextSweep = Time.unscaledTime + (++sweeps < 20 ? 1 : 5); var sw = System.Diagnostics.Stopwatch.StartNew(); HideFantasy(); LateStone(); NaturalBloom(); RealBlades(); LateLavaGround(); if (cliffHole) CliffsideRealism.Sweep(); WildIslesRealism.Sweep(); DebugTint(); GolfArcade.Game.PerfSweep.Add("golfSweep", sw.Elapsed.TotalMilliseconds); }
        }

        /// GOLF_REALISM_DEBUG_TINT=1: flat colour per candidate foliage source, to see which one draws a tree.
        /// red GolfPlants, blue MajesticDressing, magenta GolfRock "Leaves", yellow GolfBotanical, cyan CoastalPine, orange impostors.
        static void DebugTint()
        {
            var mode = System.Environment.GetEnvironmentVariable("GOLF_REALISM_DEBUG_TINT");
            if (mode == "ground") { GroundTint(); return; }
            if (mode == "rock")
            {
                var u = Shader.Find("Universal Render Pipeline/Unlit"); int k = 0;
                Color[] pal = { Color.red, Color.blue, Color.yellow, Color.cyan, Color.magenta, Color.white, new Color(1, .5f, 0), new Color(.5f, 0, 1), new Color(0, .6f, .2f), Color.black };
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled) continue; var mats = r.sharedMaterials; bool ch = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i]; if (!m || !m.shader || m.shader == u) continue;
                        string sn = m.shader.name;
                        if (!(sn.Contains("Rock") || sn.Contains("Dressing") || sn.Contains("Dream") || sn.Contains("Impostor") || sn.Contains("Scenery") || sn.Contains("Sculpt") || sn == "Universal Render Pipeline/Lit")) continue;
                        if (!rockTint.TryGetValue(m.name, out var c)) { c = pal[k++ % pal.Length]; rockTint[m.name] = c; Debug.Log($"[Realism] rock tint {m.name} / {sn} on {r.name} -> {c}"); }
                        var t = new Material(u); t.SetColor("_BaseColor", c); mats[i] = t; ch = true;
                    }
                    if (ch) r.sharedMaterials = mats;
                }
                return;
            }
            if (mode != "1") return;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!m || !m.shader || m.shader == unlit) continue;
                string s = m.shader.name; Color c;
                if (s == "GolfArcade/GolfPlants") c = Color.red;
                else if (s == "GolfArcade/MajesticDressing") c = Color.blue;
                else if (s == "GolfArcade/GolfRock" && m.name.Contains("Leaves")) c = Color.magenta;
                else if (s == "GolfArcade/GolfBotanical") c = Color.yellow;
                else if (s == "GolfArcade/LuminousCoastalPine") c = Color.cyan;
                else if (s.Contains("Impostor")) c = new Color(1, .5f, 0);
                else continue;
                Debug.Log($"[Realism] debug tint {m.name} / {s} -> {c}");
                m.shader = unlit; m.SetTexture("_BaseMap", Texture2D.whiteTexture); m.SetColor("_BaseColor", c); m.enableInstancing = true;
            }
        }

        void Point()
        {
            if (!sky) return;
            RenderSettings.skybox = sky;
            var sun = RenderSettings.sun;
            if (sun)
            {
                // Panoramic rotates the dome by +rotation and samples the unrotated direction: a world direction
                // with azimuth atan2(z,x) = phi reads u = .5 - (phi - rotation) / 2pi. Put the photo's sun on the light.
                var toSun = -sun.transform.forward;
                float phi = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
                sky.SetFloat("_Rotation", Mathf.Repeat(360f * (SunU - .5f) + phi, 360f));
                Shader.SetGlobalFloat("_RealSkyRot", sky.GetFloat("_Rotation"));   // the real sea reflects the same photo
                Shader.SetGlobalFloat("_WildSkyRot", sky.GetFloat("_Rotation") * Mathf.Deg2Rad);
            }
            GolfArcade.Majestic.WeatherSky.Drive(sky);
        }

        /// Fantasy filler that no photograph of a real course contains (hole 12): the hot-air balloons, the procedural
        /// cone ("Layered landform") and extra arch from DreamWorldArt, and the blocky flower/tuft beds of MajesticScatter
        /// along the fairway edges. The course itself, its cliffs, trees, lighthouse and garden stay.
        static void HideFantasy()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_REALISM_DECLUTTER") == "0") return;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && (r.name == "Majestic balloon" || r.name == "Layered landform" || r.name == "Sculpted horizon arch")) r.enabled = false;
            foreach (var s in Object.FindObjectsByType<GolfArcade.Majestic.MajesticScatter>(FindObjectsSortMode.None))
                if (s.enabled) s.enabled = false;
        }

        /// DreamWorldArt's spire and arch ("Sculpted stone", "Weathered edges") are built after the hole: give them the
        /// same real stone as the floating rock (scan colour, tinted to the cliffs' limestone, no painted strata).
        static readonly HashSet<Material> lateStone = new();
        static Texture2D leafC, leafN;
        static void NaturalBloom()
        {
            // instanced botanical canopies (no scene renderer): real leaf clusters (GolfBotanical _RealLeaf)
            if (!leafC) { leafC = Resources.Load<Texture2D>("MapPolish/WildLeaves_C"); leafN = Resources.Load<Texture2D>("MapPolish/WildLeaves_N"); }
            if (leafC)
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m && m.shader && m.shader.name == "GolfArcade/GolfBotanical" && m.HasProperty("_RealLeaf") && m.GetFloat("_RealLeaf") < .5f)
                    { m.SetTexture("_LeafMap", leafC); m.SetTexture("_LeafNormal", leafN); m.SetFloat("_LeafScale", 1.1f); m.SetFloat("_RealLeaf", 1f); }
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m && m.shader && (m.shader.name == "GolfArcade/MajesticDressing" || m.shader.name == "GolfArcade/LuminousCoastalPine") && m.HasProperty("_NaturalBloom") && m.GetFloat("_NaturalBloom") < .5f)
                    m.SetFloat("_NaturalBloom", 1f);   // the Majestic kit's cherry trees: hot pink to real pale blossom
        }

        /// 11-24: the 3D blades round the ball were tuned to the old flat turf; on the lighter photo turf the dense near
        /// cells read as dark blocks with stepped edges that jump as the camera moves. Lift every blade colour to the
        /// ground's tone (roots more than tips), so blade density no longer changes the colour. GOLF_BLADE_LIFT="root,tip".
        static readonly HashSet<Material> lifted = new();
        static void RealBlades()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_REALISM_TURF") == "0") return;
            float root = 1.8f, tip = 1.3f;
            var env = System.Environment.GetEnvironmentVariable("GOLF_BLADE_LIFT");
            if (!string.IsNullOrEmpty(env)) { var p = env.Split(','); float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out root); if (p.Length > 1) float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out tip); }
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!m || !m.shader || m.shader.name != "GolfArcade/GolfCoastalTurf" || !lifted.Add(m)) continue;
                foreach (var (name, k) in new[] { ("_RootColor", root), ("_FairwayRootColor", root), ("_FringeRootColor", root), ("_RoughRootColor", root),
                                                  ("_TipColor", tip), ("_FairwayTipColor", tip), ("_FringeTipColor", tip), ("_RoughTipColor", tip) })
                    if (m.HasProperty(name))
                    {
                        var c = m.GetColor(name); float l = c.r * .3f + c.g * .59f + c.b * .11f;
                        c = Color.Lerp(new Color(l, l, l), c, .75f) * k; c.b += .015f; c.a = 1; m.SetColor(name, c);   // a touch less saturated, like the photo turf
                    }
                Debug.Log($"[Realism] blades lifted to the photo turf: {m.name} (root x{root}, tip x{tip})");
            }
        }

        /// GOLF_REALISM_DEBUG_TINT=ground: every ground material in a flat colour by what it is, named in the log.
        /// GolfGround: rough red, fairway blue, green yellow, tee cyan, fringe magenta, sand white; any other shader on a
        /// renderer within 60 yd of the pin orange (logged with its renderer).
        static readonly HashSet<Material> groundTinted = new();
        static readonly Dictionary<string, Color> rockTint = new();
        static void GroundTint()
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            var hv = HoleView.Current; Vector3? pin = hv ? HoleView.ToWorld(hv.Hole.Pin) : (Vector3?)null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                bool nearPin = pin.HasValue && (r.bounds.SqrDistance(pin.Value) < 60f * 60f);
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (!m || !m.shader || m.shader == unlit) continue;
                    Color c;
                    if (m.shader.name == "GolfArcade/GolfGround")
                    {
                        float s = m.HasProperty("_Surface") ? m.GetFloat("_Surface") : -1;
                        c = s < .5f ? Color.red : s < 1.5f ? Color.blue : s < 2.5f ? Color.yellow : s < 3.5f ? Color.cyan : s < 4.5f ? Color.magenta : Color.white;
                    }
                    else if (nearPin && !(r is ParticleSystemRenderer) && !m.shader.name.Contains("Leaf") && !m.shader.name.Contains("Botanical") && !m.shader.name.Contains("Rock") && !m.shader.name.Contains("Sky")) c = new Color(1, .5f, 0);
                    else continue;
                    if (groundTinted.Add(m)) Debug.Log($"[Realism] ground tint {r.name} [{m.name} / {m.shader.name}] -> {c} bounds {r.bounds.center} {r.bounds.size}");
                    var t = new Material(unlit) { name = m.name + " tint" }; t.SetColor("_BaseColor", c); mats[i] = t; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static bool magmaHole, cliffHole;
        static readonly HashSet<Material> magmaRock = new();
        /// magma2: every volcanic rock (island cliffs, boulders, rim blocks) carried a tiled map of glowing red fissures,
        /// a decal look. Real cooled basalt: the rock photo through a charcoal palette (so it cannot go tan), relief from
        /// three sides, broad weathering, no fissure glow; the lava light from below (_MagmaLavaUp) warms what stands
        /// near the lava. GOLF_MAGMA_ROCK2=0 off.
        static bool MagmaRock(Material m, bool force = false)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_ROCK2") == "0" || magmaRock.Contains(m)) return false;
            if (!force && (m.GetFloat("_EmissionEnabled") < .5f || m.GetFloat("_PaletteMode") < .5f || m.name.Contains("Leaves"))) return false;
            var rockC = Resources.Load<Texture2D>("MapPolish/WildRock_C"); var rockN = Resources.Load<Texture2D>("MapPolish/WildRock_N"); if (!rockC) return false;
            magmaRock.Add(m);
            m.SetTexture("_BaseMap", rockC); if (rockN) { m.SetTexture("_BumpMap", rockN); m.SetFloat("_NormalEnabled", 1); }
            m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.25f); m.SetFloat("_AuthoredUV", 0);
            m.SetFloat("_RockScale", .14f); m.SetFloat("_RockMipBias", .3f); m.SetFloat("_HeightStrength", .45f); m.SetFloat("_GeologicalMacro", 1);
            m.SetColor("_LowColor", new Color(.045f, .043f, .046f)); m.SetColor("_HighColor", new Color(.32f, .30f, .29f)); m.SetFloat("_DetailContrast", .95f);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Basalt", 0); m.SetFloat("_EmissionEnabled", 0);
            Debug.Log("[Realism] magma basalt (photo, no fissure glow): " + m.name);
            return true;
        }

        static void LateStone()
        {
            if (magmaHole)
            {
                // Magma's spires and boulders are basalt: dark, not the Cliffside limestone (nor the white of the dream palette)
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    var m = r.sharedMaterial;
                    if (!m || lateStone.Contains(m) || m.shader.name != "GolfArcade/GolfRock" || (m.name != "Sculpted stone" && m.name != "Weathered edges")) continue;
                    lateStone.Add(m); m.SetColor("_BaseColor", new Color(.30f, .28f, .30f));
                    // magma2 11-24: the palette flattened these to featureless black domes (hole 22's causeway stones): show
                    // the stone scan itself, darkened to basalt, with its relief from every side, and no fissure glow
                    if (System.Environment.GetEnvironmentVariable("GOLF_MAGMA_STONE_SCAN") != "0")
                    {
                        m.SetFloat("_PaletteMode", 0); m.SetColor("_BaseColor", new Color(.40f, .37f, .38f));
                        if (MagmaRock(m, true)) { m.SetFloat("_PaletteMode", 1); m.SetColor("_BaseColor", Color.white); continue; }   // magma2: photo basalt like the rest (the scan read brown and smooth)
                        m.SetFloat("_StrataStrength", .04f); m.SetFloat("_GeologicalMacro", 1);
                        m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", 1.1f);
                        if (m.HasProperty("_EmissionEnabled")) m.SetFloat("_EmissionEnabled", 0);
                    }
                    Debug.Log("[Realism] magma basalt stone: " + m.name);
                }
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    foreach (var m in r.sharedMaterials) if (m && m.shader && m.shader.name == "GolfArcade/GolfRock") MagmaRock(m);
                return;
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (!m || lateStone.Contains(m) || m.shader.name != "GolfArcade/GolfRock" || (m.name != "Sculpted stone" && m.name != "Weathered edges")) continue;
                lateStone.Add(m);
                m.SetFloat("_PaletteMode", 0);
                m.SetColor("_BaseColor", FloatTint);
                m.SetFloat("_StrataStrength", 0);
                m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", 1f);
                if (m.HasProperty("_EmissionEnabled")) m.SetFloat("_EmissionEnabled", 0);   // off-palette its full alpha lit the whole stone
                Debug.Log("[Realism] late stone: " + m.name);
            }
        }

        /// The rendered sky's cumulus are billboard cards in front of the dome: the photo has its own clouds.
        static void HideCloudCards()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "GolfArcade/RenderedClouds") r.enabled = false;
        }

        void OnDestroy() { RenderPipelineManager.beginContextRendering -= BeforeRender; if (sky) Destroy(sky); Shader.SetGlobalFloat("_RealSeaOn", 0); Shader.SetGlobalFloat("_GolfHideRenderedClouds", 0); }
    }
}
