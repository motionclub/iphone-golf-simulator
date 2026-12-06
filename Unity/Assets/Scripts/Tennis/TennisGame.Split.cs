using GolfArcade.Multiplayer;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
namespace GolfArcade.Tennis {
    /// One TV, two players: the display is split down the middle and each half shows the whole court from behind that player's baseline
    /// (placements from TennisSplitCamera). Only the phone that has the TV and views the match as "split" builds this; the single
    /// shared view stays as the fallback (set SplitScreen to false).
    public sealed partial class TennisGame {
        /// False falls back to one camera for both players.
        public static bool SplitScreen = true;
        /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 1): in a split, each half shows the whole court from high behind that player's
        /// baseline (TennisSplitCamera), locked for the rally and the two halves exact mirrors, as the motion tennis games do. Before,
        /// each half ran single player's chase camera (made for a whole 16:9 screen): ~45 % sky, a sideline and the partner cut off,
        /// the halves moving on their own. The Chase / Elevated setting still applies to a full screen. Off: SPLIT_COURT=0.
        public static bool SplitCourtCamera = System.Environment.GetEnvironmentVariable("SPLIT_COURT") != "0";
        /// 12-05 (step 2): one HUD shared by both halves (TennisSplitHud: one score bug on the seam, banners across both halves, each
        /// half's name tag and colour); each half's own HUD keeps only that player's serve meter, swing cue and shot grade. Before,
        /// each half had a whole single-player HUD: two scoreboards, two of every banner. Off: SPLIT_HUD=0.
        public static bool SplitSharedHud = System.Environment.GetEnvironmentVariable("SPLIT_HUD") != "0";
        /// 12-05 (step 3): game, set and match go full screen on one camera on the winners, then the split comes back; an ace or
        /// winner cuts in on the scorer's half only; every layout change happens behind shutters (SplitLayoutSwitch, 0.25 s).
        /// Off: SPLIT_SET_PIECES=0 (the intro still goes full screen, with a straight cut as before).
        public static bool SplitSetPieces = System.Environment.GetEnvironmentVariable("SPLIT_SET_PIECES") != "0";
        /// 12-05 (step 3): a dark navy seam with a tab of each player's colour; before, a bright 5 px white line. Off: SPLIT_SEAM=0.
        public static bool SplitNavySeam = System.Environment.GetEnvironmentVariable("SPLIT_SEAM") != "0";
        readonly SplitLayoutSwitch splitLayout = new();
        TennisSplitWipe splitWipe; bool splitBegun;
        /// 12-05 (step 4): the navy bars above and below the halves on a display narrower than 4:3.
        RectTransform[] splitBars;
        /// A full-screen moment starts this long after the point is called, so the last ball is seen landing in the halves.
        const float MomentDelay = .3f;
        /// An ace / winner cut-in: from this long after the call, for at most this long (and never into the next serve).
        const float CutInDelay = .2f, CutInLength = 1.15f;
        int cutInSide = -1; string cutInCall, cutInWho; float cutInFrom = -1;
        /// Tests: the layout on screen (true = the halves) and how closed the shutters are.
        public bool SplitLayoutShown => splitLayout.Split;
        public float SplitWipeCover => splitLayout.Cover;
        public int SplitCutInSide => cutInSide >= 0 && CutInLive ? cutInSide : -1;

        /// True while the match wants one camera on the whole TV: the intro, a replay, and (step 3) game, set and match.
        bool SplitWantsFullScreen
        {
            get
            {
                if (IntroPlaying || (presentation && presentation.Playing) || ReplayPlaying) return true;
                return SplitSetPieces && FullScreenMoment;
            }
        }
        bool FullScreenMoment => (Flow == Phase.PointOver || Flow == Phase.MatchOver) && pointBeatElapsed >= MomentDelay
            && (pointBeatName == "MatchEnd" || ((pointBeatName == "Game" || pointBeatName == "Set") && pointBeatElapsed < pointBeatDuration));
        bool CutInLive => cutInSide >= 0 && Flow == Phase.PointOver && pointBeatElapsed >= cutInFrom && pointBeatElapsed < cutInFrom + CutInLength;

