// map-polish wildisles2 (11-24): a real waterfall ribbon for the far island (WildIslesBackdrop). Falling water reads as
// white aerated streaks with grey-blue glassy gaps between them, racing down; thin and ragged at the lip, widening and
// turning to spray toward the foot. Same aerial perspective as RealIsland. uv.x across 0..1, uv.y yards down from the lip,
// uv2.x the drop's length in yards.
Shader "GolfArcade/RealFalls"
{
 Properties {
  _Speed("Fall speed yd/s",Float)=11
  _Haze("Aerial perspective (yards to 63%)",Float)=1600
  _HazeMax("Aerial perspective max",Range(0,1))=.6
 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent"}
  Pass {
   Name "Falls" Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_WildSkyMap);SAMPLER(sampler_WildSkyMap);float _WildSkyRot;
   CBUFFER_START(UnityPerMaterial) float _Speed,_Haze,_HazeMax; CBUFFER_END
   struct A{float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;float2 uv2:TEXCOORD1;};
   struct V{float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;float2 uv:TEXCOORD2;float len:TEXCOORD3;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.uv=a.uv;o.len=a.uv2.x;return o;}
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   half3 sky(float3 d){float lon=atan2(d.z,d.x)-_WildSkyRot;float2 uv=float2(frac(.5-lon/6.2831853),1-acos(clamp(d.y,-1,1))/3.14159265);return SAMPLE_TEXTURE2D_LOD(_WildSkyMap,sampler_WildSkyMap,uv,0).rgb;}
   half4 frag(V i):SV_Target{
    float t=_Time.y;float y=i.uv.y,x=i.uv.x;float down=saturate(y/max(i.len,1));
    // streaks: long in y, narrow across; they speed up as they fall
    float phase=y-t*_Speed*(.7+.6*down);
    float s1=n2(float2(x*9,phase*.08)),s2=n2(float2(x*23+3,phase*.19)),s3=n2(float2(x*51+7,phase*.45));
    float streak=s1*.5+s2*.32+s3*.18;
    half aer=smoothstep(.32,.78,streak+down*.18);
    half3 white=half3(.90,.92,.93),glass=half3(.30,.37,.40);
    half3 albedo=lerp(glass,white,aer);
    // ragged edges, thin at the lip, a spray skirt at the foot
    float edge=1-abs(x*2-1);
    float rag=smoothstep(0,.35+.25*n2(float2(phase*.1,x*3)),edge);
    half alpha=rag*lerp(.55,.95,aer)*smoothstep(0,4,y)*(1-smoothstep(.93,1,down)*.6);
    half3 n=normalize(i.n);Light sun=GetMainLight();
    half3 col=albedo*(SampleSH(n)*1.05+sun.color*(saturate(dot(n,sun.direction))*.55+.35));
    float3 vd=i.w-_WorldSpaceCameraPos;float dist=length(vd);vd/=dist;
    half3 horizon=sky(normalize(float3(vd.x,max(vd.y,0)*.35+.015,vd.z)));
    col=lerp(col,horizon,(1-exp(-dist/_Haze))*_HazeMax);
    return half4(col,saturate(alpha));
   }
   ENDHLSL
  }
 }
 Fallback Off
}
