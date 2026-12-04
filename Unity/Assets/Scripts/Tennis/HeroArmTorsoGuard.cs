using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// ARM-TORSO 12-02 (work/armtorso-1202; the outfit rip sweep: "the upper arm itself ends up inside the side of the torso"). The shipped
    /// clearance (HeroClearance) solves the hands, forearms and props and deliberately leaves the clip's own upper-arm intrusion alone
    /// ("only what T adds", UpperArmMargin 0), so in the tennis follow-throughs (BackhandWide / Backhand / Forehand / ForehandOpen) and the
    /// bowling clips the upper arm and the elbow sat 1-4 cm inside the chest / breast and pierced every garment (bare arm skin inside the
    /// chest on sleeveless tops).
    ///
    /// This is the last arm pass of the frame (order 1175: after the clip, HeroPoseSafety, HeroGripPolish's fingers and HeroTossHold, before
    /// HeroPalmSolve and every skin / garment deformer). Each arm swivels about its own shoulder -> wrist line: the wrist is on that line, so the
    /// hand, the racket, the toss ball and the bowling ball keep their exact world place and turn (the hand's world rotation is restored).
    /// The turn minimises what the arm's real skin (the clearance proxy's bare-body table of the upper arm, from 35 % of its length to the
    /// elbow, and the forearm next to the elbow) has inside the hero's real torso skin (spine / chest / upper chest / hips / the far
    /// clavicle), a SkinGap (1 cm) margin wanted lightly, the size of the turn, a change of side and the change from last frame; head and
    /// neck are only never pushed deeper (an arm beside the ear is natural). An arm that is clear is never touched (it eases back to the
    /// clip's own elbow). Growth of the needed turn is followed at once, releases and side changes through a critically damped spring.
    /// It only acts on what the caller marks as correctable (tennis strokes / serve / overhead, the bowling Bowl_* clips: `share`); emotes,
    /// intros, point reactions, runs, split steps, recover and ReadyIdle stay exactly as shipped. ARM_TORSO_1202=0 (environment) switches it off.
    [DefaultExecutionOrder(1175), DisallowMultipleComponent]
    public sealed class HeroArmTorsoGuard : MonoBehaviour
    {
        public static bool Enabled = Environment.GetEnvironmentVariable("ARM_TORSO_1202") != "0";
        /// s the share takes to fall to zero (a stroke ending eases the correction out)
        public static float ShareFade = .12f;
        /// the pass last frame, ms (COST gate); the most in one frame since load
        public double LastMs { get; private set; }
        public static double PeakMs;
        /// IDENTICAL CONTACT diagnostics: how far this pass moved a hand or the racket grip last frame / ever (m, deg).
        public float LastHandShift { get; private set; }
        public float LastHandTurn { get; private set; }
        public static float MaxHandShift, MaxHandTurn;
        static readonly System.Diagnostics.Stopwatch timer = new System.Diagnostics.Stopwatch();
        /// Films / tests only: >= 0 replaces every caller's share (a sampled pose with the driver switched off).
        public static float ForceShare = -1;

        public MatchHeroLook look;
        readonly List<Func<float>> shares = new List<Func<float>>();
        /// BAKE 12-03: callers that list the clips on screen (clip name, clip time s, weight) for the baked fix (HeroArmTorsoBake).
        readonly List<Action<List<(string clip, float t, float w)>>> mixes = new List<Action<List<(string clip, float t, float w)>>>();
        readonly List<(string clip, float t, float w)> mixBuf = new List<(string clip, float t, float w)>();
        /// Last frame's baked fix (diagnostics).
        public HeroArmTorsoBake.Fix BakeFix { get; private set; }
        HeroArmTorso solver; Mesh solverBody; int solverSkins;
        float shareNow; HeroForearmTwist twist;
        public HeroArmTorso Solver => solver;
        public float Share => shareNow;
        /// Last frame's applied swivel per arm (deg, 0 left / 1 right) and what the pose needed (diagnostics).
        public readonly float[] Applied = new float[2], Needed = new float[2];

        /// share: 0..1, how much of the arms' pose right now is a clip this pass may correct (several callers: the largest wins).
        public static HeroArmTorsoGuard Attach(MatchHeroLook look, Func<float> share, Action<List<(string clip, float t, float w)>> mix = null)
        {
            if (!look) return null;
            var g = look.GetComponent<HeroArmTorsoGuard>(); if (!g) { g = look.gameObject.AddComponent<HeroArmTorsoGuard>(); g.look = look; }
            if (share != null) g.shares.Add(share);
            if (mix != null) g.mixes.Add(mix);
            return g;
        }

        /// The solver for the hero's current body + garments (rebuilt when the outfit or body changes; the proxy tables are shared per mesh set).
        public HeroArmTorso SolverNow()
        {
            if (!look || !look.body) return null;
            int skins = 0; foreach (var s in look.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (s.enabled && s.sharedMesh) skins += s.sharedMesh.GetInstanceID() & 0xffff;
            if (solver == null || solverBody != look.body.sharedMesh || solverSkins != skins)
            {
                solver = new HeroArmTorso(look, background: Application.isPlaying); solverBody = look.body.sharedMesh; solverSkins = skins;
            }
            return solver.Ready ? solver : null;
        }

        /// Exact small turn (deg): the largest chord of the rotated axes (Quaternion.Angle reads ~0.16 deg for a 1e-6 dot round-off).
        static float Turn(Quaternion a, Quaternion b) => 2 * Mathf.Asin(Mathf.Min(1, Mathf.Max(Vector3.Distance(a * Vector3.right, b * Vector3.right), Mathf.Max(Vector3.Distance(a * Vector3.up, b * Vector3.up), Vector3.Distance(a * Vector3.forward, b * Vector3.forward))) * .5f)) * Mathf.Rad2Deg;
        void LateUpdate()
        {
            if (!look) return;
            bool bake = HeroArmTorsoBake.Enabled && mixes.Count > 0;
            if (!Enabled && !bake) return;
            float want = 0; for (int i = 0; i < shares.Count; i++) { float v = 0; try { v = shares[i](); } catch { } if (v > want) want = v; }
            if (ForceShare >= 0) want = ForceShare;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            shareNow = want > shareNow ? want : Mathf.MoveTowards(shareNow, want, dt / ShareFade);   // (on at once, off over ShareFade)
            var fix = new HeroArmTorsoBake.Fix();
            if (bake) { mixBuf.Clear(); foreach (var m in mixes) { try { m(mixBuf); } catch { } } fix = HeroArmTorsoBake.Mix(look.female, mixBuf); }
            BakeFix = fix;
            bool net = Enabled && !(shareNow <= 1e-4f && Mathf.Abs(Applied[0]) < .01f && Mathf.Abs(Applied[1]) < .01f);
            if (!net) Applied[0] = Applied[1] = 0;
            if (!net && !fix.Any) return;
            var s = SolverNow(); if (s == null) return;
            var lh = look.Bone(HumanBodyBones.LeftHand); var rh = look.Bone(HumanBodyBones.RightHand); var g = look.racketGrip;
            Vector3 lp = lh ? lh.position : default, rp = rh ? rh.position : default, gp = g ? g.position : default; Quaternion lq = lh ? lh.rotation : default, rq = rh ? rh.rotation : default, gq = g ? g.rotation : default;
            timer.Restart(); bool moved = false;
            if (fix.Any && s.ApplyFixSafe(fix.yaw, fix.roll, fix.swL, fix.swR, fix.pro) >= 0) moved = true;
            if (net) moved |= s.Step(shareNow, dt, Applied, Needed);
            timer.Stop();
            // IDENTICAL CONTACT: what this pass moved the hands and the racket by this frame (m / deg; must stay 0 to float precision)
            LastHandShift = Mathf.Max(lh ? Vector3.Distance(lp, lh.position) : 0, rh ? Vector3.Distance(rp, rh.position) : 0, g ? Vector3.Distance(gp, g.position) : 0);
            LastHandTurn = Mathf.Max(lh ? Turn(lq, lh.rotation) : 0, rh ? Turn(rq, rh.rotation) : 0, g ? Turn(gq, g.rotation) : 0);
            if (LastHandShift > MaxHandShift) MaxHandShift = LastHandShift; if (LastHandTurn > MaxHandTurn) MaxHandTurn = LastHandTurn;
            LastMs = timer.Elapsed.TotalMilliseconds; if (LastMs > PeakMs) PeakMs = LastMs;
            if (moved) { if (!twist && look.body) twist = look.body.GetComponent<HeroForearmTwist>(); if (twist) twist.Refresh(); }   // the forearm skin helpers follow the wrist's new turn on the forearm
        }
    }

    /// The arm-vs-torso measure and the swivel solve (stateless per pose; HeroArmTorsoGuard adds the time smoothing). Tools / tests use it directly.
    public sealed class HeroArmTorso
    {
        /// m the arm's skin is kept outside the torso's skin; m the sleeve / bare arm is kept outside the worn top
        public static float SkinGap = .01f, OuterGap = .003f, MaxSwivel = 90f;
        /// share of the upper arm (from the shoulder) that is not checked: the shoulder joint and the armpit belong to both
        public static float UpperFrom = .35f, ForeTo = .25f;

        public readonly MatchHeroLook look;
        public readonly HeroClearanceProxy proxy;
        bool built;
        sealed class Arm
        {
            public int side; public Transform clav, upper, lower, hand;
            public Vector3[] skinU, outerU, skinF, outerF;            // solve samples (bone local)
            public Vector3[] fullSkinU, fullOuterU, fullSkinF, fullOuterF;   // measure samples (every node)
            public HeroClearanceProxy.Capsule[] body;                 // the torso pieces this arm is kept out of
            public HeroClearanceProxy.Capsule[] avoid;                // head and neck: an arm beside the ear is natural (serve, overhead, bowling finish), only never pushed deeper
            public int lastSign;
        }
        readonly Arm[] arms = new Arm[2];
        readonly List<HeroClearanceProxy.Capsule> bodyAll = new List<HeroClearanceProxy.Capsule>();

        public HeroArmTorso(MatchHeroLook look, bool background = false) { this.look = look; proxy = new HeroClearanceProxy(look, background); }
        public bool Ready => built || proxy.Ready && Build();

        bool Build()
        {
            bodyAll.Clear();
            foreach (var c in proxy.capsules)
                if (c != null && (c.part == HeroClearanceProxy.Part.Torso || c.part == HeroClearanceProxy.Part.Pelvis)) bodyAll.Add(c);
            var avoid = new List<HeroClearanceProxy.Capsule>();
            foreach (var c in proxy.capsules) if (c != null && (c.part == HeroClearanceProxy.Part.Neck || c.part == HeroClearanceProxy.Part.Head)) avoid.Add(c);
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0; int side = left ? -1 : 1;
                var a = new Arm { side = side, upper = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), lower = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), hand = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand), clav = look.Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder) };
                if (!a.upper || !a.lower || !a.hand) { arms[s] = null; continue; }
                var cu = proxy.Of(a.upper); var cf = proxy.Of(a.lower);
                if (cu == null) { arms[s] = null; continue; }
                var b = new List<HeroClearanceProxy.Capsule>(bodyAll);
                foreach (var c in proxy.capsules) if (c != null && c.part == HeroClearanceProxy.Part.Clavicle && c.side == -side) b.Add(c);   // the far shoulder (an arm across the chest)
                a.body = b.ToArray(); a.avoid = avoid.ToArray();
                a.skinU = Nodes(cu, false, true, 3, 4); a.outerU = Nodes(cu, true, true, 3, 4);
                a.fullSkinU = Nodes(cu, false, true, 1, 1); a.fullOuterU = Nodes(cu, true, true, 1, 1);
                if (cf != null) { a.skinF = Nodes(cf, false, false, 2, 4); a.outerF = Nodes(cf, true, false, 2, 4); a.fullSkinF = Nodes(cf, false, false, 1, 1); a.fullOuterF = Nodes(cf, true, false, 1, 1); }
                else a.skinF = a.outerF = a.fullSkinF = a.fullOuterF = new Vector3[0];
                arms[s] = a;
            }
            return built = true;
        }

        /// The proxy table's surface nodes (bone local): upper arm = from UpperFrom of the core to the elbow cap; forearm = its elbow cap and first ForeTo.
        static Vector3[] Nodes(HeroClearanceProxy.Capsule c, bool garments, bool upper, int rowStep, int colStep)
        {
            var R = garments ? c.R : c.Rb; var list = new List<Vector3>();
            for (int r = 0; r < c.Rows; r++)
            {
                bool take;
                if (upper) take = r >= c.J + Mathf.CeilToInt(UpperFrom * c.K) && r < c.Rows - 1;
                else take = r > 0 && r <= c.J + Mathf.FloorToInt(ForeTo * c.K);
                if (!take || (r % rowStep != 0 && r != c.J + c.K)) continue;
                for (int q = 0; q < c.M; q += colStep)
                {
                    Ray(c, r, q, out var o, out var d);
                    list.Add(o + d * R[r * c.M + q]);
                }
            }
            return list.ToArray();
        }
        static void Ray(HeroClearanceProxy.Capsule c, float row, float col, out Vector3 origin, out Vector3 dir)
        {
            float th = col / c.M * 2 * Mathf.PI;
            var perp = (c.e1 * (c.ea * Mathf.Cos(th)) + c.e2 * (c.eb * Mathf.Sin(th))).normalized;
            if (row <= c.J) { float phi = row / c.J * .5f * Mathf.PI; origin = c.a; dir = -c.axis * Mathf.Cos(phi) + perp * Mathf.Sin(phi); }
            else if (row >= c.J + c.K) { float phi = (c.Rows - 1 - row) / c.J * .5f * Mathf.PI; origin = c.a + c.axis * c.length; dir = c.axis * Mathf.Cos(phi) + perp * Mathf.Sin(phi); }
            else { origin = c.a + c.axis * ((row - c.J) / c.K * c.length); dir = perp; }
        }

        // ---------------------------------------------------------------- per frame
        Vector3[] wSkin = new Vector3[0], wOuter = new Vector3[0]; float[] avoidBase;
        int nSkin, nOuter;
        void Gather(Arm a, bool full)
        {
            var su = full ? a.fullSkinU : a.skinU; var ou = full ? a.fullOuterU : a.outerU; var sf = full ? a.fullSkinF : a.skinF; var of = full ? a.fullOuterF : a.outerF;
            nSkin = su.Length + sf.Length; nOuter = full ? ou.Length + of.Length : 0;   // (the solve: skin only; the sleeve follows it 1:1 in every measured frame)
            if (wSkin.Length < nSkin) wSkin = new Vector3[nSkin]; if (wOuter.Length < nOuter) wOuter = new Vector3[nOuter];
            var mu = a.upper.localToWorldMatrix; var mf = a.lower.localToWorldMatrix;
            int k = 0; foreach (var p in su) wSkin[k++] = mu.MultiplyPoint3x4(p); foreach (var p in sf) wSkin[k++] = mf.MultiplyPoint3x4(p);
            if (full) { k = 0; foreach (var p in ou) wOuter[k++] = mu.MultiplyPoint3x4(p); foreach (var p in of) wOuter[k++] = mf.MultiplyPoint3x4(p); }
        }
        static float BodyDepth(HeroClearanceProxy.Capsule[] body, Vector3 p, bool garments)
        {
            float worst = -1;
            for (int i = 0; i < body.Length; i++) { float d = HeroClearanceProxy.Depth(body[i], p, garments, out _); if (d > worst) worst = d; }
            return worst;
        }
        /// Cost of the arm turned `deg` about S->W (the gathered samples): skin inside the torso skin and sleeve inside the top count in full, the
        /// part of the SkinGap / OuterGap margin that is missing counts GapWeight (a margin is wanted, a resting contact is not worth a big turn).
        float Cost(Arm a, Vector3 S, Vector3 axis, float deg, out float skin, out float outer)
        {
            var q = Quaternion.AngleAxis(deg, axis); float cost = 0; skin = outer = -1;
            for (int i = 0; i < nSkin; i++)
            {
                var p = S + q * (wSkin[i] - S);
                float d = BodyDepth(a.body, p, false); if (d > skin) skin = d;
                if (d > 0) cost += d * d; float g = d + SkinGap; if (g > 0) cost += GapWeight * g * g;
                if (avoidBase != null) { float h = BodyDepth(a.avoid, p, false) - Mathf.Max(0, avoidBase[i]); if (h > 0) cost += h * h; }   // the head / neck: never deeper than the clip has it
            }
            for (int i = 0; i < nOuter; i++)
            {
                float d = BodyDepth(a.body, S + q * (wOuter[i] - S), true); if (d > outer) outer = d;
                if (d > 0) cost += d * d; float g = d + OuterGap; if (g > 0) cost += GapWeight * g * g;
            }
            return cost;
        }
        void RefreshBody() { foreach (var a in arms) if (a != null) { foreach (var c in a.body) proxy.Refresh(c); foreach (var c in a.avoid) proxy.Refresh(c); } }

        public struct ArmDepth { public float skin, outer; public string where; }
        /// Deepest arm skin inside the torso skin (m, > 0 = inside; -skin = the clearance) and sleeve inside the top, every node, now.
        public ArmDepth Measure(int s)
        {
            var r = new ArmDepth { skin = -1, outer = -1, where = "" }; var a = arms[s]; if (!Ready || a == null) return r;
            RefreshBody(); Gather(a, true);
            for (int i = 0; i < nSkin; i++)
                for (int j = 0; j < a.body.Length; j++) { float d = HeroClearanceProxy.Depth(a.body[j], wSkin[i], false, out _); if (d > r.skin) { r.skin = d; r.where = (i < a.fullSkinU.Length ? "upper>" : "elbow>") + a.body[j].name; } }
            for (int i = 0; i < nOuter; i++) { float d = BodyDepth(a.body, wOuter[i], true); if (d > r.outer) r.outer = d; }
            return r;
        }
        /// World skin nodes of the arm now with their depth (proof renders).
        public IEnumerable<(Vector3 p, float depth)> SkinNodes(int s)
        {
            var a = arms[s]; if (!Ready || a == null) yield break;
            RefreshBody(); Gather(a, true);
            var copy = new Vector3[nSkin]; Array.Copy(wSkin, copy, nSkin);
            foreach (var p in copy) yield return (p, BodyDepth(a.body, p, false));
        }

        /// The swivel (deg, signed about S->W) for this pose: the turn that minimises what stays inside (100 x sqrt(cost), ~cm) + the size of the
        /// turn ((deg / TurnScale)^2: a small arm change is preferred to a perfect margin) + a change of side (FlipCost: the elbow would swing across)
        /// + the change from the turn on screen ((deg - now) / ChangeScale)^2. NaN: the arm is clear (and its margin kept) as the clip has it.
        public static float GapWeight = .15f, TurnScale = 35f, FlipCost = 1.5f, ChangeScale = 70f, ScanStep = 10f;
        float[] avoidBuf = new float[0]; Arm jA; Vector3 jS, jAx; float jNow;
        float J(float deg)
        {
            float c = Cost(jA, jS, jAx, deg, out _, out _); float t = deg / TurnScale, ch = (deg - jNow) / ChangeScale;
            return 100 * Mathf.Sqrt(c) + t * t + ch * ch + (jA.lastSign != 0 && deg * jA.lastSign < -1e-3f ? FlipCost : 0);
        }
        public float Need(int s, out bool partial, float now = 0)
        {
            partial = false; var a = arms[s]; if (!Ready || a == null) return float.NaN;
            Vector3 S = a.upper.position, W = a.hand.position, ax = W - S; if (ax.sqrMagnitude < 1e-6f) return float.NaN; ax.Normalize();
            Gather(a, false); avoidBase = null;
            float c0 = Cost(a, S, ax, 0, out _, out _); if (c0 <= 0) return float.NaN;
            if (avoidBuf.Length < nSkin) avoidBuf = new float[nSkin];
            for (int i = 0; i < nSkin; i++) avoidBuf[i] = BodyDepth(a.avoid, wSkin[i], false);
            avoidBase = avoidBuf; jA = a; jS = S; jAx = ax; jNow = now;
            float best = 0, bestJ = J(0);
            for (float d = -MaxSwivel; d <= MaxSwivel + 1e-3f; d += ScanStep) { if (Mathf.Abs(d) < 1e-3f) continue; float j = J(d); if (j < bestJ) { bestJ = j; best = d; } }
            if (Mathf.Abs(best) < 1e-3f) { partial = true; return 0; }   // no turn helps (a straight arm): the shoulder may (ClavSearch)
            float lo = best - ScanStep, hi = best + ScanStep;   // ternary refine: continuous in the pose (no 5-degree steps)
            for (int i = 0; i < 7; i++) { float m1 = Mathf.Lerp(lo, hi, 1f / 3), m2 = Mathf.Lerp(lo, hi, 2f / 3); if (J(m1) < J(m2)) hi = m2; else lo = m1; }
            best = (lo + hi) * .5f;
            partial = Cost(a, S, ax, best, out _, out _) > 0;
            return best;
        }

        /// Turns the arm `deg` about its shoulder -> wrist line (the hand keeps its world place and rotation).
        public void Swivel(int s, float deg)
        {
            var a = arms[s]; if (a == null || Mathf.Abs(deg) < 1e-4f) return;
            Vector3 S = a.upper.position, ax = a.hand.position - S; if (ax.sqrMagnitude < 1e-8f) return;
            var keep = a.hand.rotation;
            a.upper.rotation = Quaternion.AngleAxis(deg, ax.normalized) * a.upper.rotation;
            a.hand.rotation = keep;
        }

        // ---------------------------------------------------------------- the shoulder, only when the swivel cannot clear the arm
        /// m of real skin penetration the best swivel may leave before the clavicle helps; degrees the clavicle may lift / bring the shoulder
        /// forward / take it back; its cost scale (deg). The arm is re-solved to the SAME wrist (two-bone, the elbow kept on its side), the hand
        /// keeps its world rotation; a shoulder from which the wrist cannot be reached exactly is never used.
        /// OFF by default (12-03, proof_female films): any clavicle move pulled the tee's back over the shoulder blade and fed the tee's arm-raise
        /// correctives (the hem lifted off the shorts), visible rips the swivel never causes, and 8 degrees took the worst straight-arm frame
        /// (her SliceApproach) only from 7.5 to 6.1 cm. ARM_TORSO_SHOULDER=1 switches it on for experiments.
        public static bool Shoulder = System.Environment.GetEnvironmentVariable("ARM_TORSO_SHOULDER") == "1";
        public static float ClavStart = .003f, ClavLift = 8f, ClavForward = 8f, ClavBack = 5f, ClavScale = 6f;
        static readonly float[] LiftSteps = { 0, 4, 8 }, FwdSteps = { -5, 0, 4, 8 }, ClavSwivel = { -12, 0, 12 };
        bool PoseClav(Arm a, float lift, float fwd, Vector3 W, Quaternion handRot, Vector3 hinge, Vector3 up, Vector3 front)
        {
            if (!a.clav || (Mathf.Abs(lift) < 1e-3f && Mathf.Abs(fwd) < 1e-3f)) return true;
            var C = a.clav.position; var v = a.upper.position - C; if (v.sqrMagnitude < 1e-8f) return false;
            var axL = Vector3.Cross(v, up); var axF = Vector3.Cross(v, front); if (axL.sqrMagnitude < 1e-10f || axF.sqrMagnitude < 1e-10f) return false;
            a.clav.rotation = Quaternion.AngleAxis(fwd, axF.normalized) * Quaternion.AngleAxis(lift, axL.normalized) * a.clav.rotation;
            float la = Vector3.Distance(a.upper.position, a.lower.position), lb = Vector3.Distance(a.lower.position, a.hand.position);
            if (Vector3.Distance(a.upper.position, W) > la + lb - 2e-4f) return false;   // a straight arm would leave the wrist behind
            HeroPoseSafety.Solve(a.upper, a.lower, a.hand, W, hinge);
            // the two-bone solve lands within ~0.05 mm in one pass (float); two more passes put the wrist back on W to float precision
            for (int i = 0; i < 2 && (a.hand.position - W).sqrMagnitude > 1e-12f; i++)
            {
                var E = a.lower.position;
                a.lower.rotation = Quaternion.FromToRotation(a.hand.position - E, W - E) * a.lower.rotation;
                if ((a.hand.position - W).sqrMagnitude > 1e-12f) HeroPoseSafety.Solve(a.upper, a.lower, a.hand, W, hinge);
            }
            a.hand.rotation = handRot;
            return (a.hand.position - W).sqrMagnitude < 1e-10f;   // (0.01 mm)
        }
        struct Pose { public Quaternion c, u, l, h; }
        static Pose Keep(Arm a) => new Pose { c = a.clav ? a.clav.localRotation : Quaternion.identity, u = a.upper.localRotation, l = a.lower.localRotation, h = a.hand.rotation };
        static void Put(Arm a, Pose p) { if (a.clav) a.clav.localRotation = p.c; a.upper.localRotation = p.u; a.lower.localRotation = p.l; a.hand.rotation = p.h; }
        void Frame(out Vector3 up, out Vector3 front)
        {
            var hips = look.Bone(HumanBodyBones.Hips); var l = arms[0] != null ? arms[0].upper.position : look.transform.position; var r = arms[1] != null ? arms[1].upper.position : look.transform.position;
            up = ((l + r) * .5f - (hips ? hips.position : look.transform.position)).normalized; var across = Vector3.ProjectOnPlane(r - l, up).normalized;
            front = Vector3.Cross(across, up).normalized;
        }
        /// The clavicle (lift, forward) and swivel that leave the least inside, when the swivel alone leaves more than ClavStart (pose restored).
        bool ClavSearch(int s, float swivel0, float now, out float lift, out float fwd, out float swivel)
        {
            lift = fwd = 0; swivel = swivel0; var a = arms[s]; if (!a.clav) return false;
            Vector3 S = a.upper.position, W = a.hand.position, ax = (W - S).normalized;
            Cost(a, S, ax, swivel0, out float left, out _); if (left <= ClavStart) return false;
            var keep = Keep(a); var hinge = Vector3.Cross(a.lower.position - S, W - a.lower.position); Frame(out var up, out var front);
            float bestJ = J(swivel0), cl = 0, cf = 0, cs = swivel0; bool found = false;
            foreach (var e in LiftSteps) foreach (var f in FwdSteps)
                {
                    if ((e == 0 && f == 0) || e > ClavLift || f > ClavForward || -f > ClavBack) continue;
                    bool ok = PoseClav(a, e, f, W, keep.h, hinge, up, front);
                    if (ok)
                    {
                        Gather(a, false); jS = a.upper.position; jAx = (W - jS).normalized; jNow = now;
                        float pen = (e / ClavScale) * (e / ClavScale) + (f / ClavScale) * (f / ClavScale);
                        foreach (var d in ClavSwivel)
                        {
                            float th = Mathf.Clamp(swivel0 + d, -MaxSwivel, MaxSwivel), j = J(th) + pen;
                            if (j < bestJ - 1e-4f) { bestJ = j; cl = e; cf = f; cs = th; found = true; }
                        }
                    }
                    Put(a, keep);
                }
            Gather(a, false); jS = S; jAx = ax;
            if (found) { lift = cl; fwd = cf; swivel = cs; }
            return found;
        }

        // ---------------------------------------------------------------- BAKE 12-03: the offline correction (upper-torso turn + elbow swivel)
        Transform[] spineChain; Transform neckBone;
        Transform[] SpineChain()
        {
            if (spineChain == null)
            {
                var l = new List<Transform>(); foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest }) { var t = look.Bone(b); if (t) l.Add(t); }
                spineChain = l.ToArray(); neckBone = look.Bone(HumanBodyBones.Neck);
            }
            return spineChain;
        }
        /// Re-reaches the arm to wrist W from where its shoulder is now (two-bone, elbow kept on `hinge`'s side), the hand's world rotation kept.
        /// False when W is out of reach (a straight arm would leave the wrist behind).
        bool Reach(Arm a, Vector3 W, Quaternion handRot, Vector3 hinge)
        {
            float la = Vector3.Distance(a.upper.position, a.lower.position), lb = Vector3.Distance(a.lower.position, a.hand.position);
            if (Vector3.Distance(a.upper.position, W) > la + lb - 2e-4f) return false;
            HeroPoseSafety.Solve(a.upper, a.lower, a.hand, W, hinge);
            for (int i = 0; i < 2 && (a.hand.position - W).sqrMagnitude > 1e-12f; i++)
            {
                var E = a.lower.position;
                a.lower.rotation = Quaternion.FromToRotation(a.hand.position - E, W - E) * a.lower.rotation;
                if ((a.hand.position - W).sqrMagnitude > 1e-12f) HeroPoseSafety.Solve(a.upper, a.lower, a.hand, W, hinge);
            }
            a.hand.rotation = handRot;
            return (a.hand.position - W).sqrMagnitude < 1e-10f;
        }
        /// The baked fix: the upper torso turned `yaw` (about the body's up) and `roll` (about its front), spread a third each over Spine / Chest /
        /// UpperChest so no one joint kinks; the neck keeps its world turn (the head looks where it looked); both arms re-reach the same wrists with
        /// the same hand turn (the racket, the ball and every finger stay where the clip has them); then each arm swivels about shoulder -> wrist.
        /// False when a wrist is out of reach from the turned shoulders (callers restore the pose, see Snapshot / Restore).
        /// pro: both shoulders brought forward (clavicle protraction, deg) - the only move that clears a straight arm across the chest, since it
        /// takes the shoulder TOWARD the wrist (a torso turn alone would leave the wrist out of reach).
        public bool ApplyFix(float yaw, float roll, float swL, float swR, float pro = 0)
        {
            if (!Ready) return false;
            bool ok = true;
            if (Mathf.Abs(yaw) > 1e-3f || Mathf.Abs(roll) > 1e-3f || Mathf.Abs(pro) > 1e-3f)
            {
                var chain = SpineChain(); if (chain.Length == 0) return false;
                Frame(out var up, out var front);
                var W = new Vector3[2]; var H = new Quaternion[2]; var hinge = new Vector3[2];
                for (int s = 0; s < 2; s++) { var a = arms[s]; if (a == null) continue; W[s] = a.hand.position; H[s] = a.hand.rotation; hinge[s] = Vector3.Cross(a.lower.position - a.upper.position, W[s] - a.lower.position); }
                var nq = neckBone ? neckBone.rotation : Quaternion.identity;
                var q = Quaternion.AngleAxis(roll / chain.Length, front) * Quaternion.AngleAxis(yaw / chain.Length, up);
                foreach (var b in chain) b.rotation = q * b.rotation;
                if (neckBone) neckBone.rotation = nq;
                if (Mathf.Abs(pro) > 1e-3f)
                {
                    var f2 = q * q * q * front;   // (the turned chest's front)
                    foreach (var a in arms)
                    {
                        if (a == null || !a.clav) continue;
                        var v = a.upper.position - a.clav.position; var axF = Vector3.Cross(v, f2);
                        if (axF.sqrMagnitude > 1e-10f) a.clav.rotation = Quaternion.AngleAxis(pro, axF.normalized) * a.clav.rotation;
                    }
                }
                for (int s = 0; s < 2; s++) { var a = arms[s]; if (a == null) continue; if (!Reach(a, W[s], H[s], hinge[s])) ok = false; }
            }
            if (Mathf.Abs(swL) > 1e-4f) Swivel(0, swL);
            if (Mathf.Abs(swR) > 1e-4f) Swivel(1, swR);
            return ok;
        }
        /// ApplyFix that never drops the swivel: when a wrist would be out of reach (a value between two reachable cells of the bake grid can
        /// miss by a hair), the torso / shoulder part is shrunk (75, 50, 25 %, none) and the swivels kept. Returns the share of the torso part used.
        public float ApplyFixSafe(float yaw, float roll, float swL, float swR, float pro)
        {
            var keep = Snapshot();
            foreach (var k in new[] { 1f, .75f, .5f, .25f, 0f })
            {
                if (k < 1) Restore(keep);
                if (ApplyFix(yaw * k, roll * k, swL, swR, pro * k)) return k;
            }
            Restore(keep); return -1;
        }
        /// The local rotations ApplyFix / Step may change (spine chain, neck, both arms with the clavicles), for the scorer and the tests.
        public Quaternion[] Snapshot()
        {
            var list = new List<Quaternion>(); foreach (var b in SpineChain()) list.Add(b.localRotation); list.Add(neckBone ? neckBone.localRotation : Quaternion.identity);
            foreach (var a in arms) { if (a == null) continue; list.Add(a.clav ? a.clav.localRotation : Quaternion.identity); list.Add(a.upper.localRotation); list.Add(a.lower.localRotation); list.Add(a.hand.localRotation); }
            return list.ToArray();
        }
        public void Restore(Quaternion[] p)
        {
            int k = 0; foreach (var b in SpineChain()) b.localRotation = p[k++]; if (neckBone) neckBone.localRotation = p[k]; k++;
            foreach (var a in arms) { if (a == null) continue; if (a.clav) a.clav.localRotation = p[k]; k++; a.upper.localRotation = p[k++]; a.lower.localRotation = p[k++]; a.hand.localRotation = p[k++]; }
        }
        /// Scorer: the head / neck depth of the arm's solve samples now (the clip's own: a swivel may never take the arm deeper there).
        public float[] AvoidNow(int s, bool full = false)
        {
            var a = arms[s]; if (!Ready || a == null) return new float[0];
            RefreshBody(); Gather(a, full); var r = new float[nSkin];
            for (int i = 0; i < nSkin; i++) r[i] = BodyDepth(a.avoid, wSkin[i], false);
            return r;
        }
        /// Scorer: for each swivel (deg) of the arm from the pose now, the solve cost (Cost: depth^2 + GapWeight x missing margin^2 + head / neck
        /// deeper than `avoid`) and the deepest skin (m, > 0 inside).
        /// full: every node of the measure (+ the sleeve inside the top), as the gates count; else the solve's thinned set.
        public void ScoreSwivels(int s, float[] swivels, float[] avoid, float[] cost, float[] skin, bool full = false)
        {
            var a = arms[s]; if (!Ready || a == null) { for (int i = 0; i < swivels.Length; i++) { cost[i] = 0; skin[i] = -1; } return; }
            RefreshBody(); Gather(a, full);
            Vector3 S = a.upper.position, ax = a.hand.position - S; if (ax.sqrMagnitude < 1e-8f) ax = Vector3.up; ax.Normalize();
            avoidBase = avoid != null && avoid.Length >= nSkin ? avoid : null;
            for (int i = 0; i < swivels.Length; i++) cost[i] = Cost(a, S, ax, swivels[i], out skin[i], out _);
            avoidBase = null;
        }

        /// One frame: needed turn x share, smoothed by a critically damped spring (SmoothTime; dt <= 0: a diagnostic pose, solved as is). True when an arm was turned.
        /// BAKE 12-03: the baked fix carries the strokes (<= 300 deg/s); this pass is only the safety net for what blends leave, so it moves at most
        /// RiseRate / MaxRate (60 deg/s, eased): together never more than 360 deg/s - no elbow snap.
        public static float SmoothTime = .06f, MaxRate = 60f, RiseRate = 60f, ClavSmooth = .03f, FullFrom = .25f;
        readonly float[] vel = new float[2], lift = new float[2], fwd = new float[2], vLift = new float[2], vFwd = new float[2];
        /// Last frame's clavicle lift / forward per arm (deg, diagnostics).
        public float LiftOf(int s) => lift[s];
        public float ForwardOf(int s) => fwd[s];
        public bool Step(float share, float dt, float[] applied, float[] needed)
        {
            if (!Ready) return false; RefreshBody(); bool moved = false;
            for (int s = 0; s < 2; s++)
            {
                var a = arms[s]; if (a == null) continue;
                a.lastSign = Mathf.Abs(applied[s]) > .5f ? (applied[s] > 0 ? 1 : -1) : 0;   // the side the elbow is on now
                float now = share > 1e-3f ? applied[s] / Mathf.Max(share, .05f) : 0;
                bool partial = false; float need = share > 1e-4f ? Need(s, out partial, dt > 0 ? now : 0) : float.NaN;
                float tl = 0, tf = 0;
                if (share > 1e-4f)
                {
                    if (Shoulder && !float.IsNaN(need) && partial && ClavSearch(s, need, dt > 0 ? now : 0, out float cl, out float cf, out float cs)) { tl = cl; tf = cf; need = cs; }
                }
                if (float.IsNaN(need)) need = 0;
                // the arms on screen are the stroke's once it carries FullFrom of the pose (a finish easing out over a run still has the stroke's arms): full correction from there
                needed[s] = need; float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(share / FullFrom)), target = need * k, cur = applied[s];
                tl *= k; tf *= k;
                if (dt <= 0) { cur = target; vel[s] = 0; lift[s] = tl; fwd[s] = tf; vLift[s] = vFwd[s] = 0; }
                else
                {
                    // more turn needed on the same side: follow the pose at once (the need is continuous in the pose; a lag left the arm inside for
                    // 1-2 frames of the fastest volleys); less, or the other side: the spring (no jump back, no snap across)
                    if (target * cur >= 0 && Mathf.Abs(target) >= Mathf.Abs(cur)) { float was = cur; cur = Mathf.MoveTowards(cur, target, RiseRate * dt); vel[s] = (cur - was) / dt; }
                    else cur = Mathf.SmoothDamp(cur, target, ref vel[s], SmoothTime, MaxRate, dt);
                    lift[s] = Mathf.SmoothDamp(lift[s], tl, ref vLift[s], ClavSmooth, 300f, dt); fwd[s] = Mathf.SmoothDamp(fwd[s], tf, ref vFwd[s], ClavSmooth, 300f, dt);
                }
                if (Mathf.Abs(cur) < .02f && Mathf.Abs(target) < 1e-4f) { cur = 0; vel[s] = 0; }
                if (Mathf.Abs(lift[s]) < .01f && tl == 0) { lift[s] = 0; vLift[s] = 0; }
                if (Mathf.Abs(fwd[s]) < .01f && tf == 0) { fwd[s] = 0; vFwd[s] = 0; }
                applied[s] = cur;
                if (lift[s] != 0 || fwd[s] != 0)
                {
                    Frame(out var up, out var front); var keep = Keep(a); var W = a.hand.position;
                    var hinge = Vector3.Cross(a.lower.position - a.upper.position, W - a.lower.position);
                    if (!PoseClav(a, lift[s], fwd[s], W, keep.h, hinge, up, front)) { Put(a, keep); lift[s] = fwd[s] = vLift[s] = vFwd[s] = 0; }   // (the eased shoulder could not reach: none)
                    else moved = true;
                }
                if (Mathf.Abs(cur) > 1e-3f) { Swivel(s, cur); moved = true; }
            }
            return moved;
        }
    }
}
