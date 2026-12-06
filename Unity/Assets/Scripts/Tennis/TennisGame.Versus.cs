using System;
using System.Collections.Generic;
using GolfArcade.Game;
using GolfArcade.Multiplayer;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// One message between the two players' phones in a versus match (see TennisGame.Versus).
    [Serializable] public sealed class VersusMessage
    {
        /// pose · swing · confirm · cancel · toss · catch · hit · whiff · point · fault · ready · emote · skip · syncRequest · sync · resync
        /// (a pose travels in VersusWire's compact text, everything else as this class's JSON)
        public string k;
        /// The sender's seat, the points played when it was sent, and the shared clock it refers to.
        public int s; public long n; public double t;
        // pose: where the sender's player stands and moves (their own court frame), the take-back and the serve routine
        public float x, z, vx, vz, prep, pt, wind;
        public bool bh, serve, held, walk;
        // swing / confirm
        public int kind; public float power; public bool prov;
        // toss / hit: positions and velocities in the sender's court frame
        public Vector3 p, v, d;
        public float spin, curve, rest, acc;
        // toss: gravity after its top (TennisRules.ServeFallGravity, slower on the sender's slow TV; 0 from an older phone = 9.81)
        public float fall;
        public bool srv, ult, sup, smash;
        public int grade;
        // point / fault: called by the phone the ball was coming to
        public bool toSender, win, ace;
        public string reason;
        // emote
        public int clip;
        // doubles (12-02): which of the sender's team the message is about (0 their own hero, 1 their teammate's: the partner they swing
        // for, or with four phones the person beside them); a pose's px/pz: where the other one stands when the sender plays both (w2)
        public int who; public float px, pz; public bool w2;
        // doubles hit (12-03): who of the other team takes it, as the hitter picked (its slot + 1; 0: nobody named, a serve), and whether
        // that team's two swap halves (the back player ran across)
        public int tk; public bool sw;
        // doubles, either partner may hit (12-04): a hit's place in the rally (the shots played with it; 0 from a build before 12-04),
        // so the same ball struck by both partners on two phones is one shot everywhere; a ready's `cap`: 1 = the sender plays this rule
        // (a build before 12-04 sends none, and the match keeps one taker a shot). New kind "live": who of the sender's team (`who`) is
        // up for the ball now, after it got past the other; older builds do not know it and ignore it.
        public int sh, cap;
        // sync: the score as the sender has it (their side first), after the CPU played for the receiver while it was away
        public string score;
        // ready / resync: the sender's score checksum as seat 0 sees it (VersusWire.ScoreChecksum; 0 = not sent)
        public int sum;
    }

    /// VERSUS: two people, one match, and each plays it exactly as single player plays — the same camera behind their own player, the
    /// same serve, strokes, contact, physics, HUD and presentation. The only change from single player is the far end of the court: the
    /// AI rival is switched off and the other person's player stands there instead, driven by what their phone does.
    ///
    /// Each phone simulates its own player (its swings are judged with no network delay, as in single player) and tells the other phone
    /// what that player does: a 30 Hz pose (position, run, take-back, serve routine) and events (a swing starting, the toss, each shot
    /// with its exact launch, a whiff, an emote). The receiving phone mirrors it onto its far end (x and z flip) and drives the rival's
    /// actor through the same calls the AI used, so every authored clip plays.
    ///
    /// The phone of the player the ball is coming to calls it (in, out, net, two bounces, a fault), as single player's rules do, and
    /// tells the other phone, which runs the same point presentation. A shot is replayed from the shared clock time it left the
    /// strings, so both phones have the ball in the same place at the same moment. The next point starts once both phones are ready.
    public sealed partial class TennisGame
    {
        /// A versus match: the rival is a real person on another phone.
        public bool Versus { get; private set; }
        /// This phone's seat (0 or 1).
        public int VersusSeat { get; private set; }
        /// The other player's name, for logs and tests.
        public string VersusRivalName { get; private set; }
        /// Messages sent and received (tests, diagnostics).
        public int VersusSent { get; private set; }
        /// The other phone's messages this game could not use: unreadable, or from its own seat (both phones in one seat).
        public int VersusUnreadable { get; private set; }
        public int VersusOwnSeat { get; private set; }
        /// One line of this versus match's traffic for the 10 s network stats (SportsMultiplayer.ReportStats → SportsDiagnostics.log).
        public string VersusStatsJson => Versus
            ? $"{{\"seat\":{VersusSeat},\"sent\":{VersusSent},\"received\":{VersusReceived},\"unreadable\":{VersusUnreadable},\"ownSeat\":{VersusOwnSeat},\"takeovers\":{VersusTakeovers},\"cpu\":{(VersusRivalByCpu ? "true" : "false")},\"rejoining\":{(VersusRejoining ? "true" : "false")},\"point\":{versusPoint}}}"
            : "null";
        public int VersusReceived { get; private set; }
        /// Points this phone has played (both phones count the same points).
        public long VersusPoints => versusPoint;
        /// The score sequence as this phone saw it (tests).
        public readonly List<string> VersusScoreLog = new();
        /// Point calls this phone made (it was the ball's receiver) and ones it took from the other phone.
        public int VersusCallsMade { get; private set; }
        public int VersusCallsTaken { get; private set; }
        /// Strokes the rival played on this phone, by kind (tests: every authored stroke reaches the far end).
        public readonly Dictionary<TennisActor.Stroke, int> VersusRivalStrokes = new();
        /// Where the rival's shot started on their phone vs their strings here (the remote launch; drawn smoothly from the strings).
        public readonly ContactGaps VersusRivalGaps = new();
        /// What a viewer sees at the rival's contact: how far the drawn ball had to jump to sit on their strings (a held contact), or
        /// how far from their strings it left (a shot that arrived before the ball reached them). Tests: mean under ~0.3 m.
        public readonly ContactGaps VersusRivalVisibleGaps = new();
        /// Times our shot waited on the rival's strings for their phone's shot, and how long in all.
        public int VersusHolds { get; private set; }
        /// One line per rival contact (tests): held or not, their stroke, the gaps, where the ball and they were.
        public readonly List<string> VersusContactLog = new();
        public float VersusHeldSeconds { get; private set; }
        /// Points whose ready found the two phones on different points or scores, and the host's score re-sent / taken here (tests).
        public int VersusMismatches { get; private set; }
        public int VersusResyncsSent { get; private set; }
        public int VersusResyncsTaken { get; private set; }
        /// The drawn ball eases from where it was (on the rival's strings) onto the shared flight: physics untouched, no visible jump.
        Vector3 versusBallOffset; float versusBallOffsetAt;
        const float VersusBlend = .15f;

        readonly Queue<VersusMessage> versusInbox = new();
        VersusMessage remotePose;
        long versusPoint, localReadySent = -2;
        // (each other phone's latest ready, its point number and score checksum: seatReadyLatest / seatReadySum, TennisGame.Teams)
        double readySince = -1, nextPoseSend, nextResync;
        /// A phone still short of the other's ready this long after its own is behind (a lost call) or stuck: the host's score goes out.
        public const double VersusBehindAfter = 6;
        /// A rally that has waited this long on the other phone (our shot is with them) lost a message: see VersusStallWatch.
        public const double VersusStallAfter = 6;
        double rallyWaitSince;
        /// Rallies restarted because a shot or a call never arrived (tests).
        public int VersusStalls { get; private set; }
        bool versusStarted;
        // the rival's serve: their toss (mirrored to this court), when it left the hand
        bool remoteTossed; Vector3 remoteTossOrigin, remoteTossDrift, remoteServeHeldAt; double remoteTossAt; float remoteTossFall = 9.81f;
        /// The rival's toss as this phone draws it (tests): in flight (not waiting on their strings), and its gravity after the top.
        public bool VersusRemoteTossFlying => remoteTossed && !holdingForRemote;
        public float VersusRemoteTossFall => remoteTossFall;
        // the rival's swing is about to meet our shot: the ball waits on their strings for their phone's shot (at most RemoteHoldMax)
        bool holdingForRemote, heldThisContact; double holdSince;
        /// How late the other phone's messages arrive (smoothed; seconds): the hold at the rival's strings never waits longer than a
        /// message takes (plus a beat), so a miss carries on at once.
        double peerDelay = .08;
        /// 12-02 (Adnan: "having a big delay would be a problem"): the rival's shot reaches this phone a network delay after it left
        /// their strings. Up to this much of that delay is given back: the ball starts from their strings when the message lands, so
        /// the player gets the whole flight to react, as in single player. Only lateness past it is flown on (a spike). The cost is
        /// paid at the other end: the shot we send back reaches their phone that much later, so our own shots towards them are drawn a
        /// little slower (VersusOutgoingRate) and the ball still meets their strings when their reply comes, without a freeze there.
        /// (kill switch: VERSUS_GIVEBACK=0 turns the give-back and the slower outgoing ball off, as before 12-02)
        public static readonly float VersusGiveBackMax = Environment.GetEnvironmentVariable("VERSUS_GIVEBACK") == "0" ? 0 : .12f;
        /// Seconds of the last rival shot's lateness given back (tests, diagnostics).
        public float VersusLastGiveBack { get; private set; }
        /// How fast our own shot towards the rival is drawn (1: real time). Set when it leaves our strings, from the expected wait.
        float versusOutgoingRate = 1;
        public float VersusOutgoingRate => RemoteRival && !incoming && Flow == Phase.Rally && !holdingForRemote ? versusOutgoingRate : 1;
        /// The slowest our shot is drawn (15 % slower): more than that would show; a longer wait is held on their strings as before.
        public const float VersusSlowestOutgoing = .85f;
        /// What our shot towards the rival waits for at their strings: their give-back on it and their reply's trip back (seconds).
        double ExpectedRivalWait => peerDelay + Math.Min(peerDelay, VersusGiveBackMax);
        /// Rate for our shot that lands it on their strings when their reply is due: `flight` real seconds to their hitting line.
        public static float OutgoingRate(float flight, float wait) => flight <= .05f || wait <= 0 ? 1 : Mathf.Clamp(flight / (flight + wait), VersusSlowestOutgoing, 1);
        /// How far a late rival shot is flown on when it lands here (seconds of flight): only lateness past the give-back.
        public static float FlownOn(float late) => Mathf.Min(.6f, Mathf.Max(0, late - Mathf.Min(Mathf.Max(0, late), VersusGiveBackMax)));
        /// 12-03 (Adnan: the joiner's play on one TV "looks bad", their serve "a bit laggy"): on one TV for two phones the phone with
        /// no screen is only a controller, and its player watches the TV phone's picture. There, a ball coming to them is drawn a
        /// network trip later than this phone flies it (the TV phone draws its shot slower so it meets their strings when their reply
        /// lands: VersusOutgoingRate, the give-back). The TV's own delay was credited (Lag, ShareDisplayLatency) but not that trip, so
        /// every swing landed a trip late here, the shot reached the TV another trip later, and the ball sat on their strings on the
        /// TV while the rival stood loaded. Rally swings now get that trip too; the lag learner still learns only the TV's delay.
        bool versusControllerOnly;
        /// This phone is a controller for one shared TV whose phone is on the other team: its rally swings get the picture's trip (tests).
        public bool VersusPictureCredited => versusControllerOnly;
        public float VersusPictureLate => RemoteRival && versusControllerOnly && VersusGiveBackMax > 0 ? Mathf.Clamp((float)peerDelay, 0, VersusGiveBackMax) : 0;
        double RemoteHoldMax => Math.Max(.06, Math.Min(.4, peerDelay * 1.6 + .03 + Math.Min(peerDelay, VersusGiveBackMax)));
        // calls made by this phone vs applied from the other
        bool applyingRemote, judgingOwnMiss, inFault;
        // our player's swing as last told to the other phone
        bool sentSwinging, sentProvisional; float sentSwingAge;
        bool hitQueued; string lastGradeLine;
        string[] rivalEmotes = TennisEmotes.Normalize(null);
        HeroTennisDriver.Clip? rivalIntroClip;
        float serveRoutine;

        double VersusClock => SportsMultiplayer.Instance ? SportsMultiplayer.Instance.SharedClock : Time.realtimeSinceStartupAsDouble;
        static Vector3 Mirror(Vector3 v) => new(-v.x, v.y, -v.z);

        /// Start a versus match (SportsMultiplayer, once the lobby's configuration is known). The local player keeps the locker look the
        /// launch gave it; the rival is rebuilt as the other person's hero in their colours.
        public void ConfigureVersus(NetworkConfiguration c)
        {
            if (Doubles) EndDoubles();   // (each team's own hero back in the live roles before the rival is rebuilt)
            Versus = true; networkConfigured = false;
            NativeControlled = true; AutoPlay = false; Drill = false; AimPractice = false;
            // (doubles seats 0..3: the team is seat % 2; the other team's first player, seat 0 or 1, is the rival built here)
            VersusSeat = Mathf.Clamp(c.Seat(c.localID), 0, c.doubles ? 3 : 1);
            // (four phones on one TV, 12-03: only a ball coming from the TV phone's side is drawn a trip late there, so only the
            // other team's controllers get the credit; the TV phone's teammate watches its own team's shots drawn on time)
            int tvSeat = -1; foreach (var p in c.participants) if (p.view == NetworkConfiguration.ViewSplit) tvSeat = p.seat;
            versusControllerOnly = c.LocalView == NetworkConfiguration.ViewNone && (tvSeat < 0 || tvSeat % 2 != VersusSeat % 2);
            ReadSeats(c);
            NetworkParticipant me = null, them = null;
            foreach (var p in c.participants) { if (p.seat == VersusSeat) me = p; else if (p.seat == 1 - VersusTeam) them = p; }
            VersusRivalName = them?.name ?? (CpuTeamMatch ? CpuTeamLeadKey(c.seed) : "Rival");
            rivalEmotes = TennisEmotes.Normalize(them?.loadout?.emotes);
            rivalIntroClip = null;   // (the rival emotes in their introduction only if their player picks one)
            if (them != null) RebuildRival(them);
            else if (CpuTeamMatch) RebuildCpuRival(TennisRoster.Find(CpuTeamLeadKey(c.seed)));   // (12-05: the same CPU lead on both phones)
            if (hud) { if (me != null) hud.PlayerName = me.name.ToUpperInvariant(); hud.OpponentName = VersusRivalName.ToUpperInvariant(); hud.EventLabel = VersusLabel(c.sets); }
            MatchSets = Mathf.Clamp(c.sets, 1, 3); MatchGames = Mathf.Clamp(c.games, 1, 6);
            // seat 0 serves first, as the lobby has always had it
            match = TennisMatch.New(VersusTeam == 0, MatchSets, MatchGames); ResetMatchStats(); matchReported = false; ResetMatchAbilities();
            // 12-02 online doubles: each phone's team is its player and a partner they swing for. 12-03 (Adnan: "make sure u can do
            // this for local"): on one shared TV too, each half of the split showing its team from behind (UpdateVersusSplit)
            if (c.doubles) SetupTeams(c);
            Hits = 0; Misses = 0; LongestRally = 0;
            versusInbox.Clear(); ClearPoses(); versusPoint = 0; localReadySent = -2; readySince = -1;
            ClearReadies(); nextResync = 0; handedBackAt = double.NegativeInfinity; mateTossed = false;
            PicksTaken = MateHits = MateSwings = MateHolds = MateServes = SeatTakeovers = SeatHandBacks = 0; RemoteLiveSwitches = 0;
            VersusMismatches = VersusResyncsSent = VersusResyncsTaken = VersusStalls = 0; rallyWaitSince = 0;
            versusStarted = false; remoteTossed = false; holdingForRemote = heldThisContact = false; hitQueued = false;
            sentSwinging = sentProvisional = false; VersusScoreLog.Clear(); VersusRivalStrokes.Clear();
            VersusSent = VersusReceived = 0; VersusCallsMade = VersusCallsTaken = 0; VersusUnreadable = VersusOwnSeat = 0;
            if (presentation) presentation.Bill(TennisVenue.Title, "CHALLENGER");
            // one TV for both players: two single-player views side by side
            if (c.LocalView == NetworkConfiguration.ViewSplit) BuildVersusSplit(VersusRivalName);
            BeginPoint();
        }

        /// The scoreboard's title, in single player's exhibition form ("EXHIBITION  ·  ONE SET").
        static string VersusLabel(int sets) => sets <= 1 ? "VERSUS  ·  ONE SET" : $"VERSUS  ·  FIRST TO {sets} SETS";
        /// The other person's player at the far end: their sex, skin and kit, moving like a player (not the AI's style).
        void RebuildRival(NetworkParticipant them)
        {
            if (!Opponent) return;
            Vector3 p0 = Opponent.transform.position; Quaternion r0 = Opponent.transform.rotation;
            Destroy(Opponent.gameObject);
            Opponent = new GameObject("Opponent — " + them.name).AddComponent<TennisActor>();
            Opponent.transform.SetPositionAndRotation(p0, r0);
            Opponent.Build(them.female, PlayerSkinFor(them.female), them.left, PlayerBody(them.female));
            Opponent.Motion = TennisActor.Style.Player;
            if (fx) HookActorFx(Opponent);
            { var s = TennisLook.AddContactShadow(Opponent.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Opponent.transform; }
            TennisHeroSetup.AttachRival(this);
            DressNetworkHero(Opponent, them);
            if (replay) replay.Build(new[] { Player.transform, Opponent.transform }, ball, GameplayCamera, OnReplayPose);
        }

        /// The other phone's message (SportsMultiplayer's "peer" packets). Applied at the start of the next frame, in order.
        public void ReceiveVersus(string json)
        {
            if (!Versus) return;
            VersusMessage m;
            if (VersusWire.IsPose(json)) { if (!VersusWire.TryDecodePose(json, out m)) { VersusUnreadable++; return; } }
            else try { m = JsonUtility.FromJson<VersusMessage>(json); } catch { VersusUnreadable++; return; }
            if (m == null || string.IsNullOrEmpty(m.k)) { VersusUnreadable++; return; }
            if (m.s == VersusSeat) { VersusOwnSeat++; return; }
            versusInbox.Enqueue(m);
        }

        void VersusSend(VersusMessage m, bool reliable = true, TennisActor about = null)
        {
            var net = SportsMultiplayer.Instance; if (!Versus || !net) return;
            // while the CPU plays the rival, or while this phone waits to rejoin, only the rejoin talk goes out (anything else would
            // reach the other phone late, about points it never played) — and the pose: after a dropped link BOTH phones have the CPU
            // playing the other, and the pose is how each hears the other is back (and hands back, the host's score standing)
            if (VersusRivalByCpu && m.k != "sync" && m.k != "pose") return;
            if (VersusRejoining && m.k != "syncRequest") return;
            m.s = VersusSeat; if (m.k != "ready" && m.k != "resync" && m.k != "sync") m.n = versusPoint; if (m.t == 0) m.t = VersusClock;
            if (m.k == "ready") m.cap = DoublesBothHit ? 1 : 0;
            DoublesStamp(m, about);
            // the pose is the one unreliable message: compact, so it is never too big to go unreliably
            net.SendPeer(m.k == "pose" ? VersusWire.EncodePose(m) : JsonUtility.ToJson(m), reliable); VersusSent++;
            CpuTeamReady(m);   // (12-05: this phone's CPU team is ready with it)
        }

        // ---------------------------------------------------------------- each frame

        /// Before the simulation: what the other phone said since the last frame.
        void VersusFrameStart()
        {
            int guard = 0;
            while (versusInbox.Count > 0 && guard++ < 64) ApplyVersus(versusInbox.Dequeue());
        }

        /// After the simulation: tell the other phone what our player did.
        void VersusFrameEnd()
        {
            if (!Player) return;
            // the swing as it happens on our player: started (with its kind), confirmed, called off
            // (not while our teammate's hero is up: their phone tells of its swing, ours would echo it)
            bool swinging = Player.Swinging && !MateLive;
            if (swinging && (!sentSwinging || Player.SwingAge + 1e-4f < sentSwingAge))
            {
                var kind = Player.Kind;
                VersusSend(new VersusMessage { k = "swing", kind = (int)kind, bh = Player.Backhand, power = Player.Power, prov = Player.Provisional,
                    t = VersusClock - Player.SwingAge / Mathf.Max(.01f, SpeedScale) });
                sentProvisional = Player.Provisional;
            }
            else if (swinging && sentProvisional && !Player.Provisional) { VersusSend(new VersusMessage { k = "confirm", power = Player.Power }); sentProvisional = false; }
            else if (!swinging && sentSwinging && sentProvisional && !MateLive) VersusSend(new VersusMessage { k = "cancel" });
            sentSwinging = swinging; sentSwingAge = swinging ? Player.SwingAge : 0;
            if (hitQueued)
            {
                hitQueued = false;
                // drawn a little slower towards the rival so it meets their strings when their reply is due (VersusGiveBackMax)
                float toLine = Opponent ? Opponent.transform.position.z - BallPosition.z : 0;
                versusOutgoingRate = RemoteRival && VersusGiveBackMax > 0 && BallVelocity.z > 1 && toLine > 0
                    ? OutgoingRate(toLine / BallVelocity.z / Mathf.Max(.01f, SpeedScale), (float)ExpectedRivalWait) : 1;
                // the ball leaves the strings once the hit-stop is over (the simulation stands still until then)
                var shot = new VersusMessage { k = "hit", reason = lastGradeLine, p = BallPosition, v = BallVelocity, spin = BallSpin, curve = ballCurve, rest = bounceRestitution,
                    srv = serveInFlight, ult = ultimateBall, sup = LastWasSupercharged, grade = (int)LastGrade, smash = Player.Kind == TennisActor.Stroke.Smash,
                    power = Player.Power, t = VersusClock + Mathf.Max(0, hitStop), sh = RallyShots };
                DoublesStampPick(shot);   // (doubles: who of theirs takes it, picked here for every phone)
                VersusSend(shot);
                HitRemember(shot);
            }
            if (VersusClock >= nextPoseSend)
            {
                nextPoseSend = VersusClock + 1 / 30.0;
                VersusSend(PoseMessage(), false);
            }
            CpuTeamFrameEnd();   // (12-05: the CPU team this phone plays, as seat 1's phone)
        }

        /// One line of the link's state (tests, diagnostics).
        public string VersusState => $"flow={Flow} point={versusPoint} ready(sent={localReadySent} theirs={ReadiesText} mine={VersusScoreSum}) started={versusStarted} mate={MateLive} " +
            $"suspended={VersusSuspended} cpu={VersusRivalByCpu} rejoining={VersusRejoining} incoming={incoming} reset={resetTimer:0.000} intro={IntroPlaying} " +
            $"run={(SportsMultiplayer.Instance && SportsMultiplayer.Instance.Running)} setup={ControllerSetup} calib={calibration != null} hitStop={hitStop:0.00} doubles={Doubles}";
        string ReadiesText { get { var b = new System.Text.StringBuilder(); foreach (int s in PeerSeats()) b.Append(s).Append(':').Append(seatReadyLatest[s]).Append('/').Append(seatReadySum[s]).Append(' '); return b.ToString().TrimEnd(); } }
        /// The score's checksum as seat 0 sees it (every phone computes the same number for the same score; seat 0's team's side first).
        int VersusScoreSum => VersusWire.ScoreChecksum(VersusWire.SeatZeroView(match, VersusTeam));
        /// When the phones disagree about the score, the host's stands (it reports the result; tests' seat 0 is the host). With more
        /// than two phones, the lowest seat still playing (the host, unless it has gone quiet).
        bool VersusScoreAuthority => TeamsLink ? TeamsAuthority
            : SportsMultiplayer.Instance && SportsMultiplayer.Instance.Configuration != null ? SportsMultiplayer.Instance.IsHost : VersusSeat == 0;

        /// Both phones have finished the last point's beat before a serve, on the same point with the same score: false holds play.
        /// A point never starts out of step. When the other phone is ready for another point or with another score (a call lost on the
        /// way, or a point played on only one phone), or is still short of ready VersusBehindAfter after this phone, the host's score
        /// goes out (sync) and the other phone takes it; both then say ready again. A silent phone is the AwayPolicy's (CPU) case.
        bool VersusMayPlay(long point)
        {
            if (!Versus) return true;
            if (VersusRejoining) return false;
            if (TeamsLink && TeamsHandBack()) return false;   // (someone is back: the score goes to them first, then everyone says ready again)
            if (VersusRivalByCpu) { if (!rivalBackPending) return true; HandBackRival(); }
            int sum = VersusScoreSum;
            if (localReadySent < point) { localReadySent = point; readySince = VersusClock; VersusSend(new VersusMessage { k = "ready", n = point, sum = sum }); }
            if (PeersReady(point, sum, out bool ahead)) return true;
            bool differs = ahead || VersusClock - readySince > VersusBehindAfter;
            if (differs && VersusClock >= nextResync)
            {
                nextResync = VersusClock + 1;
                if (VersusMismatches++ < 20) Debug.LogWarning($"[Versus] out of step at point {point} (sum {sum}): the others are ready for {ReadiesText}; "
                    + (VersusScoreAuthority ? "sending the host's score" : "asking the host for its score"));
                if (VersusScoreAuthority) SendScoreSync("resync");
                else VersusSend(new VersusMessage { k = "resync", n = point, sum = sum });
            }
            return false;
        }

        /// The host's score and point number to the other phone (it takes them and says ready again). The host goes to its own ready gate
        /// too, so its ready follows the sync: one still in a point the other phone has finished (that phone's call never arrived)
        /// starts that point again with it.
        void SendScoreSync(string why)
        {
            VersusResyncsSent++;
            VersusSend(new VersusMessage { k = "sync", n = versusPoint, score = JsonUtility.ToJson(match), reason = why, sum = VersusScoreSum });
            localReadySent = Math.Min(localReadySent, versusPoint - 1);
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            Debug.Log($"[Versus] point {versusPoint} starts again on both phones");
            if (Player.Swinging) Player.CancelSwing();
            remoteTossed = false; holdingForRemote = heldThisContact = false;
            BallVelocity = Vector3.zero; serveInFlight = false;
            Flow = Phase.PointOver; resetTimer = .0001f; faultDelay = 0;
        }

        /// The intro: play starts when both phones have finished theirs.
        bool VersusStartGate()
        {
            if (!Versus || versusStarted) return true;
            if (!SportsMultiplayer.Instance || !SportsMultiplayer.Instance.Running) return false;
            if (VersusMayPlayStart()) { versusStarted = true; return true; }
            return false;
        }
        bool VersusMayPlayStart()
        {
            const long start = -1;
            if (localReadySent < start) { localReadySent = start; readySince = VersusClock; VersusSend(new VersusMessage { k = "ready", n = start }); }
            if (!PeersStarted(start) && VersusClock - readySince <= 8) return false;
            for (int s = 0; s < 4; s++) seatHeard[s] = VersusClock;   // (the quiet watch starts with play: a phone still loading was not away)
            return true;
        }

        // ---------------------------------------------------------------- the other phone

        void ApplyVersus(VersusMessage m)
        {
            VersusReceived++;
            if (TeamsLink) SeatHeardAgain(m.s, m);
            if (!VersusAwayFilter(m)) return;
            double age = VersusClock - m.t;
            if (m.k != "hit" && age >= 0 && age < 1) peerDelay += (age - peerDelay) * .05;   // (a hit's time is when the ball leaves, ahead of sending)
            // our teammate's phone (four-phone doubles): its hero is on our side of the net, unmirrored, and its calls are our team's
            if (m.k == "hit" && !VersusHitStands(m)) return;   // (12-04: the same ball struck by both partners: the first shot stands)
            bool mate = FromMate(m);
            if (mate && MateSwingBeside(m)) return;            // (12-04: our teammate swings for their own hero while ours is up)
            if (mate) { if (m.k == "swing" || m.k == "toss" || m.k == "hit") MateLiveFix(m); }
            else DoublesRemoteLive(m);
            var actor = mate ? Player : Opponent;
            if (mate && (m.k == "confirm" || m.k == "cancel" || m.k == "whiff") && HeroOf(m) != Player) return;   // (about a hero that is not up here)
            switch (m.k)
            {
                case "pose": StorePose(m); break;
                case "ready": SeatReady(m); break;
                // the other phone found us out of step (or its rally stalled): the host answers with its score, and starts the point again
                // if it is in one, unless the two agree at the ready gate; then our ready went missing, so it goes again
                case "resync":
                    if (VersusClock < nextResync) break;
                    nextResync = VersusClock + 1;
                    if (VersusScoreAuthority && (m.n != versusPoint || (m.sum != 0 && m.sum != VersusScoreSum) || (Flow != Phase.PointOver && Flow != Phase.MatchOver))) SendScoreSync("resync");
                    else if (localReadySent == versusPoint) VersusSend(new VersusMessage { k = "ready", n = versusPoint, sum = VersusScoreSum });
                    break;
                case "swing": if (mate) MateSwing(m); else RemoteSwing(m); break;
                case "confirm": if (actor.Swinging) actor.Confirm(m.power); break;
                case "cancel": if (actor.Swinging && actor.Provisional) actor.CancelSwing(); break;
                case "toss":
                    if (mate) { MateTossStart(m); break; }
                    if (Flow != Phase.OpponentServe) break;
                    remoteTossed = true; remoteTossOrigin = Mirror(m.p); remoteTossDrift = Mirror(m.d); remoteTossAt = m.t; remoteTossFall = VersusWire.TossFall(m.fall); heldThisContact = holdingForRemote = false;
                    rivalServePredicted = false;   // (a second serve after a fault gets its own)
                    break;
                // (they never swung: a serve started here for them is called off, and the next toss may get one again)
                case "catch":
                    if (mate) { mateTossed = false; break; }   // (our teammate's toss, on their phone)
                    remoteTossed = false; rivalServePredicted = false;
                    if (rivalPredicted && Opponent.Swinging) { Opponent.CancelSwing(); rivalPredicted = false; }
                    break;
                case "hit": if (mate) MateHit(m); else RemoteHit(m); break;
                case "whiff":
                    if (fx) fx.Whiff(actor.transform.position, actor.SweetSpot.position);
                    if (sounds) sounds.Gasp();
                    break;
                case "live": if (mate) MateLiveTold(m); break;   // (12-04: the ball got past one of a team; the other team's: DoublesRemoteLive)
                case "point": RemotePoint(m); break;
                case "fault": RemoteFault(m); break;
                // the other phone asked to skip its intro's flyover (or saw it through): `kind` is its intro number
                case "skip": if (presentation) presentation.RemoteSkip(m.kind); break;
                case "emote":
                {
                    var hero = (Doubles ? HeroOf(m) : null) ?? Opponent;
                    var driver = hero ? hero.GetComponentInChildren<HeroTennisDriver>() : null;
                    var clip = (HeroTennisDriver.Clip)m.clip;
                    if (IntroPlaying && !mate) rivalIntroClip = clip;
                    else if (IntroPlaying) { }
                    else if (driver) driver.PlayEmote(clip);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- the rival's swing, started as the AI's is
        //
        // 12-03 (Adnan: "the joiner and their opponent should get a smooth experience when the other interacts with the ball ... it
        // should feel like playing the computer"). A person's swing reaches this phone late by design: their phone puts it ahead by
        // their TV's delay and the motion detection (CompensateDisplayDelay), so its message says it began ~0.15-0.3 s ago, which is
        // about the whole of a stroke. Waiting for it left the rival standing in their take-back while our ball arrived, then a whip
        // and the ball parked on their strings: the freeze. Now this phone starts their stroke when the AI would (OpponentSwingLead,
        // paced onto the ball as the AI's is), and their own stroke, when it lands, takes over on the same contact moment: kept if it is
        // the same stroke, the clip swapped if not. Their phone still decides the shot (the hit message): only the picture is ahead.
        // (kill switch: VERSUS_PREDICT=0 waits for their phone's stroke, as before 12-03)
        public static bool VersusPredictSwings = Environment.GetEnvironmentVariable("VERSUS_PREDICT") != "0";
        /// The rival's current stroke was started here, not yet told by their phone.
        bool rivalPredicted;
        /// The rally shot (RallyShots) and the serve a stroke was already started for here (one each).
        int rivalPredictedShot = -1; bool rivalServePredicted;
        /// Strokes started here ahead of their phone's, and how many their phone's stroke then kept or swapped (tests, diagnostics).
        public int VersusPredictedSwings { get; private set; }
        public int VersusPredictionsKept { get; private set; }
        public int VersusPredictionsSwapped { get; private set; }

        /// Our shot is about to reach the rival: start their stroke now, as the AI does, unless their phone's has already come.
        void PredictRemoteSwing()
        {
            if (!Opponent.Swinging) rivalPredicted = false;
            if (Flow != Phase.Rally) { rivalPredictedShot = -1; return; }   // (a fault's second serve is shot 1 again)
            if (!VersusPredictSwings || incoming || Opponent.Swinging || holdingForRemote || heldThisContact || BallVelocity.z <= .5f) return;
            if (rivalPredictedShot == RallyShots) return;
            // (our shot is drawn slower than game time towards them: VersusOutgoingRate)
            float rate = Mathf.Max(.5f, VersusOutgoingRate);
            float toArrive = TimeToPlane(Opponent.transform.position.z - .65f);
            if (toArrive <= 0 || toArrive / rate > OpponentSwingLead) return;
            rivalPredictedShot = RallyShots;
            Vector3 arrive = PredictBall(toArrive);
            // only a ball they are set to play from where they stand: a wide one (a run, a dive) or one over their head (a smash) waits
            // for the stroke their phone picks
            if (Mathf.Abs(arrive.x - Opponent.transform.position.x) > 1.8f || arrive.y > 1.9f) return;
            bool ballRight = arrive.x > Opponent.transform.position.x;
            Opponent.Swing(.62f, ballRight != Opponent.LeftHanded);
            rivalPredicted = true; VersusPredictedSwings++;
            float natural = Opponent.TimeToContact;
            float lead = PlanContact(Opponent, natural * .6f * rate, Mathf.Min(natural * 1.6f, .45f) * rate, out Vector3 meet) / rate;
            Opponent.PaceToContact(lead); Opponent.GuideContact(meet, lead);
        }

        /// The rival tosses: start their serve so its contact frame meets the toss on the way down, as the AI's serve does. Their
        /// phone's serve re-times it when it comes (RemoteSwing).
        void PredictRemoteServe()
        {
            if (!VersusPredictSwings || rivalServePredicted || Opponent.Swinging || holdingForRemote || heldThisContact) return;
            float now = RemoteTossAge, best = float.MaxValue, lead = -1;
            Vector3 aim = Opponent.ContactPoint(TennisActor.Stroke.Serve, false);
            for (float t = 0; t <= 1.6f; t += TennisBall.Step)
            {
                if (now + t < TennisRules.ServeApex) continue;   // met coming down, never on the rise
                float d = (RemoteToss(now + t) - aim).sqrMagnitude;
                if (d < best) { best = d; lead = t; }
            }
            if (lead < 0 || lead > RivalServeLead) return;
            rivalServePredicted = true; rivalPredicted = true; VersusPredictedSwings++;
            Opponent.Serve(.55f);
            Opponent.PaceToContact(lead, .4f); Opponent.GuideContact(RemoteToss(now + lead), lead);
        }
        /// How long before contact the AI's serve starts its swing (TennisGame OpponentServe: swing at 0.67 of a 0.85 s toss).
        const float RivalServeLead = .18f;

        /// Their phone's stroke reached us while ours for them was already under way: keep it (the same stroke), or swap the clip
        /// onto theirs with the same contact moment. True when handled. A serve takes their timing: its contact is when their
        /// swing began on the shared clock plus a serve's approach.
        bool AdoptPredictedSwing(VersusMessage m, TennisActor.Stroke kind)
        {
            if (!rivalPredicted || !Opponent.Swinging) return false;
            rivalPredicted = false;
            float power = Mathf.Max(.1f, m.power);
            float ttc = Opponent.TimeToContact;
            if (kind == TennisActor.Stroke.Serve && Opponent.Kind == TennisActor.Stroke.Serve)
            {
                Opponent.Confirm(power); VersusPredictionsKept++;
                if (!remoteTossed) return true;
                float theirs = TennisRules.SweetTime - (float)Math.Max(0, VersusClock - m.t) * SpeedScale;
                if (theirs > .02f && Mathf.Abs(theirs - ttc) > .05f)
                {
                    float now = RemoteTossAge;
                    Opponent.PaceToContact(theirs, .4f); Opponent.GuideContact(RemoteToss(now + theirs), theirs);
                }
                return true;
            }
            if ((kind == Opponent.Kind && m.bh == Opponent.Backhand) || ttc < .04f) { Opponent.Confirm(power); VersusPredictionsKept++; return true; }
            // another stroke (a lob, a slice, the other wing): their clip from the pose on screen, onto the same contact
            Vector3 meet = Opponent.GuideBall;
            Opponent.CancelSwing();
            Opponent.Swing(power, m.bh, kind, false);
            Opponent.PaceToContact(ttc); Opponent.GuideContact(meet, ttc);
            VersusPredictionsSwapped++;
            return true;
        }

        /// The rival starts a stroke: the same clip their own screen shows, caught up for the time the message took, and paced so their
        /// strings meet our ball as the AI's did.
        void RemoteSwing(VersusMessage m)
        {
            var kind = (TennisActor.Stroke)m.kind;
            if (AdoptPredictedSwing(m, kind)) { VersusRivalStrokes[kind] = VersusRivalStrokes.TryGetValue(kind, out int seen) ? seen + 1 : 1; return; }
            if (Opponent.Swinging && !Opponent.Provisional) return;
            if (Opponent.Swinging) Opponent.CancelSwing();
            Opponent.Swing(Mathf.Max(.1f, m.power), m.bh, kind, m.prov);
            VersusRivalStrokes[kind] = VersusRivalStrokes.TryGetValue(kind, out int c) ? c + 1 : 1;
            float late = (float)Math.Max(0, VersusClock - m.t) * SpeedScale;
            if (late > 0) Opponent.AdvanceSwing(Mathf.Max(0, Mathf.Min(late, Opponent.TimeToContact - .02f)));
            if (kind == TennisActor.Stroke.Serve) { if (remoteTossed) PlanRemoteServeContact(); return; }
            if (Flow == Phase.Rally && !incoming && BallVelocity.z > .5f)
            {
                float natural = Opponent.TimeToContact;
                float lead = PlanContact(Opponent, natural * .6f, Mathf.Min(natural * 1.6f, .45f), out Vector3 meet);
                Opponent.PaceToContact(lead); Opponent.GuideContact(meet, lead);
            }
        }

        /// Where the rival's toss is, `t` game seconds after it left the hand (their own toss rule, PlayerToss, on this court):
        /// down from the top at the gravity their phone sent.
        Vector3 RemoteToss(float t)
        {
            float fall = t - TennisRules.ServeApex;
            float y = fall <= 0 ? 9.81f * TennisRules.ServeApex * t - 4.905f * t * t : TossTop - .5f * remoteTossFall * fall * fall;
            return remoteTossOrigin + remoteTossDrift * t + new Vector3(0, y, 0);
        }
        /// When their phone catches a toss nobody swung at (their serveCatchAt: later by as much as a slower fall takes).
        float RemoteCatchAt => TennisRules.ServeCatch + Mathf.Sqrt(2 * TossTop / remoteTossFall) - TennisRules.ServeApex;
        float RemoteTossAge => (float)Math.Max(0, (VersusClock - remoteTossAt) * TennisRules.ServePace);

        void PlanRemoteServeContact()
        {
            float now = RemoteTossAge, best = float.MaxValue, lead = TennisBall.Step;
            Vector3 aim = Opponent.AuthoredContact;
            for (float t = TennisBall.Step; t <= 1.6f; t += TennisBall.Step)
            {
                float d = (RemoteToss(now + t) - aim).sqrMagnitude;
                if (d < best) { best = d; lead = t; }
            }
            Opponent.PaceToContact(lead, .05f);
            Opponent.GuideContact(RemoteToss(now + lead), lead);
        }

        /// The rival's shot (or serve) left their strings: the ball as their phone launched it, on this court, flown on to now.
        void RemoteHit(VersusMessage m)
        {
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            bool held = holdingForRemote || heldThisContact;
            if (holdingForRemote) VersusHeldSeconds += (float)(VersusClock - holdSince);
            holdingForRemote = false; heldThisContact = false;
            Vector3 strings = Opponent.SweetSpot ? Opponent.SweetSpot.position : BallPosition;
            Vector3 start = Mirror(m.p);
            Vector3 shown = ball ? ball.position : BallPosition;
            VersusRivalGaps.Add(Vector3.Distance(strings, start));
            if (!held) VersusRivalVisibleGaps.Add(Vector3.Distance(strings, shown));
            if (VersusContactLog.Count < 400)
                VersusContactLog.Add($"{(held ? "HELD" : "FREE")} srv={m.srv} kind={(Opponent.Swinging ? Opponent.Kind.ToString() : "-")} swinging={Opponent.Swinging} age={(Opponent.Swinging ? Opponent.ContactAge - TennisRules.SweetTime : 0):+0.00;-0.00} " +
                    $"shown-strings={Vector3.Distance(strings, shown):0.00} launch-strings={Vector3.Distance(strings, start):0.00} ballZ={shown.z:0.0} oppZ={Opponent.transform.position.z:0.0} dx={start.x - Opponent.transform.position.x:+0.0;-0.0} late={(VersusClock - m.t) * 1000:0}ms");
            if (m.srv) { remoteTossed = false; Opponent.ReachTossHand(Vector3.zero, 0); }
            // the shot left their strings before their stroke here reached the ball: bring the racket through to contact now, so the
            // ball leaves a racket that is there (not one still in its take-back)
            if (Opponent.Swinging && Opponent.TimeToContact > .03f) Opponent.PaceToContact(.03f, 1);
            rivalPredicted = false;
            int shots = RallyShots;
            InjectBall(start, Mirror(m.v));
            BallSpin = m.spin; ballCurve = -m.curve; bounceRestitution = m.rest;
            serveInFlight = m.srv; serveFromNearSide = false; opponentShot = default; sinceStrike = 0; opponentMissReason = null;
            RallyShots = m.srv ? 1 : shots + 1;
            DoublesTakeFromHit(m, true);   // (doubles: who of ours takes it, as the hitter picked)
            ultimateBall = m.ult;
            flightGrade = (Timing)m.grade; flightSuper = m.sup || m.ult;
            if (ballTrail) { ballTrail.startWidth = m.ult ? .45f : .12f; ballTrail.startColor = Color.white; }
            if (rightHud && !m.srv && !string.IsNullOrEmpty(m.reason)) {
                rightHud.ShowGrade((Timing)m.grade, m.sup, m.reason);
                rightHud.ShowCause(m.reason.StartsWith("EARLY") ? "EARLY" : m.reason.StartsWith("LATE") ? "LATE" : "");
            }
            if (fx) fx.OpponentContact(start, m.ult);
            if (sounds) sounds.RivalHit(m.srv ? .8f : Mathf.Lerp(.5f, .9f, m.power));
            contactHitter = Opponent; OpponentStruck?.Invoke();
            if (juice) juice.EndLiveShot();
            Player.SplitStep();
            Feedback = m.srv ? "Opponent serves" : "Incoming";
            // the ball has been flying on the other phone since it left their strings: up to VersusGiveBackMax of that is given back
            // (the flight starts at their strings), only a spike past it is flown on
            float late = (float)Math.Max(0, VersusClock - m.t);
            VersusLastGiveBack = Mathf.Min(late, VersusGiveBackMax); versusOutgoingRate = 1;
            float ahead = FlownOn(late) * SpeedScale;
            for (; ahead >= TennisBall.Step && Flow == Phase.Rally; ahead -= TennisBall.Step) SimulateBall(TennisBall.Step);
            previousBall = BallPosition;
            versusBallOffset = shown - BallPosition; versusBallOffsetAt = Time.unscaledTime;
            if (versusBallOffset.sqrMagnitude > 25) versusBallOffset = Vector3.zero;   // a ball from somewhere else entirely: no slide across the court
        }

        /// The other phone called a ball that was coming to its player.
        void RemotePoint(VersusMessage m)
        {
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            // (toSender: the point went to the sender's team: ours when our teammate called it)
            bool mate = FromMate(m), toPlayer = mate ? m.toSender : !m.toSender;
            Feedback = mate ? (string.IsNullOrEmpty(m.reason) ? (toPlayer ? "POINT" : "WINNER") : m.reason) : ReasonHere(m.reason, toPlayer, m.ace);
            applyingRemote = true; VersusCallsTaken++;
            try { AwardPoint(toPlayer, toPlayer && m.win); } finally { applyingRemote = false; }
        }

        /// The other phone called a serve fault (theirs on our serve, or their own missed toss).
        void RemoteFault(VersusMessage m)
        {
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            Feedback = m.reason;
            applyingRemote = true; VersusCallsTaken++;
            // the server was the sender's team's when they missed their own toss (ours, from our teammate); otherwise the other team's
            bool mate = FromMate(m);
            try { Fault(mate ? m.toSender : !m.toSender); } finally { applyingRemote = false; }
            if (m.toSender && mate) { mateTossed = false; Player.ReachTossHand(Vector3.zero, 0); }
            else if (m.toSender) { remoteTossed = false; Opponent.ReachTossHand(Vector3.zero, 0); }
        }

        /// A call's words from this side of the net ("Opponent nets it" over there is our "NET" here).
        static string ReasonHere(string reason, bool toPlayer, bool ace)
        {
            if (string.IsNullOrEmpty(reason)) return toPlayer ? "WINNER" : "POINT";
            if (reason.StartsWith("Opponent nets")) return "NET";
            if (toPlayer && ace) return "ACE";
            if (toPlayer && (reason.StartsWith("DOUBLE BOUNCE") || reason.StartsWith("MISSED") || reason.StartsWith("WHIFF"))) return "WINNER";
            return reason;
        }

        /// May this phone call the ball now? Only the ball's receiver calls it, plus a server who missed their own toss (and every
        /// ball while the CPU plays the rival).
        /// (doubles: a ball coming to our teammate's hero is theirs to call, on their phone)
        /// (12-04: nor while our own hero swings at a ball that was going to our teammate's, DoublesClaim: a miss leaves it theirs)
        bool VersusJudges => !Versus || VersusRivalByCpu || applyingRemote || (incoming && !MateLive && !doublesClaimFrom) || judgingOwnMiss || CpuTeamJudges;

        /// After AwardPoint ran here as the ball's receiver: tell the other phone.
        void VersusPointCalled(bool toPlayer, bool winner, string call)
        {
            if (!Versus) return;
            versusPoint++;
            VersusScoreLog.Add($"{match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}");
            if (applyingRemote || inFault) return;
            VersusCallsMade++;
            // the ball beat this phone's player: the other player's winner (an ace off a serve that was never returned)
            bool beaten = !toPlayer && (call == "DOUBLE BOUNCE" || (call != null && call.StartsWith("MISSED")));
            VersusSend(new VersusMessage { k = "point", toSender = toPlayer, win = beaten, ace = beaten && RallyShots <= 1, reason = call, n = versusPoint - 1 });
        }

        void VersusFaultCalled(bool nearServer)
        {
            if (!Versus || applyingRemote) return;
            VersusCallsMade++;
            // toSender: the fault is the sender's own (they missed their toss), so the other phone applies it to its rival
            VersusSend(new VersusMessage { k = "fault", toSender = nearServer, reason = Feedback });
        }

        /// The rival's half of a frame: where they are (their pose, mirrored), and nothing the AI would have decided.
        void UpdateRemoteOpponent(float dt)
        {
            sinceStrike += dt;
            PredictRemoteSwing();
            var pose = RivalPose;
            if (pose == null) { Opponent.Advance(dt, 0); return; }
            float age = Mathf.Clamp((float)(VersusClock - pose.t), 0, .22f);
            // their court frame: +x their right, +z toward the net; here they face -z, so both flip
            Vector3 target = Mirror(new Vector3(pose.x + pose.vx * age, .035f, pose.z + pose.vz * age));
            // Our shot reaching them: their phone has them where their strings meet it (honest contact there), but their pose is a message
            // old. As the ball arrives, line them up the way their own game does, so the racket here meets the ball here too.
            if (Flow == Phase.Rally && !incoming && BallVelocity.z > .5f && Opponent.SweetSpot)
            {
                float toArrive = TimeToPlane(Opponent.transform.position.z - .65f);
                if (toArrive > -.05f && toArrive < .55f)
                {
                    Vector3 arrive = PredictBall(Mathf.Max(0, toArrive));
                    bool backhand = Opponent.Swinging ? Opponent.Backhand : (arrive.x >= Opponent.transform.position.x) != Opponent.LeftHanded;
                    var kind = Opponent.Swinging ? Opponent.Kind : TennisActor.Stroke.Drive;
                    float lineX = arrive.x - (Opponent.ContactPoint(kind, backhand) - Opponent.transform.position).x;
                    float w = 1 - Mathf.Clamp01(toArrive / .55f);
                    if (Mathf.Abs(lineX - target.x) < 1.6f) target.x = Mathf.Lerp(target.x, lineX, w * w * (3 - 2 * w));
                }
            }
            Vector3 current = Opponent.transform.position;
            Vector3 next = (target - current).sqrMagnitude > 9 ? target : Vector3.Lerp(current, target, 1 - Mathf.Exp(-dt * 30f));
            next.y = .035f;
            Opponent.transform.position = next;
            Opponent.Advance(dt, pose.vx, pose.vz);
        }

        /// The rival's take-back as the ball comes to them (their own preparation, told by their phone).
        void UpdateRemoteAttention()
        {
            var pose = RivalPose;
            if (Flow != Phase.Rally || Opponent.Swinging || pose == null) { if (Flow == Phase.Rally && !Opponent.Swinging) Opponent.Prepare(0, false); return; }
            Opponent.Prepare(pose.prep, pose.bh);
        }

        /// The rival serving: bouncing the ball and winding up as their phone says, then their toss (one flight both phones share).
        void RemoteServeStep(float dt)
        {
            serveTimer += dt;
            previousBall = BallPosition;
            var pose = RivalPose;
            if (!remoteTossed)
            {
                float windStart = TennisRules.ServeTossDelay - TennisServeRoutine.WindUp;
                float routine = 0, prepare = 0;
                if (pose != null && pose.held)
                {
                    float age = Mathf.Clamp((float)(VersusClock - pose.t), 0, .2f) * TennisRules.ServePace;
                    // on a shared TV the other player times their toss on the meter under their own feet, as in single player
                    if (VersusSplit && tossMeter) { if (pose.wind < 0 && !pose.walk) tossMeter.RunAt(Opponent.transform.position, pose.pt + age); else if (tossMeter.gameObject.activeSelf) tossMeter.Hide(); }
                    if (pose.wind < 0)
                    {
                        float loop = windStart + .6f;
                        routine = pose.walk ? 0 : Mathf.Min(Mathf.Repeat(pose.pt + age, loop), windStart - .001f);
                    }
                    else
                    {
                        float wind = pose.wind + age;
                        routine = windStart + TennisServeRoutine.WindUp * Mathf.Clamp01(wind / TennisRules.ServeWindUp);
                        prepare = Mathf.Clamp01(wind / TennisRules.ServeWindUp) * .4f;
                    }
                }
                TennisServeRoutine.Pose(Opponent, routine, out Vector3 held, out Vector3 palm);
                BallPosition = held; Opponent.ReachTossHand(palm, 1); Opponent.Prepare(prepare, false, true);
                return;
            }
            float tossAge = RemoteTossAge;
            PredictRemoteServe();
            if (VersusSplit && tossMeter && tossMeter.gameObject.activeSelf) tossMeter.Hide();
            // their serve's racket is at the ball: it waits on the strings for their phone's serve (as a rally shot does)
            if (Opponent.Swinging && Opponent.Kind == TennisActor.Stroke.Serve && !Opponent.Provisional && Opponent.SweetSpot
                && Opponent.ContactAge >= TennisRules.SweetTime - .02f && (!heldThisContact || holdingForRemote))
            {
                if (!heldThisContact)
                {
                    heldThisContact = holdingForRemote = true; holdSince = VersusClock; VersusHolds++;
                    Vector3 shown = ball ? ball.position : BallPosition, strings = Opponent.SweetSpot.position + Vector3.back * (TennisRules.BallRadius * 1.2f);
                    VersusRivalVisibleGaps.Add(Vector3.Distance(shown, strings));
                    remoteServeHeldAt = strings; versusBallOffset = shown - strings; versusBallOffsetAt = Time.unscaledTime;
                }
                if (VersusClock - holdSince <= RemoteHoldMax) { BallPosition = previousBall = remoteServeHeldAt; Opponent.ReachTossHand(Vector3.zero, 0); return; }
                holdingForRemote = false;
            }
            BallPosition = RemoteToss(tossAge);
            Opponent.ReachTossHand(TennisServeRoutine.TossPalm(Opponent, tossAge), Opponent.Swinging ? 0 : 1);
            if (!Opponent.Swinging) Opponent.Prepare(Mathf.Clamp01(.4f + .6f * tossAge / TennisRules.ServeApex), false, true);
            // their phone says when it is caught; if that is lost, put the ball back in the hand anyway
            if (tossAge > RemoteCatchAt + 1f) remoteTossed = false;
        }

        /// Our shot has reached the rival and their swing is at contact: the ball waits on their strings for their phone's shot
        /// (a beat no longer than a hit-stop). True while it waits.
        bool VersusHoldForRival()
        {
            if (!Versus || incoming || Flow != Phase.Rally) return false;
            if (holdingForRemote)
            {
                if (VersusClock - holdSince <= RemoteHoldMax) return true;
                holdingForRemote = false;   // their phone never sent a shot: they missed, and their call follows
                return false;
            }
            // a stroke at its contact moment with the ball at the racket, or the ball already at their hitting line while they swing
            // (their swing's message can land after the ball does): what their phone is about to send back as a hit
            if (heldThisContact || !Opponent.Swinging || !Opponent.SweetSpot || BallVelocity.z <= .5f) return false;
            float age = Opponent.ContactAge - TennisRules.SweetTime;
            Vector3 onStrings = Opponent.SweetSpot.position + Vector3.back * (TennisRules.BallRadius * 1.2f);
            float gap = Vector3.Distance(onStrings, BallPosition);
            bool atContact = !Opponent.Provisional && age >= -.05f && age <= .14f && gap <= 1.2f;
            bool atLine = BallPosition.z >= Opponent.transform.position.z - .65f && Mathf.Abs(BallPosition.x - Opponent.transform.position.x) < 2.4f && gap <= 2f;
            if (!atContact && !atLine) return false;
            holdingForRemote = true; heldThisContact = true; holdSince = VersusClock; VersusHolds++;
            VersusRivalVisibleGaps.Add(gap);
            // the ball eases onto the strings it is already beside (never pulled across the court onto them)
            if (gap <= 2f)
            {
                Vector3 shown = ball ? ball.position : BallPosition;
                BallPosition = previousBall = onStrings;
                versusBallOffset = shown - onStrings; versusBallOffsetAt = Time.unscaledTime;
            }
            contactHitter = Opponent;
            return true;
        }

        /// A paused player (their phone's pause, or a dropped link) holds both phones, until the CPU takes their side over.
        /// (more than two phones: only a phone still counted in the match holds play; one gone quiet is played for by its teammate)
        bool VersusSuspended => SportsMultiplayer.Instance && SportsMultiplayer.Instance.Suspended && !VersusRivalByCpu
            && (!TeamsLink || SportsMultiplayer.Instance.SuspendedAny(id => { int s = SportsMultiplayer.Instance.Configuration?.Seat(id) ?? -1; return s >= 0 && s < 4 && !seatAway[s]; }));

        // ---------------------------------------------------------------- a player away (AwayPolicy on the phone)
        //
        // Party games go on without a player who leaves (Switch Sports puts a CPU in): when the other phone has said nothing for
        // RivalAwayAfter (they swiped home, or their link died), the CPU plays their side here and this phone calls every ball. Their
        // phone, when it opens again, holds its stale point and asks for the score (syncRequest); at the next point this phone sends
        // it (sync) and hands the far end back. Their phone takes the score as it is and both start that point with the usual ready.
        // (On the phone, MultiplayerService keeps their place for MultiplayerTuning.awayLimitSeconds; after that they are out.)

        /// The CPU is playing the other person's side here (they are away).
        public bool VersusRivalByCpu { get; private set; }
        /// This phone was out of the app mid-match and waits for the other phone's score before it plays on.
        public bool VersusRejoining { get; private set; }
        /// Times the CPU took the rival over, and times a rejoin was completed here (tests, diagnostics).
        public int VersusTakeovers { get; private set; }
        public int VersusRejoins { get; private set; }
        public const double RivalAwayAfter = 2.0, RejoinGiveUp = 12.0, AwayPauseLongEnough = 1.5;
        bool rivalBackPending; double cpuSince, rejoinSince, nextSyncRequest, handedBackAt = double.NegativeInfinity;
        DateTime appPausedAt; bool appPaused;
        /// The far end is the other person (false: the AI, as in single player).
        bool RemoteRival => Versus && !VersusRivalByCpu && !VersusCpuTeam;   // (12-05: nor a CPU team this phone plays)

        /// Unity pauses with the app (the phone forwards leaving the app): back after a real absence, this phone's point is stale.
        void OnApplicationPause(bool paused)
        {
            if (paused) { if (!appPaused) { appPaused = true; appPausedAt = DateTime.UtcNow; } return; }
            if (!appPaused) return;
            appPaused = false;
            if ((DateTime.UtcNow - appPausedAt).TotalSeconds >= AwayPauseLongEnough) BeginRejoin();
        }

        /// Back from the background: drop what piled up from the other phone, hold play, ask for the score.
        public void BeginRejoin()
        {
            var net = SportsMultiplayer.Instance;
            if (!Versus || !versusStarted || !net || !net.Running || Flow == Phase.MatchOver) return;
            versusInbox.Clear(); ClearPoses(); remoteTossed = false; mateTossed = false; holdingForRemote = heldThisContact = false;
            VersusRivalByCpu = false; rivalBackPending = false;
            VersusRejoining = true; rejoinSince = VersusClock; nextSyncRequest = 0;
            Feedback = "Rejoining the match…";
            if (hud) hud.ShowNotice("Rejoining the match", "GETTING THE SCORE FROM " + VersusRivalName.ToUpperInvariant());
            Debug.Log("[Versus] back after time away: asking the other phone for the score");
        }

        /// Each frame, after the other phone's messages: notice a rival who went away, and keep asking while rejoining.
        void VersusAwayStep()
        {
            var net = SportsMultiplayer.Instance;
            if (!Versus || !versusStarted || !net || !net.Running || Flow == Phase.MatchOver) return;
            if (VersusRejoining)
            {
                if (VersusClock >= nextSyncRequest) { nextSyncRequest = VersusClock + .5; VersusSend(new VersusMessage { k = "syncRequest" }); }
                // nobody answers: the other phone is away too. Play on against the CPU; their phone hands back when it hears us.
                if (VersusClock - rejoinSince > RejoinGiveUp) { VersusRejoining = false; TakeOverRival("no answer while rejoining"); }
                return;
            }
            if (TeamsLink) { if (!VersusRivalByCpu) TeamsAwayStep(); }   // (each phone on its own: its teammate plays for a quiet one)
            else if (!VersusRivalByCpu && net.PeerSilence > RivalAwayAfter) TakeOverRival($"silent {net.PeerSilence:0.0} s");
            VersusStallWatch();
        }

        /// A rally waiting on the other phone (its shot back, or its call on ours) far longer than any flight: a message was lost on the way
        /// (the link itself is alive, or the CPU would have the rival). The host's score goes out and the point starts again on both phones.
        void VersusStallWatch()
        {
            if (VersusRivalByCpu || Flow != Phase.Rally || (incoming && !MateLive) || CpuTeamJudges || VersusSuspended) { rallyWaitSince = VersusClock; return; }
            if (VersusClock - rallyWaitSince < VersusStallAfter || VersusClock < nextResync) return;
            nextResync = VersusClock + 1; VersusStalls++;
            Debug.LogWarning($"[Versus] point {versusPoint}: no shot or call from the other phone for {VersusClock - rallyWaitSince:0.0} s; " + (VersusScoreAuthority ? "starting it again" : "asking the host to start it again"));
            if (VersusScoreAuthority) SendScoreSync("resync");
            else VersusSend(new VersusMessage { k = "resync", n = versusPoint, sum = VersusScoreSum });
        }

        /// The other person is away: the CPU plays their side from this moment (mid-point too).
        void TakeOverRival(string why)
        {
            VersusRivalByCpu = true; rivalBackPending = false; cpuSince = VersusClock; VersusTakeovers++;
            holdingForRemote = heldThisContact = false; ClearPoses(); opponentShot = default;
            if (Flow == Phase.OpponentServe && remoteTossed) { remoteTossed = false; serveTimer = 0; Opponent.ReachTossHand(Vector3.zero, 0); }
            if (Opponent.Swinging && Opponent.Provisional) Opponent.CancelSwing();
            if (hud) hud.ShowNotice($"{VersusRivalName} disconnected", "CPU PLAYING UNTIL THEY'RE BACK");
            if (rightHud) rightHud.ShowNotice($"{VersusRivalName} disconnected", "CPU PLAYING UNTIL THEY'RE BACK");
            ShowRivalByCpu(true);
            Debug.Log($"[Versus] the CPU takes over {VersusRivalName} ({why})");
        }

        /// While the CPU covers an away rival the scoreboard says so the whole time (a 3 s notice was easy to miss, and a CPU match then
        /// passed for a real one: 2026-10-28).
        void ShowRivalByCpu(bool cpu)
        {
            if (hud) hud.OpponentName = cpu ? $"CPU ({VersusRivalName.ToUpperInvariant()} AWAY)" : VersusRivalName.ToUpperInvariant();
        }

        /// The rival's phone is back: the score goes to it and the far end is theirs again, from the point about to start.
        void HandBackRival()
        {
            rivalBackPending = false; VersusRivalByCpu = false;
            ClearReadies(); localReadySent = Math.Min(localReadySent, versusPoint - 1); ClearPoses();
            handedBackAt = VersusClock;
            VersusSend(new VersusMessage { k = "sync", n = versusPoint, score = JsonUtility.ToJson(match), reason = "handback", sum = VersusScoreSum });
            ShowRivalByCpu(false);
            if (hud) hud.ShowNotice($"{VersusRivalName} is back", "NEXT POINT IS THEIRS AGAIN");
            if (rightHud) rightHud.ShowNotice($"{VersusRivalName} is back", "NEXT POINT IS THEIRS AGAIN");
            Debug.Log($"[Versus] {VersusRivalName} is back: score sent for point {versusPoint}");
        }

        /// The other phone's score after a time away: taken as it is (their side first, so mirrored), then the next point.
        void ApplySync(VersusMessage m)
        {
            TennisMatch theirs;
            if (string.IsNullOrEmpty(m.score) || m.n < 0) { Debug.LogWarning("[Versus] a score sync without a score; still waiting"); return; }
            try { theirs = JsonUtility.FromJson<TennisMatch>(m.score); } catch { Debug.LogWarning("[Versus] an unreadable score sync; still waiting"); return; }
            if (!VersusWire.Playable(theirs)) { Debug.LogWarning("[Versus] an unplayable score sync; still waiting"); return; }
            bool rejoin = VersusRejoining || m.reason != "resync";
            // (their side first: our teammate's side is ours)
            match = FromMate(m) ? theirs : theirs.Mirrored();
            versusPoint = m.n; ClearReadies(); localReadySent = Math.Min(localReadySent, m.n - 1);
            if (VersusRejoining) for (int s = 0; s < 4; s++) { seatAway[s] = seatBack[s] = false; seatHeard[s] = VersusClock; }
            VersusRejoining = false; VersusRivalByCpu = false; rivalBackPending = false; ShowRivalByCpu(false);
            if (rejoin) VersusRejoins++; else VersusResyncsTaken++;
            // (what is still in the inbox came after the sync, e.g. the sender's ready: it stays; while rejoining nothing older got in)
            ClearPoses(); remoteTossed = false; mateTossed = false; holdingForRemote = heldThisContact = false;
            if (Player.Swinging) Player.CancelSwing();
            BallVelocity = Vector3.zero; serveInFlight = false;
            if (match.Complete) { Flow = Phase.PointOver; resetTimer = .0001f; return; }
            Flow = Phase.PointOver; resetTimer = .0001f; faultDelay = 0;   // the next step starts point n (with the ready handshake)
            if (!rejoin) { Debug.Log($"[Versus] took the host's score at point {m.n}: {match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}"); return; }
            Feedback = "Back in the match";
            if (hud) hud.ShowNotice("Back in the match", match.Scoreboard);
            Debug.Log($"[Versus] rejoined at point {m.n}: {match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}");
        }

        /// While away / rejoining, what the other phone says is only about the rejoin. True: apply the message as usual.
        bool VersusAwayFilter(VersusMessage m)
        {
            if (VersusRejoining) { if (m.k == "sync") ApplySync(m); return false; }
            if (TeamsLink && !VersusRivalByCpu)
            {
                // more than two phones: one asking for the score is away until the next point, when the phone whose score stands sends it
                if (m.k == "syncRequest") { if (m.s >= 0 && m.s < 4) { SeatGone(m.s, "asked to rejoin"); seatBack[m.s] = true; } return false; }
                if (m.k == "sync") { if (TakesSync(m)) ApplySync(m); return false; }
                return true;
            }
            if (!VersusRivalByCpu)
            {
                if (m.k == "sync") { if (TakesSync(m)) ApplySync(m); }
                else if (m.k == "syncRequest") { TakeOverRival("asked to rejoin"); rivalBackPending = true; }
                return m.k != "sync" && m.k != "syncRequest";
            }
            switch (m.k)
            {
                case "syncRequest": rivalBackPending = true; break;
                // they never knew they were gone (a short pause): hand back at the next point all the same
                case "pose": if (m.t > cpuSince + .5) rivalBackPending = true; break;
                // both phones thought the other away: the host's score stands
                case "sync": if (!VersusScoreAuthority) ApplySync(m); break;
            }
            return false;
        }

        /// A sync reaching a phone that plays on (not rejoining, not covering with the CPU): the host's resync always; the other phone's
        /// hand-back (the CPU played this phone's side over there) unless this phone handed back too and is the host (both thought the
        /// other away: the host's score stands); the guest's resync never.
        bool TakesSync(VersusMessage m)
        {
            if (m.reason == "resync") return !VersusScoreAuthority;
            bool bothHandedBack = VersusClock - handedBackAt < 15;
            return !(bothHandedBack && VersusScoreAuthority);
        }
        /// The match is decided: the host's phone reports it (the phones' lobbies show the result).
        void SportsMultiplayer_VersusResult() { if (SportsMultiplayer.Instance) SportsMultiplayer.Instance.VersusResult(VersusTeam, match.PlayerWonMatch, match.FinalScore); }   // (doubles: the winning team's first seat)
        /// The lobby started the match: both phones play the intro from the top (the first serve waits for both).
        public void BeginVersusIntro() { versusStarted = false; if (presentation) presentation.Restart(); }

        /// The drawn ball's ease onto the shared flight after the rival's shot (UpdateBallVisual).
        Vector3 VersusBallOffset()
        {
            if (!Versus || versusBallOffset.sqrMagnitude < 1e-6f) return Vector3.zero;
            float k = (Time.unscaledTime - versusBallOffsetAt) / VersusBlend;
            if (k >= 1) { versusBallOffset = Vector3.zero; return Vector3.zero; }
            return versusBallOffset * (1 - k * k * (3 - 2 * k));
        }

        /// This phone asks to skip the intro's flyover (the presentation's intro number `round`): both phones must.
        public void VersusSkipVote(int round) => VersusSend(new VersusMessage { k = "skip", kind = round });
        /// Versus: the emote the rival's introduction plays (the other player's pick; null until they make one).
        public HeroTennisDriver.Clip? VersusRivalIntroClip => Versus ? rivalIntroClip : null;
    }
}
