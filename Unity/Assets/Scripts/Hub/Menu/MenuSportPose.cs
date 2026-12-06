using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using GolfArcade.Tennis;
using GolfArcade.Game;
using GolfArcade.Bowling;

namespace GolfArcade.Hub.Menu
{
    /// MENU POSES 12-04 (installed from the 12-02 proposal, work/menu-poses-1202 -> work/menu-poses-1204): the menu hero holds its sport's
    /// equipment in one of three poses per sport (Adnan 12-02: "make them hold their respective equipment"; "like 3 per sport so it doesnt get
    /// stale: one regular pose just holding the equipment, one action, one sport specific celebration"). Each pose is a held frame of the
    /// game's own clips (nothing new authored, no balls in the action / celebration poses):
    ///   tennis : regular = ReadyIdle arms + racket on the OG idle legs (B) | action = the match Serve at 1.30 s, the toss arm up on its own
    ///            side (never across the face) | celebration = the racket-in-hand fist pump (EmoteFistPump at 40 %)
    ///   golf   : regular = driver address, front-on (the golfer rig's Drive at 0) | action = the held driver finish (Drive 3.30 s + the game's
    ///            wrap behind the head + elbows kept out + balanced over the lead foot) | celebration = the hole-out fist pump (Og_react_win)
    ///   bowling: regular = the ball hugged to the chest (the OG carry) | action = the release follow-through (Bowl_Shot 2.55 s, 3/4)
    ///            | celebration = the strike fist pump (Bowl_React_Strike at 50 %)
    /// The golf address and finish need the club bone: the golfer figure (HeroGolfer, the same body, kit and face) stands in the hub hero's place.
    /// An emote a player asks for plays on the hub hero with the equipment hidden (a visibility toggle only: the emote clips are untouched),
    /// then the pose comes back. MenuPoses picks and rotates the poses; MenuHeroGaze keeps the face on the lens.
    [DefaultExecutionOrder(1000)]
    public sealed class MenuSportPose : MonoBehaviour
    {
        /// One pose: "sport:at:yaw:follow:backoff:ground[:clip[:flags]]" (the 12-02 film's spec). at < 0 = that share of the clip; clip "@A" /
        /// "@B" = the regular variants; flags F face-on (chest to the lens), T toss arm out, R reach forward, C club in hand, P putter, B balance.
        public struct Spec
        {
            public string sport, clip, text; public char variant; public float at, yaw, back; public bool follow, ground, faceOn, toss, reach, club, putter, balance;
            public static Spec Parse(string spec)
            {
                var f = spec.Split(':'); var ci = System.Globalization.CultureInfo.InvariantCulture;
                float F(int i) => f.Length > i && float.TryParse(f[i], System.Globalization.NumberStyles.Float, ci, out var v) ? v : 0;
                string clip = f.Length > 6 ? f[6] : ""; string flags = f.Length > 7 ? f[7] : "";
                return new Spec
                {
                    text = spec, sport = f[0], at = F(1), yaw = F(2), follow = f.Length > 3 && f[3] == "1", back = F(4), ground = f.Length > 5 && f[5] == "1",
                    variant = clip.StartsWith("@") && clip.Length > 1 ? clip[1] : 'X', clip = clip.StartsWith("@") || clip == "" ? null : clip,
                    faceOn = flags.Contains("F"), toss = flags.Contains("T"), reach = flags.Contains("R"), club = flags.Contains("C"), putter = flags.Contains("P"), balance = flags.Contains("B"),
                };
            }
        }

        /// Proof films: per-frame measurements into Gaps / ActionInfo / ActionInfo2 (off in the game: no per-frame strings or probes).
        public static bool Diagnostics;
        /// The golf action's gaze clamp (a turned finish / serve needs more than the idle's 34 deg to bring the face round; 12-02 c measured 55).
        public static float ActionGazeMax = 55;

        public Spec spec; public string sport = "tennis"; public char variant = 'A';
        public bool Follow => spec.follow;
        HubPlayer player; Camera cam;
        MatchHeroLook hooked; HubHeroAnimator anim;
        float clock;
        /// The action id this pose plays on the hub hero (null: the pose is not a playing clip: the bowling hug, the golfer figure).
        string ownId;
        bool inEmote;
        /// An emote is playing over the pose (the equipment is hidden meanwhile).
        public bool InEmote => inEmote;
        /// This phone's own hero: it holds the locker's equipment skins (MenuGear); friends keep the standard gear.
        public bool local;
        public string Gaps = "", ActionInfo = "", ActionInfo2 = "";

