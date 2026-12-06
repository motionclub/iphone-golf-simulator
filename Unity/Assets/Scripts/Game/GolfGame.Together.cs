using System;
using System.Collections.Generic;
using System.Linq;
using GolfArcade.Multiplayer;
using GolfArcade.Course;
using GolfArcade.Shot;
using GolfArcade.UI;
using UnityEngine;
using UnityEngine.UI;
namespace GolfArcade.Game {
    /// Golf played together (12-02, Adnan: "switch sports style where everyone goes at the same time. they all get random spawns on the
    /// tee mound and go at the same time, everyone can see the other characters going, and they all can go at their own pace, they each
    /// get 30 seconds to hit the ball, and once someone finishes they get sent to spectate and can choose who to spectate").
    ///
    /// This phone plays its own golfer exactly as single player does (the aim, the swing, the flight, the result: Frame), on the host's
    /// word as always (NetworkGolfRound rules on every shot). Everyone else is on the course at the same time: their golfers stand at
    /// their own balls, swing when they swing, and their balls (in their colour, with a trail) fly the host's paths. Holed out, this
    /// phone watches whoever it picks (◀ ▶ on the screen or the controller) until the hole is over.
    public sealed partial class GolfGame {
        readonly Dictionary<int,Transform> ghostBalls=new();
        readonly Dictionary<int,long> ghostStruck=new();
        readonly Dictionary<int,(int hole,int strokes,double x,double d)> ghostStood=new();   // (PERF 12-04: was a string built per golfer per frame)
        readonly Dictionary<int,float> ghostHeading=new();
        /// The golfer this phone is watching (its own is done), and the bar that says so and switches.
        int watchSeat=-1; bool watching; Vector3 watchBallPrevious;
        RectTransform watchBar; Text watchLabel, clockLabel; HoldButton watchLeft, watchRight;
        bool watchLeftWas, watchRightWas;
        /// The seat this phone plays (playing together, never the turn: there is none).
        int TogetherSeat => partyConfiguration==null?-1:partyConfiguration.participants.FirstOrDefault(p=>p.id==partyConfiguration.localID&&p.seat>=0)?.seat??-1;
        /// A round played together (every golfer at once).
        bool TogetherRound => networkConfigured&&SportsMultiplayer.Active&&SportsMultiplayer.Instance.GolfState?.together==true;
        /// Who this phone is watching, for the controller and the tests (-1: it is playing its own ball).
        public int WatchingSeat => watching?watchSeat:-1;

        void ResetTogether() {
            foreach(var b in ghostBalls.Values) if(b) Destroy(b.gameObject);
            ghostBalls.Clear();ghostStruck.Clear();ghostStood.Clear();ghostHeading.Clear();
            watchSeat=-1;watching=false;ShowWatchBar(false);ShowClock(null,false);
        }

        static Vector3 Along(double headingDegrees)=>new((float)Math.Sin(headingDegrees*Math.PI/180),0,(float)Math.Cos(headingDegrees*Math.PI/180));

        /// Each golfer's latest shot as this phone has it (its path from the shot's own packet when that has come).
        NetworkGolfShot TogetherShot(SportsMultiplayer net,NetworkGolfState state,int index) {
            var g=state.golfers[index];if(g.shot<0)return null;
            if(net.GolfShots.TryGetValue(g.seat,out var full)&&full.id==g.shot)return full;
            var s=state.shots!=null&&index<state.shots.Length?state.shots[index]:null;
            return s!=null&&s.id==g.shot?s:null;
        }

        // ----- The hole -----

        /// Before the hole is on (loading, the flyover): everyone on their spot on the tee, facing down their line.
        void PlaceTogether(NetworkGolfState state) {
            int mine=TogetherSeat;
            for(int i=0;i<state.golfers.Length;i++) {
                var g=state.golfers[i];if(!partyGolfers.TryGetValue(g.seat,out var model))continue;
                model.SetVisible(!g.Out);if(g.Out)continue;
                var at=HoleView.ToWorld(new CoursePoint(g.x,g.d),.06);
                var key=(state.hole,-1,System.Math.Round(g.x,2),System.Math.Round(g.d,2));
                if(ghostStood.TryGetValue(g.seat,out var stood)&&stood==key)continue;
                ghostStood[g.seat]=key;
                model.SetClub((GolfClub)g.club,false);model.Stand(at,Along(g.heading));model.Settle();
                if(g.seat==mine) { golfer=model;ballAt=new CoursePoint(g.x,g.d);PlaceBall(ballAt,0);ball.gameObject.SetActive(true); }
                else { var b=GhostBall(g.seat);b.gameObject.SetActive(true);b.position=at;Trail(b,false,true); }
            }
        }

