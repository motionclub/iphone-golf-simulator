using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.PlayTests
{
    /// 12-02 (Adnan: "for tennis create a doubles set up, where we use doubles rules, lines, etc."): a doubles match on the real court,
    /// played out by the self-player — you and a CPU partner against two CPUs, one up and one back. Captures (DOUBLES_PROOF=dir) of the
    /// formation from above and of the game camera, including a net player's volley.
    public class TennisDoublesPlayTests
    {
        static IEnumerator Capture(Camera cam, string name)
        {
            string dir = Environment.GetEnvironmentVariable("DOUBLES_PROOF");
            if (string.IsNullOrEmpty(dir) || !cam) yield break;
            System.IO.Directory.CreateDirectory(dir);
            const int W = 1920, H = 1080;
            var hudCanvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled).ToArray();
            foreach (var c in hudCanvas) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + .05f; }
            var old = cam.targetTexture; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.aspect = (float)W / H; yield return null;
            cam.aspect = (float)W / H; cam.Render();
            var shot = new Texture2D(W, H, TextureFormat.RGB24, false);
            var active = RenderTexture.active; RenderTexture.active = rt; shot.ReadPixels(new Rect(0, 0, W, H), 0, 0); shot.Apply(); RenderTexture.active = active;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), shot.EncodeToPNG());
            cam.targetTexture = old; cam.ResetAspect(); Object.Destroy(shot); rt.Release();
            foreach (var c in hudCanvas) if (c) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
        }
        /// The whole court from above (or high behind one end), for the lines and the four players.
        static IEnumerator Overhead(TennisGame game, string name, bool behind = false)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOUBLES_PROOF"))) yield break;
            var go = new GameObject("Doubles proof camera"); var cam = go.AddComponent<Camera>();
            var main = game.GameplayCamera; cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = 42;
            if (behind) { go.transform.position = new Vector3(0, 15f, -26f); go.transform.LookAt(new Vector3(0, 0, 1.5f)); }
            else { go.transform.position = new Vector3(0, 36f, 0); go.transform.rotation = Quaternion.Euler(90, 90, 0); }
            yield return Capture(cam, name); Object.Destroy(go);
        }
        static IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }

        [UnityTest, Timeout(1500000)]
        public IEnumerator YouAndAPartnerPlayDoublesOneUpOneBack()
        {
            yield return SceneManager.LoadSceneAsync("Tennis", LoadSceneMode.Single); yield return null;
            var game = Object.FindFirstObjectByType<TennisGame>();
            yield return Until(() => game.Initialized, 60);
            game.SetDoubles(true);
            game.ConfigureMatch(TennisGame.Mode.Exhibition, "", "", "", 1, 3);
            Assert.True(game.Doubles, "two a side");
            var you = game.OwnHero; var partner = game.NearPartner; var rival = game.Opponent; var rivalPartner = game.FarPartner;
            Assert.NotNull(partner); Assert.NotNull(rivalPartner);
            Assert.AreEqual(4, new[] { you, partner, rival, rivalPartner }.Distinct().Count(), "four players on court");
            foreach (var a in new[] { you, partner, rival, rivalPartner }) Assert.NotNull(a.GetComponentInChildren<HeroTennisDriver>(), a.name + " has a hero");

            // the first serve: you serve from the baseline, your partner at the net on the other half; the rivals one back, one on the service line
            Assert.AreEqual(TennisGame.Phase.PlayerServeHold, game.Flow);
            Assert.AreSame(you, game.Player, "you serve first");
            Assert.Greater(partner.transform.position.z, -6f, "your partner at the net");
            Assert.Less(partner.transform.position.x * you.transform.position.x, 0, "on the other half from you");
            Assert.AreEqual(-game.HalfOf(you), game.HalfOf(partner), "one half each");
            Assert.Greater(rival.transform.position.z, 10f, "the receiver back"); Assert.Less(game.FarIdle.transform.position.z, 7f, "the receiver's partner up");
            yield return Overhead(game, "doubles_0_four_on_court_from_above");
            yield return Overhead(game, "doubles_1_your_serve_behind", true);
            yield return Capture(game.GameplayCamera, "doubles_2_your_serve_game_camera");

            // play it out by itself, watching who serves each game, who hits, and where the balls land
            game.AutoPlay = true; game.AutoPlayLean = true;
            Time.timeScale = 2;
            var servers = new List<TennisActor>(); int lastGame = -1;
            var nearHitters = new HashSet<TennisActor>(); var farHitters = new HashSet<TennisActor>();
            int rallyFrames = 0, apartFrames = 0, ownHalfFrames = 0;
            int volleys = 0, tramlineIns = 0, rallyLandings = 0; bool volleyFilmed = false, rallyFilmed = false, cameraBehind = true;
            int hits = 0;
            System.Action<Vector2, Timing, bool> onContact = (f, g, s) => { hits++; nearHitters.Add(game.Player); if (game.Player.transform.position.z > -8f) volleys++; };
            System.Action onRival = () => { hits++; farHitters.Add(game.Opponent); if (game.Opponent.transform.position.z < 8f) volleys++; };
            System.Action<bool, bool, Vector3, bool> onLanded = (byNear, landedIn, at, serve) => { if (serve) return; rallyLandings++; if (landedIn && Mathf.Abs(at.x) > TennisRules.CourtHalfWidth) tramlineIns++; };
            TennisGame.ContactMade += onContact; TennisGame.OpponentStruck += onRival; TennisGame.Landed += onLanded;
            try
            {
                float deadline = Time.realtimeSinceStartup + 1200;
                while (!game.Match.Complete && Time.realtimeSinceStartup < deadline)
                {
                    var m = game.Match; int gameNumber = (m.PlayerSets + m.OpponentSets) * 100 + m.PlayerGames + m.OpponentGames;
                    if (gameNumber != lastGame && (game.Flow == TennisGame.Phase.PlayerServeHold || game.Flow == TennisGame.Phase.OpponentServe))
                    { lastGame = gameNumber; servers.Add(game.Flow == TennisGame.Phase.PlayerServeHold ? game.Player : game.Opponent); }
                    if (game.Flow == TennisGame.Phase.Rally)
                    {
                        // side by side: your two on opposite halves (or one in the middle strip), the idle one on its own half
                        rallyFrames++;
                        float a = you.transform.position.x, b = partner.transform.position.x;
                        if (a * b <= 0 || Mathf.Min(Mathf.Abs(a), Mathf.Abs(b)) < TennisDoubles.MiddleBand) apartFrames++;
                        var idle = game.NearIdle; if (idle && idle.transform.position.x * game.HalfOf(idle) >= -TennisDoubles.MiddleOverlap - .3f) ownHalfFrames++;
                        // the camera stays behind your team, whoever of you is up
                        float back = Mathf.Min(you.transform.position.z, partner.transform.position.z);
                        if (game.GameplayCamera.transform.position.z > back + .5f) cameraBehind = false;
                        if (!volleyFilmed && game.Player.transform.position.z > -7f && game.BallVelocity.z < -1 && game.BallPosition.z < 3f && game.BallPosition.z > game.Player.transform.position.z + 1f)
                        { volleyFilmed = true; Time.timeScale = 1; yield return Capture(game.GameplayCamera, "doubles_3_your_net_player_volleys"); yield return Overhead(game, "doubles_4_the_volley_from_above", true); Time.timeScale = 2; }
                        else if (!rallyFilmed && game.RallyShots >= 4)
                        { rallyFilmed = true; Time.timeScale = 1; yield return Overhead(game, "doubles_5_rally_one_up_one_back"); yield return Capture(game.GameplayCamera, "doubles_6_rally_game_camera"); Time.timeScale = 2; }
                    }
                    yield return null;
                }
            }
            finally { Time.timeScale = 1; game.AutoPlay = false; TennisGame.ContactMade -= onContact; TennisGame.OpponentStruck -= onRival; TennisGame.Landed -= onLanded; }
            Debug.Log($"[Doubles] score {game.Match.FinalScore} servers {string.Join(",", servers.Select(s => s.name))} nearHitters {nearHitters.Count} farHitters {farHitters.Count} hits {hits} volleys {volleys} apart {apartFrames}/{rallyFrames} idleOnOwnHalf {ownHalfFrames}/{rallyFrames} switches {game.Switches} rallyLandings {rallyLandings} tramlineIns {tramlineIns}");
            Assert.True(game.Match.Complete, "the match was played to the end");
            // the serving order: you, a rival, your partner, the other rival, then you again
            var order = new[] { you, rival, partner, rivalPartner };
            for (int i = 0; i < servers.Count; i++) Assert.AreSame(order[i % 4], servers[i], $"game {i + 1}'s server");
            Assert.GreaterOrEqual(servers.Count, 3);
            Assert.AreEqual(2, nearHitters.Count, "both of your team hit the ball");
            Assert.AreEqual(2, farHitters.Count, "both rivals hit the ball");
            Assert.Greater(volleys, 0, "net players volley");
            Assert.Greater(apartFrames, rallyFrames * .9f, "your two play side by side, one each half, not one behind the other");
            Assert.Greater(ownHalfFrames, rallyFrames * .95f, "the partner keeps to its own half");
            Assert.True(cameraBehind, "the camera stayed behind your team");
            game.SetDoubles(false);
            Assert.False(game.Doubles); Assert.IsNull(game.NearPartner);
            Assert.AreSame(you, game.Player, "singles again: your own player back on court");
        }
    }
}
