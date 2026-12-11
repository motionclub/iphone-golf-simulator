using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The fielding chase (12-09, "the opponent can play as the closest player and try to get it, same thing as mlb the show"):
    /// a fly ball or liner hit while this phone's player is in the field (solo, against the computer) is theirs to run down. The
    /// game slows, a gold ring marks where the ball comes down, the TV goes in behind the fielder nearest to it and tracks the ball,
    /// and the phone's pad steers him (no touch: he drifts toward the ring at a jog). Under it in time is a catch; a lunge of the
    /// phone (or DIVE) lays out for one just out of reach. Miss it and it drops: the play goes on from the ground.
    /// The play is resolved as usual, then again with nobody catching it (BaseballPlay chase version); a catch swaps in
    /// BaseballPlay.ResolveCaught at that moment, as the clutch catch does. Off in online games (both phones must agree on every
    /// play) and in pass-the-phone (the fielding side is the computer's there).
    public sealed partial class BaseballGame
    {
        public enum ChaseState { None, Running, Caught, Missed, Fielded }
        ChaseState chase;
        int chaseFielder = -1;
        Vector3 chasePos, chaseVel;
        Vector2 chaseInput;
        float chaseEndAt = -1;
        Vector3 chaseMissFrom;
        BaseballHit chaseHit; int chaseBases, chaseOuts;
        GameObject chaseRing; LineRenderer chaseLine;

        /// The chase is on (a setting; the editor films and tests turn it off to keep the computer's own plays).
        public bool ChaseOn = true;
        public ChaseState Chase => chase;
        public int ChaseFielderIndex => chaseFielder;
        public Vector3 ChasePosition => chasePos;
        /// Where the gold ring is (proof tools steer to it).
        public Vector3 ChaseTargetPoint => chaseTarget;
        /// The game's speed while the player runs the ball down.
        public const float ChaseSlow = .62f;   // (12-11 c, "a shortish time to catch the fly ball": was .45)
        /// Without a touch on the pad the fielder jogs toward the ring at this share of his speed (Wii-easy: a lob drops to him;
        /// a ball in the gap needs the player).
        public const float ChaseJog = 0f;     // (12-11, "you need to use it to go to the spot": no jog by himself)
        /// (12-11) Grounders and liners are the player's too, when his fielder has at least this long to get there.
        public const float GroundChaseMin = .7f;
        /// The ball in play is on the ground (a grounder, or a ball that dropped): he picks it up instead of catching it.
        bool chaseGround;
        /// (12-11 b) The player has pushed the stick this chase: until then the play all but waits for him.
        bool chaseTouched;
        /// How slow the play runs before the first push of the stick (the thumb finds the stick).
        public const float ChaseWaitSlow = .3f;
        /// (12-11 c) Outfielders run this much faster in the player's chase.
        public const float OutfieldBoost = 1.12f;
        /// How easy the catch is right now: 0 green (easy), 1 yellow (hustle), 2 red (dive for it). The ring and the phone show it.
        public int ChaseDifficulty { get; private set; }
        /// Where the ring is: the fly ball's landing spot, or where the computer's fielder would have met the grounder.
        Vector3 chaseTarget;
        /// (12-11) The player has the ball: the play holds at the pick-up while the phone picks the base (1..3, 4 home) to throw to.
        public bool ThrowPick { get; private set; }
        int pickIndex; float pickT; double pickAt;
        /// How long the play holds for the pick before the throw goes to the best base by itself (seconds, real time).
        public const float ThrowPickWait = 3f;

        /// (editor films: the chase for the computer's fielding side too, steered by the film)
        public bool ForceChase;
        bool ChaseMine => ForceChase || Rules != null && Control[Rules.Fielding] == Side.Human && !PassThePhone;
        /// (12-11 d, "each see what they need on their end") Two phones: the other phone's player is in the field. Their phone runs
        /// the chase (the stick, the catch, the pick-up, the throw) and sends it; this one shows it and waits for the outcome.
        bool ChaseTheirs => Networked && Rules != null && Control[Rules.Fielding] == Side.Remote;
        bool chaseRemote;
        /// The other phone's fielder: where it last said he was, and (picked up) that it is choosing the throw.
        Vector3 remoteChaseAt; bool remoteChaseHeard; public bool WaitingTheirThrow { get; private set; }
        double chaseHoldSince = -1, theirPickSince = -1;
        float nextChaseSend;
        /// For the phone's state line: the other phone's player is running his fielder (1) or picking his throw (2), else 0.
        public int TheirFielding => chaseRemote && chase == ChaseState.Running ? 1 : WaitingTheirThrow ? 2 : 0;

        /// The play for a ball in play: the computer's play, or (a ball for the player to run down) the chase version.
        /// (12-11) Every fair ball in play someone can get to: a fly ball or liner with hang time (he runs under it), a grounder or a
        /// quick liner his fielder has time to get in front of (he picks it up), and a ball that drops for a hit (he picks it up off
        /// the grass). Picked up, he chooses where to throw it.
        BaseballPlay ResolvePlay(in BaseballHit hit, int bases, int outs)
        {
            chase = ChaseState.None; chaseFielder = -1; chaseEndAt = -1; chaseInput = Vector2.zero; chaseVel = Vector3.zero; chaseGround = false; ThrowPick = false; chaseTouched = false;
            chaseRemote = false; remoteChaseHeard = false; WaitingTheirThrow = false; chaseHoldSince = -1; theirPickSince = -1;
            var p = BaseballPlay.Resolve(hit, ContactPoint, bases, outs);
            if (!ChaseOn || !(ChaseMine || ChaseTheirs) || p.HomeRun || p.Foul) return p;
            int f; BaseballPlay c;
            if (BaseballPlay.ChaseBall(p))
            {
                c = BaseballPlay.Resolve(hit, ContactPoint, bases, outs, chase: true);
                if (c.HomeRun || c.Foul) return p;
                f = BaseballPlay.ChaseFielder(c.LandAt, out float need);
                // (a ball nobody could get near: no chase, he just goes and gets it)
                if (need > c.LandT / BaseballPlay.ChaseHustle + 1.0f) return p;
                // the version where it drops: someone else backs up, so he can still pick it up himself
                c = BaseballPlay.Resolve(hit, ContactPoint, bases, outs, chase: true, skip: f);
                if (c.HomeRun || c.Foul) return p;
                chaseTarget = Flat(c.LandAt);
            }
            else
            {
                // a grounder (or a liner) his fielder has time to get in front of
                if (p.FieldedIndex < 0 || p.Fielder == 1 || p.FieldT < GroundChaseMin || (p.Caught && p.FieldT < 1.0f)) return p;
                f = p.Fielder;
                c = BaseballPlay.Resolve(hit, ContactPoint, bases, outs, chase: p.Caught, skip: f);
                if (c.HomeRun || c.Foul) return p;
                chaseTarget = Flat(p.FieldAt);
                chaseGround = !p.Caught;
            }
            chase = ChaseState.Running; chaseFielder = f;
            chasePos = Flat(BaseballPlay.Home[f]); remoteChaseAt = chasePos;
            chaseRemote = !ChaseMine && ChaseTheirs;
            chaseHit = hit; chaseBases = bases; chaseOuts = outs;
            Cue?.Invoke(chaseRemote ? "chase:theirs" : "chase:on");
            Debug.Log($"[Baseball] chase: {BaseballPlay.Positions[f]} for a {(chaseGround ? "grounder" : "ball in the air")} (the computer's fielder would have it at {p.FieldT:0.00}s)");
            return c;
        }

        /// The phone's pad while the chase is on: x across, y up the screen (away from the plate), each -1..1.
        public void SetChaseInput(float x, float y)
        {
            var v = new Vector2(float.IsNaN(x) ? 0 : x, float.IsNaN(y) ? 0 : y);
            chaseInput = v.sqrMagnitude > 1 ? v.normalized : v;
            if (chase == ChaseState.Running && !chaseTouched && chaseInput.magnitude > .15f)
            {
                chaseTouched = true;
                Debug.Log($"[Baseball] chase: the stick moved at {playClock:0.00}s");
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        /// "Up" on the pad: away from the plate, the way the TV looks over the fielder's shoulder.
        Vector3 ChaseForward()
        {
            var d = chaseTarget;
            return d.sqrMagnitude > 1 ? d.normalized : Vector3.forward;
        }

        void UpdateChase()
        {
            if (chase != ChaseState.Running || LastPlay == null) return;
            var p = LastPlay; float t = playClock, dt = Time.deltaTime * PlaySpeed;
            if (chaseRemote)
            {
                // the other phone's fielder: eased toward where its phone last said he was; the outcome comes from that phone
                var was = chasePos;
                chasePos = Vector3.Lerp(chasePos, remoteChaseAt, 1 - Mathf.Exp(-Time.unscaledDeltaTime / .12f));
                chaseVel = Time.unscaledDeltaTime > 0 ? (chasePos - was) / Mathf.Max(1e-4f, dt) : Vector3.zero;
                if (chaseVel.magnitude > 12) chaseVel = chaseVel.normalized * 12;
                if (chaseHoldSince >= 0 && Clock() - chaseHoldSince > 10) { Debug.Log("[Baseball] chase: the other phone never said; it gets away"); ChaseMissed(); }
                return;
            }
            if (Networked && Time.unscaledTime >= nextChaseSend)
            {
                nextChaseSend = Time.unscaledTime + .1f;
                SendFast(new NetMsg { kind = "chasepos", number = PitchNumber, x = chasePos.x, z = chasePos.z, t = t });
            }
            if (t > BaseballPlay.ChaseReaction)
            {
                var fwd = ChaseForward(); var right = Vector3.Cross(Vector3.up, fwd);
                var toRing = chaseTarget - chasePos;
                Vector3 want;
                float push = chaseInput.magnitude;
                if (push < .15f) want = toRing.sqrMagnitude > .04f ? toRing.normalized * ChaseJog * Mathf.Clamp01(toRing.magnitude / 1.5f) : Vector3.zero;
                else
                {
                    want = (right * chaseInput.x + fwd * chaseInput.y).normalized * push;
                    // close to the ring, the run bends onto it (the pad is a thumb, not a joystick)
                    if (toRing.magnitude < 5 && Vector3.Dot(want, toRing) > 0) want = Vector3.Slerp(want, toRing.normalized * push, .55f);
                }
                float top = BaseballPlay.Speed(chaseFielder) * BaseballPlay.ChaseHustle * (chaseFielder >= 6 ? OutfieldBoost : 1);
                chaseVel = Vector3.MoveTowards(chaseVel, want * top, top * 3.2f * dt);
                chasePos += chaseVel * dt;
            }
            // how easy it is from here: the time he needs to the ring against the time the ball leaves him
            {
                float topRun = BaseballPlay.Speed(chaseFielder) * BaseballPlay.ChaseHustle * (chaseFielder >= 6 ? OutfieldBoost : 1);
                float need = Mathf.Max(0, (chaseTarget - chasePos).magnitude - BaseballPlay.ChaseReach) / Mathf.Max(.1f, topRun);
                float left = (chaseGround ? Mathf.Max(.6f, p.FieldT) : p.LandT) - t;
                float spare = left - need;
                int was = ChaseDifficulty;
                ChaseDifficulty = spare > .9f ? 0 : spare > .25f ? 1 : 2;
                if (was != ChaseDifficulty) Cue?.Invoke("chase:" + (ChaseDifficulty == 0 ? "green" : ChaseDifficulty == 1 ? "yellow" : "red"));
            }
            // the catch: the ball in reach at catching height, still in the air
            var ball = PathAt(p, t);
            bool air = !chaseGround && (p.LandT < 0 || t < p.LandT);
            float reach = (Flat(ball) - chasePos).magnitude;
            if (air && ball.y <= BaseballPlay.CatchHigh + (chaseFielder >= 6 ? .5f : 0) && reach <= BaseballPlay.ChaseReach)
            {
                ChaseCaught(IndexAt(p, t), running: true);
                return;
            }
            // (12-11) on the ground (a grounder, or the ball that dropped): he picks it up when he gets to it
            if (!air && t > BaseballPlay.ChaseReaction && ball.y <= 1.25f && reach <= BaseballPlay.ChaseReach)
            {
                ChaseFielded(IndexAt(p, t), t);
                return;
            }
            // somebody else got it first (the backup), or the play is over: his part is done
            // (12-11 b: not before he has had a fair go with the stick)
            if (!air && p.FieldedIndex >= 0 && (t >= p.FieldT + (chaseGround ? .6f : .2f) && chaseTouched || t >= p.FieldT + 2.5f)) ChaseMissed();
        }

        static int IndexAt(BaseballPlay p, float t)
        {
            int i = 0;
            while (i + 1 < p.Path.Count && p.Path[i + 1].T <= t) i++;
            return Mathf.Clamp(i, 0, p.Path.Count - 1);
        }

        /// DIVE (or a lunge of the phone) in the chase: lays out for a ball coming down just out of reach in the next moment.
        void ChaseDive()
        {
            if (chase != ChaseState.Running || LastPlay == null) return;
            var p = LastPlay; float t = playClock;
            int best = -1; float bestGap = float.MaxValue;
            for (int i = IndexAt(p, t); i < p.Path.Count; i++)
            {
                var s = p.Path[i];
                if (s.T < t + .12f) continue;
                if (s.T > t + .5f || (p.LandT >= 0 && s.T >= p.LandT)) break;
                if (s.P.y > BaseballPlay.CatchHigh || s.P.y < .15f) continue;
                var at = chasePos + chaseVel * (s.T - t);
                float gap = (Flat(s.P) - at).magnitude;
                if (gap <= BaseballPlay.ChaseReach + BaseballPlay.DiveGloveReach && Mathf.Abs(s.T - (t + .32f)) < bestGap) { bestGap = Mathf.Abs(s.T - (t + .32f)); best = i; }
            }
            if (best >= 0) ChaseCaught(best, running: false);
        }

        void ChaseCaught(int index, bool running)
        {
            if (Networked && !chaseRemote) Send(new NetMsg { kind = "chase", number = PitchNumber, from = running ? 1 : 2, seq = index, x = chasePos.x, z = chasePos.z, t = playClock });
            var s = LastPlay.Path[index];
            var c = new BaseballPlay.Chance { Fielder = chaseFielder, T = s.T, Index = index, Running = running,
                                              At = running ? new Vector3(chasePos.x, s.P.y, chasePos.z) : s.P };
            var caught = BaseballPlay.ResolveCaught(chaseHit, ContactPoint, chaseBases, chaseOuts, c);
            LastPlay = caught;
            chase = ChaseState.Caught; chaseEndAt = playClock;
            // (the outfield throw chance of the dropped version is gone with it)
            clutch = ClutchState.None; robbedPlay = null;
            Sticker = caught.Outcome.Call; Called?.Invoke(Sticker);
            Cue?.Invoke("chase:caught");
            Debug.Log($"[Baseball] chase caught ({(running ? "running" : "diving")}) by the {BaseballPlay.Positions[chaseFielder]}: {caught.Description}");
            OnClutchDecided(true);
        }

        /// (12-11) He has it on the ground: the play as he fielded it (the best throw for now), held while the phone picks the base.
        void ChaseFielded(int index, float t)
        {
            if (Networked && !chaseRemote) Send(new NetMsg { kind = "chase", number = PitchNumber, from = 3, seq = index, x = chasePos.x, z = chasePos.z, t = t });
            pickIndex = index; pickT = t; pickAt = Clock();
            LastPlay = BaseballPlay.ResolveFielded(chaseHit, ContactPoint, chaseBases, chaseOuts, chaseFielder, index, t, 0, !chaseGround);
            chase = ChaseState.Fielded; chaseEndAt = playClock;
            clutch = ClutchState.None; robbedPlay = null;
            if (chaseRemote) { WaitingTheirThrow = true; theirPickSince = Clock(); Cue?.Invoke("throw:theirs"); }
            else { ThrowPick = true; Cue?.Invoke("throw:pick"); }
            Debug.Log($"[Baseball] fielded by the {BaseballPlay.Positions[chaseFielder]} at {t:0.00}s: pick the throw");
        }

        /// The phone's base buttons (1..3, 4 home; 0 or the wait running out: the best play).
        public void PlayerThrowTo(int b)
        {
            if (!ThrowPick || LastPlay == null) return;
            ThrowPick = false;
            if (Networked) Send(new NetMsg { kind = "throwto", number = PitchNumber, from = Mathf.Clamp(b, 0, 4) });
            ApplyThrowTo(b);
        }

        /// The throw, picked on this phone or the other's: the play as thrown there.
        void ApplyThrowTo(int b)
        {
            WaitingTheirThrow = false;
            LastPlay = BaseballPlay.ResolveFielded(chaseHit, ContactPoint, chaseBases, chaseOuts, chaseFielder, pickIndex, pickT, Mathf.Clamp(b, 0, 4), !chaseGround);
            Cue?.Invoke("throw:" + b);
            Debug.Log($"[Baseball] throw to {(b == 0 ? "the best base" : b == 4 ? "home" : b.ToString())}: {LastPlay.Description}");
        }

        void UpdateThrowPick()
        {
            if (ThrowPick && Clock() - pickAt > ThrowPickWait) PlayerThrowTo(0);
            if (WaitingTheirThrow && Clock() - theirPickSince > ThrowPickWait + 7) { Debug.Log("[Baseball] the other phone never threw: the best base"); ApplyThrowTo(0); }
        }

        /// (12-11 d) The other phone's chase: where its fielder is, how it ended, and the throw it picked.
        void ReceiveChase(NetMsg m)
        {
            if (Flow != Phase.Play || m.number != PitchNumber || !chaseRemote) return;
            switch (m.kind)
            {
                case "chasepos":
                    if (chase == ChaseState.Running) { remoteChaseAt = new Vector3(m.x, 0, m.z); remoteChaseHeard = true; }
                    break;
                case "chase":
                    if (chase != ChaseState.Running || LastPlay == null) return;
                    chasePos = remoteChaseAt = new Vector3(m.x, 0, m.z);
                    int i = Mathf.Clamp(m.seq, 0, LastPlay.Path.Count - 1);
                    if (m.from == 1 || m.from == 2) ChaseCaught(i, m.from == 1);
                    else if (m.from == 3) ChaseFielded(i, m.t);
                    else ChaseMissed();
                    break;
                case "throwto":
                    if (WaitingTheirThrow) ApplyThrowTo(Mathf.Clamp(m.from, 0, 4));
                    break;
            }
        }

        void ChaseMissed()
        {
            if (Networked && !chaseRemote && chase == ChaseState.Running) Send(new NetMsg { kind = "chase", number = PitchNumber, from = 4, x = chasePos.x, z = chasePos.z, t = playClock });
            chase = ChaseState.Missed; chaseEndAt = playClock; chaseMissFrom = chasePos;
            Cue?.Invoke("chase:missed");
            Debug.Log($"[Baseball] chase missed: {(Flat(LastPlay.LandAt) - chasePos).magnitude:0.0} m short");
        }

        /// The player's fielder as drawn: where the pad has him while he runs, then (missed) easing back onto the play's own path.
        void ChaseDrive(BaseballHero h, int f, float t, Vector3 ballAt, Vector3 scripted)
        {
            if (f != chaseFielder) return;
            if (chase == ChaseState.Running)
            {
                float speed = chaseVel.magnitude;
                h.Drive(chasePos, speed > .3f ? BaseballHero.Yaw(chaseVel) : BaseballHero.Yaw(Flat(ballAt) - chasePos), speed);
                if ((Flat(ballAt) - chasePos).magnitude < 3.5f && ballAt.y < 3.2f) h.GloveAt = ballAt;
            }
            else if (chase == ChaseState.Missed && t < chaseEndAt + .9f)
            {
                float k = Mathf.SmoothStep(0, 1, (t - chaseEndAt) / .9f);
                var at = Vector3.Lerp(chaseMissFrom, Flat(scripted), k);
                h.Drive(at, BaseballHero.Yaw(Flat(ballAt) - at), 4f);
            }
        }

        /// The chase on the TV: in behind the fielder, the ball tracked as it comes over and down to him.
        bool ChaseShot(Vector3 ballPos, float t, out View v)
        {
            v = default;
            if (chaseFielder < 0 || chase == ChaseState.None || chase == ChaseState.Fielded) return false;   // (picked up: the overview shows the bases)
            if (chase == ChaseState.Running && t < .3f) return false;            // (the crack of the bat first)
            if (chase != ChaseState.Running && t > chaseEndAt + 1.1f) return false;
            var fwd = ChaseForward(); var side = Vector3.Cross(Vector3.up, fwd);
            var me = chase == ChaseState.Missed ? chaseMissFrom : chase == ChaseState.Caught ? Flat(LastPlay.FieldAt) : chasePos;
            float high = Mathf.Clamp(ballPos.y, 0, 30);
            // behind whichever is nearer the plate, the fielder or the ring, so both stay in the picture (a ball dropping in front
            // of him would land behind a camera at his back)
            var ring = chaseTarget;
            var mid = Vector3.Lerp(me, ring, .5f);
            float along = Mathf.Min(Vector3.Dot(me, fwd), Vector3.Dot(ring, fwd));
            float back = 8.5f + .45f * (me - ring).magnitude;
            var eye = mid - fwd * Vector3.Dot(mid, fwd) + fwd * (along - back) + side * 1.2f + Vector3.up * (4.2f + .12f * (me - ring).magnitude);
            me = chase == ChaseState.Running ? mid : me;
            // the ball still behind the camera (on its way out from the plate): look out over him and up, where it will come in;
            // once it is ahead of the lens, onto it as it drops to him
            var over = me + fwd * 6 + Vector3.up * (.4f + high * .14f);
            var onBall = Vector3.Lerp(me + Vector3.up * .8f, ballPos, .45f);
            float ahead = Mathf.Clamp01(Vector3.Dot(Flat(ballPos) - Flat(eye), fwd) / 8f);
            var look = Vector3.Lerp(over, onBall, ahead);
            if (chase != ChaseState.Running) look = me + Vector3.up * 1.3f + fwd * 2;
            v = new View(eye, look, 56);
            return true;
        }

        /// The ring where the ball comes down (The Show's catch marker): shrinks as it falls, gone once it is decided.
        void UpdateChaseRing()
        {
            bool show = chase == ChaseState.Running && Flow == Phase.Play && LastPlay != null && (LastPlay.LandT > 0 || chaseGround);
            if (!show) { if (chaseRing && chaseRing.activeSelf) chaseRing.SetActive(false); return; }
            if (!chaseRing)
            {
                chaseRing = new GameObject("ChaseRing");
                chaseLine = chaseRing.AddComponent<LineRenderer>();
                chaseLine.sharedMaterial = new Material(BaseballArt.Unlit(new Color(1f, .82f, .22f)));   // its own: the colour shows how easy the catch is
                chaseLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; chaseLine.receiveShadows = false;
                chaseLine.loop = true; chaseLine.useWorldSpace = false; chaseLine.positionCount = 48; chaseLine.alignment = LineAlignment.TransformZ;
                chaseRing.transform.rotation = Quaternion.Euler(90, 0, 0);   // lying on the grass
            }
            if (!chaseRing.activeSelf) chaseRing.SetActive(true);
            // closing on the spot as the ball comes down
            float k = Mathf.Clamp01(playClock / Mathf.Max(.3f, chaseGround ? 1.2f : LastPlay.LandT));
            float radius = Mathf.Lerp(2.6f, .9f, k * k) * (1 + .05f * Mathf.Sin(Time.unscaledTime * 10));
            for (int i = 0; i < 48; i++) { float a = i / 48f * Mathf.PI * 2; chaseLine.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0)); }
            chaseLine.widthMultiplier = .26f;
            var ringColor = ChaseDifficulty == 0 ? new Color(.25f, .95f, .35f) : ChaseDifficulty == 1 ? new Color(1f, .85f, .2f) : new Color(1f, .25f, .2f);
            chaseLine.sharedMaterial.color = ringColor;
            if (chaseLine.sharedMaterial.HasProperty("_BaseColor")) chaseLine.sharedMaterial.SetColor("_BaseColor", ringColor);
            chaseRing.transform.position = chaseTarget + Vector3.up * .06f;
        }
    }
}