        void TogetherFrame(SportsMultiplayer net,NetworkGolfState state) {
            int mySeat=TogetherSeat;
            var me=state.golfers.FirstOrDefault(g=>g.seat==mySeat&&!g.Out);
            if(state.complete) { EndWatching();ShowClock(null,false);NetworkAimFrame(net,state,me??state.golfers[0]);return; }
            bool done=me==null||me.play=="done";
            UpdateTogetherGolfers(net,state,done?-1:mySeat);
            if(done) { Watch(net,state,me);EliminationStatus(state);return; }
            EndWatching();
            networkMine=true;
            int index=Array.IndexOf(state.golfers,me);
            if(me.play=="aim") {
                string key=$"{state.hole}.{me.seat}.{me.strokes}";
                if(networkLineUp!=key) LineUpTogether(state,me,key);
                bool live=!state.paused;
                Swing.Armed=live&&Current==State.Aim;
                if(live&&!NativeShotReady)NativeReady(); else if(!live&&NativeShotReady)RequireNativeReady();
                Frame();
                SendNetworkAim(net);
                double left=Math.Max(0,NetworkGolfRound.ShotClockSeconds-(state.time-me.aimAt));
                ShowClock($"{Math.Ceiling(left):0}",left<=NetworkGolfRound.ShotClockWarnSeconds);
                if(net.Quiet)hud.SetStatus("Reconnecting…");
                else if(left<=NetworkGolfRound.ShotClockWarnSeconds)hud.SetStatus($"{Math.Ceiling(left):0} s to swing — then it's played for you");
            } else {
                ShowClock(null,false);
                var shot=TogetherShot(net,state,index);
                if(shot!=null) NetworkShotFrame(net,state,shot);
            }
            hud.SetScore(networkCard.Total,networkCard.ToPar,holeStrokes);
        }

        /// This phone's next shot: its ball where the host has it and the shot set up as single player sets it up (as a turn is lined up
        /// in a turn-by-turn round, without the others gathering round: they are off playing their own).
        void LineUpTogether(NetworkGolfState state,NetworkGolfer me,string key) {
            networkLineUp=key;
            EndNetworkShot();
            if(partyGolfers.TryGetValue(me.seat,out var mine))golfer=mine;
            var participant=partyConfiguration.participants.FirstOrDefault(p=>p.seat==me.seat);
            var cover=DimpledBall();
            if(cover) { cover.color=PartyCosmetics.ValidBall(participant?.loadout?.ballSkin)=="standard"?Gear.BallColor(GolfArcade.Profile.Unlocks.Chosen(GolfArcade.Profile.ProfileStore.Active,GolfArcade.Profile.RewardKind.Ball)):Color.white;cover.SetTexture("_MainTex",PartyCosmetics.BallTexture(participant?.loadout?.ballSkin)); }
            ballAt=new CoursePoint(me.x,me.d);holeStrokes=me.strokes;
            PlaceBall(ballAt,0);ball.gameObject.SetActive(true);
            golfer.SetVisible(true);golfer.Stand(ball.position,AimDirection());golfer.Settle();
            aimedByPlayer=false;networkLook=0;networkLoadShown=0;networkWoundUp=false;
            rig.SnapNext();
            BeginAim(false);
            golfer.Snap();
            ghostStood.Remove(me.seat);
            sentHeading=double.NaN;sentClub=-1;sentLook=0;sentLoad=0;
            var sheet=hud.Controller;if(sheet!=null&&sheet.Alive)sheet.SetPlayer("");
            if(me.strokes==0) hud.ShowTurn("Everyone tees off together",$"{NetworkGolfRound.ShotClockSeconds:0} seconds a shot",Lobby.PlayerColor(me.seat));
        }

        // ----- Everyone else -----

