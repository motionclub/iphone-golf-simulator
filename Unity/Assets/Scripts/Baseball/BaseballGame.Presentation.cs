using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// What the TV shows (PLAN_Baseball.md §5, §6): the park, both teams on the field, the umpire, the ball and its trail, the HUD.
    /// The cameras and the cinematic moments are BaseballGame.Cinema.
    public sealed partial class BaseballGame
    {
        Camera cam;
        BaseballField.Park park;
        BaseballHud hud;
        BaseballAudio sound;
        BaseballFx fx;
        GameObject ball, bat;
        TrailRenderer trail, swoosh;
        BaseballHero ump;
        readonly BaseballHero[,] heroes = new BaseballHero[2, 9];
        /// Who stands on each base: the lineup slot of the batting team's runner (index 1..3), -1 = empty; [0] = the batter.
        readonly int[] onBase = { -1, -1, -1, -1 };
        int[] runnerAtPlay = new int[4];
        bool built;
        BaseballHero holder;
        readonly List<Vector3> pitchPath = new List<Vector3>(); readonly List<float> pitchTimes = new List<float>();

        /// Proof tools: the hero at the plate, and the fielding team's hero at a position (0 pitcher, 1 catcher...).
        public BaseballHero BatterHero => Batter;
        public BaseballHero FielderHero(int f) => Fielder(f);
        public BaseballHero Umpire => ump;

        /// The camera that draws the game (the session points it at the TV).
        public Camera GameplayCamera => cam;
        /// Seconds into the current phase (the HUD times its cards by it).
        public float PhaseTime => (float)(Clock() - phaseAt);

        static readonly Vector3 BatterBox = new Vector3(-.97f, 0, .32f);
        const float BatterYaw = 90;
        static readonly Vector3 UmpireSpot = new Vector3(-.18f, 0, -1.95f);

        void BuildScene()
        {
            if (built) return;
            cam = new GameObject("BaseballCamera").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.fieldOfView = 30; cam.nearClipPlane = .1f; cam.farClipPlane = 1400;
            cam.gameObject.AddComponent<AudioListener>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.62f, .76f, .92f);
            park = BaseballField.Build(transform, cam);
            ball = BaseballArt.Ball(transform);
            trail = ball.GetComponent<TrailRenderer>();
            bat = BaseballArt.Bat(transform);
            swoosh = BaseballFx.SwingTrail(bat.transform);
            fx = BaseballFx.Create(transform);
            hud = new BaseballHud(cam, this);
            sound = BaseballAudio.Create(this);
            ump = BaseballHero.Spawn(transform, false, "Umpire", "black_male");
            if (ump)
            {
                ump.Dress(new Color(.10f, .13f, .24f), new Color(.52f, .54f, .58f), new Color(.08f, .08f, .09f), ump.Look && ump.Look.IsHero1130 ? null : new Color(.85f, .64f, .48f));
                ump.Mode = BaseballHero.Move.Umpire; ump.Place(UmpireSpot, 0);
            }
            built = true;
            Dress();
            camPos = new Vector3(-90, 55, -70); camLook = new Vector3(0, 0, 40);
        }

        /// (Re)spawns any hero whose body no longer matches the lineup and dresses both teams in their colours.
        void Dress()
        {
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 9; i++)
                {
                    var m = Lineup[t][i];
                    if (m.Name == null) continue;   // no lineup yet (Build before NewGame): spawned once it is filled, not twice
                    var h = heroes[t, i];
                    string look = m.Hero != null && m.Hero.EndsWith(m.Female ? "_female" : "_male") ? m.Hero : null;   // (a pick of the other sex: the phone's own)
                    if (h && (h.Female != m.Female || h.HeroId != look)) { Destroy(h.gameObject); h = null; }
                    if (!h)
                    {
                        h = BaseballHero.Spawn(transform, m.Female, $"{TeamShort[t]} {i + 1} {m.Name}", look);
                        if (!h) continue;
                        heroes[t, i] = h;
                        h.Glove = BaseballArt.Glove(h.transform, i == 1);
                        h.Glove.SetActive(false);
                    }
                    h.Dress(TeamShirt[t], TeamPants[t], new Color(.10f, .10f, .12f), h.Look && h.Look.IsHero1130 ? null : m.Skin);   // (the six heroes carry their own skin)
                    h.gameObject.SetActive(false);
                }
        }

        BaseballHero Hero(int team, int slot) => slot >= 0 && slot < 9 ? heroes[team, slot] : null;
        BaseballHero Fielder(int f) => Hero(Rules.Fielding, f);
        BaseballHero Batter => Hero(Rules.Batting, Rules.Batter[Rules.Batting]);

        static Vector3 Dugout(int team) => new Vector3(team == 0 ? -22 : 22, 0, 3);

        // ---------------------------------------------------------------- placing the players for a pitch
        void PlaceForPitch(bool newHalf)
        {
            if (newHalf) for (int b = 0; b < 4; b++) onBase[b] = -1;
            int field = Rules.Fielding, bats = Rules.Batting;
            for (int i = 0; i < 9; i++)
            {
                var h = heroes[field, i]; if (!h) continue;
                h.gameObject.SetActive(true);
                h.Glove.SetActive(true); h.WearHelmet(false);
                h.Bat = null; h.Throwing = -1; h.GloveAt = null; h.HoldsBall = false; h.Delivery = -1; h.Dive = 0; h.DiveRise = 0; h.Lift = 0; h.LeapT = 0;
                Vector3 spot = BaseballPlay.Home[i]; float yaw = BaseballHero.Yaw(-spot);
                if (i == 0) { spot = new Vector3(0, Diamond.MoundHeight, Diamond.RubberZ); yaw = 180; }
                if (i == 1) { spot = new Vector3(0, 0, -.95f); yaw = 0; }
                h.Mode = i == 0 ? BaseballHero.Move.Pitcher : i == 1 ? BaseballHero.Move.Catcher : BaseballHero.Move.Fielder;
                if (newHalf && Flow == Phase.Switch && i > 0)
                {
                    // the new fielding side jogs out from its dugout's side while the TV shows the change of sides
                    var flat = new Vector3(spot.x, 0, spot.z);
                    var from = flat + (Dugout(field) - flat).normalized * Mathf.Min(14, (Dugout(field) - flat).magnitude * .8f);
                    h.Place(from, BaseballHero.Yaw(flat - from));
                    h.RunTo(spot, 5.8f, yaw);
                }
                else if (newHalf || i <= 1 || (h.Position - spot).sqrMagnitude > 900) h.Place(spot, yaw);
                else h.RunTo(spot, 5.5f, yaw);
            }
            for (int i = 0; i < 9; i++)
            {
                var h = heroes[bats, i]; if (!h) continue;
                h.Glove.SetActive(false); h.WearHelmet(true); h.GloveAt = null; h.HoldsBall = false; h.Throwing = -1; h.Dive = 0; h.DiveRise = 0; h.Lift = 0; h.LeapT = 0;
                bool batter = i == Rules.Batter[bats], runner = false;
                for (int b = 1; b <= 3; b++) if (onBase[b] == i) runner = true;
                h.gameObject.SetActive(batter || runner);
                h.Mode = batter && !runner ? BaseballHero.Move.Batter : BaseballHero.Move.Free;
                h.Bat = null;
            }
            onBase[0] = Rules.Batter[bats];
            var bh = Batter;
            if (bh)
            {
                bh.Place(BatterBox, BatterYaw);
                bh.Mode = BaseballHero.Move.Batter; bh.Swing = -1; bh.Bat = bat; bat.SetActive(true);
            }
            batFlip = -1;
            for (int b = 1; b <= 3; b++)
            {
                var r = Hero(bats, onBase[b]); if (!r) continue;
                var at = Diamond.Base(b); var next = Diamond.Base((b + 1) % 4);
                var lead = at + (next - at).normalized * 2.4f;
                r.Mode = BaseballHero.Move.Free;
                if ((r.Position - lead).sqrMagnitude > 9) r.Place(lead, BaseballHero.Yaw(-lead) + 40);
                else r.RunTo(lead, 2.5f, BaseballHero.Yaw(Vector3.zero - lead));
            }
            if (ump) { ump.gameObject.SetActive(true); ump.Signal = ""; ump.Ready = 0; if ((ump.Position - UmpireSpot).sqrMagnitude > .01f) ump.Place(UmpireSpot, 0); }
            greeters.Clear();
            // a pitch the catcher caught: he has the ball and tosses it back (ReturnThrow); otherwise the pitcher has a new one
            HoldBall(!newHalf && mittHasBall ? Fielder(1) : Fielder(0));
            mittHasBall = false; returnThrow = -1;
            ball.SetActive(true); trail.emitting = false; trail.Clear();
            BaseballFx.Tint(trail, Color.white, .05f);
        }

        /// The opening: both teams lined up along the baselines (visitors down the third-base line, the home side down the first).
        void LineUp()
        {
            for (int t = 0; t < 2; t++)
            {
                var line = new Vector3(t == 0 ? -1 : 1, 0, 1).normalized;
                var faceYaw = BaseballHero.Yaw(new Vector3(t == 0 ? 1 : -1, 0, 1));
                for (int i = 0; i < 9; i++)
                {
                    var h = heroes[t, i]; if (!h) continue;
                    h.gameObject.SetActive(true); h.Glove.SetActive(false); h.WearHelmet(false); h.Bat = null; h.Mode = BaseballHero.Move.Free;
                    h.Throwing = -1; h.GloveAt = null; h.HoldsBall = false; h.Dive = 0; h.DiveRise = 0; h.Lift = 0; h.LeapT = 0;
                    var at = line * (4.5f + i * 2.1f) + Vector3.Cross(Vector3.up, line) * (t == 0 ? -1.2f : 1.2f);
                    h.Place(at, faceYaw);
                    h.LookAt = null;
                }
            }
            bat.SetActive(false); ball.SetActive(false);
            if (ump) { ump.Place(UmpireSpot, 0); ump.Signal = ""; ump.Ready = 0; }
        }

        void HoldBall(BaseballHero h)
        {
            if (holder) { holder.HoldsBall = false; holder.BallInHand = null; }
            holder = h;
            if (h) { h.HoldsBall = true; h.BallInHand = ball.transform; }
        }

        // ---------------------------------------------------------------- events from the flow
        void OnRelease()
        {
            releaseFrom = ball.transform.position;   // where the hand let it go: the flight takes it from there
            HoldBall(null); returnThrow = -1;
            pitchPath.Clear(); pitchTimes.Clear();
            var s = launch; float lift = BaseballPitch.LiftFor(LastPitch);
            // the flight to the catcher's mitt (just behind the plate)
            while (s.T < 2f && s.P.z > -.75f) { pitchPath.Add(s.P); pitchTimes.Add(s.T); BaseballFlight.Step(ref s, BaseballFlight.Dt * 2, lift); }
            pitchPath.Add(s.P); pitchTimes.Add(s.T);
            trail.Clear(); trail.emitting = true; mittPopped = false;
            BaseballFx.Tint(trail, BaseballFx.TrailColour(LastPitch), LastPitch.super ? .11f : .05f);
            sound?.Release(LastPitch.mph);
            if (LastPitch.super) { OnSuperPitch(); sound?.Super(); }
        }

        void OnContact(BaseballHit hit, bool foulBack)
        {
            sound?.Contact(hit, foulBack);
            var bh = Batter;
            var at = arrival.Contact.P;
            ImpactAt = at;
            if (!foulBack)
            {
                var toward = BaseballFlight.Batted(at, hit.exitMph, hit.launch, hit.spray, hit.backspin, hit.sidespin).V;
                fx?.Contact(at, toward, Mathf.Clamp01(hit.quality + (hit.exitMph - 80) / 60f), hit.power == 2);
                Shake(hit.power == 2 ? .9f : .25f + .5f * Mathf.Clamp01(hit.quality));
                if (hit.power == 2) { sound?.Super(); Say("SUPER SWING!"); }
                if (hit.power == 2 || hit.quality > .65f) FlashAt = BaseballHudArt.Now;
            }
            else fx?.Contact(at, Vector3.back + Vector3.up, .2f, false);
        }

        int playTeam;
        readonly List<BaseballHero> greeters = new List<BaseballHero>();
        void OnPlayStart(BaseballPlay p)
        {
            playTeam = Rules.Batting;
            for (int b = 0; b < 4; b++) runnerAtPlay[b] = onBase[b];
            batDropped = false; batFlip = -1; fireworksAt = -1; fireworksShot = 0; homeCalled = false; diveDust = false; diveFromSet = false; greeterCheered = false;
            trail.Clear(); trail.emitting = true;
            BaseballFx.Tint(trail, LastHit.power == 2 ? BaseballFx.Fire : Color.white, LastHit.power == 2 ? .12f : .06f);
            if (p.HomeRun) sound?.Crowd(1f); else if (!p.Foul) sound?.Crowd(.45f);
            if (ump) ump.Ready = 0;
        }

        void OnPlayEnd(BaseballPlay p)
        {
            if (p.Foul) { var bh = Batter; if (bh) bh.Mode = BaseballHero.Move.Batter; return; }
            // where every runner ended up (the play's legs), the batter included
            var final = new int[4];
            for (int r = 0; r < 4; r++) final[r] = r == 0 ? 0 : (runnerAtPlay[r] >= 0 ? r : -1);
            foreach (var l in p.Legs) final[l.Runner] = l.Out ? -1 : l.To;
            if (p.HomeRun) for (int r = 0; r < 4; r++) final[r] = runnerAtPlay[r] >= 0 ? 4 : -1;
            for (int b = 1; b <= 3; b++) onBase[b] = -1;
            for (int r = 0; r < 4; r++)
            {
                int slot = runnerAtPlay[r]; if (slot < 0) continue;
                if (final[r] >= 1 && final[r] <= 3) onBase[final[r]] = slot;
            }
            SyncBases();
            if (p.Outcome.Runs > 0) sound?.Crowd(.8f);
            // the hitter celebrates (the rules have already moved the order on to the next batter)
            var hitter = Hero(playTeam, runnerAtPlay[0]);
            if (p.Outcome.Hit && hitter && hitter.gameObject.activeSelf && !p.HomeRun) hitter.Emote("EmoteFistPump");
            if (p.Robbed) { var f = Hero(1 - playTeam, p.Fielder); if (f) { f.Dive = 0; f.DiveRise = 0; f.Lift = 0; f.LeapT = 0; f.Emote("EmoteJumpJoy"); } }
        }

        /// The rules' bases are the truth; identities are kept where they agree (a walk forces runners along).
        void SyncBases()
        {
            int want = Rules.Bases;
            for (int b = 1; b <= 3; b++)
            {
                bool on = (want & (1 << (b - 1))) != 0;
                if (!on) onBase[b] = -1;
                else if (onBase[b] < 0)
                {
                    // someone the identity tracking lost: the most recent batter
                    int slot = (Rules.Batter[Rules.Batting] + 8) % 9;
                    for (int k = 1; k <= 3; k++) if (onBase[k] == slot) slot = (slot + 8) % 9;
                    onBase[b] = slot;
                }
            }
        }

        /// A walk: the batter to first and the forced runners up one (a runner on third scores only when the bases were full).
        void ForceWalk()
        {
            int batter = onBase[0];
            if (onBase[1] >= 0)
            {
                if (onBase[2] >= 0) onBase[3] = onBase[2];
                onBase[2] = onBase[1];
            }
            onBase[1] = batter;
            SyncBases();
        }

        // ---------------------------------------------------------------- every frame
        void Present(double now)
        {
            if (Rules == null) return;
            var pitcher = Fielder(0); var catcher = Fielder(1); var batter = Batter;
            Vector3 ballPos = ball.transform.position;
            if (batter)
            {
                // (12-10) a player's bat follows their phone; squared to bunt
                bool mine = HumanBatting && MotionInput;
                batter.BatWiggle = ShownBat(mine);   // (12-11: the other phone's batter's bat floats here too)
                batter.Bunt = Mathf.MoveTowards(batter.Bunt, mine && Bunting && (Flow == Phase.PrePitch || Flow == Phase.Windup || Flow == Phase.Pitch) ? 1 : 0, Time.deltaTime * 5);
            }
            switch (Flow)
            {
                case Phase.Intro:
                    if (ump) { ump.Signal = ""; ump.Ready = 0; }
                    break;
                case Phase.PrePitch:
                case Phase.Switch:
                    if (pitcher) { pitcher.Delivery = -1; pitcher.Mode = BaseballHero.Move.Pitcher; }
                    if (catcher) catcher.GloveAt = HumanPitching || !RemotePitches ? CatcherTarget() : (Vector3?)null;
                    if (batter)
                    {
                        batter.LookAt = new Vector3(0, 1.6f, Diamond.RubberZ);
                        // the walk-up: a practice swing, then into the stance
                        float w = PhaseTime - .3f;
                        batter.Swing = Flow == Phase.PrePitch && WalkUp && w > 0 && w < .5f ? Mathf.Lerp(0, .64f, Mathf.SmoothStep(0, 1, w / .5f)) : -1;
                    }
                    ReturnThrow(pitcher, catcher);
                    SetReady(.35f);
                    if (ump) { ump.Signal = ""; ump.Ready = Mathf.MoveTowards(ump.Ready, 0, Time.deltaTime * 3); }
                    break;
                case Phase.Windup:
                    {
                        float t = (float)(now - windupAt);
                        if (holder != pitcher) HoldBall(pitcher);
                        if (returnThrow >= 0 && catcher) { catcher.Throwing = -1; if (pitcher) pitcher.GloveAt = null; returnThrow = -1; }
                        if (pitcher) pitcher.Delivery = Mathf.Min(t, BaseballPitch.Windup);
                        if (catcher) catcher.GloveAt = CatcherTarget();
                        // the batter starts the load as the pitcher's arm comes through (stance -> loaded by the ball's flight)
                        if (batter) { float load = t - (BaseballPitch.Windup - .35f); batter.Swing = load > 0 ? Mathf.Lerp(0, .2f, load / .35f) : -1; batter.LookAt = ball.transform.position; }
                        SetReady(Mathf.Clamp01(t / .8f));
                        if (ump) ump.Ready = Mathf.MoveTowards(ump.Ready, 1, Time.deltaTime * 2.5f);
                        break;
                    }
                case Phase.Pitch:
                    {
                        float t = (float)(now - releaseAt);
                        if (pitcher) pitcher.Delivery = BaseballPitch.Windup + t;
                        ballPos = PitchBall(t, now);
                        if (catcher) catcher.GloveAt = pitchPath.Count > 0 ? pitchPath[pitchPath.Count - 1] : (Vector3?)null;
                        if (batter)
                        {
                            batter.MeetHeight = arrival.Contact.P.y;
                            batter.LookAt = ballPos;
                            // loaded while the ball comes; the swing from its start (launch to contact in 0.13 s, through in 0.35 s)
                            if (swingStarted && swingStartAt > 0)
                            {
                                float s = (float)(now - swingStartAt);
                                if (swingFrom < 0) swingFrom = Mathf.Max(.2f, batter.Swing);
                                batter.Swing = s < .13f ? Mathf.Lerp(swingFrom, .5f, s / .13f) : Mathf.Min(1, .5f + (s - .13f) / .35f * .5f);
                            }
                            else
                            {
                                batter.Swing = Mathf.Min(.28f, .2f + t * .3f); swingFrom = -1;
                                // a check swing: half way round and back (0.4 s)
                                float c = (float)(now - CheckSwingAt);
                                if (c >= 0 && c < .4f) batter.Swing = Mathf.Max(batter.Swing, .2f + .2f * Mathf.Sin(Mathf.PI * c / .4f));
                            }
                        }
                        if (LastPitch.super && fx && Time.frameCount % 2 == 0) fx.Ember(ballPos, BaseballFx.TrailColour(LastPitch));
                        SetReady(1);
                        if (ump) ump.Ready = 1;
                        break;
                    }
                case Phase.Play: ballPos = PlayFrame(playClock); break;
                case Phase.Result:
                    // a swing follows through; a take steps back into the stance
                    if (batter && batter.Mode == BaseballHero.Move.Batter && batter.Swing >= 0) batter.Swing = swingStarted ? Mathf.Min(1, batter.Swing + Time.deltaTime * 1.5f) : -1;
                    if (ump) { ump.SignalT += Time.deltaTime; if (ump.Signal.Length == 0) ump.Ready = Mathf.MoveTowards(ump.Ready, 0, Time.deltaTime * 2); }
                    break;
                case Phase.GameOver: Celebrate(); break;
            }
            if (Flow != Phase.Play && Flow != Phase.Pitch && holder) ballPos = ball.transform.position;
            if (Flow == Phase.Pitch || Flow == Phase.Play) ball.transform.position = ballPos;
            StretchBall();
            BatterGlow(batter);
            UpdateCamera(now, ballPos);
            UpdateInset();
            hud?.Update(now);
            if (park.Scoreboard && Time.frameCount % 15 == 0) UpdateScoreboard();
        }
        float swingFrom = -1;

        // ---------------------------------------------------------------- the ball's squash and stretch
        Vector3 lastBallPos, ballDir = Vector3.forward; float ballStretch = 1, heroBall = 1;
        /// A fast ball is drawn stretched along its flight (arcade: a 90 mph pitch reads as a streak), round again when it slows.
        void StretchBall()
        {
            if (!ball) return;
            var pos = ball.transform.position; float dt = Time.deltaTime;
            bool flying = !holder && (Flow == Phase.Pitch || Flow == Phase.Play);
            if (dt > 1e-4f)
            {
                var v = (pos - lastBallPos) / dt; float sp = v.magnitude;
                float want = flying && sp > 10 && sp < 140 ? 1 + .85f * Mathf.Clamp01((sp - 10) / 35f) : 1;
                ballStretch = Mathf.Lerp(ballStretch, want, 1 - Mathf.Exp(-dt * 28));
                if (sp > 1) ballDir = v / sp;
            }
            lastBallPos = pos;
            // on the chase the ball is drawn big (arcade: the hero of the shot), and its streak with it
            heroBall = Mathf.MoveTowards(heroBall, CurrentShot == Shot.Chase || (CurrentShot == Shot.Crane && Flow == Phase.Play) ? 3.2f : 1, BaseballHudArt.Dt * 8);
            if (trail) trail.widthMultiplier = heroBall;
            float d = BaseballFlight.Radius * 2 * heroBall, w = d / Mathf.Sqrt(ballStretch);
            if (ballStretch > 1.01f) { ball.transform.rotation = Quaternion.LookRotation(ballDir); ball.transform.localScale = new Vector3(w, w, d * ballStretch); }
            else ball.transform.localScale = Vector3.one * d;
        }

        /// The batter's bat: the swoosh while it comes through (gold when charged, fire for a super swing), embers while a super waits.
        void BatterGlow(BaseballHero batter)
        {
            if (!swoosh) return;
            bool swinging = batter && batter.Mode == BaseballHero.Move.Batter && batter.Swing > .3f && batter.Swing < .9f && bat.activeSelf;
            if (swinging && !swoosh.emitting)
            {
                bool settled = swingResolved && Flow >= Phase.Pitch;
                bool super = settled ? LastHit.power == 2 : BatterSuper, charged = !super && (settled ? LastHit.power == 1 : BatterCharged);
                BaseballFx.Tint(swoosh, super ? BaseballFx.Fire : charged ? BaseballFx.Gold : new Color(.9f, .95f, 1), super ? .2f : charged ? .14f : .08f);
            }
            swoosh.emitting = swinging;
            if (batter && bat.activeSelf && fx && (Flow == Phase.PrePitch || Flow == Phase.Windup || Flow == Phase.Pitch))
            {
                if (BatterSuper && Time.frameCount % 2 == 0) fx.Ember(batter.SweetSpot, BaseballFx.Fire);
                else if (BatterCharged && Time.frameCount % 5 == 0) fx.Ember(batter.SweetSpot, BaseballFx.Gold);
                // star power: rings spreading on the dirt round a hero with a super move ready
                if (BaseballHudArt.Now >= nextAura)
                {
                    var pitcher = Fielder(0);
                    bool pitchReady = pitcher && (HumanPitching ? SuperArmed : Flow == Phase.Windup && pendingPitch.HasValue && pendingPitch.Value.super);
                    if (BatterSuper) { fx.GroundRing(batter.Position, BaseballFx.Fire, 2.4f, .7f); nextAura = BaseballHudArt.Now + .35f; }
                    else if (pitchReady) { fx.GroundRing(pitcher.Position, BaseballFx.TrailColour(new BaseballPitch.Thrown { type = (int)(HumanPitching ? Selected : (PitchType)pendingPitch.Value.type), super = true }), 2.4f, .7f); nextAura = BaseballHudArt.Now + .35f; }
                }
            }
        }

        float nextAura;

        void SetReady(float k)
        {
            for (int f = 2; f < 9; f++) { var h = Fielder(f); if (h) { h.Ready = k; h.LookAt = ball.transform.position; } }
        }

        /// The catcher sets up on the target (only on a TV that may see it: a pitcher's own screen, the computer's pitch).
        Vector3 CatcherTarget()
        {
            if (HumanPitching) return new Vector3(Aim.x, Aim.y, -.35f);
            if (pendingPitch.HasValue) return new Vector3(pendingPitch.Value.tx, pendingPitch.Value.ty, -.35f);
            return new Vector3(0, .75f, -.35f);
        }

        // ---------------------------------------------------------------- the catcher's toss back to the mound
        float returnThrow = -1;
        /// The last pitch ended in the catcher's mitt (a take or a miss).
        bool mittHasBall;
        /// After a pitch the ball sits in the mitt; at the next set the catcher lobs it back to the pitcher (0.55 s).
        void ReturnThrow(BaseballHero pitcher, BaseballHero catcher)
        {
            if (!pitcher || !catcher) return;
            if (holder == catcher && returnThrow < 0) { returnThrow = 0; }
            if (returnThrow < 0) return;
            returnThrow += Time.deltaTime;
            const float wind = .25f, fly = .55f;
            if (returnThrow < wind) { catcher.Throwing = returnThrow / wind * .7f; return; }
            if (holder == catcher) HoldBall(null);
            catcher.Throwing = -1;
            float k = Mathf.Clamp01((returnThrow - wind) / fly);
            var a = catcher.Position + new Vector3(0, 1.2f, .3f); var b = Diamond.Rubber + new Vector3(.2f, 1.3f, -.6f);
            ball.transform.position = Vector3.Lerp(a, b, k) + Vector3.up * (2.2f * k * (1 - k));
            if (pitcher) pitcher.GloveAt = k > .6f ? ball.transform.position : (Vector3?)null;
            if (k >= 1) { HoldBall(pitcher); returnThrow = -1; if (pitcher) pitcher.GloveAt = null; }
        }

        /// The pitch in flight. While a swing is on its way the ball waits at the contact point (the swing is only known once it has
        /// peaked, a beat after the TV showed it), so the bat always meets it there. A super pitch's weave and hang are drawn on top.
        Vector3 PitchBall(float t, double now)
        {
            if (pitchPath.Count == 0) return ball.transform.position;
            bool waiting = !swingResolved && (swingStarted || motion.Busy || (RemoteBats && t > arrival.Contact.T));
            float contactT = arrival.Contact.T;
            if (waiting && t >= contactT && t < contactT + .45f) return arrival.Contact.P;
            float tt = BaseballPitch.SuperWarp(LastPitch, t, contactT);
            int i = pitchTimes.BinarySearch(tt);
            if (i < 0) i = ~i;
            if (i <= 0) return pitchPath[0];
            if (i >= pitchPath.Count) { trail.emitting = false; return pitchPath[pitchPath.Count - 1]; }
            float k = Mathf.InverseLerp(pitchTimes[i - 1], pitchTimes[i], tt);
            if (i == pitchPath.Count - 1 && k >= .99f && !mittPopped) { mittPopped = true; sound?.Mitt(LastPitch.mph); }
            var p = Vector3.Lerp(pitchPath[i - 1], pitchPath[i], k) + BaseballPitch.SuperOffset(LastPitch, t, contactT);
            // out of the pitcher's hand (the flight's release point is a fixed spot: the hand meets it over the first tenth of a second)
            return t < .1f ? Vector3.Lerp(releaseFrom, p, Mathf.SmoothStep(0, 1, t / .1f)) : p;
        }
        bool mittPopped; Vector3 releaseFrom;

        // ---------------------------------------------------------------- the play, frame by frame
        bool batDropped; float batFlip = -1; Vector3 batFlipFrom; Quaternion batFlipRot;
        /// The batter finishes the swing (the follow-through), then lets the bat go where he stood and runs; a home run gets the flip.
        void BatterAfterContact(float t)
        {
            var bh = Batter;
            if (batFlip >= 0)
            {
                // the bat flip: up end over end, down beside the box
                batFlip += Time.deltaTime;
                float k = Mathf.Clamp01(batFlip / .9f);
                var land = BatterBox + new Vector3(-.9f, .04f, -.8f);
                bat.transform.position = Vector3.Lerp(batFlipFrom, land, k) + Vector3.up * (3.2f * k * (1 - k));
                bat.transform.rotation = k < 1 ? Quaternion.AngleAxis(720 * k, Vector3.right) * batFlipRot : Quaternion.Euler(0, 70, 88);
            }
            if (!bh || batDropped) return;
            const float through = .42f;
            if (t < through) { bh.Mode = BaseballHero.Move.Batter; bh.Swing = Mathf.Lerp(.5f, 1f, t / through); bh.Bat = bat; return; }
            batDropped = true;
            bh.Mode = BaseballHero.Move.Free; bh.Bat = null;
            if (LastPlay.HomeRun) { batFlip = 0; batFlipFrom = bat.transform.position; batFlipRot = bat.transform.rotation; }
            else bat.transform.SetPositionAndRotation(BatterBox + new Vector3(.6f, .04f, -.3f), Quaternion.Euler(0, 70, 88));
        }

        /// Where a timed run is at `k` (0..1 of its time): a quick first step up to speed and a settle at the end, still arriving on
        /// time; `rate` is the speed against an even run of the same length.
        /// A runner's spot `k` (0..1) along the leg a -> b: straight, except within RoundR of a base he runs through (fromBase or
        /// the base after b, -1 none), where the path is a curve through the bag that bows outside the turn. `dir`: the way he runs.
        static Vector3 RoundTheBag(Vector3 a, Vector3 b, float k, int prevFrom, int nextTo, out Vector3 dir)
        {
            const float RoundR = 2.6f;
            float len = Mathf.Max(.01f, (b - a).magnitude); var d = (b - a) / len; float at = k * len;
            dir = d;
            Vector3 Corner(Vector3 p0, Vector3 bag, Vector3 p2, float u, out Vector3 tangent)
            {
                var p1 = 2 * bag - .5f * (p0 + p2);
                tangent = 2 * (1 - u) * (p1 - p0) + 2 * u * (p2 - p1);
                return (1 - u) * (1 - u) * p0 + 2 * u * (1 - u) * p1 + u * u * p2;
            }
            if (nextTo >= 0 && at > len - RoundR)
            {
                var next = Diamond.Base(nextTo); var dOut = (next - b).normalized;
                float u = .5f * (at - (len - RoundR)) / RoundR;
                var pos = Corner(b - d * RoundR, b, b + dOut * RoundR, u, out var tan);
                if (tan.sqrMagnitude > 1e-4f) dir = tan;
                return pos;
            }
            if (prevFrom >= 0 && at < RoundR)
            {
                var prev = Diamond.Base(prevFrom); var dIn = (a - prev).normalized;
                float u = .5f + .5f * at / RoundR;
                var pos = Corner(a - dIn * RoundR, a, a + d * RoundR, u, out var tan);
                if (tan.sqrMagnitude > 1e-4f) dir = tan;
                return pos;
            }
            return a + d * at;
        }

        static float Ease(float k, float accel, float decel, out float rate)
        {
            k = Mathf.Clamp01(k);
            float v = 1 / (1 - accel / 2 - decel / 2);
            if (accel > 0 && k < accel) { rate = v * k / accel; return v * k * k / (2 * accel); }
            if (decel > 0 && k > 1 - decel) { rate = v * (1 - k) / decel; return 1 - v * (1 - k) * (1 - k) / (2 * decel); }
            rate = v; return v * (accel / 2 + (k - accel));
        }

        Vector3 PlayFrame(float t)
        {
            var p = LastPlay;
            BatterAfterContact(t);
            Vector3 ballAt;
            // the ball: its flight until fielded, then the throws
            float until = p.FieldedIndex >= 0 ? p.FieldT : float.MaxValue;
            if (t <= until || p.Throws.Count == 0 && p.FieldedIndex < 0)
            {
                ballAt = SamplePath(p, Mathf.Min(t, until));
                if (p.HomeRun && t > p.Path[p.Path.Count - 1].T) ball.SetActive(false);
                if (holder) HoldBall(null);
                if (LastHit.power == 2 && fx && t < until && Time.frameCount % 2 == 0) fx.Ember(ballAt, BaseballFx.Fire);
            }
            else
            {
                ballAt = p.FieldAt;
                BaseballPlay.Throw? current = null; int last = -1;
                for (int i = 0; i < p.Throws.Count; i++) { var th = p.Throws[i]; if (t >= th.Start && t <= th.End) current = th; if (t > th.End) last = i; }
                if (current.HasValue)
                {
                    var th = current.Value; float k = Mathf.InverseLerp(th.Start, th.End, t);
                    float arc = Mathf.Min(6, (th.B - th.A).magnitude * .06f);
                    ballAt = Vector3.Lerp(th.A, th.B, k) + Vector3.up * (4 * arc * k * (1 - k));
                    if (holder) HoldBall(null);
                }
                else
                {
                    var who = last >= 0 ? Fielder(p.Throws[last].To) : Fielder(p.Fielder);
                    if (holder != who) HoldBall(who);
                    ballAt = ball.transform.position;
                }
            }
            // the fielders
            for (int f = 0; f < 9; f++)
            {
                var h = Fielder(f); if (!h) continue;
                h.LookAt = ballAt; h.Ready = .2f; h.GloveAt = null; h.Throwing = -1;
                if (f == 0) { h.Mode = BaseballHero.Move.Fielder; }
                BaseballPlay.Mover? mv = null;
                Vector3 scripted = BaseballPlay.Home[f];
                foreach (var m in p.Movers) if (m.Fielder == f && t >= m.Start - .01f) mv = m;
                if (mv.HasValue)
                {
                    var m = mv.Value; float dur = Mathf.Max(.05f, m.End - m.Start);
                    float k = Ease((t - m.Start) / dur, Mathf.Min(.4f, .4f / dur), Mathf.Min(.3f, .25f / dur), out float rate);
                    var at = Vector3.Lerp(m.From, m.To, k); scripted = at;
                    float speed = t < m.End ? (m.To - m.From).magnitude / dur * rate : 0;
                    h.Drive(at, speed > .3f ? BaseballHero.Yaw(m.To - m.From) : BaseballHero.Yaw(ballAt - at), speed);
                }
                // reaching for the ball as it arrives
                if (f == p.Fielder && t >= p.FieldT - .4f && t <= p.FieldT + .05f) h.GloveAt = ballAt;
                foreach (var th in p.Throws)
                {
                    if (th.To == f && t >= th.End - .35f && t <= th.End + .05f) h.GloveAt = ballAt;
                    // the thrower: wind and throw around the release
                    bool thrower = (holder == h) || (f == p.Fielder && th.Start - p.FieldT < .9f && t < th.Start + .3f && t > p.FieldT);
                    if (thrower && t >= th.Start - .35f && t <= th.Start + .3f) { h.Throwing = Mathf.InverseLerp(th.Start - .35f, th.Start + .3f, t); h.Face(BaseballHero.Yaw(th.B - h.Position)); }
                }
                ClutchMoves(h, f, t, ballAt);
                ChaseDrive(h, f, t, ballAt, scripted);
            }
            // the runners
            for (int r = 0; r < 4; r++)
            {
                int slot = runnerAtPlay[r]; var h = Hero(Rules.Batting, slot); if (!h) continue;
                if (r == 0 && !batDropped) continue;   // still swinging through
                BaseballPlay.RunnerLeg? leg = null, lastLeg = null;
                foreach (var l in p.Legs) if (l.Runner == r) { if (t >= l.Start && t <= l.End) leg = l; if (t > l.End) lastLeg = l; }
                if (leg.HasValue)
                {
                    var l = leg.Value; float dur = Mathf.Max(.1f, l.End - l.Start);
                    // up to speed out of the box (or off the bag), a settle into the last base of the run
                    bool fromRest = l.Start >= 0 && !p.Legs.Exists(o => o.Runner == r && Mathf.Abs(o.End - l.Start) < .02f);
                    bool toRest = !p.Legs.Exists(o => o.Runner == r && Mathf.Abs(o.Start - l.End) < .02f);
                    float k = Ease((t - l.Start) / dur, fromRest ? Mathf.Min(.35f, .45f / dur) : 0, toRest ? Mathf.Min(.2f, .3f / dur) : 0, out float rate);
                    var a = Diamond.Base(l.From % 4); var b = Diamond.Base(l.To % 4);
                    if (l.From == 0 && r == 0) a = BatterBox + new Vector3(.3f, 0, 0);
                    // (12-11 c, "movement better") rounding the bag: a runner going on swings out a step before the base and cuts
                    // back across it, instead of a right-angle turn on the spot
                    var at = RoundTheBag(a, b, k, fromRest || l.From == 0 ? -1 : (l.From + 3) % 4, toRest ? -1 : (l.To + 1) % 4, out var dir);
                    h.Drive(at, BaseballHero.Yaw(dir), (b - a).magnitude / dur * rate);
                    if (l.To == 4) Greet(h, t, l);
                }
                else if (lastLeg.HasValue)
                {
                    var l = lastLeg.Value;
                    var at = Diamond.Base(l.To % 4);
                    if (l.To == 4) PlateCall(l);
                    if (l.To == 4 && LastPlay.HomeRun) HomeGreeting(h);
                    else if (l.Out || l.To == 4)
                    {
                        // out, or the run is in: off toward the dugout
                        var dug = new Vector3(Rules.Batting == 0 ? -20 : 20, 0, 4);
                        if (!h.Arrived || (h.Position - at).sqrMagnitude < 1) h.RunTo(dug, 2.2f);
                        if ((h.Position - dug).sqrMagnitude < 4) h.gameObject.SetActive(false);
                    }
                    else h.Drive(at, BaseballHero.Yaw(Vector3.zero - at), 0);
                }
            }
            return ballAt;
        }

        static Vector3 SamplePath(BaseballPlay p, float t)
        {
            var path = p.Path; if (path.Count == 0) return Vector3.zero;
            if (t <= path[0].T) return path[0].P;
            int lo = 0, hi = path.Count - 1;
            if (t >= path[hi].T) return path[hi].P;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (path[mid].T <= t) lo = mid; else hi = mid; }
            return Vector3.Lerp(path[lo].P, path[hi].P, Mathf.InverseLerp(path[lo].T, path[hi].T, t));
        }

        // ---------------------------------------------------------------- the clutch catch, the plate, the welcome home
        /// The fielder going for a clutch chance. A leap: a crouch, up the wall with the glove over the top as the ball gets there,
        /// down. A dive: from where his run had him a third of a second before the ball, laid out flying so the glove meets it, a
        /// slide on the grass, then up (the root is moved here so the body travels with the dive and gets up where it lands: the
        /// play goes on from BaseballPlay.DiveRest).
        void ClutchMoves(BaseballHero h, int f, float t, Vector3 ballAt)
        {
            h.Dive = 0; h.DiveRise = 0; h.Lift = 0; h.LeapT = 0;
            var c = LastPlay.Clutch; if (!c.HasValue || c.Value.Fielder != f) return;
            var ch = c.Value;
            if (ch.Running) return;   // the player's running catch in the chase (BaseballGame.Chase): no dive, no leap
            if (ch.Throw) return;   // a throw chance: he fields it and throws as on any ground ball (the play's own throw)
            if (ch.Leap)
            {
                // a crouch (.2), in the air (.66, the peak as the ball gets there), the landing
                float k = (t - (ch.T - .55f)) / 1.0f;
                if (k <= 0 || k >= 1) return;
                h.LeapT = k;
                float air = (k - .2f) / .66f;
                // (12-11, the wall climb) a ball well over the wall: he goes up the padding for it, as high as it needs
                float climb = Mathf.Clamp(ch.At.y - Diamond.WallHeight + .45f, 1.05f, 3.9f);
                h.Lift = air > 0 && air < 1 ? Mathf.Sin(air * Mathf.PI) * climb : 0;
                h.Drive(new Vector3(h.Position.x, 0, h.Position.z), BaseballHero.Yaw(new Vector3(ch.At.x, 0, ch.At.z) - new Vector3(h.Position.x, 0, h.Position.z)), 0);
                if (k > .2f && k < .8f) h.GloveAt = new Vector3(ch.At.x, Mathf.Max(ch.At.y, Diamond.WallHeight + .3f), ch.At.z);
                return;
            }
            float t0 = ch.T - .32f;
            if (t < t0) return;
            bool caught = LastPlay.Robbed;
            if (!diveFromSet) { diveFromSet = true; diveFrom = new Vector3(h.Position.x, 0, h.Position.z); }
            var at = new Vector3(ch.At.x, 0, ch.At.z);
            var dir = at - diveFrom; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : h.transform.forward;
            var land = at - dir * BaseballPlay.DiveGloveReach;
            var rest = land + dir * BaseballPlay.DiveSlide;
            // flying until the catch, the slide over a quarter second, then down a beat (longer with the ball to show) and up (the
            // captured get-up: push, hips back over the knees, a foot under, up; DiveRecover in all when it missed)
            float down = caught ? .35f : .25f, rise = (t - ch.T - down) / (BaseballPlay.DiveRecover - .25f);
            if (!caught && t >= ch.T + BaseballPlay.DiveRecover) return;   // up and running on (the play's own mover from DiveRest)
            Vector3 root = t < ch.T ? Vector3.Lerp(diveFrom, land, (t - t0) / .32f)
                : Vector3.Lerp(land, rest, 1 - (1 - Mathf.Clamp01((t - ch.T) / .25f)) * (1 - Mathf.Clamp01((t - ch.T) / .25f)));
            float speed = t < ch.T ? (land - diveFrom).magnitude / .32f : 0;
            h.Drive(root, BaseballHero.Yaw(dir), speed);
            if (rise >= 1) return;   // (caught: stays where he got up, the ball in hand)
            h.Dive = Mathf.Clamp01((t - t0) / .32f);
            h.DiveRise = Mathf.Clamp01(rise);
            if (t < ch.T + .05f) h.GloveAt = ballAt;
            if (t >= ch.T && !diveDust) { diveDust = true; fx?.Dust(rest + dir * 1.2f, Diamond.Dirt(ch.At.x, ch.At.z) ? new Color(.7f, .5f, .32f) : new Color(.35f, .58f, .28f)); }
        }
        Vector3 diveFrom; bool diveFromSet;
        bool diveDust;

        /// A run comes home: the umpire calls it when the throw beat (or nearly beat) the runner to the plate.
        void PlateCall(in BaseballPlay.RunnerLeg l)
        {
            if (homeCalled || !ump) return;
            foreach (var th in LastPlay.Throws)
                if (th.To == 1 && Mathf.Abs(th.End - l.End) < .6f) { homeCalled = true; ump.Signal = l.Out ? "out" : "safe"; ump.SignalT = 0; return; }
        }
        bool homeCalled;

        /// A home run's trot ends in a welcome: teammates out of the dugout at the plate.
        void Greet(BaseballHero runner, float t, in BaseballPlay.RunnerLeg l)
        {
            if (!LastPlay.HomeRun || greeters.Count > 0 || t < l.Start + (l.End - l.Start) * .3f) return;
            int team = Rules.Batting;
            for (int i = 0, n = 0; i < 9 && n < 3; i++)
            {
                bool busy = false; for (int r = 0; r < 4; r++) if (runnerAtPlay[r] == i) busy = true;
                var h = heroes[team, i]; if (!h || busy) continue;
                h.gameObject.SetActive(true); h.Mode = BaseballHero.Move.Free; h.Bat = null; h.Glove.SetActive(false);
                var spot = new Vector3(-1.8f + n * 1.6f, 0, -2.4f - (n % 2) * .6f);
                h.Place(spot + new Vector3(team == 0 ? -4.5f : 4.5f, 0, -2.5f), 0); h.RunTo(spot, 4.5f, BaseballHero.Yaw(Diamond.Base(3) - spot));
                greeters.Add(h); n++;
            }
        }

        void HomeGreeting(BaseballHero runner)
        {
            if (!LastPlay.HomeRun || greeters.Count == 0 || runner.Anim == null || runner.Anim.ActionActive) return;
            if (greeterCheered) return;
            greeterCheered = true;
            runner.Emote("EmoteJumpJoy");
            foreach (var g in greeters) g.Emote("EmoteFistPump");
        }
        bool greeterCheered;

        // ---------------------------------------------------------------- the end: the winners mob the mound
        bool celebrating;
        void OnGameOver()
        {
            int w = Rules.Winner;
            sound?.Crowd(1f);
            celebrating = true; celebrateNext = 0;
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 9; i++)
                {
                    var h = heroes[t, i]; if (!h) continue;
                    h.Bat = null; h.Throwing = -1; h.GloveAt = null; h.HoldsBall = false; h.Dive = 0; h.DiveRise = 0; h.Lift = 0; h.LeapT = 0; h.Mode = BaseballHero.Move.Free;
                    if (t == w)
                    {
                        // into a huddle round the mound
                        bool was = h.gameObject.activeSelf;
                        h.gameObject.SetActive(true);
                        float a = i * 40 * Mathf.Deg2Rad;
                        var spot = Diamond.Rubber + new Vector3(Mathf.Sin(a) * (1.6f + (i % 3) * .7f), 0, Mathf.Cos(a) * (1.6f + (i % 3) * .7f) - .6f);
                        if (!was || (h.Position - spot).sqrMagnitude > 3600) h.Place(new Vector3(spot.x, 0, spot.z) + new Vector3(spot.x - Diamond.Rubber.x, 0, spot.z - Diamond.Rubber.z).normalized * 12, 0);
                        h.RunTo(new Vector3(spot.x, 0, spot.z), 6.5f, BaseballHero.Yaw(Diamond.Rubber - spot));
                    }
                    else if (h.gameObject.activeSelf) h.Emote(i % 2 == 0 ? "EmoteDefeat" : "EmoteSlump");
                }
            bat.SetActive(false);
        }
        float celebrateNext;

        void Celebrate()
        {
            if (!celebrating) return;
            int w = Rules.Winner; if (w < 0) return;
            celebrateNext -= Time.deltaTime;
            for (int i = 0; i < 9; i++)
            {
                var h = heroes[w, i]; if (!h || !h.Arrived || h.Anim == null) continue;
                if (!h.Anim.ActionActive) h.Emote((i + Time.frameCount / 90) % 3 == 0 ? "EmoteVictory" : "EmoteJumpJoy");
            }
            if (celebrateNext <= 0)
            {
                celebrateNext = .8f;
                fx?.Confetti(Diamond.Rubber + Vector3.up * 3, 26);
                fx?.Firework(new Vector3(Random.Range(-40f, 40f), Random.Range(32f, 46f), 140), Time.frameCount);
            }
        }

        void UpdateScoreboard()
        {
            var sb = new System.Text.StringBuilder();
            for (int t = 0; t < 2; t++)
            {
                sb.Append(TeamShort[t]).Append("  ");
                for (int i = 0; i < Mathf.Max(Rules.Innings, Rules.Line[t].Count); i++) sb.Append(i < Rules.Line[t].Count ? Rules.Line[t][i].ToString() : " ").Append(' ');
                sb.Append("  ").Append(Rules.Runs[t]).Append(t == 0 ? "\n" : "");
            }
            park.Scoreboard.text = sb.ToString();
            park.ScoreboardInning.text = $"{(Rules.Top ? "TOP" : "BOT")} {Rules.Inning}   B {Rules.BallsCount}  S {Rules.StrikesCount}  O {Rules.Outs}";
        }

        /// What the HUD needs.
        public bool PitchMenuShown => HumanPitching && !TwoPeopleOneTv && (Flow == Phase.PrePitch || Flow == Phase.Windup);
        public float MeterNow => Flow == Phase.Windup && windupAt >= 0 ? (float)(Clock() - windupAt) : Flow == Phase.Pitch && throwPeak >= 0 ? (float)(throwPeak - windupAt) : -1;
        public float MeterEffort => throwEffort;
        public bool MeterThrown => thrown;
        /// Motion pitching: the phone's arm speed right now against a full throw, and the pitcher set at the top waiting for the throw.
        public float ArmSpeed => motion.Rate / BaseballMotion.FullThrow;
        public bool SetAtTop => cockedSince >= 0 && !thrown && Flow == Phase.Windup;
        public Vector3 Target => new Vector3(Aim.x, Aim.y, Diamond.JudgeZ);
        public bool ShowsTarget => HumanPitching && !TwoPeopleOneTv && Flow != Phase.Play;
        public bool BatterView => (!HumanPitching || TwoPeopleOneTv) && Flow != Phase.Play;
        /// The clutch chance's fielder on the TV picture (for the HUD's ring).
        public Vector3? ClutchSpot => LastPlay != null && LastPlay.Clutch.HasValue && Flow == Phase.Play ? LastPlay.Clutch.Value.At : (Vector3?)null;
    }
}
