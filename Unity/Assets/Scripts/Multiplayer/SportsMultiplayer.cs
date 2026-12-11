using System;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using GolfArcade.Game;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.Multiplayer {
    /// Apple transports remain native. This component runs/replicates the sport on Unity's main thread.
    [DefaultExecutionOrder(-950)]
    public sealed class SportsMultiplayer : MonoBehaviour {
        public static SportsMultiplayer Instance {get;private set;}
        public static bool Active=>Instance && Instance.Configuration!=null;
        public NetworkConfiguration Configuration {get;private set;}
        public bool IsHost=>Configuration?.hostID==Configuration?.localID;
        /// VERSUS tennis (TennisGame.Versus): each phone plays its own player with single player's game, and the phones talk to each other
        /// ("peer" packets) instead of a host running separate rules. Off only for the old host-rules tests.
        public static bool TennisVersusEnabled=true;
        public bool TennisVersus=>Configuration?.sport=="tennis"&&versusMatch;
        /// Bowling (BowlingGame.Network): like versus, every phone runs the whole game and only the balls travel ("peer").
        public bool Bowling=>Configuration?.sport=="bowling";
        /// Baseball (BaseballGame.Network): the same, every phone runs the game and only the pitches and swings travel ("peer").
        public bool Baseball=>Configuration?.sport=="baseball";
        bool versusMatch;
        /// A player has paused (their phone's pause or a dropped link): versus play holds on both phones until they are back.
        public bool Suspended=>suspended.Count>0;
        /// A suspended phone (by id) that `counts` (doubles with more than two phones: one whose teammate is not playing for it).
        public bool SuspendedAny(Func<string,bool> counts){foreach(var id in suspended)if(counts(id))return true;return false;}
        /// Seconds since the other phone was last heard (versus).
        public double PeerSilence=>Clock-lastPeer;
        double lastPeer;
        public int LocalSeat => Configuration==null ? -1 : GolfState!=null && Configuration.Controls(Configuration.localID,GolfState.turn) ? GolfState.turn : Configuration.Seat(Configuration.localID);
        public bool Running {get;private set;}
        public NetworkTennisState TennisState {get;private set;}
        public NetworkGolfState GolfState {get;private set;}
        public NetworkGolfShot GolfShot {get;private set;}
        /// Playing golf together: each golfer's latest shot with its path, by seat (the update carries them without).
        public readonly System.Collections.Generic.Dictionary<int,NetworkGolfShot> GolfShots=new();
        void KeepShot(NetworkGolfShot shot){ if(shot==null)return; if(GolfShot==null||shot.id>GolfShot.id)GolfShot=shot; if(!GolfShots.TryGetValue(shot.seat,out var had)||shot.id>had.id)GolfShots[shot.seat]=shot; }
        public float LocalTarget {get;private set;}
        public string EmoteWindow {
            get {
                var s=TennisState; int seat=LocalSeat;
                if (!Running || seat < 0 || s == null || s.paused || s.complete) return "";
                var p=s.players[seat];
                if (s.phase=="intro" && !p.introEmoted) return "intro";
                return s.phase=="point" && s.winner==seat && p.emotePoint!=s.point ? "point" : "";
            }
        }
        NetworkTennisMatch tennis;NetworkGolfRound golf;
        long sentMark;
        TennisGame tennisView;GolfGame golfView;GolfArcade.Bowling.BowlingGame bowlingView;GolfArcade.Baseball.BaseballGame baseballView;
        string pendingResult; double resultDue;
        double scheduledStart = double.PositiveInfinity; bool startScheduled;
        public double SharedClock => Clock + (IsHost ? 0 : clockOffset);
        double clockOffset,lastSnapshot,nextSnapshot,lastMove,packetAt,nextStats,maxSnapshotGap;long eventID,lastTick=-1,lastRevision=-1;
        // IL2CPP shrinks a marshalled StringBuilder to the returned text length (one char on an empty poll).
        // A fixed blittable buffer preserves capacity across every poll and keeps UTF-8 packet boundaries.
        readonly byte[] inputBuffer=new byte[65536];
        readonly System.Collections.Generic.HashSet<string> suspended=new();
        static double Clock=>NativeClock();
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SportsNetworkPoll([Out] byte[] output,int capacity);
        [DllImport("__Internal")] static extern int SportsNetworkEmit(string json);
        [DllImport("__Internal",EntryPoint="SportsClock")] static extern double NativeClock();
#else
        public static Action<string> TestOutput;
        static int SportsNetworkPoll([Out] byte[] output,int capacity)=>0;
        static int SportsNetworkEmit(string json){TestOutput?.Invoke(json);return 1;}
        static double NativeClock()=>Time.realtimeSinceStartupAsDouble;
#endif
        public static void Configure(string json) {
            var c=JsonUtility.FromJson<NetworkConfiguration>(json);if(c==null||!c.Valid)throw new ArgumentException("Invalid multiplayer configuration.");
            if(!Instance){var go=new GameObject("SportsMultiplayer");DontDestroyOnLoad(go);Instance=go.AddComponent<SportsMultiplayer>();}
            // a match half set up must not stay Active (every frame would act on it): undo it, and the loader reports the error
            try{Instance.Initialize(c);}catch{Shutdown();throw;}
        }
        void Initialize(NetworkConfiguration c) {
            GolfArcade.EnvironmentArt.DreamEnvironment.StartSession(c.seed,c.environmentUtc);
            pendingResult=null; startScheduled=false; scheduledStart=double.PositiveInfinity;
            PresentationPolicy.Multiplayer=true; Configuration=c;Running=false;LocalTarget=0;lastSwing=lastStart=lastAbort=0;eventID=0;lastTick=lastRevision=-1;nextSnapshot=lastMove=0;nextStats=maxSnapshotGap=0;lastSnapshot=packetAt=Clock;clockOffset=0;suspended.Clear();EmitFailures=0;GolfShot=null;GolfShots.Clear();TennisState=null;GolfState=null;compactSnapshots=false;
            tennisView=FindFirstObjectByType<TennisGame>();golfView=FindFirstObjectByType<GolfGame>();bowlingView=FindFirstObjectByType<GolfArcade.Bowling.BowlingGame>();baseballView=FindFirstObjectByType<GolfArcade.Baseball.BaseballGame>();
            versusMatch=c.sport=="tennis"&&TennisVersusEnabled || c.sport=="bowling" || c.sport=="baseball"; lastPeer=Clock;
            if(c.sport=="bowling") {
                // every phone runs the whole game (turns, scoring); only the balls travel
                PresentationPolicy.Multiplayer=false; tennis=null; golf=null; TennisState=null; GolfState=null;
                bowlingView?.ConfigureNetwork(c);
                Time.timeScale=1; return;
            }
            if(c.sport=="baseball") {
                PresentationPolicy.Multiplayer=false; tennis=null; golf=null; TennisState=null; GolfState=null;
                baseballView?.ConfigureNetwork(c);
                Time.timeScale=1; return;
            }
            if(versusMatch) {
                // single player's presentation (its own cut, skippable), not the shared short one
                PresentationPolicy.Multiplayer=false; tennis=null; golf=null; TennisState=null; GolfState=null;
                tennisView?.ConfigureVersus(c);
                Time.timeScale=1; return;
            }
            if(IsHost) {
                if(c.sport=="tennis") {tennis=new(c.sets,c.games,c.participants.Where(p=>p.seat>=0).OrderBy(p=>p.seat).Select(p=>p.loadout?.emotes).ToArray(),intro:true,seed:c.seed,venue:c.venue=="volcano"?2:c.venue=="skyscraper"?1:0);TennisState=tennis.State;golf=null;tennis.Result=Result;compactSnapshots=NetworkTuning.CompactSnapshots&&NetworkTennisWire.SelfTest();}
                else {
                    // pass the phone: every golfer is on this phone, so no hole intros and turns just pass
                    // (bots are nobody's: a table of this phone's players and bots plays as passing the phone does)
                    bool shared=c.participants.Where(p=>p.seat>=0&&!p.bot).All(p=>c.Controls(c.localID,p.seat));
                    // (one person and bots, playing together: their own golfer on their own phone, as online; not a phone passed round)
                    if(c.together&&c.participants.Count(p=>p.seat>=0&&!p.bot)==1) shared=false;
                    golf=new(c.participants.Where(p=>p.seat>=0).Select(p=>p.seat).ToArray(),c.seed,intro:!shared,courseKey:c.venue,playing:golfView?golfView.PlayingCourse:null,waitForLoad:true,sharedPhone:shared,twists:!c.twistsOff,world:true,castScreen:c.HasCastScreen,together:c.together,elimination:c.mode==NetworkConfiguration.EliminationGolf);GolfState=golf.State;tennis=null;golf.Result=Result;golf.Shot=shot=>{KeepShot(shot);Send("golfShot",JsonUtility.ToJson(shot));};golf.SetBots(c.BotSeats,c.seed);
                    golf.SamePhone=seat=>{var phone=PhoneOf(c,seat);return c.participants.Where(p=>p.seat>=0&&PhoneOf(c,p.seat)==phone).Select(p=>p.seat).ToArray();};
                    if(golfView&&!shared) golf.ConfigureIntro(golfView.NetworkIntroFull,golfView.NetworkVenueSeconds,golfView.NetworkStartSeconds,
                        0,0,golfView.NetworkEmoteSeconds);}   // (no golfer introduction any more, 2026-10-19: the flyover goes straight to the address)
            } else {tennis=null;golf=null;TennisState=null;GolfState=null;}
            tennisView?.ConfigureNetwork(c);golfView?.ConfigureNetwork(c);
            Time.timeScale=1;
        }
        /// Phone casting: the screen phone (the host, no golfer of its own) has built the round's current hole.
        public void HostHoleReady(int hole) { if(IsHost) golf?.HostHoleReady(hole); }
        /// The phone a seat is played from: its player's own, or the host's for a pass-the-phone guest.
        static string PhoneOf(NetworkConfiguration c,int seat){var p=c.participants.FirstOrDefault(x=>x.seat==seat);return p==null?null:string.IsNullOrEmpty(p.controllerID)?p.id:p.controllerID;}
        void OnDestroy(){if(Instance==this)Instance=null;}
        void Update() {
            if(!Active)return;
            if(pendingResult!=null && SharedClock>=resultDue) { Send("result",pendingResult);pendingResult=null;Running=false; }
            for(int i=0;i<64;i++){int bytes=SportsNetworkPoll(inputBuffer,inputBuffer.Length);if(bytes<=0)break;if(bytes<=60000)Receive(Encoding.UTF8.GetString(inputBuffer,0,bytes));if(!Active)break;}
            // (12-04: one long frame here is not the other phone gone quiet: what it sent meanwhile is only now being read)
            if(Time.unscaledDeltaTime>.5f){double late=Time.unscaledDeltaTime;lastPeer=Math.Min(Clock,lastPeer+late);lastSnapshot=Math.Min(Clock,lastSnapshot+late);}
            if(startScheduled && !Running && SharedClock>=scheduledStart) {
                startScheduled=false; Running=true; Time.timeScale=1; lastSnapshot=Clock; maxSnapshotGap=0;   // the loading wait is not a gap in the host's updates
                if(versusMatch) tennisView?.BeginVersusIntro();
                else if(TennisState==null || TennisState.phase=="intro") tennisView?.BeginSharedPresentation();
                PresentationPolicy.Event("Venue","scheduledBegin",1,scheduledStart.ToString("F3"));
                SendSnapshot(true);
            }
            if(!Running)return;
            if(!IsHost)maxSnapshotGap=Math.Max(maxSnapshotGap,Clock-lastSnapshot);
            if(Clock>=nextStats){nextStats=Clock+10;ReportStats();}
            if(IsHost) {
                if(tennis!=null){tennis.State.paused=suspended.Count>0;tennis.Step(Time.unscaledDeltaTime);TennisState=tennis.State;}
                // an away golfer no longer holds everyone up: their turns pass (NetworkGolfRound.AwayTurnPassSeconds) until they are back
                // (11-28: a Local Play game someone paused holds the round, turns and all, until they are back)
                if(golf!=null){golf.State.paused=NativeSportsSession.PartyHold;golf.SetAway(NativeSportsSession.PartyHold?(System.Collections.Generic.IEnumerable<int>)Array.Empty<int>():suspended.SelectMany(Configuration.SeatsOn));golf.Step(Time.unscaledDeltaTime);GolfState=golf.State;}
                // (phone casting: the players' phones draw nothing, so golf goes slower to them, and at once when the round moves on)
                // (12-04: all golf now goes the same way, NetworkTuning.GolfSnapshotHz a second and at once when the round moves on
                // (GolfMark); it was the whole state 30 times a second, 9.5–11.6 KB with eight golfers. 30 only while a backswing is shown
                // by turns. The timed updates leave the golfers' shots out (GolfJson). Tennis stays at 30.)
                bool castGolf=golf!=null&&Configuration.HasCastScreen;
                long mark=golf!=null?GolfMark(golf.State):0;
                bool moved=golf!=null&&mark!=sentMark;
                if(Clock>=nextSnapshot||moved){
                    nextSnapshot=Clock+1.0/(golf==null?30:castGolf?NetworkTuning.CastSnapshotHz:!golf.State.together&&golf.State.load>.01f?30:NetworkTuning.GolfSnapshotHz);
                    SendSnapshot(false,slim:golf!=null&&(!moved||!golf.State.together));sentMark=mark;}
            }
        }
        public void Receive(string json) {
            if(!Active)return;
            NetworkPacket p;try{p=JsonUtility.FromJson<NetworkPacket>(json);}catch{return;}
            if(p==null||p.version!=NetworkPacket.Version||p.lobbyID!=Configuration.lobbyID||p.matchID!=Configuration.matchID)return;
            if(p.kind=="clock") {if(p.sender!=Configuration.localID)return;}
            // (this phone's own suspend/resume: a guest whose owner went quiet holds its game, MultiplayerService's owner watch)
            else if((p.kind=="suspend"||p.kind=="resumePeer")&&p.sender==Configuration.localID) {}
            else if(p.kind!="input"&&p.kind!="peer"&&p.sender!=Configuration.hostID)return;
            switch(p.kind) {
                case "run":
                    if(Running || startScheduled) break;
                    if(!double.TryParse(p.payload,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out scheduledStart) || double.IsNaN(scheduledStart) || double.IsInfinity(scheduledStart)) scheduledStart=SharedClock;
                    startScheduled=true; break;
                case "peer":
                    // (phone casting: the screen phone holds no seat but is the host, and bowls for a player who left)
                    if(p.sender==Configuration.localID||Configuration.Seat(p.sender)<0&&!(p.sender==Configuration.hostID&&Configuration.HasCastScreen))return;
                    lastPeer=Clock;if(Bowling)bowlingView?.ReceiveNetwork(p.payload);else if(Baseball)baseballView?.ReceiveNetwork(p.payload);else tennisView?.ReceiveVersus(p.payload);break;
                case "clock":if(double.TryParse(p.payload,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var offset))clockOffset=offset;break;
                case "input":
                    if(!IsHost||!Running)return;var seat=Configuration.Seat(p.sender);if(seat<0)return;
                    NetworkInput value;try{value=JsonUtility.FromJson<NetworkInput>(p.payload);}catch{return;}
                    if(value!=null && value.actorSeat>=0) {
                        if(!Configuration.Controls(p.sender,value.actorSeat))return;
                        seat=value.actorSeat;
                    }
                    ApplyInput(seat,value);break;
                case "snapshot":
                    if(IsHost||p.sender!=Configuration.hostID)return;
                    if(Configuration.sport=="tennis") {
                        var s=NetworkTennisWire.Read(p.payload);if(s==null||s.tick<lastTick)return;lastTick=s.tick;TennisState=s;if(s.complete)Running=false;
                    } else {
                        var s=JsonUtility.FromJson<NetworkGolfState>(p.payload);if(s==null||s.revision<lastRevision)return;lastRevision=s.revision;
                        // (the timed updates come without the golfers' shots: each golfer's latest as this phone already has it)
                        if(s.golfers!=null&&(s.shots==null||s.shots.Length!=s.golfers.Length))FillShots(s,GolfState,GolfShots);
                        if(s.shot?.path!=null&&s.shot.path.Length>1)KeepShot(s.shot);GolfState=s;if(s.complete)Running=false;
                    }
                    lastSnapshot=Clock;packetAt=p.sentAt;break;
                case "golfShot":
                    if(p.sender!=Configuration.hostID)return;KeepShot(JsonUtility.FromJson<NetworkGolfShot>(p.payload));break;
                case "suspend":suspended.Add(p.payload);if(TennisState!=null)TennisState.paused=true;if(GolfState!=null)GolfState.paused=true;break;
                case "resumePeer":suspended.Remove(p.payload);break;
                case "drop":suspended.Remove(p.payload);if(Bowling){bowlingView?.NetworkDrop(Configuration.Seat(p.payload));break;}if(Baseball){baseballView?.NetworkDrop(Configuration.Seat(p.payload));break;}if(IsHost){tennis?.Drop(Configuration.Seat(p.payload));foreach(var s in Configuration.SeatsOn(p.payload))golf?.Drop(s);SendSnapshot(true);}break;
                case "snapshotRequest":if(IsHost)SendSnapshot(true);break;
                case "result":Running=false;break;
                case "stop":Shutdown();break;
            }
        }
        void ApplyInput(int seat,NetworkInput input) {
            if(input==null||!input.Valid)return;
            if(tennis!=null)tennis.Input(seat,input,Clock);
            if(golf!=null)golf.Input(seat,input,Clock);
        }
        public void Submit(NetworkInput input,bool reliable=true) {
            if(!Running||LocalSeat<0||input==null||!input.Valid)return;
            int actor=input.actorSeat>=0?input.actorSeat:LocalSeat;
            if(!Configuration.Controls(Configuration.localID,actor))return;
            input.actorSeat=actor;
            if(Configuration.sport=="tennis") {if(TennisState==null)return;input.point=TennisState.point;input.contact=TennisState.contact;}
            if(Configuration.sport=="tennis"&&LocalSeat==1) {
                input.target=-input.target;input.aim=-input.aim;
                if(input.action=="aim"||input.action=="nudge")input.value=-input.value;
            }
            if(input.action=="move")LocalTarget=input.target;
            input.time=Clock+(IsHost?0:clockOffset);if(input.eventID==0)input.eventID=++eventID;
            if(IsHost){ApplyInput(actor,input);return;}
            Send("input",JsonUtility.ToJson(input),reliable);
        }
        public static bool Command(NativeSportsSession.Message m) {
            if(!Active)return false;
            // Golf's aim and club belong to the phone with the player up, as in single player; it tells the host (GolfGame.Network).
            if(Instance.Configuration.sport=="golf" && (m.action=="aim" || m.action=="club")) return false;
            // Versus tennis and bowling: every control is single player's (NativeSportsSession's own handling); only pause is the lobby's.
            if(Instance.TennisVersus || Instance.Bowling || Instance.Baseball) {
                if(m.action=="pause") {Instance.Send("availability","false");return true;}
                if(m.action=="resume") {Instance.Send("availability","true");Time.timeScale=1;return true;}
                return false;
            }
            switch(m.action) {
                case "start":case "end":return false;
                case "pause":Instance.Send("availability","false");return true;
                case "resume":Instance.Send("availability","true");Time.timeScale=1;return true;
                case "touch":case "motion":case "recalibrate":case "latency":case "sharedLatency":case "golfAimDirection":case "golfLook":
                case "golfStartSwing":case "golfReleaseSwing":case "golfCancelSwing":case "golfLoad":return false;
                // golf's taps on (skip the intro or the replay, finish the result): single player's, and the round follows (GolfGame.Network)
                case "presentationSkip":case "golfContinue":return Instance.Configuration.sport!="golf";
                case "toss":
                    Instance.Submit(new NetworkInput {action="toss",age=Instance.tennisView?.TossSeenAgo??0});return true;
                // golf together: holed out, ◀ ▶ picks whom to watch (GolfGame.Together.cs)
                case "golfSpectate":Instance.golfView?.Spectate(m.value<0?-1:1);return true;
                case "golfEmote":
                    // during a hole's intro the golfer up's emote button picks their intro emote (GolfGame.ChooseIntroEmote)
                    if(Instance.GolfState?.phase=="intro"){Instance.golfView?.ChooseIntroEmote((int)m.value);return true;}
                    Instance.Submit(new NetworkInput {action="emote",value=m.value,actorSeat=(int)m.value2});return true;
                case "emote":
                    Instance.Submit(new NetworkInput {action="emote",value=m.value});return true;
                case "serveAim":case "nudge":case "aim":case "rallyAim":case "club":
                    Instance.Submit(new NetworkInput {action=m.action=="rallyAim"?"aim":m.action,value=m.value,value2=m.value2,
                        actorSeat=Instance.GolfState?.turn ?? -1});return true;
                case "sound":case "haptics":case "display":case "flash":return false;
                default:return true; // Solo tutorials, campaign cheats and resets cannot change a network match.
            }
        }
        public static void Sample(in NativeSportsSession.Sample s,bool touch) {
            if(!Active||Instance.LocalSeat<0||!s.valid||Instance.TennisVersus||Instance.Bowling||Instance.Baseball)return;
            var self=Instance;
            float aim=touch&&self.TennisState!=null?self.TennisState.players[self.LocalSeat].aim*(self.LocalSeat==1?-1:1):s.aim;
            if(self.Configuration.sport=="tennis"&&Clock-self.lastMove>=1.0/30) {
                self.lastMove=Clock;self.Submit(new NetworkInput {action="move",target=s.target,aim=aim},false);
            }
            if(s.swingStart>self.lastStart){self.lastStart=s.swingStart;self.Submit(new NetworkInput {action="beginSwing",power=s.power,age=NetworkTuning.OnsetAge(self.ScreenDelay)});self.tennisView?.PredictNetworkSwing(s.power);}
            if(s.swing>self.lastSwing) {self.lastSwing=s.swing;self.Submit(new NetworkInput {action="swing",power=s.power,aim=aim,handSide=s.handSide,lift=s.lift,facing=s.strokeFacing,age=NetworkTuning.SwingAge(Clock-s.time,self.ScreenDelay),actorSeat=self.GolfState?.turn ?? -1});self.tennisView?.PredictNetworkSwing(s.power);}
            if(s.swingAbort>self.lastAbort){self.lastAbort=s.swingAbort;self.Submit(new NetworkInput {action="abortSwing"});}
        }
        int lastSwing,lastStart,lastAbort;
        /// Seconds this player's TV shows the game late (measured, then refined by play). Swings are credited
        /// with it so the host judges them as the player SAW them, as solo play already does. Golf has none.
        double ScreenDelay=>tennisView?tennisView.Lag:0;
        /// (golf's updates are NetworkTuning.GolfSnapshotHz a second, so a ball on the host's path runs on for longer between them)
        public double RenderAdvance=>IsHost?0:Math.Min(Configuration?.sport=="golf"?.25:.1,Math.Max(0,Clock+clockOffset-packetAt));
        /// Seconds since this phone last had the host's update (0 on the host): the other golfer's line runs on by it (GolfGame.FollowNetworkAim).
        public double SnapshotAge=>IsHost?0:Math.Max(0,Clock-lastSnapshot);
        public bool Stale=>versusMatch?Running&&PeerSilence>2:Running&&!IsHost&&Clock-lastSnapshot>2;
        public bool Quiet=>versusMatch?Running&&PeerSilence>NetworkTuning.QuietSeconds:Running&&!IsHost&&Clock-lastSnapshot>NetworkTuning.QuietSeconds;
        /// A line of local statistics for tuning (nothing is uploaded): Swift writes it to SportsDiagnostics.log.
        void ReportStats() {
            // (versus: what this game sent and got from the other phone, and whether the CPU is covering for it; 2026-10-28)
            Send("stats","{\"role\":\""+(IsHost?"host":"guest")+"\",\"compact\":"+(compactSnapshots?"true":"false")+",\"stampRejects\":"+(tennis?.StampRejects??0)+",\"maxSnapshotGapMs\":"+(int)(maxSnapshotGap*1000)
                +",\"peerSilence\":"+(versusMatch?PeerSilence:0).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+",\"versus\":"+(versusMatch&&tennisView?tennisView.VersusStatsJson:"null")+"}");
        }
        // The 30 Hz update goes in the compact form (checkpoints in the full one) when this build's JSON passed the self-test at match start.
        bool compactSnapshots;
        void SendSnapshot(bool full,bool slim=false) {
            if(!IsHost)return;
            if(tennis!=null)Send("snapshot",full||!compactSnapshots?JsonUtility.ToJson(tennis.State):JsonUtility.ToJson(NetworkTennisWire.From(tennis.State)),full);
            if(golf!=null)Send("snapshot",GolfJson(golf.State,full,slim&&!full),full);
        }
        static readonly NetworkGolfShot[] NoShots=new NetworkGolfShot[0];
        /// The golf round as an update carries it. The shot's path only in a checkpoint (`full`; it comes in its own golfShot packet).
        /// `slim` (the timed updates, 12-04): without the golfers' shots, 5–8 KB of the 9–12 with eight golfers — by turns they are
        /// empty, playing together each comes in its own golfShot packet and in the update sent at once when it is struck; the phone
        /// that reads it keeps the ones it has (FillShots).
        public static string GolfJson(NetworkGolfState state,bool full,bool slim) {
            var path=state.shot?.path;
            if(!full&&state.shot!=null)state.shot.path=null;
            // (playing together: up to eight shots at once; their paths come in their own golfShot packets, never in the update)
            var shots=state.shots;var paths=slim?null:shots?.Select(x=>x?.path).ToArray();
            if(slim)state.shots=NoShots;
            else if(shots!=null)foreach(var x in shots)if(x!=null&&x!=state.shot)x.path=null;
            var json=JsonUtility.ToJson(state);
            state.shots=shots;
            if(state.shot!=null)state.shot.path=path;
            if(paths!=null)for(int i=0;i<paths.Length;i++)if(shots[i]!=null&&shots[i]!=state.shot)shots[i].path=paths[i];
            return json;
        }
        /// An update that came without the golfers' shots: each golfer's latest as this phone has it, from the last state and the
        /// golfShot packets (`kept`, by seat), in the order of the golfers.
        public static void FillShots(NetworkGolfState s,NetworkGolfState old,System.Collections.Generic.Dictionary<int,NetworkGolfShot> kept) {
            var shots=new NetworkGolfShot[s.golfers.Length];
            for(int i=0;i<shots.Length;i++) {
                int seat=s.golfers[i].seat;NetworkGolfShot best=null;
                if(old?.shots!=null)foreach(var x in old.shots)if(x!=null&&x.seat==seat&&(best==null||x.id>best.id))best=x;
                if(kept!=null&&kept.TryGetValue(seat,out var k)&&(best==null||k.id>=best.id))best=k;
                shots[i]=best??new NetworkGolfShot {id=-1,seat=seat};
            }
            s.shots=shots;
        }
        /// What a golf update must not wait for: a number that changes when the round moves on — its phase, turn, shot or hole, a pause,
        /// the wind, a golfer's own play, strokes, club, emote or vote, the line coming to rest, a backswing begun or let go. Not the
        /// line as it turns, the view, or the clock: those go NetworkTuning.GolfSnapshotHz times a second.
        public static long GolfMark(NetworkGolfState s) {
            long h=17;
            void Add(long v){h=unchecked(h*31+v);}
            Add(s.phase?.GetHashCode()??0);Add(s.turn);Add(s.shotID);Add(s.hole);Add(s.paused?1:0);Add(s.complete?1:0);Add(s.playoff?1:0);Add(s.playoffRound);
            Add(s.introSkip);Add(s.introSlot);Add(s.winner);Add(s.weather);Add(s.windSpeed.GetHashCode());Add(s.windDirection.GetHashCode());
            Add(s.aimRate==0?0:1);Add(s.load>.01f?1:0);Add(s.cutSeats?.Length??0);
            if(s.golfers!=null)foreach(var g in s.golfers) {
                Add(g.play?.GetHashCode()??0);Add(g.strokes);Add(g.club);Add(g.holed?1:0);Add(g.dnf?1:0);Add(g.cut);Add(g.emoteID);Add(g.ready);Add(g.skipVote);Add(g.shot);
            }
            return h;
        }
        /// To the other phone (versus): any seated phone sends, every other seated phone receives.
        public void SendPeer(string payload,bool reliable){ if(Running||startScheduled||Configuration!=null) Send("peer",payload,reliable); }
        /// A versus match ended (each phone knows it from its own match): the host reports it to the lobby, after the match-end beat.
        public void VersusResult(int localSeat,bool localWon,string score) {
            if(!IsHost||pendingResult!=null)return;
            var r=new MatchResult {sport="tennis",reason="complete",score=score,winner=localWon?localSeat:1-localSeat};
            pendingResult=JsonUtility.ToJson(r); resultDue=SharedClock+6;
        }
        /// A bowling game ended (every phone knows it from its own game): the host reports it to the lobby, after the result beat.
        public void BowlingResult(int winnerSeat,string score) {
            if(!IsHost||pendingResult!=null)return;
            var r=new MatchResult {sport="bowling",reason="complete",score=score,winner=winnerSeat};
            pendingResult=JsonUtility.ToJson(r); resultDue=SharedClock+6;
        }
        /// A baseball game ended (every phone knows it from its own game): the host reports it to the lobby, after the result beat.
        public void BaseballResult(int winnerSeat,string score) {
            if(!IsHost||pendingResult!=null)return;
            var r=new MatchResult {sport="baseball",reason="complete",score=score,winner=winnerSeat};
            pendingResult=JsonUtility.ToJson(r); resultDue=SharedClock+6;
        }
        [Serializable] public sealed class MatchResult {public string sport,reason,score;public int winner=-1;public NetworkGolfer[] golfers;}
        void Result(string score){
            var r=new MatchResult {sport=Configuration.sport,reason=score=="interrupted"?"interrupted":"complete",score=score};
            if(tennis!=null&&tennis.State.score.Complete)r.winner=tennis.State.score.PlayerWonMatch?0:1;
            if(golf!=null){r.golfers=golf.State.golfers;r.winner=golf.State.winner;}   // (the lowest card, or the playoff's closest)
            SendSnapshot(true); pendingResult=JsonUtility.ToJson(r); resultDue=SharedClock+(r.reason=="interrupted"?0:3);
        }
        void Send(string kind,string payload,bool reliable=true) {
            if(Configuration==null)return;
            var p=new NetworkPacket {lobbyID=Configuration.lobbyID,matchID=Configuration.matchID,sender=Configuration.localID,kind=kind,payload=payload,reliable=reliable,sentAt=Clock};
            var json=JsonUtility.ToJson(p);
            // A packet the bridge cannot take is lost, never the match: stopping here (Running=false) used to end it for good. The bridge
            // makes room itself (SportsBridge.mm), and a lost versus call is caught by the next ready's score check.
            if(Encoding.UTF8.GetByteCount(json)>60000||SportsNetworkEmit(json)==0){EmitFailures++;if(EmitFailures<=5)Debug.LogWarning($"Multiplayer bridge refused a {kind} packet ({EmitFailures} so far); playing on.");}
        }
        /// Packets the bridge refused this match (diagnostics, tests).
        public int EmitFailures {get;private set;}
        public static void Shutdown(){PresentationPolicy.Multiplayer=false;if(!Instance)return;Instance.pendingResult=null;Instance.startScheduled=false;Instance.Running=false;Instance.Configuration=null;Instance.tennis=null;Instance.golf=null;Time.timeScale=1;}
    }
}