        /// The layout this frame, through the shutters (and the shutters drawn).
        bool StepSplitLayout()
        {
            bool want = !SplitWantsFullScreen;
            if (!SplitSetPieces) { splitLayout.Reset(want); if (splitWipe) splitWipe.Show(0); return want; }
            // (until the intro has started, or play has, the layout follows at once: a match does not open on a wipe into its intro)
            splitBegun |= IntroPlaying || Flow == Phase.Rally || (Versus && versusStarted);   // (not any full screen: a loading flyover before the lobby's start is not the intro)
            if (!splitBegun) { splitLayout.Reset(want); if (splitWipe) splitWipe.Show(0); return want; }
            bool split = splitLayout.Step(want, Time.unscaledDeltaTime);
            if (!splitWipe) splitWipe = TennisSplitWipe.Create(rightCamera ? rightCamera.targetDisplay : splitCamera ? splitCamera.targetDisplay : 0);
            splitWipe.Show(splitLayout.Cover);
            return split;
        }

        /// A point was called (AwardPoint): an ace or a winner cuts in on the scorer's half. Not when the point also wins a game, set
        /// or the match (the whole screen goes to the winners then).
        void SplitPointMoment(bool toPlayer, bool winner, string call)
        {
            cutInSide = -1;
            if (!SplitSetPieces || !(VersusSplit) || pointBeatName != "Point") return;
            bool ace = call != null && call.StartsWith("ACE");
            // (our player beaten: the other player's winner, an ace when the serve never came back: VersusPointCalled's rule)
            bool theirs = !toPlayer && call != null && (call.StartsWith("DOUBLE BOUNCE") || call.StartsWith("MISSED") || call.StartsWith("WHIFF"));
            if (!(toPlayer && (winner || ace)) && !theirs) return;
            cutInSide = toPlayer ? 0 : 1;
            cutInCall = (toPlayer ? ace : RallyShots <= 1) ? "ACE!" : "WINNER!";
            cutInWho = toPlayer ? (hud ? hud.ShownPlayerName : "") : (rightHud ? rightHud.ShownPlayerName : "");
            cutInFrom = CutInDelay;
        }

