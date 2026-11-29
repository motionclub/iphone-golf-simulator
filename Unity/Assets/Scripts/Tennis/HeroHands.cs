using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// EMPTY HANDS 2026-11-12 (Adnan: "they shouldn't be holding their hands like a racket is in their hand UNLESS a racket is in their
    /// hand ... especially after the emote completes"). The emotion emotes were keyed on the tennis READY stance: every clip starts and
    /// ends on READY's fingers, which are the racket grip, and the empty-handed (golf / plaza) versions kept that curl and the racket
    /// wrist. One rule for every sport: a hand closes on an item only while a visible item is in it (the tennis racket, the golf club
    /// at address, the bowling ball); any other hand takes this relaxed hand, the plaza's standing curl (IDLE HANDS 10-24), and a fist
    /// the clip makes stays a fist.
    ///   Golf: GolferView, whenever no club is shown (emotes, walk / run, the idle after an emote, spectators).
    ///   Plaza / menu: HubHeroAnimator, while an emote plays (the stand and the walk relax their own hands).
    ///   Tennis: the racket hand keeps its grip; the free hand already relaxes in HeroGripPolish.ApplyFreeHand.
    /// HERO_EMPTY_HANDS=0 (Editor) switches it off for A/B films.
    public static class HeroHands
    {
        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("HERO_EMPTY_HANDS") != "0";
#else
                return true;
#endif
            }
        }

        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
        static readonly string[] Joints = { "Proximal", "Intermediate", "Distal" };
        /// The relaxed curl of a hand in motion: the plaza walk's curl (HER HANDS 2026-11-12, approved on her walk), every finger a soft
        /// curl and the little finger the most (the standing hand's nearly straight index read as pointing in the emotes' films).
        static readonly float[] FingerMore = { .8f, 1f, 1.1f, 1.2f }, FingerFan = { .05f, 0f, -.04f, -.09f };
        const float CurlMcp = 18f, CurlPip = 30f, CurlDip = 15f;
        /// Finger closure (knuckle + middle joint bend, degrees, averaged over the four fingers) of a closed fist.
        const float FistClosure = 175f;

        sealed class Hand
        {
            public Transform hand, arm, ip, mp, lp;
            public readonly Transform[,] finger = new Transform[4, 3];
            public readonly Transform[] thumb = new Transform[3];
            public float restClosure;
            public readonly List<Transform> all = new List<Transform>();
            public Quaternion[] orig, relaxed;
        }
        static readonly Dictionary<MatchHeroLook, Hand[]> hands = new Dictionary<MatchHeroLook, Hand[]>();
        /// EVERYDAY 11-23 (audit A1/A2: her crooked index, tangled fists): a finger bone's flexion hinge in its own space, read from the bind pose
        /// (the knuckle line, little -> index). The finger aims below only swing a bone (FromTo), which left each finger's roll to whatever the
        /// clip had, so a curl could bend a finger sideways across its neighbour. After each aim the bone now turns about its own axis until
        /// its hinge lies along the hand's knuckle line again. HERO_FINGER_ROLL=0 (Editor) switches it off.
        static readonly Dictionary<Transform, Vector3> hingeLocal = new Dictionary<Transform, Vector3>();
        public static bool RollEnabled
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("HERO_FINGER_ROLL") != "0";
#else
                return true;
