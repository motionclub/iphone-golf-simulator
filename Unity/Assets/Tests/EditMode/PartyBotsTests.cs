using System;
using System.Linq;
using NUnit.Framework;
using GolfArcade.Multiplayer;

namespace GolfArcade.Tests {
    /// 12-02: lobbies of up to 8 (Game Center allows 16; the app had capped itself at 4) and bots that fill quick play's tables.
    public class PartyBotsTests {
        static void Step(NetworkGolfRound m,double seconds){for(int i=0;i<Math.Ceiling(seconds*20);i++)m.Step(.05);}
        static NetworkInput Swing(NetworkGolfRound m,long id)=>new() {action="swing",eventID=id,time=m.State.time,power=.6f};
        static NetworkParticipant Bot(int seat,string host="host")=>new() {id="bot-"+seat,name="Bot "+seat,seat=seat,controllerID=host,bot=true};
        static NetworkConfiguration Table(string sport,int bots,int people=1) {
            var list=Enumerable.Range(0,people).Select(i=>new NetworkParticipant {id=i==0?"host":"phone"+i,seat=i}).ToList();
            for(int b=0;b<bots;b++) list.Add(Bot(people+b));
            return new NetworkConfiguration {lobbyID="room",matchID="match",hostID="host",localID="host",sport=sport,venue=sport=="bowling"?"rooftop":"cliffside",participants=list.ToArray()};
        }

        [Test] public void EightGolfersAllTeeOffInSeatOrder() {
            var m=new NetworkGolfRound(Enumerable.Range(0,8).ToArray(),20);
            for(int seat=0;seat<8;seat++) {
                Assert.AreEqual(seat,m.State.turn,"tee order on the first hole");
                Assert.True(m.Input(seat,Swing(m,seat+1),m.State.time));
                var shot=m.State.shot;Step(m,Math.Max(shot.duration,shot.shown)+.1);
                m.Input(seat,new NetworkInput {action="golfResultDone",value=shot.id,eventID=1000+seat,time=m.State.time},m.State.time);Step(m,.2);
            }
            Assert.True(m.State.golfers.All(g=>g.strokes>=1));
        }
        [Test] public void MoreThanEightGolfersOrSeatEightIsRefused() {
            Assert.Throws<ArgumentException>(()=>new NetworkGolfRound(Enumerable.Range(0,9).ToArray(),20));
            Assert.Throws<ArgumentException>(()=>new NetworkGolfRound(new[]{0,8},20));
        }
        [Test] public void ProtocolTakesEightPlayersAndBotsOnlyInGolfAndBowling() {
            Assert.True(Table("golf",7).Valid,"host + 7 golf bots");
            Assert.True(Table("bowling",7).Valid,"host + 7 bowling bots");
            Assert.True(Table("golf",0,8).Valid,"8 phones");
            Assert.False(Table("golf",8).Valid,"9 seated");
            var tennis=Table("tennis",1);tennis.venue="resort";
            Assert.False(tennis.Valid,"no tennis bots");
            var stray=Table("golf",1);stray.participants[1].controllerID="phone9";
            Assert.False(stray.Valid,"a bot belongs to the host's phone");
        }
        [Test] public void NobodyControlsABotSeat() {
            var c=Table("golf",3);
            Assert.False(c.Controls("host",2),"the host's phone does not swing for a bot");
            CollectionAssert.AreEqual(new[]{0},c.SeatsOn("host"));
            CollectionAssert.AreEqual(new[]{1,2,3},c.BotSeats);
        }
        [Test] public void BotsSwingOnTheirOwnAndTheirResultsDoNotWaitForAPhone() {
            var m=new NetworkGolfRound(new[]{0,1,2},20);m.SetBots(new[]{1,2},20);
            Assert.True(m.Input(0,Swing(m,1),m.State.time));
            var shot=m.State.shot;Step(m,Math.Max(shot.duration,shot.shown)+.1);
            m.Input(0,new NetworkInput {action="golfResultDone",value=shot.id,eventID=1001,time=m.State.time},m.State.time);Step(m,.2);
            Assert.AreEqual(1,m.State.turn);Assert.AreEqual("aim",m.State.phase);
            Step(m,NetworkGolfRound.BotThinkSeconds+.1);
            Assert.AreEqual(1,m.State.shot?.seat,"the bot swung after thinking it over");
            var bot=m.State.shot;
            Step(m,Math.Max(bot.duration,bot.shown)+NetworkGolfRound.ResultSeconds+NetworkGolfRound.HoledExtraSeconds+.3);
            Assert.AreEqual(2,m.State.turn,"the bot's result ended by itself, well before the 14 s fallback");
        }
        [Test] public void ABotTableFinishesHolesAtSaneScores() {
            // seven bots and one more, all bots: three holes played with nobody touching anything
            var m=new NetworkGolfRound(Enumerable.Range(0,8).ToArray(),7);m.SetBots(Enumerable.Range(0,8),7);
            int startHole=m.State.hole;
            for(int t=0;t<20000&&m.State.hole<startHole+3&&!m.State.complete;t++) m.Step(.1);
            Assert.GreaterOrEqual(m.State.hole,startHole+3,"three holes played by bots alone");
            var course=GolfArcade.Course.Course.ByKey("cliffside");
            for(int h=0;h<3;h++) {
                int par=course.Holes[h].Par;var cards=m.State.golfers.Select(g=>g.card[h]).ToArray();
                Assert.True(cards.All(s=>s>=1&&s<=par+5),$"hole {h+1}: {string.Join(",",cards)} (par {par})");
                Assert.LessOrEqual(cards.Average(),par+2.0,$"hole {h+1}: bots average {cards.Average():F1} on a par {par}");
            }
        }
        [Test] public void LoadingAndFlyoverSkipNeverWaitForBots() {
            var m=new NetworkGolfRound(new[]{0,1},20,intro:true,waitForLoad:true);m.SetBots(new[]{1},20);
            m.State.phase="loading";m.State.hole=0;
            Assert.True(m.Input(0,new NetworkInput {action="golfHoleReady",value=0,eventID=1,time=m.State.time},m.State.time));
            Step(m,.1);
            Assert.AreNotEqual("loading",m.State.phase,"the person's phone was enough");
        }
    }
}
