using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using GolfArcade.Multiplayer;

namespace GolfArcade.Tests {
    /// 12-04 elimination golf: 5 holes, the bottom of the field cut after each (8 → 6 → 4 → 3 → 2), the 5th hole a 1v1 final.
    public class EliminationGolfTests {
        /// The app's elimination venue: five holes from Cliffside on (PartyModes.golfVenue; Cliffside itself now has four).
        const string Five="cliffside+5";
        static NetworkGolfRound Bots(int players,int seed,bool together) {
            var m=new NetworkGolfRound(Enumerable.Range(0,players).ToArray(),seed,courseKey:Five,together:together,elimination:true);
            m.SetBots(Enumerable.Range(0,players),seed);
            return m;
        }
        /// Plays the round to its end, noting who is still in as each hole starts and every shot's seat and hole.
        static (List<int> fieldAtHole,List<(int seat,int hole)> shots) Play(NetworkGolfRound m) {
            var field=new List<int>();var shots=new List<(int,int)>();int hole=-1;
            m.Shot=s=>shots.Add((s.seat,s.hole));
            for(int t=0;t<200000&&!m.State.complete;t++) {
                if(m.State.hole!=hole){hole=m.State.hole;field.Add(m.State.golfers.Count(g=>!g.Out));}
                m.Step(.1);
            }
            return (field,shots);
        }

        [Test] public void TheFieldComesDownToTwoForTheLastHole() {
            CollectionAssert.AreEqual(new[]{6,4,3,2},Enumerable.Range(0,4).Select(h=>EliminationRules.Keep(8,5,h)).ToArray(),"8 golfers");
            CollectionAssert.AreEqual(new[]{5,4,3,2},Enumerable.Range(0,4).Select(h=>EliminationRules.Keep(7,5,h)).ToArray(),"7 golfers");
            CollectionAssert.AreEqual(new[]{5,4,3,2},Enumerable.Range(0,4).Select(h=>EliminationRules.Keep(6,5,h)).ToArray(),"6 golfers");
            CollectionAssert.AreEqual(new[]{3,2,2,2},Enumerable.Range(0,4).Select(h=>EliminationRules.Keep(4,5,h)).ToArray(),"4 golfers");
            CollectionAssert.AreEqual(new[]{2,2,2,2},Enumerable.Range(0,4).Select(h=>EliminationRules.Keep(2,5,h)).ToArray(),"2 golfers: no cut");
            for(int n=2;n<=8;n++) for(int h=0;h<4;h++) {
                Assert.LessOrEqual(EliminationRules.Keep(n,5,h),h==0?n:EliminationRules.Keep(n,5,h-1),"never grows");
                Assert.GreaterOrEqual(EliminationRules.Keep(n,5,h),2,"two always reach the final");
            }
            Assert.AreEqual(5,EliminationRules.Holes);
        }

        [TestCase(false,11)] [TestCase(true,12)] [TestCase(false,23)]
        public void EightBotsPlayFiveHolesWithACutEachHoleAndAOneVOneFinal(bool together,int seed) {
            var m=Bots(8,seed,together);
            Assert.AreEqual(5,m.State.holes);Assert.True(m.State.elimination);
            var (field,shots)=Play(m);
            Assert.True(m.State.complete,"the round ends");
            CollectionAssert.AreEqual(new[]{8,6,4,3,2},field,"8 → 6 → 4 → 3 → 2 at the start of holes 1-5");
            Assert.AreEqual(4,m.State.hole,"the final is the 5th hole (no 6th)");
            var finalists=m.State.golfers.Where(g=>!g.Out).ToArray();
            Assert.AreEqual(2,finalists.Length,"two in the final");
            Assert.That(finalists.Select(g=>g.seat),Does.Contain(m.State.winner),"a finalist wins");
            // the final is won on the 5th hole alone (or, level there, by the playoff)
            var w=finalists.First(g=>g.seat==m.State.winner);var l=finalists.First(g=>g.seat!=m.State.winner);
            if(!m.State.playoff) Assert.Less(w.card[4],l.card[4],"the winner's 5th hole beat the other finalist's");
            else Assert.AreEqual(w.card[4],l.card[4],"a playoff only for a halved final");
            // cut golfers never strike again, and each was cut after a hole they played
            foreach(var g in m.State.golfers.Where(g=>g.cut>=0)) {
                Assert.False(shots.Any(s=>s.seat==g.seat&&s.hole>g.cut),$"seat {g.seat}, cut after hole {g.cut+1}, played on");
                Assert.True(shots.Any(s=>s.seat==g.seat&&s.hole==g.cut),$"seat {g.seat} played the hole it was cut on");
            }
            CollectionAssert.AreEqual(new[]{2,2,1,1},Enumerable.Range(0,4).Select(h=>m.State.golfers.Count(g=>g.cut==h)).ToArray(),"cuts per hole");
        }

