Shader "GolfArcade/GolfIce"
{
 Properties {
  _DeepColor("Deep glacier blue",Color)=(.11,.39,.48,1)
  _ShallowColor("Frosted glacier edge",Color)=(.42,.73,.77,1)
  _Real("wildisles2: real lake ice",Range(0,1))=0
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
  Pass {
   Name "GlacierIce" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial) half4 _DeepColor,_ShallowColor;half _Real; CBUFFER_END
   TEXTURE2D(_WildSkyMap);SAMPLER(sampler_WildSkyMap);float _WildSkyRot;
   half3 WildSky(float3 d){float lon=atan2(d.z,d.x)-_WildSkyRot;float2 uv=float2(frac(.5-lon/6.2831853),1-acos(clamp(d.y,-1,1))/3.14159265);return SAMPLE_TEXTURE2D_LOD(_WildSkyMap,sampler_WildSkyMap,uv,0).rgb;}
   struct A {float4 p:POSITION;float3 n:NORMAL;};
   struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);return o;}
   float2 IceHash(float2 p){return frac(sin(float2(dot(p,float2(127.1,311.7)),dot(p,float2(269.5,183.3))))*43758.5453);}
   float IceNoise(float2 p){float2 c=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(IceHash(c).x,IceHash(c+float2(1,0)).x,f.x),lerp(IceHash(c+float2(0,1)).x,IceHash(c+1).x,f.x),f.y);}
   float IceJoint(float2 p){
    float2 c=floor(p),f=frac(p);float first=8,second=8;
    for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
     float2 offset=float2(x,y),delta=offset+IceHash(c+offset)-f;float gap=dot(delta,delta);
     if(gap<first){second=first;first=gap;}else second=min(second,gap);
    }
    return sqrt(second)-sqrt(first);
   }
   half4 RealIce(V i){
    // wildisles2 11-24: a frozen mountain tarn. Clear black ice that mirrors the sky (slightly blurred by its
    // surface), milky white ice where the sheet froze with air in it, a fine network of hairline cracks (two scales,
    // thin, faded with distance) and wind-blown snow dusting in drifts. Nothing glows turquoise.
    float2 p=i.w.xz;
    float fp=max(length(ddx(i.w)),length(ddy(i.w)));
    float2 warp=float2(IceNoise(p*.05+13),IceNoise(p*.05+51))*6;
    float milky=smoothstep(.35,.75,IceNoise(p*.022+float2(7,3))*.7+IceNoise(p*.09)*.3);
    float drift=IceNoise(float2(p.x*.06+p.y*.025,p.y*.12)+31)*.65+IceNoise(p*.31+5)*.35;
    float snow=smoothstep(.55,.78,drift);
    float j1=IceJoint((p+warp)/9),j2=IceJoint((p+warp*.5)/2.6);
    float w1=max(fwidth(j1),.002),w2=max(fwidth(j2),.002);
    half crack=(1-smoothstep(0,.012+w1,j1))*(1-smoothstep(.3,1.2,fp*.15))*.55
              +(1-smoothstep(0,.008+w2,j2))*(1-smoothstep(.1,.5,fp*.25))*.30;
    half3 n=normalize(i.n+half3((IceNoise(p*.9)-.5)*.02,0,(IceNoise(p*.9+19)-.5)*.02));
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 black=half3(.012,.025,.032),white=half3(.46,.52,.55);
    half3 body=lerp(black,white,milky*.55);
    body=lerp(body,half3(.62,.66,.68),crack);
    half3 ambient=SampleSH(half3(0,1,0));
    half3 colour=body*(ambient+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation);
    float ndv=saturate(dot(n,v));float F=.018+.98*pow(1-ndv,5);
    float3 r=reflect(-v,n);r.y=abs(r.y);
    half gloss=(1-milky*.6)*(1-crack);
    colour+=WildSky(r)*F*gloss;
    half3 h=SafeNormalize(sun.direction+v);
    colour+=sun.color*pow(saturate(dot(n,h)),400)*4*F*gloss*sun.shadowAttenuation;
    half3 snowC=half3(.80,.83,.86)*(ambient*1.1+sun.color*saturate(dot(n,sun.direction)*.8+.2)*sun.shadowAttenuation);
    colour=lerp(colour,snowC,snow*.9);
    return half4(MixFog(colour,InitializeInputDataFog(float4(i.w,1),0)),1);
   }
   half4 frag(V i):SV_Target {
    if(_Real>.5h) return RealIce(i);
    float2 p=i.w.xz;float cloud=IceNoise(p*.035+float2(31,8));
    float2 warp=float2(IceNoise(p*.041+13),IceNoise(p*.041+51))*2.8;
    float joint=IceJoint((p+warp)/18);
    float aa=max(fwidth(joint),.0015);
    half crack=1-smoothstep(.006-aa,.017+aa,joint);
    half frost=smoothstep(.42,.84,cloud)*.55;
    half3 normal=normalize(i.n+half3((IceNoise(p*.47)-.5)*.032,0,(IceNoise(p*.47+19)-.5)*.032));
    half3 view=SafeNormalize(GetWorldSpaceViewDir(i.w));
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 albedo=lerp(_DeepColor.rgb,_ShallowColor.rgb,frost);
    albedo=lerp(albedo,half3(.51,.74,.78),crack*.62);
    half diffuse=.55+.45*saturate(dot(normal,sun.direction));
    half3 colour=albedo*(SampleSH(normal)+sun.color*diffuse*lerp(.65,1,sun.shadowAttenuation));
    half fresnel=pow(1-saturate(dot(normal,view)),4);
    colour=lerp(colour,half3(.26,.47,.62),fresnel*.42);
    half3 halfway=SafeNormalize(view+sun.direction);
    colour+=sun.color*pow(saturate(dot(normal,halfway)),150)*.50*sun.shadowAttenuation;
    colour+=half3(.02,.055,.065)*(1-frost);
    return half4(MixFog(colour,InitializeInputDataFog(float4(i.w,1),0)),1);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
