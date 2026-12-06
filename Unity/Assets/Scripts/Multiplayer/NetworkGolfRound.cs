using System;
using System.Collections.Generic;
using System.Linq;
using GolfArcade.Course;
using GolfArcade.Shot;
using GolfArcade.Swing;
namespace GolfArcade.Multiplayer {
    [Serializable] public sealed class NetworkGolfer {
        public int seat,strokes,club,total,swings; public int emoteSlot=-1; /** The hole this golfer's phone has built (a new hole waits for every phone). */ public int ready=-1; /** The hole whose flyover this golfer's phone asked to skip. */ public int skipVote=-1; public long emoteID; public double emoteAt=-100; public double x,d,heading; public bool holed,dnf; public int[] card; /** The playoff shot's distance to the cup (yards; -1 not yet hit, 1e6 forfeited or penalised). */ public double pd=-1;
        /// Playing together (12-02, quick play online): where this golfer is on their own hole — "aim" (their shot clock runs from aimAt),
        /// "flight", "result" (until `until`) or "done" (holed out, or picked up) — and the id of their latest shot (in State.shots).
        public string play=""; public double aimAt,until; public long shot=-1;
        /// Elimination golf (12-04): the hole this golfer was cut after (-1: still in), and this hole's tee shot, yards from the cup
        /// when it came to rest (0 holed, -1 not hit yet): the cut's tie-break.
        public int cut=-1; public double teePin=-1;
        /// Out of the hole's play: left the game, or cut (elimination). Cut golfers' phones watch.
        public bool Out=>dnf||cut>=0;
    }
    [Serializable] public sealed class NetworkGolfState {
        public long revision,shotID;public int hole,turn;public double time,turnAt,windSpeed,windDirection,presentationUntil,resultUntil;
        public string phase="aim";public bool paused,complete;
        /// The player up, as their phone shows it, for the TV: how far the aiming view looks up the hole to the pin (1) or down at the
        /// ball (-1), and the backswing's load (0–1).
        public float look,load;
        /// How fast the player up is turning their line (degrees a second, from their phone): the TV runs the line on between updates.
        public float aimRate;
        /// The hole's intro as single player would play it on the host's phone (full the first time, short after): every phone plays this cut.
        public bool introFull;
        /// The hole's intro beat by beat (host seconds): it began at introAt; the golfer up's own intro (their emote) begins at
        /// introWalkAt, the flyover's end, or sooner when every golfer asked to skip it (introSkip is then the hole). introSlot is
        /// the emote the golfer up picked for it (-1: their first equipped), at introSlotAt.
        public double introAt,introWalkAt,introSlotAt; public int introSkip=-1,introSlot=-1;
        public NetworkGolfer[] golfers;public NetworkGolfShot shot;
        /// The round's events as the host dealt them (RoundEvents.Code, "" none) from `eventSeed`, and the hole's weather now
        /// (Course.Weather): every phone plays the same twists, sky and things moving about the hole.
        public string events="";public int eventSeed,weather;
        /// A tie for the lowest card goes to a playoff: one random ball drop for every tied golfer, one hit each, closest to the cup wins
        /// (repeated with a new drop if they hold the same distance). It is played on the last hole, already built on every phone.
        public bool playoff;public int playoffRound;
        /// Everyone plays the hole at once (12-02, Adnan: "switch sports style where everyone goes at the same time"): random spots on the
        /// tee, every golfer at their own pace with a shot clock, and a golfer who has holed out watches the others. The round's phase is
        /// then "play" (no turn: `turn` is -1) and each golfer has their own (NetworkGolfer.play); `shots` holds each golfer's latest shot,
        /// in the order of `golfers` (its paths come in "golfShot" packets: the update leaves them out).
        public bool together;public NetworkGolfShot[] shots;
        /// The seat that won the round (the lowest card, or the playoff), -1 until it is over or when nobody did.
        public int winner=-1;
        /// Elimination golf (12-04, Adnan: "5 holes, with 8 ppl ... a cut off each hole ... the 5th hole only a 1v1"): `holes` holes are
        /// played (0: the course's own); after every hole but the last the bottom of the field is cut (EliminationRules.Keep), and
        /// the last hole is the final, won on that hole's score alone. `cutSeats` are the seats cut after the hole just played (the
        /// "cut" phase announces them, CutSeconds long).
        public bool elimination;public int holes;public int[] cutSeats=new int[0];
    }
    [Serializable] public sealed class NetworkGolfShot {
        public long id;public int seat,hole,club,strokes,penalty;public double start,duration,carry,roll,apex,restX,restD,nextX,nextD;
        /// Where it was struck from, along which line, and the swing itself: every phone flies this same shot from them.
        public double originX,originD,heading;public NetworkImpact impact;
        /// How long the phones take to show the flight: the club coming down to the ball first, a ball in the water a moment to sink.
        public double shown;
        public bool holed,burned;public double burnTime,burnHeight,environmentUtc;public string burnHazard;public string lie; public NetworkVector[] path;
        /// The movers' clock (CourseMovers) as the ball left the club on the host: every phone meets the balloon where the host did.
        public double moverPhase;
    }
    /// The swing as the player's phone read it, the strike's own speed and spin already in (Strikes.Pure), as single player plays it.
    [Serializable] public sealed class NetworkImpact {
        public double power,startLine,curve,face,tempo,peakSpeed,backswing,downswing,commit,thin,speedBonus,spinScatter;
        public static NetworkImpact From(SwingImpact i)=>new() {power=i.Power,startLine=i.StartLineDegrees,curve=i.CurveDegrees,face=i.FaceDegrees,tempo=i.TempoSeconds,
            peakSpeed=i.PeakSpeed,backswing=i.Backswing,downswing=i.DownswingSeconds,commit=i.Commit,thin=i.Thin,speedBonus=i.SpeedBonus,spinScatter=i.SpinScatter};
        public SwingImpact ToImpact()=>new() {Power=power,StartLineDegrees=startLine,CurveDegrees=curve,FaceDegrees=face,TempoSeconds=tempo,PeakSpeed=peakSpeed,
            Backswing=backswing,DownswingSeconds=downswing,Commit=commit,Thin=thin,SpeedBonus=speedBonus,SpinScatter=spinScatter};
        public bool Valid=>new[]{power,startLine,curve,face,tempo,peakSpeed,backswing,downswing,commit,thin,speedBonus,spinScatter}.All(NetworkInput.Finite);
        /// Within what a phone's swing can read: the detector's caps on the line and the curve, the strike's on speed and spin.
        public NetworkImpact Clamped()=>new() {power=Math.Max(0,Math.Min(1,power)),startLine=Math.Max(-8,Math.Min(8,startLine)),curve=Math.Max(-10,Math.Min(10,curve)),
            face=face,tempo=tempo,peakSpeed=peakSpeed,backswing=Math.Max(0,Math.Min(1,backswing)),downswing=downswing,commit=commit,
            thin=Math.Max(0,Math.Min(1,thin)),speedBonus=Math.Max(-.2,Math.Min(.2,speedBonus)),spinScatter=Math.Max(-.3,Math.Min(.3,spinScatter))};
    }
    /// The existing CourseShot engine runs once, on the authority. Every peer receives its path and ruling.
    public sealed class NetworkGolfRound {
        public const double ResultSeconds=3;
        /// The club coming down to the ball before it leaves, as the phones draw the strike.
        public const double StrikeLead=.5;
        /// A ball in the water sinks and splashes before the result.
        public const double SplashSeconds=1.2;
        /// A holed shot's result runs on for the cheer.
        public const double HoledExtraSeconds=2;
        /// The most a new hole waits for a phone that has not said it has built it.
        public const double HoleLoadTimeout=20;
        /// The phone that swung ends its result as single player does (3 s, the reaction, an emote played out, or the player's tap) and
        /// says so (golfResultDone); this is only the most a result waits if that word never comes.
        public const double ResultFallbackSeconds=14,HoledFallbackSeconds=18;
        /// Longest a turn may sit unplayed before it passes (online only; the TV counts the last TurnWarnSeconds down).
        public const double TurnLimitSeconds=180,TurnWarnSeconds=20;
        /// A golfer who is out of the app (or whose phone went quiet) does not hold the round up: their turn passes after this long,
        /// with the turn limit's stroke, and they take their turns again when they are back (AwayPolicy on the phone).
        public const double AwayTurnPassSeconds=10;
        readonly HashSet<int> away=new();
        /// The seats whose phones are away right now (SportsMultiplayer, from the owner's suspend/resume).
        public void SetAway(IEnumerable<int> seats) { away.Clear(); foreach(var s in seats) away.Add(s); }
        /// Bots (12-02, to fill quick play's tables): seats this round plays itself, each with a skill from 0 (wild) to 1 (pure). A bot
        /// lines up as single player lines a shot up, finds the strike that reaches its target with the real shot engine, and misses by
        /// as much as its skill lets it. It never holds anyone up: its phone is "ready" for every hole and votes to skip every flyover.
        readonly Dictionary<int,double> bots=new();
        /// How long a bot stands over its ball before it swings, and the range bots' skills are dealt from.
        public const double BotThinkSeconds=1.8;
        /// Playing together, a bot takes its own time over each shot, as people do (seconds, dealt per shot).
        public const double BotPaceMin=2.5,BotPaceMax=7;
        /// Playing together: each shot must be struck within this long; then it is played for the golfer (TimedOutSwing).
        public const double ShotClockSeconds=30,ShotClockWarnSeconds=10;
        /// The skill a shot played for a golfer whose clock ran out is struck with (their own line and club, a fair power).
        public const double TimedOutSkill=.45;
        /// Bots' skills come from BotSkills (one really good, some decent, some weaker), dealt from the match's seed.
        public void SetBots(IEnumerable<int> seats,int seed) {
            bots.Clear();
            foreach(var kv in BotSkills.Deal(seats.Where(s=>State.golfers.Any(g=>g.seat==s)),seed)) bots[kv.Key]=kv.Value;
            // (bots already lining up when they are named take their own time over that shot too)
            foreach(var g in State.golfers) if(bots.ContainsKey(g.seat)&&g.play=="aim") botPace[g.seat]=BotPaceMin+random.NextDouble()*(BotPaceMax-BotPaceMin);
            if(State.phase=="intro"&&State.golfers.Where(g=>!g.Out).All(Voted)) { State.introSkip=State.hole;State.introWalkAt=State.time;TimeIntro(); }
        }
        /// A bot's pace for the shot in front of it (seconds over the ball), dealt when its shot clock starts.
        readonly Dictionary<int,double> botPace=new();
        public bool IsBot(int seat)=>bots.ContainsKey(seat);
        public double BotSkill(int seat)=>bots.TryGetValue(seat,out var k)?k:-1;
        bool Voted(NetworkGolfer g)=>g.skipVote==State.hole||bots.ContainsKey(g.seat);
        /// Everyone has holed out: the most the round waits before the next hole loads. The phones show no card between holes
        /// (the round's card is for its end) and say golfHoleCardDone straight away, so this is only for a phone that never does.
        public const double HoleCardSeconds=4;
        public readonly NetworkGolfState State;
        /// A tie for the lowest card is settled by the playoff (a tie otherwise stands as a draw).
        public bool PlayoffOnTie=true;
        /// The drop is this far from the cup, yards, and a playoff that cannot be separated stops at this many rounds as a draw.
        public const double PlayoffMinYards=45,PlayoffMaxYards=110;
        public const int PlayoffMaxRounds=10;
        /// Two playoff shots this close (yards) are level.
        public const double PlayoffLevel=.005;
        readonly bool intros; readonly Course.Course course;readonly Random random;readonly long[] lastEvent=new long[NetworkLimits.MaxPlayers];
        /// The line as it turns may now drop one or come out of order (12-04, sent without the wait for certain): an older one never
        /// overwrites a newer (by the phone's own count of what it sent).
        readonly long[] lastAimEvent=new long[NetworkLimits.MaxPlayers];
        /// The round's events (twists, weather, gusts): what the host deals, every phone plays.
        readonly RoundEvents events; Wind holeWind; int swingsOnHole, weatherTurns;
        /// Each phone builds every hole after the first behind its loading screen; the hole waits ("loading") until every golfer's phone
        /// has said so (golfHoleReady), so nobody plays while someone is still loading. Off for the bare rules (tests).
        readonly bool waitForLoad;
        /// Everyone is on one phone (pass the phone): turns just pass, with no time limit on a turn.
        readonly bool sharedPhone;
        /// Phone casting (PLAN_PhoneCasting_GolfBowling.md): the host is the round's screen and plays no one. One golfer is then a round,
        /// and a new hole also waits for the screen phone to have built it (HostHoleReady), so the picture never misses the hole's start.
        readonly bool castScreen; readonly int minGolfers; int hostReady=-1;
        public void HostHoleReady(int hole) { if(castScreen && hole==State.hole && hostReady!=hole) { hostReady=hole; State.revision++; } }
        double holeShownAt;
        public Action<NetworkGolfShot> Shot;public Action<string> Result;
        /// The host's game: whether a hole's intro is the full cut, and how long each part runs as single player plays it: the
        /// flyover (hole, full), the address (full); the golfer up's introduction, `walkOnWindow` long unless their player picks
        /// an emote (they may until then), which plays from `emoteFrom` into it (or when picked) and is played out.
        Func<int,bool> fullIntro; Func<int,bool,double> venueLength; Func<int,int,double> emoteLength; Func<bool,double> startLength;
        double walkOnWindow=.8, emoteFrom;
        const double EmoteSettle=.35;
        /// The seats played from the same phone as this one (pass-the-phone guests on the host's): one vote speaks for them all.
        public Func<int,int[]> SamePhone;
        public void ConfigureIntro(Func<int,bool> full,Func<int,bool,double> venue,Func<bool,double> start,double walkOnWindow,double emoteFrom,Func<int,int,double> emoteLength) {
            fullIntro=full; venueLength=venue; startLength=start; this.walkOnWindow=walkOnWindow; this.emoteFrom=emoteFrom; this.emoteLength=emoteLength;
            if(State.phase=="intro") { State.introFull=fullIntro?.Invoke(State.hole)??false; BeginIntro(); }
        }
        double VenueSeconds=>venueLength?.Invoke(State.hole,State.introFull)??1.5;
        double StartSeconds=>startLength?.Invoke(State.introFull)??.6;
        void BeginIntro() {
            State.phase="intro";State.introAt=State.time;State.introWalkAt=State.time+VenueSeconds;State.introSkip=State.introSlot=-1;State.introSlotAt=0;
            foreach(var g in State.golfers)g.skipVote=-1;
            TimeIntro();
        }
        /// The intro ends once the golfer's own introduction has had its window and any emote picked for it has played out, then the address.
        void TimeIntro() {
            double end=State.introWalkAt+walkOnWindow;
            if(State.introSlot>=0) end=Math.Max(end,Math.Max(State.introSlotAt,State.introWalkAt+emoteFrom)+(emoteLength?.Invoke(State.turn,State.introSlot)??0)+EmoteSettle);
            State.presentationUntil=end+StartSeconds;State.revision++;
        }
        /// `playing`: the course as the game has it loaded, its holes' ground, greens, trees and windmill read off their models
        /// (Course.ByKey makes a bare copy without them: flat, slopeless greens, nothing to hit).
        /// `twists` and `world`: the match settings' round twists, and weather with things moving about the holes (off unless asked for).
        public NetworkGolfRound(int[] seats,int seed,bool intro=false,string courseKey=null,Course.Course playing=null,bool waitForLoad=false,bool sharedPhone=false,bool twists=false,bool world=false,bool castScreen=false,bool together=false,bool elimination=false) {
            this.castScreen=castScreen; minGolfers=castScreen?1:2;
            if(seats==null||seats.Length<minGolfers||seats.Length>NetworkLimits.MaxPlayers||seats.Distinct().Count()!=seats.Length||seats.Any(s=>s<0||s>=NetworkLimits.MaxPlayers))throw new ArgumentException("Invalid golf seats.");
            intros=intro; random=new Random(seed); this.waitForLoad=waitForLoad; this.sharedPhone=sharedPhone;
            events=RoundEvents.Deal(seed,twists,world,challenges:false,frenzy:false);
            var listed=Course.Course.ByKey(courseKey??"cliffside")??Course.Course.Cliffside();
            course=playing!=null&&playing.Key==listed.Key&&playing.Holes.Length>0?playing:listed;
            State=new NetworkGolfState {golfers=seats.OrderBy(s=>s).Select(s=>new NetworkGolfer {seat=s,card=new int[course.Holes.Length]}).ToArray(),events=events.Code,eventSeed=seed,
                together=together&&!sharedPhone&&!castScreen,elimination=elimination,holes=elimination?Math.Min(EliminationRules.Holes,course.Holes.Length):0};
            State.shots=new NetworkGolfShot[State.golfers.Length];for(int i=0;i<State.shots.Length;i++)State.shots[i]=new NetworkGolfShot {id=-1,seat=State.golfers[i].seat};
            BeginHole(0);
        }
        void BeginHole(int index) {
            State.hole=index;State.shot=null;State.phase="aim";State.revision++;
            var hole=course.Holes[index];var wind=Wind.Random(random);
            // the hole's weather, the rules it and the twists make, and its wind as the weather has it (the events' own draws: the round's stays as it was)
            var weather=events.WeatherFor(index);State.weather=(int)weather;hole.Rules=events.RulesFor(weather, Weathers.SkyOf(hole));
            hole.Movers=events.MoversFor(index,hole,weather,hole.Ground);searches.Clear();
            wind=events.WindFor(index,wind,weather);holeWind=wind;swingsOnHole=0;weatherTurns=0;
            State.windSpeed=wind.SpeedMPH;State.windDirection=wind.DirectionDegrees;
            foreach(var p in State.golfers) {p.x=hole.Tee.X;p.d=hole.Tee.D;p.strokes=0;p.swings=0;p.holed=p.cut>=0;p.teePin=-1;LineUp(p,hole);}
            State.look=0;State.load=0;
            var eligible=State.golfers.Where(p=>!p.Out).ToArray();
            if(eligible.Length<minGolfers){if(State.elimination&&eligible.Length==1){State.winner=eligible[0].seat;Complete("complete");return;}Complete("interrupted");return;}
            State.turn=eligible[index%eligible.Length].seat;State.turnAt=State.time;
            if(State.together) {
                // a spot each on the tee, dealt at random every hole, all teeing off at once
                var spots=TeeSpots(hole,State.golfers.Length).OrderBy(_=>random.Next()).ToArray();
                for(int i=0;i<State.golfers.Length;i++) {
                    var g=State.golfers[i];g.x=spots[i].X;g.d=spots[i].D;LineUp(g,hole);
                    g.play=g.Out?"done":"aim";g.aimAt=State.time;g.until=0;
                }
                State.turn=-1;State.shot=null;
            }
            // (the first hole was built while the match loaded: the match start already waited for every phone)
            if(waitForLoad&&index>0) { State.phase="loading";holeShownAt=State.time;return; }
            State.introFull=fullIntro?.Invoke(index)??false;
            if(intros) BeginIntro(); else Go();
        }
        /// The hole is on: the golfer up's turn, or (playing together) everyone's shot clock from now.
        void Go() {
            if(!State.together) { State.phase="aim"; return; }
            State.phase="play";
            foreach(var g in State.golfers) if(g.play=="aim") StartClock(g);
        }
        public bool Input(int seat,NetworkInput input,double hostTime) {
            var p=State.golfers.FirstOrDefault(p=>p.seat==seat);
            if(p==null||p.dnf||(p.cut>=0&&input?.action!="golfHoleReady")||State.complete||State.paused||input==null||!input.Valid||input.time>hostTime+NetworkTuning.FutureTolerance||input.time<hostTime-NetworkTuning.PastTolerance)return false;
            if(input.action=="golfHoleReady") {
                if(input.value!=State.hole||p.ready==State.hole)return false;
                p.ready=State.hole;State.revision++;return true;
            }
            if(input.action=="golfResultDone"&&State.together) {
                if(State.phase!="play"||input.value!=p.shot||(p.play!="flight"&&p.play!="result"))return false;
                p.play="result";p.until=State.time;State.revision++;return true;
            }
            if(input.action=="golfResultDone") {
                // the player whose shot it was has seen its result through
                if(State.shot==null||input.value!=State.shot.id||State.shot.seat!=seat||(State.phase!="flight"&&State.phase!="result"))return false;
                if(State.phase=="flight"){State.phase="result";}
                State.resultUntil=State.time;State.revision++;return true;
            }
            if(input.action=="golfSkipIntro") {
                // a golfer's phone asks to skip the hole's flyover (as single player's tap does); it is skipped once every golfer still
                // playing has asked, and only the flyover: the golfer up's intro, their emote, always plays
                if(State.phase!="intro"||input.value!=State.hole||State.time>=State.introWalkAt)return false;
                foreach(int s in SamePhone?.Invoke(seat)??new[]{seat}) { var g=State.golfers.FirstOrDefault(x=>x.seat==s); if(g!=null)g.skipVote=State.hole; }
                if(State.golfers.Where(g=>!g.Out).All(Voted)) { State.introSkip=State.hole;State.introWalkAt=State.time;TimeIntro(); }
                State.revision++;return true;
            }
            if(input.action=="golfIntroEmote") {
                // the golfer up picks the emote they greet the gallery with: during the flyover or their own introduction's window
                if(State.phase!="intro"||State.turn!=seat||State.introSlot>=0||input.value<0||input.value>2||input.value!=Math.Floor(input.value)||State.time>=State.introWalkAt+walkOnWindow)return false;
                State.introSlot=(int)input.value;State.introSlotAt=State.time;TimeIntro();return true;
            }
            if(input.action=="golfHoleCardDone") {
                // anyone may move on from the hole's card (as a tap on single player's card does)
                if(State.phase!="holeDone"||input.value!=State.hole)return false;
                State.resultUntil=Math.Min(State.resultUntil,State.time+.2);State.revision++;return true;
            }
            if(input.action=="emote") {
                if(State.phase=="intro" || State.phase=="loading" || (State.turn==seat && State.phase!="result") || input.value<0 || input.value>2 || input.value!=Math.Floor(input.value) || State.time-p.emoteAt<1.5 || input.eventID<=lastEvent[seat])return false;
                lastEvent[seat]=input.eventID;p.emoteSlot=(int)input.value;p.emoteID++;p.emoteAt=State.time;State.revision++;return true;
            }
            if(State.together ? State.phase!="play"||p.play!="aim" : p.holed || State.turn!=seat || State.phase!="aim")return false;
            switch(input.action) {
                case "aim":p.heading+=NetworkMath.Clamp(input.value,-1,1)*1.5;State.revision++;return true;
                case "golfAimHeading":
                    if(input.eventID!=0){if(input.eventID<lastAimEvent[seat])return false;lastAimEvent[seat]=input.eventID;}
                    p.heading=(input.value%360+360)%360;State.aimRate=NetworkMath.Clamp(input.value2,-120,120);State.revision++;return true;
                case "golfClub":
                    if(Array.IndexOf(GolfClubs.All,(GolfClub)(int)input.value)<0||input.value!=Math.Floor(input.value))return false;
                    p.club=(int)input.value;State.revision++;return true;
                // (what the TV shows of the player's phone: the view and the backswing; not the shot itself)
                case "golfLook":State.look=NetworkMath.Clamp(input.value,-1,1);return true;
                case "golfLoad":State.load=NetworkMath.Clamp(input.value,0,1);return true;
                case "club":
                    if(input.value==0)return false;
                    int index=Array.IndexOf(GolfClubs.All,(GolfClub)p.club);
                    p.club=(int)GolfClubs.All[(index+(input.value>0?1:-1)+GolfClubs.All.Length)%GolfClubs.All.Length];
                    State.revision++;return true;
                case "swing":
                    if(input.eventID<=lastEvent[seat])return false;
                    // The phone says which club and line it swung on, so a club or aim change still on its way can't change the shot.
                    if(input.shotClub>=0) {
                        if(Array.IndexOf(GolfClubs.All,(GolfClub)input.shotClub)<0||!NetworkInput.Finite(input.heading))return false;
                        p.club=input.shotClub;p.heading=(input.heading%360+360)%360;
                    }
                    lastEvent[seat]=input.eventID;
                    // (JsonUtility writes an empty impact for an input that has none: only a phone's swing names its club)
                    var impact=input.shotClub>=0&&input.impact!=null?input.impact.Clamped():new NetworkImpact {power=NetworkMath.Clamp(input.power,0,1),
                        startLine=NetworkMath.Clamp(input.aim,-1,1)*8,curve=NetworkMath.Clamp(input.facing,-1,1)*10};
                    Play(p,impact);return true;
                default:return false;
            }
        }
        void Play(NetworkGolfer p,NetworkImpact impact) {
            var hole=course.Holes[State.hole];var origin=new CoursePoint(p.x,p.d);var club=(GolfClub)p.club;
            // As single player strikes it: CourseShot takes the lie's toll itself (passing it in too took it twice).
            // (the balloons, carts and gulls where this phone's picture has them as the ball leaves the club: the phones fly it from there)
            double moverPhase=hole.Movers!=null?hole.Movers.PhaseAtLaunch=State.time+StrikeLead:0;
            var shot=new CourseShot(club,impact.ToImpact(),p.heading,origin,hole,1,new Wind(State.windSpeed,State.windDirection));
            swingsOnHole++;p.swings++;
            if(p.strokes==0&&!State.playoff) p.teePin=shot.IsHoled?0:shot.Rest.DistanceTo(hole.Pin)+(shot.PenaltyStrokes>0?1000:0);
            p.strokes+=1+shot.PenaltyStrokes;State.shotID++;
            int samples=(int)Math.Ceiling(shot.Duration/.05)+1;
            // Bound data below GameKit/bridge packet size. Long paths are sampled more sparsely.
            samples=Math.Max(2,Math.Min(360,samples));var path=new NetworkVector[samples];
            for(int i=0;i<samples;i++){var v=shot.WorldAt(shot.Duration*i/(samples-1),hole.Ground ?? (_=>0));path[i]=new((float)v.x,(float)v.y,(float)v.d);}
            State.shot=new NetworkGolfShot {id=State.shotID,seat=p.seat,hole=State.hole,club=p.club,strokes=p.strokes,penalty=shot.PenaltyStrokes,start=State.time,duration=shot.Duration,
                burned=shot.Burned,burnTime=shot.BurnTime,burnHeight=shot.BurnHeight,burnHazard=shot.BurnHazard,environmentUtc=GolfArcade.EnvironmentArt.DreamEnvironment.Utc+StrikeLead,
                carry=shot.Carry,roll=shot.Roll,apex=shot.Apex,restX=shot.Rest.X,restD=shot.Rest.D,nextX=shot.NextPosition.X,nextD=shot.NextPosition.D,holed=shot.IsHoled,lie=shot.Lie.ToString(),path=path,
                originX=origin.X,originD=origin.D,heading=p.heading,impact=impact,moverPhase=moverPhase,
                shown=StrikeLead+shot.Duration+(shot.Lie==CourseLie.Water?SplashSeconds:0)};
            if(State.together) {
                int i=Array.IndexOf(State.golfers,p);State.shots[i]=State.shot;p.shot=State.shot.id;p.play="flight";
                State.revision++;Shot?.Invoke(State.shot);return;
            }
            State.phase="flight";State.load=0;State.look=0;State.revision++;Shot?.Invoke(State.shot);
        }
        public void Step(double elapsed) {
            if(State.paused||State.complete)return;State.time+=Math.Max(0,Math.Min(.1,elapsed));
            if(State.phase=="loading") {
                bool screenBuilt=!castScreen||hostReady==State.hole;
                if(screenBuilt&&State.golfers.All(g=>g.Out||g.ready==State.hole||away.Contains(g.seat)||bots.ContainsKey(g.seat))||State.time-holeShownAt>=HoleLoadTimeout) {
                    if(intros){State.introFull=fullIntro?.Invoke(State.hole)??false;BeginIntro();} else Go();
                    State.turnAt=State.time;State.revision++;
                }
                return;
            }
            if(State.phase=="intro") { if(State.time>=State.presentationUntil) {Go();State.turnAt=State.time;State.revision++;} return; }
            if(State.phase=="holeDone"||State.phase=="cut") { if(State.time>=State.resultUntil) BeginHole(State.hole+1); return; }
            if(State.together) { StepTogether(); return; }
            if(State.phase=="flight" && State.time>=State.shot.start+Math.Max(State.shot.duration,State.shot.shown)) {
                // (nobody's phone says a bot's result is done: it runs single player's own length)
                double wait=bots.ContainsKey(State.shot.seat)?ResultSeconds+(State.shot.holed?HoledExtraSeconds:0):State.shot.holed?HoledFallbackSeconds:ResultFallbackSeconds;
                State.phase="result";State.resultUntil=State.time+wait;State.revision++;
            } else if(State.phase=="result" && State.time>=State.resultUntil) {
                var p=State.golfers.First(g=>g.seat==State.shot.seat);p.x=State.shot.nextX;p.d=State.shot.nextD;
                if(State.playoff)FinishPlayoffGolfer(p,State.shot);
                else if(State.shot.holed||p.strokes>=course.Holes[State.hole].Par+5)FinishGolfer(p);
                NextTurn();
            } else if(State.phase=="aim"&&bots.ContainsKey(State.turn)) {
                if(State.time-State.turnAt>=BotThinkSeconds) BotSwing(State.golfers.First(g=>g.seat==State.turn));
                else foreach(var g in State.golfers) if(g.seat==State.turn) { PrepareSwing(g,TrialsPerStep);break; }   // (its trial shots, a few a Step, while it stands over the ball)
            } else if(State.phase=="aim"&&!sharedPhone&&(State.time-State.turnAt>=TurnLimitSeconds||(away.Contains(State.turn)&&State.time-State.turnAt>=AwayTurnPassSeconds))) {
                var p=State.golfers.First(g=>g.seat==State.turn);p.strokes++;
                if(State.playoff){p.pd=1e6;p.holed=true;}   // (a playoff shot never taken forfeits it)
                else if(p.strokes>=course.Holes[State.hole].Par+5)FinishGolfer(p);
                NextTurn();
            }
        }
        /// A bot's swing: the shot lined up as single player lines it up, the power that brings a pure strike to rest nearest its target
        /// (tried on the real shot engine, coarse then fine), then the bot's own error on the power, the start line and the curve.
        void BotSwing(NetworkGolfer p)=>AutoSwing(p,bots[p.seat],lineUp:true);
        /// `skill` 0 (wild) to 1 (pure); `lineUp`: the shot set up afresh (a bot), else the golfer's own line and club (a shot clock run out).
        void AutoSwing(NetworkGolfer p,double skill,bool lineUp) {
            var hole=course.Holes[State.hole];if(lineUp)LineUp(p,hole);
            var at=new CoursePoint(p.x,p.d);bool putting=hole.LieAt(at).IsPuttingSurface();
            // (the trials: those tried ahead while the golfer stood over the ball, PrepareSwing, and now whatever is left of them)
            var search=PrepareSwings?SearchFor(p,hole):NewSearch(p,hole);
            LastSwingTrials=Try(p,hole,search,SearchTrials);searches.Remove(p.seat);
            double best=search.best;
            double error=1-skill;
            double Gauss(){double u=1-random.NextDouble(),v=random.NextDouble();return Math.Sqrt(-2*Math.Log(u))*Math.Cos(2*Math.PI*v);}
            var impact=new NetworkImpact {
                power=Math.Max(.02,Math.Min(1,best*(1+Gauss()*(putting?.12:.07)*error))),
                startLine=putting?Gauss()*1.5*error:Gauss()*3.5*error,
                curve=putting?0:Gauss()*4*error};
            Play(p,impact.Clamped());
        }
        // ----- A swing's trial shots, off its own frame (12-04) -----

