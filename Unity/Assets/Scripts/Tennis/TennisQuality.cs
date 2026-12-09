using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ShadowQuality = UnityEngine.ShadowQuality;
using ShadowResolution = UnityEngine.ShadowResolution;

namespace GolfArcade.Tennis
{
    /// Rendering settings chosen per phone.
    ///
    /// The project's iPhone default was the "Medium" level: no anti-aliasing and hard,
    /// lowest-resolution shadows. In motion, unsmoothed edges crawl from frame to frame,
    /// which reads as flicker -- a smoothness problem as much as a looks one. Every phone in
    /// the target range (iPhone 15 to 18) has an A16 or newer GPU, and MSAA on Apple's tiled
    /// GPUs resolves on-chip, so it is cheap there.
    ///
    /// Tiers come from the hardware model identifier, which is stable and cannot be spoofed
    /// by a setting: iPhone15,x is A16 (iPhone 14 Pro / 15), iPhone16,x A17 Pro (15 Pro),
    /// iPhone17,x A18 (16 family), iPhone18,x A19 (17 family).
    public static class TennisQuality
    {
        public enum Tier { Low, Standard, High }
        public static Tier Current { get; private set; } = Tier.High;

        /// 11-26: by chip (GolfArcade.Game.PhoneClass), from what the iPhone 17 Pro Max measured: the full effects only on a GPU with at
        /// least 70 % of the A19 Pro's (16 Pro, 17, Air, 17 Pro), Standard from half (15 Pro, 16, 15, 14 Pro), Low below.
        public static Tier ForModel(string model) => GolfArcade.Game.PhoneClass.Tier(GolfArcade.Game.PhoneClass.ForModel(model));

        public struct Settings
        {
            public int Msaa, PixelLights;
            public ShadowQuality Shadows;
            public ShadowResolution ShadowResolution;
            public float ShadowDistance;
            public int ShadowCascades;
        }

        public static Settings For(Tier tier) => tier switch
        {
            Tier.High => new Settings { Msaa = 4, PixelLights = 2, Shadows = ShadowQuality.All, ShadowResolution = ShadowResolution.VeryHigh, ShadowDistance = 60, ShadowCascades = 1 },
            Tier.Standard => new Settings { Msaa = 4, PixelLights = 1, Shadows = ShadowQuality.All, ShadowResolution = ShadowResolution.High, ShadowDistance = 38, ShadowCascades = 1 },
            _ => new Settings { Msaa = 2, PixelLights = 1, Shadows = ShadowQuality.HardOnly, ShadowResolution = ShadowResolution.Medium, ShadowDistance = 32, ShadowCascades = 1 },
        };

        /// The player's Graphics preset (GameGraphics) on the phone's own screen: the Editor, stand-alone scenes and tests.
        public static void Apply() => GolfArcade.Game.GameGraphics.Apply(false);

        /// The 3D's drawing size on the phone's own screen: the Graphics preset's lines across the short side (1080 at High and Ultra, not
        /// the panel's 1179 to 1320), scaled up under the interface, which stays at the panel's own sharpness. A TV is drawn at the preset's
        /// size by TVLink (render scale 1 there).
        public static void FitScreen(bool external)
        {
            var urp = Pipeline; if (!urp) return;
            int panel = Mathf.Min(Screen.width, Screen.height);
            float scale = external ? 1f : GolfArcade.Game.GameGraphics.PhoneRenderScale(GolfArcade.Game.GameGraphics.Quality, panel);
            urp.renderScale = Mathf.Clamp(scale * GolfArcade.Game.LoadTest.GpuScale, .1f, 2f);
        }

        static UniversalRenderPipelineAsset live;

        /// Under URP the pipeline asset owns MSAA, shadows and render scale. Each session
        /// works on its own copy so preset changes never edit the asset on disk.
        public static UniversalRenderPipelineAsset Pipeline
        {
            get
            {
                if (live) return live;
                // In the editor, reassigning the pipeline writes into the project's settings;
                // the editor always runs the asset as authored (the High tier) instead.
                if (Application.isEditor) return null;
                var shared = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (!shared) return null;
                live = Object.Instantiate(shared); live.name = shared.name + " (session)";
                GraphicsSettings.defaultRenderPipeline = live;
                QualitySettings.renderPipeline = live;
                return live;
            }
        }

