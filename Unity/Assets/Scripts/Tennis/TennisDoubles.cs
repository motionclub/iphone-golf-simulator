using UnityEngine;

namespace GolfArcade.Tennis
{
    /// 12-02 (Adnan: "for tennis create a doubles set up, where we use doubles rules, lines, etc."): the rules of doubles, pure (no
    /// Unity objects, no time, no randomness) so EditMode tests can play them out. Scoring is singles scoring by team (TennisMatch: the
    /// "player" side is the near team); what doubles adds is here:
    ///   lines     a rally ball may land in the tramlines (the court is 10.97 m wide, not 8.23 m); a serve must still land in the
    ///             singles service box, diagonally across (TennisRules.ServeIsIn is unchanged).
    ///   serving   the four players serve in turn, a whole game each, alternating teams: A1, B1, A2, B2, A1 ... In a tiebreak the serve
    ///             passes in the same order (after the first point, then every two). The order runs on through the sets.
    ///   receiving each team's two players keep one court each for the whole set: one always receives in the deuce (right) court, the
    ///             other in the ad (left) court.
    ///   formation one up, one back (the Wii Sports doubles court): the server and the receiver play from the baseline, their partners
    ///             at the net (the receiver's partner on the service line until the serve is in). Whichever player the incoming ball
    ///             comes to takes it: the net player volleys what passes within reach before the bounce, the back player the rest.
    public static class TennisDoubles
    {
        /// Half the doubles court's width: the tramlines' outer edge (10.97 m across).
        public const float HalfWidth = 5.485f;
        /// Where the net player stands (metres from the net), the receiver's partner before the serve, and how far either stands
        /// across from the middle.
        public const float NetPlayerDepth = 4.2f, ServiceLineDepth = 6.2f, NetPlayerAcross = 2.3f;
        /// How far the net player can get to a ball passing by before it bounces: a lunge on top of a step (the back player has
        /// the bounce to wait for and the whole court to run).
        public const float VolleyReach = 2.1f, VolleyLow = .45f, VolleyHigh = 2.7f;

        /// A rally ball's bounce: in if it lands on the doubles court, lines included.
        public static bool BounceIsIn(Vector3 landing) =>
            Mathf.Abs(landing.x) <= HalfWidth && Mathf.Abs(landing.z) <= TennisRules.CourtHalfLength;

        /// A miss meant to go wide of the singles sideline (the CPU's "sprays it wide", TennisOpponent) moved out by the tramline's
        /// width, so it is wide of the doubles sideline too and still out. Anything else is left where it is.
        public static Vector3 WidenMiss(Vector3 landing)
        {
            if (Mathf.Abs(landing.x) > TennisRules.CourtHalfWidth) landing.x += Mathf.Sign(landing.x) * (HalfWidth - TennisRules.CourtHalfWidth);
            return landing;
        }

        /// Who serves and who receives, and the order they keep. Team 0 is the near team (TennisMatch's "player"), team 1 the far
        /// one; each team's players are slot 0 and slot 1.
        [System.Serializable]
        public struct Rotation
        {
            /// The slot that serves the next time each team takes the serve.
            public int NextNear, NextFar;
            /// The serving team and the slot serving now.
            public int ServingTeam, ServingSlot;
            /// The slot of each team that receives in the deuce court (the other takes the ad court).
            public int NearDeuceReceiver, FarDeuceReceiver;

            /// The first server: slot `firstSlot` of the team that serves first.
            public static Rotation Start(bool nearServesFirst, int firstSlot = 0)
            {
                var r = new Rotation { NearDeuceReceiver = 0, FarDeuceReceiver = 0, NextNear = 0, NextFar = 0 };
                r.ServingTeam = nearServesFirst ? 0 : 1; r.ServingSlot = firstSlot;
                if (nearServesFirst) r.NextNear = 1 - firstSlot; else r.NextFar = 1 - firstSlot;
                return r;
            }

            /// Sets finished when the serve last changed hands (a new set always brings a new server).
            public int SetsPlayed;

            /// Call after every point with the match as it now stands: when the serve has changed hands (a game ended, a tiebreak
            /// passed it, or a new set began), the next player in the order takes it. True when the server changed.
            public bool Follow(TennisMatch match)
            {
                int team = match.PlayerServes ? 0 : 1;
                int sets = match.PlayerSets + match.OpponentSets;
                bool newSet = sets != SetsPlayed; SetsPlayed = sets;
                if (team == ServingTeam && !newSet) return false;
                ServingTeam = team;
                if (team == 0) { ServingSlot = NextNear; NextNear = 1 - NextNear; }
                else { ServingSlot = NextFar; NextFar = 1 - NextFar; }
                return true;
            }

