using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// HERO GRIPS 12-01 (work/hero-grips-1201; Adnan: "they dont hold anything they hold the air"): where a held thing sits in a hand, read
    /// from the hand the hero really has (the six 12-01 Tripo heroes' hands are longer, thicker and differently set on their bones than the
    /// classic hands the racket seat, the golf grip and the bowling grip frame were tuned on).
    ///
    /// Per body mesh and hand, in the hand bone's own space at bind (the relaxed, bound curl): the knuckle line, the palm normal (the side
    /// the bound fingers curl to) and the palm-side skin. Pocket(a, c) is the palm-side skin point at a fraction `a` of the way from the
    /// wrist joint to the middle knuckle and `c` of the knuckle span across (+ = index side); Thickness(a) is how far the palm skin stands
    /// off the bone line there. Callers put a handle's axis or a ball's centre on the line Pocket + normal * (radius + clearance).
    ///   Racket: the handle across the root of the fingers (a = RacketA), so the fingers can close round it (Eastern / semi-western forehand).
    ///   Golf:   each hand's pocket on the shaft (lead: diagonal through the palm, trail: in the fingers), the arm moved to it (club untouched).
    ///   Bowling: the ball on the palm, the middle and ring fingers and the thumb sunk into its holes, index and little on its surface.
    /// HERO_GRIP_1201=0 (Editor) = the old behaviour everywhere (A/B films).
    public static class HeroGripSeat
    {
        public static bool On
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("HERO_GRIP_1201") != "0";
#else
                return true;
#endif
            }
        }
        /// Tunables (measured with GripFilmTests' seat sweep, work/hero-grips-1201/SWEEP.md).
        public static float RacketA = .80f, RacketC = 0f, RacketClear = .0010f;
        public static float GolfLeadA = .78f, GolfLeadC = -.15f, GolfTrailA = .80f, GolfClear = .0010f;
        public static float BallA = .62f, BallClear = .0035f;

        public sealed class Hand
        {
            public Vector3 wrist, knuckle, axis, across, normal; public float length, span;
            public Vector3[] palm;   // hand-bone-dominant skin, hand space
            public float[] pa, pc, ph; // per palm point: fraction along, across, height along the normal
            /// The palm-side skin at (a, c), hand space (average of the highest points near there).
            public Vector3 Pocket(float a, float c)
            {
                // PERF 12-04: a pure function of (a, c) that built a list, scanned every palm point and sorted, about 8 times per grip solve
                // (the golf seat asks for the same two pockets every pass, every frame). The last few answers are kept.
                for (int k = 0; k < pocketKnown; k++) if (pocketA[k] == a && pocketC[k] == c) return pocketAt[k];
                var answer = PocketNow(a, c);
                int slot = pocketKnown < pocketA.Length ? pocketKnown++ : pocketNext++ % pocketA.Length;
                pocketA[slot] = a; pocketC[slot] = c; pocketAt[slot] = answer;
                return answer;
            }
            readonly float[] pocketA = new float[8], pocketC = new float[8]; readonly Vector3[] pocketAt = new Vector3[8]; int pocketKnown, pocketNext;
            Vector3 PocketNow(float a, float c)
            {
                var pick = new List<(float h, int i)>();
                for (float widen = 1; pick.Count < 4 && widen < 4; widen *= 1.6f)
                {
                    pick.Clear();
                    for (int i = 0; i < palm.Length; i++) if (Mathf.Abs(pa[i] - a) < .07f * widen && Mathf.Abs(pc[i] - c) < .22f * widen) pick.Add((ph[i], i));
                }
                if (pick.Count == 0) return wrist + axis * (a * length) + across * (c * span);
                pick.Sort((x, y) => y.h.CompareTo(x.h));
                int n = Mathf.Max(2, pick.Count / 5); var sum = Vector3.zero; for (int k = 0; k < n; k++) sum += palm[pick[k].i];
                return sum / n;
            }
            /// How far the palm skin stands off the wrist–knuckle bone line at `a` (metres).
            public float Thickness(float a) => Vector3.Dot(Pocket(a, 0) - (wrist + axis * (a * length)), normal);
        }

        static readonly Dictionary<(Mesh, bool), Hand> cache = new();

        public static Hand Of(SkinnedMeshRenderer body, bool left)
        {
            var mesh = body ? body.sharedMesh : null; if (!mesh || !mesh.isReadable) return null;
            if (cache.TryGetValue((mesh, left), out var found)) return found;
            string s = left ? "Left" : "Right"; var bones = body.bones; var bind = mesh.bindposes;
            int Ix(string n) => System.Array.FindIndex(bones, b => b && b.name == n);
            int ih = Ix(s + "Hand"), ii = Ix(s + "IndexProximal"), im = Ix(s + "MiddleProximal"), il = Ix(s + "LittleProximal");
            if (ih < 0 || ii < 0 || im < 0 || il < 0 || ih >= bind.Length) { cache[(mesh, left)] = null; return null; }
            Vector3 J(int k) => bind[ih].MultiplyPoint3x4(bind[k].inverse.GetColumn(3));
            var h = new Hand { wrist = J(ih), knuckle = J(im) };
            h.axis = (h.knuckle - h.wrist).normalized; h.length = (h.knuckle - h.wrist).magnitude;
            h.across = Vector3.ProjectOnPlane(J(ii) - J(il), h.axis).normalized; h.span = Vector3.Dot(J(ii) - J(il), h.across);
            var n = Vector3.Cross(h.axis, h.across).normalized; float side = 0;
            foreach (var f in new[] { "IndexDistal", "MiddleDistal", "RingDistal" }) { int k = Ix(s + f); if (k >= 0 && k < bind.Length) side += Vector3.Dot(J(k) - h.knuckle, n); }
            if (side < 0) n = -n; h.normal = n;
            var v = mesh.vertices; var w = mesh.boneWeights; var pts = new List<Vector3>(); var la = new List<float>(); var lc = new List<float>(); var lh = new List<float>();
            var mid = (J(ii) + J(il)) * .5f;
            for (int i = 0; i < v.Length && i < w.Length; i++)
            {
                var bw = w[i]; float hw = (bw.boneIndex0 == ih ? bw.weight0 : 0) + (bw.boneIndex1 == ih ? bw.weight1 : 0) + (bw.boneIndex2 == ih ? bw.weight2 : 0) + (bw.boneIndex3 == ih ? bw.weight3 : 0);
                if (hw < .5f) continue; var p = bind[ih].MultiplyPoint3x4(v[i]);
                float a = Vector3.Dot(p - h.wrist, h.axis) / h.length; if (a < .1f || a > 1.05f) continue;
                float c = Vector3.Dot(p - mid, h.across) / Mathf.Max(h.span, 1e-4f); if (Mathf.Abs(c) > .75f) continue;
                pts.Add(p); la.Add(a); lc.Add(c); lh.Add(Vector3.Dot(p - (h.wrist + h.axis * (a * h.length)), n));
            }
            h.palm = pts.ToArray(); h.pa = la.ToArray(); h.pc = lc.ToArray(); h.ph = lh.ToArray();
            // the across origin is the knuckle midpoint's line; express Pocket's c about it
            h.wrist = h.wrist + h.across * Vector3.Dot(mid - h.wrist, h.across);
            if (h.palm.Length < 20) { cache[(mesh, left)] = null; return null; }
            Debug.Log($"[HeroGripSeat] {mesh.name} {s}: length {h.length * 1000:0} mm, span {h.span * 1000:0} mm, palm skin {h.palm.Length} pts, thickness @.5 {h.Thickness(.5f) * 1000:0.0} @.8 {h.Thickness(.8f) * 1000:0.0} mm");
            cache[(mesh, left)] = h; return h;
        }

        /// World point on the line a held cylinder's axis should pass through: the pocket at (a, c) lifted by radius + clearance.
        public static Vector3 AxisPoint(Transform hand, Hand h, float a, float c, float radius, float clear)
            => hand.TransformPoint(h.Pocket(a, c) + h.normal * ((radius + clear) / Mathf.Max(1e-6f, hand.lossyScale.x)));

        /// The palm normal in world space.
        public static Vector3 Normal(Transform hand, Hand h) => hand.TransformDirection(h.normal).normalized;
    }
}