        public static void Apply(Tier tier)
        {
            Current = tier; GolfArcade.Bowling.BowlingLaneMirror.Divisor = 2; GolfArcade.Bowling.BowlingLaneMirror.Enabled = true;
            var s = For(tier);
            QualitySettings.antiAliasing = s.Msaa;
            QualitySettings.pixelLightCount = s.PixelLights;
            QualitySettings.shadows = s.Shadows;
            QualitySettings.shadowResolution = s.ShadowResolution;
            QualitySettings.shadowDistance = s.ShadowDistance;
            QualitySettings.shadowCascades = s.ShadowCascades;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            QualitySettings.lodBias = tier == Tier.Low ? .8f : 1.2f;
            QualitySettings.skinWeights = SkinWeights.FourBones;
            QualitySettings.globalTextureMipmapLimit = 0;
            var urp = Pipeline;
            if (urp)
            {
                urp.msaaSampleCount = s.Msaa;
                urp.shadowDistance = s.ShadowDistance;
                urp.shadowCascadeCount = s.ShadowCascades;
                urp.mainLightShadowmapResolution = s.ShadowResolution switch
                { ShadowResolution.VeryHigh => 4096, ShadowResolution.High => 2048, ShadowResolution.Medium => 1024, _ => 512 };
                urp.supportsHDR = true; // Tone mapping stays active; Low drops bloom and AO.
                urp.renderScale = 1f;
            }
            SetAmbientOcclusion(tier == Tier.High);
        }

        /// Golf's camera flies the length of a hole: sun shadows cover all of it, so no shadow edge fades
        /// in ahead of the camera as it travels; cascades keep the tee and the ball sharp. Off puts
        /// the tier's own shadows back (the plaza and tennis). In the editor the pipeline asset is the
        /// project's own, so it is only touched for review captures (GOLF_EDITOR_LONG_SHADOWS=1).
        public static void SetGolfShadows(bool on)
        {
            var urp = Pipeline;
            if (!urp && Application.isEditor && System.Environment.GetEnvironmentVariable("GOLF_EDITOR_LONG_SHADOWS") == "1")
                urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (!urp) return;
            var s = For(Current);
            if (!on) { urp.shadowDistance = s.ShadowDistance; urp.shadowCascadeCount = s.ShadowCascades; return; }
            urp.shadowDistance = GolfShadowDistance;
            // (12-07: two cascades on every tier. Four kept the address shadow a touch sharper but drew every shadow caster four times a
            // frame; golf was the one sport behind 60 fps (58.9 against 64) with ~9x the frames over 50 ms of tennis and bowling)
            urp.shadowCascadeCount = 2;
            urp.cascade2Split = .18f;
            urp.cascade4Split = new Vector3(.05f, .14f, .38f);
        }
        /// 12-07: was 320 / 260 / 180 m. Past ~200 m a shadow is a few pixels from the tee or the flight camera; each metre cut is casters
        /// (trees, cliffs, the gallery) the shadow pass no longer draws. A shadow edge can now show far down a long hole: check the
        /// flyover and the drive (IntroReviewFilm) before cutting further.
        public static float GolfShadowDistance => Current == Tier.High ? 240 : Current == Tier.Standard ? 200 : 150;

        /// Screen-space AO is the most expensive effect; only the High tier keeps it.
        static void SetAmbientOcclusion(bool on)
        {
            var data = Resources.Load<UniversalRendererData>("Tennis/Rendering/TennisURP_Renderer");
            if (!data) return;
            foreach (var feature in data.rendererFeatures)
                if (feature is ScreenSpaceAmbientOcclusion && feature.isActive != on && !Application.isEditor) feature.SetActive(on);
        }
    }
}
