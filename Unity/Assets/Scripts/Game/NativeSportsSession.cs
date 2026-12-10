using System;
using System.Collections;
using System.Runtime.InteropServices;
using GolfArcade.Tennis;
using GolfArcade.Multiplayer;
using UnlockToast = GolfArcade.UI.UnlockToast;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace GolfArcade.Game
{
    /// Runs before gameplay scripts so the newest phone sample is applied in the same frame
    /// it arrives, rather than whenever Unity happened to order this after TennisGame.
    [DefaultExecutionOrder(-1000)]
    public sealed partial class NativeSportsSession : MonoBehaviour
    {
        [Serializable] public partial class Message {
            public int version; public string session, action, sport, playerID, playerName,reason;
            public bool female,left,sound=true,haptics=true,touch,external,bench,companionScreen; public int skin=2,token,fps=60,inputHz=60; public float value,value2,difficulty=-1;
            /// Settings → Graphics → Quality: "low", "medium", "high", "ultra", or "" / "auto" (the phone-model table: GameGraphics.AutoFor).
            public string quality;
            // Tennis menu choice: "campaign" or "training", and the campaign round's opponent.
            public string mode,opponent,opponentName,round; public int ultimate;
            // The match format (sets to win, games per set) and the coach's changeover lines, "|"-separated.
            public int sets=1,games=3; public string coach;
            // 12-02 DOUBLES: two a side (you and a CPU partner against two CPUs; offline only), and the partners' looks (TennisRoster keys, "" = default).
            public bool doubles; public string partner, rivalPartner;
            // The player's kit colours (hex, "" = the kit's own), coaching tips, TV edge margin.
            public int hairStyle=1,hairColor=1,faceShape,heightChoice=2,buildChoice=2,haircut=-1;
            public float bodySize=-1;
            public string tennisCamera; public string shirt,shorts,accent,racket,skinHex,hairHex; public bool tips=true; public float overscan;
            public string clubSkin, ballSkin, accessorySkin;
            public string racketSkin, bowlingBallSkin;   // CANDY CANE 11-30: the tennis racket / bowling ball skins (PartyCosmetics), "standard" = none
            public string hat;    // 11-25 LOCKER, 12-02: the locker's HAT pick, "tennis_visor" or "none" ("" = none; old "tennis_cap" / "golf_cap" saves map in HeroAccessories.ResolveHat); the menu hero and the tennis match hero wear it
            public string face;   // COSMETICS 11-29: the locker's face pick, "cigar" | "" / "none" = nothing
            public string back;   // MENU HERO: the locker's back pick (HeroAccessories golf_bag | racket_back; "" = the bag)
            // The tennis court: "" / "resort", "skyscraper" or "volcano"; and a court colour (hex, "" = the venue's own).
            // Bowling reads the same key: "rooftop", "beachcourt" or "crater" (BowlingVenue.Parse; the old indoor keys map onto them).
            public string venue,course,courtHex,network; public int aimSequence;
            public string[] emotes; public string intros="full"; public bool presentationConstrained,bigMoments=true,holeFlyover=true;
            public bool hasReadyPose; public float qx,qy,qz,qw;
            // Golf's match settings: optional round twists and challenges; automatic weather is always enabled.
            public bool noTwists,noChallenges;
            /// The day's forecast round (yyyymmdd), or 0.
            public int daily;
        }
        /// One motion sample, read straight out of native memory. This used to be JSON text
        /// decoded into a new string and a new object 100 times a second -- steady garbage
        /// that shows up as periodic collection hitches. Layout mirrors `SportsSample` in
        /// SportsRuntime.h and SportsBridge.mm exactly; change all three together.
        [StructLayout(LayoutKind.Sequential)] public struct Sample {
            public int version, session; public double time; public float target,power,aim;
            public int swing, swingStart, swingAbort, flags;
            public float handSide,lift,strokeFacing;
            public float qx,qy,qz,qw,rx,ry,rz,gx,gy,gz;
            public double onsetTime,confirmationTime,abortTime;
            public const int Version = 3;
            public bool valid => (flags & 1) != 0;
            /// World tracking is blurred or limited; the rally continues with a warning.
            public bool degraded => (flags & 2) != 0;
            /// Swing prediction is on (SportsSamplePrediction): a stroke may prove itself before it is confirmed.
            public bool predicting => (flags & 4) != 0;
            /// The phone's rotation rate, rad/s (the stroke detector's `rate`).
            public float rotation => Mathf.Sqrt(rx*rx+ry*ry+rz*rz);
            /// A pointer-menu sample: target/aim = cursor x/y (-1..1), power > 0 = shown, swing = Select held, swingStart = press count.
            public bool menuPointer => (flags & 8) != 0;
            /// The pointer comes from a finger on the phone screen (no TV), not from aiming the phone.
            public bool touch => (flags & 16) != 0;
        }
        float nextGolfController;
        [Serializable] class Event {
            public GolfGame.ControllerReading golfController;
            public int version=1; public string session,type,message,finalScore,golfState; public bool presentationResultReady=true; public bool matchComplete,matchWon,golfHasNextHole,golfShotReady; public int golfSwingState; public float stamina=1,playerX; public int frame; public bool paused; public double inputAge,clock,renderedAt;
        }
        public static bool Active { get; private set; }
        public static bool Left { get; private set; }
        public static string PauseReason { get; private set; }
        /// 11-28: a Local Play golf or bowling game someone paused (MultiplayerService.updatePartyHold): every phone stops, its input
        /// ignored and its clock still, until that player is back. Apart from this phone's own pause (`selfPaused`).
        public static bool PartyHold { get; private set; }
        bool selfPaused = true;
        /// The match is drawn on a TV (or Mac) over AirPlay or a cable, not on the phone's own screen: always 60 at the Graphics preset's
        /// size (GameGraphics, TVLink).
        public static bool OnTV { get; private set; }
        static NativeSportsSession live;
        /// A sport's match is up and drawn (not loading, not the menu).
        public static bool InMatch => live && live.Ready && Active && !live.hubMode && !live.loading;
        /// True while input comes from on-screen controls rather than phone motion. Serving
        /// cannot demand a raised-arm gesture from a player who is tapping a button.
        public static bool Touch { get; private set; }
        /// Non-empty while world tracking is degraded. The rally keeps running; this is the
        /// on-screen explanation for why the player briefly stopped responding to steps.
        public static string TrackingWarning { get; private set; }
        string session; int token; bool loading,paused=true,touch,multiplayerSession; int lastSwing,lastSwingStart,lastSwingAbort;
        double lastSample=-1,resumedAt; float target, nextFeedback;
        bool steeringTracked; float steeringOrigin;
        TennisGame tennis; GolfGame golf;
        Camera gameplayCamera;
        bool frameRendered; double firstFrameAt;
        int outputDisplay;
        public bool Ready { get; private set; }
        public Camera GameplayCamera => gameplayCamera;
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SportsRecorderConfigure(string session,int display);
        [DllImport("__Internal")] static extern void SportsRecorderEnable([MarshalAs(UnmanagedType.I1)] bool enabled);
        [DllImport("__Internal")] static extern void SportsRecorderPause([MarshalAs(UnmanagedType.I1)] bool paused);
        [DllImport("__Internal")] static extern void SportsRecorderBeginPoint();
        [DllImport("__Internal")] static extern void SportsRecorderEndPoint();
        [DllImport("__Internal")] static extern void SportsRecorderSave();
        [DllImport("__Internal")] static extern void SportsRecorderStop();
        [DllImport("__Internal")] static extern int SportsPollSample(out Sample sample);
        [DllImport("__Internal")] static extern void SportsEmit(string value);
        [DllImport("__Internal")] static extern double SportsClock();
        [DllImport("__Internal")] static extern int SportsPrepareExternalDisplay();
#else
        static void SportsRecorderConfigure(string session,int display) {}
        static void SportsRecorderEnable(bool enabled) {}
        static void SportsRecorderPause(bool paused) {}
        static void SportsRecorderBeginPoint() {}
        static void SportsRecorderEndPoint() {}
        static void SportsRecorderSave() {}
        static void SportsRecorderStop() {}
        static int SportsPollSample(out Sample sample) { sample=default; return 0; }
        static void SportsEmit(string value) {}
        static double SportsClock()=>Time.realtimeSinceStartupAsDouble;
        static int SportsPrepareExternalDisplay()=>1;
#endif
        /// True inside the iPhone app: its menus (the Plaza) are the only menus, so Unity's own stand-alone golf menu never shows,
        /// not even at start-up before the phone's first message (golf is the first scene).
        public static bool Embedded { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() {
#if UNITY_IOS && !UNITY_EDITOR
            Embedded=true;
            var go=new GameObject("NativeSportsSession"); DontDestroyOnLoad(go); go.AddComponent<NativeSportsSession>(); go.AddComponent<CaptureAudioTapKeeper>();
#endif
        }
        void Start()
        {
            live=this;
            Emit("boot","");
            TVLink.OnReport = line => Emit("tvLink", line);   // TVLinkMonitor.swift: the app's log
            LoadTest.Install(gameObject);
            Debug.Log($"[PhoneClass] {PhoneClass.Model} = {PhoneClass.Current} (GPU {PhoneClass.GpuShare(PhoneClass.Current):0.00} of an A19 Pro), auto preset {GameGraphics.AutoFor(PhoneClass.Current)}");
            PresentationPolicy.Trace += PresentationTrace;
            TennisGame.RecordingPointStarted+=SportsRecorderBeginPoint;
            TennisGame.RecordingPointEnded+=SportsRecorderEndPoint;
            // What the phone's controller and campaign screens need from a tennis match.
            TennisGame.MatchFinished+=(won,score)=>Emit("matchOver",(won?"won|":"lost|")+score);
            TennisGame.MatchStatsReady+=line=>Emit("matchStats",line);
            TennisGame.ScoreChanged+=line=>Emit("score",line);
            TennisGame.PhaseChanged+=phase=>{ tennisPhase=phase; Emit("phase",phase); };
            StallLedger.Moment=StallMoment;   // (NativeSportsSession.Stalls.cs)
            // The timing check's result, milliseconds, or "failed".
            TennisGame.TimingChecked+=lag=>Emit("timing",lag<0 ? "failed" : (lag*1000).ToString("0",System.Globalization.CultureInfo.InvariantCulture));
            // when the timing check's countdown ends, on the clock both sides share, and each swing it counted (the app draws the drill)
            TennisGame.TimingCheckStarted+=countdown=>Emit("timingStart",(SportsClock()+countdown).ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            TennisGame.TimingCheckCounted+=beat=>Emit("timingSwing",beat.ToString(System.Globalization.CultureInfo.InvariantCulture));
            TennisGame.ContactMade+=(face,grade,super)=>Emit("contact",
                string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:0.000},{1:0.000},{2},{3},{4:0}",face.x,face.y,(int)grade,super?1:0,TennisGame.LastLateness*1000));
            TennisGame.RallyEnded+=shots=>Emit("rally",shots.ToString());
            GolfGame.NativeExitRequested+=GolfExit;
            // a golf round's tally (score, coins, rings, bounties), for the app's XP
            GolfGame.RoundSummary+=line=>Emit("golfRound",line);
            // the finished round's card, for the app's post-game on the TV (GolfGame.NativePostGame)
            GolfGame.RoundCardReady+=line=>Emit("golfCard",line);
            UnlockToast.Changed += GolfUnlockChanged;
            // the Daily Hole in One's three shots (NativeSportsSession.HoleInOne.cs)
            GolfGame.HoleInOneDone+=line=>Emit("holeInOne",line);
            GolfGame.NativePauseRequested+=GolfPause;
            TennisGame.Landed += AimLanding;
            TennisGame.DrillPoint += AimMiss;
            Application.lowMemory += LowMemory;
        }
        /// iOS warned that memory is low (SportsRuntime forwards it): let go of every asset nothing uses any more, before iOS kills the app
        /// mid-load or mid-match (2026-10-28: 171 MB left as online tennis loaded). Nothing listened to the warning before. At most every 10 s,
        /// since unloading costs a frame.
        /// 11-22: an unload stalls the game for several frames, so in mid-play it waits for the next pause, load or match end; a second warning
        /// within 10 s means it cannot wait.
        float lastLowMemory = -100, lowMemoryAt = -100; bool lowMemoryPending;
        void LowMemory() {
            bool playing = Active && !loading && !paused && !hubMode;
            if (playing && !(lowMemoryPending && Time.realtimeSinceStartup - lowMemoryAt < 10)) {
                lowMemoryPending = true; lowMemoryAt = Time.realtimeSinceStartup;
                Debug.Log("[NativeSportsSession] low memory: unloading at the next pause");
                return;
            }
            UnloadUnused();
        }
        void UnloadUnused() {
            lowMemoryPending = false;
            if (Time.realtimeSinceStartup - lastLowMemory < 10) return;
            lastLowMemory = Time.realtimeSinceStartup;
            Debug.Log("[NativeSportsSession] low memory: unloading unused assets");
            GolfArcade.Tennis.HeroMeshCache.Purge();   // 12-02: hero meshes nothing draws any more
            Resources.UnloadUnusedAssets(); System.GC.Collect();
        }
        void AimLanding(bool player, bool legal, Vector3 at, bool serve) {
            if (tennis && tennis.AimPractice && player)
                Emit("aimLanding", string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0}|{1:0.000}|{2:0.000}|{3}",tennis.AimPracticeSequence,at.x,at.z,legal?1:0));
        }
        void AimMiss(bool player, string why) {
            if (tennis && tennis.AimPractice && !player) Emit("aimMiss",tennis.AimPracticeSequence+"|"+why);
        }
        void OnDestroy() {
            PresentationPolicy.Trace -= PresentationTrace;
            UnlockToast.Changed -= GolfUnlockChanged;
            TennisGame.RecordingPointStarted-=SportsRecorderBeginPoint;
            TennisGame.RecordingPointEnded-=SportsRecorderEndPoint;
            TennisGame.Landed -= AimLanding; TennisGame.DrillPoint -= AimMiss;
            GolfGame.NativeExitRequested -= GolfExit;
            GolfGame.NativePauseRequested -= GolfPause;
            Application.lowMemory -= LowMemory;
            SportsRecorderStop();
            Active=false; Left=false; TrackingWarning=""; Time.timeScale=1;
        }
        void GolfUnlockChanged(UnlockToast.Notice notice)
        {
            if (Active && (notice == null || GolfGame.NativePostGame))
                Emit("golfUnlock", notice == null ? "" : JsonUtility.ToJson(notice));
        }
        void OnEnable() { Camera.onPostRender+=Rendered; RenderPipelineManager.endCameraRendering+=RenderedSRP; }
        void OnDisable() { Camera.onPostRender-=Rendered; RenderPipelineManager.endCameraRendering-=RenderedSRP; }
        void Rendered(Camera camera) { if(camera==gameplayCamera && !frameRendered) { frameRendered=true; firstFrameAt=SportsClock(); } }
        void RenderedSRP(ScriptableRenderContext context,Camera camera)=>Rendered(camera);
        public void Receive(string json) {
            try {
                var m=JsonUtility.FromJson<Message>(json);
                if(m==null || m.version!=1 || string.IsNullOrEmpty(m.session)) return;
                if(m.action=="start") {
                    if(m.sport=="hub") { StartHub(m); return; }
                    if(loading || (Active && m.session==session)) return;
                    if(m.sport!="golf" && m.sport!="tennis" && m.sport!="bowling") return;
                    LeaveHub(); StartCoroutine(Load(m)); return;
                }
                if(MenuDuringLoad(m)) return;
                if(m.session!=session || !Active) return;
                if(HubIntercept(m)) return;
                if(BowlingReceive(m)) return;   // NativeSportsSession.Bowling.cs
                if(LessonReceive(m)) return;    // NativeSportsSession.Lesson.cs
                if(HoleInOneReceive(m)) return; // NativeSportsSession.HoleInOne.cs
                if (m.action=="partyHold") { PartyHold = m.value > 0 && SportsMultiplayer.Active; ApplyPause(PartyHold ? m.reason : null); return; }
                if (SportsMultiplayer.Active && (m.action=="pause" || m.action=="resume")) SetPaused(m.action=="pause",m.reason);
                if (SportsMultiplayer.Command(m)) return;
                switch(m.action) {
                    case "pause": SetPaused(true,m.reason); break;
                    case "resume": SetPaused(false); break;
                    case "end": EndHandheld(); PresentationStinger.Stop(); SportsMultiplayer.Shutdown(); SportsRecorderStop(); StopAllCoroutines(); loading=false; Ready=false; PartyHold=false; SetPaused(true); Emit("exit",tennis ? $"Rally hits: {tennis.Hits}" : "Golf session ended"); Active=false; Left=false; break;
                    case "recordPoints": if(tennis) SportsRecorderEnable(m.value>0); break;
                    case "savePoint": if(tennis) SportsRecorderSave(); break;
                    case "ultimateSelect": break; // Ignore commands from older controllers.
                    case "ultimate": break;
                    case "emote":
                        bool played = tennis && !paused && m.value == Mathf.Floor(m.value) && tennis.RequestEquippedEmote((int)m.value);
                        Emit("emoteResult", played ? "Emote selected" : "Emotes are available for your intro or after you score.");
                        break;
                    case "refeed": if(tennis) tennis.Refeed(); break;
                    case "rallyAim": if(tennis) tennis.SetShotAim(m.value,m.value2); break;
                    case "aimPractice": if(tennis) tennis.SetAimPractice(m.value>0); break;
                    case "aimFeed": if(tennis) tennis.FeedAimPractice(m.value,m.value2<0,m.aimSequence); break;
                    case "aim": if(tennis) tennis.AimInput=Mathf.Clamp(m.value,-1,1); if(golf && !paused && GolfArcade.UI.MenuFocus.Wants) { if(Mathf.Abs(m.value)>.01f) GolfArcade.UI.MenuFocus.Step(Mathf.Sign(m.value),0); } else if(golf && !paused) { golf.NativeAim(m.value); aimDirtyFrame=Time.frameCount; } break;
                    case "golfAimDirection": if(golf && !paused) { if(GolfArcade.UI.MenuFocus.Wants) GolfArcade.UI.MenuFocus.Move(m.value,m.value2); else { golf.NativeAimDirection(m.value,m.value2); aimDirtyFrame=Time.frameCount; } } break;
                    case "golfLook": if(golf && !paused && !float.IsNaN(m.value) && !float.IsInfinity(m.value)) golf.NativeLook(m.value); break;
                    case "golfSelect": if(golf && !paused) GolfArcade.UI.MenuFocus.Select(); break;
                    // the app's TV window is up: it draws golf's and bowling's ends itself (0: handheld play, Unity's own cards)
                    case "postGameTV": GolfGame.NativePostGame=m.value>0; GolfArcade.Bowling.BowlingGame.NativePostGame=m.value>0; break;
                    case "golfEmote": if(golf && !paused && m.value == Mathf.Floor(m.value)) golf.PlayResultEmote((int)m.value); break;
                    case "presentationSkip": if(!paused) { if(tennis) tennis.RequestSwing(.1f); if(golf) golf.NativeContinue(); } break;
                    case "golfOverview": if(golf && !paused) golf.Overview(); break;
                    case "golfContinue": if(golf && !paused) golf.NativeContinue(); break;
                    case "club": if(golf && !paused && m.value!=0 && !float.IsNaN(m.value) && !float.IsInfinity(m.value)) golf.NativeClub(m.value<0?-1:1); break;
                    case "sound": AudioListener.volume=MuteWhenAutomated.Volume(m.value>0); break;
                    // Settings → Graphics changed (the player's own choice: applied at once, on whichever screen the game is on)
                    case "graphics": SetGraphics(m.quality); break;
                    case "haptics": Haptics.Enabled=m.value>0; Haptics.Release(); Haptics.Warm(); break;
                    case "display": if(!loading) { if(m.value>.5f) LeaveHandheld(); StartCoroutine(Present(true,"displayReady")); } break;   // value 1: a handheld game moving to a TV that arrived mid-game (11-24)
                    // Test harnesses draw a backswing on the TV with this; the app no longer sends it (no touch play).
                    case "golfLoad": if(golf && touch && !paused && !float.IsNaN(m.value) && !float.IsInfinity(m.value)) golf.ShowBackswing(Mathf.Clamp01(m.value)); break;
                    case "motion": Touch=false; touch=false; if(golf) golf.NativeReady(); break;
                    case "recalibrate": if(golf) golf.NativeReady(ReadyGrip(m)); break;
                    // Motion swings count only while the player holds the swing button on the phone; letting go resets the swing.
                    case "golfStartSwing": if(golf && !paused && !touch) golf.NativeStartSwing(ReadyGrip(m)); break;
                    case "golfReleaseSwing": if(golf) golf.NativeReleaseSwing(); break;
                    case "golfCancelSwing": if(golf) golf.NativeCancelSwing(); break;
                    case "difficulty": if(tennis) tennis.OpponentDifficulty=Mathf.Clamp01(m.value); break;
                    case "coaching": TennisCoach.ResetTips(); break;
                    case "latency": if(tennis) tennis.DisplayLatency=m.value; break;
                    // one TV: the controller-only phone's TV credit follows the TV phone's (screenLag below, through the lobby)
                    case "sharedLatency": if(tennis) tennis.ShareDisplayLatency(m.value); break;
                    case "controllerSetup": if(tennis) tennis.SetControllerSetup(m.value>0); break;
                    case "cancelTimingCheck": if(tennis) tennis.CancelTimingCheck(); break;
                    case "timingCheck": if(tennis) tennis.StartTimingCheck(); break;
                    // The controller serve: the toss meter's reading, the aim in the target box,
                    // and walking along the baseline before a serve (held buttons: -1, 0, 1).
                    case "toss": if(tennis && !paused && !tennis.ControllerSetup) tennis.Toss(m.value); break;
                    case "serveAim": if(tennis) tennis.SetServeAim(m.value,m.value2); break;
                    case "nudge": if(tennis) tennis.ServeNudge=Mathf.Clamp(m.value,-1,1); break;
                    case "flash": if(!flashing) StartCoroutine(Flash(m.value)); break;
                    case "stallsReset": StallsReset(); break;   // the app: the match is on screen, its stall count starts now
                }
            } catch(Exception e) { Emit("error",e.Message); }
        }
        static System.Numerics.Quaternion? ReadyGrip(Message m) {
            if (!m.hasReadyPose) return null;
            var q = new System.Numerics.Quaternion(m.qx,m.qy,m.qz,m.qw);
            float length = q.LengthSquared();
            return !float.IsNaN(length) && !float.IsInfinity(length) && length > .5f
                ? System.Numerics.Quaternion.Normalize(q) : null;
        }
        IEnumerator Load(Message m) {
            loading=true; Ready=false; Active=true; sharedLag=-1; learnedLagSent=-1; multiplayerSession=!string.IsNullOrEmpty(m.network); session=m.session; token=m.token; Left=m.left;Touch=m.touch; lastSwing=0; lastSwingStart=0; lastSwingAbort=0; lastSample=-1; target=0; steeringTracked=false;
            onsetStrength=default; provenOnset=0;
            touch=m.touch;
            PartyCosmetics.ClubSkin = PartyCosmetics.ValidClub(m.clubSkin);
            PartyCosmetics.BallSkin = PartyCosmetics.ValidBall(m.ballSkin);
            PartyCosmetics.AccessorySkin = PartyCosmetics.ValidExtra(m.accessorySkin);
            PartyCosmetics.RacketSkin = PartyCosmetics.ValidRacket(m.racketSkin);
            PartyCosmetics.BowlingBallSkin = PartyCosmetics.ValidBowlingBall(m.bowlingBallSkin);
            GolferStyle.Body=m.female?GolferStyle.BodyKind.Female:GolferStyle.BodyKind.Male;
            GolferStyle.SkinTone=m.skin;
            GolferStyle.Edit(look => {
                look.Haircut = m.hairStyle;
                look.Hair = GolferStyle.HexOf(GolferStyle.HairColors[Mathf.Clamp(m.hairColor, 0, GolferStyle.HairColors.Length - 1)]);
                look.Shirt = m.shirt; look.Shorts = m.shorts; look.Shoes = m.accent;
            });
            AudioListener.volume=MuteWhenAutomated.Volume(m.sound); Haptics.Enabled=m.haptics; Haptics.Warm();   // automated runs stay silent
            PartyHold=false; Time.timeScale=1;
            companionScreen=m.companionScreen;
            OnTV=m.external || companionScreen;
            if(lowMemoryPending) UnloadUnused();
            // 11-30: 60 fps on every screen, and the Graphics preset the app sent (auto-picked from the phone's model the first time, or the
            // player's own): applied here, under the loading cover, and never changed by the game while it is up.
            GameGraphics.Set(m.quality);
            int rate=GameGraphics.Fps;
            Application.targetFrameRate=rate;
            QualitySettings.vSyncCount=0;
            PresentationPolicy.HoleFlyover=m.holeFlyover;
            PresentationPolicy.Configure(m.intros,m.presentationConstrained,m.bigMoments,!string.IsNullOrEmpty(m.network));
            GameGraphics.Apply(m.external);
            Debug.Log("[Graphics] "+m.sport+": "+GameGraphics.Describe(m.external));
            PresentationPolicy.Constrained |= TennisQuality.Current==TennisQuality.Tier.Low;
            // (a multiplayer golf phone without the TV draws only the upright controller sheet)
            // (bowling with no TV plays on the phone held upright: the lane runs up the screen under the controls)
            // (handheld golf: upright too, the game above the app's control deck)
            ConfigureHandheld(m);
            TennisQuality.FitScreen(m.external);   // (on the phone's own screen the 3D is drawn at the preset's lines, not the panel's 1179–1320)
            if(castScreen || companionScreen) CastScreenOrientation();
            // 11-25 (crash: UIKit's "no common orientation" when the TV came or went): Unity's view accepts upright and sideways and the
            // app's window decides (SportsAppDelegate's mask), so the two can never disagree mid-change
            else if(m.external || m.sport=="bowling" || handheld || (m.sport=="golf" && !string.IsNullOrEmpty(m.network))) FollowTheApp();
            else Screen.orientation=ScreenOrientation.LandscapeLeft;
            // The phone's loading bar follows the scene load.
            TennisVenue.Selected=TennisVenue.Parse(m.venue);
            GolfArcade.UI.MapSkin.LocalName=m.playerName ?? "";   // (UI OVERHAUL 11-15: HUDs show usernames, never YOU)
            GolfArcade.Bowling.BowlingVenue.Selected=GolfArcade.Bowling.BowlingVenue.Parse(m.venue);
            TennisVenue.CourtColorOverride=string.IsNullOrEmpty(m.courtHex) ? (Color?)null : HeroKit.Hex(m.courtHex);
            // (tennis builds the chosen character straight away, not the standard one first: TennisGame.LaunchFemale)
            TennisGame.LaunchFemale=m.sport=="tennis" ? m.female : (bool?)null;
            TennisGame.LaunchOpponent=m.sport=="tennis" && !string.IsNullOrEmpty(m.opponent) ? m.opponent : null;
            var op=BeginSceneLoad(m);
            float nextProgress=0;
            while(!op.isDone) {
                SceneLoadTick(op);
                if(Time.realtimeSinceStartup>=nextProgress) {
                    nextProgress=Time.realtimeSinceStartup+.1f;
                    Emit("loadProgress",Mathf.Clamp01(op.progress/.9f).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture));
                }
                yield return null;
            }
            Emit("loadProgress","1"); Emit("sceneReady","Scene loaded");
            Application.targetFrameRate=rate;   // (60: whatever a scene's Awake asked for)
            tennis=FindFirstObjectByType<TennisGame>(); golf=FindFirstObjectByType<GolfGame>(); bowling=FindFirstObjectByType<GolfArcade.Bowling.BowlingGame>();
            float deadline=Time.realtimeSinceStartup+15;
            while(m.sport=="tennis" && tennis && !tennis.Initialized && Time.realtimeSinceStartup<deadline) yield return null;
            while(m.sport=="bowling" && bowling && !bowling.Initialized && Time.realtimeSinceStartup<deadline) yield return null;
            if((m.sport=="tennis" && (!tennis || !tennis.Initialized)) || (m.sport=="golf" && !golf) || (m.sport=="bowling" && (!bowling || !bowling.Initialized))) {
                loading=false; SetPaused(true); Emit("error","The sport did not initialize its gameplay scene."); yield break;
            }
            if(tennis) { tennis.ElevatedCamera=m.tennisCamera=="elevated"; tennis.NativeControlled=true; tennis.AutoPlay=m.bench; if(m.difficulty>=0) tennis.OpponentDifficulty=Mathf.Clamp01(m.difficulty); tennis.SelectCharacter(m.female,true);
                TennisCoach.TipsEnabled=false;
                tennis.ApplyOutfit(TennisLook.Kit.From(m.shirt,m.shorts,m.accent,m.racket,m.skin));
                tennis.Player.Customize(m.skin,m.hairStyle,m.hairColor,m.faceShape,m.heightChoice,m.buildChoice,m.bodySize,TennisLook.Kit.From(m.shirt,m.shorts,m.accent,m.racket,m.skin));
                // The locker's look on the visible Hero V4 (the gameplay rig above is hidden).
                { var look=HeroKit.Style.From(m.skin,m.hairColor,m.hairStyle,TennisLook.Kit.From(m.shirt,m.shorts,m.accent,m.racket,m.skin),m.haircut>=0?m.haircut:(m.female?1:0),m.female);
                  // locker colour ranges: the exact skin / hair picked (else the preset index)
                  if(!string.IsNullOrEmpty(m.skinHex)) look.SkinTint=HeroKit.Hex(m.skinHex);
                  if(!string.IsNullOrEmpty(m.hairHex)) look.HairTint=HeroKit.Hex(m.hairHex);
                  look.BodySize=Mathf.Clamp01(m.bodySize<0?m.buildChoice/4f:m.bodySize);
                  look.AccessoryFinish=m.accessorySkin; look.RacketSkin=PartyCosmetics.RacketSkin; look.Hat=m.hat; tennis.SetPlayerLook(look); }   // kept and re-applied on every rebuild
                var mode=m.mode=="campaign" ? TennisGame.Mode.Campaign : m.mode=="training" ? TennisGame.Mode.Training : m.mode=="lesson" ? TennisGame.Mode.Tutorial
                    : TennisGame.Mode.Exhibition;
                tennis.SetDoubles(m.doubles && mode==TennisGame.Mode.Exhibition, m.partner, m.rivalPartner);
                tennis.ConfigureMatch(mode,m.opponent,m.opponentName,m.round,m.sets,m.games,
                    string.IsNullOrEmpty(m.coach) ? null : m.coach.Split('|')); }
            // the in-game setup holds the court while the phone scans and times the TV: online too, as in solo (2026-10-28); the phone
            // turns it off when play starts
            if(tennis) { tennis.EquipEmotes(m.emotes); tennis.SetControllerSetup(!m.bench); }
            if(bowling) BowlingLoaded(m);
            if(m.bench && !GetComponent<FrameProbe>()) gameObject.AddComponent<FrameProbe>().Report=r=>Emit("perf",r);
            if(golf) { golf.EquipResultEmotes(m.emotes); golf.SetRoundEvents(!m.noTwists,true,!m.noChallenges); golf.SetDailyRound(m.daily); golf.SetHoleInOne(m.holeInOne);
                // behind the plaza the first hole builds a slice a frame (the plaza keeps drawing); otherwise at once, under the TV's cover
                if(behindPlaza) { var steps=golf.PrepareNativeAddressSteps(m.course); while(steps.MoveNext()) { if(hub) hub.MatchLoading(.6f+.4f*steps.Current); yield return null; } }
                else golf.PrepareNativeAddress(m.course); }
            LessonAttach(m);   // NativeSportsSession.Lesson.cs
            if(golf && m.bench) {
                golf.gameObject.AddComponent<GolfVisualBenchmark>();
                golf.gameObject.AddComponent<SportsVisualTelemetry>().GolfBenchmarkEnabled=true;
            }
            if(!string.IsNullOrEmpty(m.network)) {
                // A configuration that fails (bad JSON, a match that cannot be set up) ends the load with an error the phone shows; thrown
                // here it killed this coroutine with the loading cover up and `loading` set for good.
                bool configured=false;
                try { SportsMultiplayer.Configure(m.network); configured=true; }
                catch(Exception e) { Debug.LogException(e); }
                if(!configured) { loading=false; SetPaused(true); Emit("error","The multiplayer match could not be set up."); yield break; }
            }
            gameplayCamera=tennis ? tennis.GameplayCamera : golf ? golf.GameplayCamera : bowling.GameplayCamera;
            if(golf && m.touch) golf.Swing.Armed=false;
            // First-use hitches, taken here under the loading cover: the announcer's takes (they loaded at the round's first line) and the
            // weather's shader variant (it switches on mid-round: its first frame compiled a dozen world shaders).
            if(golf) GameVoice.Preload();
            if(GolfArcade.Majestic.MajesticWeather.Current) RenderWarmup.Keyword(gameplayCamera,"MAJESTIC_WEATHER_ON");
            // 12-02: every world shader the hole uses, compiled under the cover (it cost 2.4 s, then 1.7 s mid-hole, on the Magma Open)
            if(golf) golf.WarmShaders();
            SetPaused(true);
            yield return behindPlaza ? HandOff(m) : Present(m.external,"ready");
            loading=false;
        }
        /// The phone controller's pause button: the app pauses and puts its pause screen up.
        void GolfPause() { if(Active && !paused) Emit("pauseRequest",""); }
        void GolfExit() {
            SetPaused(true); Emit("exit", "Golf session ended");
        }
        bool flashing;
        /// Delay probe for the phone: the whole TV goes black, then white, `count` times. The
        /// phone's camera, still aimed at the TV from setup, times when each white frame appears;
        /// "flash" reports when that frame's state was set, on the clock both sides share
        /// (SportsClock), so the difference is the TV's delay behind the game.
        IEnumerator Flash(float count) {
            flashing=true;
            var root=new GameObject("TV delay probe");
            var canvas=root.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=32000; canvas.targetDisplay=outputDisplay;
            var panel=new GameObject("Probe").AddComponent<UnityEngine.UI.Image>();
            panel.transform.SetParent(root.transform,false); panel.raycastTarget=false;
            var rt=panel.rectTransform; rt.anchorMin=Vector2.zero; rt.anchorMax=Vector2.one; rt.offsetMin=rt.offsetMax=Vector2.zero;
            int flashes=Mathf.Clamp(Mathf.RoundToInt(count),1,8);
            try {
                for(int i=0;i<flashes;i++) {
                    panel.color=Color.black; yield return new WaitForSecondsRealtime(1.25f);
                    panel.color=Color.white;
                    yield return new WaitForEndOfFrame();
                    Emit("flash",SportsClock().ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    yield return new WaitForSecondsRealtime(.45f);
                }
            } finally { Destroy(root); flashing=false; }
        }

        IEnumerator Present(bool external,string eventType) {
            Ready=false; frameRendered=false; firstFrameAt=0;
            float attachDeadline=Time.realtimeSinceStartup+8;
            while(!ConfigureDisplay(external)) {
                if(!external || Time.realtimeSinceStartup>=attachDeadline) {
                    Emit("error", external ? "The external display could not start. Check AirPlay and choose a map to retry." : "Gameplay camera is missing.");
                    yield break;
                }
                yield return null;
            }
            float deadline=Time.realtimeSinceStartup+8;
            while(!frameRendered && Time.realtimeSinceStartup<deadline) yield return null;
            if(!frameRendered) { Emit("error","Gameplay camera did not render a frame. Return to the menu and retry."); yield break; }
            Ready=true; Emit(eventType,"Gameplay camera rendered");
            // A tennis phone with no TV of its own is only a controller: it needs the match state, not the picture, so once the first
            // frame has proved the scene loaded it stops drawing (the phone is also tracking motion and running the camera).
            if(SportsMultiplayer.Active && SportsMultiplayer.Instance.Configuration.sport=="tennis"
               && SportsMultiplayer.Instance.Configuration.LocalView==NetworkConfiguration.ViewNone) gameplayCamera.enabled=false;
            // A golf guest's phone shows the controller sheet only (the course is on the host's TV).
            if(GolfGuestController) gameplayCamera.enabled=false;
            // Phone casting: a player's phone is only their controller (the game is on the screen phone): no picture here either.
            if(CastController) gameplayCamera.enabled=false;
        }
        /// A multiplayer golf phone without the round's TV: the host's TV shows the course, this phone its controller.
        /// (in handheld play the guest's own phone shows the round: its camera stays on)
        bool companionScreen;
        bool GolfGuestController => golf && !companionScreen && SportsMultiplayer.Active && !SportsMultiplayer.Instance.IsHost && outputDisplay==0 && !handheld;
        /// Phone casting: a player's phone with no TV of its own. Its game runs (it bowls its own ball, sends its own swing) but draws nothing.
        bool CastController => castController && SportsMultiplayer.Active && outputDisplay==0;
        bool ConfigureDisplay(bool external) {
            // The scene's UIScreen can appear after Unity's initial display cache was built.
            // Native code registers and activates that exact screen and returns its cache index.
            int index=external ? SportsPrepareExternalDisplay() : 0;
            if(index<0 || Display.displays.Length<=index || !gameplayCamera) return false;
            foreach(var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None)) {
                if(camera.targetTexture) continue; // Minimap/render-texture cameras are not TV cameras.
                if(camera.GetComponent<GolfArcade.UI.PhoneScreenOnly>()) continue; // the phone's own screen (golf's controller)
                camera.enabled=camera==gameplayCamera;
            }
            if(external) {
                // 1080p at most goes over AirPlay (the plugin caps the screen mode); TVLink draws the Graphics preset's size at 60.
                var d=Display.displays[index];
                TVLink.Attach(index);
                Debug.Log($"[SportsDisplay] external system {d.systemWidth}x{d.systemHeight} rendering {d.renderingWidth}x{d.renderingHeight}");
            }
            else TVLink.Detach();
            gameplayCamera.targetDisplay=index;
            outputDisplay=index; OnTV=index>0 || companionScreen;
            foreach(var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if(listener.enabled && !listener.GetComponent<PointClipAudioTap>()) listener.gameObject.AddComponent<PointClipAudioTap>();
            SportsRecorderConfigure(session,index);
            SportsRecorderPause(paused);
            gameplayCamera.rect=index==0 ? PhoneViewport : new Rect(0,0,1,1);
            float displayAspect=Display.displays[index].renderingWidth*gameplayCamera.rect.width/Mathf.Max(1,Display.displays[index].renderingHeight*gameplayCamera.rect.height);
            gameplayCamera.aspect=displayAspect;
            if(tennis) tennis.SetSplitDisplay(index,displayAspect);   // one TV shared by two players is split down the middle
            gameplayCamera.enabled=true;
            Debug.Log($"[SportsDisplay] camera={gameplayCamera.name} aspect={gameplayCamera.aspect} size={Display.displays[index].renderingWidth}x{Display.displays[index].renderingHeight}");
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if(!canvas.GetComponent<GolfArcade.UI.PhoneScreenOnly>()) canvas.targetDisplay=index;
            // (11-16: the standalone build's controller sheet is no longer drawn on the phone: the app's own controller plays golf)
            if(GolfGuestController || CastController) foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if(!canvas.GetComponent<GolfArcade.UI.PhoneScreenOnly>()) canvas.enabled=false;
            Debug.Log($"[SportsDisplay] Gameplay cameras routed to display {index}, active={Display.displays[index].active}");
            return true;
        }
        /// The player changed Settings → Graphics: the new preset on the screen the game is on now (TV: its drawing size too).
        void SetGraphics(string quality) {
            GameGraphics.Set(quality);
            GameGraphics.Apply(OnTV);
            Debug.Log("[Graphics] changed: "+GameGraphics.Describe(OnTV));
        }
        void SetPaused(bool value,string reason=null) { selfPaused=value; ApplyPause(reason); }
        void ApplyPause(string reason=null) {
            bool value=selfPaused||PartyHold;
            if(!selfPaused&&PartyHold&&!string.IsNullOrEmpty(reason)) reason=reason.ToUpperInvariant();
            paused=value; SportsRecorderPause(value); if(value && lowMemoryPending) UnloadUnused(); PauseReason=value ? (string.IsNullOrEmpty(reason) ? "PAUSED — tap Ready on your phone" : reason) : null;
            if(value) steeringTracked=false;
            if(value) TrackingWarning="";
            if(!value) { resumedAt=SportsClock(); if(tennis) tennis.LockLoadout(); if(golf) golf.TryNativePresentation(); }
            Time.timeScale=PartyHold?0:SportsMultiplayer.Active?1:value?0:1; Haptics.Release(); if(selfPaused && golf) golf.RequireNativeReady();
        }
        void Update() {
            if(loading) MenuLoadingUpdate();
            if(!Active || loading) return;
            TVLink.Tick();
            if(hubMode) { HubUpdate(); return; }
            StallsTick();
            // Rotation settles after scene loading; do not freeze the initial portrait aspect.
            if(gameplayCamera && outputDisplay==0 && Screen.height>0)
                gameplayCamera.aspect=Screen.width*gameplayCamera.rect.width/(Screen.height*gameplayCamera.rect.height);
            Sample latest = default; bool haveSample = false;
            double now = SportsClock();
            for(int i=0;i<64;i++) {
                if(SportsPollSample(out var sample)==0) break;
                if(!AcceptSample(sample,token,lastSample,now)) continue;
                lastSample=sample.time;
                latest=sample; haveSample=true;
                // Swing prediction reads every sample, not just the newest: the one that proves the stroke can be any of them.
                if(tennis && sample.predicting && onsetStrength.Add(sample.swingStart,sample.onsetTime,sample.time,sample.rotation)) provenOnset=sample.swingStart;
                if(bowling) BowlingSample(sample);   // the swing integrates every sample
                // Golf integrates the gyro path; network play forwards its samples.
                // Local tennis needs the latest position and cumulative stroke events,
                // not an animation replay of every queued controller sample.
                if(golf || (SportsMultiplayer.Active && !VersusTennis)) ApplySample(sample,now);
            }
            if(haveSample && !golf && (!SportsMultiplayer.Active || VersusTennis)) ApplySample(latest,now);
            // After the onset itself has been applied (BeginSwing), so the proven stroke is the one now on court.
            if(provenOnset>0) {
                if(tennis && !paused && !touch && provenOnset==lastSwingStart && (!SportsMultiplayer.Active || VersusTennis)) tennis.SwingProven();
                provenOnset=0;
            }
            // 11-21 playtest (phone-only bowling lesson: "the character would not move, even holding the ball"): this pause froze the
            // alley with no word on the game or the phone, whose deck still said "Hold to start". Bowling never needs it: the thumb
            // starts and ends a throw, and the sensors only matter while the ball is held. The first sample after a resume gets 2 s
            // (Core Motion can take longer than .5 s to start), so a slow sensor start no longer pauses golf or tennis either.
            if(!SportsMultiplayer.Active && !paused && !bowling && SportsClock()-Math.Max(lastSample,resumedAt)>(lastSample<resumedAt ? 2 : .5)) {
                SetPaused(true,"INPUT PAUSED — tap Ready on your phone"); Emit("error","Motion input stopped. Tap Ready on your phone.");
            }
            if((!SportsMultiplayer.Active || VersusTennis) && !paused && tennis && tennis.Player) {
                bool tracked = tennis.PlayerUsesTrackedMovement;
                if(tracked && !steeringTracked)
                    steeringOrigin=tennis.Player.transform.position.x-target*3.6f-tennis.AssistOffset;
                steeringTracked=tracked;
                // The assist moves the servo's reference, so steering cooperates with it
                // rather than fighting it back to the raw phone position.
                // Capture the receiving spot when the rally starts; zero phone movement
                // must not pull a D-pad-positioned receiver back to the court centre.
                float delta=target*3.6f+(tracked ? steeringOrigin+tennis.AssistOffset : 0)-tennis.Player.transform.position.x;
                tennis.SetLateralInput(tracked || touch ? Mathf.Clamp(delta*1.25f,-1,1) : 0, (tracked || touch) && Mathf.Abs(delta)>1.1f);
            }
            // The phone only shows this as status text; four updates a second is plenty and
            // keeps the per-frame string building out of the hot path.
            if(Time.unscaledTime>=nextFeedback) {
                nextFeedback=Time.unscaledTime+.25f;
                if(golf && Time.unscaledTime>=nextGolfController) {
                    nextGolfController=Time.unscaledTime+.25f;Emit("golfController","");
                }
                if(bowling) Emit("bowling",bowling.NativeState);
                // One TV (this phone draws both players): the TV credit it gives its own player goes to the controller-only phone,
                // whose player watches this same picture (MultiplayerService screenDelay → that phone's sharedLatency).
                if(VersusTennis && SportsMultiplayer.Active && SportsMultiplayer.Instance.Configuration.LocalView==NetworkConfiguration.ViewSplit && Mathf.Abs(tennis.Lag-sharedLag)>=.01f) {
                    sharedLag=tennis.Lag; Emit("screenLag",(sharedLag*1000).ToString("0",System.Globalization.CultureInfo.InvariantCulture));
                }
                // What play has learned of the lag (quick start T6): the app keeps it as this TV's timing at the end of the match.
                if(tennis && tennis.LagLearnedEnough && Mathf.Abs(tennis.Lag-learnedLagSent)>=.005f) {
                    learnedLagSent=tennis.Lag; Emit("learnedLag",(learnedLagSent*1000).ToString("0",System.Globalization.CultureInfo.InvariantCulture));
                }
                Emit("emoteState", paused ? "" : tennis ? tennis.EmoteWindow : golf ? golf.IntroEmoteWindow : "");
                // the intro's flyover can be skipped: who has asked ("voted|needed|1 when this phone has"; online, everyone must)
                Emit("introSkip", paused ? "" : tennis ? tennis.IntroSkipState : golf ? golf.IntroSkipState : "");
                // Results are durable state, not a one-shot event that can be lost
                // while the phone changes scenes or drains the bounded event queue.
                if(!multiplayerSession && tennis && tennis.Match.Complete)
                    Emit("matchOver",(tennis.Match.PlayerWonMatch?"won|":"lost|")+tennis.Match.FinalScore);
                string message=tennis?tennis.Feedback:golf?golf.NativeFeedback():"";
                if(!ReferenceEquals(message,lastFeedback) || Time.unscaledTime>=nextHeartbeat) {
                    lastFeedback=message; nextHeartbeat=Time.unscaledTime+1;
                    Emit("feedback",tennis?$"Hits {tennis.Hits} · {message}":message,tennis?tennis.Stamina:1);
                }
            }
            // While the aim is being turned the phone's map follows at 30 Hz, not the 4 Hz above: its landing mark, path and
            // aim ring were a quarter-second behind the thumb. One frame after the aim moved (the landing is worked out in
            // the game's frame), and it carries the map picture only when the map was re-framed (GolfGame freezes the framing while turning).
            EmitPuttLoad();
            if(golf && aimDirtyFrame>=0 && Time.frameCount>aimDirtyFrame && Time.unscaledTime>=nextAimEmit) {
                aimDirtyFrame=-1; nextAimEmit=Time.unscaledTime+AimEmitSeconds; nextGolfController=Time.unscaledTime+.25f;
                Emit("golfController","");
            }
        }
        const float AimEmitSeconds=1f/30;
        // A putt's backswing (12-08): its live feet to the phone at 30 Hz while it changes, a small event of its own (not the
        // whole controller reading), and a 0 when it is let go or struck.
        float nextPuttEmit; double puttFeetSent=-1;
        void EmitPuttLoad() {
            if(!golf || Time.unscaledTime<nextPuttEmit) return;
            double feet=System.Math.Round(golf.NativePuttLoadFeet,1);
            if(System.Math.Abs(feet-puttFeetSent)<.2 && !(feet==0 && puttFeetSent!=0)) return;
            puttFeetSent=feet; nextPuttEmit=Time.unscaledTime+AimEmitSeconds;
            Emit("puttLoad",feet.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture));
        }
        float sharedLag=-1, learnedLagSent=-1;
        TennisRules.OnsetStrength onsetStrength; int provenOnset;
        int aimDirtyFrame=-1; float nextAimEmit;
        /// Versus tennis plays the phone exactly as single player does (TennisGame.Versus).
        bool VersusTennis => tennis && tennis.Versus;
        internal static double DiagnosticClock => SportsClock();
        void ApplySample(in Sample sample,double now) {
            TrackingWarning = sample.degraded ? DegradedWarning : "";
            if(paused || !sample.valid) {
                lastSwing=Math.Max(lastSwing,sample.swing);
                lastSwingStart=Math.Max(lastSwingStart,sample.swingStart);
                lastSwingAbort=Math.Max(lastSwingAbort,sample.swingAbort);
                return;
            }
            if (ExperienceTrace.Enabled) {
                string sport = tennis ? "tennis" : "golf";
                if (sample.swingStart > lastSwingStart) ExperienceTrace.NativeEvent(sport, "onset-polled", sample.swingStart, EventTime(sample.onsetTime,sample.time));
                if (sample.swing > lastSwing) ExperienceTrace.NativeEvent(sport, "confirmation-polled", sample.swing, EventTime(sample.confirmationTime,sample.time));
                if (sample.swingAbort > lastSwingAbort) ExperienceTrace.NativeEvent(sport, "abort-polled", sample.swingAbort, EventTime(sample.abortTime,sample.time));
            }
            if(SportsMultiplayer.Active && !VersusTennis) {
                // Golf swings as in single player: the game strikes it and sends the host the shot.
                if(golf) { if(!touch && FreshEvent(sample.time,now,resumedAt)) golf.NativeMotion(sample); }
                else SportsMultiplayer.Sample(sample,touch);
                return;
            }
            target=Mathf.Clamp(sample.target,-1,1);
            if(tennis && !touch) tennis.AimInput=Mathf.Clamp(sample.aim,-1,1);
            if(golf && !touch && FreshEvent(sample.time,now,resumedAt)) golf.NativeMotion(sample);
            double onset = EventTime(sample.onsetTime,sample.time);
            double confirmed = EventTime(sample.confirmationTime,sample.time);
            double aborted = EventTime(sample.abortTime,sample.time);
            if(sample.swingStart>lastSwingStart) {
                lastSwingStart=sample.swingStart;
                if(tennis && FreshEvent(onset,now,resumedAt))
                    tennis.BeginSwing(sample.handSide,sample.lift,sample.strokeFacing,EventAge(onset,now));
            }
            if(sample.swing>lastSwing) {
                lastSwing=sample.swing;
                if(FreshEvent(confirmed,now,resumedAt) && (sample.swingStart==0 || confirmed>=onset)) {
                    if(tennis) tennis.RequestSwing(Mathf.Clamp01(sample.power),sample.handSide,sample.lift,sample.strokeFacing,EventAge(confirmed,now));
                }
            }
            if(sample.swingAbort>lastSwingAbort) {
                lastSwingAbort=sample.swingAbort;
                // A dropped candidate before a newer stroke must not cancel that stroke.
                if(tennis && aborted>=onset && FreshEvent(aborted,now,resumedAt)) tennis.AbortSwing();
            }
        }
        static double EventTime(double stamp,double sampleTime) => stamp>0 ? stamp : sampleTime;
        public static bool FreshEvent(double stamp,double now,double resumed) =>
            !double.IsNaN(stamp) && !double.IsInfinity(stamp) && stamp>=resumed && stamp>=now-.25 && stamp<=now+.05;
        public static float EventAge(double stamp,double now) => Mathf.Clamp((float)(now-stamp),0,.25f);
        const string DegradedWarning="Tracking degraded — keep the lens clear";
        string lastFeedback; float nextHeartbeat;
        void PresentationTrace(string line) => Emit("presentation",line);
        void Emit(string type,string message,float stamina=1)=>SportsEmit(JsonUtility.ToJson(new Event {golfController=type=="golfController" && golf ? golf.NativeControllerReading() : null,clock=SportsClock(),renderedAt=firstFrameAt,session=session,type=type,message=message,golfState=golf ? golf.NativeState : "",golfHasNextHole=golf && golf.NativeHasNextHole,golfShotReady=golf && golf.NativeShotReady,golfSwingState=golf ? golf.NativeSwingState : 0,presentationResultReady=!tennis || tennis.PresentationResultsReady,matchComplete=!multiplayerSession && tennis && tennis.Match.Complete,matchWon=!multiplayerSession && tennis && tennis.Match.PlayerWonMatch,finalScore=!multiplayerSession && tennis && tennis.Match.Complete ? tennis.Match.FinalScore : "",stamina=stamina,frame=Time.frameCount,paused=paused,playerX=tennis && tennis.Player ? tennis.Player.transform.position.x : 0,inputAge=lastSample<0 ? -1 : SportsClock()-lastSample}));
        public static bool AcceptSample(in Sample s,int expected,double previous,double now) =>
            s.version==Sample.Version && s.session==expected && s.time>previous && s.time>=now-.25 && s.time<=now+.05 &&
            !float.IsNaN(s.target) && !float.IsInfinity(s.target) && !float.IsNaN(s.power) && !float.IsInfinity(s.power) &&
            !float.IsNaN(s.aim) && !float.IsInfinity(s.aim) && !float.IsNaN(s.strokeFacing) && !float.IsInfinity(s.strokeFacing) &&
            !double.IsNaN(s.onsetTime) && !double.IsInfinity(s.onsetTime) &&
            !double.IsNaN(s.confirmationTime) && !double.IsInfinity(s.confirmationTime) &&
            !double.IsNaN(s.abortTime) && !double.IsInfinity(s.abortTime);
    }
}
