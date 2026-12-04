using System.Collections.Generic;
using GolfArcade.Hub;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.Bowling
{
    /// A player's real match hero in the bowling alley (replaces the P0 mannequin). The legs are the
    /// hero's own Idle / Walk / Run, blended by the ground speed the game moves the hero at
    /// (HubHeroAnimator, as in the plaza), so every move walks: side-steps to a new board, the
    /// four-step approach, walking back to the approach after the ball, and walking over to the
    /// ball return while a friend bowls. On top of the clips, the bowling arm is posed as the
    /// pendulum of the swing (straight arm, as real bowlers swing), the off arm goes out for balance,
    /// and the ball rides in the hand. The authored Bowl_* clips replace the arm pose in P2.
    [DefaultExecutionOrder(950)]   // after HubHeroAnimator (900) has posed the skeleton
    public sealed class BowlingHero : MonoBehaviour
    {
        public HubHeroAnimator Anim { get; private set; }
        public MatchHeroLook Look { get; private set; }
        public bool Female { get; private set; }

        /// The swing: pendulum angle of the bowling arm (0 = straight down, + forward), or NaN for the clip's own arm.
        public float ArmDeg = float.NaN;
        /// Off arm out to the side for balance, 0..1.
        public float Balance;
        /// The ball in the hand (null = empty-handed).
        public Transform Ball;

        Vector3 target; float targetYaw, yaw, speed;
        bool walking, driven;
        Transform upperArm, lowerArm, hand, leftUpper, leftLower, leftHand, midProx, idxProx, litProx, midDist, lMidProx, lIdxProx, lLitProx;
        Transform trailThigh, trailShin, trailFoot;
        float carryW;   // the two-handed carry's share of the arms (eases in and out over ~0.25 s)
        HeroBallGrip.Hand gripR, gripL;
        Vector3 holeLocal; bool holeKnown; static bool logged;
        /// EVERYDAY 11-23: how far the fingers have closed on the ball since it arrived (0..1 over HoldIn seconds)
        float holdIn; const float HoldIn = .15f;
        /// EVERYDAY 11-23 (audit B1): the stance holds the ball in both hands at the chest (the authored stance's hands sat under a ball they did not touch)
        float stanceW; const float StanceLift = .13f;
        float palmSign;

        public Vector3 Position => transform.position;
        public bool Arrived => !walking;

        public static BowlingHero Spawn(Transform parent, bool female, Vector3 at, float facingYaw)
        {
            var root = new GameObject(female ? "Bowler Female" : "Bowler Male");
            root.AddComponent<GolfArcade.CharacterLod.HeroLodExempt>();   // full detail: the LOD copies of the bowling kit bodies show holes
            root.transform.SetParent(parent, false);
            root.transform.position = at;
            var prefab = Resources.Load<GameObject>(GolfArcade.Game.HeroAssets.Bowling(female));   // the bowling kit hero
            if (!prefab) prefab = TennisCustomization.HeroBase(female);
            if (!prefab) { Debug.LogError("[Bowling] match hero prefab missing: " + TennisCustomization.HeroPath(female)); return null; }
            var go = Instantiate(prefab, root.transform, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
            var hero = root.AddComponent<BowlingHero>();
            hero.Female = female;
            hero.Look = go.GetComponent<MatchHeroLook>();
            // no racket in the alley (its grip transform stays, its renderers hide)
            if (hero.Look && hero.Look.racketGrip) foreach (var r in hero.Look.racketGrip.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            hero.Anim = HubHeroAnimator.Attach(go, tennisRun: TennisRun);
            if (hero.Anim) { hero.Anim.GameTime = true; hero.Anim.AfterPose += hero.PoseArms; }
            // ARM-TORSO 12-02/03: the upper arms out of the torso while an authored bowling clip (Bowl_*) plays: the baked fix only while the arms on
            // screen are the clip's own (not the swing's pendulum / balance arm), the slow safety net always; Emote_* and the plaza moves as shipped
            if (hero.Look && hero.Anim) { var an = hero.Anim; HeroArmTorsoGuard.Attach(hero.Look, () => an && an.isActiveAndEnabled && an.Playing != null && an.Playing.StartsWith("Bowl") ? 1 : 0,
                list => { if (an && an.isActiveAndEnabled && an.Playing != null && an.Playing.StartsWith("Bowl") && float.IsNaN(hero.ArmDeg) && hero.Balance <= .01f) list.Add((an.Playing, an.ActionTime, an.Weights.w)); }); }
            if (hero.Look)
            {
                hero.upperArm = hero.Look.Bone(HumanBodyBones.RightUpperArm); hero.lowerArm = hero.Look.Bone(HumanBodyBones.RightLowerArm); hero.hand = hero.Look.Bone(HumanBodyBones.RightHand);
                hero.midProx = hero.Look.Bone(HumanBodyBones.RightMiddleProximal); hero.idxProx = hero.Look.Bone(HumanBodyBones.RightIndexProximal);
                hero.litProx = hero.Look.Bone(HumanBodyBones.RightLittleProximal); hero.midDist = hero.Look.Bone(HumanBodyBones.RightMiddleDistal);
                hero.leftUpper = hero.Look.Bone(HumanBodyBones.LeftUpperArm); hero.leftLower = hero.Look.Bone(HumanBodyBones.LeftLowerArm); hero.leftHand = hero.Look.Bone(HumanBodyBones.LeftHand);
                hero.lMidProx = hero.Look.Bone(HumanBodyBones.LeftMiddleProximal); hero.lIdxProx = hero.Look.Bone(HumanBodyBones.LeftIndexProximal); hero.lLitProx = hero.Look.Bone(HumanBodyBones.LeftLittleProximal);
                hero.gripR = HeroBallGrip.Find(hero.Look.Bone, false); hero.gripL = HeroBallGrip.Find(hero.Look.Bone, true);
                // HERO GRIPS 12-01: the new heroes' palms measured on their own hands (HeroGripSeat), not the classic palm constants
                if (hero.Look.IsHero1130 && HeroGripSeat.On)
                {
                    if (HeroGripSeat.Of(hero.Look.body, false) is { } sr) { hero.gripR.palmLocal = sr.normal; hero.gripR.pocketLocal = sr.Pocket(HeroGripSeat.BallA, 0); hero.gripR.skin = sr.Thickness(HeroGripSeat.BallA) * Mathf.Abs(hero.hand.lossyScale.x); }
                    if (HeroGripSeat.Of(hero.Look.body, true) is { } sl) { hero.gripL.palmLocal = sl.normal; hero.gripL.pocketLocal = sl.Pocket(HeroGripSeat.BallA, 0); hero.gripL.skin = sl.Thickness(HeroGripSeat.BallA) * Mathf.Abs(hero.leftHand.lossyScale.x); }
                }
                hero.trailThigh = hero.Look.Bone(HumanBodyBones.RightUpperLeg);
                hero.trailShin = hero.Look.Bone(HumanBodyBones.RightLowerLeg);
                hero.trailFoot = hero.Look.Bone(HumanBodyBones.RightFoot);
            }
            hero.target = at; hero.yaw = hero.targetYaw = facingYaw;
            root.transform.rotation = Quaternion.Euler(0, facingYaw, 0);
            return hero;
        }

        /// Puts the hero exactly here, moving at `groundSpeed` (the approach: the game drives the body).
        public void Drive(Vector3 position, float facingYaw, float groundSpeed)
        {
            walking = false; target = position; targetYaw = facingYaw; driven = true;
            transform.position = position; yaw = facingYaw; speed = groundSpeed;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
        }

        /// Walks to `position`, turning to face the way it goes, then turns to `facingYaw` on arrival
        /// (and sits down there when `sit`: the lounge settee). `via`: waypoints on the way (round the lounge furniture, down
        /// the step to the lounge floor), taken only when the destination changes.
        public void WalkTo(Vector3 position, float facingYaw, bool sit = false, IList<Vector3> via = null)
        {
            SettleApproach();
            bool moved = (position - target).sqrMagnitude > .0004f;
            target = position; targetYaw = facingYaw; sitOnArrival = sit;
            if (moved) { route.Clear(); if (via != null) route.AddRange(via); }
            walking = (position - transform.position).sqrMagnitude > .0004f;
            if (walking && moved && Anim) Anim.Seated = false;   // stand up first
        }
        bool sitOnArrival;
        readonly List<Vector3> route = new List<Vector3>();
        public Vector3 Target => target;
        /// Metres still to walk (along the waypoints), 0 when there.
        public float Remaining
        {
            get
            {
                if (!walking) return 0;
                float d = 0; var at = transform.position;
                foreach (var p in route) { d += Flat(p - at).magnitude; at = p; }
                return d + Flat(target - at).magnitude;
            }
        }

        /// Skips the rest of a walk: the hero is at the destination, facing its way (and seated, if it was going to sit).
        public void Snap()
        {
            if (!walking) return;
            route.Clear(); walking = false; speed = speedVel = yawVel = 0;
            transform.position = target; yaw = targetYaw;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (Anim) Anim.Seated = sitOnArrival;
        }

        /// The ball carried in both hands (walking up from the lounge, before the stance clip takes it).
        public bool CarryBothHands = true;
        /// Proof films only: the hands as they were before 10-27 (one-handed carry, no palms-in), for before/after pictures.
        public static bool LegacyHands;

        /// A one-shot reaction: an Emote_* clip from the standard set (e.g. "EmoteFistPump").
        public bool React(string emote)
        {
            if (!Anim) return false;
            SettleApproach();
            bool ok = Anim.Play(emote);
            if (!ok) Debug.LogWarning($"[Bowling] {name} has no emote '{emote}' (has: {string.Join(", ", Anim.Emotes)})");
            return ok;
        }

        // ---- the authored Bowl_* clips (BowlingClips). The approach clips carry the body's travel inside the clip (the hips run 3.55 m from the stance),
        // so while one plays the game leaves the root at the stance spot; when it ends the root moves where the bowler finished.
        string clipId; float clipStarted; bool approachClip, shiftPending;
        float followYaw, followFrom = -1;      // the follow-through is turned toward the path of the ball (SetFollowThrough)
        public bool HasClips => Anim && Anim.Has(BowlingClips.Shot);
        public bool ClipPlaying => Anim && Anim.Playing != null && Anim.Playing.StartsWith("Bowl");
        public bool ApproachClipPlaying => approachClip && ClipPlaying;
        /// An approach clip is in progress or has not yet settled the root (the game keeps the root at the stance until then).
        public bool ApproachActive => shiftPending;
        /// Seconds into the playing bowling clip.
        public float ClipTime => ClipPlaying ? Anim.ActionTime : 0;

        /// The ball's real heading (degrees about the vertical, + = toward the bowler's right) once it is released at clip time `releaseClipTime`: from then on the bowling arm is turned
        /// that way about the shoulder (the clip's own follow-through goes straight up the lane), so the hand follows through along the ball's path, whatever it is.
        public void SetFollowThrough(float headingDeg, float releaseClipTime)
        {
            followYaw = Mathf.Clamp(headingDeg * 2.5f, -25f, 25f); followFrom = releaseClipTime;
        }

        /// Plays a bowling clip (BowlingClips ids) from `at` seconds. `approach` marks the shot clips, whose root travel is applied on their end.
        public bool PlayClip(string id, float at = 0, bool loop = false, bool approach = false)
        {
            if (!Anim || !Anim.Has(id)) return false;
            if (!approach && !IsShotVariant(id)) SettleApproach();   // a reaction / walk clip starts from the stand where the shot ended
            if (!Anim.Play(id, loop, at)) return false;
            Anim.ActionRate = IsShotVariant(id) ? approachRate : 1;   // the approach and its release variants run on the game's time warp (BowlingApproach.Rate)
            clipId = id; clipStarted = Time.time - at;
            if (approach) followFrom = -1;
            if (approach) { approachClip = true; shiftPending = true; }
            return true;
        }

        float approachRate = 1;
        /// The game's playback rate for the approach clips this frame (BowlingApproach.Rate): smooth steps, a faster swing and release.
        public void SetApproachRate(float rate)
        {
            approachRate = rate;
            if (Anim && ClipPlaying && IsShotVariant(clipId)) Anim.ActionRate = rate;
        }

        static bool IsShotVariant(string id) => id.StartsWith("BowlRelease") || id.StartsWith("BowlDrop") || id.StartsWith("BowlFollow") || id == BowlingClips.Foul || id == BowlingClips.Shot;

        /// The stance at the start spot: a looping ready hold (the ball in both hands at the chest). Returns false when the clips are missing.
        public bool EnsureStance()
        {
            if (!HasClips) return false;
            if (ClipPlaying && Anim.Playing == BowlingClips.Stance) return true;
            if (ClipPlaying && (Anim.Playing == BowlingClips.Abort || approachClip)) return true;
            return PlayClip(BowlingClips.Stance, 0, true);
        }

        /// The approach clip has ended or the bowler starts walking: the root takes the position the clip finished at.
        void SettleApproach()
        {
            if (!shiftPending) return;
            shiftPending = false; approachClip = false;
            var p = transform.position + transform.forward * BowlingClips.EndForward(clipId);
            transform.position = p; target = p;
        }

        public const float WalkSpeed = 1.25f, SideStepSpeed = .8f;
        /// Every hero in the alley (the walkers keep out of each other's way).
        static readonly List<BowlingHero> Live = new List<BowlingHero>();
        void OnEnable() { if (!Live.Contains(this)) Live.Add(this); }
        void OnDisable() => Live.Remove(this);
        const float PersonalSpace = .8f;
        /// The last steps into the spot (the walker turns into place): no stepping round then.
        static bool settling0(float remaining, bool lastLeg) => lastLeg && remaining < .45f;
        /// Adnan 11-22: the trips between the lane, the ball return and the waiting spots are a jog on the tennis run ("super goofy and silly
        /// while looking correct"), at the pace its feet stay planted (HeroTennisDriver.runClipSpeed 5.8 m/s at the animator's slowest .6x);
        /// carrying the ball to the stance stays a walk. Off: the plaza's standard walk for everything (before/after films).
        public static bool TennisRun = true;
        public const float JogSpeed = 3.5f;
        /// OG MOVES: the OG jog's authored speed (OgMoves.json, jog natural_speed_mps 3.2): the planted foot stands still at 1x.
        public const float OgJogSpeed = 3.2f;
        const float JogDecel = 3.2f;
        /// How far ahead along the route the walker steers (corners become arcs of about this radius), how long the heading takes to
        /// settle into a turn, and the fastest it turns (deg/s).
        const float LookAhead = .55f, TurnTime = .16f, MaxTurn = 300, StopDecel = 1.4f;
        float yawVel, speedVel;
        /// The floor height under a point (BowlingGame: the approach, the lounge floor one step down, the players' dais).
        public static System.Func<Vector3, float> Ground;

        /// The point `ahead` metres further along the route (waypoints, then the destination) from the hero's projection on it.
        Vector3 PathPoint(float ahead)
        {
            var at = transform.position; at.y = 0;
            float left = ahead;
            foreach (var w in route)
            {
                var flat = Flat(w); float seg = (flat - at).magnitude;
                if (seg >= left) return at + (flat - at) * (left / seg);
                left -= seg; at = flat;
            }
            var t = Flat(target); float last = (t - at).magnitude;
            return last > 1e-4f ? at + (t - at) * Mathf.Min(1, left / last) : t;
        }

        /// The bowler's body x for a ball on `board` (a right-hander holds the ball outside the right hip).
        public static float BodyX(float board) => BowlingLane.BoardX(board) - .2f;

        /// The ball-return pickup (BowlingGame.PoseBallPickup): both palms reach to the sides of the ball at `LiftAt`, blended with the clip's arms by
        /// `LiftW` (0 = the clip alone).
        public Vector3 LiftAt; public float LiftW;
        void ReachBall(Vector3 centre, float w)
        {
            if (!upperArm || !lowerArm || !hand || !leftUpper || !leftLower || !leftHand) return;
            Vector3 up = transform.up, fwd = transform.forward, right = transform.right;
            float r = BowlingLane.BallRadius + .02f;
            var side = Vector3.ProjectOnPlane(right, up).normalized;
            var along = (fwd * .55f - up * .8f).normalized;   // fingers down and forward round the ball
            Reach(upperArm, lowerArm, hand, midProx, idxProx, litProx, false, centre, centre + side * r, along, w);
            Reach(leftUpper, leftLower, leftHand, lMidProx, lIdxProx, lLitProx, true, centre, centre - side * r, along, w);
        }

        /// Clips that hold the ball between both palms (seated with the ball; lifting it off the ball return).
        static bool TwoHandClip(string id) => id == BowlingClips.SitIdleBall || id == BowlingClips.Pickup || id == BowlingClips.PickupLow;
        /// Proof tools: the midpoint between the palms (the ball centre in a two-hand hold), in world space.
        /// FROSTBITE (12-03, Adnan: "make sure they are holding its handle, aka the curve, like an umbrella"): the candy cane ball
        /// (CandyCaneBall) is held by its crook, not as a ball: the bowling hand's fist closes round the crook's tube (CaneTubeR), the
        /// palms are not pushed out to a ball's surface, and the holes are not turned. Set by CandyCaneBall while the cane is worn.
        public bool CaneHold;
        public const float CaneTubeR = .034f;
        /// The crook's tube centre in the bowling hand's fist, the palm normal there (toward the curled fingers) and the knuckle line
        /// (toward the thumb). False when the hand has no grip bones.
        /// The bowling arm's shoulder (the cane hangs from the fist away from it as the arm swings).
        public Vector3 BowlingShoulder => upperArm ? upperArm.position : transform.position + transform.up * 1.4f + transform.right * .17f;
        public bool CaneGrip(out Vector3 centre, out Vector3 normal, out Vector3 across)
        {
            centre = normal = across = Vector3.zero;
            if (!HeroBallGrip.Valid(gripR)) return false;
            HeroBallGrip.Palm(gripR, out var c, out normal, out _, out across);
            centre = c + normal * (PalmSkin(gripR) + CaneTubeR);
            return true;
        }
        public Vector3 HandsMid => hand && leftHand ? .5f * (hand.position + leftHand.position) : transform.position;

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0) return;
            if (walking)
            {
                // 10-27 (Adnan: "walking feels clunky"): steered, not snapped. The body heads for a point LookAhead along the route, so
                // corners become arcs; the heading eases in and out of turns (it used to snap at 540 deg/s at every waypoint, and spun
                // round at the stance while already walking); the pace eases up, slows in a tight turn and settles onto the spot.
                while (route.Count > 0 && Flat(route[0] - transform.position).magnitude < LookAhead * .8f) route.RemoveAt(0);
                bool last = route.Count == 0;
                var flatTo = Flat(target - transform.position);
                float d = Remaining;
                bool sidestep = last && d < .9f && Mathf.Abs(flatTo.z) < .05f;   // a few boards across: shuffle sideways, still facing the pins
                var aim = last ? target : PathPoint(LookAhead);
                var dir = Flat(aim - transform.position);
                // Adnan 11-22 ("dont run through characters"): someone within reach ahead (a friend standing, a walker coming the other way) is
                // stepped round: away from them, and to the right of the way (two walkers meeting both keep right and pass)
                if (dir.sqrMagnitude > 1e-6f && !settling0(d, last))
                {
                    var fwdDir = dir.normalized; var push = Vector3.zero;
                    foreach (var o in Live)
                    {
                        if (!o || o == this) continue;
                        var away = Flat(transform.position - o.transform.position); float dd = away.magnitude;
                        if (dd > PersonalSpace || dd < 1e-4f || Vector3.Dot(fwdDir, -away / dd) < -.2f) continue;   // (behind: no matter)
                        float w = 1 - dd / PersonalSpace;
                        push += (away / dd + Vector3.Cross(Vector3.up, fwdDir) * .8f) * w;
                    }
                    if (push.sqrMagnitude > 1e-6f) dir = (fwdDir + push * 1.4f) * dir.magnitude;
                }
                float wantYaw = sidestep || dir.sqrMagnitude < 1e-6f ? targetYaw : Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                // the last steps: turn toward the way they will stand (into the seat: side-stepping round to face the room)
                bool settling = last && d < .6f;
                if (settling) wantYaw = Mathf.LerpAngle(wantYaw, targetYaw, Mathf.InverseLerp(.6f, .15f, d));
                yaw = Mathf.SmoothDampAngle(yaw, wantYaw, ref yawVel, TurnTime, MaxTurn, dt);
                float off = Mathf.Abs(Mathf.DeltaAngle(yaw, wantYaw));
                // OG MOVES 12-02: every trip is the OG jog at its own speed, the ball carried in the hug (jog_hug); a few boards across is the side-step
                bool ogMoves = Anim && Anim.OgActive;
                bool jog = (ogMoves || TennisRun && !Ball) && !sidestep && Anim;
                float jogSpeed = ogMoves ? OgJogSpeed : JogSpeed;
                float pace = sidestep ? SideStepSpeed : (jog ? jogSpeed : WalkSpeed) * Mathf.Lerp(.2f, 1, Mathf.InverseLerp(110, 25, off));   // facing away: turn first, a slow step or two
                // OG MOVES: with the stop one-shot armed the jog brakes to its entry speed at its own travel out, and the clip takes the last steps
                bool ogStop = ogMoves && jog && last && Anim.WillStop;
                if (ogStop) pace = Mathf.Min(pace, Mathf.Sqrt(Anim.StopEntrySpeed * Anim.StopEntrySpeed + 2 * JogDecel * Mathf.Max(0, d - Anim.StopTravel)) + .02f);
                else pace = Mathf.Min(pace, Mathf.Sqrt(2 * (jog ? JogDecel : StopDecel) * d) + .02f);      // brake to arrive at walking pace zero (not stop dead from 0.4 m/s)
                if (Anim)
                {
                    Anim.JogIntent = jog; Anim.RemainingHint = last ? d : -1;
                    Anim.Sideways = sidestep && flatTo.sqrMagnitude > 1e-6f ? Mathf.Sign(Vector3.Dot(flatTo, Quaternion.Euler(0, yaw, 0) * Vector3.right)) : 0;
                }
                if (Anim && Anim.Seated) pace = 0;                                  // still getting up
                speed = Mathf.SmoothDamp(speed, pace, ref speedVel, .12f, 6, dt);
                // OG MOVES: through `start` / `stop` the body moves exactly as their feet do (measured on the hero), so nothing skates
                if (ogMoves && Anim.TransSpeed >= 0) { speed = Anim.Transition == "stop" ? Mathf.Max(.12f, Anim.TransSpeed) : Anim.TransSpeed; speedVel = 0; }
                float step = speed * dt; if (last) step = Mathf.Min(step, flatTo.magnitude);
                var heading = sidestep || settling ? (dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.zero) : Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var p = transform.position + heading * step;
                p.y = Ground != null ? Mathf.MoveTowards(p.y, Ground(p), .9f * dt) : target.y;   // the step down to the lounge floor and back up
                transform.position = p;
                if (last && Flat(target - p).magnitude <= .01f) { walking = false; speedVel = 0; transform.position = target; }   // (the legs settle from the last slow step: speed decays below)
            }
            else
            {
                yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVel, TurnTime, MaxTurn, dt);
                if (!driven) speed = Mathf.MoveTowards(speed, 0, 6 * dt);   // the game stopped driving the body: come to rest
                if (Anim && sitOnArrival && Mathf.Abs(Mathf.DeltaAngle(yaw, targetYaw)) < 5) Anim.Seated = true;
            }
            if (!walking && Anim) { Anim.Sideways = 0; Anim.RemainingHint = -1; }
            // OG MOVES: the ball in both arms (idle_hug / jog_hug) whenever it is carried outside the bowling clips
            if (Anim) Anim.HoldBall = Anim.OgActive && CarryBothHands && !LegacyHands && Ball && !ClipPlaying && float.IsNaN(ArmDeg);
            driven = false;
            if (shiftPending && !ClipPlaying && Time.time - clipStarted > .2f) SettleApproach();
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (Anim) Anim.Tick(speed, dt);
        }

        /// The ball centre in the gripping hand: a frame from bone positions only (hand, middle / index / little knuckles), see BowlingClips.GripFrame.
        /// HERO GRIPS 12-01: palm skin over the bone line, measured (new heroes) or the classic constant; fingers sink this far into the holes.
        float PalmSkin(in HeroBallGrip.Hand g) => g.palmLocal != Vector3.zero ? g.skin : HeroBallGrip.PalmSkin(Female);
        public static float HoleDepth = .012f;

        Vector3 GripCentre()
        {
            // HERO GRIPS 12-01: the ball on the new hero's own palm (BowlingClips.GripFrame was fitted to the classic hand: 17 mm into the palm, beside the fist)
            if (gripR.palmLocal != Vector3.zero) return HeroBallGrip.Seat(gripR, BowlingLane.BallRadius, PalmSkin(gripR) + HeroGripSeat.BallClear);
            var k = BowlingClips.GripFrame(Female);
            Vector3 h0 = hand.position, pm = midProx.position;
            var e1 = (pm - h0).normalized;
            var s = idxProx.position - litProx.position;
            var e2 = (s - Vector3.Dot(s, e1) * e1).normalized;
            var e3 = Vector3.Cross(e1, e2);
            // the palm side is the one the curled middle finger folds toward (decided while the hand holds the ball, then kept)
            if (palmSign == 0 && midDist) { float d = Vector3.Dot(midDist.position - pm, e3); if (Mathf.Abs(d) > .004f) palmSign = Mathf.Sign(d); }
            if (palmSign < 0) e3 = -e3;
            return h0 + e1 * k.x + e2 * k.y + e3 * k.z;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        static void Aim(Transform bone, Transform child, Vector3 want)
        {
            if (!bone || !child) return;
            var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
        }

        /// Adnan 10-27: "hands are fucked up, inverted when not holding the ball, especially female". Empty-handed, the walk, the stand
        /// and the seat left the palms facing forward or up (the female most). Each hand is rolled about its own axis (wrist to middle
        /// knuckle) so the palm faces the thigh, a little back, as a relaxed arm hangs; seated, palm down on the thigh. `w` is the share
        /// of the pose that is not an authored clip (those keep their own hands).
        void PalmsIn(float w, float seat)
        {
            if (w < .01f) return;
            Vector3 up = transform.up, fwd = transform.forward, right = transform.right;
            seat = Mathf.SmoothStep(0, 1, seat);
            RollPalm(hand, midProx, idxProx, litProx, false, Vector3.Slerp((-right - fwd * .35f).normalized, -up, seat), w, ref palmRollR);
            RollPalm(leftHand, lMidProx, lIdxProx, lLitProx, true, Vector3.Slerp((right - fwd * .35f).normalized, -up, seat), w, ref palmRollL);
        }

        float palmRollR, palmRollL;
        /// Rolls the hand by the turn that brings its palm to `want`, eased over ~0.1 s (the turn the animation needs can jump as a clip
        /// blends in or out: applied at once, the hand flicked through ~1000 deg/s for a few frames as a walk started or stopped).
        void RollPalm(Transform hd, Transform mid, Transform idx, Transform lit, bool left, Vector3 want, float w, ref float applied)
        {
            if (!hd || !mid || !idx || !lit) return;
            var axis = (mid.position - hd.position).normalized;
            var across = Vector3.ProjectOnPlane(idx.position - lit.position, axis).normalized;   // toward the thumb side
            var palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);        // the way the palm faces
            var have = Vector3.ProjectOnPlane(palm, axis); var to = Vector3.ProjectOnPlane(want, axis);
            if (have.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return;
            float need = Vector3.SignedAngle(have, to, axis) * w;
            applied += Mathf.DeltaAngle(applied, need) * (1 - Mathf.Exp(-Time.deltaTime / .08f));
            hd.rotation = Quaternion.AngleAxis(applied, axis) * hd.rotation;
        }

        /// The two-handed carry (Adnan 10-27: "they should carry with two hands"): the ball in front of the belly, the bowling hand
        /// under it on the right, the other hand on its left side, palms toward the ball, elbows down by the ribs. Two-bone reach for
        /// each arm, blended with the clip's arms by `w`. Returns the ball centre.
        bool Carry(float w, out Vector3 centre, float lift = 0)
        {
            centre = default;
            if (!upperArm || !lowerArm || !hand || !leftUpper || !leftLower || !leftHand) return false;
            Vector3 up = transform.up, fwd = transform.forward, right = transform.right;
            var shoulders = .5f * (upperArm.position + leftUpper.position);
            float r = BowlingLane.BallRadius;
            centre = shoulders - up * (.3f - lift) + fwd * (.2f + r - lift * .3f);   // in front of the belly (EVERYDAY 11-23: `lift` raises it toward the chest for the stance)
            Reach(upperArm, lowerArm, hand, midProx, idxProx, litProx, false, centre, centre + (right * .8f - up * .55f).normalized * (r + .02f), fwd * .75f - up * .2f + right * .1f, w);
            Reach(leftUpper, leftLower, leftHand, lMidProx, lIdxProx, lLitProx, true, centre, centre + (-right * .95f + up * .2f).normalized * (r + .02f), fwd * .8f + up * .1f - right * .1f, w);
            return true;
        }

        /// OG MOVES: the ball centre between the two palms of the hug (palm centres pushed in along their normals by the ball's radius + skin).
        Vector3 HugCentre()
        {
            HeroBallGrip.Palm(gripR, out var pr, out var nr, out _, out _); HeroBallGrip.Palm(gripL, out var pl, out var nl, out _, out _);
            float r = BowlingLane.BallRadius + PalmSkin(gripR);
            var a = pr + nr.normalized * r; var b = pl + nl.normalized * r;
            var mid = .5f * (pr + pl);
            // the palms face each other across the ball: their midpoint is its centre; the normals only settle the depth when the palms are uneven
            return Vector3.Lerp(mid, .5f * (a + b), .3f);
        }

        /// One arm: the palm to `palm` (on the ball's surface), the fingers along `along`, the palm turned to face `ball`; the elbow down and out.
        void Reach(Transform ua, Transform la, Transform hd, Transform mid, Transform idx, Transform lit, bool left, Vector3 ball, Vector3 palm, Vector3 along, float w)
        {
            Quaternion r0 = ua.rotation, r1 = la.rotation, r2 = hd.rotation;
            Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
            along = along.normalized;
            var wrist = palm - along * .055f;   // the wrist sits behind the palm's centre
            Vector3 s = ua.position; float a = (la.position - s).magnitude, b = (hd.position - la.position).magnitude;
            var st = wrist - s; float d = Mathf.Clamp(st.magnitude, Mathf.Abs(a - b) + 1e-3f, a + b - 1e-3f); var n = st.normalized;
            float x = (a * a - b * b + d * d) / (2 * d), h = Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
            var pole = Vector3.ProjectOnPlane(-up - fwd * .25f + right * (left ? -.45f : .45f), n).normalized;
            var elbow = s + n * x + pole * h;
            Aim(ua, la, elbow - s);
            Aim(la, hd, s + n * d - elbow);
            if (mid)
            {
                Aim(hd, mid, along);
                if (idx && lit)
                {
                    // roll about the hand's axis so the palm faces the ball (palm normal by handedness, as HubHeroAnimator builds it)
                    var axis = (mid.position - hd.position).normalized;
                    var across = Vector3.ProjectOnPlane(idx.position - lit.position, axis).normalized;
                    var palmN = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);
                    var toBall = Vector3.ProjectOnPlane(ball - hd.position, axis);
                    if (toBall.sqrMagnitude > 1e-8f) hd.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(palmN, axis), toBall, axis), axis) * hd.rotation;
                }
            }
            if (w < 1)
            {
                Quaternion i0 = ua.rotation, i1 = la.rotation, i2 = hd.rotation;
                ua.rotation = Quaternion.Slerp(r0, i0, w); la.rotation = Quaternion.Slerp(r1, i1, w); hd.rotation = Quaternion.Slerp(r2, i2, w);
            }
        }

        void LateUpdate() { if (!Anim) PoseArms(); }

        /// 11-19 ("it looks as if the character just drops the ball"): the authored hand reaches the ankle and stops, so the ball left a hand that
        /// was slowing down and going nowhere. The bowling arm now reaches on down the lane through the release (a shoulder-elbow solve that moves the
        /// hand forward, eased in over the last 0.3 s before the release and out over the 0.5 s after), so the hand keeps its speed as the ball goes.
        static bool ReachClip(string id) => id == BowlingClips.Shot || id == BowlingClips.Straight || id == BowlingClips.Hook || id == BowlingClips.Backup
            || id == BowlingClips.FollowL || id == BowlingClips.FollowR;
        const float ReachFrom = 1.85f, ReachPeak = 2.30f, ReachEnd = 3.05f;

        void ReachThrough(float clipT)
        {
            // The arm keeps swinging up and through about the shoulder (it cannot reach further: it is already at full length) so the hand's pace falls
            // away over ~0.4 s instead of stopping inside 0.1 s. Eased in before the release, out as the clip's own arm gets to the top.
            float w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(ReachFrom, ReachPeak, clipT)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(ReachPeak, ReachEnd, clipT)));
            if (w < 1e-3f || !upperArm) return;
            upperArm.rotation = Quaternion.AngleAxis(-(Female ? 28f : 32f) * w, transform.right) * upperArm.rotation;
        }

        void RefineFollowThrough(float secondsAfterRelease)
        {
            if (secondsAfterRelease <= 0 || secondsAfterRelease >= .92f) return;

            Vector3 right = transform.right, up = transform.up, forward = transform.forward;
            float reach = SwingWeight(secondsAfterRelease, 0, .12f, .27f);
            float finish = SwingWeight(secondsAfterRelease, .10f, .40f, .92f);

            // Carry the hand down-lane first, then let the elbow bend as the arm rises.
            if (upperArm && lowerArm && hand)
            {
                upperArm.rotation = Quaternion.AngleAxis(18 * finish - 7 * reach, right) * upperArm.rotation;
                Vector3 forearm = hand.position - lowerArm.position;
                Vector3 lift = (up + forward * .32f + right * .08f).normalized;
                Aim(lowerArm, hand, Vector3.RotateTowards(forearm.normalized, lift, 27 * Mathf.Deg2Rad * finish, 0));
            }

            // Maintain the balance arm while the weight settles onto the slide foot.
            if (leftUpper && leftLower)
            {
                Vector3 arm = leftLower.position - leftUpper.position;
                Vector3 balance = (-right - forward * .25f).normalized;
                Aim(leftUpper, leftLower, Vector3.RotateTowards(arm.normalized, balance, 14 * Mathf.Deg2Rad * finish, 0));
            }

            // Lengthen the counterbalance on the airborne trail leg, leaving the slide leg planted.
            if (trailThigh && trailShin && trailFoot)
            {
                float airborne = Mathf.InverseLerp(.17f, .27f, trailFoot.position.y - transform.position.y);
                Vector3 shin = trailFoot.position - trailShin.position;
                Vector3 thigh = trailShin.position - trailThigh.position;
                Aim(trailShin, trailFoot, Vector3.RotateTowards(shin.normalized, thigh.normalized, 13 * Mathf.Deg2Rad * finish * airborne, 0));
            }
        }

        static float SwingWeight(float time, float start, float peak, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, peak, time)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(end, peak, time));

        /// The bowling layer on the hero's pose: the follow-through turned toward the ball's path, the ball in the hand (or carried in
        /// both), the scripted pendulum without clips, the empty hands' palms in. Runs inside HubHeroAnimator's pass (AfterPose).
        void PoseArms()
        {
            Vector3 up = transform.up, fwd = transform.forward, right = transform.right;
            if (!Ball) holdIn = 0;   // (EVERYDAY 11-23: the next ball's fingers close in again)
            if (ApproachClipPlaying && ReachClip(clipId)) ReachThrough(ClipTime);
            if (!Female && !Ball && ApproachClipPlaying && followFrom >= 0 &&
                (clipId == BowlingClips.Straight || clipId == BowlingClips.Hook || clipId == BowlingClips.Backup ||
                 clipId == BowlingClips.FollowL || clipId == BowlingClips.FollowR))
                RefineFollowThrough(ClipTime - followFrom);
            if (ClipPlaying && followFrom >= 0 && upperArm && Mathf.Abs(followYaw) > .05f)
            {
                float t = ClipTime - followFrom;
                float w = Mathf.SmoothStep(0, 1, t / .3f) * (1 - Mathf.SmoothStep(0, 1, (t - 1.6f) / 1.3f));   // turns in over 0.3 s after the release, stays through the swing, eases out
                if (w > 1e-3f) upperArm.RotateAround(upperArm.position, transform.up, followYaw * w);
            }
            // walking up with the ball (no clip yet, no scripted swing): both hands carry it in front of the belly, and the carry eases out as the stance clip takes over
            bool carrying = CarryBothHands && !LegacyHands && Ball && !ClipPlaying && float.IsNaN(ArmDeg);
            carryW = Mathf.MoveTowards(carryW, carrying ? 1 : 0, Time.deltaTime / .25f);
            // the ball-return pickup: the arms reach on down to the ball on the tray (the clip's lowest hands are about a quarter metre above it)
            if (ClipPlaying && LiftW > 1e-3f && TwoHandClip(clipId)) ReachBall(LiftAt, LiftW);
            if (ClipPlaying)
            {
                // the authored clip owns both arms; the ball sits where the fitted grip puts it (middle and ring fingers and the thumb in its holes)
                if (Ball && hand)
                {
                    float ct = ClipTime;
                    if (TwoHandClip(clipId) && leftHand)
                    {
                        // EVERYDAY 11-23 (audit B2: the ball floated between closed fists): between the palm centres, not the wrist bones, and
                        // then both palms are closed onto it
                        if (HeroBallGrip.Valid(gripR) && HeroBallGrip.Valid(gripL))
                        {
                            HeroBallGrip.Palm(gripR, out var pr, out _, out _, out _); HeroBallGrip.Palm(gripL, out var pl, out _, out _, out _);
                            Ball.position = .5f * (pr + pl);
                        }
                        else Ball.position = .5f * (hand.position + leftHand.position) + (clipId == BowlingClips.Pickup || clipId == BowlingClips.PickupLow ? Vector3.zero : fwd * .045f + up * .035f);
                    }
                    else if (midProx && idxProx && litProx) Ball.position = GripCentre();
                    else Ball.position = hand.position + -up * (BowlingLane.BallRadius * .75f) + right * .02f;
                    if (carryW > 0 && Carry(carryW, out var centre)) Ball.position = Vector3.Lerp(Ball.position, centre, carryW);
                    stanceW = Mathf.MoveTowards(stanceW, clipId == BowlingClips.Stance ? 1 : 0, Time.deltaTime / .22f);
#if UNITY_EDITOR
                    if (System.Environment.GetEnvironmentVariable("BALL_STANCE_HOLD") == "0") stanceW = 0;
#endif
                    float sw = Mathf.SmoothStep(0, 1, stanceW);
                    // HERO GRIPS 12-01 (reference: the stance holds the ball in the bowling hand, fingers and thumb in the holes, the other hand
                    // under it): the new heroes keep the ball in the bowling hand's grip through the stance and the off hand turns to support it.
                    // The chest carry steered both palms with directions authored for the classic hands: the bowling hand showed a thumbs-up beside the ball.
                    bool newGrip = gripR.palmLocal != Vector3.zero;
                    if (newGrip) sw = 0;
                    if (sw > 1e-3f && Carry(sw, out var chest, StanceLift)) Ball.position = Vector3.Lerp(Ball.position, chest, sw);
                    bool both = TwoHandClip(clipId) || carryW > .5f || sw > .5f;
                    ClosePalms(Ball.position, both, newGrip && stanceW > .5f);
                    Hold(both);
                }
                return;
            }
            if (carrying && Anim && Anim.OgActive && hand && leftHand)
            {
                // OG MOVES: the hug clip holds the ball to the chest; it sits between the palms (each palm then closed onto it, the fingers wrapped)
                var hug = HeroBallGrip.Valid(gripR) && HeroBallGrip.Valid(gripL) ? HugCentre() : .5f * (hand.position + leftHand.position) + fwd * .05f;
                Ball.position = carryW >= .999f || !HeroBallGrip.Valid(gripR) ? hug
                    : Vector3.Lerp(HeroBallGrip.Seat(gripR, BowlingLane.BallRadius, PalmSkin(gripR)), hug, Mathf.SmoothStep(0, 1, carryW));
                // (no ClosePalms here: the hug's palms are already on the ball, and its palm-facing turn switched in and out in one frame: 58-130 deg hand flips)
                Hold(carryW > .5f); return;
            }
            if (carrying && Carry(carryW, out var held))
            {
                // while the carry eases in (the ball just picked up), the ball rides on the bowling hand's palm and slides to the carry point as the arms arrive
                Ball.position = carryW >= .999f || !HeroBallGrip.Valid(gripR) ? held
                    : Vector3.Lerp(HeroBallGrip.Seat(gripR, BowlingLane.BallRadius, PalmSkin(gripR)), held, Mathf.SmoothStep(0, 1, carryW));
                ClosePalms(Ball.position, carryW > .5f);
                Hold(carryW > .5f); return;
            }
            // empty hands on the authored locomotion / stand / seat (no bowling clip): palms in
            if (!Ball && float.IsNaN(ArmDeg) && Anim && !LegacyHands && !Anim.OgActive) PalmsIn(1 - Anim.Weights.w, Anim.SeatWeight);   // (OG MOVES: the OG clips' own hands; this roll turned the hug's palms ~280 deg back to the thigh, a 97 deg flip in one frame)
            else palmRollR = palmRollL = 0;   // (eased in again from nothing when the hands are free)
            if (!float.IsNaN(ArmDeg) && upperArm)
            {
                // the pendulum: a straight arm a little out from the hip, so the ball clears the leg
                var dir = Quaternion.AngleAxis(-ArmDeg, right) * -up;
                dir = (dir + right * .14f).normalized;
                Aim(upperArm, lowerArm, dir);
                Aim(lowerArm, hand, dir);
            }
            if (Balance > .01f && leftUpper)
            {
                // off arm out to the side, near shoulder height, palm down (REFERENCES.md §1.3)
                var side = (-right * .9f + -up * .35f + fwd * .2f).normalized;
                var hang = leftLower && leftUpper ? (leftLower.position - leftUpper.position).normalized : -up;
                Aim(leftUpper, leftLower, Vector3.Slerp(hang, side, Balance));
                if (leftLower && leftHand) Aim(leftLower, leftHand, Vector3.Slerp((leftHand.position - leftLower.position).normalized, side, Balance));
            }
            if (Ball && hand)
            {
                // the ball sits in the palm, below and a little forward of the hand bone
                var down = !float.IsNaN(ArmDeg) ? (Quaternion.AngleAxis(-ArmDeg, right) * -up) : -up;
                Ball.position = hand.position + down * (BowlingLane.BallRadius * .75f) + right * .02f;
                Hold(false);
            }
        }

        /// The hands on the held ball (Adnan 10-27: "make sure it looks like they are actually holding it ... needs actual rigidness"), on the
        /// final arm pose, after the ball is placed. One-handed grip: the ball turned so its holes are under the middle and ring fingers and
        /// the thumb, the index and little fingers laid on its surface. Two hands (carry, seated): every finger and both thumbs closed on
        /// the surface. A free hand within reach of the ball (the stance's both-hands start) closes on it too.
        void Hold(bool twoHands)
        {
            if (!Ball) { holdIn = 0; return; }
            holdIn = Mathf.MoveTowards(holdIn, 1, Time.deltaTime / HoldIn); float hw = Mathf.SmoothStep(0, 1, holdIn);
#if UNITY_EDITOR
            if (System.Environment.GetEnvironmentVariable("BALL_GRIP") == "0") return;
#endif
            if (CaneHold)
            {
                // FROSTBITE: the bowling hand's fingers and thumb closed round the crook; a free off hand eases into a loose fist
                float fp = HeroBallGrip.FingerPad(Female);
                if (CaneGrip(out var g, out _, out _)) HeroBallGrip.Wrap(gripR, g, CaneTubeR, fp, hw, true, 125);
                if (twoHands && HeroBallGrip.Valid(gripL))
                {
                    HeroBallGrip.Palm(gripL, out var lc, out var ln, out _, out _);
                    HeroBallGrip.Wrap(gripL, lc + ln * (HeroBallGrip.PalmSkin(Female) + .03f), .03f, fp, hw * .7f, true, 110);
                }
                return;
            }
            float r = BowlingLane.BallRadius, pad = HeroBallGrip.FingerPad(Female);
            var c = Ball.position;
            if (twoHands)
            {
                HeroBallGrip.Wrap(gripR, c, r, pad, hw);
                HeroBallGrip.Wrap(gripL, c, r, pad, hw);
                return;
            }
            AlignHoles(c);
            HeroBallGrip.Wrap(gripR, c, r, pad, hw, maxCurl: gripR.palmLocal != Vector3.zero ? 115 : 95, holes: true);   // (HERO GRIPS 12-01: her little finger stopped 8 mm short at 95 degrees)
            if (gripR.palmLocal != Vector3.zero) { HeroBallGrip.SinkHoles(gripR, c, r, HoleDepth, hw); AlignHoles(c); }   // HERO GRIPS 12-01
            if (HeroBallGrip.Valid(gripL))
            {
                HeroBallGrip.Palm(gripL, out var pc, out _, out _, out _);
                float gap = (pc - c).magnitude - r;   // palm centre to the ball's surface
                float w = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.03f, .08f, gap));
                if (w > .01f) HeroBallGrip.Wrap(gripL, c, r, pad, w * hw);
            }
        }

        /// EVERYDAY 11-23 (audit B1/B2): the palms on the ball's surface. Measured before (BowlingFilm grip.csv): the pickup's palms 2.5-4.5 cm off
        /// the ball (it floated between them) and the stance's steadying palm 2.5 cm INSIDE it (its fingers buried, the ball seemed to float
        /// over empty hands). Each wrist moves along the palm-to-centre line by the error (two-bone solve, the hand's turn kept), twice.
        /// `both`: both palms are closed onto the ball; otherwise only a palm inside the ball is moved out (the bowling hand's fingers own its grip).
        void ClosePalms(Vector3 c, bool both, bool supportLeft = false)
        {
            if (CaneHold) return;   // FROSTBITE: a cane in the fist, no ball surface to close the palms on
#if UNITY_EDITOR
            if (System.Environment.GetEnvironmentVariable("BALL_PALMS") == "0") return;
#endif
            float r = BowlingLane.BallRadius, want = HeroBallGrip.PalmSkin(Female) + .007f;
            if (gripR.palmLocal != Vector3.zero) want = PalmSkin(gripR) + HeroGripSeat.BallClear;   // HERO GRIPS 12-01: the measured palm
            void One(in HeroBallGrip.Hand g, Transform ua, Transform la, Transform hd, bool close)
            {
                if (!HeroBallGrip.Valid(g) || !ua || !la || !hd) return;
                // HERO GRIPS 12-01: the new hands' palms sit at another roll on the hand bone than the classic ones the clips were keyed for
                // (in the two-hand stance the bowling hand showed its thumb side to the ball): a palm that holds the ball turns to face it
                if (close && g.palmLocal != Vector3.zero) HeroBallGrip.FacePalm(g, c, 1, 75);
                for (int it = 0; it < 2; it++)
                {
                    HeroBallGrip.Palm(g, out var pc, out _, out _, out _);
                    var off = pc - c; float d = off.magnitude; if (d < 1e-4f) return;
                    float err = d - r - want;
                    if (!close && err > 0) return;                 // only out of the ball
                    if (Mathf.Abs(err) < .002f) return;
                    err = Mathf.Clamp(err, -.06f, .08f);
                    var keep = hd.rotation;
                    HeroPoseSafety.Solve(ua, la, hd, hd.position - off / d * err);
                    hd.rotation = keep;
                }
            }
            if (both) One(gripR, upperArm, lowerArm, hand, true);
            One(gripL, leftUpper, leftLower, leftHand, both || supportLeft);
        }

        /// Turns the ball so its holes (found on its mesh: the vertices well inside the radius) face the gripping fingers' tips.
        void AlignHoles(Vector3 c)
        {
            if (!holeKnown)
            {
                holeKnown = true;
                var mf = Ball.GetComponentInChildren<MeshFilter>();
                if (mf && mf.sharedMesh && mf.sharedMesh.isReadable)
                {
                    var v = mf.sharedMesh.vertices; var sum = Vector3.zero; float rMax = 0;
                    foreach (var p in v) rMax = Mathf.Max(rMax, p.magnitude);
                    foreach (var p in v) if (p.magnitude < rMax * .9f) sum += p.normalized;
                    if (sum.sqrMagnitude > 1e-6f) holeLocal = Ball.InverseTransformDirection(mf.transform.TransformDirection(sum.normalized)).normalized;
                    if (!logged) { logged = true; Debug.Log($"[BowlingHero] ball hole axis (ball space) {holeLocal.x:0.0000},{holeLocal.y:0.0000},{holeLocal.z:0.0000} mesh {mf.sharedMesh.name}"); }
                }
            }
            if (holeLocal == Vector3.zero || !HeroBallGrip.Valid(gripR)) return;
            Transform Tip(Transform p) { var t = p; for (int i = 0; i < 2 && t && t.childCount > 0; i++) t = t.GetChild(0); return t; }
            var mid = Tip(gripR.middle); var ring = gripR.ring ? Tip(gripR.ring) : mid; var thumb = gripR.thumb ? Tip(gripR.thumb) : mid;
            if (!mid) return;
            var want = ((mid.position + ring.position + thumb.position) / 3 - c);
            if (want.sqrMagnitude < 1e-6f) return;
            var have = Ball.TransformDirection(holeLocal);
            Ball.rotation = Quaternion.FromToRotation(have, want.normalized) * Ball.rotation;
        }
    }
}
