using System;
using System.Linq;
using GolfArcade.Multiplayer;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// Baseball across phones (local or online; PLAN_Baseball.md §4). Like bowling, every phone runs the whole game and only the
    /// inputs travel ("peer" packets): the pitcher's phone sends the windup the moment THROW is pressed and the pitch at the release
    /// (type, target, grade, speed, miss); the batter's phone flies that pitch, judges its own swing against its own picture and sends
    /// what the bat did. Every phone settles the pitch and plays the play from those (the play simulation is deterministic), so the
    /// scores agree. Seat 0 is the visiting team, seat 1 the home team. If the other phone leaves, the computer takes their side.
    public sealed partial class BaseballGame
    {
        [Serializable] public sealed class NetMsg
        {
            public string kind;                          // "windup" | "stepoff" | "aim" | "bat" | "pitch" | "swing" | "arm" | "clutch" | "steal" | "pickoff" | "chasepos" | "chase" | "throwto" | "hb"
            public int number;
            public BaseballPitch.Thrown pitch;
            public BaseballHit hit;
            /// "clutch": the fielding side made the catch; "arm": the batter's super swing is on (just for the look on this TV).
            public bool caught;
            /// (12-11) "steal" / "pickoff": the pickoffs already made on this pitch (a steal sent before the other phone's throw over
            /// is dropped on both) and the base the runner is going from.
            public int seq, from;
            /// (12-11 d) "chasepos" / "chase" / "throwto": the fielder's spot on the grass and the play time (the other phone's chase).
            public float x, z, t;
        }

        NetworkConfiguration net;
        int localTeam = -1;
        NetMsg remoteSwing;
        bool remoteWindup;
        float nextBeat;

        public bool Networked => net != null;
        bool HostPhone => net != null && net.hostID == net.localID;

        /// A network game: the seated players (seat 0 visitors, seat 1 home), this phone's own among them.
        public void ConfigureNetwork(NetworkConfiguration c)
        {
            net = c;
            var seated = c.participants.Where(p => p.seat >= 0).OrderBy(p => p.seat).ToList();
            localTeam = c.Seat(c.localID);
            for (int t = 0; t < 2; t++)
            {
                Control[t] = t == localTeam ? Side.Human : Side.Remote;
                var p = seated.FirstOrDefault(s => s.seat == t);
                Player[t] = p != null && !string.IsNullOrEmpty(p.name) ? p.name : "Player " + (t + 1);
            }
            PassThePhone = false;
            TeamNames[0] = "Gulls"; TeamNames[1] = "Parrots"; own[0] = own[1] = null;   // (a solo game may have put this phone on the home side)
            seed = Math.Abs(c.seed) % 100000 + 1;
            NewGame();
            for (int t = 0; t < 2; t++) { var p = seated.FirstOrDefault(s => s.seat == t); if (p != null) { Lineup[t][0].Female = p.female; Lineup[t][0].Hero = t == localTeam ? null : HeroFor(t, 0, p.female); } }
            if (built) Dress();
            rng = new System.Random(seed);
        }

        /// A packet from the other phone (SportsMultiplayer's "peer").
        public void ReceiveNetwork(string payload)
        {
            NetMsg m; try { m = JsonUtility.FromJson<NetMsg>(payload); } catch { return; }
            if (m == null || Rules == null) return;
            switch (m.kind)
            {
                case "windup":
                    // (still showing the last pitch's result: the windup starts as soon as this phone is ready for it)
                    if (RemotePitches && m.number == PitchNumber) { if (Flow == Phase.PrePitch) StartWindup(Clock()); else remoteWindup = true; }
                    break;
                case "stepoff":
                    if (RemotePitches && m.number == PitchNumber) { remoteWindup = false; if (Flow == Phase.Windup && !pendingPitch.HasValue) EnterPrePitch(); }
                    break;
                case "pitch":
                    if (!RemotePitches || m.number != PitchNumber) return;
                    pendingPitch = m.pitch;
                    if (Flow == Phase.PrePitch) StartWindup(Clock()); else remoteWindup = true;
                    break;
                case "swing":
                    if (m.number == PitchNumber) remoteSwing = m;
                    break;
                case "arm":
                    if (RemoteBats) { bool was = remoteArmed; remoteArmed = m.caught; if (remoteArmed && !was) SuperCutIn(false); }
                    break;
                case "steal":
                    if (RemoteBats && m.number == PitchNumber && m.seq == pickSeq) DeclareSteal(m.from);
                    break;
                case "pickoff":
                    if (RemotePitches && m.number == PitchNumber && m.seq == pickSeq) ApplyPickoff(m.from, m.caught);
                    break;
                case "aim":
                    ReceiveAim(m);
                    break;
                case "bat":
                    ReceiveBat(m);
                    break;
                case "chasepos": case "chase": case "throwto":
                    ReceiveChase(m);
                    break;
                case "clutch":
                    // the fielding phone decided the dive (or the leap): every phone plays the same version of the play
                    if (Flow == Phase.Play && m.number == PitchNumber && playField >= 0 && Control[playField] == Side.Remote) ApplyClutch(m.caught);
                    break;
            }
        }

        /// The other phone left: the computer plays their side from here, on this phone alone.
        public void NetworkDrop(int seat)
        {
            if (net == null) return;
            if (seat >= 0 && seat < 2) Control[seat] = Side.Cpu;
            net = null;
            if (Flow == Phase.Windup && CpuPitches && !pendingPitch.HasValue) pendingPitch = BaseballCpu.Pitch(PitchNumber, Rules.BallsCount, Rules.StrikesCount, CpuSkill, rng);
            if (Flow == Phase.Pitch && CpuBats && !swingResolved) ResolveSwing(BaseballSwing.Take);
        }

        void NetworkUpdate()
        {
            if (!Networked) return;
            if (Time.unscaledTime >= nextBeat) { nextBeat = Time.unscaledTime + 1; SportsMultiplayer.Instance?.SendPeer("{\"kind\":\"hb\"}", false); }
            // the human pitcher's windup starts the other phone's too
            if (Flow == Phase.Windup && HumanPitching && !windupSent) { windupSent = true; Send(new NetMsg { kind = "windup", number = PitchNumber }); }
            if (Flow != Phase.Windup) windupSent = false;
            SendAim(); SendBat();
        }
        bool windupSent;

        void SendPitch(BaseballPitch.Thrown p) => Send(new NetMsg { kind = "pitch", number = p.number, pitch = p });
        void SendSwing(int number, BaseballHit hit) => Send(new NetMsg { kind = "swing", number = number, hit = hit });
        static void Send(NetMsg m) => SportsMultiplayer.Instance?.SendPeer(JsonUtility.ToJson(m), true);
        static void SendFast(NetMsg m) => SportsMultiplayer.Instance?.SendPeer(JsonUtility.ToJson(m), false);

        void ApplyRemoteSwing(NetMsg m)
        {
            if (swingResolved) return;
            swingResolved = true;
            if (m.hit.Kind != ContactKind.Take) { swingStarted = true; swingStartAt = Clock() - .1f; }
            ApplyHit(m.hit);
        }

        void NetworkGameOver()
        {
            if (!Networked || !HostPhone) return;
            int winner = Rules.Winner;
            SportsMultiplayer.Instance?.BaseballResult(winner, $"{Rules.Runs[0]}-{Rules.Runs[1]}");
        }
    }
}
