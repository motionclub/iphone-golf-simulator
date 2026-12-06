using System.Collections;
using GolfArcade.Game;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Tennis
{
    /// Singles match. Ball simulation runs at a fixed 120 Hz; players are posed once per
    /// rendered frame, or every step while a swing could meet the ball.
    public sealed partial class TennisGame : MonoBehaviour
    {
        public bool FemalePlayer;
        public bool ManualSimulation;
        public bool NativeControlled;
        /// Benchmark mode: the player swings for themselves so a device run can be timed
        /// without anyone holding the phone.
        public bool AutoPlay;
        public bool Initialized { get; private set; }
        string[] equippedEmotes = TennisEmotes.Normalize(null);
        bool playerWonPoint, pointEmoteChosen;
        HeroTennisDriver.Clip? pendingPointEmote;
        public void EquipEmotes(string[] ids) { equippedEmotes = TennisEmotes.Normalize(ids); }
        /// The player's first equipped emote: their intro unless they pick another on the phone.
        public HeroTennisDriver.Clip? EquippedIntroClip => TennisEmotes.TryClip(equippedEmotes[0], out var clip) ? clip : null;
        /// Versus, while the intro can be skipped: one ask from either phone is enough.
        public (int voted, int needed, bool mine) SkipVotes => presentation && !ManualSimulation && !AutoPlay ? presentation.SkipVotes : (0, 0, false);
        /// For the phone's skip button: "" when there is nothing to skip (the swoop into play), else "voted|needed|mine"
        /// (always "0|1|0": one ask skips, alone or in versus).
        public string IntroSkipState {
            get {
                if (!IntroPlaying || !presentation.Skippable || (PresentationPolicy.Multiplayer && !Versus)) return "";
                var v = SkipVotes; return v.needed > 0 ? $"{v.voted}|{v.needed}|{(v.mine ? 1 : 0)}" : "0|1|0";
            }
        }
        public string EmoteWindow {
            get {
                if (GolfArcade.Multiplayer.SportsMultiplayer.Active && !Versus) return GolfArcade.Multiplayer.SportsMultiplayer.Instance.EmoteWindow;
                if (IntroPlaying && presentation.CanChooseEmote) return "intro";
                return Flow == Phase.PointOver && playerWonPoint && !pointEmoteChosen && !Drill ? "point" : "";
            }
        }
        public bool RequestEquippedEmote(int slot) {
            if (slot < 0 || slot >= equippedEmotes.Length || EmoteWindow.Length == 0) return false;
            if (!TennisEmotes.TryClip(equippedEmotes[slot], out var clip)) return false;
            // (four-phone doubles: your own hero celebrates, even when your teammate's won the point)
            var hero = TeamsLink ? OwnHero : Player;
            var driver = hero ? hero.GetComponentInChildren<HeroTennisDriver>() : null;
            if (!driver || !driver.HasEmote(clip)) return false;
            if (IntroPlaying) { bool chosen = presentation.ChooseEmote(clip); if (chosen && Versus) VersusSend(new VersusMessage { k = "emote", clip = (int)clip }, true, hero); return chosen; }
            pointEmoteChosen = true;
            if (Versus) VersusSend(new VersusMessage { k = "emote", clip = (int)clip }, true, hero);
            if (!driver.PlayEmote(clip)) pendingPointEmote = clip;
            HoldNextPoint((driver.EmoteDuration(clip) + .6f) * GameSpeed);
            replayDue = -1; if (replay) replay.Stop();
            return true;
        }
        public Camera GameplayCamera { get; private set; }
        public void Refeed() { resetTimer=0; BeginPoint(); }
        /// EMOTES: a taunt longer than the between-points beat keeps the next serve waiting until it has played out. The request (game seconds) is kept until the point-over timer exists, then the timer is
        /// raised to it once (it only ever grows; a match result or a live point is never touched).
        float tauntHold;
        public void HoldNextPoint(float seconds) { tauntHold = Mathf.Max(tauntHold, seconds); ApplyTauntHold(); }
        void ApplyTauntHold() { tauntHold = 0; } // Emotes share the existing beat; they never delay the next serve.
        /// Point flow. A point always starts from a serve, as in real tennis.
        public enum Phase { PlayerServeHold, PlayerServeToss, OpponentServe, Rally, PointOver, MatchOver }
        public Phase Flow { get; private set; }
        public bool Serving => Flow == Phase.PlayerServeHold || Flow == Phase.PlayerServeToss || Flow == Phase.OpponentServe;
        /// A field, not an auto-property: TennisMatch is a struct, and `Match.AwardPoint()` on a
        /// property scores a temporary copy -- the scoreboard never moved off 0-0.
        TennisMatch match = TennisMatch.New();
        public TennisMatch Match => match;
        /// True once one fault has been served in this point.
        public bool SecondServe { get; private set; }
        /// The server's feet are planted until the ball is struck.
        public bool ServeLocked => Flow == Phase.PlayerServeHold || Flow == Phase.PlayerServeToss;
        float serveTimer, phaseTimer;
        Vector3 tossOrigin;
        float bounceRestitution=TennisFlight.Restitution;
        public TennisActor Player { get; private set; }
        public TennisActor Opponent { get; private set; }
        public Vector3 BallPosition { get; private set; }
        public Vector3 BallVelocity { get; private set; }
        /// -1 heavy slice ... +1 heavy topspin. Changes flight and bounce, not just the clip.
        public float BallSpin { get; private set; }
        public float Stamina { get; private set; } = 1;
        public float LateralSpeed { get; private set; }
        public TennisHit LastHit { get; private set; }
        /// Latest contact, surfaced for the hitmarker and the impact map.
        public Timing LastGrade { get; private set; }
        public Vector2 LastFaceOffset { get; private set; }
        /// How late the last hit was swung, real seconds (negative: early).
        public static float LastLateness { get; private set; }
        public bool LastWasSupercharged { get; private set; }
        /// Consecutive well-struck balls. Three in a row supercharges the third.
        public int Streak { get; private set; }
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        /// Shots in the current rally, both players.
        public int RallyShots { get; private set; }
        public int LongestRally { get; private set; }
        public string Feedback { get; private set; } = "Find your position. Time the swing.";
        public float MoveInput, AimInput;
        public float AimDepth = .75f;
        public bool ScoreOnlyText => PlayMode != Mode.Tutorial && !AimPractice;
        bool lastRivalLob, serveOnsetPending;
        float serveOnsetAt;
        public void SetShotAim(float across, float depth) { AimInput = Mathf.Clamp(across, -1, 1); AimDepth = Mathf.Clamp01(depth); }
        Vector2 lockedShotAim; bool shotAimLocked;
        void LockShotAim() { lockedShotAim = new Vector2(AimInput, AimDepth); shotAimLocked = true; }
        public Vector3 ShotAimTarget => TennisRules.PlacementTarget(shotAimLocked ? lockedShotAim.x : AimInput, shotAimLocked ? lockedShotAim.y : AimDepth);
        /// Rally shots go where the swing points (the racket face, the touch pad, the arrow keys, or
        /// self-play's pick) and the swing's timing sets the pace and depth (TennisRules.SwingPlacement).
        /// Explicit aim practice keeps its own lesson targets.
        public bool SwingAims => !AimPractice;
        /// How far the assist wants to shift the player, in court metres, and where the ball
        /// is predicted to arrive. Exposed for the motion servo, the HUD and tests.
        public float AssistOffset { get; private set; }
        public float PredictedInterceptX { get; private set; } = -100;
        public bool Sprint;
        public bool ReplayPlaying => replay && replay.Playing;
        Transform ball, ballSpinner;
        /// The drawn ball (HeroTossHold seats it on the tossing palm while it is held; the game keeps BallPosition).
        public Transform BallView => ball;
        /// True while `server` still has the ball in its serve routine (bounces and wind-up), before the toss.
        public bool ServeBallHeld(TennisActor server) => server == Player ? Flow == Phase.PlayerServeHold : server == Opponent && Flow == Phase.OpponentServe && serveTimer < TennisRules.ServeTossDelay;
        TrailRenderer ballTrail;
        /// Squash on a bounce or a hit, decaying over a few frames.
        float squash; Vector3 squashAxis = Vector3.up;
        Renderer ballRenderer;
        LineRenderer aimRing;   // (12-03: the predicted-landing ring is gone from the game for good)
        Vector3 previousBall, renderedBall;
        Text status, banner;
        Image flash;
        TennisHud hud;
        float shownFlash;
        float accumulator, resetTimer, charge;
        float pointBeatDuration, pointBeatElapsed, pointSkipAfter; int pointBeatSequence;
        string pointSeenKey, pointBeatName;
        GolfArcade.Game.PresentationCut pointPresentationCut;
        public bool PresentationResultsReady => Flow==Phase.MatchOver && pointBeatElapsed>=pointBeatDuration;
        TennisHitMap hitMap;
        TennisFx fx;
        TennisSounds sounds;
        TennisAudioDirector audio;
        TennisReplay replay;
        TennisResortCrowd crowd;
        TennisUmpire umpire;
        TennisStandsCrowd stands;
        TennisCoach coach;
        UnityEngine.Rendering.Volume post;
        int bounces;
        float predictedOpponentX;
        /// Seconds since the ball was last struck: the opponent reads each shot a beat late.
        float sinceStrike;
        /// Why the opponent missed the ball that ended the point, for the call ("STRETCHED WIDE").
        string opponentMissReason;
        bool incoming = true, consumedStroke;
        /// Only a serve has to land in the diagonal service box. Once the ball has been
        /// struck in a rally it may land anywhere in the singles court, so this must be an
        /// explicit flag: inferring it from `incoming`/`bounces` judged every groundstroke
        /// by serve rules and faulted any normal deep shot.
        bool serveInFlight;
        bool serveFromNearSide;
        /// A struck serve waits for the racket to actually reach the ball in the animation,
        /// so the ball never leaves before it has been hit.
        bool serveLaunchPending; TennisRules.ServeJudgement pendingServe; float pendingServePower;
        /// A fault is shown -- the ball flies into the net or long -- before the next serve.
        float faultDelay;
        /// How hard the opponent plays: 0 club player, 1 very hard.
        public float OpponentDifficulty
        {
            get => opponentDifficulty;
            set { opponentDifficulty = value; if (!rivalProfile) Profile = OpponentProfile.FromDifficulty(value); }
        }
        float opponentDifficulty = TennisOpponent.DefaultDifficulty;
        /// How the opponent plays: movement, consistency, shot choice and serve. A campaign
        /// rival brings its own; otherwise the difficulty slider picks a rung on the ladder.
        public OpponentProfile Profile = OpponentProfile.FromDifficulty(TennisOpponent.DefaultDifficulty);
        bool rivalProfile;
        /// The match format: sets to win and games per set (3 = the short first-to-three set).
        public int MatchSets = 1, MatchGames = TennisMatch.GamesToWin;
        /// Where the player has been missing (0 forehand side, 1 backhand side), for rivals
        /// that hunt a weakness; and how fast the player is moving across the court.
        readonly int[] sideMisses = new int[2], sideBalls = new int[2];
        /// What the native menu launched. A campaign match ends on its results card and hands
        /// back to the phone; training loops without the broadcast intro.
        public enum Mode { Exhibition, Campaign, Training, Tutorial }
        public Mode PlayMode { get; private set; } = Mode.Exhibition;
        /// For the phone: a finished campaign match (won, "3–1"), the scoreline after every
        /// point, and where each of the player's hits met the strings.
        public static event System.Action<bool, string> MatchFinished;
        /// Fired once as a match completes, just before the final score: "key=value;..." stats the phone
        /// turns into XP (points, aces, winners, longest rally, timing, sets, games, duration).
        public static event System.Action<string> MatchStatsReady;
        int statAces, statWinners, statPointsWon, statPointsLost; float statStartedAt;
        void ResetMatchStats() { statAces = statWinners = statPointsWon = statPointsLost = 0; statStartedAt = Time.time; }
        string MatchStatsLine()
        {
            int perfect = coach ? coach.GradeCounts[(int)Timing.Perfect] : 0;
            int great = coach ? coach.GradeCounts[(int)Timing.Great] + coach.GradeCounts[(int)Timing.Excellent] : 0;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "won={0};pointsWon={1};pointsLost={2};aces={3};winners={4};longest={5};perfect={6};great={7};setsWon={8};setsLost={9};gamesWon={10};gamesLost={11};hits={12};seconds={13:0}",
                match.PlayerWonMatch ? 1 : 0, statPointsWon, statPointsLost, statAces, statWinners, LongestRally, perfect, great,
                match.PlayerSets, match.OpponentSets, match.PlayerGames, match.OpponentGames, Hits, Time.time - statStartedAt);
        }
        /// A ball's first bounce: (hit by the player, landed in, where, was a serve).
        public static event System.Action<bool, bool, Vector3, bool> Landed;
        /// Drills (the tutorial): no score and no reply from the opponent; a point that would
        /// have ended is reported here instead (point to the player?, why), and the court waits
        /// for the next Feed or serve.
        public bool Drill;
        public static event System.Action<bool, string> DrillPoint;
        /// The longest rally so far this session, for the phone's stats.
        public static event System.Action<int> RallyEnded;
        // Recorder boundaries include both serves of a point and the resulting score call.
        public static event System.Action RecordingPointStarted, RecordingPointEnded;
        public static event System.Action<string> ScoreChanged;
        /// The player's stroke ended without touching an incoming ball (visual hook only).
        public static event System.Action Whiffed;
        /// The ball went into the tape; true when the player hit it.
        public static event System.Action<bool> Netted;
        public static event System.Action<Vector2, Timing, bool> ContactMade;
        bool matchReported;
        readonly System.Random random = new(2701);
        Vector3 previousRacket;
        bool voidJudged;
        bool posePending;
        float replayDue = -1, pointsSinceReplay = 99;
        bool matchPoint;
        public string InputStatus = "Keyboard · A/D move · Shift sprint · hold/release Space · arrows aim";
        static readonly Color CourtDust = new(.55f, .62f, .48f);

        /// PLAN_MenuHub_WalkableWorld §5: a match loading behind the plaza builds over several frames (each step one frame) so the
        /// plaza on the TV never hitches. Off for every other launch: Start then runs to the end in its first frame, as before.
        public static bool SliceInit;
        /// 0..1 through the build (only advanced while SliceInit).
        public float InitProgress { get; private set; }
        IEnumerator Start()
        {
            if(!GolfArcade.Multiplayer.SportsMultiplayer.Active)GolfArcade.EnvironmentArt.DreamEnvironment.StartSession(UnityEngine.Random.Range(1,int.MaxValue));
            var arena = Resources.Load<GameObject>("Tennis/TropicalV3/TropicalTennisResort");
            if (!arena) throw new System.InvalidOperationException("Approved coastal tennis arena export is missing");
            if (!NativeSportsSession.Active) TennisQuality.Apply();
            GameObject environment;
            if (SliceInit) { var made = InstantiateAsync(arena); while (!made.isDone) yield return null; environment = made.Result[0]; }
            else environment = Instantiate(arena);
            environment.name = "Tropical tennis resort v3 — live arena";
            environment.transform.rotation=Quaternion.Euler(0,180,0);
            TennisLook.StyleArena(environment);
            if (SliceInit) { InitProgress = .2f; yield return null; }
            // The sky and crater courts keep the arena's court kit and swap the resort for their own world.
            var venue = TennisVenue.Current;
            if (venue == TennisVenueKind.Resort)
            {
                // The island the resort sits on (Higgsfield model fitted by prepare_island.py), in
                // the arena's own frame.
                var islandPrefab = Resources.Load<GameObject>("Tennis/Island/TennisIsland");
                GameObject islandGo = null;
                if (islandPrefab) { var island = Instantiate(islandPrefab); island.name = "Tropical island"; island.transform.rotation = environment.transform.rotation * islandPrefab.transform.rotation; TennisLook.StyleIsland(island); islandGo = island; }
                if (SliceInit) { var steps = TennisEnvironmentV4.ApplySteps(environment, islandGo); while (steps.MoveNext()) yield return null; }
                else TennisEnvironmentV4.Apply(environment, islandGo);   // Plan 2D postcard pass (world art only)
                crowd = gameObject.AddComponent<TennisResortCrowd>();
            }
            else if (SliceInit) { var steps = TennisVenueBuilder.BuildSteps(venue, environment); while (steps.MoveNext()) yield return null; }
            else TennisVenueBuilder.Build(venue, environment);
            if (SliceInit) { InitProgress = .35f; yield return null; }
            umpire = TennisUmpire.Spawn(environment.transform.parent);
            if (venue == TennisVenueKind.Resort) { stands = gameObject.AddComponent<TennisStandsCrowd>(); stands.Build(null); }
            if (SliceInit) { InitProgress = .45f; yield return null; }
            // (the character the app is about to ask for, when it has said: the court builds that hero once, instead of the standard
            // one first and the chosen one over it)
            if (LaunchFemale is bool chosen) { FemalePlayer = chosen; LaunchFemale = null; }
            Player = new GameObject("Player — permanent standard").AddComponent<TennisActor>();
            Player.transform.position = new Vector3(0, .035f, -11.2f);
            Player.Build(FemalePlayer, PlayerSkinFor(FemalePlayer), NativeSportsSession.Left, PlayerBody(FemalePlayer));
            playerBuiltFemale = FemalePlayer;
            if (SliceInit) { InitProgress = .5f; yield return null; }
            // (the rival the app is about to name, when it has: built here once, as ConfigureMatch would build them over the standard one)
            var launchRival = LaunchOpponent != null ? TennisRoster.Find(LaunchOpponent) : null; LaunchOpponent = null;
            Opponent = new GameObject(launchRival != null ? "Opponent — " + launchRival.Key : "Opponent — permanent standard").AddComponent<TennisActor>();
            Opponent.transform.SetPositionAndRotation(new Vector3(0, .035f, 11.2f), Quaternion.Euler(0,180,0));
            if (launchRival != null) { Opponent.Build(launchRival.Female, launchRival.Skin, false, launchRival.Key); if (launchRival.Boss) Opponent.RestingFace = TennisActor.Expression.Focus; }
            else Opponent.Build(!FemalePlayer, new Color(.52f,.31f,.18f), false);
            opponentBuiltAs = launchRival?.Key;
            Opponent.Motion = TennisActor.Style.Rival;
            if (SliceInit) { InitProgress = .58f; yield return null; }
            if (SliceInit) { TennisHeroSetup.AttachPlayer(this); InitProgress = .64f; yield return null; TennisHeroSetup.AttachRival(this, launchRival); }   // = Attach, one hero a frame
            else if (launchRival != null) { if (TennisHeroSetup.Enabled) { TennisHeroSetup.AttachPlayer(this); TennisHeroSetup.AttachRival(this, launchRival); } }
            else TennisHeroSetup.Attach(this);
            if (SliceInit) { InitProgress = .7f; yield return null; }
            BuildBall();
            aimRing=MakeLine("Shot aim target",new Color(1,.85f,.1f),.06f);
            var camera = Camera.main;
            if (!camera) { camera = new GameObject("Tennis gameplay camera").AddComponent<Camera>(); camera.tag = "MainCamera"; camera.gameObject.AddComponent<AudioListener>(); }
            GameplayCamera=camera;
            camera.fieldOfView = 56; camera.nearClipPlane = .08f; camera.farClipPlane = TennisVenue.FarClip;
            camera.backgroundColor = new Color(.49f,.73f,.88f); camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowMSAA = true;
            camera.allowHDR = TennisQuality.Current != TennisQuality.Tier.Low;
            post = TennisLook.SetupPost(camera);
            var light = new GameObject("Resort sun").AddComponent<Light>(); light.type = LightType.Directional;
            TennisLook.LightScene(light);
            if (venue != TennisVenueKind.Resort) TennisVenueBuilder.Light(venue, light, camera);
            TennisRealism.Attach(gameObject, environment, light, camera);   // map-polish 11-24: real court, net, sky, venue (TENNIS_REAL=0 off)
            { var s = TennisLook.AddContactShadow(Player.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Player.transform; }
            { var s = TennisLook.AddContactShadow(Opponent.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Opponent.transform; }
            { var s = TennisLook.AddContactShadow(ball, .22f, .65f); s.FadeHeight = 12f; s.MinimumFade = .28f; s.Surface = Player.transform; s.OnlyOverDeck = true; }
            fx = new GameObject("Tennis effects").AddComponent<TennisFx>(); fx.transform.SetParent(transform); fx.Build();
            gameObject.AddComponent<TennisContactPresentation>().game = this;
            if (SliceInit) { InitProgress = .8f; yield return null; }
            juice = gameObject.AddComponent<TennisJuice>();
            HookActorFx(Player); HookActorFx(Opponent);
            sounds = TennisSounds.Create(transform); sounds.Female = FemalePlayer;
            audio = TennisAudioDirector.Create(this);
            replay = gameObject.AddComponent<TennisReplay>();
            replay.Build(new[] { Player.transform, Opponent.transform }, ball, camera, OnReplayPose);
            if (SliceInit) { InitProgress = .88f; yield return null; }
            BuildHud(); gameObject.AddComponent<TennisPhoneInput>();
            tossMeter = TennisTossMeter.Create(transform);
            presentation = gameObject.AddComponent<TennisPresentation>();
            presentation.Build(this, hud, umpire);
            if (SliceInit) { InitProgress = .94f; yield return null; }
            gameObject.AddComponent<SportsVisualTelemetry>();
            TennisWarmup.Run(camera, fx);
            BeginPoint(); UpdateCamera(true);
            InitProgress = 1;
            Initialized=true;
        }

        void HookActorFx(TennisActor actor)
        {
            bool isPlayer = actor == Player;
            actor.FootPlanted = (at, speed) => { if (Flow == Phase.Rally) fx.Footstep(at, Mathf.Abs(speed)); if (audio) audio.OnFootstep(speed, isPlayer); };
            actor.DiveLanded = at => fx.Slide(at);
        }

        void BuildBall()
        {
            // A root that follows the flight and a child that spins, so topspin and slice are
            // visible on the ball itself.
            ball = new GameObject("Tennis ball").transform;
            ball.localScale = Vector3.one * (TennisRules.BallRadius*2);
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere); sphere.name = "Tennis ball surface";
            Destroy(sphere.GetComponent<Collider>());
            ballSpinner = sphere.transform; ballSpinner.SetParent(ball, false);
            ballRenderer = sphere.GetComponent<Renderer>();
            ballRenderer.sharedMaterial = TennisLook.Lit(Color.white, BallTexture(), .12f);
            ballRenderer.sharedMaterial.name = "Tennis ball felt";
            ballTrail = ball.gameObject.AddComponent<TrailRenderer>(); ballTrail.time = .2f; ballTrail.startWidth = .12f; ballTrail.endWidth = .0f;
            ballTrail.minVertexDistance = .04f;
            var glow = Resources.Load<Shader>("Tennis/Shaders/TennisFxAdditive");
            ballTrail.sharedMaterial = new Material(glow ? glow : Shader.Find("Sprites/Default")) { name = "Ball trail", mainTexture = TennisLook.Falloff };
            ballTrail.textureMode = LineTextureMode.Stretch;
            ballTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// Felt with the two curved seams, generated so spin reads without an imported asset.
        static Texture2D BallTexture()
        {
            const int w = 128, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "Tennis ball felt", wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w * Mathf.PI * 2, v = (y / (float)h - .5f) * Mathf.PI;
                    float seam = Mathf.Abs(v - .55f * Mathf.Sin(2 * u));
                    float grain = Mathf.PerlinNoise(x * .31f, y * .31f) * .08f;
                    bool line = seam < .07f;
                    pixels[y * w + x] = line ? new Color32(245, 245, 235, 255)
                        : (Color32)new Color(.80f + grain, .95f + grain * .5f, .18f + grain, 1);
                }
            texture.SetPixels32(pixels); texture.Apply(true, true);
            return texture;
        }

        // --- Swing input ------------------------------------------------------------------

        /// The phone has just started a stroke. The character starts it NOW, before the phone
        /// has confirmed a real swing, so the racket moves with the player's arm instead of
        /// a fifth of a second later. Confirmation (`RequestSwing`) or a write-off
        /// (`AbortSwing`) follows within a few samples.
        public void BeginSwing(float handSide, float lift, float strokeFacing, float inputAge = 0)
        {
            if (calibration != null) {
                timingOnsetAt = Time.unscaledTime - Mathf.Clamp(inputAge, 0, .25f) - TennisRules.ServeOnsetLatency;
                return; // The confirmed stroke will score this original sensor moment.
            }
            if (ControllerSetup) return;
            if (IntroPlaying) { presentation.Skip(); return; }
            if(Flow==Phase.MatchOver) { if(pointBeatElapsed>=1.5f) { pointBeatElapsed=pointBeatDuration; resetTimer=0; } return; }
            if (ReplayPlaying) { replay.Stop(); return; }   // a swing skips the replay
            if(Flow==Phase.PointOver && resetTimer>0 && resetTimer<1e5f) { if(pointBeatElapsed>=pointSkipAfter) resetTimer=0.001f; return; }
            // (four-phone doubles: your teammate's ball; you swing when yours is up, or, 12-04, when your own racket can reach it)
            if (MateLive && !DoublesClaim()) return;
            if (!Player || Player.Swinging || resetTimer > 0 || ReplayPlaying) return;
            ExperienceTrace.Begin("tennis", "onset", inputAge);
            if (Flow == Phase.PlayerServeToss && !serveCommitted)
            {
                // Start the visible serve on onset, as rally strokes do. Confirmation
                // gates the ball and score, never the player's animation.
                if (!serveOnsetPending) {
                    serveOnsetAt = phaseTimer - (TennisRules.ServeOnsetLatency + Mathf.Clamp(inputAge, 0, .25f) + Lag) * SpeedScale;
                    serveOnsetPending = true;
                    Player.Serve(.65f, true);
                    PlanPlayerServeContact();
                }
                return;
            }
            if (Flow != Phase.Rally || faultDelay > 0 || TrackingOverhead) return;
            StartRallySwing(.65f, handSide, lift, strokeFacing, true, inputAge);
        }

        // --- The controller serve (see TennisRules: "The controller serve") -------------
        /// Set by the phone: toss meter reading (1 = dead centre), aim across (T -1 .. wide +1)
        /// and depth (0 short .. 1 deep) in the target box, and a left/right nudge (-1..1)
        /// that walks the player along the baseline before a serve, either end.
        public float TossAccuracy { get; private set; } = 1;
        public Vector2 ServeAim { get; private set; } = new(0, .8f);
        public float ServeNudge;
        /// Where the player stands to serve and to receive; the nudge moves these.
        float serveX, receiveX;
        /// Seconds into the slow wind-up after TOSS (-1 while still bouncing the ball).
        float windup = -1;
        bool serveCommitted;
        /// How good the player's last serve was (1 = perfect): the opponent's reach and
        /// composure on the return shrink with it.
        float lastServeQuality;
        /// What the phone should show: "serve", "toss", "receive", "rally", "point".
        public static event System.Action<string> PhaseChanged;
        string reportedPhase = "";
        /// Keyboard, tests and self-play toss by themselves; a phone presses TOSS.
        bool AutoToss => !NativeControlled || AutoPlay;

        /// The toss meter under the server's feet (see TennisTossMeter).
        TennisTossMeter tossMeter;
        /// Phone tap to Unity: a frame or two of bridge and polling.
        const float TossInputDelay = .03f;

        /// TOSS pressed. A negative `accuracy` (the phone) is read off the meter under the
        /// player's feet as the player saw it, the TV's delay taken off; keyboard, tests and
        /// self-play pass their own.
        public bool ServeReady => Player && Flow == Phase.PlayerServeHold && windup < 0
            && Mathf.Abs(Player.transform.position.x - serveX) < .06f
            && Mathf.Abs(Player.transform.position.z + TennisRules.ServeDepth) < .06f;

        public void Toss(float accuracy = -1)
        {
            if (ControllerSetup) return;
            if (MateLive) return;   // (your teammate's serve, on their phone)
            if (!ServeReady) return;
            if (tossMeter && accuracy < 0) Learn(tossMeter.Lateness(TossInputDelay));
            float read = tossMeter ? tossMeter.Press(Lag + TossInputDelay) : 1;
            Player.GetComponentInChildren<HeroTennisDriver>()?.ResetForPoint();
            TossAccuracy = Mathf.Clamp01(accuracy < 0 ? read : accuracy); windup = 0;
            ExperienceTrace.Mark("tennis", "toss-accepted");
            if (hud) hud.ShowTossGrade(TossAccuracy);
        }

        public void SetServeAim(float across, float depth) => ServeAim = new Vector2(Mathf.Clamp(across, -1, 1), Mathf.Clamp01(depth));

        string PhoneState() => IntroPlaying ? "intro" : MateLive && ServeLocked ? "receive" : Flow switch
        {
            // The serve states say which court, so the phone can draw the right target box.
            Phase.PlayerServeHold => (windup < 0 ? "serve|" : "toss|") + (Match.DeuceCourt ? "deuce" : "ad"),
            Phase.PlayerServeToss => "toss|" + (Match.DeuceCourt ? "deuce" : "ad"),
            Phase.OpponentServe => "receive",
            Phase.Rally => "rally",
            Phase.MatchOver => "finished",
            _ => "point",
        };

        /// How old the picture on the TV is, measured on the phone (seconds, real time). The
        /// player swings at what they see, so without this a laggy TV makes every shot late.
        /// 0 means unmeasured. It seeds the lag the game then learns from play.
        public float DisplayLatency
        {
            get => lag.Prior;
            set
            {
                float before = lag.Prior; bool first = !lagPriorSet;
                lag.Prior = value; lagPriorSet = true;
                // A fresh camera measurement must not seed an older rhythm-derived estimate.
                if (first || Mathf.Abs(before - lag.Prior) >= .001f) lag.Reset();
            }
        }
        readonly TennisLagLearner lag = new();
        bool lagPriorSet;
        const string LagKey = "tennis.lag.learned.v1", LagPriorKey = "tennis.lag.prior.v1";
        /// Seconds (real) taken off every swing and toss press: the TV's delay as measured,
        /// corrected by how the player's timing actually runs (see TennisLagLearner).
        public float Lag => lag.Estimate;
        /// Play has corrected the lag from enough of the player's own swings for the app to keep it (TennisLagLearner.Trusted).
        public bool LagLearnedEnough => lag.Count >= TennisLagLearner.Trusted;
        /// Only a person on the phone teaches it: never self-play, the keyboard or tests. A camera measurement is the
        /// learner's prior (two votes), not a reason to stop learning: play refines it from toss presses and rally hits.
        void Learn(float rawLate) { if (NativeControlled && !AutoPlay && !NativeSportsSession.Touch) lag.Observe(rawLate); }
        void SaveLag()
        {
            if (lag.Count < 3) return;
            PlayerPrefs.SetFloat(LagKey, lag.Estimate); PlayerPrefs.SetFloat(LagPriorKey, lag.Prior);
        }
        // --- Timing check (see TennisBeatCalibration) ---------------------------------------
        TennisBeatCalibration calibration;
        int calibrationBeat = -1;
        float timingOnsetAt = -1;
        /// The timing check finished: the lag it measured (seconds), or -1 if it could not.
        public static event System.Action<float> TimingChecked;
        /// The timing check began: seconds until its countdown ends (the app draws the drill on the TV from this).
        public static event System.Action<float> TimingCheckStarted;
        /// A swing in the timing check counted for this beat.
        public static event System.Action<int> TimingCheckCounted;
        public bool CheckingTiming => calibration != null;

        /// Run the timing check now: play holds while a ball bounces on the TV to a beat and
        /// the player swings along with it.
        public bool ControllerSetup { get; private set; }
        /// Keep the court visible but hold point play while the phone scans and calibrates.
        public void SetControllerSetup(bool active) {
            if (ControllerSetup == active) return;
            ControllerSetup = active;
            CancelTimingCheck();
            if (active) { replayDue = -1; if (replay) replay.Stop(); if (presentation) presentation.Skip(); }
            if (hud) hud.MatchVisible = !active;
            // (a versus point starts from the two phones' ready handshake, never from a local refeed)
            if (!active && !Versus) Refeed();
        }

        public void StartTimingCheck()
        {
            if (!Player || ReplayPlaying) return;
            calibration = new TennisBeatCalibration(Time.unscaledTime, TennisBeatCalibration.Countdown, lagPriorSet ? lag.Prior : 0); calibrationBeat = -1;
            timingOnsetAt = -1;
            if (hud) hud.ShowTimingCheck(true);
            TimingCheckStarted?.Invoke(TennisBeatCalibration.Countdown);
        }

        public void CancelTimingCheck()
        {
            calibration = null;
            timingOnsetAt = -1;
            if (hud) hud.ShowTimingCheck(false);
        }

        void TickTimingCheck()
        {
            float now = Time.unscaledTime;
            float height = calibration.Height(now, out int beat);
            if (beat != calibrationBeat && beat >= 0) { calibrationBeat = beat; sounds.Bounce(.6f); }
            if (hud) hud.SetTimingCheck(height, beat, calibration.Scored, calibration.CountdownLeft(now));
            if (!calibration.Finished(now)) return;
            bool ok = calibration.TryResult(out float measured);
            calibration = null;
            // A consistent swing check is independent evidence. The flash probe can
            // misread reflections or a moving exposure; it must not override the player's
            // measured timing or turn an empty/failed check into a reported success.
            if (ok)
            {
                // The new baseline: learning in play refines it from here.
                lag.Prior = measured; lagPriorSet = true; lag.Reset();
                PlayerPrefs.SetFloat(LagKey, measured); PlayerPrefs.SetFloat(LagPriorKey, measured);
            }
            if (hud) hud.TimingCheckDone(ok);
            TimingChecked?.Invoke(ok ? measured : -1);
        }

        void TimingCheckSwing(float inputAge)
        {
            float at = timingOnsetAt >= 0 ? timingOnsetAt : Time.unscaledTime - Mathf.Clamp(inputAge, 0, .25f) - TennisRules.ServeLatency;
            timingOnsetAt = -1;
            int beat = calibration.Swing(at);
            if (beat >= 0 && hud) hud.TimingCheckSwing(beat);
            if (beat >= 0) TimingCheckCounted?.Invoke(beat);
        }

        /// How far the current swing was put ahead for the delay (game seconds), as graded.
        float swingAdvance;
        /// How much later than that the paced catch-up brings the racket to contact (game seconds, TennisRules.CatchUp);
        /// grading takes it back off. And the share of the TV delay the swing really got (real seconds; -1: none yet),
        /// so the lag learner sees how late the player was before it.
        float catchUpLate, lagApplied = -1;
        /// The part of lagApplied that was the network trip to the TV phone, not the TV (VersusPictureLate): kept from the learner.
        float pictureCredit;

        /// A stroke begins where it would be had the player seen the ball on time: the swing is put ahead by the TV's
        /// delay and by the time the phone took to report it (`detection`, real seconds), never past contact, so the racket
        /// reaches the ball when the player meant it to. A big delay is caught up by a short jump and a quicker approach
        /// (TennisRules.CatchUp) rather than one jump onto the ball. Timing windows and reach are unchanged.
        void CompensateDisplayDelay(float detection = 0)
        {
            swingAdvance = 0; catchUpLate = 0; lagApplied = -1;
            if (!Player.Swinging) return;
            // versus on one TV, this phone only a controller: the picture its player swings at is also a network trip behind
            pictureCredit = Flow == Phase.Rally && incoming ? VersusPictureLate : 0;
            float credit = Lag + pictureCredit;
            float left = Player.TimeToContact, want = (credit + detection) * SpeedScale;
            float jump = TennisRules.CatchUp(left, want, out float pace, out catchUpLate);
            swingAdvance = Mathf.Max(0, Mathf.Min(want, left - TennisRules.CatchUpOldFloor));
            lagApplied = Mathf.Clamp(swingAdvance / SpeedScale - detection, 0, credit);
            Player.AdvanceSwing(jump);
            if (pace > 1.0001f) Player.PaceToContact(Player.TimeToContact / pace, 1);
        }

        /// A swing that starts before the ball is there waits at its backswing and lets go as the ball
        /// arrives, so it still connects (TennisRules.EarlySwingHold). It is graded on when the player
        /// actually swung: an early swing is a slow, short ball, not a free perfect one.
        void HoldEarlySwing()
        {
            // Overheads have their own tracked timing (TryTrackedOverhead).
            if (!incoming || !Player.Swinging || Player.Overhead || BallVelocity.z > -.5f) return;
            float due = BallDueAtRacket();
            if (due < 0) return;
            Player.HoldSwing(TennisRules.SwingHold(due - Player.RealTimeToContact, SpeedScale));
        }

        /// Game seconds until the incoming ball reaches the player's contact point (.65 m in front of
        /// them), bounces included; -1 if it will not within 1.5 s.
        float BallDueAtRacket()
        {
            float contactZ = Player.transform.position.z + .65f;
            Vector3 p = BallPosition, v = BallVelocity; float spin = BallSpin;
            if (p.z <= contactZ) return 0;
            for (float t = 0; t < 1.5f; t += TennisBall.Step)
            {
                Vector3 before = p;
                TennisBall.Integrate(ref p, ref v, spin, TennisBall.Step, ballCurve);
                if (p.y < TennisRules.BallRadius && v.y < 0 && TennisVenue.OverDeck(p)) { p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, bounceRestitution); }
                if (p.z <= contactZ)
                    return t + TennisBall.Step * Mathf.Clamp01((before.z - contactZ) / Mathf.Max(1e-5f, before.z - p.z));
            }
            return -1;
        }

        public void RequestSwing(float power, float handSide=0, float lift=0, float strokeFacing=0, float inputAge=0)
        {
            ExperienceTrace.Mark("tennis", "confirmation", inputAge);
            if (calibration != null) { TimingCheckSwing(inputAge); return; }
            if (ControllerSetup) return;
            if (IntroPlaying) { presentation.Skip(); return; }
            if(Flow==Phase.MatchOver) { if(pointBeatElapsed>=1.5f) { pointBeatElapsed=pointBeatDuration; resetTimer=0; } return; }
            if (ReplayPlaying) { replay.Stop(); return; }   // a swing skips the replay
            if(Flow==Phase.PointOver && resetTimer>0 && resetTimer<1e5f) { if(pointBeatElapsed>=pointSkipAfter) resetTimer=0.001f; return; }
            if (juice && juice.UltimateActive) return;   // the world is frozen for the ultimate cinematic
            if (MateLive && !DoublesClaim()) return;   // (four-phone doubles: your teammate's ball, unless your own racket can reach it)
            // A finished match waits on the results card: swing to play again.
            if (!NativeControlled && Flow == Phase.MatchOver && PlayMode != Mode.Campaign && coach && coach.ShowingResults && resetTimer < ResultsHold - 1.5f) { NewMatch(); return; }
            if (!Player || resetTimer > 0 || ReplayPlaying) return;
            if (Flow == Phase.PlayerServeToss && !serveCommitted)
            {
                bool touchSwing = !NativeControlled || NativeSportsSession.Touch;
                float at = serveOnsetPending ? serveOnsetAt : phaseTimer - ((touchSwing ? 0 : TennisRules.ServeLatency) + Lag + Mathf.Clamp(inputAge, 0, .25f)) * SpeedScale;
                serveOnsetPending = false;
                CommitServe(at);
                return;
            }
            if (Player.Swinging && Player.Provisional)
            {
                // A proven stroke may have struck already (SwingProven): its shot and aim are gone, confirmation only settles it.
                if (consumedStroke) { Player.Confirm(power); return; }
                LockShotAim();
                Player.Confirm(power);
                SwingConfirmedTick();
                Feedback = Player.StrokeLabel;
                return;
            }
            if (Player.Swinging) return;
            if (Flow != Phase.Rally || faultDelay > 0) return;
            StartRallySwing(power, handSide, lift, strokeFacing, false, inputAge);
        }

        /// The phone has confirmed a real swing: a soft swish in the hand, straight away. The TV runs 100-250 ms behind the
        /// game, so this is the only feedback that arrives on time. It follows the phone's confirmation, never a raw onset, so
        /// a step or a flinch the detector writes off does not tick (Plan 2: no juice on input). Not when a hit is already
        /// waiting on this confirmation: the strike follows at once and should land alone, not as a tick and a thock.
        /// Motion play only; touch play already feels its own finger.
        void SwingConfirmedTick() { if (NativeControlled && !NativeSportsSession.Touch && !pending.Active) Haptics.SwingFelt(); }

        /// The strike in the hand. The game reaches contact a TV delay before the picture, and before the player's own arm
        /// (their swing is timed to the picture), so on the phone it waits for the phone's own swing to reach the ball (its
        /// rotation peak, seen in the motion stream) and plays then, with the phone-speaker knock. If no peak comes it plays
        /// at the latest when the TV shows the hit. Touch play has no swing to wait for.
        void StrikeFelt(in Haptics.HitFeel feel)
        {
            if (NativeSportsSession.Touch) Haptics.Hit(feel);
            else Haptics.HitOnSwing(feel, Mathf.Clamp(Lag, StrikeFeltWait, .35f));
        }
        /// The longest a strike waits for the swing's peak when the TV delay is unmeasured (real seconds).
        const float StrikeFeltWait = .12f;

        /// The phone wrote the stroke off -- it was a step, not a swing. A proven stroke whose ball has already left stands
        /// (it is counted: the device test expects none); one still on its way to the ball is cancelled with its hit.
        public void AbortSwing()
        {
            timingOnsetAt = -1;
            serveOnsetPending = false;
            if (MateLive) { swingProven = false; return; }   // (that swing is your teammate's: their phone writes it off)
            if (Player && Player.Provisional)
            {
                if (swingProven && consumedStroke) { ProvenWriteOffs++; Debug.Log($"[TennisLatency] proven stroke written off after it struck ({ProvenWriteOffs})"); Player.Confirm(Player.Power); }
                else Player.CancelSwing();
            }
            swingProven = false;
        }

        /// Swing prediction: the phone's stroke reported at onset has proven itself (TennisRules.ProvenRate, read from its
        /// samples by NativeSportsSession) before the phone confirms it. A rally contact on it now strikes at once, and one
        /// already held in `pending` goes as soon as the racket reaches the ball, instead of waiting up to `ConfirmGrace`
        /// for the confirmation. Confirmation still arrives and sets the power; a write-off before the ball leaves cancels.
        public void SwingProven()
        {
            if (!Player || !Player.Swinging || !Player.Provisional || Flow != Phase.Rally || swingProven || MateLive) return;
            swingProven = true;
            LockShotAim();   // as confirmation does: the shot goes where the racket face points now
            ExperienceTrace.Mark("tennis", "proven");
        }
        bool swingProven;
        /// A contact on the current swing may strike: the phone confirmed it, or it proved itself first.
        bool StrikeReady => !Player.Provisional || swingProven;
        /// Proven strokes the phone wrote off after their ball had left (false starts that hit; expected 0).
        public int ProvenWriteOffs { get; private set; }

        /// Where the incoming ball will cross the player's hitting line, relative to the player
        /// (negative = their left). Preparation, the swing and AutoPlay all pick the wing from
        /// this, so the body never coils for one side and then swings the other.
        float ContactOffset()
        {
            if (incoming && BallVelocity.z < -.5f)
            {
                float toArrive = TimeToPlane(Player.transform.position.z + .6f);
                return PredictBall(Mathf.Clamp(toArrive, 0, 1.2f)).x - Player.transform.position.x;
            }
            return BallPosition.x - Player.transform.position.x;
        }
        /// The wing the body is currently prepared on, kept while the ball is dead centre.
        bool preparedLeft;
        bool BallOnLeft(float offset) => Mathf.Abs(offset) > .1f ? offset < 0 : preparedLeft;

        void StartRallySwing(float power, float handSide, float lift, float strokeFacing, bool provisional, float inputAge = 0)
        {
            DoublesSwingTaker(power);   // (12-04 doubles: the swing is for whichever partner's racket can reach the ball)
            catchUpLate = 0; lagApplied = -1;   // a tracked overhead keeps its own timing
            swingProven = false; StretchedSwing = false;
            if (!provisional) { LockShotAim(); if (TryTrackedOverhead(power)) return; }
            // The wing follows the ball, exactly as the preparation did. The phone's grip only
            // decides when the ball comes straight at the body, where either wing could play it
            // (the grip reading is sticky when the phone is edge-on, so trusting it everywhere
            // swung forehands at backhand balls).
            float offset = ContactOffset();
            bool leftSide = BallOnLeft(offset);
            bool backhand = Mathf.Abs(offset) >= .35f || Mathf.Abs(strokeFacing) <= .5f
                ? leftSide != NativeSportsSession.Left
                : TennisRules.UseBackhand(strokeFacing, leftSide, NativeSportsSession.Left);
            float gap=Mathf.Abs(BallPosition.x-Player.transform.position.x);
            string kind=TennisRules.StrokeFor(BallPosition.y,BallPosition.z,Player.transform.position.z,gap,lift>.18f);
            // STRETCH REACH 2026-11-13: a ball passing just out of reach gets a lunge toward it (it replaced the dive),
            // played on the wide-reach clip.
            bool coming = incoming && BallVelocity.z < -.5f;
            if (BeginStretch(coming ? offset : 0, coming ? TimeToPlane(Player.transform.position.z + .6f) : 0) && kind == "Drive") kind = "Running";
            // A low, flat swing slices; a hard one with lift is topspin. Both have their own
            // authored clip, and now their own ball flight too.
            if (kind=="Drive") kind = lift < -.04f ? "Slice" : power > .72f ? "Topspin" : "Drive";
            // The pick-up and slice are authored forehand-only: on the backhand side they put
            // the racket on the wrong side of the body from the ball.
            if (backhand && (kind=="LowPickup" || kind=="Slice")) kind = "Drive";
            // Aim is the racket face (phone), the arrow keys, or the touch aim control; it is
            // read when the ball is struck, so it is not set here.
            Player.Swing(power,backhand,StrokeKind(kind),provisional);
            // A provisional stroke was reported at onset; one that starts here was first seen at confirmation.
            CompensateDisplayDelay(Mathf.Clamp(inputAge, 0, .25f) + TennisRules.SwingDetectionLatency(provisional, NativeControlled && !NativeSportsSession.Touch));
            HoldEarlySwing();
            if (!provisional) Feedback=Player.StrokeLabel;
            consumedStroke = false;
            // No swing sound on the button: audio fires on contact, or on the called whiff.
        }

        /// The swing began at `swungAt` (toss time): the power bar's reading then decides the
        /// serve. The character swings at once, paced so the racket meets the ball as it drops
        /// into reach from the top of the toss.
        void CommitServe(float swungAt)
        {
            serveCommitted = true;
            SwingConfirmedTick();
            var verdict = TennisRules.JudgeServeStrike(swungAt - TennisRules.ServeApex, TossAccuracy, ServeAim, true, Match.DeuceCourt,
                SecondServe, (float)random.NextDouble(), (float)random.NextDouble());
            Feedback = verdict.Label;
            if (hud) hud.LockServeMeter(verdict.Power, verdict.Perfect);
            pendingServe = verdict; pendingServePower = verdict.Power; serveLaunchPending = true;
            if (Player.Provisional) Player.Confirm(Mathf.Lerp(.5f, 1f, verdict.Power));
            if (!Player.Swinging) Player.Serve(Mathf.Lerp(.5f, 1f, verdict.Power));
            PlanPlayerServeContact();
        }

        void PlanPlayerServeContact()
        {
            // Plan against the toss's actual flight, independent of the animation's
            // remaining duration. The old 2.5x search and 0.4 pace floor ended a low-lag
            // serve while its perfectly tossed ball was still half a metre above the strings.
            float best = float.MaxValue, lead = TennisBall.Step;
            Vector3 aim = Player.AuthoredContact;
            for (float t = TennisBall.Step; t <= 1.6f; t += TennisBall.Step)
            {
                float d = (PlayerToss(phaseTimer + t) - aim).sqrMagnitude;
                if (d < best) { best = d; lead = t; }
            }
            Player.PaceToContact(lead, .05f);
            Player.GuideContact(PlayerToss(phaseTimer + lead), lead);
        }

        Vector3 tossDrift;
        /// Gravity on the way down from the top of the current toss (TennisRules.ServeFallGravity: slower on a slow TV), and
        /// when the toss is caught if nobody swings (later by as much as that slower fall takes).
        float tossFall = 9.81f, serveCatchAt = TennisRules.ServeCatch;
        /// How high the toss rises above the hand that lets it go.
        static float TossTop => 4.905f * TennisRules.ServeApex * TennisRules.ServeApex;
        /// The player's toss, `t` seconds after release: straight ballistics up to the top, drifting across
        /// to the racket side, then down at `tossFall`.
        Vector3 PlayerToss(float t)
        {
            float fall = t - TennisRules.ServeApex;
            float y = fall <= 0 ? 9.81f * TennisRules.ServeApex * t - 4.905f * t * t : TossTop - .5f * tossFall * fall * fall;
            return tossOrigin + tossDrift * t + new Vector3(0, y, 0);
        }
        Vector3 TossVelocity(float t)
        {
            float fall = t - TennisRules.ServeApex;
            return tossDrift + new Vector3(0, fall <= 0 ? -9.81f * fall : -tossFall * fall, 0);
        }
        /// Where the ball has to come down to be hit, reached this long after release.
        float ServeContactTime()
        {
            float drop = TossTop - (Player.ContactPoint(TennisActor.Stroke.Serve, false).y - tossOrigin.y);
            return drop >= 0 ? TennisRules.ServeApex + Mathf.Sqrt(2 * drop / tossFall) : 2 * TennisRules.ServeApex;
        }

        /// The rival's toss at fraction `s` of its routine: from the tossing hand up past the
        /// strike point and back down onto it.
        Vector3 OpponentToss(float s)
        {
            Vector3 release = TennisServeRoutine.Release(Opponent), contact = Opponent.ContactPoint(TennisActor.Stroke.Serve, false);
            float d = contact.y - release.y, h = d + .45f, k = 4 * h - 2 * d;
            float b = (k + Mathf.Sqrt(Mathf.Max(0, k * k - 4 * d * d))) / 2, a = d + b;
            Vector3 flat = Vector3.Lerp(release, contact, s);
            return new Vector3(flat.x, release.y + a * s - b * s * s, flat.z);
        }

        /// Release a struck serve at the moment the animated racket meets the ball.
        void LaunchServe()
        {
            serveLaunchPending = false;
            // Pose now so the visible strings are measured at this exact simulation instant.
            if (HonestContactEnabled) Player.Pose();
            var verdict = pendingServe;
            Vector3 start = Player.transform.position + Vector3.up * TennisRules.ServeContactHeight + Player.transform.forward * .28f;
            // Off the strings, which were steered to the toss.
            Vector3 strings = Player.SweetSpot.position + Vector3.forward * (TennisRules.BallRadius * 1.2f);
            float gap = Vector3.Distance(Player.SweetSpot.position, BallPosition);
            RecordGap(true, gap); LastContactGap = gap;
            if (System.Environment.GetEnvironmentVariable("HERO_DEBUG") == "1")
                Debug.Log($"[ServeDbg] strings={Player.SweetSpot.position:F2} ball={BallPosition:F2} planned={Player.ContactPoint(TennisActor.Stroke.Serve,false):F2} ttc={Player.SignedTimeToContact:F3} age={Player.ContactAge:F3} phase={phaseTimer:F3} tossOrigin={tossOrigin:F2} drift={tossDrift:F2} player={Player.transform.position:F2}");
            // A committed serve swing hits the toss (Wii Sports: a struck serve goes in). A gap is the animation's:
            // counted for tuning, and the ball leaves from the strings the player sees.
            if (gap > HonestContactGap && HonestContactEnabled) HonestMisses++;
            if (HonestContactEnabled || Vector3.Distance(strings, start) < 1.2f) start = strings;
            BallPosition = previousBall = start;
            // A second serve is hit with safer kick; a first serve is flatter and faster.
            float spin = SecondServe ? .75f : .12f;
            if (verdict.Legal)
                {
                var flight = TennisRules.PacedServe(start, verdict.Landing, verdict.Speed, spin);
                BallVelocity = flight.Velocity; spin = flight.Spin;
                }
            else
            {
                // Mistimed: struck into the tape, visibly, instead of vanishing.
                BallVelocity = TennisRules.ShotVelocity(start, new Vector3(verdict.Landing.x, TennisRules.NetHeight * .55f, 0), 18);
                spin = 0;
            }
            BallSpin = spin;
            lastServeQuality = verdict.Legal ? verdict.Accuracy : 0;
            // Serve speed is the reward; do not delay the faster ball with post-contact hit-stop.
            if (hud && verdict.Legal)
                hud.ShowGrade(verdict.Perfect ? Timing.Perfect : verdict.Power > .75f ? Timing.Excellent : verdict.Power > .45f ? Timing.Great : Timing.Good,
                    false, verdict.Label);
            bounceRestitution = TennisBall.ServeRestitution; bounces = 0; consumedStroke = true;
            incoming = false; serveInFlight = true; serveFromNearSide = true; opponentShot = default;
            sinceStrike = 0; opponentMissReason = null;
            Flow = Phase.Rally; phaseTimer = 0; RallyShots = 1;
            Opponent.SplitStep();
            QueueContactPresentation(Player, verdict.Perfect ? Timing.Perfect : Timing.Great, false); sounds.Hit(verdict.Perfect ? Timing.Perfect : Timing.Great, pendingServePower); contactHitter = Player;
            if (juice) { juice.EndTossCam(); if (verdict.Perfect && verdict.Legal) juice.PerfectServe(Player.transform, ball); else juice.Punch(.5f); }
            if (NativeControlled) StrikeFelt(TennisHitFeel.Serve(verdict));
            FrostbiteContact(verdict.Perfect ? 1.4f : verdict.Power > .6f ? 1.15f : .9f);   // the candy cane racket's burst + rope on the serve too
            if (Versus) hitQueued = true;
        }

        static TennisActor.Stroke StrokeKind(string kind) => kind switch
        {
            "Smash" => TennisActor.Stroke.Smash,
            "Lob" => TennisActor.Stroke.Lob,
            "Volley" => TennisActor.Stroke.Volley,
            "LowPickup" => TennisActor.Stroke.LowPickup,
            "Running" => TennisActor.Stroke.Running,
            "Slice" => TennisActor.Stroke.Slice,
            "Topspin" => TennisActor.Stroke.Topspin,
            _ => TennisActor.Stroke.Drive,
        };

        /// Spin a stroke puts on the ball.
        static float SpinFor(TennisActor.Stroke kind, float power) => kind switch
        {
            TennisActor.Stroke.Topspin => Mathf.Lerp(.6f, 1f, power),
            TennisActor.Stroke.Slice => -.8f,
            TennisActor.Stroke.Lob => .5f,
            TennisActor.Stroke.Volley => -.3f,
            TennisActor.Stroke.LowPickup => -.2f,
            TennisActor.Stroke.Smash => .1f,
            _ => .35f,
        };

        /// A serve fault. The ball is left to finish its flight before the next serve.
        void Fault(bool nearServer)
        {
            if (Versus && !VersusJudges) return;   // the other phone calls this serve
            VersusFaultCalled(nearServer);
            inFault = true;
            try { FaultHere(nearServer); } finally { inFault = false; }
        }
        void FaultHere(bool nearServer)
        {
            sounds.Call(false);
            if (audio) audio.OnFault(SecondServe);
            if (Drill && nearServer)
                Landed?.Invoke(true, false, BallPosition, true);
            if (!nearServer)
            {
                // The opponent's fault: their second serve, or the point on a double.
                if (SecondServe) { Feedback = "DOUBLE FAULT — opponent"; AwardPoint(true); return; }
                SecondServe = true; faultDelay = .8f; faultForOpponent = true;
                Feedback = "FAULT — opponent's second serve";
                if (hud) hud.ShowCall("FAULT", "SECOND SERVE", true);
                return;
            }
            if (SecondServe) { Feedback = "DOUBLE FAULT"; AwardPoint(false); return; }
            SecondServe = true; faultDelay = .8f; faultForOpponent = false;
            Feedback = "FAULT — second serve";
            if (hud) hud.ShowCall("FAULT", "SECOND SERVE", false);
        }
        bool faultForOpponent;

        /// Close the point, bank it on the scoreboard, and let the ball keep rolling.
        void AwardPoint(bool toPlayer, bool winner = false)
        {
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            if (Versus && !VersusJudges) return;   // the other phone calls a ball that was going to its player
            if (Drill)
            {
                Flow = Phase.PointOver; resetTimer = 1e6f; faultDelay = 0; serveInFlight = false;
                DrillPoint?.Invoke(toPlayer, Feedback);
                return;
            }
            if (RallyShots >= 2) RallyEnded?.Invoke(RallyShots);
            bool wasMatchPoint = matchPoint;
            int setsBefore = match.PlayerSets + match.OpponentSets;
            bool gameWon = match.AwardPoint(toPlayer);
            if (match.Complete) Debug.Log("[MatchFinish] score committed " + match.FinalScore);
            bool setWon = match.PlayerSets + match.OpponentSets > setsBefore;
            if (toPlayer) statPointsWon++; else statPointsLost++;
            // One line per point for playtests (Xcode console / device log): how long the rally lasted, how it ended, and the
            // running counts that show whether balls were reachable, the sprint boost was earned, and how late the swings run.
            if (NativeControlled && !AutoPlay)
                Debug.Log($"[TennisBalance] point toPlayer={toPlayer} rally={RallyShots} why=\"{Feedback}\" incoming={IncomingBalls} reachable={ReachablePlans} jumps={GoodJumps} stretches={Stretches} honestMisses={HonestMisses} lastLateMs={LastLateness * 1000:0} lagMs={Lag * 1000:0} swingAims={SwingAims} rival={Profile.Style}");
            if (toPlayer && Feedback != null && Feedback.StartsWith("ACE")) statAces++;
            else if (toPlayer && winner) statWinners++;
            if (gameWon && coach) coach.OnGameEnded(match, setWon);
            Streak = 0; faultDelay = 0;
            LongestRally = Mathf.Max(LongestRally, RallyShots);
            if (umpire) umpire.Call();
            // Big moments get a real reaction: the match, a winner or an ace, a long rally,
            // and on the losing side a long rally or a double fault.
            bool big = winner || RallyShots >= 8 || (Feedback != null && Feedback.StartsWith("DOUBLE FAULT"));
            var moment = Match.Complete ? TennisActor.Moment.Match : big ? TennisActor.Moment.Big : TennisActor.Moment.Ordinary;
            if (Player) Player.React(toPlayer, moment);
            if (Opponent) Opponent.React(!toPlayer, moment);
            DoublesReact(toPlayer, moment);
            if (!toPlayer) { Misses++; if (RallyShots > 1 && incoming) sideMisses[Wing(BallPosition.x)]++; }
            Flow = Match.Complete ? Phase.MatchOver : Phase.PointOver;
            playerWonPoint = toPlayer; pointEmoteChosen = false; pendingPointEmote = null;
            // A finished set gets a longer beat (the SET call below), then the next set starts by itself.
            pointBeatName=Match.Complete?"MatchEnd":setWon?"Set":gameWon?"Game":"Point";
            pointSeenKey=Match.Complete?"tennis.matchend":setWon?"tennis.set":gameWon?"tennis.game":"tennis.reaction";
            var cut=pointPresentationCut=GolfArcade.Game.PresentationPolicy.Cut(pointSeenKey);
            float beatSeconds=Match.Complete ? GolfArcade.Game.PresentationDirector.Budget(GolfArcade.Game.PresentationBeat.MatchEnd,false,cut)
                : setWon ? GolfArcade.Game.PresentationDirector.Budget(GolfArcade.Game.PresentationBeat.Set,false,cut)
                : gameWon ? GolfArcade.Game.PresentationDirector.Budget(GolfArcade.Game.PresentationBeat.Game,false,cut)
                : !toPlayer ? .8f : Feedback!=null && Feedback.StartsWith("ACE") ? (cut==GolfArcade.Game.PresentationCut.Full?1.45f:1f)
                : GolfArcade.Game.PresentationDirector.Budget(GolfArcade.Game.PresentationBeat.Point,false,cut);
            resetTimer = beatSeconds * GameSpeed;
            pointSkipAfter=Match.Complete?1.5f:setWon||gameWon?.5f:0; pointBeatDuration=beatSeconds; pointBeatElapsed=0; pointBeatSequence++;
            GolfArcade.Game.PresentationPolicy.Event(Match.Complete?"MatchEnd":setWon?"Set":gameWon?"Game":"Point","begin",pointBeatSequence,beatSeconds.ToString("F2"));
            ApplyTauntHold();                                                                       // EMOTES: a taunt started by the reactions above holds the serve until it is over
            if (juice) juice.PointReaction(toPlayer ? Player.transform : Opponent.transform, toPlayer ? Opponent.transform : Player.transform,
                toPlayer ? "POINT " + (hud ? hud.PlayerName : "YOU") : "POINT " + (hud ? hud.OpponentName : "RIVAL"));
            ultimateBall = false; if (ballTrail) { ballTrail.startWidth = .12f; ballTrail.startColor = Color.white; }
            FrostbiteClear();
            if (Match.Complete) Debug.Log("[MatchFinish] reactions complete; publishing stats");
            if (Match.Complete && !matchReported) MatchStatsReady?.Invoke(MatchStatsLine());   // queued before the results, so the phone has them
            if (Match.Complete) Debug.Log("[MatchFinish] publishing result card");
            if (Match.Complete && coach) coach.ShowResults(Match, Hits, LongestRally, hud ? hud.ShownPlayerName : null, hud ? hud.OpponentName : null);
            if (Match.Complete) Debug.Log("[MatchFinish] result card published");
            ScoreChanged?.Invoke($"{Match.PlayerGames},{Match.OpponentGames},{Match.Scoreboard}");
            if (Match.Complete && !matchReported)
            {
                matchReported = true;
                MatchFinished?.Invoke(Match.PlayerWonMatch, Match.FinalScore);
            }
            string call = Feedback;
            VersusPointCalled(toPlayer, winner, call);
            SplitPointMoment(toPlayer, winner, call);
            if (Versus && Match.Complete) SportsMultiplayer_VersusResult();
            Feedback = (toPlayer ? "POINT YOU — " : "POINT OPPONENT — ") + Feedback;
            float excitement = Mathf.Clamp01(RallyShots / 10f + (winner ? .3f : 0) + (Match.Complete ? .5f : 0));
            if (crowd) crowd.Cheer(toPlayer ? .45f + excitement * .55f : .25f + excitement * .4f);
            if (stands && (winner || RallyShots >= 5 || Match.Complete || gameWon)) stands.Cheer(toPlayer ? .5f + excitement * .5f : .3f + excitement * .4f);
            if (audio) audio.OnPointOver(Match, toPlayer, CallFor(call, toPlayer, winner), RallyShots, gameWon, Player && Player.Kind == TennisActor.Stroke.Smash);
            else sounds.Applaud(toPlayer ? .5f + excitement * .5f : .3f + excitement * .3f);
            if (hud && !Match.Complete)
            {
                hud.ShowPointResult(toPlayer ? hud.PlayerName : hud.OpponentName, gameWon ? $"{(setWon ? "SET" : "GAME")} · {Match.PlayerGames}–{Match.OpponentGames}" : $"{CallFor(call, toPlayer, winner)} · {Match.PointCall}", toPlayer);
                if (VersusSplit) { var their = Match.Mirrored(); RightHud.ShowPointResult(toPlayer ? hud.PlayerName : hud.OpponentName, gameWon ? $"{(setWon ? "SET" : "GAME")} · {their.PlayerGames}–{their.OpponentGames}" : $"{CallFor(call, toPlayer, winner)} · {their.PointCall}", !toPlayer); }
                if (gameWon) hud.ShowCall("GAME", $"GAME {(toPlayer ? hud.PlayerName : hud.OpponentName)}  ·  {Match.PlayerGames}-{Match.OpponentGames}", toPlayer);
                if (setWon && Match.SetScores != null && Match.SetScores.Count > 0)
                    hud.ShowCall("SET", $"SET {(toPlayer ? hud.PlayerName : hud.OpponentName)}  ·  {Match.SetScores[Match.SetScores.Count - 1]}  ·  SETS {Match.PlayerSets}-{Match.OpponentSets}", toPlayer);
            }
            // Felt as the TV shows it (the TV runs `Lag` behind): a rising run for a point, more for a game, a roll for the match.
            if (NativeControlled)
                Haptics.Play(!toPlayer ? Haptics.Cue.PointLost : Match.Complete ? Haptics.Cue.MatchWon : gameWon ? Haptics.Cue.GameWon : Haptics.Cue.PointWon, 1, Lag);
            RecordingPointEnded?.Invoke();
            SaveLag();
            // Replays are for moments, not every point (Adnan 2026-10-26: "yes to replays after long rallies and aces"):
            // an ace, a rally of `ReplayRally` shots or more (whoever won it) and the match point. Never two in a row,
            // and a swing skips one. Not in versus or online play, where the other phone keeps playing.
            pointsSinceReplay++;
            bool ace = toPlayer && Feedback != null && Feedback.StartsWith("ACE");
            bool special = ace || RallyShots >= ReplayRally || (wasMatchPoint && Match.Complete);
            if (InstantReplayEnabled && special && (pointsSinceReplay >= 2 || Match.Complete) && !ManualSimulation && !Versus && !RemoteRival)
            { replayDue = .7f; pointsSinceReplay = 0; }
        }

        /// The one-word umpire call for how a point ended.
        static string CallFor(string reason, bool toPlayer, bool winner)
        {
            if (reason == null) return "POINT";
            if (reason.StartsWith("ACE")) return "ACE";
            if (reason.StartsWith("DOUBLE FAULT")) return "DOUBLE FAULT";
            if (reason.StartsWith("OUT")) return "OUT";
            if (reason.StartsWith("NET") || reason.StartsWith("Opponent nets")) return "NET";
            if (reason.StartsWith("MISSED") || reason.StartsWith("WHIFF")) return "MISSED";
            if (winner && toPlayer) return "WINNER";
            return "POINT";
        }

        /// The player's own character: the customisable base avatar (blender/scripts/fit_avatar.py),
        /// male or female, in the players' default skin tone (sampled from its texture, for the
        /// separate grip hands).
        public static string PlayerBody(bool female) => female ? "AvatarF" : "Avatar";
        static Color PlayerSkinFor(bool female) => female ? new Color(.90f, .63f, .41f) : new Color(.85f, .61f, .41f);

        TennisLook.Kit outfit = TennisLook.Kit.From(null, null, null, null, 2);
        /// The character screen's outfit colours, now and whenever the player is rebuilt.
        public void ApplyOutfit(TennisLook.Kit kit)
        {
            outfit = kit;
            if (Player) Player.WearKit(PlayerBody(FemalePlayer), kit);
        }

        /// The player's locker look on the Hero V4 standard; re-applied whenever the player is rebuilt.
        public HeroKit.Style? PlayerLook { get; private set; }
        public void SetPlayerLook(HeroKit.Style look)
        {
            PlayerLook = look;
            var hero = Player ? Player.GetComponentInChildren<HeroTennisDriver>(true) : null;
            if (hero) HeroKit.Apply(hero, look);
        }
        public string OpponentKey { get; private set; }

        /// The player's character the app will choose once the court is up (NativeSportsSession sets it before the scene loads).
        public static bool? LaunchFemale;
        /// The rival's key the app will name in ConfigureMatch (null: none, the standard opponent).
        public static string LaunchOpponent;
        bool? playerBuiltFemale;
        /// The rival the opponent standing there was built as (null: the standard opponent).
        string opponentBuiltAs;

        /// `keepIfSame`: the character already standing there is kept (the app's launch: it always names the character, and
        /// building the same hero a second time was half a second and more of every load — 2026-11-15, work/perf-1115). Without
        /// it the hero is always rebuilt (the Editor's films and probes rebuild on purpose after changing a setting).
        public void SelectCharacter(bool female, bool keepIfSame = false)
        {
            if (keepIfSame && Player && playerBuiltFemale == female && FemalePlayer == female) { BeginPoint(); return; }
            FemalePlayer = female; playerBuiltFemale = female;
            DoublesHome();
            if (!Player) return;
            Vector3 position = Player.transform.position;
            Destroy(Player.gameObject);
            Player = new GameObject("Player — permanent standard").AddComponent<TennisActor>();
            Player.transform.position = position; Player.Build(female, PlayerSkinFor(female), NativeSportsSession.Left, PlayerBody(female));
            if (outfit.Any) Player.WearKit(PlayerBody(female), outfit);
            TennisHeroSetup.AttachPlayer(this);   // the Hero01 visual died with the old actor
            if (fx) HookActorFx(Player);
            { var s = TennisLook.AddContactShadow(Player.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Player.transform; }
            if (replay) replay.Build(new[] { Player.transform, Opponent.transform }, ball, GameplayCamera, OnReplayPose);
            DoublesCapture();
            BeginPoint();
        }

        /// Set up what the native menu chose: a campaign round against a named opponent (their
        /// own body, name and billing on the intro cards and scoreboard), or a training session.
        public void ConfigureMatch(Mode mode, string opponentKey, string opponentName, string roundLabel,
            int sets = 1, int games = TennisMatch.GamesToWin, string[] coachLines = null)
        {
            if(!GolfArcade.Multiplayer.SportsMultiplayer.Active)GolfArcade.EnvironmentArt.DreamEnvironment.StartSession(UnityEngine.Random.Range(1,int.MaxValue));
            if (mode == Mode.Tutorial) mode = Mode.Exhibition;
            PlayMode = mode;
            DoublesHome();
            var rival = TennisRoster.Find(opponentKey);
            // The rival plays its own game; anyone else follows the difficulty slider.
            rivalProfile = rival != null && mode == Mode.Campaign;
            Profile = rivalProfile ? rival.Profile : OpponentProfile.FromDifficulty(OpponentDifficulty);
            MatchSets = Mathf.Clamp(sets, 1, 3); MatchGames = Mathf.Clamp(games, 1, 6);
            match = TennisMatch.New(true, MatchSets, MatchGames); ResetMatchStats();
            sideMisses[0] = sideMisses[1] = sideBalls[0] = sideBalls[1] = 0;
            if (coach) coach.SetChangeoverLines(coachLines);
            // A campaign rival replaces the opponent; anything else after a campaign match goes back to the standard rival.
            if (Opponent && rival == null && OpponentKey != null)
            {
                Vector3 p0 = Opponent.transform.position; Quaternion r0 = Opponent.transform.rotation;
                Destroy(Opponent.gameObject);
                Opponent = new GameObject("Opponent — permanent standard").AddComponent<TennisActor>();
                Opponent.transform.SetPositionAndRotation(p0, r0);
                Opponent.Build(!FemalePlayer, new Color(.52f,.31f,.18f), false); opponentBuiltAs = null;
                Opponent.Motion = TennisActor.Style.Rival;
                if (fx) HookActorFx(Opponent);
                { var s = TennisLook.AddContactShadow(Opponent.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Opponent.transform; }
                TennisHeroSetup.AttachRival(this);
                if (replay) replay.Build(new[] { Player.transform, Opponent.transform }, ball, GameplayCamera, OnReplayPose);
            }
            OpponentKey = rival != null ? rival.Key : null;
            // (not when that rival is already the one standing there: the court built them at its start, TennisGame.LaunchOpponent)
            if (rival != null && Opponent && opponentBuiltAs != rival.Key)
            {
                opponentBuiltAs = rival.Key;
                Vector3 position = Opponent.transform.position; Quaternion rotation = Opponent.transform.rotation;
                Destroy(Opponent.gameObject);
                Opponent = new GameObject("Opponent — " + rival.Key).AddComponent<TennisActor>();
                Opponent.transform.SetPositionAndRotation(position, rotation);
                Opponent.Build(rival.Female, rival.Skin, false, rival.Key);
                Opponent.Motion = TennisActor.Style.Rival;
                if (rival.Boss) Opponent.RestingFace = TennisActor.Expression.Focus;
                TennisHeroSetup.AttachRival(this, rival);   // the Hero01 visual died with the old actor; the rival's own look
                if (fx) HookActorFx(Opponent);
                { var s = TennisLook.AddContactShadow(Opponent.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Opponent.transform; }
                if (replay) replay.Build(new[] { Player.transform, Opponent.transform }, ball, GameplayCamera, OnReplayPose);
            }
            string label = mode == Mode.Training ? "TRAINING" : mode == Mode.Tutorial ? "PRACTICE COURT" : string.IsNullOrEmpty(roundLabel) ? TennisVenue.Title : roundLabel;
            if (hud)
            {
                hud.OpponentName = mode == Mode.Training ? "COACH" : mode == Mode.Tutorial ? "RAY" : string.IsNullOrEmpty(opponentName) ? hud.OpponentName : opponentName.ToUpperInvariant();
                hud.EventLabel = mode == Mode.Training ? "TRAINING  ·  FREE RALLY" : mode == Mode.Tutorial ? "PRACTICE COURT  ·  TUTORIAL"
                    : mode == Mode.Campaign ? label : "EXHIBITION  ·  ONE SET";
            }
            matchReported = false;
            ResetMatchAbilities();
            DoublesCapture();
            BeginPoint();
            // Remove a lesson component left by an older saved route.
            var tutorial = GetComponent<TennisTutorial>();
            if (tutorial) { tutorial.Stop(); Destroy(tutorial); }
            if (presentation)
            {
                if (mode == Mode.Training) presentation.Finish();
                else if (mode == Mode.Campaign) presentation.Bill(label, rival != null && rival.Boss ? "THE CHAMPION" : label);
            }
        }

        // Public adapter boundary: tracked phone position can supply this without changing physics.
        public void SetLateralInput(float normalizedSpeed, bool sprint)
        { MoveInput = Mathf.Clamp(normalizedSpeed,-1,1); Sprint = sprint; }
        /// The computer positions the player during rallies; phone motion owns swings.
        /// Physical steering is an explicit opt-in, not the default phone mode.
        public bool ManualRallyMovement;
        public bool PlayerUsesTrackedMovement => ManualRallyMovement && Flow == Phase.Rally && NativeControlled && !AutoPlay && !NativeSportsSession.Touch && !GolfArcade.Multiplayer.SportsMultiplayer.Active;

        void Update()
        {
            if (!Initialized) return;   // a sliced build (SliceInit) is still in progress
            if (fx) fx.NoContactRings = Player && FrostbiteNoRings;   // (candy cane racket: no shockwave ring round the ball at contact)
            if (Player && FrostbiteNoRings) GolfArcade.Majestic.MajesticWeatherComet.HideThisFrame();   // (candy cane racket: no gold outline round the ball, replays and online included)
            if (NetworkFrame()) return;
            if (!Player) return;
            if (Versus) { VersusFrameStart(); VersusAwayStep(); }
            if (ReplayPlaying)
            {
                replay.Tick(Time.deltaTime);
                if (!ElevatedCamera) UpdateCamera(false);
                UpdateHud();
                return;
            }
            if(Flow==Phase.PointOver || Flow==Phase.MatchOver) {
                float before=pointBeatElapsed; pointBeatElapsed+=Time.deltaTime;
                if(before<pointBeatDuration && pointBeatElapsed>=pointBeatDuration)
                    { GolfArcade.Game.PresentationPolicy.Event(pointBeatName??"Point","complete",pointBeatSequence);
                    if(pointSeenKey!=null && pointPresentationCut==GolfArcade.Game.PresentationCut.Full) GolfArcade.Game.PresentationPolicy.Seen(pointSeenKey); }
            }
            if (!ManualSimulation)
            {
                if (!NativeControlled && !GetComponent<TennisPhoneInput>().HasMotionControl)
                    SetLateralInput((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), Input.GetKey(KeyCode.LeftShift));
                if (!NativeControlled) AimInput = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
                if (Input.GetKey(KeyCode.Space)) charge = Mathf.Min(1, charge + Time.deltaTime / .7f);
                if (Input.GetKeyUp(KeyCode.Space)) { RequestSwing(Mathf.Max(.18f, charge)); charge = 0; }
                if (Input.GetKeyDown(KeyCode.R)) Refeed();
                if (Input.GetKeyDown(KeyCode.F1)) SelectCharacter(!FemalePlayer);
                if (Input.GetKeyDown(KeyCode.G)) UnityEngine.SceneManagement.SceneManager.LoadScene("Golf");
                if (AutoPlay) DriveAutoPlay();
                // Hit-stop: a few frames of stillness on contact, then play resumes. The phone's
                // input is still read, so nothing the player does is lost.
                if (calibration != null) TickTimingCheck();
                else if (ControllerSetup) { Player.Tick(Time.deltaTime, 0); Opponent.Tick(Time.deltaTime, 0); }
                else if (hitStop > 0) hitStop -= Time.deltaTime;
                // The first point waits for the presentation; the players still live and emote.
                else if (IntroPlaying)
                {
                    // Playing to the camera: both look into the lens while they are introduced.
                    var lens = GameplayCamera ? GameplayCamera.transform.position : Vector3.up * 3;
                    Player.LookAt(lens, 1); Opponent.LookAt(lens, 1);
                    Player.Upright = Opponent.Upright = 1;
                    // Relaxed ready stance, not the serve preparation, while they are introduced.
                    Player.Prepare(0, false); Opponent.Prepare(0, false);
                    Player.Tick(Time.deltaTime, 0); Opponent.Tick(Time.deltaTime, 0);
                }
                // VERSUS: the first serve waits for both phones to finish the intro; a paused player holds both phones
                else if (Versus && (!VersusStartGate() || VersusSuspended || VersusRejoining))
                {
                    Player.Tick(Time.deltaTime, 0); Opponent.Tick(Time.deltaTime, 0);
                }
                else
                {
                    accumulator += Mathf.Min(Time.deltaTime, .1f) * Pace;
                    while (accumulator >= 1f/120)
                    {
                        Step(1f/120); accumulator -= 1f/120;
                        // A contact is always drawn: no more simulation this frame, so the ball
                        // is shown on the strings before it flies.
                        if (contactHitter) { accumulator = 0; break; }
                    }
                }
            }
            if (replayDue > 0)
            {
                replayDue -= Time.deltaTime;
                if (replayDue <= 0 && replay.Play(2.6f, .5f)) { banner.text = "REPLAY"; bannerUntil = HudClock.Now + 99; }
            }
            PoseActors();
            DoublesPose();
            if (Versus) VersusFrameEnd();
            if (pendingPointEmote.HasValue && Flow == Phase.PointOver && Player) {
                var driver = Player.GetComponentInChildren<HeroTennisDriver>();
                if (driver) {
                    HoldNextPoint((driver.EmoteDuration(pendingPointEmote.Value) + .6f) * GameSpeed);
                    if (driver.PlayEmote(pendingPointEmote.Value)) pendingPointEmote = null;
                }
            }
            string phoneState = PhoneState();
            if (phoneState != reportedPhase) { reportedPhase = phoneState; PhaseChanged?.Invoke(phoneState); }
            if (hud && Flow != Phase.PlayerServeToss && Flow != Phase.PlayerServeHold) hud.ShowServeMeter(false);
            // (on one TV the other player's serve runs the same meter under their feet: RemoteServeStep shows and hides it. This line
            // used to hide it again the frame it was shown, so the joiner never saw their toss meter: 12-03)
            bool rivalMeter = VersusSplit && RemoteRival && Flow == Phase.OpponentServe;
            if (tossMeter && tossMeter.gameObject.activeSelf && Flow != Phase.PlayerServeToss && Flow != Phase.PlayerServeHold && !rivalMeter) tossMeter.Hide();
            if (VersusSplit) UpdateRivalServeMeter();
            if (VersusSplit) PrepareVersusSplit();
            UpdateCamera(false); UpdateHud(); UpdateTrajectory(); UpdateBallVisual(); UpdateCue();
            if (VersusSplit) UpdateVersusSplit();
            if (juice && Opponent)
            {
                if (!juiceAttached && GameplayCamera) { juice.AttachCamera(GameplayCamera); juiceAttached = true; }
                juice.SetMeters(PlayerUltimate, RivalUltimate, UltimateName, UltimateArmed);
                // ULTIMATE charge cinematic, a beat BEFORE the full-meter hitter's contact (world frozen);
                // it cuts back to the play camera and the real hit happens there.
                if (TennisAbilities.UltimatesEnabled && Flow == Phase.Rally && !juice.UltimateActive)
                {
                    if (UltimateArmed && EligibleUltimateContact && PlayerUltimate >= 1 && !playerUltCharged && incoming && Player.Swinging && Player.SignedTimeToContact > 0 && Player.SignedTimeToContact < UltimateChargeLead)
                    { playerUltCharged = true; juice.UltimateCharge(Player.transform, hud ? hud.PlayerName : "YOU", UltimateName); }
                    if (RivalUltimate >= 1 && !rivalUltCharged && !incoming && Opponent.Swinging && opponentShot.Decided && opponentShot.Decision.Reached && !opponentShot.Decision.Error && !opponentShot.Struck
                        && Opponent.SignedTimeToContact > 0 && Opponent.SignedTimeToContact < UltimateChargeLead)
                    { rivalUltCharged = true; juice.UltimateCharge(Opponent.transform, hud ? hud.OpponentName : "RIVAL", "Curveball"); }
                }
                bool rivalMoment = Flow == Phase.Rally && ((!incoming && BallPosition.z > 1f) || (contactHitter == Opponent && sinceStrike < .6f));
                juice.UpdateRivalCam(rivalMoment, Opponent.transform, hud ? hud.OpponentName : "RIVAL");
            }
            if (umpire) umpire.Follow(BallPosition, Flow == Phase.Rally, Time.deltaTime);
            if (InstantReplayEnabled) replay.Record(Time.time);
        }

        /// Build both skeletons once for everything simulated this frame.
        void PoseActors()
        {
            if (!posePending) return;
            posePending = false;
            Player.Pose(); Opponent.Pose();
        }

        // --- Movement ---------------------------------------------------------------------
        //
        // Assisted, but human. The character still runs to the ball on its own (Wii style),
        // limited the way a real player is: it reacts a beat after the opponent strikes, it
        // accelerates and tops out at a human pace, it tires, and it can only stretch so far.
        // A well-placed ball is therefore genuinely hard to reach. Leaning or stepping toward
        // the ball while it is being read earns a good jump (first step at once, and a
        // sprint), and a swing at a ball just beyond reach stretches for it, at a price. Depth is
        // part of it: a short ball pulls the player in, a deep one pushes them back, and a
        // player who comes forward stays at the net to volley.
        Vector2 moveVelocity;
        float trackedAssistVelocity;
        float reactionLeft, replanIn;
        TennisRules.InterceptPlan plan;
        /// True once the player has read the current ball early (see above).
        public bool GoodJump { get; private set; }
        /// Balance instrumentation: balls sent at the player, jumps earned, stretches made (TennisAbilities.BeginStretch).
        public int IncomingBalls { get; private set; }
        public int GoodJumps { get; private set; }
        public int Stretches { get; private set; }
        /// Balls that were still reachable at the moment the player reacted.
        public int ReachablePlans { get; private set; }
        /// Every ball the player has returned, across matches (Hits resets each match).
        public int Returns { get; private set; }
        bool reactedCounted;
        /// Self-play option: lean toward every ball as it is read (a perfect reader).
        public bool AutoPlayLean;
        /// A ball that cannot be reached at a plain run earns the good jump on its own (the phone
        /// player cannot lean). Balance tests switch it off to measure the unassisted game.
        public bool AutoJumpAssist = true;
        /// Wii Sports movement: every ball the rival sends is reached (`TennisRules.DashSpeed` when the sprint cannot).
        /// Balance tests switch it off to measure the human-limited game.
        public bool AutoReachEverything = true;
        bool dashing;
        /// Where the movement is heading, and whether the ball can be reached from there.
        public Vector2 MoveGoal { get; private set; }
        public bool BallReachable => plan.Found && plan.Reachable;

        void StartReading()
        {
            reactionLeft = TennisRules.ReactionTime; GoodJump = false; dashing = false; replanIn = 0; plan = default;
            IncomingBalls++; reactedCounted = false;
        }

        /// Walking pace for positioning before a serve (m/s), and the nudge that drives it:
        /// the phone's buttons, or A/D on the keyboard.
        const float PreServeWalk = 2.4f;
        const float ServeWalkPace = 1.35f;   // m/s: a brisk chibi walk to the serve spot
        float serveWalkSpeed;
        float PreServeNudge => Mathf.Abs(ServeNudge) > .01f ? Mathf.Clamp(ServeNudge, -1, 1) : NativeControlled ? 0 : MoveInput;

        void MovePlayer(float dt, Vector3 playerPosition)
        {
            if (StretchActive) { MoveStretch(dt); return; }
            Vector2 me = new Vector2(playerPosition.x, playerPosition.z);
            bool live = incoming && Flow == Phase.Rally && resetTimer <= 0 && BallVelocity.z < 0;
            TrackingOverhead = false; if (!live) queuedOverheadPower = -1;
            bool atNet = me.y > TennisRules.NetRushLine;
            float top = TennisRules.RunSpeed;
            Vector2 goal;
            if (live)
            {
                reactionLeft -= dt; replanIn -= dt;
                if (replanIn <= 0)
                {
                    replanIn = .08f;
                    plan = TennisRules.PlanIntercept(BallPosition, BallVelocity, BallSpin, bounceRestitution, me,
                        Mathf.Max(0, reactionLeft), GoodJump ? TennisRules.SprintSpeed : TennisRules.RunSpeed, atNet, ballCurve);
                    // Wii Sports: the character always gets to the ball, the player only swings. A ball a plain run or
                    // the sprint cannot reach gets a dash (no reading pause) so the swing still meets it.
                    if (AutoReachEverything && !PlayerUsesTrackedMovement && plan.Found && !plan.Reachable)
                    {
                        var dash = TennisRules.PlanIntercept(BallPosition, BallVelocity, BallSpin, bounceRestitution, me,
                            0, TennisRules.DashSpeed, atNet, ballCurve);
                        if (dash.Found) { plan = dash; dashing = true; reactionLeft = 0; }
                    }
                }
                var overheadOffset = Player.ContactPoint(TennisActor.Stroke.Smash, false) - Player.transform.position;
                overheadPlan = bounces == 0 && !serveInFlight ? TennisOverheads.Plan(BallPosition, BallVelocity, BallSpin, ballCurve, me,
                    overheadOffset, TennisRules.RunSpeed * TennisRules.StaminaSpeedFactor(Stamina), Mathf.Min(.08f,Mathf.Max(0,reactionLeft)),moveVelocity.magnitude) : default;
                TrackingOverhead = overheadPlan.Found && !overheadAttempted;
                if (TrackingOverhead) { plan = overheadPlan; reactionLeft = Mathf.Min(reactionLeft, .08f); }
                FireQueuedOverhead();
                // Stand beside the ball, on the side it is already on, not in its path.
                float side = plan.Found && plan.Point.x < me.x ? -1 : 1;
                goal = plan.Found ? new Vector2(plan.Point.x - side * .65f, plan.Point.z - .65f) : me;
                // With a visible character attached, stand so the ball arrives at ITS strings for
                // that wing (the hero's two-handed backhand meets the ball closer to the body).
                if (plan.Found && HonestContactEnabled && Player.VisualContact != null)
                {
                    var cp = Player.ContactPoint(TrackingOverhead ? TennisActor.Stroke.Smash : TennisActor.Stroke.Drive, !TrackingOverhead && (side < 0) != Player.LeftHanded) - Player.transform.position;
                    goal = new Vector2(plan.Point.x - cp.x, plan.Point.z - cp.z);
                }
                PredictedInterceptX = plan.Found ? plan.Point.x : -100;
                // The read: a lean toward where the ball is going, before reacting, is a jump. A
                // ball that cannot be reached at a plain run also earns it, because a player on
                // auto-pilot (phone motion) has no steering input to lean with.
                if (reactionLeft > 0 && !GoodJump)
                {
                    float need = goal.x - me.x;
                    bool leaned = Mathf.Abs(need) > .6f && MoveInput * Mathf.Sign(need) > TennisRules.JumpLean;
                    if (leaned || (AutoJumpAssist && TennisRules.EarnsAutoJump(plan)))
                    { GoodJump = true; GoodJumps++; reactionLeft = Mathf.Min(reactionLeft, TennisRules.JumpReaction); replanIn = 0; }
                }
                if (GoodJump) top = TennisRules.SprintSpeed;
                if (dashing) top = TennisRules.DashSpeed;
                if (reactionLeft <= 0 && !reactedCounted && plan.Found) { reactedCounted = true; if (plan.Reachable) ReachablePlans++; }
                if (reactionLeft > 0) goal = me + moveVelocity * .05f;    // still reading
            }
            else
            {
                // Recover to the middle: the baseline, or the net if they came in. Receiving, hold
                // the receiving position, which the player can walk to adjust before the serve.
                if (Flow == Phase.OpponentServe)
                {
                    receiveX = Mathf.Clamp(receiveX + PreServeNudge * PreServeWalk * dt, -TennisRules.CourtHalfWidth - 1.5f, TennisRules.CourtHalfWidth + 1.5f);
                    goal = new Vector2(receiveX, TennisRules.BaselineZ);
                    top = PreServeWalk;
                }
                else goal = DoublesRecovery(new Vector2(0, atNet && Flow == Phase.Rally ? TennisRules.NetZ : TennisRules.BaselineZ));
                if (Flow != Phase.OpponentServe) top = TennisRules.RunSpeed * .75f;
                PredictedInterceptX = -100;
            }
            if (overheadAttempted && Player.Swinging && Player.Kind == TennisActor.Stroke.Smash) goal = overheadStand;
            goal.x = Mathf.Clamp(goal.x, -TennisRules.CourtHalfWidth - 2.4f, TennisRules.CourtHalfWidth + 2.4f);
            goal.y = Mathf.Clamp(goal.y, -14.3f, -2.6f);
            MoveGoal = goal;
            // Tired legs are slower.
            if (!dashing) top *= TennisRules.StaminaSpeedFactor(Stamina);
            if (Player.GroundRecovering) top *= TennisRules.GroundRecoverySpeed;
            Vector2 gap = goal - me; float distance = gap.magnitude;
            float arrive = Mathf.Sqrt(2 * TennisRules.Deceleration * distance);
            Vector2 wanted = distance > .02f ? gap / distance * Mathf.Min(top, arrive) : Vector2.zero;
            bool tracked = PlayerUsesTrackedMovement && resetTimer <= 0;
            float assistedVelocity = 0;
            if (tracked) {
                float lateralTop = (Sprint ? TennisRules.SprintSpeed : TennisRules.RunSpeed) * TennisRules.StaminaSpeedFactor(Stamina);
                if (Player.GroundRecovering) lateralTop *= TennisRules.GroundRecoverySpeed;
                float assistWeight = Mathf.Clamp01(1 - Mathf.Abs(MoveInput) / .6f);
                float assistWanted = live && plan.Found && reactionLeft <= 0 ? wanted.x * assistWeight : 0;
                // A deliberate step takes priority immediately. Quiet hands let the
                // character run to its predicted racket contact, as the assist intends.
                trackedAssistVelocity = assistWeight <= 0 ? 0 : Mathf.MoveTowards(trackedAssistVelocity, assistWanted, dt * TennisRules.Acceleration);
                wanted.x = Mathf.Clamp(MoveInput, -1, 1) * lateralTop;
                // A live controller reversal is input, rather than the rival's human
                // reaction animation. Keep court speed bounded, respond within 120 ms.
                moveVelocity.x = Mathf.MoveTowards(moveVelocity.x, wanted.x, dt * 48f);
                moveVelocity.y = Mathf.MoveTowards(moveVelocity.y, wanted.y, dt * TennisRules.Acceleration);
                assistedVelocity = Mathf.Clamp(moveVelocity.x + trackedAssistVelocity, -lateralTop, lateralTop) - moveVelocity.x;
            } else {
                trackedAssistVelocity = 0;
                moveVelocity = Vector2.MoveTowards(moveVelocity, wanted, dt * TennisRules.Acceleration);
            }
            Vector2 next = me + moveVelocity * dt;
            float manualNextX = next.x;
            next.x += assistedVelocity * dt;
            if (!tracked && Vector2.Dot(goal - next, gap) < 0 && distance < .3f) { next = goal; moveVelocity = Vector2.zero; }
            float courtX = Mathf.Clamp(next.x, -TennisRules.CourtHalfWidth - 2.4f, TennisRules.CourtHalfWidth + 2.4f);
            if (courtX != next.x) { next.x = courtX; moveVelocity.x = 0; }
            if (tracked) AssistOffset += next.x - Mathf.Clamp(manualNextX, -TennisRules.CourtHalfWidth - 2.4f, TennisRules.CourtHalfWidth + 2.4f);
            LateralSpeed = (next.x - me.x) / dt;
            Player.transform.position = new Vector3(next.x, playerPosition.y, next.y);
        }

        void OnReplayPose(bool playing)
        {
            if (!playing) { banner.text = ""; resetTimer = Mathf.Max(resetTimer, .4f); return; }
            Player.RefreshArms(); Opponent.RefreshArms();
        }

        public void Step(float dt)
        {
            if (ControllerSetup) return;
            if (!Player || dt <= 0 || ReplayPlaying) return;
            TickAbilities(dt);
            contactHitter = null;
            DoublesPick();
            DoublesHandOver();   // (12-04: a ball that has got past the one it was going to is the other partner's)
            Player.Upright = Opponent.Upright = 0;   // only while being introduced
            // The tossing hand is only driven during a serve routine.
            if (!ServeLocked) Player.ReachTossHand(Vector3.zero, 0);
            if (Flow != Phase.OpponentServe) Opponent.ReachTossHand(Vector3.zero, 0);
            Vector3 playerPosition = Player.transform.position;
            if (MateLive) UpdateRemoteMate(dt);   // (four-phone doubles: our teammate's hero, where their phone has it)
            else if (Flow == Phase.PlayerServeToss)
            {
                // The toss is anchored to the release position. Continuing the walk-in
                // under it moves the racket away from that flight and manufactures a miss.
                LateralSpeed = 0; moveVelocity = Vector2.zero; serveWalkSpeed = 0;
            }
            else if (ServeLocked)
            {
                // Before the toss the player may walk along the baseline, within the half they
                // must serve from; once TOSS is pressed the feet are planted.
                float side = Mathf.Sign(TennisRules.ServerStanceX(true, Match.DeuceCourt));
                float nudge = windup < 0 && Flow == Phase.PlayerServeHold ? PreServeNudge : 0;
                serveX = side * Mathf.Clamp(side * (serveX + nudge * PreServeWalk * dt), .35f, TennisRules.CourtHalfWidth - .15f);
                // A walk, not a slide: ease up to walking pace and slow into the spot.
                float toSpot = Mathf.Abs(serveX - playerPosition.x);
                serveWalkSpeed = Mathf.MoveTowards(serveWalkSpeed, Mathf.Min(ServeWalkPace, Mathf.Sqrt(2 * 3f * toSpot)), dt * 4f);
                float planted = Mathf.MoveTowards(playerPosition.x, serveX, dt * Mathf.Max(serveWalkSpeed, .15f));
                LateralSpeed = (planted - playerPosition.x) / dt; moveVelocity = Vector2.zero;
                Player.transform.position = new Vector3(planted, playerPosition.y, Mathf.MoveTowards(playerPosition.z, -TennisRules.ServeDepth, dt * 4f));
            }
            else MovePlayer(dt, playerPosition);
            // Overhead positioning is assisted; the stroke starts only on confirmed player input.
            Stamina = TennisRules.StaminaStep(Stamina, moveVelocity.magnitude, dt);
            previousRacket = Player.SweetSpot.position;
            bool wasSwinging = Player.Swinging;
            // A provisional swing that is never confirmed or written off is dropped (a proven one is a real stroke).
            if (Player.Provisional && !swingProven && Player.SwingElapsed > .32f && !MateLive) Player.CancelSwing();
            ResolvePending(dt);
            Player.Advance(dt, LateralSpeed, moveVelocity.y);
            // Pose every step while the racket could meet the ball, so the swept contact test
            // sees the real racket path; otherwise once per rendered frame is enough.
            bool precise = Player.Swinging && incoming && !consumedStroke;
            if (precise) Player.Pose(); else posePending = true;
            if (wasSwinging && !Player.Swinging && !consumedStroke && Flow == Phase.Rally && incoming && !MateLive)
            { if (hud) hud.ShowCause(beatenBall ? "BEATEN" : "NO CONTACT"); Feedback = beatenBall ? "BEATEN — too far off on a ball you had to run for" : "WHIFF — time the swing to the bounce"; if (coach && NativeControlled) coach.Offer(TennisCoach.Tip.Whiff); Whiffed?.Invoke(); WhiffJuice(); if (Versus && !doublesClaimFrom) VersusSend(new VersusMessage { k = "whiff" }); }
            DoublesClaimStep();   // (12-04, a phone per player: our own swing at our teammate's ball is over)
            if (serveLaunchPending && !MateLive && !Player.Provisional && (!Player.Swinging || Player.ContactAge >= TennisRules.SweetTime - .002f)) LaunchServe();
            if (RemoteRival) UpdateRemoteOpponent(dt); else UpdateOpponent(dt);
            DoublesStep(dt);
            UpdateAttention();
            phaseTimer += dt;
            if (faultDelay > 0)
            {
                faultDelay -= dt;
                if (faultDelay <= 0)
                {
                    serveInFlight = false; phaseTimer = 0; serveTimer = 0; windup = -1; serveCommitted = false;
                    if (faultForOpponent) { Flow = Phase.OpponentServe; }
                    else Flow = Phase.PlayerServeHold;
                    if (fx) fx.Stream(BallPosition, false);
                    return;
                }
            }
            // A finished point keeps simulating: a ball called out should bounce away like a
            // real one instead of freezing where it landed.
            if (resetTimer > 0 && replayDue <= 0)
            {
                resetTimer -= dt;
                if (resetTimer <= 0)
                {
                    // A campaign match stays on its result until the phone moves on.
                    if (Flow == Phase.MatchOver) { /* Results wait for Rematch or Leave. */ }
                    else if (Versus && !VersusMayPlay(versusPoint)) { resetTimer = .0001f; return; }
                    else BeginPoint();
                    return;
                }
            }
            if (MateLive && ServeLocked) { MateServeStep(dt); return; }   // (our teammate's serve, from their phone)
            if (Flow == Phase.PlayerServeHold)
            {
                // Bounce the ball until TOSS is pressed, then raise the arm slowly and let go.
                float windStart = TennisRules.ServeTossDelay - TennisServeRoutine.WindUp;
                float routine;
                if (windup < 0)
                {
                    // The meter only appears once the server has walked in and planted at the line.
                    bool planted = ServeReady;
                    if (tossMeter && planted) tossMeter.Run(Player.transform.position);
                    else if (tossMeter && !planted) { tossMeter.Hide(); phaseTimer = 0; }
                    float loop = windStart + .6f;
                    routine = Mathf.Min(Mathf.Repeat(phaseTimer, loop), windStart - .001f);
                    if (serveWalkSpeed > .2f) routine = 0;   // carry the ball while walking in; bounce once planted
                    // Self-play tosses like a person: anywhere on the meter, rarely dead centre.
                    if (AutoToss && phaseTimer >= windStart) Toss(AutoPlay ? Mathf.Lerp(.3f, 1f, (float)random.NextDouble()) : 1);
                }
                else
                {
                    windup += dt;
                    routine = windStart + TennisServeRoutine.WindUp * Mathf.Clamp01(windup / TennisRules.ServeWindUp);
                }
                TennisServeRoutine.Pose(Player, routine, out Vector3 held, out Vector3 palm);
                previousBall = BallPosition; BallPosition = held; BallVelocity = Vector3.zero;
                Player.ReachTossHand(palm, 1);
                Player.Prepare(windup < 0 ? 0 : Mathf.Clamp01(windup / TennisRules.ServeWindUp) * .4f, false, true);
                if (windup >= TennisRules.ServeWindUp)
                {
                    Flow = Phase.PlayerServeToss; phaseTimer = 0; windup = -1; serveCommitted = false;
                    tossOrigin = TennisServeRoutine.Release(Player);
                    // A slow TV gets a slower fall from the top, so the swing the player times to the top they see still
                    // meets the ball (TennisRules.ServeFallGravity); the catch waits as long as that fall takes.
                    tossFall = TennisRules.ServeFallGravity(Lag, TossTop - (Player.ContactPoint(TennisActor.Stroke.Serve, false).y - tossOrigin.y), SpeedScale);
                    serveCatchAt = TennisRules.ServeCatch + Mathf.Sqrt(2 * TossTop / tossFall) - TennisRules.ServeApex;
                    if (juice && TossAccuracy >= .8f) juice.BeginTossCam(Player.transform, ball);
                    // Up and across to where the serve's strings will meet it as it comes down; a
                    // loose toss (the phone's meter off centre) wanders off that line.
                    Vector3 across = Player.ContactPoint(TennisActor.Stroke.Serve, false) - tossOrigin; across.y = 0;
                    float miss = TennisRules.TossError(TossAccuracy);
                    Vector3 wander = Player.transform.right * ((float)random.NextDouble() * 2 - 1) * miss
                                   + Player.transform.forward * ((float)random.NextDouble() * 2 - 1) * miss * .6f;
                    tossDrift = (across + wander) / ServeContactTime();
                    if (hud) hud.ShowServeMeter(true);
                    if (Versus) VersusSend(new VersusMessage { k = "toss", p = tossOrigin, d = tossDrift, acc = TossAccuracy, fall = tossFall });
                }
                return;
            }
            if (Flow == Phase.PlayerServeToss)
            {
                // Pure ballistic rise so the top, and therefore the power bar, is honest.
                previousBall = BallPosition;
                BallPosition = PlayerToss(phaseTimer);
                BallVelocity = TossVelocity(phaseTimer);
                if (hud && !serveCommitted) hud.SetServeMeter(TennisRules.ServePowerAt(phaseTimer - TennisRules.ServeApex), phaseTimer < TennisRules.ServeApex);
                // The body rises into the trophy position with the toss; the tossing arm points
                // at the ball until the racket arm swings.
                if (!Player.Swinging) Player.Prepare(Mathf.Clamp01(.4f + .6f * phaseTimer / TennisRules.ServeApex), false, true);
                Player.ReachTossHand(TennisServeRoutine.TossPalm(Player, phaseTimer), Player.Swinging ? 0 : 1);
                if (phaseTimer >= serveCatchAt && !serveLaunchPending && !Player.Swinging)
                {
                    // Never swung: catch it and bounce again. Not a fault.
                    Flow = Phase.PlayerServeHold; phaseTimer = 0; windup = -1; serveCommitted = false;
                    Feedback = "Caught it — press TOSS when ready"; Player.Prepare(0, false, true); if (juice) juice.EndTossCam();
                    if (Versus) VersusSend(new VersusMessage { k = "catch" });
                    if (hud) hud.ShowServeMeter(false);
                }
                return;
            }
            if (Flow == Phase.OpponentServe && RemoteRival) { RemoteServeStep(dt); return; }
            if (Flow == Phase.OpponentServe) {
                serveTimer+=dt;
                previousBall = BallPosition;
                if (serveTimer < TennisRules.ServeTossDelay)
                {
                    // The same routine as the player's: bounce, bounce, wind up.
                    TennisServeRoutine.Pose(Opponent, serveTimer, out Vector3 held, out Vector3 palm);
                    BallPosition = held; Opponent.ReachTossHand(palm, 1); Opponent.Prepare(0, false, true);
                    return;
                }
                float tossAge = serveTimer - TennisRules.ServeTossDelay;
                float toss=Mathf.Clamp01(tossAge/.85f);
                BallPosition=OpponentToss(toss);
                Opponent.ReachTossHand(TennisServeRoutine.TossPalm(Opponent, tossAge), Opponent.Swinging ? 0 : 1);
                if(tossAge<.67f) Opponent.Prepare(toss, false, true);
                if(tossAge>=.67f && !Opponent.Swinging)
                {
                    Opponent.Serve(.55f);
                    // The racket meets the toss where it will be at the strike: contact frame
                    // paced to land exactly on the launch below.
                    if (HonestContactEnabled) Opponent.PaceToContact(.85f - tossAge, .4f);
                    Opponent.GuideContact(OpponentToss(1), .85f-tossAge);
                }
                if(tossAge>=.85f) { if (HonestContactEnabled) Opponent.Pose(); BallPosition=Opponent.SweetSpot.position; Flow=Phase.Rally; phaseTimer=0; Opponent.ReachTossHand(Vector3.zero, 0); ServeFromOpponent(); }
                return;
            }
            SimulateBall(dt * VersusOutgoingRate);   // (1 but for our shot drawn towards a rival on another phone)
        }

        void SimulateBall(float dt)
        {
            if (RemoteRival && VersusHoldForRival()) return;   // our shot is on the rival's strings: their phone sends the return
            if (MateLive && VersusHoldForMate()) return;       // their shot is on our teammate's strings: their phone sends it
            Vector3 oldBall = BallPosition;
            previousBall = oldBall;
            Vector3 position = BallPosition, velocity = BallVelocity;
            TennisBall.Integrate(ref position, ref velocity, BallSpin, dt, ballCurve);
            BallPosition = position; BallVelocity = velocity;
            if (incoming && !consumedStroke && !beatenBall && Player.Swinging && !pending.Active && !MateLive && TennisRules.CrossStringBed(oldBall, BallPosition, previousRacket,
                Player.SweetSpot.position, Player.StringNormal, Player.StringRight, Player.StringUp, out var faceOffset))
            {
                float reach = Vector3.Distance(Player.transform.position + Vector3.up * 1.1f, BallPosition);
                float reachQuality = Mathf.Clamp01(1 - Mathf.Abs(reach - .85f) / .8f);
                var hit = TennisRules.Evaluate(Player.ContactAge, faceOffset, 1 - Mathf.Abs(LateralSpeed) / 10, reachQuality, Player.Power, Stamina);
                hitLateness = (Player.SignedRealTimeToContact - Player.HeldTotal - catchUpLate) / SpeedScale;
                float pressure = RallyPressure;
                if (pressure != 1) { hitLateness *= pressure; hit = TennisRules.Regraded(hit, hitLateness, Player.Power, Stamina); }
                if (hit.Contact) Strike(hit, faceOffset, true);
            }
            // Arcade reach assist: still requires a deliberate, timed swing near the ball.
            // Exact string contact above retains the best quality reward. A stretch lunge (BeginStretch) supplies extra reach.
            if(incoming && !consumedStroke && !beatenBall && Player.Swinging && !pending.Active && !MateLive && TennisRules.AssistedContact(oldBall,BallPosition,Player.transform.position,Player.ContactAge,Player.Overhead,out float assist,Player.Power)) {
                // Timed against the ball arriving beside the player (where the cue closes),
                // not the frame it first came within reach: the racket should reach its
                // contact point as the ball reaches the contact point.
                float ballDue=BallVelocity.z<-.5f ? TimeToPlane(Player.transform.position.z+.65f) : 0;
                // A held (early) swing is graded on when the player swung, not when it was let go.
                float late=(Player.SignedRealTimeToContact-Player.HeldTotal-catchUpLate-ballDue)/SpeedScale*RallyPressure;
                hitLateness=late;
                var hit = TennisRules.AssistedHit(late, assist, 1-Mathf.Abs(LateralSpeed)/10, Player.Power, Stamina);
                Vector2 where = TennisRules.PositionFace(BallPosition, Player.transform.position, Player.Overhead,
                    1 - Mathf.Abs(LateralSpeed) / 10);
                Strike(hit, where, false);
            }
            bool live = Flow == Phase.Rally && faultDelay <= 0;
            if (live && oldBall.z * BallPosition.z < 0)
            {
                float fraction = Mathf.Abs(oldBall.z / (BallPosition.z - oldBall.z));
                float height = Mathf.Lerp(oldBall.y, BallPosition.y, fraction);
                if (height < TennisRules.NetHeight && Mathf.Abs(BallPosition.x) < 6.4f)
                {
                    // Into the tape: the ball drops dead on the hitter's side.
                    BallPosition = new Vector3(BallPosition.x, height, oldBall.z > 0 ? .05f : -.05f);
                    BallVelocity = new Vector3(BallVelocity.x * .1f, 0, -BallVelocity.z * .08f);
                    sounds.Net();
                    // Score80 B: the tape is a comic beat -- a boing ring on the net, a NET! call and the hitter's slump.
                    if (fx) fx.NetHit(new Vector3(BallPosition.x, height, 0));
                    Netted?.Invoke(!incoming); if (juice) juice.Call("NET!");
                    if (serveInFlight) { serveInFlight = false; Feedback = "FAULT — net"; Fault(serveFromNearSide); }
                    else { Feedback = "NET"; AwardPoint(incoming); }
                }
            }
            if (BallPosition.y > .6f) voidJudged = false;
            bool overDeck = TennisVenue.OverDeck(BallPosition);
            // Sky and crater courts have an open edge: a ball that comes down beyond it is called
            // like any other bounce, but there is no floor to bounce off, so it falls away.
            if (BallPosition.y < TennisRules.BallRadius && BallVelocity.y < 0 && (overDeck || !voidJudged))
            {
                bounces++;
                if (incoming && bounces == 1) incomingBounceFromNet = Mathf.Abs(BallPosition.z);
                if (overDeck)
                {
                    BallPosition = new Vector3(BallPosition.x,TennisRules.BallRadius,BallPosition.z);
                    Vector3 bounced0 = BallVelocity; float spin0 = BallSpin;
                    fx.Bounce(BallPosition, bounced0, CourtDust);
                    squash = 1; squashAxis = Vector3.up;
                    sounds.Bounce(Mathf.Abs(bounced0.y) / 8f);
                    TennisBall.Bounce(ref bounced0, ref spin0, bounceRestitution);
                    BallVelocity = bounced0; BallSpin = spin0;
                }
                else voidJudged = true;
                if (live && bounces == 1)
                {
                    bool byPlayer = serveInFlight ? serveFromNearSide : !incoming;
                    bool farSide = byPlayer ? BallPosition.z > 0 : BallPosition.z < 0;
                    bool landedIn = farSide && (serveInFlight ? TennisRules.ServeIsIn(BallPosition, serveFromNearSide, Match.DeuceCourt) : RallyBounceIn(BallPosition));
                    Landed?.Invoke(byPlayer, landedIn, BallPosition, serveInFlight);
                    FrostbiteBounce(byPlayer);
                    // The rival's ball landing in on your side: a light knock in the hand as the TV shows it, the beat to swing off.
                    if (NativeControlled && !byPlayer && landedIn && overDeck) Haptics.Play(Haptics.Cue.Bounce, 1, Lag);
                }
                if (live)
                {
                    if (serveInFlight && bounces == 1)
                    {
                        // Serve: must clear the net into the diagonal service box.
                        serveInFlight = false;
                        if (!TennisRules.ServeIsIn(BallPosition, serveFromNearSide, Match.DeuceCourt))
                        {
                            Feedback = Mathf.Abs(BallPosition.z) > TennisRules.ServiceLine ? "FAULT — long" : "FAULT — wrong box";
                            Fault(serveFromNearSide);
                        }
                    }
                    else if (bounces == 1 && (incoming ? BallPosition.z > 0 : BallPosition.z < 0))
                    {
                        // First bounce on the hitter's own side: it never cleared the net.
                        Feedback = incoming ? "Opponent nets it" : "NET"; AwardPoint(incoming, incoming);
                    }
                    else if (!RallyBounceIn(BallPosition))
                    { Feedback = "OUT"; sounds.Call(false); AwardPoint(incoming); }
                    else if (bounces > 1)
                    {
                        // Second bounce on the opponent's side is the player's winner.
                        bool playerWins = BallPosition.z > 0;
                        Feedback = playerWins && serveFromNearSide && RallyShots <= 1 ? "ACE" : "DOUBLE BOUNCE";
                        AwardPoint(playerWins, playerWins);
                    }
                }
            }
            // The opponent reads the ball as it arrives and starts its swing so the racket
            // meets it: the return leaves from its strings at the contact frame, instead of the
            // old instant reply sent from wherever the ball happened to be.
            if (live && !Drill && !RemoteRival && !incoming && !opponentShot.Decided && BallVelocity.z > .5f)
            {
                float contactZ = Opponent.transform.position.z - .65f;
                float toArrive = TimeToPlane(contactZ);
                if (toArrive <= OpponentSwingLead || BallPosition.z > contactZ)
                {
                    // Returning the player's serve: the better the serve, the less of the court the
                    // opponent can cover and the more it is rushed. A perfect one can ace.
                    bool returningServe = RallyShots == 1 && serveFromNearSide;
                    float serveBite = returningServe ? lastServeQuality : 0;
                    // What makes this ball hard: its pace, the height it will be met at, and
                    // how well it was struck. The opponent misses only hard balls.
                    float ballSpeed = new Vector2(BallVelocity.x, BallVelocity.z).magnitude;
                    float pace = returningServe ? Mathf.InverseLerp(22, 52, ballSpeed) : Mathf.InverseLerp(16, 32, ballSpeed);
                    float metAt = PredictBall(Mathf.Max(0, toArrive)).y;
                    float height = metAt < .55f ? -Mathf.InverseLerp(.55f, .15f, metAt) : metAt > 1.7f ? Mathf.InverseLerp(1.7f, 2.6f, metAt) : 0;
                    // A great serve makes the return harder, but only by so much: the receiver's
                    // own skill (reach, read, hands) decides whether it comes back.
                    float struck = returningServe ? serveBite * .6f : LastWasSupercharged || ultimateBall ? 1 : LastHit.Quality;
                    if (ultimateBall) pace = 1;   // an ultimate is as hard to return for the AI as a supercharged ball, at top pace
                    float reach = Profile.Reach + (returningServe ? Profile.ReturnReach : 0);
                    var decision = TennisOpponent.Decide(Opponent.transform.position.x, BallPosition.x + BallVelocity.x * Mathf.Max(0, toArrive),
                        Player.transform.position.x, LateralSpeed, WeakSide(), Profile,
                        (float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(),
                        pace, reach, height, struck, returningServe, Player.transform.position.z, lastRivalLob,
                        TennisOpponent.RallyEase(RallyShots), TennisOpponent.Fatigue(RallyShots));
                    Feedback = decision.Label;
                    opponentMissReason = decision.Error ? decision.Reason : !decision.Reached ? null : opponentMissReason;
                    opponentShot = new OpponentShot { Decided = true, Decision = decision,
                        Spin = decision.Error ? 0 : decision.Spin };
                    // Forehand or backhand by where the ball will be when it is met, not where it is.
                    bool ballRight = PredictBall(Mathf.Max(0, toArrive)).x > Opponent.transform.position.x;
                    if (!decision.Reached)
                    {
                        // Just out of reach: it stretches for the ball anyway (the wide-reach clip; it used to dive),
                        // which sells the winner far better than standing and watching it go by.
                        if (Mathf.Abs(BallPosition.x - Opponent.transform.position.x) < Profile.Reach + 1.8f)
                            Opponent.Swing(.8f, ballRight != Opponent.LeftHanded, TennisActor.Stroke.Running);
                        sounds.Gasp(); AwardPoint(true, true);
                    }
                    else
                    {
                        Opponent.Swing(.62f, ballRight != Opponent.LeftHanded);
                        // Met where the ball passes closest to the swing's contact point.
                        float natural = Opponent.TimeToContact;
                        float lead = PlanContact(Opponent, natural * .6f, Mathf.Min(natural * 1.6f, .45f), out Vector3 meet);
                        Opponent.PaceToContact(lead); Opponent.GuideContact(meet, lead);
                    }
                }
            }
            if (live && !RemoteRival && !incoming && opponentShot.Decided && opponentShot.Decision.Reached && !opponentShot.Struck
                && (Opponent.ContactAge >= TennisRules.SweetTime - .002f || !Opponent.Swinging))
            {
                opponentShot.Struck = true;
                var decision = opponentShot.Decision;
                Opponent.Pose();
                Vector3 strings = Opponent.SweetSpot.position + Vector3.back * (TennisRules.BallRadius * 1.2f);
                float rivalGap = Vector3.Distance(strings, BallPosition);
                RecordGap(false, rivalGap);
                var ot = Opponent.transform;
                LastRivalStrike = $"gap={rivalGap:0.00} ballL={ot.InverseTransformPoint(BallPosition):F2} strL={ot.InverseTransformPoint(strings):F2} guideL={ot.InverseTransformPoint(Opponent.GuideBall):F2} ttc={Opponent.SignedTimeToContact:0.00} swing={Opponent.Swinging} kind={Opponent.Kind} bh={Opponent.Backhand}";
                // A rival that decided to play the ball plays it (2026-10-26). The honest-contact whiff gave the player
                // free points whenever the rival's animation fell short of a ball its decision had reached; whether a
                // ball comes back is the decision's call (reach, pace, stretch), never the animation's.
                if (rivalGap > RivalHonestGap) RivalWhiffs++;   // still counted: animation drift to fix, not a point
                BallPosition = previousBall = strings;
                if (juice) juice.EndLiveShot();   // 2C: the ball is coming at the player — play camera
                if (decision.Error && decision.Landing.z > 0)
                {
                    // Netted: struck into the tape, where it drops dead on its own side.
                    InjectBall(BallPosition, TennisRules.ShotVelocity(BallPosition, new Vector3(decision.Landing.x, TennisRules.NetHeight * .55f, 0), 18));
                    bounceRestitution = TennisFlight.Restitution;
                }
                else if (TennisAbilities.UltimatesEnabled && RivalUltimate >= 1)
                {
                    // Same rule as the player: a full meter fires on the next real contact.
                    RivalUltimate = 0; ultimateBall = true; rivalUltCharged = false;
                    SendFromOpponent(decision.Landing, decision.Speed, 0);
                    ballCurve = decision.Landing.x < 0 ? -4 : 4;
                    BallVelocity = TennisAbilities.CurveVelocity(BallPosition, decision.Landing, ballCurve);
                    if (ballTrail) { ballTrail.startWidth = .45f; ballTrail.startColor = new Color(.4f, .9f, 1f); }
                    if (juice) juice.UltimateHit(hud ? hud.OpponentName : "RIVAL", "Curveball");
                }
                else {
                    var rivalLanding = decision.Landing; var rivalKind = decision.Kind; float rivalSpeed = decision.Speed;
                    if (decision.Error && Doubles) rivalLanding = TennisDoubles.WidenMiss(rivalLanding);   // (wide stays wide of the tramlines)
                    if (!decision.Error) DoublesRivalVolley(ref rivalLanding, ref rivalKind, ref rivalSpeed);
                    SendFromOpponent(rivalLanding, rivalSpeed, opponentShot.Spin, rivalKind);
                    lastRivalLob = !decision.Error && rivalKind == TennisReturnKind.Lob;
                    RivalUltimate = 0; ultimateBall = false;
                    if (ballTrail) { ballTrail.startWidth = .12f; ballTrail.startColor = Color.white; }
                }
                flightGrade = Timing.Great; flightSuper = ultimateBall;
                QueueContactPresentation(Opponent, Timing.Great, ultimateBall); sounds.Rally = RallyShots; sounds.RivalHit(ultimateBall ? .9f : .6f); contactHitter = Opponent; OpponentStruck?.Invoke(); FrostbiteOpponentStruck();
                if (VersusCpuTeam) CpuTeamStruck();   // (12-05 online: the CPU team's shot goes to the friend's phone)
                sinceStrike = 0;
                Player.SplitStep();
                RallyShots++;
            }
            if (live && (BallPosition.z < -14 || BallPosition.y < -1))
            { Feedback = "MISSED IT"; AwardPoint(false); }
            if (fx) fx.Stream(BallPosition, LastWasSupercharged && !incoming && Flow == Phase.Rally);
        }

        void UpdateOpponent(float dt)
        {
            sinceStrike += dt;
            float opponentX;
            if (ServeLocked)
                opponentX = Mathf.MoveTowards(Opponent.transform.position.x,
                    TennisRules.ReceiverStanceX(true, Match.DeuceCourt), dt * Profile.Speed);
            else if (Flow == Phase.OpponentServe)
                opponentX = Mathf.MoveTowards(Opponent.transform.position.x,
                    TennisRules.ServerStanceX(false, Match.DeuceCourt), dt * Profile.Speed);
            else
            {
                // It reads the shot a beat late, then moves to where the ball will actually
                // arrive rather than chasing where it currently is.
                Vector3 arrival = BallPosition;
                bool ballComing = !incoming
                    && TennisRules.PredictLanding(BallPosition, BallVelocity, out arrival, BallSpin, ballCurve);
                if (ballComing && BallVelocity.z > .5f)
                {
                    // Where the ball will be when it reaches the hitting line, not where it
                    // bounces: a wide serve keeps travelling wide after the bounce.
                    float contactZ = Opponent.transform.position.z - .65f;
                    float cross = PredictBall(Mathf.Clamp(TimeToPlane(contactZ), 0, 2.5f)).x;
                    arrival.x = Mathf.Lerp(arrival.x, cross, .85f);
                }
                // Beside the ball, racket-side, not with it at the belly button.
                if (ballComing) predictedOpponentX = arrival.x + (arrival.x >= Opponent.transform.position.x ? -.65f : .65f);
                // Visible character: line up so the ball arrives at its strings for that wing
                // (the rival faces -z, so a ball at +x is on its backhand side).
                if (ballComing && HonestContactEnabled && Opponent.VisualContact != null)
                {
                    bool bh = (arrival.x >= Opponent.transform.position.x) != Opponent.LeftHanded;
                    predictedOpponentX = arrival.x - (Opponent.ContactPoint(TennisActor.Stroke.Drive, bh) - Opponent.transform.position).x;
                }
                bool returningServe = serveFromNearSide && RallyShots == 1;
                bool reading = ballComing && sinceStrike > (returningServe ? Profile.ReturnReaction : Profile.Reaction + TennisOpponent.RallyReadDelay);
                // doubles: until it reads the ball, it holds its place in the formation on its own half (singles: the middle)
                bool holdHome = Doubles && Flow == Phase.Rally && !reading;
                opponentX = TennisOpponent.Reposition(Opponent.transform.position.x, holdHome ? DoublesRecoveryX(predictedOpponentX) : predictedOpponentX, reading || holdHome, dt,
                    Profile.Speed * TennisRules.CourtMovementScale * (returningServe ? 1 : TennisOpponent.RallyLegs));
            }
            float opponentSpeed = (opponentX - Opponent.transform.position.x) / dt;
            // Behind the baseline to serve, back up to the rally position afterwards.
            float opponentZ = Mathf.MoveTowards(Opponent.transform.position.z, Flow == Phase.OpponentServe ? TennisRules.ServeDepth : DoublesHomeZ(Opponent), dt * 4f);
            Opponent.transform.position = new Vector3(opponentX,.035f,opponentZ);
            Opponent.Advance(dt, -opponentSpeed);
        }

        /// Where each player looks, and whether they are taking the racket back yet.
        void UpdateAttention()
        {
            bool ballLive = Flow == Phase.Rally || Serving;
            Player.LookAt(ballLive ? BallPosition : Opponent.transform.position + Vector3.up * 1.4f, ballLive ? 1 : .6f);
            Opponent.LookAt(ballLive ? BallPosition : Player.transform.position + Vector3.up * 1.4f, ballLive ? 1 : .6f);
            if (RemoteRival) UpdateRemoteAttention();
            if (Flow != Phase.Rally || Player.Swinging) { if (Flow == Phase.Rally) Player.Prepare(0, false); return; }
            // Take the racket back as the ball comes: preparation starts about 0.6s out and is
            // complete a quarter of a second before contact, as coaching describes.
            float prepare = 0;
            bool backhand = false;
            bool overheadLoad = false;
            // 11-19 (Adnan: "shouldn't load for a backhand then do an overhand"): a smash on its way loads the overhead itself
            // (racket straight up into the trophy, the other arm up at the ball), from ~1 s out and fully loaded when the swing is
            // due (TennisOverheads.ReadySwing); it used to prepare the ground-stroke wing and switch ~0.1 s before contact.
            if (TrackingOverhead && incoming)
            {
                overheadLoad = true;
                prepare = 1 - Mathf.Clamp01((overheadPlan.Time - TennisOverheads.ReadySwing) / .55f);
            }
            else if (incoming && BallVelocity.z < -.5f)
            {
                float toArrive = TimeToPlane(Player.transform.position.z + .6f);
                prepare = 1 - Mathf.Clamp01((toArrive - .25f) / .45f);
                bool leftSide = BallOnLeft(ContactOffset());
                preparedLeft = leftSide;
                backhand = leftSide != NativeSportsSession.Left;
            }
            Player.Prepare(prepare, backhand, false, overheadLoad);
            if (prepare > .3f && !overheadLoad && coach && NativeControlled) coach.Offer(backhand ? TennisCoach.Tip.Backhand : TennisCoach.Tip.FirstBall);
            if (RemoteRival) return;
            if (!incoming && BallVelocity.z > .5f)
            {
                float toArrive = TimeToPlane(Opponent.transform.position.z - .6f);
                bool oppBackhand = BallPosition.x > Opponent.transform.position.x;
                Opponent.Prepare(1 - Mathf.Clamp01((toArrive - .25f) / .45f), oppBackhand);
            }
            else Opponent.Prepare(0, false);
        }

        /// Benchmark driver: swing at the right moment for every ball.
        void DriveAutoPlay()
        {
            // A lob it can smash: smash it (12-02: it walked under every lob and waited for a swing that never came, so the doubles
            // proof lost each lob over its net player).
            if (TrackingOverhead) { if (!overheadAttempted && queuedOverheadPower < 0) TryTrackedOverhead(.8f); return; }
            if (overheadAttempted && incoming) return;
            if (AutoPlayLean && incoming && Flow == Phase.Rally && plan.Found)
                MoveInput = Mathf.Sign(plan.Point.x - Player.transform.position.x);
            if (Player.Swinging) return;
            if (Flow == Phase.PlayerServeToss && !serveCommitted && phaseTimer >= TennisRules.ServeApex - .18f + (float)random.NextDouble() * .3f)
            { BeginSwing(0, .3f, 1); RequestSwing(.8f, 0, .3f, 1); return; }
            if (Flow != Phase.Rally || !incoming || BallVelocity.z > -1) return;
            float toContact = TimeToPlane(Player.transform.position.z + .65f);
            // Self-play normally swings in a narrow band; with jitter (editor proof runs) it times each
            // ball like a person would, so routine, great and perfect hits all show up.
            if (autoSwingAt < 0) autoSwingAt = AutoPlayTimingJitter > 0 ? .15f + ((float)random.NextDouble() * 2 - 1) * AutoPlayTimingJitter : .2f;
            if (toContact < autoSwingAt && toContact > (AutoPlayTimingJitter > 0 ? .02f : .1f))
            {
                autoSwingAt = -1;
                float facing = BallOnLeft(ContactOffset()) ? -1 : 1;
                AimInput = (float)random.NextDouble() * 1.6f - .8f;
                BeginSwing(0, 0, facing); RequestSwing(.55f + (float)random.NextDouble() * .35f, 0, 0, facing);
            }
        }

        public static float AutoPlayTimingJitter = 0;
        float autoSwingAt = -1;
        struct OpponentShot { public bool Decided, Struck; public TennisReturn Decision; public float Spin; }
        OpponentShot opponentShot;
        /// How long before the ball arrives the opponent commits to its swing: its stroke
        /// reaches contact this long after it starts.
        const float OpponentSwingLead = .19f;

        /// A contact the phone has not yet confirmed. The swing started on onset; if the ball
        /// meets the racket before the phone confirms it, the hit is held here and credited
        /// the moment confirmation arrives (or the stroke proves itself, SwingProven) -- with the
        /// ball put back where it was struck and flown forward for the time that passed --
        /// instead of being lost.
        struct PendingHit { public bool Active; public TennisHit Hit; public Vector2 Face; public Vector3 At; public float Age, Lead; }
        PendingHit pending;
        /// Longest a contact may wait for confirmation (onset hold plus confirmation arc).
        public const float ConfirmGrace = .2f;
        /// Furthest the visible string-bed centre may be from the ball for a contact to count:
        /// about the hoop's half-width plus the ball. Beyond it the swing visibly missed.
        public const float HonestContactGap = .22f;
        /// Contacts where the visible racket was not at the ball (tests/proof). They still hit (see ResolvePending).
        public int HonestMisses { get; private set; }
        public float LastContactGap { get; private set; }
        public static bool InstantReplayEnabled = true;
        /// Shots in a rally that earn its last shot a replay.
        public const int ReplayRally = 8;
        /// How far the rival's visible strings may be from the ball before the contact is counted as animation drift
        /// (`RivalWhiffs`, for tuning). It no longer costs the rival the point.
        public const float RivalHonestGap = .26f;
        /// Rival contacts whose strings were further than `RivalHonestGap` from the ball (the ball is put on them anyway).
        public int RivalWhiffs { get; private set; }
        /// ULTIMATE meters, equal access: every real contact charges the hitter's meter (the player by
        /// the quality of the contact, the AI at the average of those rates). Players arm their selected
        /// ability at full meter; a qualifying real contact spends it. No shop or cosmetic gating.
        public float PlayerUltimate { get; private set; }
        public float RivalUltimate { get; private set; }
        public const float UltimateChargeLead = .14f;
        public const float UltimateSpeed = 1.3f, RivalUltimateGain = .075f;
        bool ultimateBall, playerUltCharged, rivalUltCharged;
        public string LastRivalStrike { get; private set; }
        static readonly bool HonestContactEnabled = System.Environment.GetEnvironmentVariable("HERO_BASELINE") != "1";
        /// Brief freeze on contact that sells the impact; scaled by how clean the hit was.
        float hitStop;
        TennisJuice juice;
        public TennisJuice Juice => juice;
        /// The rival struck the ball for real (strings met it): the rival's visuals key off this.
        public static event System.Action OpponentStruck;

        /// How late (real seconds; negative early) the swing that made the pending hit was.
        float hitLateness;
        // 11-28 rally skill gap (TennisRules.Pressure / AttackBall): the ball coming to the player, as the other racket sent it,
        // and where it first bounced (metres from the net; 0 before it has).
        float incomingPace, incomingBounceFromNet;
        /// This ball beat the player: they had to dash for it and their swing was badly off, so it gets past (no lob back).
        bool beatenBall;
        bool RallyRules => SwingAims && !Drill && !AimPractice;
        /// The pressure on the ball the player is about to hit: 1 normal, more for a fast ball or one dashed for, less for a sitter.
        public float RallyPressure => !RallyRules ? 1
            : TennisRules.Pressure(incomingPace, dashing, IncomingAttackBall, serveInFlight);
        bool IncomingAttackBall => TennisRules.AttackBall(incomingPace, incomingBounceFromNet);

        /// Longest a decided hit may let the ball fly on to meet the racket.
        const float MaxContactLead = .2f, MinContactLead = .05f;

        /// A hit has been decided. A ball that crossed the strings is struck where it is. An
        /// assisted hit is judged by timing and reach, before the racket has got there, so the
        /// ball flies on to the moment it passes where the swing will bring the strings: the
        /// swing is hurried to arrive then, and steered onto the ball. The ball leaves the
        /// strings the player sees it meet, instead of from thin air.
        void Strike(TennisHit hit, Vector2 faceOffset, bool onStrings)
        {
            // 11-28: dashed for and badly off: it gets past the racket (a sitter lob would hand back a ball the other player earned).
            if (RallyRules && dashing && !serveInFlight && !Player.Overhead && TennisRules.MistimedOut(hitLateness)) { beatenBall = true; return; }
            float lead = 0; Vector3 meet = BallPosition;
            if (!onStrings)
            {
                lead = PlanContact(Player, MinContactLead, Mathf.Clamp(Player.TimeToContact * 1.6f, MinContactLead, MaxContactLead), out meet);
                // Resolve one spatial contact at the planned meeting point. Guidance, grading,
                // launch and the hit map all use this same place on the racket.
                faceOffset = TennisRules.PositionFace(meet, Player.transform.position, Player.Overhead,
                    1 - Mathf.Abs(LateralSpeed) / 10);
                hit = TennisRules.AssistedHit(hitLateness, 1 - TennisRules.FaceError(faceOffset), 1, Player.Power, Stamina);
                Player.PaceToContact(lead); Player.GuideContact(meet, lead, faceOffset);
            }
            if (StrikeReady && lead <= 0) { ReturnBall(hit, faceOffset); return; }
            pending = new PendingHit { Active = true, Hit = hit, Face = faceOffset, At = meet, Age = 0, Lead = lead };
        }

        /// When, within the next few frames, the ball passes closest to where `actor`'s swing
        /// will put its strings; and where the ball is then.
        float PlanContact(TennisActor actor, float soonest, float latest, out Vector3 meet)
        {
            Vector3 aim = actor.AuthoredContact;
            Vector3 p = BallPosition, v = BallVelocity; float spin = BallSpin;
            float best = float.MaxValue, when = soonest; meet = p;
            for (float t = 0; t <= latest + 1e-4f; t += TennisBall.Step)
            {
                if (t >= soonest - 1e-4f)
                {
                    float d = (p - aim).sqrMagnitude;
                    if (d < best) { best = d; when = t; meet = p; }
                }
                TennisBall.Integrate(ref p, ref v, spin, TennisBall.Step, ballCurve);
                if (p.y < TennisRules.BallRadius && v.y < 0 && TennisVenue.OverDeck(p)) { p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, bounceRestitution); }
            }
            return when;
        }

        /// Seconds until the ball crosses z = `planeZ` on its present flight, bounces included. Distance over present speed
        /// (what every caller used until 2026-11-11) reads short while the ball is still in the air: the court takes almost
        /// half the pace off a rally ball at the bounce, so the swing cue closed early and the rival started its swing early.
        /// Negative once the ball is past the plane, as the straight-line form was; the straight line again if it never arrives.
        public float TimeToPlane(float planeZ)
        {
            Vector3 p = BallPosition, v = BallVelocity; float spin = BallSpin;
            if (Mathf.Abs(v.z) < .01f) return 9;
            float straight = (planeZ - p.z) / v.z;
            if (straight <= 0) return straight;
            bool forward = v.z > 0; int landed = 0;
            const float dt = TennisBall.Step * 2;
            for (float t = 0; t < 3f; t += dt)
            {
                float before = p.z;
                TennisBall.Integrate(ref p, ref v, spin, dt, ballCurve);
                if (forward ? p.z >= planeZ : p.z <= planeZ) return t + dt * Mathf.InverseLerp(before, p.z, planeZ);
                if (p.y < TennisRules.BallRadius && v.y < 0)
                {
                    if (!TennisVenue.OverDeck(p) || ++landed > 2) break;
                    p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, bounceRestitution);
                }
                if (forward ? v.z <= .01f : v.z >= -.01f) break;
            }
            return straight;
        }

        /// Where the ball will be `seconds` from now, bounces included.
        Vector3 PredictBall(float seconds)
        {
            Vector3 p = BallPosition, v = BallVelocity; float spin = BallSpin;
            for (float t = 0; t < seconds; t += TennisBall.Step)
            {
                TennisBall.Integrate(ref p, ref v, spin, TennisBall.Step, ballCurve);
                if (p.y < TennisRules.BallRadius && v.y < 0 && TennisVenue.OverDeck(p)) { p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, bounceRestitution); }
            }
            return p;
        }

        void ResolvePending(float dt)
        {
            if (!pending.Active) return;
            pending.Age += dt;
            if (System.Environment.GetEnvironmentVariable("HERO_DEBUG") == "1" && pending.Age <= dt + 1e-5f)
                Debug.Log($"[RallyDbg] start at={pending.At:F2} lead={pending.Lead:F3} strings={Player.SweetSpot.position:F2} planned={Player.AuthoredContact:F2} player={Player.transform.position:F2} kind={Player.Kind}");
            if (!Player.Swinging || (!StrikeReady && pending.Age > ConfirmGrace * SpeedScale))
            { pending.Active = false; Player.ReleaseContact(); return; }
            // Wait for confirmation (or a proven stroke, SwingProven), and for the ball to reach the racket.
            // The racket's last pose was a step ago, so the ball leaves one step after the lead:
            // on the frame the strings were posed on it.
            float due = pending.Lead > 0 ? pending.Lead + TennisBall.Step - 1e-4f : 0;
            if (!StrikeReady || pending.Age < due) return;
            pending.Active = false;
            // Honest contact: the visible strings (posed for this step) must be at the ball.
            float gap = Vector3.Distance(Player.StringPoint(pending.Face), pending.At);
            LastContactGap = gap;
            if (System.Environment.GetEnvironmentVariable("HERO_DEBUG") == "1") Debug.Log($"[RallyDbg] release gap={gap:F3} strings={Player.SweetSpot.position:F2} at={pending.At:F2} ttc={Player.SignedTimeToContact:F3}");
            // Wii Sports: a swing in the window always hits. A gap here is the animation's, not the player's: the ball
            // is put on the strings and counted for tuning (`HonestMisses`), never turned into a whiff (2026-10-26).
            if (gap > HonestContactGap && HonestContactEnabled) HonestMisses++;
            BallPosition = pending.At;
            ReturnBall(pending.Hit, pending.Face);
            // Fly the ball on for the time the confirmation took, so the shot is exactly where
            // it would have been had the phone confirmed instantly.
            Vector3 p = BallPosition, v = BallVelocity;
            for (float t = 0; t < pending.Age - due; t += TennisBall.Step) TennisBall.Integrate(ref p, ref v, BallSpin, TennisBall.Step, ballCurve);
            BallPosition = previousBall = p; BallVelocity = v;
        }

        /// How far the strings were from the ball at each contact, before it is placed on them
        /// (tests and tuning: a visible gap reads as a force field instead of a hit).
        public readonly ContactGaps PlayerGaps = new(), OpponentGaps = new();
        public sealed class ContactGaps
        {
            public int Count, Visible; public float Sum, Max;
            public float Mean => Count > 0 ? Sum / Count : 0;
            public void Add(float gap) { Count++; Sum += gap; Max = Mathf.Max(Max, gap); if (gap > .12f) Visible++; }
            public override string ToString() => $"n={Count} mean={Mean:0.00}m max={Max:0.00}m visible(>12cm)={Visible}";
        }
        /// Who struck the ball in the step just simulated (null otherwise); see UpdateBallVisual.
        TennisActor contactHitter;

        void RecordGap(bool player, float gap)
        {
            (player ? PlayerGaps : OpponentGaps).Add(gap);
            if (LogContactGaps) Debug.Log($"[Gap] {(player ? "P" : "O")} {gap:0.00} {(player ? Player : Opponent).Kind} ball={BallPosition} {(player ? Player : Opponent).GuideState}");
        }
        public static bool LogContactGaps;

        /// The court side (-1/+1 in x) of the player's weaker wing, from how often each side has
        /// broken down this match (with a small prior toward the backhand), 0 before any evidence.
        float WeakSide()
        {
            if (sideBalls[0] + sideBalls[1] + sideMisses[0] + sideMisses[1] < 4) return 0;
            float Rate(int i) => (sideMisses[i] + (i == 1 ? 1.2f : 1f)) / (sideBalls[i] + sideMisses[i] + 3f);
            bool backhandWeaker = Rate(1) >= Rate(0);
            float backhandSign = Player.LeftHanded ? 1 : -1;
            return backhandWeaker ? backhandSign : -backhandSign;
        }

        /// Which wing a ball at `ballX` is on for the player: 0 forehand, 1 backhand.
        int Wing(float ballX) => (ballX < Player.transform.position.x) != Player.LeftHanded ? 1 : 0;

        void ReturnBall(TennisHit hit, Vector2 faceOffset)
        {
            ballCurve = 0;
            sideBalls[Wing(BallPosition.x)]++;
            // The ball leaves from the strings. An assisted hit is judged by timing and reach,
            // so the ball can be up to a metre from the racket at that instant; launching it
            // from there read as a force field instead of a hit.
            Vector3 strings = Player.StringPoint(faceOffset) + Vector3.forward * (TennisRules.BallRadius * 1.2f);
            RecordGap(true, Vector3.Distance(strings, BallPosition));
            if (Vector3.Distance(strings, BallPosition) < 1.4f) BallPosition = previousBall = strings;
            squash = 1; squashAxis = Vector3.forward; contactHitter = Player;
            // 11-28: a clean overhead is a put-away (it used to be capped at 26 m/s, a rally ball); a sitter comes off faster too.
            bool attackBall = RallyRules && IncomingAttackBall && !serveInFlight;
            if(Player.Overhead) hit.Speed = hit.Quality >= .55f
                ? Mathf.Min(TennisRules.MaxRallySpeed, Mathf.Max(hit.Speed * TennisRules.SmashPace, TennisRules.FastRallyPace * 1.15f))
                : Mathf.Min(26,hit.Speed*1.1f);
            else if (attackBall && !StretchedSwing) hit.Speed = Mathf.Min(TennisRules.MaxRallySpeed, hit.Speed * TennisRules.AttackPace);
            // A stretched swing only gets the ball back: weak and loose (STRETCH REACH 2026-11-13, as the dive was).
            if(StretchedSwing)
            {
                hit.Quality=Mathf.Min(hit.Quality,TennisRules.StretchQualityCap);
                hit.Speed=TennisRules.ShotSpeed(hit.Quality,Player.Power,Stamina)*.85f;
                hit.ErrorDegrees+=3;
            }
            // 11-28: a ball the player had to dash for is got back, not hit: capped, slower, and it lands short (TennisRules).
            else if (RallyRules && dashing && !serveInFlight && !Player.Overhead && hit.Quality > TennisRules.DashQualityCap)
            {
                hit.Quality = TennisRules.DashQualityCap;
                hit.Speed = TennisRules.ShotSpeed(hit.Quality, Player.Power, Stamina) * TennisRules.DashPace;
            }
            // Grade spatial contact, then reward three clean contacts in a row.
            LastGrade = TennisRules.Grade(hit.Quality);
            flightGrade = LastGrade;
            LastFaceOffset = faceOffset;
            Streak = !StretchedSwing && TennisRules.Extends(LastGrade) ? Streak + 1 : 0;
            LastWasSupercharged = Streak >= TennisRules.SuperchargeStreak;
            flightSuper = LastWasSupercharged;
            hitStop = TennisRules.HitStopFor(LastGrade, LastWasSupercharged);
            if (LastWasSupercharged) { hit = TennisRules.Supercharge(hit); Streak = 0; }
            // Say which way a swing was off, so timing can be learned from each ball.
            string timingWord = TennisRules.TimingWord(hitLateness);
            string laneWord = SwingAims ? TennisRules.SwingSideWord(shotAimLocked ? lockedShotAim.x : AimInput) : "";
            lastGradeLine = (timingWord.Length > 0 ? timingWord + "  ·  " : "") + (laneWord.Length > 0 ? laneWord + "  ·  " : "")
                + $"{Player.StrokeLabel.ToUpperInvariant()}  ·  {hit.Speed * 3.6f:0} KM/H";
            if (hud) {
                hud.ShowGrade(LastGrade, LastWasSupercharged, lastGradeLine);
                hud.ShowCause(TennisRules.TimingWord(hitLateness));
            }
            if (hitMap) hitMap.Record(faceOffset, LastGrade, LastWasSupercharged);
            LastLateness = hitLateness;
            ExperienceTrace.Mark("tennis", "contact");
            ContactMade?.Invoke(new Vector2(faceOffset.x / TennisRules.StringHalfWidth, faceOffset.y / TennisRules.StringHalfHeight), LastGrade, LastWasSupercharged);
            FrostbiteContact();
            if (coach) { coach.Record(LastGrade); if (Hits >= 3 && NativeControlled) coach.Offer(TennisCoach.Tip.Timing); }
            LastHit = hit; Hits++; Returns++; consumedStroke = true; incoming = false; bounces = 0; opponentShot = default;
            sinceStrike = 0; opponentMissReason = null;
            serveInFlight = false; bounceRestitution=TennisFlight.Restitution;
            RallyShots++;
            overheadAttempted = false; TrackingOverhead = false; queuedOverheadPower = -1;
            // The swing picks the side, its timing (through quality) the depth and pace.
            // Explicit aim practice retains the lesson's target.
            // 11-17 (Andrew: shots "more accurate and not as random, more intentional from our movements"): the player's ball goes
            // exactly where the swing and its timing send it, no random scatter. The two draws are still taken so the shared random
            // sequence (online play, replays) stays in step; only their effect on the player's landing spot is gone.
            float rollX = (float)random.NextDouble() * 2 - 1, rollZ = (float)random.NextDouble() * 2 - 1;
            rollX = 0; rollZ = 0;
            float swingAim = shotAimLocked ? lockedShotAim.x : AimInput;
            Vector3 target = SwingAims
                ? TennisRules.SwingPlacement(swingAim, hit.Quality, rollX, rollZ, Player.Power, CourtSideline)
                : TennisRules.TimedPlacement(ShotAimTarget, hit.Quality, rollX, rollZ);
            // Badly timed: it sails out (TennisRules.OutTiming). Overheads keep their own rules.
            // Badly timed (TennisRules.OutTiming): a slow high lob into the middle, easy to hit back (11-16). Overheads keep their own rules.
            bool mistimedLob = SwingAims && !Player.Overhead && TennisRules.MistimedOut(hitLateness);
            if (mistimedLob) target = TennisRules.MistimedLob(swingAim, rollX, rollZ);
            else if (RallyRules && dashing && !serveInFlight && !Player.Overhead) target.z = Mathf.Min(target.z, TennisRules.ServiceLine + TennisRules.DashShort);
            BallSpin = mistimedLob ? 0 : SpinFor(Player.Kind, Player.Power);
            BallVelocity = mistimedLob
                ? TennisRules.RallyArcVelocity(BallPosition, target, TennisRules.MistimedLobPace, 0, TennisRules.MistimedLobClearance)
                : TennisRules.RallyVelocity(BallPosition,target,hit.Speed,BallSpin,hit.Quality);
            Feedback = $"{TennisRules.GradeLabel(LastGrade)} · {Player.StrokeLabel} · {hit.Label} · {hit.Speed*3.6f:0} km/h"
                + (Streak > 0 ? $"\n{Streak} clean in a row — {TennisRules.SuperchargeStreak - Streak} to supercharge" : "");
            ballRenderer.material.color = LastWasSupercharged ? new Color(.7f,1,1) : Color.Lerp(new Color(1,.8f,.7f), Color.white, hit.Quality);
            bool smash = Player.Kind == TennisActor.Stroke.Smash;
            // ULTIMATE (equal meter): fired on a real, confirmed contact once the meter is full.
            bool ult = TennisAbilities.UltimatesEnabled && UltimateArmed && EligibleUltimateContact && PlayerUltimate >= 1;
            if (ult)
            {
                PlayerUltimate = 0; ultimateBall = true; playerUltCharged = false;
                ApplySelectedUltimate(target, hit.Speed);
                UltimateArmed = false;
                if (ballTrail) { ballTrail.startWidth = .45f; ballTrail.startColor = new Color(1, .75f, .25f); }
            }
            else { PlayerUltimate = 0; ultimateBall = false; if (ballTrail) { ballTrail.startWidth = .12f; ballTrail.startColor = TennisRules.ContactColor(LastGrade); } }
            QueueContactPresentation(Player, LastGrade, LastWasSupercharged || ult, smash);
            if (smash) hitStop = Mathf.Max(hitStop, TennisRules.HeavyHitStop);
            if (juice && ult) { juice.UltimateHit(hud ? hud.PlayerName : "YOU", UltimateName); hitStop = Mathf.Max(hitStop, TennisRules.HeavyHitStop); }   // body + ball hold on the ultimate contact
            else if (juice && (smash || LastGrade >= Timing.Perfect || LastWasSupercharged)) juice.Trigger(smash ? TennisJuice.Beat.Smash : TennisJuice.Beat.Perfect, Player.transform, LastWasSupercharged);
            // Score80 C: the FOV pulse is for Perfect-class contact only (<= 2 deg), via Trigger / UltimateHit.
            if (LastWasSupercharged) Player.SetExpression(TennisActor.Expression.Surprised, .7f);
            else if (LastGrade >= Timing.Excellent) Player.SetExpression(TennisActor.Expression.Happy, .8f);
            sounds.Rally = RallyShots; sounds.Hit(LastGrade, Player.Power, smash);
            // In the hand when the phone's own swing reaches the ball, not when the game (a TV delay ahead of the picture) does.
            if (NativeControlled) StrikeFelt(TennisHitFeel.Rally(LastGrade, faceOffset, hitLateness, Player.Kind, Player.Power, Streak, LastWasSupercharged, RallyShots));
            // How late the player really was, before the TV delay was taken off: the lag learner's rally evidence.
            if (lagApplied >= 0 && !Player.Overhead) Learn(hitLateness + lagApplied - pictureCredit);
            lagApplied = -1;
            ExperienceTrace.Mark("tennis", "contact-channels-requested");
            Opponent.SplitStep(); shotAimLocked = false;
            if (Versus) hitQueued = true;
        }

        /// A called whiff: bigger than a routine hit (funny failure) — swish ring, dust, slide whistle,
        /// a short push-in with a touch of slow motion, and a WHIFF! banner.
        void WhiffJuice()
        {
            if (fx) fx.Whiff(Player.transform.position, Player.SweetSpot.position);
            if (sounds) sounds.Whiff();
            if (juice) juice.Trigger(TennisJuice.Beat.Whiff, Player.transform);
            if (NativeControlled) Haptics.Play(Haptics.Cue.Whiff);
        }

        /// Put a live rally ball in play. Clears the serve flag: a ball injected here is by
        /// definition not a serve, and leaving the flag set got the next bounce judged against
        /// the service box and faulted. The serve paths set the flag themselves afterwards.
        public void InjectBall(Vector3 position, Vector3 velocity)
        {
            ballCurve = 0;
            Flow = Phase.Rally; BallPosition = previousBall = position; BallVelocity = velocity; BallSpin = 0;
            incoming = true; shotAimLocked = false; bounces = 0; resetTimer = 0; consumedStroke = false; serveInFlight = false; faultDelay = 0;
            incomingPace = new Vector2(velocity.x, velocity.z).magnitude; incomingBounceFromNet = 0; beatenBall = false;
            serveLaunchPending = false; pending.Active = false;
            StartReading();
            if (ball) ball.position = renderedBall = position;
        }

        /// Start the next point from whichever end is serving.
        void BeginPoint() {
            DoublesBeginPoint();
            TennisConditions.Boundary(this);
            bool preserveEmote = pointEmoteChosen && Match.PlayerServes;
            var chosenEmote = pendingPointEmote;
            tauntHold = 0; playerWonPoint = false; pointEmoteChosen = false; pendingPointEmote = null;
            remoteTossed = false; mateTossed = false; holdingForRemote = heldThisContact = false; hitQueued = false;
            rivalPredicted = rivalServePredicted = false; rivalPredictedShot = -1;
            ResetPointAbilities();
            Player.GetComponentInChildren<HeroTennisDriver>()?.ResetForPoint(preserveEmote, chosenEmote);
            Opponent.GetComponentInChildren<HeroTennisDriver>()?.ResetForPoint();
            // A player who just served is now a receiver: no trophy pose or tossing
            // hand may carry into their normal two-handed ReadyIdle stance.
            Player.Prepare(0, false); Opponent.Prepare(0, false);
            Player.ReachTossHand(Vector3.zero, 0); Opponent.ReachTossHand(Vector3.zero, 0);
            AssistOffset = 0; trackedAssistVelocity = 0;
            lastRivalLob = false; serveOnsetPending = false; shotAimLocked = false;
            Stamina=1; SecondServe=false; consumedStroke=false;
            bounces=0; bounceRestitution=TennisFlight.Restitution; incoming=true; serveInFlight=false; faultDelay=0; serveLaunchPending=false;
            serveTimer=0; phaseTimer=0; BallVelocity=Vector3.zero; BallSpin=0; RallyShots=0; replayDue=-1;
            flightGrade = Timing.Great; flightSuper = false;
            resetTimer=0; LastWasSupercharged=false; sinceStrike=0; opponentMissReason=null;
            if (ballRenderer) ballRenderer.material.color=Color.white;
            if (ballTrail) ballTrail.Clear();
            matchPoint = IsMatchPoint(Match);
            if (crowd) crowd.Hush(matchPoint);
            if (audio) audio.OnPointStarting(Match, matchPoint);
            if (matchPoint) { banner.text = "MATCH POINT"; bannerUntil = HudClock.Now + 2.2f; }
            windup=-1; serveCommitted=false; ServeNudge=0;
            serveX=TennisRules.ServerStanceX(true, Match.DeuceCourt);
            receiveX=TennisRules.ReceiverStanceX(false, Match.DeuceCourt);
            if (Match.PlayerServes)
            {
                // Reset inside the existing point beat, before the serve is interactive.
                // Baseline nudges still use the normal walk after this planted starting pose.
                Player.transform.position = new Vector3(serveX, Player.transform.position.y, -TennisRules.ServeDepth);
                moveVelocity = Vector2.zero; serveWalkSpeed = 0; LateralSpeed = 0;
                Flow=Phase.PlayerServeHold;
                Player.Prepare(0, false, true);
                if (tossMeter && !MateLive) tossMeter.Run(Player.transform.position);   // (our teammate's serve: theirs to toss, on their phone)
                if (coach && NativeControlled && !MateLive) coach.Offer(TennisCoach.Tip.Serve);
                Feedback=$"Your serve to the {(Match.DeuceCourt ? "deuce" : "ad")} court — aim on your phone, press TOSS, swing at the top";
            }
            else
            {
                Flow=Phase.OpponentServe;
                // Stand the receiver where the serve is legally required to arrive; they are
                // free to move from there once the ball is live.
                Player.transform.position=new Vector3(
                    TennisRules.ReceiverStanceX(false, Match.DeuceCourt),
                    Player.transform.position.y, TennisRules.BaselineZ);
                moveVelocity=Vector2.zero;
                BallPosition=previousBall=Opponent.transform.TransformPoint(new Vector3(.35f,1.2f,.3f));
                ball.position=renderedBall=BallPosition;
                Feedback="Opponent serving — move into position, then swing";
            }
            ExperienceTrace.Mark("tennis", ServeReady ? "serve-ready" : "receive-ready");
            RecordingPointStarted?.Invoke();
        }

        /// Either player one point from the set.
        public static bool IsMatchPoint(TennisMatch m)
        {
            if (m.Complete) return false;
            bool Wins(bool player) { var copy = m; copy.AwardPoint(player); return copy.Complete; }
            return Wins(true) || Wins(false);
        }

        /// How long the results card waits for a swing before starting the next match itself.
        const float ResultsHold = 30f;
        void NewMatch() { GolfArcade.EnvironmentArt.DreamEnvironment.StartSession(UnityEngine.Random.Range(1,int.MaxValue)); ResetMatchAbilities(); matchReported = false; ResetMatchStats(); match = TennisMatch.New(true, MatchSets, MatchGames); sideMisses[0] = sideMisses[1] = sideBalls[0] = sideBalls[1] = 0; Hits=0; Misses=0; LongestRally=0; resetTimer=0; if (coach) coach.HideResults(); BeginPoint(); }

        /// Opponent's serve: varied between wide, body and T, sometimes faulted, and a slower
        /// kick serve second -- every serve used to land in the middle of the box.
        void ServeFromOpponent()
        {
            var plan = TennisOpponent.PlanServe(Match.DeuceCourt, SecondServe, Profile,
                (float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
            // Struck from above the head, like the player's, and lofted enough to clear.
            Vector3 start=Opponent.transform.position+Vector3.up*TennisRules.ServeContactHeight
                +Opponent.transform.forward*.28f;
            Vector3 strings=Opponent.SweetSpot.position+Vector3.back*(TennisRules.BallRadius*1.2f);
            if(Vector3.Distance(strings,start)<1.2f) start=strings;
            bounceRestitution=TennisBall.ServeRestitution;
            // Nearly every serve from a weaker opponent is returnable from where the player chose
            // to stand: if this one is not, ease it toward them and take pace off until it is.
            // The stronger the server, the more often the unreturnable one is let through, up to a cap
            // (TennisRules.MaxUnreturnableServes) so no rival turns the serve into a lottery.
            if (!plan.Fault && random.NextDouble() > TennisRules.UnreturnableServeShare(Profile.Skill))
            {
                Vector3 me = Player.transform.position;
                for (int i = 0; i < 14 && !TennisRules.ServeReachable(start, TennisRules.ServeVelocity(start, plan.Landing, plan.Speed, plan.Spin), plan.Spin, bounceRestitution, me.x, me.z); i++)
                {
                    plan.Landing = TennisRules.IntoServiceBox(Vector3.Lerp(plan.Landing, new Vector3(me.x, plan.Landing.y, plan.Landing.z), .2f), false, Match.DeuceCourt, .2f);
                    plan.Speed *= .95f;
                }
            }
            InjectBall(start,TennisRules.ServeVelocity(start,plan.Landing,plan.Speed,plan.Spin));
            BallSpin=plan.Spin;
            serveInFlight=true; serveFromNearSide=false;
            RallyShots = 1;
            QueueContactPresentation(Opponent, Timing.Great, false); sounds.RivalHit(.8f); contactHitter = Opponent; OpponentStruck?.Invoke(); FrostbiteOpponentStruck();
            if (VersusCpuTeam) CpuTeamStruck();   // (12-05 online: the CPU team's serve)
            Player.SplitStep();
        }

        /// Send the opponent's chosen shot on its way, guaranteed to clear the net so its
        /// intended target is the thing that decides the point.
        void SendFromOpponent(Vector3 landing, float speed, float spin, TennisReturnKind kind = TennisReturnKind.Drive)
        {
            bounceRestitution=TennisFlight.Restitution; serveInFlight=false;
            // A rally shot, not a serve: a real arc over the net (the flattest net-clearing line read as a laser).
            if (kind == TennisReturnKind.Lob) {
                InjectBall(BallPosition, TennisAbilities.LobVelocity(BallPosition, landing, TennisFlight.RivalLobApex));
                BallSpin = 0;
            } else {
                // A rally ball clears the tape by .4 m (2026-11-11; .9 on 10-26 for hang time) and reaches its bounce within
                // about a second, so it peaks near head height; the time to read it comes after the bounce (TennisFlight).
                float clearance = kind == TennisReturnKind.Drop ? .18f : TennisFlight.RivalNetClearance;
                if (kind != TennisReturnKind.Drop) speed = TennisFlight.RivalDrivePace(BallPosition, landing, speed);
                InjectBall(BallPosition, TennisRules.RallyArcVelocity(BallPosition, landing, speed, spin, clearance));
                BallSpin = spin;
            }
        }

        /// A ring on the court (the tutorial's targets), drawn like the aim ring.
        public LineRenderer MakeMarker(string label, Color color) => MakeLine(label, color, .09f);
        public static void DrawRing(LineRenderer line, Vector3 centre, float radius) => Ring(line, centre, radius);

        /// Hold a clean court between lesson attempts, independent of serving rules.
        public void PrepareLesson()
        {
            Flow = Phase.PointOver; resetTimer = 1e6f; faultDelay = 0; replayDue = -1;
            serveLaunchPending = serveInFlight = false; pending.Active = false;
            BallVelocity = Vector3.zero; BallPosition = new Vector3(0, -10, 0);
            moveVelocity = Vector2.zero; ServeNudge = 0; MoveInput = 0;
            Player.CancelSwing(); Opponent.CancelSwing();
            Player.transform.position = new Vector3(0, Player.transform.position.y, TennisRules.BaselineZ);
            Player.Prepare(0, false);
            if (ballTrail) ballTrail.Clear();
        }

        /// The coach feeds a ball to the player's forehand or backhand side (drills).
        public void Feed(bool backhandSide, float speed = 14f)
        {
            if (!Player || !Opponent) return;
            bool left = backhandSide != NativeSportsSession.Left;
            float x = Mathf.Clamp(Player.transform.position.x + (left ? -1.05f : 1.05f), -3.7f, 3.7f);
            Vector3 from = Opponent.transform.position + new Vector3(.3f, 1.15f, -.7f);
            Vector3 to = new Vector3(x, TennisRules.BallRadius, TennisRules.BaselineZ + 4.6f);
            Opponent.Swing(.45f, false, TennisActor.Stroke.Drive);
            RallyShots = 1; faultDelay = 0; serveInFlight = false; opponentShot = default;
            InjectBall(from, TennisRules.RallyVelocity(from, to, speed, .3f, .75f));
        }

        /// The player serves next (drills): a fresh serve from the deuce court.
        public void StartPlayerServe()
        {
            match.PlayerServes = true; match.PlayerPoints = match.OpponentPoints = 0;
            BeginPoint();
        }

        LineRenderer MakeLine(string label,Color color,float width) {
            var line=new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform); line.useWorldSpace=true;
            line.sharedMaterial=GolfArcade.Course.HoleView.Mat(color);
            line.startWidth=line.endWidth=width;
            line.numCapVertices=3; line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.positionCount=33; return line;
        }

        /// The aim ring (12-03: no predicted-landing ring any more; nothing marks where the ball will land, the chase camera
        /// still frames it).
        void UpdateTrajectory() {
            // The aim ring is the player's chosen target. With motion play the swing itself aims (the racket
            // face at contact), so there is nothing meaningful to show before it; touch and keyboard aim ahead.
            // (motion aim practice too: the swing's direction aims, so a ring following the phone's pointing would teach the wrong thing)
            bool aimsAhead = !NativeControlled || NativeSportsSession.Touch;
            bool showAim = (Flow == Phase.Rally && incoming && aimsAhead) || Flow == Phase.PlayerServeHold || Flow == Phase.PlayerServeToss;
            aimRing.enabled = showAim;
            if (!showAim) return;
            // In a rally the ring shows where a clean hit with the current aim lands (timing sets the depth).
            Vector3 target = Flow == Phase.Rally
                ? (SwingAims ? TennisRules.SwingPlacement(shotAimLocked ? lockedShotAim.x : AimInput, .9f, 0, 0, -1, CourtSideline) : ShotAimTarget)
                : TennisRules.ServeAimPoint(ServeAim, true, Match.DeuceCourt);
            target.y=.06f;
            Ring(aimRing, target, .4f);
        }

        static void Ring(LineRenderer line, Vector3 centre, float radius) {
            for(int i=0;i<33;i++) {
                float angle=i*Mathf.PI*2/32;
                line.SetPosition(i,centre+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius);
            }
        }

        /// Draw the ball between the last two simulation steps. Physics runs at a fixed
        /// 120Hz, the display at its own rate; interpolating by the leftover step fraction
        /// removes the judder without the lag the old exponential smoothing added.
        Timing flightGrade = Timing.Great;
        bool flightSuper;

        void UpdateBallVisual()
        {
            if (!ball) return;
            float alpha = ManualSimulation ? 1 : Mathf.Clamp01(accumulator * 120f);
            renderedBall = Vector3.LerpUnclamped(previousBall, BallPosition, alpha) + VersusBallOffset();
            // The frame of a contact (and any hit-stop after it) shows the ball on the face that
            // struck it, leaving the way it was hit.
            if (contactHitter && BallVelocity.sqrMagnitude > .01f)
                renderedBall = contactHitter.StringPoint(contactHitter == Player && Player.Kind != TennisActor.Stroke.Serve ? LastFaceOffset : Vector2.zero) + BallVelocity.normalized * (TennisRules.BallRadius * 1.1f);
            ball.position = renderedBall;
            // Squash and stretch: flattened for a few frames against whatever it just hit,
            // and drawn out a little along its flight at pace. Cheap, and it is most of what
            // makes contact read as contact.
            squash = Mathf.MoveTowards(squash, 0, Time.deltaTime / .09f);
            float speed = BallVelocity.magnitude;
            float stretch = 1 + Mathf.Clamp01((speed - 12) / 30f) * .35f;
            Vector3 along = speed > .5f ? BallVelocity / speed : Vector3.up;
            Vector3 shapeAxis = squash > .01f ? squashAxis : along;
            float lengthwise = squash > .01f ? 1 - .38f * squash : stretch;
            float across = squash > .01f ? 1 + .22f * squash : 1 / Mathf.Sqrt(stretch);
            ball.rotation = Quaternion.FromToRotation(Vector3.up, shapeAxis);
            ball.localScale = new Vector3(across, lengthwise, across) * (TennisRules.BallRadius * 2);
            // Preserve the confirmed contact tier throughout its outgoing flight.
            // Opponent/serve trails reset to cream; supercharge remains cyan.
            float heat = Mathf.Clamp01((speed - 15) / 20f);
            Color head = flightSuper && Flow == Phase.Rally ? new Color(.45f, .95f, 1f)
                : TennisRules.ContactColor(Flow == Phase.Rally && !serveInFlight ? flightGrade : Timing.Great);
            head.a = Mathf.Lerp(.45f, .8f, heat);
            ballTrail.startColor = head; ballTrail.endColor = new Color(head.r, head.g, head.b, 0);
            ballTrail.time = Mathf.Lerp(.14f, .26f, heat) * (LastWasSupercharged && !incoming ? 1.6f : 1f);
            // Spin on the felt: rolls forward for topspin, backward for slice, and a little
            // with flight regardless, so a flat ball is not frozen.
            Vector3 travel = new Vector3(BallVelocity.x, 0, BallVelocity.z);
            if (travel.sqrMagnitude > .25f)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, travel.normalized);
                float rate = (BallSpin * 3600f + travel.magnitude * 40f) * Time.deltaTime;
                ballSpinner.rotation = Quaternion.AngleAxis(rate, axis) * ballSpinner.rotation;
            }
        }

        /// The timing cue: a ring on the ball that closes to the moment to START the swing
        /// (the stroke then reaches contact as the ball arrives). Makes timing learnable at a
        /// glance, the way a rhythm game does, without adding anything to the court.
        /// CueLead is the stroke's own time from the start of the swing to contact (with the
        /// phone's onset detection), so a swing started as the cue closes meets the ball as it
        /// arrives beside the player -- exactly what the timing grade scores.
        public static readonly float CueLead = TennisRules.SweetTime * Mathf.Lerp(.58f, .40f, .65f) / TennisRules.StrokeDuration
            + TennisRules.ServeOnsetLatency * GameSpeed;
        public const float CueSpan = 1.0f;
        void UpdateCue()
        {
            if (!fx) return;
            var cam = GameplayCamera;
            if (MateLive && ServeLocked)
            {
                // our teammate serves: their toss's cue, and only on one shared TV where this half is their view (12-03)
                float ideal = TennisRules.ServeApex + TennisRules.ServeOnsetLatency, age = MateTossAge;
                fx.Cue(VersusSplit && mateTossed && !Player.Swinging && age < ideal + .12f, renderedBall, cam, Mathf.Clamp01((ideal - age) / .6f));
                if (hud) hud.SwingCue(false, 1);
                return;
            }
            if (Flow == Phase.PlayerServeToss && !Player.Swinging && !serveLaunchPending)
            {
                float ideal = TennisRules.ServeApex + TennisRules.ServeOnsetLatency;
                fx.Cue(phaseTimer < ideal + .12f && !FrostbiteNoRings, renderedBall, cam, Mathf.Clamp01((ideal - phaseTimer) / .6f));
                if (hud) hud.SwingCue(false, 1);
                return;
            }
            bool show = Flow == Phase.Rally && incoming && !Player.Swinging && faultDelay <= 0 && BallVelocity.z < -1;
            float toContact = show ? TimeToPlane(Player.transform.position.z + .65f) : 0;
            show &= toContact > .05f && toContact < CueLead + CueSpan;
            float closing = Mathf.Clamp01((toContact - CueLead) / CueSpan);
            // one TV, two players: a ball going to the other player gets their cue, in their half (12-03: it never had one)
            if (!show && VersusRivalCue(out float rivalClosing))
            {
                fx.Cue(true, renderedBall, rightCamera, rivalClosing);
                if (hud) hud.SwingCue(false, 1);
                return;
            }
            fx.Cue(show && !FrostbiteNoRings, renderedBall, cam, closing);   // (candy cane racket: no circle round the ball)
            if (hud) hud.SwingCue(show, closing);
        }

        /// Selected by the native Settings → Display control; chase is the default for new sessions.
        public bool ElevatedCamera { get; set; }
        Vector3 cameraLook; bool cameraFramed;
        /// Seconds of opening flyover left: the camera sweeps in over the resort to the
        /// player before the first serve. Game time, so it waits while the session is paused.
        TennisPresentation presentation;
        public const float IntroSeconds = TennisPresentation.FullLength;
        /// Play runs this much faster than real time: balls, feet and strokes alike. The
        /// phone's latencies are real seconds and are converted wherever they meet game time.
        /// 1.1 (it was 1.2): every ball arrives ~9% later in real time, so the TV's delay and the
        /// player's own reaction take a smaller bite out of it, while play still feels brisk.
        public const float GameSpeed = 1.1f;
        /// The serve is the slowest part of the game: dribble, the slow rise of the arm and the
        /// high toss play at ServePace, and the rally returns to full pace once the ball is struck.
        bool SlowServe => Flow == Phase.PlayerServeHold || Flow == Phase.PlayerServeToss || Flow == Phase.OpponentServe;
        float Pace => AimPractice ? .85f : SlowServe ? TennisRules.ServePace : GameSpeed;
        float SpeedScale => ManualSimulation ? 1 : Pace;
        public bool IntroPlaying => presentation && presentation.Playing && !ManualSimulation && !AutoPlay;
        bool cutHeld, juiceAttached;
        void UpdateCamera(bool immediate)
        {
            var camera = GameplayCamera ? GameplayCamera : Camera.main; if (!camera || !Player) return;
            Vector3 viewBall = ReplayPlaying && ball ? ball.position : BallPosition;
            Vector3? cameraLanding = !ReplayPlaying && Flow == Phase.Rally && incoming && faultDelay <= 0
                && TennisRules.PredictLanding(BallPosition, BallVelocity, out var predicted, BallSpin, ballCurve)
                && RallyBounceIn(predicted) ? predicted : null;
            var framed = CameraActor;
            Vector3 target, look; float fov;
            // 12-04 doubles: the court view behind the whole team (TennisDoublesCamera); singles keeps its chase camera
            bool courtView = DoublesCourtView;
            // 12-05: Wii Sports' camera is tennis's camera everywhere (TennisWiiCamera): whole screen, every split half, the intro
            // landing on it. Replays keep their own chase of the ball.
            bool wii = TennisWiiCamera.On && !ReplayPlaying;
            if (wii) {
                StepWii(immediate);
                var p = TennisWiiCamera.For(0, wiiNear, camera.aspect);
                target = p.position; look = p.look; fov = p.fov;
            }
            else if (courtView) TennisDoublesCamera.Frame(nearTeam[0].transform.position, nearTeam[1].transform.position, viewBall, camera.aspect, out target, out look, out fov);
            else TennisShoulderCamera.Frame(framed.transform.position, framed.LeftHanded, viewBall,
                Flow == Phase.Rally && incoming && TrackingOverhead, camera.aspect, out target, out look, out fov,
                ElevatedCamera, cameraLanding);
            if (IntroPlaying && presentation.Drive(camera, target, look, fov, calibration != null ? 0 : Time.deltaTime)) { cameraFramed = false; return; }
            if (presentation && presentation.Playing) presentation.Finish();
            if (juice) { juice.BallLive = Flow == Phase.Rally; juice.NoteBallVelocity(BallVelocity); juice.EndLiveShot(); }
            // 12-05 one shared TV: the left half's whole-court camera, locked (TennisGame.Split, SplitCourtCamera)
            // 12-05 step 3: a game / set / match on the whole TV, or an ace / winner cut in on this half, on the winners
            if (SplitMomentShot(0, camera.aspect, out var moment)) { Place(camera, moment); cameraFramed = false; return; }
            if (wii) { camera.transform.position = target; camera.transform.LookAt(look); camera.fieldOfView = fov; cameraLook = look; cameraFramed = true; return; }
            if (SplitCourtView) { StepSplitDrift(); Place(camera, TennisSplitCamera.For(0, camera.aspect, splitDriftNear)); cameraFramed = false; return; }
            splitDriftSet = false;
            float rate = 1 - Mathf.Exp(-Time.deltaTime * (courtView ? DoublesCameraRate : 9));
            bool snap = immediate || !cameraFramed;
            camera.transform.position = snap ? target : Vector3.Lerp(camera.transform.position, target, rate);
            cameraLook = snap ? look : Vector3.Lerp(cameraLook, look, rate);
            if (courtView) fov = doublesFov = snap ? fov : Mathf.Lerp(doublesFov, fov, rate);   // (the lens widens smoothly, never in a step)
            camera.fieldOfView = fov;
            camera.transform.LookAt(cameraLook);
            cameraFramed = true;
        }

        void BuildHud()
        {
            var canvas = new GameObject("Tennis HUD").AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280,720);
            var font = Resources.Load<Font>("Tennis/UI/Fonts/Rubik-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Text Label(string name, Vector2 anchor, Vector2 size, Vector2 offset, int fontSize)
            {
                var go = new GameObject(name); go.transform.SetParent(canvas.transform,false);
                var text = go.AddComponent<Text>(); text.font = font; text.fontSize = fontSize; text.color = Color.white;
                text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
                var rect = text.rectTransform; rect.anchorMin = rect.anchorMax = anchor; rect.pivot = anchor; rect.sizeDelta = size; rect.anchoredPosition = offset;
                foreach (var d in new[] { new Vector2(2,-2), new Vector2(-2,2) }) { var o = go.AddComponent<Outline>(); o.effectColor = TennisHud.Navy; o.effectDistance = d; }
                go.AddComponent<Shadow>().effectDistance = new Vector2(0,-3.5f); return text;
            }
            hud = gameObject.AddComponent<TennisHud>();
            hud.Build(canvas);
            // Tracking and pause notices only; everything else the HUD shows graphically.
            status = Label("Tracking notice",new Vector2(.5f,1),new Vector2(900,40),new Vector2(0,-24),20);
            status.color = new Color(1,.78f,.35f); status.text = "";
            banner = Label("Moment banner",new Vector2(.5f,1),new Vector2(700,60),new Vector2(0,-64),34);
            banner.text = ""; banner.color = new Color(1,.9f,.55f);
            flash = new GameObject("Supercharge flash").AddComponent<Image>();
            flash.transform.SetParent(canvas.transform, false); flash.raycastTarget = false;
            flash.rectTransform.anchorMin = Vector2.zero; flash.rectTransform.anchorMax = Vector2.one;
            flash.rectTransform.offsetMin = flash.rectTransform.offsetMax = Vector2.zero;
            flash.color = new Color(.85f, 1, 1, 1); flash.canvasRenderer.SetAlpha(0);
            hitMap = gameObject.AddComponent<TennisHitMap>();
            hitMap.Build(canvas, hud.MatchLayer);
            coach = gameObject.AddComponent<TennisCoach>();
            coach.Build(canvas);
        }

        // HUD text is rebuilt only when what it shows changes. Rebuilding strings every frame
        // was a steady source of garbage and forced a canvas rebuild every frame.
        string shownPause, shownWarning; float bannerUntil;

        void UpdateHud()
        {
            hud.Refresh(this);
            status.enabled = !ScoreOnlyText || Time.timeScale == 0;
            banner.enabled = !ScoreOnlyText;
            string pause = NativeControlled ? NativeSportsSession.PauseReason : null;
            string warning = NativeControlled ? NativeSportsSession.TrackingWarning : null;
            if (!ReferenceEquals(pause, shownPause) || !ReferenceEquals(warning, shownWarning))
            {
                shownPause = pause; shownWarning = warning;
                status.text = !string.IsNullOrEmpty(pause) ? pause : warning ?? "";
            }
            if (banner.text.Length > 0 && HudClock.Now > bannerUntil && !ReplayPlaying) banner.text = "";
            float f = fx ? fx.Flash * .25f : 0;   // Phase 4: a lift, never a white-out of the hero
            if (Mathf.Abs(f - shownFlash) > .002f) { shownFlash = f; flash.canvasRenderer.SetAlpha(f); }
        }
    }
}