        [Test] public void TheCutTakesTheWorstTotalsAndTheTeeShotBreaksTies() {
            // as the host has them after hole 2 (index 1): A and B level on total and on the hole, B's tee shot finished nearer
            NetworkGolfer G(int seat,int h1,int h2,double tee)=>new() {seat=seat,card=new[]{h1,h2,0,0,0},teePin=tee};
            var field=new[]{G(0,4,5,30),G(1,4,5,12),G(2,3,3,80),G(3,6,6,5)};
            var order=EliminationRules.Rank(field,1,99).Select(g=>g.seat).ToArray();
            CollectionAssert.AreEqual(new[]{2,1,0,3},order,"lowest total first; the tie goes to the nearer tee shot");
            // level on total, the hole's own score decides before the tee shot
            var level=new[]{G(0,3,5,1),G(1,4,4,200)};
            CollectionAssert.AreEqual(new[]{1,0},EliminationRules.Rank(level,1,1).Select(g=>g.seat).ToArray(),"the better hole just played");
        }

        [Test] public void ATeeShotIsMeasuredForTheTieBreak() {
            var m=new NetworkGolfRound(new[]{0,1,2},5,courseKey:Five,elimination:true);
            Assert.True(m.Input(0,new NetworkInput {action="swing",eventID=1,time=m.State.time,power=.7f},m.State.time));
            Assert.GreaterOrEqual(m.State.golfers[0].teePin,0,"seat 0's tee shot has its distance to the cup");
            Assert.Less(m.State.golfers[1].teePin,0,"seat 1 has not hit yet");
        }

        [Test] public void TheFinalistLeftStandingWinsWhenTheOtherLeaves() {
            var m=Bots(4,31,false);
            for(int t=0;t<200000&&!m.State.complete&&m.State.golfers.Count(g=>!g.Out)>2;t++) m.Step(.1);
            var finalists=m.State.golfers.Where(g=>!g.Out).Select(g=>g.seat).ToArray();
            Assert.AreEqual(2,finalists.Length);
            m.Drop(finalists[0]);
            Assert.True(m.State.complete);Assert.AreEqual("complete",m.State.phase);
            Assert.AreEqual(finalists[1],m.State.winner,"the one still in wins");
        }

        [Test] public void ACutGolferLeavingChangesNothingAndCannotSwing() {
            var m=Bots(8,41,false);
            for(int t=0;t<200000&&m.State.phase!="cut";t++) m.Step(.1);
            Assert.AreEqual("cut",m.State.phase,"the cut is announced");
            Assert.AreEqual(2,m.State.cutSeats.Length);
            int gone=m.State.cutSeats[0];
            m.Drop(gone);
            Assert.False(m.State.complete,"the round goes on");
            Assert.False(m.Input(gone,new NetworkInput {action="emote",value=0,eventID=5,time=m.State.time},m.State.time),"a cut golfer is only watching");
            for(int t=0;t<(int)(NetworkGolfRound.CutSeconds*10)+5;t++) m.Step(.1);
            Assert.AreEqual(1,m.State.hole,"the next hole after the cut's announcement");
            Assert.AreEqual(6,m.State.golfers.Count(g=>!g.Out));
        }

        [Test] public void TheModeTravelsInTheConfigurationAndOnlineTennisMayBeBestOfThreeGames() {
            var c=new NetworkConfiguration {lobbyID="room",matchID="match",hostID="host",localID="host",sport="golf",venue=Five,mode=NetworkConfiguration.EliminationGolf,
                participants=new[]{new NetworkParticipant{id="host",seat=0},new NetworkParticipant{id="bot-1",seat=1,controllerID="host",bot=true}}};
            Assert.True(c.Valid);
            var back=UnityEngine.JsonUtility.FromJson<NetworkConfiguration>(UnityEngine.JsonUtility.ToJson(c));
            Assert.AreEqual(NetworkConfiguration.EliminationGolf,back.mode);
            var t=new NetworkConfiguration {lobbyID="room",matchID="match",hostID="a",localID="a",sport="tennis",venue="resort",sets=1,games=2,
                participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="b",seat=1}}};
            Assert.True(t.Valid,"best of 3 games (first to 2)");
            var match=GolfArcade.Tennis.TennisMatch.New(true,1,2);
            for(int i=0;i<4;i++) match.AwardPoint(true);
            for(int i=0;i<4;i++) match.AwardPoint(false);
            Assert.False(match.Complete,"1-1 in games");
            for(int i=0;i<4;i++) match.AwardPoint(true);
            Assert.True(match.Complete);Assert.True(match.PlayerWonMatch,"2 games to 1 wins it");
        }
    }
}
