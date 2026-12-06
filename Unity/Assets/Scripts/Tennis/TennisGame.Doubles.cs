using UnityEngine;

namespace GolfArcade.Tennis
{
    /// 12-02 DOUBLES (Adnan: "for tennis create a doubles set up, where we use doubles rules, lines, etc."): two a side, the Wii Sports way.
    /// The match keeps its two "live" actors — Player (the near team's) and Opponent (the far team's) — and everything that plays the
    /// ball (the swing, the contact, the rival's decision, the serve) goes on working on them unchanged. Doubles adds a second actor to
    /// each team and moves the live role between the two: the server or the receiver as a point starts (TennisDoubles.Rotation), and
    /// then, each time the ball is struck, whichever of the two the ball is coming to (TennisDoubles.NetPlayerTakes). The other one keeps
    /// its place in the formation, one up and one back. You swing for whichever of your team is up, as in Wii Sports; the camera stays
    /// behind your team. Rally balls may land in the tramlines (TennisDoubles.BounceIsIn); a serve keeps to the singles box.
    /// Online (12-02, TennisGame.Versus): each phone's team is its player and a partner they swing for, against the other phone's two.
    /// 12-03 (TennisGame.Teams): up to four phones, one per player; a missing person's hero is the partner their teammate swings for.
    /// The phone that hits picks who of the other team takes the ball, and says so with its shot; every phone applies the same pick.
    public sealed partial class TennisGame
    {
        /// Two a side (set before ConfigureMatch: NativeSportsSession "doubles", or SetDoubles).
        public bool Doubles { get; private set; }
        /// Each team's two actors by slot: [0] the team's first player (seats 0 and 1 online, the far team's rival offline), [1] the
        /// second (seats 2 and 3 online, else the partner). The player's own hero is nearTeam[mySlot]: slot 0 but on seats 2 and 3.
        readonly TennisActor[] nearTeam = new TennisActor[2], farTeam = new TennisActor[2];
        int mySlot;
        TennisDoubles.Rotation rotation;
        /// The net player of each team this point (the server's and the receiver's partners).
        TennisActor nearFront, farFront;
        /// Shots already given a taker (RallyShots when the ball was last handed to a side).
        int doublesPickedShot = -1; bool doublesPickedIncoming;
        bool doublesStepped;
        readonly System.Collections.Generic.Dictionary<TennisActor, float> partnerSpeed = new();
        /// Each player's half for this point, in its team's frame (+1 right, -1 left): they keep to it, switching only when the back
        /// player runs across for a ball deep in the net player's half.
        readonly System.Collections.Generic.Dictionary<TennisActor, int> half = new();
        /// A player's half in its team's frame (0: not in doubles).
        public int HalfOf(TennisActor a) => a && half.TryGetValue(a, out int h) ? h : 0;
        /// The net player of each team this point.
        public TennisActor NearNetPlayer => Doubles ? nearFront : null;
        public TennisActor FarNetPlayer => Doubles ? farFront : null;
        /// The partners' looks (TennisRoster keys): yours, and the rival's.
        public string PartnerKey { get; private set; }
        public string RivalPartnerKey { get; private set; }
        /// The partners' names on the scoreboard (a CPU partner's key, or the person playing it online).
        string partnerName, rivalPartnerName;
        public TennisActor NearPartner => nearTeam[1 - mySlot];
        public TennisActor FarPartner => farTeam[1];
        /// The near team's actor that is not live this ball, and the far team's (for tests and the HUD).
        public TennisActor NearIdle => Doubles ? (nearTeam[0] == Player ? nearTeam[1] : nearTeam[0]) : null;
        public TennisActor FarIdle => Doubles ? (farTeam[0] == Opponent ? farTeam[1] : farTeam[0]) : null;
        /// The player's own hero (the one they dressed in the locker), whoever is live.
        public TennisActor OwnHero => Doubles && nearTeam[mySlot] ? nearTeam[mySlot] : Player;
        public TennisDoubles.Rotation DoublesRotation => rotation;

