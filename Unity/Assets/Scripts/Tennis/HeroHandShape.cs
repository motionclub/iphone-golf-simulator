using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace GolfArcade.Tennis {
 /// Female hand finish (2026-10-19, Adnan: "reshape the hands of the female so they look right everywhere").
 /// The built hand has pencil-thin fingers that taper to a point (distal radius 3.8 mm against ~5.5 mm in the hand reference sheets,
 /// ArtDir/style/alive/hand-reference-2026-10-19). Every finger vertex is moved radially away from its finger's bone axis: a little
 /// at the knuckle, more at the middle joint and most at the tip, so the fingers keep their length and bind pose but get fuller joints
 /// and rounded pads. Topology, weights, UVs, rest/hierarchy and all clips stay exactly as authored; only vertex positions move
 /// (female only; the male hands are untouched). FEMALE_HAND_SHAPE=0 turns it off in the Editor for A/B.
 public static class HeroHandShape {
  static readonly Dictionary<Mesh,Mesh> cache=new();
  /// Radial growth (fraction of the vertex's distance from the finger axis) at the knuckle, middle joint, tip joint and tip.
  public static readonly float[] Fingers=Tuned("FEMALE_FINGER_GAIN",new[]{.30f,.32f,.32f,.40f});   // EVERYDAY 11-23: was .03/.09/.15/.34 (thin fingers with gaps between them)
  /// EVERYDAY 11-23 tuning hook: <NAME>=a,b,c,d replaces a table (Editor and tools; the shipped numbers are the defaults).
  static float[] Tuned(string name,float[] v){var s=Environment.GetEnvironmentVariable(name);if(string.IsNullOrEmpty(s))return v;var p=s.Split(',');if(p.Length!=v.Length)return v;var o=new float[v.Length];for(int i=0;i<o.Length;i++)if(!float.TryParse(p[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out o[i]))return v;return o;}
  public static readonly float[] Thumb={0f,0f,.03f,.08f};
  /// EVERYDAY 11-23 (audit A1, cracks in her palm): only skin that mostly follows a finger is made fuller. From .35 the palm's knuckle skin,
  /// half on the hand bone, was pushed out too, and crossed over itself (holes, a jagged crease) whenever the fingers bent.
  static readonly float[] ShareBand=Tuned("FEMALE_FINGER_SHARE",new[]{.60f,.92f});
  static float ShareLo=>ShareBand[0];static float ShareHi=>ShareBand[1];
  static float Smooth(float a,float b,float x){float t=Mathf.Clamp01((x-a)/(b-a));return t*t*(3-2*t);}
  static int owner0(int v,BoneWeight[] weights){var w=weights[v];return w.weight0>=w.weight1?w.boneIndex0:w.boneIndex1;}
  /// Finger-chain weight share of a vertex (those vertices already have radial normals).
  static float share0(int v,Transform[] palette,BoneWeight[] weights,string side){
   var w=weights[v];int[] idx={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amt={w.weight0,w.weight1,w.weight2,w.weight3};float sum=0;
   for(int k=0;k<4;k++){if(amt[k]<=0||idx[k]<0||idx[k]>=palette.Length||!palette[idx[k]])continue;var n=palette[idx[k]].name;if(n.StartsWith(side)&&(n.Contains("Index")||n.Contains("Middle")||n.Contains("Ring")||n.Contains("Little")||n.Contains("Thumb")))sum+=amt[k];}
   return sum;
  }
  /// WRIST + PALM (10-27, Adnan: "the female character has fucked up wrists/hands, super obvious when she walks ... similar structure to the
  /// male"). Measured on the shipped bodies (work/hands-ball-20261027): her knuckle span index->little is 53 mm against his 94 mm on a hand
  /// only 12 % shorter (93 / 106 mm wrist->middle knuckle), and her wrist is a round rod (width/depth .85) where his is a flat oval (1.25)
  /// flaring into a broad flat palm. So, in the hand's bind frame: each finger chain moves sideways away from the middle finger (index 8,
  /// ring 10, little 14, thumb 10 mm; a sideways move is along the finger's own flexion axis, so every curl in every clip keeps it), the
  /// palm follows the fingers' spread toward the knuckles, and each section from mid forearm to the knuckles is re-proportioned about its
  /// own centre: wrist 1.22 x wide / .86 x deep, palm .82 x deep. Weights, topology, UVs and bones stay as authored.
  public static readonly float[] Spread=Tuned("FEMALE_FINGER_SPREAD",new[]{.002f,.003f,.004f,.008f});   // EVERYDAY 11-23: was 8/10/14/10 mm, which opened a rake of gaps between thin fingers; the fuller fingers fill the knuckle line instead   // index, ring, little, thumb (m)
  public static float[] Wrist(Transform[] palette,Matrix4x4[] bind,BoneWeight[] weights,Vector3[] vertices,Vector3[] normals=null){
#if UNITY_EDITOR
   if(Environment.GetEnvironmentVariable("FEMALE_WRIST_SHAPE")=="0")return null;
#endif
   int N=vertices.Length;var moved=new float[N];var orig=(Vector3[])vertices.Clone();bool any=false;
   foreach(string side in new[]{"Left","Right"}){
    int I(string n)=>Array.FindIndex(palette,b=>b&&b.name==side+n);
    int H=I("Hand"),L=I("LowerArm"),MP=I("MiddleProximal"),IP=I("IndexProximal"),RP=I("RingProximal"),LP=I("LittleProximal"),TI=I("ThumbIntermediate");
    if(H<0||L<0||MP<0||IP<0||RP<0||LP<0||TI<0)continue;
    Vector3 P(int b)=>bind[b].inverse.GetColumn(3);
    Vector3 wr=P(H),mk=P(MP);float hl=(mk-wr).magnitude;var ax=(mk-wr)/hl;
    var lat=Vector3.ProjectOnPlane(P(IP)-P(LP),ax).normalized;var nr=Vector3.Cross(ax,lat);
    float X(Vector3 p)=>Vector3.Dot(p-wr,lat);
    // per-vertex weight on each finger chain, the hand and the forearm
    string[] digits={"Index","Middle","Ring","Little","Thumb"};
    var chain=new int[palette.Length];for(int b=0;b<chain.Length;b++)chain[b]=-1;
    for(int f=0;f<5;f++)foreach(var j in new[]{"Proximal","Intermediate","Distal"}){int b=I(digits[f]+j);if(b>=0)chain[b]=f;}
    float mx=X(mk);
    float Off(int f){if(f==1)return 0;float fx=f==4?X(P(TI)):X(P(f==0?IP:f==2?RP:LP));float amt=f==0?Spread[0]:f==2?Spread[1]:f==3?Spread[2]:Spread[3];return amt*Mathf.Sign(fx-mx);}
    var off=new float[5];for(int f=0;f<5;f++)off[f]=Off(f);
    // knuckle line for the palm field, sorted by lateral position
    var kx=new[]{X(P(LP)),X(P(RP)),X(P(MP)),X(P(IP))};var ko=new[]{off[3],off[2],0f,off[0]};Array.Sort(kx,ko);
    float Field(float x){if(x<=kx[0])return ko[0];for(int i=0;i<3;i++)if(x<=kx[i+1]){float t=(x-kx[i])/Mathf.Max(1e-6f,kx[i+1]-kx[i]);return Mathf.Lerp(ko[i],ko[i+1],t);}return ko[3];}
    var fw=new float[N];var hw=new float[N];var lo=new float[N];var sel=new bool[N];var dd=new float[N];var xx=new float[N];var yy=new float[N];
    for(int v=0;v<N;v++){
     var w=weights[v];int[] idx={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amt={w.weight0,w.weight1,w.weight2,w.weight3};float fs=0,h=0,l=0,o=0;
     for(int k=0;k<4;k++){if(amt[k]<=0||idx[k]<0||idx[k]>=chain.Length)continue;if(idx[k]==H)h+=amt[k];else if(idx[k]==L)l+=amt[k];else if(chain[idx[k]]>=0){fs+=amt[k];o+=amt[k]*off[chain[idx[k]]];}}
     var r=orig[v]-wr;float d=Vector3.Dot(r,ax),x=Vector3.Dot(r,lat),y=Vector3.Dot(r,nr);
     dd[v]=d;xx[v]=x;yy[v]=y;fw[v]=fs;hw[v]=h;lo[v]=o;
     sel[v]=h+l+fs>.9f&&d>-.16f&&x*x+y*y<.09f*.09f;
    }
    // slice centres every 5 mm (a +-2 slice window)
    var sumX=new Dictionary<int,float>();var sumY=new Dictionary<int,float>();var cnt=new Dictionary<int,int>();
    for(int v=0;v<N;v++)if(sel[v]){int b=Mathf.RoundToInt(dd[v]/.005f);sumX.TryGetValue(b,out var a);sumX[b]=a+xx[v];sumY.TryGetValue(b,out var c);sumY[b]=c+yy[v];cnt.TryGetValue(b,out var n);cnt[b]=n+1;}
    (float,float) Centre(int b){float sx=0,sy=0;int n=0;for(int k=b-2;k<=b+2;k++)if(cnt.TryGetValue(k,out var c)){sx+=sumX[k];sy+=sumY[k];n+=c;}return n>0?(sx/n,sy/n):(0,0);}
    float[] at={-.16f,-.10f,-.03f,0f,.03f,.06f,.8f*hl,hl};
    // HER WRIST 2026-11-12 (Adnan, after the walk fixes: "the male arm looks perfect but girl's still lacking"). Measured against his:
    // the 10-27 reshape widened her wrist by 22 %, to 7.1 cm, as wide as his (6.9) on a forearm two thirds the size (8.1 against
    // 12.5 cm), so her forearm never narrowed into a wrist (wrist / palm .91 where his is .57) and the hand read as stuck on the
    // end of a rod. The forearm now tapers into a flat oval wrist narrower than the palm. FEMALE_WRIST_TAPER=0 (Editor) = the 10-27 numbers.
    float[] sl={1,1.06f,1.22f*.97f,1.22f,1.10f,1.00f,1,1};
    float[] sd={1,.95f,.86f,.86f,.86f,.82f,.88f,1};
    if(Environment.GetEnvironmentVariable("FEMALE_WRIST_TAPER")!="0"){sl=new[]{1,.97f,.89f,.88f,1.14f,1.06f,1,1};sd=new[]{1,.93f,.76f,.72f,.78f,.80f,.88f,1};}
    float Interp(float[] ys,float x){x=Mathf.Clamp(x,at[0],at[at.Length-1]);for(int i=0;i<at.Length-1;i++)if(x<=at[i+1]){float t=(x-at[i])/Mathf.Max(1e-6f,at[i+1]-at[i]);return Mathf.Lerp(ys[i],ys[i+1],t);}return ys[ys.Length-1];}
    for(int v=0;v<N;v++){
     if(!sel[v])continue;
     float d=dd[v],x=xx[v],y=yy[v];
     float shift=lo[v]+Mathf.Clamp01(hw[v])*(1-Mathf.Clamp01(fw[v]))*Field(x)*Smooth(.05f*hl,.85f*hl,d);
     float k=1-Mathf.Clamp01(fw[v]*1.6f);
     var (cx,cy)=Centre(Mathf.RoundToInt(d/.005f));
     float gx=1+(Interp(sl,d)-1)*k,gy=1+(Interp(sd,d)-1)*k;
     float nx=cx+(x-cx)*gx+shift,ny=cy+(y-cy)*gy;
     // the authored normal through the same section stretch (inverse transpose): no recalculation, so the forearm's UV seam keeps one normal
     if(normals!=null&&normals.Length==N){var n0=normals[v];normals[v]=(ax*Vector3.Dot(n0,ax)+lat*(Vector3.Dot(n0,lat)/gx)+nr*(Vector3.Dot(n0,nr)/gy)).normalized;}
     var to=wr+ax*d+lat*nx+nr*ny;moved[v]=(to-orig[v]).magnitude;vertices[v]=to;if(moved[v]>1e-5f)any=true;
    }
   }
   if(any){float mx2=0;int n2=0;foreach(var m in moved){if(m>1e-5f)n2++;mx2=Mathf.Max(mx2,m);}Debug.Log("[HeroHandShape] Female wrist+palm reshape: vertices="+n2+" max="+(mx2*1000f).ToString("F1")+" mm");}
   return any?moved:null;
  }

  /// Subdivided bodies: vertex count -> (authored count, the two authored ends of each appended vertex). Covers keyed by authored index
  /// triplets (KitV2 hide lists) find a new triangle's parent with ParentKey; per-vertex data of the authored count still fits the first part.
  public static readonly Dictionary<int,(int orig,int[] ea,int[] eb)> Subdivided=new();
  public static bool ParentKey(int vertexCount,int a,int b,int c,Func<int,int,int,long> key,out long parent){
   parent=0;if(!Subdivided.TryGetValue(vertexCount,out var s))return false;
   var set=new HashSet<int>();foreach(int v in new[]{a,b,c}){if(v<s.orig)set.Add(v);else{int i=v-s.orig;if(i>=s.ea.Length)return false;set.Add(s.ea[i]);set.Add(s.eb[i]);}}
   if(set.Count!=3)return false;var x=new int[3];set.CopyTo(x);parent=key(x[0],x[1],x[2]);return true;
  }
  /// The authored vertex count of a (possibly subdivided) body.
  public static int AuthoredCount(int vertexCount)=>Subdivided.TryGetValue(vertexCount,out var s)?s.orig:vertexCount;

  static bool RoundMid=>Environment.GetEnvironmentVariable("FEMALE_FINGER_ROUND")=="1";
  static Mesh SubdivideFingers(Mesh m,Transform[] palette){
   var bind=m.bindposes;var V=m.vertices;var N=m.normals;var T=m.tangents;var W=m.boneWeights;var C=m.colors;int n0=V.Length;
   bool hasN=N!=null&&N.Length==n0,hasT=T!=null&&T.Length==n0,hasC=C!=null&&C.Length==n0;
   // finger chains (both hands): polylines from the bind pose, and each vertex's chain + share
   var chains=new List<(int[] ids,Vector3[] pts)>();
   foreach(string side in new[]{"Left","Right"})foreach(string f in new[]{"Index","Middle","Ring","Little","Thumb"}){
    var ids=new[]{"Proximal","Intermediate","Distal"}.Select(j=>Array.FindIndex(palette,b=>b&&b.name==side+f+j)).ToArray();if(ids.Any(i=>i<0||i>=bind.Length))continue;
    Vector3 a=bind[ids[0]].inverse.GetColumn(3),b2=bind[ids[1]].inverse.GetColumn(3),c=bind[ids[2]].inverse.GetColumn(3);var d=(c-b2).normalized;
    chains.Add((ids,new[]{a,b2,c,c+d*Mathf.Max(.012f,(c-b2).magnitude*.8f)}));
   }
   var boneChain=new Dictionary<int,int>();for(int ci=0;ci<chains.Count;ci++)foreach(int b in chains[ci].ids)boneChain[b]=ci;
   var owner=new int[n0];var share=new float[n0];
   for(int v=0;v<n0;v++){owner[v]=-1;var w=W[v];var acc=new Dictionary<int,float>();
    void Add(int bi,float x){if(x>0&&boneChain.TryGetValue(bi,out var ci)){acc.TryGetValue(ci,out var y);acc[ci]=y+x;}}
    Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
    foreach(var kv in acc)if(kv.Value>share[v]){share[v]=kv.Value;owner[v]=kv.Key;}}
   // the bending part only: from the knuckle to a little past the tip joint (the tip's dome and the thumb stay as built: splitting their
   // small triangles left speckled, faceted tips)
   var tipStop=new float[chains.Count];for(int ci=0;ci<chains.Count;ci++){var pts=chains[ci].pts;tipStop[ci]=(pts[2]-pts[0]).magnitude*.5f+(pts[1]-pts[0]).magnitude*.5f;}
   bool Bending(int v){if(owner[v]<0)return false;var pts=chains[owner[v]].pts;var ab=pts[2]-pts[0];float t=Vector3.Dot(V[v]-pts[0],ab.normalized);return t<=Mathf.Max((pts[1]-pts[0]).magnitude+(pts[2]-pts[1]).magnitude*1.0f+(pts[3]-pts[2]).magnitude*.30f,0);}
   bool Finger(int v)=>share[v]>=.5f&&owner[v]>=0&&!palette[chains[owner[v]].ids[0]].name.Contains("Thumb")&&Bending(v);
   Vector3Int PK(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*1e5f),Mathf.RoundToInt(p.y*1e5f),Mathf.RoundToInt(p.z*1e5f));
   (Vector3Int,Vector3Int) EK(int a,int b){var ka=PK(V[a]);var kb=PK(V[b]);return ka.x<kb.x||ka.x==kb.x&&(ka.y<kb.y||ka.y==kb.y&&ka.z<=kb.z)?(ka,kb):(kb,ka);}
   int subs=m.subMeshCount;var tris=new int[subs][];for(int sm=0;sm<subs;sm++)tris[sm]=m.GetTriangles(sm);
   // edges to split: every edge of a triangle whose three corners are finger skin (by position, so both sides of a UV seam split alike)
   var split=new HashSet<(Vector3Int,Vector3Int)>();
   for(int sm=0;sm<subs;sm++){var t=tris[sm];for(int i=0;i<t.Length;i+=3)if(Finger(t[i])&&Finger(t[i+1])&&Finger(t[i+2])){split.Add(EK(t[i],t[i+1]));split.Add(EK(t[i+1],t[i+2]));split.Add(EK(t[i+2],t[i]));}}
   if(split.Count==0)return m;
   // midpoints, one per index pair
   var mid=new Dictionary<long,int>();var ea=new List<int>();var eb=new List<int>();
   var nv=new List<Vector3>(V);var nn=hasN?new List<Vector3>(N):null;var nt=hasT?new List<Vector4>(T):null;var nc=hasC?new List<Color>(C):null;var nw=new List<BoneWeight>(W);
   var uvCh=new List<(int ch,int dim,List<Vector4> data)>();
   for(int ch=0;ch<8;ch++){var attr=(UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0+ch);if(!m.HasVertexAttribute(attr))continue;var l=new List<Vector4>();m.GetUVs(ch,l);if(l.Count==n0)uvCh.Add((ch,m.GetVertexAttributeDimension(attr),l));}
   BoneWeight Mix(BoneWeight a,BoneWeight b){var map=new Dictionary<int,float>();void A(int i,float x){if(x<=0)return;map.TryGetValue(i,out var y);map[i]=y+x*.5f;}
    A(a.boneIndex0,a.weight0);A(a.boneIndex1,a.weight1);A(a.boneIndex2,a.weight2);A(a.boneIndex3,a.weight3);A(b.boneIndex0,b.weight0);A(b.boneIndex1,b.weight1);A(b.boneIndex2,b.weight2);A(b.boneIndex3,b.weight3);
    var top=map.OrderByDescending(k=>k.Value).Take(4).ToArray();float s=top.Sum(k=>k.Value);var o=new BoneWeight();
    if(top.Length>0){o.boneIndex0=top[0].Key;o.weight0=top[0].Value/s;}if(top.Length>1){o.boneIndex1=top[1].Key;o.weight1=top[1].Value/s;}if(top.Length>2){o.boneIndex2=top[2].Key;o.weight2=top[2].Value/s;}if(top.Length>3){o.boneIndex3=top[3].Key;o.weight3=top[3].Value/s;}return o;}
   (Vector3 at,float r) Axis(int ci,Vector3 p){var pts=chains[ci].pts;float best=float.MaxValue;Vector3 at=pts[0];for(int s=0;s<3;s++){var a=pts[s];var ab=pts[s+1]-a;float t=Mathf.Clamp01(Vector3.Dot(p-a,ab)/Mathf.Max(1e-8f,ab.sqrMagnitude));var q=a+ab*t;float d=(p-q).sqrMagnitude;if(d<best){best=d;at=q;}}return(at,Mathf.Sqrt(best));}
   bool Shaft(int ci,Vector3 p){var pts=chains[ci].pts;var ab=pts[2]-pts[0];float t=Vector3.Dot(p-pts[0],ab)/Mathf.Max(1e-8f,ab.sqrMagnitude);return t>.05f&&t<.97f;}
   int Mid(int a,int b){
    long key=a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;if(mid.TryGetValue(key,out int i))return i;
    var p=.5f*(V[a]+V[b]);
    // round the midpoint onto the finger: the ends' mean distance from the finger's axis
    // (along the shaft only: the tip's dome is not a sphere about the bone line, and pushing it there folded the tip over itself; at most 1.5 mm)
    if(RoundMid&&Finger(a)&&Finger(b)&&owner[a]==owner[b]&&Shaft(owner[a],p)){var (q,_)=Axis(owner[a],p);var ra=Axis(owner[a],V[a]).r;var rb=Axis(owner[a],V[b]).r;var off=p-q;if(off.sqrMagnitude>1e-10f){var to=q+off.normalized*(.5f*(ra+rb));p+=Vector3.ClampMagnitude(to-p,.0015f);}}
    i=nv.Count;nv.Add(p);ea.Add(a);eb.Add(b);mid[key]=i;
    if(hasN)nn.Add((N[a]+N[b]).normalized);if(hasT){var tt=T[a]+T[b];var t3=((Vector3)tt).normalized;nt.Add(new Vector4(t3.x,t3.y,t3.z,T[a].w));}
    if(hasC)nc.Add(Color.Lerp(C[a],C[b],.5f));nw.Add(Mix(W[a],W[b]));
    foreach(var u in uvCh)u.data.Add(.5f*(u.data[a]+u.data[b]));
    return i;}
   var outTris=new List<int>[subs];int splitTris=0;
   for(int sm=0;sm<subs;sm++){var t=tris[sm];var o=new List<int>(t.Length+t.Length/2);outTris[sm]=o;
    for(int i=0;i<t.Length;i+=3){
     int a=t[i],b=t[i+1],c=t[i+2];bool sab=split.Contains(EK(a,b)),sbc=split.Contains(EK(b,c)),sca=split.Contains(EK(c,a));int k=(sab?1:0)+(sbc?1:0)+(sca?1:0);
     if(k==0){o.Add(a);o.Add(b);o.Add(c);continue;}
     splitTris++;
     // rotate so the split edges come first: (x,y,z) with xy split (and yz, then zx)
     int x=a,y=b,z=c;bool s1=sab,s2=sbc,s3=sca;
     for(int r=0;r<3&&!(s1&&(k==1||s2));r++){int tx=x;x=y;y=z;z=tx;bool ts=s1;s1=s2;s2=s3;s3=ts;}
     if(k==3){int mxy=Mid(x,y),myz=Mid(y,z),mzx=Mid(z,x);o.AddRange(new[]{x,mxy,mzx,mxy,y,myz,mzx,myz,z,mxy,myz,mzx});}
     else if(k==1){int mxy=Mid(x,y);o.AddRange(new[]{x,mxy,z,mxy,y,z});}
     else{int mxy=Mid(x,y),myz=Mid(y,z);o.AddRange(new[]{mxy,y,myz,x,mxy,myz,x,myz,z});}
    }}
   var r2=UnityEngine.Object.Instantiate(m);r2.name=m.name;r2.hideFlags=HideFlags.DontSave;
   if(nv.Count>65535)r2.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
   // blend shapes: the appended vertices take their ends' mean delta
   var shapes=new List<(string name,float w,Vector3[] d,Vector3[] dn,Vector3[] dt)>();
   for(int sh=0;sh<m.blendShapeCount;sh++)for(int fr=0;fr<m.GetBlendShapeFrameCount(sh);fr++){
    var d=new Vector3[n0];var dn=new Vector3[n0];var dt=new Vector3[n0];m.GetBlendShapeFrameVertices(sh,fr,d,dn,dt);
    Array.Resize(ref d,nv.Count);Array.Resize(ref dn,nv.Count);Array.Resize(ref dt,nv.Count);
    for(int i=0;i<ea.Count;i++){int a=ea[i],b=eb[i],j=n0+i;d[j]=.5f*(d[a]+d[b]);dn[j]=.5f*(dn[a]+dn[b]);dt[j]=.5f*(dt[a]+dt[b]);}
    shapes.Add((m.GetBlendShapeName(sh),m.GetBlendShapeFrameWeight(sh,fr),d,dn,dt));}
   r2.ClearBlendShapes();
   r2.SetVertices(nv);if(hasN)r2.SetNormals(nn);if(hasT)r2.SetTangents(nt);if(hasC)r2.SetColors(nc);
   foreach(var u in uvCh){if(u.dim==2)r2.SetUVs(u.ch,u.data.Select(q=>(Vector2)q).ToList());else if(u.dim==3)r2.SetUVs(u.ch,u.data.Select(q=>(Vector3)q).ToList());else r2.SetUVs(u.ch,u.data);}
   // joint bands on the finer finger: each finger vertex past the knuckle follows the proximal / middle / tip bones by its place along the finger
   float band=1f;var bs=Environment.GetEnvironmentVariable("FEMALE_FINGER_BLEND");if(!string.IsNullOrEmpty(bs))float.TryParse(bs,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out band);
   int banded=0;
   if(band>0)for(int v=0;v<nv.Count;v++){
    var w=nw[v];int[] bi={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] bw={w.weight0,w.weight1,w.weight2,w.weight3};
    int ci=-1;float own=0;for(int q=0;q<4;q++)if(bw[q]>0&&boneChain.TryGetValue(bi[q],out var c2)){if(ci<0)ci=c2;if(c2==ci)own+=bw[q];}
    if(ci<0||own<.5f)continue;var ids=chains[ci].ids;var pts=chains[ci].pts;
    float L0=(pts[1]-pts[0]).magnitude,L1=(pts[2]-pts[1]).magnitude,L2=(pts[3]-pts[2]).magnitude;
    float h1=.38f*band*Mathf.Min(L0,L1),h2=.38f*band*Mathf.Min(L1,L2);
    float best=float.MaxValue,s0=0,acc=0;for(int sg=0;sg<3;sg++){var a=pts[sg];var ab=pts[sg+1]-a;float t=Mathf.Clamp01(Vector3.Dot(nv[v]-a,ab)/Mathf.Max(1e-8f,ab.sqrMagnitude));float dd=(nv[v]-(a+ab*t)).sqrMagnitude;if(dd<best){best=dd;s0=acc+t*ab.magnitude;}acc+=ab.magnitude;}
    float j1=L0,j2=L0+L1;if(s0<j1-h1)continue;   // the knuckle's own hand / proximal blend stays as authored
    float u1=Smooth(j1-h1,j1+h1,s0),u2=Smooth(j2-h2,j2+h2,s0);float wp=1-u1,wi=u1*(1-u2),wd=u1*u2;
    var map=new Dictionary<int,float>();var chainSet=new HashSet<int>(ids);for(int q=0;q<4;q++){if(bw[q]<=0||chainSet.Contains(bi[q]))continue;map.TryGetValue(bi[q],out var y);map[bi[q]]=y+bw[q];}
    if(wp>1e-3f)map[ids[0]]=own*wp;if(wi>1e-3f)map[ids[1]]=own*wi;if(wd>1e-3f)map[ids[2]]=own*wd;
    var top=map.OrderByDescending(k=>k.Value).Take(4).ToArray();float sum=top.Sum(k=>k.Value);if(sum<=0)continue;var o=new BoneWeight();
    if(top.Length>0){o.boneIndex0=top[0].Key;o.weight0=top[0].Value/sum;}if(top.Length>1){o.boneIndex1=top[1].Key;o.weight1=top[1].Value/sum;}if(top.Length>2){o.boneIndex2=top[2].Key;o.weight2=top[2].Value/sum;}if(top.Length>3){o.boneIndex3=top[3].Key;o.weight3=top[3].Value/sum;}
    nw[v]=o;banded++;}
   // smooth normals over the refined finger skin (area-weighted face normals, summed per position so a UV seam keeps one normal): the
   // midpoints' averaged normals left every split triangle shaded on its own (a dark herringbone along each finger)
   if(hasN){
    var refined=new HashSet<int>();var acc=new Dictionary<Vector3Int,Vector3>();
    for(int sm=0;sm<subs;sm++){var o=outTris[sm];for(int i=0;i<o.Count;i+=3){int a=o[i],b=o[i+1],c=o[i+2];if(a<n0&&b<n0&&c<n0)continue;
      var fn=Vector3.Cross(nv[b]-nv[a],nv[c]-nv[a]);foreach(int q in new[]{a,b,c}){refined.Add(q);var k=PK(nv[q]);acc.TryGetValue(k,out var y);acc[k]=y+fn;}}}
    foreach(int q in refined){var k=PK(nv[q]);if(acc.TryGetValue(k,out var y)&&y.sqrMagnitude>1e-14f){var sm2=y.normalized;nn[q]=q<n0?Vector3.Slerp(nn[q].normalized,sm2,.85f).normalized:sm2;}}
    r2.SetNormals(nn);
   }
   r2.boneWeights=nw.ToArray();r2.bindposes=bind;
   r2.subMeshCount=subs;for(int sm=0;sm<subs;sm++)r2.SetTriangles(outTris[sm],sm,false);
   foreach(var sh in shapes)r2.AddBlendShapeFrame(sh.name,sh.w,sh.d,sh.dn,sh.dt);
   r2.RecalculateBounds();
   Subdivided[nv.Count]=(n0,ea.ToArray(),eb.ToArray());
   Debug.Log($"[HeroHandShape] fingers subdivided: triangles {splitTris} split, vertices {n0} -> {nv.Count}; joint bands on {banded} vertices");
   return r2;
  }
  public static Mesh Prepare(SkinnedMeshRenderer body,bool female) {
   var source=body?body.sharedMesh:null;
   if(!female||!source||!source.isReadable||source.name.Contains("(hand shape)"))return source;
#if UNITY_EDITOR
   if(Environment.GetEnvironmentVariable("FEMALE_HAND_SHAPE")=="0")return source;
#endif
   if(cache.TryGetValue(source,out var done)&&done)return done;
   var palette=body.bones;var bind=source.bindposes;var weights=source.boneWeights;var vertices=source.vertices;var normals=source.normals;int moved=0,shaded=0;float maxMove=0;
   // EVERYDAY 11-23 (audit A1): the rewritten finger / palm normals opened slits along every UV seam of her hand once the skin passes
   // that follow moved the surface along them (holes over the palm, thumb web, finger bases). The authored normals stay; the fuller
   // geometry shades well with them. FEMALE_HAND_NORMALS=1 brings the 10-19 normals back.
   bool smoothNormals=normals!=null&&normals.Length==vertices.Length&&Environment.GetEnvironmentVariable("FEMALE_HAND_NORMALS")=="1";
#if UNITY_EDITOR
   if(Environment.GetEnvironmentVariable("FEMALE_HAND_NORMALS")=="0")smoothNormals=false;
#endif
   foreach(string side in new[]{"Left","Right"}) {
    var chains=new List<(string name,int[] ids,float[] gain)>();
    foreach(string finger in new[]{"Index","Middle","Ring","Little","Thumb"}) {
     var ids=new[]{"Proximal","Intermediate","Distal"}.Select(j=>Array.FindIndex(palette,b=>b&&b.name==side+finger+j)).ToArray();
     if(ids.Any(i=>i<0))continue;chains.Add((finger,ids,finger=="Thumb"?Thumb:Fingers));
    }
    var owner=new int[vertices.Length];var share=new float[vertices.Length];
    for(int v=0;v<vertices.Length;v++){
     owner[v]=-1;var w=weights[v];int[] idx={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amt={w.weight0,w.weight1,w.weight2,w.weight3};
     for(int c=0;c<chains.Count;c++){float sum=0;for(int k=0;k<4;k++)if(amt[k]>0&&Array.IndexOf(chains[c].ids,idx[k])>=0)sum+=amt[k];if(sum>share[v]){share[v]=sum;owner[v]=c;}}
    }
    for(int c=0;c<chains.Count;c++) {
     if(Environment.GetEnvironmentVariable("HAND_SHAPE_FINGERS")=="0")break;
     var ids=chains[c].ids;var gain=chains[c].gain;
     Vector3 P0=bind[ids[0]].inverse.GetColumn(3),P1=bind[ids[1]].inverse.GetColumn(3),P2=bind[ids[2]].inverse.GetColumn(3);
     var dist=(P2-P1).normalized;float tip=.012f;
     for(int v=0;v<vertices.Length;v++)if(owner[v]==c&&share[v]>.5f)tip=Mathf.Max(tip,Vector3.Dot(vertices[v]-P2,dist));
     tip=Mathf.Min(tip,.030f);Vector3 P3=P2+dist*tip;
     Vector3[] pts={P0,P1,P2,P3};
     for(int v=0;v<vertices.Length;v++) {
      if(owner[v]!=c||share[v]<ShareLo)continue;
      // closest point on the finger's polyline, and the gain there
      float best=float.MaxValue;Vector3 at=P0;float g=0;
      for(int s=0;s<3;s++){
       var a=pts[s];var ab=pts[s+1]-a;float t=Mathf.Clamp01(Vector3.Dot(vertices[v]-a,ab)/Mathf.Max(1e-8f,ab.sqrMagnitude));var p=a+ab*t;float d=(vertices[v]-p).sqrMagnitude;
       if(d<best){best=d;at=p;float u=s==2?t*t*(3-2*t)*.85f+t*.15f:t;g=Mathf.Lerp(gain[s],gain[s+1],u);}
      }
      float blend=Smooth(ShareLo,ShareHi,share[v]);float amount=g*blend;
      var r=vertices[v]-at;var to=at+r*(1+amount);maxMove=Mathf.Max(maxMove,(to-vertices[v]).magnitude);vertices[v]=to;if(amount>1e-4f)moved++;
      // the finger is a cylinder with a domed tip: its surface normal is the radial direction from the axis (the tip's dome, from the tip point),
      // blended with the authored normal where the finger joins the palm, so the finger shades round instead of in flat facets
      if(smoothNormals&&r.sqrMagnitude>1e-10f){var radial=r.normalized;float k=.9f*Smooth(.5f,.9f,share[v]);normals[v]=Vector3.Slerp(normals[v].normalized,radial,k).normalized;shaded++;}
     }
    }
   }
#if UNITY_EDITOR
   if(Environment.GetEnvironmentVariable("HAND_SHAPE_LOG")=="1"){
    // bind-pose bend of each finger joint (deg), from the bone heads in the bind pose: how cupped the rest hand is
    foreach(string side in new[]{"Right"}){
     int H=Array.FindIndex(palette,b=>b&&b.name==side+"Hand");if(H<0)continue;Vector3 Hd=bind[H].inverse.GetColumn(3);var sb=new System.Text.StringBuilder("[HeroHandShape] bind bend "+side+": ");
     foreach(string f in new[]{"Index","Middle","Ring","Little","Thumb"}){
      var q=new[]{"Proximal","Intermediate","Distal"}.Select(j=>Array.FindIndex(palette,b=>b&&b.name==side+f+j)).ToArray();if(q.Any(i=>i<0))continue;
      Vector3 a=bind[q[0]].inverse.GetColumn(3),b2=bind[q[1]].inverse.GetColumn(3),c=bind[q[2]].inverse.GetColumn(3);
      sb.Append(f+" "+Vector3.Angle(a-Hd,b2-a).ToString("F0")+"/"+Vector3.Angle(b2-a,c-b2).ToString("F0")+"  ");
     }
     Debug.Log(sb.ToString());
    }
   }
#endif
   // PALM (10-19 r3, Adnan: "fix the thumb and the palm so it looks like a regular hand"): the palm was flat with the thumb tacked onto its edge. A soft
   // thenar pad (the muscle at the thumb's base, along the thumb's metacarpal) is raised on the palm side, and a lower hypothenar pad on the little-finger edge.
   int pads=0;bool padsOn=Environment.GetEnvironmentVariable("HAND_SHAPE_PADS")!="0";
   // EVERYDAY 11-23 (audit A1, "dark hole at her thumb"): the pad push below scaled with each vertex's own normal, and the vertices along a UV /
   // shading seam share a position but not a normal, so the two sides of every seam moved apart and the skin tore open (holes and
   // slivers over her palm, thumb web and inner wrist). The facing is now read from one welded normal per position.
   var welded=new Vector3[vertices.Length];
   if(normals!=null&&normals.Length==vertices.Length){
    var sum=new Dictionary<Vector3Int,Vector3>();Vector3Int Key(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*1e5f),Mathf.RoundToInt(p.y*1e5f),Mathf.RoundToInt(p.z*1e5f));
    for(int v=0;v<vertices.Length;v++){var k=Key(vertices[v]);sum.TryGetValue(k,out var a);sum[k]=a+normals[v].normalized;}
    for(int v=0;v<vertices.Length;v++)welded[v]=sum[Key(vertices[v])].normalized;
   }
   foreach(string side in new[]{"Left","Right"}) {
    int H=Array.FindIndex(palette,b=>b&&b.name==side+"Hand"),TP=Array.FindIndex(palette,b=>b&&b.name==side+"ThumbProximal"),TI=Array.FindIndex(palette,b=>b&&b.name==side+"ThumbIntermediate");
    int MP=Array.FindIndex(palette,b=>b&&b.name==side+"MiddleProximal"),IP=Array.FindIndex(palette,b=>b&&b.name==side+"IndexProximal"),LP=Array.FindIndex(palette,b=>b&&b.name==side+"LittleProximal");
    int ID=Array.FindIndex(palette,b=>b&&b.name==side+"IndexDistal");
    if(H<0||TP<0||TI<0||MP<0||IP<0||LP<0||ID<0)continue;
    Vector3 hd=bind[H].inverse.GetColumn(3),tp=bind[TP].inverse.GetColumn(3),ti=bind[TI].inverse.GetColumn(3),mp=bind[MP].inverse.GetColumn(3),ip=bind[IP].inverse.GetColumn(3),lp=bind[LP].inverse.GetColumn(3);
    var along=(mp-hd).normalized;var lat=(ip-lp).normalized;var n=Vector3.Cross(along,lat).normalized;
    // the palm side is where the cupped fingers curl to
    Vector3 curl=(Vector3)bind[ID].inverse.GetColumn(3)-ip;var palmDir=Vector3.Dot(curl,n)>=0?n:-n;
    Vector3 thenar=Vector3.Lerp(tp,ti,.45f),hypo=Vector3.Lerp(hd,lp,.6f);
    for(int v=0;v<vertices.Length;v++){
     var w=weights[v];int[] idx={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amt={w.weight0,w.weight1,w.weight2,w.weight3};float h=0;
     for(int k=0;k<4;k++)if(amt[k]>0&&(idx[k]==H||idx[k]==TP))h+=amt[k];
     if(!padsOn||h<.4f||share0(v,palette,weights,side)>.3f&&Array.IndexOf(new[]{TP},owner0(v,weights))<0)continue;
     float face=normals!=null&&normals.Length==vertices.Length?Smooth(0f,.35f,Vector3.Dot(welded[v],palmDir)):1f;if(face<=0)continue;
     Vector3 d1=vertices[v]-thenar;d1-=palmDir*Vector3.Dot(d1,palmDir);Vector3 d2=vertices[v]-hypo;d2-=palmDir*Vector3.Dot(d2,palmDir);
     float push=.0050f*Mathf.Exp(-d1.sqrMagnitude/(2*.017f*.017f))+.0028f*Mathf.Exp(-d2.sqrMagnitude/(2*.016f*.016f));
     push*=face*Smooth(.4f,.8f,h);if(push<1e-5f)continue;
     vertices[v]+=palmDir*push;pads++;maxMove=Mathf.Max(maxMove,push);
    }
   }
   Debug.Log("[HeroHandShape] palm pads vertices="+pads);
   // after the finger fullness (it measures from each finger's bone axis) and the palm pads: the wrist + palm re-proportion and the finger spread
   Wrist(palette,bind,weights,vertices,smoothNormals?normals:null);
   // EVERYDAY 11-23 (audit A1): every step above moves a vertex by its own weights / normal, and the copies of one point along a UV or
   // shading seam do not always carry the same ones, so the seams opened (holes and slivers over her palm, thumb web and inner wrist).
   // Points that were one point in the authored mesh are put back together at their average.
   {
    var src=source.vertices;var groups=new Dictionary<Vector3Int,List<int>>();
    Vector3Int Key(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*1e5f),Mathf.RoundToInt(p.y*1e5f),Mathf.RoundToInt(p.z*1e5f));
    for(int v=0;v<src.Length;v++){var k=Key(src[v]);if(!groups.TryGetValue(k,out var l))groups[k]=l=new List<int>(2);l.Add(v);}
    int rejoined=0;float worst=0;
    foreach(var l in groups.Values){
     if(l.Count<2)continue;var avg=Vector3.zero;foreach(int v in l)avg+=vertices[v];avg/=l.Count;
     foreach(int v in l){float gap=(vertices[v]-avg).magnitude;if(gap>1e-5f){worst=Mathf.Max(worst,gap);rejoined++;}vertices[v]=avg;}
    }
    Debug.Log("[HeroHandShape] seams rejoined: vertices="+rejoined+" widest gap="+(worst*2000f).ToString("F1")+" mm");
   }
   done=UnityEngine.Object.Instantiate(source);done.name=source.name+" (hand shape)";done.hideFlags=HideFlags.DontSave;done.vertices=vertices;
   if(smoothNormals){
    // the palm, back of the hand and wrist: the angle-weighted smooth normal of the new surface replaces the authored one (it shaded in flat
    // facets on this coarse mesh), fading back to the authored normal toward the forearm so the wrist seam keeps matching
    var calc=UnityEngine.Object.Instantiate(done);calc.RecalculateNormals();var smooth=calc.normals;UnityEngine.Object.DestroyImmediate(calc);
    int smoothed=0;
    foreach(string side in new[]{"Left","Right"}) {
     int hand=Array.FindIndex(palette,b=>b&&b.name==side+"Hand");int lower=Array.FindIndex(palette,b=>b&&b.name==side+"LowerArm");if(hand<0)continue;
     for(int v=0;v<vertices.Length;v++){
      var w=weights[v];int[] idx={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};float[] amt={w.weight0,w.weight1,w.weight2,w.weight3};float h=0;
      for(int k=0;k<4;k++)if(amt[k]>0&&idx[k]==hand)h+=amt[k];
      float k2=Smooth(.25f,.75f,h)*.85f;
      if(k2<=.01f||share0(v,palette,weights,side)>.35f)continue;
      normals[v]=Vector3.Slerp(normals[v].normalized,smooth[v].normalized,k2).normalized;smoothed++;
     }
    }
    // EVERYDAY 11-23 (audit A1, cracks over her palm, thumb web and finger bases): the copies of one point along a UV seam came out of the
    // steps above with different normals (each step reads its own copy's weights / facing), and the skin passes that follow move the surface
    // along its normal, so every such seam opened into a slit. Copies that shared a normal in the authored mesh share one again.
    {
     var srcV=source.vertices;var srcN=source.normals;var groups=new Dictionary<Vector3Int,List<int>>();
     Vector3Int Key(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*1e5f),Mathf.RoundToInt(p.y*1e5f),Mathf.RoundToInt(p.z*1e5f));
     for(int v=0;v<srcV.Length;v++){var k=Key(srcV[v]);if(!groups.TryGetValue(k,out var l))groups[k]=l=new List<int>(2);l.Add(v);}
     int rejoinedN=0;
     foreach(var l in groups.Values){
      if(l.Count<2)continue;
      for(int i=0;i<l.Count;i++){
       var same=new List<int>{l[i]};for(int j=0;j<l.Count;j++)if(j!=i&&Vector3.Dot(srcN[l[i]].normalized,srcN[l[j]].normalized)>.9998f)same.Add(l[j]);
       if(same.Count<2)continue;var avg=Vector3.zero;foreach(int v in same)avg+=normals[v].normalized;if(avg.sqrMagnitude<1e-10f)continue;avg.Normalize();
       if((normals[l[i]].normalized-avg).sqrMagnitude>1e-8f)rejoinedN++;normals[l[i]]=avg;
      }
     }
     Debug.Log("[HeroHandShape] seam normals rejoined="+rejoinedN);
    }
    done.normals=normals;Debug.Log("[HeroHandShape] smooth palm/back normals="+smoothed);
   }
   // EVERYDAY 11-23 round 2 (audit A2: her fists and every bent finger crushed into twisted ribbons, even under a plain 45 degree hinge
   // bend with no game code: work/everyday-audit-1123/film/purehinge*.jpg). Her finger skin is half his radius and has about half his
   // vertices, with joints between edge loops (her ring finger's middle joint has no vertex within 3 mm), so a bent joint folds flat.
   // One level of subdivision on her finger triangles (new vertices APPENDED: every authored index and the data keyed by it stays valid),
   // midpoints rounded onto the finger, then each joint's skin blended over a band. FEMALE_FINGER_SUBDIV=1 on (off by default, see below).
   // (OFF by default, 11-23: the blended midpoints sag under linear skinning and the bent fingers read as braided; her hand needs a
   // remodel with real knuckle loops instead. FEMALE_FINGER_SUBDIV=1 turns it on for that comparison.)
   if(Environment.GetEnvironmentVariable("FEMALE_FINGER_SUBDIV")=="1")done=SubdivideFingers(done,palette);
   done.RecalculateBounds();cache[source]=done;
   Debug.Log("[HeroHandShape] Female hands: fuller fingers, vertices moved="+moved+" shaded="+shaded+" maxMove="+(maxMove*1000f).ToString("F2")+" mm; topology, weights, UVs and rest retained");
   return done;
  }
 }
}
