using UnityEngine;

namespace GolfArcade.Tennis
{
    /// First use of a shader or particle material compiles its pipeline state, which on
    /// Metal is a visible hitch -- traditionally on the first serve or the first contact.
    /// This renders everything that will appear during play once, into an offscreen target
    /// with the same format and sample count as the real one, while the scene is loading.
    public static class TennisWarmup
    {
        public static void Run(Camera gameplay, TennisFx fx)
        {
            if (!gameplay) return;
            var go = new GameObject("Shader warm-up camera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(gameplay);
            cam.enabled = false;
            var target = new RenderTexture(64, 64, 24, gameplay.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
            { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing), name = "Warm-up target" };
            cam.targetTexture = target;
            // Fire each effect once in front of the warm-up camera, then render.
            Vector3 at = cam.transform.position + cam.transform.forward * 3;
            if (fx)
            {
                fx.Contact(at, Timing.Perfect, true);
                fx.Bounce(at, Vector3.forward * 10, Color.gray);
            }
            cam.Render();
            if (fx) fx.Clear();
            cam.targetTexture = null;
            target.Release(); Object.Destroy(target); Object.Destroy(go);
        }
    }
}
