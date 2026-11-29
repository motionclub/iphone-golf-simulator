// map-polish wildisles2 (11-24): spray and mist boiling off the foot of a waterfall (WildIslesBackdrop). One static mesh
// of quads, all motion on the GPU: each puff rises, swells and fades over its life, re-born in turn. POSITION is the puff's
// birth point, uv its corner (-1..1), uv2 (phase 0..1, size yd), uv3 (rise yd, drift yd).
Shader "GolfArcade/RealMist"
{
 Properties {
  _Life("Puff life s",Float)=9
  _Opacity("Opacity",Range(0,1))=.4
  _Haze("Aerial perspective (yards to 63%)",Float)=1600
  _HazeMax("Aerial perspective max",Range(0,1))=.6
 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1"}
  Pass {
   Name "Mist" Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_WildSkyMap);SAMPLER(sampler_WildSkyMap);float _WildSkyRot;
   CBUFFER_START(UnityPerMaterial) float _Life,_Opacity,_Haze,_HazeMax; CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;float2 uv2:TEXCOORD1;float2 uv3:TEXCOORD2;};
   struct V{float4 p:SV_POSITION;float3 w:TEXCOORD0;float2 c:TEXCOORD1;half a:TEXCOORD2;float seed:TEXCOORD3;};
   float h11(float x){return frac(sin(x*91.7)*43758.5453);}
   V vert(A a){
    V o;float life=frac(_Time.y/_Life+a.uv2.x);
    float3 c=TransformObjectToWorld(a.p.xyz);
    float side=h11(a.uv2.x*13.1)-.5;
    c+=float3(0,1,0)*a.uv3.x*sqrt(life)+float3(side,0,h11(a.uv2.x*7.7)-.5)*a.uv3.y*life;
    float size=a.uv2.y*(.45+1.3*life);
    float3 right=UNITY_MATRIX_V[0].xyz,up=UNITY_MATRIX_V[1].xyz;
    o.w=c+(right*a.uv.x+up*a.uv.y)*size;o.p=TransformWorldToHClip(o.w);o.c=a.uv;
    o.a=sin(3.14159*life)*(1-life*.35);o.seed=a.uv2.x;return o;
   }
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   half3 sky(float3 d){float lon=atan2(d.z,d.x)-_WildSkyRot;float2 uv=float2(frac(.5-lon/6.2831853),1-acos(clamp(d.y,-1,1))/3.14159265);return SAMPLE_TEXTURE2D_LOD(_WildSkyMap,sampler_WildSkyMap,uv,0).rgb;}
   half4 frag(V i):SV_Target{
    float r=length(i.c);float billow=n2(i.c*2.2+i.seed*31)*.6+n2(i.c*5.1+i.seed*17)*.4;
    half a=saturate(1-r)*saturate(1-r)*(.45+.75*billow)*i.a*_Opacity;
    Light sun=GetMainLight();
    half3 col=half3(.86,.89,.91)*(SampleSH(half3(0,1,0))+sun.color*(.45+.25*i.c.y));
    float3 vd=i.w-_WorldSpaceCameraPos;float dist=length(vd);vd/=dist;
    col=lerp(col,sky(normalize(float3(vd.x,max(vd.y,0)*.35+.015,vd.z))),(1-exp(-dist/_Haze))*_HazeMax);
    return half4(col,saturate(a));
   }
   ENDHLSL
  }
 }
 Fallback Off
}