            /// The slot that serves now, for a team (-1: that team is receiving).
            public int Server(int team) => team == ServingTeam ? ServingSlot : -1;
            /// The slot that receives this point: the receiving team's deuce-court player on the deuce court, the other on the ad.
            public int Receiver(bool deuceCourt)
            {
                int deuce = ServingTeam == 0 ? FarDeuceReceiver : NearDeuceReceiver;
                return deuceCourt ? deuce : 1 - deuce;
            }
        }

        /// Where each player of a team stands as the point starts, in that team's own frame (x across, z from the net, negative
        /// toward its own baseline: the near team's frame; the far team mirrors it). The server and the receiver stand where
        /// singles puts them; their partners take the other half, at the net (the server's) or on the service line (the receiver's).
        public static Vector2 PartnerStart(bool servingTeam, bool deuceCourt)
        {
            // the server stands right of the centre mark on the deuce court (TennisRules.ServerStanceX), the receiver diagonally across;
            // in the near team's frame both are on +x for the deuce court, so the partner takes -x
            float side = deuceCourt ? -1 : 1;
            return new Vector2(side * NetPlayerAcross, -(servingTeam ? NetPlayerDepth : ServiceLineDepth));
        }

        /// Each partner's half, in its team's frame: +1 the right (+x) half, -1 the left. A player may stray this far over the middle.
        public const float MiddleOverlap = .5f;
        /// The strip down the middle (either side of the centre line) where the net player's volley comes before the back player's
        /// groundstroke.
        public const float MiddleBand = 1.0f;
        /// Keeps an x inside a half (and the overlap across the middle).
        public static float InHalf(int half, float x) =>
            half > 0 ? Mathf.Clamp(x, -MiddleOverlap, HalfWidth - .6f) : Mathf.Clamp(x, -(HalfWidth - .6f), MiddleOverlap);
        /// Whether an x lies in a half (with the middle band counting for both).
        public static bool OnHalf(int half, float x) => x * half >= -MiddleBand;

        /// Where the net player keeps itself during the rally, in its team's frame: at the net in the middle of its half, drawn a little
        /// toward the ball's side (the pair moves across together).
        public static Vector2 NetPosition(int half, float ballX) =>
            new Vector2(InHalf(half, half * NetPlayerAcross + ballX * .3f), -NetPlayerDepth);
        /// Where the back player keeps itself between shots: on the baseline in the middle of its half, drawn toward the ball's side.
        public static Vector2 BackPosition(int half, float ballX) =>
            new Vector2(InHalf(half, half * 2.6f + ballX * .3f), TennisRules.BaselineZ);

        /// Who of a team takes an incoming ball (team frame, the ball moving toward -z), with each partner keeping its half:
        ///   - the net player, if it can volley the ball before the bounce where it passes in its half or the middle;
        ///   - the net player, if the ball drops short (in front of the service line) in its half;
        ///   - otherwise the back player; and when that ball is deep in the net player's half (over or past it), the back player runs
        ///     across for it and the two switch halves (`switchHalves`).
        /// A serve is always the receiver's.
        public static bool NetPlayerTakes(Vector3 ball, Vector3 velocity, float spin, Vector2 netPlayer, int netHalf, bool serve, out bool switchHalves)
        {
            switchHalves = false;
            if (serve) return false;
            if (NetPlayerTakes(ball, velocity, spin, netPlayer, false))
            {
                TimeToDepth(ball, velocity, spin, netPlayer.y, out Vector3 passing, out _);
                if (OnHalf(netHalf, passing.x)) return true;
            }
            if (!Bounce(ball, velocity, spin, out Vector3 bounce)) return false;
            if (bounce.z > -TennisRules.ServiceLine && bounce.z < 0 && OnHalf(netHalf, bounce.x)) return true;
            switchHalves = bounce.x * netHalf > MiddleBand;
            return false;
        }

        /// Where the ball first bounces (false: it never comes down within three seconds).
        public static bool Bounce(Vector3 ball, Vector3 velocity, float spin, out Vector3 at)
        {
            const float dt = 1f / 240;
            Vector3 p = ball, v = velocity;
            for (float t = 0; t < 3; t += dt)
            {
                TennisBall.Integrate(ref p, ref v, spin, dt, 0);
                if (p.y < TennisRules.BallRadius && v.y < 0) { at = new Vector3(p.x, 0, p.z); return true; }
            }
            at = p; return false;
        }

