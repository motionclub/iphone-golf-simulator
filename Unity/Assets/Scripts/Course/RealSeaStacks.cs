using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish 11-24 (cliffside session): real limestone sea stacks and arches in place of the smooth toy rocks round
    /// the Cliffside holes (the tan cones, the needle spires and the doughnut arch). Each is rebuilt in code at the old
    /// one's footprint and height, as real coastal stacks are: bedded limestone stepping in and out (hard beds proud as
    /// ledges, soft beds undercut), an irregular eroded plan, a notch where the waves cut the foot, a skirt of fallen
    /// blocks, and a tufted grass top on the broad ones. The arch is a bedded span on two legs. Surfaces: the hole's
    /// limestone scan (the same material as its cliffs, CliffsideRealism.Rock), the cap the hole's rough turf.
    /// GOLF_REAL_STACKS=0 keeps the old rocks.
    public static class RealSeaStacks
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_REAL_STACKS") != "0";
        static Material rock, cap;
        static readonly List<Mesh> owned = new();

        static float Hash(int x, int y, int s) { unchecked { int h = x * 374761393 + y * 668265263 + s * 1442695041; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float N3(Vector3 p, int s)
        {
            // smooth value noise in 3D (cheap: two 2D lattices blended along y)
            int iy = Mathf.FloorToInt(p.y); float fy = p.y - iy; fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(N2(p.x, p.z, iy + s * 131), N2(p.x, p.z, iy + 1 + s * 131), fy);
        }
        static float N2(float x, float z, int s)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z); float fx = x - ix, fz = z - iz; fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iz, s), Hash(ix + 1, iz, s), fx), Mathf.Lerp(Hash(ix, iz + 1, s), Hash(ix + 1, iz + 1, s), fx), fz);
        }
        static float Fbm(Vector3 p, int s) { float a = .5f, t = 0; for (int o = 0; o < 4; o++) { t += a * N3(p, s + o); p *= 2.03f; a *= .5f; } return t; }

        public static void Materials(Material rockMaterial, Material capMaterial) { if (rockMaterial) rock = rockMaterial; if (capMaterial) cap = capMaterial; }
        public static bool Ready => rock;
        public static void Reset() { foreach (var m in owned) if (m) Object.Destroy(m); owned.Clear(); rock = null; cap = null; }

        /// A stack standing on `foot` (the sea or the ground) `height` tall with a base radius `radius`; `slender` 0 = a broad
        /// flat-topped stack, 1 = a tapering needle. Returns the object.
        public static GameObject Stack(Transform parent, Vector3 foot, float radius, float height, float slender, int seed, bool grassTop, bool blocks = true)
        {
            const int A = 44; int L = Mathf.Clamp(Mathf.RoundToInt(height / .9f), 18, 80);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var ti = new List<int>(); var ci = new List<int>();
            float bed = Mathf.Lerp(2.2f, 3.4f, Hash(seed, 1, 7)) * Mathf.Clamp(height / 30f, .6f, 1.6f);   // bed thickness (yd)
            float bottom = -3f;   // under the sea surface
            var lean = new Vector2(Hash(seed, 2, 1) - .5f, Hash(seed, 3, 1) - .5f) * (.12f + .18f * slender);
            float tiltAng = Hash(seed, 4, 1) * Mathf.PI * 2, tiltK = Mathf.Lerp(.05f, .22f, slender);   // a top broken off on a slant
            var rings = new Vector3[L + 1, A];
            for (int k = 0; k <= L; k++)
            {
                float t = k / (float)L, y = Mathf.Lerp(bottom, height, t), th = Mathf.Clamp01(y / height);
                // taper: broad stacks keep their width to near the top, needles taper all the way
                float taper = Mathf.Lerp(1 - .28f * Mathf.Pow(th, 2.2f), 1 - .70f * Mathf.Pow(th, 1.3f), slender);
                // beds: hard (proud) / soft (undercut) by bed index; each bed's face set by noise
                float bi = y / bed; int bix = Mathf.FloorToInt(bi); float bf = bi - bix;
                bool hard = Hash(bix, seed, 3) > .42f;
                float bedR = hard ? 1.0f + .05f * Hash(bix, seed, 5) : .90f + .04f * Hash(bix, seed, 6);
                float ledge = Mathf.SmoothStep(0, .12f, bf) * Mathf.SmoothStep(0, .12f, 1 - bf);   // round the bed edges a little
                bedR = Mathf.Lerp(.95f, bedR, .55f + .45f * ledge);
                // the wave notch just above the sea and the flared wet foot below it
                float notch = 1 - .16f * Mathf.Exp(-Mathf.Pow((y - 1.2f) / 1.3f, 2));
                float footFlare = y < 0 ? 1 + (-y) * .05f : 1;
                for (int a = 0; a < A; a++)
                {
                    float ang = a / (float)A * Mathf.PI * 2; var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    // eroded plan: a few big lobes + gullies, changing slowly with height
                    var q = new Vector3(dir.x * 1.6f, y / Mathf.Max(6f, height * .35f), dir.z * 1.6f);
                    float plan = Mathf.Lerp(.72f, .55f, slender) + Mathf.Lerp(.55f, .9f, slender) * Fbm(q + new Vector3(seed * 3.1f, 0, seed * 1.7f), seed);
                    float gully = 1 - .14f * Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * (3 + seed % 3) + Fbm(q * 2, seed + 9) * 3)), 6);
                    float r = radius * taper * bedR * notch * footFlare * plan * gully;
                    r *= 1 + (Fbm(new Vector3(dir.x * 6, y * .9f, dir.z * 6), seed + 5) - .5f) * .16f;   // blocky small-scale relief
                    float yTop = height * (1 - tiltK * (1 + Mathf.Cos(ang - tiltAng)) * .5f - .06f * slender * Fbm(dir * 3 + Vector3.up * seed, seed + 2));
                    float yy = Mathf.Min(y, yTop);
                    if (y > yTop) r *= Mathf.Lerp(1, .82f, Mathf.Clamp01((y - yTop) / (height * .1f)));   // the broken edge rounds over
                    rings[k, a] = new Vector3(dir.x * r + lean.x * yy, yy, dir.z * r + lean.y * yy);
                }
            }
            for (int k = 0; k <= L; k++)
                for (int a = 0; a < A; a++) { v.Add(rings[k, a]); uv.Add(new Vector2(a / (float)A, k / (float)L)); }
            for (int k = 0; k < L; k++)
                for (int a = 0; a < A; a++)
                {
                    int a1 = (a + 1) % A, i00 = k * A + a, i10 = k * A + a1, i01 = (k + 1) * A + a, i11 = (k + 1) * A + a1;
                    ti.Add(i00); ti.Add(i01); ti.Add(i10); ti.Add(i10); ti.Add(i01); ti.Add(i11);
                }
            // top: a domed cap (turf on broad stacks, bare rock on needles)
            var topC = Vector3.zero; for (int a = 0; a < A; a++) topC += rings[L, a]; topC /= A;
            float topR = 0; for (int a = 0; a < A; a++) topR = Mathf.Max(topR, (rings[L, a] - topC).magnitude);
            int c0 = v.Count; v.Add(topC + Vector3.up * Mathf.Min(topR * .25f, 1.4f)); uv.Add(new Vector2(.5f, 1));
            var capList = grassTop && slender < .5f ? ci : ti;
            for (int a = 0; a < A; a++) { int a1 = (a + 1) % A; capList.Add(c0); capList.Add(L * A + a1); capList.Add(L * A + a); }

            var mesh = new Mesh { name = "Real sea stack", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.subMeshCount = 2; mesh.SetTriangles(ti, 0); mesh.SetTriangles(ci, 1);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Real sea stack"); go.transform.SetParent(parent, false); go.transform.position = foot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { rock, cap ? cap : rock };
            mr.shadowCastingMode = ShadowCastingMode.On; mr.lightProbeUsage = LightProbeUsage.Off;
            if (blocks) Boulders(go.transform, radius, seed);
            return go;
        }

        /// Fallen blocks round the foot, half in the water.
        static void Boulders(Transform stack, float radius, int seed)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 1.2f), 3, 14);
            var v = new List<Vector3>(); var ti = new List<int>();
            for (int b = 0; b < count; b++)
            {
                float ang = Hash(seed, b, 11) * Mathf.PI * 2, d = radius * (1.05f + Hash(seed, b, 12) * .55f), s = Mathf.Lerp(.6f, 2.2f, Hash(seed, b, 13)) * Mathf.Clamp(radius / 8f, .5f, 1.6f);
                var c = new Vector3(Mathf.Cos(ang) * d, s * .15f - .4f, Mathf.Sin(ang) * d);
                var rot = Quaternion.Euler(Hash(seed, b, 14) * 40 - 20, Hash(seed, b, 15) * 360, Hash(seed, b, 16) * 40 - 20);
                var size = new Vector3(s * (1 + Hash(seed, b, 17) * .6f), s * (.6f + Hash(seed, b, 18) * .5f), s);
                // a chamfered block (an octahedron-ish lump of 14 corners)
                Vector3[] p = { new(1, .6f, .6f), new(1, -.6f, .6f), new(1, .6f, -.6f), new(1, -.6f, -.6f), new(-1, .6f, .6f), new(-1, -.6f, .6f), new(-1, .6f, -.6f), new(-1, -.6f, -.6f),
                                new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1), new(.7f, .9f, 0), new(-.7f, .9f, 0) };
                int o = v.Count;
                foreach (var q in p) v.Add(c + rot * Vector3.Scale(q * .5f, size) * (.85f + Hash(seed + b, o + v.Count, 19) * .3f));
                int[] f = { 0,2,8, 0,8,10, 4,10,8, 4,8,6, 2,6,8, 0,10,1, 1,10,5, 4,5,10, 2,3,11, 2,11,6, 6,11,7, 0,1,3, 0,3,2, 4,6,7, 4,7,5, 1,9,3, 1,5,9, 5,7,9, 3,9,7, 3,7,11 };
                for (int q = 0; q < f.Length; q += 3)
                {
                    Vector3 pa = v[o + f[q]], pb = v[o + f[q + 1]], pc = v[o + f[q + 2]];
                    bool outward = Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), (pa + pb + pc) / 3 - c) >= 0;
                    ti.Add(o + f[q]); ti.Add(o + (outward ? f[q + 1] : f[q + 2])); ti.Add(o + (outward ? f[q + 2] : f[q + 1]));
                }
            }
            var m = new Mesh { name = "Real sea stack blocks" }; m.SetVertices(v); m.SetTriangles(ti, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); owned.Add(m);
            var go = new GameObject("Real sea stack blocks"); go.transform.SetParent(stack, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rock; r.shadowCastingMode = ShadowCastingMode.On; r.lightProbeUsage = LightProbeUsage.Off;
        }

        /// A natural arch from leg `a` to leg `b` (both on the sea), its underside `height` above the water.
        public static GameObject Arch(Transform parent, Vector3 a, Vector3 b, float height, float thickness, int seed)
        {
            a.y = b.y = Mathf.Min(a.y, b.y);
            var span = b - a; float len = span.magnitude; var fwd = span / Mathf.Max(len, .01f); var side = Vector3.Cross(Vector3.up, fwd).normalized;
            const int S = 48, A = 20;
            var v = new List<Vector3>(); var ti = new List<int>();
            // centreline: legs rise vertically, the span is a flattened ellipse; the section is bedded and widest at the legs
            Vector3 C(float t)
            {
                float ang = Mathf.PI * (1 - t); float x = Mathf.Cos(ang) * .5f + .5f, y = Mathf.Max(0, Mathf.Sin(ang));
                return a + fwd * (x * len) + Vector3.up * (-3 + (height + thickness * .5f + 3) * Mathf.Pow(y, .55f));
            }
            Vector3 Centre(float t, out Vector3 tan) { tan = (C(Mathf.Min(1, t + .01f)) - C(Mathf.Max(0, t - .01f))).normalized; return C(t); }
            for (int s = 0; s <= S; s++)
            {
                float t = s / (float)S; var c = Centre(t, out var tan);
                var nrm = Vector3.Cross(tan, side).normalized;
                float legs = 1 + 1.2f * Mathf.Pow(Mathf.Abs(t - .5f) * 2, 3);
                for (int k = 0; k < A; k++)
                {
                    float ang = k / (float)A * Mathf.PI * 2;
                    float y = c.y; int bix = Mathf.FloorToInt(y / 2.4f); float bedR = Hash(bix, seed, 3) > .45f ? 1.04f : .9f;
                    float rx = thickness * .5f * legs * bedR * (.85f + .3f * Fbm(new Vector3(t * 9, k * .4f, seed), seed));
                    float ry = thickness * .55f * legs * bedR;
                    var p = c + side * Mathf.Cos(ang) * rx * 1.25f + nrm * Mathf.Sin(ang) * ry;
                    v.Add(p);
                }
            }
            for (int s = 0; s < S; s++)
                for (int k = 0; k < A; k++)
                {
                    int k1 = (k + 1) % A, i00 = s * A + k, i10 = s * A + k1, i01 = (s + 1) * A + k, i11 = (s + 1) * A + k1;
                    ti.Add(i00); ti.Add(i10); ti.Add(i01); ti.Add(i10); ti.Add(i11); ti.Add(i01);
                }
            {   // outward winding: the first section's first vertex lies to the side of its centre
                var c0 = Centre(.5f, out _); int mid = (S / 2) * A; var nn = Vector3.Cross(v[mid + A] - v[mid], v[mid + 1] - v[mid]);
                if (Vector3.Dot(nn, v[mid] - c0) < 0) for (int q = 0; q < ti.Count; q += 3) { int tmp = ti[q + 1]; ti[q + 1] = ti[q + 2]; ti[q + 2] = tmp; }
            }
            var mesh = new Mesh { name = "Real sea arch", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetTriangles(ti, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Real sea arch"); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rock; r.shadowCastingMode = ShadowCastingMode.On; r.lightProbeUsage = LightProbeUsage.Off;
            return go;
        }
    }
}
