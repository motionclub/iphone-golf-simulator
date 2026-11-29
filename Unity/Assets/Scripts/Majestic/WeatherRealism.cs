using System;
using System.Collections.Generic;
using GolfArcade.Course;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GolfArcade.Majestic
{
    /// map-polish weather 11-24 (work/map-polish-1123/weather/README.md).
    /// (a) No fog anywhere in the game: right before every camera draws, URP fog is switched off (every course look, the realism
    ///     haze, DreamEnvironment, the venues, tennis, bowling and the menus all turn it on again in their own LateUpdates), the
    ///     EnvironmentSurface depth veil is off, and the weather layers draw no fog (MajesticWeatherRules, WeatherView's ground fog,
    ///     the golf fog-visibility rule). In its place only far scenery takes a little aerial perspective toward the sky that is
    ///     really drawn behind it (WxAerial in MajesticWeather.hlsl): the photographed panorama sampled just above the horizon.
    ///     GOLF_FOG=1 brings every fog back as it was.
    /// (b) Weather skies: on the photographed-sky holes the weather blends in its own photographed sky (WeatherSky, Poly Haven CC0
    ///     overcast / storm / snow / broken cloud), drifting with the wind, lit from inside by lightning. GOLF_WEATHER_V2=0 = the old weather.
    public static class WeatherRealism
    {
        public static readonly bool NoFog = Environment.GetEnvironmentVariable("GOLF_FOG") != "1";
        public static readonly bool V2 = Environment.GetEnvironmentVariable("GOLF_WEATHER_V2") != "0";

        static readonly int AerialId = Shader.PropertyToID("_WxAerial"), AerialRotId = Shader.PropertyToID("_WxAerialRot"),
            AerialColorId = Shader.PropertyToID("_WxAerialColor"), AerialMapId = Shader.PropertyToID("_WxAerialMap"),
            DepthId = Shader.PropertyToID("_EnvironmentDepthEnabled"), ReflPanoId = Shader.PropertyToID("_WxReflPano"), SkyMapId = Shader.PropertyToID("_MajSkyMap");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            RenderPipelineManager.beginContextRendering -= Before;
            Shader.SetGlobalVector(AerialId, Vector4.zero);
            Shader.SetGlobalVector(ReflPanoId, Vector4.zero);
            Shader.SetGlobalFloat("_WxV2", V2 ? 1 : 0);
            if (NoFog) RenderPipelineManager.beginContextRendering += Before;
        }

        static void Before(ScriptableRenderContext context, List<Camera> cameras)
        {
            RenderSettings.fog = false;
            Shader.SetGlobalFloat(DepthId, 0);
            WeatherSky.Generic();
            Aerial();
        }

        /// Far-only aerial perspective (world units: golf yards, everything else metres). Rain and storm veil the far shore a
        /// little more, as real rain does, still only beyond the course.
        static void Aerial()
        {
            string scene = SceneManager.GetActiveScene().name;
            bool golf = scene == "Golf";
            float start = golf ? 650 : 240, fold = golf ? 2600 : 1500, max = golf ? .42f : .34f;
            var w = MajesticWeather.Current;
            if (w && w.Active)
            {
                float heavy = Mathf.Clamp01(w.Now.Precip) * (w.Family == Sky.Snow ? 1.2f : 1f);
                max = Mathf.Lerp(max, .62f, heavy * .8f); fold = Mathf.Lerp(fold, fold * .55f, heavy);
            }
            var sky = RenderSettings.skybox;
            Texture map = null; float rot = 0, exposure = 1;
            if (sky && sky.HasProperty("_MainTex") && sky.GetTexture("_MainTex"))
            {
                bool wx = sky.HasProperty("_WxBlend") && sky.GetFloat("_WxBlend") > .5f && sky.GetTexture("_WxTex");
                map = wx ? sky.GetTexture("_WxTex") : sky.GetTexture("_MainTex");
                rot = sky.GetFloat(wx ? "_WxRotation" : "_Rotation");
                if (wx) { var t = sky.GetColor("_WxTint"); exposure = sky.GetFloat("_WxExposure") * (t.r * .3f + t.g * .55f + t.b * .15f); }
                else exposure = sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1;
            }
            Color colour;
            var cam = Camera.main;
            if (map) colour = HorizonAt(map, rot, cam ? cam.transform.forward : Vector3.forward) * exposure;
            else colour = RenderedSky_Horizon();
            Shader.SetGlobalVector(AerialId, new Vector4(start, fold, max, 1));
            Shader.SetGlobalVector(AerialRotId, new Vector4(rot, map ? 1 : 0, exposure, 0));
            Shader.SetGlobalColor(AerialColorId, colour);
            if (map)
            {
                Shader.SetGlobalTexture(AerialMapId, map);
                // wet ground mirrors the photographed (weather) sky it lies under
                if (V2 && w && w.Active) { Shader.SetGlobalTexture(SkyMapId, map); Shader.SetGlobalVector(ReflPanoId, new Vector4(rot, 1, exposure, 0)); }
                else Shader.SetGlobalVector(ReflPanoId, Vector4.zero);
            }
            else Shader.SetGlobalVector(ReflPanoId, Vector4.zero);
        }

        static Color RenderedSky_Horizon()
        {
            var r = GolfArcade.EnvironmentArt.RenderedSky.Current;
            if (r && r.HorizonColour.maxColorComponent > .01f) return r.HorizonColour;
            return RenderSettings.fogColor;   // (every venue's haze colour was its horizon)
        }

        // ---- the horizon colour of a panorama, per azimuth (for the shaders with no room for the texture: rocks, trees)
        static readonly Dictionary<Texture, Color[]> strips = new();
        const int StripW = 128;
        static Color HorizonAt(Texture map, float rotDeg, Vector3 forward)
        {
            if (!strips.TryGetValue(map, out var strip)) strips[map] = strip = Strip(map);
            if (strip == null) return RenderSettings.fogColor;
            // Skybox/Panoramic: rotate the direction by rot about Y, then u = .5 - atan2(z, x) / 2pi
            float r = rotDeg * Mathf.Deg2Rad, s = Mathf.Sin(r), c = Mathf.Cos(r);
            float x = c * forward.x - s * forward.z, z = s * forward.x + c * forward.z;
            float u = Mathf.Repeat(.5f - Mathf.Atan2(z, x) / (2 * Mathf.PI), 1);
            float f = u * StripW; int i0 = (int)f % StripW, i1 = (i0 + 1) % StripW;
            return Color.Lerp(strip[i0], strip[i1], f - (int)f);
        }

        static Color[] Strip(Texture map)
        {
            try
            {
                var rt = RenderTexture.GetTemporary(StripW, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(map, rt);
                var was = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(StripW, 64, TextureFormat.RGBA32, false, false);
                t.ReadPixels(new Rect(0, 0, StripW, 64), 0, 0); t.Apply();
                RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
                // v = 1 - acos(.035) / pi = .511 (just above the horizon, where the shader samples): rows 32..34 of 64, averaged
                var strip = new Color[StripW];
                for (int i = 0; i < StripW; i++)
                {
                    Color sum = Color.clear;
                    for (int y = 32; y <= 34; y++) sum += t.GetPixel(i, y).linear;
                    strip[i] = sum / 3f;
                }
                UnityEngine.Object.Destroy(t);
                return strip;
            }
            catch (Exception e) { Debug.LogWarning("[WeatherRealism] horizon strip: " + e.Message); return null; }
        }
    }

    /// The weather's own photographed sky over a photographed-sky hole (GolfHoleRealism.Point calls Drive right before each draw).
    public static class WeatherSky
    {
        /// Holes without a photographed sky (the rendered / painted sky: Cliffside 7-9 and 15, the Meadow): while the weather
        /// has a sky of its own, it is drawn instead (the rendered sky's cloud cards hidden), and gives way when the weather clears.
        static Material generic; static object realismFor; static bool realismHole; static readonly List<Renderer> cards = new(); static object cardsFor;
        public static void Generic()
        {
            if (!WeatherRealism.V2 || SceneManager.GetActiveScene().name != "Golf") return;
            var hole = HoleView.Current;
            if (!hole) return;
            if (realismFor != (object)hole || Time.frameCount % 60 == 0) { realismFor = hole; realismHole = hole.GetComponentInChildren<GolfHoleRealism>(); }
            if (realismHole) { ShowCards(true); return; }
            var look = For(MajesticWeather.Current);
            if (look == null || !Tex(look.tex)) { ShowCards(true); return; }
            if (!generic)
            {
                var sh = Resources.Load<Shader>("MapPolish/WeatherPhotoSky"); if (!sh) return;
                generic = new Material(sh) { name = "Weather sky (rendered-sky hole)" };
                generic.SetColor("_Tint", new Color(.5f, .5f, .5f));
            }
            Drive(generic);
            // the clear base is the weather sky itself here (nothing photographed to blend from)
            generic.SetTexture("_MainTex", generic.GetTexture("_WxTex"));
            generic.SetFloat("_Rotation", generic.GetFloat("_WxRotation"));
            generic.SetFloat("_Exposure", generic.GetFloat("_WxExposure"));
            RenderSettings.skybox = generic;
            if (cardsFor != (object)hole) { cardsFor = hole; cards.Clear(); }
            ShowCards(false);
        }
        static void ShowCards(bool on)
        {
            if (on) { foreach (var r in cards) if (r) r.enabled = true; cards.Clear(); return; }
            if (cards.Count > 0) return;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "GolfArcade/RenderedClouds") { r.enabled = false; cards.Add(r); }
        }

        sealed class Look { public string tex; public float sunU, exposure = 1, glow; public Color tint = Color.white; }
        static readonly Dictionary<string, Texture2D> loaded = new();
        static Material lastSky; static float blend; static string shown; static float drift; static float lastTime = -1;
        static string incoming; static float mix; static Look shownLook;
        static Vector3 flashDir = new(0, .3f, 1);

        // the sun's u in each photo (for lining its bright patch up with the key light)
        static Look For(MajesticWeather w)
        {
            if (!w || !w.Active) return null;
            var fam = w.Family; var wx = w.Weather;
            bool clearing = w.Phase == WeatherPhase.Clearing;
            if (clearing) return new Look { tex = "WxBrokenSky", sunU = .5996f };
            if (fam == Sky.Ash)
            {
                return wx switch
                {
                    Weather.Rain => new Look { tex = "WxStormSky", sunU = .4668f, exposure = .95f, tint = new Color(1.12f, .86f, .74f), glow = .55f },
                    Weather.Storm => new Look { tex = "WxStormSky", sunU = .4668f, exposure = .85f, tint = new Color(1.18f, .8f, .64f), glow = 1.1f },
                    Weather.Fog => new Look { tex = "WxRainSky", sunU = .5818f, exposure = .8f, tint = new Color(1.1f, .86f, .72f), glow = .45f },
                    _ => null,
                };
            }
            if (fam == Sky.Snow)
            {
                return wx switch
                {
                    Weather.Gusty => new Look { tex = "WxBrokenSky", sunU = .5996f },
                    Weather.Storm => new Look { tex = "WxSnowSky", sunU = .6204f, exposure = .78f, tint = new Color(.96f, .99f, 1.05f) },
                    Weather.Clear => null,
                    _ => new Look { tex = "WxSnowSky", sunU = .6204f },
                };
            }
            return wx switch
            {
                Weather.Gusty => new Look { tex = "WxBrokenSky", sunU = .5996f },
                Weather.Rain => new Look { tex = "WxRainSky", sunU = .5818f, exposure = .92f },
                Weather.Storm => new Look { tex = "WxStormSky", sunU = .4668f, exposure = 1.05f, tint = new Color(.94f, .98f, 1.08f) },
                Weather.Fog => new Look { tex = "WxRainSky", sunU = .5818f, exposure = 1.1f, tint = new Color(1.02f, 1.01f, 1f) },   // overcast (no fog)
                _ => null,
            };
        }

        static Texture2D Tex(string name)
        {
            if (!loaded.TryGetValue(name, out var t) || !t) loaded[name] = t = Resources.Load<Texture2D>("MapPolish/" + name);
            return t;
        }

        public static void Drive(Material sky)
        {
            if (!sky || !sky.HasProperty("_WxBlend")) return;
            var w = MajesticWeather.Current;
            var look = WeatherRealism.V2 ? For(w) : null;
            float now = Time.time, dt = lastTime < 0 ? 0 : Mathf.Clamp(now - lastTime, 0, .1f); lastTime = now;
            float target = look != null ? 1 : 0;
            if (sky != lastSky)
            {
                // a new hole: the weather is already there
                lastSky = sky; blend = target; shown = look?.tex; shownLook = look; incoming = null; mix = 0; swapped = false;
            }
            if (look != null && look.tex != shown)
            {
                // a different weather sky: dissolve straight from one deck into the other (never back through the clear sky)
                if (shown == null || blend <= .01f) { shown = look.tex; shownLook = look; incoming = null; mix = 0; }
                else if (incoming != look.tex) { incoming = look.tex; mix = 0; }
            }
            else if (look != null) shownLook = look;
            if (incoming != null)
            {
                mix = Mathf.MoveTowards(mix, 1, dt / 7f);
                if (mix >= 1) { shown = incoming; shownLook = look; incoming = null; mix = 0; }
            }
            blend = Mathf.MoveTowards(blend, target, dt / 6f);
            sky.SetFloat("_WxBlend", shown == null ? 0 : blend);
            if (shown == null) return;
            var tex = Tex(shown); if (!tex) { sky.SetFloat("_WxBlend", 0); return; }
            sky.SetTexture("_WxTex", tex);
            var use = shownLook ?? look ?? new Look { tex = shown };
            float wind = w ? w.Wind01 * .9f + w.Now.Wind * .6f + w.GustNow * .4f : 0;
            float side = w ? Mathf.Sign(Vector2.Dot(w.WindDir, Vector2.right) + .01f) : 1;
            drift += dt * (.12f + 1.3f * wind) * side;   // the deck drifts across the sky with the wind
            float phi = 0;
            var sun = RenderSettings.sun;
            if (sun) { var toSun = -sun.transform.forward; phi = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg; }
            sky.SetFloat("_WxRotation", Mathf.Repeat(360f * (use.sunU - .5f) + phi + drift, 360f));
            sky.SetFloat("_WxExposure", use.exposure);
            sky.SetColor("_WxTint", use.tint);
            sky.SetFloat("_WxMix", incoming != null ? mix : 0);
            if (incoming != null && look != null && Tex(incoming))
            {
                sky.SetTexture("_WxTex2", Tex(incoming));
                sky.SetFloat("_WxRotation2", Mathf.Repeat(360f * (look.sunU - .5f) + phi + drift, 360f));
                sky.SetFloat("_WxExposure2", look.exposure); sky.SetColor("_WxTint2", look.tint);
            }
            sky.SetFloat("_Glow", use.glow * (1 + (w ? w.Flash : 0) * .8f));
            sky.SetColor("_GlowColor", new Color(1f, .36f, .12f));
            float flash = w ? w.Flash : 0;
            if (flash > .01f && w && w.Family != Sky.Ash)
            {
                var bolt = BoltDirection(w);
                if (bolt.HasValue) flashDir = bolt.Value;
            }
            Reflections(sky, tex, blend > .5f);
            sky.SetFloat("_Flash", flash * (w && w.Family == Sky.Ash ? .5f : 1.6f));
            sky.SetColor("_FlashColor", w && w.Family == Sky.Ash ? new Color(1f, .5f, .22f) : new Color(.82f, .86f, 1f));
            sky.SetVector("_FlashDir", flashDir);
        }

        // The other sessions' real water reflects the clear photo through its own globals (Cliffside's real sea: _RealSkyTex /
        // _RealSkyRot in degrees, a mipmapped copy; Wild Isles' real water and ice: _WildSkyMap / _WildSkyRot in radians). Under a
        // weather deck they must mirror the deck, not the sunny sky: swap them while the weather sky shows, put them back after.
        static Texture clearRefl, clearWild; static RenderTexture wxRefl; static Texture wxReflFrom; static bool swapped;
        static readonly int RealSkyTexId = Shader.PropertyToID("_RealSkyTex"), RealSkyRotId = Shader.PropertyToID("_RealSkyRot"),
            WildSkyMapId = Shader.PropertyToID("_WildSkyMap"), WildSkyRotId = Shader.PropertyToID("_WildSkyRot");
        static void Reflections(Material sky, Texture wxTex, bool on)
        {
            if (!on)
            {
                if (swapped) { if (clearRefl) Shader.SetGlobalTexture(RealSkyTexId, clearRefl); if (clearWild) Shader.SetGlobalTexture(WildSkyMapId, clearWild); swapped = false; }
                return;
            }
            if (!swapped) { clearRefl = Shader.GetGlobalTexture(RealSkyTexId); clearWild = Shader.GetGlobalTexture(WildSkyMapId); swapped = true; }
            if (!wxRefl) { wxRefl = new RenderTexture(1024, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Weather sea sky", useMipMap = true, autoGenerateMips = true, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; wxRefl.Create(); }
            if (wxReflFrom != wxTex) { Graphics.Blit(wxTex, wxRefl); wxReflFrom = wxTex; }
            float rot = sky.GetFloat("_WxRotation");
            Shader.SetGlobalTexture(RealSkyTexId, wxRefl); Shader.SetGlobalFloat(RealSkyRotId, rot);
            Shader.SetGlobalTexture(WildSkyMapId, wxTex); Shader.SetGlobalFloat(WildSkyRotId, rot * Mathf.Deg2Rad);
        }

        static Vector3? BoltDirection(MajesticWeather w)
        {
            var cam = w.Cam; if (!cam) return null;
            var lr = LightningBolts.Main;
            if (!lr || !lr.enabled || lr.positionCount < 2) return null;
            return (lr.GetPosition(0) - cam.transform.position).normalized;
        }
    }

    /// The storm's lightning, as WeatherView draws it (its "Lightning" line), found once per hole.
    public static class LightningBolts
    {
        static LineRenderer main;
        public static LineRenderer Main
        {
            get
            {
                if (main) return main;
                var g = GameObject.Find("Lightning");
                main = g ? g.GetComponent<LineRenderer>() : null;
                return main;
            }
        }
    }
}
