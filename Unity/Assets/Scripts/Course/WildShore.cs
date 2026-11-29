using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 pass 2 (11-24): a beach where each island meets the sea (the hole's Shore and Islets polygons).
    /// The turf ran mown to the waterline, so the sea read as a painted floor. Out of play (beyond the inner half of the
    /// rough, off tees and greens) a strip 4-8 yd wide is laid over the ground along the shore (WildBeach): pale coral sand
    /// on 14 and 19, grey shingle on 17, red sand on 18; wet and darker toward the water, with a thin wash line. 20's
    /// canals keep their reeds (WildUnderstory). Visual only: the lie is unchanged. GOLF_WILD_SHORE=0 off.
    public sealed class WildShore : MonoBehaviour
    {
        public Hole hole; int wait; bool built; readonly List<Object> owned = new();

        public static void Attach(GameObject model, Hole hole)
        {
            if (!WildIslesRealism.Enabled || hole == null || hole.Number == 20 || System.Environment.GetEnvironmentVariable("GOLF_WILD_SHORE") == "0") return;
            var s = model.GetComponent<WildShore>() ?? model.AddComponent<WildShore>(); s.hole = hole;
        }

        void LateUpdate() { if (built || ++wait < 4) return; built = true; Build(); }

        void Build()
        {
            var polys = new List<CoursePoint[]>(); if (hole.Shore != null && hole.Shore.Length > 2) polys.Add(hole.Shore); foreach (var p in hole.Islets) if (p != null && p.Length > 2) polys.Add(p);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var tri = new List<int>();
            float play = (float)(hole.FairwayWidth / 2 + hole.RoughWidth * .5);
            var waters = WildUnderstory.WaterSurfaces();
            // the drawn land (its colliders stop at the rough): a top-down height capture over the hole and its shores
            float bx0 = float.MaxValue, bx1 = float.MinValue, bz0 = float.MaxValue, bz1 = float.MinValue;
            foreach (var poly in polys) foreach (var q in poly) { bx0 = Mathf.Min(bx0, (float)q.X); bx1 = Mathf.Max(bx1, (float)q.X); bz0 = Mathf.Min(bz0, (float)q.D); bz1 = Mathf.Max(bz1, (float)q.D); }
            var hm = polys.Count > 0 ? WildHeightMap.Capture(bx0 - 80, bx1 + 80, bz0 - 80, bz1 + 80, .5f, hole) : null;
            var temp = hm == null ? WildUnderstory.TempGround() : new List<Collider>();
            int strips = 0, pts = 0;
            foreach (var poly in polys)
            {
                // walk the outline at an even spacing
                var walk = new List<Vector2>();
                for (int i = 0; i < poly.Length; i++)
                {
                    var a = new Vector2((float)poly[i].X, (float)poly[i].D); var b = new Vector2((float)poly[(i + 1) % poly.Length].X, (float)poly[(i + 1) % poly.Length].D);
                    int k = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 1.6f));
                    for (int j = 0; j < k; j++) walk.Add(Vector2.Lerp(a, b, j / (float)k));
                }
                int n = walk.Count; if (n < 3) continue;
                int prevRow = -1; float along = 0; var prevP = Vector2.zero;
                for (int i = 0; i <= n; i++)
                {
                    var p = walk[i % n]; var t = walk[(i + 1) % n] - walk[(i + n - 1) % n]; if (t.sqrMagnitude < 1e-6f) continue; t.Normalize();
                    var inward = new Vector2(-t.y, t.x);
                    if (!hole.OnLand(new CoursePoint(p.x + inward.x * 3, p.y + inward.y * 3))) inward = -inward;
                    // the real waterline: the rules' shore stops at the rough; the drawn land runs on to the water
                    bool wet = false;
                    for (float s = -4; s < 70; s += 1) { var at = p - inward * s; if (WildUnderstory.Underwater(waters, at.x, at.y, hm)) { p = at; wet = true; break; } }
                    if (!wet) { prevRow = -1; continue; }
                    var cp = new CoursePoint(p.x, p.y);
                    bool ok = hole.DistanceFromCenterline(new CoursePoint(p.x + inward.x * 3, p.y + inward.y * 3)) > play
                              && cp.DistanceTo(hole.GreenCenter) > hole.GreenRadius + hole.FringeWidth + 6 && cp.DistanceTo(hole.Tee) > 12
                              && !WildUnderstory.Underwater(waters, p.x + inward.x * 3, p.y + inward.y * 3, hm);
                    if (!ok) { prevRow = -1; continue; }
                    if (prevRow >= 0 && (p - prevP).magnitude > 5) prevRow = -1;   // the waterline jumped: start a new strip
                    if (i > 0) along += 1.6f;
                    float width = 4f + 4f * Mathf.PerlinNoise(p.x * .05f, p.y * .05f);
                    int row = v.Count;
                    // 0: inland edge, .35, .7, .86, 1 at the waterline, then 1.5 yd out under the water
                    float[] ys = { 0, .35f, .7f, .86f, 1f, 1.15f };
                    foreach (var y in ys)
                    {
                        float off = y <= 1 ? (1 - y) * width : -(y - 1) / .15f * 1.5f;
                        var q = p + inward * off;
                        float gy = hm != null && hm.Sample(q.x, q.y, out var hy, out _) ? hy : (float)HoleView.GroundHeight(new CoursePoint(q.x, q.y));
                        v.Add(new Vector3(q.x, gy + .03f, q.y)); uv.Add(new Vector2(along, Mathf.Min(y, 1))); c.Add(new Color(1, 1, 1, 1));
                    }
                    if (prevRow >= 0)
                        for (int k = 0; k < ys.Length - 1; k++) { int a0 = prevRow + k, a1 = a0 + 1, b0 = row + k, b1 = b0 + 1; tri.Add(a0); tri.Add(b0); tri.Add(a1); tri.Add(a1); tri.Add(b0); tri.Add(b1); }
                    else strips++;
                    prevRow = row; prevP = p; pts++;
                }
            }
            WildUnderstory.DropTempGround(temp);
            if (tri.Count == 0) { Debug.Log($"[WildShore] hole {hole.Number}: no shore out of play"); return; }
            var mesh = new Mesh { name = "Wild beach", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds(); owned.Add(mesh);
            var mat = new Material(Resources.Load<Shader>("Course/Shaders/WildBeach")) { name = "Wild beach" }; owned.Add(mat);
            var sand = Resources.Load<Texture2D>("MapPolish/DesertSand_C"); if (sand) mat.SetTexture("_SandMap", sand);
            var mean = new Vector3(.2183f, .1012f, .0609f);   // DesertSand (red_sand) linear mean
            var target = hole.Number == 17 ? new Vector3(.15f, .145f, .14f) : hole.Number == 18 ? new Vector3(.30f, .17f, .10f) : new Vector3(.42f, .355f, .26f);
            mat.SetColor("_SandTint", new Color(target.x / mean.x, target.y / mean.y, target.z / mean.z).gamma);
            mat.SetFloat("_Tile", 4);
            var go = new GameObject("Wild beach"); go.transform.SetParent(transform, true); owned.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
            Debug.Log($"[WildShore] hole {hole.Number}: {strips} beach strips, {pts} shore points, {tri.Count / 3} triangles");
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