        /// Every golfer but this phone's own (all of them, once it is watching): at their ball lining up, swinging when they swing, their
        /// ball flying the host's path; gone from the course once they have holed out.
        void UpdateTogetherGolfers(SportsMultiplayer net,NetworkGolfState state,int playing) {
            for(int i=0;i<state.golfers.Length;i++) {
                var g=state.golfers[i];
                if(!partyGolfers.TryGetValue(g.seat,out var model))continue;
                if(g.seat==playing) { if(ghostBalls.TryGetValue(g.seat,out var own)&&own)own.gameObject.SetActive(false);continue; }
                var b=GhostBall(g.seat);
                bool shown=!g.Out&&g.play!="done";
                if(!shown) { model.SetVisible(false);b.gameObject.SetActive(false);continue; }
                Vector3 standAt;
                var shot=g.play=="flight"||g.play=="result"?TogetherShot(net,state,i):null;
                if(shot!=null) {
                    var origin=HoleView.ToWorld(new CoursePoint(shot.originX,shot.originD),.06);standAt=origin;
                    if(!ghostStruck.TryGetValue(g.seat,out var struck)||struck!=shot.id) {
                        ghostStruck[g.seat]=shot.id;ghostStood.Remove(g.seat);
                        model.SetClub((GolfClub)shot.club,new CoursePoint(shot.originX,shot.originD).DistanceTo(hole.Pin)<40);
                        model.Stand(origin,Along(shot.heading));model.Strike();
                        b.position=origin;Trail(b,true,true);
                    }
                    double t=state.time+(state.paused?0:net.RenderAdvance)-shot.start-NetworkGolfRound.StrikeLead;
                    Vector3 at;bool gone=false;
                    if(t<=0) at=origin;
                    else if(g.play=="flight"&&shot.path!=null&&shot.path.Length>1&&t<shot.duration) {
                        double k=Math.Min(shot.path.Length-1,t/Math.Max(.001,shot.duration)*(shot.path.Length-1));
                        int lo=(int)k,hi=Math.Min(lo+1,shot.path.Length-1);var p=NetworkVector.Lerp(shot.path[lo],shot.path[hi],(float)(k-lo));
                        at=new Vector3(p.x,p.y+.06f,p.z);gone=shot.burned&&t>=shot.burnTime;
                    } else {
                        // (no path here yet, or it has landed: where it came to rest; in the water or burned up, gone)
                        at=HoleView.ToWorld(new CoursePoint(shot.restX,shot.restD),.06);
                        gone=shot.burned||shot.lie=="Water"||shot.holed||(g.play=="flight"&&(shot.path==null||shot.path.Length<2)&&t<shot.duration);
                    }
                    b.gameObject.SetActive(!gone);b.position=at;
                    if(g.play=="result")Trail(b,false,false);
                } else {
                    // lining up: at the ball, facing down their line as their phone turns it
                    var at=HoleView.ToWorld(new CoursePoint(g.x,g.d),.06);standAt=at;
                    b.gameObject.SetActive(true);b.position=at;Trail(b,false,false);
                    var key=(state.hole,g.strokes,System.Math.Round(g.x,2),System.Math.Round(g.d,2));
                    bool turned=!ghostHeading.TryGetValue(g.seat,out var was)||Mathf.Abs(Mathf.DeltaAngle(was,(float)g.heading))>2;
                    if(!ghostStood.TryGetValue(g.seat,out var stood)||stood!=key) {
                        ghostStood[g.seat]=key;ghostHeading[g.seat]=(float)g.heading;
                        model.SetClub((GolfClub)g.club,new CoursePoint(g.x,g.d).DistanceTo(hole.Pin)<40);
                        model.Stand(at,Along(g.heading));model.Settle();
                    } else if(turned) { ghostHeading[g.seat]=(float)g.heading;model.Stand(at,Along(g.heading)); }
                }
                model.SetVisible(!InTheWay(standAt,g.seat));
            }
        }
        /// A golfer standing on top of the camera (the one behind you on the tee, say) or just in front of it, across the line it looks
        /// down: hidden while they are in the way, as party golf fades the others out of your shot. (Never the one being watched.)
        bool InTheWay(Vector3 standAt,int seat) {
            if(watching&&seat==watchSeat)return false;
            var cam=rig&&rig.Camera?rig.Camera.transform:null;if(!cam)return false;
            var to=standAt-cam.position;to.y=0;
            if(to.magnitude<2.6f)return true;
            var forward=cam.forward;forward.y=0;if(forward.sqrMagnitude<1e-4f)return false;forward.Normalize();
            float along=Vector3.Dot(to,forward),across=Mathf.Abs(forward.x*to.z-forward.z*to.x);
            return along>0&&along<5f&&across<1.1f;
        }