        public static MenuSportPose Set(HubPlayer p, Camera cam, Spec s, bool rebuild = false, bool local = false)
        {
            if (!p) return null;
            var m = p.GetComponent<MenuSportPose>(); if (!m) m = p.gameObject.AddComponent<MenuSportPose>();
            m.enabled = true; m.local = local;
            m.player = p; m.cam = cam; m.Teardown(keepGolfer: true); m.spec = s; m.sport = s.sport; m.variant = s.variant;
            p.HideCarry(true);   // the equipment is in the hands now (the locker's back carry comes back with Clear)
            if (!p.SetKitSport(s.sport) && rebuild) p.Rebuild(p.female);
            m.Hook();
            return m;
        }
        /// Back to the plain stand (the Locker: the clothes are not covered), equipment off, the back carry back.
        public static void Clear(HubPlayer p)
        {
            if (!p) return;
            var m = p.GetComponent<MenuSportPose>(); if (m) { m.Teardown(keepGolfer: false); m.enabled = false; }
            p.HideCarry(false);
            if (p.look && p.look.racketGrip) foreach (var r in p.look.racketGrip.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }
        /// The hero the player sees (the golfer figure in the golf address / finish).
        public MatchHeroLook Visible => GolferShown ? gLook : hooked;
        bool UsesGolfer => sport == "golf" && !(variant == 'X' && !string.IsNullOrEmpty(spec.clip) && spec.clip.StartsWith("Og_") && anim && anim.Has(spec.clip));
        bool GolferShown => golfer != null && gLook && usingGolfer && !inEmote;
        bool usingGolfer;

        void Teardown(bool keepGolfer)
        {
            if (anim) { anim.AfterPose -= AfterPose; if (anim.Playing != null && anim.Playing == ownId) anim.Stop(); anim.HoldBall = false; anim.NoFootPin = false; }
            ShowHub(true);
            if (!keepGolfer) DisposeGolfer(); else ShowGolfer(false);
            anim = null; hooked = null; ownId = null; inEmote = false; usingGolfer = false;
            if (ball) Destroy(ball.gameObject); ball = null; holeKnown = false;
            if (cane) Destroy(cane.gameObject); cane = null;
            keepBones.Clear();
        }
        void OnDestroy() { Teardown(keepGolfer: false); }
        void OnDisable() { if (gGraph.IsValid()) gGraph.Destroy(); }

        void Hook()
        {
            hooked = player.look; anim = player.hero; clock = 0; ownId = null; inEmote = false; usingGolfer = false;
            if (!hooked || !anim) return;
            if (golfer != null && golferFor != hooked) DisposeGolfer();   // a rebuilt hub hero (another body / sex): a new figure
            anim.SetStance(-1); anim.NoFootPin = variant == 'X';
            bool f = hooked.female; string sex = f ? "Female" : "Male";
            Racket(sport == "tennis");
            if (sport == "tennis") HeroRacketSkin.Apply(hooked, local ? MenuGear.Racket : "standard");   // LOCKER 12-04: the picked racket
            if (sport == "tennis")
            {
                var clip = Resources.Load<AnimationClip>("Tennis/Performance/" + sex + "_ReadyIdle60");
                if (variant == 'X')
                {
                    var drv = hooked.GetComponent<HeroTennisDriver>(); clip = null; string want = string.IsNullOrEmpty(spec.clip) ? "Serve" : spec.clip;
                    if (drv) foreach (var sl in drv.slots) if (sl.id.ToString() == want && sl.clip) clip = sl.clip;
                    if (!clip) foreach (var c in Resources.LoadAll<AnimationClip>("HeroMoves/" + sex)) if (c.name == want) clip = c;
                    if (Diagnostics) ActionInfo = clip ? $"{want}: {clip.name} {clip.length:0.00} s at {T(clip.length):0.00}" : "no clip " + want;
                    anim.AddClip("MenuAct", clip); anim.Hold("MenuAct", clip ? T(clip.length) : 0); ownId = "MenuAct";
                    anim.AfterPose += AfterPose;
                    return;
                }
                uprightClip = variant == 'B' && OgMoves.On ? OgMoves.For(f).Clip("idle") : null;
                anim.AddClip("MenuTennis", clip);
                anim.Play("MenuTennis", loop: true); ownId = "MenuTennis";
                anim.AfterPose += AfterPose;
            }
            else if (sport == "bowling")
            {
                if (variant == 'X')
                {
                    string id = string.IsNullOrEmpty(spec.clip) ? "BowlShot" : spec.clip;
                    anim.Hold(id, T(anim.ClipLength(id))); ownId = anim.Has(id) ? id : null;
                    if (Diagnostics) ActionInfo = $"{id} {anim.ClipLength(id):0.00} s at {T(anim.ClipLength(id)):0.00}{(anim.Has(id) ? "" : " MISSING")}";
                    anim.AfterPose += AfterPose; return;   // no ball
                }
                if (variant == 'A') { anim.Hold("BowlStance", BowlHoldAt); ownId = anim.Has("BowlStance") ? "BowlStance" : null; }
                else { anim.Stop(); anim.HoldBall = true; }   // B: the game's own two-arm carry (OG idle_hug)
                var bgo = BowlingArt.Ball(hooked.transform); if (local) BowlingArt.Skin(bgo, MenuGear.BowlingBall);   // LOCKER 12-04: the picked ball
                ball = bgo.transform; ball.name = "Menu ball"; HubWorld.SetLayer(ball);
                // LOCKER 12-04 (Adnan: "the candy cane ball shows up as a bowling ball in the locker when u equip"): in the game that ball
                // is a J-shaped cane (CandyCaneBall), so the hero holds the cane here too, not the round ball with the 11-30 swirl skin
                if (cane) Destroy(cane.gameObject); cane = null;
                if (local && CaneInHand && MenuGear.BowlingBall == "bowl.candycane")
                {
                    var cgo = CandyCaneBall.Prop(hooked.transform);
                    if (cgo)
                    {
                        cane = cgo.transform; HubWorld.SetLayer(cane); bgo.SetActive(false);
                        // the game's bowling stance, where the whole cane hangs in front of the hero (the two-arm carry laid it across the chest)
                        if (variant != 'A') { anim.HoldBall = false; anim.Hold("BowlStance", BowlHoldAt); ownId = anim.Has("BowlStance") ? "BowlStance" : null; }
                    }
                }
                gripR = HeroBallGrip.Find(hooked.Bone, false); gripL = HeroBallGrip.Find(hooked.Bone, true);
                if (hooked.IsHero1130 && HeroGripSeat.On)
                {
                    var hr = hooked.Bone(HumanBodyBones.RightHand); var hl = hooked.Bone(HumanBodyBones.LeftHand);
                    if (HeroGripSeat.Of(hooked.body, false) is { } sr) { gripR.palmLocal = sr.normal; gripR.pocketLocal = sr.Pocket(HeroGripSeat.BallA, 0); gripR.skin = sr.Thickness(HeroGripSeat.BallA) * Mathf.Abs(hr.lossyScale.x); }
                    if (HeroGripSeat.Of(hooked.body, true) is { } sl) { gripL.palmLocal = sl.normal; gripL.pocketLocal = sl.Pocket(HeroGripSeat.BallA, 0); gripL.skin = sl.Thickness(HeroGripSeat.BallA) * Mathf.Abs(hl.lossyScale.x); }
                }
                anim.AfterPose += AfterPose;
            }
            else if (sport == "golf" && !UsesGolfer)
            {
                // the in-game hole-out reaction has no club: the hub's own golf-kit hero plays the OG clip (as the plaza does), held and faced
                anim.Hold(spec.clip, T(anim.ClipLength(spec.clip))); ownId = spec.clip;
                if (Diagnostics) ActionInfo = $"{spec.clip} on the golf-kit hero {anim.ClipLength(spec.clip):0.00} s at {T(anim.ClipLength(spec.clip)):0.00}";
                anim.AfterPose += AfterPose;
            }
            else if (sport == "golf") { anim.Stop(); usingGolfer = true; BuildGolfer(); }
        }
        public static float BowlHoldAt = .5f;
        float T(float len) => spec.at < 0 ? Mathf.Clamp01(-spec.at) * Mathf.Max(0, len - .02f) : Mathf.Min(spec.at, Mathf.Max(0, len - .02f));
        Vector3 CamAway { get { if (!cam) return Vector3.zero; var d = player.transform.position - cam.transform.position; d.y = 0; return d.normalized; } }

        /// The racket in the hand (tennis) or not (the hub hides it: the menu hero used to stand empty-handed).
        void Racket(bool on) { if (hooked && hooked.racketGrip) foreach (var r in hooked.racketGrip.GetComponentsInChildren<Renderer>(true)) r.enabled = on; }

        // ---------------- emotes: the equipment off while one plays, the pose back after it
        bool EmoteOn => anim && anim.Playing != null && anim.Playing != ownId;
        void EnterEmote()
        {
            inEmote = true;
            Racket(false); if (ball) ball.gameObject.SetActive(false); if (cane) cane.gameObject.SetActive(false);
            anim.NoFootPin = false; anim.HoldBall = false;
            if (usingGolfer) { ShowGolfer(false); ShowHub(true); }
        }

        float scan;
        void LateUpdate()
        {
            if (!player) return;
            if (player.look != hooked || player.hero != anim) { Teardown(keepGolfer: true); Hook(); }
            if (!anim) return;
            clock += Time.unscaledDeltaTime;
            if (EmoteOn) { if (!inEmote) EnterEmote(); return; }
            if (inEmote || (ownId != null && anim.Playing == null)) { anim.AfterPose -= AfterPose; Hook(); }   // the emote is over: the pose again
            if (usingGolfer)
            {
                // the hub hero stays hidden behind the golfer (a hat / face item put on later, a LOD proxy: looked for twice a second)
                if ((scan -= Time.unscaledDeltaTime) <= 0) { scan = .5f; ShowHub(false); }
                GolfPose();
            }
        }

        // ---------------- tennis + bowling: after HubHeroAnimator's pose, before skinning
        void AfterPose()
        {
            if (!hooked || EmoteOn || inEmote) return;
            if (variant == 'X') { TurnAndCentre(); if (spec.toss) TossArm(); if (spec.reach) Reach(); }
            if (sport == "tennis")
            {
                if (uprightClip) Upright();
                HeroGripPolish.ApplyGrip(hooked);
                HeroGripPolish.ApplyFreeHand(hooked, Time.unscaledDeltaTime);
                if (Diagnostics)
                {
                    var rh = hooked.Bone(HumanBodyBones.RightHand); var lh = hooked.Bone(HumanBodyBones.LeftHand);
                    if (rh && lh && hooked.racketGrip) Gaps = $"R hand-grip {Vector3.Distance(rh.position, hooked.racketGrip.position):0.000} m, L hand-grip {Vector3.Distance(lh.position, hooked.racketGrip.position):0.000} m{TossClear()}";
                }
            }
            else if (sport == "bowling" && ball) { if (cane) BowlCane(); else if (variant == 'A') BowlStance(); else BowlHug(); }
        }

        /// ACTION POSES: the held frame stood on the hero's spot (the feet's midpoint over it) and turned about it.
        void TurnAndCentre()
        {
            var hips = B(HumanBodyBones.Hips); var lf = B(HumanBodyBones.LeftFoot); var rf = B(HumanBodyBones.RightFoot);
            if (!hips || !lf || !rf) return;
            var pivot = anim.transform.position + CamAway * spec.back; var mid = .5f * (lf.position + rf.position); var off = pivot - mid; off.y = 0;
            float yaw = spec.yaw + (spec.faceOn ? FrontYaw(hooked, pivot) : 0);
            var q = Quaternion.AngleAxis(yaw, Vector3.up);
            var hp = hips.position + off; hips.position = pivot + q * (hp - pivot); hips.rotation = q * hips.rotation;
            float low = Mathf.Min(lf.position.y, rf.position.y) - pivot.y;
            if (spec.ground && low > ToeRest) { hips.position -= Vector3.up * (low - ToeRest); low = ToeRest; }
            if (Diagnostics) ActionInfo2 = $"turned {yaw:0} deg, {FrontReport(hooked, pivot)}, centred by {off.magnitude:0.00} m, lowest foot bone {low:0.00} m";
        }
        /// ACTION LOOK 12-05 (Adnan: "for tennis when he looks like hes about to serve hes staring at camera instead of towards where the
        /// serve would go"): the action poses read like game shots, so the eyes follow the shot instead of the lens. The regular and
        /// celebration poses keep the lens. MENU_ACTION_LOOK=0 = the 12-04 lens gaze.
        ///   tennis serve : up at the toss (above the raised toss hand, where the ball would hang)
        ///   golf finish  : the ball's flight, high and off to the lead side
        ///   bowling      : down the lane along the release arm, eyes low on the boards
        public static bool ActionLookOn = System.Environment.GetEnvironmentVariable("MENU_ACTION_LOOK") != "0";
        /// The per-bone clamp for an action look (a serve looks steeply up; the neck takes part of it, the head the rest).
        public static float ActionLookMax = 60;
        public bool ActionLook(MatchHeroLook look, out Vector3 target)
        {
            target = default;
            if (!ActionLookOn || variant != 'X' || spec.follow || inEmote || !look) return false;
            var head = look.Bone(HumanBodyBones.Head); if (!head) return false;
            if (sport == "tennis" && spec.toss)
            {
                var hand = look.Bone(HumanBodyBones.LeftHand); if (!hand) return false;
                var f = Front(look, HumanBodyBones.Chest);
                target = hand.position + Vector3.up * .55f + f * .15f;
                return true;
            }
            if (sport == "golf")
            {
                var f = Front(look, HumanBodyBones.Chest); if (f.sqrMagnitude < 1e-6f) return false;
                var dir = Quaternion.AngleAxis(-35, Vector3.up) * f;   // toward the lead (left) side: the ball is away down the target line
                target = head.position + dir * 40 + Vector3.up * 40 * Mathf.Tan(18 * Mathf.Deg2Rad);
                return true;
            }
            if (sport == "bowling")
            {
                var sh = look.Bone(HumanBodyBones.RightUpperArm); var hd = look.Bone(HumanBodyBones.RightHand);
                Vector3 dir = sh && hd ? hd.position - sh.position : Front(look, HumanBodyBones.Chest); dir.y = 0;
                if (dir.sqrMagnitude < 1e-6f) return false; dir.Normalize();
                target = new Vector3(head.position.x, look.transform.position.y, head.position.z) + dir * 7;   // the boards a few metres down the lane
                return true;
            }
            return false;
        }

        /// The foot bones' height when a foot is flat on the floor (the held stances measure .08-.09 m).
        public static float ToeRest = .09f;

        /// The front of the chest (shoulder line) or the hips (hip line), crossed with up and flattened.
        Vector3 Front(MatchHeroLook look, HumanBodyBones b)
        {
            Transform l = look.Bone(b == HumanBodyBones.Hips ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.LeftUpperArm), r = look.Bone(b == HumanBodyBones.Hips ? HumanBodyBones.RightUpperLeg : HumanBodyBones.RightUpperArm);
            if (!l || !r) return Vector3.zero;
            var f = Vector3.Cross(r.position - l.position, Vector3.up); f.y = 0; return f.normalized;
        }
        Vector3 BodyFront(MatchHeroLook look) { var c = Front(look, HumanBodyBones.Chest); var h = Front(look, HumanBodyBones.Hips); return c * .65f + h * .35f; }
        /// The yaw that turns the body's front (chest .65 + hips .35, flattened) to the lens.
        float FrontYaw(MatchHeroLook look, Vector3 pivot)
        {
            if (!cam) return 0; var f = BodyFront(look); var to = cam.transform.position - pivot; to.y = 0;
            return f.sqrMagnitude < 1e-6f ? 0 : Vector3.SignedAngle(f, to, Vector3.up);
        }
        string FrontReport(MatchHeroLook look, Vector3 pivot)
        {
            if (!cam) return ""; var to = cam.transform.position - pivot; to.y = 0;
            return $"chest normal {Vector3.SignedAngle(Front(look, HumanBodyBones.Chest), to, Vector3.up):0} deg off the lens, hips {Vector3.SignedAngle(Front(look, HumanBodyBones.Hips), to, Vector3.up):0} deg";
        }
        Vector3 Up(MatchHeroLook look) { var hd = look.Bone(HumanBodyBones.Head); var hp = look.Bone(HumanBodyBones.Hips); return hd && hp ? (hd.position - hp.position).normalized : Vector3.up; }

        /// The serve's toss arm straight up on its own (left) side of the head, a little forward: never across the face (Adnan 12-02).
        void TossArm()
        {
            var ua = B(HumanBodyBones.LeftUpperArm); var la = B(HumanBodyBones.LeftLowerArm); var hd = B(HumanBodyBones.LeftHand); var mid = B(HumanBodyBones.LeftMiddleProximal);
            if (!ua || !la || !hd) return;
            var f = Front(hooked, HumanBodyBones.Chest).normalized; var u = Up(hooked); var r = Vector3.Cross(u, f).normalized;
            float L = Vector3.Distance(ua.position, la.position) + Vector3.Distance(la.position, hd.position);
            var dir = (u * .86f - r * .34f + f * .18f).normalized; var target = ua.position + dir * L * .97f;
            var elbow = .5f * (ua.position + target) - r * .12f + f * .04f;
            HeroPoseSafety.Solve(ua, la, hd, target, Vector3.Cross(elbow - ua.position, target - elbow));
            if (mid) hd.rotation = Quaternion.FromToRotation(mid.position - hd.position, (u * .92f - r * .2f + f * .15f).normalized) * hd.rotation;
        }
        /// Viewport offsets of the toss elbow / hand from the head, toward the hero's left on screen (+ = on its own side).
        string TossClear()
        {
            if (!cam || !spec.toss) return "";
            var h = B(HumanBodyBones.Head); var e = B(HumanBodyBones.LeftLowerArm); var w = B(HumanBodyBones.LeftHand); var rU = B(HumanBodyBones.RightUpperArm); var lU = B(HumanBodyBones.LeftUpperArm);
            if (!h || !e || !w || !rU || !lU) return "";
            float side = Mathf.Sign(cam.WorldToViewportPoint(lU.position).x - cam.WorldToViewportPoint(rU.position).x);
            float hx = cam.WorldToViewportPoint(h.position).x;
            return $", toss elbow {(cam.WorldToViewportPoint(e.position).x - hx) * side:+0.000;-0.000} / hand {(cam.WorldToViewportPoint(w.position).x - hx) * side:+0.000;-0.000} viewport toward its own side of the head";
        }
        /// The bowling arm out toward the camera at shoulder height, nearly straight, fingers forward.
        void Reach()
        {
            var ua = B(HumanBodyBones.RightUpperArm); var la = B(HumanBodyBones.RightLowerArm); var hd = B(HumanBodyBones.RightHand); var mid = B(HumanBodyBones.RightMiddleProximal);
            if (!ua || !la || !hd || !cam) return;
            var u = Up(hooked); var to = cam.transform.position - ua.position; to.y = 0; to.Normalize();
            var f = Front(hooked, HumanBodyBones.Chest); var fw = (f + to).normalized; var r = Vector3.Cross(u, fw).normalized;
            float L = Vector3.Distance(ua.position, la.position) + Vector3.Distance(la.position, hd.position);
            var target = ua.position + (fw * .95f + u * .1f + r * .06f).normalized * L * .985f;
            var elbow = .5f * (ua.position + target) - u * .08f + r * .04f;
            HeroPoseSafety.Solve(ua, la, hd, target, Vector3.Cross(elbow - ua.position, target - elbow));
            if (mid) hd.rotation = Quaternion.FromToRotation(mid.position - hd.position, (fw * .97f - u * .12f).normalized) * hd.rotation;
        }

        // tennis regular, upright: the legs, hips and spine of the OG idle stand, the shoulders, arms, racket, neck and head of ReadyIdle
        // (local rotations, so the racket stays in front of the chest with both hands on it)
        AnimationClip uprightClip; readonly List<Transform> keepBones = new List<Transform>(); readonly List<Quaternion> keepRot = new List<Quaternion>(); readonly List<Vector3> keepPos = new List<Vector3>();
        void Upright()
        {
            if (keepBones.Count == 0 || !keepBones[0])
            {
                keepBones.Clear();
                foreach (var b in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.Neck })
                { var t = hooked.Bone(b); if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) keepBones.Add(c); }
            }
            keepRot.Clear(); keepPos.Clear(); foreach (var b in keepBones) { keepRot.Add(b.localRotation); keepPos.Add(b.localPosition); }
            uprightClip.SampleAnimation(hooked.animator.gameObject, clock % Mathf.Max(.1f, uprightClip.length));
            for (int i = 0; i < keepBones.Count; i++) { keepBones[i].localRotation = keepRot[i]; keepBones[i].localPosition = keepPos[i]; }
        }

