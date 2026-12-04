using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    /// 12-02 (Adnan: "for tennis create a doubles set up, where we use doubles rules, lines, etc."): the rules of doubles.
    public class TennisDoublesTests {
        // (team, slot) of whoever serves, as "A1"/"B2"
        static string Who(TennisDoubles.Rotation r) => (r.ServingTeam == 0 ? "A" : "B") + (r.ServingSlot + 1);
        static void Game(ref TennisMatch m, ref TennisDoubles.Rotation r, bool toNear) { for (int i = 0; i < 4; i++) { m.AwardPoint(toNear); r.Follow(m); } }

        [Test] public void TheTramlinesAreInForARallyBall() {
            Assert.True(TennisDoubles.BounceIsIn(new Vector3(5.2f, 0, 8)), "in the tramline");
            Assert.False(TennisRules.BounceIsIn(new Vector3(5.2f, 0, 8)), "(out in singles)");
            Assert.True(TennisDoubles.BounceIsIn(new Vector3(-5.485f, 0, -11.885f)), "the outside corner: the line is in");
            Assert.False(TennisDoubles.BounceIsIn(new Vector3(5.6f, 0, 8)), "wide of the doubles line");
            Assert.False(TennisDoubles.BounceIsIn(new Vector3(0, 0, 12.1f)), "long");
            Assert.AreEqual(10.97f, TennisDoubles.HalfWidth * 2, .01f, "a doubles court is 10.97 m across");
        }
        [Test] public void AServeStillHasToLandInTheSinglesBox() {
            // the near server on the deuce court serves to the far box on -x... whichever box ServeTargetCentre names
            var box = TennisRules.ServeTargetCentre(true, true);
            Assert.True(TennisRules.ServeIsIn(box, true, true));
            var tramline = new Vector3(Mathf.Sign(box.x) * 5f, box.y, box.z);
            Assert.True(TennisDoubles.BounceIsIn(tramline), "in the tramline, so in for a rally ball");
            Assert.False(TennisRules.ServeIsIn(tramline, true, true), "but a serve there is a fault");
        }
        [Test] public void TheFourServeInTurnAWholeGameEach() {
            var m = TennisMatch.New(true, 1, 6); var r = TennisDoubles.Rotation.Start(true);
            var order = new List<string> { Who(r) };
            for (int g = 0; g < 8; g++) { Game(ref m, ref r, g % 3 != 0); order.Add(Who(r)); }
            CollectionAssert.AreEqual(new[] { "A1", "B1", "A2", "B2", "A1", "B1", "A2", "B2", "A1" }, order);
            // within a game the server does not change
            var during = TennisDoubles.Rotation.Start(false); var m2 = TennisMatch.New(false, 1, 6);
            for (int p = 0; p < 3; p++) { m2.AwardPoint(true); Assert.False(during.Follow(m2)); Assert.AreEqual("B1", Who(during)); }
        }
        [Test] public void EachTeamKeepsItsReceivingCourtsForTheSet() {
            var m = TennisMatch.New(true, 1, 6); var r = TennisDoubles.Rotation.Start(true);
            var deuceReceivers = new HashSet<int>(); var adReceivers = new HashSet<int>();
            for (int g = 0; g < 6; g++) {
                for (int p = 0; p < 4; p++) {
                    if (r.ServingTeam == 0) (m.DeuceCourt ? deuceReceivers : adReceivers).Add(r.Receiver(m.DeuceCourt));
                    m.AwardPoint(g % 2 == 0); r.Follow(m);
                }
            }
            CollectionAssert.AreEqual(new[] { 0 }, deuceReceivers.ToArray(), "the far team's deuce-court receiver is always the same player");
            CollectionAssert.AreEqual(new[] { 1 }, adReceivers.ToArray(), "and the other always takes the ad court");
        }
        [Test] public void InATiebreakTheServePassesInTheSameOrderAfterOnePointThenEveryTwo() {
            var m = TennisMatch.New(true, 1, 6); var r = TennisDoubles.Rotation.Start(true);
            // to 6-6, holding serve: twelve games, the order running A1 B1 A2 B2 ...
            for (int g = 0; g < 12; g++) Game(ref m, ref r, r.ServingTeam == 0);
            Assert.True(m.Tiebreak, "6-6: a tiebreak");
            Assert.AreEqual("A1", Who(r), "the next in the order serves the first point");
            var seen = new List<string>();
            for (int p = 0; p < 7; p++) { seen.Add(Who(r)); m.AwardPoint(p % 2 == 0); r.Follow(m); }
            CollectionAssert.AreEqual(new[] { "A1", "B1", "B1", "A2", "A2", "B2", "B2" }, seen);
        }
        [Test] public void TheOrderRunsOnIntoTheNextSet() {
            var m = TennisMatch.New(true, 2, 3); var r = TennisDoubles.Rotation.Start(true);
            for (int g = 0; g < 3; g++) Game(ref m, ref r, true);   // A1, B1, A2 serve; the near team takes the set 3-0
            Assert.AreEqual(1, m.PlayerSets);
            Assert.AreEqual("B2", Who(r), "the fourth player opens the second set");
            Game(ref m, ref r, true);
            Assert.AreEqual("A1", Who(r));
        }
        [Test] public void TheNetPlayerVolleysWhatComesWithinReachAndTheBackPlayerTakesTheRest() {
            var net = new Vector2(1f, -TennisDoubles.NetPlayerDepth);
            // a drive across the net at chest height, straight at the net player
            Vector3 from = new Vector3(1f, 1.1f, 9f);
            var drive = TennisRules.RallyArcVelocity(from, new Vector3(1f, 0, -9f), 20f, 0, .4f);
            Assert.True(TennisDoubles.NetPlayerTakes(from, drive, 0, net, false), "a ball through the net player's reach: a volley");
            Assert.False(TennisDoubles.NetPlayerTakes(from, drive, 0, net, true), "a serve must bounce: the receiver's");
            // the same ball down the far tramline: too wide for the net player
            var wide = TennisRules.RallyArcVelocity(new Vector3(-4f, 1.1f, 9f), new Vector3(-5.2f, 0, -9.5f), 20f, 0, .4f);
            Assert.False(TennisDoubles.NetPlayerTakes(new Vector3(-4f, 1.1f, 9f), wide, 0, new Vector2(3f, -TennisDoubles.NetPlayerDepth), false), "down the line, past the net player");
            // a lob over the net player's head
            var lob = TennisAbilities.LobVelocity(from, new Vector3(1f, 0, -10.5f), TennisFlight.RivalLobApex);
            Assert.False(TennisDoubles.NetPlayerTakes(from, lob, 0, net, false), "a lob over them: the back player's");
            // a short ball that bounces before it reaches them
            var dink = TennisRules.RallyArcVelocity(from, new Vector3(1f, 0, -1.5f), 9f, 0, .18f);
            Assert.False(TennisDoubles.NetPlayerTakes(from, dink, 0, net, false), "it bounces first: the back player's");
        }
        [Test] public void ANetPlayersVolleyMostlyGoesPastTheOtherNetPlayer() {
            // the shares: deep, lob, and the rest back at the net
            Assert.AreEqual(TennisDoubles.VolleyReply.Deep, TennisDoubles.PickVolleyReply(0f));
            Assert.AreEqual(TennisDoubles.VolleyReply.Lob, TennisDoubles.PickVolleyReply(TennisDoubles.DeepVolleyShare + .01f));
            Assert.AreEqual(TennisDoubles.VolleyReply.Duel, TennisDoubles.PickVolleyReply(.99f));
            // struck at the net on the far side (in the near team's frame: coming toward -z), from anywhere across
            int deepOnes = 0;
            foreach (float fromX in new[] { -3f, 0f, 3f })
            foreach (float netX in new[] { -3.3f, -1f, 0f, 1.2f, 3.3f })
            foreach (float roll in new[] { 0f, .5f, 1f }) {
                var from = new Vector3(fromX, 1.1f, 3.6f);
                var net = new Vector2(netX, -TennisDoubles.NetPlayerDepth);
                var reply = TennisDoubles.VolleyReply.Deep;
                var at = TennisDoubles.PastTheNetPlayer(ref reply, from, net, roll);
                var landing = new Vector3(at.x, 0, at.y);
                Assert.True(TennisRules.BounceIsIn(landing), $"lands in ({at})");
                var v = reply == TennisDoubles.VolleyReply.Deep
                    ? TennisRules.RallyArcVelocity(from, landing, TennisDoubles.DeepVolleyPace, 0, TennisFlight.RivalNetClearance)
                    : TennisAbilities.LobVelocity(from, landing, TennisFlight.RivalLobApex);
                Assert.False(TennisDoubles.NetPlayerTakes(from, v, 0, net, false), $"{reply} from x {fromX} past a net player at x {netX}");
                if (reply == TennisDoubles.VolleyReply.Deep) deepOnes++;
                var lobReply = TennisDoubles.VolleyReply.Lob;
                var lobAt = TennisDoubles.PastTheNetPlayer(ref lobReply, from, net, roll);
                Assert.False(TennisDoubles.NetPlayerTakes(from, TennisAbilities.LobVelocity(from, new Vector3(lobAt.x, 0, lobAt.y), TennisFlight.RivalLobApex), 0, net, false), "a lob over them");
            }
            Assert.Greater(deepOnes, 20, "most are driven past, not lobbed");
        }
        [Test] public void EachPartnerKeepsToItsOwnHalfWhereverTheBallIs() {
            for (float ballX = -5.5f; ballX <= 5.5f; ballX += .25f)
            foreach (int h in new[] { -1, 1 }) {
                var net = TennisDoubles.NetPosition(h, ballX); var back = TennisDoubles.BackPosition(h, ballX);
                Assert.GreaterOrEqual(net.x * h, -TennisDoubles.MiddleOverlap, $"net player on its half (ball {ballX})");
                Assert.GreaterOrEqual(back.x * h, -TennisDoubles.MiddleOverlap, $"back player on its half (ball {ballX})");
                // the pair on opposite halves: never both on one side
                var partnerBack = TennisDoubles.BackPosition(-h, ballX);
                Assert.Greater(Mathf.Abs(net.x - partnerBack.x), 1.5f, "the two apart, side by side");
            }
            // they move across together toward the ball
            Assert.Greater(TennisDoubles.BackPosition(1, 4f).x, TennisDoubles.BackPosition(1, -4f).x);
            Assert.Greater(TennisDoubles.NetPosition(-1, 4f).x, TennisDoubles.NetPosition(-1, -4f).x);
        }
        [Test] public void TheBallGoesToWhoeversHalfItComesTo() {
            var net = new Vector2(2.3f, -TennisDoubles.NetPlayerDepth); const int netHalf = 1;   // net player on the right, back player on the left
            Vector3 from = new Vector3(0, 1.1f, 10f);
            // a drive into the back player's half, deep: the back player's, no switch
            var cross = TennisRules.RallyArcVelocity(from, new Vector3(-3f, 0, -9.5f), 20f, 0, .4f);
            Assert.False(TennisDoubles.NetPlayerTakes(from, cross, 0, net, netHalf, false, out bool sw)); Assert.False(sw);
            // a drive at the net player, in its half: a volley
            var atNet = TennisRules.RallyArcVelocity(from, new Vector3(2.6f, 0, -9f), 20f, 0, .4f);
            Assert.True(TennisDoubles.NetPlayerTakes(from, atNet, 0, net, netHalf, false, out sw)); Assert.False(sw);
            // a ball it could reach but well over on its partner's half: left to the partner (no poaching across)
            var partnerBall = TennisRules.RallyArcVelocity(new Vector3(-1f, 1.1f, 10f), new Vector3(-2.2f, 0, -9f), 20f, 0, .4f);
            Assert.False(TennisDoubles.NetPlayerTakes(new Vector3(-1f, 1.1f, 10f), partnerBall, 0, new Vector2(.4f, -TennisDoubles.NetPlayerDepth), netHalf, false, out sw), "on the back player's half");
            // a lob over the net player's head into its half: the back player runs across and they switch
            var lob = TennisAbilities.LobVelocity(from, new Vector3(2.6f, 0, -10.5f), TennisFlight.RivalLobApex);
            Assert.False(TennisDoubles.NetPlayerTakes(from, lob, 0, net, netHalf, false, out sw)); Assert.True(sw, "a lob over the net player: switch");
            // a short ball dropping in front of the net player on its half: the net player's
            var dink = TennisRules.RallyArcVelocity(new Vector3(1f, 1.1f, 6f), new Vector3(2.4f, 0, -2.2f), 9f, 0, .18f);
            Assert.True(TennisDoubles.NetPlayerTakes(new Vector3(1f, 1.1f, 6f), dink, 0, net, netHalf, false, out sw), "short on its half");
            // a serve is the receiver's
            Assert.False(TennisDoubles.NetPlayerTakes(from, atNet, 0, net, netHalf, true, out sw));
        }
        [Test] public void PartnersStartOnTheOtherHalfFromTheServerAndTheReceiver() {
            foreach (bool deuce in new[] { true, false }) {
                float server = TennisRules.ServerStanceX(true, deuce);
                var partner = TennisDoubles.PartnerStart(true, deuce);
                Assert.Less(server * partner.x, 0, "the server's partner at the net on the other half");
                Assert.AreEqual(-TennisDoubles.NetPlayerDepth, partner.y, 1e-4);
                float receiver = TennisRules.ReceiverStanceX(false, deuce);
                var receiving = TennisDoubles.PartnerStart(false, deuce);
                Assert.Less(receiver * receiving.x, 0, "the receiver's partner on the other half");
                Assert.AreEqual(-TennisDoubles.ServiceLineDepth, receiving.y, 1e-4, "on the service line until the serve is in");
            }
        }
    
        // 12-03 (Adnan: "did we adjust the out lines properly for doubles"): the shots play to the doubles sideline too, not only the calls
        [Test] public void ASideShotUsesTheTramlinesAndARiskyOneStillGoesOutPastTheDoublesLine() {
            float d = TennisDoubles.HalfWidth, s = TennisRules.CourtHalfWidth;
            // a clean side lane: in singles inside the singles line; in doubles out in the tramline, and in
            var single = TennisRules.SwingPlacement(1, 1, 0, 0, .6f);
            var doubles = TennisRules.SwingPlacement(1, 1, 0, 0, .6f, d);
            Assert.LessOrEqual(Mathf.Abs(single.x), s);
            Assert.Greater(Mathf.Abs(doubles.x), s, "the doubles angle reaches the tramline");
            Assert.True(TennisDoubles.BounceIsIn(doubles));
            // a full-power side swing timed badly: out past whichever sideline the match plays to
            var wildSingle = TennisRules.SwingPlacement(1, .2f, 0, 0, 1);
            var wildDoubles = TennisRules.SwingPlacement(1, .2f, 0, 0, 1, d);
            Assert.False(TennisRules.BounceIsIn(wildSingle), "singles: wide");
            Assert.False(TennisDoubles.BounceIsIn(wildDoubles), "doubles: wide of the tramlines as well, not a gift into them");
            Assert.AreEqual(Mathf.Abs(wildSingle.x) * d / s, Mathf.Abs(wildDoubles.x), 1e-3f, "the singles placement stretched to the doubles court");
            // the same swing timed well stays in, in both
            Assert.True(TennisRules.BounceIsIn(TennisRules.SwingPlacement(1, 1, 0, 0, 1)));
            Assert.True(TennisDoubles.BounceIsIn(TennisRules.SwingPlacement(1, 1, 0, 0, 1, d)));
            // straight down the middle is the same either way
            Assert.AreEqual(TennisRules.SwingPlacement(0, .8f, 0, 0, .7f).x, TennisRules.SwingPlacement(0, .8f, 0, 0, .7f, d).x, 1e-4);
        }
        [Test] public void TheCpusWideMissIsStillOutInDoubles() {
            // TennisOpponent's "sprays it wide" lands 4.45-5.2 m across: out in singles, but inside the doubles sideline
            for (float x = 4.45f; x <= 5.2f; x += .05f)
                foreach (float side in new[] { -1f, 1f }) {
                    var miss = new Vector3(side * x, TennisRules.BallRadius, -8);
                    Assert.False(TennisRules.BounceIsIn(miss));
                    Assert.False(TennisDoubles.BounceIsIn(TennisDoubles.WidenMiss(miss)), $"wide at {side * x:0.00}");
                }
            // a miss that is not wide (long, netted) is left alone
            var longBall = new Vector3(1, TennisRules.BallRadius, -13);
            Assert.AreEqual(longBall, TennisDoubles.WidenMiss(longBall));
        }
    }
}