        /// A ball in another golfer's colour, a little larger than this phone's own so it reads at a distance, with a trail for its flight.
        Transform GhostBall(int seat) {
            if(ghostBalls.TryGetValue(seat,out var b)&&b)return b;
            var color=Lobby.PlayerColor(seat);
            var go=HoleView.Primitive(PrimitiveType.Sphere,$"Party ball · {seat}",color,transform);
            if(go.TryGetComponent<Collider>(out var c))Destroy(c);
            go.transform.localScale=Vector3.one*BallSize*1.35f;
            var trail=go.AddComponent<TrailRenderer>();
            trail.time=1.1f;trail.minVertexDistance=.15f;trail.startWidth=BallSize*1.1f;trail.endWidth=0;
            trail.material=HoleView.UnlitMat(color);trail.startColor=new Color(color.r,color.g,color.b,.85f);trail.endColor=new Color(color.r,color.g,color.b,0);
            trail.emitting=false;
            ghostBalls[seat]=go.transform;
            return go.transform;
        }
        static void Trail(Transform b,bool on,bool clear) {
            if(!b.TryGetComponent<TrailRenderer>(out var t))return;
            if(clear)t.Clear();t.emitting=on;
        }

        // ----- Watching -----

        /// Holed out: watch someone still playing (the one picked, or the next in seat order), from behind them as they line up and
        /// chasing their ball as it flies.
        void Watch(SportsMultiplayer net,NetworkGolfState state,NetworkGolfer me) {
            if(!watching) {
                watching=true;
                EndNetworkShot();if(shotResultPanel)shotResultPanel.gameObject.SetActive(false);holeOutCard?.Hide();
                Swing.Armed=false;if(NativeShotReady)RequireNativeReady();
                aimLine.positionCount=0;aimDots.Hide();landingMarker.gameObject.SetActive(false);
                hud.ShowSwingControls(false,false,false);hud.SetPinMarker(null,default,null);hud.SetLandingMarker(null,default,null,null);hud.SetCourseTargets(rig.Camera,null,false);
                if(Current==State.Aim||Current==State.Flight)Current=State.Result;
                rig.SnapNext();
            }
            ball.gameObject.SetActive(false);
            hud.FlightMode(true);   // (the meter, club and prompts are for your own shot: away while you watch)
            ShowClock(null,false);
            var left=state.golfers.Where(g=>!g.Out&&g.play!="done").OrderBy(g=>g.seat).ToArray();
            if(left.Length==0) { ShowWatchBar(true);watchLabel.text="Everyone's in — next hole coming up";return; }
            if(!left.Any(g=>g.seat==watchSeat)) watchSeat=(left.FirstOrDefault(g=>g.seat>watchSeat)??left[0]).seat;
            // ◀ ▶ on the screen, the controller's arrows, the keyboard (an edge each: one press, one golfer)
            bool l=(watchLeft&&watchLeft.IsHeld)||hud.AimLeftHeld||Input.GetKey(KeyCode.LeftArrow);
            bool r=(watchRight&&watchRight.IsHeld)||hud.AimRightHeld||Input.GetKey(KeyCode.RightArrow);
            if(l&&!watchLeftWas)Spectate(-1); if(r&&!watchRightWas)Spectate(1);
            watchLeftWas=l;watchRightWas=r;
            var target=left.First(g=>g.seat==watchSeat);int index=Array.IndexOf(state.golfers,target);
            ShowWatchBar(true);
            string doing=target.play=="aim"?$"lining up stroke {target.strokes+1}":target.play=="flight"?"ball in the air":"stroke "+target.strokes;
            watchLabel.text=$"WATCHING {NetworkName(target.seat).ToUpperInvariant()}  ·  {doing}";
            hud.SetStatus(left.Length>1?"Holed out · ◀ ▶ to watch someone else":"Holed out · waiting for the last golfer");
            // the camera: behind them at their ball, or after their ball in the air
            var shot=target.play=="flight"||target.play=="result"?TogetherShot(net,state,index):null;
            var gb=ghostBalls.TryGetValue(target.seat,out var tb)&&tb?tb:null;
            if(target.play=="flight"&&gb&&gb.gameObject.activeSelf&&shot!=null&&state.time-shot.start>NetworkGolfRound.StrikeLead) {
                var pos=gb.position;rig.Follow(pos,(pos-watchBallPrevious)/Mathf.Max(.001f,Time.unscaledDeltaTime),shot.club==(int)GolfClub.Putter);watchBallPrevious=pos;
            } else {
                var at=shot!=null?HoleView.ToWorld(new CoursePoint(target.play=="result"?shot.restX:shot.originX,target.play=="result"?shot.restD:shot.originD))
                    :HoleView.ToWorld(new CoursePoint(target.x,target.d));
                rig.FrameGolfParty(at,Along(shot!=null?shot.heading:target.heading),false);
                watchBallPrevious=gb?gb.position:at;
            }
            var plan=hud.Map;plan.Ball=gb?gb.position:HoleView.ToWorld(new CoursePoint(target.x,target.d));plan.Pin=HoleView.ToWorld(hole.Pin);plan.ShowBall=true;plan.ShowLanding=false;
            if(framedMapVersion!=plan.Version)FrameMinimap();hud.DrawMinimap(minimapCamera);
        }
        /// The next (1) or previous (-1) golfer still playing, to watch (the screen's ◀ ▶, the controller's golfSpectate).
        public void Spectate(int step) {
            var state=SportsMultiplayer.Instance?SportsMultiplayer.Instance.GolfState:null;if(state==null||!state.together)return;
            var left=state.golfers.Where(g=>!g.Out&&g.play!="done").OrderBy(g=>g.seat).Select(g=>g.seat).ToList();
            if(left.Count==0)return;
            int at=left.IndexOf(watchSeat);if(at<0)at=0;
            watchSeat=left[((at+(step<0?-1:1))%left.Count+left.Count)%left.Count];
            rig.SnapNext();ClubSound.Play("tick");
        }
        void EndWatching() {
            if(!watching)return;
            watching=false;watchLeftWas=watchRightWas=false;ShowWatchBar(false);
        }

