#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine.Playables;
using GolfArcade.Course;
using GolfArcade.Game;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace GolfArcade.EditorTools
{
    [InitializeOnLoad]
    public static class CurrentGolfSwingFilm
    {
        const string Flag="CurrentGolfSwingFilm.Active";
        static CurrentGolfSwingFilm(){EditorApplication.update+=Boot;}
        public static string Env(string k,string d)=>Environment.GetEnvironmentVariable(k)??d;
        public static void Run(){
            // EVERYDAY 11-23: FILM_SEX picks the golfer (the saved look; put back at the end)
            var sex=Env("FILM_SEX","");
            if(sex=="male"||sex=="female"){SessionState.SetString("CurrentGolfSwingFilm.Body",GolfArcade.Game.GolferStyle.Body.ToString());GolfArcade.Game.GolferStyle.Body=sex=="female"?GolfArcade.Game.GolferStyle.BodyKind.Female:GolfArcade.Game.GolferStyle.BodyKind.Male;}
            EditorSceneManager.OpenScene("Assets/Scenes/Golf.unity");SessionState.SetBool(Flag,true);EditorApplication.isPlaying=true;}
        static void Boot(){
            if(!SessionState.GetBool(Flag,false)||!EditorApplication.isPlaying||Object.FindFirstObjectByType<CurrentGolfSwingRecorder>())return;
            var g=Object.FindFirstObjectByType<GolfGame>();if(!g||!HoleView.Current)return;
            try{new GameObject("Current golf swing film").AddComponent<CurrentGolfSwingRecorder>().Begin(g);}catch(Exception e){Debug.LogException(e);End(1);}
        }
        public static void End(int code){var was=SessionState.GetString("CurrentGolfSwingFilm.Body","");if(was!=""){SessionState.EraseString("CurrentGolfSwingFilm.Body");if(Enum.TryParse<GolfArcade.Game.GolferStyle.BodyKind>(was,out var b))GolfArcade.Game.GolferStyle.Body=b;}SessionState.SetBool(Flag,false);Time.captureFramerate=0;Time.timeScale=1;if(Application.isBatchMode)EditorApplication.Exit(code);else EditorApplication.isPlaying=false;}
    }
    [DefaultExecutionOrder(10000)]
    public sealed class CurrentGolfSwingRecorder:MonoBehaviour
    {
        string[] moves;int moveIndex,moveTicks,golferFrame;GolferView golferView;Camera gcam;
        void GolferShots(){
            var hero=golferView?golferView.Hero:null;if(hero==null||!hero.Root)return;var look=hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>();if(!look)return;
            Transform B(HumanBodyBones b)=>look.Bone(b);var hips=B(HumanBodyBones.Hips);var lu=B(HumanBodyBones.LeftUpperArm);var ru=B(HumanBodyBones.RightUpperArm);if(!hips||!lu||!ru)return;
            var right=Vector3.ProjectOnPlane(ru.position-lu.position,Vector3.up).normalized;var fwd=Vector3.Cross(right,Vector3.up);
            if(!gcam){gcam=new GameObject("golfer cam").AddComponent<Camera>();gcam.enabled=false;gcam.nearClipPlane=.02f;gcam.clearFlags=CameraClearFlags.Skybox;}
            string d=Path.Combine(dir,"golfer");Directory.CreateDirectory(d);
            void Shot(string name,Vector3 from,Vector3 at,float fov){gcam.transform.SetPositionAndRotation(from,Quaternion.LookRotation(at-from));gcam.fieldOfView=fov;var rt=RenderTexture.GetTemporary(960,960,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,8);gcam.targetTexture=rt;gcam.Render();gcam.targetTexture=null;var tx=new Texture2D(960,960,TextureFormat.RGB24,false);var a=RenderTexture.active;RenderTexture.active=rt;tx.ReadPixels(new Rect(0,0,960,960),0,0);tx.Apply();RenderTexture.active=a;RenderTexture.ReleaseTemporary(rt);File.WriteAllBytes(Path.Combine(d,$"{name}_{golferFrame:D5}.jpg"),tx.EncodeToJPG(88));Object.DestroyImmediate(tx);}
            var c=hips.position;
            Shot("front",c+fwd*2.4f+right*.9f+Vector3.up*.35f,c+Vector3.up*.15f,40);
            Shot("side",c+right*2.6f+Vector3.up*.3f,c+Vector3.up*.15f,40);
            foreach(bool left in new[]{true,false}){var h=B(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);if(!h)continue;var side=left?-right:right;Shot(left?"handL":"handR",h.position+side*.45f+fwd*.35f+Vector3.up*.1f,h.position,35);}
            var cs=(bool)typeof(GolferView).GetMethod("ClubShown",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(golferView,null);var cn=(string)typeof(GolferView).GetField("clipName",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(golferView);
            File.AppendAllText(Path.Combine(d,"moves.csv"),$"{golferFrame},{(moves!=null&&stage==6?moves[moveIndex]:"stage"+stage)},{game.Current},{cn},{golferView.Performing},{cs},{tick}\n");
            golferFrame++;
        }
        bool GolferShots_(){GolferShots();return true;}
        GolfGame game;Camera cam;string dir,course;int hole,tick,frames,stage,wait,post,flightFrames;bool filming,done,sawFlight,audio;
        int savedHoles,channels,rate;string savedCourse;readonly List<float> sound=new();StreamWriter trace;
        [Serializable]class Report{public string course,source="Live GolfGame.ShowBackswing + StrikeToward; actual game ball physics/camera/HUD",unity,graphics,finalState;public int hole,fps=30,width=1280,height=720,frames,flightSimulationFrames,impactFrame;public bool sawFlight,audioStarted;public float duration,audioSeconds;public double windMPH,windDegrees,shotDuration,restX,restD;public string weather,club;public bool compressed;}
        Report report=new();
        static int FW=>int.Parse(CurrentGolfSwingFilm.Env("FILM_W","1280"));
        static int FH=>int.Parse(CurrentGolfSwingFilm.Env("FILM_H","720"));
        public void Begin(GolfGame g){
            ExperienceTrace.Enabled = true;
            game=g;dir=Path.GetFullPath(CurrentGolfSwingFilm.Env("FILM_OUT","../work/reference-rebuild/gameplay-films31/golf"));
            var drops=CurrentGolfSwingFilm.Env("FILM_DROPS","");
            // an entry may name another hole: "h9/tee:0@9"
            if(drops!=""){seq=new();foreach(var part in drops.Split(',')){var kv=part.Split(':');var dh=kv[1].Split('@');seq.Add((kv[0],double.Parse(dh[0],CultureInfo.InvariantCulture),dh.Length>1?int.Parse(dh[1]):-1));}seqRoot=dir;seqIndex=0;dir=Path.Combine(seqRoot,seq[0].name);seqDrop=seq[0].drop;}
            Directory.CreateDirectory(dir);
            if(Directory.GetFiles(dir,"f_*.jpg").Length>0)throw new InvalidOperationException("Film output must be fresh: "+dir);
            course=CurrentGolfSwingFilm.Env("FILM_COURSE","cliffside");hole=int.Parse(CurrentGolfSwingFilm.Env("FILM_HOLE","12"));if(seq!=null&&seq[0].hole>0)hole=seq[0].hole;
            savedHoles=PlayerPrefs.GetInt("holes",0);savedCourse=PlayerPrefs.GetString("course","cliffside");
            Time.captureFramerate=60;Time.timeScale=1;UnityEngine.Random.InitState(3108);
            game.Demo=true;game.CompressRunout=CurrentGolfSwingFilm.Env("FILM_COMPRESS","1")!="0";game.ChooseHoles(0);game.Play();
            if(course=="meadow"||course=="lesson")typeof(GolfGame).GetField("course",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,course=="lesson"?GolfArcade.Course.Course.Lesson():GolfArcade.Course.Course.Meadow());   // map-polish meadow 11-24: FILM_COURSE=lesson
            game.JumpToHole(hole);game.DropBall(DropPoint(game.CurrentHole));
            if(double.TryParse(CurrentGolfSwingFilm.Env("FILM_WIND_MPH",""),NumberStyles.Float,CultureInfo.InvariantCulture,out double windMPH))
                game.SetWind(new Wind(windMPH,double.Parse(CurrentGolfSwingFilm.Env("FILM_WIND_DEGREES","0"),CultureInfo.InvariantCulture)));
            report.windMPH=game.Wind.SpeedMPH;report.windDegrees=game.Wind.DirectionDegrees;report.weather=game.CurrentWeather.ToString();report.compressed=game.CompressRunout;
            cam=Camera.main;cam.aspect=(float)FW/FH;cam.rect=new Rect(0,0,1,1);
            report.course=course;report.hole=hole;report.unity=Application.unityVersion;report.graphics=SystemInfo.graphicsDeviceName;
            trace=new StreamWriter(Path.Combine(dir,"trace.csv"));trace.WriteLine("simulationFrame,videoFrame,time,stage,state,swingPhase,ballX,ballY,ballZ,flightTime,resultAge,canContinue,realtime");
        }
        /// map-polish 11-24: FILM_DROP_YDS=n films a shot from n yd short of the pin along the centre line (an approach,
        /// or a putt when n is on the green) and aims it at the pin; unset = the tee shot as before.
        static double? seqDrop;
        static double DropYards=>seqDrop??(double.TryParse(CurrentGolfSwingFilm.Env("FILM_DROP_YDS",""),NumberStyles.Float,CultureInfo.InvariantCulture,out double y)?y:0);
        /// map-polish 11-24 (cliffside): FILM_DROPS="tee:0,app:120,putt:8" films several shots of the hole in one Unity
        /// launch, each into FILM_OUT/<name> (the hole is rebuilt between them, as a new round would).
        List<(string name,double drop,int hole)> seq;int seqIndex;string seqRoot;
        static CoursePoint DropPoint(GolfArcade.Course.Hole h){
            double want=DropYards;if(want<=0)return h.Tee;
            var line=h.Centerline;var at=h.Pin;double left=want;
            for(int i=line.Length-1;i>=0&&left>0;i--){
                var next=line[i];double d=at.DistanceTo(next);if(d<1e-6)continue;
                if(d>=left){double t=left/d;return new CoursePoint(at.X+(next.X-at.X)*t,at.D+(next.D-at.D)*t);}
                left-=d;at=next;
            }
            return at;
        }
        void LateUpdate(){if(done||!game)return;try{Step();}catch(Exception e){Debug.LogException(e);Finish(1);}}
        void Step(){
            cam.aspect=(float)FW/FH;cam.rect=new Rect(0,0,1,1);
            if(!filming){if(++wait<60||game.Current!=GolfGame.State.Aim)return;filming=true;wait=0;StartAudio();}
            tick++;
            // BASIC HEROES 11-30: FILM_GRIP=1 takes the golfer close-ups (hands on the club) through the address, backswing and strike too
            if(CurrentGolfSwingFilm.Env("FILM_GRIP","0")=="1"&&stage<=3&&tick%3==0){golferView??=(GolferView)typeof(GolfGame).GetField("golfer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);GolferShots();}
            // GOLF ELBOWS 12-02 (menu-poses-1202): FILM_GRIP=2 takes the golfer close-ups through the follow-through and the held finish too;
            // FILM_ARMS=1 writes golfer/arms.csv: each arm's centre-line depth in the body (GolfArmProbe) every frame of the swing.
            if(CurrentGolfSwingFilm.Env("FILM_GRIP","0")=="2"&&stage>=3&&stage<=4&&post<150&&tick%3==0){golferView??=(GolferView)typeof(GolfGame).GetField("golfer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);GolferShots();}
            if(CurrentGolfSwingFilm.Env("FILM_ARMS","0")=="1"&&stage>=1&&stage<=4&&post<240){
                golferView??=(GolferView)typeof(GolfGame).GetField("golfer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);
                var hero=golferView?golferView.Hero:null;var look=hero!=null&&hero.Root?hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>():null;
                if(look){
                    var r=GolfArmProbe.Measure(look);
                    var cn=(string)typeof(GolferView).GetField("clipName",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(golferView);
                    var cf=typeof(GolferView).GetField("clip",BindingFlags.Instance|BindingFlags.NonPublic);double ct=-1;
                    if(cf!=null&&cf.GetValue(golferView) is UnityEngine.Animations.AnimationClipPlayable acp&&acp.IsValid())ct=acp.GetTime();
                    var ad=Path.Combine(dir,"golfer");Directory.CreateDirectory(ad);var af=Path.Combine(ad,"arms.csv");
                    if(!File.Exists(af))File.WriteAllText(af,"tick,stage,clip,clipTime,lUpper,lFore,rUpper,rFore,worst,where,clubFace,tipX,tipY,tipZ,handX,handY,handZ,drop,scalp,hair,info\n");
                    var ci=CultureInfo.InvariantCulture;
                    // GOLF FINISHES 12-02: the club across the face (m, inf = not in front) and the club tip / lead hand paths (smoothness)
                    var scl=typeof(GolferView).GetField("swingClearance",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(golferView) as GolfSwingClearance;
                    float clubFace=float.PositiveInfinity;Vector3 tp=Vector3.zero;var lhp=look.Bone(HumanBodyBones.LeftHand)?look.Bone(HumanBodyBones.LeftHand).position:Vector3.zero;
                    if(scl!=null&&scl.ClubLine(out var gp,out tp))clubFace=GolfArmProbe.ClubFace(look,gp,tp);
                    GolfArmProbe.HeadDepths(look,out var hsS,out var hsH);float gvDrop=(float)(typeof(GolferView).GetField("postShotDrop",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(golferView)??-1f);string gvInfo=(scl!=null?scl.ElbowInfo:"").Replace(","," ").Replace("\n"," ");if(GolfSoftHair.Active.TryGetValue(look,out var sh)&&sh)gvInfo+=$" softhair {sh.LastMs.ToString("F3",ci)} ms moved {sh.LastMoved} of {sh.HairCount};";
                    string F(float v)=>float.IsInfinity(v)?"inf":v.ToString("F4",ci);
                    File.AppendAllText(af,$"{tick},{stage},{cn},{ct.ToString("F3",ci)},{r.lUpper.ToString("F4",ci)},{r.lFore.ToString("F4",ci)},{r.rUpper.ToString("F4",ci)},{r.rFore.ToString("F4",ci)},{r.Worst.ToString("F4",ci)},{r.where},{F(clubFace)},{F(tp.x)},{F(tp.y)},{F(tp.z)},{F(lhp.x)},{F(lhp.y)},{F(lhp.z)},{F(gvDrop)},{F(hsS)},{F(hsH)},{gvInfo}\n");
                }
            }
            if(stage==0 && tick>=60){stage=1;wait=0;}
            if(stage==1){game.ShowBackswing(.9*Mathf.SmoothStep(0,1,++wait/54f));if(wait>=54){stage=2;wait=0;}}
            else if(stage==2 && ++wait>=12){
                // Plan a genuine playable tee shot; the live game chooses the club,
                // plays the downswing and launches its own computed shot at impact.
                var target=DropYards>0?game.CurrentHole.Pin:game.GreenTarget(5,18,7);
                if(!target.HasValue){var h=game.CurrentHole;double distance=Math.Min(h.Length*.70,195);double a=h.Tee.HeadingTo(h.Pin)*Math.PI/180;target=new CoursePoint(h.Tee.X+Math.Sin(a)*distance,h.Tee.D+Math.Cos(a)*distance);}
                // GOLF FINISHES 12-02: FILM_CLUBS="dr=Driver,hy=Hybrid,i7=Iron,pw=PitchingWedge,ch=Wedge" forces each FILM_DROPS shot's club (the planner then sets the power for it)
                var fc=CurrentGolfSwingFilm.Env("FILM_CLUBS","");
                if(fc!=""&&seq!=null){foreach(var kv2 in fc.Split(',')){var p2=kv2.Split('=');if(p2.Length==2&&p2[0]==seq[seqIndex].name&&Enum.TryParse<GolfArcade.Shot.GolfClub>(p2[1],out var forced))typeof(GolfGame).GetMethod("SelectClub",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{forced});}}
                report.impactFrame=frames;game.StrikeToward(target.Value);stage=3;wait=0;
            }
            else if(stage==3){
                if(game.Current==GolfGame.State.Flight){sawFlight=true;flightFrames++;}
                if(sawFlight&&game.Current!=GolfGame.State.Flight){stage=4;post=0;}
                if(++wait>1800)throw new TimeoutException("Golf ball flight did not complete");
            }
            else if(stage==4) {
                post++;
                if(CurrentGolfSwingFilm.Env("FILM_IDLE","0")!="0"){golferView??=(GolferView)typeof(GolfGame).GetField("golfer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);if(tick%2==0)GolferShots();}
                if (CurrentGolfSwingFilm.Env("FILM_TAP_SKIP","0")=="1" && game.ResultCanContinue) game.ContinueShotResult();
                if (game.Current==GolfGame.State.Aim) { stage=5; post=0; }
                else if(post>600) throw new TimeoutException("Result did not reach next Aim");
            }
            else if(stage==5 && (CurrentGolfSwingFilm.Env("FILM_IDLE","0")!="0"&&tick%2==0&&golferView?GolferShots_():true) && ++post>=30){
                int idleTicks=int.Parse(CurrentGolfSwingFilm.Env("FILM_IDLE","0"));
                if(idleTicks<=0){Finish(sawFlight?0:2);return;}
                stage=6;post=0;moves=CurrentGolfSwingFilm.Env("FILM_MOVES","Idle").Split(',');moveIndex=0;moveTicks=idleTicks;
                golferView=(GolferView)typeof(GolfGame).GetField("golfer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);
                golferView.Perform(moves[0],0,moves[0]=="Idle");
            }
            else if(stage==6){
                // EVERYDAY 11-23: the waiting pose and reactions, close up
                if(++post>=moveTicks){moveIndex++;post=0;if(moveIndex>=moves.Length){Finish(sawFlight?0:2);return;}golferView.Perform(moves[moveIndex],0,moves[moveIndex]=="Idle");}
                if(tick%2==0)GolferShots();
            }
            if(tick%2==0){GameCapture.Save(Path.Combine(dir,$"f_{frames:D5}.jpg"),FW,FH);frames++;}
            if(audio){int n=AudioRenderer.GetSampleCountForCaptureFrame();if(n>0){using var b=new NativeArray<float>(n*channels,Allocator.Temp);AudioRenderer.Render(b);sound.AddRange(b);}}
            var ball=GameObject.Find("Ball");var p=ball?ball.transform.position:Vector3.zero;
            trace.WriteLine(string.Join(",",tick,frames,Time.time.ToString("F5",CultureInfo.InvariantCulture),stage,game.Current,game.Swing.Phase,p.x.ToString("F5",CultureInfo.InvariantCulture),p.y.ToString("F5",CultureInfo.InvariantCulture),p.z.ToString("F5",CultureInfo.InvariantCulture),game.PresentationFlightTime.ToString("F5",CultureInfo.InvariantCulture),game.ResultAge.ToString("F5",CultureInfo.InvariantCulture),game.ResultCanContinue,Time.realtimeSinceStartupAsDouble.ToString("F5",CultureInfo.InvariantCulture)));
        }
        void StartAudio(){if(CurrentGolfSwingFilm.Env("FILM_AUDIO","1")=="0")return;channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono?1:2;rate=AudioSettings.outputSampleRate;audio=AudioRenderer.Start();report.audioStarted=audio;}
        void Finish(int code){if(done)return;done=true;trace?.Dispose();if(audio){AudioRenderer.Stop();audio=false;if(sound.Count>0)WriteWav(Path.Combine(dir,"sound.wav"));}
            if(game.LastShot!=null){report.shotDuration=game.LastShot.Duration;report.restX=game.LastShot.Rest.X;report.restD=game.LastShot.Rest.D;report.club=game.LastShot.Club.ToString();}
            report.frames=frames;report.duration=frames/30f;report.sawFlight=sawFlight;report.flightSimulationFrames=flightFrames;report.finalState=game.Current.ToString();report.audioSeconds=rate>0?sound.Count/(float)(rate*channels):0;
            File.WriteAllText(Path.Combine(dir,"film.json"),JsonUtility.ToJson(report,true));
            if(seq!=null&&seqIndex+1<seq.Count){Debug.Log("[CurrentGolfSwingFilm] "+seq[seqIndex].name+" "+JsonUtility.ToJson(report));NextInSequence();return;}
            PlayerPrefs.SetInt("holes",savedHoles);PlayerPrefs.SetString("course",savedCourse);PlayerPrefs.Save();
            Debug.Log("[CurrentGolfSwingFilm] "+JsonUtility.ToJson(report));CurrentGolfSwingFilm.End(code);
        }
        void NextInSequence(){
            seqIndex++;dir=Path.Combine(seqRoot,seq[seqIndex].name);seqDrop=seq[seqIndex].drop;if(seq[seqIndex].hole>0)hole=seq[seqIndex].hole;Directory.CreateDirectory(dir);
            done=false;filming=false;sawFlight=false;stage=0;tick=0;frames=0;wait=0;post=0;flightFrames=0;sound.Clear();
            var wind=report.windMPH;var windDeg=report.windDegrees;report=new Report();
            game.JumpToHole(hole);game.DropBall(DropPoint(game.CurrentHole));
            if(double.TryParse(CurrentGolfSwingFilm.Env("FILM_WIND_MPH",""),NumberStyles.Float,CultureInfo.InvariantCulture,out double windMPH))
                game.SetWind(new Wind(windMPH,double.Parse(CurrentGolfSwingFilm.Env("FILM_WIND_DEGREES","0"),CultureInfo.InvariantCulture)));
            report.windMPH=game.Wind.SpeedMPH;report.windDegrees=game.Wind.DirectionDegrees;report.weather=game.CurrentWeather.ToString();report.compressed=game.CompressRunout;
            report.course=course;report.hole=hole;report.unity=Application.unityVersion;report.graphics=SystemInfo.graphicsDeviceName;
            trace=new StreamWriter(Path.Combine(dir,"trace.csv"));trace.WriteLine("simulationFrame,videoFrame,time,stage,state,swingPhase,ballX,ballY,ballZ,flightTime,resultAge,canContinue,realtime");
        }
        void WriteWav(string path){using var w=new BinaryWriter(File.Create(path));int bytes=sound.Count*2;w.Write("RIFF".ToCharArray());w.Write(36+bytes);w.Write("WAVE".ToCharArray());w.Write("fmt ".ToCharArray());w.Write(16);w.Write((short)1);w.Write((short)channels);w.Write(rate);w.Write(rate*channels*2);w.Write((short)(channels*2));w.Write((short)16);w.Write("data".ToCharArray());w.Write(bytes);foreach(float s in sound)w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s*32767),-32768,32767));}
    }
}
#endif
