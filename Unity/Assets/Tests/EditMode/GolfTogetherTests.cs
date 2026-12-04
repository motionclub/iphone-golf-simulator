using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using GolfArcade.Course;
using GolfArcade.Multiplayer;

namespace GolfArcade.Tests {
    /// 12-02 (Adnan: "switch sports style where everyone goes at the same time ... random spawns on the tee mound ... each get 30 seconds
    /// to hit the ball, and once someone finishes they get sent to spectate"): the host's rules for golf played together.
    public class GolfTogetherTests {
        static void Step(NetworkGolfRound m,double seconds){for(int i=0;i<Math.Ceiling(seconds*20);i++)m.Step(.05);}
        static NetworkInput Swing(NetworkGolfRound m,long id,float power=.6f)=>new() {action="swing",eventID=id,time=m.State.time,power=power};
        static NetworkGolfRound Together(int golfers,int seed=20)=>new(Enumerable.Range(0,golfers).ToArray(),seed,together:true);
        static NetworkGolfer G(NetworkGolfRound m,int seat)=>m.State.golfers.First(g=>g.seat==seat);

        [Test] public void EveryoneStartsOnTheirOwnSpotOnTheTeeAndSwingsAtOnce() {
            var m=Together(8);
            Assert.True(m.State.together);Assert.AreEqual("play",m.State.phase);Assert.AreEqual(-1,m.State.turn,"no turns");
            var hole=GolfArcade.Course.Course.ByKey("cliffside").Holes[0];
            var spots=m.State.golfers.Select(g=>new CoursePoint(g.x,g.d)).ToArray();
            Assert.True(spots.All(p=>hole.LieAt(p)==CourseLie.Tee),"every spot is on the tee mound");
            for(int i=0;i<spots.Length;i++)for(int j=i+1;j<spots.Length;j++)Assert.GreaterOrEqual(spots[i].DistanceTo(spots[j]),1.9,"room for a swing between golfers");
            Assert.True(m.State.golfers.All(g=>g.play=="aim"));
            // all eight swing in the same moment: eight balls in the air at once
            for(int s=0;s<8;s++)Assert.True(m.Input(s,Swing(m,s+1),m.State.time),$"seat {s} swings while the others are up too");
            Assert.True(m.State.golfers.All(g=>g.play=="flight"),"eight shots in the air");
            Assert.AreEqual(8,m.State.shots.Select(x=>x.id).Distinct().Count());
            CollectionAssert.AreEqual(m.State.golfers.Select(g=>g.seat),m.State.shots.Select(x=>x.seat),"each golfer's own shot");
            Assert.False(m.Input(0,Swing(m,20),m.State.time),"one ball at a time each");
        }
        [Test] public void TheSpotsAreDealtAfreshEachRound() {
            var a=Together(4,1).State.golfers.Select(g=>(g.x,g.d)).ToArray();
            var b=Together(4,2).State.golfers.Select(g=>(g.x,g.d)).ToArray();
            CollectionAssert.AreEquivalent(a.OrderBy(p=>p.x).ThenBy(p=>p.d),b.OrderBy(p=>p.x).ThenBy(p=>p.d),"the same spots on the mound");
            Assert.False(a.SequenceEqual(b),"but who stands where is random");
        }
        [Test] public void EachGolferGoesAtTheirOwnPace() {
            var m=Together(3);
            Assert.True(m.Input(0,Swing(m,1),m.State.time));
            Step(m,3);
            Assert.AreEqual("aim",G(m,1).play,"seat 1 still lining up while seat 0's ball flies");
            var shot=m.State.shots[0];Step(m,Math.Max(shot.duration,shot.shown));
            Assert.True(m.Input(0,new NetworkInput {action="golfResultDone",value=shot.id,eventID=100,time=m.State.time},m.State.time));
            Step(m,.1);
            Assert.AreEqual("aim",G(m,0).play,"seat 0 is on to their second shot");
            Assert.AreEqual(1+shot.penalty,G(m,0).strokes);Assert.AreEqual(0,G(m,1).strokes,"nobody waited for anyone");
            Assert.AreEqual(shot.nextX,G(m,0).x,1e-9);
        }
        [Test] public void TheShotClockPlaysTheShotAfterThirtySeconds() {
            var m=Together(2);
            Step(m,NetworkGolfRound.ShotClockSeconds-1);
            Assert.AreEqual("aim",G(m,1).play);Assert.Greater(m.ShotClockLeft(G(m,1)),0);
            Step(m,1.2);
            Assert.AreEqual("flight",G(m,1).play,"the clock ran out: the shot was played for them");
            Assert.AreEqual(1+m.State.shots[1].penalty,G(m,1).strokes);
            Assert.Greater(m.State.shots[1].carry+m.State.shots[1].roll,30,"a real shot, not a dribble");
        }
        [Test] public void AGolferWhoIsDoneWaitsAndTheHoleEndsWhenEveryoneIs() {
            var m=Together(2);
            // seat 1 picks up (par + 5 strokes reached on the clock alone), seat 0 keeps going: the hole goes on until both are done
            int guard=0;
            while(m.State.hole==0&&m.State.phase=="play"&&guard++<40000) {
                var g0=G(m,0);
                if(g0.play=="aim"&&m.State.time-g0.aimAt>1)m.Input(0,Swing(m,10000+guard,.5f),m.State.time);
                if(g0.play=="flight"||g0.play=="result"){var s=m.State.shots[0];if(m.State.time>=s.start+Math.Max(s.duration,s.shown))m.Input(0,new NetworkInput {action="golfResultDone",value=s.id,eventID=50000+guard,time=m.State.time},m.State.time);}
                if(G(m,0).play=="done"&&G(m,1).play!="done") { Assert.AreEqual("play",m.State.phase,"the hole waits for the golfer still out there"); }
                m.Step(.05);
            }
            Assert.True(m.State.phase=="holeDone"||m.State.hole==1,$"the hole ended (phase {m.State.phase})");
            Assert.True(m.State.golfers.All(g=>g.card[0]>=1));
        }
        [Test] public void BotsAreOneAceSomeDecentAndSomeWeaker() {
            var dealt=BotSkills.Deal(Enumerable.Range(1,7),42);
            var tiers=dealt.Values.Select(BotSkills.Tier).ToList();
            Assert.AreEqual(1,tiers.Count(t=>t=="Ace"));Assert.AreEqual(3,tiers.Count(t=>t=="Decent"));Assert.AreEqual(3,tiers.Count(t=>t=="Weak"));
            CollectionAssert.AreEqual(dealt.OrderBy(k=>k.Key),BotSkills.Deal(Enumerable.Range(1,7),42).OrderBy(k=>k.Key),"every phone deals the same");
            Assert.AreNotEqual(dealt.First(k=>BotSkills.Tier(k.Value)=="Ace").Key,BotSkills.Deal(Enumerable.Range(1,7),43).First(k=>BotSkills.Tier(k.Value)=="Ace").Key,"the ace sits in another seat next match");
            Assert.AreEqual("Ace",BotSkills.Tier(BotSkills.Deal(new[]{3},1)[3]),"a lone bot is the ace");
        }
        [Test] public void EightBotsPlayTogetherAtTheirOwnPaceAndTheAceScoresBest() {
            var byTier=new Dictionary<string,List<int>>{{"Ace",new()},{"Decent",new()},{"Weak",new()}};
            foreach(int seed in new[]{3,5,8,13}) {
                var m=Together(8,seed);m.SetBots(Enumerable.Range(0,8),seed);
                var swungAt=new Dictionary<int,double>();
                for(int t=0;t<40000&&m.State.hole<3&&!m.State.complete;t++) {
                    m.Step(.05);
                    if(m.State.hole==0) foreach(var g in m.State.golfers) if(g.strokes==1&&!swungAt.ContainsKey(g.seat)) swungAt[g.seat]=m.State.time;
                }
                Assert.GreaterOrEqual(m.State.hole,2,"the bots play on by themselves");
                Assert.Greater(swungAt.Values.Max()-swungAt.Values.Min(),1,"not all at the same instant: each bot takes its own time");
                foreach(var g in m.State.golfers) byTier[BotSkills.Tier(m.BotSkill(g.seat))].AddRange(g.card.Take(2));
            }
            double ace=byTier["Ace"].Average(),weak=byTier["Weak"].Average();
            TestContext.WriteLine($"strokes a hole: ace {ace:F2}, decent {byTier["Decent"].Average():F2}, weak {weak:F2}");
            Assert.Less(ace,weak,"the ace beats the weaker bots");
        }
        [Test] public void APlayoffIsPlayedTogetherToo() {
            var m=Together(2);m.SetBots(new[]{0,1},7);
            m.State.golfers[0].card[0]=m.State.golfers[1].card[0]=0;
            for(int t=0;t<80000&&!m.State.complete;t++) m.Step(.05);
            Assert.True(m.State.complete,"the round finished, playoff and all, with nobody's turn to wait on");
        }
    }
}
