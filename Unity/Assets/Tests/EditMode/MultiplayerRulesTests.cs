using System;
using System.Linq;
using NUnit.Framework;
using GolfArcade.Multiplayer;
using GolfArcade.Tennis;

namespace GolfArcade.Tests {
    public class MultiplayerRulesTests {
        static NetworkInput Input(NetworkTennisMatch m,string action,long id=1,double age=0) => new() {action=action,eventID=id,time=m.State.time,point=m.State.point,contact=m.State.contact,power=.7f,age=age};
        static void Step(NetworkTennisMatch m,double seconds){for(int i=0;i<Math.Ceiling(seconds*120);i++)m.Step(1.0/120);}
        static void Step(NetworkGolfRound m,double seconds){for(int i=0;i<Math.Ceiling(seconds*20);i++)m.Step(.05);}
        /// Through the shot as the phones show it, and its result: the shooter's phone says when it has seen the result through
        /// (golfResultDone), as the app does once its result card closes.
        static void FinishFlight(NetworkGolfRound m){
            var shot=m.State.shot;
            Step(m,Math.Max(shot.duration,shot.shown)+.1);
            m.Input(shot.seat,new NetworkInput {action="golfResultDone",value=shot.id,eventID=1000+shot.id,time=m.State.time},m.State.time);
            Step(m,.2);
        }
        static NetworkInput Golf(NetworkGolfRound m,long id=1)=>new() {action="swing",eventID=id,time=m.State.time,power=.6f};
        static NetworkConfiguration Config(string sport="tennis")=>new() {lobbyID="party",matchID="contest",hostID="a",localID="a",sport=sport,venue="resort",participants=new[] {new NetworkParticipant {id="a",seat=0},new NetworkParticipant {id="b",seat=1},new NetworkParticipant {id="watch",seat=-1}}};

