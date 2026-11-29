using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): review stills of a Wild Isles hole at every distance the player sees it,
    /// through the game camera's own settings (post-processing, AA, culling). GOLF_WILD_REVIEW=<dir> writes
    /// <dir>/hNN/<shot>.jpg once the hole has settled (palms, backdrop and the realism sweep built). Editor/film use only.
    public sealed class WildReview : MonoBehaviour
    {
        public Hole hole; public string dir; int frame; float t0; bool done;

        public static void Attach(GameObject model, Hole hole)
        {
            var d = System.Environment.GetEnvironmentVariable("GOLF_WILD_REVIEW");
            if (string.IsNullOrEmpty(d) || hole == null) return;
            var r = model.GetComponent<WildReview>() ?? model.AddComponent<WildReview>();
            r.hole = hole; r.dir = System.IO.Path.Combine(d, "h" + hole.Number.ToString("00")); r.t0 = Time.realtimeSinceStartup;
        }

        void LateUpdate()
        {
            if (done || ++frame < 150 || Time.realtimeSinceStartup - t0 < 7f) return;
            done = true;
            System.IO.Directory.CreateDirectory(dir);
            var src = Camera.main;
            var cam = new GameObject("wild review cam").AddComponent<Camera>(); cam.enabled = false;
            if (src) { cam.CopyFrom(src); var ud = cam.GetUniversalAdditionalCameraData(); var sc = src.GetUniversalAdditionalCameraData(); ud.renderPostProcessing = sc.renderPostProcessing; ud.antialiasing = sc.antialiasing; ud.volumeLayerMask = sc.volumeLayerMask; ud.renderShadows = sc.renderShadows; }
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 6000);
            int W = 1280, H = 720;
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov;
                var rt = RenderTexture.GetTemporary(W, H, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var tx = new Texture2D(W, H, TextureFormat.RGB24, false); var was = RenderTexture.active; RenderTexture.active = rt; tx.ReadPixels(new Rect(0, 0, W, H), 0, 0); tx.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tx.EncodeToJPG(88)); Destroy(tx);
                if (name == "01_tee" || name == "03_flight" || name == "04_approach" || name == "09_green" || name == "07_edge_right") Perf(cam, name, hole.Number);
            }
            if (src) Perf(src, "game camera", hole.Number);
            var cl = hole.Centerline; var tee = hole.Tee; var pin = hole.Pin;
            // on and around the tee the ground is the mound's top (GolfTeeMound), not the ground under it
            Vector3 G(CoursePoint p, double h = 0) { var g = HoleView.ToWorld(p, 0); if (p.DistanceTo(tee) < 10 && GolfTeeMound.TopCentre is Vector3 top) g.y = Mathf.Max(g.y, top.y); g.y += (float)h; return g; }
            CoursePoint Along(double yds)   // the point that far along the centreline from the tee
            {
                double left = yds;
                for (int i = 1; i < cl.Length; i++) { double s = cl[i - 1].DistanceTo(cl[i]); if (left <= s) { double f = left / s; return new CoursePoint(cl[i - 1].X + (cl[i].X - cl[i - 1].X) * f, cl[i - 1].D + (cl[i].D - cl[i - 1].D) * f); } left -= s; }
                return cl[^1];
            }
            CoursePoint Back(CoursePoint from, CoursePoint toward, double yds) { double dx = toward.X - from.X, dd = toward.D - from.D, l = System.Math.Max(1e-3, System.Math.Sqrt(dx * dx + dd * dd)); return new CoursePoint(from.X + dx / l * yds, from.D + dd / l * yds); }
            double len = hole.Length;
            var down = Along(System.Math.Min(160, len * .55));
            // tee: the player's view down the hole, and the ground at the player's feet
            Shot("01_tee", G(Back(tee, down, -7), 2.6), G(down, 2), 50);
            Shot("02_tee_ground", G(tee, 1.7), G(Back(tee, down, 5), 0), 55);
            // flight: chase height over the first half
            var mid = Along(len * .45);
            Shot("03_flight", G(Back(mid, pin, -40), 26), G(pin, 0), 50);
            // approach from 110 out, and the lie
            var app = len > 130 ? Along(len - 110) : Along(len * .4);
            Shot("04_approach", G(app, 2.2), G(pin, 1), 45);
            Shot("05_lie", G(app, 1.3), G(Back(app, pin, 3.5), 0), 60);
            // rough and jungle edges: from the fairway midline look out to each side
            var a = Along(len * .6); var b = Along(len * .6 + 5); double sx = -(b.D - a.D), sd = b.X - a.X; double sl = System.Math.Sqrt(sx * sx + sd * sd); sx /= sl; sd /= sl;
            double side = hole.FairwayWidth * .5 + 6;
            var leftPt = new CoursePoint(a.X - sx * side, a.D - sd * side); var rightPt = new CoursePoint(a.X + sx * side, a.D + sd * side);
            Shot("06_edge_left", G(a, 2), G(new CoursePoint(a.X - sx * 50, a.D - sd * 50), 4), 55);
            Shot("07_edge_right", G(a, 2), G(new CoursePoint(a.X + sx * 50, a.D + sd * 50), 4), 55);
            Shot("08_rough_left", G(leftPt, 1.4), G(new CoursePoint(leftPt.X - sx * 4, leftPt.D - sd * 4), 0), 60);
            // green: putting view and looking back out from the pin
            Shot("09_green", G(Back(pin, app, 8), 1.6), G(pin, 0), 50);
            Shot("10_green_back", G(pin, 1.8), G(Back(pin, app, 60), 1), 60);
            // shore: the nearest shore point to the green, from a little inland
            if (hole.Shore != null && hole.Shore.Length > 2)
            {
                CoursePoint best = hole.Shore[0]; double bd = 1e9;
                foreach (var s in hole.Shore) { double d = s.DistanceTo(pin); if (d < bd) { bd = d; best = s; } }
                var inland = Back(best, pin, 22);
                var sea = Back(best, pin, -30);
                Shot("11_shore", G(inland, 2.5), new Vector3((float)sea.X, (float)HoleView.GroundHeight(best) - 1f, (float)sea.D), 55);
            }
            // falls on the course itself (not the far island): the nearest renderer that reads as a waterfall
            Renderer fall = null; float fd = 600;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var n = r.name.ToLowerInvariant(); var m = r.sharedMaterial ? r.sharedMaterial.name.ToLowerInvariant() : "";
                if (!(n.Contains("fall") || m.Contains("fall")) || n.Contains("wild island") || m.Contains("wild island")) continue;
                float d = Vector3.Distance(r.bounds.center, G(pin)); if (d < fd) { fd = d; fall = r; }
            }
            if (fall)
            {
                var c = fall.bounds.center; var toward = G(pin) - c; toward.y = 0; toward = toward.normalized;
                float sz = Mathf.Max(fall.bounds.size.y, 8);
                Shot("12_falls", c + toward * sz * 2.2f + Vector3.up * sz * .1f, c, 50);
                Debug.Log($"[WildReview] falls '{fall.name}' ({fall.sharedMaterial?.name}) at {c}");
            }
            // the horizon both ways from the tee, and back behind the player
            Shot("13_far_left", G(tee, 3), G(Back(tee, leftPt, 400), 20), 60);
            Shot("14_far_right", G(tee, 3), G(Back(tee, rightPt, 400), 20), 60);
            Shot("15_behind", G(Back(tee, down, 4), 3), G(Back(tee, down, -300), 10), 60);
            Destroy(cam.gameObject);
            Debug.Log("[WildReview] stills in " + dir);
        }

        /// What a camera draws: triangles of the renderers in its frustum, with each LOD group's level picked the way Unity
        /// picks it (screen-relative height x LOD bias). Split by layer, so before/after budgets compare. Editor numbers.
        public static void Perf(Camera cam, string tag, int hole)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var inLod = new Dictionary<Renderer, bool>(); var lod0 = new HashSet<Renderer>();
            foreach (var lg in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!lg.enabled) continue;
                var lods = lg.GetLODs(); var t = lg.transform;
                float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Max(Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z)));
                float d = Vector3.Distance(cam.transform.position, t.TransformPoint(lg.localReferencePoint));
                float rel = cam.orthographic ? 1 : lg.size * scale / (2 * Mathf.Max(d, .01f) * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
                int active = -1; for (int i = 0; i < lods.Length; i++) if (rel >= lods[i].screenRelativeTransitionHeight) { active = i; break; }
                for (int i = 0; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r) { inLod[r] = (inLod.TryGetValue(r, out var on) && on) || i == active; if (i == 0) lod0.Add(r); }
            }
            var by = new Dictionary<string, long>(); long all = 0, allLod0 = 0; int count = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                long tris = 0; for (int s0 = 0; s0 < mf.sharedMesh.subMeshCount; s0++) tris += (long)mf.sharedMesh.GetIndexCount(s0) / 3;
                bool grouped = inLod.TryGetValue(r, out var on);
                string n = r.name;
                bool wild = n.StartsWith("Wild") || n.StartsWith("RESORT_LEAF_CARDS");
                if (wild ? (!grouped || lod0.Contains(r)) : (!grouped || on)) allLod0 += tris;   // this pass's layers at full detail, the course as drawn
                if (grouped && !on) continue;
                string k = n.StartsWith("Wild understory") ? "understory" : n.StartsWith("Wild canopy") ? "canopy+" : n.StartsWith("RESORT_LEAF_CARDS") ? "leafcards" : n.StartsWith("Wild palm") || n.StartsWith("Wild spruce") || n.StartsWith("Wild saguaro") ? "palms" :
                           n.StartsWith("Wild contact") ? "contact" : n.StartsWith("Wild spires") ? "spires" : n.StartsWith("Wild island") ? "island" : n.StartsWith("Wild") ? "wild other" : "course";
                by[k] = (by.TryGetValue(k, out var v0) ? v0 : 0) + tris; all += tris; count++;
            }
            var sb = new System.Text.StringBuilder(); foreach (var kv in by) sb.Append($" {kv.Key} {kv.Value / 1000f:F0}k;");
            Debug.Log($"[WildPerf] h{hole} {tag}: {all / 1000f:F0}k triangles drawn ({allLod0 / 1000f:F0}k if every LOD group drew its full level), {count} renderers |{sb}");
        }
    }
}