        /// Which of a team's two players takes an incoming ball (in the team's frame: the ball moving toward -z). The net player
        /// volleys it if the ball passes it at a playable height, within reach, before it bounces; otherwise the back player has it.
        /// A serve is always the receiver's (it must bounce), and a ball already past the net player is the back player's.
        public static bool NetPlayerTakes(Vector3 ball, Vector3 velocity, float spin, Vector2 netPlayer, bool serve)
        {
            if (serve || velocity.z > -.5f || ball.z < netPlayer.y) return false;
            // the moment the ball comes level with the net player, and whether it has bounced by then
            float until = TimeToDepth(ball, velocity, spin, netPlayer.y, out Vector3 there, out bool bounced);
            if (until < 0 || bounced) return false;
            if (there.y < VolleyLow || there.y > VolleyHigh) return false;
            float runIn = TennisRules.Coverable(Mathf.Max(0, until - TennisRules.ReactionTime), TennisRules.RunSpeed);
            return Mathf.Abs(there.x - netPlayer.x) <= VolleyReach + runIn * .6f;
        }

        /// What a net player does with a volley it takes. Two net players volleying straight back at each other turned every rally into
        /// a flurry a swing every half second (12-02 run: 3 hits in 4 were volleys, 0.45 s apart), so the CPU's net player mostly
        /// finishes the exchange the doubles way: a volley punched deep past the other net player, or a lob over its head. The rest
        /// come back at the net.
        public enum VolleyReply { Duel, Deep, Lob }
        public const float DeepVolleyShare = .45f, LobVolleyShare = .2f;
        /// A Deep volley is punched, not driven (m/s): about a second to its bounce, so the back player has time to run to it (at a
        /// drive's pace it won every point outright — 12-02 run: 0-3).
        public const float DeepVolleyPace = 14f;
        public static VolleyReply PickVolleyReply(float roll) =>
            roll < DeepVolleyShare ? VolleyReply.Deep : roll < DeepVolleyShare + LobVolleyShare ? VolleyReply.Lob : VolleyReply.Duel;
        /// Where a Deep or Lob reply lands (the receiving team's frame: the ball struck at `from`, coming toward -z, its net player at
        /// `netPlayer`): deep in the court, a Deep one on the half away from the net player (down the gap to the back player), a Lob
        /// one behind the net player's head. A Deep volley the net player could still reach (it stands in the middle) becomes a lob.
        public static Vector2 PastTheNetPlayer(ref VolleyReply reply, Vector3 from, Vector2 netPlayer, float roll)
        {
            float depth = -Mathf.Lerp(9.4f, 10.6f, roll);
            if (reply == VolleyReply.Deep)
            {
                float side = netPlayer.x >= 0 ? -1 : 1;
                var deep = new Vector2(side * Mathf.Lerp(3.0f, 3.8f, roll), depth);
                var drive = TennisRules.RallyArcVelocity(from, new Vector3(deep.x, 0, deep.y), DeepVolleyPace, 0, TennisFlight.RivalNetClearance);
                if (!NetPlayerTakes(from, drive, 0, netPlayer, false)) return deep;
                reply = VolleyReply.Lob;
            }
            return new Vector2(Mathf.Clamp(netPlayer.x, -3.2f, 3.2f), depth);
        }

        /// Flies the ball forward (TennisBall, bounces and spin and all) until it reaches depth `z` in the team's frame; the seconds
        /// that takes (-1: it never gets there), where it is, and whether it has bounced on the way.
        public static float TimeToDepth(Vector3 ball, Vector3 velocity, float spin, float z, out Vector3 there, out bool bounced)
        {
            const float dt = 1f / 240;
            Vector3 p = ball, v = velocity; float s = spin; bounced = false;
            for (float t = 0; t < 3; t += dt)
            {
                Vector3 before = p;
                TennisBall.Integrate(ref p, ref v, s, dt, 0);
                if (p.y < TennisRules.BallRadius && v.y < 0) { p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref s, TennisFlight.Restitution); bounced = true; }
                if ((before.z - z) * (p.z - z) <= 0 && before.z != p.z)
                {
                    float k = (z - before.z) / (p.z - before.z);
                    there = Vector3.Lerp(before, p, k);
                    return t + dt * k;
                }
            }
            there = p; return -1;
        }

        // ------------------------------------------------------------------ 12-04: either partner may hit
        //
        // Adnan: "both characters should go after the ball if possible and be able to swing at it, if its directed towards one character
        // and the other goes for it the one in the back can't swing". Who the ball is going to (NetPlayerTakes) no longer decides who
        // may hit it, only who is best placed. A swing counts for whichever partner's racket can reach the ball when it is swung, by
        // the single player's own reach and timing rule; the first to the ball has it; one ball is hit once.

        /// A ball this far behind a player (metres) is past them: their swing no longer reaches it (TennisRules.AssistedContact's line).
        public const float PastPlayer = .5f;
        /// Two partners who would both meet the ball within this of each other (game seconds) are a tie: the ball is the person's own
        /// hero's, not their partner's.
        public const float TieWindow = .1f;
        /// A partner going for a ball stops short of where the other one is heading by this much (metres): they never run into each other.
        public const float KeepApart = 1.8f;
        /// A ball this high as the swing starts is swung at overhead (TennisRules.StrokeFor), which reaches higher.
        public const float OverheadFrom = 1.75f;

