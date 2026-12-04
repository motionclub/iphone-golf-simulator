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
        void SwitchHalves(TennisActor a, TennisActor b) { int h = HalfOf(a); half[a] = HalfOf(b); half[b] = h; Switches++; }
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