        /// The camera for a set piece or a cut-in on half `side` (0 the TV phone's team at the near end, 1 the other), if one is on.
        bool SplitMomentShot(int side, float aspect, out TennisSplitCamera.Placement shot)
        {
            shot = default;
            if (!SplitSetPieces || !VersusSplit || !Player || !Opponent) return false;
            bool full = !splitLayout.Split && FullScreenMoment && !IntroPlaying;
            bool cut = splitLayout.Split && CutInLive && cutInSide == side;
            if (!(full && side == 0) && !cut) return false;
            // full screen: the point's winners; a cut-in: the scorer's team, in their own half
            bool nearWon = full ? playerWonPoint : side == 0;
            TennisActor a = nearWon ? Player : Opponent, b = Doubles ? (nearWon ? (nearTeam[0] == Player ? nearTeam[1] : nearTeam[0]) : (farTeam[0] == Opponent ? farTeam[1] : farTeam[0])) : null;
            float push = full ? Mathf.Clamp01((pointBeatElapsed - MomentDelay) / 2f) : Mathf.Clamp01((pointBeatElapsed - cutInFrom) / CutInLength);
            shot = TennisSplitShots.Winners(a.transform.position, b ? b.transform.position : (Vector3?)null, nearWon, aspect, cut, push);
            return true;
        }
        TennisSplitHud splitHud;
        /// The shared HUD on one TV (tests).
        public TennisSplitHud SharedSplitHud => splitHud;
        void BuildSplitHud(int display, string left, string right)
        {
            if (!SplitSharedHud || splitHud || !rightHud) return;
            splitHud = TennisSplitHud.Create(display, left, right);
            if (hud) hud.Shared = splitHud;
            rightHud.Shared = splitHud;
        }
        /// Each frame: the shared HUD while both halves are on screen, each half's HUD keeping to its own items; the whole-screen
        /// HUD while one camera fills the screen (the intro).
        void SyncSplitHud(bool split)
        {
            if (!splitHud) return;
            if (!split) splitHud.CutIn(-1, null, null);
            if (hud) hud.SplitSide(split ? 0 : -1);
            if (rightHud) rightHud.SplitSide(split ? 1 : -1);
            splitHud.Visible = split;
            if (!split) return;
            splitHud.SetNames(hud ? hud.ShownPlayerName : "", rightHud ? rightHud.ShownPlayerName : "");
            splitHud.Refresh(match, SecondServe);
            bool cut = SplitSetPieces && CutInLive;
            splitHud.CutIn(cut ? cutInSide : -1, cut ? cutInCall : null, cut ? cutInWho : null);
        }
        /// The left half (this phone's player) is drawn by the court camera this frame.
        bool SplitCourtView => SplitCourtCamera && VersusSplit && rightCamera.enabled && !ReplayPlaying;
        /// Each half's sideways drift towards its own player (TennisSplitCamera.DriftFor), eased so the court never jumps.
        float splitDriftNear, splitDriftFar; bool splitDriftSet;
        /// Where the half's own player stands across the court, in that half's frame. Doubles: the team member nearest its own
        /// baseline (the one the near end of the picture must hold; the net player is further up, where the picture is wider).
        float SplitTrackX(bool far)
        {
            TennisActor pick = null;
            if (Doubles) foreach (var a in far ? farTeam : nearTeam)
                if (a && (!pick || (far ? a.transform.position.z > pick.transform.position.z : a.transform.position.z < pick.transform.position.z))) pick = a;
            if (!pick) pick = far ? FarCameraActor : CameraActor;
            if (!pick) return 0;
            return far ? -pick.transform.position.x : pick.transform.position.x;
        }
        /// Both halves' drift this frame (once, before either camera is placed).
        void StepSplitDrift()
        {
            float near = TennisSplitCamera.DriftFor(SplitTrackX(false)), far = TennisSplitCamera.DriftFor(SplitTrackX(true));
            float rate = splitDriftSet ? 1 - Mathf.Exp(-Time.deltaTime * 2.5f) : 1;
            splitDriftNear = Mathf.Lerp(splitDriftNear, near, rate); splitDriftFar = Mathf.Lerp(splitDriftFar, far, rate); splitDriftSet = true;
        }
        /// 12-05 Wii camera (TennisWiiCamera): where each end's followed player is, eased, in that end's own frame. Doubles: the
        /// team member further back (CameraActor / FarCameraActor), as Wii Sports follows its baseline player.
        Vector2 wiiNear, wiiFar; bool wiiSet;
        void StepWii(bool snap = false)
        {
            var near = CameraActor; var far = FarCameraActor;
            Vector2 n = near ? TennisWiiCamera.OwnFrame(near.transform.position, false) : new Vector2(0, TennisWiiCamera.PlayerZ);
            Vector2 f = far ? TennisWiiCamera.OwnFrame(far.transform.position, true) : new Vector2(0, TennisWiiCamera.PlayerZ);
            bool now = snap || !wiiSet;
            wiiNear = TennisWiiCamera.Ease(wiiNear, n, Time.deltaTime, now);
            wiiFar = TennisWiiCamera.Ease(wiiFar, f, Time.deltaTime, now);
            wiiSet = true;
        }
        Camera splitCamera; GameObject splitMarks; Canvas splitCanvas; Text[] splitNames;
        float splitDisplayAspect = 16f / 9;
        Vector3 splitLook; bool splitFramed;
        /// The second player's camera, if the split screen is in use (NativeSportsSession keeps it on the same display).
        public Camera SplitCamera => splitCamera;
        bool UsesSplit => SplitScreen && networkView == NetworkConfiguration.ViewSplit && splitCamera;
        /// One TV, two phones (MultiplayerService.assignViews): both players watch the TV phone's picture, so the controller-only
        /// phone's TV credit starts from the TV phone's (its Lag, shared through the lobby). It moves the lag learner's prior only:
        /// this phone's own swings keep refining it, as the TV phone's do (setting DisplayLatency again would throw them away).
        public void ShareDisplayLatency(float seconds) {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            if (!lagPriorSet) DisplayLatency = seconds; else lag.Prior = seconds;
        }
        /// True while both halves are on screen: whatever is drawn only for "the camera" (the crowd) must then draw for both.
        public bool SplitActive => splitCamera && splitCamera.enabled;
        /// Distance from a point to the nearest camera that is drawing the match: the gameplay camera, or either half of a split screen.
        public float DistanceToNearestCamera(Vector3 point) {
            var main = GameplayCamera;
            float distance = main ? Vector3.Distance(main.transform.position, point) : 10f;
            return SplitActive ? Mathf.Min(distance, Vector3.Distance(splitCamera.transform.position, point)) : distance;
        }