        /// A bot's swing (and a shot played for a golfer whose clock ran out) tries 22 shots on the real shot engine to find its power:
        /// 13 across the range, then 9 round the best so far. They all ran in the frame of the swing. Now they are tried a few a Step
        /// (TrialsPerStep, the round's whole budget) while the golfer stands over the ball, the same trials in the same order, so the
        /// swing picks the same power at the same moment with the same draws; any not tried by then, or tried for a spot, line, club,
        /// wind, rules or movers' clock that has since changed, are tried in the swing's frame as before.
        public const int TrialsPerStep=3;
        const int SearchTrials=22;
        /// Off (tests): every trial in the swing's own frame, as it was.
        public static bool PrepareSwings=true;
        /// A person's shot is only tried ahead in the last of their shot clock (they may still turn their line or change club).
        public const double ClockPrepareSeconds=1.5;
        /// Trial shots the last swing still had to run in its own frame (0: all tried ahead), and all the trials run (tests).
        public int LastSwingTrials {get;private set;}
        public int TrialsRun {get;private set;}
        sealed class PowerSearch {
            public double x,d,heading,windSpeed,windDirection,phase;public int club,hole;public bool playoff;public object rules,movers;
            public int done;public double best=1,bestMiss=double.MaxValue;
        }
        readonly Dictionary<int,PowerSearch> searches=new();
        PowerSearch NewSearch(NetworkGolfer p,Hole hole)=>new() {x=p.x,d=p.d,heading=p.heading,club=p.club,hole=State.hole,playoff=State.playoff,
            windSpeed=State.windSpeed,windDirection=State.windDirection,phase=hole.Movers!=null?hole.Movers.PhaseAtLaunch:0,rules=hole.Rules,movers=hole.Movers};
        bool Matches(PowerSearch s,NetworkGolfer p,Hole hole)=>s.x==p.x&&s.d==p.d&&s.heading==p.heading&&s.club==p.club&&s.hole==State.hole&&s.playoff==State.playoff
            &&s.windSpeed==State.windSpeed&&s.windDirection==State.windDirection&&s.phase==(hole.Movers!=null?hole.Movers.PhaseAtLaunch:0)
            &&ReferenceEquals(s.rules,hole.Rules)&&ReferenceEquals(s.movers,hole.Movers);
        /// The search for this golfer's shot as it stands now (begun again when anything it was tried for has changed).
        PowerSearch SearchFor(NetworkGolfer p,Hole hole) {
            if(searches.TryGetValue(p.seat,out var s)&&Matches(s,p,hole))return s;
            return searches[p.seat]=NewSearch(p,hole);
        }
        /// Up to `budget` more of a search's trials, in the swing's own order. Returns how many it ran.
        int Try(NetworkGolfer p,Hole hole,PowerSearch s,int budget) {
            if(s.done>=SearchTrials||budget<=0)return 0;
            var at=new CoursePoint(p.x,p.d);bool putting=hole.LieAt(at).IsPuttingSurface();
            var target=State.playoff||putting?hole.Pin:hole.RecommendedTarget(at);
            var club=(GolfClub)p.club;var wind=new Wind(State.windSpeed,State.windDirection);int ran=0;
            while(s.done<SearchTrials&&ran<budget) {
                int i=s.done;double power=i<=12?.04+.96*i/12:Math.Max(.02,Math.Min(1,s.best+(i-17)*.02));
                var shot=new CourseShot(club,new NetworkImpact {power=power}.ToImpact(),p.heading,at,hole,1,wind);
                double m=shot.IsHoled?0:shot.Rest.DistanceTo(target)+(shot.PenaltyStrokes>0?1000:0);
                if(m<s.bestMiss){s.bestMiss=m;s.best=power;}
                s.done++;ran++;TrialsRun++;
            }
            return ran;
        }
        /// A few of a coming swing's trials now. Returns how many it ran.
        int PrepareSwing(NetworkGolfer p,int budget) {
            if(!PrepareSwings||budget<=0)return 0;
            var hole=course.Holes[State.hole];return Try(p,hole,SearchFor(p,hole),budget);
        }
        /// Playing together: the swings coming up (bots at their pace, a person's as their clock runs out), the soonest due first.
        void PrepareTogether(Hole hole) {
            for(int budget=TrialsPerStep;PrepareSwings&&budget>0;) {
                NetworkGolfer next=null;double soonest=double.MaxValue;
                foreach(var g in State.golfers) {
                    if(g.Out||g.play!="aim")continue;
                    bool bot=bots.ContainsKey(g.seat);
                    double due=g.aimAt+(bot?(botPace.TryGetValue(g.seat,out var pace)?pace:BotThinkSeconds):ShotClockSeconds);
                    if(due>=soonest||(!bot&&due-State.time>ClockPrepareSeconds))continue;
                    if(searches.TryGetValue(g.seat,out var s)&&s.done>=SearchTrials&&Matches(s,g,hole))continue;
                    next=g;soonest=due;
                }
                if(next==null)break;
                int ran=PrepareSwing(next,budget);if(ran<=0)break;budget-=ran;
            }
        }

