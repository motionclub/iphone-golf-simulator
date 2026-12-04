using System;
using System.Collections;
using System.Collections.Generic;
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
    /// 12-02: eight at a table (the app had capped itself at 4; Game Center allows 16) and bots filling the seats, on the real scenes.
    /// With BOTS_PROOF set, each test saves what the host's screen shows (the game camera and its HUD) as PNGs there.
    public class PartyBotsPlayTests
    {
        static NetworkParticipant Bot(int seat) => new NetworkParticipant { id = "bot-" + seat, name = new[] { "Kai", "Nova", "Remy", "Juno", "Milo", "Zara", "Otto", "Luca" }[seat], seat = seat, controllerID = "a", bot = true, connected = true,
            loadout = new NetworkEmoteLoadout { skinHex = new[] { "F2D0AF", "D5A17C", "A8704E", "754B37" }[seat % 4], shirtHex = new[] { "F4A65A", "78C5E8", "C997DF", "8AD0AD", "F19DAB", "F5DD7C", "E86A5C", "5C8DE8" }[seat], shortsHex = "23344D" } };
        static NetworkConfiguration Table(string sport, int humanSeat, string venue) => new NetworkConfiguration
        {
            lobbyID = "party", matchID = "bots-" + sport, hostID = "a", localID = "a", sport = sport, venue = venue, seed = 11,
            participants = Enumerable.Range(0, 8).Select(s => s == humanSeat ? new NetworkParticipant { id = "a", name = "You", seat = s } : Bot(s)).ToArray(),
        };
        static string Packet(NetworkConfiguration c, string kind) => JsonUtility.ToJson(new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = c.hostID, kind = kind });
        static IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        static IEnumerator Capture(Camera cam, string name, bool withHud = false)
        {
            string dir = Environment.GetEnvironmentVariable("BOTS_PROOF");
            if (string.IsNullOrEmpty(dir) || !cam) yield break;
            System.IO.Directory.CreateDirectory(dir);
            const int W = 1920, H = 1080;
            // (the game HUD draws over the screen, which a camera render leaves out: for these it is drawn through the camera instead)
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
        [TearDown] public void Done() { SportsMultiplayer.TestOutput = null; Clean(); }

        /// You and seven bots on Cliffside: eight golfers on the course, the bots swing on their own after you, turn after turn.
        [UnityTest, Timeout(300000)]
        public IEnumerator EightGolfersYouAndSevenBotsPlayOnTheHost()
        {
            Clean(); var root = new GameObject("Native multiplayer golf"); Object.DontDestroyOnLoad(root); var bridge = root.AddComponent<NativeSportsSession>();
            var c = Table("golf", 0, "cliffside");
            Assert.True(c.Valid, "a table of eight with seven bots is a valid match");
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "bots", action = "start", sport = "golf", course = "cliffside", touch = true, network = JsonUtility.ToJson(c) }));
            for (int frame = 0; frame < 900 && !bridge.Ready; frame++) yield return null;
            Assert.True(bridge.Ready);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "bots", action = "resume" }));
            var net = SportsMultiplayer.Instance; net.Receive(Packet(c, "run"));
            yield return Until(() => net.Running, 3); Assert.True(net.Running);
            var game = Object.FindFirstObjectByType<GolfGame>();
            yield return Until(() => net.GolfState.phase == "aim" && game.Current == GolfGame.State.Aim, 60);
            Assert.AreEqual(8, net.GolfState.golfers.Length, "eight golfers in the round");
            var figures = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("Party golfer · ")).ToArray();
            Assert.AreEqual(8, figures.Length, "one golfer on the course per seat");
            Assert.AreEqual(0, net.GolfState.turn); Assert.True(game.NativeShotReady, "you tee off first");
            yield return Capture(game.GameplayCamera, "golf_1_you_up_seven_bots_waiting");
            game.NativeSwing(.8f); yield return null;
            Assert.AreEqual("flight", net.GolfState.phase);
            // after your result, each bot tees off by itself: nobody touches anything
            var bots = new HashSet<int>();
            yield return Until(() =>
            {
                var s = net.GolfState.shot; if (s != null && s.seat != 0) bots.Add(s.seat);
                return bots.Count >= 3;
            }, 150);
            Assert.GreaterOrEqual(bots.Count, 3, $"bots teed off on their own (seen: {string.Join(",", bots)})");
            yield return Until(() => net.GolfState.phase == "aim" && net.GolfState.turn != 0, 30);
            yield return Capture(game.GameplayCamera, "golf_2_a_bot_up");
            Assert.False(game.NativeShotReady, "this phone never swings for a bot");
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "bots", action = "end" }));
        }

        /// A camera of its own over the tee (the proof's overview: the game's camera is behind this phone's golfer).
        static IEnumerator Overview(GolfGame game,int hole,string name,float back=13,float up=8,float ahead=18) {
            var h=game.PlayingCourse.Holes[hole];var tee=GolfArcade.Course.HoleView.ToWorld(h.Tee);var aim=GolfArcade.Course.HoleView.ToWorld(h.RecommendedTarget(h.Tee))-tee;aim.y=0;aim.Normalize();
            var go=new GameObject("Proof overview");var cam=go.AddComponent<Camera>();cam.CopyFrom(game.GameplayCamera);
            cam.transform.position=tee-aim*back+Vector3.up*up+Vector3.Cross(Vector3.up,aim)*4;cam.transform.LookAt(tee+aim*ahead);
            yield return Capture(cam,name);Object.Destroy(go);
        }

        /// 12-02 (Adnan: "switch sports style where everyone goes at the same time"): you and seven bots play the hole at once — eight
        /// spots on the tee, the bots teeing off at their own pace while you are still lining up, a shot clock, and once you are done you
        /// watch someone still out there and can switch whom.
        [UnityTest, Timeout(400000)]
        public IEnumerator EightGolfersPlayTogetherAndTheOneWhoIsDoneWatches() {
            Clean(); var root=new GameObject("Native multiplayer golf"); Object.DontDestroyOnLoad(root); var bridge=root.AddComponent<NativeSportsSession>();
            var c=Table("golf",0,"cliffside"); c.together=true;
            Assert.True(c.Valid);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version=1, session="together", action="start", sport="golf", course="cliffside", touch=true, network=JsonUtility.ToJson(c) }));
            for(int frame=0;frame<900&&!bridge.Ready;frame++) yield return null;
            Assert.True(bridge.Ready);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version=1, session="together", action="resume" }));
            var net=SportsMultiplayer.Instance; net.Receive(Packet(c,"run"));
            yield return Until(()=>net.Running,3); Assert.True(net.Running);
            var game=Object.FindFirstObjectByType<GolfGame>();
            NetworkGolfer Me()=>net.GolfState.golfers.First(g=>g.seat==0);
            yield return Until(()=>net.GolfState.phase=="play"&&game.NativeShotReady,90);
            Assert.True(net.GolfState.together,"playing together"); Assert.AreEqual(-1,net.GolfState.turn,"nobody's turn: everyone's");
            Assert.AreEqual(8,net.GolfState.golfers.Select(g=>(g.x,g.d)).Distinct().Count(),"eight spots on the tee");
            yield return Overview(game,net.GolfState.hole,"together_0_eight_spots_on_the_tee");
            Assert.True(GameObject.Find("Shot clock")?.activeInHierarchy==true,"your shot clock is up");
            yield return Capture(game.GameplayCamera,"together_1_your_shot_with_the_clock",true);
            // you wait; the bots don't
            yield return Until(()=>net.GolfState.golfers.Count(g=>g.seat!=0&&g.strokes>=1)>=3,20);
            Assert.GreaterOrEqual(net.GolfState.golfers.Count(g=>g.seat!=0&&g.strokes>=1),3,"bots teed off while you were still lining up");
            Assert.AreEqual("aim",Me().play);Assert.AreEqual(0,Me().strokes);
            yield return Overview(game,net.GolfState.hole,"together_2_bots_teeing_off_while_you_aim",back:6,up:3.5f,ahead:40);
            Assert.Greater(Me().aimAt+NetworkGolfRound.ShotClockSeconds-net.GolfState.time,0,"your clock is still running");
            // you hit, twice, while the others play on
            for(int shot=0;shot<2;shot++) {
                yield return Until(()=>Me().play=="aim"&&game.NativeShotReady,40);
                game.NativeSwing(.7f);
                yield return Until(()=>Me().play=="flight",5);
                Assert.AreEqual("flight",Me().play);
                if(shot==0) { yield return Until(()=>false,1.2f); yield return Capture(game.GameplayCamera,"together_3_your_ball_in_the_air"); }
            }
            yield return Until(()=>Me().play=="aim"||Me().play=="done",40);
            // (to film the watching with others still out there, your card is closed here rather than played out: the host's rules for
            // holing out and a hole that ends when everyone is done are GolfTogetherTests')
            var round=(NetworkGolfRound)typeof(SportsMultiplayer).GetField("golf",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(net);
            var me=round.State.golfers.First(g=>g.seat==0); me.holed=true; me.play="done"; me.card[round.State.hole]=me.strokes; round.State.revision++;
            yield return Until(()=>game.WatchingSeat>=0,10);
            Assert.GreaterOrEqual(game.WatchingSeat,1,"holed out: watching someone still playing");
            yield return Until(()=>false,2);
            Assert.True(GameObject.Find("Watching bar")?.activeInHierarchy==true,"the ◀ WATCHING ▶ bar is up");
            Assert.False(GameObject.Find("Shot clock")?.activeInHierarchy==true,"no clock while you watch");
            yield return Capture(game.GameplayCamera,"together_4_holed_out_watching",true);
            int first=game.WatchingSeat; game.Spectate(1); yield return null; yield return null;
            if(net.GolfState.golfers.Count(g=>g.play!="done")>1) Assert.AreNotEqual(first,game.WatchingSeat,"▶ watches the next golfer");
            yield return Until(()=>false,1.5f);
            yield return Capture(game.GameplayCamera,"together_5_switched_to_another_golfer",true);
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version=1, session="together", action="end" }));
        }

        /// Seven bots and you on one lane: eight bowlers, and the host bowls the bots' balls (the others' phones see the throws arrive).
        [UnityTest, Timeout(300000)]
        public IEnumerator EightBowlersTheHostBowlsForTheSevenBots()
        {
            var sent = new List<BowlingGame.NetBall>();
            LogAssert.ignoreFailingMessages = true;   // (the venue's own sky logs a shader warning as an error; not this test's business)
            yield return SceneManager.LoadSceneAsync("Bowling"); yield return null; yield return null;
            var game = Object.FindFirstObjectByType<BowlingGame>();
            Assert.IsNotNull(game); game.MotionInput = false; game.Autoplay.Clear();
            SportsMultiplayer.TestOutput = json =>
            {
                var p = JsonUtility.FromJson<NetworkPacket>(json);
                if (p?.kind != "peer") return;
                var m = JsonUtility.FromJson<BowlingGame.NetBall>(p.payload);
                if (m != null && m.kind == "throw") sent.Add(m);
            };
            var c = Table("bowling", 7, "club");
            Assert.True(c.Valid);
            SportsMultiplayer.Configure(JsonUtility.ToJson(c));
            yield return Until(() => game.Heroes.Count == 8, 10);
            Assert.AreEqual(8, game.Heroes.Count, "eight bowlers on the lane");
            yield return Until(() => false, 4);
            yield return Capture(game.GameplayCamera, "bowling_1_eight_bowlers");
            yield return Until(() => sent.Select(m => m.seat).Distinct().Count() >= 3, 200);
            var seats = sent.Select(m => m.seat).Distinct().ToArray();
            Assert.GreaterOrEqual(seats.Length, 3, $"the host bowled for the bots (seats {string.Join(",", seats)})");
            Assert.True(seats.All(s => s >= 0 && s < 7), "only bots' balls so far (you bowl last)");
            yield return Capture(game.GameplayCamera, "bowling_2_bots_bowling");
        }
    }
}
