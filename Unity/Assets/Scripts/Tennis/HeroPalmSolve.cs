using UnityEngine;

namespace GolfArcade.Tennis
{
    /// FOREARM / PALM SOLVE (2026-11-23, work/everyday-audit-1123/hands/HANDS_DIAGNOSIS.md; Adnan: "the wrist and hand just never looks like
    /// it's pointing anywhere near the right direction"). The clips turn the palm with the HAND bone (emotes and bowling: the forearm bone
    /// never twists, the hand 100-180 degrees against it) and several layers roll the hand bone again; HeroForearmTwist then spreads that
    /// roll along the forearm skin, so the forearm is wrung and the palm faces where no arm can put it.
    /// A real palm turns through the forearm (about 85 degrees either way of the bind pose's neutral, palms toward the thighs) and the rest
    /// comes from the upper arm turning on its own axis. Per EMPTY hand, last in the pose (after every clip and layer, before the skin):
    ///   1. T = the hand's total turn about the forearm against the bind pose (the forearm bone's own turn + the hand's on it).
    ///   2. Past the range, the arm swivels about the shoulder-wrist line (the wrist stays put; on a straight arm that IS the upper arm's
    ///      own turn, so the palm keeps its direction) as far as the elbow's straightness allows, the hand keeping its world rotation.
    ///   3. What is still past the range comes off the hand's turn (the palm faces a little less far round), eased in time.
    /// A hand holding the racket, a club or the ball is left exactly as it is (the strings / club face / ball grip are the game's).
    /// HERO_PALM_SOLVE=0 (Editor) switches it off; HERO_PALM_RANGE=<deg> changes the range.
    [DefaultExecutionOrder(1180)]
    public sealed class HeroPalmSolve : MonoBehaviour
    {
        public MatchHeroLook look;
        public static float Range = 85f;
        const float SwivelMax = 70f;
        readonly Quaternion[] restFore = new Quaternion[2], restHand = new Quaternion[2], straight = { Quaternion.identity, Quaternion.identity };
        /// The wrist bend the bind pose has at rest (her 23 degrees, his 8) is taken down to this; the empty hand is built on the straighter wrist.
        public static float RestBend = 8f;
#if UNITY_EDITOR
        static bool Straighten => System.Environment.GetEnvironmentVariable("HERO_PALM_STRAIGHT") != "0";
#else
        const bool Straighten = true;
#endif
        readonly Vector3[] foreAxisInUpper = new Vector3[2], handAxisInFore = new Vector3[2];
        readonly float[] eased = new float[2];
        bool ready;
        HeroForearmTwist twist;

        public static void Attach(MatchHeroLook look)
        {
            if (!look || look.GetComponent<HeroPalmSolve>()) return;
            look.gameObject.AddComponent<HeroPalmSolve>().look = look;
        }

        static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                if (float.TryParse(System.Environment.GetEnvironmentVariable("HERO_PALM_RANGE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r)) Range = r;
                return System.Environment.GetEnvironmentVariable("HERO_PALM_SOLVE") != "0";
#else
                return true;
#endif
            }
        }

        /// The bind pose's forearm-in-upper-arm and hand-in-forearm rotations, from the body's bind poses (the clips' "zero turn").
        bool Prepare()
        {
            var body = look ? look.body : null; var mesh = body ? body.sharedMesh : null; if (!mesh) return false;
            var bones = body.bones; var bind = mesh.bindposes;
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                int iu = System.Array.IndexOf(bones, ua), il = System.Array.IndexOf(bones, la), ih = System.Array.IndexOf(bones, hd);
                if (iu < 0 || il < 0 || ih < 0 || iu >= bind.Length || il >= bind.Length || ih >= bind.Length) return false;
                // bind[i] = bone's world-to-local at bind (mesh space): bone-in-parent = bind[parent] * bind[bone]^-1
                var foreInUpper = bind[iu] * bind[il].inverse; var handInFore = bind[il] * bind[ih].inverse;
                restFore[s] = foreInUpper.rotation; restHand[s] = handInFore.rotation;
                foreAxisInUpper[s] = ((Vector3)(bind[iu] * bind[ih].inverse).GetColumn(3) - (Vector3)foreInUpper.GetColumn(3)).normalized;   // elbow->wrist, upper-arm frame
                handAxisInFore[s] = ((Vector3)handInFore.GetColumn(3)).normalized;                                                         // elbow->wrist, forearm frame
                // 11-23: the bind pose's own wrist bend (wrist -> middle knuckle against the forearm), taken down to RestBend
                int im = System.Array.FindIndex(bones, b => b && b.name == (left ? "Left" : "Right") + "MiddleProximal");
                straight[s] = Quaternion.identity;
                if (im >= 0 && im < bind.Length && Straighten)
                {
                    var knuckle = ((Vector3)(bind[ih] * bind[im].inverse).GetColumn(3)).normalized;   // hand frame
                    var fore = Quaternion.Inverse(restHand[s]) * handAxisInFore[s];
                    Quaternion.FromToRotation(knuckle, fore).ToAngleAxis(out float a, out var ax);
                    if (a > 180) a -= 360;
                    if (Mathf.Abs(a) > RestBend) straight[s] = Quaternion.AngleAxis(a - RestBend * Mathf.Sign(a), ax);
                    Debug.Log($"[HeroPalmSolve] {(look.female ? "female" : "male")} {(left ? "left" : "right")}: rest wrist bend {Mathf.Abs(a):F1} -> {Mathf.Min(Mathf.Abs(a), RestBend):F1} deg");
                }
            }
            twist = look.body.GetComponent<HeroForearmTwist>();
            return ready = true;
        }

