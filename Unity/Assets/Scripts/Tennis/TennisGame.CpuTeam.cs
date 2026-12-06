using System;
using GolfArcade.Multiplayer;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// 12-05 FRIENDS VS A CPU TEAM, ONLINE (Adnan: "Yes, build it"). Two friends queue for doubles together (MultiplayerService.partyQuickMatch)
    /// and nobody else turns up: they play side by side, on two phones, against two CPU players.
    ///
    /// Online doubles needs a phone on each side: every phone simulates only the heroes it plays and draws the rest from the other phones'
    /// messages (TennisGame.Teams). A CPU played separately on both friends' phones would play two different matches. So one phone plays the
    /// CPU team: the phone in seat 0. It runs single player's rival AI for the far team (serve, read, decision, strike) and speaks for that
    /// team as a third phone in seat 1 would, a phone playing both of its heroes (seat 3 empty): their pose at 30 Hz (`w2`, the second
    /// hero's spot with it), each swing, the toss, each shot with its pick of the friends' taker, and a ready with the same score for every
    /// point. The friend's phone already plays that case (three phones, seat 1 playing both rivals), so it treats seat 1 as a person and
    /// needs nothing new: its config marks seat 1 as a phone (ReadSeats), and the far team's look comes from the match seed on both phones.
    ///
    /// Calls stay with the phone of the player the ball is coming to: the far team is seat 0's here, so seat 0 calls every ball going to
    /// the CPU team (CpuTeamJudges), and its calls reach the friend as its teammate's. A ball coming to the friend's hero is the friend's
    /// phone's, as always. If seat 0 goes quiet, the friend's phone sees both seats 0 and 1 go and plays the CPU itself (SeatGone).
    public sealed partial class TennisGame
    {
        /// This phone plays the CPU team and speaks for it as seat 1 (seat 0 of a cpuTeam match).
        public bool VersusCpuTeam { get; private set; }
        /// The seat this phone speaks for the CPU team as.
        const int CpuTeamSeat = 1;
        /// The CPU team is in the match (either phone): the far team is the CPU, seat 0's phone plays it.
        public bool CpuTeamMatch { get; private set; }
        /// Messages sent for the CPU team (tests, diagnostics).
        public int CpuTeamSent { get; private set; }
        public int CpuTeamHits { get; private set; }
        public int CpuTeamReadies { get; private set; }
        /// This phone is speaking for the CPU team now (not while it waits to rejoin or covers a quiet friend with the old CPU path).
        bool CpuTeamSpeaks => VersusCpuTeam && Versus && !VersusRivalByCpu && !VersusRejoining;
        /// Seat 0 of a cpuTeam match calls every ball going to the far team (the CPU's: no other phone is that ball's receiver).
        bool CpuTeamJudges => CpuTeamSpeaks && !incoming;

        /// The CPU team's lead, the same on both phones (from the match seed): a mid-ladder rival, never the far partner (Tama).
        static readonly string[] CpuTeamLeads = { "Milo", "Suki", "Lina", "Bruno", "Rosa" };
        public static string CpuTeamLeadKey(int seed) => CpuTeamLeads[(int)((uint)seed % (uint)CpuTeamLeads.Length)];

        /// From ReadSeats: the friend's phone counts seat 1 as a phone (seat 0 speaks as it); seat 0 plays the far team itself.
        void CpuTeamReadSeats(NetworkConfiguration c)
        {
            CpuTeamMatch = c.cpuTeam && c.doubles; VersusCpuTeam = CpuTeamMatch && VersusSeat == 0;
            CpuTeamSent = CpuTeamHits = CpuTeamReadies = 0; cpuSentSwinging = false; cpuStrikeQueued = false; cpuTossSent = false;
            if (!CpuTeamMatch) return;
            if (!VersusCpuTeam) { seatHuman[CpuTeamSeat] = true; seatName[CpuTeamSeat] = CpuTeamLeadKey(c.seed); }
            Debug.Log($"[Versus] CPU team ({CpuTeamLeadKey(c.seed)} & {VersusPartnerKey(1)}): " + (VersusCpuTeam ? "this phone plays it, speaking as seat 1" : "seat 0's phone plays it"));
        }

        /// The far lead as a CPU rival (the look single player gives that roster rival), on both phones.
        void RebuildCpuRival(TennisRoster rival)
        {
            if (!Opponent || rival == null) return;
            Vector3 p0 = Opponent.transform.position; Quaternion r0 = Opponent.transform.rotation;
            Destroy(Opponent.gameObject);
            Opponent = new GameObject("Opponent — CPU " + rival.Key).AddComponent<TennisActor>();
            Opponent.transform.SetPositionAndRotation(p0, r0);
            Opponent.Build(rival.Female, rival.Skin, false, rival.Key);
            Opponent.Motion = TennisActor.Style.Rival;
            TennisHeroSetup.AttachRival(this, rival);
            if (fx) HookActorFx(Opponent);
            { var s = TennisLook.AddContactShadow(Opponent.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = Opponent.transform; }
            if (replay) replay.Build(new[] { Player.transform, Opponent.transform }, ball, GameplayCamera, OnReplayPose);
            opponentBuiltAs = null;
        }

        // ---------------------------------------------------------------- speaking as seat 1

        /// A message from the CPU team, as seat 1's phone sends it: its own court frame (mirrored), `who` 0 for the far lead, 1 its partner.
        void CpuTeamSend(VersusMessage m, bool reliable = true, TennisActor about = null)
        {
            var net = SportsMultiplayer.Instance; if (!CpuTeamSpeaks || !net) return;
            m.s = CpuTeamSeat; if (m.k != "ready" && m.k != "resync" && m.k != "sync") m.n = versusPoint; if (m.t == 0) m.t = VersusClock;
            if (m.k != "pose") m.who = CpuWho(about ? about : Opponent);
            net.SendPeer(m.k == "pose" ? VersusWire.EncodePose(m) : JsonUtility.ToJson(m), reliable); CpuTeamSent++;
        }
        int CpuWho(TennisActor a) => a && a == farTeam[1] ? 1 : 0;

        /// Seat 0's ready goes out for seat 1 too: the same point and score (the friend's phone waits for every phone it counts).
        void CpuTeamReady(VersusMessage mine)
        {
            if (!CpuTeamSpeaks || mine.k != "ready") return;
            CpuTeamSend(new VersusMessage { k = "ready", n = mine.n, sum = mine.sum, cap = mine.cap }); CpuTeamReadies++;
        }

        // the CPU's swing as last told; the shot it struck this frame, waiting for the pick of the friends' taker; its toss told
        bool cpuSentSwinging, cpuStrikeQueued, cpuTossSent; float cpuSentSwingAge;
        VersusMessage cpuStrike; double cpuStrikeAt;

        /// The CPU struck the ball (a rally shot or its serve): what left its strings, in seat 1's frame. Sent at the frame's end, once the
        /// taker on the friends' side is picked (DoublesPick), so both phones give the ball to the same one.
        void CpuTeamStruck()
        {
            if (!CpuTeamSpeaks) return;
            cpuStrike = new VersusMessage { k = "hit", p = Mirror(BallPosition), v = Mirror(BallVelocity), spin = BallSpin, curve = -ballCurve, rest = bounceRestitution,
                srv = serveInFlight, ult = ultimateBall, grade = (int)Timing.Great, power = .7f, sh = Mathf.Max(1, RallyShots) };
            cpuStrike.who = CpuWho(Opponent);
            cpuStrikeAt = VersusClock; cpuStrikeQueued = true;
        }

        /// After the simulation: the CPU team's swing, toss, shot and pose, as seat 1's phone would send them.
        void CpuTeamFrameEnd()
        {
            if (!CpuTeamSpeaks || !Opponent) return;
            // its toss, when the CPU's serve throws the ball up (its contact comes with the serve's shot)
            if (Flow == Phase.OpponentServe && serveTimer >= TennisRules.ServeTossDelay && !cpuTossSent)
            {
                cpuTossSent = true;
                Vector3 up = OpponentToss(0), top = OpponentToss(1);
                Vector3 drift = new Vector3(top.x - up.x, 0, top.z - up.z) / .85f;
                CpuTeamSend(new VersusMessage { k = "toss", p = Mirror(up), d = Mirror(drift), acc = 1, fall = 9.81f,
                    t = VersusClock - (serveTimer - TennisRules.ServeTossDelay) / Mathf.Max(.01f, SpeedScale) });
            }
            if (Flow != Phase.OpponentServe) cpuTossSent = false;
            // its swing as it happens (the AI's swings are never provisional)
            bool swinging = Opponent.Swinging;
            if (swinging && (!cpuSentSwinging || Opponent.SwingAge + 1e-4f < cpuSentSwingAge))
                CpuTeamSend(new VersusMessage { k = "swing", kind = (int)Opponent.Kind, bh = Opponent.Backhand, power = Mathf.Max(.1f, Opponent.Power), prov = false,
                    t = VersusClock - Opponent.SwingAge / Mathf.Max(.01f, SpeedScale) });
            cpuSentSwinging = swinging; cpuSentSwingAge = swinging ? Opponent.SwingAge : 0;
            // its shot, with who of ours takes it (the pick a hitting phone makes and sends: DoublesStampPick on that phone)
            if (cpuStrikeQueued)
            {
                cpuStrikeQueued = false;
                if (Flow == Phase.Rally && !cpuStrike.srv && (doublesPickedShot != RallyShots || !doublesPickedIncoming)) DoublesPick();
                if (!cpuStrike.srv && Doubles && incoming)
                {
                    cpuStrike.tk = Player == nearTeam[1] ? 2 : 1;
                    cpuStrike.sw = lastSwitchShot == RallyShots && lastSwitchA && IsNear(lastSwitchA);
                }
                cpuStrike.t = Math.Max(cpuStrikeAt, VersusClock) + Mathf.Max(0, hitStop);
                CpuTeamSend(cpuStrike, true, cpuStrike.who == 1 ? farTeam[1] : farTeam[0]); CpuTeamHits++;
            }
            if (VersusClock >= nextCpuPose) { nextCpuPose = VersusClock + 1 / 30.0; CpuTeamSend(CpuTeamPose(), false); }
        }
        double nextCpuPose;

        /// The CPU team's pose as seat 1 sends one: the far live player (its run, take-back and serve routine), and where its partner
        /// stands (`w2`), in seat 1's own court frame.
        VersusMessage CpuTeamPose()
        {
            var hero = Opponent; var at = hero.transform.position; double now = VersusClock;
            Vector3 v = Vector3.zero;
            if (heroSentAt.TryGetValue(hero, out var last) && now - last.t > 1e-3 && now - last.t < .5) v = (at - last.at) / (float)(now - last.t);
            heroSentAt[hero] = (at, now);
            bool serving = Flow == Phase.OpponentServe, held = serving && serveTimer < TennisRules.ServeTossDelay;
            float windStart = TennisRules.ServeTossDelay - TennisServeRoutine.WindUp;
            float wind = held && serveTimer >= windStart ? (serveTimer - windStart) / Mathf.Max(.01f, TennisServeRoutine.WindUp) * TennisRules.ServeWindUp : -1;
            Vector3 p = Mirror(at), mv = Mirror(v);
            var m = new VersusMessage { k = "pose", x = p.x, z = p.z, vx = mv.x, vz = mv.z, prep = hero.PrepareAmount, bh = hero.PrepareBackhand,
                serve = serving, held = held, pt = serving ? serveTimer : phaseTimer, wind = wind, walk = false, who = CpuWho(hero) };
            var other = hero == farTeam[0] ? farTeam[1] : farTeam[0];
            if (Doubles && other) { var o = Mirror(other.transform.position); m.w2 = true; m.px = o.x; m.pz = o.z; }
            return m;
        }
    }
}