        [Test] public void TennisRejectsObserverAndInvalidInput(){var m=new NetworkTennisMatch();Assert.False(m.Input(-1,Input(m,"toss"),0));Assert.False(m.Input(2,Input(m,"toss"),0));var x=Input(m,"toss");x.power=float.NaN;Assert.False(m.Input(0,x,0));Assert.AreEqual("serve",m.State.phase);}
        [Test] public void OldPointAndContactCannotTriggerNewSwing(){var m=new NetworkTennisMatch();var x=Input(m,"toss");x.point--;Assert.False(m.Input(0,x,0));x=Input(m,"toss");x.contact++;Assert.False(m.Input(0,x,0));}
        [Test] public void ImpossibleTimestampsAreRejected(){var m=new NetworkTennisMatch();var x=Input(m,"toss");x.time=.1;Assert.False(m.Input(0,x,0));x.time=-.6;Assert.False(m.Input(0,x,0));}
        [Test] public void OnlyServerCanTossAndAConfirmedServeLaunches(){var m=new NetworkTennisMatch();Step(m,.25);Assert.False(m.Input(1,Input(m,"toss"),m.State.time));Assert.True(m.Input(0,Input(m,"toss"),m.State.time));Step(m,.75);Assert.True(m.Input(0,Input(m,"swing"),m.State.time));Assert.AreEqual("rally",m.State.phase);Assert.AreEqual(1,m.State.receiver);Assert.Greater(m.State.velocity.z,0);}
        [Test] public void FarSideAlsoServesAfterServiceChanges(){var m=new NetworkTennisMatch(1,3);for(int p=0;p<4;p++){Assert.True(m.Input(0,Input(m,"toss",p*2+1),m.State.time));Step(m,1.8);Assert.True(m.Input(0,Input(m,"toss",p*2+2),m.State.time));Step(m,4);}Assert.AreEqual(1,m.State.server);Assert.True(m.Input(1,Input(m,"toss",100),m.State.time));Step(m,.75);Assert.True(m.Input(1,Input(m,"swing",100),m.State.time));Assert.AreEqual("rally",m.State.phase);Assert.Less(m.State.velocity.z,0);}
        [Test] public void DoubleFaultProducesExactlyOnePoint(){var m=new NetworkTennisMatch();m.Input(0,Input(m,"toss"),0);Step(m,1.8);Assert.True(m.State.secondServe);Assert.AreEqual(0,m.State.score.OpponentPoints);m.Input(0,Input(m,"toss",2),m.State.time);Step(m,1.8);Assert.AreEqual(1,m.State.score.OpponentPoints);Assert.AreEqual("point",m.State.phase);}
        [Test] public void ProvisionalSwingCannotReturnBall(){var m=new NetworkTennisMatch();m.State.phase="rally";m.State.receiver=1;m.State.ball=new(m.State.players[1].x,1,m.State.players[1].z);m.State.velocity=default;m.Input(1,Input(m,"beginSwing"),m.State.time);Step(m,.2);Assert.AreEqual(0,m.State.contact);}
        [Test] public void ConfirmedSwingReturnsOnceAndDuplicateIsIgnored(){var m=new NetworkTennisMatch();m.State.phase="rally";m.State.receiver=1;m.State.ball=new(m.State.players[1].x,1,m.State.players[1].z);m.State.velocity=default;var x=Input(m,"swing");Assert.True(m.Input(1,x,m.State.time));Assert.False(m.Input(1,x,m.State.time));Step(m,.2);Assert.AreEqual(1,m.State.contact);Assert.AreEqual(0,m.State.receiver);}
        [Test] public void ServeCannotBeVolleyedThroughHistoryRewind(){var m=new NetworkTennisMatch();m.State.phase="rally";m.State.receiver=1;m.State.serveFlight=true;m.State.ball=new(m.State.players[1].x,1,m.State.players[1].z);Step(m,.1);m.Input(1,Input(m,"swing",1,.1),m.State.time);Step(m,.2);Assert.AreEqual(0,m.State.contact);}
        [Test] public void PauseFreezesOfficialTimeAndRejectsInput(){var m=new NetworkTennisMatch();m.State.paused=true;Step(m,1);Assert.AreEqual(0,m.State.time);Assert.False(m.Input(0,Input(m,"toss"),0));}
        [Test] public void TennisDropInterruptsWithoutAwardingWin(){var m=new NetworkTennisMatch();string result=null;m.Result=s=>result=s;m.Drop(1);Assert.True(m.State.complete);Assert.False(m.State.score.Complete);Assert.AreEqual("interrupted",result);}
        [Test] public void TennisResultIsEmittedOnceOnRealScoringCompletion(){var m=new NetworkTennisMatch(1,1);int results=0;m.Result=_=>results++;for(int p=0;p<4;p++){m.Input(0,Input(m,"toss",p*2+1),m.State.time);Step(m,1.8);m.Input(0,Input(m,"toss",p*2+2),m.State.time);Step(m,4);}Assert.True(m.State.score.Complete);Assert.False(m.State.score.PlayerWonMatch);Assert.AreEqual(1,results);Step(m,10);m.Drop(0);Assert.AreEqual(1,results);}
        [Test] public void GolfResultWaitsForTheShootersPhoneAndFreezesWhenPaused() {
            var m=new NetworkGolfRound(new[]{0,1,2,3},20);
            m.Input(0,Golf(m),0);var shot=m.State.shot;Step(m,shot.shown+.05);
            Assert.AreEqual("result",m.State.phase);Assert.AreEqual(0,m.State.turn);
            // the result stays up until the shooter's phone has seen it through, a fallback in case it never says
            Assert.That(m.State.resultUntil-m.State.time,Is.InRange(NetworkGolfRound.ResultFallbackSeconds-.06,NetworkGolfRound.ResultFallbackSeconds+.001));
            double until=m.State.resultUntil,time=m.State.time;m.State.paused=true;Step(m,9);
            Assert.AreEqual(time,m.State.time);Assert.AreEqual(until,m.State.resultUntil);
            m.State.paused=false;Step(m,2.8);Assert.AreEqual("result",m.State.phase);
            Assert.False(m.Input(1,new NetworkInput {action="golfResultDone",value=shot.id,eventID=50,time=m.State.time},m.State.time),"only the shooter's phone");
            Assert.True(m.Input(0,new NetworkInput {action="golfResultDone",value=shot.id,eventID=51,time=m.State.time},m.State.time));
            Step(m,.1);Assert.AreEqual("aim",m.State.phase);Assert.AreEqual(1,m.State.turn);Assert.Null(m.State.shot);
            Step(m,.2);Assert.AreEqual(1,m.State.turn);
            // and on its own once the fallback runs out
            m.Input(1,Golf(m,2),m.State.time);Step(m,m.State.shot.shown+.05+NetworkGolfRound.ResultFallbackSeconds+.1);
            Assert.AreEqual("aim",m.State.phase);Assert.AreEqual(2,m.State.turn);
        }
        [Test] public void GolfEveryoneCanReactButCannotStealAShotOrExtendResult() {
            var m=new NetworkGolfRound(new[]{0,1,2,3},20);
            Assert.False(m.Input(0,new NetworkInput {action="emote",value=0,eventID=1,time=0},0));
            Assert.True(m.Input(1,new NetworkInput {action="emote",value=2,eventID=1,time=0},0));
            m.Input(0,Golf(m),0);Step(m,m.State.shot.shown+.05);double until=m.State.resultUntil;
            foreach(var p in m.State.golfers) Assert.True(m.Input(p.seat,new NetworkInput {action="emote",value=1,eventID=2,time=m.State.time},m.State.time));
            Assert.False(m.Input(1,new NetworkInput {action="emote",value=1,eventID=3,time=m.State.time},m.State.time));
            Assert.False(m.Input(1,new NetworkInput {action="swing",power=1,eventID=4,time=m.State.time},m.State.time));
            Assert.AreEqual(until,m.State.resultUntil);Assert.AreEqual(1,m.State.shotID);
        }
        [Test] public void SharedPhoneCannotControlAnotherPhonesSeat() {
            var c=new NetworkConfiguration {hostID="host",localID="host",lobbyID="room",matchID="match",sport="golf",participants=new[]{
                new NetworkParticipant {id="host",seat=0},new NetworkParticipant {id="guest",seat=1,controllerID="host"},new NetworkParticipant {id="peer",seat=2}}};
            Assert.True(c.Valid);Assert.True(c.Controls("host",1));Assert.False(c.Controls("peer",1));Assert.False(c.Controls("host",2));
            c.participants[1].controllerID="peer";Assert.False(c.Valid);
        }
        [Test] public void GolfControllerUsesTheFullBagAndAuthoritativeJoystickHeading() {
            var round=new NetworkGolfRound(new[]{0,1},20);
            var bag=GolfArcade.Shot.GolfClubs.All;
            int start=Array.IndexOf(bag,(GolfArcade.Shot.GolfClub)round.State.golfers[0].club);
            Assert.GreaterOrEqual(start,0);
            for(int i=0;i<bag.Length;i++) {
                Assert.AreEqual((int)bag[(start+i)%bag.Length],round.State.golfers[0].club);
                Assert.True(round.Input(0,new NetworkInput {action="club",value=1},round.State.time));
            }
            Assert.AreEqual((int)bag[start],round.State.golfers[0].club);
            Assert.True(round.Input(0,new NetworkInput {action="club",value=-1},round.State.time));
            Assert.AreEqual((int)bag[(start-1+bag.Length)%bag.Length],round.State.golfers[0].club);
            Assert.True(round.Input(0,new NetworkInput {action="golfAimHeading",value=-30},round.State.time));
            Assert.AreEqual(330,round.State.golfers[0].heading);
            Assert.False(round.Input(1,new NetworkInput {action="golfAimHeading",value=90},round.State.time));
            round.State.paused=true;
            Assert.False(round.Input(0,new NetworkInput {action="club",value=1},round.State.time));
            Assert.False(round.Input(0,new NetworkInput {action="golfAimHeading",value=90},round.State.time));
        }
        /// The swing a phone strikes flies on the host exactly as single player flies it: the lie taken once (CourseShot takes it
        /// itself), the strike's own speed, spin and thinness kept, from the club and the line the phone swung on.
        [Test] public void GolfHostStrikesTheShotAsSinglePlayerFromTheRough() {
            var m=new NetworkGolfRound(new[]{0,1},20);
            var hole=GolfArcade.Course.Course.ByKey("cliffside").Holes[0];   // the round's default course
            GolfArcade.Course.CoursePoint? rough=null;
            for(double d=60;d<hole.Length&&rough==null;d+=4)for(double x=-60;x<=60&&rough==null;x+=2) {
                var at=new GolfArcade.Course.CoursePoint(hole.Tee.X+x,hole.Tee.D+d);
                if(hole.LieAt(at)==GolfArcade.Course.CourseLie.Rough)rough=at;
            }
            Assert.NotNull(rough,"a ball in the rough on the first hole");
            Assert.Less(GolfArcade.Course.CourseLies.PowerFactor(GolfArcade.Course.CourseLie.Rough),1,"the rough takes something off");
            var p=m.State.golfers[0];p.x=rough.Value.X;p.d=rough.Value.D;
            var impact=new GolfArcade.Swing.SwingImpact {Power=.8,StartLineDegrees=2,CurveDegrees=-3,FaceDegrees=4,Thin=.1,SpeedBonus=.04,SpinScatter=-.05,Backswing=.8,Commit=1.1};
            var club=GolfArcade.Shot.GolfClub.Iron5;
            Assert.True(m.Input(0,new NetworkInput {action="swing",eventID=1,time=0,shotClub=(int)club,heading=12.5,impact=NetworkImpact.From(impact)},0));
            var conditions=GolfArcade.Course.RoundEvents.FromCode(m.State.eventSeed,m.State.events);
            hole.Rules=conditions.RulesFor((GolfArcade.Course.Weather)m.State.weather,GolfArcade.Course.Weathers.SkyOf(hole));
            hole.Movers=conditions.MoversFor(m.State.hole,hole,(GolfArcade.Course.Weather)m.State.weather);
            if(hole.Movers!=null)hole.Movers.PhaseAtLaunch=m.State.shot.moverPhase;
            var solo=new GolfArcade.Course.CourseShot(club,impact,12.5,rough.Value,hole,1,new GolfArcade.Course.Wind(m.State.windSpeed,m.State.windDirection));
            var shot=m.State.shot;
            Assert.AreEqual((int)club,shot.club);Assert.AreEqual(12.5,shot.heading,1e-9);
            Assert.AreEqual(solo.Carry,shot.carry,1e-9);Assert.AreEqual(solo.Rest.X,shot.restX,1e-9);Assert.AreEqual(solo.Rest.D,shot.restD,1e-9);
            Assert.AreEqual(rough.Value.X,shot.originX);Assert.AreEqual(rough.Value.D,shot.originD);
            Assert.AreEqual(impact.SpeedBonus,shot.impact.speedBonus);Assert.AreEqual(impact.Thin,shot.impact.thin);
            Assert.Greater(shot.shown,shot.duration,"the phones show the club coming down before the ball leaves");
            // 10-27: no replay between hits online, as in the regular game: the strike, the flight (and a splash), nothing more
            Assert.AreEqual(NetworkGolfRound.StrikeLead+shot.duration+(shot.lie=="Water"?NetworkGolfRound.SplashSeconds:0),shot.shown,1e-9,"no replay's time");
            Assert.IsEmpty(conditions.Dealt,"the host deals no twists");
        }
        [Test] public void GolfSwingNamingABadClubIsRefusedAndAnUnnamedOneUsesTheHostsClub() {
            var m=new NetworkGolfRound(new[]{0,1},20);
            Assert.False(m.Input(0,new NetworkInput {action="swing",eventID=1,time=0,shotClub=99,heading=0,impact=new NetworkImpact {power=1}},0));
            Assert.AreEqual(0,m.State.shotID);
            int hostClub=m.State.golfers[0].club;
            // (an empty impact, as JsonUtility writes one for a swing that has none, is not read)
            Assert.True(m.Input(0,new NetworkInput {action="swing",eventID=2,time=0,power=.5f,impact=new NetworkImpact()},0));
            Assert.AreEqual(hostClub,m.State.shot.club);Assert.AreEqual(.5,m.State.shot.impact.power,1e-6);
        }
        /// A turn starts set up as single player sets one up: along the hole to its next landing, with the club for the distance.
        [Test] public void GolfTurnStartsOnSinglePlayersLineAndClub() {
            var m=new NetworkGolfRound(new[]{0,1},20);
            var hole=GolfArcade.Course.Course.ByKey("cliffside").Holes[0];var tee=hole.Tee;var target=hole.RecommendedTarget(tee);
            var lie=hole.LieAt(tee);
            foreach(var p in m.State.golfers) {
                Assert.AreEqual((tee.HeadingTo(target)%360+360)%360,p.heading,1e-9);
                Assert.AreEqual((int)GolfArcade.Shot.GolfClubs.ForDistance(tee.DistanceTo(target),c=>GolfArcade.Course.CourseLies.PowerFactor(lie,c)),p.club);
            }
        }
        /// The TV shows the player up's view and backswing; nobody else can move them, and the shot puts them back.
        [Test] public void GolfLookAndBackswingReachTheTvFromThePlayerUpOnly() {
            var m=new NetworkGolfRound(new[]{0,1},20);
            Assert.True(m.Input(0,new NetworkInput {action="golfLook",value=.7f,time=0},0));
            Assert.True(m.Input(0,new NetworkInput {action="golfLoad",value=.4f,time=0},0));
            Assert.False(m.Input(1,new NetworkInput {action="golfLook",value=-1,time=0},0));
            Assert.AreEqual(.7f,m.State.look,1e-6);Assert.AreEqual(.4f,m.State.load,1e-6);
            Assert.True(m.Input(0,new NetworkInput {action="golfLoad",value=3,time=0},0));Assert.AreEqual(1,m.State.load);
            Assert.True(m.Input(0,new NetworkInput {action="golfClub",value=(int)GolfArcade.Shot.GolfClub.Hybrid,time=0},0));
            Assert.AreEqual((int)GolfArcade.Shot.GolfClub.Hybrid,m.State.golfers[0].club);
            Assert.False(m.Input(0,new NetworkInput {action="golfClub",value=42,time=0},0));
            m.Input(0,Golf(m),0);
            Assert.AreEqual(0,m.State.look);Assert.AreEqual(0,m.State.load);
        }
        [Test] public void GolfRejectsOutOfTurnAndSpectatorShots(){var m=new NetworkGolfRound(new[]{0,1,2,3},20);Assert.False(m.Input(-1,Golf(m),0));Assert.False(m.Input(1,Golf(m),0));Assert.AreEqual(0,m.State.shotID);}
        [Test] public void GolfAuthorityGeneratesBoundedPathAndCommitsOneShot(){var m=new NetworkGolfRound(new[]{0,1,2,3},20);int calls=0;m.Shot=_=>calls++;var x=Golf(m);Assert.True(m.Input(0,x,0));Assert.False(m.Input(0,x,0));Assert.AreEqual(1,calls);Assert.AreEqual(1,m.State.shotID);Assert.That(m.State.shot.path.Length,Is.InRange(2,360));Assert.GreaterOrEqual(m.State.golfers[0].strokes,1);}
        [Test] public void GolfAllFourTeeOffBeforeSecondShot(){var m=new NetworkGolfRound(new[]{0,1,2,3},20);for(int seat=0;seat<4;seat++){Assert.AreEqual(seat,m.State.turn);Assert.True(m.Input(seat,Golf(m),m.State.time));FinishFlight(m);}Assert.True(m.State.golfers.All(p=>p.strokes>=1));}
        [Test] public void GolfRepeatedEventAfterFlightCannotApplyAgain(){var m=new NetworkGolfRound(new[]{0,1},20);m.Input(0,Golf(m),0);FinishFlight(m);m.Input(1,Golf(m),m.State.time);FinishFlight(m);int seat=m.State.turn;Assert.False(m.Input(seat,Golf(m),m.State.time));}
        [Test] public void GolfAwayGolfersTurnPassesSoonAndTheyPlayAgainWhenBack(){
            // AwayPolicy: an away golfer (their phone left the app) does not hold the round up; back, they play their turns again
            var m=new NetworkGolfRound(new[]{0,1},20);m.SetAway(new[]{0});
            Step(m,NetworkGolfRound.AwayTurnPassSeconds+.1);
            Assert.AreEqual(1,m.State.golfers[0].strokes,"the pass costs the turn limit's stroke");Assert.AreEqual(1,m.State.turn);
            Assert.IsFalse(m.State.paused,"nobody else waits");
            m.SetAway(new int[0]);Step(m,NetworkGolfRound.TurnLimitSeconds+.1);   // seat 1 sits out its whole turn limit
            Assert.AreEqual(0,m.State.turn);Step(m,NetworkGolfRound.AwayTurnPassSeconds+5);
            Assert.AreEqual(0,m.State.turn,"back: the turn waits for them as for anyone");
        }
        [Test] public void GolfALinkBlipShorterThanTheAwayPassKeepsTheTurnAndAReplayedSwingAppliesOnce(){
            // 11-30 Local Play: a friend's link drops mid-turn and their phone dials back (Swift suspends, then resumes the seat). Back
            // before the away pass, the turn is still theirs and costs nothing; the swing their phone sends again after the reconnect
            // (MultiplayerService replays reliable packets lost with the broken link) counts once.
            var m=new NetworkGolfRound(new[]{0,1},20);
            Assert.True(m.Input(0,Golf(m,1),m.State.time));FinishFlight(m);Assert.AreEqual(1,m.State.turn);
            m.SetAway(new[]{1});Step(m,NetworkGolfRound.AwayTurnPassSeconds*.5);
            m.SetAway(new int[0]);Step(m,NetworkGolfRound.AwayTurnPassSeconds+1);
            Assert.AreEqual(1,m.State.turn,"still their turn");Assert.AreEqual(0,m.State.golfers[1].strokes,"no stroke for the blip");
            Assert.False(m.State.golfers[1].dnf);
            var swing=Golf(m,7);
            Assert.True(m.Input(1,swing,m.State.time));int after=m.State.golfers[1].strokes;Assert.GreaterOrEqual(after,1);   // (a penalty can add one)
            Assert.False(m.Input(1,swing,m.State.time),"the same swing again (a replay) is not a second shot");
            Assert.AreEqual(after,m.State.golfers[1].strokes,"no stroke for the replay");
        }
        [Test] public void GolfTimeoutAddsStrokeAndMovesTurn(){var m=new NetworkGolfRound(new[]{0,1,2,3},20);Step(m,NetworkGolfRound.TurnLimitSeconds+.1);Assert.AreEqual(1,m.State.golfers[0].strokes);Assert.AreEqual(1,m.State.turn);Assert.Null(m.State.shot);}
        [Test] public void GolfDnfSkipsPlayerAndOnlyInterruptsWithOneRemaining(){var m=new NetworkGolfRound(new[]{0,1,2,3},20);m.Drop(0);Assert.AreEqual(1,m.State.turn);Assert.True(m.State.golfers[0].dnf);Assert.False(m.State.complete);m.Drop(1);Assert.False(m.State.complete);m.Drop(2);Assert.True(m.State.complete);Assert.AreEqual("interrupted",m.State.phase);}
        [Test] public void GolfSameSeedAndShotsGiveIdenticalOfficialOutcome(){var a=new NetworkGolfRound(new[]{0,1,2,3},20);var b=new NetworkGolfRound(new[]{0,1,2,3},20);a.Input(0,Golf(a),0);b.Input(0,Golf(b),0);Assert.AreEqual(a.State.shot.nextX,b.State.shot.nextX);Assert.AreEqual(a.State.shot.nextD,b.State.shot.nextD);Assert.AreEqual(a.State.shot.penalty,b.State.shot.penalty);}
        [Test] public void GolfInvalidRosterRejected(){Assert.Throws<ArgumentException>(()=>new NetworkGolfRound(new[]{0,0},1));Assert.Throws<ArgumentException>(()=>new NetworkGolfRound(new[]{0,NetworkLimits.MaxPlayers},1));}
        [Test] public void FullPowerServeReachesLegalFirstBounce(){var m=new NetworkTennisMatch();Step(m,.25);m.Input(0,Input(m,"toss"),m.State.time);Step(m,.75);var hit=Input(m,"swing");hit.power=1;Assert.True(m.Input(0,hit,m.State.time));for(int i=0;i<240&&m.State.bounces==0&&m.State.phase=="rally";i++)m.Step(1.0/120);Assert.AreEqual("rally",m.State.phase);Assert.AreEqual(1,m.State.bounces);Assert.False(m.State.secondServe);}

