// Golf ocean: irregular metric ripples, depth-aware turquoise shelves and filtered sun highlights.
Shader "GolfArcade/GolfOcean"
{
 Properties {
  _Shallow("Shallow turquoise",Color)=(.06,.65,.68,1)
  _Deep("Deep ocean",Color)=(.025,.28,.47,1)
  _Sky("Sky reflection",Color)=(.38,.66,.88,1)
  _DeepDistance("Fallback depth distance",Float)=100
  _WaveScale("Wave scale",Float)=.35
  _Sparkle("Sun sparkle",Float)=1.5
  _WaterOrigin("Course origin",Vector)=(0,0,0,0)
  _DepthShore("Depth shore enabled",Float)=1
  _ResortPop("Bright coastal water response",Range(0,1))=0
  _Real("wildisles2: real water (photo-sky reflection, Fresnel, fine ripples)",Range(0,1))=0
  _RealRipple("Ripple strength",Float)=1
  _RealSurf("Shore surf (wildisles2 pass 2)",Float)=0
 }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10"}
  Pass {
   Name "Ocean" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON // MAJESTIC_WEATHER_HOOK
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "../../Environment/Shaders/EnvironmentSurface.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
   CBUFFER_START(UnityPerMaterial)
    half4 _Shallow,_Deep,_Sky;float4 _WaterOrigin;
    float _DeepDistance,_WaveScale,_Sparkle,_DepthShore,_ResortPop,_Real,_RealRipple,_RealSurf;
   CBUFFER_END
   // map-polish 11-24 (cliffside): _RealSeaOn (global, set by CliffsideRealism) = a physically based sea that reflects the
   // course's own photographed sky (the Skybox/Panoramic texture and rotation GolfHoleRealism shows), Schlick Fresnel,
   // five wave octaves that smooth out with distance (a far sea is a blurred mirror of the horizon), sun glitter, light
   // through the wave crests, broken shore foam and a few whitecaps
   float _RealSeaOn,_RealSkyRot;
   TEXTURE2D(_RealSkyTex);SAMPLER(sampler_RealSkyTex);
   TEXTURE2D(_WildSkyMap);SAMPLER(sampler_WildSkyMap);float _WildSkyRot;
   // wildisles2: the photographed sky (Skybox/Panoramic, lat-long, turned by _WildSkyRot radians) in a world direction
   half3 WildSky(float3 d){float lon=atan2(d.z,d.x)-_WildSkyRot;float2 uv=float2(frac(.5-lon/6.2831853),1-acos(clamp(d.y,-1,1))/3.14159265);return SAMPLE_TEXTURE2D_LOD(_WildSkyMap,sampler_WildSkyMap,uv,0).rgb;}
   struct A {float4 p:POSITION;};
   struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;};
   V vert(A a){V o;VertexPositionInputs p=GetVertexPositionInputs(a.p.xyz);o.p=p.positionCS;o.w=p.positionWS;return o;}
   float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float noise(float2 p){float2 cell=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);}
   float2 wave(float2 p,float2 direction,float frequency,float speed) {
    float phase=dot(p,direction)*frequency+_Time.y*speed;
    // Broad modulated phases avoid a regular specular checkerboard.
    phase+=(noise(p*.43+_Time.y*.025)-.5)*8.0;
    float filtering=saturate(1-length(fwidth(p*frequency))*.42);
    return direction*cos(phase)*frequency*filtering;
   }
   half3 SkyPhoto(float3 d,float lod){
    d=normalize(float3(d.x,max(d.y,.002),d.z));
    float u=.5-(atan2(d.z,d.x)-radians(_RealSkyRot))*(.5/PI);
    float v=.5+asin(d.y)/PI;
    return SAMPLE_TEXTURE2D_LOD(_RealSkyTex,sampler_RealSkyTex,float2(u,v),lod).rgb;
   }
   half4 RealSea(V i){
    float2 p=i.w.xz*_WaveScale;
    float dist=length(i.w-_WorldSpaceCameraPos);
    // swell + wind sea + chop + ripples; each octave fades as it drops under a pixel (fwidth inside wave())
    float2 slope=wave(p,normalize(float2(1,.31)),.55,.42)*.10
     +wave(p,normalize(float2(1,.31)),1.10,.62)*.075
     +wave(p,normalize(float2(-.43,1)),1.73,.83)*.050
     +wave(p,normalize(float2(.77,-.83)),3.12,1.17)*.030
     +wave(p,normalize(float2(.21,.98)),5.9,1.7)*.010
     +wave(p,normalize(float2(-.9,-.3)),10.3,2.3)*.006;
    slope+=(float2(noise(p*2.3+17+_Time.y*.21),noise(p*2.7+51-_Time.y*.17))-.5)*.05*saturate(1-dist/450);
    slope*=lerp(1,.35,saturate(dist/2200));   // the far sea calms toward a mirror
    half3 n=normalize(half3(-slope.x,1,-slope.y));
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    Light sun=GetMainLight();
    // depth below the surface (the scene depth), with the course-distance fallback
    float distanceToCourse=length(i.w.xz-_WaterOrigin.xz);
    float deep=saturate((distanceToCourse-25)/max(_DeepDistance,1));
    float raw=SampleSceneDepth(i.p.xy/_ScaledScreenParams.xy);
    float sceneEye=LinearEyeDepth(raw,_ZBufferParams);
    float waterEye=-TransformWorldToView(i.w).z;
    float thickness=max(0,sceneEye-waterEye);
    float valid=step(.001,thickness)*step(sceneEye,_ProjectionParams.z*.995)*_DepthShore;
    deep=lerp(deep,saturate(thickness*.11),valid);
    // the shallow shelf is its own sheet whose outline would show as a hard turquoise polygon against the open sea:
    // keep the shallows only a lighter tint of the deep, strongest right at the rocks
    deep=max(deep,.5-.45*(1-smoothstep(0,2.5,thickness))*valid);
    half NdotV=saturate(dot(n,v));
    half F=.02+.98*pow(1-NdotV,5);
    float3 r=reflect(-v,n);r.y=abs(r.y);
    half3 refl=SkyPhoto(r,1.5+saturate(dist/1800)*2.5);
    // the water body: light scattered back up from below (dark navy offshore, teal over sand)
    half3 body=lerp(_Shallow.rgb,_Deep.rgb,deep);
    half NdotL=saturate(dot(n,sun.direction));
    half3 amb=SampleSH(half3(0,1,0));
    half3 col=body*(amb*.55+sun.color*(.12+.22*NdotL));
    // light through the crests when looking toward the sun
    half sss=pow(saturate(dot(-v,sun.direction)*.5+.5),6)*saturate(slope.x*3+slope.y*3+.3);
    col+=_Shallow.rgb*sun.color*sss*.22*(1-deep*.5);
    col=lerp(col,refl,F);
    // sun glitter: a sharp core and a wider sheen path
    half3 h=SafeNormalize(sun.direction+v);half NdotH=saturate(dot(n,h));
    half glint=pow(NdotH,1400)*18*(.35+.65*noise(p*7.3+_Time.y*1.7))+pow(NdotH,90)*.35;
    col+=sun.color*glint*F*min(_Sparkle,3.0)*.9;
    // whitecaps: a few, on the steepest wind-sea crests, fading out with distance
    half cap=smoothstep(.20,.28,length(slope))*smoothstep(.62,.8,noise(p*.7+_Time.y*.05))*saturate(1-dist/900)*smoothstep(40,110,dist);   // none right under the camera (they read as blobs)
    col=lerp(col,half3(.80,.83,.84)*(amb*.6+sun.color*.5),cap*.55);
    // shore foam: broken lace on the wash, not a band
    float lace=noise(i.w.xz*1.7+float2(_Time.y*.3,0))*.6+noise(i.w.xz*4.3-_Time.y*.4)*.4;
    // the wash surges up the shore and drains back with the swell (each stretch of coast in its own phase)
    float surge=.75+.45*sin(_Time.y*.85+noise(i.w.xz*.05)*6.28);
    half foam=(1-smoothstep(.02,.22*surge,thickness))*valid*smoothstep(.45,.75,lace+(1-smoothstep(0,.15*surge,thickness))*.35);   // only right at the rock: a shallow channel is not all surf   // a thin wash line, not spots across a shallow channel
    col=lerp(col,half3(.86,.89,.90)*(amb*.5+sun.color*.55),foam*.8);
    half fog=InitializeInputDataFog(float4(i.w,1),0);
    return half4(EnvironmentFog(MajesticWeatherWater(col*lerp(half3(1,1,1),half3(.35,.55,.75),_DreamNight)),fog,i.w),1);
   }
   half4 RealWater(V i,float thickness,float valid){
    // wildisles2 11-24: real water. A still pond/lagoon is mostly a mirror of the sky (Schlick Fresnel, 2% head-on),
    // broken by fine wind ripples that fade before they alias; through it the body colour darkens with depth; the
    // low sun leaves a glitter path. No painted crests or turquoise glow.
    float2 xz=i.w.xz;float t=_Time.y;
    float fp=max(length(ddx(i.w)),length(ddy(i.w)));
    float2 g=0;float e=.45;   // a wide difference: value noise's cell borders must not show as facets
    [unroll] for(int k=0;k<3;k++){
     float f=k==0?.32:k==1?1.1:3.4;float a=k==0?.07:k==1?.15:.15;   // pass 2: the broad octave bent the sky into marbled swirls; keep the surface a mirror with fine ripples
     float2 q=xz*f+float2(t*.31,t*.19)*(1+k*.6)+k*17.3;
     float c0=noise(q),cx=noise(q+float2(e,0)),cz=noise(q+float2(0,e));
     g+=float2(cx-c0,cz-c0)/e*a/f*(1-smoothstep(.15,.9,fp*f*.6));
    }
    float3 n=normalize(float3(-g.x*.38*_RealRipple,1,-g.y*.38*_RealRipple));
    float3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    float ndv=saturate(dot(n,v));
    float F=.02+.98*pow(1-ndv,5);
    float3 r=reflect(-v,n);r.y=abs(r.y)*.98+.02;
    half3 sky=WildSky(r);
    float deep=saturate(thickness*.10);deep=lerp(.7,deep,valid);
    half3 body=lerp(_Shallow.rgb,_Deep.rgb,deep);
    Light sun=GetMainLight();
    half3 lit=body*(SampleSH(half3(0,1,0))*.65+sun.color*saturate(sun.direction.y)*.35);
    half3 colour=lerp(lit,sky,F);
    half3 h=SafeNormalize(sun.direction+v);
    float nh=saturate(dot(n,h));
    colour+=sun.color*(pow(nh,500)*1.6+pow(nh,90)*.12)*saturate(F*8)*min(_Sparkle,3)*.35;
    half wet=(1-smoothstep(.0,.35,thickness))*valid;   // a thin bright lap line where it meets the bank, not foam
    colour=lerp(colour,colour*1.25+.02,wet*.35);
    if(_RealSurf>0){
     // pass 2: surf. Vertical depth from the depth-buffer thickness; foam lines form where it shoals, roll in toward the
     // beach (constant phase moves to shallower water), break into lace and leave whitewater in the swash.
     float z=lerp(3,thickness*saturate(v.y+.03),valid);
     float zone=1-smoothstep(.2,1.8,z);
     float nz=noise(xz*.045+t*.015)*1.6+noise(xz*.17)*.5;
     float b=frac(z*1.35+t*.16+nz);
     float line_=smoothstep(.0,.06,b)*(1-smoothstep(.06,.42,b));
     float lace=noise(xz*1.9+float2(t*.12,-t*.07))*.6+noise(xz*5.3-t*.21)*.4;
     float far_=1-smoothstep(.25,1.6,fp);
     float foam=line_*zone*smoothstep(.32,.62,lace+zone*.25)*far_;
     float ww=(1-smoothstep(.0,.32,z))*smoothstep(.28,.55,lace)*valid;
     foam=saturate(max(foam,ww)+zone*zone*.08*far_)*_RealSurf;
     half3 fcol=half3(.80,.84,.86)*(SampleSH(half3(0,1,0))*.85+sun.color*(.35+.5*saturate(sun.direction.y)));
     colour=lerp(colour,fcol,foam);
    }
    half fog=InitializeInputDataFog(float4(i.w,1),0);
    return half4(EnvironmentFog(MajesticWeatherWater(colour),fog,i.w),1);
   }
   half4 frag(V i):SV_Target {
    if(_RealSeaOn>.5)return RealSea(i);   // merged 11-24: Cliffside sea, then Wild Isles water
    if(_Real>.5){
     float raw0=SampleSceneDepth(i.p.xy/_ScaledScreenParams.xy);
     float th=max(0,LinearEyeDepth(raw0,_ZBufferParams)+TransformWorldToView(i.w).z);
     float ok=step(.001,th)*step(LinearEyeDepth(raw0,_ZBufferParams),_ProjectionParams.z*.995)*_DepthShore;
     return RealWater(i,th,ok);
    }
    float2 p=i.w.xz*_WaveScale;
    float2 slope=wave(p,normalize(float2(1,.31)),1.10,.62)*.085
     +wave(p,normalize(float2(-.43,1)),1.73,.83)*.052
     +wave(p,normalize(float2(.77,-.83)),3.12,1.17)*.022;
    slope+=float2(noise(p*1.23+17),noise(p*1.41+51))*.05-.025;
    half3 n=normalize(half3(-slope.x,1,-slope.y));
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    float distanceToCourse=length(i.w.xz-_WaterOrigin.xz);
    float deep=saturate((distanceToCourse-25)/max(_DeepDistance,1));
    // A disabled/unavailable depth texture leaves the deterministic distance fallback.
    float raw=SampleSceneDepth(i.p.xy/_ScaledScreenParams.xy);
    float sceneEye=LinearEyeDepth(raw,_ZBufferParams);
    float waterEye=-TransformWorldToView(i.w).z;
    float thickness=max(0,sceneEye-waterEye);
    float valid=step(.001,thickness)*step(sceneEye,_ProjectionParams.z*.995)*_DepthShore;
    deep=lerp(deep,saturate(thickness*.16),valid);
    half3 water=lerp(_Shallow.rgb,_Deep.rgb,deep);
    Light sun=GetMainLight();half3 h=SafeNormalize(sun.direction+v);
    half fresnel=pow(1-saturate(dot(n,v)),4);
    half spec=pow(saturate(dot(n,h)),180)*(0.20+0.80*noise(p*2.1));
    half3 colour=water*(SampleSH(half3(0,1,0))*.55+half3(.48,.48,.48));
    colour=lerp(colour,_Sky.rgb,fresnel*.30);
    colour+=sun.color*spec*min(_Sparkle,2.0)*.85;
    // Filtered moving crests catch the bright sky outside the small sun glint.
    // They retain the deep/shallow palette and fade below a pixel at the horizon.
    float crestPhase=dot(p,float2(4.7,1.8))+noise(p*.31)*8-_Time.y*1.3;
    half crestFilter=saturate(1-fwidth(crestPhase)*.32);
    half crest=pow(saturate(sin(crestPhase)*.5+.5),18)*smoothstep(.58,.84,noise(p*.9+_Time.y*.03))*crestFilter;
    half broadRipple=sin(dot(p,float2(1.3,-.62))+noise(p*.18)*7-_Time.y*.5)*.5+.5;
    colour*=lerp(1,.82h+.34h*broadRipple,_ResortPop);
    colour=lerp(colour,half3(.63h,.86h,.94h),crest*.42h*_ResortPop);
    half foam=(1-smoothstep(.10,.65,thickness))*valid;
    foam*=.55+.25*sin(dot(i.w.xz,float2(1.21,.73))-_Time.y*.6);
    colour=lerp(colour,half3(.69,.89,.87),foam*.38);
    half fog=InitializeInputDataFog(float4(i.w,1),0);
    return half4(EnvironmentFog(MajesticWeatherWater(colour*lerp(half3(1,1,1),half3(.35,.55,.75),_DreamNight)),fog,i.w),1); // MAJESTIC_WEATHER_HOOK
   }
   ENDHLSL
  }
 }
 Fallback Off
}