        /// Signed turn (degrees) of rotation q about axis (the twist part of a swing-twist split).
        static float Twist(Quaternion q, Vector3 axis)
        {
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var p = axis * Vector3.Dot(new Vector3(q.x, q.y, q.z), axis);
            var t = new Quaternion(p.x, p.y, p.z, q.w); float m = Mathf.Sqrt(t.x * t.x + t.y * t.y + t.z * t.z + t.w * t.w);
            if (m < 1e-6f) return 0; t = new Quaternion(t.x / m, t.y / m, t.z / m, t.w / m);
            t.ToAngleAxis(out float a, out var ax); if (a > 180) a -= 360;
            return Vector3.Dot(ax, axis) < 0 ? -a : a;
        }

        public static float BendShare = .5f, BendCap = 25f, TurnShare = .33f, TurnCap = 35f;
        static Quaternion TwistQ(Quaternion q, Vector3 axis, out Quaternion swing)
        {
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var p = axis * Vector3.Dot(new Vector3(q.x, q.y, q.z), axis);
            var t = new Quaternion(p.x, p.y, p.z, q.w); float m = Mathf.Sqrt(t.x * t.x + t.y * t.y + t.z * t.z + t.w * t.w);
            t = m < 1e-6f ? Quaternion.identity : new Quaternion(t.x / m, t.y / m, t.z / m, t.w / m);
            swing = q * Quaternion.Inverse(t); return t;
        }
        float TotalTurn(int s, Transform ua, Transform la, Transform hd)
        {
            var fq = Quaternion.Inverse(ua.rotation) * la.rotation * Quaternion.Inverse(restFore[s]);   // forearm's change, upper-arm frame
            var hq = Quaternion.Inverse(la.rotation) * hd.rotation * Quaternion.Inverse(restHand[s]);  // hand's change, forearm frame
            return Twist(fq, foreAxisInUpper[s]) + Twist(hq, handAxisInFore[s]);
        }

        bool Holding(bool left, Transform hand)
        {
            // the tennis racket (its grip rides in the hand), a golf club in the hands, a bowling ball being held
            if (look.racketGrip && look.racketGrip.gameObject.activeInHierarchy && look.racketGrip.IsChildOf(hand))
                foreach (var r in look.racketGrip.GetComponentsInChildren<Renderer>()) if (r.enabled && !r.forceRenderingOff) return true;
            foreach (var t in look.GetComponentsInChildren<Transform>(false)) if (t.name.StartsWith("CLUB_") && t.gameObject.activeInHierarchy) return true;
            var bowler = look.GetComponentInParent<GolfArcade.Bowling.BowlingHero>(); if (bowler && bowler.Ball) return true;
            return false;
        }

        void LateUpdate()
        {
            if (!look || !Enabled) return;
            if (!ready && !Prepare()) return;
            bool changed = false;
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (!ua || !la || !hd) continue;
                if (Holding(left, hd)) { eased[s] = Mathf.MoveTowards(eased[s], 0, Time.deltaTime / .2f); continue; }
                // NATURAL HAND (11-23 v2): the empty hand is built from the forearm (in line with it, the bind pose's neutral turn) and keeps only
                // part of the clip's own wrist (a share of its bend and of its turn, each capped), so it always points along the arm.
                var target = la.rotation * restHand[s] * straight[s];                    // hand straight on the forearm, neutral turn
                var delta = Quaternion.Inverse(target) * hd.rotation;                      // the clip's wrist, in the straight hand's frame
                var axisH = Quaternion.Inverse(restHand[s] * straight[s]) * handAxisInFore[s];   // the forearm's axis in that frame
                var tw = TwistQ(delta, axisH, out var swing);
                swing.ToAngleAxis(out float sa, out var sax); if (sa > 180) sa -= 360;
                tw.ToAngleAxis(out float ta, out var tax); if (ta > 180) ta -= 360;
                float keepBend = Mathf.Min(Mathf.Abs(sa) * BendShare, BendCap) * Mathf.Sign(sa);
                float keepTurn = Mathf.Clamp(ta * TurnShare, -TurnCap, TurnCap);
                var want = target * Quaternion.AngleAxis(keepBend, sax) * Quaternion.AngleAxis(keepTurn, tax);   // (q = swing * twist)
                float dt = Mathf.Max(Time.deltaTime, 1e-4f);
                eased[s] = Mathf.Lerp(eased[s], 1, 1 - Mathf.Exp(-dt / .12f));
                hd.rotation = Quaternion.Slerp(hd.rotation, want, eased[s]);
                changed = true;
            }
            if (changed && twist) twist.Refresh();   // the forearm skin helpers follow the hand's new turn
        }
    }
}
