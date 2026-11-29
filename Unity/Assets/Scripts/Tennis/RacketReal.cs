using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// RACKET REAL (map-polish clothes 11-24): the classic hero racket's frame and strings rebuilt as a real racket, in code, in the
    /// racket's own object space and fitted to the measured string bed, so every socket, seat (HeroRacketSeat), grip (unchanged mesh:
    /// the hand pose is fitted to it), hit box and colour pick stays as it is.
    ///  * frame: a slightly egg-shaped hoop with a boxy rounded beam (13.5 x 23 mm, the old one was a 40 mm tube) and a grommet
    ///    channel round the outside, an open throat (two arms + the bridge), a short shaft into the handle;
    ///  * strings: a 16 x 19 pattern of 1.3 mm strings, mains and crosses on either side of the bed (woven look), clipped to the hoop.
    /// Off: CLOTHES_REAL_RACKET=0.
    public static class RacketReal
    {
        public static bool On => Environment.GetEnvironmentVariable("CLOTHES_REAL_RACKET") != "0";
        static readonly Dictionary<(Mesh, Mesh, Mesh), (Mesh frame, Mesh strings)> cache = new();

        /// frame = Racket_Classic's MeshFilter; strings / grip = its StringBed / Grip children (same object space).
        public static bool Apply(MeshFilter frame, MeshFilter strings, MeshFilter grip, out string report)
        {
            report = "";
            if (!On || !frame || !strings || !grip || !frame.sharedMesh || !strings.sharedMesh || !grip.sharedMesh) { report = "missing parts"; return false; }
            if (frame.sharedMesh.name.EndsWith("(real)")) return false;
            var key = (frame.sharedMesh, strings.sharedMesh, grip.sharedMesh);
            if (!cache.TryGetValue(key, out var built))
            {
                // everything in the frame's object space (StringBed / Grip are children at the identity)
                Matrix4x4 toFrame(Transform t) => frame.transform.worldToLocalMatrix * t.localToWorldMatrix;
                Bounds Xform(Bounds b, Matrix4x4 m) { var c = m.MultiplyPoint3x4(b.center); var e = b.extents; var o = new Bounds(c, Vector3.zero);
                    for (int i = 0; i < 8; i++) o.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)))); return o; }
                var sb = Xform(strings.sharedMesh.bounds, toFrame(strings.transform));
                var gb = Xform(grip.sharedMesh.bounds, toFrame(grip.transform));
                built = (Frame(sb, gb, frame.sharedMesh.name), Strings(sb, strings.sharedMesh.name));
                // strings' own space
                var inv = strings.transform.worldToLocalMatrix * frame.transform.localToWorldMatrix;
                if (inv != Matrix4x4.identity) { var v = built.strings.vertices; for (int i = 0; i < v.Length; i++) v[i] = inv.MultiplyPoint3x4(v[i]); built.strings.vertices = v; built.strings.RecalculateNormals(); built.strings.RecalculateBounds(); }
                cache[key] = built;
            }
            frame.sharedMesh = built.frame; strings.sharedMesh = built.strings;
            report = $"frame {built.frame.triangles.Length / 3} tris, strings {built.strings.triangles.Length / 3} tris";
            return true;
        }

        // beam profile (u = outward in the racket plane, w = across the face), boxy rounded superellipse + grommet channel on the outside
        static Vector2[] Profile(float hu, float hw, bool groove)
        {
            const int n = 20; var p = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float u = hu * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / 5), w = hw * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 2f / 5);
                if (groove && u > hu * .8f && Mathf.Abs(w) < .0034f) u -= .0016f;
                p[i] = new Vector2(u, w);
            }
            return p;
        }
        static void Sweep(List<Vector3> V, List<int> T, IList<Vector3> path, Vector2[] prof, Vector3 face, bool closed)
        {
            int n = prof.Length, m = path.Count, start = V.Count;
            for (int k = 0; k < m; k++)
            {
                Vector3 a = path[(k - 1 + m) % m], b = path[(k + 1) % m];
                if (!closed) { a = path[Mathf.Max(k - 1, 0)]; b = path[Mathf.Min(k + 1, m - 1)]; }
                var t = (b - a).normalized; var outv = Vector3.Cross(t, face).normalized;
                foreach (var q in prof) V.Add(path[k] + outv * q.x + face * q.y);
            }
            int segs = closed ? m : m - 1;
            for (int k = 0; k < segs; k++)
                for (int i = 0; i < n; i++)
                {
                    int a0 = start + k * n + i, a1 = start + k * n + (i + 1) % n, b0 = start + ((k + 1) % m) * n + i, b1 = start + ((k + 1) % m) * n + (i + 1) % n;
                    T.Add(a0); T.Add(b0); T.Add(a1); T.Add(a1); T.Add(b0); T.Add(b1);
                }
            if (!closed)
                foreach (int k in new[] { 0, m - 1 })
                {
                    int c = V.Count; V.Add(path[k]);
                    for (int i = 0; i < n; i++) { int a0 = start + k * n + i, a1 = start + k * n + (i + 1) % n; if (k == 0) { T.Add(c); T.Add(a1); T.Add(a0); } else { T.Add(c); T.Add(a0); T.Add(a1); } }
                }
        }
        static Vector3 Hoop(Bounds sb, float th, float grow)
        {
            float A = sb.extents.x + grow, B = sb.extents.y + grow;
            float x = A * Mathf.Cos(th) * (1 + .055f * Mathf.Sin(th)), y = B * Mathf.Sin(th);   // a little wider toward the tip
            return new Vector3(sb.center.x + x, sb.center.y + y, sb.center.z);
        }
        static Mesh Frame(Bounds sb, Bounds gb, string name)
        {
            var V = new List<Vector3>(); var T = new List<int>(); var face = Vector3.forward;
            const float hu = .00675f, hw = .0115f, grow = .0075f;
            var hoop = new List<Vector3>(); for (int i = 0; i < 168; i++) hoop.Add(Hoop(sb, i * Mathf.PI * 2 / 168, grow));
            Sweep(V, T, hoop, Profile(hu, hw, true), face, true);
            float gripTop = gb.center.y + gb.extents.y;
            var shaftTop = new Vector3(sb.center.x, gripTop + .058f, sb.center.z);
            foreach (float side in new[] { -1f, 1f })
            {
                float th = -Mathf.PI / 2 + side * .70f; var p0 = Hoop(sb, th, grow);
                var c = new Vector3(Mathf.Lerp(p0.x, shaftTop.x, .62f), Mathf.Lerp(p0.y, shaftTop.y, .30f), sb.center.z);
                var arm = new List<Vector3>();
                for (int i = 0; i <= 22; i++) { float t = i / 22f; arm.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * c + t * t * shaftTop); }
                arm[0] += (arm[0] - arm[1]).normalized * .006f;                    // sink into the hoop
                Sweep(V, T, arm, Profile(hu * .95f, hw * .93f, false), face, false);
            }
            var shaft = new List<Vector3> { new(shaftTop.x, gripTop - .01f, shaftTop.z), new(shaftTop.x, gripTop + .03f, shaftTop.z), shaftTop + Vector3.up * .012f };
            Sweep(V, T, shaft, Profile(.0105f, .0098f, false), face, false);
            var m = new Mesh { name = name + " (real)", indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(V); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }
        static Mesh Strings(Bounds sb, string name)
        {
            var V = new List<Vector3>(); var T = new List<int>();
            float A = sb.extents.x + .0008f, B = sb.extents.y + .0008f, r = .00065f;
            void Str(Vector3 a, Vector3 b, float dz, bool main)
            {
                var d = (b - a).normalized; var side = main ? Vector3.right : Vector3.up; int s0 = V.Count;
                var o = new[] { side * r, Vector3.forward * r, -side * r, -Vector3.forward * r };
                foreach (var e in new[] { a, b }) foreach (var q in o) V.Add(e + q + Vector3.forward * dz);
                for (int i = 0; i < 4; i++) { int a0 = s0 + i, a1 = s0 + (i + 1) % 4, b0 = s0 + 4 + i, b1 = s0 + 4 + (i + 1) % 4; T.Add(a0); T.Add(a1); T.Add(b0); T.Add(a1); T.Add(b1); T.Add(b0); }
            }
            float Half(float u, float a, float b) { float k = 1 - u * u / (a * a); return k <= 0 ? 0 : b * Mathf.Sqrt(k); }
            for (int i = 0; i < 16; i++)
            {
                float x = (i - 7.5f) / 7.5f * A * .86f; float h = Half(x, A, B) * (1 + .0f);
                Str(new Vector3(sb.center.x + x, sb.center.y - h, sb.center.z), new Vector3(sb.center.x + x, sb.center.y + h, sb.center.z), (i % 2 == 0 ? .00055f : -.00055f), true);
            }
            for (int j = 0; j < 19; j++)
            {
                float y = (j - 9f) / 9f * B * .9f; float w = Half(y, B, A);
                Str(new Vector3(sb.center.x - w, sb.center.y + y, sb.center.z), new Vector3(sb.center.x + w, sb.center.y + y, sb.center.z), (j % 2 == 0 ? -.00055f : .00055f), false);
            }
            var m = new Mesh { name = name + " (real)" }; m.SetVertices(V); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }
    }
}
