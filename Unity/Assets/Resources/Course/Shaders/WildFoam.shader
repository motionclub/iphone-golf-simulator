// map-polish wildisles2 pass 2 (11-24): the churned white pool at the foot of a waterfall. A disc on the water: boiling
// foam thickest where the fall lands, breaking into drifting lace and streaks as it spreads, the whole pattern pushed
// outward from the impact. uv (-1..1) across the disc; vertex colour a the strength.
Shader "GolfArcade/WildFoam"
{
 Properties { _Speed("Spread yd/s",Float)=.6 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+2"}
  Pass {
   Name "Foam" Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off Offset -1,-1
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial) float _Speed; CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;float2 uv2:TEXCOORD1;half4 c:COLOR;};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;float3 w:TEXCOORD1;float rad:TEXCOORD2;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;o.c=a.c;o.rad=a.uv2.x;return o;}
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   half4 frag(V i):SV_Target{
    float r=length(i.uv);float ang=atan2(i.uv.y,i.uv.x);float t=_Time.y;
    float yd=r*i.rad;   // yards from the impact
    // the pattern travels outward: sample noise in (angle, distance - speed*t)
    float2 q=float2(ang*i.rad*.55,yd-t*_Speed);
    float lace=n2(q*1.3)*.55+n2(q*3.7+t*.2)*.3+n2(i.w.xz*6.0-t*.5)*.15;
    float core=1-smoothstep(.0,.45,r);
    float body=1-smoothstep(.25,1,r+(n2(float2(ang*3,t*.1))-.5)*.25);
    half a=saturate(core*1.2+smoothstep(.42-.25*body,.75,lace)*body)*i.c.a;
    Light sun=GetMainLight();
    half3 col=half3(.86,.89,.90)*(SampleSH(half3(0,1,0))*.9+sun.color*(.35+.45*saturate(sun.direction.y)));
    col*=.85+.15*lace;
    return half4(col,a);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
