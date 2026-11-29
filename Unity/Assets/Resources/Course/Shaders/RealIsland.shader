// map-polish wildisles2 (11-24): the far Wild Isles island (WildIslesBackdrop). Steep faces take the rock scan
// triplanar, flats and ledges carry jungle canopy (the leaf scan at crown scale over a crown-and-gap pattern), wet dark
// streaks run under the falls, a pale sand/rock band sits at the waterline. It carries its own aerial perspective (it
// stands 400-800 yd out and the game's distance fog is going away): it fades toward the photographed sky's colour along
// the same view direction near the horizon.
// Vertex colour: R wet streak under a fall, G beach band, B forced bare rock, A canopy density bias.
Shader "GolfArcade/RealIsland"
{
 Properties {
  _RockMap("Rock scan",2D)="grey"{}
  _RockNormal("Rock normal",2D)="bump"{}
  _LeafMap("Leaf scan",2D)="grey"{}
  _RockTint("Rock tint (linear gain)",Color)=(1,1,1,1)
  _LeafTint("Canopy tint (linear gain)",Color)=(1,1,1,1)
  _Haze("Aerial perspective (yards to 63%)",Float)=1600
  _HazeMax("Aerial perspective max",Range(0,1))=.6
  _IgnoreVC("Ignore vertex colour (borrowed meshes)",Float)=0
  _Veg("Vegetation amount",Range(0,1))=1
  _Relief("Canopy crown relief (snow: low)",Range(0,1))=1
  _VegSlope("Steepest normal.y the cover holds on",Range(0,1))=.18
  _Cling("Cover clinging to faces",Range(0,1))=.95
  _RockScale("Rock detail scale (tiles per 11 yd)",Float)=1
  _FarStart("Patchwork averages out from (yd)",Float)=350
 }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
  Pass {
   Name "Island" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_RockMap);SAMPLER(sampler_RockMap);TEXTURE2D(_RockNormal);SAMPLER(sampler_RockNormal);TEXTURE2D(_LeafMap);SAMPLER(sampler_LeafMap);
   TEXTURE2D(_WildSkyMap);SAMPLER(sampler_WildSkyMap);float _WildSkyRot;
   CBUFFER_START(UnityPerMaterial) half4 _RockTint,_LeafTint;float _Haze,_HazeMax,_IgnoreVC,_Veg,_Relief,_VegSlope,_Cling,_RockScale,_FarStart; CBUFFER_END
   struct A{float4 p:POSITION;float3 n:NORMAL;half4 c:COLOR;};
   struct V{float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;half4 c:TEXCOORD2;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.c=_IgnoreVC>.5?half4(0,0,0,0):a.c;return o;}
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   // crowns: distance to the nearest jittered cell centre (1 at a crown top, 0 in the gaps)
   float crowns(float2 p){float2 c=floor(p),f=frac(p);float d=8;for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){float2 o=float2(x,y);float2 r=o+float2(h21(c+o),h21(c+o+7.3))*.8+.1-f;d=min(d,dot(r,r));}return saturate(1-sqrt(d)*1.25);}
   half3 sky(float3 d){float lon=atan2(d.z,d.x)-_WildSkyRot;float2 uv=float2(frac(.5-lon/6.2831853),1-acos(clamp(d.y,-1,1))/3.14159265);return SAMPLE_TEXTURE2D_LOD(_WildSkyMap,sampler_WildSkyMap,uv,0).rgb;}
   half4 frag(V i):SV_Target{
    half3 n=normalize(i.n);float3 w=i.w;
    // rock: triplanar scan, ~11 yd per tile with a 3x larger second sample so it doesn't repeat
    // pass 2: far away the rock/canopy patchwork and the crown relief average out (it read as camouflage at 1-3 km)
    float far=saturate((length(w-_WorldSpaceCameraPos)-_FarStart)/1000);
    half3 bw=pow(abs(n),4);bw/=dot(bw,1);
    float s1=_RockScale/11.0,s2=_RockScale/37.0;
    half3 rock=(SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.zy*s1).rgb*bw.x+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.xz*s1).rgb*bw.y+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.xy*s1).rgb*bw.z);
    half3 rock2=(SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.zy*s2+.3).rgb*bw.x+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.xz*s2+.3).rgb*bw.y+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,w.xy*s2+.3).rgb*bw.z);
    rock=rock*.55+rock2*.45;rock*=_RockTint.rgb;
    // vertical fluting and darker seams where water runs
    rock*=.82+.36*n2(float2((w.x+w.z)*.35,w.y*.04));
    // canopy: crowns 3-7 yd, sunlit tops, dark gaps; the leaf scan for colour variety inside a crown
    // crowns on the ground plane up top, on the face's own plane where the jungle clings to a cliff
    float2 cp=(n.y>.55?w.xz:float2((abs(n.x)>abs(n.z)?w.z:w.x),w.y*1.3))/4.2;float cr=crowns(cp)*.65+crowns(cp*2.3+5.1)*.35;
    half3 leaf=SAMPLE_TEXTURE2D(_LeafMap,sampler_LeafMap,w.xz/9).rgb*_LeafTint.rgb;
    half hue=n2(w.xz*.025);leaf*=lerp(half3(.86,1,.92),half3(1.08,1.02,.84),hue);
    leaf*=lerp(1,lerp(.35,1.12,cr),_Relief*(1-far*.85));
    // where vegetation holds: flat enough, not forced bare; ragged edge by noise
    // jungle holds wherever it can: benches and slopes, and in clinging patches up the faces (not on wet streaks)
    float flat=saturate((n.y-_VegSlope+(n2(w.xz*.08)-.5)*.35)*4.0);
    float cling=smoothstep(.36,.52,n2(float2((w.x+w.z)*.045,w.y*.09))*.65+n2(float2((w.x-w.z)*.13,w.y*.21))*.35);
    flat=max(flat,cling*(1-i.c.r)*_Cling);
    flat=saturate(flat+i.c.a*.25*saturate(n.y*3))*_Veg;
    flat=lerp(flat,.55*_Veg,far*.92);
    rock=lerp(rock,SAMPLE_TEXTURE2D_LOD(_RockMap,sampler_RockMap,float2(.5,.5),10).rgb*_RockTint.rgb,far*.6);   // and the scan's own blotches
    half3 albedo=lerp(rock,leaf,flat);
    albedo=lerp(albedo,albedo*half3(.45,.48,.5),i.c.r);                 // wet streaks
    albedo=lerp(albedo,half3(.42,.38,.30),i.c.g*(1-flat));              // pale waterline band
    // light: the canopy bumps shade with their own crown slope
    float e=.15;float cx=crowns((cp+float2(e,0)))-crowns(cp),cz=crowns((cp+float2(0,e)))-crowns(cp);
    half3 nb=normalize(lerp(n,normalize(n+half3(-cx,0,-cz)*2.2),flat*_Relief));
    if(flat<.5){half3 ts=UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_RockNormal,(abs(n.x)>abs(n.z)?w.zy:w.xy)*s1));nb=normalize(nb+(abs(n.x)>abs(n.z)?half3(0,ts.y,ts.x):half3(ts.x,ts.y,0))*.6);}
    Light sun=GetMainLight();
    half ndl=saturate(dot(nb,sun.direction));
    half3 col=albedo*(SampleSH(nb)*.9+sun.color*ndl);
    // aerial perspective toward the photographed horizon along this view
    float3 vd=w-_WorldSpaceCameraPos;float dist=length(vd);vd/=dist;
    half3 horizon=sky(normalize(float3(vd.x,max(vd.y,0)*.35+.015,vd.z)));
    float haze=(1-exp(-dist/_Haze))*_HazeMax;
    col=lerp(col,horizon,haze);
    return half4(col,1);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
