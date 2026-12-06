using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GolfArcade.Game;
using GolfArcade.Multiplayer;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.PlayTests
{
    /// One phone of a two-phone versus tennis match (TennisGame.Versus): run two editors at once, one per seat (MP_SEAT=0/1), joined
    /// over UDP on this Mac with a simulated network (delay, jitter, lost pose updates). Each plays its own player only through single
    /// player's controls (toss, serve aim, the phone's swing onset then confirmation, dives, emotes) and writes what it saw; the
    /// windowed one records its TV. Not a gate on its own: compare the two summaries (scripts in the session scratchpad).
    ///
    /// Resilience runs (work/tennis-online-resilience): MP_RELIABLE_LOSS drops that share of every non-pose message (calls, shots, readies,
    /// syncs: what a real link loses only when it breaks or the bridge overflows); MP_CUT_AT / MP_CUT_FOR cut the link both ways for a
    /// while, as a dropped connection does, with the phone's silence watch (MultiplayerService) played here: this phone's game is told
    /// the other is away after MP_SILENCE (1.5 s) and back after a few packets. The gate is vcheck.py: both matches finish, same score.
    public partial class VersusPeerCapture
    {
        static string Env(string key, string fallback) { var v = Environment.GetEnvironmentVariable(key); return string.IsNullOrEmpty(v) ? fallback : v; }
        static double Now => Time.realtimeSinceStartupAsDouble;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        sealed class Link : IDisposable
        {
            readonly UdpClient udp; readonly IPEndPoint[] peers;
            /// When each sender (packet `sender`) was last heard (four-phone doubles: a silence watch per phone).
            public readonly Dictionary<string, double> HeardFrom = new();
            readonly List<(double due, string text)> inbox = new(); readonly System.Random rng;
            public double Latency, Jitter, PoseLoss, ReliableLoss, CutUntil = -1, LastHeard = Now; public int Sent, Received, Dropped, ReliableDropped, CutDropped;
            static bool IsPose(string text) => text.Contains("\"payload\":\"P|") || text.Contains("\\\"k\\\":\\\"pose\\\"");
            public Link(int self, int other) : this(self, new[] { other }) { }
            /// (12-03: every other phone of the match, each on its own port)
            public Link(int self, IEnumerable<int> others, int seed = 17) { udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, self)); peers = others.Select(o => new IPEndPoint(IPAddress.Loopback, o)).ToArray(); rng = new System.Random(seed); }
            public void Send(string text) { if (Now < CutUntil && text.StartsWith("{")) { CutDropped++; return; } var b = Encoding.UTF8.GetBytes(text); foreach (var peer in peers) try { udp.Send(b, b.Length, peer); Sent++; } catch { } }
            static string SenderOf(string text) { int i = text.IndexOf("\"sender\":\"", StringComparison.Ordinal); if (i < 0) return null; i += 10; int j = text.IndexOf('"', i); return j > i ? text.Substring(i, j - i) : null; }
            /// Datagrams that have "arrived" (after the simulated delay), in send order.
            public IEnumerable<string> Pump()
            {
                while (udp.Available > 0)
                {
                    IPEndPoint from = null; byte[] b;
                    try { b = udp.Receive(ref from); } catch { break; }
                    string text = Encoding.UTF8.GetString(b);
                    if (text.StartsWith("{") && Now < CutUntil) { CutDropped++; continue; }
                    if (text.StartsWith("{") && PoseLoss > 0 && IsPose(text) && rng.NextDouble() < PoseLoss) { Dropped++; continue; }
                    if (text.StartsWith("{") && ReliableLoss > 0 && text.Contains("\"kind\":\"peer\"") && !IsPose(text) && rng.NextDouble() < ReliableLoss) { ReliableDropped++; continue; }
                    if (text.StartsWith("{")) { LastHeard = Now; var from2 = SenderOf(text); if (from2 != null) HeardFrom[from2] = Now; }
                    double delay = text.StartsWith("{") ? Math.Max(.002, Latency + (rng.NextDouble() * 2 - 1) * Jitter) : 0;
                    inbox.Add((Now + delay, text)); Received++;
                }
                while (inbox.Count > 0 && inbox[0].due <= Now) { var t = inbox[0].text; inbox.RemoveAt(0); yield return t; }
            }
            public void Dispose() { try { udp.Close(); } catch { } }
        }

        sealed class Recorder
        {
            public const int W = 1280, H = 720, Fps = 30;
#if UNITY_EDITOR
            UnityEditor.Media.MediaEncoder encoder;
#endif
            RenderTexture grab, scaled; readonly Texture2D tex; int lastGrabFrame = -1; double next = -1; public readonly string Dir;
            public Recorder(string dir, string name)
            {
                Dir = dir; tex = new Texture2D(W, H, TextureFormat.RGBA32, false); scaled = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32);
#if UNITY_EDITOR
                encoder = new UnityEditor.Media.MediaEncoder(Path.Combine(dir, name + ".mp4"), new UnityEditor.Media.VideoTrackAttributes { frameRate = new UnityEditor.Media.MediaRational(Fps), width = W, height = H, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.Medium });
#endif
            }
            void Grab()
            {
                // the game's own picture at the Game view's resolution (not the editor window's back buffer, which may be scaled or cropped)
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (!shot) return;
                if (shot.width == W && shot.height == H) { tex.SetPixels32(shot.GetPixels32()); tex.Apply(); }
                else {
                    Graphics.Blit(shot, scaled);
                    var prev = RenderTexture.active; RenderTexture.active = scaled; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
                }
                Object.Destroy(shot);
            }
            public void Frame()
            {
                if (Time.frameCount == lastGrabFrame) return;
                lastGrabFrame = Time.frameCount;
                double now = Now; if (next < 0) next = now; if (now < next) return;
                Grab(); int n = 0;
                while (next <= now && n < 120) {
#if UNITY_EDITOR
                    encoder.AddFrame(tex);
#endif
                    n++; next += 1.0 / Fps; }
                if (next <= now) next = now + 1.0 / Fps;
            }
            public void Close()
            {
#if UNITY_EDITOR
                encoder?.Dispose(); encoder = null;
#endif
            }
        }

        [Serializable] class Summary
        {
            public int seat; public string view; public double seconds; public bool complete; public string final;
            public List<string> scores = new(); public List<string> events = new(); public List<string> hitches = new(); public List<string> contacts = new();
            public string[] rivalStrokes; public float rivalGapMean, rivalGapMax, visibleGapMean, visibleGapMax, heldSeconds; public int rivalHits, holds, visibleOver30cm;
            public int callsMade, callsTaken, sent, received, dropped, errors, exceptions, warnings, frames, slowFrames; public float worstFrame;
            public int mySwings, myHits, myServes, myDives, myEmotes, honestMisses;
            // MP_AWAY_SEAT: one phone leaves the app mid-match (AwayPolicy): CPU takeovers seen here, rejoins completed here, the gap
            public int takeovers, rejoins; public double awaySeconds; public string scoreBeforeAway, scoreAfterRejoin;
            // resilience: lost non-pose messages, the cut, the ready check and stall watch (TennisGame.Versus), the score as seat 0 sees it
            public int reliableDropped, cutDropped, mismatches, resyncsSent, resyncsTaken, stalls, emitFailures, localSuspends, localResumes, finalSum, pointsPlayed;
            public double cutAt, cutFor; public string finalSeat0;
            // MP_LAG_SEAT: that phone's TV runs MP_LAG s behind (DisplayLatency); every toss as each phone draws it, for vtoss.py
            public float lag; public List<string> tossTrack = new(), tossFalls = new();
            // MP_DOUBLES=1: online doubles (one phone per team, partner beside you); the far team's live player follows the remote phone
            public bool doubles; public int remoteLiveSwitches; public float giveBackMax; public int giveBacks;
            // MP_TEAMS=1 (12-03): four seats, two a side, each hero its own phone's; MP_GHOSTS: the ghost phones this editor hosts
            public bool ghost; public int humans, picksTaken, mateHits, mateSwings, mateHolds, mateServes, seatTakeovers, seatHandBacks, versusTeam;
            public bool splitDrawn, pictureCredited; public int mateMeterFrames;
            public string ghosts;
            // MP_CPU_TEAM=1 (12-05): two friends (seats 0 and 2) against a CPU team that seat 0's game plays, speaking for it as seat 1
            public bool cpuTeam, cpuTeamSpeaker; public int cpuTeamSent, cpuTeamHits, cpuTeamReadies; public string cpuTeamLead;
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator TennisVersusPeer()
        {
            if (Environment.GetEnvironmentVariable("MP_VERSUS") != "1") Assert.Ignore("two-editor capture: MP_VERSUS=1");
            LogAssert.ignoreFailingMessages = true;
            int seat = int.Parse(Env("MP_SEAT", "0"));
            string view = Env("MP_VIEW", "near");
            string dir = Env("MP_OUT", Path.GetFullPath("Library/Captures/versus")); Directory.CreateDirectory(dir);
            bool record = Env("MP_RECORD", "0") == "1" && !Application.isBatchMode;
            var sum = new Summary { seat = seat, view = view };
            void Log(string text) { sum.events.Add($"{Now:F2} {text}"); }
            Application.logMessageReceived += (msg, stack, type) => {
                if (type == LogType.Error || type == LogType.Assert) { sum.errors++; if (sum.errors < 12) Log("[Error] " + msg.Split('\n')[0]); }
                else if (type == LogType.Exception) { sum.exceptions++; if (sum.exceptions < 12) Log("[Exception] " + msg.Split('\n')[0] + " @ " + (stack ?? "").Split('\n').FirstOrDefault()); }
                else if (type == LogType.Warning) sum.warnings++;
                else if (msg.StartsWith("[Versus]")) Log(msg);
            };
#if UNITY_EDITOR
            if (record) try {
                // the Game view filling the editor window, so its 1280x720 picture is not cropped to a small panel
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1280, 720, "versus 720p");
            } catch (Exception e) { Debug.LogWarning("[versus] game view: " + e.Message); }
#endif
            SportsMultiplayer.TestOutput = null; SportsMultiplayer.Shutdown();
            // MP_TEAMS=1 (12-03, four-phone doubles): seats 0-3 (team = seat % 2), each on port MP_PORT_BASE + seat; MP_GHOSTS="1,3": the
            // ghost phones this editor hosts (VersusPeerGhost), MP_REAL: the other real editor's seat (its HELLO is the one waited for)
            bool cpuTeam = Env("MP_CPU_TEAM", "0") == "1";
            bool teams = cpuTeam || Env("MP_TEAMS", "0") == "1";
            string[] ids = { "a", "b", "c", "d" };
            var c = new NetworkConfiguration
            {
                lobbyID = "versus", matchID = Env("MP_MATCH", "match-1"), hostID = "a", localID = ids[seat], sport = "tennis", venue = Env("MP_VENUE", "resort"),
                sets = 1, games = int.Parse(Env("MP_GAMES", "1")), seed = 3, doubles = teams || Env("MP_DOUBLES", "0") == "1",
                participants = new[] {
                    new NetworkParticipant { id = "a", name = "Adnan", seat = 0, view = view == "split" ? "split" : view == "none" ? "none" : "near", loadout = new NetworkEmoteLoadout { emotes = new[] { "wave", "spike", "scuba" } } },
                    new NetworkParticipant { id = "b", name = "Sam", seat = 1, female = true, view = view == "split" ? "none" : view == "none" ? "split" : "near", loadout = new NetworkEmoteLoadout { emotes = new[] { "bringIt", "thrust", "pushups" }, shirtHex = "FF7A45" } } }
            };
            // 12-05 MP_CPU_TEAM=1: only seats 0 and 2 are people (one side); the far team is the CPU, seat 0's game plays it
            if (cpuTeam) c.participants = new[] { c.participants[0],
                new NetworkParticipant { id = "c", name = "Cy", seat = 2, view = view == "split" || view == "none" ? "none" : "near", loadout = new NetworkEmoteLoadout { emotes = new[] { "wave", "bringIt", "scuba" }, shirtHex = "3FA7FF" } } };
            if (cpuTeam) c.cpuTeam = true;
            else if (teams) c.participants = c.participants.Concat(new[] {
                new NetworkParticipant { id = "c", name = "Cy", seat = 2, view = view == "split" || view == "none" ? "none" : "near", loadout = new NetworkEmoteLoadout { emotes = new[] { "wave", "bringIt", "scuba" }, shirtHex = "3FA7FF" } },
                new NetworkParticipant { id = "d", name = "Di", seat = 3, female = true, view = view == "split" || view == "none" ? "none" : "near", loadout = new NetworkEmoteLoadout { emotes = new[] { "spike", "thrust", "pushups" }, shirtHex = "9B5CFF" } } }).ToArray();
            Assert.IsTrue(c.Valid, "configuration");
            int portBase = int.Parse(Env("MP_PORT_BASE", "47110"));
            int[] ghostSeats = Env("MP_GHOSTS", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            int realPeer = int.Parse(Env("MP_REAL", seat == 0 ? (cpuTeam ? "2" : "1") : "0"));   // (-1: no other editor, ghosts only)
            int seats = teams ? 4 : 2;
            double latency = double.Parse(Env("MP_LATENCY", ".06"), Inv), jitter = double.Parse(Env("MP_JITTER", ".025"), Inv), poseLoss = double.Parse(Env("MP_LOSS", ".03"), Inv), reliableLoss = double.Parse(Env("MP_RELIABLE_LOSS", "0"), Inv);
            using var link = teams ? new Link(portBase + seat, Enumerable.Range(0, seats).Where(x => x != seat).Select(x => portBase + x))
                : new Link(int.Parse(Env("MP_PORT_SELF", seat == 0 ? "47110" : "47111")), int.Parse(Env("MP_PORT_PEER", seat == 0 ? "47111" : "47110")));
            link.Latency = latency; link.Jitter = jitter; link.PoseLoss = poseLoss; link.ReliableLoss = reliableLoss;
            SportsMultiplayer.TestOutput = json => { if (json.Contains("\"kind\":\"peer\"") || json.Contains("\"kind\":\"result\"")) link.Send(json); };

            var root = new GameObject("Versus peer " + seat); Object.DontDestroyOnLoad(root);
            var bridge = root.AddComponent<NativeSportsSession>();
            const string id = "versus-tennis";
            Recorder rec = null; var ghostsMade = new List<Ghost>();
            double epoch = DateTime.UtcNow.Subtract(DateTime.UnixEpoch).TotalSeconds - Now;
            try
            {
                bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = id, action = "start", sport = "tennis", venue = c.venue, touch = false,
                    female = seat == 1, network = JsonUtility.ToJson(c), emotes = c.participants.First(p => p.seat == seat).loadout.emotes, sets = 1, games = c.games, mode = "exhibition", intros = "full" }));
                // (batch mode never draws a frame, and the launch waits for one: draw it by hand, as a controller-only phone's Unity does off screen)
                for (int i = 0; i < 4000 && !bridge.Ready; i++) { if (Application.isBatchMode && bridge.GameplayCamera) bridge.GameplayCamera.Render(); yield return null; }
                Assert.IsTrue(bridge.Ready, "tennis loaded");
                Msg(bridge, id, "resume");
                Msg(bridge, id, "controllerSetup", 0);   // (since 10-28 the court holds for the phone's setup until the phone says it is done)
                var net = SportsMultiplayer.Instance; var game = Object.FindFirstObjectByType<TennisGame>();
                Assert.IsTrue(net && game && game.Versus, "versus configured");
                Log($"loaded, versus seat {game.VersusSeat}, rival {game.VersusRivalName}, screen {Screen.width}x{Screen.height}");
                // a slow TV on one phone: its toss falls slowly after the top (TennisRules.ServeFallGravity), and its player swings
                // at the top they see, that delay late
                float lag = seat == int.Parse(Env("MP_LAG_SEAT", "-1")) ? float.Parse(Env("MP_LAG", ".7"), Inv) : 0;
                if (lag > 0) { game.DisplayLatency = lag; sum.lag = lag; Log($"slow TV: DisplayLatency {lag:0.00} s, Lag {game.Lag:0.00} s"); }

                var ghosts = ghostsMade;
                if (teams)
                {
                    float pace = 1.1f;
                    try { pace = (float)typeof(TennisGame).GetProperty("SpeedScale", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game); } catch { }
                    foreach (int g in ghostSeats)
                        ghosts.Add(new Ghost(g, c, new Link(portBase + g, Enumerable.Range(0, seats).Where(x => x != g).Select(x => portBase + x), 31 + g)
                            { Latency = latency, Jitter = jitter, PoseLoss = poseLoss, ReliableLoss = reliableLoss }, () => net.SharedClock, pace));
                    sum.ghosts = string.Join(",", ghostSeats); sum.versusTeam = game.VersusTeam;
                    Log($"teams: seat {seat} (team {game.VersusTeam}) with {game.VersusHumans} people; ghost phones here: {sum.ghosts}; pace {pace:0.00}");
                }
                // hello: clock epochs (the shared clock is the host's), then the host starts the match
                double peerEpoch = double.NaN, runAt = double.NaN, nextHello = 0, waitUntil = Now + double.Parse(Env("MP_JOIN_WAIT", "300"), Inv);   // (MP_JOIN_WAIT: the other editor may queue for a heavy.sh slot)
                while ((double.IsNaN(peerEpoch) || double.IsNaN(runAt)) && Now < waitUntil)
                {
                    if (Now >= nextHello) { nextHello = Now + .2; link.Send($"HELLO|{seat}|{epoch.ToString("R", Inv)}"); }
                    foreach (var text in link.Pump())
                    {
                        if (text.StartsWith("HELLO|")) { var h = text.Split('|'); int from = int.Parse(h[1]); if (seat == 0 ? from == realPeer : from == 0) peerEpoch = double.Parse(h[2], Inv); }
                        else if (text.StartsWith("RUN|")) runAt = double.Parse(text.Split('|')[1], Inv);
                        else if (text.StartsWith("{")) net.Receive(text);
                    }
                    if (seat == 0 && realPeer < 0) peerEpoch = epoch;   // (ghost phones only: nobody else to wait for)
                    if (seat == 0 && !double.IsNaN(peerEpoch) && double.IsNaN(runAt)) runAt = net.SharedClock + 1.5;
                    if (seat == 0 && !double.IsNaN(runAt)) link.Send($"RUN|{runAt.ToString("R", Inv)}");
                    yield return null;
                }
                Assert.IsFalse(double.IsNaN(peerEpoch) || double.IsNaN(runAt), "the other phone joined");
                if (seat != 0) net.Receive(JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.localID, kind = "clock", payload = (epoch - peerEpoch).ToString("R", Inv) }));
                for (int i = 0; i < 20; i++) { link.Send($"RUN|{runAt.ToString("R", Inv)}"); yield return null; }
                net.Receive(JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.hostID, kind = "run", payload = runAt.ToString("R", Inv) }));
                Log($"run at {runAt:F2} (shared), clock offset {(seat == 0 ? 0 : epoch - peerEpoch):F3}");
                foreach (var g in ghosts) g.Start(runAt);
                if (record) rec = new Recorder(dir, $"versus_seat{seat}_{view}");

                var rng = new System.Random(seat == 0 ? 101 : 202);
                float R() => (float)rng.NextDouble();
                double end = Now + double.Parse(Env("MP_SECONDS", "240"), Inv), completeAt = -1, lastFrame = Now;
                double holdStart = -1, tossStart = -1, swingAtToss = 0, tossDelay = 1.2; bool tossed = false, serveSwung = false, introEmote = false;
                long lastPoint = -1; int confirmIn = -1; float confirmPower = 0, confirmLift = 0, confirmFacing = 0; double nudgeUntil = 0; float nudge = 0;
                float swingAt = .15f; bool planned = false; var flowSeen = TennisGame.Phase.MatchOver; int lastHits = 0; float lastGiveBack = 0;
                // leaving the app: the main thread stops as iOS suspends it (no frames, nothing sent, datagrams pile up), with Unity's
                // pause message around it as the phone's lifecycle forwarding sends it
                // the link cut both ways (MP_CUT_AT s after the start, for MP_CUT_FOR s), and the phone's silence watch around it
                double cutAt = double.Parse(Env("MP_CUT_AT", "-1"), Inv), cutFor = double.Parse(Env("MP_CUT_FOR", "20"), Inv), silenceLimit = double.Parse(Env("MP_SILENCE", "1.5"), Inv);
                if (cutAt >= 0) { link.CutUntil = -1; sum.cutAt = cutAt; sum.cutFor = cutFor; cutAt += Now; }
                double nextState = 0;
                bool cutDone = false, peerHeld = false; int heardSinceHeld = 0; double lastHeardSeen = link.LastHeard;
                string otherID = teams ? ids[realPeer >= 0 ? realPeer : ghostSeats.FirstOrDefault()] : seat == 0 ? "b" : "a";
                void Local(string kind, string who = null) => net.Receive(JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.localID, kind = kind, payload = who ?? otherID }));
                // (teams: a silence watch per phone, as MultiplayerService keeps one per peer)
                var heldPeers = new HashSet<string>(); var heardCount = new Dictionary<string, int>(); var heardSeen = new Dictionary<string, double>();
                int awaySeat = int.Parse(Env("MP_AWAY_SEAT", "-1"));
                double awayAt = Now + double.Parse(Env("MP_AWAY_AT", "45"), Inv), awayFor = double.Parse(Env("MP_AWAY_FOR", "20"), Inv); bool wentAway = false;
                // MP_SNAPS=n: n stills of this phone's picture during rallies, every cut of the screen drawn into one 1280x720 image
                // (batch mode too: the cameras are drawn by hand; the HUD's overlay canvases are not in them)
                int snapsLeft = int.Parse(Env("MP_SNAPS", "0")); double nextSnap = Now + 20;
                // 12-05 MP_SPLIT_ASPECT=1.778,2.167,1.43 (split view): the display shape each still is drawn at, in turn (TV, phone in
                // landscape, iPad). Batch mode's screen is 640x480, so without it a split was laid out for 4:3 halves and drawn into 16:9.
                var shapes = Env("MP_SPLIT_ASPECT", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(s => float.Parse(s, Inv)).ToArray();
                int shotIndex = 0; float shotAspect = 16f / 9; bool shapeSet = false;
                // 12-05 MP_SPLIT_PREVIEWS="NOW|A:11,11,-4,34|D:bars=0.889|...": one still per camera option, in turn (height m, metres
                // behind the baseline, look z, lens fov; or bars=<half shape> for the solved camera at that shape between bars)
                var previews = Env("MP_SPLIT_PREVIEWS", "").Split(new[] { '|' }, System.StringSplitOptions.RemoveEmptyEntries);
                float defaultMinHalf = TennisSplitCamera.MinHalf; string previewTag = null;
                void ApplyPreview(string spec)
                {
                    TennisSplitCamera.Preview = null; TennisSplitCamera.MinHalf = defaultMinHalf; TennisWiiCamera.Centered = TennisWiiCamera.ShippedCentered; TennisWiiCamera.ExtraBack = TennisWiiCamera.ShippedExtraBack;
                    int colon = spec.IndexOf(':'); previewTag = "preview_" + (colon > 0 ? spec.Substring(0, colon) : spec);
                    if (colon < 0) return;
                    string body = spec.Substring(colon + 1);
                    if (body.StartsWith("wii=")) { TennisWiiCamera.Centered = true; TennisWiiCamera.ExtraBack = float.Parse(body.Substring(4), Inv); return; }   // centred Wii camera, backed up by n m
                    if (body.StartsWith("bars=")) { TennisSplitCamera.MinHalf = float.Parse(body.Substring(5), Inv); return; }
                    var v = body.Split(',').Select(x => float.Parse(x, Inv)).ToArray();
                    TennisSplitCamera.Preview = new TennisSplitCamera.Placement { position = new Vector3(0, v[0], -(TennisSplitCamera.HalfLength + v[1])), look = new Vector3(0, 0, v[2]), fov = v[3] };
                }
                double snapEvery = double.Parse(Env("MP_SNAP_EVERY", "25"), Inv);
                // 12-05 (split step 2): the HUD in the stills. Overlay canvases are not drawn by cam.Render(), so each is drawn once more,
                // through a camera of its own far below the course, into a clear texture laid over the shot.
                void OverlayHud(Texture2D shot, int w, int h)
                {
                    var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                        .Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
                    if (canvases.Length == 0) return;
                    var ui = new GameObject("Snap HUD camera").AddComponent<Camera>();
                    ui.transform.position = new Vector3(0, -5000, 0); ui.transform.rotation = Quaternion.Euler(90, 0, 0);
                    ui.clearFlags = CameraClearFlags.SolidColor; ui.backgroundColor = new Color(0, 0, 0, 0); ui.nearClipPlane = .01f; ui.farClipPlane = 10; ui.enabled = false;
                    var rtUi = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); ui.targetTexture = rtUi;
                    var scales = new float[canvases.Length];
                    for (int i = 0; i < canvases.Length; i++)
                    {
                        var c = canvases[i]; scales[i] = c.scaleFactor;
                        c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = ui; c.planeDistance = 1;
                        var scaler = c.GetComponent<UnityEngine.UI.CanvasScaler>();
                        if (scaler && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
                            c.scaleFactor = Mathf.Pow(2, Mathf.Lerp(Mathf.Log(w / scaler.referenceResolution.x, 2), Mathf.Log(h / scaler.referenceResolution.y, 2), scaler.matchWidthOrHeight));
                    }
                    Canvas.ForceUpdateCanvases();
                    ui.Render();
                    var layer = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    var was = RenderTexture.active; RenderTexture.active = rtUi; layer.ReadPixels(new Rect(0, 0, w, h), 0, 0); layer.Apply(); RenderTexture.active = was;
                    for (int i = 0; i < canvases.Length; i++) { canvases[i].renderMode = RenderMode.ScreenSpaceOverlay; canvases[i].worldCamera = null; canvases[i].scaleFactor = scales[i]; }
                    var top = layer.GetPixels32(); var under = shot.GetPixels32();
                    for (int i = 0; i < under.Length; i++)
                    {
                        float a = top[i].a / 255f; if (a <= 0) continue;
                        under[i] = new Color32((byte)(under[i].r + (top[i].r - under[i].r) * a), (byte)(under[i].g + (top[i].g - under[i].g) * a), (byte)(under[i].b + (top[i].b - under[i].b) * a), 255);
                    }
                    shot.SetPixels32(under); shot.Apply();
                    Object.DestroyImmediate(layer); ui.targetTexture = null; rtUi.Release(); Object.DestroyImmediate(rtUi); Object.DestroyImmediate(ui.gameObject);
                }
                // 12-05 (split step 3) MP_SNAP_MOMENTS=1: one still each of an ace/winner cut-in, the shutters mid-wipe and a full-screen moment
                bool snapMoments = Env("MP_SNAP_MOMENTS", "0") == "1"; var momentsTaken = new HashSet<string>(); double fullSince = -1;
                if (snapMoments && shapes.Length > 0) { shotAspect = shapes[0]; game.SetSplitDisplay(1, shotAspect); }
                void Snap(string tag = null)
                {
                    int w = 1280, h = Mathf.RoundToInt(1280 / shotAspect);
                    var rt = new RenderTexture(w, h, 24); var shot = new Texture2D(w, h, TextureFormat.RGB24, false);
                    foreach (var cam in Camera.allCameras.Where(x => x.enabled && x.targetTexture == null).OrderBy(x => x.depth).ToArray())
                    { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                    var was = RenderTexture.active; RenderTexture.active = rt; shot.ReadPixels(new Rect(0, 0, w, h), 0, 0); shot.Apply(); RenderTexture.active = was;
                    if (Env("MP_SNAP_HUD", "1") != "0") OverlayHud(shot, w, h);
                    string shape = shapes.Length > 0 ? $"_{shotAspect:F2}" : "";
                    File.WriteAllBytes(Path.Combine(dir, $"seat{seat}_{view}_{(tag ?? "snap" + snapsLeft)}{shape}.png"), shot.EncodeToPNG());
                    Object.DestroyImmediate(shot); rt.Release(); Object.DestroyImmediate(rt);
                }
                while (Now < end)
                {
                    if (snapsLeft > 0 && Now >= nextSnap && game.Flow == TennisGame.Phase.Rally)
                    {
                        // a new shape first, drawn from the next frame on (the cameras are placed for it in the game's own update)
                        if ((shapes.Length > 0 || previews.Length > 0) && !shapeSet)
                        {
                            if (shapes.Length > 0) { shotAspect = shapes[shotIndex % shapes.Length]; game.SetSplitDisplay(1, shotAspect); }
                            if (previews.Length > 0) ApplyPreview(previews[shotIndex % previews.Length]);
                            shapeSet = true;
                        }
                        else { Snap(previews.Length > 0 ? previewTag : null); snapsLeft--; shotIndex++; shapeSet = false; nextSnap = Now + snapEvery; }
                    }
                    if (snapMoments && game.VersusSplit)
                    {
                        void Moment(string tag, bool now) { if (now && momentsTaken.Add(tag)) { Snap(tag); Log($"MOMENT still {tag} at {game.Match.Scoreboard} flow={game.Flow}"); } }
                        Moment("cutin", game.SplitCutInSide >= 0 && game.SplitWipeCover <= 0);
                        Moment("wipe", game.SplitWipeCover > .55f && game.SplitWipeCover < .95f);
                        bool full = !game.SplitLayoutShown && game.SplitWipeCover <= 0 && (game.Flow == TennisGame.Phase.PointOver || game.Flow == TennisGame.Phase.MatchOver);
                        if (full && !momentsTaken.Contains("full")) { fullSince = fullSince < 0 ? Now : fullSince; Moment("full", Now - fullSince > .5); } else if (!full) fullSince = -1;
                    }
                    if (seat == awaySeat && !wentAway && Now >= awayAt && !game.Match.Complete)
                    {
                        wentAway = true; sum.scoreBeforeAway = game.Match.Scoreboard + " " + game.Match.PlayerGames + "-" + game.Match.OpponentGames;
                        Log($"LEAVING THE APP for {awayFor:0} s at {sum.scoreBeforeAway}");
                        game.SendMessage("OnApplicationPause", true);
                        System.Threading.Thread.Sleep((int)(awayFor * 1000));
                        game.SendMessage("OnApplicationPause", false);
                        sum.awaySeconds = awayFor; lastFrame = Now;
                        Log($"BACK, rejoining={game.VersusRejoining}");
                    }
                    if (sum.scoreAfterRejoin == null && game.VersusRejoins > 0) { sum.scoreAfterRejoin = game.Match.Scoreboard + " " + game.Match.PlayerGames + "-" + game.Match.OpponentGames; Log("REJOINED at " + sum.scoreAfterRejoin); }
                    if (rec != null) { yield return new WaitForEndOfFrame(); rec.Frame(); }
                    yield return null;
                    double dt = Now - lastFrame; lastFrame = Now; sum.frames++;
                    if (dt > 1 / 30.0) sum.slowFrames++; sum.worstFrame = Mathf.Max(sum.worstFrame, (float)dt);
                    if (dt > .2) sum.hitches.Add($"{Now:F2} {dt * 1000:F0} ms {game.Flow}");
                    if (Now >= nextState) { nextState = Now + 10; Log("state " + game.VersusState); }
                    if (cutAt >= 0 && !cutDone && Now >= cutAt) { cutDone = true; link.CutUntil = Now + cutFor; Log($"LINK CUT for {cutFor:0} s at {game.Match.Scoreboard}"); }
                    foreach (var text in link.Pump()) if (text.StartsWith("{")) net.Receive(text);
                    foreach (var g in ghosts) g.Step();
                    if (teams)
                    {
                        for (int s = 0; s < 4; s++)
                        {
                            if (s == seat || !c.participants.Any(p => p.seat == s)) continue; string who = ids[s];   // (a seat nobody holds is never watched)
                            double heard = link.HeardFrom.TryGetValue(who, out var h) ? h : link.LastHeard;
                            if (!heldPeers.Contains(who) && Now - heard > silenceLimit) { heldPeers.Add(who); heardCount[who] = 0; sum.localSuspends++; Local("suspend", who); Log($"silence watch: {who} quiet {Now - heard:0.0} s, held"); }
                            if (heldPeers.Contains(who) && heardSeen.TryGetValue(who, out var seen) && heard != seen && (heardCount[who] = heardCount[who] + 1) >= 3) { heldPeers.Remove(who); sum.localResumes++; Local("resumePeer", who); Log($"silence watch: {who} heard again"); }
                            heardSeen[who] = heard;
                        }
                    }
                    else
                    {
                    // the phone's silence watch (MultiplayerService): the other phone is away after silenceLimit, back after 3 packets
                    if (!peerHeld && Now - link.LastHeard > silenceLimit) { peerHeld = true; heardSinceHeld = 0; sum.localSuspends++; Local("suspend"); Log($"silence watch: {otherID} quiet {Now - link.LastHeard:0.0} s, held"); }
                    if (peerHeld && link.LastHeard != lastHeardSeen && ++heardSinceHeld >= 3) { peerHeld = false; sum.localResumes++; Local("resumePeer"); Log($"silence watch: {otherID} heard again"); }
                    lastHeardSeen = link.LastHeard;
                    }
                    // (a match that a resync makes undecided again plays on: the wait after the end starts again when it is decided)
                    if (game.Match.Complete) { if (completeAt < 0) { completeAt = Now; Log("MATCH COMPLETE " + game.Match.FinalScore); } if (Now - completeAt > 20 && ghosts.All(g => g.Complete)) break; continue; }
                    if (completeAt >= 0) { Log("match undecided again (score sync)"); completeAt = -1; }

                    // ---- this phone's player, through single player's controls
                    if (game.IntroPlaying && !introEmote && game.EmoteWindow == "intro" && R() < .02f) { introEmote = true; if (game.RequestEquippedEmote(2)) { sum.myEmotes++; Log("intro emote"); } }
                    if (game.Flow != flowSeen) { flowSeen = game.Flow; if (flowSeen == TennisGame.Phase.PlayerServeHold) { holdStart = Now; tossed = false; serveSwung = false; tossDelay = .9 + R() * 1.6; nudge = R() < .3f ? (R() < .5f ? -1 : 1) : 0; nudgeUntil = Now + .3 + R() * .5; game.SetServeAim(R() * 2 - 1, .3f + R() * .7f); } if (flowSeen == TennisGame.Phase.PlayerServeToss) { tossStart = Now; swingAtToss = .62 + R() * .38 + lag; } }
                    if (game.Flow == TennisGame.Phase.PlayerServeHold)
                    {
                        game.ServeNudge = Now < nudgeUntil ? nudge : 0;
                        // (a toss before the serve is ready, e.g. while the intro still plays, does nothing: try again)
                        if (tossed && Now - holdStart > tossDelay + 2.5) { tossed = false; holdStart = Now - tossDelay; }
                        if (!tossed && Now - holdStart > tossDelay) { tossed = true; game.ServeNudge = 0; game.Toss(); }
                    }
                    if (game.Flow == TennisGame.Phase.PlayerServeToss && !serveSwung && Now - tossStart >= swingAtToss)
                    { serveSwung = true; sum.myServes++; game.BeginSwing(0, .3f, 1); confirmIn = 3; confirmPower = .7f + R() * .3f; confirmLift = .3f; confirmFacing = 1; }
                    if (game.Flow == TennisGame.Phase.Rally && game.BallVelocity.z < -1 && !game.Player.Swinging && confirmIn < 0)
                    {
                        float toContact = (game.BallPosition.z - (game.Player.transform.position.z + .65f)) / -game.BallVelocity.z;
                        if (!planned) { planned = true; float roll = R(); swingAt = roll < .15f ? .3f + R() * .08f : roll < .3f ? .06f + R() * .04f : .14f + (R() - .5f) * .08f; }
                        if (toContact < swingAt && toContact > .015f)
                        {
                            planned = false; sum.mySwings++;
                            float lift = R() < .2f ? -.1f : R() < .25f ? .26f : 0, facing = game.BallPosition.x < game.Player.transform.position.x ? -1 : 1;
                            game.BeginSwing(0, lift, facing); confirmIn = 2 + rng.Next(3); confirmPower = .5f + R() * .45f; confirmLift = lift; confirmFacing = facing;
                        }
                    }
                    if (game.Flow != TennisGame.Phase.Rally || game.BallVelocity.z > 0) planned = false;
                    // the toss as each phone draws it, on the shared clock in the server's court frame (the rival's is mirrored back)
                    bool ownToss = game.Flow == TennisGame.Phase.PlayerServeToss, remoteToss = game.Flow == TennisGame.Phase.OpponentServe && game.VersusRemoteTossFlying;
                    if ((ownToss || remoteToss) && sum.tossTrack.Count < 30000)
                    {
                        Vector3 b = remoteToss ? new Vector3(-game.BallPosition.x, game.BallPosition.y, -game.BallPosition.z) : game.BallPosition;
                        sum.tossTrack.Add($"{(ownToss ? "own" : "remote")}|{game.VersusPoints}|{net.SharedClock.ToString("0.00000", Inv)}|{b.x.ToString("0.0000", Inv)}|{b.y.ToString("0.0000", Inv)}|{b.z.ToString("0.0000", Inv)}");
                        string fallSeen = $"{game.VersusPoints}|{(ownToss ? "own lag " + game.Lag.ToString("0.000", Inv) : "remote fall " + game.VersusRemoteTossFall.ToString("0.000", Inv))}";
                        if (sum.tossFalls.Count == 0 || sum.tossFalls[^1] != fallSeen) sum.tossFalls.Add(fallSeen);
                    }
                    if (confirmIn >= 0 && confirmIn-- == 0) game.RequestSwing(confirmPower, 0, confirmLift, confirmFacing);
                    if (game.EmoteWindow == "point" && R() < .03f) { int slot = rng.Next(3); if (game.RequestEquippedEmote(slot)) { sum.myEmotes++; Log("point emote " + slot); } }
                    if (game.VersusPoints != lastPoint) { lastPoint = game.VersusPoints; }
                    if (game.Hits != lastHits) { lastHits = game.Hits; sum.myHits = lastHits; }
                    if (game.VersusLastGiveBack > 0 && game.VersusLastGiveBack != lastGiveBack) { sum.giveBacks++; sum.giveBackMax = Mathf.Max(sum.giveBackMax, game.VersusLastGiveBack); }
                    lastGiveBack = game.VersusLastGiveBack;
                }
                sum.seconds = Now - (end - double.Parse(Env("MP_SECONDS", "240"), Inv));
                sum.doubles = game.Doubles; sum.remoteLiveSwitches = game.RemoteLiveSwitches;
                sum.humans = game.VersusHumans; sum.picksTaken = game.PicksTaken; sum.mateHits = game.MateHits; sum.mateSwings = game.MateSwings; sum.mateHolds = game.MateHolds;
                sum.mateServes = game.MateServes; sum.seatTakeovers = game.SeatTakeovers; sum.seatHandBacks = game.SeatHandBacks;
                sum.splitDrawn = game.VersusSplit; sum.pictureCredited = game.VersusPictureCredited; sum.mateMeterFrames = game.MateMeterFrames;
                sum.cpuTeam = game.CpuTeamMatch; sum.cpuTeamSpeaker = game.VersusCpuTeam; sum.cpuTeamSent = game.CpuTeamSent; sum.cpuTeamHits = game.CpuTeamHits; sum.cpuTeamReadies = game.CpuTeamReadies;
                sum.cpuTeamLead = cpuTeam ? TennisGame.CpuTeamLeadKey(c.seed) + " / " + game.VersusRivalName : null;
                foreach (var g in ghosts) { g.Finish(sum.seconds); File.WriteAllText(Path.Combine(dir, $"seat{g.Seat}_summary.json"), JsonUtility.ToJson(g.Sum, true)); }
                sum.complete = game.Match.Complete; sum.final = game.Match.Complete ? game.Match.FinalScore : game.Match.Scoreboard;
                sum.scores = game.VersusScoreLog.ToList();
                sum.rivalStrokes = game.VersusRivalStrokes.Select(kv => kv.Key + "=" + kv.Value).ToArray();
                sum.contacts = game.VersusContactLog.ToList();
                sum.visibleGapMean = game.VersusRivalVisibleGaps.Mean; sum.visibleGapMax = game.VersusRivalVisibleGaps.Max; sum.holds = game.VersusHolds; sum.heldSeconds = game.VersusHeldSeconds;
                sum.rivalGapMean = game.VersusRivalGaps.Mean; sum.rivalGapMax = game.VersusRivalGaps.Max; sum.rivalHits = game.VersusRivalGaps.Count;
                sum.callsMade = game.VersusCallsMade; sum.callsTaken = game.VersusCallsTaken; sum.honestMisses = game.HonestMisses;
                sum.takeovers = game.VersusTakeovers; sum.rejoins = game.VersusRejoins;
                sum.sent = link.Sent; sum.received = link.Received; sum.dropped = link.Dropped;
                sum.reliableDropped = link.ReliableDropped; sum.cutDropped = link.CutDropped;
                sum.mismatches = game.VersusMismatches; sum.resyncsSent = game.VersusResyncsSent; sum.resyncsTaken = game.VersusResyncsTaken; sum.stalls = game.VersusStalls;
                sum.emitFailures = net.EmitFailures; sum.pointsPlayed = (int)game.VersusPoints;
                var seat0 = VersusWire.SeatZeroView(game.Match, seat % 2);
                sum.finalSeat0 = $"{seat0.PlayerSets}-{seat0.OpponentSets} {seat0.PlayerGames}-{seat0.OpponentGames} {seat0.PlayerPoints}-{seat0.OpponentPoints} complete={seat0.Complete} seat0won={seat0.PlayerWonMatch}";
                sum.finalSum = VersusWire.ScoreChecksum(seat0);
            }
            finally
            {
                rec?.Close();
                foreach (var g in ghostsMade) g.Dispose();
                File.WriteAllText(Path.Combine(dir, $"seat{seat}_summary.json"), JsonUtility.ToJson(sum, true));
                try { Msg(bridge, id, "end"); } catch { }
                Object.DestroyImmediate(root); SportsMultiplayer.TestOutput = null; SportsMultiplayer.Shutdown();
                if (SportsMultiplayer.Instance) Object.DestroyImmediate(SportsMultiplayer.Instance.gameObject);
            }
        }

        static void Msg(NativeSportsSession bridge, string session, string action, float value = 0, float value2 = 0) =>
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = session, action = action, value = value, value2 = value2 }));
    }
}
