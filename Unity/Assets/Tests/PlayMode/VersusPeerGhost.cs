using System;
using System.Collections.Generic;
using System.Globalization;
using GolfArcade.Multiplayer;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.PlayTests
{
    /// 12-03 four-phone doubles harness (run_teams_harness.sh): four editors do not fit on this Mac, so two real editors play with two
    /// "ghost phones" (2+2). A ghost is a phone at the protocol level only, hosted inside a real editor with its own UDP port: it sends
    /// its hero's pose, its readies with its score checksum, serves when the serving order (TennisDoubles.Rotation) gives it the serve,
    /// returns or misses the balls the hitter picked for it (VersusMessage.tk), calls those balls (out, net, two bounces, a serve
    /// fault), and keeps the score from every call and sync as a phone does. Its summary goes in with the real phones' for vcheck_teams.py:
    /// the same final score on every phone.
    public partial class VersusPeerCapture
    {
        [Serializable] class GhostSummary
        {
            public int seat; public bool ghost = true, complete; public string final, finalSeat0; public int finalSum, pointsPlayed;
            public int serves, hits, misses, callsMade, callsTaken, faultsCalled, faultsTaken, syncsTaken, resyncsSent, readiesSent, picksForMe, picksMissing;
            public int sent, received, exceptions, errors, emitFailures, mismatches, resyncsTaken, stalls, reliableDropped, cutDropped, dropped, takeovers, rejoins, localSuspends, localResumes;
            public double seconds; public float worstFrame;
            public List<string> events = new(), scores = new();
        }

        sealed class Ghost : IDisposable
        {
            public readonly int Seat, Team, Slot;
            readonly NetworkConfiguration c; readonly string id; readonly Link link; readonly Func<double> clock; readonly float pace; readonly System.Random rng;
            public readonly GhostSummary Sum;
            TennisMatch match; TennisDoubles.Rotation rotation;
            long point; bool started, pointOver, second; double runAt, pointBeganAt, readyGateSince = -1, nextReady, nextPose, nextResync;
            readonly bool[] human = new bool[4];
            readonly long[] readyLatest = { -2, -2, -2, -2 }, readyMax = { -2, -2, -2, -2 }; readonly int[] readySum = new int[4];
            // an incoming ball this ghost judges, in its own court frame (its team at -z), from the shared clock time it left the strings
            bool judging, willReturn, swingSent, serveBall; double t0, callAt, contactAt, swingAt; Vector3 contactPos; string call; bool callToUs, callWin; bool callIsFault;
            // its serve
            bool serving, tossed; double tossAt, serveDue;
            Vector2 hero; Vector2 heroGoal;
            static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

            public Ghost(int seat, NetworkConfiguration config, Link link, Func<double> clock, float pace)
            {
                Seat = seat; Team = seat % 2; Slot = seat / 2; c = config; id = System.Linq.Enumerable.First(config.participants, p => p.seat == seat).id; this.link = link; this.clock = clock; this.pace = pace;
                rng = new System.Random(500 + seat);
                Sum = new GhostSummary { seat = seat };
                foreach (var p in config.participants) if (p.seat >= 0 && p.seat < 4) human[p.seat] = true;
                match = TennisMatch.New(Team == 0, config.sets, config.games);
                rotation = TennisDoubles.Rotation.Start(match.PlayerServes); rotation.SetsPlayed = 0;
                hero = heroGoal = new Vector2(Slot == 0 ? 2.3f : -2.3f, -9.5f);
            }
            public void Dispose() => link.Dispose();
            void Log(string text) { Sum.events.Add($"{clock():F2} {text}"); }
            float R() => (float)rng.NextDouble();

            // ------------------------------------------------------------ the link
            void Send(VersusMessage m, bool reliable = true)
            {
                m.s = Seat; if (m.k != "ready" && m.k != "resync" && m.k != "sync") m.n = point; if (m.t == 0) m.t = clock();
                string payload = m.k == "pose" ? VersusWire.EncodePose(m) : JsonUtility.ToJson(m);
                var packet = new NetworkPacket { lobbyID = c.lobbyID, matchID = c.matchID, sender = id, kind = "peer", payload = payload, reliable = reliable, sentAt = clock() };
                link.Send(JsonUtility.ToJson(packet)); Sum.sent++;
            }
            int ScoreSum => VersusWire.ScoreChecksum(VersusWire.SeatZeroView(match, Team));
            void Ready() { Send(new VersusMessage { k = "ready", n = point, sum = point < 0 ? 0 : ScoreSum }); Sum.readiesSent++; nextReady = clock() + 1; }

            public void Start(double run) { runAt = run; point = 0; pointOver = true; Send(new VersusMessage { k = "ready", n = -1 }); nextReady = clock() + 1; Log("ghost phone " + Seat + " starts"); }

            public void Step()
            {
                foreach (var text in link.Pump())
                {
                    if (!text.StartsWith("{")) continue;
                    NetworkPacket p; try { p = JsonUtility.FromJson<NetworkPacket>(text); } catch { continue; }
                    if (p == null || p.kind != "peer" || p.sender == id || string.IsNullOrEmpty(p.payload)) continue;
                    VersusMessage m;
                    if (VersusWire.IsPose(p.payload)) { if (!VersusWire.TryDecodePose(p.payload, out m)) continue; }
                    else try { m = JsonUtility.FromJson<VersusMessage>(p.payload); } catch { continue; }
                    if (m == null || m.s == Seat || m.s < 0 || m.s > 3) continue;
                    Sum.received++;
                    try { Apply(m); } catch (Exception e) { Sum.exceptions++; Log("[Exception] " + e.Message); }
                }
                double now = clock();
                if (!started)
                {
                    bool all = true; for (int s = 0; s < 4; s++) if (s != Seat && human[s] && readyMax[s] < -1) all = false;
                    if (now >= nextReady) { Send(new VersusMessage { k = "ready", n = -1 }); nextReady = now + 1; }
                    if (all || now - runAt > 12) { started = true; BeginPoint(); }
                }
                else if (pointOver && !match.Complete) ReadyGate(now);
                else if (!pointOver) PointStep(now);
                // the pose: where this ghost's hero stands, at 30 Hz
                hero = Vector2.MoveTowards(hero, heroGoal, 7f * Time.unscaledDeltaTime);
                if (now >= nextPose)
                {
                    nextPose = now + 1 / 30.0;
                    Send(new VersusMessage { k = "pose", x = hero.x, z = hero.y, wind = -1, held = serving && !tossed, serve = serving, pt = (float)(now - pointBeganAt) }, false);
                }
            }

            void ReadyGate(double now)
            {
                if (now >= nextReady) Ready();
                int mine = ScoreSum; bool all = true, ahead = false;
                for (int s = 0; s < 4; s++)
                {
                    if (s == Seat || !human[s]) continue;
                    if (readyLatest[s] == point && (readySum[s] == 0 || readySum[s] == mine)) continue;
                    all = false; if (readyLatest[s] >= point) ahead = true;
                }
                if (all) { BeginPoint(); return; }
                if (readyGateSince < 0) readyGateSince = now;
                if ((ahead || now - readyGateSince > 6) && now >= nextResync)
                {
                    nextResync = now + 1.5; Sum.resyncsSent++; Sum.mismatches++;
                    Send(new VersusMessage { k = "resync", n = point, sum = mine });
                }
            }

            void BeginPoint()
            {
                pointOver = false; second = false; judging = false; readyGateSince = -1; pointBeganAt = clock();
                rotation.Follow(match);
                serving = rotation.ServingTeam == 0 && rotation.ServingSlot == Slot; tossed = false;
                serveDue = clock() + 1.6 + R() * .8;
                bool deuce = match.DeuceCourt;
                heroGoal = serving ? new Vector2(TennisRules.ServerStanceX(true, deuce), -TennisRules.CourtHalfLength - .3f)
                    : new Vector2(Slot == 0 ? 2.3f : -2.3f, rotation.ServingTeam == 0 ? -TennisDoubles.NetPlayerDepth : -9.5f);
                if (serving) hero = heroGoal;
                Log($"point {point} begins{(serving ? ", serving" : "")} at {match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}");
            }

            void PointStep(double now)
            {
                if (serving && !tossed && now >= serveDue)
                {
                    tossed = true; tossAt = now;
                    var origin = new Vector3(hero.x, 1.25f, hero.y + .25f);
                    Send(new VersusMessage { k = "toss", p = origin, d = Vector3.zero, acc = 1, fall = 9.81f, t = now });
                }
                if (serving && tossed && now - tossAt >= .85 / pace)
                {
                    serving = false; Sum.serves++;
                    bool deuce = match.DeuceCourt;
                    var contact = new Vector3(hero.x, 2.7f, hero.y + .35f);
                    var land = TennisRules.ServeTargetCentre(true, deuce) + new Vector3((R() - .5f) * 1.2f, 0, (R() - .5f) * 1.4f);
                    if (R() < .12f) land.z = TennisRules.ServiceLine + .8f;   // (a long one now and then: the receiver calls the fault)
                    float spin = second ? .75f : .12f;
                    var v = TennisRules.ServeVelocity(contact, land, second ? 19f : 23f, spin);
                    Send(new VersusMessage { k = "hit", p = contact, v = v, spin = spin, curve = 0, rest = TennisBall.ServeRestitution, srv = true, grade = (int)Timing.Good, power = .85f, t = now });
                    heroGoal = new Vector2(hero.x * .5f, -9.5f);
                }
                if (!judging) return;
                if (willReturn && !swingSent && now >= swingAt)
                {
                    swingSent = true;
                    Send(new VersusMessage { k = "swing", kind = (int)TennisActor.Stroke.Drive, bh = contactPos.x < hero.x, power = .8f, prov = false, t = now });
                }
                if (willReturn && now >= contactAt)
                {
                    judging = false; Sum.hits++;
                    // back over the net, deep into the other team's court
                    var target = new Vector3((R() * 2 - 1) * 3.6f, TennisRules.BallRadius, 6.5f + R() * 3.5f);
                    float spin = .3f, speed = 15f + R() * 5f;
                    var v = TennisBall.Solve(contactPos, target, speed, spin);
                    if (!ClearsNet(contactPos, v, spin)) v = TennisBall.Solve(contactPos, target, 12f, spin);
                    Send(new VersusMessage { k = "hit", p = contactPos, v = v, spin = spin, curve = 0, rest = TennisFlight.Restitution, srv = false, grade = (int)Timing.Good, power = .8f,
                        t = contactAt, tk = 1 + rng.Next(2), sw = false });
                    heroGoal = new Vector2(Slot == 0 ? 2.3f : -2.3f, -9.5f);
                    return;
                }
                if (!willReturn && now >= callAt)
                {
                    judging = false;
                    if (callIsFault) { Sum.faultsCalled++; Sum.callsMade++; Send(new VersusMessage { k = "fault", toSender = false, reason = call }); Fault(false); }
                    else { Sum.callsMade++; Send(new VersusMessage { k = "point", toSender = callToUs, win = callWin, ace = callWin && serveBall, reason = call, n = point }); Award(callToUs, call); }
                }
            }

            static bool ClearsNet(Vector3 p, Vector3 v, float spin)
            {
                for (int i = 0; i < 600 && p.z < 0; i++) { var q = p; TennisBall.Integrate(ref p, ref v, spin, TennisBall.Step); if (q.z < 0 && p.z >= 0) return p.y > TennisRules.NetHeight + .25f; }
                return true;
            }

            /// A ball coming to this ghost's hero: fly it in this frame (sim time runs at the game's pace) and decide what happens.
            void Judge(VersusMessage m, bool mirror)
            {
                Vector3 p = mirror ? new Vector3(-m.p.x, m.p.y, -m.p.z) : m.p, v = mirror ? new Vector3(-m.v.x, m.v.y, -m.v.z) : m.v;
                float spin = m.spin, curve = mirror ? -m.curve : m.curve, rest = m.rest;
                judging = true; serveBall = m.srv; t0 = m.t; swingSent = false; callIsFault = false; willReturn = false;
                bool deuce = match.DeuceCourt; int bounces = 0; Vector3 firstLanding = default;
                double SimToClock(float simT) => t0 + simT / pace;
                float t = 0;
                for (int i = 0; i < 900; i++, t += TennisBall.Step)
                {
                    var q = p; TennisBall.Integrate(ref p, ref v, spin, TennisBall.Step, curve);
                    if (q.z > 0 && p.z <= 0 && bounces == 0 && p.y < TennisRules.NetHeight + TennisRules.BallRadius)
                    {
                        if (m.srv) { Decide(SimToClock(t) + .25, true, "FAULT — net", false, false); return; }
                        Decide(SimToClock(t) + .3, false, "Opponent nets it", true, false); return;
                    }
                    if (p.y <= TennisRules.BallRadius && v.y < 0)
                    {
                        bounces++;
                        if (bounces == 1)
                        {
                            firstLanding = p;
                            bool inside = m.srv ? TennisRules.ServeIsIn(p, false, deuce) : p.z <= 0 && TennisDoubles.BounceIsIn(p);
                            if (!inside)
                            {
                                if (m.srv) { Decide(SimToClock(t) + .15, true, "FAULT — long", false, false); return; }
                                Decide(SimToClock(t) + .15, false, "OUT", true, false); return;
                            }
                            willReturn = R() < (m.srv ? .6f : .7f);
                        }
                        else { Decide(SimToClock(t) + .1, false, "DOUBLE BOUNCE", false, true); return; }
                        p.y = TennisRules.BallRadius; TennisBall.Bounce(ref v, ref spin, rest);
                    }
                    if (bounces == 1 && willReturn && ((v.y < 0 && p.y < 1.05f) || p.z < -12.2f))
                    {
                        contactAt = SimToClock(t); contactPos = p; swingAt = contactAt - .32;
                        heroGoal = new Vector2(p.x + (p.x < hero.x ? .55f : -.55f), p.z - .65f);
                        Sum.picksForMe++;
                        return;
                    }
                    if (p.z < -15.5f) { Decide(SimToClock(t), false, "MISSED", false, true); return; }
                }
                Decide(clock() + 1, false, "MISSED", false, true);
            }
            void Decide(double at, bool fault, string why, bool toUs, bool win)
            {
                willReturn = false; callAt = at; callIsFault = fault; call = why; callToUs = toUs; callWin = win;
                if (!fault && !toUs) Sum.misses++;
            }

            // ------------------------------------------------------------ the score, as a phone keeps it
            void Award(bool toUs, string why)
            {
                if (pointOver) return;
                match.AwardPoint(toUs); point++; pointOver = true; judging = false; serving = false; second = false; readyGateSince = -1;
                Sum.scores.Add($"{match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}");
                Log($"point to {(toUs ? "us" : "them")} ({why}) -> {match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}{(match.Complete ? " MATCH " + match.FinalScore : "")}");
                if (!match.Complete) Ready();
            }
            /// A serve fault (nearServer: this ghost's team served). The second fault is the point (no message: every phone counts it).
            void Fault(bool nearServer)
            {
                if (pointOver) return;
                if (second) { Award(!nearServer, "DOUBLE FAULT"); return; }
                second = true; judging = false;
                Log($"fault ({(nearServer ? "our" : "their")} serve): second serve");
                if (nearServer && rotation.ServingTeam == 0 && rotation.ServingSlot == Slot) { serving = true; tossed = false; serveDue = clock() + 1.4 + R() * .5; hero = heroGoal = new Vector2(TennisRules.ServerStanceX(true, match.DeuceCourt), -TennisRules.CourtHalfLength - .3f); }
            }

            void Apply(VersusMessage m)
            {
                bool mate = m.s % 2 == Team;
                switch (m.k)
                {
                    case "ready": readyMax[m.s] = Math.Max(readyMax[m.s], m.n); readyLatest[m.s] = m.n; readySum[m.s] = m.sum; break;
                    case "resync": if (pointOver) Ready(); break;
                    case "hit":
                        if (pointOver || match.Complete) break;
                        if (mate) { judging = false; break; }   // our team's shot: the other team calls it
                        if (m.srv) { int receiver = rotation.Receiver(match.DeuceCourt); if (rotation.ServingTeam == 1 && receiver == Slot) Judge(m, true); else judging = false; }
                        else if (m.tk == Slot + 1) Judge(m, true);
                        else { judging = false; if (m.tk == 0) Sum.picksMissing++; }
                        break;
                    case "point":
                        if (pointOver) break;
                        Sum.callsTaken++; Award(mate ? m.toSender : !m.toSender, "called by seat " + m.s + ": " + m.reason);
                        break;
                    case "fault":
                        if (pointOver) break;
                        Sum.faultsTaken++; Sum.callsTaken++; Fault(mate ? m.toSender : !m.toSender);
                        break;
                    case "sync":
                    {
                        TennisMatch theirs;
                        try { theirs = JsonUtility.FromJson<TennisMatch>(m.score); } catch { break; }
                        if (string.IsNullOrEmpty(m.score) || m.n < 0 || !VersusWire.Playable(theirs)) break;
                        match = mate ? theirs : theirs.Mirrored(); point = m.n; Sum.syncsTaken++;
                        for (int s = 0; s < 4; s++) { readyLatest[s] = readyMax[s] = -2; readySum[s] = 0; }
                        judging = serving = false; pointOver = true; readyGateSince = -1;
                        Log($"took seat {m.s}'s score ({m.reason}) at point {m.n}: {match.PlayerGames}-{match.OpponentGames} {match.Scoreboard}");
                        if (!match.Complete) Ready();
                        break;
                    }
                }
            }

            public void Finish(double seconds)
            {
                Sum.seconds = seconds; Sum.complete = match.Complete; Sum.final = match.Complete ? match.FinalScore : match.Scoreboard; Sum.pointsPlayed = (int)point;
                var seat0 = VersusWire.SeatZeroView(match, Team);
                Sum.finalSeat0 = $"{seat0.PlayerSets}-{seat0.OpponentSets} {seat0.PlayerGames}-{seat0.OpponentGames} {seat0.PlayerPoints}-{seat0.OpponentPoints} complete={seat0.Complete} seat0won={seat0.PlayerWonMatch}";
                Sum.finalSum = VersusWire.ScoreChecksum(seat0);
                Sum.dropped = link.Dropped; Sum.reliableDropped = link.ReliableDropped;
            }
            public bool Complete => match.Complete;
        }
    }
}
