using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): where the drawn land is. The rules' land (and its colliders) stop at the rough;
    /// the scenery beyond is render-only and its meshes are not CPU-readable on device. So once per hole the broad, flat
    /// meshes (ground, rock shelves) are drawn top-down into a float target holding the height of the highest surface and
    /// its kind (turf/ground/rock), read back, and sampled by the understory and beach builders. Water is not drawn: a
    /// point is under water when its ground lies below the water surface over it. Build-time only (a few ms).
    public sealed class WildHeightMap
    {
        public float minX, minZ, res; public int w, h; public float[] y, cls;

        public bool Sample(float x, float z, out float hy, out float c)
        {
            int i = Mathf.FloorToInt((x - minX) / res), j = Mathf.FloorToInt((z - minZ) / res);
            hy = 0; c = 0;
            if (i < 0 || j < 0 || i >= w || j >= h) return false;
            hy = y[j * w + i]; c = cls[j * w + i];
            return hy > -9000;
        }

        public Vector3 Normal(float x, float z)
        {
            if (!Sample(x - res, z, out var a, out _) || !Sample(x + res, z, out var b, out _) || !Sample(x, z - res, out var c, out _) || !Sample(x, z + res, out var d, out _)) return Vector3.up;
            return new Vector3(a - b, 2 * res, c - d).normalized;
        }

        static Material[] mats;
        static Material Mat(int k)
        {
            if (mats == null) { mats = new Material[3]; var sh = Resources.Load<Shader>("Course/Shaders/WildHeight"); float[] c = { 1, .6f, .3f }; for (int i = 0; i < 3; i++) { mats[i] = new Material(sh) { hideFlags = HideFlags.DontSave }; mats[i].SetFloat("_Class", c[i]); } }
            return mats[k];
        }

        public static WildHeightMap Capture(float minX, float maxX, float minZ, float maxZ, float res, Hole hole)
        {
            var sh = Resources.Load<Shader>("Course/Shaders/WildHeight"); if (!sh || !sh.isSupported) return null;
            int W = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / res), 8, 2048), H = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / res), 8, 2048);
            res = Mathf.Max((maxX - minX) / W, (maxZ - minZ) / H);
            var box = new Bounds(new Vector3((minX + maxX) * .5f, 0, (minZ + maxZ) * .5f), new Vector3(maxX - minX, 4000, maxZ - minZ));
            var draw = new List<(Renderer r, int k)>(); var kinds = new Dictionary<string, int>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!m || !m.shader || !r.enabled || !r.gameObject.activeInHierarchy || m.renderQueue >= 2450) continue;
                var sn = m.shader.name;
                if (sn.Contains("Ocean") || sn.Contains("Ice") || sn.Contains("Leaf") || sn.Contains("Foliage") || sn.Contains("Botanical") || sn.Contains("Plants") || sn.Contains("Wild") || sn.Contains("Real") || sn.Contains("Sky") || sn.Contains("Shadow") || sn.Contains("Impostor")) continue;
                var b = r.bounds; if (!b.Intersects(box)) continue;
                if (b.size.y > .45f * Mathf.Max(b.size.x, b.size.z) || Mathf.Max(b.size.x, b.size.z) < 8) continue;   // ground is broad and flat-ish
                int k = sn == "GolfArcade/GolfGround" && !m.IsKeywordEnabled("_GOLF_SAND") ? 0 : sn.Contains("Rock") || sn.Contains("Cliff") || sn.Contains("Basalt") ? 2 : 1;
                draw.Add((r, k)); kinds[sn] = kinds.TryGetValue(sn, out var n0) ? n0 + 1 : 1;
            }
            var camGo = new GameObject("wild height cam") { hideFlags = HideFlags.HideAndDontSave }; var cam = camGo.AddComponent<Camera>(); cam.enabled = false;
            cam.orthographic = true; cam.orthographicSize = (maxZ - minZ) * .5f; cam.aspect = (maxX - minX) / (maxZ - minZ);
            cam.nearClipPlane = 1; cam.farClipPlane = 3000;
            camGo.transform.SetPositionAndRotation(new Vector3((minX + maxX) * .5f, 1500, (minZ + maxZ) * .5f), Quaternion.Euler(90, 0, 0));
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.RGFloat, 24));
            var cmd = new CommandBuffer { name = "wild height" };
            cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(true, true, new Color(-10000, 0, 0, 0));
            cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
            foreach (var (r, k) in draw) for (int s = 0; s < r.sharedMaterials.Length; s++) cmd.DrawRenderer(r, Mat(k), s, 0);
            Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
            var tx = new Texture2D(W, H, TextureFormat.RGFloat, false, true); var was = RenderTexture.active; RenderTexture.active = rt;
            tx.ReadPixels(new Rect(0, 0, W, H), 0, 0); tx.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            var px = tx.GetPixels(); Object.Destroy(tx); Object.Destroy(camGo);
            var hm = new WildHeightMap { minX = minX, minZ = minZ, res = res, w = W, h = H, y = new float[W * H], cls = new float[W * H] };
            for (int i = 0; i < px.Length; i++) { hm.y[i] = px[i].r; hm.cls[i] = px[i].g; }
            // the target may come back upside down on some graphics APIs: check against the ground colliders and flip if so
            int ok = 0, okFlip = 0, tested = 0;
            var rng = new System.Random(7);
            for (int t = 0; t < 400 && tested < 60; t++)
            {
                float x = minX + (float)rng.NextDouble() * (maxX - minX), z = minZ + (float)rng.NextDouble() * (maxZ - minZ);
                if (!Physics.Raycast(new Vector3(x, 1400, z), Vector3.down, out var hit, 2800, ~GolfSolidProps.Mask, QueryTriggerInteraction.Ignore)) continue;
                tested++;
                int i = Mathf.FloorToInt((x - minX) / res), j = Mathf.FloorToInt((z - minZ) / res); if (i < 0 || j < 0 || i >= W || j >= H) continue;
                if (Mathf.Abs(hm.y[j * W + i] - hit.point.y) < .6f) ok++;
                if (Mathf.Abs(hm.y[(H - 1 - j) * W + i] - hit.point.y) < .6f) okFlip++;
            }
            if (okFlip > ok)
            {
                for (int j = 0; j < H / 2; j++) for (int i = 0; i < W; i++) { int a = j * W + i, b = (H - 1 - j) * W + i; (hm.y[a], hm.y[b]) = (hm.y[b], hm.y[a]); (hm.cls[a], hm.cls[b]) = (hm.cls[b], hm.cls[a]); }
            }
            var sb = new System.Text.StringBuilder(); foreach (var kv in kinds) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            Debug.Log($"[WildHeight] hole {hole?.Number}: {W}x{H} at {res:F2} yd, {draw.Count} ground meshes ({sb}), check {Mathf.Max(ok, okFlip)}/{tested}{(okFlip > ok ? " (flipped)" : "")}");
            return hm;
        }
    }
}
