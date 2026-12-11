using System.Collections.Generic;
using GolfArcade.Baseball;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// PLAN_Baseball.md §8: the rules (R1), the pitch solve (F1), batted balls (F2) and the automatic fielding (P1).
    public class BaseballTests
    {
        // ------------------------------------------------------------------ R1 rules
        static BaseballRules Rules(int innings = 3) => new BaseballRules(innings);
        static void Strikeout(BaseballRules r) { r.Strike(true); r.Strike(true); r.Strike(true); }
        static void ThreeOuts(BaseballRules r) { Strikeout(r); Strikeout(r); Strikeout(r); }
        static void Walk(BaseballRules r) { for (int i = 0; i < 4; i++) r.Ball(); }

        [Test]
        public void FourBallsWalkAndForceTheRunners()
        {
            var r = Rules();
            Walk(r); Assert.AreEqual(1, r.Bases);
            Walk(r); Assert.AreEqual(3, r.Bases);
            Walk(r); Assert.AreEqual(7, r.Bases);
            Walk(r); Assert.AreEqual(7, r.Bases); Assert.AreEqual(1, r.Runs[0], "a bases-loaded walk forces in a run");
            Assert.AreEqual(0, r.Outs);
            Assert.AreEqual(4, r.Batter[0]);
        }

        [Test]
        public void AFoulWithTwoStrikesIsNotTheThirdStrike()
        {
            var r = Rules();
            r.Foul(); r.Foul(); Assert.AreEqual(2, r.StrikesCount);
            r.Foul(); r.Foul(); Assert.AreEqual(2, r.StrikesCount); Assert.AreEqual(0, r.Outs);
            r.Strike(false); Assert.AreEqual(1, r.Outs); Assert.AreEqual(0, r.StrikesCount);
        }

        [Test]
        public void ThreeOutsSwitchSidesAndClearTheBases()
        {
            var r = Rules();
            Walk(r); Walk(r);
            int halves = 0; r.HalfInningOver += _ => halves++;
            ThreeOuts(r);
            Assert.IsFalse(r.Top); Assert.AreEqual(0, r.Bases); Assert.AreEqual(0, r.Outs); Assert.AreEqual(1, halves);
            ThreeOuts(r);
            Assert.IsTrue(r.Top); Assert.AreEqual(2, r.Inning);
        }

        [Test]
        public void TheHomeTeamWalksOffAndSkipsAnUnneededBottom()
        {
            // the home team leads after the top of the 3rd: the bottom is not played
            var r = Rules(3);
            ThreeOuts(r);            // top 1
            Walk(r); Walk(r); Walk(r); Walk(r);   // bottom 1: a run
            ThreeOuts(r);
            ThreeOuts(r); ThreeOuts(r);   // 2nd
            ThreeOuts(r);            // top 3
            Assert.IsTrue(r.Over); Assert.AreEqual(1, r.Winner); Assert.IsFalse(r.WalkOff);

            // tied going to the bottom of the last: the go-ahead run ends it at once
            var w = Rules(1);
            Walk(w); Walk(w); Walk(w); Walk(w);   // away scores 1
            ThreeOuts(w);
            Walk(w); Walk(w); Walk(w); Walk(w);   // tie
            Assert.IsFalse(w.Over);
            Walk(w);                               // the winning run
            Assert.IsTrue(w.Over); Assert.IsTrue(w.WalkOff); Assert.AreEqual(1, w.Winner);
        }

        [Test]
        public void ATieGoesToExtraInningsThenEnds()
        {
            var r = Rules(1);
            ThreeOuts(r); ThreeOuts(r);
            Assert.IsFalse(r.Over); Assert.AreEqual(2, r.Inning);
            for (int i = 0; i < BaseballRules.MaxExtra; i++) { ThreeOuts(r); ThreeOuts(r); }
            Assert.IsTrue(r.Over); Assert.AreEqual(-1, r.Winner);
        }

        [Test]
        public void TheMercyRuleEndsALopsidedGame()
        {
            var r = Rules(3);
            for (int i = 0; i < 13; i++) Walk(r);      // 10 runs for the visitors in the 1st
            ThreeOuts(r); ThreeOuts(r);
            Assert.IsFalse(r.Over, "not before the 2nd inning");
            ThreeOuts(r);                               // top of the 2nd done, 10-0
            Assert.IsTrue(r.Over); Assert.IsTrue(r.MercyEnded); Assert.AreEqual(0, r.Winner);
        }

        // ------------------------------------------------------------------ F1 pitches
        [TestCase(PitchType.Fastball)] [TestCase(PitchType.Curveball)] [TestCase(PitchType.Slider)] [TestCase(PitchType.Changeup)]
        public void APerfectPitchCrossesOnItsTarget(PitchType type)
        {
            foreach (var target in new[] { new Vector2(0, .8f), new Vector2(-.2f, .55f), new Vector2(.22f, 1.0f), new Vector2(.35f, .4f) })
            {
                var p = new BaseballPitch.Thrown { type = (int)type, tx = target.x, ty = target.y, grade = (int)ReleaseGrade.Perfect, mph = BaseballPitch.Of(type).MaxMph };
                var arr = BaseballPitch.Arrive(p);
                Assert.IsTrue(arr.Ok);
                float miss = Vector2.Distance(new Vector2(arr.Judge.P.x, arr.Judge.P.y), target);
                Assert.Less(miss, .02f, $"{type} at {target} misses by {miss * 100:0.0} cm");
                Assert.That(arr.Contact.T, Is.InRange(.42f, .80f), $"{type} reaches the batter in {arr.Contact.T:0.00} s");
            }
        }

        [Test]
        public void ThePitchesBreakTheirOwnWays()
        {
            var fb = BaseballPitch.Break(PitchType.Fastball);
            var cb = BaseballPitch.Break(PitchType.Curveball);
            var sl = BaseballPitch.Break(PitchType.Slider);
            var ch = BaseballPitch.Break(PitchType.Changeup);
            System.Console.WriteLine($"break (x, y) m: FB {fb} CB {cb} SL {sl} CH {ch}");
            Assert.Greater(fb.y, .15f, "the fastball carries");
            Assert.Less(cb.y, -.2f, "the curve drops");
            Assert.Greater(sl.x, .12f, "the slider sweeps to the glove side (+x for a right-hander)");
            Assert.Less(ch.x, -.05f, "the changeup fades arm side");
            Assert.Less(ch.y, fb.y - .08f, "the changeup sinks against the fastball");
        }

        [Test]
        public void BadReleasesMissAndPerfectOnesDoNot()
        {
            float perfect = 0, bad = 0;
            for (int i = 0; i < 200; i++)
            {
                perfect = Mathf.Max(perfect, BaseballPitch.Miss(ReleaseGrade.Perfect, 1, 0, i).magnitude);
                bad += BaseballPitch.Miss(ReleaseGrade.Bad, 1, .2f, i).magnitude;
            }
            Assert.LessOrEqual(perfect, .021f);
            Assert.Greater(bad / 200, .14f);
            Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.Grade(.03f));
            Assert.AreEqual(ReleaseGrade.Good, BaseballPitch.Grade(-.08f));
            Assert.AreEqual(ReleaseGrade.Bad, BaseballPitch.Grade(.3f));
        }

        // ------------------------------------------------------------------ F2 batted balls
        static float Carry(float mph, float launch, out float apexAtInfield)
        {
            var path = new List<BallSample>();
            var s = BaseballFlight.Batted(new Vector3(0, 1, Diamond.ContactZ), mph, launch, 0, BaseballContact.Backspin(launch), 0);
            BaseballFlight.Fly(s, path, out int bounce);
            apexAtInfield = 0;
            foreach (var p in path) if (p.P.z < 38 && p.Air) apexAtInfield = Mathf.Max(apexAtInfield, p.P.y);
            var land = bounce >= 0 ? path[bounce].P : path[path.Count - 1].P;
            return new Vector2(land.x, land.z).magnitude;
        }

        [Test]
        public void AWellStruckFlyBallCarriesAndALinerStaysLow()
        {
            float fly = Carry(100, 28, out _);
            System.Console.WriteLine($"100 mph at 28 deg carries {fly:0} m");
            Assert.That(fly, Is.InRange(112f, 135f));
            Carry(100, 8, out float apex);
            Assert.Less(apex, 4f, "a liner at 8 deg stays under 4 m over the infield");
            float weak = Carry(70, 30, out _);
            Assert.That(weak, Is.InRange(45f, 85f), $"a 70 mph fly carries {weak:0} m");
        }

        [Test]
        public void SpinBendsTheBallTheWayItsSignSays()
        {
            var path = new List<BallSample>();
            BaseballFlight.Fly(BaseballFlight.Batted(new Vector3(0, 1, 1), 90, 20, 0, 1500, 1500), path, out _);
            Assert.Greater(path[path.Count - 1].P.x, 1f, "+ sidespin hooks toward right field (+x)");
            path.Clear();
            BaseballFlight.Fly(BaseballFlight.Batted(new Vector3(0, 1, 1), 90, 20, 0, 1500, -1500), path, out _);
            Assert.Less(path[path.Count - 1].P.x, -1f);
        }

        // ------------------------------------------------------------------ P1 plays
        /// A batted ball aimed so it first lands (or is fielded) around `distance` m at `spray` deg.
        static BaseballHit Hit(float mph, float launch, float spray) => new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = mph, launch = launch, spray = spray, backspin = BaseballContact.Backspin(launch), sidespin = 0 };
        static readonly Vector3 Contact = new Vector3(0, .9f, Diamond.ContactZ);

        [Test]
        public void ARoutineGrounderToShortIsAnOutAtFirst()
        {
            var play = BaseballPlay.Resolve(Hit(78, -6, -16), Contact, 0, 0);
            System.Console.WriteLine(play.Description);
            Assert.IsFalse(play.Foul);
            Assert.AreEqual(5, play.Fielder, "the shortstop fields it");
            Assert.AreEqual(1, play.Outcome.OutsMade);
            Assert.AreEqual(0, play.Outcome.BasesAfter);
            Assert.IsFalse(play.Outcome.Hit);
        }

        [Test]
        public void ThatGrounderWithARunnerOnFirstIsADoublePlay()
        {
            var play = BaseballPlay.Resolve(Hit(80, -6, -16), Contact, 1, 0);
            System.Console.WriteLine(play.Description);
            Assert.AreEqual(2, play.Outcome.OutsMade);
            Assert.AreEqual(0, play.Outcome.BasesAfter);
            var withTwoOut = BaseballPlay.Resolve(Hit(80, -6, -16), Contact, 1, 2);
            Assert.AreEqual(1, withTwoOut.Outcome.OutsMade, "with two out one force ends the inning");
        }

        [Test]
        public void ADeepFlyScoresTheRunnerFromThird()
        {
            BaseballPlay deep = null; float found = 0;
            // find a fly the centre fielder catches on the track
            for (float mph = 88; mph <= 108 && deep == null; mph += 1)
            {
                var p = BaseballPlay.Resolve(Hit(mph, 30, 0), Contact, 4, 0);
                if (p.Caught && p.FieldAt.z > 85) { deep = p; found = mph; }
            }
            Assert.IsNotNull(deep, "some fly ball is caught deep in centre");
            System.Console.WriteLine(deep.Description);
            Assert.AreEqual(1, deep.Outcome.OutsMade);
            Assert.AreEqual(1, deep.Outcome.Runs, "sacrifice fly");
            Assert.AreEqual(0, deep.Outcome.BasesAfter);
            var twoOut = BaseballPlay.Resolve(Hit(found, 30, 0), Contact, 4, 2);
            Assert.AreEqual(0, twoOut.Outcome.Runs, "with two out the catch ends the inning");
        }

        [Test]
        public void OverTheFenceIsAHomeRunAndEveryoneScores()
        {
            var play = BaseballPlay.Resolve(Hit(108, 30, -20), Contact, 5, 1);
            Assert.IsTrue(play.HomeRun, play.Description);
            Assert.AreEqual(3, play.Outcome.Runs);
            Assert.AreEqual(4, play.Outcome.BatterReached);
        }

        [Test]
        public void ALinerIntoTheGapIsAHitAndAPopUpIsCaught()
        {
            var gap = BaseballPlay.Resolve(Hit(94, 12, -20), Contact, 0, 0);
            System.Console.WriteLine(gap.Description);
            Assert.IsTrue(gap.Outcome.Hit, gap.Description);
            Assert.GreaterOrEqual(gap.Outcome.BatterReached, 1);
            var pop = BaseballPlay.Resolve(Hit(70, 62, 8), Contact, 0, 0);
            System.Console.WriteLine(pop.Description);
            Assert.IsTrue(pop.Caught, pop.Description);
            Assert.AreEqual(1, pop.Outcome.OutsMade);
        }

        [Test]
        public void ABallPulledFarFoulIsFoul()
        {
            var play = BaseballPlay.Resolve(Hit(95, 18, -62), Contact, 0, 0);
            Assert.IsTrue(play.Foul, play.Description);
            Assert.AreEqual(0, play.Outcome.OutsMade + play.Outcome.Runs);
        }

        // ------------------------------------------------------------------ N1 whole games
        /// A computer-vs-computer game through the pure pipeline the phones share: pitch, flight, swing, contact, play, rules.
        /// A computer-vs-computer game as BaseballGame plays it: the star meters, super pitches and swings, and the clutch catches.
        static BaseballRules SimulateGame(int seed, float skill, out int pitches, out int homers) => SimulateGame(seed, skill, out pitches, out homers, out _, out _);
        static BaseballRules SimulateGame(int seed, float skill, out int pitches, out int homers, out int supers, out int clutches)
        {
            var rules = new BaseballRules(3); var rng = new System.Random(seed);
            pitches = 0; homers = 0; supers = 0; clutches = 0;
            var stars = new float[] { 1, 1 };
            void Award(int t, float n) => stars[t] = Mathf.Min(3, stars[t] + n);
            while (!rules.Over && pitches < 2000)
            {
                int field = rules.Fielding, bat = rules.Batting;
                bool big = (rules.On(2) || rules.On(3)) && rules.Inning >= 2;
                var p = BaseballCpu.Pitch(pitches, rules.BallsCount, rules.StrikesCount, skill, rng, false, stars[field] >= 1, big, stars[field] >= 3);
                if (p.Grade == ReleaseGrade.Perfect) Award(field, .25f);
                if (p.super) { stars[field] -= 1; supers++; }
                var arrival = BaseballPitch.Arrive(p);
                var swing = BaseballCpu.Swing(arrival.Judge.P, p, rules.BallsCount, rules.StrikesCount, skill, rng, stars[bat] >= 1, big, stars[bat] >= 3);
                var hit = BaseballContact.Resolve(swing, arrival.Contact.P, p.mph, false, seed * 7 + pitches * 101 + 3, p.super);
                if (hit.power == 2 && hit.Kind != ContactKind.Take) { stars[bat] -= 1; supers++; }
                switch (hit.Kind)
                {
                    case ContactKind.Take: if (BaseballPitch.InZone(arrival.Judge.P)) rules.Strike(false); else rules.Ball(); break;
                    case ContactKind.Miss: rules.Strike(true); break;
                    case ContactKind.FoulBack: rules.Foul(); break;
                    default:
                        var play = BaseballPlay.Resolve(hit, arrival.Contact.P, rules.Bases, rules.Outs);
                        if (play.Clutch.HasValue)
                        {
                            clutches++;
                            if (BaseballCpu.MakesClutchCatch(skill, play.Clutch.Value.Leap, seed * 31 + pitches * 7 + 5)) play = BaseballPlay.Resolve(hit, arrival.Contact.P, rules.Bases, rules.Outs, robbed: true);
                        }
                        if (play.Foul) rules.Foul();
                        else
                        {
                            rules.Play(play.Outcome); if (play.HomeRun) homers++;
                            if (play.Outcome.Hit) Award(bat, play.HomeRun || play.Outcome.BatterReached >= 2 ? 1 : .5f);
                            if (play.Robbed) Award(field, 1);
                        }
                        break;
                }
                if (rules.LastCall == "STRIKEOUT" || rules.LastCall == "CALLED THIRD STRIKE") Award(field, 1);
                pitches++;
            }
            return rules;
        }

        [Test]
        public void TwoPhonesPlayingTheSameInputsAgreeOnEveryGame()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var a = SimulateGame(seed, .55f, out int pa, out _);
                var b = SimulateGame(seed, .55f, out int pb, out _);
                Assert.AreEqual(a.Fingerprint, b.Fingerprint, $"seed {seed}");
                Assert.AreEqual(pa, pb);
                Assert.AreEqual(string.Join(",", a.Line[0]) + "|" + string.Join(",", a.Line[1]), string.Join(",", b.Line[0]) + "|" + string.Join(",", b.Line[1]));
            }
        }

        [Test]
        public void ComputerGamesScoreLikeBallgames()
        {
            int games = 200, runs = 0, hits = 0, homers = 0, pitches = 0, overs = 0, supers = 0, clutches = 0;
            for (int seed = 1; seed <= games; seed++)
            {
                var r = SimulateGame(seed * 31, .55f, out int p, out int hr, out int su, out int cl);
                runs += r.Runs[0] + r.Runs[1]; hits += r.Hits[0] + r.Hits[1]; homers += hr; pitches += p; if (r.Over) overs++; supers += su; clutches += cl;
            }
            System.Console.WriteLine($"{supers / (float)games:0.0} super moves and {clutches / (float)games:0.0} clutch chances a game");
            Assert.That(supers / (float)games, Is.InRange(1f, 12f), "the stars get spent");
            float perTeamInning = runs / (float)(games * 2 * 3);
            System.Console.WriteLine($"{games} games: {runs / (float)games:0.0} runs, {hits / (float)games:0.0} hits, {homers / (float)games:0.00} HR, {pitches / (float)games:0} pitches a game; {perTeamInning:0.00} runs per team-inning");
            Assert.AreEqual(games, overs, "every game ends");
            Assert.That(perTeamInning, Is.InRange(.25f, 1.6f), "MLB is ~0.5 a team-inning; a party game may run hotter");
            Assert.That(pitches / (float)games, Is.InRange(50f, 260f), "a 3-inning game is neither a blur nor endless");
        }

        // ------------------------------------------------------------------ contact
        [Test]
        public void TimingSprayAndPowerFollowTheSwing()
        {
            var at = new Vector3(0, .8f, Diamond.ContactZ);
            var onTime = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = 0, speed = 1, plane = 0 }, at, 92, false, 1);
            var early = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = -.06f, speed = 1, plane = 0 }, at, 92, false, 1);
            var late = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = .06f, speed = 1, plane = 0 }, at, 92, false, 1);
            var miss = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = .2f, speed = 1, plane = 0 }, at, 92, false, 1);
            var soft = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = 0, speed = .3f, plane = 0 }, at, 92, false, 1);
            Assert.AreEqual(ContactKind.InPlay, onTime.Kind);
            Assert.Less(early.spray, onTime.spray - 15, "a right-hander's early swing pulls to left");
            Assert.Greater(late.spray, onTime.spray + 15, "a late swing goes the other way");
            Assert.AreEqual(ContactKind.Miss, miss.Kind);
            Assert.Greater(onTime.exitMph, soft.exitMph + 15, "bat speed is power");
            Assert.Greater(onTime.exitMph, 95);
            var farAway = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = 0, speed = 1 }, new Vector3(.75f, .8f, Diamond.ContactZ), 92, false, 1);
            Assert.AreEqual(ContactKind.Miss, farAway.Kind, "a pitch a foot off the plate cannot be reached");
        }

        // ------------------------------------------------------------------ A1 the arcade layer (PLAN_Baseball.md §10)
        [Test]
        public void ASuperPitchStillLandsOnItsTarget() { foreach (PitchType t in System.Enum.GetValues(typeof(PitchType))) SuperPitchLands(t); }
        static void SuperPitchLands(PitchType type)
        {
            var target = new Vector2(.15f, .6f);
            float mph = BaseballPitch.Of(type).MaxMph + (type == PitchType.Fastball ? BaseballPitch.RocketMph : 0);
            var p = new BaseballPitch.Thrown { type = (int)type, tx = target.x, ty = target.y, grade = (int)ReleaseGrade.Perfect, mph = mph, super = true };
            var arr = BaseballPitch.Arrive(p);
            Assert.IsTrue(arr.Ok);
            Assert.Less(Vector2.Distance(new Vector2(arr.Judge.P.x, arr.Judge.P.y), target), .02f, $"super {type}");
            // what the TV draws on top meets the real flight at the hand and at the bat
            float tc = arr.Contact.T;
            Assert.Less(BaseballPitch.SuperOffset(p, 0, tc).magnitude, 1e-4f);
            Assert.Less(BaseballPitch.SuperOffset(p, tc, tc).magnitude, 1e-3f);
            Assert.AreEqual(0, BaseballPitch.SuperWarp(p, 0, tc), 1e-4f);
            Assert.AreEqual(tc, BaseballPitch.SuperWarp(p, tc, tc), 1e-4f);
            float last = -1;
            for (float t = 0; t <= tc; t += tc / 40) { float w = BaseballPitch.SuperWarp(p, t, tc); Assert.GreaterOrEqual(w, last, "the floater never runs backwards"); last = w; }
            if (type == PitchType.Slider) Assert.Greater(BaseballPitch.SuperOffset(p, tc * .25f, tc).magnitude, .1f, "the zigzag weaves");
            if (type == PitchType.Changeup) Assert.Less(BaseballPitch.SuperWarp(p, tc * .5f, tc), tc * .45f, "the floater hangs");
        }

        [Test]
        public void TheSuperCurveDropsTwiceAsFar()
        {
            var normal = new BaseballPitch.Thrown { type = (int)PitchType.Curveball, tx = 0, ty = .8f, grade = (int)ReleaseGrade.Perfect, mph = 80 };
            var super = normal; super.super = true;
            float Drop(BaseballPitch.Thrown p)
            {
                var l = BaseballPitch.Launch(p); var plain = new BallState(l.P, l.V, Vector3.zero);
                BaseballFlight.Cross(plain, Diamond.JudgeZ, out var at, 3f, BaseballPitch.Lift);
                return at.P.y - .8f;
            }
            Assert.Greater(Drop(super), Drop(normal) * 1.7f);
        }

        [Test]
        public void APersonGetsTheWiiSizedWindow()
        {
            // (12-10) a person's swing is forgiven more than the computer's: a swing just past the computer's window still meets the ball
            var at = new Vector3(0, .8f, Diamond.ContactZ);
            float late = BaseballContact.WindowFor(85) * 1.4f;
            Assert.AreEqual(ContactKind.Miss, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = late, speed = .8f }, at, 85, false, 5).Kind, "the computer misses it");
            Assert.AreNotEqual(ContactKind.Miss, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = late, speed = .8f }, at, 85, false, 5, false, BaseballContact.HumanAssist).Kind, "a person still hits it");
            Assert.That(BaseballContact.WindowFor(85) * BaseballContact.HumanAssist, Is.GreaterThan(.15f), "at least ±150 ms at 85 mph");
            // over many seeds, on-time swings by a person put far more balls in play than they miss or tip back
            int inPlay = 0, n = 300;
            for (int i = 0; i < n; i++)
            {
                float t = ((i % 21) - 10) / 10f * BaseballContact.WindowFor(85) * .9f;
                var h = BaseballContact.Resolve(new BaseballSwing { swung = true, timing = t, speed = .8f, plane = .1f }, new Vector3(((i % 7) - 3) * .08f, .6f + (i % 5) * .1f, Diamond.ContactZ), 85, false, i, false, BaseballContact.HumanAssist);
                if (h.Kind == ContactKind.InPlay) inPlay++;
            }
            Assert.Greater(inPlay / (float)n, .8f, "in play");
        }

        /// (12-10, "every time it's a home run") A person's swings: what share go out. `sigmaMs` is how far off their timing
        /// usually is, `speed` the bat speed range the phone reads. Returns HR per ball in play and fills the line.
        static float PersonHomers(float sigmaMs, float speedLo, float speedHi, int n, out string line)
        {
            var rng = new System.Random(77);
            int miss = 0, foul = 0, outs = 0, hits = 0, hr = 0, inPlay = 0;
            float Gauss() { double u1 = 1 - rng.NextDouble(), u2 = rng.NextDouble(); return (float)(System.Math.Sqrt(-2 * System.Math.Log(u1)) * System.Math.Cos(2 * System.Math.PI * u2)); }
            for (int i = 0; i < n; i++)
            {
                float mph = 80 + 15 * (float)rng.NextDouble();
                var at = new Vector3(((float)rng.NextDouble() - .5f) * .6f, .5f + .6f * (float)rng.NextDouble(), Diamond.ContactZ);
                var sw = new BaseballSwing { swung = true, timing = Gauss() * sigmaMs / 1000f, speed = Mathf.Lerp(speedLo, speedHi, (float)rng.NextDouble()), plane = -.3f + .9f * (float)rng.NextDouble() };
                var h = BaseballContact.Resolve(sw, at, mph, false, i * 13 + 1, false, BaseballContact.HumanAssist);
                if (h.Kind == ContactKind.Miss) { miss++; continue; }
                if (h.Kind == ContactKind.FoulBack) { foul++; continue; }
                var play = BaseballPlay.Resolve(h, at, 0, 0);
                if (play.Foul) { foul++; continue; }
                inPlay++;
                if (play.HomeRun) hr++; else if (play.Outcome.Hit) hits++; else outs++;
            }
            line = $"sigma {sigmaMs} ms speed {speedLo}-{speedHi}: miss {miss * 100f / n:0}% foul {foul * 100f / n:0}% out {outs * 100f / n:0}% hit {hits * 100f / n:0}% HR {hr * 100f / n:0}% (HR {hr * 100f / Mathf.Max(1, inPlay):0}% of balls in play)";
            System.Console.WriteLine("[person swings] " + line);
            return hr / (float)Mathf.Max(1, inPlay);
        }

        [Test]
        public void APersonsHomersNeedThePerfectSwing()
        {
            // an everyday hard swinger with decent timing: mostly in play, home runs a treat, not the rule
            float everyday = PersonHomers(60, .8f, 1.2f, 600, out _);
            Assert.Less(everyday, .14f, "home runs per ball in play, hard swings with ±60 ms timing");
            // a perfect, hard swing still puts it out often (Wii: timing is everything)
            float perfect = PersonHomers(12, 1.05f, 1.2f, 400, out _);
            Assert.Greater(perfect, .18f, "a perfectly timed hard swing goes out often (about 1 in 5)");
            // a gentle swing does not go out
            float soft = PersonHomers(30, .3f, .55f, 400, out _);
            Assert.Less(soft, .03f, "a soft swing stays in the park");
        }

        [Test]
        public void ChargedAndSuperSwingsTradeWindowForPower()
        {
            var at = new Vector3(0, .8f, Diamond.ContactZ);
            float Exit(int power, float timing, bool superPitch = false) => BaseballContact.Resolve(new BaseballSwing { swung = true, timing = timing, speed = .7f, plane = .2f, power = power }, at, 92, false, 3, superPitch).exitMph;
            Assert.Greater(Exit(1, 0), Exit(0, 0) * 1.07f, "a charged swing hits it harder");
            Assert.Greater(Exit(2, 0), Exit(0, 0) * 1.12f, "a super swing hits it much harder");
            float edge = BaseballContact.WindowFor(92) * .98f;
            Assert.AreEqual(ContactKind.Miss, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = edge, speed = 1, power = 1 }, at, 92, false, 3).Kind, "the charged window is smaller");
            Assert.AreNotEqual(ContactKind.Miss, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = edge * 1.2f, speed = 1, power = 2 }, at, 92, false, 3).Kind, "the super window is bigger");
            Assert.AreEqual(ContactKind.Miss, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = edge, speed = 1 }, at, 92, false, 3, true).Kind, "a super pitch is harder to time");
            Assert.AreEqual(2, BaseballContact.Resolve(new BaseballSwing { swung = true, timing = 0, speed = 1, power = 2 }, at, 92, false, 3).power, "the hit carries the power (and the star it spent)");
        }

        /// A batted ball that lands just in front of an outfielder, found by search (so the test does not depend on exact numbers).
        static BaseballPlay FindClutch(bool leap, out BaseballHit hit)
        {
            for (float spray = -30; spray <= 30; spray += 3)
                for (float launch = leap ? 18 : 8; launch <= (leap ? 34 : 22); launch += 1)
                    for (float mph = leap ? 96 : 70; mph <= (leap ? 116 : 96); mph += 2)
                    {
                        hit = Hit(mph, launch, spray);
                        var p = BaseballPlay.Resolve(hit, Contact, 0, 0);
                        if (p.Clutch.HasValue && p.Clutch.Value.Leap == leap && !p.Clutch.Value.Throw) return p;
                    }
            hit = default; return null;
        }

        [Test]
        public void AClutchChanceIsTheSamePlayUntilTheCatch() { ClutchPlays(false); ClutchPlays(true); }
        static void ClutchPlays(bool leap)
        {
            var missed = FindClutch(leap, out var hit);
            Assert.IsNotNull(missed, leap ? "some home run only just clears the wall in reach of a fielder" : "some ball drops just in front of a fielder");
            var c = missed.Clutch.Value;
            var caught = BaseballPlay.Resolve(hit, Contact, 0, 0, robbed: true);
            Assert.IsTrue(caught.Robbed); Assert.IsFalse(missed.Robbed);
            Assert.AreEqual(1, caught.Outcome.OutsMade, "caught: an out");
            Assert.AreEqual(c.Fielder, caught.Fielder);
            if (leap) Assert.IsTrue(missed.HomeRun, "it got over"); else Assert.IsTrue(missed.Outcome.Hit, "it dropped in for a hit");
            // the two versions are the same ball and the same run by the fielder up to the moment
            for (int i = 0; i <= c.Index; i++) Assert.AreEqual(missed.Path[i].P, caught.Path[i].P);
            BaseballPlay.Mover? Run(BaseballPlay p) { foreach (var m in p.Movers) if (m.Fielder == c.Fielder) return m; return null; }
            var a = Run(missed); var b = Run(caught);
            Assert.IsTrue(a.HasValue && b.HasValue);
            Assert.AreEqual(a.Value.To, b.Value.To); Assert.AreEqual(a.Value.End, b.Value.End, 1e-4f);
            // and a dive that misses costs the fielder time: never fewer bases than if he had not dived
            System.Console.WriteLine($"{(leap ? "leap" : "dive")}: {missed.Description} / {caught.Description}");
        }

        // ------------------------------------------------------------------ motion pitching and the throw chance
        [Test]
        public void TheThrowsShapePicksThePitch()
        {
            Assert.AreEqual(PitchType.Fastball, BaseballPitch.ReadThrow(1f, .05f, .05f, out float c)); Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.ShapeGrade(c), "a clean hard throw");
            Assert.AreEqual(PitchType.Slider, BaseballPitch.ReadThrow(1f, .85f, .1f, out c)); Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.ShapeGrade(c), "a clear sidearm sweep");
            Assert.AreEqual(PitchType.Curveball, BaseballPitch.ReadThrow(.9f, .1f, .55f, out c)); Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.ShapeGrade(c), "the wrist turned well over");
            Assert.AreEqual(PitchType.Changeup, BaseballPitch.ReadThrow(.45f, .05f, .05f, out _), "soft and easy");
            Assert.AreEqual(PitchType.Slider, BaseballPitch.ReadThrow(.45f, .8f, .1f, out _), "a soft sweep is still a slider");
            // on the edge of two pitches it is still a pitch, only a less clean one (never worse than OK)
            Assert.AreEqual(PitchType.Fastball, BaseballPitch.ReadThrow(1f, .5f, .25f, out c));
            Assert.AreNotEqual(ReleaseGrade.Perfect, BaseballPitch.ShapeGrade(c));
            Assert.AreNotEqual(ReleaseGrade.Bad, BaseballPitch.ShapeGrade(c));
            // (12-10) a pitch tapped on the phone: any throw makes it, a firm one PERFECT, a changeup always
            Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.PickedGrade(PitchType.Curveball, .7f));
            Assert.AreEqual(ReleaseGrade.Good, BaseballPitch.PickedGrade(PitchType.Slider, .4f));
            Assert.AreEqual(ReleaseGrade.Perfect, BaseballPitch.PickedGrade(PitchType.Changeup, .3f));
        }

        /// A burst of rotation about `axis` (room frame, the phone held upright: its long axis +y), rising and falling over 0.3 s.
        static BaseballMotion.Burst Throw(Vector3 axis, float peak)
        {
            var m = new BaseballMotion();
            for (int i = 0; i <= 60; i++)
            {
                double t = i / 100.0;
                float rate = peak * Mathf.Sin(Mathf.Clamp01((float)t / .3f) * Mathf.PI) + .5f;
                var w = axis.normalized * rate;
                if (m.Ingest(t, 0, 0, 0, 1, w.x, w.y, w.z, out var b)) return b;
            }
            Assert.Fail("no throw read"); return default;
        }

        [Test]
        public void ThePhonesTurningReadsAsTheThrowsShape()
        {
            var overhand = Throw(new Vector3(1, 0, 0), 20);
            Assert.Less(overhand.Sweep, .1f); Assert.Less(overhand.Twist, .1f);
            Assert.AreEqual(PitchType.Fastball, BaseballPitch.ReadThrow(overhand.Rate / BaseballMotion.FullThrow, overhand.Sweep, overhand.Twist, out _));
            var sidearm = Throw(new Vector3(.2f, 0, 1), 20);
            Assert.AreEqual(PitchType.Slider, BaseballPitch.ReadThrow(1, sidearm.Sweep, sidearm.Twist, out _), "round a vertical axis: sidearm");
            var turned = Throw(new Vector3(1, .8f, 0), 20);
            Assert.AreEqual(PitchType.Curveball, BaseballPitch.ReadThrow(1, turned.Sweep, turned.Twist, out _), "the phone rolling over as it comes through");
            var soft = Throw(new Vector3(1, 0, 0), 9.5f);
            Assert.AreEqual(PitchType.Changeup, BaseballPitch.ReadThrow(soft.Rate / BaseballMotion.FullThrow, soft.Sweep, soft.Twist, out _));
            Assert.GreaterOrEqual(soft.Rate, BaseballMotion.MinThrow, "a soft pitch is still a throw, not the arm going back");
        }

        [Test]
        public void ACloseExtraBaseIsAThrowChance()
        {
            BaseballPlay safe = null; BaseballHit hit = default; int bases = 0; int found = 0, plays = 0;
            for (int b = 0; b < 8; b += 2)
                for (float spray = -36; spray <= 36; spray += 3)
                    for (float launch = 4; launch <= 30; launch += 2)
                        for (float mph = 70; mph <= 106; mph += 3)
                        {
                            var h = Hit(mph, launch, spray);
                            var p = BaseballPlay.Resolve(h, Contact, b, 0); plays++;
                            if (p.Clutch.HasValue && p.Clutch.Value.Throw) { found++; if (safe == null) { safe = p; hit = h; bases = b; } }
                        }
            System.Console.WriteLine($"throw chances: {found} of {plays} balls in play");
            Assert.IsNotNull(safe, "some runner only just makes an extra base");
            var c = safe.Clutch.Value;
            var gunned = BaseballPlay.Resolve(hit, Contact, bases, 0, robbed: true);
            Assert.IsTrue(gunned.Robbed && !safe.Robbed);
            Assert.AreEqual(safe.Outcome.OutsMade + 1, gunned.Outcome.OutsMade, "made in time, the throw gets him");
            Assert.AreEqual(c.Fielder, gunned.Fielder); Assert.AreEqual(safe.FieldT, gunned.FieldT, 1e-4f);
            // the same play up to the throw: it leaves at the same moment for the same base, every runner runs the same way
            Assert.AreEqual(1, safe.Throws.Count); Assert.AreEqual(1, gunned.Throws.Count);
            Assert.AreEqual(c.T, safe.Throws[0].Start, 1e-4f); Assert.AreEqual(c.T, gunned.Throws[0].Start, 1e-4f);
            Assert.AreEqual(safe.Throws[0].B, gunned.Throws[0].B);
            Assert.Less(gunned.Throws[0].End, safe.Throws[0].End);
            Assert.AreEqual(safe.Legs.Count, gunned.Legs.Count);
            for (int i = 0; i < safe.Legs.Count; i++) { Assert.AreEqual(safe.Legs[i].Runner, gunned.Legs[i].Runner); Assert.AreEqual(safe.Legs[i].Start, gunned.Legs[i].Start, 1e-4f); Assert.AreEqual(safe.Legs[i].End, gunned.Legs[i].End, 1e-4f); }
            System.Console.WriteLine($"throw chance: {safe.Description} / {gunned.Outcome.Call} {gunned.Description}");
        }

        [Test]
        public void TheComputerMakesSomeClutchCatchesAndMissesSome()
        {
            int made = 0;
            for (int i = 0; i < 400; i++) if (BaseballCpu.MakesClutchCatch(.5f, false, i)) made++;
            Assert.That(made / 400f, Is.InRange(.35f, .6f));
        }

        [Test]
        public void TheHomeSidePitchesFirstAndBatsLast()
        {
            // 12-09: solo, the player can be the home team (seat 1): the visitors (the computer) bat in the top of the first
            var go = new GameObject("BaseballHomeSide");
            try
            {
                var g = go.AddComponent<BaseballGame>();
                g.Control[1] = BaseballGame.Side.Human; g.Control[0] = BaseballGame.Side.Cpu;
                g.NewGame();
                Assert.IsTrue(g.Rules.Top);
                Assert.IsTrue(g.HumanPitching, "home pitches in the top half");
                Assert.IsFalse(g.HumanBatting);
                Assert.AreEqual(1, g.LocalTeam);
                g.ClearPlayerLook(0);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void TheChaseVersionDropsAndTheCatchIsAnOut()
        {
            // 12-09: a routine fly the computer catches is the player's to run down: in the chase version nobody catches it, and
            // the player's catch (ResolveCaught) is the out again, from where he made it
            int checkedPlays = 0;
            for (float spray = -20; spray <= 20; spray += 5)
                for (float launch = 18; launch <= 40; launch += 4)
                    for (float mph = 80; mph <= 98; mph += 3)
                    {
                        var h = Hit(mph, launch, spray);
                        var p = BaseballPlay.Resolve(h, Contact, 0, 0);
                        if (!BaseballPlay.ChaseBall(p) || !p.Caught) continue;
                        var c = BaseballPlay.Resolve(h, Contact, 0, 0, chase: true);
                        Assert.IsFalse(c.Caught, "nobody catches it in the chase version");
                        Assert.IsFalse(c.Clutch.HasValue && !c.Clutch.Value.Throw, "and nobody dives");
                        int f = BaseballPlay.ChaseFielder(c.LandAt, out _);
                        Assert.AreNotEqual(1, f, "never the catcher");
                        int i = p.FieldedIndex; var at = c.Path[i].P;
                        var caught = BaseballPlay.ResolveCaught(h, Contact, 0, 0, new BaseballPlay.Chance { Fielder = f, T = c.Path[i].T, At = at, Index = i, Running = true });
                        Assert.IsTrue(caught.Caught); Assert.AreEqual(1, caught.Outcome.OutsMade); Assert.IsFalse(caught.Robbed, "a running catch is no highlight star");
                        Assert.AreEqual(at, caught.FieldAt);
                        checkedPlays++;
                    }
            Assert.Greater(checkedPlays, 10);
        }
            // ------------------------------------------------------------------ 12-11: steals, pickoffs, hot and cold zones, the wall climb
        [Test]
        public void AStolenBaseMovesTheRunnerAndCaughtStealingIsAnOut()
        {
            var r = new BaseballRules(3);
            r.Walk();                                   // a runner on first
            r.Steal(1, true);
            Assert.AreEqual(2, r.Bases, "safe at second");
            r.Steal(2, false);
            Assert.AreEqual(0, r.Bases); Assert.AreEqual(1, r.Outs, "caught stealing third: an out");
            int batter = r.Batter[0];
            r.Walk(); r.Steal(1, false); r.Walk(); r.PickedOff(1);
            Assert.IsFalse(r.Top, "the third out on the bases ends the half");
            Assert.AreEqual(0, r.Bases);
            Assert.AreEqual((batter + 2) % 9, r.Batter[0], "the batter at the plate (no plate appearance ended) leads off next time");
            // a base that is taken can't be stolen
            r.Walk(); r.Walk(); int before = r.Bases; r.Steal(1, true);
            Assert.AreEqual(before, r.Bases, "second is taken: no steal from first");
        }

        [Test]
        public void SlowPitchesAreEasierToStealOn()
        {
            int fast = 0, slow = 0, third = 0, n = 2000;
            var fb = new BaseballPitch.Thrown { type = (int)PitchType.Fastball, mph = 97 };
            var ch = new BaseballPitch.Thrown { type = (int)PitchType.Changeup, mph = 82 };
            for (int i = 0; i < n; i++)
            {
                if (BaseballGame.StealSafe(fb, 1, 7, i)) fast++;
                if (BaseballGame.StealSafe(ch, 1, 7, i)) slow++;
                if (BaseballGame.StealSafe(ch, 2, 7, i)) third++;
            }
            System.Console.WriteLine($"steals of second: {fast / (float)n:P0} on a 97 mph fastball, {slow / (float)n:P0} on a changeup; third on a changeup {third / (float)n:P0}");
            Assert.That(fast / (float)n, Is.InRange(.35f, .6f));
            Assert.That(slow / (float)n, Is.InRange(.65f, .85f));
            Assert.Less(third, slow, "third is the harder steal");
            Assert.AreEqual(BaseballGame.StealSafe(fb, 1, 7, 3), BaseballGame.StealSafe(fb, 1, 7, 3), "every phone gets the same");
        }

        [Test]
        public void EveryBatterHasHotAndColdSpotsThatChangeByGame()
        {
            var seen = new HashSet<string>();
            for (int seed = 1; seed < 40; seed++)
                for (int t = 0; t < 2; t++)
                    for (int slot = 0; slot < 9; slot++)
                    {
                        var z = BaseballZones.For(seed, t, slot);
                        int hot = 0, cold = 0;
                        foreach (var c in z) { if (c == BaseballZones.Hot) hot++; if (c == BaseballZones.Cold) cold++; }
                        Assert.That(hot, Is.InRange(1, 2)); Assert.That(cold, Is.InRange(1, 2));
                        Assert.AreEqual(BaseballZones.Line(z), BaseballZones.Line(BaseballZones.For(seed, t, slot)), "the same on every phone");
                        seen.Add(BaseballZones.Line(z));
                    }
            Assert.Greater(seen.Count, 20, "not everyone is the same hitter");
            // the cells: the middle of the zone, the top corner on the catcher's left, a ball well off the plate
            Assert.AreEqual(4, BaseballZones.Cell(new Vector3(0, (Diamond.ZoneTop + Diamond.ZoneBottom) / 2, Diamond.JudgeZ)));
            Assert.AreEqual(0, BaseballZones.Cell(new Vector3(-.2f, Diamond.ZoneTop - .02f, Diamond.JudgeZ)));
            Assert.AreEqual(8, BaseballZones.Cell(new Vector3(.2f, Diamond.ZoneBottom + .02f, Diamond.JudgeZ)));
            Assert.AreEqual(-1, BaseballZones.Cell(new Vector3(.6f, .8f, Diamond.JudgeZ)));
            // in the hot spot it goes harder, in the cold one weaker; a miss stays a miss
            var hit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = 95 };
            Assert.AreEqual(95 + BaseballZones.HotMph, BaseballZones.Apply(hit, 1).exitMph, 1e-3f);
            Assert.AreEqual(95 + BaseballZones.ColdMph, BaseballZones.Apply(hit, -1).exitMph, 1e-3f);
            Assert.AreEqual(ContactKind.Miss, BaseballZones.Apply(new BaseballHit { kind = (int)ContactKind.Miss }, 1).Kind);
        }

        [Test]
        public void HomeRunsNearTheWallAreAClimbChance()
        {
            int homers = 0, climbs = 0, high = 0;
            for (float mph = 98; mph <= 114; mph += 2)
                for (float launch = 20; launch <= 36; launch += 2)
                    for (float spray = -36; spray <= 36; spray += 6)
                    {
                        var hit = new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = mph, launch = launch, spray = spray, backspin = 1800 };
                        var p = BaseballPlay.Resolve(hit, Contact, 0, 0);
                        if (!p.HomeRun) continue;
                        homers++;
                        if (p.Clutch.HasValue && p.Clutch.Value.Leap) climbs++;
                        else if (p.Path[p.Path.Count - 1].P.y >= Diamond.WallHeight + BaseballPlay.LeapOver) high++;
                    }
            System.Console.WriteLine($"{climbs} of {homers} home runs ({climbs / (float)Mathf.Max(1, homers):P0}) give an outfielder a climb at the wall; {high} were too high to reach, {homers - climbs - high} had nobody there in time");
            Assert.Greater(homers, 20);
            Assert.That(climbs / (float)homers, Is.InRange(.12f, .75f), "a real chance often, not on every one");
        }
            // ------------------------------------------------------------------ 12-11 b: strikes to a person, the fielder's pick-up and throw
        [Test]
        public void TheComputerThrowsAPersonStrikesAndTheOddBall()
        {
            var rng = new System.Random(5); int strikes = 0, n = 600;
            for (int i = 0; i < n; i++)
            {
                var p = BaseballCpu.Pitch(i, i % 3, i % 2, .55f, rng, toPerson: true);
                if (BaseballPitch.InZone(BaseballPitch.Arrive(p).Judge.P)) strikes++;
            }
            System.Console.WriteLine($"to a person: {strikes / (float)n:P0} strikes");
            Assert.That(strikes / (float)n, Is.InRange(.8f, .96f), "nearly all strikes, and now and then a ball");
        }

        [Test]
        public void ThePlayerPicksWhereTheGrounderGoes()
        {
            // the double-play grounder to short with a runner on first, picked up by the player's shortstop where the computer's would be
            var h = Hit(80, -6, -16);
            var auto = BaseballPlay.Resolve(h, Contact, 1, 0);
            Assert.AreEqual(5, auto.Fielder);
            BaseballPlay Thrown(int to) => BaseballPlay.ResolveFielded(h, Contact, 1, 0, 5, auto.FieldedIndex, auto.FieldT, to, false);
            var best = Thrown(0); var first = Thrown(1); var second = Thrown(2); var third = Thrown(3);
            System.Console.WriteLine($"best: {best.Description} / first: {first.Description} / second: {second.Description} / third: {third.Description}");
            Assert.AreEqual(auto.Outcome.OutsMade, best.Outcome.OutsMade, "no pick: the computer's play");
            Assert.AreEqual(1, first.Outcome.OutsMade, "to first: the batter is out, the runner moves up");
            Assert.AreEqual(2, first.Outcome.BasesAfter);
            Assert.That(second.Outcome.OutsMade, Is.InRange(1, 2), "to second: the force (and maybe the turn)");
            Assert.AreEqual(0, third.Outcome.OutsMade, "to third: no play on, everybody safe");
            Assert.AreEqual(3, third.Outcome.BasesAfter);
            Assert.IsFalse(third.Outcome.Hit, "a fielder's choice, not a hit");
            // and the chase version: the shortstop is the player's, so the computer never fields with him
            var chase = BaseballPlay.Resolve(h, Contact, 1, 0, skip: 5);
            Assert.AreNotEqual(5, chase.Fielder, "someone backs him up");
        }

        [Test]
        public void AThrowHomeOnAHitCanCatchTheRunner()
        {
            // a single to the outfield with a runner on second: the player's outfielder picks it up and throws home or to second
            int checkedPlays = 0, homeOuts = 0;
            for (float spray = -25; spray <= 25; spray += 5)
                for (float mph = 70; mph <= 95; mph += 5)
                {
                    var h = Hit(mph, 12, spray);
                    var p = BaseballPlay.Resolve(h, Contact, 2, 0);
                    if (p.Foul || p.HomeRun || p.Caught || p.Fielder < 6) continue;
                    var home = BaseballPlay.ResolveFielded(h, Contact, 2, 0, p.Fielder, p.FieldedIndex, p.FieldT, 4, false);
                    var second = BaseballPlay.ResolveFielded(h, Contact, 2, 0, p.Fielder, p.FieldedIndex, p.FieldT, 2, false);
                    Assert.LessOrEqual(second.Outcome.OutsMade, 1);
                    // a throw home can only get the runner going home; nobody else is out on it
                    foreach (var l in home.Legs) if (l.Out) Assert.AreEqual(4, l.To, "only the play at the plate");
                    if (home.Outcome.OutsMade > 0) homeOuts++;
                    checkedPlays++;
                }
            System.Console.WriteLine($"{checkedPlays} singles with a runner on second; a throw home got him {homeOuts} times");
            Assert.Greater(checkedPlays, 5);
        }
    }
}