        /// Would a swing started now by a player at `player` meet this ball (the team's frame, the ball coming toward -z)? The single
        /// player's own rule, TennisRules.AssistedContact (the same reach around the hitting point, the same height band, the ball not
        /// yet past them), tried over the time a swing started now can strike: from TennisRules.ContactStart to the end of its timing
        /// window. The player's feet go on toward `goal` at `speed` meanwhile (0: it stands). `bounces`: how often the ball has
        /// bounced already (a second bounce ends it). `when`: game seconds until they meet.
        public static bool SwingReaches(Vector3 ball, Vector3 velocity, float spin, float restitution, int bounces, Vector3 player,
            Vector2 goal, float speed, out float when)
        {
            when = -1;
            const float dt = 1f / 120;
            float last = TennisRules.SweetTime + TennisRules.ContactTimingWindow;
            bool overhead = ball.y > OverheadFrom;
            Vector3 p = ball, v = velocity; float s = spin;
            Vector2 feet = new Vector2(player.x, player.z);
            for (float t = 0; t < last; t += dt)
            {
                Vector3 before = p;
                TennisBall.Integrate(ref p, ref v, s, dt, 0);
                if (p.y < TennisRules.BallRadius && v.y < 0)
                {
                    if (++bounces > 1) return false;
                    p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref s, restitution);
                }
                feet = Vector2.MoveTowards(feet, goal, speed * dt);
                if (t + dt < TennisRules.ContactStart) continue;
                if (TennisRules.AssistedContact(before, p, new Vector3(feet.x, player.y, feet.y), TennisRules.SweetTime, overhead, out _))
                { when = t + dt; return true; }
            }
            return false;
        }

        /// One swing, two partners it could be for: the one the ball is going to (the live one) and their partner. True when it is
        /// the partner's: only they can reach the ball, or they meet it first. Neither in reach: it stays the live one's (a miss).
        /// Both at the same moment (TieWindow): the person's own hero has it (`partnerIsOwnHero`), never their partner over them.
        public static bool PartnerTakes(bool liveReaches, float liveWhen, bool partnerReaches, float partnerWhen, bool partnerIsOwnHero)
        {
            if (!partnerReaches) return false;
            if (!liveReaches) return true;
            if (Mathf.Abs(liveWhen - partnerWhen) <= TieWindow) return partnerIsOwnHero;
            return partnerWhen < liveWhen;
        }

        /// The ball has got past the one it was going to (`liveZ`) and their partner (`partnerZ`) is still ahead of it: the ball is
        /// the partner's to play now (the team's frame).
        public static bool PassedTo(float ballZ, float liveZ, float partnerZ) =>
            ballZ < liveZ - PastPlayer && ballZ >= partnerZ - PastPlayer;

        /// Where the partner who is not live goes while the ball comes (the team's frame; `partner`: its x and z, `half`: its half):
        /// beside the point where the ball passes its hitting line, when that is at a height it can play, on its own half or the
        /// middle, near enough to get to at `runSpeed`, and clear (KeepApart) of where the live one is heading (`liveGoal`). False:
        /// it keeps its place in the formation.
        public static bool CoverSpot(Vector3 ball, Vector3 velocity, float spin, Vector2 partner, int half, Vector2 liveGoal, float runSpeed, out Vector2 spot)
        {
            spot = partner;
            if (velocity.z > -.5f || ball.z < partner.y) return false;
            float until = TimeToDepth(ball, velocity, spin, partner.y + .65f, out Vector3 there, out _);
            if (until < 0 || there.y < TennisRules.ReachLow || there.y > TennisRules.ReachHigh) return false;
            if (!OnHalf(half, there.x)) return false;
            float run = TennisRules.Coverable(Mathf.Max(0, until - TennisRules.ReactionTime), runSpeed);
            if (Mathf.Abs(there.x - partner.x) > TennisRules.ContactReach + run) return false;
            // beside the ball on the side it is already on (as the live player stands), inside its own half
            float side = there.x < partner.x ? -1 : 1;
            float x = InHalf(half, there.x - side * .65f);
            if (Vector2.Distance(new Vector2(x, partner.y), liveGoal) < KeepApart) return false;
            spot = new Vector2(x, partner.y);
            return true;
        }

        /// Two partners on two phones each struck the same ball before hearing of the other's shot: one stands, the same one on every
        /// phone. The one that left the strings first; at the same instant, the lower seat's.
        public static bool HitStands(double t, int seat, double otherT, int otherSeat) =>
            t < otherT - 1e-4 || (t <= otherT + 1e-4 && seat < otherSeat);
    }
}
