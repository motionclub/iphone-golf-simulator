using System.Collections.Generic;
using GolfArcade.Tennis;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GolfArcade.Hub
{
    /// Plays the match hero's own clips in the plaza: Idle, Walk and RunForward by ground speed (the planted foot moves at the hero's
    /// speed: clip rate = speed / the clip's planted-foot speed, the numbers ServeAndFeetWire measured into HeroTennisDriver), and
    /// any emote or intro clip as a one-shot. The prefab's HeroTennisDriver is left unbuilt: it is a puppet of a TennisActor and
    /// the plaza has none. The garment correctives the driver runs after each pose run here too, so the kit deforms the same way.
    [DefaultExecutionOrder(900)]
    public sealed class HubHeroAnimator : MonoBehaviour
    {
        public MatchHeroLook look;
        public float walkClipSpeed = 1.25f, runClipSpeed = 3.25f;
        /// Clips run on game time instead of unscaled time (bowling: its proof films step a fixed capture clock;
        /// the plaza keeps unscaled time because a match loading behind it pauses Time.timeScale).
        public bool GameTime;
        /// Walk and run on one stride phase (baseball: runners and fielders speed up and slow down all the time).
        public bool SyncGait;
        float gaitPhase;
        /// Playback rate of the action clip (1 = as authored). Bowling time-warps its approach to the player's own swing.
        public float ActionRate = 1;
        /// The fastest the run cycle may play (x its authored rate). Baseball's base runners sprint ~8 m/s on the OG jog (3.2 m/s): 1.45 skated.
        public float MaxRunRate = 1.45f;
        /// Planted-foot speeds of the standard Walk / Run cycles at 1x (work/emote-standard/scripts/gait.py: 2 x 0.64 m per 1.067 s, 2 x 1.167 m per 0.667 s).
        public const float StandardWalkSpeed = 1.2f, StandardRunSpeed = 3.5f;
        /// Ground speeds where the legs hand over from the walk to the run (both clips at their matched rate in between).
        public const float WalkTop = 1.75f, RunFrom = 2.55f;

        enum Slot { Idle, Walk, Run, Action, HugIdle, HugRun, SideL, SideR, Trans }
        PlayableGraph graph; AnimationMixerPlayable mixer;
        AnimationClipPlayable idle, walk, run, action;
        // ---- OG MOVES 12-02 (OgMoves; OG_MOVES=0 = the shipped clips): the hand-built OG-style set. Idle / Walk / Jog by ground speed (each
        // at its authored speed), side-steps, the ball-hug hold (bowling carry), start / stop / 90-degree step-turns as one-shots on the legs
        // (OG_MOVES_TRANSITIONS=0 off), and the Og_* one-shots (react_*). The clips carry their own arms and hands, so the plaza's arm passes
        // (relaxed stand, run pump, elbow / wrist ease, walking finger curl, empty-hand emote pass) stay off on them.
        OgMoves.Set og;
        public bool OgActive => og != null;
        AnimationClipPlayable hugIdle, hugRun, sideL, sideR, trans;
        float hugLen = 1, hugRunLen = 1, sideLen = 1, sideSpeed = 1.4f, hugW, sideW, sideSign = 1; double hugT, hugRunT, sideT;
        /// OG: the hero carries the bowling ball in both arms (idle_hug / jog_hug), eased over a quarter second.
        public bool HoldBall;
        /// OG: the owner moves the hero sideways, facing ahead (-1 = to its left, 1 = to its right, 0 = forward); the side-step clips play.
        public float Sideways;
        /// OG: the owner is heading off at a jog (bowling trips): leaving the stand plays `start`, coming in plays `stop`.
        public bool JogIntent;
        string transName; float transLen, transW; double transT; float transYaw;
        float prevSpeed, fastAt = -10, clock;
        static readonly bool TransitionsOn = System.Environment.GetEnvironmentVariable("OG_MOVES_TRANSITIONS") != "0";
        /// Diagnostics: the transition one-shot playing ("start", "stop", "turn_l", "turn_r") or null, and the body's lag behind the owner's facing (deg).
        public string Transition => transName;
        public float BodyLag => bodyOff;
        public int TurnsPlayed { get; private set; }
        /// OG: metres the owner still has to go to its stop (-1 = not heading for a stop): the `stop` one-shot starts when it equals the stop's own travel.
        public float RemainingHint = -1;
        /// OG: while `start` / `stop` play, the ground speed their feet show (m/s; the owner moves the hero at it so nothing skates), else -1.
        public float TransSpeed => og == null ? -1 : transName == "start" ? Prof(startProf, (float)transT) : transName == "stop" ? Prof(stopProf, (float)transT) : -1;
        /// OG: the stop one-shot is armed (the owner brakes to StopEntrySpeed at StopTravel metres out instead of to zero).
        public bool WillStop => og != null && TransitionsOn && stopProf != null && !HoldBall && Mathf.Abs(Sideways) < .1f && playing == null && !Seated;
        public float StopTravel { get; private set; }
        public float StopEntrySpeed => stopProf != null && stopProf.Length > 0 ? stopProf[0] : 0;
        float[] startProf, stopProf; const float ProfStep = 1 / 60f;
        static float Prof(float[] p, float t) { if (p == null || p.Length == 0) return -1; float x = t / ProfStep; int i = Mathf.Clamp((int)x, 0, p.Length - 1), j = Mathf.Min(i + 1, p.Length - 1); return Mathf.Lerp(p[i], p[j], x - i); }
        float idleLen, walkLen, runLen, actionLen; double idleT, walkT, runT, actionT;
        float wIdle = 1, wWalk, wRun, wAction, actionFade;
        readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        string playing; bool actionLoops;
        Transform[] toes = new Transform[2]; float toeRest; readonly Vector3[] lastToe = new Vector3[2];
        HeroPoseSafety safety;

        public float Speed { get; private set; }
        /// Runs after the pose (clips, relaxed stand, seat, hand clearance) and before the arm skinning and garment passes, so a pose
        /// layered here is the one drawn (bowling 10-27: arms posed later in the frame by an order-950 LateUpdate never reached the skin).
        public event System.Action AfterPose;
        /// Diagnostics: the leg blend actually applied this frame (idle, walk, run, action).
        public Vector4 Weights => new Vector4(wIdle, wWalk, wRun, actionFade);
        public string Playing => playing;
        public bool ActionActive => playing != null;
        /// Diagnostics for the FEET gate: the fastest planted toe this frame (m/s), 0 when no toe is planted.
        public float PlantedToeSpeed { get; private set; }
        public IEnumerable<string> Emotes => clips.Keys;

        /// `tennisRun` (bowling, Adnan 11-22: "the tennis running is really good ... super goofy and silly while looking correct"): the run
        /// is the match hero's own tennis RunForward at its measured foot speed, not the plaza's standard Run. Off everywhere else.
        public static HubHeroAnimator Attach(GameObject hero, bool tennisRun = false)
        {
            var look = hero.GetComponent<MatchHeroLook>();
            var driver = hero.GetComponent<HeroTennisDriver>();
            if (!look || !look.animator) return null;
            var a = hero.AddComponent<HubHeroAnimator>(); a.look = look;
            // IDLE HANDS 10-24: the plaza hero holds nothing (the racket's renderers are hidden, but its grip transform still rides in the right
            // hand), so the match grip pass must not run here: it wrapped the right fingers round the invisible handle (the male claw, the
            // female thumb-index pinch) and re-curled the left from the cupped bind pose (her hook), after this stand had relaxed them.
            var grip = hero.GetComponent<HeroGripPolish>(); if (grip) grip.enabled = false;
            a.CaptureRest();   // the prefab's bind pose, before any clip has posed it
            AnimationClip idleClip = null, walkClip = null, runClip = null, tennisRunClip = null; float tennisRunSpeed = 0;
            if (driver)
            {
                driver.enabled = false;
                driver.ResolvePerformanceClips();
                a.walkClipSpeed = driver.walkClipSpeed; a.runClipSpeed = driver.runClipSpeed;
                foreach (var s in driver.slots)
                {
                    if (!s.clip) continue;
                    switch (s.id)
                    {
                        case HeroTennisDriver.Clip.Idle: idleClip = s.clip; break;
                        case HeroTennisDriver.Clip.Ready: if (!idleClip) idleClip = s.clip; break;
                        case HeroTennisDriver.Clip.Walk: walkClip = s.clip; break;
                        case HeroTennisDriver.Clip.RunForward: runClip = s.clip; tennisRunClip = s.clip; tennisRunSpeed = driver.runClipSpeed; break;
                        default:
                            if (HeroTennisDriver.IsEmote(s.id) || s.id == HeroTennisDriver.Clip.CelebratePoint || s.id == HeroTennisDriver.Clip.MatchWin)
                                a.clips[s.id.ToString()] = s.clip;
                            break;
                    }
                }
            }
            // EMOTE STANDARD: the plaza walks / runs on the standard empty-handed locomotion cycles and plays the empty-handed
            // versions of the emotion set (the plaza hero carries no racket); Resources/HeroMoves/<Sex>/ (Walk, Run, Emote_*).
            foreach (var c in Resources.LoadAll<AnimationClip>("HeroMoves/" + (look.female ? "Female" : "Male")))
            {
                if (c.name.StartsWith("__preview__")) continue;
                if (c.name == "Walk") { walkClip = c; a.walkClipSpeed = StandardWalkSpeed; }
                else if (c.name == "Run") { runClip = c; a.runClipSpeed = StandardRunSpeed; }
                else if (c.name.StartsWith("Emote_")) a.clips[c.name.Replace("_", "")] = c;
                else if (c.name.StartsWith("Bowl_")) a.clips[c.name.Replace("_", "")] = c;   // BOWLING ANIMATION: authored bowling set (BowlingClips)
            }
            if (OgMoves.On)
            {
                var set = OgMoves.For(look.female);
                if (set.Clip("idle") && set.Clip("walk") && set.Clip("jog"))
                {
                    a.og = set; idleClip = set.Clip("idle"); walkClip = set.Clip("walk"); runClip = set.Clip("jog");
                    a.walkClipSpeed = set.Speed("walk", 1.3f); a.runClipSpeed = set.Speed("jog", 3.2f); tennisRun = false;
                    foreach (var kv in set.clips) a.clips["Og_" + kv.Key] = kv.Value;
                }
            }
            if (tennisRun && tennisRunClip) { runClip = tennisRunClip; a.runClipSpeed = tennisRunSpeed; a.mirrorRunArm = true; }
            a.Build(idleClip, walkClip, runClip);
            return a;
        }

        // ---- the plaza stance: the clips' idle is the tennis ready crouch, so standing still blends to a relaxed pose built from the
        // hero's own bind pose (straight legs, upright spine), with the arms hanging and the elbows soft, plus breathing and a slow
        // weight shift. Only the idle share of the blend is relaxed, so walking and running stay exactly as authored.
        readonly List<(Transform bone, Quaternion rot, Vector3 pos)> rest = new List<(Transform, Quaternion, Vector3)>();
        readonly Dictionary<Transform, Quaternion> relaxed = new Dictionary<Transform, Quaternion>();
        Transform hipsBone, spineBone, chestBone, headBone; Vector3 hipsRest, hipsRelaxed, hipsSeated;
        readonly Dictionary<Transform, Quaternion> seated = new Dictionary<Transform, Quaternion>();
        /// Sit on a bench (a bay): blends to the seated pose in about half a second. The hips sit `SeatHeight` above the feet.
        public bool Seated;
        public float SeatWeight { get; private set; }
        public const float SeatHeight = .56f;
        public float RelaxWeight { get; private set; }
        void CaptureRest()
        {
            var seen = new HashSet<Transform>();
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = look.Bone(b); if (!t || !seen.Add(t)) continue;
                rest.Add((t, t.localRotation, t.localPosition)); relaxed[t] = t.localRotation;
            }
            hipsBone = look.Bone(HumanBodyBones.Hips); spineBone = look.Bone(HumanBodyBones.Spine); chestBone = look.Bone(HumanBodyBones.Chest) ?? spineBone; headBone = look.Bone(HumanBodyBones.Head);
            if (hipsBone) hipsRest = hipsBone.localPosition;
            BuildRelaxedPose();
            foreach (var r in rest) relaxed[r.bone] = r.bone.localRotation;
            if (hipsBone) hipsRelaxed = hipsBone.localPosition;
            BuildSeatedPose();
            foreach (var r in rest) seated[r.bone] = r.bone.localRotation;
            if (hipsBone) hipsSeated = hipsBone.localPosition;
            // MENU STANCES (Adnan 10-26: "look at overwatch and copy their most simple poses"): each built from the relaxed stand
            for (int i = 0; i < StanceNames.Length; i++)
            {
                foreach (var r in rest) r.bone.localRotation = relaxed[r.bone];
                if (hipsBone) hipsBone.localPosition = hipsRelaxed;
                BuildStance(i);
                var pose = new Dictionary<Transform, Quaternion>();
                foreach (var r in rest) pose[r.bone] = r.bone.localRotation;
                stances.Add((pose, hipsBone ? hipsBone.localPosition : Vector3.zero));
            }
            foreach (var r in rest) { r.bone.localRotation = r.rot; r.bone.localPosition = r.pos; }
        }
        /// Poses the skeleton (from the prefab's ready stance) into a relaxed stand, bone by bone in world space: spine upright, head
        /// level, legs under the hips with flat feet (the hips drop or rise so the ankles stay at their height), arms hanging with soft elbows.
        void BuildRelaxedPose()
        {
            var root = transform; Vector3 up = root.up, fwd = root.forward, right = root.right;
            Transform B(HumanBodyBones b) => look.Bone(b);
            void Aim(Transform bone, Transform child, Vector3 want)
            {
                if (!bone || !child) return;
                var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
                bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
            }
            var lAnkle = B(HumanBodyBones.LeftFoot); var rAnkle = B(HumanBodyBones.RightFoot);
            float ankleY = lAnkle && rAnkle ? Mathf.Min(lAnkle.position.y, rAnkle.position.y) : 0;
            // spine chain upright, a touch of forward lean in the chest
            Aim(B(HumanBodyBones.Spine), B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Neck), up);
            Aim(B(HumanBodyBones.Chest), B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Neck), up + fwd * .04f);
            if (B(HumanBodyBones.UpperChest)) Aim(B(HumanBodyBones.UpperChest), B(HumanBodyBones.Neck), up + fwd * .04f);
            Aim(B(HumanBodyBones.Neck), B(HumanBodyBones.Head), up + fwd * .1f);
            var head = B(HumanBodyBones.Head);
            if (head) { var f = Vector3.ProjectOnPlane(head.forward, up); if (f.sqrMagnitude > 1e-6f) head.rotation = Quaternion.FromToRotation(f.normalized, fwd) * head.rotation; head.rotation = Quaternion.AngleAxis(9f, right) * head.rotation; }
            // legs: thigh and shin straight down (feet a little apart), then the feet flat and pointing forward, slightly out
            foreach (var (ul, ll, ft, toe, side) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, -1f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 1f) })
            {
                Aim(B(ul), B(ll), -up + right * side * .04f + fwd * .015f);
                Aim(B(ll), B(ft), -up + fwd * -.02f);
                var foot = B(ft); var t = B(toe);
                if (foot && t) { var d = t.position - foot.position; var flat = Vector3.ProjectOnPlane(fwd + right * side * .12f, up).normalized * d.magnitude; flat.y = d.y; Aim(foot, t, flat); }
            }
            // keep the ankles where they were (the straight legs are longer than the crouch)
            float nowY = lAnkle && rAnkle ? Mathf.Min(lAnkle.position.y, rAnkle.position.y) : 0;
            if (hipsBone) hipsBone.position += up * (ankleY - nowY);
            // arms hang: upper arm down, just clear of the torso, forearm a touch forward and IN toward the thigh, hand in line
            // (MENU HERO 10-19, Adnan "arms stuck out": was upper .2 out, forearm .1 out + .3 forward, which flared the hands away from the body;
            // Switch Sports / Fall Guys stand with the hands by the thighs, work/menu-hero/REFERENCES.md)
            // IDLE HANDS 10-24 (Adnan "they act as if they are holding something"): the forearms hung .16 forward, which put the hands in
            // front of the thighs as if carrying something; they now hang almost straight, so the hands sit beside the thighs (work/idle-hands-20261024)
            foreach (var (ua, la, hd, mid, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, -1f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 1f) })
            {
                Aim(B(ua), B(la), -up + right * side * .13f + fwd * UpperArmForward);
                Aim(B(la), B(hd), -up - right * side * .02f + fwd * ForearmForward);
                // a straight wrist (both heroes; 10-19 female only, the male's bent wrist read as a hook)
                if (B(hd) && B(la)) Aim(B(hd), B(mid), (B(hd).position - B(la).position).normalized);
                // palm toward the thigh: roll the hand so its knuckle line (little -> index) points forward. The thumb's root was used before,
                // but it sits on the palm side of the wrist, so the roll left the palm turned back.
                var hand = B(hd); var m = B(mid);
                var ip = B(side < 0 ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal); var lp = B(side < 0 ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
                if (hand && m && ip && lp)
                {
                    var axis = (m.position - hand.position).normalized;
                    var t0 = Vector3.ProjectOnPlane(ip.position - lp.position, axis); var t1 = Vector3.ProjectOnPlane(fwd - right * side * PalmTurnIn, axis);
                    if (t0.sqrMagnitude > 1e-8f && t1.sqrMagnitude > 1e-8f) hand.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(t0, t1, axis), axis) * hand.rotation;
                }
                RelaxFingers(side < 0);
            }
        }
        /// The hanging arm (IDLE HANDS 10-24): forward share of the upper arm and forearm aims, and how far the knuckle line turns in from
        /// straight forward (palm a little toward the back of the thigh, as a relaxed arm hangs).
        const float UpperArmForward = -.1f, ForearmForward = .05f, PalmTurnIn = .12f;

        /// A standing hand (10-19, Adnan "her hands are all over the place"): the bind pose keeps the racket-grip curl of the ready stance, so
        /// the relaxed hands showed fingers bunched into a claw / a pinched O (worse on the smaller female hand). The fingers instead fall
        /// together in a soft curl toward the palm (each joint a little more than the one before, the little finger the most) with the thumb
        /// resting along the side of the index finger.
        /// IDLE HANDS 10-24 (both heroes now): the curl is built in the hand's own frame (its axis to the middle knuckle, the knuckle line,
        /// the palm normal from the hand's handedness) rather than from world down / forward / toward the thigh, which no longer matched
        /// the hand once the wrist followed the forearm: the fingers curled partly sideways (the female's cupped hook) and the index
        /// met the thumb (her pinch).
        /// EVERYDAY 11-23 (audit A7): the stand takes the walk's curl (HER HANDS 11-12), so the hand no longer changes shape when the hero
        /// starts or stops; the old standing table (index nearly straight) stays for the stances that call CurlFingers directly.
        void RelaxFingers(bool left) => CurlFingers(left, 1, WalkMore, 18f, 30f, 15f);
        /// A fist (`amount` 1 = closed, .6 = loose): each finger's knuckles bent by set angles (a multiple of the relaxed curl never closes a
        /// hand: the index barely bends), the thumb laid across the front of the index and middle fingers.
        internal void Fist(bool left, float amount)
        {
            string side = left ? "Left" : "Right";
            Transform Bn(string n) => look.Bone((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + n));
            var hand = Bn("Hand"); var ip = Bn("IndexProximal"); var mp = Bn("MiddleProximal"); var lp = Bn("LittleProximal");
            if (!hand || !ip || !mp || !lp) return;
            var axis = (mp.position - hand.position).normalized;
            var across = Vector3.ProjectOnPlane(ip.position - lp.position, axis).normalized;
            var palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);
            Vector3 Dir(Vector3 from, float deg) => (from * Mathf.Cos(deg * Mathf.Deg2Rad) + palm * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
            for (int k = 0; k < Fingers.Length; k++)
            {
                var p = Bn(Fingers[k] + "Proximal"); var i = Bn(Fingers[k] + "Intermediate"); var d = Bn(Fingers[k] + "Distal");
                if (!p || !i || !d) continue;
                float a1 = (70 + 6 * k) * amount, a2 = a1 + 95 * amount, a3 = a2 + 55 * amount;
                HeroHands.NaturalFinger(look, left, k, p, i, d, axis, across, palm, FingerFan[k] * .5f, a1, a2, a3);   // NATURAL FINGERS 11-23
            }
            var tp = Bn("ThumbProximal"); var ti = Bn("ThumbIntermediate"); var td = Bn("ThumbDistal");
            if (tp && ti && td)
            {
                AimBone(tp, ti, Vector3.Lerp((axis * .97f + across * .40f + palm * .32f).normalized, (axis * .55f + palm * .55f + across * .25f).normalized, amount));
                AimBone(ti, td, Vector3.Lerp((axis * .97f + across * .34f + palm * .40f).normalized, (palm * .55f - across * .65f + axis * .3f).normalized, amount));
                AimTip(td, Vector3.Lerp((axis * .97f + across * .28f + palm * .46f).normalized, (palm * .35f - across * .9f).normalized, amount));
            }
        }
        /// The relaxed curl at `curl` times its angles (MENU STANCES: 3.2 is a loose fist, Mei's / Soldier: 76's hands).
        /// HER HANDS 2026-11-12: the walking hand curls more evenly than the standing one (whose index stays nearly straight).
        static readonly float[] WalkMore = { .8f, 1f, 1.1f, 1.2f };

        // ---- EVERYDAY 11-23 (audit C3): the empty-handed jog on the tennis RunForward (bowling) kept that clip's racket arm: the right elbow
        // locked at ~72 degrees with no swing while the knees pumped. The left arm's swing (upper arm, forearm, hand directions in the chest's
        // frame) is recorded per stride phase, and the right arm takes the mirror image from half a stride earlier, eased in by the run's share.
        // RUN_MIRROR_ARM=0 (Editor) switches it off.
        bool mirrorRunArm; const int RunBins = 48;

        // ---- EVERYDAY 11-23 round 3: RUN ARM PUMP. A cartoon sprinter's arms: each arm swings well forward (the hand comes up toward the chin)
        // and well back behind the hip, elbow bent about a right angle (more in front), loose fists, always against its own side's leg. The
        // swing is read from the feet every frame (which foot is ahead, against the largest stride seen lately), so it stays in time with any
        // run clip and any speed. Eased in by the run's share of the legs. RUN_ARM_STYLE=0 off, =mirror the earlier mirrored right arm;
        // RUN_PUMP_FWD / RUN_PUMP_BACK / RUN_PUMP_ELBOW (degrees) tune it in the Editor.
        float pumpStride = .2f, pumpX, pumpW; Vector3 pumpRight;
        static float Tun(string k, float d) => float.TryParse(System.Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
        static readonly float PumpFwd = Tun("RUN_PUMP_FWD", 64f), PumpBack = Tun("RUN_PUMP_BACK", 85f), PumpElbow = Tun("RUN_PUMP_ELBOW", 88f);
        string RunArmStyle
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("RUN_ARM_STYLE") ?? "pump";
#else
                return "pump";
#endif
            }
        }
        void PumpRunArms()
        {
            var style = RunArmStyle;
            if (style == "mirror") { MirrorRunArm(); return; }
            pumpW = 0;
            if (style == "0" || runLen <= 0) return;
            float sum = Mathf.Max(1e-4f, wIdle + wWalk + wRun); float w = Mathf.SmoothStep(0, 1, wRun / sum) * (1 - actionFade) * (1 - SeatWeight) * (1 - stanceWeight);
            if (w < .01f) return;
            Transform lu = look.Bone(HumanBodyBones.LeftUpperArm), ll = look.Bone(HumanBodyBones.LeftLowerArm), lh = look.Bone(HumanBodyBones.LeftHand), lm = look.Bone(HumanBodyBones.LeftMiddleProximal);
            Transform ru = look.Bone(HumanBodyBones.RightUpperArm), rl = look.Bone(HumanBodyBones.RightLowerArm), rh = look.Bone(HumanBodyBones.RightHand), rm = look.Bone(HumanBodyBones.RightMiddleProximal);
            Transform lf = look.Bone(HumanBodyBones.LeftFoot), rf = look.Bone(HumanBodyBones.RightFoot);
            if (!lu || !ll || !lh || !lm || !ru || !rl || !rh || !rm || !lf || !rf) return;
            // the body's facing without each stride's twist: shoulders and hips together, smoothed over about a third of a second (the run clip
            // turns the shoulders every stride, and an arm aimed by them swung across the face)
            Vector3 up = Vector3.up; var lt = look.Bone(HumanBodyBones.LeftUpperLeg); var rt = look.Bone(HumanBodyBones.RightUpperLeg);
            var now = Vector3.ProjectOnPlane(ru.position - lu.position, up).normalized + (lt && rt ? Vector3.ProjectOnPlane(rt.position - lt.position, up).normalized : Vector3.zero);
            if (now.sqrMagnitude < .25f) return; now.Normalize();
            pumpRight = pumpRight.sqrMagnitude < .5f || Vector3.Dot(pumpRight, now) < .3f ? now : Vector3.Slerp(pumpRight, now, 1 - Mathf.Exp(-Time.deltaTime / .3f)).normalized;
            var right = pumpRight;
            var fwd = Vector3.Cross(right, up);   // the way the hero faces (from the shoulders: the hub root's own forward is not the face's)
            // which foot is ahead, -1..1 against the stride (the largest gap seen lately)
            float s = Vector3.Dot(lf.position - rf.position, fwd);
            pumpStride = Mathf.Max(Mathf.Abs(s), Mathf.Lerp(pumpStride, .12f, Time.deltaTime * .5f));
            float x = Mathf.Clamp(s / Mathf.Max(.05f, pumpStride), -1, 1);
            pumpX = x; pumpW = w;
            void Arm(Transform ua, Transform la, Transform hd, Transform mid, float side, float swing)
            {
                // swing > 0 = this arm forward. Upper arm from hanging down, round the shoulder's sideways axis; a little out from the body
                float th = (swing >= 0 ? swing * PumpFwd : swing * PumpBack) * Mathf.Deg2Rad;
                var upper = (-up * Mathf.Cos(th) + fwd * Mathf.Sin(th) + right * side * .16f).normalized;
                // the elbow: about a right angle, closing more as the arm comes forward (the hand rises toward the chin), opening a little behind
                float el = (PumpElbow - 8f * Mathf.Max(0, swing) - 4f * Mathf.Max(0, -swing)) * Mathf.Deg2Rad;   // (in front the fist stops at the chin, not over the cap)   // (behind: stays bent, the fist trails up and back)
                var bendDir = Vector3.Cross(upper, right).normalized;   // the forward side of the upper arm (the elbow folds that way)
                var fore = (upper * Mathf.Cos(el) + bendDir * Mathf.Sin(el) - right * side * .03f).normalized;   // forearm a touch in (no further: the fist crossed in front of the face)
                var hand = (fore + bendDir * .10f).normalized;
                Blend(ua, la, upper); Blend(la, hd, fore); Blend(hd, mid, hand);
            }
            void Blend(Transform bone, Transform child, Vector3 want)
            {
                var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
                var to = Quaternion.FromToRotation(have.normalized, want) * bone.rotation; bone.rotation = Quaternion.Slerp(bone.rotation, to, w);
            }
            // the left arm goes back as the left foot goes forward, and the other way round
            Arm(lu, ll, lh, lm, -1, -x);
            Arm(ru, rl, rh, rm, 1, x);
        }
        /// Loose fists while pumping (after the walk's relaxed curl, so they win by the run's share).
        void PumpRunFists()
        {
            if (pumpW < .01f) return;
            foreach (bool left in new[] { true, false })
            {
                var digits = FingerBones(left); for (int q = 0; q < digits.Count; q++) fingerKeep[q] = digits[q].localRotation;
                Fist(left, .62f);
                for (int q = 0; q < digits.Count; q++) digits[q].localRotation = Quaternion.Slerp(fingerKeep[q], digits[q].localRotation, pumpW);
            }
        }
        readonly Vector3[,] runArm = new Vector3[RunBins, 3]; readonly bool[] runArmSet = new bool[RunBins];
        void MirrorRunArm()
        {
            if (!mirrorRunArm || runLen <= 0) return;
#if UNITY_EDITOR
            if (System.Environment.GetEnvironmentVariable("RUN_MIRROR_ARM") == "0") return;
#endif
            float sum = Mathf.Max(1e-4f, wIdle + wWalk + wRun); float w = wRun / sum * (1 - actionFade) * (1 - SeatWeight);
            var chest = look.Bone(HumanBodyBones.UpperChest) ?? look.Bone(HumanBodyBones.Chest); if (!chest) return;
            Transform lu = look.Bone(HumanBodyBones.LeftUpperArm), ll = look.Bone(HumanBodyBones.LeftLowerArm), lh = look.Bone(HumanBodyBones.LeftHand), lm = look.Bone(HumanBodyBones.LeftMiddleProximal);
            Transform ru = look.Bone(HumanBodyBones.RightUpperArm), rl = look.Bone(HumanBodyBones.RightLowerArm), rh = look.Bone(HumanBodyBones.RightHand), rm = look.Bone(HumanBodyBones.RightMiddleProximal);
            if (!lu || !ll || !lh || !lm || !ru || !rl || !rh || !rm) return;
            float phase = (float)(runT / runLen); int bin = Mathf.Clamp((int)(phase * RunBins), 0, RunBins - 1);
            // record the left arm (chest frame) while the run shows clearly
            if (w > .5f)
            {
                runArm[bin, 0] = chest.InverseTransformDirection(ll.position - lu.position);
                runArm[bin, 1] = chest.InverseTransformDirection(lh.position - ll.position);
                runArm[bin, 2] = chest.InverseTransformDirection(lm.position - lh.position);
                runArmSet[bin] = true;
            }
            if (w < .01f) return;
            int src = (bin + RunBins / 2) % RunBins; if (!runArmSet[src]) return;
            // mirror across the body's centre plane: the chest's own sideways axis, found from the shoulders
            var side = chest.InverseTransformDirection((ru.position - lu.position)).normalized;
            Vector3 Mirror(Vector3 v) => chest.TransformDirection(v - 2 * Vector3.Dot(v, side) * side);
            void Aim(Transform bone, Transform child, Vector3 want)
            {
                var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return;
                var to = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation; bone.rotation = Quaternion.Slerp(bone.rotation, to, w);
            }
            Aim(ru, rl, Mirror(runArm[src, 0])); Aim(rl, rh, Mirror(runArm[src, 1])); Aim(rh, rm, Mirror(runArm[src, 2]));
        }
        readonly Quaternion[] fingerKeep = new Quaternion[16];
        readonly Dictionary<bool, List<Transform>> fingerBones = new Dictionary<bool, List<Transform>>();
        List<Transform> FingerBones(bool left)
        {
            if (fingerBones.TryGetValue(left, out var l)) return l;
            l = new List<Transform>(); string side = left ? "Left" : "Right";
            foreach (var f in new[] { "Index", "Middle", "Ring", "Little", "Thumb" }) foreach (var j in new[] { "Proximal", "Intermediate", "Distal" })
                { var b = look.Bone((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + f + j)); if (b) l.Add(b); }
            return fingerBones[left] = l;
        }
        internal void CurlFingers(bool left, float curl, float[] moreBy = null, float mcp = CurlMcp, float pip = CurlPip, float dip = CurlDip)
        {
            string side = left ? "Left" : "Right";
            Transform Bn(string n) => look.Bone((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + n));
            var hand = Bn("Hand"); var ip = Bn("IndexProximal"); var mp = Bn("MiddleProximal"); var lp = Bn("LittleProximal");
            if (!hand || !ip || !mp || !lp) return;
            var axis = (mp.position - hand.position).normalized;
            var across = Vector3.ProjectOnPlane(ip.position - lp.position, axis).normalized;   // toward the thumb side
            var palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);       // the way the palm faces
            Vector3 Dir(Vector3 from, float deg) => (from * Mathf.Cos(deg * Mathf.Deg2Rad) + palm * Mathf.Sin(deg * Mathf.Deg2Rad)).normalized;
            for (int k = 0; k < Fingers.Length; k++)
            {
                var p = Bn(Fingers[k] + "Proximal"); var i = Bn(Fingers[k] + "Intermediate"); var d = Bn(Fingers[k] + "Distal");
                if (!p || !i || !d) continue;
                // loosely together: a small fan about the middle finger, then each joint a little more than the one before
                float more = (moreBy ?? FingerMore)[k];
                float a1 = mcp * more * curl, a2 = a1 + pip * more * curl, a3 = a2 + dip * more * curl;
                // the tip has no child bone: its real tip (bind-pose farthest vertex) is aimed, so the rest pose's own fingertip hook does not add to the curl
                HeroHands.NaturalFinger(look, left, k, p, i, d, axis, across, palm, FingerFan[k], a1, a2, a3);   // NATURAL FINGERS 11-23: own ray, converging curl
            }
            var tp = Bn("ThumbProximal"); var ti = Bn("ThumbIntermediate"); var td = Bn("ThumbDistal");
            if (tp && ti && td)
            {
                // 10-19 r4 (Adnan: "the thumb shouldn't cross the palm, it should align like the rest of the fingers, when people walk or run their thumbs are out"):
                // IDLE HANDS 10-24: the thumb's root sits on the palm side of the index knuckle, so the thumb stays on the palm side all the way down
                // (beside the near-straight index, a little out from it): a thumb aimed down the hand's middle crossed the curled index and met its
                // tip, an "O" seen from the front (a pinch)
                AimBone(tp, ti, (axis * .97f + across * .40f + palm * .32f).normalized); AimBone(ti, td, (axis * .97f + across * .34f + palm * .40f).normalized);
                AimTip(td, (axis * .97f + across * .28f + palm * .46f).normalized);
            }
        }
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
        /// IDLE HANDS 10-24: the relaxed curl (degrees per joint, scaled per finger: the little finger curls the most) and the fan toward the thumb side.
        static readonly float[] FingerMore = { .35f, .8f, 1.05f, 1.2f }, FingerFan = { .05f, 0f, -.04f, -.09f };
        const float CurlMcp = 10f, CurlPip = 20f, CurlDip = 12f;
        readonly Dictionary<Transform, Vector3> tipLocal = new Dictionary<Transform, Vector3>();
        /// The distal bone's tip in its own space: the bind-pose vertex weighted to it that lies farthest from its head.
        Vector3 TipLocal(Transform bone)
        {
            if (tipLocal.TryGetValue(bone, out var cached)) return cached;
            Vector3 result = Vector3.zero;
            var body = look.body; var mesh = body ? body.sharedMesh : null;
            if (mesh && mesh.isReadable)
            {
                var pal = body.bones; int idx = System.Array.IndexOf(pal, bone);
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
        void AimTip(Transform bone, Vector3 want)
        {
            var local = TipLocal(bone); if (local.sqrMagnitude < 1e-10f) return;
            var have = bone.TransformPoint(local) - bone.position; if (have.sqrMagnitude < 1e-10f) return;
            bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
        }
        internal static void AimBone(Transform bone, Transform child, Vector3 want)
        {
            if (!bone || !child) return;
            var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
        }

        // ---- MENU STANCES: Overwatch's plainest victory poses, from the full-size references (work/menu-tv/heroes/REFERENCES.md):
        // Mei "Hands on hips" (fists on the hips at the belt, elbows out and back, feet wide), Zarya "Casual" (one fist on the hip, weight
        // on one leg; no gun here), Hanzo "Confident" (arms crossed high, forearms level, weight on one leg, head turned), Soldier: 76
        // "Classic" (tall, feet a little wide, arms a touch out, loose fists). Built once from the relaxed stand; one per line-up slot.
        /// The female stance's hands on the hips: the wrist this high over the hips bone and this many half-hip-widths out (tuned so the
        /// palm rests on the hip: MenuHeroCapture's contact gate measures the gap to the body).
        public static float PalmHipUp = .16f, PalmHipOut = 2.3f, PalmHipFwd = -.02f;   // out at the side: the palm then slides straight in onto the side of the hip
        public static readonly string[] StanceNames = { "HandsOnHips", "HandOnHip", "ArmsCrossed", "Heroic", "HeroicFeminine" };
        /// How far the Heroic stance's upper arms open from the body (sideways share of the aim; .22 until 10-28).
        public static float HeroicArmSpread = .34f;
        readonly List<(Dictionary<Transform, Quaternion> pose, Vector3 hips)> stances = new List<(Dictionary<Transform, Quaternion>, Vector3)>();
        int stance = -1; float stanceWeight;
        /// The stance whose hands rest on the hips (the female basic stance): after the clearance pass each palm is slid onto the hip.
        public const int PalmsOnHipsStance = 4;
        const float PalmRadius = .015f;
        Vector3 PalmPoint(bool left, out Vector3 toHip)
        {
            var hand = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var mid = look.Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var palm = Vector3.Lerp(hand.position, mid.position, .55f);
            // straight in from the side (onto the side of the hip, as Tracer's hand rests), not toward the hips' centre (that slid it onto the belly)
            toHip = transform.right * (left ? 1 : -1);
            return palm;
        }
        /// How far the palm is from the body + clothes (the clearance proxy) toward the hip, up to 10 cm (0 = touching).
        public float PalmGap(bool left)
        {
            if (safety == null || !hipsBone || !look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)) return -1;
            var palm = PalmPoint(left, out var dir);
            if (safety.Depth(palm, PalmRadius, out _) > .001f) return 0;
            float lo = 0, hi = .1f;
            if (safety.Depth(palm + dir * hi, PalmRadius, out _) <= .001f) return hi;
            for (int i = 0; i < 14; i++) { float m = (lo + hi) * .5f; if (safety.Depth(palm + dir * m, PalmRadius, out _) <= .001f) lo = m; else hi = m; }
            return lo;
        }
        // ---- the palms on the REAL hips (Adnan 10-26 "the hands are not even on her body": the clearance proxy is padded, so a palm
        // touching it still floated centimetres off the clothes). Once the stance has settled, each palm's gap to the actual tank / skirt /
        // body triangles is measured with a ray straight in from the side, and the hand is moved that far (kept every frame after).
        const float PalmHalfThickness = .012f;
        int palmFrames; bool palmMeasured; readonly Vector3[] palmShift = new Vector3[2];
        void PalmsOnRealHips()
        {
            if (!palmMeasured && ++palmFrames >= 8)
            {
                // where each palm belongs: on the side of the hip (found on the real meshes), its skin touching
                for (int s = 0; s < 2; s++)
                {
                    bool left = s == 0; var palm = PalmPoint(left, out _);
                    palmShift[s] = HipSide(left, palm.y, out var spot) ? transform.InverseTransformVector(spot - palm) : Vector3.zero;
                }
                palmMeasured = true;
            }
            if (!palmMeasured) return;
            for (int s = 0; s < 2; s++) MoveHand(s == 0, transform.TransformVector(palmShift[s]));
        }
        void MoveHand(bool left, Vector3 by)
        {
            if (by.sqrMagnitude < 1e-7f) return;
            var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (!ua || !la || !hand) return;
            var keep = hand.rotation;
            Reach(ua, la, hand, hand.position + by, la.position + (la.position - Vector3.Lerp(ua.position, hand.position, .5f)));
            hand.rotation = keep;
        }
        /// The palm's place on the side of the hip at height `y`: a ray in from 40 cm outside, through the hips' middle depth, to the first real
        /// surface (clothes or body, the arms left out); the palm centre goes its half thickness out from that point.
        public bool HipSide(bool left, float y, out Vector3 spot)
        {
            spot = default; if (!hipsBone) return false;
            float side = left ? -1 : 1; var outward = transform.right * side;
            var mid = hipsBone.position; mid.y = y;
            var origin = mid + outward * .4f + transform.forward * .01f;
            float hit = FirstHit(origin, -outward, .4f);
            if (hit < 0) return false;
            spot = origin - outward * hit + outward * PalmHalfThickness;
            return true;
        }
        /// How far the palm's centre is from its place on the side of the hip (proof: 0 = the palm on the hip, skin touching).
        public float PalmHipError(bool left)
        {
            if (!look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)) return -1;
            var palm = PalmPoint(left, out _);
            return HipSide(left, palm.y, out var spot) ? (spot - palm).magnitude : -1;
        }
        /// The distance along a ray to the first triangle of the clothes or the body (the arms' own skin left out), -1 past `range`.
        float FirstHit(Vector3 origin, Vector3 dir, float range)
        {
            float best = float.MaxValue;
            foreach (var r in look.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                bool body = r == look.body;
                if (!body && !r.name.StartsWith("Kit_")) continue;
                if (!r.sharedMesh || !r.sharedMesh.isReadable) continue;
                var baked = new Mesh(); r.BakeMesh(baked);
                var v = baked.vertices; var tris = baked.triangles; var tr = r.transform;
                bool[] skip = null;
                if (body)
                {
                    var bones = r.bones; var arm = new HashSet<int>();
                    foreach (var hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
                    { var t = look.Bone(hb); if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) { int k = System.Array.IndexOf(bones, c); if (k >= 0) arm.Add(k); } }
                    var w = r.sharedMesh.boneWeights; skip = new bool[v.Length];
                    for (int i = 0; i < v.Length && i < w.Length; i++)
                        skip[i] = (arm.Contains(w[i].boneIndex0) ? w[i].weight0 : 0) + (arm.Contains(w[i].boneIndex1) ? w[i].weight1 : 0) + (arm.Contains(w[i].boneIndex2) ? w[i].weight2 : 0) + (arm.Contains(w[i].boneIndex3) ? w[i].weight3 : 0) > .3f;
                }
                var wv = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) wv[i] = tr.TransformPoint(v[i]);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (skip != null && (skip[a] || skip[b] || skip[c])) continue;
                    if (RayTriangle(origin, dir, wv[a], wv[b], wv[c], out float h) && h < best) best = h;
                }
                Destroy(baked);
            }
            return best > range ? -1 : best;
        }
        static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0; var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float inv = 1 / det; var s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) return false;
            var q = Vector3.Cross(s, e1); float w = Vector3.Dot(d, q) * inv; if (w < 0 || u + w > 1) return false;
            t = Vector3.Dot(e2, q) * inv; return t > 0;
        }

        /// Builds the stances again from the relaxed stand (proof captures: after changing PalmHip*); the clips pose the skeleton again next frame.
        public void RebuildStances()
        {
            stances.Clear();
            for (int i = 0; i < StanceNames.Length; i++)
            {
                foreach (var r in rest) r.bone.localRotation = relaxed[r.bone];
                if (hipsBone) hipsBone.localPosition = hipsRelaxed;
                BuildStance(i);
                var pose = new Dictionary<Transform, Quaternion>();
                foreach (var r in rest) pose[r.bone] = r.bone.localRotation;
                stances.Add((pose, hipsBone ? hipsBone.localPosition : Vector3.zero));
            }
        }
        /// Hold a menu stance (an index into StanceNames; -1 = the plain relaxed stand). It blends in over a third of a second.
        public void SetStance(int index) { stance = index >= 0 && index < StanceNames.Length ? index : -1; }
        public int Stance => stance;
        /// Proof: log each stance's wrist targets, what the IK reached, and (each second) where the hands are after the clearance pass.
        public static bool LogStances;
        string Local3(Vector3 world) { var v = transform.InverseTransformPoint(world); return $"({v.x:0.000},{v.y:0.000},{v.z:0.000})"; }

        /// Two-bone IK: the hand's root (the wrist) to `target`, the elbow bent toward `pole`.
        internal static void Reach(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole)
        {
            if (!upper || !lower || !hand) return;
            float la = (lower.position - upper.position).magnitude, lb = (hand.position - lower.position).magnitude;
            var to = target - upper.position; float d = Mathf.Clamp(to.magnitude, .02f, la + lb - .002f);
            var dir = to.normalized;
            var bend = Vector3.ProjectOnPlane(pole - upper.position, dir); if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            float a = Mathf.Acos(Mathf.Clamp((la * la + d * d - lb * lb) / (2 * la * d), -1, 1));
            var elbow = upper.position + (dir * Mathf.Cos(a) + bend * Mathf.Sin(a)) * la;
            AimBone(upper, lower, elbow - upper.position);
            AimBone(lower, hand, upper.position + dir * d - lower.position);
        }
        /// The hand's fingers pointing `fingers`, its palm turned toward `palmToward` (a direction).
        internal void OrientHand(bool left, Vector3 fingers, Vector3 palmToward)
        {
            string sd = left ? "Left" : "Right";
            Transform Bn(string n) => look.Bone((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), sd + n));
            var hand = Bn("Hand"); var mp = Bn("MiddleProximal"); var ip = Bn("IndexProximal"); var lp = Bn("LittleProximal");
            if (!hand || !mp || !ip || !lp) return;
            AimBone(hand, mp, fingers);
            var axis = (mp.position - hand.position).normalized;
            var across = Vector3.ProjectOnPlane(ip.position - lp.position, axis).normalized;
            var palm = left ? Vector3.Cross(across, axis) : Vector3.Cross(axis, across);
            var want = Vector3.ProjectOnPlane(palmToward, axis);
            if (want.sqrMagnitude > 1e-8f) hand.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, axis), want, axis), axis) * hand.rotation;
        }
        void BuildStance(int index)
        {
            var root = transform; Vector3 up = root.up, fwd = root.forward, right = root.right;
            Transform B(HumanBodyBones b) => look.Bone(b);
            var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest);
            var lLeg = B(HumanBodyBones.LeftUpperLeg); var rLeg = B(HumanBodyBones.RightUpperLeg);
            float hipHalf = lLeg && rLeg ? (rLeg.position - lLeg.position).magnitude * .5f : .09f;
            // a tall stand in every stance: chest up, chin up a little (Overwatch's poses never slump)
            if (chest) chest.rotation = Quaternion.AngleAxis(-3f, right) * chest.rotation;
            var head = B(HumanBodyBones.Head); if (head) head.rotation = Quaternion.AngleAxis(-4f, right) * head.rotation;
            void HandOnHip(float side)
            {
                bool left = side < 0;
                var ua = B(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = B(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (!hipsBone || !ua) return;
                // the wrist just above the side of the waist (Mei), the elbow out to the side and a little back; the fist below it sits on the hip
                var waist = hipsBone.position + up * .20f + right * side * (hipHalf * 1.75f + .03f) - fwd * .02f;
                Reach(ua, la, hd, waist, ua.position + right * side * .55f - fwd * .3f - up * .05f);
                if (LogStances) Debug.Log($"[Stance] {(look.female ? "F" : "M")} {StanceNames[index]} side {side}: target {Local3(waist)} reached {Local3(hd.position)} hips {Local3(hipsBone.position)} upperLegs {Local3(lLeg.position)} {Local3(rLeg.position)}");
                // the hand down and in, so the fist's knuckles rest on the hip bone; the palm turned back
                OrientHand(left, -right * side * .6f - up * .65f - fwd * .1f, -fwd * .6f - up * .4f);
                Fist(left, 1);
            }
            // an open hand flat on the hip (the female basic stance): palm on the body, fingers down and forward, elbow out and back
            void PalmOnHip(float side)
            {
                bool left = side < 0;
                var ua = B(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = B(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (!hipsBone || !ua) return;
                var wrist = hipsBone.position + up * PalmHipUp + right * side * (hipHalf * PalmHipOut) + fwd * PalmHipFwd;
                Reach(ua, la, hd, wrist, ua.position + right * side * .5f - fwd * .3f);
                // on the side of the hip bone, fingers forward and down over it, the palm against the body
                OrientHand(left, fwd * .5f - up * .85f - right * side * .1f, -right * side);
                CurlFingers(left, .5f);   // nearly flat: the hand lies on the hip (a curl read as a claw from the front)
            }
            void Crossed()
            {
                if (!chest) return;
                var c = chest.position;
                var lua = B(HumanBodyBones.LeftUpperArm); var lla = B(HumanBodyBones.LeftLowerArm); var lhd = B(HumanBodyBones.LeftHand);
                var rua = B(HumanBodyBones.RightUpperArm); var rla = B(HumanBodyBones.RightLowerArm); var rhd = B(HumanBodyBones.RightHand);
                // Hanzo: forearms folded high and level across the chest, the right over the left; each hand tucked by the other arm's biceps
                if (lua) Reach(lua, lla, lhd, c + fwd * .2f + right * .15f - up * .07f, lua.position - up * .45f + fwd * .2f - right * .25f);
                if (rua) Reach(rua, rla, rhd, c + fwd * .26f - right * .15f - up * .02f, rua.position - up * .45f + fwd * .25f + right * .25f);
                OrientHand(true, right * .85f - fwd * .35f - up * .05f, -fwd);
                OrientHand(false, -right * .85f - fwd * .4f + up * .05f, -fwd);
                Fist(true, .55f); Fist(false, .55f);   // tucked hands, half closed
            }
            switch (index)
            {
                case 0:
                    HandOnHip(-1); HandOnHip(1);
                    foreach (var (ul, ll, side) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, -1f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 1f) })
                        AimBone(B(ul), B(ll), -up + right * side * .12f + fwd * .015f);   // Mei's wide stance
                    break;
                case 1:
                    HandOnHip(1);
                    // weight on the left leg: the hips slide over it and drop a little on the right
                    if (hipsBone) { hipsBone.position -= right * .025f; hipsBone.rotation = Quaternion.AngleAxis(3f, fwd) * hipsBone.rotation; }
                    if (head) head.rotation = Quaternion.AngleAxis(-4f, fwd) * head.rotation;
                    break;
                case 2:
                    Crossed();
                    // Hanzo's weight on one leg, head turned a little toward the camera's left, chin up
                    if (hipsBone) { hipsBone.position += right * .02f; hipsBone.rotation = Quaternion.AngleAxis(-2.5f, fwd) * hipsBone.rotation; }
                    if (head) head.rotation = Quaternion.AngleAxis(8f, up) * head.rotation;
                    break;
                case 3:
                    // heroic: feet a little wider, arms a touch away from the body, chest higher
                    foreach (var (ul, ll, side) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, -1f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 1f) })
                        AimBone(B(ul), B(ll), -up + right * side * .1f + fwd * .015f);
                    // MENU BACKDROP (Adnan 10-28: "the hands are too close to the hips ... match that stance"): the plaza framed the hero off to the
                    // right, which read the arms wider; centred on a course the same .22 looked tucked in, so the arms open to .34
                    foreach (var (ua, la, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -1f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f) })
                        AimBone(B(ua), B(la), -up + right * side * HeroicArmSpread - fwd * .05f);
                    if (chest) chest.rotation = Quaternion.AngleAxis(-3f, right) * chest.rotation;
                    CurlFingers(true, 2.4f); CurlFingers(false, 2.4f);   // relaxed hands (Adnan 10-26 picked this stance exactly as it was: keep it)
                    break;
                case 4:
                    // the female basic stance (Adnan 10-26: "similar, but more feminine"; Tracer "Salute" below the waist): feet closer, the
                    // weight on her left leg with the hips cocked over it, the right knee a little bent and turned in, arms nearer the body
                    if (hipsBone) { hipsBone.position -= right * .03f; hipsBone.rotation = Quaternion.AngleAxis(4.5f, fwd) * hipsBone.rotation; }
                    AimBone(B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.LeftLowerLeg), -up + right * .015f + fwd * .01f);
                    AimBone(B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.LeftFoot), -up);
                    AimBone(B(HumanBodyBones.RightUpperLeg), B(HumanBodyBones.RightLowerLeg), -up - right * .07f + fwd * .1f);
                    AimBone(B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.RightFoot), -up - fwd * .07f + right * .03f);
                    // the shoulders tilt against the hips, the head leans a little the other way
                    if (chest) chest.rotation = Quaternion.AngleAxis(-3.5f, fwd) * Quaternion.AngleAxis(-3f, right) * chest.rotation;
                    if (head) head.rotation = Quaternion.AngleAxis(-5f, fwd) * head.rotation;
                    // both hands on the hips (Adnan 10-26: "with her hands on her hip ... make sure the hands are actually on the hip")
                    PalmOnHip(-1); PalmOnHip(1);
                    break;
            }
        }

        /// From the relaxed stand: hips down onto a bench, thighs forward, shins down, a slight lean, forearms resting on the thighs.
        void BuildSeatedPose()
        {
            var root = transform; Vector3 up = root.up, fwd = root.forward, right = root.right;
            Transform B(HumanBodyBones b) => look.Bone(b);
            void Aim(Transform bone, Transform child, Vector3 want)
            {
                if (!bone || !child) return;
                var have = child.position - bone.position; if (have.sqrMagnitude < 1e-8f) return;
                bone.rotation = Quaternion.FromToRotation(have.normalized, want.normalized) * bone.rotation;
            }
            var lHip = B(HumanBodyBones.LeftUpperLeg);
            if (hipsBone && lHip) hipsBone.position += up * (root.position.y + SeatHeight - lHip.position.y) - fwd * .02f;
            Aim(B(HumanBodyBones.Spine), B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Neck), up + fwd * .16f);
            foreach (var (ul, ll, ft, toe, side) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, -1f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 1f) })
            {
                Aim(B(ul), B(ll), fwd - up * .08f + right * side * .14f);
                Aim(B(ll), B(ft), -up + fwd * .1f);
                var foot = B(ft); var t = B(toe);
                if (foot && t) { var d = t.position - foot.position; var flat = Vector3.ProjectOnPlane(fwd + right * side * .1f, up).normalized * d.magnitude; flat.y = d.y; Aim(foot, t, flat); }
            }
            foreach (var (ua, la, hd, mid, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, -1f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 1f) })
            {
                Aim(B(ua), B(la), -up + fwd * .45f + right * side * .14f);
                Aim(B(la), B(hd), fwd - up * .35f - right * side * .08f);
                Aim(B(hd), B(mid), fwd - up * .3f);
            }
        }

        /// The sway frequencies of the stand (Hz): breathing, the slow weight shift, the head turn.
        float breatheHz = .23f, shiftHz = .07f, headHz = .9f / (2 * Mathf.PI);

        /// MENU HERO (work/menu-hero): the clip the stand is built on (the plaza's Idle / Ready).
        public AnimationClip IdleClip { get; private set; }
        /// MENU HERO: the whole relaxed stand (weight 1) on the pose the hierarchy is in now, for the phone menu's lobby export
        /// (MatchHeroLockerExport bakes it into its "relaxed" clip, so the phone stands exactly as the plaza does). Each sway is
        /// rounded to whole cycles of `loop` seconds so the baked clip loops without a seam.
        public void PoseRelaxed(float time, float loop)
        {
            float b = breatheHz, s = shiftHz, h = headHz;
            float Round(float hz) => Mathf.Max(1, Mathf.Round(hz * loop)) / loop;
            breatheHz = Round(b); shiftHz = Round(s); headHz = Round(h);
            var keepOg = og; og = null;   // OG MOVES: the phone menu's baked "relaxed" clip stays the shipped stand (the export samples this pose)
            try { Relax(1, time); } finally { og = keepOg; }
            breatheHz = b; shiftHz = s; headHz = h;
        }

        static bool IsFinger(string n) => n.Contains("Thumb") || n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little");
        /// The fingers take the soft relaxed pose at this weight whatever the legs do (standing, walking, running): the plaza hero holds nothing, so
        /// the clips' racket-grip curl must not show (female since 10-19, both heroes since IDLE HANDS 10-24). Emotes and intros (actionFade) keep their own hands.
        float FingerWeight(float w) => Mathf.Max(w, 1 - actionFade);
        void Relax(float w, float time)
        {
            if (og != null) { RelaxOg(w); return; }
            float wf = FingerWeight(w);
            RelaxWeight = w; if (w <= .001f && wf <= .001f) return;
            var held = stanceWeight > .001f && stanceShown >= 0 && stanceShown < stances.Count ? stances[stanceShown] : default;
            foreach (var r in rest)
            {
                float k = IsFinger(r.bone.name) ? wf : w; if (k <= .001f) continue;
                var want = held.pose != null ? Quaternion.Slerp(relaxed[r.bone], held.pose[r.bone], stanceWeight) : relaxed[r.bone];
                r.bone.localRotation = Quaternion.Slerp(r.bone.localRotation, want, k);
                if (r.bone == hipsBone) r.bone.localPosition = Vector3.Lerp(r.bone.localPosition, held.pose != null ? Vector3.Lerp(hipsRelaxed, held.hips, stanceWeight) : hipsRelaxed, w);
            }
            // breathing and a slow weight shift (in the hero's own frame, small)
            float breathe = Mathf.Sin(time * Mathf.PI * 2 * breatheHz), shift = Mathf.Sin(time * Mathf.PI * 2 * shiftHz);
            if (chestBone) chestBone.rotation = Quaternion.AngleAxis(breathe * 1.1f * w, transform.right) * chestBone.rotation;
            if (spineBone) spineBone.rotation = Quaternion.AngleAxis(shift * 1.6f * w, transform.forward) * spineBone.rotation;
            if (hipsBone) { hipsBone.position += transform.right * shift * .012f * w; hipsBone.rotation = Quaternion.AngleAxis(-shift * 1.4f * w, transform.forward) * hipsBone.rotation; }
            if (headBone) headBone.rotation = Quaternion.AngleAxis(Mathf.Sin(time * Mathf.PI * 2 * headHz) * 3f * w, Vector3.up) * headBone.rotation;
        }
        float relaxTime; int stanceShown = -1;
        /// OG: the OG idle is the stand (RelaxWeight stays 0); a menu stance (built from the relaxed stand) blends over it by its own weight.
        void RelaxOg(float w)
        {
            RelaxWeight = 0;
            float k = w * stanceWeight; if (k <= .001f || stanceShown < 0 || stanceShown >= stances.Count) return;
            var held = stances[stanceShown];
            foreach (var r in rest)
            {
                r.bone.localRotation = Quaternion.Slerp(r.bone.localRotation, held.pose[r.bone], k);
                if (r.bone == hipsBone) r.bone.localPosition = Vector3.Lerp(r.bone.localPosition, held.hips, k);
            }
        }

        void Build(AnimationClip idleClip, AnimationClip walkClip, AnimationClip runClip)
        {
            IdleClip = idleClip;
            look.animator.applyRootMotion = false;
            graph = PlayableGraph.Create(name + " plaza");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 9);
            AnimationClipPlayable Make(AnimationClip c, Slot slot, out float len)
            {
                len = c ? Mathf.Max(.01f, c.length) : 1;
                if (!c) return default;
                var p = AnimationClipPlayable.Create(graph, c); p.SetApplyFootIK(false); p.SetSpeed(0);
                graph.Connect(p, 0, mixer, (int)slot); return p;
            }
            // OG MOVES: each loop's planted-foot speed measured on THIS hero (the json speeds were authored on the v17 skeleton: the jog
            // played ~3 % off the ground speed and the foot pin sat at its 30 cm limit)
            if (og != null)
            {
                walkClipSpeed = MeasureFootSpeed(walkClip, walkClipSpeed); runClipSpeed = MeasureFootSpeed(runClip, runClipSpeed);
                sideSpeed = MeasureFootSpeed(og.Clip("side_l"), og.Speed("side_l", 1.4f), true);
                startProf = MeasureProfile(og.Clip("start")); stopProf = MeasureProfile(og.Clip("stop"));
                StopTravel = 0; if (stopProf != null) foreach (var v in stopProf) StopTravel += v * ProfStep;
                Debug.Log($"[OgMoves] {(look.female ? "F" : "M")} start speed {Prof(startProf, 0):0.00}->{Prof(startProf, 9):0.00} m/s, stop {StopEntrySpeed:0.00}->0 over {StopTravel:0.00} m");
                Debug.Log($"[OgMoves] {(look.female ? "F" : "M")} measured foot speeds walk {walkClipSpeed:0.000} jog {runClipSpeed:0.000} side {sideSpeed:0.000} m/s");
            }
            idle = Make(idleClip, Slot.Idle, out idleLen);
            walk = Make(walkClip ? walkClip : idleClip, Slot.Walk, out walkLen);
            run = Make(runClip ? runClip : walkClip, Slot.Run, out runLen);
            if (og != null)
            {
                hugIdle = Make(og.Clip("idle_hug"), Slot.HugIdle, out hugLen); hugRun = Make(og.Clip("jog_hug"), Slot.HugRun, out hugRunLen);
                sideL = Make(og.Clip("side_l"), Slot.SideL, out sideLen); sideR = Make(og.Clip("side_r"), Slot.SideR, out _); sideSpeed = og.Speed("side_l", 1.4f);
            }
            AnimationPlayableOutput.Create(graph, "Hub hero", look.animator).SetSourcePlayable(mixer);
            mixer.SetInputWeight(0, 1);
            toes[0] = look.Bone(HumanBodyBones.LeftToes) ?? look.Bone(HumanBodyBones.LeftFoot);
            toes[1] = look.Bone(HumanBodyBones.RightToes) ?? look.Bone(HumanBodyBones.RightFoot);
            // rest height of a planted toe: evaluate the idle pose once
            graph.Evaluate(0);
            toeRest = Mathf.Min(Local(toes[0]).y, Local(toes[1]).y);
            idleLegsYaw = LegsYaw();
            foreach (var smr in look.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { smr.updateWhenOffscreen = true; smr.quality = SkinQuality.Bone4; }
        }
        /// The speed the planted foot moves at (m/s, model space, horizontal) when the clip plays at 1x: the median over the frames where the
        /// same toe is the lower one and on the floor. Falls back to `fallback` when the clip shows no clean stance.
        float MeasureFootSpeed(AnimationClip c, float fallback, bool sideways = false)
        {
            if (!c) return fallback;
            var lt = look.Bone(HumanBodyBones.LeftToes) ?? look.Bone(HumanBodyBones.LeftFoot); var rt = look.Bone(HumanBodyBones.RightToes) ?? look.Bone(HumanBodyBones.RightFoot);
            if (!lt || !rt) return fallback;
            const float step = 1 / 60f; int n = Mathf.Max(4, Mathf.RoundToInt(c.length / step));
            var speeds = new List<float>(); Vector3 prevL = default, prevR = default; float floor = float.MaxValue;
            var ly = new float[n + 1]; var ry = new float[n + 1]; var lp = new Vector3[n + 1]; var rp = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                c.SampleAnimation(look.animator.gameObject, Mathf.Min(i * step, c.length));
                lp[i] = transform.InverseTransformPoint(lt.position); rp[i] = transform.InverseTransformPoint(rt.position);
                ly[i] = lp[i].y; ry[i] = rp[i].y; floor = Mathf.Min(floor, Mathf.Min(ly[i], ry[i]));
            }
            for (int i = 1; i <= n; i++)
            {
                bool left = ly[i] <= ry[i]; float h = left ? ly[i] : ry[i], h0 = left ? ly[i - 1] : ry[i - 1];
                if (h > floor + .01f || h0 > floor + .01f) continue;
                var d = left ? lp[i] - lp[i - 1] : rp[i] - rp[i - 1]; d.y = 0;
                speeds.Add(d.magnitude / step);
            }
            if (speeds.Count < 3) return fallback;
            speeds.Sort(); float med = speeds[speeds.Count / 2];
            return med > .2f ? med : fallback;
        }
        /// The ground speed a one-shot's planted foot implies, per 1/60 s (gaps with no planted foot held from the last), lightly smoothed.
        float[] MeasureProfile(AnimationClip c)
        {
            if (!c) return null;
            var lt = look.Bone(HumanBodyBones.LeftToes) ?? look.Bone(HumanBodyBones.LeftFoot); var rt = look.Bone(HumanBodyBones.RightToes) ?? look.Bone(HumanBodyBones.RightFoot);
            if (!lt || !rt) return null;
            int n = Mathf.Max(2, Mathf.CeilToInt(c.length / ProfStep));
            var lp = new Vector3[n + 1]; var rp = new Vector3[n + 1]; float floor = float.MaxValue;
            for (int i = 0; i <= n; i++)
            {
                c.SampleAnimation(look.animator.gameObject, Mathf.Min(i * ProfStep, c.length));
                lp[i] = transform.InverseTransformPoint(lt.position); rp[i] = transform.InverseTransformPoint(rt.position);
                floor = Mathf.Min(floor, Mathf.Min(lp[i].y, rp[i].y));
            }
            var raw = new float[n + 1]; float last = 0;
            for (int i = 1; i <= n; i++)
            {
                bool left = lp[i].y <= rp[i].y; var a = left ? lp : rp;
                if (a[i].y <= floor + .012f && a[i - 1].y <= floor + .012f) { var d = a[i] - a[i - 1]; d.y = 0; last = d.magnitude / ProfStep; }
                raw[i] = last;
            }
            raw[0] = raw.Length > 1 ? raw[1] : 0;
            var p = new float[n + 1];
            for (int i = 0; i <= n; i++) { float s = 0; int k = 0; for (int j = i - 2; j <= i + 2; j++) if (j >= 0 && j <= n) { s += raw[j]; k++; } p[i] = s / k; }
            return p;
        }
        Vector3 Local(Transform t) => t ? transform.InverseTransformPoint(t.position) : Vector3.zero;

        /// Play an emote / intro by clip id name ("EmoteSpike", "IntroWave"...). Moving cancels it.
        public bool Play(string clipId, bool loop = false, float startAt = 0)
        {
            if (!graph.IsValid() || !clips.TryGetValue(clipId, out var clip)) return false;
            // BOWLING ANIMATION: a clip started while another action is in full effect keeps the blend (clips that branch from each other
            // are identical up to the branch, so switching mid-clip at `startAt` must not dip back to the legs)
            float keepFade = actionFade;   // (also while an action is still fading out)
            if (action.IsValid()) { graph.Disconnect(mixer, (int)Slot.Action); action.Destroy(); }
            held = false;
            action = AnimationClipPlayable.Create(graph, clip); action.SetApplyFootIK(false); action.SetSpeed(0);
            graph.Connect(action, 0, mixer, (int)Slot.Action);
            actionLen = Mathf.Max(.05f, clip.length); actionT = Mathf.Clamp(startAt, 0, actionLen); playing = clipId; actionLoops = loop; actionFade = keepFade; lastAction = clipId;
            // EMOTE ENDS 2026-11-13: these hands are empty, so an emote skips its tennis READY lead-in and fades back to the idle as the
            // hands head home to READY (no invisible racket before or after). See EmoteEnds.
            actionEnd = 0;
            if (!loop && startAt <= 0 && EmoteEnds.Window(clipId, look && look.female, out var emoteStart, out var emoteEnd)) { actionT = emoteStart; actionEnd = emoteEnd; }
            return true;
        }
        string lastAction;   // OG MOVES: the action fading out (its hands are its own when it is an Og_ clip)
        float actionEnd;   // EMOTE ENDS: the trimmed end of the playing emote (0 = the clip's own end)
        /// MENU POSE: hold one frame of a clip (`at` seconds in) as a standing pose, with a slow breath on top, until Stop or another Play.
        /// The menu's line-up holds these instead of idling and emoting (Adnan 10-26: "give each character a pose to hold").
        public bool Hold(string clipId, float at)
        {
            if (!Play(clipId, false, at)) return false;
            actionEnd = 0; actionT = Mathf.Clamp(at, 0, actionLen);   // EMOTE ENDS: a held frame is exactly the frame asked for
            held = true; return true;
        }
        public bool Holding => held && playing != null;
        bool held;

        /// True when this hero has the clip with that id ("EmoteSpike", "BowlShot"...).
        public bool Has(string clipId) => clips.ContainsKey(clipId);
        /// MENU POSES 12-04 (work/menu-poses-1204): register an extra clip under an id (the menu sport pose: ReadyIdle, a match serve...).
        public void AddClip(string id, AnimationClip c) { if (c) clips[id] = c; }
        /// MENU POSES 12-04: a held action pose places the body itself (MenuSportPose re-centres it): no planted-foot pin.
        public bool NoFootPin;
        /// Seconds in that clip (0 when this hero has no such clip).
        public float ClipLength(string clipId) => clips.TryGetValue(clipId, out var c) ? c.length : 0;
        /// Seconds into the playing action (0 when none).
        public float ActionTime => playing != null ? (float)actionT : 0;
        public void Stop() { playing = null; held = false; }

        /// Called by HubPlayer every frame after it moved the hero; the pose is evaluated in LateUpdate, after the Animator's own pass.
        public void Tick(float speed, float dt) { Speed = speed; }

        void LateUpdate()
        {
            float dt = GameTime ? Time.deltaTime : Time.unscaledDeltaTime, speed = Speed;
            if (!graph.IsValid() || dt <= 0) return;
            if (playing != null && speed > .4f) { playing = null; held = false; }   // walking away ends an emote
            // the leg blend by speed: idle -> walk (matched) -> run (matched)
            float tWalk = Mathf.InverseLerp(.05f, .35f, speed), tRun = Mathf.InverseLerp(WalkTop, RunFrom, speed);
            float targetIdle = 1 - tWalk, targetWalk = tWalk * (1 - tRun), targetRun = tWalk * tRun;
            float k = 1 - Mathf.Exp(-dt / .06f);
            wIdle = Mathf.Lerp(wIdle, targetIdle, k); wWalk = Mathf.Lerp(wWalk, targetWalk, k); wRun = Mathf.Lerp(wRun, targetRun, k);
            // clip clocks: idle at 1x; walk and run at the rate that keeps the planted foot still at this speed
            idleT = (idleT + dt) % idleLen;
            float walkRate = Mathf.Clamp(speed / walkClipSpeed, .45f, 1.6f), runRate = Mathf.Clamp(speed / runClipSpeed, .6f, MaxRunRate);
            if (SyncGait && walkLen > 0 && runLen > 0)
            {
                // (12-11 c, baseball) one stride phase for both clips: blending walk into run the feet stay in step (two clocks
                // drifting apart shuffle the feet while a runner speeds up or slows down)
                float ww = wWalk + wRun > 1e-4f ? wWalk / (wWalk + wRun) : 1;
                gaitPhase = (gaitPhase + dt * (ww * walkRate / walkLen + (1 - ww) * runRate / runLen)) % 1f;
                walkT = gaitPhase * walkLen; runT = gaitPhase * runLen;
            }
            else
            {
                walkT = (walkT + dt * walkRate) % walkLen;
                runT = (runT + dt * runRate) % runLen;
            }
            // one-shot action on top (full body: emotes own the feet)
            actionFade = Mathf.MoveTowards(actionFade, playing != null ? 1 : 0, dt / (playing != null ? .15f : actionEnd > 0 ? EmoteEnds.FadeOut : .2f));
            if (playing != null && !held)
            {
                actionT += dt * ActionRate;
                if (actionT >= actionLen) { if (actionLoops) actionT %= actionLen; else { actionT = actionLen; playing = null; } }
                else if (actionEnd > 0 && actionT >= actionEnd) { actionT = actionEnd; playing = null; }   // EMOTE ENDS: fade out on the emote's own pose
            }
            float sum = Mathf.Max(1e-4f, wIdle + wWalk + wRun), legs = 1 - actionFade;
            if (idle.IsValid()) { idle.SetTime(idleT); mixer.SetInputWeight((int)Slot.Idle, legs * wIdle / sum); }
            if (walk.IsValid()) { walk.SetTime(walkT); mixer.SetInputWeight((int)Slot.Walk, legs * wWalk / sum); }
            if (run.IsValid()) { run.SetTime(runT); mixer.SetInputWeight((int)Slot.Run, legs * wRun / sum); }
            if (action.IsValid()) { action.SetTime(actionT); mixer.SetInputWeight((int)Slot.Action, actionFade); }
            if (og != null) OgLayer(dt, speed, legs, sum);
            graph.Evaluate(0);
            GolfArcade.Tennis.HeroFingerRig.Apply(look);   // NATURAL FINGERS 11-23: her finger joints (the clips key the old ones)
            relaxTime += dt;
            // a stance change: the old one blends out, then the new one in (a third of a second each way)
            if (stance != stanceShown) { stanceWeight = Mathf.MoveTowards(stanceWeight, 0, dt / .3f); if (stanceWeight <= 0) stanceShown = stance; }
            else stanceWeight = Mathf.MoveTowards(stanceWeight, stance >= 0 ? 1 : 0, dt / .35f);
            Relax((1 - actionFade) * wIdle / sum, relaxTime);
            if (held && playing != null && chestBone)
            {
                // a held pose still breathes: the chest rises a degree and the head drifts a little
                chestBone.rotation = Quaternion.AngleAxis(Mathf.Sin(relaxTime * Mathf.PI * 2 * breatheHz) * 1.1f * actionFade, transform.right) * chestBone.rotation;
                if (headBone) headBone.rotation = Quaternion.AngleAxis(Mathf.Sin(relaxTime * Mathf.PI * 2 * headHz) * 2f * actionFade, Vector3.up) * headBone.rotation;
            }
            SeatWeight = Mathf.MoveTowards(SeatWeight, Seated ? 1 : 0, dt / .45f);
            if (SeatWeight > .001f)
            {
                float sit = Mathf.SmoothStep(0, 1, SeatWeight);
                foreach (var r in rest)
                {
                    r.bone.localRotation = Quaternion.Slerp(r.bone.localRotation, seated[r.bone], sit);
                    if (r.bone == hipsBone) r.bone.localPosition = Vector3.Lerp(r.bone.localPosition, hipsSeated, sit);
                }
            }
            // BOWLING ANIMATION: the authored bowling clips carry their own foot plants and the slide (the hips travel inside the clip), so the pin stays out of them
            bool bowlClip = playing != null && playing.StartsWith("Bowl");
            if (bowlClip || NoFootPin) { var lp = transform.localPosition; transform.localPosition = new Vector3(0, lp.y, 0); }
            else if (SeatWeight < .001f) { if (og != null) TurnLayer(dt, speed); PinPlantedFoot(dt); } else { var lp = transform.localPosition; transform.localPosition = Vector3.MoveTowards(lp, new Vector3(0, lp.y, 0), dt); }
            // HAND CLEARANCE (work/hand-clearance): hands and forearms out of the body and the clothes, as in tennis and golf
            if (safety == null) { safety = new HeroPoseSafety(look); safety.UseGraph(graph); if (safety.Tracks != null) safety.Tracks.freeArmShare = HeroClearanceTracks.FreeArmShare; }   // + the baked corrections of the clips playing (a free arm: its plaza share)
            // MENU HERO: standing still, the relaxed stand replaces the Idle clip's arms, so the Idle clip's baked racket-arm correction must not
            // ride on it (it pushed the right arm out, 10-19); the residual solve still keeps the hands out of the body and the kit
            bool keepTracks = HeroClearanceTracks.Enabled; if (RelaxWeight > .5f) HeroClearanceTracks.Enabled = false;
            if (LogStances && stanceShown >= 0 && Time.frameCount % 60 == 0)
                Debug.Log($"[Stance] {(look.female ? "F" : "M")} {StanceNames[stanceShown]} w {stanceWeight:0.00} before safety L {Local3(look.Bone(HumanBodyBones.LeftHand).position)} R {Local3(look.Bone(HumanBodyBones.RightHand).position)}");
            bool skipSafety = false;
#if UNITY_EDITOR
            skipSafety = System.Environment.GetEnvironmentVariable("HUB_SAFETY") == "0";   // A/B: the clips' own arms, no clearance pass
#endif
            try { if (!skipSafety) safety.Apply(false); } finally { HeroClearanceTracks.Enabled = keepTracks; }
            if (og == null) PumpRunArms(); else pumpW = 0;   // OG MOVES: the jog's own arms
            // THE ELBOW 2026-11-12 (Adnan: "there's a clear break where her arm is bending downwards"): the Walk and Run clips carry the
            // arms like a jogger's, the elbow bent about 52 degrees the whole way round (46 to 61). His baked clearance happens to
            // straighten his to about 30; hers stays near 50, and on a slim arm that reads as a break. A free arm's elbow is eased
            // into a walking range (about 18 on the back swing, 29 at the front; his a little straighter) by turning the forearm about the elbow's own hinge.
            // PLAZA_ELBOW=0 (Editor) switches it off.
            if (!bowlClip && og == null && System.Environment.GetEnvironmentVariable("PLAZA_ELBOW") != "0")
            {
                float ease = Mathf.Clamp01(1 - RelaxWeight) * Mathf.Clamp01(1 - actionFade) * (SeatWeight < .001f ? 1 : 0) * (1 - pumpW);   // (EVERYDAY 11-23: the run's arm pump owns its elbows; this walking range flattened its swing)
                for (int s = 0; s < 2 && ease > .001f; s++)
                {
                    var ua = look.Bone(s == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = look.Bone(s == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var hd = look.Bone(s == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (!ua || !la || !hd) continue;
                    var up = (la.position - ua.position).normalized; var fo = (hd.position - la.position).normalized; float bend = Vector3.Angle(up, fo);
                    float want = look.female ? Mathf.Clamp(12f + (bend - 44f) * .45f, 10f, bend) : Mathf.Clamp(12f + (bend - 35f) * .7f, 10f, bend);   // (her clearance leaves her elbow about 10 degrees more bent than his: one range for both, about 12 to 19)
                    var hinge = Vector3.Cross(up, fo);
                    if (bend - want > .5f && hinge.sqrMagnitude > 1e-8f) la.rotation = Quaternion.AngleAxis(-(bend - want) * ease, hinge.normalized) * la.rotation;
                    // THE WRIST 2026-11-12 (Adnan: "it's like her wrist is permanently broken"): in the Walk and Run clips the hand drops
                    // away from the forearm's line at the front of every swing (9 to 36 degrees and back, each stride, both heroes;
                    // her hand is also built 23 degrees off her forearm's line at rest, his 1). A free hand keeps to the forearm's
                    // line: up to 8 degrees as the clip has it, a fifth of anything beyond.
                    var mid = look.Bone(s == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    if (mid && System.Environment.GetEnvironmentVariable("PLAZA_WRIST") != "0")
                    {
                        var fo2 = (hd.position - la.position).normalized; var ha = (mid.position - hd.position).normalized; float w = Vector3.Angle(fo2, ha);
                        float wantW = w <= 8f ? w : 8f + (w - 8f) * .2f;
                        if (w - wantW > .5f) hd.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(ha, fo2), (w - wantW) / w * ease) * hd.rotation;
                    }
                }
            }
            // HER HANDS 2026-11-12: walking and running, her empty hands kept the clip's fingers, straight and spread (a rake). They take
            // the same relaxed curl as the standing hand. FEMALE_WALK_CURL=0 (Editor) switches it off, a number sets the amount.
            // EVERYDAY 11-23 (audit A4/A8): both heroes (his walking fingers kept the clip's frozen racket curl), blended by how much of the
            // walk / run shows instead of switched at RelaxWeight .5 and actionFade .01 (the fingers popped as the hero started, stopped or emoted)
            float walkHands = (1 - RelaxWeight) * (1 - actionFade) * (1 - SeatWeight) * (1 - stanceWeight);
            if (walkHands > .001f && !bowlClip && og == null)
            {
                float curl = float.TryParse(System.Environment.GetEnvironmentVariable("FEMALE_WALK_CURL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fc) ? fc : 1f;
                if (curl > 0) foreach (bool lf in new[] { true, false })
                {
                    var digits = FingerBones(lf); for (int q = 0; q < digits.Count; q++) fingerKeep[q] = digits[q].localRotation;
                    CurlFingers(lf, curl, WalkMore, 18f, 30f, 15f);
                    if (walkHands < .999f) for (int q = 0; q < digits.Count; q++) digits[q].localRotation = Quaternion.Slerp(fingerKeep[q], digits[q].localRotation, walkHands);
                }
            }
            PumpRunFists();
            if (stanceShown == PalmsOnHipsStance && stanceWeight > .99f) PalmsOnRealHips();
            else { palmFrames = 0; palmMeasured = false; }
            if (LogStances && stanceShown >= 0 && Time.frameCount % 60 == 0)
                Debug.Log($"[Stance] {(look.female ? "F" : "M")} {StanceNames[stanceShown]} after safety L {Local3(look.Bone(HumanBodyBones.LeftHand).position)} R {Local3(look.Bone(HumanBodyBones.RightHand).position)}");
            // a sport's own pose on top (bowling: the two-handed carry, palms in, the follow-through turn), before the skin and garment passes
            // EMPTY HANDS 2026-11-12: an emote here is played empty-handed, so its READY racket-grip fingers and wrist relax (HeroHands)
            if (actionFade > .001f && !bowlClip && SeatWeight < .001f && !OgMoves.IsOg(lastAction)) HeroHands.Empty(look, actionFade);
            AfterPose?.Invoke();
            // the same garment passes the match driver runs after every pose
            look.body?.GetComponent<HeroArmSkinning>()?.Apply();
            look.GetComponent<HeroGarmentPoseCorrectives>()?.Apply();
            look.GetComponent<TailoredPoloDeformation>()?.Apply();
            MeasureToes(dt);
        }

        // ---- planted-foot pin: turning on the spot or speeding up from a stand rotates / pushes the body about its root, which drags
        // a planted foot across the floor. While a toe is down, the model is shifted under the capsule so that toe stays where it
        // landed; the shift drains back slower than the slide threshold (and fast while no foot is down), never more than 0.3 m.
        readonly Vector3[] anchor = new Vector3[2]; readonly bool[] pinned = new bool[2];
        public const float PinDrain = .10f, PinDrainAirborne = .9f, PinMax = .3f;
        void PinPlantedFoot(float dt)
        {
            // (OG MOVES: the shipped pin stays on the loops too: switched off there, every speed the clips cannot match showed as a skate)
            int foot = -1; float lowest = .015f;
            for (int f = 0; f < 2; f++)
            {
                if (!toes[f]) continue;
                float h = Local(toes[f]).y - toeRest;
                if (h < .015f) { if (!pinned[f]) { pinned[f] = true; anchor[f] = toes[f].position; } if (h < lowest) { lowest = h; foot = f; } }
                else pinned[f] = false;
            }
            var offset = transform.localPosition; offset.y = 0;
            if (foot >= 0)
            {
                var err = toes[foot].position - anchor[foot]; err.y = 0;
                transform.position -= err;
                offset = transform.localPosition; offset.y = 0;
            }
            // drain the shift back under the capsule
            float drain = (foot >= 0 ? PinDrain : PinDrainAirborne) * dt;
            offset = Vector3.MoveTowards(offset, Vector3.zero, drain);
            if (offset.magnitude > PinMax) offset = offset.normalized * PinMax;
            var lp = transform.localPosition; transform.localPosition = new Vector3(offset.x, lp.y, offset.z);
            for (int f = 0; f < 2; f++) if (pinned[f] && toes[f]) { if (f != foot) anchor[f] = toes[f].position; else anchor[f] = toes[f].position; }
        }

        void MeasureToes(float dt)
        {
            PlantedToeSpeed = 0; if (dt <= 0) return;
            for (int f = 0; f < 2; f++)
            {
                var t = toes[f]; if (!t) continue; var p = t.position;
                float h = Local(t).y - toeRest; var d = p - lastToe[f]; d.y = 0;
                if (h < .015f && lastToe[f] != Vector3.zero) PlantedToeSpeed = Mathf.Max(PlantedToeSpeed, d.magnitude / dt);
                lastToe[f] = p;
            }
        }
        /// After a teleport (door, quick travel) the toes jumped: forget their last positions.
        /// Jump straight to the seated pose (a respawn on a bench).
        public void SnapSeat() { SeatWeight = Seated ? 1 : 0; }
        public void ResetFootTracking() { lastToe[0] = lastToe[1] = Vector3.zero; pinned[0] = pinned[1] = false; var lp = transform.localPosition; transform.localPosition = new Vector3(0, lp.y, 0); bodyOff = 0; prevOwnerYaw = float.NaN; }

        // ---- OG MOVES: the legs' extra sources (hold, side-steps, start / stop / turn one-shots), set after the idle / walk / jog weights
        void OgLayer(float dt, float speed, float legs, float sum)
        {
            clock += dt;
            bool free = TransitionsOn && playing == null && SeatWeight < .01f && !Seated && hugW < .5f && Mathf.Abs(Sideways) < .1f;
            if (speed > 2f) fastAt = clock;
            if (transName == null && free && JogIntent)
            {
                if (prevSpeed < .12f && speed >= .12f && wIdle / sum > .6f) StartTrans("start");
                else if (stopProf != null && RemainingHint >= 0 && RemainingHint <= StopTravel + speed * dt && (wRun + wWalk) / sum > .5f && clock - fastAt < 1.5f) StartTrans("stop");
            }
            prevSpeed = speed;
            if (transName != null)
            {
                transT += dt;
                bool abort = playing != null || Seated || (transName == "start" && !JogIntent) || (transName == "stop" && speed > 2.2f) || (IsTurn(transName) && speed > .3f);
                if (transT >= transLen || abort) EndTrans(abort);
            }
            transW = transName != null ? Mathf.MoveTowards(transW, 1, dt / .08f) : Mathf.MoveTowards(transW, 0, dt / .12f);
            if (trans.IsValid()) trans.SetTime(Mathf.Min((float)transT, transLen));
            float body = legs * (1 - transW);
            float iw = body * wIdle / sum, ww = body * wWalk / sum, rw = body * wRun / sum;
            // side-steps take the moving share while the owner moves the hero sideways
            if (Mathf.Abs(Sideways) > .1f) sideSign = Mathf.Sign(Sideways);
            sideW = Mathf.MoveTowards(sideW, Mathf.Abs(Sideways) > .1f && sideL.IsValid() ? 1 : 0, dt / .12f);
            float sw = (ww + rw) * sideW; ww *= 1 - sideW; rw *= 1 - sideW;
            // the ball hug: the stand and the jog with the ball held to the chest
            hugW = Mathf.MoveTowards(hugW, HoldBall && hugIdle.IsValid() ? 1 : 0, dt / (HoldBall ? .35f : .5f));   // (the hug turns the wrists a long way: over a third of a second it stays under 30 deg a frame)
            float hi = iw * hugW, hr = (ww + rw + sw) * hugW; iw *= 1 - hugW; ww *= 1 - hugW; rw *= 1 - hugW; sw *= 1 - hugW;
            hugT = (hugT + dt) % hugLen; hugRunT = (hugRunT + dt * Mathf.Clamp(speed / runClipSpeed, .2f, 1.45f)) % hugRunLen;   // (its own clock: braking with the ball slows the cadence instead of skating)
            sideT = (sideT + dt * Mathf.Clamp(speed / sideSpeed, .5f, 1.8f)) % sideLen;
            if (idle.IsValid()) mixer.SetInputWeight((int)Slot.Idle, iw);
            if (walk.IsValid()) mixer.SetInputWeight((int)Slot.Walk, ww);
            if (run.IsValid()) mixer.SetInputWeight((int)Slot.Run, rw);
            if (hugIdle.IsValid()) { hugIdle.SetTime(hugT); mixer.SetInputWeight((int)Slot.HugIdle, hi); }
            if (hugRun.IsValid()) { hugRun.SetTime(hugRunT); mixer.SetInputWeight((int)Slot.HugRun, hr); }
            if (sideL.IsValid()) { sideL.SetTime(sideT); mixer.SetInputWeight((int)Slot.SideL, sideSign < 0 ? sw : 0); }
            if (sideR.IsValid()) { sideR.SetTime(sideT); mixer.SetInputWeight((int)Slot.SideR, sideSign < 0 ? 0 : sw); }
            if (trans.IsValid()) mixer.SetInputWeight((int)Slot.Trans, legs * transW);
        }
        static bool IsTurn(string n) => n == "turn_l" || n == "turn_r";
        void StartTrans(string name)
        {
            var c = og?.Clip(name); if (!c) return;
            if (trans.IsValid()) { graph.Disconnect(mixer, (int)Slot.Trans); trans.Destroy(); }
            trans = AnimationClipPlayable.Create(graph, c); trans.SetApplyFootIK(false); trans.SetSpeed(0);
            graph.Connect(trans, 0, mixer, (int)Slot.Trans);
            transName = name; transT = 0; transLen = Mathf.Max(.05f, c.length); transYaw = og.Yaw(name);
            if (IsTurn(name)) TurnsPlayed++;
        }
        void EndTrans(bool abort)
        {
            if (!abort && IsTurn(transName))
            {
                // the step-turn ends facing about 90 degrees round: the body takes the turn the legs actually show (hips line measured on the
                // last pose against the idle's own, not the json's nominal 90: that left a 37-degree jump) and the stand goes on from there
                float turned = LegsYaw() - idleLegsYaw;
                bodyOff += Mathf.Abs(turned) > 20f && Mathf.Abs(turned) < 160f ? turned : -transYaw; transW = 0; idleT = 0;
                ApplyBodyYaw();
            }
            if (!abort && transName == "start") runT = og.ExitPhase("start") * runLen;
            transName = null;
        }
        // ---- OG MOVES step-turns: standing, the body keeps its feet planted while the owner's facing turns (the body lags it); past 50 degrees
        // it takes a 90-degree step-turn toward it. Moving, the lag drains away within a stride. bodyOff = body yaw - owner yaw (Unity degrees).
        float bodyOff, prevOwnerYaw = float.NaN; Quaternion ownerLocal = Quaternion.identity, lastApplied; bool ownerKnown;
        void TurnLayer(float dt, float speed)
        {
            var cur = transform.localRotation;
            if (!ownerKnown || Quaternion.Angle(cur, lastApplied) > .01f) ownerLocal = cur;   // the owner set the facing this frame (HubPlayer) or never touches it (bowling turns the parent)
            ownerKnown = true;
            float ownerYaw = (transform.parent ? transform.parent.rotation * ownerLocal : ownerLocal).eulerAngles.y;
            bool standing = speed < .15f && playing == null && SeatWeight < .01f && !Seated;
            float d = float.IsNaN(prevOwnerYaw) ? 0 : Mathf.DeltaAngle(prevOwnerYaw, ownerYaw); prevOwnerYaw = ownerYaw;
            if (Mathf.Abs(d) > 45f || !TransitionsOn) { bodyOff = 0; d = 0; }   // a snap / teleport: no lag
            if (standing || IsTurn(transName)) bodyOff -= d;
            if (!standing && !IsTurn(transName)) bodyOff = Mathf.Lerp(bodyOff, 0, 1 - Mathf.Exp(-dt / (playing != null ? .1f : .15f)));
            else if (transName == null)
            {
                if (bodyOff < -50f) StartTrans("turn_r");
                else if (bodyOff > 50f) StartTrans("turn_l");
                else if (Mathf.Abs(bodyOff) > 6f) bodyOff = Mathf.MoveTowards(bodyOff, 0, 30f * dt);   // a small remainder: settle on the spot
            }
            ApplyBodyYaw();
        }
        float idleLegsYaw;
        /// The way the legs face (the hips line, flattened) against the model's forward, degrees (+ = to the right).
        float LegsYaw()
        {
            var l = look.Bone(HumanBodyBones.LeftUpperLeg); var r = look.Bone(HumanBodyBones.RightUpperLeg); if (!l || !r) return 0;
            var f = Vector3.Cross(r.position - l.position, Vector3.up); f.y = 0; if (f.sqrMagnitude < 1e-8f) return 0;
            var m = transform.forward; m.y = 0;
            return Vector3.SignedAngle(m, f, Vector3.up);
        }
        void ApplyBodyYaw() { lastApplied = transform.localRotation = Quaternion.AngleAxis(bodyOff, Vector3.up) * ownerLocal; }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }
    }
}
