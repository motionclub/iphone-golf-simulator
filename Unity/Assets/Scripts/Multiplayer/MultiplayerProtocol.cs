using System;
using System.Linq;
namespace GolfArcade.Multiplayer {
    [Serializable] public sealed class NetworkEmoteLoadout { public string[] emotes; public string skinHex,shirtHex,shortsHex,hairHex,shoesHex,clubSkin,ballSkin,accessorySkin,tennisAccessorySkin,racketSkin,bowlingBallSkin,hat; public int haircut=-1; }
    [Serializable] public sealed class NetworkParticipant { public string id,name,controllerID,view; public int seat=-1; public bool ready,loaded,connected=true,female,left,invited=true; /** Phone casting: the match's screen (the host; no seat, plays no one). */ public bool castScreen; /** A computer player the host added to fill the table (12-02): a guest of the host's phone that the host's game plays (golf: NetworkGolfRound's bots; bowling: the CPU bowler). Nobody's phone controls it. */ public bool bot; public NetworkEmoteLoadout loadout; }
    /// How many players a golf or bowling match seats (tennis: two). 12-02: was 4.
    public static class NetworkLimits { public const int MaxPlayers=8, MaxParticipants=MaxPlayers+1; }
    [Serializable] public sealed class NetworkConfiguration {
        public string lobbyID,matchID,hostID,localID,sport,venue; public int sets=1,games=3,seed;
        /// Optional round twists; automatic conditions use the versioned seed and UTC anchor.
        public bool twistsOff;
        /// Golf: everyone plays each hole at once (12-02, quick play online; NetworkGolfState.together). Off: turns, as before.
        public bool together;
        /// Tennis: two a side, each player swinging for whichever of their team is up (12-02, online doubles; TennisGame.Versus).
        public bool doubles;
        /// Tennis doubles (12-05): the far team (seats 1 and 3) is the CPU, played on seat 0's phone, which speaks for it as seat 1
        /// (TennisGame.CpuTeam): two friends on one side against a CPU team when their doubles queue found nobody.
        public bool cpuTeam;
        /// A party mode (12-04): "eliminationGolf" (NetworkGolfState.elimination) or "eliminationBowling" (BowlingGame.Elimination); empty: the usual game.
        public string mode;
        public const string EliminationGolf="eliminationGolf", EliminationBowling="eliminationBowling";
        public int environmentVersion=GolfArcade.Course.DreamConditions.Version;
        public double environmentUtc=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public NetworkParticipant[] participants;
        public bool Controls(string device, int seat) => participants != null && participants.Any(p=>p.seat==seat && p.connected && !p.bot && (p.id==device || (sport=="golf" && !string.IsNullOrEmpty(device) && p.controllerID==device && GuestPhone(device))));
        /// The seats bots play (the host's game plays them).
        public int[] BotSeats => participants?.Where(p=>p.bot && p.seat>=0).Select(p=>p.seat).ToArray() ?? new int[0];
        /// The phone a pass-the-phone guest may play on (golf): the host's, or with a phone as the screen, a player's own phone (never the
        /// screen, never another guest).
        public bool GuestPhone(string device) { var phone=participants?.FirstOrDefault(p=>p.id==device); return phone!=null && string.IsNullOrEmpty(phone.controllerID) && !phone.castScreen && (HasCastScreen || device==hostID); }
        /// The seats played on one phone: its own player's and the guests it holds.
        public int[] SeatsOn(string device) => participants?.Where(p=>p.seat>=0 && !p.bot && (p.id==device || p.controllerID==device)).Select(p=>p.seat).ToArray() ?? new int[0];
        public int Seat(string id)=>participants?.FirstOrDefault(p=>p.id==id)?.seat ?? -1;
        /// Phone casting (PLAN_PhoneCasting_GolfBowling.md): a phone in the match is its screen (the host, seat -1); one player is then a game.
        public bool HasCastScreen=>participants!=null && participants.Any(p=>p.castScreen);
        /// A screen is the host, holds no seat and is golf or bowling only.
        bool CastScreenValid=>participants.Where(p=>p.castScreen).All(p=>p.id==hostID && p.seat==-1 && string.IsNullOrEmpty(p.controllerID)) && participants.Count(p=>p.castScreen)<=1 && (!HasCastScreen || sport=="golf" || sport=="bowling");
        /// How a phone shows a tennis match: "near" (its own TV, its player in front), "split" (the one TV in the room shows both players)
        /// or "none" (no screen: the phone is only a controller). Empty for golf and for spectators.
        public const string ViewNear="near", ViewSplit="split", ViewNone="none";
        public string ViewOf(string id)=>participants?.FirstOrDefault(p=>p.id==id)?.view ?? "";
        public string LocalView=>ViewOf(localID);
        /// Whose end of the court is drawn in front on this phone. A phone with its own TV puts its own player in front (as before); a phone
        /// whose TV shows both players, a controller-only phone and a spectator all use seat 0's end.
        public static int NearSide(int localSeat,string view)=>localSeat>=0 && view!=ViewSplit && view!=ViewNone ? localSeat : 0;
        /// Views exist only in tennis. At most one phone is "split", and when one is, the other competitor is "none".
        public bool ViewsValid {
            get {
                if(participants==null) return false;
                if(participants.Any(p=>!string.IsNullOrEmpty(p.view) && p.view!=ViewNear && p.view!=ViewSplit && p.view!=ViewNone)) return false;
                if(sport!="tennis") return participants.All(p=>string.IsNullOrEmpty(p.view));
                int split=participants.Count(p=>p.view==ViewSplit);
                return split<=1 && (split==0 || participants.Where(p=>p.seat>=0 && p.view!=ViewSplit).All(p=>p.view==ViewNone));
            }
        }
        /// Four-phone doubles (12-03): seats 0-3, team = seat % 2 (0 and 2 are one side, 1 and 3 the other), seat 0 and 1 the team leads.
        /// With more than two phones playing, both leads are there. On one shared TV (12-03 nearby) one phone draws both halves, as in two-phone split.
        public bool TeamsValid => sport!="tennis" || participants.Count(p=>p.seat>=2)==0
            || doubles && participants.Any(p=>p.seat==0) && (cpuTeam ? !participants.Any(p=>p.seat>=0 && p.seat%2==1) : participants.Any(p=>p.seat==1));   // (12-05: a CPU team has its side to itself)
        public bool Valid => double.IsFinite(environmentUtc) && environmentUtc>0 && environmentVersion==GolfArcade.Course.DreamConditions.Version && !string.IsNullOrEmpty(matchID) && !string.IsNullOrEmpty(lobbyID) && !string.IsNullOrEmpty(localID)
            && (sport=="tennis" || sport=="golf" || sport=="bowling" || sport=="baseball") && participants!=null && participants.Length>=2 && participants.Length<=NetworkLimits.MaxParticipants
            && participants.Any(p=>p.id==hostID) && participants.Any(p=>p.id==localID)
            && participants.Select(p=>p.id).Distinct().Count()==participants.Length
            && participants.All(p=>p.bot ? sport!="tennis" && p.controllerID==hostID : string.IsNullOrEmpty(p.controllerID) || (sport=="golf" && p.id!=p.controllerID && GuestPhone(p.controllerID)))
            && participants.All(p=>p.seat>=-1 && p.seat<(sport=="tennis"?(doubles?4:2):sport=="baseball"?2:NetworkLimits.MaxPlayers))
            && TeamsValid
            && participants.All(p=>GolfArcade.Tennis.TennisEmotes.Valid(p.loadout?.emotes)) && ViewsValid
            && participants.Where(p=>p.seat>=0).Select(p=>p.seat).Distinct().Count()==participants.Count(p=>p.seat>=0)
            && CastScreenValid && participants.Count(p=>p.seat>=0)>=(HasCastScreen?1:2) && sets>=1 && sets<=3 && (games==1 || games==2 || games==3 || games==6);   // (12-04: 2 = online tennis's best of 3 games)
    }
    [Serializable] public sealed class NetworkPacket {
        public const int Version=5;
        public int version=Version; public string lobbyID,matchID,sender,kind,payload; public long sequence; public bool reliable=true; public double sentAt;
    }
    [Serializable] public sealed class NetworkInput {
        public string action; public double time,age; public float target,power,aim,depth=.75f,handSide,lift,facing,value,value2;
        public long eventID,point,contact; public int club; public int actorSeat=-1;
        /// A golf swing: the whole strike, and the club and line it was swung on (shotClub -1: none of these, the host's club and line
        /// and the power, aim and facing above).
        public NetworkImpact impact; public int shotClub=-1; public double heading;
        public bool Valid => !string.IsNullOrEmpty(action) && Finite(time) && Finite(age) && age>=0 && age<=NetworkTuning.MaxInputAge
            && Finite(target) && Finite(power) && Finite(aim) && Finite(depth) && Finite(value) && Finite(value2)
            && Finite(handSide) && Finite(lift) && Finite(facing) && Finite(heading) && (impact==null || impact.Valid);
        public static bool Finite(double v)=>!double.IsNaN(v)&&!double.IsInfinity(v);
    }
    [Serializable] public struct NetworkVector {
        public float x,y,z;
        public NetworkVector(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public static NetworkVector Lerp(NetworkVector a,NetworkVector b,float t)=>new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);
    }
    public static class NetworkMath {
        public static float Clamp(float v,float a,float b)=>Math.Max(a,Math.Min(b,v));
        public static float Toward(float a,float b,float step)=>a+Clamp(b-a,-step,step);
    }
}