#endif
            }
        }
        static Vector3 HingeLocal(MatchHeroLook look, Transform bone, bool left)
        {
            if (hingeLocal.TryGetValue(bone, out var h)) return h;
            Vector3 result = Vector3.zero;
            var body = look.body; var mesh = body ? body.sharedMesh : null;
            if (mesh)
            {
                var bones = body.bones; var bind = mesh.bindposes; string side = left ? "Left" : "Right";
                int I(Transform t) => System.Array.IndexOf(bones, t);
                int bi = I(bone), ii = I(B(look, side + "IndexProximal")), li = I(B(look, side + "LittleProximal"));
                if (bi >= 0 && ii >= 0 && li >= 0 && bi < bind.Length && ii < bind.Length && li < bind.Length)
                {
                    Vector3 across = (Vector3)bind[ii].inverse.GetColumn(3) - (Vector3)bind[li].inverse.GetColumn(3);
                    result = bind[bi].MultiplyVector(across).normalized;
                }
            }
            hingeLocal[bone] = result; return result;
        }
        /// Turn `bone` about its own axis (toward `toward`) so its hinge lies along `across` (the hand's knuckle line, toward the thumb).
        public static void AlignRoll(MatchHeroLook look, Transform bone, Vector3 toward, Vector3 across, bool left)
        {
            if (!bone || !RollEnabled) return;
            var hl = HingeLocal(look, bone, left); if (hl.sqrMagnitude < .5f) return;
            var ax = toward - bone.position; if (ax.sqrMagnitude < 1e-10f) return; ax.Normalize();
            var cur = Vector3.ProjectOnPlane(bone.TransformDirection(hl), ax); var want = Vector3.ProjectOnPlane(across, ax);
            if (cur.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return;
            float a = Vector3.SignedAngle(cur, want, ax); if (Mathf.Abs(a) > .2f) bone.rotation = Quaternion.AngleAxis(a, ax) * bone.rotation;
        }
        /// NATURAL FINGERS (2026-11-23, Adnan: "make them look somewhat real"). Every posed empty hand (stand / walk, emotes, fists, in
        /// HubHeroAnimator and here) aimed all four fingers from ONE hand direction and bent them in ONE plane: a rake of parallel
        /// sticks. A real hand differs in three ways, all done here for every caller:
        ///   1. each finger leaves its knuckle along its own ray (the metacarpal's direction off the middle finger, read from the bind
        ///      pose's knuckles, at RaySpread of it): the fingers fan from the wrist;
        ///   2. curling, each finger flexes in a plane tilted toward the thumb's base (index 0 .. little 16 degrees at a full curl), so a
        ///      closing hand converges instead of folding four parallel rows; the roll follows that finger's own hinge;
        ///   3. the end joint follows the middle one (about two thirds of it), as the tendons couple them.
        /// HERO_FINGER_NATURAL=0 (Editor) gives the old aim.
        public static float RaySpread = .55f, DipCouple = .67f;
        public static readonly float[] Tilt = { 0f, 5f, 10f, 16f };
        public static bool Natural
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("HERO_FINGER_NATURAL") != "0";
#else
                return true;
#endif
            }
        }
        static readonly Dictionary<(Mesh, bool), float[]> rays = new Dictionary<(Mesh, bool), float[]>();
        /// Each finger's ray off the middle finger's line in the palm plane (degrees, + toward the thumb), from the bind pose's wrist and knuckles.
        public static float[] Rays(MatchHeroLook look, bool left)
        {
            var body = look ? look.body : null; var mesh = body ? body.sharedMesh : null; var zero = new float[4];
            if (!mesh) return zero;
            if (rays.TryGetValue((mesh, left), out var r)) return r;
            r = zero; var bones = body.bones; var bind = mesh.bindposes; string side = left ? "Left" : "Right";
            Vector3? P(string n) { int i = System.Array.FindIndex(bones, b => b && b.name == side + n); return i >= 0 && i < bind.Length ? (Vector3?)(Vector3)bind[i].inverse.GetColumn(3) : null; }
            var hand = P("Hand"); var ip = P("IndexProximal"); var mp = P("MiddleProximal"); var lp = P("LittleProximal");
            if (hand.HasValue && ip.HasValue && mp.HasValue && lp.HasValue)
            {
                var axis = (mp.Value - hand.Value).normalized; var across = Vector3.ProjectOnPlane(ip.Value - lp.Value, axis).normalized;
                r = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    var q = P(Fingers[k] + "Proximal"); if (!q.HasValue) continue;
                    var dir = q.Value - hand.Value; r[k] = Mathf.Atan2(Vector3.Dot(dir, across), Vector3.Dot(dir, axis)) * Mathf.Rad2Deg;
                }
                Debug.Log($"[HeroHands] {(look.female ? "female" : "male")} {side} finger rays {r[0]:0.0}/{r[1]:0.0}/{r[2]:0.0}/{r[3]:0.0} deg");
            }
            rays[(mesh, left)] = r; return r;
        }
        /// One finger (k: index .. little) posed from the hand frame: `fan` (the callers' spread toward the thumb), a1..a3 the knuckle,
        /// knuckle + middle joint and full curl in degrees.
        public static void NaturalFinger(MatchHeroLook look, bool left, int k, Transform p, Transform i, Transform d, Vector3 axis, Vector3 across, Vector3 palm, float fan, float a1, float a2, float a3)
        {
            if (!p || !i || !d) return;
            if (!Natural)
            {
                var s0 = (axis + across * fan).normalized;
                Vector3 D0(float deg) => (s0 * Mathf.Cos(deg * Mathf.Deg2Rad) + palm * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
                AimFinger(look, p, i, d, D0(a1), D0(a2), D0(a3), across, left); return;
            }
            float ray = Rays(look, left)[k] * RaySpread * Mathf.Deg2Rad;
            var start = (axis * Mathf.Cos(ray) + across * Mathf.Sin(ray) + across * fan).normalized;
            float pip = a2 - a1, dip = a3 - a2; dip = Mathf.Lerp(dip, DipCouple * pip, .7f); a3 = a2 + dip;
            var bend0 = Vector3.ProjectOnPlane(palm, start).normalized;
            var side = Vector3.Cross(start, bend0); if (Vector3.Dot(side, across) < 0) side = -side;
            float t = Tilt[k] * Mathf.Clamp01(a2 / 160f) * Mathf.Deg2Rad;
            var bend = (bend0 * Mathf.Cos(t) + side * Mathf.Sin(t)).normalized;
            Vector3 D(float deg) => (start * Mathf.Cos(deg * Mathf.Deg2Rad) + bend * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
            var hinge = Vector3.Cross(start, bend).normalized; if (Vector3.Dot(hinge, across) < 0) hinge = -hinge;
            AimFinger(look, p, i, d, D(a1), D(a2), D(a3), hinge, left);
        }

        /// One finger chain aimed joint by joint along `dirs` (knuckle, middle joint, tip), each bone's roll kept on the knuckle line.
        public static void AimFinger(MatchHeroLook look, Transform p, Transform i, Transform d, Vector3 d1, Vector3 d2, Vector3 d3, Vector3 across, bool left)
        {
            AimBone(p, i, d1); AlignRoll(look, p, i.position, across, left);
            AimBone(i, d, d2); AlignRoll(look, i, d.position, across, left);
            AimTip(look, d, d3); var tl = TipLocal(look, d); if (tl.sqrMagnitude > 1e-10f) AlignRoll(look, d, d.TransformPoint(tl), across, left);
        }
        static readonly Dictionary<Transform, Vector3> tipLocal = new Dictionary<Transform, Vector3>();

        static Transform B(MatchHeroLook look, string name) =>
            System.Enum.TryParse<HumanBodyBones>(name, out var id) ? look.Bone(id) : null;

        static Hand Get(MatchHeroLook look, bool left)
        {
            if (!hands.TryGetValue(look, out var pair)) hands[look] = pair = new Hand[2];
            int s = left ? 0 : 1;
            if (pair[s] != null && pair[s].hand) return pair[s];
            string side = left ? "Left" : "Right";
            var h = new Hand
            {
                hand = B(look, side + "Hand"), arm = B(look, side + "LowerArm"),
                ip = B(look, side + "IndexProximal"), mp = B(look, side + "MiddleProximal"), lp = B(look, side + "LittleProximal")
            };
            for (int f = 0; f < 4; f++) for (int j = 0; j < 3; j++) { h.finger[f, j] = B(look, side + Fingers[f] + Joints[j]); if (h.finger[f, j]) h.all.Add(h.finger[f, j]); }
            for (int j = 0; j < 3; j++) { h.thumb[j] = B(look, side + "Thumb" + Joints[j]); if (h.thumb[j]) h.all.Add(h.thumb[j]); }
            h.orig = new Quaternion[h.all.Count]; h.relaxed = new Quaternion[h.all.Count];
            h.restClosure = RestClosure(look, h);
            return pair[s] = h;
        }

        /// The bind pose's own finger closure: the match heroes are bound in READY, so this is the racket grip's curl (fallback 110).
        static float RestClosure(MatchHeroLook look, Hand h)
        {
            var body = look.body; var mesh = body ? body.sharedMesh : null;
            if (!mesh || !h.hand) return 110f;
            var bones = body.bones; var bind = mesh.bindposes;
            Vector3 P(Transform t) { int i = System.Array.IndexOf(bones, t); return i >= 0 && i < bind.Length ? (Vector3)bind[i].inverse.GetColumn(3) : new Vector3(float.NaN, 0, 0); }
            float sum = 0; int n = 0; var hp = P(h.hand);
            for (int f = 0; f < 4; f++)
            {
                if (!h.finger[f, 0] || !h.finger[f, 1] || !h.finger[f, 2]) continue;
                Vector3 p = P(h.finger[f, 0]), m = P(h.finger[f, 1]), t = P(h.finger[f, 2]);
                if (float.IsNaN(hp.x) || float.IsNaN(p.x) || float.IsNaN(m.x) || float.IsNaN(t.x)) continue;
                sum += Vector3.Angle(p - hp, m - p) + Vector3.Angle(m - p, t - m); n++;
            }
            return n > 0 ? sum / n : 110f;
        }

        /// The hand's current finger closure, as RestClosure measures it.
        public static float Closure(MatchHeroLook look, bool left)
        {
            if (!look) return 0; var h = Get(look, left); if (!h.hand) return 0;
            float sum = 0; int n = 0;
            for (int f = 0; f < 4; f++)
            {
                Transform p = h.finger[f, 0], m = h.finger[f, 1], t = h.finger[f, 2]; if (!p || !m || !t) continue;
                sum += Vector3.Angle(p.position - h.hand.position, m.position - p.position) + Vector3.Angle(m.position - p.position, t.position - m.position); n++;
            }
            return n > 0 ? sum / n : 0;
        }

#if UNITY_EDITOR
        static readonly int LogEvery = int.TryParse(System.Environment.GetEnvironmentVariable("HERO_HANDS_LOG"), out var n) ? n : 0;
        static string Digits(Hand h)
        {
            var sb = new System.Text.StringBuilder();
            for (int f = 0; f < 4; f++) { Transform p = h.finger[f, 0], m = h.finger[f, 1], t = h.finger[f, 2]; if (!p || !m || !t) { sb.Append("- "); continue; }
                sb.Append($"{Vector3.Angle(p.position - h.hand.position, m.position - p.position):0}/{Vector3.Angle(m.position - p.position, t.position - m.position):0} "); }
            return sb.ToString();
        }
#endif
        /// Both hands empty (weight 0..1 blends in from the clip's own hand).
        public static void Empty(MatchHeroLook look, float weight)
        {
            if (!look || weight <= .001f || !Enabled) return;
            Empty(look, true, weight); Empty(look, false, weight);
        }

        /// One empty hand: the wrist kept near the forearm's line, then the fingers. The clip's closure above READY's grip curl is read as
        /// a fist being made (READY 0 .. a fist 1); at or under it the hand is relaxed.
        public static void Empty(MatchHeroLook look, bool left, float weight)
        {
            if (!look || weight <= .001f || !Enabled) return;
            var h = Get(look, left); if (!h.hand || !h.ip || !h.mp || !h.lp) return;
            KeepWristInLine(look, h, weight);
            float closure = Closure(look, left);
            float fistness = Mathf.Clamp01((closure - h.restClosure) / Mathf.Max(20f, FistClosure - h.restClosure));
            float fist = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, .75f, fistness));
            // EVERYDAY 11-23 (audit A6: the wave's open palm became a cupped hand): a clip that opens the hand past READY's grip curl is
            // making an open-hand gesture (wave, beckon, shock, palms down); the relaxed curl then fades toward a loose open hand.
            float openness = Mathf.SmoothStep(0, 1, Mathf.Clamp01((h.restClosure - closure - 10f) / Mathf.Max(20f, h.restClosure - 40f)));
            float curl = 1f - .75f * openness;
#if UNITY_EDITOR
            if (LogEvery > 0 && Time.frameCount % LogEvery == 0)
                Debug.Log($"[HeroHands] {(look.female ? "F" : "M")} {(left ? "L" : "R")} closure {closure:0} rest {h.restClosure:0} fistness {fistness:0.00} fist {fist:0.00} open {openness:0.00} curl {curl:0.00} digits {Digits(h)}");
#endif
            for (int i = 0; i < h.all.Count; i++) h.orig[i] = h.all[i].localRotation;
            Curl(look, h, left, curl);
            if (fist > .001f)
            {
                for (int i = 0; i < h.all.Count; i++) { h.relaxed[i] = h.all[i].localRotation; h.all[i].localRotation = h.orig[i]; }
                MakeFist(look, h, left, Mathf.Lerp(.7f, 1f, fistness));
                for (int i = 0; i < h.all.Count; i++) h.all[i].localRotation = Quaternion.Slerp(h.relaxed[i], h.all[i].localRotation, fist);
            }
            if (weight < .999f) for (int i = 0; i < h.all.Count; i++) h.all[i].localRotation = Quaternion.Slerp(h.orig[i], h.all[i].localRotation, weight);
        }

        /// The racket wrist the empty clips kept: a free hand stays near the forearm's line (up to 15 degrees as the clip has it, a third of
        /// anything beyond), the plaza walk's rule with more room, since an emote's hand also gestures.
        static void KeepWristInLine(MatchHeroLook look, Hand h, float weight)
        {
            if (!h.arm) return;
            var fo = (h.hand.position - h.arm.position).normalized; var ha = (h.mp.position - h.hand.position).normalized;
            float w = Vector3.Angle(fo, ha); float want = w <= 15f ? w : 15f + (w - 15f) / 3f;
            if (w - want > .5f) h.hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(ha, fo), (w - want) / w * weight) * h.hand.rotation;
        }

        static void Frame(Hand h, bool left, out Vector3 axis, out Vector3 across, out Vector3 palm)
        {
            axis = (h.mp.position - h.hand.position).normalized;
            across = Vector3.ProjectOnPlane(h.ip.position - h.lp.position, axis).normalized;   // toward the thumb side
            palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);           // the way the palm faces
        }

        /// The plaza's relaxed hand (HubHeroAnimator.CurlFingers, IDLE HANDS 10-24) at `curl` times its angles.
        static void Curl(MatchHeroLook look, Hand h, bool left, float curl)
        {
            Frame(h, left, out var axis, out var across, out var palm);
            Vector3 Dir(Vector3 from, float deg) => (from * Mathf.Cos(deg * Mathf.Deg2Rad) + palm * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
            for (int k = 0; k < 4; k++)
            {
                Transform p = h.finger[k, 0], i = h.finger[k, 1], d = h.finger[k, 2]; if (!p || !i || !d) continue;
                float more = FingerMore[k];
                float a1 = CurlMcp * more * curl, a2 = a1 + CurlPip * more * curl, a3 = a2 + CurlDip * more * curl;
                NaturalFinger(look, left, k, p, i, d, axis, across, palm, FingerFan[k], a1, a2, a3);
            }
            Transform tp = h.thumb[0], ti = h.thumb[1], td = h.thumb[2];
            if (tp && ti && td)
            {
                AimBone(tp, ti, (axis * .97f + across * .40f + palm * .32f).normalized); AimBone(ti, td, (axis * .97f + across * .34f + palm * .40f).normalized);
                AimTip(look, td, (axis * .97f + across * .28f + palm * .46f).normalized);
            }
        }

        /// The plaza's fist (HubHeroAnimator.Fist): `amount` 1 = closed, .7 = loose; the thumb across the index and middle fingers.
        static void MakeFist(MatchHeroLook look, Hand h, bool left, float amount)
        {
            Frame(h, left, out var axis, out var across, out var palm);
            Vector3 Dir(Vector3 from, float deg) => (from * Mathf.Cos(deg * Mathf.Deg2Rad) + palm * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
            for (int k = 0; k < 4; k++)
            {
                Transform p = h.finger[k, 0], i = h.finger[k, 1], d = h.finger[k, 2]; if (!p || !i || !d) continue;
                float a1 = (70 + 6 * k) * amount, a2 = a1 + 95 * amount, a3 = a2 + 55 * amount;
                NaturalFinger(look, left, k, p, i, d, axis, across, palm, FingerFan[k] * .5f, a1, a2, a3);
            }
            Transform tp = h.thumb[0], ti = h.thumb[1], td = h.thumb[2];
            if (tp && ti && td)
            {
                AimBone(tp, ti, Vector3.Lerp((axis * .97f + across * .40f + palm * .32f).normalized, (axis * .55f + palm * .55f + across * .25f).normalized, amount));
                AimBone(ti, td, Vector3.Lerp((axis * .97f + across * .34f + palm * .40f).normalized, (palm * .55f - across * .65f + axis * .3f).normalized, amount));
                AimTip(look, td, Vector3.Lerp((axis * .97f + across * .28f + palm * .46f).normalized, (palm * .35f - across * .9f).normalized, amount));
            }
        }

        /// The distal bone's tip in its own space: the bind-pose vertex weighted to it that lies farthest from its head.
        static Vector3 TipLocal(MatchHeroLook look, Transform bone)
        {
            if (tipLocal.TryGetValue(bone, out var cached)) return cached;
            Vector3 result = Vector3.zero;
            var body = look.body; var mesh = body ? body.sharedMesh : null;
            if (mesh && mesh.isReadable)
            {
                int idx = System.Array.IndexOf(body.bones, bone);
                if (idx >= 0)
                {
                    var bp = mesh.bindposes; var v = mesh.vertices; var w = mesh.boneWeights; Vector3 head = bp[idx].inverse.GetColumn(3); float best = -1; Vector3 far = head;
                    for (int k = 0; k < v.Length; k++)
                    {
                        float amt = (w[k].boneIndex0 == idx ? w[k].weight0 : 0) + (w[k].boneIndex1 == idx ? w[k].weight1 : 0) + (w[k].boneIndex2 == idx ? w[k].weight2 : 0) + (w[k].boneIndex3 == idx ? w[k].weight3 : 0);
                        if (amt < .5f) continue; float d = (v[k] - head).sqrMagnitude; if (d > best) { best = d; far = v[k]; }
                    }
                    result = bp[idx].MultiplyPoint3x4(far);
                }
            }
            tipLocal[bone] = result; return result;
        }
        static void AimTip(MatchHeroLook look, Transform bone, Vector3 want)
        {
            var local = TipLocal(look, bone); if (local.sqrMagnitude < 1e-10f) return;
            var have = bone.TransformPoint(local) - bone.position; if (have.sqrMagnitude < 1e-10f) return;
            bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
        }
        static void AimBone(Transform bone, Transform child, Vector3 want)
        {
            if (!bone || !child) return;
            var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
        }
    }
}

