using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 (11-24): the Wild Isles holes beyond 14 (17 alpine, 18 desert, 19 jungle lagoon, 20 windmill
    /// links) inherited hole 14's realism code but were never checked. What broke, and what this pass does:
    ///   snow/ash   17's rough is authored Snow (and Ash): the photo-turf pass took them for grass and scaled a white palette
    ///              by 4x, so the snowfield came out neon yellow-green. Snow is now Poly Haven snow_02 (CC0), ash a dark scree
    ///              on the rock scan, neither on the turf layer.
    ///   desert     18's desert floor: Poly Haven red_sand (CC0) instead of the bunker beach scan; its red rock, mesas and arch
    ///              on Poly Haven rock_boulder_cracked (CC0).
    ///   turf       every Wild Isles hole takes hole 14's turf colours (the accepted look); 18's dry palette and warm desert
    ///              light had turned its greens straw-lime (hue 42). Real desert courses are deep green against the sand.
    ///   blades     the 3D grass cells read as light squares wherever their palette and light differed from the ground's
    ///              (in shade above all): the blades now take the ground's photo, tint and light (GolfCoastalTurf _RealMatch).
    ///   water/ice  course water (GolfOcean) mirrors the photographed sky with real Fresnel and fine ripples (_Real); 17's
    ///              frozen tarn is black/milky lake ice with hairline cracks and drifted snow (GolfIce _Real).
    /// GOLF_WILD_REAL=0 switches this pass off (the inherited state).
    public static class WildIslesRealism
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_WILD_REAL") != "0";
        public static int Hole;   // the Wild Isles hole being shown (0 = not Wild Isles)
        public static void SetHole(int n)
        {
            Hole = Enabled ? n : 0;
            // steep banks under the walls break into scree (GolfGround _WildScree); GOLF_WILD_SCREE=0 off
            bool scree = Hole != 0 && System.Environment.GetEnvironmentVariable("GOLF_WILD_SCREE") != "0" && T("WildRock_C");
            Shader.SetGlobalFloat("_WildScree", scree ? 1 : 0);
            // pass 2: a standing breeze for the Wild Isles foliage (WildFoliage), on top of the hole's wind
            Shader.SetGlobalFloat("_WildBreeze", Hole != 0 ? .55f : 0);
            Shader.SetGlobalFloat("_WildMacro", Hole != 0 && System.Environment.GetEnvironmentVariable("GOLF_WILD_MACRO") != "0" ? 1 : 0);   // turf anti-tiling (GolfGround)
            if (scree)
            {
                Shader.SetGlobalTexture("_WildScreeMap", T(Hole == 18 ? "RedRock_C" : "WildRock_C"));
                var target = Hole == 18 ? new Color(.30f, .16f, .085f) : new Color(.16f, .15f, .13f);
                var mean = Hole == 18 ? RedRockMean : WildRockMean;
                Shader.SetGlobalVector("_WildScreeTint", new Vector4(target.r / mean.x, target.g / mean.y, target.b / mean.z, 1));
            }
        }

        static Texture2D T(string n) => Resources.Load<Texture2D>("MapPolish/" + n);
        static Color Gain(Color targetLinear, Vector3 mean, float cap = 3f) =>
            new Color(Mathf.Min(cap, targetLinear.r / mean.x), Mathf.Min(cap, targetLinear.g / mean.y), Mathf.Min(cap, targetLinear.b / mean.z));

        // linear means of the scans (measured on the 2k diffuse)
        static readonly Vector3 SnowMean = new(.3792f, .3787f, .3888f), DesertMean = new(.2183f, .1012f, .0609f), RedRockMean = new(.5149f, .3086f, .1695f), WildRockMean = new(.2302f, .1437f, .0825f);

        /// Called for every material in GolfHoleRealism.Surfaces before its own branches; true = handled here.
        public static bool Surface(Material m)
        {
            if (!Enabled || Hole == 0 || !m || !m.shader) return false;
            string n = m.name, s = m.shader.name;
            if (s == "GolfArcade/GolfIce" && m.HasProperty("_Real")) { m.SetFloat("_Real", 1); Debug.Log("[WildReal] lake ice: " + n); return true; }
            if (s == "GolfArcade/GolfOcean" && m.HasProperty("_Real")) { Water(m); return true; }
            if (s == "GolfArcade/GolfSurf" && n.EndsWith(" Surf") && m.HasProperty("_AlphaGain"))
            {
                // the white foam sheets drawn over channels and shores read as painted streaks over the real water
                m.SetFloat("_AlphaGain", m.GetFloat("_AlphaGain") * .3f); Debug.Log("[WildReal] surf foam calmed: " + n); return true;
            }
            if (s != "GolfArcade/GolfGround" && s != "GolfArcade/GolfRock") return false;
            if (s == "GolfArcade/GolfRock" && n.Contains(" Paint:") && Tulip(m, n)) return true;
            if (s == "GolfArcade/GolfRock" && (n.Contains(" Paint:") || n.Contains(" Wood:") && !n.Contains("704A2E")) && Weathered(m, n)) return true;
            if (n.EndsWith(" Snow") && T("Snow_C"))
            {
                // fresh snow is ~.8 albedo; a touch of blue in the photo's shade comes from the sky light
                // the scan's dirt specks read as footprints everywhere: map its luminance into a narrow snow range instead
                // (palette mode), large tiles, and an albedo that stays below paper-white in the low gold sun
                Photo(m, "Snow", Color.white, 6.5f, .9f);
                m.SetFloat("_PaletteMode", 1); m.SetFloat("_DetailContrast", 1.6f); m.SetFloat("_PaletteDetail", 0);
                m.SetColor("_LowColor", new Color(.60f, .65f, .72f)); m.SetColor("_HighColor", new Color(.84f, .86f, .89f));
                m.SetFloat("_Smoothness", .2f);
                Debug.Log("[WildReal] snow on snow_02: " + n); return true;
            }
            if (n.EndsWith(" Ash") && T("WildRock_C"))
            {
                Photo(m, "WildRock", Gain(new Color(.055f, .052f, .050f), WildRockMean), 2.4f, 1.1f);   // dark scree
                Debug.Log("[WildReal] ash on rock scan: " + n); return true;
            }
            if (n.EndsWith(" Desert") && T("DesertSand_C"))
            {
                Photo(m, "DesertSand", Gain(new Color(.28f, .19f, .12f), DesertMean), 2.8f, .8f);   // Sonoran tan, not red clay
                m.DisableKeyword("_GOLF_SAND");   // no bunker rake ripple or bunker edge darkening on open desert
                Debug.Log("[WildReal] desert floor on red_sand: " + n); return true;
            }
            if (Hole == 18 && (n.EndsWith(" Cliff") || n.EndsWith(" Rock") || n.Contains(" Sandstone")) && T("RedRock_C"))
            {
                // Sonoran sandstone: warm orange with darker desert varnish; the authored strata stay as a faint rhythm
                var target = n.Contains(" Sandstone") ? new Color(.36f, .17f, .085f) : new Color(.30f, .15f, .08f);
                bool rock = s == "GolfArcade/GolfRock";
                if (rock)
                {
                    m.SetTexture("_BaseMap", T("RedRock_C")); m.SetTexture("_BumpMap", T("RedRock_N"));
                    m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", 1.3f);
                    m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_RockScale", .11f); m.SetFloat("_RockMipBias", 0);
                    m.SetFloat("_StrataStrength", .02f); m.SetFloat("_Cap", 0); m.SetFloat("_Basalt", 0); m.SetFloat("_EmissionEnabled", 0);
                    m.SetFloat("_HeightStrength", .45f); m.SetFloat("_GeologicalMacro", .35f);
                    m.SetColor("_BaseColor", Gain(target, RedRockMean).gamma);
                }
                else Photo(m, "RedRock", Gain(target, RedRockMean), 4f, 1.2f);
                Debug.Log("[WildReal] red rock on rock_boulder_cracked: " + n + " / " + s); return true;
            }
            return false;
        }

        /// 20's tulip beds were flat paint bars (pure red/yellow/pink/purple): now each bed is a field of tulip heads over
        /// their leaves, drawn per colour at start-up, a little less saturated than paint, mapped 1.4 yd per tile.
        static readonly Dictionary<string, Color> Tulips = new() { ["EA343C"] = new Color(.80f, .16f, .16f), ["FAD434"] = new Color(.93f, .78f, .22f), ["F684B6"] = new Color(.90f, .55f, .66f), ["985CCC"] = new Color(.50f, .30f, .62f) };
        static readonly Dictionary<string, Texture2D> tulipTex = new();
        static bool Tulip(Material m, string n)
        {
            int c = n.IndexOf(':'); if (c < 0 || n.Length < c + 7) return false;
            string hex = n.Substring(c + 1, 6);
            if (hex == "48963C") { m.SetColor("_BaseColor", new Color(.22f, .36f, .16f)); Debug.Log("[WildReal] tulip leaves: " + n); return true; }
            if (!Tulips.TryGetValue(hex, out var bloom)) return false;
            if (!tulipTex.TryGetValue(hex, out var tex)) tulipTex[hex] = tex = TulipTexture(bloom, hex.GetHashCode());
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_PaletteMode", 0); m.SetFloat("_AuthoredUV", 0); m.SetFloat("_RockScale", 1f / 1.4f); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_NormalEnabled", 0); m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0);
            if (m.HasProperty("_HeightStrength")) m.SetFloat("_HeightStrength", 0); if (m.HasProperty("_GeologicalMacro")) m.SetFloat("_GeologicalMacro", 0);
            Debug.Log("[WildReal] tulip field: " + n); return true;
        }
        /// The course's own painted buildings and timber (20's windmill and farm, 19's ladders and huts): flat paint becomes
        /// weathered material. The scan's grain (bark for timber and saturated warm paint, stone for the rest) is mapped
        /// into a darker-to-lighter band around a desaturated version of the authored colour (GolfRock palette mode).
        static bool Weathered(Material m, string n)
        {
            int c = n.IndexOf(':'); if (c < 0 || n.Length < c + 7 || !ColorUtility.TryParseHtmlString("#" + n.Substring(c + 1, 6), out var col)) return false;
            float l = col.r * .2126f + col.g * .7152f + col.b * .0722f;
            bool wood = n.Contains(" Wood:") || (col.r - col.b > .25f && l < .55f);
            var nat = Color.Lerp(col, new Color(l, l, l), wood ? .45f : .35f) * new Color(.96f, .94f, .90f);
            nat = new Color(Mathf.Min(nat.r, .82f), Mathf.Min(nat.g, .82f), Mathf.Min(nat.b, .80f));
            var tex = T(wood ? "WildBark_C" : "WildRock_C"); if (!tex) return false;
            m.SetTexture("_BaseMap", tex); var nm = T(wood ? "WildBark_N" : "WildRock_N"); if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_TriplanarNormals", 1); m.SetFloat("_BumpScale", .8f); }
            m.SetFloat("_PaletteMode", 1); m.SetColor("_BaseColor", Color.white);
            m.SetColor("_LowColor", nat * .62f); m.SetColor("_HighColor", nat * 1.08f); m.SetFloat("_DetailContrast", 1.3f);
            m.SetFloat("_AuthoredUV", 0); m.SetFloat("_RockScale", wood ? .55f : .3f); m.SetFloat("_RockMipBias", 0);
            m.SetFloat("_StrataStrength", 0); m.SetFloat("_Cap", 0); m.SetFloat("_EmissionEnabled", 0);
            if (m.HasProperty("_HeightStrength")) m.SetFloat("_HeightStrength", .2f);
            Debug.Log($"[WildReal] weathered {(wood ? "timber" : "paint")}: {n}"); return true;
        }

        static Texture2D TulipTexture(Color bloom, int seed)
        {
            const int S = 256; var px = new Color[S * S]; var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    // leaves: dark green with long blade streaks
                    float streak = Mathf.PerlinNoise(x * .09f, y * .018f) * .6f + Mathf.PerlinNoise(x * .3f + 7, y * .05f) * .4f;
                    px[y * S + x] = Color.Lerp(new Color(.10f, .20f, .07f), new Color(.24f, .38f, .14f), streak);
                }
            int heads = 340;
            for (int k = 0; k < heads; k++)
            {
                float cx = R() * S, cy = R() * S, r = 4.5f + R() * 3.5f;
                var col = bloom * (.82f + R() * .3f); col.a = 1;
                for (int dy = -9; dy <= 9; dy++)
                    for (int dx = -9; dx <= 9; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy); if (d > r) continue;
                        int xx = ((int)cx + dx + S) % S, yy = ((int)cy + dy + S) % S;
                        float shade = Mathf.Lerp(1.15f, .7f, d / r) * (dy > 0 ? 1.05f : .92f);   // a cupped head: lit rim, shaded centre
                        px[yy * S + xx] = col * shade;
                    }
            }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "Wild tulip field", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels(px); t.Apply(true, true); return t;
        }

        static void Photo(Material m, string key, Color gainLinear, float tileYards, float bump)
        {
            m.SetTexture("_BaseMap", T(key + "_C"));
            var nm = T(key + "_N"); if (nm) { m.SetTexture("_BumpMap", nm); m.SetFloat("_NormalEnabled", 1); m.SetFloat("_BumpScale", bump); }
            m.SetFloat("_PaletteMode", 0); m.SetFloat("_TurfManaged", 0);
            if (m.HasProperty("_RealTurf")) m.SetFloat("_RealTurf", 0);
            m.SetFloat("_WorldUV", 1); m.SetFloat("_TileYards", tileYards);
            m.SetFloat("_Bands", 0); m.SetFloat("_Cap", 0); m.SetFloat("_StrataStrength", 0);
            if (m.HasProperty("_RockScale")) m.SetFloat("_RockScale", 1f / tileYards);
            m.SetColor("_BaseColor", gainLinear.gamma);
        }

        static void Water(Material m)
        {
            m.SetFloat("_Real", 1);   // colours stay the course look's realism sea (MajesticCourseKit.Restyle sets every GolfOcean)
            // pass 2: surf where the water shoals: full on the open sea, gentler in the course lagoons, a lap on 20's canals
            if (m.HasProperty("_RealSurf") && System.Environment.GetEnvironmentVariable("GOLF_WILD_SURF") != "0")
                m.SetFloat("_RealSurf", m.name.StartsWith("Course 20") ? .2f : m.name.StartsWith("Course") ? .6f : 1f);
            Debug.Log("[WildReal] real water: " + m.name);
        }

        /// Turf: hole 14's accepted colours on every Wild Isles hole (the photo turf keeps each surface's palette mean).
        public static bool TurfTarget(Material m, out Vector3 target)
        {
            target = default;
            if (!Enabled || Hole == 0) return false;
            float sf = m.GetFloat("_Surface");
            var role = sf < .5f ? GolfCourseLook.Surface.Rough : sf < 1.5f ? GolfCourseLook.Surface.Fairway : sf < 2.5f ? GolfCourseLook.Surface.Green : sf < 3.5f ? GolfCourseLook.Surface.Tee : GolfCourseLook.Surface.Fringe;
            var h14 = System.Array.Find(GolfArcade.Course.Course.WildIsles().Holes, h => h.Number == 14);
            if (h14 == null) return false;
            var f = GolfTurfPalette.For(h14, role);
            Color low = f.Low.linear, high = f.High.linear;
            target = new Vector3((low.r + high.r) * .5f, (low.g + high.g) * .5f, (low.b + high.b) * .5f);
            if (Hole == 14) return false;   // the accepted hole keeps its own turf exactly
            // 17-20 are lit warmer than 14 and their turf came out lime (saturation .84-.92, blue crushed; 14 measures .66):
            // a little less saturated and a little bluer than 14's target
            float lum = target.x * .2126f + target.y * .7152f + target.z * .0722f;
            target = Vector3.Lerp(target, new Vector3(lum, lum, lum), .28f);
            target = Vector3.Scale(target, new Vector3(.95f, 1f, 1.25f));
            if (Hole == 18) target = Vector3.Scale(target, new Vector3(.90f, .98f, 1f));   // the desert's warm key light: keep the turf emerald
            // pass 2: longer rough is deeper and more olive than the mown fairway (it read as the same lawn)
            if (role == GolfCourseLook.Surface.Rough) target = Vector3.Scale(target, new Vector3(.80f, .84f, .74f));
            return true;
        }

        /// The Wild Isles landmarks (windmill, mesa arch, chalet, cottage, temple, huts...) on the kit's flat paint get
        /// photo detail and natural colour (MajesticDressing _RealKit). The far island is replaced (WildIslesBackdrop).
        static Material realKit;
        // MajesticHoleKit's Wild Isles set pieces (not the far island, not weather or other "Majestic ..." objects)
        static readonly HashSet<string> Landmarks = new() { "LookoutTower", "Waterwheel", "WitchCottage", "AlpineChalet", "MesaArch", "WaterTower", "StepTemple", "StoneGate", "StiltHut", "Windmill", "Farmhouse", "IceFishingHut", "CanalBridge" };
        static readonly HashSet<Renderer> kitDone = new();
        /// The backdrop rock per hole: alpine 17 grey rock under lying snow, desert 18 bare red sandstone, jungle elsewhere.
        public static void Regional(Material m)
        {
            if (Hole == 17 && T("Snow_C"))
            {
                m.SetTexture("_LeafMap", T("Snow_C")); m.SetColor("_LeafTint", new Color(.70f / SnowMean.x, .74f / SnowMean.y, .80f / SnowMean.z).gamma);
                m.SetColor("_RockTint", new Color(.17f / WildRockMean.x, .165f / WildRockMean.y, .16f / WildRockMean.z).gamma);
                m.SetFloat("_Relief", .15f); m.SetFloat("_VegSlope", .58f); m.SetFloat("_Cling", .3f);   // snow lies on ledges, steep faces stay rock
            }
            if (Hole == 18 && T("RedRock_C"))
            {
                m.SetTexture("_RockMap", T("RedRock_C")); m.SetTexture("_RockNormal", T("RedRock_N"));
                m.SetColor("_RockTint", new Color(.34f / RedRockMean.x, .17f / RedRockMean.y, .09f / RedRockMean.z).gamma);
                m.SetFloat("_Veg", .18f);
            }
        }

        static Material hills, nearStones; static int hillsHole, nearStonesHole;
        static void RealKit()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_KIT") == "0") return;
            // the far cone hills ("Distant scenery" and MajesticCourseKit's back-skyline copy): karst towers of real rock
            // and jungle, with the island's aerial perspective
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_BACKDROP") != "0")
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    if ((r.name == "Distant scenery" || r.name == "Majestic back skyline mesh" || r.name.StartsWith("Dream catalogue") && r.sharedMaterial && (r.sharedMaterial.name == "Sculpted stone" || r.sharedMaterial.name == "Weathered edges")) && !kitDone.Contains(r))
                    {
                        kitDone.Add(r);
                        if (!hills || hillsHole != Hole)
                        {
                            hillsHole = Hole; hills = new Material(WildIslesBackdrop.IslandMaterial()) { name = "Wild karst hills" }; hills.SetFloat("_IgnoreVC", 1); hills.SetFloat("_HazeMax", .6f); hills.SetFloat("_Haze", 2000); hills.SetFloat("_FarStart", 350);
                            Regional(hills);
                        }
                        var use = hills;
                        if (r.name.StartsWith("Dream catalogue"))
                        {
                            // the course's own stone spires stand 100-400 yd out: far less air in front of them
                            if (!nearStones || nearStonesHole != Hole) { nearStonesHole = Hole; nearStones = new Material(hills) { name = "Wild near stones" }; nearStones.SetFloat("_Haze", 3200); nearStones.SetFloat("_HazeMax", .35f); }
                            use = nearStones;
                            if (r.sharedMaterial.name == "Sculpted stone" && WildSpires.Replace(r, use, Hole)) { Debug.Log("[WildReal] spires rebuilt: " + r.name); continue; }
                        }
                        var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = use; r.sharedMaterials = mats;
                        Debug.Log("[WildReal] karst hills: " + r.name + " " + r.bounds.size);
                    }
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("Majestic ") || !Landmarks.Contains(t.name.Substring(9))) continue;
                // the painted impostor LODs would show the old paint at range: the real meshes stay in
                foreach (var lg in t.GetComponentsInChildren<LODGroup>(true)) if (lg.enabled) { lg.ForceLOD(0); }
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (kitDone.Contains(r)) continue; kitDone.Add(r);
                    if (r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "GolfArcade/MajesticImpostor") { r.enabled = false; continue; }
                    var mats = r.sharedMaterials; bool ch = false;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] && mats[i].shader && mats[i].shader.name == "GolfArcade/MajesticDressing" && mats[i].HasProperty("_RealKit"))
                        {
                            if (!realKit)
                            {
                                realKit = new Material(mats[i]) { name = "Majestic kit (real)" };
                                realKit.SetFloat("_RealKit", 1); realKit.SetTexture("_KitStone", T("WildRock_C")); realKit.SetTexture("_KitWood", T("WildBark_C"));
                            }
                            mats[i] = realKit; ch = true;
                        }
                    if (ch) { r.sharedMaterials = mats; Debug.Log("[WildReal] kit on photo detail: " + t.name + "/" + r.name); }
                }
                Settle(t);
            }
        }

        /// A landmark set on a slope stood on the ground at its centre, so its downhill side hovered (hole 19's temple behind
        /// the green): lower it until its lowest footprint corner meets the ground. Land pieces only (not the sea's).
        static readonly HashSet<Transform> settled = new();
        static void Settle(Transform t)
        {
            if (settled.Contains(t)) return; settled.Add(t);
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_SETTLE") == "0") return;
            Bounds b = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (r.name.Contains("_LOD2") || r.name.Contains("Impostor")) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (!any || b.size.x > 160) return;
            float lowest = float.MaxValue; int land = 0;
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i % 3) * .5f), 0, Mathf.Lerp(b.min.z, b.max.z, (i / 3) * .5f));
                p = Vector3.Lerp(p, new Vector3(b.center.x, 0, b.center.z), .2f);
                // the highest ground under this point that is not the landmark itself, not water and not another kit piece
                float y = float.MinValue;
                foreach (var h in Physics.RaycastAll(new Vector3(p.x, b.max.y + 50, p.z), Vector3.down, b.size.y + 200, ~0, QueryTriggerInteraction.Ignore))
                {
                    var c = h.collider; if (!c || c.transform.IsChildOf(t)) continue;
                    var nm = c.name; if (nm.Contains("ater") || nm.Contains("sea") || nm.Contains("Sea") || nm.StartsWith("Majestic") || nm.StartsWith("COLLIDER_")) continue;
                    y = Mathf.Max(y, h.point.y);
                }
                if (y == float.MinValue) continue;
                land++; lowest = Mathf.Min(lowest, y);
            }
            Debug.Log($"[WildReal] settle {t.name}: foot {b.min.y:F1}, lowest ground {(land > 0 ? lowest : float.NaN):F1} ({land}/9 on land)");
            if (land < 5) return;
            float drop = b.min.y - lowest;   // the mesh's own foot (the kit pivots are not all at the base)
            if (drop > .3f && drop < 12f)
            {
                // visual only: its solid-prop colliders (and the hole's solid registry) stay exactly where they were
                var keep = new List<(Transform, Vector3)>();
                foreach (var c in t.GetComponentsInChildren<Collider>(true)) keep.Add((c.transform, c.transform.position));
                t.position -= Vector3.up * drop;
                foreach (var (ct, at) in keep) if (ct != t) ct.position = at;
                Debug.Log($"[WildReal] {t.name} settled {drop:F1} yd onto the slope ({keep.Count} colliders kept in place)");
            }
        }

        /// Blades: each GolfCoastalTurf material takes the ground's photo, tint, tile and wrap per surface.
        static readonly HashSet<Material> matched = new();
        /// pass 2: the rock-stack tee's faces and rim (GolfTeeMound: URP Lit on a stretched cliff photo, the rim a smeared
        /// band) take the island's triplanar rock (two scales, so no repeat), with a little moss on its ledges; 17 and 18
        /// their regional rock. GOLF_WILD_TEE=0 off.
        static Material teeRock; static int teeRockHole;
        static void TeeRock()
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_TEE") == "0") return;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mats = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && (mats[i].name == "Tee basalt face" || mats[i].name == "Tee rim stone" || mats[i].name == "Tee boulder"))
                    {
                        if (!teeRock || teeRockHole != Hole)
                        {
                            teeRockHole = Hole; teeRock = new Material(WildIslesBackdrop.IslandMaterial()) { name = "Wild tee rock" };
                            teeRock.SetFloat("_IgnoreVC", 1); teeRock.SetFloat("_HazeMax", 0); teeRock.SetFloat("_RockScale", 3.6f); teeRock.SetFloat("_Veg", .35f); teeRock.SetFloat("_Cling", .25f); teeRock.SetFloat("_VegSlope", .55f);
                            Regional(teeRock);
                        }
                        mats[i] = teeRock; ch = true;
                    }
                if (ch) { r.sharedMaterials = mats; Debug.Log("[WildReal] tee rock: " + r.name); }
            }
        }

        /// pass 2: the ball landing in 17's snow throws snow, in 18's desert red dust (the rough there is snow / desert sand).
        public static void Landing(CourseLie lie, ref Color a, ref Color b)
        {
            if (!Enabled || (lie != CourseLie.Rough && lie != CourseLie.OutOfBounds)) return;
            if (Hole == 17) { a = new Color(.96f, .97f, 1f); b = new Color(.80f, .85f, .92f); }
            else if (Hole == 18) { a = new Color(.80f, .62f, .45f); b = new Color(.62f, .46f, .33f); }
        }

        public static void Sweep()
        {
            if (!Enabled || Hole == 0) return;
            RealKit();
            TeeRock();
            List<Material> blades = null;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m && m.shader && m.shader.name == "GolfArcade/GolfCoastalTurf" && m.HasProperty("_RealMatch") && !matched.Contains(m)) (blades ??= new()).Add(m);
            // water and ice made after the hole was built
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m && m.shader && (m.shader.name == "GolfArcade/GolfOcean" || m.shader.name == "GolfArcade/GolfIce") && m.HasProperty("_Real") && m.GetFloat("_Real") < .5f) Surface(m);
            if (blades == null) return;
            var ground = new Dictionary<int, Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                    if (m && m.shader && m.shader.name == "GolfArcade/GolfGround" && m.HasProperty("_RealTurf") && m.GetFloat("_RealTurf") > .5f && m.name.StartsWith("Course "))
                    {
                        int k = Mathf.RoundToInt(m.GetFloat("_Surface"));
                        if (k != 2 && !ground.ContainsKey(k)) ground[k] = m;
                    }
            if (!ground.ContainsKey(1)) return;   // the photo turf is not on yet
            foreach (var b in blades)
            {
                Material G(int k) => ground.TryGetValue(k, out var g) ? g : ground[1];
                var fine = G(1).GetTexture("_BaseMap"); var rough = G(0).GetTexture("_BaseMap");
                b.SetTexture("_GroundMapFine", fine); b.SetTexture("_GroundMapRough", rough);
                b.SetVector("_GroundTile", new Vector4(G(0).GetFloat("_TileYards"), G(1).GetFloat("_TileYards"), G(3).GetFloat("_TileYards"), G(4).GetFloat("_TileYards")));
                b.SetColor("_GroundTintRough", G(0).GetColor("_BaseColor")); b.SetColor("_GroundTintFairway", G(1).GetColor("_BaseColor"));
                b.SetColor("_GroundTintTee", G(3).GetColor("_BaseColor")); b.SetColor("_GroundTintFringe", G(4).GetColor("_BaseColor"));
                if (G(1).HasProperty("_Wrap")) b.SetFloat("_GroundWrap", G(1).GetFloat("_Wrap"));
                b.SetFloat("_RealMatch", System.Environment.GetEnvironmentVariable("GOLF_BLADE_MATCH") == "0" ? 0 : 1);
                matched.Add(b);
                Debug.Log($"[WildReal] blades {b.name} matched to the ground: fine {fine?.name} rough {rough?.name} ({ground.Count} ground surfaces)");
            }
        }
    }
}
