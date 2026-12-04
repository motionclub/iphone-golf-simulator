using System;
using System.Collections;
using System.Linq;
using GolfArcade.Bowling;
using GolfArcade.Game;
using GolfArcade.Multiplayer;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.PlayTests
{
    /// 12-04 party modes on the real scenes: elimination golf (you and seven bots, the cut, watching once cut, the 1v1 final, the
    /// winner's card) and elimination bowling (a tie at the bottom → a roll-off → one out; the last two's final). With PARTY_PROOF set,
    /// the host's screen is saved there as PNGs (work/party-modes-1204/proof).
    public class EliminationPlayTests
    {
        static readonly string[] Names = { "You", "Kai", "Nova", "Remy", "Juno", "Milo", "Zara", "Otto" };
        static NetworkParticipant Bot(int seat) => new NetworkParticipant { id = "bot-" + seat, name = Names[seat], seat = seat, controllerID = "a", bot = true, connected = true,
            loadout = new NetworkEmoteLoadout { skinHex = new[] { "F2D0AF", "D5A17C", "A8704E", "754B37" }[seat % 4], shirtHex = new[] { "F4A65A", "78C5E8", "C997DF", "8AD0AD", "F19DAB", "F5DD7C", "E86A5C", "5C8DE8" }[seat], shortsHex = "23344D" } };
        static NetworkConfiguration Table(string sport, string venue, string mode, int players = 8) => new NetworkConfiguration
        {
            lobbyID = "party", matchID = "elim-" + sport, hostID = "a", localID = "a", sport = sport, venue = venue, seed = 17, mode = mode,
            participants = Enumerable.Range(0, players).Select(s => s == 0 ? new NetworkParticipant { id = "a", name = "You", seat = 0 } : Bot(s)).ToArray(),
        };
        static string Packet(NetworkConfiguration c, string kind) => JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.hostID, kind = kind });
        static IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        static IEnumerator Capture(Camera cam, string name, bool withHud = false)
        {
            string dir = Environment.GetEnvironmentVariable("PARTY_PROOF");
            if (string.IsNullOrEmpty(dir) || !cam) yield break;
            System.IO.Directory.CreateDirectory(dir);
            const int W = 1920, H = 1080;
            var hudCanvas = withHud ? Object.FindFirstObjectByType<GolfArcade.UI.Hud>()?.GetComponent<Canvas>() : null;
            var hudMode = hudCanvas ? hudCanvas.renderMode : RenderMode.ScreenSpaceOverlay; var hudCamera = hudCanvas ? hudCanvas.worldCamera : null; float hudPlane = hudCanvas ? hudCanvas.planeDistance : 0;
            if (hudCanvas && hudMode == RenderMode.ScreenSpaceOverlay) { hudCanvas.renderMode = RenderMode.ScreenSpaceCamera; hudCanvas.worldCamera = cam; hudCanvas.planeDistance = cam.nearClipPlane + .05f; }
            var old = cam.targetTexture; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.aspect = (float)W / H; yield return null; yield return null;
            cam.aspect = (float)W / H; cam.Render();
            var shot = new Texture2D(W, H, TextureFormat.RGB24, false);
            var active = RenderTexture.active; RenderTexture.active = rt; shot.ReadPixels(new Rect(0, 0, W, H), 0, 0); shot.Apply(); RenderTexture.active = active;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), shot.EncodeToPNG());
            cam.targetTexture = old; cam.ResetAspect(); Object.Destroy(shot); rt.Release();
            if (hudCanvas && hudMode == RenderMode.ScreenSpaceOverlay) { hudCanvas.renderMode = hudMode; hudCanvas.worldCamera = hudCamera; hudCanvas.planeDistance = hudPlane; }
        }
        static void Clean()
        {
            SportsMultiplayer.TestOutput = null; SportsMultiplayer.Shutdown();
            if (SportsMultiplayer.Instance) Object.DestroyImmediate(SportsMultiplayer.Instance.gameObject);
            foreach (var n in Object.FindObjectsByType<NativeSportsSession>(FindObjectsSortMode.None)) Object.DestroyImmediate(n.gameObject);
            Time.timeScale = 1;
        }
        [TearDown] public void Done() { Clean(); }

        /// You and seven bots, everyone at once: you card a big number on hole 1 and are cut (the cut card says so), you watch the
        /// bots play on, the field comes down 8 → 6 → 4 → 3 → 2, the 5th hole is called as the 1v1 final, and the winner's card ends it.
        [UnityTest, Timeout(900000)]
        public IEnumerator EliminationGolfCutsEachHoleAndEndsWithAOneVOneFinal()
        {
            LogAssert.ignoreFailingMessages = true;   // (Cliffside's lighthouse LOD logs a mesh-not-readable error; the course's, not this mode's)
            Clean(); var root = new GameObject("Native elimination golf"); Object.DontDestroyOnLoad(root); var bridge = root.AddComponent<NativeSportsSession>();
            var c = Table("golf", "cliffside+5", NetworkConfiguration.EliminationGolf); c.together = true;
            Assert.True(c.Valid);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "elim", action = "start", sport = "golf", course = "cliffside+5", touch = true, network = JsonUtility.ToJson(c) }));
            for (int frame = 0; frame < 900 && !bridge.Ready; frame++) yield return null;
            Assert.True(bridge.Ready);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "elim", action = "resume" }));
            var net = SportsMultiplayer.Instance; net.Receive(Packet(c, "run"));
            yield return Until(() => net.Running, 3); Assert.True(net.Running);
            var game = Object.FindFirstObjectByType<GolfGame>();
            yield return Until(() => net.GolfState.phase == "play" && game.NativeShotReady, 90);
            Assert.True(net.GolfState.elimination, "an elimination round"); Assert.AreEqual(5, net.GolfState.holes, "five holes");
            // you take a 9 on the first hole (the host's card, as a phone's holing out would set it)
            var round = (NetworkGolfRound)typeof(SportsMultiplayer).GetField("golf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(net);
            var me = round.State.golfers.First(g => g.seat == 0); me.strokes = 9; me.holed = true; me.play = "done"; me.card[0] = 9; me.total = 9; round.State.revision++;
            yield return Until(() => net.GolfState.phase == "cut", 240);
            Assert.AreEqual("cut", net.GolfState.phase, "the cut after hole 1");
            Assert.AreEqual(2, net.GolfState.cutSeats.Length, "two cut of eight");
            Assert.That(net.GolfState.cutSeats, Does.Contain(0), "your 9 is cut");
            yield return Until(() => game.EliminationCard.StartsWith("cut|"), 5);
            StringAssert.Contains("You", game.EliminationCard, "the card names you among the cut");
            yield return Capture(game.GameplayCamera, "golf_1_cut_after_hole_1", true);
            // the next hole: you watch
            yield return Until(() => net.GolfState.hole == 1 && net.GolfState.phase == "play", 60);
            yield return Until(() => game.WatchingSeat >= 0, 30);
            Assert.GreaterOrEqual(game.WatchingSeat, 1, "cut: watching a bot");
            Assert.AreEqual(6, net.GolfState.golfers.Count(g => !g.Out));
            yield return Until(() => false, 3);
            yield return Capture(game.GameplayCamera, "golf_2_cut_and_watching_hole_2", true);
            // on to the final
            yield return Until(() => net.GolfState.hole == 4 && net.GolfState.phase == "play" || net.GolfState.complete, 600);
            Assert.AreEqual(4, net.GolfState.hole, "the 5th hole");
            Assert.AreEqual(2, net.GolfState.golfers.Count(g => !g.Out), "the final is one on one");
            yield return Until(() => game.EliminationCard.StartsWith("final|"), 10);
            StringAssert.StartsWith("final|", game.EliminationCard);
            yield return Capture(game.GameplayCamera, "golf_3_final_one_v_one", true);
            yield return Until(() => net.GolfState.complete, 300);
            Assert.True(net.GolfState.complete);
            Assert.GreaterOrEqual(net.GolfState.winner, 1, "a bot finalist won");
            yield return Until(() => game.EliminationCard.StartsWith("winner|"), 10);
            StringAssert.Contains("wins Elimination Golf", game.EliminationCard);
            yield return Until(() => false, 1.5f);
            yield return Capture(game.GameplayCamera, "golf_4_winner_card", true);
            Debug.Log("[Elimination golf] " + string.Join(" ", net.GolfState.golfers.Select(g => $"{g.seat}:cut{g.cut}:{string.Join("-", g.card)}")) + " winner " + net.GolfState.winner);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "elim", action = "end" }));
        }

        static IEnumerator Bowling(string mode, int players, Action<BowlingGame> ready)
        {
            LogAssert.ignoreFailingMessages = true;   // (the venue's sky logs a shader warning as an error)
            yield return SceneManager.LoadSceneAsync("Bowling"); yield return null; yield return null;
            var game = Object.FindFirstObjectByType<BowlingGame>();
            Assert.IsNotNull(game); game.MotionInput = false; game.Autoplay.Clear();
            var c = Table("bowling", "club", mode, players);
            Assert.True(c.Valid);
            SportsMultiplayer.Configure(JsonUtility.ToJson(c));
            yield return Until(() => game.Heroes.Count == players, 10);
            game.NetworkDrop(0);   // (the host bowls your seat too, as for a player who left: a roll-off never waits for a person)
            ready(game);
        }
        static void Frame(BowlingScore s, int a, int b = -1) { s.Roll(a); if (a < 10) s.Roll(b); }

        /// Eight bowlers after three frames: Nova and Juno tied last on 3 → a sudden-death roll-off (one ball each), fewest pins goes out;
        /// the sheet then says OUT for them and the next frame goes on without them.
        [UnityTest, Timeout(600000)]
        public IEnumerator EliminationBowlingRollsOffATieAtTheBottomAndTakesOneOut()
        {
            Clean();
            BowlingGame game = null;
            yield return Bowling(NetworkConfiguration.EliminationBowling, 8, g => game = g);
            Assert.True(game.Elimination);
            CollectionAssert.AreEqual(new[] { 3, 4, 5, 6, 7, 8 }, BowlingEliminationRules.CutFrames(8));
            // frames 1–3 as bowled: 27 each for most, 3 for Nova (2) and Juno (4), two strikes for Otto (7) who bowls his 3rd now
            for (int p = 0; p < 7; p++) for (int f = 0; f < 3; f++) { if (p == 2 || p == 4) Frame(game.Scores[p], 1, 0); else Frame(game.Scores[p], 5, 4); }
            Frame(game.Scores[7], 10); Frame(game.Scores[7], 10);
            game.JumpTo(7);
            yield return Until(() => false, 2);
            yield return Capture(game.GameplayCamera, "bowling_1_frame3_last_ball_two_tied_on_3");
            yield return Until(() => game.RollOffActive, 120);
            Assert.True(game.RollOffActive, "a roll-off for the tie at the bottom");
            CollectionAssert.AreEqual(new[] { 2, 4 }, game.RollOffPlayers.ToArray());
            yield return Until(() => false, 1);
            yield return Capture(game.GameplayCamera, "bowling_2_rolloff_called");
            yield return Until(() => game.OutAfter.Count(o => o >= 0) == 1, 240);
            Assert.AreEqual(1, game.OutAfter.Count(o => o >= 0), "one bowler out");
            int gone = Array.FindIndex(game.OutAfter, o => o >= 0);
            Assert.That(new[] { 2, 4 }, Does.Contain(gone), "one of the tied two went");
            Assert.AreEqual(3, game.OutAfter[gone], "out after the 3rd frame");
            yield return Until(() => false, .8f);
            yield return Capture(game.GameplayCamera, "bowling_3_eliminated_banner");
            yield return Until(() => game.Current == 0, 30);
            Assert.AreEqual(0, game.Current, "frame 4 starts with the first bowler still in");
            Assert.AreEqual(7, game.LiveCount);
            yield return Until(() => false, 2);
            yield return Capture(game.GameplayCamera, "bowling_4_sheet_with_OUT_frame4");
            Debug.Log("[Elimination bowling] " + string.Join(" ", game.EliminationLog));
        }

        /// The last two: you finished on a gutter game; the other finalist's 10th frame decides it (a tie → roll-off), then the winner.
        [UnityTest, Timeout(600000)]
        public IEnumerator EliminationBowlingFinalCrownsTheLastBowlerStanding()
        {
            Clean();
            BowlingGame game = null;
            yield return Bowling(NetworkConfiguration.EliminationBowling, 2, g => game = g);
            for (int f = 0; f < 10; f++) Frame(game.Scores[0], 0, 0);
            for (int f = 0; f < 9; f++) Frame(game.Scores[1], 0, 0);
            game.JumpTo(1);
            yield return Until(() => game.EliminationWinner >= 0, 300);
            Assert.GreaterOrEqual(game.EliminationWinner, 0, "a winner");
            Assert.AreEqual(BowlingGame.Phase.GameOver, game.Flow);
            if (game.Scores[1].Total > 0) Assert.AreEqual(1, game.EliminationWinner, "the better 10th frame wins the final");
            yield return Until(() => false, 1.5f);
            yield return Capture(game.GameplayCamera, "bowling_5_winner");
            Debug.Log("[Elimination bowling final] " + string.Join(" ", game.EliminationLog) + $" totals {game.Scores[0].Total}-{game.Scores[1].Total}");
        }
    }
}