        // ----- Playing together (12-02) -----

        void StartClock(NetworkGolfer g) {
            g.aimAt=State.time;
            if(bots.ContainsKey(g.seat)) botPace[g.seat]=BotPaceMin+random.NextDouble()*(BotPaceMax-BotPaceMin);
        }
        /// Seconds left on a golfer's shot clock (playing together).
        public double ShotClockLeft(NetworkGolfer g)=>Math.Max(0,ShotClockSeconds-(State.time-g.aimAt));
        /// Every golfer's own hole at once: their swing (bots at their own pace, anyone at the clock), their flight and result, and the
        /// next shot or holed out; the hole is over when everyone is done.
        void StepTogether() {
            if(State.phase!="play")return;
            var hole=course.Holes[State.hole];
            for(int i=0;i<State.golfers.Length;i++) {
                var g=State.golfers[i];if(g.Out||g.play=="done")continue;
                var shot=State.shots[i];
                if(g.play=="flight"&&State.time>=shot.start+Math.Max(shot.duration,shot.shown)) {
                    // (nobody's phone says a bot's result is done: it runs single player's own length)
                    double wait=bots.ContainsKey(g.seat)?ResultSeconds+(shot.holed?HoledExtraSeconds:0):shot.holed?HoledFallbackSeconds:ResultFallbackSeconds;
                    g.play="result";g.until=State.time+wait;State.revision++;
                } else if(g.play=="result"&&State.time>=g.until) {
                    g.x=shot.nextX;g.d=shot.nextD;
                    if(State.playoff){FinishPlayoffGolfer(g,shot);g.play="done";}
                    else if(shot.holed||g.strokes>=hole.Par+5){FinishGolfer(g);g.play="done";}
                    else {LineUp(g,hole);g.play="aim";StartClock(g);}
                    State.revision++;
                } else if(g.play=="aim") {
                    if(bots.ContainsKey(g.seat)) { if(State.time-g.aimAt>=(botPace.TryGetValue(g.seat,out var pace)?pace:BotThinkSeconds)) BotSwing(g); }
                    else if(State.time-g.aimAt>=ShotClockSeconds) AutoSwing(g,TimedOutSkill,lineUp:false);
                }
            }
            PrepareTogether(hole);
            if(State.golfers.All(g=>g.Out||g.play=="done")) {
                State.shot=null;State.revision++;
                if(State.playoff){ResolvePlayoff();return;}
                if(State.hole==LastHole){EndRound();return;}
                if(State.elimination){Cut();return;}
                State.phase="holeDone";State.resultUntil=State.time+HoleCardSeconds;
            }
        }
        /// Spots for `count` golfers on the tee mound (inside the tee's own lie, CourseLie.Tee), in two rows across the line off the tee,
        /// two yards apart: room for everyone's swing.
        public static CoursePoint[] TeeSpots(Hole hole,int count) {
            var tee=hole.Tee;double h=tee.HeadingTo(hole.RecommendedTarget(tee))*Math.PI/180;
            double fx=Math.Sin(h),fd=Math.Cos(h),rx=Math.Cos(h),rd=-Math.Sin(h);
            var spots=new List<CoursePoint>();
            foreach(double row in new[]{1.0,-1.5}) foreach(double side in new[]{-1.0,1.0,-3.0,3.0}) spots.Add(new CoursePoint(tee.X+rx*side+fx*row,tee.D+rd*side+fd*row));
            // (more golfers than spots: a third row, behind)
            for(int i=0;spots.Count<count;i++) spots.Add(new CoursePoint(tee.X+rx*(-3+2*(i%4))-fx*3.2,tee.D+rd*(-3+2*(i%4))-fd*3.2));
            return spots.Take(count).ToArray();
        }

