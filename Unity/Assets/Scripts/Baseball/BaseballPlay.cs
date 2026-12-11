using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// A ball in play, fielded and run out automatically (PLAN_Baseball.md D6, like Wii Sports). Pure and deterministic: from the
    /// batted ball, the runners and the outs it decides who catches or fields the ball and where, the throws, every runner's legs
    /// and the result, so every phone shows the same play. Fielder index = scoring number - 1: 0 P, 1 C, 2 1B, 3 2B, 4 3B, 5 SS,
    /// 6 LF, 7 CF, 8 RF.
    public sealed class BaseballPlay
    {
        public const float RunnerSpeed = 7.9f, OutOfBox = .65f, Turn = .15f, Lead = .35f;
        public static readonly float Leg = Diamond.BaseDistance / RunnerSpeed;
        public const float InfieldThrow = 30f, OutfieldThrow = 28f, Transfer = .35f, OutfieldTransfer = .8f, Pivot = .4f;
        /// A runner tries for the next base only when he gets there this much before the ball could.
        public const float SafeMargin = .35f;
        /// Runners on base are this far into their run when the ball is struck (lead and secondary lead), on liners and grounders.
        public const float RunningStart = .6f;
        public const float CatchHigh = 2.45f, CatchLow = 1.7f;

        public static readonly string[] Names = { "pitcher", "catcher", "first", "second", "third", "short", "left", "center", "right" };
        public static readonly string[] Positions = { "pitcher", "catcher", "first baseman", "second baseman", "third baseman", "shortstop", "left fielder", "center fielder", "right fielder" };
        /// Where the fielders stand when the pitch is made.
        public static readonly Vector3[] Home =
        {
            new Vector3(0, 0, Diamond.RubberZ - 1.2f), new Vector3(0, 0, -1.0f),
            Diamond.At(30.5f, 39.5f), Diamond.At(35.5f, 14f), Diamond.At(29f, -40f), Diamond.At(35.5f, -14f),
            Diamond.At(84f, -27f), Diamond.At(96f, 0f), Diamond.At(84f, 27f),
        };
        public static float Speed(int f) => f >= 6 ? 7.4f : f == 1 ? 5.5f : f == 0 ? 5.8f : 6.3f;
        public static float Reaction(int f) => f == 0 ? .35f : f == 1 ? .3f : f >= 6 ? .4f : .2f;

        public struct RunnerLeg { public int Runner; public int From, To; public float Start, End; public bool Out; }
        public struct Throw { public int To; public Vector3 A, B; public float Start, End; }
        public struct Mover { public int Fielder; public Vector3 From, To; public float Start, End; }

        /// A ball just out of reach (the arcade's highlight catches): the fielder goes all out for it, a dive for a ball dropping in
        /// front of him or a leap at the wall for a home run that only just clears it, and the fielding side's timing decides it.
        /// This play is the one where it gets away; `Resolve(.., robbed: true)` is the same play caught (identical up to `T`).
        /// `Throw`: a close play on a runner going for an extra base: the outfielder's throw, made in time (a flick of the phone as he
        /// lets it go), gets there first and he is out; `T` is the moment the throw leaves the hand.
        public struct Chance { public int Fielder; public float T; public Vector3 At; public int Index; public bool Leap, Throw, Running; }
        public Chance? Clutch;
        /// The clutch catch was made: this is the caught version.
        public bool Robbed;
        /// Seconds of extra reach a dive buys (about 3 m for an infielder, 4.5 m in the outfield), the time it costs when it misses,
        /// and how far over the wall (m) a home run can still be pulled back.
        public const float DiveReachIn = .45f, DiveReachOut = .6f, DiveRecover = 1.05f, LeapOver = 4.0f;
        /// The dive as drawn: the glove meets the ball this far ahead of the root as the body lands (laid out, the hips a body's
        /// length ahead of it: the get-up folds back onto the feet), which then slides on this far.
        public const float DiveGloveReach = 1.9f, DiveSlide = .3f;
        /// How close a runner's safe arrival must be (seconds before the ball) for the outfielder to have a throw chance on him.
        public const float CloseThrow = .8f;
        /// Where a fielder who dived from `from` for a ball at `at` gets up (on the ground, short of the ball).
        public static Vector3 DiveRest(Vector3 from, Vector3 at)
        {
            var d = new Vector3(at.x - from.x, 0, at.z - from.z);
            d = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            return new Vector3(at.x, 0, at.z) - d * (DiveGloveReach - DiveSlide);
        }
        Vector3 DiverRest => DiveRest(Home[Clutch.Value.Fielder], Clutch.Value.At);

        public readonly List<BallSample> Path = new List<BallSample>();
        public BaseballFlight.End End;
        /// Where the ball leaves its flight path: caught or fielded (Path index; -1 = never: a foul into the stands, a home run).
        public int FieldedIndex = -1;
        public int Fielder = -1;
        public Vector3 FieldAt; public float FieldT;
        public bool Caught, Foul, HomeRun;
        public readonly List<RunnerLeg> Legs = new List<RunnerLeg>();
        public readonly List<Throw> Throws = new List<Throw>();
        public readonly List<Mover> Movers = new List<Mover>();
        public PlayOutcome Outcome;
        public float Duration;
        public string Description = "";
        public float LandT = -1;           // first bounce
        public Vector3 LandAt;

        static float D(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
        /// Seconds for fielder `f` to get to `p`: reaction, a first step, then full speed.
        static float Need(int f, Vector3 p) { float d = D(Home[f], p); return Reaction(f) + (d > .8f ? FirstStep : 0) + d / Speed(f); }
        public const float FirstStep = .3f;
        /// How far from home each fielder can field a ground ball: infielders do not chase balls into the outfield grass.
        static bool InRange(int f, Vector3 p)
        {
            float d = new Vector2(p.x, p.z).magnitude;
            return f == 1 ? d < 9f : f == 0 ? d < 24f : f <= 5 ? d < 39f : true;
        }

        /// Foul ground a fielder can still reach: within 10 m of a foul line and short of the stands, or behind the plate.
        static bool Catchable(Vector3 p)
        {
            float d = new Vector2(p.x, p.z).magnitude, spray = Diamond.Spray(p);
            if (p.z > 0 && Mathf.Abs(spray) <= Diamond.FoulLine) return d < Diamond.Fence(spray) - .3f;
            if (p.z < -12f) return false;
            // distance from the nearer foul line (into foul ground)
            float lineDeg = Mathf.Sign(p.x) * Diamond.FoulLine * Mathf.Deg2Rad;
            var line = new Vector2(Mathf.Sin(lineDeg), Mathf.Cos(lineDeg));
            float off = Mathf.Abs(p.x * line.y - p.z * line.x);
            return off < 10f && d < 85f;
        }

        public static BaseballPlay Resolve(in BaseballHit hit, Vector3 contact, int bases, int outs, bool robbed = false, bool chase = false, int skip = -1)
        {
            var play = new BaseballPlay { chaseRun = chase, skipFielder = skip };
            play.Run(hit, contact, bases & 7, Mathf.Clamp(outs, 0, 2), robbed);
            return play;
        }

        // ------------------------------------------------------------------ the fielding chase (12-09, BaseballGame.Chase)
        /// The chase version of a play (`chase`): nobody catches it in the air and nobody dives, the player's fielder is out there
        /// running for it; the ball drops and the play goes on from the ground. A catch the player makes is ResolveCaught.
        bool chaseRun;
        /// A fly ball or liner with this much hang time, landing fair, is the player's to run down.
        public const float ChaseHang = 1.25f;
        /// The player's fielder runs this much faster than the computer's (a hustle step), and catches within this reach of the ball.
        public const float ChaseHustle = 1.12f, ChaseReach = 1.5f, ChaseReaction = .22f;
        public static bool ChaseBall(BaseballPlay p) => !p.HomeRun && !p.Foul && p.LandT >= ChaseHang && Diamond.Fair(p.LandAt) && !(p.Caught && !Diamond.Fair(p.FieldAt));
        /// The fielder nearest (in time) to where the ball comes down: the one the player runs (any but the catcher).
        public static int ChaseFielder(Vector3 at, out float need)
        {
            int best = 2; need = float.MaxValue;
            for (int f = 0; f < 9; f++) { if (f == 1) continue; float n = Need(f, at); if (n < need) { need = n; best = f; } }
            return best;
        }
        /// The play as caught by the player's fielder at `c` (Index into the flight; At where he was, at the ball's height).
        public static BaseballPlay ResolveCaught(in BaseballHit hit, Vector3 contact, int bases, int outs, Chance c)
        {
            var play = new BaseballPlay { forced = c };
            play.Run(hit, contact, bases & 7, Mathf.Clamp(outs, 0, 2), true);
            return play;
        }
        Chance? forced;

        // ------------------------------------------------------------------ the player's fielder on the ground (12-11)
        /// The player's fielder: the computer never fields with him (the player runs him); another fielder backs up.
        int skipFielder = -1;
        /// The player picked the ball up: fielder, flight index and time, instead of the computer's search.
        int groundF = -1, groundI = -1; float groundT;
        /// (12-11, "pick where to throw it") the base the player throws to (1..3, 4 home; 0: the best play, as the computer).
        public int ThrowTo;
        /// The play as fielded by the player's fielder `f` at flight sample `index` and play time `t`, thrown to `throwTo`.
        public static BaseballPlay ResolveFielded(in BaseballHit hit, Vector3 contact, int bases, int outs, int f, int index, float t, int throwTo, bool chase)
        {
            var play = new BaseballPlay { chaseRun = chase, skipFielder = f, groundF = f, groundI = index, groundT = t, ThrowTo = Mathf.Clamp(throwTo, 0, 4) };
            play.Run(hit, contact, bases & 7, Mathf.Clamp(outs, 0, 2), false);
            return play;
        }

        /// The fielder who dived and missed gets up and goes after it from where he landed.
        int diver = -1;
        float NeedFor(int f, Vector3 p) => f == diver && Clutch.HasValue ? Clutch.Value.T + DiveRecover + D(DiverRest, p) / Speed(f) : Need(f, p);

        bool robbedRun;
        void Run(in BaseballHit hit, Vector3 contact, int bases, int outs, bool robbed)
        {
            robbedRun = robbed;
            var launch = BaseballFlight.Batted(contact, hit.exitMph, hit.launch, hit.spray, hit.backspin, hit.sidespin);
            End = BaseballFlight.Fly(launch, Path, out int firstBounce, 1f / 60f);
            int airEnd = firstBounce >= 0 ? firstBounce : Path.Count;
            if (firstBounce >= 0) { LandT = Path[firstBounce].T; LandAt = Path[firstBounce].P; }
            if (forced.HasValue) { Clutch = forced; CaughtAtChance(outs, bases & 7, hit); return; }
            bool on1 = (bases & 1) != 0, on2 = (bases & 2) != 0, on3 = (bases & 4) != 0;
            int runnersOn = (on1 ? 1 : 0) + (on2 ? 1 : 0) + (on3 ? 1 : 0);

            // ---- over the fence
            if (End == BaseballFlight.End.HomeRun)
            {
                var over = Path[Path.Count - 1];
                if (over.P.y < Diamond.WallHeight + LeapOver)
                {
                    // just over: the outfielder who gets to that part of the wall in time goes up for it
                    var radial = new Vector3(over.P.x, 0, over.P.z).normalized;
                    var wall = radial * (Diamond.Fence(Diamond.Spray(over.P)) - .45f);
                    int lf = -1; float best = float.MaxValue;
                    for (int f = 6; f < 9; f++) { float n = Need(f, wall); if (n <= over.T + 1.0f && n < best) { best = n; lf = f; } }   // (12-11: a beat of slack, the climb is the payoff)
                    if (lf >= 0) Clutch = new Chance { Fielder = lf, T = over.T, At = new Vector3(wall.x, over.P.y, wall.z), Index = Path.Count - 1, Leap = true };
                }
                if (robbed && Clutch.HasValue) { CaughtAtChance(outs, bases, hit); return; }
                if (Clutch.HasValue) RunTo(Clutch.Value.Fielder, Clutch.Value.At, Clutch.Value.T);
                HomeRun = true;
                Outcome = new PlayOutcome { OutsMade = 0, Runs = runnersOn + 1, BasesAfter = 0, BatterReached = 4, Hit = true,
                    Call = runnersOn == 3 ? "GRAND SLAM!" : "HOME RUN!" };
                float trot = Path[Path.Count - 1].T * .55f;
                float jog = Diamond.BaseDistance / 5.2f;
                for (int b = 3; b >= 1; b--) if ((bases & (1 << (b - 1))) != 0) for (int k = b; k < 4; k++) AddLeg(b, k, k + 1, trot + (k - b) * jog, trot + (k - b + 1) * jog, false);
                for (int k = 0; k < 4; k++) AddLeg(0, k, k + 1, .9f + k * jog, .9f + (k + 1) * jog, false);
                Description = Outcome.Call;
                // (the TV cuts from the ball landing to the batter coming home: BaseballGame.AdvancePlayClock)
                Settle(Mathf.Max(Path[Path.Count - 1].T + 1.5f, .9f + 4 * jog + 1.3f));
                return;
            }

            // ---- caught in the air
            int bestF = -1, bestI = -1, catchI = -1; float bestT = float.MaxValue, bestDist = float.MaxValue;
            for (int f = 0; f < 9 && !chaseRun && groundF < 0; f++)
            {
                if (f == skipFielder) continue;
                for (int i = 2; i < airEnd; i++)
                {
                    var s = Path[i];
                    if (s.P.y > CatchHigh + (f >= 6 ? .5f : 0) || !Catchable(s.P) || (f <= 1 && !InRange(f, s.P))) continue;
                    if (Need(f, s.P) > s.T + .1f) continue;
                    if (s.T < bestT - 1e-4f || (Mathf.Abs(s.T - bestT) < 1e-4f && D(Home[f], s.P) < bestDist))
                    {
                        bestT = s.T; bestF = f; bestI = i; bestDist = D(Home[f], s.P);
                    }
                    break;
                }
            }
            if (bestF >= 0)
            {
                // the fielder camps under a fly ball and takes it at chest height; a liner is taken where he meets it
                catchI = bestI;
                for (int j = bestI; j < airEnd; j++)
                {
                    if (Need(bestF, Path[j].P) > Path[j].T + .1f || !Catchable(Path[j].P)) break;
                    catchI = j;
                    if (Path[j].P.y <= CatchLow) break;
                }
                Caught = true; Fielder = bestF; FieldedIndex = catchI; FieldAt = Path[catchI].P; FieldT = Path[catchI].T;
                Foul = !Diamond.Fair(FieldAt);
                RunTo(bestF, FieldAt, FieldT);
                FlyOut(outs, bases, hit);
                return;
            }

            // ---- just out of reach: a dive
            if (firstBounce >= 0 && Path[firstBounce].T > .6f && !chaseRun && skipFielder < 0) FindDive(airEnd);
            if (robbed && Clutch.HasValue) { CaughtAtChance(outs, bases, hit); return; }
            if (Clutch.HasValue) { diver = Clutch.Value.Fielder; RunTo(diver, Clutch.Value.At, Clutch.Value.T); }

            // ---- into the stands
            if (End == BaseballFlight.End.OutOfPlay && firstBounce < 0)
            {
                Foul = true; FoulBall(Path[Path.Count - 1].T); return;
            }
            // a ball landing past the bases is fair or foul where it lands
            bool decided = false;
            if (firstBounce >= 0 && new Vector2(LandAt.x, LandAt.z).magnitude > Diamond.BaseDistance + .5f) { Foul = !Diamond.Fair(LandAt); decided = true; }
            if (decided && Foul) { FoulBall(Mathf.Min(Path[Path.Count - 1].T, LandT + 1.2f)); return; }

            // ---- fielded on the ground (or a low hop)
            int gf = -1, gi = -1; float gt = float.MaxValue;
            if (groundF >= 0) { gf = groundF; gi = Mathf.Clamp(groundI, 0, Path.Count - 1); gt = groundT; }
            for (int f = 0; f < 9 && groundF < 0; f++)
            {
                if (f == skipFielder) continue;
                for (int i = 1; i < Path.Count; i++)
                {
                    var s = Path[i];
                    if (s.Air && i < airEnd) continue;            // still on its first flight (that was the catch check)
                    if (s.P.y > 1.25f || !Catchable(s.P) || !InRange(f, s.P)) continue;
                    if (NeedFor(f, s.P) > s.T + .03f) continue;
                    if (s.T < gt) { gt = s.T; gf = f; gi = i; }
                    break;
                }
            }
            if (gf < 0)
            {
                // nobody gets to it on the way: the nearest fielder picks it up where it stops
                var rest = Path[Path.Count - 1];
                gf = 0; float best = float.MaxValue;
                for (int f = 0; f < 9; f++) { float n = NeedFor(f, rest.P); if (n < best) { best = n; gf = f; } }
                gi = Path.Count - 1; gt = Mathf.Max(rest.T, best);
            }
            Fielder = gf; FieldedIndex = gi; FieldAt = Path[gi].P; FieldT = gt;
            if (!decided)
            {
                // an infield ball is fair or foul where it passes the bag line or is fielded
                Vector3 judge = FieldAt;
                for (int i = 1; i <= gi; i++) if (new Vector2(Path[i].P.x, Path[i].P.z).magnitude > Diamond.BaseDistance) { judge = Path[i].P; break; }
                Foul = !Diamond.Fair(judge);
                if (Foul) { RunTo(gf, FieldAt, FieldT); FoulBall(FieldT + .6f); return; }
            }
            if (gf == diver) RunFrom(gf, DiverRest, Clutch.Value.T + DiveRecover, FieldAt, FieldT);
            else RunTo(gf, FieldAt, FieldT);
            bool infield = gf <= 5 && new Vector2(FieldAt.x, FieldAt.z).magnitude < 42f && (LandT < 0 || LandT < 1.6f || new Vector2(LandAt.x, LandAt.z).magnitude < 36f);
            if (infield) GroundBall(outs, bases);
            else OutfieldHit(outs, bases, hit);
        }

        // ------------------------------------------------------------------ outcomes
        void FoulBall(float until)
        {
            Outcome = new PlayOutcome { Call = "FOUL" };
            Description = "Foul ball";
            Settle(Mathf.Clamp(until, 1.2f, 3.2f));
        }

        void FlyOut(int outs, int bases, in BaseballHit hit)
        {
            int outsAfter = outs + 1;
            int after = bases, runs = 0;
            float dist = new Vector2(FieldAt.x, FieldAt.z).magnitude;
            string where = Where(Fielder, FieldAt);
            string kind = Foul ? "Foul out" : hit.launch < 18 ? "Line out" : Fielder <= 5 && hit.launch > 50 ? "Pop out" : "Fly out";
            Outcome.Call = Foul ? "FOUL OUT" : kind.ToUpperInvariant();
            if (outsAfter < 3 && !Foul && (Fielder >= 6 || dist > 45))
            {
                // tagging up: from the catch, a runner goes only when he beats the throw comfortably
                for (int b = 3; b >= 1; b--)
                {
                    if ((after & (1 << (b - 1))) == 0) continue;
                    int to = b + 1;
                    if (to <= 3 && (after & (1 << (to - 1))) != 0) continue;
                    float arrive = FieldT + Leg;
                    float ball = FieldT + OutfieldTransfer + D(FieldAt, Diamond.Base(to % 4)) / OutfieldThrow;
                    if (arrive + .15f < ball)
                    {
                        AddLeg(b, b, to, FieldT, arrive, false);
                        after &= ~(1 << (b - 1));
                        if (to == 4) runs++; else after |= 1 << (to - 1);
                        if (to == 4) AddThrow(1, FieldAt, Diamond.Base(0), FieldT + OutfieldTransfer, ball);
                    }
                }
            }
            if (runs > 0) Outcome.Call = "SACRIFICE FLY";
            Outcome.OutsMade = 1; Outcome.Runs = runs; Outcome.BasesAfter = after; Outcome.BatterReached = 0; Outcome.Hit = false;
            // the batter runs it out through first (out at the catch)
            AddLeg(0, 0, 1, OutOfBox, OutOfBox + Leg, true);
            Description = $"{kind} to {where}" + (runs > 0 ? ", the run scores" : "");
            if (Throws.Count == 0) AddThrow(Fielder <= 1 ? 0 : Fielder >= 6 ? 3 : 0, FieldAt, Fielder >= 6 ? Diamond.Base(2) + new Vector3(0, 1, -6) : Diamond.Rubber + Vector3.up, FieldT + .8f, FieldT + .8f + 1.4f);
            Settle(FieldT + 2.2f);
        }

        void GroundBall(int outs, int bases)
        {
            bool on1 = (bases & 1) != 0, on2 = (bases & 2) != 0, on3 = (bases & 4) != 0;
            bool f2 = on1, f3 = on1 && on2, fH = on1 && on2 && on3;
            float batterAt1 = OutOfBox + Leg;
            float forcedArrive = Leg - Lead;
            float BallAt(int b)
            {
                var basePos = Diamond.Base(b % 4);
                float d = D(FieldAt, basePos);
                return d < 2.5f ? FieldT + d / 5f : FieldT + Transfer + d / InfieldThrow;
            }
            int outsMade = 0, after = 0, runs = 0; bool batterOut = false; string call = "", desc = "";
            string where = Names[Fielder];
            int lead = fH ? 4 : f3 ? 3 : f2 ? 2 : 0;
            float leadMargin = lead > 0 ? forcedArrive - BallAt(lead) : -9;
            float firstMargin = batterAt1 - BallAt(1);
            bool takeLead = lead > 0 && leadMargin > .15f && (outs < 2 || leadMargin >= firstMargin);
            bool toFirst = firstMargin > 0;
            // (12-11) the player picked the throw: the lead force, first, or somewhere with no play on (everybody safe)
            int elsewhere = 0;
            if (ThrowTo > 0)
            {
                takeLead = lead > 0 && ThrowTo == lead && leadMargin > 0;
                toFirst = ThrowTo == 1 && firstMargin > 0;
                if (!takeLead && !toFirst) elsewhere = ThrowTo;
            }
            if (takeLead)
            {
                // the force at the lead base, and the turn to first for two
                outsMade = 1;
                int runner = lead - 1;
                AddThrowToBase(lead, FieldT + (D(FieldAt, Diamond.Base(lead % 4)) < 2.5f ? 0 : Transfer), BallAt(lead));
                AddLeg(runner, runner, lead, Lead * 0, forcedArrive, true);
                float relay = BallAt(lead) + Pivot + D(Diamond.Base(lead % 4), Diamond.Base(1)) / InfieldThrow;
                bool dp = outs + 1 < 3 && batterAt1 - relay > .05f;
                if (dp)
                {
                    outsMade = 2; batterOut = true;
                    AddThrowToBase(1, BallAt(lead) + Pivot, relay, Diamond.Base(lead % 4));
                    AddLeg(0, 0, 1, OutOfBox, batterAt1, true);
                    call = "DOUBLE PLAY"; desc = $"Double play, {Num(Fielder)}-{Num(Coverer(lead))}-3";
                }
                else
                {
                    AddLeg(0, 0, 1, OutOfBox, batterAt1, false);
                    after |= 1;
                    call = "FIELDER'S CHOICE"; desc = $"Fielder's choice, out at {BaseName(lead)}";
                }
                // the forced runners behind the lead runner move up one
                for (int r = runner - 1; r >= 1; r--) if ((bases & (1 << (r - 1))) != 0) { AddLeg(r, r, r + 1, 0, forcedArrive, false); after |= 1 << r; }
                // a runner on third who is not forced (the force was at second) scores on a ball to the middle infielders, else holds
                if (lead == 2 && on3)
                {
                    bool scores = outs + outsMade < 3 && (Fielder == 3 || Fielder == 5);
                    if (scores) { AddLeg(3, 3, 4, .2f, .2f + Leg, false); runs++; } else after |= 4;
                }
            }
            else if (toFirst)
            {
                // the out at first; forced runners move up, the others advance when the ball is hit away from them
                outsMade = 1; batterOut = true;
                AddThrowToBase(1, FieldT + (D(FieldAt, Diamond.Base(1)) < 2.5f ? 0 : Transfer), BallAt(1));
                AddLeg(0, 0, 1, OutOfBox, batterAt1, true);
                float spray = Diamond.Spray(FieldAt), deep = new Vector2(FieldAt.x, FieldAt.z).magnitude;
                bool lastOut = outs + 1 >= 3;
                if (on3)
                {
                    bool goes = fH || (!lastOut && deep > 27f && Fielder != 4 && Fielder != 0 && Fielder != 2);
                    if (goes) { AddLeg(3, 3, 4, .2f, .2f + Leg, false); if (!lastOut) runs++; }
                    else after |= 4;
                }
                if (on2)
                {
                    bool goes = f3 || (spray > -8f && (after & 4) == 0);
                    if (goes) { AddLeg(2, 2, 3, .2f, .2f + Leg, false); after |= 4; } else after |= 2;
                }
                if (on1) { AddLeg(1, 1, 2, 0, forcedArrive, false); after |= 2; }
                call = "GROUND OUT"; desc = $"Ground out to {where}, {Num(Fielder)}-{Num(Coverer(1))}";
                if (Fielder == 2 && D(FieldAt, Diamond.Base(1)) < 2.5f) desc = "Ground out to first, unassisted";
            }
            else
            {
                // beat it out: an infield single, everyone forced moves up (or the throw went somewhere with no play on)
                int to = elsewhere > 0 ? elsewhere : 1;
                AddThrowToBase(to, FieldT + (D(FieldAt, Diamond.Base(to % 4)) < 2.5f ? 0 : Transfer), BallAt(to));
                AddLeg(0, 0, 1, OutOfBox, batterAt1, false);
                after = 1;
                if (fH) { AddLeg(3, 3, 4, 0, forcedArrive, false); runs++; }
                else if (on3) after |= 4;
                if (f3) { AddLeg(2, 2, 3, 0, forcedArrive, false); after |= 4; } else if (on2) after |= 2;
                if (f2) { AddLeg(1, 1, 2, 0, forcedArrive, false); after |= 2; }
                call = "INFIELD SINGLE"; desc = $"Infield single to {where}";
                Outcome.Hit = true; Outcome.BatterReached = 1;
                if (elsewhere > 0 && firstMargin > 0) { call = "FIELDER'S CHOICE"; desc = $"No play at {BaseName(elsewhere)}: everybody safe"; Outcome.Hit = false; }
                else if (elsewhere > 0) desc = $"Infield single to {where}, the throw to {BaseName(elsewhere)} too late";
            }
            Outcome.OutsMade = outsMade; Outcome.Runs = outs + outsMade >= 3 ? 0 : runs; Outcome.BasesAfter = outs + outsMade >= 3 ? 0 : after;
            if (batterOut) Outcome.BatterReached = 0; else if (Outcome.BatterReached == 0) Outcome.BatterReached = 1;
            Outcome.Call = call; Description = desc;
            Settle(Mathf.Max(LastEnd() + .9f, FieldT + 1.5f));
        }

        void OutfieldHit(int outs, int bases, in BaseballHit hit)
        {
            float BallAt(int b) => FieldT + OutfieldTransfer + D(FieldAt, Diamond.Base(b % 4)) / OutfieldThrow;
            // with fewer than two outs runners wait to see a fly ball drop (halfway); otherwise they go on contact
            float go = hit.launch > 18 && outs < 2 && LandT > 0 ? Mathf.Max(-RunningStart, LandT - Leg * .5f) : -RunningStart;
            // a ball someone dives for: the runners hold until they see it get by (the caught play has them on their bases then)
            if (Clutch.HasValue) go = Mathf.Max(go, Clutch.Value.T);
            int[] final = new int[4];   // runner (0 batter, 1..3 base) -> base reached (-1 = thrown out)
            int aheadStop = 5;          // the base the runner in front stopped at (5 = nobody ahead, or he scored)
            int runs = 0, after = 0, outsMade = 0;
            int closeBase = -1; float closeT = 0;
            for (int r = 3; r >= 0; r--)
            {
                if (r > 0 && (bases & (1 << (r - 1))) == 0) continue;
                int at = r; float t = r == 0 ? OutOfBox : go;
                bool forced = r <= 1 || (r == 2 && (bases & 1) != 0) || (r == 3 && (bases & 3) == 3);
                int must = forced ? r + 1 : r;
                while (at < 4)
                {
                    int next = at + 1;
                    if (aheadStop <= 3 && next >= aheadStop) break;                   // never onto the base of the runner ahead
                    float arrive = t + Leg + (at > r ? Turn : 0);
                    float ball = BallAt(next);
                    if (arrive + SafeMargin >= ball && next > must) break;             // not worth the risk: hold
                    bool beaten = arrive > ball && (ThrowTo == 0 || next == ThrowTo);  // a forced runner can still be beaten (only where the throw goes)
                    AddLeg(r, at, next, t, arrive, beaten);
                    if (beaten) { outsMade++; at = -1; closeBase = next; closeT = ball; break; }
                    if (ball - arrive < SafeMargin + .9f) { closeBase = next; closeT = ball; }
                    at = next; t = arrive;
                }
                final[r] = at;
                if (at == 4) runs++;
                else if (at >= 1) { after |= 1 << (at - 1); aheadStop = at; }
            }
            float throwStart = FieldT + OutfieldTransfer;
            // the throw chance: the closest safe arrival at the end of a runner's dash (he beat the ball by less than CloseThrow); made
            // in time the throw is there first. Everything up to the throw is the same in both versions (the runners have all gone).
            int chanceLeg = -1; float chanceMargin = CloseThrow;
            if (!Clutch.HasValue && outsMade == 0 && outs < 3 && ThrowTo == 0)
                for (int r = 0; r <= 3; r++)
                {
                    if (final[r] <= r || final[r] < 2) continue;   // he ran for it: past his own base (the batter past first)
                    int last = -1; for (int i = 0; i < Legs.Count; i++) if (Legs[i].Runner == r) last = i;
                    if (last < 0 || Legs[last].Out || Legs[last].To != final[r]) continue;
                    float margin = BallAt(final[r]) - Legs[last].End;
                    if (margin < chanceMargin) { chanceMargin = margin; chanceLeg = last; }
                }
            bool gunned = false;
            if (chanceLeg >= 0)
            {
                var leg = Legs[chanceLeg];
                closeBase = leg.To; closeT = BallAt(leg.To);
                Clutch = new Chance { Fielder = Fielder, T = throwStart, At = FieldAt, Index = FieldedIndex, Throw = true };
                if (robbedRun)
                {
                    gunned = true; Robbed = true;
                    leg.Out = true; Legs[chanceLeg] = leg; outsMade++;
                    closeT = Mathf.Max(throwStart + .1f, leg.End - .08f);
                    if (leg.To == 4) runs--; else after &= ~(1 << (leg.To - 1));
                    final[leg.Runner] = -1;
                }
            }
            int reached = final[0];
            if (outs + outsMade >= 3) { runs = 0; after = 0; }
            // the throw: to the base of the closest play, else back to the cutoff at second
            int target = ThrowTo > 0 ? ThrowTo : closeBase > 0 ? closeBase : 2;
            AddThrowToBase(target, throwStart, ThrowTo > 0 ? BallAt(ThrowTo) : closeBase > 0 ? closeT : BallAt(2));
            string where = Where(Fielder, FieldAt);
            string kind = reached == 4 ? "Inside-the-park home run" : reached == 3 ? "Triple" : reached == 2 ? "Double" : reached == 1 ? "Single" : "Out";
            Outcome.OutsMade = outsMade; Outcome.Runs = runs; Outcome.BasesAfter = after; Outcome.BatterReached = Mathf.Max(0, reached);
            Outcome.Hit = reached > 0;
            Outcome.Call = reached == 4 ? "INSIDE-THE-PARK HR!" : reached == 3 ? "TRIPLE!" : reached == 2 ? "DOUBLE!" : reached == 1 ? "SINGLE" : "OUT";
            Description = reached > 0 ? $"{kind} to {where}" + (runs > 0 ? $", {runs} run{(runs > 1 ? "s" : "")} in" : "") : $"Thrown out trying for {BaseName(closeBase)}";
            if (gunned) { Outcome.Call = closeBase == 4 ? "OUT AT THE PLATE!" : "THROWN OUT!"; Description = $"{(reached > 0 ? kind + " to " + where + ", and a" : "A")} strike from the {Positions[Fielder]} to get him at {BaseName(closeBase)}"; }
            Settle(Mathf.Max(LastEnd() + 1.0f, FieldT + 1.8f));
        }

        // ------------------------------------------------------------------ the clutch catch
        /// The lowest point of the ball's first flight that a fielder could reach with a dive (and not without): the latest sample
        /// before the bounce that is still off the grass, for the fielder with the most to spare.
        void FindDive(int airEnd)
        {
            Chance best = default; float bestSpare = -1;
            for (int f = 0; f < 9; f++)
            {
                if (f == 1) continue;
                float reach = f >= 6 ? DiveReachOut : DiveReachIn;
                for (int i = airEnd - 1; i >= 2; i--)
                {
                    var s = Path[i];
                    if (s.P.y < .15f) continue;
                    if (s.P.y > CatchHigh || !Diamond.Fair(s.P) || !Catchable(s.P) || (f <= 5 && !InRange(f, s.P))) break;
                    float need = Need(f, s.P), spare = s.T + .1f + reach - need;
                    if (need <= s.T + .1f) break;   // he would have caught it running (not a dive)
                    if (spare >= 0 && spare > bestSpare) { bestSpare = spare; best = new Chance { Fielder = f, T = s.T, At = s.P, Index = i }; }
                    break;
                }
            }
            if (bestSpare >= 0) Clutch = best;
        }

        /// The clutch chance caught: a fly out at the chance (tag-ups from there), described as the highlight it is.
        void CaughtAtChance(int outs, int bases, in BaseballHit hit)
        {
            var c = Clutch.Value;
            Robbed = !c.Running; Caught = true; HomeRun = false; Foul = false;
            Fielder = c.Fielder; FieldedIndex = c.Index; FieldAt = c.At; FieldT = c.T;
            RunTo(c.Fielder, c.At, c.T);
            FlyOut(outs, bases, hit);
            if (c.Running) return;   // the player's running catch: the fly out as called
            Outcome.Call = c.Leap ? "ROBBED!" : "DIVING CATCH!";
            Description = c.Leap ? $"Home run robbed at the wall by the {Positions[c.Fielder]}!" : $"Diving catch by the {Positions[c.Fielder]}!" + (Outcome.Runs > 0 ? " The run scores." : "");
        }

        // ------------------------------------------------------------------ helpers
        void RunFrom(int f, Vector3 from, float start, Vector3 to, float by)
        {
            float d = D(from, to);
            Movers.Add(new Mover { Fielder = f, From = new Vector3(from.x, 0, from.z), To = new Vector3(to.x, 0, to.z), Start = start, End = Mathf.Max(start + .05f, Mathf.Min(by, start + d / Speed(f))) });
        }

        void RunTo(int f, Vector3 to, float by)
        {
            float start = Reaction(f), d = D(Home[f], to);
            Movers.Add(new Mover { Fielder = f, From = Home[f], To = new Vector3(to.x, 0, to.z), Start = start, End = Mathf.Max(start + .05f, Mathf.Min(by, start + d / Speed(f))) });
        }

        /// Who takes a throw at a base: first baseman, second (the shortstop on balls to the right side), third, the catcher at home.
        int Coverer(int b)
        {
            switch (b % 4)
            {
                case 1: return Fielder == 2 ? 0 : 2;
                case 2: return Diamond.Spray(FieldAt) > 0 || Fielder == 3 ? 5 : 3;
                case 3: return Fielder == 4 ? 5 : 4;
                default: return 1;
            }
        }

        void AddThrowToBase(int b, float start, float end, Vector3? from = null)
        {
            var at = Diamond.Base(b % 4) + Vector3.up * 1.2f;
            int c = Coverer(b);
            float d = D(Home[c], at);
            if (c != Fielder && d > .5f) Movers.Add(new Mover { Fielder = c, From = Home[c], To = new Vector3(at.x, 0, at.z), Start = .25f, End = Mathf.Max(.4f, Mathf.Min(end - .1f, .25f + d / Speed(c))) });
            AddThrow(c, (from ?? FieldAt) + Vector3.up * 1.4f, at, start, Mathf.Max(start + .1f, end));
        }

        void AddThrow(int to, Vector3 a, Vector3 b, float start, float end) => Throws.Add(new Throw { To = to, A = a, B = b, Start = start, End = end });
        void AddLeg(int runner, int from, int to, float start, float end, bool outAtEnd) => Legs.Add(new RunnerLeg { Runner = runner, From = from, To = to, Start = start, End = end, Out = outAtEnd });
        float LastEnd() { float e = FieldT; foreach (var l in Legs) e = Mathf.Max(e, l.End); foreach (var t in Throws) e = Mathf.Max(e, t.End); return e; }
        void Settle(float t) => Duration = Mathf.Max(t, 1.2f);

        static int Num(int f) => f + 1;
        static string BaseName(int b) => b == 1 ? "first" : b == 2 ? "second" : b == 3 ? "third" : "home";
        static string Where(int f, Vector3 p)
        {
            if (f < 6) return f == 0 ? "the pitcher" : f == 1 ? "the catcher" : f == 5 ? "short" : Names[f];
            float s = Diamond.Spray(p);
            return s < -30 ? "left" : s < -10 ? "left-center" : s <= 10 ? "center" : s <= 30 ? "right-center" : "right";
        }
    }
}