        // ----- The bar and the clock -----

        void ShowWatchBar(bool on) {
            if(!on) { if(watchBar)watchBar.gameObject.SetActive(false);return; }
            if(!watchBar) {
                var root=hud.IntroLayer;
                var go=new GameObject("Watching bar",typeof(RectTransform),typeof(Image));
                watchBar=go.GetComponent<RectTransform>();watchBar.SetParent(root,false);
                watchBar.anchorMin=watchBar.anchorMax=new Vector2(.5f,0);watchBar.pivot=new Vector2(.5f,0);
                watchBar.anchoredPosition=new Vector2(0,60);watchBar.sizeDelta=new Vector2(1320,130);
                var bg=go.GetComponent<Image>();bg.color=new Color(.04f,.1f,.2f,.82f);bg.raycastTarget=false;
                watchLabel=UiKit.Label(watchBar,"Watching",34,TextAnchor.MiddleCenter,Vector2.zero,Vector2.one,Vector2.zero,new Vector2(-360,0));
                watchLabel.horizontalOverflow=HorizontalWrapMode.Wrap;watchLabel.resizeTextForBestFit=true;watchLabel.resizeTextMinSize=22;watchLabel.resizeTextMaxSize=34;
                watchLeft=UiKit.Button(watchBar,"◀",new Vector2(0,.5f),new Vector2(85,0),new Vector2(150,110),64);
                watchRight=UiKit.Button(watchBar,"▶",new Vector2(1,.5f),new Vector2(-85,0),new Vector2(150,110),64);
            }
            watchBar.gameObject.SetActive(true);
        }
        void ShowClock(string seconds,bool warn) {
            if(seconds==null) { if(clockLabel)clockLabel.transform.parent.gameObject.SetActive(false);return; }
            if(!clockLabel) {
                var go=new GameObject("Shot clock",typeof(RectTransform),typeof(Image));
                var rt=go.GetComponent<RectTransform>();rt.SetParent(hud.IntroLayer,false);
                rt.anchorMin=rt.anchorMax=new Vector2(.5f,1);rt.pivot=new Vector2(.5f,1);rt.anchoredPosition=new Vector2(0,-28);rt.sizeDelta=new Vector2(190,110);
                var bg=go.GetComponent<Image>();bg.color=new Color(.04f,.1f,.2f,.8f);bg.raycastTarget=false;
                clockLabel=UiKit.Label(rt,"Seconds",64,TextAnchor.MiddleCenter,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            }
            clockLabel.transform.parent.gameObject.SetActive(true);
            clockLabel.text=seconds;clockLabel.color=warn?new Color(1f,.42f,.36f):Color.white;
        }
    }
}
