using System;
using System.Collections.Generic;
using GolfArcade.Multiplayer;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// 12-03 ONLINE DOUBLES, A PHONE PER PLAYER (up to four). Seats 0..3: the team is seat % 2, the slot in the team seat / 2 (seats 0 and 1
    /// are each team's first player, 2 and 3 their partners). Each hero is played by its own person's phone; a seat nobody holds, or one
    /// whose phone has gone quiet, is played by the teammate's phone, which swings for it when it is up as in two-phone doubles (12-02).
    /// Two-phone doubles is this with seats 2 and 3 empty.
    ///
    /// Every phone simulates only the heroes it plays, as versus always has: a swing is judged on the swinger's own phone with no network
    /// delay. A teammate's hero is drawn on our side of the net from its phone's messages, unmirrored, the way the rival is drawn at the far
    /// end: its pose, its swing, its toss, and its shot, which the ball waits for on its strings (VersusHoldForMate). Our own player does not
    /// swing while the teammate's hero is up (MateLive): partners keep their own halves.
    ///
    /// Who takes the ball: the phone that strikes it picks the other team's taker (net player or back player, TennisDoubles.NetPlayerTakes)
    /// and says so in its shot (VersusMessage.tk, sw), so every phone has the same live players without asking anyone. A serve's receiver is
    /// the serving order's (TennisDoubles.Rotation, the same on every phone: it follows the agreed score).
    /// Who calls a ball: the phone of the player the ball is coming to (the live one), as before. A point starts when every phone in the
    /// match is ready on the same point with the same score.
    public sealed partial class TennisGame
    {
        /// The seats a person's phone holds (from the configuration), the ones whose phone has gone quiet (their teammate plays for them),
        /// the ones heard from again (handed back at the next point), and when each was last heard from.
        readonly bool[] seatHuman = new bool[4], seatAway = new bool[4], seatBack = new bool[4];
        readonly double[] seatHeard = new double[4], seatAwaySince = new double[4];
        readonly string[] seatName = new string[4];
        /// Each seat's latest ready (its point number and score checksum), and the highest point it has been ready for.
        readonly long[] seatReadyLatest = { -2, -2, -2, -2 }, seatReadyMax = { -2, -2, -2, -2 };
        readonly int[] seatReadySum = new int[4];
        /// What each seat's phone said it can do with its ready (VersusMessage.cap; 0 from a build before 12-04).
        readonly int[] seatCap = new int[4];
        /// 12-04 either partner may hit, with a phone per player: every phone still in the match plays the rule. One that does not (a
        /// build before 12-04) keeps the whole match on one taker a shot, as that build plays it.
        bool TeamsBothHit { get { if (!DoublesBothHit) return false; foreach (int s in PeerSeats()) if (seatCap[s] < 1) return false; return true; } }

        /// More than two phones in the match (some seat 2 or 3 is a person's).
        public bool TeamsLink => Versus && Doubles && (seatHuman[2] || seatHuman[3]);
        /// This phone's team (seat % 2: the near team here).
        public int VersusTeam => VersusSeat % 2;
        /// How many people play in this match (tests).
        public int VersusHumans { get { int n = 0; foreach (bool h in seatHuman) if (h) n++; return n; } }

        static int SeatOf(int team, int slot) => team + 2 * slot;
        /// A seat whose person plays from their own phone now (held, and not gone quiet).
        bool SeatPlays(int seat) => seat >= 0 && seat < 4 && seatHuman[seat] && (seat == VersusSeat || !seatAway[seat]);
        /// The phone that plays a hero: its own person's, else their teammate's, else none (-1: the CPU plays it here).
        int OwnerSeat(int team, int slot)
        {
            int own = SeatOf(team, slot); if (SeatPlays(own)) return own;
            int mate = SeatOf(team, 1 - slot); return SeatPlays(mate) ? mate : -1;
        }
        bool TeamSlotOf(TennisActor a, out int team, out int slot)
        {
            team = slot = -1;
            if (!a) return false;
            for (int i = 0; i < 2; i++)
            {
                if (nearTeam[i] == a) { team = VersusTeam; slot = i; return true; }
                if (farTeam[i] == a) { team = 1 - VersusTeam; slot = i; return true; }
            }
            return false;
        }
        TennisActor ActorOf(int team, int slot) => slot < 0 || slot > 1 ? null : team == VersusTeam ? nearTeam[slot] : farTeam[slot];
        bool IsNear(TennisActor a) => a && (a == nearTeam[0] || a == nearTeam[1]);
        /// This phone plays this hero (offline, and in singles, the near player always).
        bool Drives(TennisActor a)
        {
            if (!Versus || !Doubles) return a == Player || (Doubles && IsNear(a));
            return TeamSlotOf(a, out int team, out int slot) && OwnerSeat(team, slot) == VersusSeat;
        }
        /// Another phone plays this hero (its pose, swing and shots come from there).
        bool RemoteDriven(TennisActor a)
        {
            if (!Versus || !Doubles || !a || Drives(a)) return false;
            return IsNear(a) || RemoteRival;   // (the far team while the CPU covers it is this phone's)
        }
        /// The live player of our team is our teammate's to play (their phone swings it): ours does not swing this ball.
        public bool MateLive => Versus && Doubles && Player && IsNear(Player) && !Drives(Player);
        /// The message came from our teammate's phone (same team, another seat).
        bool FromMate(VersusMessage m) => Versus && Doubles && m.s >= 0 && m.s < 4 && m.s != VersusSeat && m.s % 2 == VersusTeam;
        /// The hero a message is about: `who` is 0 for the sender's own hero, 1 for their teammate's (the partner they play for).
        TennisActor HeroOf(VersusMessage m)
        {
            if (!Doubles || m.s < 0 || m.s > 3) return null;
            int slot = m.who == 0 ? m.s / 2 : 1 - m.s / 2;
            return ActorOf(m.s % 2, slot);
        }
        /// `who` for a hero of our team as this phone sends it: 0 our own, 1 our teammate's.
        int WhoOf(TennisActor a) => a == OwnHero ? 0 : 1;

        /// The seats in the match (people), from the configuration: their names, and nobody away.
        void ReadSeats(NetworkConfiguration c)
        {
            for (int s = 0; s < 4; s++)
            {
                seatHuman[s] = seatAway[s] = seatBack[s] = false; seatName[s] = null; seatHeard[s] = VersusClock; seatAwaySince[s] = 0;
                seatReadyLatest[s] = seatReadyMax[s] = -2; seatReadySum[s] = 0; seatCap[s] = 0;
            }
            if (c.participants == null) return;
            foreach (var p in c.participants)
                if (p.seat >= 0 && p.seat < 4 && !p.bot && (p.seat < 2 || c.doubles)) { seatHuman[p.seat] = true; seatName[p.seat] = p.name; }
            seatHuman[VersusSeat] = true;
            CpuTeamReadSeats(c);   // (12-05: a CPU team, seat 0's phone speaking for it as seat 1)
        }

        /// Doubles online: each team's partner is the person in that seat (their hero, in their colours), or the CPU partner the
        /// teammate swings for. Called by ConfigureVersus once the rival's hero is built.
        void SetupTeams(NetworkConfiguration c)
        {
            Doubles = true;
            DoublesHome();
            mySlot = VersusSeat / 2;
            PartnerKey = VersusPartnerKey(VersusTeam); RivalPartnerKey = VersusPartnerKey(1 - VersusTeam);
            NetworkParticipant At(int seat) { if (!seatHuman[seat] || seat == VersusSeat) return null; foreach (var p in c.participants) if (p.seat == seat) return p; return null; }
            var mate = At(SeatOf(VersusTeam, 1 - mySlot)); var rivalMate = At(SeatOf(1 - VersusTeam, 1));
            partnerName = mate != null ? mate.name : PartnerKey; rivalPartnerName = rivalMate != null ? rivalMate.name : RivalPartnerKey;
            if (nearTeam[1 - mySlot]) Destroy(nearTeam[1 - mySlot].gameObject);
            if (farTeam[1]) Destroy(farTeam[1].gameObject);
            nearTeam[1 - mySlot] = mate != null ? MakeHumanPartner(mate, true) : MakePartner(TennisRoster.Find(PartnerKey), true);
            farTeam[1] = rivalMate != null ? MakeHumanPartner(rivalMate, false) : MakePartner(TennisRoster.Find(RivalPartnerKey), false);
            DoublesCapture();
        }

        /// A partner played by a person on another phone: their hero, in their kit, moving like a player.
        TennisActor MakeHumanPartner(NetworkParticipant p, bool near)
        {
            var a = new GameObject((near ? "Partner — " : "Rival partner — ") + p.name).AddComponent<TennisActor>();
            a.transform.SetPositionAndRotation(new Vector3(near ? -2.3f : 2.3f, .035f, near ? -TennisDoubles.NetPlayerDepth : TennisDoubles.NetPlayerDepth),
                near ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
            a.Build(p.female, PlayerSkinFor(p.female), p.left, PlayerBody(p.female));
            a.Motion = TennisActor.Style.Player;
            TennisHeroSetup.Attach(this, a, near);
            DressNetworkHero(a, p);
            if (fx) HookActorFx(a);
            var s = TennisLook.AddContactShadow(a.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = a.transform;
            return a;
        }

        // ---------------------------------------------------------------- poses, by hero

        /// The latest pose of each hero another phone plays (in that phone's own court frame, where its team is the near one).
        readonly Dictionary<TennisActor, VersusMessage> heroPose = new();
        /// Where each hero this phone plays was when its pose last went out (for the speed of one that is not live).
        readonly Dictionary<TennisActor, (Vector3 at, double t)> heroSentAt = new();
        /// The pose that drives a hero here (singles: the rival's).
        VersusMessage PoseOf(TennisActor a) => !Doubles ? (a == Opponent ? remotePose : null) : a && heroPose.TryGetValue(a, out var p) ? p : null;
        VersusMessage RivalPose => PoseOf(Opponent);
        void ClearPoses() { remotePose = null; heroPose.Clear(); }

        void StorePose(VersusMessage m)
        {
            if (!Doubles) { if (remotePose == null || m.t >= remotePose.t) remotePose = m; return; }
            var hero = HeroOf(m); if (!hero || Drives(hero)) return;
            if (!heroPose.TryGetValue(hero, out var had) || m.t >= had.t) heroPose[hero] = m;
            // the sender plays both of its team: where the other one stands came with it
            if (!m.w2) return;
            var other = ActorOf(m.s % 2, 1 - (m.who == 0 ? m.s / 2 : 1 - m.s / 2));
            if (!other || Drives(other)) return;
            if (!heroPose.TryGetValue(other, out var was) || m.t >= was.t)
                heroPose[other] = new VersusMessage { k = "pose", s = m.s, n = m.n, t = m.t, x = m.px, z = m.pz, who = 1 - m.who };
        }

        /// This phone's pose: the hero it plays that is up (else its own), and where the other one it plays stands (when it plays both).
        VersusMessage PoseMessage()
        {
            var hero = !Doubles || Drives(Player) ? Player : OwnHero;
            var at = hero.transform.position;
            VersusMessage m;
            if (hero == Player)
                m = new VersusMessage { k = "pose", x = at.x, z = at.z, vx = LateralSpeed, vz = moveVelocity.y, prep = Player.PrepareAmount, bh = Player.PrepareBackhand,
                    serve = Player.PrepareServe, held = Flow == Phase.PlayerServeHold, pt = phaseTimer, wind = windup, walk = serveWalkSpeed > .2f };
            else
            {
                // (not up: standing in the formation; its speed from where it was at the last pose)
                Vector3 v = Vector3.zero; double now = VersusClock;
                if (heroSentAt.TryGetValue(hero, out var last) && now - last.t > 1e-3 && now - last.t < .5) v = (at - last.at) / (float)(now - last.t);
                m = new VersusMessage { k = "pose", x = at.x, z = at.z, vx = v.x, vz = v.z, prep = hero.PrepareAmount, bh = hero.PrepareBackhand, wind = -1 };
            }
            heroSentAt[hero] = (at, VersusClock);
            if (Doubles)
            {
                m.who = WhoOf(hero);
                var other = hero == nearTeam[0] ? nearTeam[1] : nearTeam[0];
                if (other && Drives(other)) { var o = other.transform.position; m.w2 = true; m.px = o.x; m.pz = o.z; }
            }
            return m;
        }

        /// Events (a swing, a toss, a shot...) say which hero of the sender's team they are about: the live one, as sent.
        void DoublesStamp(VersusMessage m, TennisActor about)
        {
            if (!Doubles || m.k == "pose" || !nearTeam[0] || !nearTeam[1]) return;
            m.who = WhoOf(about ? about : Player);
        }

        /// An event from the other team about a hero that is not their live one here: theirs is the word (a pick that went astray).
        void DoublesRemoteLive(VersusMessage m)
        {
            if (!Doubles || !RemoteRival || !farTeam[0] || !farTeam[1]) return;
            switch (m.k) { case "swing": case "confirm": case "cancel": case "toss": case "catch": case "hit": case "whiff": case "live": break; default: return; }
            var live = HeroOf(m);
            if (!live || live == Opponent || IsNear(live)) return;
            // (12-04 "live": our shot got past the one it was going to, their other player is up for it; nothing is on the first one's strings)
            if (m.k == "live") { if (incoming || Flow != Phase.Rally) return; holdingForRemote = false; rivalPredicted = false; }
            Opponent = live; predictedOpponentX = live.transform.position.x;
            RemoteLiveSwitches++;
        }
        /// Times the other team's live player changed by an event of theirs rather than the pick (tests: ~0).
        public int RemoteLiveSwitches { get; private set; }
        /// Picks applied from the hitter's shot, and teammate shots / holds seen here (tests).
        public int PicksTaken { get; private set; }
        public int MateHits { get; private set; }
        public int MateSwings { get; private set; }
        public int MateHolds { get; private set; }
        public int MateServes { get; private set; }
        /// Times this phone stood in for a quiet teammate, and seats handed back (tests).
        public int SeatTakeovers { get; private set; }
        public int SeatHandBacks { get; private set; }

        /// An event from our teammate about one of our team that is not our live player here: theirs is the word.
        void MateLiveFix(VersusMessage m)
        {
            var hero = HeroOf(m);
            if (!hero || hero == Player || !IsNear(hero) || Drives(hero)) return;
            // (12-04: our own hero may be in a stroke of its own at this ball: it plays out as a miss)
            if (Player.Swinging && Player.Provisional && Drives(Player)) Player.Confirm(Player.Power);
            doublesClaimFrom = null;
            Player = hero; moveVelocity = Vector2.zero; LateralSpeed = 0; trackedAssistVelocity = 0;
            RemoteLiveSwitches++;
        }

        // ---------------------------------------------------------------- 12-04: either partner may hit, a phone per player

        /// Our own hero is up for this ball here, and our teammate swings for theirs as well (their racket can reach it too): their
        /// stroke is drawn on their hero, and ours goes on. If theirs strikes first, their shot says so (MateLiveFix, VersusHitStands).
        /// True: the message was about that swing and is dealt with.
        bool MateSwingBeside(VersusMessage m)
        {
            if (m.k != "swing" && m.k != "confirm" && m.k != "cancel") return false;
            var hero = HeroOf(m);
            if (!hero || hero == Player || !IsNear(hero) || Drives(hero) || !Drives(Player)) return false;
            if (!TeamsBothHit || Flow != Phase.Rally || !incoming) return false;
            switch (m.k)
            {
                case "swing": if ((TennisActor.Stroke)m.kind == TennisActor.Stroke.Serve) return false; MateSwing(m, hero); break;
                case "confirm": if (hero.Swinging) hero.Confirm(m.power); break;
                case "cancel": if (hero.Swinging && hero.Provisional) hero.CancelSwing(); break;
            }
            return true;
        }

        /// Our teammate's phone says who of our team is up for the ball now (it got past their hero: ours is the one behind it).
        /// Our own hero's phone decides for itself when the ball is past it (DoublesHandOver), so this is only taken while their hero
        /// is the live one here.
        void MateLiveTold(VersusMessage m)
        {
            var hero = HeroOf(m);
            if (!hero || hero == Player || !IsNear(hero) || !DoublesOpenBall || Drives(Player)) return;
            DoublesMakeLive(hero, false, false);
            RemoteLiveSwitches++;
        }

        // the last shot taken here: its place in the rally, when it left the strings and whose it was
        long lastHitPoint = -9; int lastHitShot, lastHitSeat = -1; double lastHitT;
        // the last time two of a team switched halves, and the rally shot it came with (a shot that is replaced takes its switch back)
        TennisActor lastSwitchA, lastSwitchB; int lastSwitchShot = -1;
        /// Shots that reached this phone for a ball its team (or the other team) had already struck (tests; expected rare).
        public int VersusDoubleHits { get; private set; }
        void HitRemember(VersusMessage m) { lastHitPoint = m.n; lastHitShot = m.sh; lastHitSeat = m.s; lastHitT = m.t; }

        /// A shot has arrived. Both partners of a team, each on their own phone, can strike the same ball before either hears of the
        /// other's shot; then one shot stands, the same one on every phone (TennisDoubles.HitStands: the first off the strings).
        /// False: this one came second and is dropped. When it is the one that stands and the other was already played here, that
        /// one's count in the rally (and the switch of halves its pick made) is taken back first, and this one is played over it.
        bool VersusHitStands(VersusMessage m)
        {
            if (!Doubles || m.sh <= 0 || m.srv || m.s < 0 || m.s > 3) { HitRemember(m); return true; }
            bool again = lastHitPoint == m.n && lastHitShot == m.sh && lastHitSeat >= 0 && lastHitSeat != m.s && lastHitSeat % 2 == m.s % 2;
            if (again)
            {
                VersusDoubleHits++;
                if (!TennisDoubles.HitStands(m.t, m.s, lastHitT, lastHitSeat)) return false;
                if (Flow != Phase.Rally) return false;   // (the first one's ball has already been called)
                RallyShots = Mathf.Max(0, RallyShots - 1);
                if (lastSwitchShot == m.sh && lastSwitchA && lastSwitchB) { SwitchHalves(lastSwitchA, lastSwitchB); lastSwitchShot = -1; }
            }
            HitRemember(m);
            return true;
        }

        // ---------------------------------------------------------------- who takes the ball

        /// Our hit is going out: who of the other team takes it (the pick is made here and goes with the shot). 0: none (a serve).
        void DoublesStampPick(VersusMessage m)
        {
            if (!Doubles || !(RemoteRival || CpuTeamSpeaks) || m.srv) return;
            int slot; bool swap;
            // (12-05 a CPU team on this phone: its own pick may already have been made this shot, DoublesPick; that one goes out)
            if (CpuTeamSpeaks && doublesPickedShot == RallyShots && !doublesPickedIncoming)
            { slot = Opponent == farTeam[1] ? 1 : 0; swap = lastSwitchShot == RallyShots && lastSwitchA && !IsNear(lastSwitchA); }
            else slot = DoublesPickFar(false, out _, out swap);
            if (slot < 0) return;
            m.tk = slot + 1; m.sw = swap;
        }

        /// A shot that reached this phone: the taker its hitter picked on the team it is going to (ours: `toNear`).
        void DoublesTakeFromHit(VersusMessage m, bool toNear)
        {
            if (!Doubles || m.srv || !nearTeam[0] || !nearTeam[1] || !farTeam[0] || !farTeam[1]) return;
            if (toNear)
            {
                var front = nearFront; var back = front == nearTeam[0] ? nearTeam[1] : nearTeam[0];
                TennisActor taker;
                if (m.tk > 0) { if (m.sw && front && back) SwitchHalves(front, back); taker = nearTeam[Mathf.Clamp(m.tk - 1, 0, 1)]; PicksTaken++; }
                else
                {
                    // (a shot that names nobody: pick here, as one phone for both of a team did)
                    if (!front || !back) return;
                    var f = front.transform.position;
                    bool net = TennisDoubles.NetPlayerTakes(BallPosition, BallVelocity, BallSpin, new Vector2(f.x, f.z), HalfOf(front), false, out bool swap);
                    if (swap) SwitchHalves(front, back);
                    taker = net ? front : back;
                }
                if (taker && taker != Player) { Player = taker; moveVelocity = Vector2.zero; LateralSpeed = 0; trackedAssistVelocity = 0; StartReading(); }
            }
            else if (m.tk > 0)
            {
                var front = farFront; var back = front == farTeam[0] ? farTeam[1] : farTeam[0];
                if (m.sw && front && back) SwitchHalves(front, back);
                var taker = farTeam[Mathf.Clamp(m.tk - 1, 0, 1)];
                if (taker != Opponent) { Opponent = taker; predictedOpponentX = taker.transform.position.x; }
                PicksTaken++;
            }
            doublesPickedShot = RallyShots; doublesPickedIncoming = incoming;
        }

        // ---------------------------------------------------------------- our teammate's hero, played on their phone

        // their serve: their toss as their phone threw it (our court frame: the same as theirs), when it left the hand
        bool mateTossed; Vector3 mateTossOrigin, mateTossDrift, mateServeHeldAt; double mateTossAt; float mateTossFall = 9.81f;
        float MateTossAge => (float)Math.Max(0, (VersusClock - mateTossAt) * TennisRules.ServePace);
        float MateCatchAt => TennisRules.ServeCatch + Mathf.Sqrt(2 * TossTop / mateTossFall) - TennisRules.ServeApex;
        Vector3 MateToss(float t)
        {
            float fall = t - TennisRules.ServeApex;
            float y = fall <= 0 ? 9.81f * TennisRules.ServeApex * t - 4.905f * t * t : TossTop - .5f * mateTossFall * fall * fall;
            return mateTossOrigin + mateTossDrift * t + new Vector3(0, y, 0);
        }

        /// Where our teammate's live hero is (their pose, as their phone has it), lined up as the ball arrives the way their game does.
        void UpdateRemoteMate(float dt)
        {
            var pose = PoseOf(Player);
            if (pose == null) { LateralSpeed = 0; moveVelocity = Vector2.zero; return; }
            float age = Mathf.Clamp((float)(VersusClock - pose.t), 0, .22f);
            Vector3 target = new(pose.x + pose.vx * age, .035f, pose.z + pose.vz * age);
            if (Flow == Phase.Rally && incoming && BallVelocity.z < -.5f && Player.SweetSpot)
            {
                float toArrive = TimeToPlane(Player.transform.position.z + .65f);
                if (toArrive > -.05f && toArrive < .55f)
                {
                    Vector3 arrive = PredictBall(Mathf.Max(0, toArrive));
                    bool backhand = Player.Swinging ? Player.Backhand : (arrive.x < Player.transform.position.x) != Player.LeftHanded;
                    var kind = Player.Swinging ? Player.Kind : TennisActor.Stroke.Drive;
                    float lineX = arrive.x - (Player.ContactPoint(kind, backhand) - Player.transform.position).x;
                    float w = 1 - Mathf.Clamp01(toArrive / .55f);
                    if (Mathf.Abs(lineX - target.x) < 1.6f) target.x = Mathf.Lerp(target.x, lineX, w * w * (3 - 2 * w));
                }
            }
            Vector3 current = Player.transform.position;
            Vector3 next = (target - current).sqrMagnitude > 9 ? target : Vector3.Lerp(current, target, 1 - Mathf.Exp(-dt * 30f));
            next.y = current.y;
            Player.transform.position = next;
            LateralSpeed = pose.vx; moveVelocity = new Vector2(pose.vx, pose.vz);
        }

        /// Our teammate starts a stroke: the clip their screen shows, caught up for the trip, paced so their strings meet the ball here.
        /// (`beside`, 12-04: their own hero while ours is the live one here, MateSwingBeside; else the live player, theirs)
        void MateSwing(VersusMessage m, TennisActor beside = null)
        {
            var hero = beside ? beside : Player;
            var kind = (TennisActor.Stroke)m.kind;
            if (hero.Swinging && !hero.Provisional) return;
            if (hero.Swinging) hero.CancelSwing();
            hero.Swing(Mathf.Max(.1f, m.power), m.bh, kind, m.prov);
            MateSwings++;
            float late = (float)Math.Max(0, VersusClock - m.t) * SpeedScale;
            if (late > 0) hero.AdvanceSwing(Mathf.Max(0, Mathf.Min(late, hero.TimeToContact - .02f)));
            if (kind == TennisActor.Stroke.Serve) { if (mateTossed) PlanMateServeContact(); return; }
            if (Flow == Phase.Rally && incoming && BallVelocity.z < -.5f)
            {
                float natural = hero.TimeToContact;
                float lead = PlanContact(hero, natural * .6f, Mathf.Min(natural * 1.6f, .45f), out Vector3 meet);
                hero.PaceToContact(lead); hero.GuideContact(meet, lead);
            }
        }

        void MateTossStart(VersusMessage m)
        {
            if (Flow != Phase.PlayerServeHold && Flow != Phase.PlayerServeToss) return;
            mateTossed = true; mateTossOrigin = m.p; mateTossDrift = m.d; mateTossAt = m.t; mateTossFall = VersusWire.TossFall(m.fall);
            heldThisContact = holdingForRemote = false;
        }

        void PlanMateServeContact()
        {
            float now = MateTossAge, best = float.MaxValue, lead = TennisBall.Step;
            Vector3 aim = Player.AuthoredContact;
            for (float t = TennisBall.Step; t <= 1.6f; t += TennisBall.Step)
            {
                float d = (MateToss(now + t) - aim).sqrMagnitude;
                if (d < best) { best = d; lead = t; }
            }
            Player.PaceToContact(lead, .05f);
            Player.GuideContact(MateToss(now + lead), lead);
        }

        /// Our teammate serving: bouncing the ball and winding up as their phone says, then their toss, held on their strings for their shot.
        void MateServeStep(float dt)
        {
            previousBall = BallPosition; BallVelocity = Vector3.zero;
            var pose = PoseOf(Player);
            if (!mateTossed)
            {
                float windStart = TennisRules.ServeTossDelay - TennisServeRoutine.WindUp;
                float routine = 0, prepare = 0;
                if (pose != null && pose.held)
                {
                    float age = Mathf.Clamp((float)(VersusClock - pose.t), 0, .2f) * TennisRules.ServePace;
                    if (pose.wind < 0) routine = pose.walk ? 0 : Mathf.Min(Mathf.Repeat(pose.pt + age, windStart + .6f), windStart - .001f);
                    else
                    {
                        float wind = pose.wind + age;
                        routine = windStart + TennisServeRoutine.WindUp * Mathf.Clamp01(wind / TennisRules.ServeWindUp);
                        prepare = Mathf.Clamp01(wind / TennisRules.ServeWindUp) * .4f;
                    }
                }
                TennisServeRoutine.Pose(Player, routine, out Vector3 held, out Vector3 palm);
                BallPosition = held; Player.ReachTossHand(palm, 1); Player.Prepare(prepare, false, true);
                // one shared TV (nearby): this half is our teammate's whole view, so their toss meter runs under their feet, as on
                // their own screen (the rival's: RemoteServeStep)
                if (VersusSplit && tossMeter)
                {
                    if (pose != null && pose.held && pose.wind < 0 && !pose.walk) tossMeter.RunAt(Player.transform.position, pose.pt + Mathf.Clamp((float)(VersusClock - pose.t), 0, .2f) * TennisRules.ServePace);
                    else if (tossMeter.gameObject.activeSelf) tossMeter.Hide();
                }
                if (VersusSplit && hud) hud.ShowServeMeter(false);
                mateServeMeterLocked = false;
                return;
            }
            float tossAge = MateTossAge;
            if (VersusSplit) MateServeMeter(tossAge);
            if (Player.Swinging && Player.Kind == TennisActor.Stroke.Serve && !Player.Provisional && Player.SweetSpot
                && Player.ContactAge >= TennisRules.SweetTime - .02f && (!heldThisContact || holdingForRemote))
            {
                if (!heldThisContact)
                {
                    heldThisContact = holdingForRemote = true; holdSince = VersusClock; VersusHolds++; MateHolds++;
                    Vector3 shown = ball ? ball.position : BallPosition, strings = Player.SweetSpot.position + Vector3.forward * (TennisRules.BallRadius * 1.2f);
                    mateServeHeldAt = strings; versusBallOffset = shown - strings; versusBallOffsetAt = Time.unscaledTime;
                }
                if (VersusClock - holdSince <= RemoteHoldMax) { BallPosition = previousBall = mateServeHeldAt; Player.ReachTossHand(Vector3.zero, 0); return; }
                holdingForRemote = false;
            }
            BallPosition = MateToss(tossAge);
            Player.ReachTossHand(TennisServeRoutine.TossPalm(Player, tossAge), Player.Swinging ? 0 : 1);
            if (!Player.Swinging) Player.Prepare(Mathf.Clamp01(.4f + .6f * tossAge / TennisRules.ServeApex), false, true);
            if (tossAge > MateCatchAt + 1f) mateTossed = false;   // their catch never came: back in the hand
        }

        /// Our teammate's serve power bar on one shared TV (their half: TennisHud's serve meter), filled by their toss and stopped where
        /// it was when their serve starts, as the rival's is on the other half (UpdateRivalServeMeter).
        bool mateServeMeterLocked;
        void MateServeMeter(float tossAge)
        {
            if (tossMeter && tossMeter.gameObject.activeSelf) tossMeter.Hide();
            if (!hud) return;
            float power = TennisRules.ServePowerAt(tossAge - TennisRules.ServeApex);
            if (!mateServeMeterLocked && Player.Swinging && Player.Kind == TennisActor.Stroke.Serve && !Player.Provisional)
            { hud.LockServeMeter(power, false); mateServeMeterLocked = true; return; }
            hud.ShowServeMeter(true); MateMeterFrames++;
            if (!mateServeMeterLocked) hud.SetServeMeter(power, tossAge < TennisRules.ServeApex);
        }
        /// Frames our teammate's serve power bar was shown on one shared TV (tests).
        public int MateMeterFrames { get; private set; }

        /// The ball has reached our teammate's racket (or their hitting line while they swing): it waits on their strings for their
        /// phone's shot, no longer than a message takes. True while it waits.
        bool VersusHoldForMate()
        {
            if (!incoming || Flow != Phase.Rally) return false;
            if (holdingForRemote)
            {
                if (VersusClock - holdSince <= RemoteHoldMax) return true;
                holdingForRemote = false;   // their phone sent no shot: they missed, and their call follows
                return false;
            }
            if (heldThisContact || !Player.Swinging || !Player.SweetSpot || BallVelocity.z >= -.5f) return false;
            float age = Player.ContactAge - TennisRules.SweetTime;
            Vector3 onStrings = Player.SweetSpot.position + Vector3.forward * (TennisRules.BallRadius * 1.2f);
            float gap = Vector3.Distance(onStrings, BallPosition);
            bool atContact = !Player.Provisional && age >= -.05f && age <= .14f && gap <= 1.2f;
            bool atLine = BallPosition.z <= Player.transform.position.z + .65f && Mathf.Abs(BallPosition.x - Player.transform.position.x) < 2.4f && gap <= 2f;
            if (!atContact && !atLine) return false;
            holdingForRemote = heldThisContact = true; holdSince = VersusClock; VersusHolds++; MateHolds++;
            if (gap <= 2f)
            {
                Vector3 shown = ball ? ball.position : BallPosition;
                BallPosition = previousBall = onStrings;
                versusBallOffset = shown - onStrings; versusBallOffsetAt = Time.unscaledTime;
            }
            contactHitter = Player;
            return true;
        }

        /// Our teammate's shot (or serve) left their strings: the ball as their phone launched it, going to the other team, flown on to now.
        void MateHit(VersusMessage m)
        {
            if (Flow == Phase.PointOver || Flow == Phase.MatchOver) return;
            if (holdingForRemote) VersusHeldSeconds += (float)(VersusClock - holdSince);
            holdingForRemote = heldThisContact = false;
            Vector3 shown = ball ? ball.position : BallPosition;
            if (m.srv) { mateTossed = false; Player.ReachTossHand(Vector3.zero, 0); MateServes++; }
            int shots = RallyShots;
            Flow = Phase.Rally; phaseTimer = 0; faultDelay = 0; resetTimer = 0;
            BallPosition = previousBall = m.p; BallVelocity = m.v; BallSpin = m.spin; ballCurve = m.curve; bounceRestitution = m.rest;
            incoming = false; consumedStroke = true; bounces = 0; opponentShot = default; sinceStrike = 0; opponentMissReason = null;
            serveInFlight = m.srv; serveFromNearSide = true; serveLaunchPending = false; pending.Active = false;
            RallyShots = m.srv ? 1 : shots + 1;
            ultimateBall = m.ult; flightGrade = (Timing)m.grade; flightSuper = m.sup || m.ult;
            if (ballTrail) { ballTrail.startWidth = m.ult ? .45f : .12f; ballTrail.startColor = TennisRules.ContactColor((Timing)m.grade); }
            if (fx) fx.OpponentContact(m.p, m.ult);
            if (sounds) sounds.Hit((Timing)m.grade, Mathf.Clamp01(m.power), m.smash);
            contactHitter = Player; MateHits++;
            DoublesTakeFromHit(m, false);
            Opponent.SplitStep();
            float late = (float)Math.Max(0, VersusClock - m.t);
            float ahead = FlownOn(late) * SpeedScale;
            for (; ahead >= TennisBall.Step && Flow == Phase.Rally; ahead -= TennisBall.Step) SimulateBall(TennisBall.Step);
            previousBall = BallPosition;
            versusBallOffset = shown - BallPosition; versusBallOffsetAt = Time.unscaledTime;
            if (versusBallOffset.sqrMagnitude > 25) versusBallOffset = Vector3.zero;
        }

        // ---------------------------------------------------------------- every phone ready, a phone gone quiet

        /// The other phones in the match now (people, not gone quiet).
        IEnumerable<int> PeerSeats() { for (int s = 0; s < 4; s++) if (s != VersusSeat && seatHuman[s] && !seatAway[s]) yield return s; }

        void SeatReady(VersusMessage m)
        {
            if (m.s < 0 || m.s > 3) return;
            seatReadyMax[m.s] = Math.Max(seatReadyMax[m.s], m.n); seatReadyLatest[m.s] = m.n; seatReadySum[m.s] = m.sum; seatCap[m.s] = m.cap;
        }
        void ClearReadies() { for (int s = 0; s < 4; s++) { seatReadyLatest[s] = seatReadyMax[s] = -2; seatReadySum[s] = 0; } }
        /// Every other phone has finished the intro (or said so for a later point).
        bool PeersStarted(long start) { foreach (int s in PeerSeats()) if (seatReadyMax[s] < start) return false; return true; }
        /// Every other phone is ready for `point` with our score (agree), and whether one is ahead of us or ready with another score.
        bool PeersReady(long point, int sum, out bool ahead)
        {
            bool all = true; ahead = false;
            foreach (int s in PeerSeats())
            {
                bool agrees = seatReadyLatest[s] == point && (seatReadySum[s] == 0 || seatReadySum[s] == sum);
                if (agrees) continue;
                all = false;
                if (seatReadyLatest[s] >= point) ahead = true;
            }
            return all;
        }
        /// The phone whose score stands when phones disagree: the host's; with more than two phones, the lowest seat still playing.
        bool TeamsAuthority { get { for (int s = 0; s < 4; s++) if (SeatPlays(s)) return s == VersusSeat; return true; } }

        /// More than two phones: notice a phone gone quiet (its teammate plays for it from now; both of the other team gone: the CPU).
        void TeamsAwayStep()
        {
            for (int s = 0; s < 4; s++)
            {
                if (s == VersusSeat || !seatHuman[s] || seatAway[s]) continue;
                double quiet = VersusClock - seatHeard[s];
                if (quiet > RivalAwayAfter) SeatGone(s, $"silent {quiet:0.0} s");
            }
        }

        void SeatGone(int s, string why)
        {
            if (seatAway[s]) return;
            seatAway[s] = true; seatBack[s] = false; seatAwaySince[s] = VersusClock; SeatTakeovers++;
            holdingForRemote = heldThisContact = false;
            if (Player && Player.Swinging && Player.Provisional && Drives(Player) && FromSeat(Player, s)) Player.CancelSwing();
            string name = seatName[s] ?? "A player";
            bool mate = s % 2 == VersusTeam;
            int other = SeatOf(s % 2, 1 - s / 2);
            Debug.Log($"[Versus] seat {s} ({name}) is away ({why}): " + (mate ? "this phone plays their hero" : SeatPlays(other) ? $"seat {other} plays their hero" : "the CPU plays their team"));
            if (!mate && !SeatPlays(other)) { TakeOverRival(why); return; }
            string line = mate ? "YOU PLAY FOR THEM UNTIL THEY'RE BACK" : $"{(seatName[other] ?? "THEIR PARTNER").ToUpperInvariant()} PLAYS FOR THEM";
            if (hud) hud.ShowNotice($"{name} disconnected", line);
        }
        bool FromSeat(TennisActor a, int s) => TeamSlotOf(a, out int team, out int slot) && SeatOf(team, slot) == s;

        /// A quiet phone was heard from again (or asks for the score): its hero goes back to it at the next point.
        void SeatHeardAgain(int s, VersusMessage m)
        {
            if (s < 0 || s > 3 || s == VersusSeat) return;
            seatHeard[s] = VersusClock;
            if (!seatAway[s]) return;
            if (m.k == "syncRequest" || (m.k == "pose" && m.t > seatAwaySince[s] + .5)) seatBack[s] = true;
        }

        /// At a point's ready check: the phones heard from again get their heroes back; the score goes to them from the phone whose
        /// score stands. True when someone came back.
        bool TeamsHandBack()
        {
            bool any = false;
            for (int s = 0; s < 4; s++)
            {
                if (!seatBack[s]) continue;
                seatBack[s] = seatAway[s] = false; seatHeard[s] = VersusClock; any = true; SeatHandBacks++;
                seatReadyLatest[s] = seatReadyMax[s] = -2; seatReadySum[s] = 0;
                if (s % 2 != VersusTeam && VersusRivalByCpu) { VersusRivalByCpu = false; rivalBackPending = false; ShowRivalByCpu(false); }
                if (hud) hud.ShowNotice($"{seatName[s] ?? "A player"} is back", "NEXT POINT IS THEIRS AGAIN");
                Debug.Log($"[Versus] seat {s} is back: its hero is theirs again from point {versusPoint}");
            }
            if (any && TeamsAuthority)
            {
                localReadySent = Math.Min(localReadySent, versusPoint - 1); handedBackAt = VersusClock;
                VersusSend(new VersusMessage { k = "sync", n = versusPoint, score = JsonUtility.ToJson(match), reason = "handback", sum = VersusScoreSum });
            }
            return any;
        }
    }
}