        /// The shot set up as single player sets it up: along the hole to its next landing (the cup on the green), with the shortest
        /// club in the bag that gets there from this lie. (The player's phone then adds the climb to a raised green, which needs the
        /// course's ground, and says so with "golfClub".)
        public static void LineUp(NetworkGolfer p,Hole hole) {
            var at=new CoursePoint(p.x,p.d);var lie=hole.LieAt(at);bool putting=lie.IsPuttingSurface();
            var target=putting?hole.Pin:hole.RecommendedTarget(at);
            p.heading=(at.HeadingTo(target)%360+360)%360;
            p.club=(int)(putting?GolfClub.Putter:GolfClubs.ForDistance(at.DistanceTo(target),c=>lie.PowerFactor(c)*hole.Rules.CarryFactor(c)));
        }
        /// Before the next stroke: the weather may turn and the wind gust, as a single player's round has them.
        void ShotEvents() {
            if(!events.Any||swingsOnHole==0)return;
            var hole=course.Holes[State.hole];var weather=(Weather)State.weather;
            if(weatherTurns<2&&events.TurnBefore(State.hole,swingsOnHole,weather) is Weather turned) {
                weatherTurns++;weather=turned;State.weather=(int)turned;hole.Rules=events.RulesFor(turned, Weathers.SkyOf(hole));
                holeWind=events.WindFor(State.hole,holeWind,turned);State.windSpeed=holeWind.SpeedMPH;State.windDirection=holeWind.DirectionDegrees;
            }
            if(events.GustBefore(State.hole,State.golfers.First(g=>g.seat==State.turn).swings,holeWind,weather) is Wind gust) {State.windSpeed=gust.SpeedMPH;State.windDirection=gust.DirectionDegrees;}
        }
        void FinishGolfer(NetworkGolfer p) {p.holed=true;p.card[State.hole]=p.strokes;p.total=p.card.Sum();}
        void NextTurn() {
            var eligible=State.golfers.Where(g=>!g.Out&&!g.holed).ToArray();State.shot=null;State.revision++;
            if(eligible.Length==0) {
                if(State.playoff){ResolvePlayoff();return;}
                if(State.hole==LastHole){EndRound();return;}
                if(State.elimination){Cut();return;}
                State.phase="holeDone";State.resultUntil=State.time+HoleCardSeconds;return;
            }
            // Everyone tees off before anyone's second shot. Rotate tee order by hole.
            int order=State.golfers.Max(g=>g.seat)<4?4:NetworkLimits.MaxPlayers;
            var unplayed=eligible.Where(g=>g.strokes==0).OrderBy(g=>(g.seat-State.hole%order+order)%order).ToArray();
            State.turn=(unplayed.Length>0?unplayed[0]:eligible.OrderByDescending(g=>new CoursePoint(g.x,g.d).DistanceTo(course.Holes[State.hole].Pin)).ThenBy(g=>g.seat).First()).seat;
            State.windSpeed=holeWind.SpeedMPH;State.windDirection=holeWind.DirectionDegrees;
            if(!State.playoff)ShotEvents();   // (the playoff's weather and wind hold still: every golfer hits into the same conditions)
            LineUp(eligible.First(p=>p.seat==State.turn),course.Holes[State.hole]);
            State.phase="aim";State.turnAt=State.time;State.look=0;State.load=0;
        }
        public void Drop(int seat) {
            var p=State.golfers.FirstOrDefault(g=>g.seat==seat);if(p==null||p.dnf)return;bool wasCut=p.cut>=0;p.dnf=true;State.revision++;
            if(wasCut)return;   // (a cut golfer leaving changes nothing: they were watching)
            var stillIn=State.golfers.Where(g=>!g.Out).ToArray();
            // elimination: the last golfer standing wins it (a final whose rival left, or a field emptied by leavers)
            if(State.elimination&&stillIn.Length==1&&!castScreen){State.winner=stillIn[0].seat;Complete("complete");return;}
            if(State.golfers.Count(g=>!g.dnf)<minGolfers||stillIn.Length==0){Complete("interrupted");return;}
            if(State.together){p.play="done";return;}   // (StepTogether moves the hole on once everyone left is done)
            if(State.phase=="aim"&&State.turn==seat)NextTurn();
        }
        /// The round's last hole (elimination: its `holes`th, the final).
        public int LastHole=>(State.holes>0?Math.Min(State.holes,course.Holes.Length):course.Holes.Length)-1;
        /// How long the cut is announced before the next hole loads (every phone shows who went and who goes on).
        public const double CutSeconds=7;
        /// Elimination: a hole (not the last) is done; the bottom of the field goes (EliminationRules.Rank, .Keep) and watches.
        void Cut() {
            var live=State.golfers.Where(g=>!g.Out).ToArray();
            int keep=EliminationRules.Keep(State.golfers.Length,LastHole+1,State.hole);
            var order=EliminationRules.Rank(live,State.hole,State.eventSeed);
            var cut=order.Skip(Math.Max(1,keep)).ToArray();
            foreach(var g in cut){g.cut=State.hole;g.play="done";g.holed=true;}
            State.cutSeats=cut.Select(g=>g.seat).ToArray();
            State.phase="cut";State.resultUntil=State.time+CutSeconds;State.revision++;
        }
        /// The last hole is done: the lowest card wins, a tie for it goes to the playoff.
        void EndRound() {
            var live=State.golfers.Where(g=>!g.Out).ToArray();
            if(live.Length==0){State.winner=-1;Complete("complete");return;}
            // elimination: the final is this hole alone (everyone left in started it level)
            int Score(NetworkGolfer g)=>State.elimination?g.card[State.hole]:g.total;
            int best=live.Min(Score);var leaders=live.Where(g=>Score(g)==best).ToArray();
            if(leaders.Length>1&&PlayoffOnTie){BeginPlayoff(leaders);return;}
            State.winner=leaders.Length==1?leaders[0].seat:-1;Complete("complete");
        }
        /// One random drop on the last hole, the same spot for every tied golfer; everyone else is done. Strokes keep counting (the
        /// phones tell a turn from the last by them) but the card is never touched.
        void BeginPlayoff(NetworkGolfer[] tied) {
            State.playoff=true;State.playoffRound++;
            var drop=PlayoffDrop(course.Holes[State.hole]);
            foreach(var g in State.golfers) {
                bool in_=tied.Contains(g);g.pd=-1;g.holed=!in_;
                if(in_){g.x=drop.X;g.d=drop.D;}
                if(State.together){g.play=in_&&!g.Out?"aim":"done";if(g.play=="aim"){LineUp(g,course.Holes[State.hole]);StartClock(g);}}
            }
            if(State.together){State.phase="play";State.revision++;return;}
            NextTurn();
        }
        /// Closest to the cup wins; a hole-out is distance 0 and a ball with a penalty (water, lava) loses to any without.
        void FinishPlayoffGolfer(NetworkGolfer p,NetworkGolfShot shot) {
            p.holed=true;
            p.pd=shot.holed?0:new CoursePoint(p.x,p.d).DistanceTo(course.Holes[State.hole].Pin)+(shot.penalty>0?1000:0);
        }
        void ResolvePlayoff() {
            var contenders=State.golfers.Where(g=>!g.Out&&g.pd>=0).ToArray();
            if(contenders.Length==0){State.winner=-1;Complete("complete");return;}
            double best=contenders.Min(g=>g.pd);var closest=contenders.Where(g=>g.pd-best<=PlayoffLevel).ToArray();
            if(closest.Length>1){
                if(State.playoffRound<PlayoffMaxRounds){BeginPlayoff(closest);return;}
                State.winner=-1;Complete("complete");return;
            }
            State.winner=closest[0].seat;Complete("complete");
        }
        /// A random spot on dry fairway or rough, PlayoffMinYards–PlayoffMaxYards from the cup.
        CoursePoint PlayoffDrop(Hole hole) {
            var pin=hole.Pin;
            for(int i=0;i<60;i++) {
                double r=PlayoffMinYards+random.NextDouble()*(PlayoffMaxYards-PlayoffMinYards),a=random.NextDouble()*Math.PI*2;
                var p=new CoursePoint(pin.X+Math.Sin(a)*r,pin.D+Math.Cos(a)*r);
                var lie=hole.LieAt(p);
                if(lie==CourseLie.Fairway||(i>=30&&lie==CourseLie.Rough))return p;
            }
            // nowhere found at random: back along the hole's centre line
            double left=60;
            for(int i=hole.Centerline.Length-1;i>0;i--) {
                var a=hole.Centerline[i];var b=hole.Centerline[i-1];double seg=a.DistanceTo(b);
                if(seg>=left&&seg>0){double t=left/seg;return new CoursePoint(a.X+(b.X-a.X)*t,a.D+(b.D-a.D)*t);}
                left-=seg;
            }
            return hole.Tee;
        }
        void Complete(string reason){if(State.complete)return;State.complete=true;State.phase=reason;State.revision++;Result?.Invoke(reason);}
    }
    /// Elimination golf's rules (12-04), shared by the host's round and the tests.
    public static class EliminationRules {
        /// Holes in an elimination round; the last is the 1v1 final.
        public const int Holes=5;
        /// How many golfers go on after hole `hole` (0-based) of a `holes`-hole round that `players` started: the field comes down to two
        /// for the last hole, the cuts as even as they go and the bigger ones first (8 over 5 holes: 6, 4, 3, 2, then the final).
        public static int Keep(int players,int holes,int hole) {
            if(players<=2||holes<2) return players;
            int cutHoles=holes-1;if(hole>=cutHoles) return 2;
            int cuts=players-2,per=cuts/cutHoles,extra=cuts%cutHoles,left=players;
            for(int h=0;h<=hole;h++) left-=per+(h<extra?1:0);
            return Math.Max(2,left);
        }
        /// Best first: the lowest total over the holes played, then this hole's score, then the tee shot that finished nearer the cup
        /// (the tie-break), then a draw dealt from the round's seed (never the seat order).
        public static NetworkGolfer[] Rank(IEnumerable<NetworkGolfer> golfers,int hole,int seed)=>golfers
            .OrderBy(g=>g.card.Take(hole+1).Sum())
            .ThenBy(g=>hole<g.card.Length?g.card[hole]:0)
            .ThenBy(g=>g.teePin<0?double.MaxValue:g.teePin)
            .ThenBy(g=>(g.seat*7919+seed*31+hole*131)&0x7fffffff)
            .ToArray();
    }
}
