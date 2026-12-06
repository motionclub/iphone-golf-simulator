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

        // ------------------------------------------------------------------ 12-04: either partner may hit
        // (Adnan: "both characters should go after the ball if possible and be able to swing at it, if its directed towards one
        // character and the other goes for it the one in the back can't swing")

        static readonly float Rest = TennisFlight.Restitution;
        /// A rally drive down the court: knee-to-waist high past a net player, a bounce, and up again to a back player.
        static readonly Vector3 DriveFrom = new(.4f, 1.3f, 2f), DriveVelocity = new(0, 1.2f, -15f);
        /// The ball flown on for `seconds` (bounces counted).
        static void Fly(ref Vector3 p, ref Vector3 v, ref int bounces, float seconds) {
            float spin = 0;
            for (float t = 0; t < seconds; t += 1f / 240) {
                TennisBall.Integrate(ref p, ref v, spin, 1f / 240, 0);
                if (p.y < TennisRules.BallRadius && v.y < 0) { p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, Rest); bounces++; }
            }
        }
        static bool Reaches(Vector3 ball, Vector3 v, int bounces, Vector3 player, out float when) =>
            TennisDoubles.SwingReaches(ball, v, 0, Rest, bounces, player, new Vector2(player.x, player.z), 0, out when);
        /// The drive, and the two partners standing .8 m beside where it passes each of their hitting lines.
        static void DriveAndPartners(out Vector3 net, out Vector3 back, out float toNet, out float toBack) {
            toNet = TennisDoubles.TimeToDepth(DriveFrom, DriveVelocity, 0, -TennisDoubles.NetPlayerDepth + .65f, out Vector3 atNet, out bool bouncedByNet);
            toBack = TennisDoubles.TimeToDepth(DriveFrom, DriveVelocity, 0, TennisRules.BaselineZ + .65f, out Vector3 atBack, out bool bouncedByBack);
            Assert.False(bouncedByNet, "(the drive reaches the net player on the fly)"); Assert.True(bouncedByBack, "(and the back player after its bounce)");
            Assert.That(atNet.y, Is.InRange(.5f, 1.9f), "(a volley's height at the net player)"); Assert.That(atBack.y, Is.InRange(.4f, 1.9f), "(a groundstroke's height at the back player)");
            net = new Vector3(atNet.x + .8f, .035f, -TennisDoubles.NetPlayerDepth);
            back = new Vector3(atBack.x + .8f, .035f, TennisRules.BaselineZ);
        }

        [Test] public void EitherPartnerWhoseRacketReachesTheBallCanHitIt() {
            DriveAndPartners(out Vector3 net, out Vector3 back, out float toNet, out float toBack);
            // a swing as the ball comes to the net player: theirs reaches it, the back player's does not (the ball is not there yet)
            Vector3 p = DriveFrom, v = DriveVelocity; int bounces = 0;
            Fly(ref p, ref v, ref bounces, toNet - .2f);
            bool netReaches = Reaches(p, v, bounces, net, out float netWhen), backReaches = Reaches(p, v, bounces, back, out float backWhen);
            Assert.True(netReaches, "the net player's racket reaches a ball passing .8 m beside them"); Assert.Less(netWhen, .3f);
            Assert.False(backReaches, "the back player's swing would be over before the ball got there");
            // the ball was going to the back player (they are live): the swing is still the net partner's, who can reach it
            Assert.True(TennisDoubles.PartnerTakes(backReaches, backWhen, netReaches, netWhen, false), "the other partner hits a ball that was going to their teammate");
            // and when it was going to the net player, it simply stays theirs
            Assert.False(TennisDoubles.PartnerTakes(netReaches, netWhen, backReaches, backWhen, false));

            // nobody swung as it passed the net player; a swing as it reaches the back player (the note: "the one in the back can't swing")
            p = DriveFrom; v = DriveVelocity; bounces = 0;
            Fly(ref p, ref v, ref bounces, toBack - .2f);
            netReaches = Reaches(p, v, bounces, net, out netWhen); backReaches = Reaches(p, v, bounces, back, out backWhen);
            Assert.False(netReaches, "it is past the net player"); Assert.True(backReaches, "the back player's racket reaches it");
            Assert.True(TennisDoubles.PartnerTakes(netReaches, netWhen, backReaches, backWhen, false), "the back player hits the ball that was going to the net player");
            Assert.True(TennisDoubles.PassedTo(p.z, net.z, back.z), "and it is theirs to play as soon as it is past the net player");
            Assert.False(TennisDoubles.PassedTo(p.z, back.z, net.z), "(never handed back the other way)");
        }

        [Test] public void APartnerOutOfReachCannotHit() {
            DriveAndPartners(out Vector3 net, out Vector3 back, out float toNet, out float toBack);
            Vector3 p = DriveFrom, v = DriveVelocity; int bounces = 0;
            Fly(ref p, ref v, ref bounces, toNet - .2f);
            // too far to the side: the single player's own reach (TennisRules.ContactReach), no more
            Assert.False(Reaches(p, v, bounces, net + Vector3.right * 3.4f, out _), "4 m from the ball's path");
            Assert.True(Reaches(p, v, bounces, net + Vector3.right * .6f, out _), "(1.4 m is in reach, as it is for a single player)");
            // too early: the ball is still most of a second away
            Assert.False(Reaches(DriveFrom, DriveVelocity, 0, back, out _), "a swing long before the ball arrives");
            // already past them
            Vector3 past = p, pastV = v; int pastBounces = bounces; Fly(ref past, ref pastV, ref pastBounces, .2f + .12f);
            Assert.Less(past.z, net.z - TennisDoubles.PastPlayer); Assert.False(Reaches(past, pastV, pastBounces, net, out _), "the ball is behind them");
            // over their head: higher than even an overhead reaches
            Assert.False(Reaches(new Vector3(.2f, 3.6f, -2.6f), new Vector3(0, .6f, -9f), 0, new Vector3(.4f, .035f, -4.2f), out _), "a lob passing 3.5 m up");
            // dead: its second bounce comes before it gets to them
            Vector3 low = new(0, .5f, -7f), lowV = new(0, -3f, -6f); var deep = new Vector3(0, .035f, TennisRules.BaselineZ);
            Assert.True(Reaches(low, lowV, 0, deep, out _), "(after its first bounce it is playable)");
            Assert.False(Reaches(low, lowV, 1, deep, out _), "after its second it is not");
            // neither in reach: nobody takes it over (the live one's swing is a plain miss)
            Assert.False(TennisDoubles.PartnerTakes(false, -1, false, -1, true)); Assert.False(TennisDoubles.PartnerTakes(false, -1, false, -1, false));
            // and a partner who cannot reach never takes it from one who can
            Assert.False(TennisDoubles.PartnerTakes(true, .2f, false, -1, true));
        }

        [Test] public void OneBallIsHitOnceByATeam() {
            // one swing is for exactly one of the two, whichever of them the ball was going to
            foreach (float a in new[] { .05f, .2f, .35f, .5f }) foreach (float b in new[] { .05f, .2f, .35f, .5f })
                foreach (bool aReaches in new[] { false, true }) foreach (bool bReaches in new[] { false, true }) foreach (bool ownIsB in new[] { false, true }) {
                    if (!aReaches && !bReaches) continue;
                    // A live and B its partner, then the same two with B live: the same one must come out
                    bool bTakesFromA = TennisDoubles.PartnerTakes(aReaches, a, bReaches, b, ownIsB);
                    bool aTakesFromB = TennisDoubles.PartnerTakes(bReaches, b, aReaches, a, !ownIsB);
                    Assert.AreNotEqual(bTakesFromA, aTakesFromB, $"one hitter (A {aReaches}@{a}, B {bReaches}@{b}, own is {(ownIsB ? "B" : "A")})");
                    bool hitterIsB = bTakesFromA;
                    Assert.True(hitterIsB ? bReaches : aReaches, "and the hitter is one who reaches the ball");
                }
            // a ball is handed on at most one way, and only once it is past the first of them
            for (float z = 2; z > -14; z -= .25f) {
                bool toBack = TennisDoubles.PassedTo(z, -4.2f, -11.2f), toNet = TennisDoubles.PassedTo(z, -11.2f, -4.2f);
                Assert.False(toNet, "never from the back player forward"); if (z >= -4.2f - TennisDoubles.PastPlayer) Assert.False(toBack, "not before it is past the net player");
                if (z < -11.2f - TennisDoubles.PastPlayer) Assert.False(toBack, "nor once it is past both");
            }
            // two phones, two partners, the same ball struck on each before either heard of the other's shot: exactly one shot stands,
            // the same on every phone (the first off the strings; at the same instant the lower seat's)
            foreach (double t1 in new[] { 10.0, 10.04, 10.2 }) foreach (double t2 in new[] { 10.0, 10.04, 10.2 })
                foreach (int s1 in new[] { 0, 2 }) { int s2 = 2 - s1;
                    bool first = TennisDoubles.HitStands(t1, s1, t2, s2), second = TennisDoubles.HitStands(t2, s2, t1, s1);
                    Assert.AreNotEqual(first, second, $"one of the two stands ({t1} seat {s1} v {t2} seat {s2})");
                    if (t1 < t2 - .001) Assert.True(first, "the earlier one"); if (t1 == t2) Assert.AreEqual(s1 < s2, first, "the same instant: the lower seat");
                }
        }

        [Test] public void YourOwnHeroWinsATieWithYourPartner() {
            // both rackets would meet the ball at the same moment (within TieWindow): the ball is the person's own hero's
            Assert.False(TennisDoubles.PartnerTakes(true, .20f, true, .15f, false), "your hero is live, your partner a touch nearer: still yours");
            Assert.False(TennisDoubles.PartnerTakes(true, .20f, true, .20f, false));
            Assert.True(TennisDoubles.PartnerTakes(true, .20f, true, .25f, true), "your partner is live, you a touch later: yours all the same");
            Assert.True(TennisDoubles.PartnerTakes(true, .20f, true, .20f, true));
            // clearly first to the ball has it, whoever they are (the net player's volley before the back player's groundstroke)
            Assert.True(TennisDoubles.PartnerTakes(true, .45f, true, .10f, false), "the partner is there a third of a second sooner");
            Assert.False(TennisDoubles.PartnerTakes(true, .10f, true, .45f, true), "you would only get there much later: the one already at the ball plays it");
            // side by side on the baseline with the ball between them: the real thing, flown
            Vector3 p = new(0, 1.0f, -7.5f), v = new(0, -1.5f, -9f);
            var you = new Vector3(-.9f, .035f, TennisRules.BaselineZ); var partner = new Vector3(.9f, .035f, TennisRules.BaselineZ);
            Assert.True(Reaches(p, v, 0, you, out float yourWhen)); Assert.True(Reaches(p, v, 0, partner, out float theirWhen));
            Assert.LessOrEqual(Mathf.Abs(yourWhen - theirWhen), TennisDoubles.TieWindow, "(a tie)");
            Assert.False(TennisDoubles.PartnerTakes(true, yourWhen, true, theirWhen, false), "you are live: you hit it");
            Assert.True(TennisDoubles.PartnerTakes(true, theirWhen, true, yourWhen, true), "your partner is live: you hit it");
        }

        [Test] public void ThePartnerGoesForABallItCanReachWithoutCrowdingTheOther() {
            DriveAndPartners(out Vector3 net, out Vector3 back, out float toNet, out float toBack);
            TennisDoubles.TimeToDepth(DriveFrom, DriveVelocity, 0, TennisRules.BaselineZ + .65f, out Vector3 atBack, out _);
            var liveGoal = new Vector2(net.x, net.z);   // (the live one is the net player, up at the net)
            // the back partner, on the right half, a couple of metres from where the ball will come through: it goes to stand beside it
            var partner = new Vector2(atBack.x + 2.4f, TennisRules.BaselineZ);
            Assert.True(TennisDoubles.CoverSpot(DriveFrom, DriveVelocity, 0, partner, 1, liveGoal, TennisRules.RunSpeed * .85f, out Vector2 spot), "it goes for it");
            Assert.AreEqual(.65f, Mathf.Abs(spot.x - atBack.x), .01f, "beside the ball, a racket's length from it"); Assert.AreEqual(partner.y, spot.y, 1e-4f, "at its own depth");
            Assert.AreEqual(TennisDoubles.InHalf(1, spot.x), spot.x, 1e-4f, "inside its own half");
            // a ball deep on the other half is not its ball to drift to (it takes it only once it is past the other: PassedTo)
            Vector3 wide = DriveFrom + Vector3.left * 3.5f;
            Assert.False(TennisDoubles.CoverSpot(wide, DriveVelocity, 0, partner, 1, liveGoal, TennisRules.RunSpeed * .85f, out _), "the other half's ball");
            // where the live one is already heading: it keeps out of the way (never into the human)
            Assert.False(TennisDoubles.CoverSpot(DriveFrom, DriveVelocity, 0, partner, 1, new Vector2(atBack.x + .5f, partner.y + .3f), TennisRules.RunSpeed * .85f, out _), "the live one has it");
            // too far to get to, too high to play, or going the other way: it keeps its place
            Assert.False(TennisDoubles.CoverSpot(DriveFrom, DriveVelocity, 0, new Vector2(atBack.x + 9f, TennisRules.BaselineZ), 1, liveGoal, 1f, out _), "out of range");
            Assert.False(TennisDoubles.CoverSpot(new Vector3(.2f, 3.6f, -2.6f), new Vector3(0, .6f, -9f), 0, new Vector2(.6f, -4.2f), 1, new Vector2(-3, -11), 5f, out _), "a lob over it");
            Assert.False(TennisDoubles.CoverSpot(DriveFrom, -DriveVelocity, 0, partner, 1, liveGoal, 5f, out _), "a ball going away");
        }

        // ------------------------------------------------------------------ 12-04: the doubles court view
        // (Adnan: "tennis doubles needs a new camera angle, it is a close 3rd person on the character in the back when playing")

        static readonly (string name, Vector3 a, Vector3 b, Vector3 ball)[] CameraMoments = {
            ("a serve", new Vector3(2.3f, 0, -TennisRules.ServeDepth), new Vector3(-2.3f, 0, -4.2f), new Vector3(2.3f, 1.2f, -12.3f)),
            ("a rally, the partners split wide", new Vector3(-3.4f, 0, -11.2f), new Vector3(3.0f, 0, -4.2f), new Vector3(0, 2.7f, 1.5f)),
            ("a lob at its top", new Vector3(2.6f, 0, -11.2f), new Vector3(-2.3f, 0, -4.2f), new Vector3(-1.2f, TennisFlight.RivalLobApex, 1f)),
            ("a 7 m lob coming down", new Vector3(2.6f, 0, -11.2f), new Vector3(-2.3f, 0, -4.2f), new Vector3(-1.3f, 7f, -2f)),
            ("both at the net", new Vector3(-2.4f, 0, -3.6f), new Vector3(2.4f, 0, -4.2f), new Vector3(1, 1.2f, 4f)),
            ("far apart and deep", new Vector3(5.6f, 0, -14.2f), new Vector3(-5.2f, 0, -3f), new Vector3(4, 2.2f, -6f)),
            ("between points (the ball parked away)", new Vector3(2.3f, 0, -11.2f), new Vector3(-2.3f, 0, -4.2f), new Vector3(0, -5f, 0)),
        };

        [Test] public void EveryDoublesCameraKeepsBothPartnersTheBallAndTheFarCourtInThePicture() {
            var go = new GameObject("doubles camera test"); var cam = go.AddComponent<Camera>();
            try {
                for (int version = 1; version <= 3; version++) foreach (float aspect in new[] { 16f / 9, 4f / 3, 19.5f / 9, 8f / 9 }) foreach (var (name, a, b, ball) in CameraMoments) {
                    var view = TennisDoublesCamera.Views[version];
                    TennisDoublesCamera.Frame(view, a, b, ball, aspect, out Vector3 position, out Vector3 look, out float fov);
                    string where = $"{view.Name}: {name}, {aspect:0.00}:1";
                    cam.transform.position = position; cam.transform.LookAt(look); cam.fieldOfView = fov; cam.aspect = aspect;
                    void Inside(Vector3 w, string what, float edge = .02f) {
                        var v = cam.WorldToViewportPoint(w);
                        Assert.Greater(v.z, 0, $"{what} in front of the lens ({where})");
                        Assert.That(v.x, Is.InRange(edge, 1 - edge), $"{what} across the picture ({where})"); Assert.That(v.y, Is.InRange(edge, 1 - edge), $"{what} up the picture ({where})");
                    }
                    foreach (var p in new[] { a, b }) {
                        Inside(p, "a partner's feet"); Inside(p + Vector3.up * 1.9f, "a partner's head");
                        Inside(p + new Vector3(-.9f, 1, 0), "a partner's reach"); Inside(p + new Vector3(.9f, 1, 0), "a partner's reach");
                        // room under the feet for the timing bar / the toss meter: not on the bottom edge
                        Assert.Greater(cam.WorldToViewportPoint(p).y, .08f, $"room under a partner's feet ({where})");
                        // nobody is a close-up (the shipped chase view had the back player a third of the picture high)
                        float tall = cam.WorldToViewportPoint(p + Vector3.up * 1.8f).y - cam.WorldToViewportPoint(p).y;
                        Assert.Less(tall, .27f, $"a partner is not a close-up ({where})");
                    }
                    if (ball.y >= 0) { Inside(ball, "the ball"); Inside(new Vector3(ball.x, 0, ball.z), "the ball's shadow"); }
                    Inside(new Vector3(-TennisDoubles.HalfWidth, 0, TennisRules.CourtHalfLength), "the far left corner"); Inside(new Vector3(TennisDoubles.HalfWidth, 0, TennisRules.CourtHalfLength), "the far right corner");
                    Inside(new Vector3(0, 1.07f, 0), "the net");
                    // the high-middle view shows the whole court on a whole TV, its near corners too
                    if (view.NearCorners && aspect >= TennisDoublesCamera.WideAspect) { Inside(new Vector3(-TennisDoubles.HalfWidth, 0, -TennisRules.CourtHalfLength), "the near left corner"); Inside(new Vector3(TennisDoubles.HalfWidth, 0, -TennisRules.CourtHalfLength), "the near right corner"); }
                    // behind the whole team and the court, above their heads: it cannot cut through a player or the net
                    float nearest = Mathf.Min(Mathf.Min(a.z, b.z), -TennisRules.CourtHalfLength);
                    Assert.LessOrEqual(position.z, nearest - view.Back + .01f, $"behind the back player ({where})");
                    Assert.GreaterOrEqual(position.y, view.Height - .01f, $"above head height ({where})"); Assert.LessOrEqual(position.y, view.MaxHeight + .01f);
                    Assert.GreaterOrEqual(position.z, nearest - view.MaxBack - .01f, $"no further back than MaxBack ({where})");
                    Assert.LessOrEqual(Mathf.Abs(position.x), view.MaxDrift, $"near the middle ({where})");
                    Assert.That(fov, Is.InRange(view.WideFov - .01f, TennisDoublesCamera.MaxFov + .01f));
                    // the partner nearer the net never stands in front of the far baseline: the sightline to it passes over their head
                    Vector3 netPartner = a.z > b.z ? a : b; float t = (netPartner.z - position.z) / (TennisRules.CourtHalfLength - position.z);
                    if (position.y < view.MaxHeight - .01f) Assert.Greater(Mathf.Lerp(position.y, 0, t), 2.0f, $"it sees the far baseline over the net partner ({where})");
                }
            } finally { Object.DestroyImmediate(go); }
        }

        [Test] public void TheThreeDoublesCamerasAreAMiddleGroundBetweenTheHighCourtViewAndTheCloseChaseView() {
            // the shipped doubles view: singles' chase camera on the back player (5.6 m behind them, 3.3 m up); the first court view
            // (12-04) stood 6.2 m up, 8 m behind the baseline
            var back = new Vector3(2.6f, 0, -11.2f); var net = new Vector3(-2.3f, 0, -4.2f); var ball = new Vector3(0, 1.4f, 3f);
            TennisShoulderCamera.Frame(back, false, ball, false, 16f / 9, out Vector3 chase, out _, out _);
            float lastHeight = 6.2f, firstZ = -TennisRules.CourtHalfLength - 8f;
            for (int version = 1; version <= 3; version++) {
                var view = TennisDoublesCamera.Views[version];
                TennisDoublesCamera.Frame(view, back, net, ball, 16f / 9, out Vector3 court, out _, out _);
                Assert.Less(court.y, lastHeight - .3f, $"{view.Name}: lower than the one before"); Assert.Greater(court.z, firstZ + .2f, $"{view.Name}: nearer than the first court view");
                // (12-05: Adnan picked the middle one and had it moved forward, to 6.3 m behind the back player, so it now stands nearer
                // than the low-middle one; each is still lower than the one before)
                if (version == 2) Assert.AreEqual(Mathf.Min(back.z, -TennisRules.CourtHalfLength) - 6.3f, court.z, .01f, "the middle view stands 6.3 m behind the back player (or the baseline)");
                Assert.Greater(court.y, chase.y + .7f, $"{view.Name}: still higher than the close view"); Assert.Less(court.z, chase.z - .4f, $"{view.Name}: still further back than the close view");
                Assert.Less(Mathf.Abs(court.x), Mathf.Abs(chase.x), $"{view.Name}: centred on the team, not on one shoulder");
                lastHeight = court.y;
                // the ball crossing the court and a partner running across: the view slides, it does not jump (the game eases it further)
                Vector3 last = court; float lastFov = 0;
                for (float x = -5; x <= 5; x += .1f) {
                    TennisDoublesCamera.Frame(view, new Vector3(x * .6f, 0, -11.2f), net, new Vector3(x, 1.4f, 3f - x * .4f), 16f / 9, out Vector3 position, out _, out float fov);
                    if (x > -5) { Assert.Less(Vector3.Distance(position, last), 1.3f, $"{view.Name}: no jump at x={x:0.0}"); Assert.LessOrEqual(Mathf.Abs(fov - lastFov), 4.01f); }
                    last = position; lastFov = fov;
                }
            }
            // the switch: 0 is the shipped close view, 1-3 these, the middle one by default
            Assert.AreEqual(2, TennisDoublesCamera.DefaultVersion); Assert.That(TennisDoublesCamera.Version, Is.InRange(0, 3));
        }
    }
}