        [Test] public void NetworkTossIgnoresClaimedAccuracyAndUsesTheCompensatedSweep() {
            var start=new NetworkTennisMatch();var cheat=Input(start,"toss");cheat.value=1;
            Assert.True(start.Input(0,cheat,0));Assert.AreEqual(0,start.State.tossAccuracy);
            foreach(double transmission in new[]{0,.05,.1}) {
                var m=new NetworkTennisMatch();Step(m,.35+transmission);
                var toss=Input(m,"toss",age:.1);toss.time-=transmission;
                Assert.True(m.Input(0,toss,m.State.time));Assert.That(m.State.tossAccuracy,Is.EqualTo(1).Within(.001));
            }
        }

        [Test] public void NetworkTossMissesScatterTheActualServeLanding() {
            float previous=-1;
            foreach(double wait in new[]{.25,.35,.45,.5}) {
                var m=new NetworkTennisMatch();Step(m,wait);m.Input(0,Input(m,"toss"),m.State.time);
                Step(m,.75);m.Input(0,Input(m,"swing"),m.State.time);
                var b=m.State.ball;var v=m.State.velocity;
                float flight=(v.y+(float)Math.Sqrt(v.y*v.y+2*9.81f*(b.y-.034f)))/9.81f;
                float dx=b.x+v.x*flight+1.2f,dz=b.z+v.z*flight-(2.4f+.75f*3.4f);
                float error=(float)Math.Sqrt(dx*dx+dz*dz);
                Assert.Greater(error,previous,$"meter age {wait}");previous=error;
            }
        }
        /// Plays the current hole out on turn timeouts (no swings needed).
        static void FinishHoleByTimeouts(NetworkGolfRound m){int hole=m.State.hole;for(int i=0;i<200000&&m.State.hole==hole&&!m.State.complete;i++)m.Step(.1);}
        static NetworkInput HoleReady(NetworkGolfRound m,int hole)=>new() {action="golfHoleReady",value=hole,time=m.State.time};
        /// Every hole after the first is built on each phone behind its loading screen: the hole waits until every golfer's phone has
        /// said so, and only then opens (here with its intro) — nobody plays while someone is still loading.
        [Test] public void ALaterHoleWaitsForEveryPhoneToHaveBuiltIt() {
            var m=new NetworkGolfRound(new[]{0,1},20,intro:true,waitForLoad:true);
            Assert.AreEqual("intro",m.State.phase,"the first hole was built while the match loaded");
            FinishHoleByTimeouts(m);
            Assert.AreEqual(1,m.State.hole);Assert.AreEqual("loading",m.State.phase);
            Step(m,5);Assert.AreEqual("loading",m.State.phase,"nobody has built it yet");
            Assert.False(m.Input(0,Golf(m),m.State.time),"no shot while the hole is loading");
            Assert.False(m.Input(1,HoleReady(m,0),m.State.time),"an old hole's word is not this one's");
            Assert.True(m.Input(0,HoleReady(m,1),m.State.time));Assert.False(m.Input(0,HoleReady(m,1),m.State.time),"once is enough");
            Step(m,.2);Assert.AreEqual("loading",m.State.phase,"one phone is still building it");
            Assert.True(m.Input(1,HoleReady(m,1),m.State.time));Step(m,.2);
            Assert.AreEqual("intro",m.State.phase);
        }
        // ----- A hole's intro online: the flyover is skipped only when every golfer asks; the golfer's own intro always plays -----
        static NetworkInput SkipIntro(NetworkGolfRound m,long id)=>new() {action="golfSkipIntro",value=m.State.hole,eventID=id,time=m.State.time};
        static NetworkInput PickIntro(NetworkGolfRound m,int slot,long id)=>new() {action="golfIntroEmote",value=slot,eventID=id,time=m.State.time};
        /// Flyover 10 s, the golfer up's introduction 4.2 s (their window; an emote plays from 1.2 s in: 5 s for slot 1), the address 1 s.
        static NetworkGolfRound IntroRound(int golfers) {
            var m=new NetworkGolfRound(Enumerable.Range(0,golfers).ToArray(),20,intro:true);
            m.ConfigureIntro(_=>true,(hole,full)=>10,full=>1,4.2,1.2,(seat,slot)=>slot==1?5:2);
            return m;
        }
        [Test] public void TheFlyoverIsSkippedOnlyWhenEveryGolferAsks() {
            var m=IntroRound(3);
            Assert.AreEqual("intro",m.State.phase);Assert.AreEqual(15.2,m.State.presentationUntil-m.State.introAt,1e-6);
            Step(m,1);
            Assert.True(m.Input(0,SkipIntro(m,1),m.State.time));Assert.True(m.Input(1,SkipIntro(m,2),m.State.time));
            Assert.AreEqual(-1,m.State.introSkip,"two of three asked: the flyover plays on");
            Assert.AreEqual(2,m.State.golfers.Count(g=>g.skipVote==m.State.hole));
            Step(m,1);
            Assert.True(m.Input(2,SkipIntro(m,3),m.State.time));
            Assert.AreEqual(m.State.hole,m.State.introSkip,"everyone asked");
            Assert.AreEqual(m.State.time,m.State.introWalkAt,1e-9,"the golfer's intro begins at once");
            Assert.AreEqual(m.State.time+4.2+1,m.State.presentationUntil,1e-6,"and still plays in full: skip never skips the emote");
            Step(m,5);Assert.AreEqual("intro",m.State.phase);Step(m,.4);Assert.AreEqual("aim",m.State.phase);
        }
        [Test] public void AskingToSkipOnceTheFlyoverIsOverChangesNothing() {
            var m=IntroRound(2);Step(m,10.1);double until=m.State.presentationUntil;
            Assert.False(m.Input(0,SkipIntro(m,1),m.State.time));Assert.False(m.Input(1,SkipIntro(m,2),m.State.time));
            Assert.AreEqual(until,m.State.presentationUntil,"the golfer's intro is never cut short");Assert.AreEqual(-1,m.State.introSkip);
        }
        [Test] public void OnePhoneAsksForEveryGolferItPlaysFor() {
            var m=IntroRound(3);m.SamePhone=seat=>seat==1?new[]{1}:new[]{0,2};   // seats 0 and 2 on the host's phone
            Step(m,1);Assert.True(m.Input(0,SkipIntro(m,1),m.State.time));Assert.AreEqual(-1,m.State.introSkip);
            Assert.True(m.Input(1,SkipIntro(m,2),m.State.time));Assert.AreEqual(m.State.hole,m.State.introSkip);
        }
        [Test] public void AGolferWhoLeftDoesNotHoldTheSkipBack() {
            var m=IntroRound(3);Step(m,1);m.Drop(2);
            Assert.True(m.Input(0,SkipIntro(m,1),m.State.time));Assert.True(m.Input(1,SkipIntro(m,2),m.State.time));
            Assert.AreEqual(m.State.hole,m.State.introSkip);
        }
        [Test] public void TheGolferUpPicksTheirIntroEmoteAndIsGivenItsTime() {
            var m=IntroRound(2);Step(m,2);
            Assert.False(m.Input(1,PickIntro(m,1,1),m.State.time),"only the golfer up picks");
            Assert.True(m.Input(0,PickIntro(m,1,2),m.State.time));Assert.AreEqual(1,m.State.introSlot);
            Assert.AreEqual(m.State.introAt+10+1.2+5+.35+1,m.State.presentationUntil,1e-6,"a 5 s emote, played from 1.2 s into the introduction, gets its 5 s");
            Assert.False(m.Input(0,PickIntro(m,2,3),m.State.time),"one pick a hole");
            // a pick within the golfer's three seconds is timed from the pick
            var late=IntroRound(2);Step(late,13);Assert.True(late.Input(0,PickIntro(late,1,1),late.State.time));
            Assert.AreEqual(late.State.time+5+.35+1,late.State.presentationUntil,1e-6);
            var none=IntroRound(2);Assert.AreEqual(none.State.introAt+10+4.2+1,none.State.presentationUntil,1e-6,"no pick: the window only");
            var tooLate=IntroRound(2);Step(tooLate,14.3);Assert.False(tooLate.Input(0,PickIntro(tooLate,1,1),tooLate.State.time),"the window has closed");
        }
        /// A phone that never answers holds the hole up no longer than the timeout.
        [Test] public void APhoneThatNeverSaysItLoadedHoldsTheHoleOnlyUntilTheTimeout() {
            var m=new NetworkGolfRound(new[]{0,1},20,waitForLoad:true);
            FinishHoleByTimeouts(m);Assert.AreEqual("loading",m.State.phase);
            Assert.True(m.Input(0,HoleReady(m,1),m.State.time));
            Step(m,NetworkGolfRound.HoleLoadTimeout+.2);Assert.AreEqual("aim",m.State.phase);
        }
        /// Pass the phone: handing the phone over takes as long as it takes, so a turn has no time limit (apart, it is 60 s).
        [Test] public void OnOneSharedPhoneATurnHasNoTimeLimit() {
            var shared=new NetworkGolfRound(new[]{0,1},20,sharedPhone:true);Step(shared,120);
            Assert.AreEqual(0,shared.State.golfers[0].strokes);Assert.AreEqual("aim",shared.State.phase);
            var apart=new NetworkGolfRound(new[]{0,1},20);Step(apart,NetworkGolfRound.TurnLimitSeconds+.1);Assert.AreEqual(1,apart.State.golfers[0].strokes);
        }
        [Test] public void FourGolfersCanFinishAllHolesAndReceiveMatchingTotals(){var m=new NetworkGolfRound(new[]{0,1,2,3},1);int results=0;m.Result=_=>results++;
            // nobody swings: every turn times out (TurnLimitSeconds) until each golfer has picked up on every hole
            int steps=(int)(GolfArcade.Course.Course.ByKey("cliffside").Holes.Sum(h=>(h.Par+5)*4*(NetworkGolfRound.TurnLimitSeconds+1)+NetworkGolfRound.HoleCardSeconds+60)*10);
            for(int i=0;i<steps&& !m.State.complete;i++)m.Step(.1);Assert.True(m.State.complete);Assert.AreEqual("complete",m.State.phase);Assert.AreEqual(1,results);foreach(var p in m.State.golfers){Assert.True(p.card.All(score=>score>0));Assert.AreEqual(p.card.Sum(),p.total);}Assert.AreEqual(m.State.golfers[0].total,m.State.golfers[3].total);}
        // Phone casting (PLAN_PhoneCasting_GolfBowling.md): the host phone is the screen, with no seat; one player and the screen is a game.
        static NetworkConfiguration Cast(string sport)=>new() {lobbyID="party",matchID="contest",hostID="screen",localID="b",sport=sport,venue=sport=="golf"?"cliffside":"club",participants=new[] {new NetworkParticipant {id="screen",seat=-1,castScreen=true},new NetworkParticipant {id="b",seat=0}}};
        [Test] public void ACastScreenAndOnePlayerAreAValidGolfOrBowlingMatch(){
            foreach(var sport in new[]{"golf","bowling"}){var c=Cast(sport);Assert.True(c.HasCastScreen);Assert.True(c.Valid,sport);
                Assert.True(UnityEngine.JsonUtility.FromJson<NetworkConfiguration>(UnityEngine.JsonUtility.ToJson(c)).Valid,"the screen flag survives Unity JSON");}
            var t=Cast("tennis");t.venue="resort";Assert.False(t.Valid,"tennis is never cast to a phone");
            var seated=Cast("golf");seated.participants[0].seat=1;Assert.False(seated.Valid,"the screen holds no seat");
            var guest=Cast("golf");guest.hostID="b";Assert.False(guest.Valid,"only the host is the screen");
            var lone=Config("golf");lone.venue="cliffside";lone.participants=new[]{lone.participants[0],lone.participants[2]};Assert.False(lone.Valid,"without a screen a match still needs two players");
        }
        /// Phone casting, golf: the screen phone hosts and plays no one, so one golfer is a round, played to its end.
        [Test] public void WithAScreenOneGolferIsARoundPlayedToTheEnd(){
            Assert.Throws<ArgumentException>(()=>new NetworkGolfRound(new[]{0},1),"without a screen a round still needs two golfers");
            var m=new NetworkGolfRound(new[]{0},1,castScreen:true);int results=0;m.Result=_=>results++;
            Assert.AreEqual("aim",m.State.phase);Assert.AreEqual(0,m.State.turn);
            for(int i=0;i<2000000&&!m.State.complete;i++)m.Step(.1);
            Assert.True(m.State.complete);Assert.AreEqual(1,results);Assert.AreEqual(0,m.State.winner,"the lone golfer's card wins");
            Assert.True(m.State.golfers[0].card.All(score=>score>0));
        }
        /// The screen draws the round, so a later hole also waits for the screen phone to have built it (never only for the players).
        [Test] public void WithAScreenALaterHoleAlsoWaitsForTheScreenToBuildIt(){
            var m=new NetworkGolfRound(new[]{0,1},20,intro:true,waitForLoad:true,castScreen:true);
            FinishHoleByTimeouts(m);Assert.AreEqual(1,m.State.hole);Assert.AreEqual("loading",m.State.phase);
            Assert.True(m.Input(0,HoleReady(m,1),m.State.time));Assert.True(m.Input(1,HoleReady(m,1),m.State.time));
            Step(m,.5);Assert.AreEqual("loading",m.State.phase,"both players have it, the screen does not yet");
            m.HostHoleReady(0);Step(m,.2);Assert.AreEqual("loading",m.State.phase,"an old hole's word is not this one's");
            m.HostHoleReady(1);Step(m,.2);Assert.AreEqual("intro",m.State.phase);
            // (without a screen the host's own build is not waited for: it plays one of the golfers, who says so itself)
            var plain=new NetworkGolfRound(new[]{0,1},20,waitForLoad:true);FinishHoleByTimeouts(plain);
            plain.Input(0,HoleReady(plain,1),plain.State.time);plain.Input(1,HoleReady(plain,1),plain.State.time);Step(plain,.2);
            Assert.AreEqual("aim",plain.State.phase);
        }
        /// One of two players leaving the screen's round: the other plays on (without a screen the round would end).
        [Test] public void WithAScreenOnePlayerLeftPlaysOn(){
            var m=new NetworkGolfRound(new[]{0,1},20,castScreen:true);m.Drop(1);
            Assert.False(m.State.complete);Assert.AreEqual(0,m.State.turn);
            var plain=new NetworkGolfRound(new[]{0,1},20);plain.Drop(1);Assert.True(plain.State.complete);
        }
        /// Phone casting over mobile data (Phase 5): what a golf round costs. The host sends its whole state 30 times a second
        /// (SportsMultiplayer.SendSnapshot, the shot's path only with the shot); this measures those packets, as the bridge gets them, over
        /// simulated holes with swings, for 1–3 golfers, and writes the numbers (work/phone-casting/data_use.txt when CAST_DATA_OUT is set).
        [Test] public void GolfSnapshotDataPerMinuteIsMeasured(){
            var lines=new System.Text.StringBuilder();
            foreach(int golfers in new[]{1,2,3}){
                var seats=Enumerable.Range(0,golfers).ToArray();
                var m=new NetworkGolfRound(seats,5,castScreen:true);long id=1;double bytes=0,castBytes=0,seconds=0;int shots=0;
                string phase=null;int turn=-1,hole=-1;long shot=-1;double nextCast=0;
                for(int i=0;i<20*60*4&&!m.State.complete&&m.State.hole<3;i++){
                    if(m.State.phase=="aim"&&m.State.time-m.State.turnAt>3){if(m.Input(m.State.turn,Golf(m,id++),m.State.time))shots++;}
                    m.Step(.05);seconds+=.05;
                    // 30 a second: the plain snapshot (path dropped), plus each new shot once with its path (the "golfShot" packet)
                    var path=m.State.shot?.path;if(m.State.shot!=null)m.State.shot.path=null;
                    string state=UnityEngine.JsonUtility.ToJson(m.State);if(m.State.shot!=null)m.State.shot.path=path;
                    var packet=new NetworkPacket{lobbyID="0123456789abcdef0123456789abcdef0123",matchID="0123456789abcdef0123456789abcdef0123",sender="G:1234567890123456789",kind="snapshot",payload=state,sentAt=1e9};
                    int size=System.Text.Encoding.UTF8.GetByteCount(UnityEngine.JsonUtility.ToJson(packet));
                    bytes+=size*1.5;   // (20 steps a second here, 30 snapshots)
                    // as a screen match sends them (SportsMultiplayer): NetworkTuning.CastSnapshotHz, and at once when the round moves on
                    bool moved=m.State.phase!=phase||m.State.turn!=turn||m.State.shotID!=shot||m.State.hole!=hole;
                    if(m.State.time>=nextCast||moved){castBytes+=size;nextCast=m.State.time+1/NetworkTuning.CastSnapshotHz;phase=m.State.phase;turn=m.State.turn;shot=m.State.shotID;hole=m.State.hole;}
                }
                double perMinute=bytes/seconds*60/1e6, castPerMinute=castBytes/seconds*60/1e6;
                lines.AppendLine($"golf {golfers} golfer(s): at 30 a second {bytes/seconds/1000:0.0} KB/s ({perMinute:0.0} MB a minute) to each player phone; "
                    +$"with a phone as the screen {castBytes/seconds/1000:0.0} KB/s ({castPerMinute:0.00} MB a minute) ({seconds/60:0.0} simulated minutes, {shots} shots)");
                Assert.Greater(shots,0); Assert.Less(perMinute,10,"a sanity bound only");
                Assert.Less(castPerMinute,perMinute/3,"a screen match sends the players' phones well under a third of the usual golf data");
            }
            var bowl=UnityEngine.JsonUtility.ToJson(new GolfArcade.Bowling.BowlingGame.NetBall{kind="throw",ball=12,seat=1,grade=0,after=-1,board=17.5f,speed=7.4f,rpm=250,axis=30,launch=1.2f,loft=.1f});
            lines.AppendLine($"bowling: one throw packet payload {bowl.Length} bytes; setup words up to 10 a second while lining up; a 1 s heartbeat");
            UnityEngine.Debug.Log("[CastData]\n"+lines);
            var outPath=Environment.GetEnvironmentVariable("CAST_DATA_OUT");
            if(!string.IsNullOrEmpty(outPath)) System.IO.File.WriteAllText(outPath,lines.ToString());
        }
        /// 12-04 (perf audit, section 6): what the host sends each guest in a full table, as it was (the whole state 30 times a second)
        /// and as it is (NetworkTuning.GolfSnapshotHz a second without the golfers' shots, and at once when the round moves on,
        /// SportsMultiplayer.GolfMark / GolfJson), counted from simulated holes of eight bots, by turns and all at once; and that a
        /// guest reading the new updates always holds every golfer's latest shot. Written to NET_DATA_OUT when set.
        [Test] public void GolfUpdatesForEightGolfersAreMeasured(){
            var lines=new System.Text.StringBuilder();
            int Packet(string state)=>System.Text.Encoding.UTF8.GetByteCount(UnityEngine.JsonUtility.ToJson(new NetworkPacket{lobbyID="0123456789abcdef0123456789abcdef0123",matchID="0123456789abcdef0123456789abcdef0123",sender="G:1234567890123456789",kind="snapshot",payload=state,sentAt=1e9}));
            foreach(bool together in new[]{false,true}){
                var seats=Enumerable.Range(0,8).ToArray();
                var m=new NetworkGolfRound(seats,7,together:together);m.SetBots(seats,7);
                var kept=new System.Collections.Generic.Dictionary<int,NetworkGolfShot>();
                m.Shot=x=>{ if(!kept.TryGetValue(x.seat,out var had)||x.id>had.id)kept[x.seat]=x; };
                double seconds=0,oldBytes=0,newBytes=0,nextSend=0;int oldMax=0,slimMax=0,movedMax=0,sends=0,movedSends=0,steps=0;long slimSum=0,slimCount=0,movedSum=0,mark=0;
                NetworkGolfState guest=null;
                for(int i=0;i<30*90&&!m.State.complete&&m.State.hole<2;i++){
                    m.Step(1/30.0);seconds+=1/30.0;steps++;
                    int old=Packet(SportsMultiplayer.GolfJson(m.State,false,false));oldBytes+=old;oldMax=Math.Max(oldMax,old);
                    long now=SportsMultiplayer.GolfMark(m.State);bool moved=now!=mark;
                    if(m.State.time<nextSend&&!moved)continue;
                    bool slim=!moved||!m.State.together;
                    string json=SportsMultiplayer.GolfJson(m.State,false,slim);int size=Packet(json);
                    newBytes+=size;sends++;nextSend=m.State.time+1/NetworkTuning.GolfSnapshotHz;mark=now;
                    if(slim){slimMax=Math.Max(slimMax,size);slimSum+=size;slimCount++;}else{movedMax=Math.Max(movedMax,size);movedSum+=size;movedSends++;}
                    // the guest reads it as the game does (SportsMultiplayer.Receive)
                    var read=UnityEngine.JsonUtility.FromJson<NetworkGolfState>(json);
                    if(read.shots==null||read.shots.Length!=read.golfers.Length)SportsMultiplayer.FillShots(read,guest,kept);
                    guest=read;
                    Assert.AreEqual(m.State.golfers.Length,guest.shots.Length);
                    for(int g=0;g<guest.golfers.Length;g++){
                        Assert.AreEqual(guest.golfers[g].seat,guest.shots[g].seat);
                        if(together&&guest.golfers[g].shot>=0)Assert.AreEqual(guest.golfers[g].shot,guest.shots[g].id,"each golfer's latest shot is in hand");
                    }
                }
                Assert.AreSame(m.State.shots,m.State.shots);Assert.AreEqual(8,m.State.shots.Length,"the host's own state keeps its shots");
                Assert.True(m.State.shots.All(x=>x!=null));
                lines.AppendLine($"golf 8 golfers {(together?"all at once":"by turns")}: was {oldBytes/steps:0} bytes a packet (max {oldMax}) x 30 a second = {oldBytes/seconds/1000:0.0} KB/s to each guest; "
                    +$"now {sends/seconds:0.0} a second = {newBytes/seconds/1000:0.0} KB/s: timed updates {(slimCount>0?slimSum/slimCount:0)} bytes (max {slimMax})"
                    +(movedSends>0?$", {movedSends/seconds:0.0} a second with the shots {movedSum/movedSends} bytes (max {movedMax})":"")
                    +$" ({seconds:0} simulated seconds, {kept.Count} golfers struck)");
                Assert.Greater(kept.Count,0);
                Assert.Less(newBytes,oldBytes/3,"well under a third of the data it was");
            }
            UnityEngine.Debug.Log("[NetData]\n"+lines);
            var outPath=Environment.GetEnvironmentVariable("NET_DATA_OUT");
            if(!string.IsNullOrEmpty(outPath)) System.IO.File.WriteAllText(outPath,lines.ToString());
        }
        /// 12-04: a bot's 22 trial shots are tried a few a Step ahead of its swing and never change the round: the same seed played with
        /// the trials ahead, and with all of them in the swing's own frame (as it was), makes the same shots at the same moments.
        [Test] public void BotTrialsAheadOfTheSwingLeaveTheRoundUnchanged(){
            try{
                foreach(bool together in new[]{false,true}){
                    string Round(bool ahead,out int late,out int swings){
                        NetworkGolfRound.PrepareSwings=ahead;
                        var seats=Enumerable.Range(0,4).ToArray();var m=new NetworkGolfRound(seats,11,together:together);m.SetBots(seats,11);
                        var log=new System.Text.StringBuilder();int lateTrials=0,count=0;
                        m.Shot=x=>{count++;lateTrials+=m.LastSwingTrials;log.Append($"{x.id}:{x.seat}:{x.club}:{x.start:R}:{x.heading:R}:{x.impact.power:R}:{x.impact.startLine:R}:{x.impact.curve:R}:{x.restX:R}:{x.restD:R}|");};
                        for(int i=0;i<60*240&&!m.State.complete&&m.State.hole<2;i++)m.Step(1/60.0);
                        late=lateTrials;swings=count;return log.ToString();
                    }
                    string before=Round(false,out int allLate,out int swingsBefore),after=Round(true,out int late,out int swingsAfter);
                    Assert.Greater(swingsBefore,8);Assert.AreEqual(swingsBefore,swingsAfter);
                    Assert.AreEqual(before,after,together?"all at once":"by turns");
                    Assert.AreEqual(22*swingsBefore,allLate,"as it was: every trial in the swing's frame");
                    if(!together)Assert.AreEqual(0,late,"by turns a bot has all its trials behind it when it swings");
                    else Assert.Less(late,allLate/2,"all at once most are (another golfer's strike moves the hole's clock, and a search begins again)");
                }
            } finally { NetworkGolfRound.PrepareSwings=true; }
        }
        /// 12-04: the line as it turns is sent without the wait for certain, so one may come late: an older one never overwrites a newer.
        [Test] public void AnOlderLineNeverOverwritesANewerOne(){
            var m=new NetworkGolfRound(new[]{0,1},20);int seat=m.State.turn;
            Assert.True(m.Input(seat,new NetworkInput{action="golfAimHeading",value=40,value2=10,eventID=5,time=m.State.time},m.State.time));
            Assert.False(m.Input(seat,new NetworkInput{action="golfAimHeading",value=10,value2=10,eventID=4,time=m.State.time},m.State.time));
            Assert.AreEqual(40,m.State.golfers.First(g=>g.seat==seat).heading,1e-6);
            Assert.True(m.Input(seat,new NetworkInput{action="golfAimHeading",value=41,value2=0,eventID=6,time=m.State.time},m.State.time),"where it comes to rest");
            Assert.AreEqual(0,m.State.aimRate);
        }
        /// With a phone as the screen, a pass-the-phone guest plays on a player's phone (never the screen's): that phone controls its
        /// seat, and the phone's seats are its own and its guests' (away and drop take them together). Without a screen, guests stay the host's.
        [Test] public void WithAScreenAGuestPlaysOnAPlayersPhone(){
            var c=Cast("golf");c.participants=new[]{c.participants[0],c.participants[1],new NetworkParticipant{id="g",seat=1,controllerID="b"}};
            Assert.True(c.Valid);Assert.True(c.Controls("b",1));Assert.False(c.Controls("screen",1));Assert.AreEqual(new[]{0,1},c.SeatsOn("b"));
            c.participants[2].controllerID="screen";Assert.False(c.Valid,"never on the screen phone");
            var plain=Config("golf");plain.participants=new[]{plain.participants[0],plain.participants[1],new NetworkParticipant{id="g",seat=2,controllerID="b"}};
            Assert.False(plain.Valid,"without a screen, guests are the host's");
            plain.participants[2].controllerID="a";Assert.True(plain.Valid);Assert.True(plain.Controls("a",2));Assert.False(plain.Controls("b",2));
        }
        /// (12-02: a lobby holds up to 8 players and a screen phone, 9 people; it was 4)
        /// 12-03 four-phone doubles: seats 0-3 (team = seat % 2), only in doubles, both team leads present, every phone with its own end.
        [Test] public void FourPhoneDoublesSeatsTwoAside(){
            var c=Config();c.doubles=true;c.participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="b",seat=1},new NetworkParticipant{id="c",seat=2},new NetworkParticipant{id="d",seat=3},new NetworkParticipant{id="watch",seat=-1}};
            Assert.True(c.Valid,"four humans, two a side");
            Assert.True(UnityEngine.JsonUtility.FromJson<NetworkConfiguration>(UnityEngine.JsonUtility.ToJson(c)).Valid,"survives Unity JSON");
            foreach(var id in new[]{"a","b","c","d"})Assert.True(c.Controls(id,c.Seat(id)),id);
            Assert.False(c.Controls("c",0),"a phone plays only its own seat");
            var three=Config();three.doubles=true;three.participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="b",seat=1},new NetworkParticipant{id="c",seat=3}};
            Assert.True(three.Valid,"three humans: the missing one's partner phone plays the CPU partner");
            var singles=Config();singles.participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="b",seat=1},new NetworkParticipant{id="c",seat=2}};
            Assert.False(singles.Valid,"seat 2 only in doubles");
            var noLead=Config();noLead.doubles=true;noLead.participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="c",seat=2}};
            Assert.False(noLead.Valid,"both teams need their lead (seat 1)");
            var four=Config();four.doubles=true;four.participants=new[]{new NetworkParticipant{id="a",seat=0},new NetworkParticipant{id="b",seat=1},new NetworkParticipant{id="c",seat=4}};
            Assert.False(four.Valid,"no fifth seat");
            var split=Config();split.doubles=true;split.participants=new[]{new NetworkParticipant{id="a",seat=0,view="split"},new NetworkParticipant{id="b",seat=1,view="none"},new NetworkParticipant{id="c",seat=2,view="none"}};
            Assert.True(split.Valid,"12-03 nearby: one phone's TV split for three or four, the others controllers");
            split.participants[2].view="split";
            Assert.False(split.Valid,"only one phone draws the split TV");
            var two=Config();two.doubles=true;two.participants[0].view="split";two.participants[1].view="none";
            Assert.True(two.Valid,"two-phone doubles on a shared TV as before");
        }
        [Test] public void ConfigurationAllowsWatchersButRejectsDuplicateSeatsAndTenPeople(){var c=Config();Assert.True(c.Valid);c.participants[2].seat=1;Assert.False(c.Valid);c=Config();c.participants=c.participants.Concat(Enumerable.Range(0,NetworkLimits.MaxParticipants-3).Select(i=>new NetworkParticipant{id="w"+i})).ToArray();Assert.True(c.Valid,"nine people");c.participants=c.participants.Append(new NetworkParticipant{id="tenth"}).ToArray();Assert.False(c.Valid);}
        [Test] public void EquippedEmoteRequiresWinningPointAndCannotExtendNextServe() {
            var m=new NetworkTennisMatch(emotes:new[]{new[]{"pushups","wave","scuba"},new[]{"thrust","spike","bringIt"}});
            m.State.phase="point";m.State.winner=1;m.State.presentationUntil=.8;
            var request=Input(m,"emote");request.value=0;
            Assert.False(m.Input(0,request,m.State.time),"loser cannot emote");
            Assert.True(m.Input(1,request,m.State.time));
            Assert.AreEqual("thrust",m.State.players[1].emoteID);
            Assert.AreEqual(1,m.State.players[1].emoteSequence);
            Assert.False(m.Input(1,Input(m,"emote",2),m.State.time),"one celebration per point");
            Step(m,.7);Assert.AreEqual("point",m.State.phase);
            Step(m,.2);Assert.AreEqual("serve",m.State.phase,"A cosmetic emote cannot postpone the shared serve");
        }
        [Test] public void EmotesRejectRalliesSpectatorsStalePointsAndInvalidSlots() {
            var m=new NetworkTennisMatch();
            foreach(var phase in new[]{"serve","toss","rally"}) {m.State.phase=phase;Assert.False(m.Input(0,Input(m,"emote",10),m.State.time));}
            m.State.phase="point";m.State.winner=0;
            Assert.False(m.Input(-1,Input(m,"emote"),m.State.time));
            var stale=Input(m,"emote");stale.point--;Assert.False(m.Input(0,stale,m.State.time));
            long id=20;
            foreach(float slot in new[]{-1f,.5f,3f,float.NaN}) {var x=Input(m,"emote",id++);x.value=slot;Assert.False(m.Input(0,x,m.State.time));}
            Assert.True(m.Input(0,Input(m,"emote",30),m.State.time));
            Assert.AreEqual("wave",m.State.players[0].emoteID);
        }
        [Test] public void BothPlayersChooseIntroOnceAndPlayStartsAtTheSharedCap() {
            var m=new NetworkTennisMatch(intro:true);
            Step(m,2);Assert.AreEqual("intro",m.State.phase);
            var a=Input(m,"emote");a.value=1;Assert.True(m.Input(0,a,m.State.time));
            var b=Input(m,"emote");b.value=2;Assert.True(m.Input(1,b,m.State.time));
            Assert.False(m.Input(0,Input(m,"emote",2),m.State.time));
            Step(m,1.4);Assert.AreEqual("intro",m.State.phase);
            Step(m,.2);Assert.AreEqual("serve",m.State.phase);
            Assert.AreEqual("scuba",m.State.players[0].emoteID);
            Assert.AreEqual("spike",m.State.players[1].emoteID);
        }
        [Test] public void EmoteStateSurvivesSnapshotSerializationAndPause() {
            var m=new NetworkTennisMatch(intro:true);
            Assert.True(m.Input(0,Input(m,"emote"),0));
            var copy=UnityEngine.JsonUtility.FromJson<NetworkTennisState>(UnityEngine.JsonUtility.ToJson(m.State));
            Assert.AreEqual("wave",copy.players[0].emoteID);Assert.AreEqual(1,copy.players[0].emoteSequence);
            m.State.paused=true;Step(m,8);Assert.AreEqual(0,m.State.time);
            Assert.False(m.Input(1,Input(m,"emote"),0));
            var c=Config();
            Assert.True(UnityEngine.JsonUtility.FromJson<NetworkConfiguration>(UnityEngine.JsonUtility.ToJson(c)).Valid,"Legacy absent loadouts survive Unity JSON round trip");
            c.participants[0].loadout=new NetworkEmoteLoadout{emotes=new[]{"wave","wave","scuba"}};
            Assert.False(c.Valid);c.participants[0].loadout.emotes=new[]{"wave","scuba","pushups"};Assert.True(c.Valid);
        }

        static void EndRound(NetworkGolfRound m)=>typeof(NetworkGolfRound).GetMethod("EndRound",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(m,null);
        [Test] public void GolfTieForTheLowestCardIsAOneShotClosestToTheHolePlayoff() {
            var m=new NetworkGolfRound(new[]{0,1,2},20);
            m.State.golfers[0].total=m.State.golfers[1].total=30;m.State.golfers[2].total=35;
            EndRound(m);
            Assert.True(m.State.playoff);Assert.False(m.State.complete);Assert.AreEqual(1,m.State.playoffRound);
            Assert.AreEqual(new[]{0,1},m.State.golfers.Where(g=>!g.holed).Select(g=>g.seat).ToArray(),"only the tied golfers play it");
            var a=m.State.golfers[0];var b=m.State.golfers[1];
            Assert.AreEqual(a.x,b.x);Assert.AreEqual(a.d,b.d,"one drop for both");
            Assert.AreEqual(0,m.State.turn);
            Assert.True(m.Input(0,Golf(m,1),m.State.time));FinishFlight(m);
            Assert.False(m.State.complete,"one hit each");Assert.AreEqual(1,m.State.turn);Assert.AreEqual(1,m.State.playoffRound);
            Assert.True(m.Input(1,Golf(m,2),m.State.time));FinishFlight(m);
            if(m.State.complete) {Assert.That(m.State.winner,Is.EqualTo(0).Or.EqualTo(1));Assert.AreEqual(a.pd<b.pd?0:1,m.State.winner);}
            else Assert.AreEqual(2,m.State.playoffRound,"level shots drop again");
            Assert.AreEqual(30,a.total,"the card is never touched");
        }
        [Test] public void GolfLowestCardWinsWithoutAPlayoff() {
            var m=new NetworkGolfRound(new[]{0,1},20);
            m.State.golfers[0].total=31;m.State.golfers[1].total=30;
            EndRound(m);
            Assert.False(m.State.playoff);Assert.True(m.State.complete);Assert.AreEqual(1,m.State.winner);
        }
        [Test] public void GolfTieStaysADrawWhenThePlayoffIsOff() {
            var m=new NetworkGolfRound(new[]{0,1},20){PlayoffOnTie=false};
            m.State.golfers[0].total=m.State.golfers[1].total=30;
            EndRound(m);
            Assert.False(m.State.playoff);Assert.True(m.State.complete);Assert.AreEqual(-1,m.State.winner);
        }
    }
}