        // Seat 1's camera is a copy of the gameplay camera (same look, same post-processing) on its own object; a divider and the two
        // players' names mark the halves.
        void BuildSplit(string nameLeft, string nameRight) {
            var main = GameplayCamera;
            if (!main || splitCamera) return;
            splitCamera = new GameObject("Tennis split camera (seat 1)").AddComponent<Camera>();
            splitCamera.CopyFrom(main); splitCamera.tag = "Untagged"; splitCamera.enabled = false; splitCamera.targetDisplay = main.targetDisplay;
            var data = main.GetUniversalAdditionalCameraData(); var other = splitCamera.GetUniversalAdditionalCameraData();
            other.renderPostProcessing = data.renderPostProcessing; other.antialiasing = data.antialiasing; other.renderShadows = data.renderShadows;
            other.volumeLayerMask = data.volumeLayerMask; other.requiresDepthTexture = data.requiresDepthTexture;
            other.requiresColorTexture = data.requiresColorTexture; other.stopNaN = data.stopNaN; other.dithering = data.dithering;

            var canvas = new GameObject("Tennis split marks").AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 5;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
            splitCanvas = canvas; canvas.targetDisplay = main.targetDisplay; splitMarks = canvas.gameObject; splitMarks.SetActive(false);
            var divider = new GameObject("Divider").AddComponent<Image>(); divider.transform.SetParent(canvas.transform, false);
            divider.color = new Color(1, 1, 1, .85f); divider.raycastTarget = false;
            var line = divider.rectTransform; line.anchorMin = new Vector2(.5f, 0); line.anchorMax = new Vector2(.5f, 1); line.pivot = new Vector2(.5f, .5f);
            line.sizeDelta = new Vector2(5, 0); line.anchoredPosition = Vector2.zero;
            if (SplitNavySeam) TennisSplitHud.StyleSeam(divider);
            splitBars = TennisSplitHud.Letterbox(canvas.transform);
            var font = Resources.Load<Font>("Tennis/UI/Fonts/Rubik-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            splitNames = new Text[2];
            for (int i = 0; i < 2; i++) {
                var text = new GameObject(i == 0 ? "Left player" : "Right player").AddComponent<Text>(); text.transform.SetParent(canvas.transform, false);
                text.font = font; text.fontSize = 30; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
                text.color = i == 0 ? new Color(.84f, .94f, .27f) : new Color(1, .62f, .42f);
                text.text = (i == 0 ? nameLeft : nameRight)?.ToUpperInvariant() ?? "";
                var outline = text.gameObject.AddComponent<Outline>(); outline.effectColor = TennisHud.Navy; outline.effectDistance = new Vector2(2, -2);
                // Bottom centre of each half: the scoreboard owns the top left and the point call the top middle.
                var rect = text.rectTransform; rect.anchorMin = rect.anchorMax = new Vector2(i == 0 ? .25f : .75f, 0); rect.pivot = new Vector2(.5f, 0);
                rect.sizeDelta = new Vector2(360, 40); rect.anchoredPosition = new Vector2(0, 24);
                splitNames[i] = text;
            }
            // 11-27: the right half is the other player's view and gets its own HUD (score from their side, their calls), as a
            // single-phone versus split does. Before, only the left half (the TV phone's player) had a scoreboard.
            rightCanvas = new GameObject("Tennis HUD (seat 1)").AddComponent<Canvas>(); rightCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var rightScaler = rightCanvas.gameObject.AddComponent<CanvasScaler>(); rightScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; rightScaler.referenceResolution = new Vector2(1280, 720);
            rightCanvas.targetDisplay = main.targetDisplay;
            rightHud = rightCanvas.gameObject.AddComponent<TennisHud>(); rightHud.Build(rightCanvas);
            rightHud.PlayerName = nameRight?.ToUpperInvariant() ?? ""; rightHud.OpponentName = nameLeft?.ToUpperInvariant() ?? "";
            rightHud.MatchVisible = false;
            BuildSplitHud(main.targetDisplay, nameLeft ?? "", nameRight ?? "");
            // (the shared HUD's name tags replace the names at the bottom of each half)
            if (splitHud) foreach (var t in splitNames) t.gameObject.SetActive(false);
        }

        /// The right half's HUD on a shared TV: hidden while one full-screen camera plays an intro, else the score from seat 1's side.
        void ShowSplitHud(bool split) {
            if (!rightHud) return;
            if (hud) hud.ConfineTo(0, split ? .5f : 1);
            rightHud.ConfineTo(.5f, 1);
            rightHud.MatchVisible = split;
            if (split) rightHud.RefreshAs(match.Mirrored(), SecondServe, 0, ScoreOnlyText, Flow == Phase.Rally ? RallyShots : 0);
            SyncSplitHud(split);
        }

        // ---------------------------------------------------------------- VERSUS on one TV
        // Two single-player views side by side: the left half is this phone's player, from behind them, with single player's camera
        // and HUD; the right half is the other player, from behind them at the far end, with the same camera rule and a HUD of their
        // own (their score, their calls). The court, the ball and both players are the one match (TennisGame.Versus).
        Camera rightCamera; Canvas rightCanvas; TennisHud rightHud; GameObject versusDivider;
        Vector3 rightLook; bool rightFramed;
        /// True on the phone drawing a versus match for both players on one TV.
        public bool VersusSplit => Versus && rightCamera;
        /// The other player's half (tests).
        public Camera RightCamera => rightCamera;
        public TennisHud RightHud => rightHud;

        void BuildVersusSplit(string rightName)
        {
            var main = GameplayCamera;
            if (!main || rightCamera) return;
            rightCamera = new GameObject("Tennis versus camera (other player)").AddComponent<Camera>();
            rightCamera.CopyFrom(main); rightCamera.tag = "Untagged"; rightCamera.enabled = false; rightCamera.targetDisplay = main.targetDisplay;
            var data = main.GetUniversalAdditionalCameraData(); var other = rightCamera.GetUniversalAdditionalCameraData();
            other.renderPostProcessing = data.renderPostProcessing; other.antialiasing = data.antialiasing; other.renderShadows = data.renderShadows;
            other.volumeLayerMask = data.volumeLayerMask; other.requiresDepthTexture = data.requiresDepthTexture;
            other.requiresColorTexture = data.requiresColorTexture; other.stopNaN = data.stopNaN; other.dithering = data.dithering;
            rightCanvas = new GameObject("Tennis HUD (other player)").AddComponent<Canvas>(); rightCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = rightCanvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
            rightCanvas.targetDisplay = main.targetDisplay;
            rightHud = rightCanvas.gameObject.AddComponent<TennisHud>(); rightHud.Build(rightCanvas);
            rightHud.PlayerName = rightName.ToUpperInvariant(); rightHud.OpponentName = hud ? hud.PlayerName : "YOU"; rightHud.EventLabel = VersusLabel(MatchSets);
            hud.ConfineTo(0, .5f); rightHud.ConfineTo(.5f, 1);
            rightHud.MatchVisible = false;
            // the line between the halves
            var marks = new GameObject("Tennis versus divider").AddComponent<Canvas>(); marks.renderMode = RenderMode.ScreenSpaceOverlay; marks.sortingOrder = 6;
            marks.targetDisplay = main.targetDisplay; versusDivider = marks.gameObject;
            var line = new GameObject("Divider").AddComponent<Image>(); line.transform.SetParent(marks.transform, false);
            line.color = new Color(1, 1, 1, .85f); line.raycastTarget = false;
            var rt = line.rectTransform; rt.anchorMin = new Vector2(.5f, 0); rt.anchorMax = new Vector2(.5f, 1); rt.sizeDelta = new Vector2(5, 0); rt.anchoredPosition = Vector2.zero;
            if (SplitNavySeam) TennisSplitHud.StyleSeam(line);
            splitBars = TennisSplitHud.Letterbox(marks.transform);
            versusDivider.SetActive(false);
            BuildSplitHud(main.targetDisplay, hud ? hud.ShownPlayerName : "", rightHud.ShownPlayerName);
            // the court cameras' placement is solved once per shape of half: do it while the match loads, not in its first frame
            if (SplitCourtCamera) TennisSplitCamera.Near(TennisSplitCamera.HalfAspect(Mathf.Max(.5f, rightCamera.targetDisplay == 0 && Screen.height > 0 ? (float)Screen.width / Screen.height : splitDisplayAspect)));
        }

        /// Before the camera is placed this frame: the halves (or the whole screen while the intro plays).
        void PrepareVersusSplit()
        {
            var main = GameplayCamera; if (!main || !rightCamera) return;
            if (rightCamera.targetDisplay == 0 && Screen.height > 0) splitDisplayAspect = Mathf.Max(.5f, (float)Screen.width / Screen.height);
            bool split = SplitSetPieces ? StepSplitLayout() : !IntroPlaying;
            if (rightCamera.enabled != split) { rightCamera.enabled = split; versusDivider.SetActive(split); rightFramed = false; }
            // 12-05 step 4: the halves' rectangles and shape from TennisSplitCamera (side by side; bars on a display narrower than 4:3)
            main.rect = split ? TennisSplitCamera.HalfRect(0, splitDisplayAspect) : new Rect(0, 0, 1, 1);
            main.aspect = split ? TennisSplitCamera.HalfAspect(splitDisplayAspect) : splitDisplayAspect;
            TennisSplitHud.SetLetterbox(splitBars, split ? TennisSplitCamera.BarFraction(splitDisplayAspect) : 0);
            hud.ConfineTo(0, split ? .5f : 1);
            // (the other player's HUD only with their half: a full-screen moment showed it over the whole picture's right side)
            if (!split && rightHud) { rightHud.MatchVisible = false; rightHud.SwingCue(false, 1); rightHud.ShowServeMeter(false); }
            SyncSplitHud(split);
        }

        /// After: the other player's camera, single player's rule from their end of the court.
        void UpdateVersusSplit()
        {
            if (!rightCamera || !rightCamera.enabled) return;
            float half = TennisSplitCamera.HalfAspect(splitDisplayAspect);
            rightCamera.rect = TennisSplitCamera.HalfRect(1, splitDisplayAspect); rightCamera.aspect = half;
            rightHud.MatchVisible = true;
            rightHud.RefreshAs(match.Mirrored(), SecondServe, 0, ScoreOnlyText, Flow == Phase.Rally ? RallyShots : 0);
            // 12-05: the whole court from behind the other player's baseline, the left half's camera turned half way round
            if (SplitMomentShot(1, half, out var cutIn)) { Place(rightCamera, cutIn); rightFramed = false; return; }
            // 12-05: the other end's Wii camera (TennisWiiCamera; its player was followed this frame in UpdateCamera's StepWii)
            if (TennisWiiCamera.On && !ReplayPlaying) { Place(rightCamera, TennisWiiCamera.For(1, wiiFar, half)); rightFramed = false; return; }
            if (SplitCourtCamera && !ReplayPlaying) { Place(rightCamera, TennisSplitCamera.For(1, half, splitDriftFar)); rightFramed = false; return; }
            var framed = FarCameraActor;   // (doubles: behind the far team, as the left half is behind ours)
            Vector3 target, look; float fov;
            // 12-04 doubles: the other team's court view, from their end (the left half's mirrored)
            bool courtView = DoublesCourtCamera && Doubles && farTeam[0] && farTeam[1];
            if (courtView) TennisDoublesCamera.Frame(Mirror(farTeam[0].transform.position), Mirror(farTeam[1].transform.position), Mirror(BallPosition), half, out target, out look, out fov);
            else TennisShoulderCamera.Frame(Mirror(framed.transform.position), framed.LeftHanded, Mirror(BallPosition), false, half,
                out target, out look, out fov, ElevatedCamera);
            target = Mirror(target); look = Mirror(look);
            float rate = 1 - Mathf.Exp(-Time.deltaTime * (courtView ? DoublesCameraRate : 9));
            if (courtView) fov = doublesRightFov = rightFramed ? Mathf.Lerp(doublesRightFov, fov, rate) : fov;
            rightCamera.transform.position = rightFramed ? Vector3.Lerp(rightCamera.transform.position, target, rate) : target;
            rightLook = rightFramed ? Vector3.Lerp(rightLook, look, rate) : look;
            rightCamera.fieldOfView = fov; rightCamera.transform.LookAt(rightLook); rightFramed = true;
        }

        // 12-03 (Adnan: on one TV "the person joining can't see their serve meter or their hit timing meter"): the right half is the
        // other player's whole view, so it gets single player's serve power bar and swing cue for that player too.

        /// The other player's swing cue on one TV: the ball on its way to them closes the cue as it would for a player on their own
        /// screen (timed by the ball as drawn here, which is the picture they swing at). False (and their HUD cue off) otherwise.
        bool VersusRivalCue(out float closing)
        {
            closing = 1;
            if (!VersusSplit) return false;
            bool show = RemoteRival && Flow == Phase.Rally && !incoming && !holdingForRemote && !Opponent.Swinging && faultDelay <= 0 && BallVelocity.z > 1;
            // (our shot towards them is drawn slower than game time: VersusOutgoingRate)
            float toContact = show ? TimeToPlane(Opponent.transform.position.z - .65f) / Mathf.Max(.5f, VersusOutgoingRate) : 0;
            show &= toContact > .05f && toContact < CueLead + CueSpan;
            closing = Mathf.Clamp01((toContact - CueLead) / CueSpan);
            if (rightHud) rightHud.SwingCue(show, closing);
            return show;
        }

        /// The other player's serve power bar on one TV, as the player's own (TennisHud's serve meter): it fills with their toss
        /// and stops where it was when their serve starts.
        bool rivalServeMeterLocked;
        void UpdateRivalServeMeter()
        {
            if (!rightHud) return;
            if (!(RemoteRival && Flow == Phase.OpponentServe && remoteTossed)) { rightHud.ShowServeMeter(false); rivalServeMeterLocked = false; return; }
            float age = RemoteTossAge, power = TennisRules.ServePowerAt(age - TennisRules.ServeApex);
            if (!rivalServeMeterLocked && Opponent.Swinging && Opponent.Kind == TennisActor.Stroke.Serve && !Opponent.Provisional)
            { rightHud.LockServeMeter(power, false); rivalServeMeterLocked = true; return; }
            rightHud.ShowServeMeter(true);
            if (!rivalServeMeterLocked) rightHud.SetServeMeter(power, age < TennisRules.ServeApex);
        }

        /// NativeSportsSession tells us which display the game was routed to and its shape, once that is known (and again if it changes).
        public void SetSplitDisplay(int display, float aspect) {
            splitDisplayAspect = Mathf.Max(.5f, aspect);
            if (rightCamera) rightCamera.targetDisplay = display;
            if (rightCanvas) rightCanvas.targetDisplay = display;
            if (versusDivider) versusDivider.GetComponent<Canvas>().targetDisplay = display;
            if (splitCamera) splitCamera.targetDisplay = display;
            // The marks canvas is inactive until the first split frame, so the loop that moves every canvas to the display does not find it.
            if (splitCanvas) splitCanvas.targetDisplay = display;
            if (splitHud) splitHud.GetComponent<Canvas>().targetDisplay = display;
            if (splitWipe) splitWipe.GetComponent<Canvas>().targetDisplay = display;
            // Finding the camera placements takes a few tens of milliseconds: do it now, while loading, not in the first frame of the match.
            if (SplitScreen && networkView == NetworkConfiguration.ViewSplit) TennisSplitCamera.Near(TennisSplitCamera.HalfAspect(splitDisplayAspect));
        }

        // Each frame: the split layout, or one full-screen camera while an introduction is playing.
        void UpdateSplit() {
            var main = GameplayCamera;
            if (!main) return;
            // On the phone's own screen (the editor, a phone preview) the shape follows the window, which can still be turning after the
            // scene loads; on a TV it is the display's and was set once.
            if (splitCamera.targetDisplay == 0 && Screen.height > 0) splitDisplayAspect = Mathf.Max(.5f, (float)Screen.width / Screen.height);
            bool whole = SplitSetPieces ? !StepSplitLayout() : presentation && presentation.Playing;
            if (whole) {
                if (splitCamera.enabled) splitCamera.enabled = false;
                if (splitMarks.activeSelf) splitMarks.SetActive(false);
                main.rect = new Rect(0, 0, 1, 1); main.aspect = splitDisplayAspect;
                ShowSplitHud(false);
                UpdateCamera(false);
                return;
            }
            float half = TennisSplitCamera.HalfAspect(splitDisplayAspect);
            if (!splitCamera.enabled) { splitCamera.enabled = true; splitMarks.SetActive(true); splitFramed = false; cameraFramed = false; }
            main.rect = TennisSplitCamera.HalfRect(0, splitDisplayAspect); main.aspect = half;
            splitCamera.rect = TennisSplitCamera.HalfRect(1, splitDisplayAspect); splitCamera.aspect = half;
            TennisSplitHud.SetLetterbox(splitBars, TennisSplitCamera.BarFraction(splitDisplayAspect));
            ShowSplitHud(true);
            if (TennisWiiCamera.On && !ReplayPlaying) {   // 12-05: both halves on the Wii camera
                StepWii();
                Place(main, TennisWiiCamera.For(0, wiiNear, half)); Place(splitCamera, TennisWiiCamera.For(1, wiiFar, half));
            } else if (ElevatedCamera || SplitCourtCamera) {
                Place(main, TennisSplitCamera.For(0, half)); Place(splitCamera, TennisSplitCamera.For(1, half));
            } else {
                UpdateCamera(false);
                TennisShoulderCamera.Frame(Mirror(Opponent.transform.position), Opponent.LeftHanded, Mirror(BallPosition), false, half,
                    out var target, out var look, out var fov);
                target = Mirror(target); look = Mirror(look);
                float rate = 1 - Mathf.Exp(-Time.deltaTime * 9);
                splitCamera.transform.position = splitFramed ? Vector3.Lerp(splitCamera.transform.position, target, rate) : target;
                splitLook = splitFramed ? Vector3.Lerp(splitLook, look, rate) : look;
                splitCamera.fieldOfView = fov; splitCamera.transform.LookAt(splitLook); splitFramed = true;
            }
        }
        static void Place(Camera camera, TennisSplitCamera.Placement p) {
            camera.transform.position = p.position; camera.transform.LookAt(p.look); camera.fieldOfView = p.fov;
        }
    }
}