        /// Turn doubles on (with the partners' looks) or off. Before ConfigureMatch, which then starts the match two a side.
        public void SetDoubles(bool on, string partnerKey = null, string rivalPartnerKey = null)
        {
            if (on && networkConfigured) on = false;   // (the old host-rules link is one a side; versus plays doubles)
            if (!on) { if (Doubles) EndDoubles(); return; }
            Doubles = true;
            DoublesHome();
            mySlot = 0;
            PartnerKey = TennisRoster.Find(partnerKey) != null ? partnerKey : (FemalePlayer ? "Dex" : "Lina");
            RivalPartnerKey = TennisRoster.Find(rivalPartnerKey) != null ? rivalPartnerKey : "Tama";
            partnerName = PartnerKey; rivalPartnerName = RivalPartnerKey;
            if (nearTeam[1]) Destroy(nearTeam[1].gameObject);
            if (farTeam[1]) Destroy(farTeam[1].gameObject);
            nearTeam[1] = MakePartner(TennisRoster.Find(PartnerKey), true);
            farTeam[1] = MakePartner(TennisRoster.Find(RivalPartnerKey), false);
            DoublesCapture();
        }

        TennisActor MakePartner(TennisRoster look, bool near)
        {
            var a = new GameObject((near ? "Partner — " : "Rival partner — ") + look.Key).AddComponent<TennisActor>();
            a.transform.SetPositionAndRotation(new Vector3(near ? -2.3f : 2.3f, .035f, near ? -TennisDoubles.NetPlayerDepth : TennisDoubles.NetPlayerDepth),
                near ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
            a.Build(look.Female, look.Skin, false, look.Key);
            if (!near) a.Motion = TennisActor.Style.Rival;
            var hero = TennisHeroSetup.Attach(this, a, near);
            if (hero) HeroKit.Apply(hero, look.HeroLook);
            if (fx) HookActorFx(a);
            var s = TennisLook.AddContactShadow(a.transform, HeroShoeShape.Presence ? .62f : .55f, HeroShoeShape.Presence ? .70f : .45f); s.HeightOverride = 0; s.Surface = a.transform;
            return a;
        }

        void EndDoubles()
        {
            DoublesHome();
            if (nearTeam[1 - mySlot]) Destroy(nearTeam[1 - mySlot].gameObject);
            if (farTeam[1]) Destroy(farTeam[1].gameObject);
            nearTeam[0] = nearTeam[1] = farTeam[0] = farTeam[1] = null; nearFront = farFront = null;
            partnerSpeed.Clear(); half.Clear(); heroPose.Clear(); heroSentAt.Clear(); mySlot = 0;
            Doubles = false;
        }

        /// Puts each team's own actor back in the live roles (before anything rebuilds Player or Opponent).
        void DoublesHome()
        {
            if (nearTeam[mySlot]) Player = nearTeam[mySlot];
            if (farTeam[0]) Opponent = farTeam[0];
        }
        /// Takes Player and Opponent as each team's own actor (after ConfigureMatch or SelectCharacter has rebuilt them) and starts the
        /// serving order with the match.
        void DoublesCapture()
        {
            if (!Doubles) return;
            nearTeam[mySlot] = Player; farTeam[0] = Opponent;
            rotation = TennisDoubles.Rotation.Start(match.PlayerServes);
            rotation.SetsPlayed = match.PlayerSets + match.OpponentSets;
            doublesPickedShot = -1;
            if (hud)
            {
                string me = Versus && !string.IsNullOrEmpty(hud.PlayerName) && !hud.PlayerName.Contains("&") ? hud.PlayerName : "YOU";
                hud.PlayerName = me + " & " + partnerName.ToUpperInvariant();
                string rival = Versus ? VersusRivalName.ToUpperInvariant() : hud.OpponentName; if (string.IsNullOrEmpty(rival) || rival.Contains("&")) rival = "RIVAL";
                hud.OpponentName = rival + " & " + rivalPartnerName.ToUpperInvariant();
                hud.EventLabel = Versus ? "VERSUS  ·  DOUBLES" : "EXHIBITION  ·  DOUBLES";
            }
        }

        /// A point starts: the next server by the order, the receiver for this court, everyone in their places.
        void DoublesBeginPoint()
        {
            if (!Doubles || !nearTeam[0] || !nearTeam[1] || !farTeam[0] || !farTeam[1]) return;
            rotation.Follow(match);
            bool nearServes = match.PlayerServes, deuce = match.DeuceCourt;
            int receiver = rotation.Receiver(deuce);
            var nearLive = nearTeam[nearServes ? rotation.ServingSlot : receiver];
            var farLive = farTeam[nearServes ? receiver : rotation.ServingSlot];
            Player = nearLive; Opponent = farLive;
            nearFront = nearTeam[0] == nearLive ? nearTeam[1] : nearTeam[0];
            farFront = farTeam[0] == farLive ? farTeam[1] : farTeam[0];
            moveVelocity = Vector2.zero; LateralSpeed = 0; trackedAssistVelocity = 0;
            doublesPickedShot = 0; doublesPickedIncoming = !nearServes;
            // the partners in their places for the serve; the live two are placed by BeginPoint, the far one here as well (it walks to
            // its mark in singles, but in doubles it may have been at the net a moment ago)
            var nearSpot = TennisDoubles.PartnerStart(nearServes, deuce);
            var farSpot = TennisDoubles.PartnerStart(!nearServes, deuce);
            // each on its own half: the partners on the other half from the server and the receiver
            half[nearFront] = nearSpot.x > 0 ? 1 : -1; half[Player] = -half[nearFront];
            half[farFront] = farSpot.x > 0 ? 1 : -1; half[Opponent] = -half[farFront];
            Place(nearFront, new Vector3(nearSpot.x, .035f, nearSpot.y));
            Place(farFront, new Vector3(-farSpot.x, .035f, -farSpot.y));
            Place(Opponent, new Vector3(nearServes ? TennisRules.ReceiverStanceX(true, deuce) : TennisRules.ServerStanceX(false, deuce), .035f,
                nearServes ? 11.2f : TennisRules.ServeDepth));
            foreach (var a in new[] { nearFront, farFront })
            {
                a.GetComponentInChildren<HeroTennisDriver>()?.ResetForPoint();
                a.Prepare(0, false); a.ReachTossHand(Vector3.zero, 0);
            }
            Opponent.GetComponentInChildren<HeroTennisDriver>()?.ResetForPoint();
            partnerSpeed.Clear();
        }
        static void Place(TennisActor a, Vector3 at) { if (a) a.transform.position = at; }

        /// Each fresh shot goes to one player of the side it is heading for: the net player if it passes them in reach before the
        /// bounce, else the back player. (A serve stays with the receiver chosen as the point began.)
        void DoublesPick()
        {
            if (!Doubles || Flow != Phase.Rally || !nearTeam[1] || !farTeam[1]) return;
            if (RemoteRival) return;   // (online the phone that hits picks, and its shot says who: DoublesPickFar, DoublesTakeFromHit)
            if (RallyShots == doublesPickedShot && incoming == doublesPickedIncoming) return;
            doublesPickedShot = RallyShots; doublesPickedIncoming = incoming;
            bool serve = serveInFlight;
            if (incoming)
            {
                var front = nearFront; var back = front == nearTeam[0] ? nearTeam[1] : nearTeam[0];
                var f = front.transform.position;
                bool net = TennisDoubles.NetPlayerTakes(BallPosition, BallVelocity, BallSpin, new Vector2(f.x, f.z), HalfOf(front), serve, out bool swap);
                if (swap) SwitchHalves(front, back);
                var taker = serve ? Player : net ? front : back;
                if (taker != Player) { Player = taker; moveVelocity = Vector2.zero; LateralSpeed = 0; trackedAssistVelocity = 0; StartReading(); }
            }
            else DoublesPickFar(serve, out _, out _);
        }
        /// The far team's taker for the ball we have just sent them (the near team's shot): their net player if it passes them in reach
        /// before the bounce, else their back player. Returns the taker's slot (-1: none), and whether the two swapped halves.
        int DoublesPickFar(bool serve, out TennisActor taker, out bool swap)
        {
            taker = null; swap = false;
            if (!farFront || !farTeam[0] || !farTeam[1]) return -1;
            var front = farFront; var back = front == farTeam[0] ? farTeam[1] : farTeam[0];
            var f = front.transform.position;
            // in the far team's own frame (mirrored), where the ball comes toward -z as it does for the near team
            var ball = new Vector3(-BallPosition.x, BallPosition.y, -BallPosition.z);
            var v = new Vector3(-BallVelocity.x, BallVelocity.y, -BallVelocity.z);
            bool net = TennisDoubles.NetPlayerTakes(ball, v, BallSpin, new Vector2(-f.x, -f.z), HalfOf(front), serve, out swap);
            if (swap) SwitchHalves(front, back);
            taker = serve ? Opponent : net ? front : back;
            if (taker != Opponent) { Opponent = taker; predictedOpponentX = taker.transform.position.x; }
            doublesPickedShot = RallyShots; doublesPickedIncoming = incoming;
            return taker == farTeam[0] ? 0 : 1;
        }
        /// The back player has gone across for a ball deep on the net player's half: they swap halves (the net player moves over).
        void SwitchHalves(TennisActor a, TennisActor b)
        {
            int h = HalfOf(a); half[a] = HalfOf(b); half[b] = h; Switches++;
            lastSwitchA = a; lastSwitchB = b; lastSwitchShot = RallyShots;   // (12-04: a shot that is replaced takes its switch back, VersusHitStands)
        }
        /// Times a team switched halves (tests).
        public int Switches { get; private set; }

        /// Where a player of either team goes back to between shots, in world x/z: its place in the formation on its own half.
        Vector2 DoublesHome(TennisActor a)
        {
            bool near = a == nearTeam[0] || a == nearTeam[1];
            float s = near ? 1 : -1;
            bool front = a == (near ? nearFront : farFront);
            var spot = front ? TennisDoubles.NetPosition(HalfOf(a), BallPosition.x * s) : TennisDoubles.BackPosition(HalfOf(a), BallPosition.x * s);
            return new Vector2(spot.x * s, spot.y * s);
        }
        /// The live near player's recovery spot (MovePlayer, when the ball is going away): its home in the formation, not the centre mark.
        Vector2 DoublesRecovery(Vector2 singles) => Doubles && nearFront ? DoublesHome(Player) : singles;
        /// The live far player's recovery x (UpdateOpponent, while the ball is going away).
        float DoublesRecoveryX(float singles) => Doubles && farFront ? DoublesHome(Opponent).x : singles;

        /// Where the far side's live player goes back to between shots: the net for a net player, else the baseline.
        float DoublesHomeZ(TennisActor a) => Doubles && a == farFront && a.transform.position.z < 8f ? TennisDoubles.NetPlayerDepth : 11.2f;

        /// The two who are not live this ball: each to its place in the formation, facing the ball, ready.
        void DoublesStep(float dt)
        {
            if (!Doubles) return;
            doublesStepped = true;
            StepPartner(NearIdle, true, dt);
            StepPartner(FarIdle, false, dt);
        }
        void StepPartner(TennisActor a, bool near, float dt)
        {
            if (!a) return;
            var live = near ? Player : Opponent;
            Vector3 at = a.transform.position;
            // the team's frame: x across, z toward its own baseline negative
            float s = near ? 1 : -1;
            float ballX = BallPosition.x * s;
            Vector2 goal;
            var told = RemoteDriven(a) ? PoseOf(a) : null;
            // another phone plays it: where its pose says, in that team's own frame (what the sending phone drew as its near side;
            // 12-03: this was mirrored twice, putting the other team's idle player on our side of the net)
            if (told != null) goal = new Vector2(told.x, told.z);
            else if (Serving) goal = TennisDoubles.PartnerStart(near ? match.PlayerServes : !match.PlayerServes, match.DeuceCourt);
            else if (Flow == Phase.Rally)
            {
                // one up, one back, each on its own half, shifting across with the ball
                bool front = a == (near ? nearFront : farFront);
                goal = front ? TennisDoubles.NetPosition(HalfOf(a), ballX) : TennisDoubles.BackPosition(HalfOf(a), ballX);
                // 12-04: it goes for a ball coming by within its reach on its own half too, clear of where the live one is heading
                if (near && DoublesOpenBall && Drives(a))
                {
                    var p = Player.transform.position;
                    Vector2 liveGoal = Drives(Player) ? MoveGoal : new Vector2(p.x, p.z);
                    if (TennisDoubles.CoverSpot(BallPosition, BallVelocity, BallSpin, new Vector2(at.x, at.z), HalfOf(a), liveGoal,
                        TennisRules.RunSpeed * .85f, out Vector2 cover)) { goal = cover; CoverSteps++; }
                }
            }
            else goal = new Vector2(at.x * s, at.z * s);
            Vector3 target = new Vector3(goal.x * s, at.y, goal.y * s);
            float top = Serving ? 2.4f : TennisRules.RunSpeed * .85f;
            partnerSpeed.TryGetValue(a, out float speed);
            float distance = Vector2.Distance(new Vector2(at.x, at.z), new Vector2(target.x, target.z));
            speed = Mathf.MoveTowards(speed, Mathf.Min(top, Mathf.Sqrt(2 * TennisRules.Deceleration * distance)), dt * TennisRules.Acceleration);
            partnerSpeed[a] = speed;
            Vector3 next = Vector3.MoveTowards(at, target, speed * dt);
            float lateral = (next.x - at.x) / dt, forward = (next.z - at.z) / dt;
            a.transform.position = next;
            a.LookAt(Flow == Phase.Rally || Serving ? BallPosition : (near ? Opponent : Player).transform.position + Vector3.up * 1.4f, 1);
            if (!a.Swinging) a.Prepare(0, false);
            a.ReachTossHand(Vector3.zero, 0);
            a.Upright = 0;
            if (near) a.Advance(dt, lateral, forward); else a.Advance(dt, -lateral);
        }

        /// The idle two drawn with the live two (PoseActors), and kept alive on frames nothing was simulated (the intro, the set-up).
        void DoublesPose()
        {
            if (!Doubles) return;
            if (!doublesStepped) { foreach (var a in new[] { NearIdle, FarIdle }) if (a) { a.Upright = Player ? Player.Upright : 0; a.Tick(Time.deltaTime, 0); } }
            else foreach (var a in new[] { NearIdle, FarIdle }) if (a) a.Pose();
            doublesStepped = false;
        }

        /// Both of a team share the point: the idle two react with the live two.
        void DoublesReact(bool toNear, TennisActor.Moment moment)
        {
            if (!Doubles) return;
            if (NearIdle) NearIdle.React(toNear, moment);
            if (FarIdle) FarIdle.React(!toNear, moment);
        }

        // ---------------------------------------------------------------- 12-04: either partner may hit

        /// 12-04 (Adnan: "both characters should go after the ball if possible and be able to swing at it, if its directed towards one
        /// character and the other goes for it the one in the back can't swing"). The pick (DoublesPick) was a permission: each ball
        /// went to one partner and only that one could swing at it, even after it had got past them. The pick now only says who is
        /// best placed (the swing cue is timed for them), and:
        ///   - the partner who is not live goes for a ball coming by within its reach on its own half (StepPartner,
        ///     TennisDoubles.CoverSpot), keeping clear of where the live one is heading;
        ///   - a swing is for whichever partner's racket can reach the ball as it is swung (DoublesSwingTaker: the single player's
        ///     own reach and timing rule for each of the two, TennisDoubles.SwingReaches; the first to the ball has it, a tie is your
        ///     own hero's); the other one swings and misses, and nothing more comes of that;
        ///   - a ball that gets past the one it was going to is at once the other's to play (DoublesHandOver);
        ///   - with a phone per player (TennisGame.Teams) each person swings for their own hero whenever it can reach the ball
        ///     (DoublesClaim); if both strike it, the first shot stands on every phone (VersusHitStands).
        /// One ball, one hit: there is still one live player and one stroke that can strike at any moment.
        /// (kill switch: TENNIS_DOUBLES_BOTH=0 is one taker a shot, as before 12-04)
        public static bool DoublesBothHit = System.Environment.GetEnvironmentVariable("TENNIS_DOUBLES_BOTH") != "0";
        /// Times the live role moved to the other partner: for a swing only they could reach, when a ball got past, and (a phone per
        /// player) for a person's own swing; partners' swings that were only a miss; steps a partner spent going for a ball (tests).
        public int SwingTakeovers { get; private set; }
        public int HandOvers { get; private set; }
        public int Claims { get; private set; }
        public int PartnerMissSwings { get; private set; }
        public int CoverSteps { get; private set; }
        /// The ball in play is a rally ball coming to our team that either partner may take. (A serve is the receiver's alone until
        /// it has been returned; with more than two phones every phone in the match must know the rule, TeamsBothHit.)
        bool DoublesOpenBall => DoublesBothHit && Doubles && Flow == Phase.Rally && incoming && !serveInFlight && RallyShots > 1
            && faultDelay <= 0 && nearTeam[0] && nearTeam[1] && (!TeamsLink || TeamsBothHit);

        /// The live role goes to the other partner while the ball is coming. It was watching the ball: no fresh reaction pause.
        /// `cross`: the back player going over for a ball on the net player's half takes that half (as the pick has them do; one
        /// phone's game only: online the halves change only with a shot's pick, the same on every phone).
        void DoublesMakeLive(TennisActor to, bool cross, bool tell)
        {
            var from = Player; if (!to || to == from) return;
            // (a stroke the old one had begun is only a miss now)
            if (from.Swinging && from.Provisional && Drives(from)) from.Confirm(from.Power);
            if (cross && !Versus && from == nearFront && BallPosition.x * HalfOf(to) < -TennisDoubles.MiddleBand) SwitchHalves(from, to);
            Player = to;
            moveVelocity = Vector2.zero; LateralSpeed = 0; trackedAssistVelocity = 0;
            reactionLeft = 0; GoodJump = false; dashing = false; replanIn = 0; plan = default;
            stretchLeft = 0; StretchedSwing = false; TrackingOverhead = false; overheadAttempted = false; queuedOverheadPower = -1;
            swingProven = false; beatenBall = false; catchUpLate = 0; lagApplied = -1;
            partnerSpeed[from] = 0;
            // the other phones: who is up for this ball now (builds before 12-04 do not know the message and go on as they did)
            if (tell && Versus && (Drives(from) || Drives(to))) VersusSend(new VersusMessage { k = "live" }, true, to);
        }

        /// The ball has got past the one it was going to, un-hit, and the other partner is still ahead of it: it is theirs now.
        void DoublesHandOver()
        {
            if (!DoublesOpenBall || pending.Active || BallVelocity.z > -.5f || bounces > 1) return;
            var other = NearIdle; if (!other) return;
            if (!TennisDoubles.PassedTo(BallPosition.z, Player.transform.position.z, other.transform.position.z)) return;
            doublesClaimFrom = null;
            DoublesMakeLive(other, true, true);
            HandOvers++;
        }

        /// A rally swing is starting, on a phone that swings for both partners: it is for whichever one's racket can reach the ball
        /// (TennisDoubles.PartnerTakes). The other goes for it too when the ball is coming by: a swing and a miss.
        void DoublesSwingTaker(float power)
        {
            if (!DoublesOpenBall || pending.Active || TrackingOverhead || BallVelocity.z > -.5f) return;
            var other = NearIdle; if (!other || !Drives(other) || !Drives(Player)) return;
            if (!other.Swinging)
            {
                Vector3 me = Player.transform.position, them = other.transform.position;
                bool mine = TennisDoubles.SwingReaches(BallPosition, BallVelocity, BallSpin, bounceRestitution, bounces, me, MoveGoal, moveVelocity.magnitude, out float myWhen);
                bool theirs = TennisDoubles.SwingReaches(BallPosition, BallVelocity, BallSpin, bounceRestitution, bounces, them, new Vector2(them.x, them.z), 0, out float theirWhen);
                if (TennisDoubles.PartnerTakes(mine, myWhen, theirs, theirWhen, other == OwnHero)) { DoublesMakeLive(other, false, true); SwingTakeovers++; }
            }
            DoublesMissSwing(NearIdle, power);
        }

        /// The partner who is not taking this ball swings at it as well when it is coming by: the swing only, it strikes nothing.
        void DoublesMissSwing(TennisActor a, float power)
        {
            if (!a || a.Swinging || !Drives(a)) return;
            Vector3 at = a.transform.position;
            if (BallPosition.z < at.z - TennisDoubles.PastPlayer) return;
            // (a ball already level with them is there now)
            Vector3 there = BallPosition;
            float until = BallPosition.z <= at.z + .65f ? 0 : TennisDoubles.TimeToDepth(BallPosition, BallVelocity, BallSpin, at.z + .65f, out there, out _);
            if (until < 0 || until > PartnerMissWithin || Mathf.Abs(there.x - at.x) > PartnerMissReach || there.y > 3.2f) return;
            string kind = TennisRules.StrokeFor(there.y, there.z, at.z, Mathf.Abs(there.x - at.x), false);
            if (kind == "LowPickup" || kind == "Running") kind = "Drive";
            a.Swing(Mathf.Max(.3f, power), (there.x < at.x) != a.LeftHanded, StrokeKind(kind), false);
            PartnerMissSwings++;
        }
        /// The partner goes for a ball that will pass within this long (game seconds), this near (metres across).
        const float PartnerMissWithin = .6f, PartnerMissReach = 3.2f;

        /// A phone per player: our teammate's hero is the one the ball is going to, but our own hero's racket can reach it now. This
        /// swing is ours; if it misses, the ball goes on being our teammate's (and theirs to call).
        TennisActor doublesClaimFrom;
        bool DoublesClaim()
        {
            if (!DoublesOpenBall || !TeamsLink || holdingForRemote || BallVelocity.z > -.5f) return false;
            var own = OwnHero; if (!own || own == Player || !Drives(own) || own.Swinging) return false;
            Vector3 at = own.transform.position;
            if (!TennisDoubles.SwingReaches(BallPosition, BallVelocity, BallSpin, bounceRestitution, bounces, at, new Vector2(at.x, at.z), 0, out _)) return false;
            var from = Player;
            DoublesMakeLive(own, false, false);
            doublesClaimFrom = from; Claims++;
            return true;
        }
        /// Our own swing at our teammate's ball is over (DoublesClaim): struck, it is our shot; missed, the ball is our teammate's again.
        void DoublesClaimStep()
        {
            if (!doublesClaimFrom) return;
            if (Player != OwnHero || !incoming || Flow != Phase.Rally) { doublesClaimFrom = null; return; }
            if (pending.Active) return;
            if (Player.Swinging && BallPosition.z >= Player.transform.position.z - TennisDoubles.PastPlayer) return;
            var back = doublesClaimFrom; doublesClaimFrom = null;
            if (back && back != Player && !Drives(back)) DoublesMakeLive(back, false, false);
        }

        /// 12-04 (Adnan: "tennis doubles needs a new camera angle, it is a close 3rd person on the character in the back"): doubles
        /// has its own court view behind the whole team (TennisDoublesCamera), on a TV of its own and on each half of a shared one.
        /// 12-05: three versions of it for Adnan to pick from, TennisDoublesCamera.Version (TENNIS_DOUBLES_CAM=1|2|3; 0 goes back to
        /// singles' chase camera on the back player, as shipped before 12-04).
        public static bool DoublesCourtCamera => TennisDoublesCamera.Version > 0;
        /// The near team is framed by the doubles court view this frame.
        public bool DoublesCourtView => DoublesCourtCamera && Doubles && nearTeam[0] && nearTeam[1];
        /// How quickly the court view follows (per second; the chase camera's is 9): it drifts and widens, it never darts.
        const float DoublesCameraRate = 3.2f;
        float doublesFov, doublesRightFov;

        /// The camera's man: in doubles whichever of your team is further back, so the view stays behind the team when the net
        /// player takes a volley (Wii Sports' court view).
        TennisActor CameraActor
        {
            get
            {
                if (!Doubles || !nearTeam[0] || !nearTeam[1]) return Player;
                return nearTeam[0].transform.position.z <= nearTeam[1].transform.position.z ? nearTeam[0] : nearTeam[1];
            }
        }

        /// The far team's camera man for the other half of one shared TV (TennisGame.Split): whichever of them is further back.
        TennisActor FarCameraActor
        {
            get
            {
                if (!Doubles || !farTeam[0] || !farTeam[1]) return Opponent;
                return farTeam[0].transform.position.z >= farTeam[1].transform.position.z ? farTeam[0] : farTeam[1];
            }
        }

        /// The CPU net player's volley (TennisDoubles.PickVolleyReply): deep past your net player, a lob over them, or back at the net.
        void DoublesRivalVolley(ref Vector3 landing, ref TennisReturnKind kind, ref float speed)
        {
            if (!Doubles || RemoteRival || kind != TennisReturnKind.Drive || !Opponent || Opponent.transform.position.z > 8f) return;
            if (!nearTeam[0] || !nearTeam[1]) return;
            var net = nearTeam[0].transform.position.z > nearTeam[1].transform.position.z ? nearTeam[0] : nearTeam[1];
            if (net.transform.position.z < -7f) return;   // nobody of yours at the net
            var reply = TennisDoubles.PickVolleyReply((float)random.NextDouble());
            if (reply == TennisDoubles.VolleyReply.Duel) return;
            var at = TennisDoubles.PastTheNetPlayer(ref reply, BallPosition, new Vector2(net.transform.position.x, net.transform.position.z), (float)random.NextDouble());
            landing = new Vector3(at.x, landing.y, at.y);
            if (reply == TennisDoubles.VolleyReply.Lob) kind = TennisReturnKind.Lob;
            else speed = Mathf.Min(speed, TennisDoubles.DeepVolleyPace);
        }

        // ---------------------------------------------------------------- online (12-02; 12-03 a phone per player: TennisGame.Teams)

        /// The partner each team plays with online when nobody holds that seat: the same on every phone.
        public static string VersusPartnerKey(int team) => team == 0 ? "Dex" : "Tama";

        /// In or out for a rally ball: the doubles court in doubles.
        /// The sideline rally balls play to: the doubles one (the tramlines' edge) in doubles.
        float CourtSideline => Doubles ? TennisDoubles.HalfWidth : TennisRules.CourtHalfWidth;
        bool RallyBounceIn(Vector3 landing) => Doubles ? TennisDoubles.BounceIsIn(landing) : TennisRules.BounceIsIn(landing);
    }
}
