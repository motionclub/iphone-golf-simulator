using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using GolfArcade.Bowling;

namespace GolfArcade.Tests {
    /// 12-04 elimination bowling: one full game; after frames 3–8 (eight bowlers) the lowest score on the board goes out, a tie at the
    /// bottom rolls off (one ball each, fewest pins out), the last two bowl frames 9 and 10 and the higher game wins (a tie rolls off).
    public class EliminationBowlingTests {
        [Test] public void EightBowlersAreCutOneAFrameFromTheThirdToTheEighth() {
            CollectionAssert.AreEqual(new[]{3,4,5,6,7,8},BowlingEliminationRules.CutFrames(8));
            CollectionAssert.AreEqual(new[]{4,5,6,7,8},BowlingEliminationRules.CutFrames(7));
            CollectionAssert.AreEqual(new[]{5,8},BowlingEliminationRules.CutFrames(4));
            CollectionAssert.AreEqual(new[]{8},BowlingEliminationRules.CutFrames(3));
            CollectionAssert.IsEmpty(BowlingEliminationRules.CutFrames(2),"two bowlers: the whole game is the final");
            for(int n=3;n<=8;n++) Assert.AreEqual(n-2,BowlingEliminationRules.CutFrames(n).Length,$"{n} bowlers: two left for frames 9-10");
        }

        [Test] public void TheBoardCountsBonusBallsAsTheyCome() {
            Assert.AreEqual(9,BowlingEliminationRules.Running(new[]{5,4}));
            Assert.AreEqual(10,BowlingEliminationRules.Running(new[]{10}),"a strike just bowled counts its 10");
            Assert.AreEqual(19+9,BowlingEliminationRules.Running(new[]{10,5,4}),"its bonus as it comes");
            Assert.AreEqual(15+5,BowlingEliminationRules.Running(new[]{6,4,5}),"a spare and the next ball");
            Assert.AreEqual(300,BowlingEliminationRules.Running(Enumerable.Repeat(10,12).ToArray()),"a perfect game");
            // the same as the sheet's own total once every bonus is in
            var s=new BowlingScore();foreach(int r in new[]{10,7,3,9,0,10,0,8,8,2,0,6,10,10,10,8,1}) s.Roll(r);
            Assert.True(s.Complete);Assert.AreEqual(s.Total,BowlingEliminationRules.Running(s.Rolls));
        }

        [Test] public void TheLowestGoesAndATieAtTheBottomRollsOff() {
            var score=new Dictionary<int,int>{{0,40},{1,22},{2,31},{3,22}};
            var (goes,roll)=BowlingEliminationRules.Settle(score.Keys.ToList(),p=>score[p],top:false);
            CollectionAssert.IsEmpty(goes);CollectionAssert.AreEquivalent(new[]{1,3},roll,"1 and 3 tied last: roll-off");
            score[3]=23;
            (goes,roll)=BowlingEliminationRules.Settle(score.Keys.ToList(),p=>score[p],top:false);
            CollectionAssert.AreEqual(new[]{1},goes);CollectionAssert.IsEmpty(roll);
            // the roll-off: fewest pins out; level again → those two roll again
            CollectionAssert.AreEqual(new[]{3},BowlingEliminationRules.RollOff(new Dictionary<int,int>{{1,9},{3,4}},false).goes);
            var again=BowlingEliminationRules.RollOff(new Dictionary<int,int>{{1,7},{3,7},{5,9}},false);
            CollectionAssert.IsEmpty(again.goes);CollectionAssert.AreEqual(new[]{1,3},again.again,"only the tied fewest roll again");
        }

        [Test] public void TheFinalIsTheHigherGameAndATieRollsOffForIt() {
            var (goes,roll)=BowlingEliminationRules.Settle(new[]{2,6},p=>p==2?151:139,top:true);
            CollectionAssert.AreEqual(new[]{6},goes);CollectionAssert.IsEmpty(roll,"151 beats 139");
            (goes,roll)=BowlingEliminationRules.Settle(new[]{2,6},_=>150,top:true);
            CollectionAssert.IsEmpty(goes);CollectionAssert.AreEqual(new[]{2,6},roll,"level: sudden death");
            var r=BowlingEliminationRules.RollOff(new Dictionary<int,int>{{2,8},{6,10}},true);
            CollectionAssert.AreEqual(new[]{2},r.goes,"most pins wins the final's roll-off");
        }

        /// The whole format, frame by frame as BowlingGame bowls it (every live bowler a frame, then the cut), with random bowlers:
        /// 8 → 2 for frames 9–10, exactly one out per cut frame, eliminated bowlers bowl no more, one winner.
        [Test] public void EightRandomBowlersComeDownToOneWinner([Range(1,40)] int seed) {
            var rng=new Random(seed);int n=8;
            var sheets=Enumerable.Range(0,n).Select(_=>new BowlingScore()).ToArray();
            var outAfter=Enumerable.Repeat(-1,n).ToArray();var cuts=BowlingEliminationRules.CutFrames(n);
            int Ball(int standing)=>Math.Min(standing,rng.Next(0,11)>=7?standing:rng.Next(0,standing+1));
            int[] Live()=>Enumerable.Range(0,n).Where(p=>outAfter[p]<0).ToArray();
            void RollOffUntilSettled(int[] tied,bool top,Action<int[]> takeOut) {
                for(int round=0;round<50&&tied.Length>1;round++) {
                    var pins=tied.ToDictionary(p=>p,p=>Ball(10));
                    var (goes,again)=BowlingEliminationRules.RollOff(pins,top);
                    takeOut(goes);tied=again;
                }
            }
            for(int frame=1;frame<=10;frame++) {
                foreach(int p in Live()) { var s=sheets[p];int f=s.Frame;while(!s.Complete&&s.Frame==f) s.Roll(Ball(s.PinsStanding)); }
                if(Array.IndexOf(cuts,frame)>=0) {
                    var live=Live();int before=live.Length;
                    var (goes,tied)=BowlingEliminationRules.Settle(live,p=>BowlingEliminationRules.Running(sheets[p].Rolls),top:false);
                    foreach(int p in goes) outAfter[p]=frame;
                    if(tied.Length>1) RollOffUntilSettled(tied,false,g=>{foreach(int p in g) outAfter[p]=frame;});
                    Assert.AreEqual(before-1,Live().Length,$"frame {frame}: exactly one out");
                }
            }
            Assert.AreEqual(2,Live().Length,"the last two bowled frames 9 and 10");
            Assert.True(Live().All(p=>sheets[p].Complete));
            Assert.True(Enumerable.Range(0,n).Where(p=>outAfter[p]>=0).All(p=>sheets[p].Frame==outAfter[p]),"nobody bowled after going out");
            var final=Live();
            var (lost,level)=BowlingEliminationRules.Settle(final,p=>sheets[p].Total,top:true);
            foreach(int p in lost) outAfter[p]=11;
            if(level.Length>1) RollOffUntilSettled(level,true,g=>{foreach(int p in g) outAfter[p]=11;});
            Assert.AreEqual(1,Live().Length,"one winner");
        }
    }
}