        // ---------------- bowling
        Transform ball; HeroBallGrip.Hand gripR, gripL; Vector3 holeLocal; bool holeKnown;
        float SkinR => gripR.palmLocal != Vector3.zero ? gripR.skin : HeroBallGrip.PalmSkin(hooked.female);
        float SkinL => gripL.palmLocal != Vector3.zero ? gripL.skin : HeroBallGrip.PalmSkin(hooked.female);
        Transform B(HumanBodyBones b) => hooked.Bone(b);

        void BowlStance()
        {
            float r = BowlingLane.BallRadius, pad = HeroBallGrip.FingerPad(hooked.female);
            var c = HeroBallGrip.Seat(gripR, r, SkinR + HeroGripSeat.BallClear);
            ball.position = c;
            ClosePalm(gripL, B(HumanBodyBones.LeftUpperArm), B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), c, SkinL + HeroGripSeat.BallClear, true);
            AlignHoles(c);
            HeroBallGrip.Wrap(gripR, c, r, pad, 1, maxCurl: gripR.palmLocal != Vector3.zero ? 115 : 95, holes: true);
            if (gripR.palmLocal != Vector3.zero) { HeroBallGrip.SinkHoles(gripR, c, r, BowlingHero.HoleDepth, 1); AlignHoles(c); }
            HeroBallGrip.Palm(gripL, out var pc, out _, out _, out _);
            float gap = (pc - c).magnitude - r;
            float w = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.03f, .08f, gap));
            if (w > .01f) HeroBallGrip.Wrap(gripL, c, r, pad, w);
            if (Diagnostics) BallGaps(c);
        }

        /// The OG carry: idle_hug holds the ball to the chest, the ball between the two palms, both hands wrapped (BowlingHero.HugCentre).
        void BowlHug()
        {
            float r = BowlingLane.BallRadius, pad = HeroBallGrip.FingerPad(hooked.female);
            HeroBallGrip.Palm(gripR, out var pr, out var nr, out _, out _); HeroBallGrip.Palm(gripL, out var pl, out var nl, out _, out _);
            float rr = r + SkinR; var a = pr + nr.normalized * rr; var b = pl + nl.normalized * rr; var mid = .5f * (pr + pl);
            var c = Vector3.Lerp(mid, .5f * (a + b), .3f);
            ball.position = c;
            HeroBallGrip.Wrap(gripR, c, r, pad, 1); HeroBallGrip.Wrap(gripL, c, r, pad, 1);
            if (Diagnostics) BallGaps(c);
        }

        // ---------------- LOCKER 12-04: the candy cane ball is a cane in the hand, as in the game
        /// Off = the round ball with the 11-30 swirl skin again (the old menu look; films' "before").
        public static bool CaneInHand = true;
        Transform cane;
        /// The game's own hold (BowlingHero.Hold with CaneHold + CandyCaneBall's held hang): the bowling hand's fist closed round the
        /// crook's tube, the cane hanging from it like an umbrella, the off hand a loose fist.
        void BowlCane()
        {
            if (!HeroBallGrip.Valid(gripR)) return;
            float pad = HeroBallGrip.FingerPad(hooked.female);
            HeroBallGrip.Palm(gripR, out var pc, out var n, out _, out var across);
            var g = pc + n * (SkinR + BowlingHero.CaneTubeR);
            HeroBallGrip.Wrap(gripR, g, BowlingHero.CaneTubeR, pad, 1, true, 125);
            if (HeroBallGrip.Valid(gripL))
            {
                HeroBallGrip.Palm(gripL, out var lc, out var ln, out _, out _);
                HeroBallGrip.Wrap(gripL, lc + ln * (HeroBallGrip.PalmSkin(hooked.female) + .03f), .03f, pad, .7f, true, 110);
            }
            var sh = B(HumanBodyBones.RightUpperArm);
            CandyCaneBall.Held(g, across, sh ? sh.position : hooked.transform.position + Vector3.up * 1.4f, out var at, out var rot);
            cane.SetPositionAndRotation(at, rot);
            if (Diagnostics) Gaps = $"cane grip {g} scale {cane.lossyScale.x:0.000}";
        }

        void BallGaps(Vector3 c)
        {
            float r = BowlingLane.BallRadius;
            HeroBallGrip.Palm(gripR, out var pr, out _, out _, out _); HeroBallGrip.Palm(gripL, out var pl, out _, out _, out _);
            Gaps = $"R palm-ball surface {(pr - c).magnitude - r:0.000} m, L palm-ball surface {(pl - c).magnitude - r:0.000} m";
        }

        void ClosePalm(in HeroBallGrip.Hand g, Transform ua, Transform la, Transform hd, Vector3 c, float want, bool close)
        {
            if (!HeroBallGrip.Valid(g) || !ua || !la || !hd) return;
            float r = BowlingLane.BallRadius;
            if (close && g.palmLocal != Vector3.zero) HeroBallGrip.FacePalm(g, c, 1, 75);
            for (int it = 0; it < 2; it++)
            {
                HeroBallGrip.Palm(g, out var pc, out _, out _, out _);
                var off = pc - c; float d = off.magnitude; if (d < 1e-4f) return;
                float err = d - r - want;
                if (!close && err > 0) return;
                if (Mathf.Abs(err) < .002f) return;
                err = Mathf.Clamp(err, -.06f, .08f);
                var keep = hd.rotation;
                HeroPoseSafety.Solve(ua, la, hd, hd.position - off / d * err);
                hd.rotation = keep;
            }
        }

        void AlignHoles(Vector3 c)
        {
            if (!holeKnown)
            {
                holeKnown = true;
                var mf = ball.GetComponentInChildren<MeshFilter>();
                if (mf && mf.sharedMesh && mf.sharedMesh.isReadable)
                {
                    var v = mf.sharedMesh.vertices; var sum = Vector3.zero; float rMax = 0;
                    foreach (var p in v) rMax = Mathf.Max(rMax, p.magnitude);
                    foreach (var p in v) if (p.magnitude < rMax * .9f) sum += p.normalized;
                    if (sum.sqrMagnitude > 1e-6f) holeLocal = ball.InverseTransformDirection(mf.transform.TransformDirection(sum.normalized)).normalized;
                }
            }
            if (holeLocal == Vector3.zero || !HeroBallGrip.Valid(gripR)) return;
            Transform Tip(Transform p) { var t = p; for (int i = 0; i < 2 && t && t.childCount > 0; i++) t = t.GetChild(0); return t; }
            var mid = Tip(gripR.middle); var ring = gripR.ring ? Tip(gripR.ring) : mid; var thumb = gripR.thumb ? Tip(gripR.thumb) : mid;
            if (!mid) return;
            var want = ((mid.position + ring.position + thumb.position) / 3 - c);
            if (want.sqrMagnitude < 1e-6f) return;
            ball.rotation = Quaternion.FromToRotation(ball.TransformDirection(holeLocal), want.normalized) * ball.rotation;
        }

        // ---------------- golf: the golfer figure (the only rig with a club bone + the driver) in the hub hero's place. Built once per hub hero
        // and kept while the menu is on golf (hidden for the celebration and emotes), so the rotation never rebuilds it.
        Transform chestG; bool gripOn = true; string clubName = "CLUB_DRIVER"; GolfSwingClearance sc; GolfElbowGuard guard;
        HeroGolfer golfer; MatchHeroLook gLook, golferFor; PlayableGraph gGraph; AnimationClipPlayable gPlay; Transform club; FaceAim gFace; bool faced; string gTake;
        readonly List<Renderer> hubHidden = new List<Renderer>();
        Vector3 clubGripLocal, clubHeadLocal, clubSoleLocal; float clubLen;
        public static float GolfAddressAt = 0, GolfFinishAt = 3.3f;   // Drive: 209 frames at 60 fps, impact 138, held finish ~200
        /// Memory probe (proof films): golfer figures built in this session.
        public static int GolfersBuilt;

        void ShowHub(bool show)
        {
            if (show) { foreach (var r in hubHidden) if (r) r.forceRenderingOff = false; hubHidden.Clear(); return; }
            if (!hooked) return;
            foreach (var r in hooked.GetComponentsInChildren<Renderer>(true)) if (r && !r.forceRenderingOff) { r.forceRenderingOff = true; hubHidden.Add(r); }
        }
        void ShowGolfer(bool show)
        {
            if (golfer == null || !golfer.Root) return;
            foreach (var r in golfer.Root.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !show;
            if (guard) guard.enabled = show;
        }
        void DisposeGolfer()
        {
            if (gGraph.IsValid()) gGraph.Destroy();
            if (golfBall) Destroy(golfBall.gameObject); golfBall = null;
            golfer?.Dispose(); golfer = null; gLook = null; golferFor = null; sc = null; guard = null; club = null; gTake = null; clubLen = 0;
        }

        void BuildGolfer()
        {
            string take = variant == 'X' && !string.IsNullOrEmpty(spec.clip) ? spec.clip : "Drive";
            string clubSkin = local ? MenuGear.Club : "standard";   // LOCKER 12-04: the picked club (a new pick builds the figure again)
            if (golfer != null && golfer.EquipmentSkin != clubSkin) DisposeGolfer();
            if (golfer == null || !golfer.Root)
            {
                var look = new HeroLook { Female = hooked.female, Skin = player.SkinTone.a > 0 ? player.SkinTone : GolferStyle.SkinColor, HairColor = GolferStyle.HairColor };
                golfer = HeroGolfer.Build(player.transform, look, clubSkin);
                if (golfer == null) { Debug.LogError("[MenuPose] golfer build failed"); usingGolfer = false; return; }
                GolfersBuilt++; golferFor = hooked; gTake = null;
                golfer.Root.transform.localPosition = Vector3.zero; golfer.Root.transform.localRotation = Quaternion.identity;
                HubWorld.SetLayer(golfer.Root.transform);
                gLook = golfer.Root.GetComponent<MatchHeroLook>();
                if (gLook)
                {
                    if (player.SkinTone.a > 0) gLook.SetSkin(player.SkinTone);
                    gLook.SetKit(player.ShirtHex, player.ShortsHex, player.ShoesHex);   // the player's locker colours, as on the hub hero
                }
                golfer.Bones.TryGetValue("Club", out club);
                try { sc = new GolfSwingClearance(golfer); } catch (System.Exception e) { Debug.LogWarning("[MenuPose] no swing clearance: " + e.Message); sc = null; }
                if (sc != null) guard = golfer.Root.AddComponent<GolfElbowGuard>().Init(sc, () => usingGolfer && !inEmote && variant != 'A', () => true);   // GOLF ELBOWS 12-02: as the game
                gFace = FaceAim.For(gLook); chestG = gLook ? gLook.Bone(HumanBodyBones.Chest) : null;
            }
            if (!gLook) return;
            ShowHub(false); ShowGolfer(true);
            golfer.Root.transform.localPosition = Vector3.zero; golfer.Root.transform.localRotation = Quaternion.identity; faced = false;
            bool swing = take == "Drive" || take == "Idle";
            clubName = spec.putter ? "CLUB_PUTTER" : "CLUB_DRIVER";
            foreach (var t in golfer.Root.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("CLUB_")) t.gameObject.SetActive(t.name == clubName && (swing || spec.club));   // a reaction: no club, as in the game
            if (gTake != take || !gGraph.IsValid())
            {
                AnimationClip clip = null;
                if (take.StartsWith("Og_") && OgMoves.On) clip = OgMoves.For(hooked.female).Clip(take.Substring(3));
                else foreach (var c in Resources.LoadAll<AnimationClip>(HeroGolfer.PathFor(hooked.female))) if (c.name == take) clip = c;
                var animator = golfer.Root.GetComponentInChildren<Animator>(); if (!animator) animator = golfer.Root.AddComponent<Animator>();
                animator.applyRootMotion = false;
                if (gGraph.IsValid()) gGraph.Destroy();
                gGraph = PlayableGraph.Create("Menu golf pose"); gGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                gPlay = AnimationClipPlayable.Create(gGraph, clip); gPlay.SetApplyFootIK(false); gPlay.SetSpeed(0);
                AnimationPlayableOutput.Create(gGraph, "o", animator).SetSourcePlayable(gPlay);
                gTake = take;
                if (Diagnostics) Debug.Log($"[MenuPose] golfer {(hooked.female ? "F" : "M")} clip {(clip ? clip.name : "none")} club {(club ? club.name : "none")}");
            }
            gripOn = swing;   // a one-handed take (FistPump, Cheer) keeps its own hands
            var polish = golfer.Root.GetComponent<HeroGripPolish>(); if (polish) polish.enabled = gripOn;
            if (Diagnostics || (local && MenuGear.Showing && variant == 'A')) MeasureClub();
            GolfBall(local && MenuGear.Showing && variant == 'A');
        }

        void MeasureClub()
        {
            foreach (var s in golfer.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (s.name != clubName || !s.sharedMesh || !club) continue;
                int bi = System.Array.IndexOf(s.bones, club); if (bi < 0 || !s.sharedMesh.isReadable) return;
                var bp = s.sharedMesh.bindposes[bi]; var v = s.sharedMesh.vertices;
                var p = new Vector3[v.Length]; var cen = Vector3.zero;
                for (int i = 0; i < v.Length; i++) { p[i] = bp.MultiplyPoint3x4(v[i]); cen += p[i]; }
                cen /= Mathf.Max(1, v.Length);
                Vector3 a = cen; float best = -1; foreach (var q in p) { float d = (q - cen).sqrMagnitude; if (d > best) { best = d; a = q; } }
                Vector3 b = a; best = -1; foreach (var q in p) { float d = (q - a).sqrMagnitude; if (d > best) { best = d; b = q; } }
                int na = 0, nb = 0; foreach (var q in p) { if ((q - a).sqrMagnitude < .0064f) na++; if ((q - b).sqrMagnitude < .0064f) nb++; }
                clubHeadLocal = na > nb ? a : b; clubGripLocal = na > nb ? b : a; clubLen = (a - b).magnitude;
                Vector3 g = Vector3.zero; int n = 0; foreach (var q in p) if ((q - clubGripLocal).sqrMagnitude < .0016f) { g += q; n++; }
                if (n > 0) clubGripLocal = g / n;
                Vector3 h = Vector3.zero; n = 0; foreach (var q in p) if ((q - clubHeadLocal).sqrMagnitude < .0144f) { h += q; n++; }
                if (n > 0) clubSoleLocal = h / n;
                return;
            }
        }

        // ---------------- LOCKER 12-04: the picked golf ball on the ground at the club head (the address pose, Locker > EQUIPMENT)
        Transform golfBall; Material golfBallMat;
        public static float GolfBallScale = 1.6f;   // a touch over life size (0.0427 m) so it reads at menu distance
        void GolfBall(bool on)
        {
            if (!on) { if (golfBall) Destroy(golfBall.gameObject); golfBall = null; return; }
            if (!golfBall)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = "Menu golf ball";
                var col = go.GetComponent<Collider>(); if (col) Destroy(col);
                go.transform.SetParent(golfer.Root.transform, false); go.transform.localScale = Vector3.one * .0427f * GolfBallScale;
                golfBallMat ??= new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Menu golf ball" };
                go.GetComponent<Renderer>().sharedMaterial = golfBallMat; golfBall = go.transform; HubWorld.SetLayer(golfBall);
            }
            golfBallMat.SetTexture("_BaseMap", PartyCosmetics.BallTexture(MenuGear.Ball)); golfBallMat.SetColor("_BaseColor", Color.white); golfBallMat.SetFloat("_Smoothness", .62f);
        }
        void PlaceGolfBall()
        {
            if (!golfBall || golfer == null || !golfer.Root) return;
            var root = golfer.Root.transform; float r = .0427f * GolfBallScale / 2;
            Vector3 at;
            if (club && clubLen > .1f) { at = club.TransformPoint(clubSoleLocal); if (cam) { var c = cam.transform.position - at; c.y = 0; at += c.normalized * (r + .02f); } }
            else
            {
                var lt = gLook ? gLook.Bone(HumanBodyBones.LeftToes) : null; var rt = gLook ? gLook.Bone(HumanBodyBones.RightToes) : null;
                at = lt && rt ? (lt.position + rt.position) / 2 : root.position;
                if (cam) { var c = cam.transform.position - at; c.y = 0; at += c.normalized * .45f; }
            }
            at.y = root.position.y + r;
            golfBall.position = at;
        }

        void GolfPose()
        {
            if (golfer == null || !gGraph.IsValid() || !gLook || !gPlay.GetAnimationClip()) return;
            float glen = gPlay.GetAnimationClip().length;
            float gt = variant == 'A' ? GolfAddressAt : variant == 'X' ? (spec.at == -1 && string.IsNullOrEmpty(spec.clip) ? GolfFinishAt : T(glen)) : GolfFinishAt;
            gPlay.SetTime(Mathf.Min(gt, glen - .02f));
            gGraph.Evaluate(0);
            HeroFingerRig.Apply(gLook);
            var root = golfer.Root.transform;
            // GOLF FINISH (Adnan 12-02: "the club needs to be behind the head like it should be"): the in-game finish is the Drive clip +
            // GolferView's shaft wrap behind the head (GolfSwingClearance), then the clearance solve.
            bool wrap = sc != null && variant != 'A' && gTake == "Drive";
            if (wrap) { sc.ApplyDriveFollowThrough((float)gPlay.GetTime()); sc.Apply(); }
            if (variant == 'X') root.position = player.transform.position + CamAway * spec.back;
            if (!faced && cam && clock > .12f)   // (the first frames after the build show the bind pose: measuring the turn there aligned the bind, not the pose)
            {
                var lh = gLook.Bone(HumanBodyBones.LeftFoot); var rh = gLook.Bone(HumanBodyBones.RightFoot);
                var lt = gLook.Bone(HumanBodyBones.LeftToes); var rt = gLook.Bone(HumanBodyBones.RightToes);
                var lu = gLook.Bone(HumanBodyBones.LeftUpperArm); var ru = gLook.Bone(HumanBodyBones.RightUpperArm);
                if (lh && rh && lt && rt && lu && ru)
                {
                    // address: where the feet point (front-on); the finish: where the chest faces (turned through to the target)
                    var f = variant == 'A' ? (lt.position - lh.position) + (rt.position - rh.position) : Vector3.Cross(ru.position - lu.position, Vector3.up); f.y = 0;
                    var toCam = cam.transform.position - root.position; toCam.y = 0;
                    float add = variant == 'X' && spec.faceOn ? FrontYaw(gLook, root.position) : Vector3.SignedAngle(f, toCam, Vector3.up);
                    root.rotation = Quaternion.AngleAxis(add + (variant == 'X' ? spec.yaw : 0), Vector3.up) * root.rotation;
                    faced = true; gGraph.Evaluate(0); HeroFingerRig.Apply(gLook);
                    if (wrap) { sc.ApplyDriveFollowThrough((float)gPlay.GetTime()); sc.Apply(); }
                }
            }
            // face-on poses keep their chest's front on the lens (+ the yaw offset) every frame
            if (variant == 'X' && spec.faceOn && faced && cam)
            {
                float fix = FrontYaw(gLook, root.position) + spec.yaw;
                if (Mathf.Abs(fix) > .2f) { root.rotation = Quaternion.AngleAxis(fix, Vector3.up) * root.rotation; gGraph.Evaluate(0); HeroFingerRig.Apply(gLook); if (wrap) { sc.ApplyDriveFollowThrough((float)gPlay.GetTime()); sc.Apply(); } }
            }
            if (variant == 'A') { HeroGripPolish.ApplyGrip(gLook); HeroGripPolish.SeatGolfHands(gLook); PlaceGolfBall(); }
            else if (gripOn)
            {
                HeroGripPolish.ApplyGrip(gLook);
                if (wrap) sc.SeparateHands();
                HeroGripPolish.SeatGolfHands(gLook);
                if (variant == 'X' && spec.balance) { BalanceOverLeadFoot(); HeroGripPolish.SeatGolfHands(gLook); }
            }
            if (Diagnostics && variant == 'X') ActionInfo2 = FrontReport(gLook, root.position) + (BalanceInfo != "" ? " | " + BalanceInfo : "") + $" | arms in body: {GolfArmProbe.Measure(gLook)}" + (sc != null ? " | " + sc.ElbowInfo : "");
            if (variant == 'X' && chestG) chestG.rotation = Quaternion.AngleAxis(Mathf.Sin(clock * Mathf.PI * 2 * .23f) * 1.1f, root.right) * chestG.rotation;   // a held finish still breathes
            if (gFace != null && ActionLook(gLook, out var shot)) gFace.Aim(shot, null, Mathf.Clamp01(clock * 2), Time.unscaledTime, ActionLookMax, bias: false);
            else if (gFace != null && cam && !(variant == 'X' && spec.follow)) gFace.Aim(cam.transform.position, cam.transform, Mathf.Clamp01(clock * 2), Time.unscaledTime, variant == 'A' ? 40 : ActionGazeMax);
            if (Diagnostics && club && gripOn)
            {
                var gw = club.TransformPoint(clubGripLocal);
                var rh2 = gLook.Bone(HumanBodyBones.RightHand); var lh2 = gLook.Bone(HumanBodyBones.LeftHand);
                if (rh2 && lh2) Gaps = $"R hand-grip end {Vector3.Distance(rh2.position, gw):0.000} m, L hand-grip end {Vector3.Distance(lh2.position, gw):0.000} m, club head y {club.TransformPoint(clubSoleLocal).y - root.position.y:0.000} m";
            }
        }

        /// GOLF FINISH BALANCE (Adnan 12-02: "it looks like he's about to fall over"): the hips (and the club, a root-level bone) move so the upper
        /// body's centre (hips + chest) stands over the lead foot's mid-foot; both legs are re-solved to their planted feet (the feet's turn kept).
        public static float BalanceShare = 1f, BalanceMax = .3f, TallLeg = .975f, TrailBehind = .12f;
        public string BalanceInfo = "";
        void BalanceOverLeadFoot()
        {
            var hips = gLook.Bone(HumanBodyBones.Hips); var chest = gLook.Bone(HumanBodyBones.Chest) ?? gLook.Bone(HumanBodyBones.Spine);
            var lu = gLook.Bone(HumanBodyBones.LeftUpperLeg); var ll = gLook.Bone(HumanBodyBones.LeftLowerLeg); var lf = gLook.Bone(HumanBodyBones.LeftFoot); var lt = gLook.Bone(HumanBodyBones.LeftToes);
            var ru = gLook.Bone(HumanBodyBones.RightUpperLeg); var rl = gLook.Bone(HumanBodyBones.RightLowerLeg); var rf = gLook.Bone(HumanBodyBones.RightFoot);
            if (!hips || !chest || !lu || !ll || !lf || !ru || !rl || !rf) return;
            var mid = lt ? Vector3.Lerp(lf.position, lt.position, .45f) : lf.position;
            var com = .5f * (hips.position + chest.position);
            var off = mid - com; off.y = 0;
            float tiltBefore = Vector3.Angle(lu.position - lf.position, Vector3.up);
            var d = Vector3.ClampMagnitude(off * BalanceShare, BalanceMax);
            Vector3 lp = lf.position, rp = rf.position; Quaternion lr = lf.rotation, rr = rf.rotation;
            hips.position += d; if (club) club.position += d;
            // tall: the hips rise until the lead leg is almost straight over its foot
            float a = Vector3.Distance(lu.position, ll.position), b = Vector3.Distance(ll.position, lf.position);
            var hv = lu.position - lp; float horiz = new Vector2(hv.x, hv.z).magnitude, want = (a + b) * TallLeg;
            float rise = want > horiz ? Mathf.Sqrt(want * want - horiz * horiz) - hv.y : 0;
            rise = Mathf.Clamp(rise, 0, .12f);
            var up = Vector3.up * rise; hips.position += up; if (club) club.position += up;
            // the trail foot up on its toe BEHIND the lead foot (the trail knee tucks in behind the lead knee)
            var faceDir = Vector3.Cross(ru.position - lu.position, Vector3.up); faceDir.y = 0; faceDir.Normalize();
            var tv = rp - lp; tv.y = 0; float alongF = Vector3.Dot(tv, faceDir);
            if (alongF > -TrailBehind) rp -= faceDir * (alongF + TrailBehind);
            HeroPoseSafety.Solve(lu, ll, lf, lp); lf.rotation = lr;
            HeroPoseSafety.Solve(ru, rl, rf, rp); rf.rotation = rr;
            if (Diagnostics)
            {
                var com2 = .5f * (hips.position + chest.position); var off2 = mid - com2; off2.y = 0;
                BalanceInfo = $"upper body over the lead mid-foot: {off.magnitude * 100:0} cm off -> {off2.magnitude * 100:0} cm; lead leg {tiltBefore:0} deg -> {Vector3.Angle(lu.position - lf.position, Vector3.up):0} deg from vertical, hips raised {rise * 100:0} cm";
            }
        }
    }
}
