using UnityEngine;
using GolfArcade.Course;

namespace GolfArcade.Game
{
    public sealed partial class GolfGame
    {
        /// 12-02 (Adnan on the phone build: "when i was in the magma maps the game lagged an insane amount"). The phone's hang log
        /// showed the main thread stuck in GfxDeviceClient::CreateGpuProgram: Metal compiling each world shader the first time it drew.
        /// That cost 2.4 s right after the hole appeared and 1.7 s mid-hole, when the camera turned onto lava and backdrop it had not
        /// drawn yet. The Magma Open has its own lava, rock and backdrop materials, and a fresh install has no shader cache.
        ///
        /// This draws the hole once, offscreen, while the loading cover is still up:
        ///  - all round the golfer (six 90° views);
        ///  - from the aerial view's height, looking down the hole;
        ///  - from above the green, looking back down the hole.
        /// The gameplay camera's own settings (renderer, HDR, MSAA) are used, so those programs are the ones play needs.
        public void WarmShaders()
        {
            var source = GameplayCamera;
            if (!source || hole == null) return;
            var go = new GameObject("Golf shader warm-up camera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(source);
            cam.enabled = false;
            cam.fieldOfView = 90; cam.aspect = 1;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 4000);
            var target = new RenderTexture(128, 128, 24, source.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
            { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing), name = "Golf warm-up target" };
            cam.targetTexture = target;
            var t0 = Time.realtimeSinceStartup;
            int views = 0;
            try
            {
                var tee = HoleView.ToWorld(hole.Tee); var pin = HoleView.ToWorld(hole.Pin);
                var eye = source.transform.position;
                var down = pin - tee; down.y = 0;
                if (down.sqrMagnitude < 1) down = Vector3.forward;
                down.Normalize();
                // all round the golfer
                foreach (var dir in new[] { down, -down, Vector3.Cross(Vector3.up, down), -Vector3.Cross(Vector3.up, down) })
                    Render(cam, eye, Quaternion.LookRotation(dir, Vector3.up), ref views);
                Render(cam, eye, Quaternion.LookRotation(Vector3.up, -down), ref views);
                Render(cam, eye, Quaternion.LookRotation(Vector3.down, down), ref views);
                // the aerial view and the ball's flight: high over the tee looking down the hole, then over the green looking back
                float length = Vector3.Distance(tee, pin);
                Render(cam, tee + Vector3.up * Mathf.Max(40, length * 0.35f) - down * 20, Quaternion.LookRotation(down + Vector3.down * 0.6f), ref views);
                Render(cam, Vector3.Lerp(tee, pin, 0.5f) + Vector3.up * Mathf.Max(60, length * 0.5f), Quaternion.LookRotation(Vector3.down, down), ref views);
                Render(cam, pin + Vector3.up * 25 + down * 30, Quaternion.LookRotation(-down + Vector3.down * 0.5f), ref views);
            }
            catch (System.Exception e) { Debug.LogWarning("[GolfWarmup] " + e.Message); }
            finally
            {
                cam.targetTexture = null; target.Release(); Object.Destroy(target); Object.Destroy(go);
            }
            Debug.Log($"[GolfWarmup] {views} views in {(Time.realtimeSinceStartup - t0) * 1000:0} ms");
        }

        static void Render(Camera cam, Vector3 at, Quaternion facing, ref int views)
        {
            cam.transform.SetPositionAndRotation(at, facing);
            cam.Render();
            views++;
        }
    }
}
