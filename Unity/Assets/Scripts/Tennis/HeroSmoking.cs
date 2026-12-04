using GolfArcade.Hub;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Tennis
{
    /// COSMETICS 11-29 (Adnan: "make it look like he's actually smoking it, it looks like it's taped to his face ... lighting it, taking it out
    /// etc. like a normal cigar smoker ... a mafia movie or a gangster smoking one"). The hero's smoking performance with the cigar (HeroCigar),
    /// on the menu hero (HubHeroAnimator) while it stands idle. References (work/cosmetics-cigar/REFERENCES.md):
    ///   - Tony Montana in the tub (YouTube U-0vz1VMOF0): cigar clenched, head back, hands free; the right hand comes up and wraps the cigar
    ///     from above, palm down, elbow out wide, a draw; pulls it out and lowers it to the chest, head back, exhaling.
    ///   - the seated boss lighting up (7M7TyeC7sIY): a long match struck, the flame held just under the foot while he puffs it alight,
    ///     then he sits back, forearm up, cigar raised beside the chest.
    ///   - the leaning-back boss (A1fWUklUIaU 71-86 s): cigar to the mouth between thumb and fingers, elbow wide.
    /// What it does:
    ///   LIGHT (once, when the cigar goes on): the cigar is unlit (dark end, no smoke). The left hand brings up a flip-top lighter, the lid flips
    ///   open and the flame catches, it holds the flame under the foot and circles it while the hero puffs (small clouds from the lips, the burn
    ///   line and the smoke come up), then snaps the lid shut and lowers the hand. Both elbows bend in front of the body.
    ///   THE CYCLE: CHOMP (hands free, the cigar clenched and smoking; 5-8 s) -> REACH (the right hand comes up to the cigar) -> DRAW (the hand
    ///   holds it at the lips, the burn line brightens) -> TAKE OUT (down to the boss hold at the chest; the lips open, the hero exhales with the
    ///   head tipped back) -> HOLD (the cigar raised beside the chest, a flick of the wrist taps the ash off) -> RETURN (back to the lips) ->
    ///   RELEASE (the lips close on it again and the hand goes back to the stand).
    /// Runs after the hand passes that would undo a held hand (grip polish 1160, palm solve 1180) and before the arm skin helpers (1200).
    /// Anything else (an emote, walking, sitting) blends the arms out and puts the cigar back in the mouth. HERO_SMOKING=0 (Editor) switches it off.
    [DefaultExecutionOrder(1190)]
    public sealed class HeroSmoking : MonoBehaviour
    {
        public MatchHeroLook look;
        public HeroCigar cigar;
        HubHeroAnimator anim;
        /// Seconds the cigar stays clenched between visits of the hand (captures shorten it).
        public static Vector2 ChompGap = new Vector2(5f, 8f);

        enum Act { Unlit, Light, Chomp, Reach, Draw, TakeOut, Hold, Return, Release }
        Act act = Act.Unlit;
        float actAt, chompFor = 1.5f, holdFor = 3f, wR, wL, hw;
        bool tapped, puffed1, puffed2, puffed3, struck, flameOut;
        public string ActName => act.ToString();
        /// Where along the cigar (from the bite end) the fingers hold it: a little past the band.
        /// Where along the cigar (from the bite end) it sits between the fingers: about a third of the way down, so at the lips the hand is a
        /// hand's breadth in front of the mouth.
        static float GripZ => HeroCigar.Length * .40f;
        const float ReachTime = .8f, ReleaseTime = .85f;

        public static HeroSmoking For(MatchHeroLook look, HeroCigar cigar)
        {
            var s = look.GetComponent<HeroSmoking>(); if (!s) s = look.gameObject.AddComponent<HeroSmoking>();
            s.look = look; s.cigar = cigar; s.Restart();
            return s;
        }

        /// From the top: the cigar unlit, the match to come.
        public void Restart() { act = Act.Unlit; actAt = Time.unscaledTime; if (cigar) { cigar.Lit = 0; cigar.HoldAt(Vector3.zero, Quaternion.identity, 0, 0); cigar.LipsClosed = true; cigar.KeepLips(); } ShowLighter(false); }

        static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("HERO_SMOKING") != "0";
#else
                return true;
#endif
            }
        }

        void Go(Act a) { act = a; actAt = Time.unscaledTime; tapped = puffed1 = puffed2 = puffed3 = struck = flameOut = false; }

        void LateUpdate()
        {
            if (!look || !cigar) return;
            if (!anim) anim = look.GetComponent<HubHeroAnimator>();
            float t = Time.unscaledTime, since = t - actAt, dt = Mathf.Max(0, Time.unscaledDeltaTime);
            bool can = Enabled && anim && anim.enabled && !anim.ActionActive && anim.Speed < .1f && !anim.Seated && anim.SeatWeight < .01f;
            cigar.Directed = can;
            if (!can)
            {
                // let go: arms back to whatever the hero is doing, the cigar back in the mouth (and lit: a performance cut short still smokes)
                wR = Mathf.MoveTowards(wR, 0, dt / .25f); wL = Mathf.MoveTowards(wL, 0, dt / .25f);
                cigar.HoldAt(Vector3.zero, Quaternion.identity, 0, 0); cigar.LipsClosed = true; cigar.KeepLips();
                if (act == Act.Unlit || act == Act.Light) cigar.Lit = 1;
                ShowLighter(false);
                if (act != Act.Chomp) { Go(Act.Chomp); chompFor = Random.Range(ChompGap.x, ChompGap.y); }
                return;
            }
            var root = anim.transform; Vector3 up = root.up, fwd = root.forward, right = root.right;
            var headB = look.Bone(HumanBodyBones.Head);

            // ---------------------------------------------------------------- the head (before anything reads the mouth)
            float tilt = 0;   // + = chin up
            if (act == Act.TakeOut) tilt = 10f * Mathf.SmoothStep(0, 1, since / .5f);
            else if (act == Act.Hold) tilt = 10f * (1 - Mathf.SmoothStep(0, 1, (since - .9f) / .8f));
            else if (act == Act.Light && since > 1.4f && since < 3.2f) tilt = -5f * Mathf.Sin(Mathf.Clamp01((since - 1.4f) / 1.8f) * Mathf.PI);   // leans into the flame
            else if (act == Act.Draw) tilt = -3f * Mathf.Sin(Mathf.Clamp01(since / 1f) * Mathf.PI);
            if (headB && Mathf.Abs(tilt) > .01f) headB.rotation = Quaternion.AngleAxis(-tilt, right) * headB.rotation;

            // ---------------------------------------------------------------- the acts
            // ---------------------------------------------------------------- the right arm, by KEY POSES (Adnan 11-29: "it glitches crazy ... it should
            // just be a smooth motion"; "same thing for the female"). Three poses are solved every frame, each one well defined on its own: the
            // STAND (the animator's pose underneath), AT THE LIPS (the cigar between the fingers where it sits in the mouth) and HELD UP (the boss
            // hold at the chest). A move between two of them turns every joint from the one pose to the other (a joint-by-joint slerp on the move's
            // own ease), the elbow bending early on the way up and straightening late on the way down, so the hand comes up with the elbow bent.
            // Solving the arm along a moving path instead kept passing places where the elbow's bend is undefined (it flipped, 1,000-10,000
            // deg/s); the key poses never go near one, and a slerp between two fixed poses cannot jump.
            Vector3 mouthGrip = cigar.MouthPoint(GripZ), mouthAxis = cigar.transform.forward;
            BossPose(root, out var bossGrip, out var bossRot); var bossAxis = bossRot * Vector3.forward;
            bool inHand = false; float s = 0; int from = -1, to = -1;   // poses: 0 stand, 1 lips, 2 held up
            bool lateElbow = false;
            switch (act)
            {
                case Act.Unlit:
                    cigar.Lit = 0; wL = Mathf.MoveTowards(wL, 0, dt / .3f);
                    if (since > .6f) Go(Act.Light);
                    break;
                case Act.Light:
                    Light(since, root);
                    if (since >= LightTime) { cigar.Lit = 1; ShowLighter(false); wL = 0; Go(Act.Chomp); chompFor = 1.5f; }
                    break;
                case Act.Chomp:
                    wL = Mathf.MoveTowards(wL, 0, dt / .35f);
                    if (since >= chompFor && !cigar.Busy) Go(Act.Reach);
                    break;
                case Act.Reach:
                    s = Mathf.SmoothStep(0, 1, since / ReachTime); from = 0; to = 1;
                    if (since >= ReachTime) { Go(Act.Draw); cigar.StartDraw(); }
                    break;
                case Act.Draw:
                    from = to = 1; inHand = true; hw = Mathf.SmoothStep(0, 1, since / .25f);
                    if (since >= 1.0f) { Go(Act.TakeOut); cigar.LipsClosed = false; }
                    break;
                case Act.TakeOut:
                    inHand = true; hw = 1; s = Mathf.SmoothStep(0, 1, since / .7f); from = 1; to = 2;
                    if (since >= .7f) { Go(Act.Hold); holdFor = Random.Range(2.6f, 3.6f); }
                    break;
                case Act.Hold:
                {
                    inHand = true; from = to = 2;
                    // a slow drift of the hand, and at about a second the ash tap: a quick flick of the wrist (index on the cigar)
                    bossGrip += right * Mathf.Sin(since * 1.3f) * .006f + up * Mathf.Sin(since * .9f + 1) * .005f;
                    float flick = since > 1.0f && since < 1.45f ? Mathf.Sin((since - 1.0f) / .45f * Mathf.PI * 2) * Mathf.Sin((since - 1.0f) / .45f * Mathf.PI) : 0;
                    if (Mathf.Abs(flick) > 1e-3f) { var ax = Vector3.Cross(bossAxis, up).normalized; bossAxis = Quaternion.AngleAxis(14f * flick, ax) * bossAxis; bossGrip -= up * .008f * Mathf.Abs(flick); }
                    if (!tapped && since > 1.12f) { tapped = true; cigar.TapAsh(Random.Range(3, 6)); }
                    if (since >= holdFor) Go(Act.Return);
                    break;
                }
                case Act.Return:
                    inHand = true; s = Mathf.SmoothStep(0, 1, since / .7f); from = 2; to = 1;
                    if (since >= .7f) { cigar.LipsClosed = true; Go(Act.Release); }
                    break;
                case Act.Release:
                    hw = 1 - Mathf.SmoothStep(0, 1, since / .2f); inHand = hw > 0;
                    s = Mathf.SmoothStep(0, 1, Mathf.Max(0, since - .1f) / (ReleaseTime - .1f)); from = 1; to = 0; lateElbow = true;
                    if (since >= ReleaseTime) { hw = 0; Go(Act.Chomp); chompFor = Random.Range(ChompGap.x, ChompGap.y); }
                    break;
            }
            cigar.KeepLips();

            if (from >= 0 && Save(false))
            {
                // the stand is what Save just kept; the other poses are solved from it and kept, then the stand is put back
                for (int k = 0; k < keepN; k++) pose[0][k] = keep[k];
                if (from == 1 || to == 1) { SolveKey(mouthGrip, mouthAxis, 1, root); Grab(pose[1]); Put(keep); }
                if (from == 2 || to == 2) { SolveKey(bossGrip, bossAxis, 0, root); Grab(pose[2]); Put(keep); }
                var A = pose[from]; var B = pose[to];
                // the elbow early on the way up (the hand rises with it already bent), late on the way down
                float sElbow = from == 0 ? Mathf.SmoothStep(0, 1, Mathf.Min(1, s * 1.6f)) : lateElbow && to == 0 ? Mathf.SmoothStep(0, 1, Mathf.Max(0, (s - .35f) / .65f)) : s;
                for (int k = 0; k < keepN; k++) keepBones[k].localRotation = Quaternion.Slerp(A[k], B[k], k == 1 ? sElbow : s);
                if (inHand)
                {
                    HandFrame(false, out var axis, out var across, out var palmAct);
                    cigar.HoldAt(GapPoint(), Quaternion.LookRotation(-palmAct, axis), GripZ, act == Act.Draw || act == Act.Release ? hw : 1);
                }
                else cigar.HoldAt(Vector3.zero, Quaternion.identity, 0, 0);
            }
            else cigar.HoldAt(Vector3.zero, Quaternion.identity, 0, 0);
            look.GetComponent<HeroForearmTwist>()?.Refresh();   // the forearm skin helpers follow the hand's new turn
        }

        /// The boss hold: the cigar raised beside the chest on the right, pointing up and forward, the hand behind it.
        void BossPose(Transform root, out Vector3 grip, out Quaternion rot)
        {
            Vector3 up = root.up, fwd = root.forward, right = root.right;
            var chest = look.Bone(HumanBodyBones.UpperChest) ?? look.Bone(HumanBodyBones.Chest) ?? root;
            grip = chest.position - up * .03f + fwd * .43f + right * .28f;
            var axis = (right * .75f + fwd * .55f + up * .2f).normalized;                      // toward the lit end: out to the side (the reference boss: forearm up, cigar across it)
            rot = Quaternion.LookRotation(axis, Vector3.ProjectOnPlane(up, axis).normalized);   // (only the axis is a target: the fingers follow the forearm)
        }

        // ---------------------------------------------------------------- arm solves
        readonly Quaternion[] keep = new Quaternion[24]; readonly Transform[] keepBones = new Transform[24]; int keepN;
        bool Save(bool left)
        {
            keepN = 0; string s = left ? "Left" : "Right";
            foreach (var n in new[] { "UpperArm", "LowerArm", "Hand", "IndexProximal", "IndexIntermediate", "IndexDistal", "MiddleProximal", "MiddleIntermediate", "MiddleDistal",
                                      "RingProximal", "RingIntermediate", "RingDistal", "LittleProximal", "LittleIntermediate", "LittleDistal", "ThumbProximal", "ThumbIntermediate", "ThumbDistal" })
            {
                if (!System.Enum.TryParse<HumanBodyBones>(s + n, out var hb)) continue; var b = look.Bone(hb); if (!b) continue;
                keepBones[keepN] = b; keep[keepN] = b.localRotation; keepN++;
            }
            return keepN >= 3;
        }
        void BlendFromSaved(float w) { if (w >= .999f) return; for (int i = 0; i < keepN; i++) keepBones[i].localRotation = Quaternion.Slerp(keep[i], keepBones[i].localRotation, w); }

        void HandFrame(bool left, out Vector3 axis, out Vector3 across, out Vector3 palm)
        {
            string s = left ? "Left" : "Right";
            var hand = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var mp = look.Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var ip = look.Bone(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var lp = look.Bone(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            axis = (mp.position - hand.position).normalized;
            across = Vector3.ProjectOnPlane(ip.position - lp.position, axis).normalized;      // toward the thumb side
            palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);
        }

        /// The right hand wrapped over the cigar (palm on it, fingers round it, the bite end out past the index side) with the cigar's point
        /// GripZ at `grip`, the cigar turned `rot`; then blended in by `w` from the pose underneath. Returns the hand's actual grip.
        /// ADNAN 11-29: "hold the cigar in between two fingers not the whole hand". The gap between the index and middle fingers, by their middle
        /// knuckles, where the cigar passes through (it crosses the hand along the palm's normal: the bite end on the palm side).
        /// FINGER HOLD 12-04 (Adnan: "the fingers r super webbed, they should be holding the cigar in between the fingers"): the cigar sits
        /// between the index and middle fingers out past the last finger joint (Contact along intermediate -> distal), not against the knuckles.
        /// At the knuckles the two fingers had to fan ~25 degrees each round the 41 mm cigar and the skin between them stretched into a sheet;
        /// out on the middle segments the same gap is a small part, so the fingers stay nearly parallel and close on the cigar from both sides.
        public const float Contact = 1.25f; const float FingerR = .0085f;
        Vector3 Touch(HumanBodyBones inter, HumanBodyBones distal)
        {
            var i = look.Bone(inter); var d = look.Bone(distal);
            return d ? Vector3.LerpUnclamped(i.position, d.position, Contact) : i.position;
        }
        Vector3 GapPoint() => (Touch(HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal) + Touch(HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal)) * .5f;
        /// index, middle a gentle hold round the cigar; ring and little curled loosely under (not crushed into the palm)
        static readonly float[] TwoFingerCurl = { .55f, .55f, 1.5f, 1.7f };
        /// The two-finger hold: index and middle almost straight, parted just enough at their middle segments to close on the cigar from either
        /// side, ring and little curled under, the thumb resting along the side.
        void TwoFingerHand()
        {
            anim.CurlFingers(false, 1, TwoFingerCurl, 13f, 16f, 8f);
            HandFrame(false, out var axis, out var across, out var palm);
            float unit = Mathf.Abs(look.transform.lossyScale.x) > 1e-6f ? Mathf.Abs(look.transform.lossyScale.x) : 1;
            float r = HeroCigar.RadiusAt(GripZ) * cigar.transform.lossyScale.z;
            var centre = GapPoint();
            foreach (var (prox, inter, dist, side) in new[] { (HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal, 1f), (HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal, -1f) })
            {
                // turn the finger at its knuckle so its contact point sits at the cigar's surface plus the finger's own half-thickness
                var p = look.Bone(prox); if (!p || !look.Bone(inter)) continue;
                for (int it = 0; it < 2; it++)
                {
                    var c = Touch(inter, dist); var d = c - p.position; if (d.sqrMagnitude < 1e-8f) break;
                    float move = side * (r + FingerR * unit) - Vector3.Dot(c - centre, across);
                    p.rotation = Quaternion.FromToRotation(d.normalized, (d + across * move).normalized) * p.rotation;
                }
            }
            var tp = look.Bone(HumanBodyBones.RightThumbProximal); var ti = look.Bone(HumanBodyBones.RightThumbIntermediate); var td = look.Bone(HumanBodyBones.RightThumbDistal);
            if (tp && ti) HubHeroAnimator.AimBone(tp, ti, (across * .55f + axis * .55f + palm * .25f).normalized);
            if (ti && td) HubHeroAnimator.AimBone(ti, td, (across * .35f + axis * .8f + palm * .2f).normalized);
        }

        /// The cigar between the right index and middle fingers, its point GripZ in the gap at `grip`, its axis along `rot`'s forward (out of the back
        /// of the hand, the bite end on the palm side). The fingers follow the forearm's line (no wrist bent back), then it is blended in by `w`.
        readonly Quaternion[][] pose = { new Quaternion[24], new Quaternion[24], new Quaternion[24] };
        void Grab(Quaternion[] into) { for (int k = 0; k < keepN; k++) into[k] = keepBones[k].localRotation; }
        void Put(Quaternion[] from) { for (int k = 0; k < keepN; k++) keepBones[k].localRotation = from[k]; }

        /// One key pose of the right arm, solved in full from the stand: the cigar between the index and middle fingers with its point GripZ in
        /// the gap at `grip`, its axis along `axisA` (out of the back of the hand). `lockAxis` 1 = at the lips (the fingers point up, square to
        /// the cigar's line in the mouth; the hand bends toward the palm to meet it, never back), 0 = held up (the fingers run straight on from
        /// the forearm and the cigar squares to them: no wrist bent back). The elbow bends toward a fixed guide that never lines up with the arm
        /// in these two poses: down and forward at the lips, down, forward and out held up (clear of his polo).
        void SolveKey(Vector3 grip, Vector3 axisA, float lockAxis, Transform root)
        {
            var ua = look.Bone(HumanBodyBones.RightUpperArm); var la = look.Bone(HumanBodyBones.RightLowerArm); var hd = look.Bone(HumanBodyBones.RightHand);
            if (!ua || !la || !hd || !look.Bone(HumanBodyBones.RightMiddleIntermediate) || !look.Bone(HumanBodyBones.RightIndexIntermediate)
                || !look.Bone(HumanBodyBones.RightMiddleProximal) || !look.Bone(HumanBodyBones.RightIndexProximal) || !look.Bone(HumanBodyBones.RightLittleProximal)) return;
            Vector3 up = root.up, right = root.right, fwd = root.forward;
            var pole = ua.position + Vector3.Lerp(-up * .55f + fwd * .36f + right * .30f, -up * .36f + fwd * .45f + right * .22f, lockAxis);
            var target = grip - up * .075f + axisA * .01f;
            // the hand's turn from a first solve's forearm, then only the wrist's place is iterated (the turn fixed: it converges)
            HubHeroAnimator.Reach(ua, la, hd, target, pole);
            var fore = (hd.position - la.position).normalized;
            var fingers = fore; var sq = Vector3.ProjectOnPlane(fore + up * .8f, axisA);
            if (lockAxis > 0 && sq.sqrMagnitude > 1e-4f) fingers = Vector3.Slerp(fore, sq.normalized, lockAxis).normalized;
            var palm = Vector3.ProjectOnPlane(-axisA, fingers);
            if (palm.sqrMagnitude < 1e-4f) palm = Vector3.ProjectOnPlane(-right, fingers);
            palm.Normalize();
            for (int it = 0; it < 4; it++)
            {
                if (it > 0) HubHeroAnimator.Reach(ua, la, hd, target, pole);
                anim.OrientHand(false, fingers, palm);
                TwoFingerHand();
                target += grip - GapPoint();
            }
        }

        // ---------------------------------------------------------------- lighting up (Adnan: "he needs to light it with a lighter")
        // A chrome flip-top lighter (built from boxes, about 1.35x life size like the cigar): held upright in a loose left fist, the thumb side up.
        // Up in front of the chest -> the lid flips open with a spark and the flame catches -> the flame just under the cigar's foot, circling
        // while he puffs it alight -> the lid snaps shut -> the hand goes down.
        const float LightTime = 4.6f, LW = .050f, LD = .018f, LBody = .050f, LLid = .025f, LChimney = .016f;
        GameObject lighter; Transform lid, lighterFlame; ParticleSystem flame, flare;
        Material caseMat, insideMat;
        bool lidOpen;

        void Light(float s, Transform root)
        {
            Vector3 up = root.up, fwd = root.forward, right = root.right;
            var chest = look.Bone(HumanBodyBones.UpperChest) ?? look.Bone(HumanBodyBones.Chest) ?? root;
            var foot = cigar.FootWorld; var under = foot - up * .05f;
            var start = chest.position + fwd * .30f - right * .02f + up * .04f;
            Vector3 tipTo; float wl;
            float lidTo = lidOpen ? 1 : 0;
            // where the flame point is with the hand where it rests (the stand's pose, before this frame's solve): the hand comes up from there and
            // goes back to it, the arm easing in and out on the same curve (smooth, Adnan 11-29)
            Vector3 restTip = start - up * .25f;
            if (look.Bone(HumanBodyBones.LeftMiddleProximal) && look.Bone(HumanBodyBones.LeftIndexProximal) && look.Bone(HumanBodyBones.LeftLittleProximal)) { LighterFrame(out var rc, out var rr); restTip = FlamePoint(rc, rr); }
            if (s < .7f) { float k = Mathf.SmoothStep(0, 1, s / .7f); wl = k; tipTo = Vector3.Lerp(restTip, start, k) + fwd * .04f * Mathf.Sin(k * Mathf.PI); }
            else if (s < .9f)
            {   // the thumb flips the lid: open, a spark, the flame catches
                wl = 1; tipTo = start + up * .01f * Mathf.Sin((s - .7f) / .2f * Mathf.PI);
                lidTo = Mathf.SmoothStep(0, 1, (s - .7f) / .12f);
                if (!struck && s > .76f) { struck = true; Flame(true); if (flare) flare.Emit(8); }   // (Flame first: it starts the systems)
            }
            else if (s < 1.5f) { wl = 1; lidTo = 1; tipTo = Vector3.Lerp(start, under, Mathf.SmoothStep(0, 1, (s - .9f) / .6f)); }
            else if (s < 3.3f)
            {
                wl = 1; lidTo = 1; float k = (s - 1.5f) / 1.8f;
                tipTo = under + (right * Mathf.Cos(k * Mathf.PI * 4) + fwd * Mathf.Sin(k * Mathf.PI * 4)) * .012f;   // circling under the foot: toasting it round
                cigar.Lit = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .95f, k));
                if (!puffed1 && k > .2f) { puffed1 = true; cigar.Puff(2); }
                if (!puffed2 && k > .5f) { puffed2 = true; cigar.Puff(3); }
                if (!puffed3 && k > .8f) { puffed3 = true; cigar.Puff(4); }
            }
            else if (s < 3.7f)
            {   // away from the cigar, and the lid snaps shut
                wl = 1; float k = (s - 3.3f) / .4f;
                tipTo = Vector3.Lerp(under, start, Mathf.SmoothStep(0, 1, k));
                lidTo = 1 - Mathf.SmoothStep(0, 1, (k - .35f) / .25f);
                if (!flameOut && k > .4f) { flameOut = true; Flame(false); }
            }
            else { float k = Mathf.SmoothStep(0, 1, (s - 3.7f) / .8f); wl = 1 - k; lidTo = 0; tipTo = Vector3.Lerp(start, restTip, k) + fwd * .04f * Mathf.Sin(k * Mathf.PI); }
            lidOpen = lidTo > .5f;
            wL = wl;
            ShowLighter(s > .05f && s < 4.45f);
            if (lid) lid.localRotation = Quaternion.Euler(0, 0, -155f * lidTo);
            SolveLeft(tipTo, root, wl);
        }

        /// The lighter's frame in the left fist: the body's centre, its +Y up the lighter (out of the thumb side), +Z out of the palm.
        /// ADNAN 11-29: "lighter cannot go through the hand it should be held". Its broad face against the palm, its far edge just short of the
        /// knuckles (the fingers wrap round that edge onto the outer face), the top standing out above the index side where the thumb works the lid.
        void LighterFrame(out Vector3 centre, out Quaternion rot)
        {
            var mp = look.Bone(HumanBodyBones.LeftMiddleProximal);
            HandFrame(true, out var ax, out var ac, out var pa);
            centre = mp.position - ax * (LW * .5f + .004f) + pa * (.013f + LD * .5f) + ac * .016f;
            rot = Quaternion.LookRotation(pa, ac);   // +Z out of the palm, +Y up the lighter (the thumb side), its width along the fingers
        }
        static readonly float[] Even = { 1f, 1f, 1f, 1f };
        /// The hand round the lighter: fingers bent about a right angle at the knuckles and again at the middle joints (round its far edge and
        /// back along its outer face), the thumb up its side onto the lid.
        void LighterHand()
        {
            anim.CurlFingers(true, 1, Even, 80f, 80f, 26f);
            HandFrame(true, out var ax, out var ac, out var pa);
            var tp = look.Bone(HumanBodyBones.LeftThumbProximal); var ti = look.Bone(HumanBodyBones.LeftThumbIntermediate); var td = look.Bone(HumanBodyBones.LeftThumbDistal);
            if (tp && ti) HubHeroAnimator.AimBone(tp, ti, (ac * .55f + pa * .65f + ax * .35f).normalized);   // up the lighter's near face...
            if (ti && td) HubHeroAnimator.AimBone(ti, td, (pa * .7f + ax * .6f - ac * .1f).normalized);       // ...then over onto its top (the wheel), not up into the cigar
        }
        Vector3 FlamePoint(Vector3 centre, Quaternion rot) => centre + rot * new Vector3(0, LBody * .5f + LChimney + .01f, 0);

        void SolveLeft(Vector3 tipTo, Transform root, float w)
        {
            var ua = look.Bone(HumanBodyBones.LeftUpperArm); var la = look.Bone(HumanBodyBones.LeftLowerArm); var hd = look.Bone(HumanBodyBones.LeftHand);
            if (!ua || !la || !hd || !look.Bone(HumanBodyBones.LeftMiddleProximal) || !look.Bone(HumanBodyBones.LeftMiddleIntermediate)) return;
            Vector3 up = root.up, right = root.right, fwd = root.forward;
            // the lighter upright (tipped a little toward the cigar) in a loose fist; the palm toward the body, the knuckles out front
            var m = (up * .92f + right * .25f + fwd * .12f).normalized;
            var palmD = Vector3.ProjectOnPlane(-fwd * .6f + right * .5f, m).normalized;
            var fingersD = Vector3.Cross(palmD, m);   // left hand: palm = across x axis, across = m
            // ADNAN 11-29: "it should bend at the elbow in front like a normal person": the elbow down and forward, the forearm rising in front of the body
            var pole = ua.position - up * .36f + fwd * .45f - right * .22f;
            Save(true);
            var target = tipTo - m * .09f - fwd * .02f;
            for (int it = 0; it < 3; it++)
            {
                HubHeroAnimator.Reach(ua, la, hd, target, pole);
                anim.OrientHand(true, fingersD, palmD);
                LighterHand();
                LighterFrame(out var c, out var r);
                target += tipTo - FlamePoint(c, r);
            }
            BlendFromSaved(w);
            if (lighter) { LighterFrame(out var c2, out var r2); lighter.transform.SetPositionAndRotation(c2, r2); }
        }

        void ShowLighter(bool on)
        {
            if (on && !lighter) BuildLighter();
            if (lighter && lighter.activeSelf != on) lighter.SetActive(on);
            if (!on && flame) { var e = flame.emission; e.rateOverTime = 0; }
        }
        void ShowMatch(bool on) => ShowLighter(on);

        void Flame(bool on)
        {
            if (!flame) return;
            if (on) { if (!flame.isPlaying) flame.Play(); if (flare && !flare.isPlaying) flare.Play(); }   // (re-shown, the lighter's systems come back stopped)
            var e = flame.emission; e.rateOverTime = on ? 60 : 0;
        }

        void BuildLighter()
        {
            int layer = look.body ? look.body.gameObject.layer : gameObject.layer;
            lighter = new GameObject("Cigar lighter") { layer = layer };
            lighter.transform.SetParent(look.transform, false);
            caseMat = look.AccessoryMetal("Lighter case (hero)", new Color(.80f, .81f, .84f));      // brushed chrome
            insideMat = look.AccessoryMetal("Lighter chimney (hero)", new Color(.45f, .45f, .47f));
            GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = name; b.layer = layer;
                Kill(b.GetComponent<Collider>()); b.transform.SetParent(parent, false);
                b.transform.localPosition = pos; b.transform.localScale = size;
                var r = b.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On;
                r.renderingLayerMask = look.body ? look.body.renderingLayerMask | HeroRimLight.Layer : r.renderingLayerMask;
                return b;
            }
            Box("Body", lighter.transform, Vector3.zero, new Vector3(LW, LBody, LD), caseMat);
            Box("Chimney", lighter.transform, new Vector3(0, LBody * .5f + LChimney * .5f, 0), new Vector3(LW * .62f, LChimney, LD * .72f), insideMat);
            Box("Wheel", lighter.transform, new Vector3(LW * .2f, LBody * .5f + LChimney * .75f, 0), new Vector3(LW * .14f, LW * .14f, LD * .9f), insideMat);
            // the lid on its hinge (the +X top edge); closed it caps the chimney, open it swings over to the side
            var hinge = new GameObject("Lid hinge") { layer = layer }.transform; hinge.SetParent(lighter.transform, false);
            hinge.localPosition = new Vector3(LW * .5f, LBody * .5f, 0);
            Box("Lid", hinge, new Vector3(-LW * .5f, LLid * .5f + .0005f, 0), new Vector3(LW, LLid, LD), caseMat);
            lid = hinge;
            lighterFlame = new GameObject("Flame") { layer = layer }.transform; lighterFlame.SetParent(lighter.transform, false);
            lighterFlame.localPosition = new Vector3(0, LBody * .5f + LChimney + .006f, 0);
            flame = Particles("Lighter flame", lighterFlame, layer, 50);
            var fm = flame.main; fm.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .3f); fm.startSpeed = new ParticleSystem.MinMaxCurve(.02f, .05f);
            fm.startSize = new ParticleSystem.MinMaxCurve(.018f, .028f); fm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .93f, .6f), new Color(1f, .62f, .2f));
            var fv = flame.velocityOverLifetime; fv.enabled = true; fv.space = ParticleSystemSimulationSpace.World;
            fv.x = new ParticleSystem.MinMaxCurve(0, AnimationCurve.Constant(0, 1, 0)); fv.z = new ParticleSystem.MinMaxCurve(0, AnimationCurve.Constant(0, 1, 0)); fv.y = new ParticleSystem.MinMaxCurve(.24f, AnimationCurve.Linear(0, .5f, 1, 1));
            var fs = flame.sizeOverLifetime; fs.enabled = true; fs.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, .3f));
            var fc = flame.colorOverLifetime; fc.enabled = true; var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(.55f, .75f, 1f), 0), new GradientColorKey(new Color(1f, .9f, .55f), .2f), new GradientColorKey(new Color(1f, .45f, .12f), 1) },
                      new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.85f, .3f), new GradientAlphaKey(0, 1) });   // blue at the wick, yellow, orange tips
            fc.color = g;
            var fe = flame.emission; fe.rateOverTime = 0;
            var fsh = flame.shape; fsh.enabled = true; fsh.shapeType = ParticleSystemShapeType.Sphere; fsh.radius = .003f;
            flare = Particles("Lighter spark", lighterFlame, layer, 12);
            var xm = flare.main; xm.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .4f); xm.startSpeed = new ParticleSystem.MinMaxCurve(.15f, .35f);
            xm.startSize = new ParticleSystem.MinMaxCurve(.003f, .006f); xm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .85f, .4f), new Color(1f, .55f, .15f)); xm.gravityModifier = .3f;
            var xe = flare.emission; xe.rateOverTime = 0;
            var xs = flare.shape; xs.enabled = true; xs.shapeType = ParticleSystemShapeType.Sphere; xs.radius = .002f;
            flame.Play(); flare.Play();
        }

        static ParticleSystem Particles(string name, Transform parent, int layer, int max)
        {
            var go = new GameObject(name) { layer = layer }; go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.loop = true; m.playOnAwake = false; m.maxParticles = max; m.useUnscaledTime = true; m.simulationSpace = ParticleSystemSimulationSpace.World; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = FlameMat; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 2;
            return ps;
        }
        static Material flameShared;
        static Material FlameMat => flameShared ? flameShared : flameShared = new Material(GolfArcade.Game.ShotEffects.ParticleMaterial()) { name = "Match flame", mainTexture = GolfArcade.Game.ShotEffects.Soft(), hideFlags = HideFlags.DontSave };

        void OnDestroy()
        {
            if (lighter) Kill(lighter);
            if (cigar) { cigar.Directed = false; cigar.Lit = 1; cigar.LipsClosed = true; }
        }
        static void Kill(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
