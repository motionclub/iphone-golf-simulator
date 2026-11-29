// map-polish wildisles2 pass 2 (11-24): soft darkening laid over what is already drawn (multiply): the contact shadow and
// ambient occlusion where a trunk, rock, bush or wall meets the ground, and the wet dark rock around a waterfall.
// uv (-1..1): the distance from the middle sets the falloff (r = length(uv)); vertex colour rgb the shade colour at full
// strength, a the strength. A little noise in world space keeps the edge from reading as a perfect circle.
Shader "GolfArcade/WildShade"
{
 Properties { _Edge("Soft edge",Range(.05,1))=.75 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+60" "IgnoreProjector"="True"}
  Pass {
   Name "Shade" Tags {"LightMode"="UniversalForward"}
   Blend DstColor Zero ZWrite Off Cull Off Offset -2,-2
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial) half _Edge; CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;float3 w:TEXCOORD1;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;o.c=a.c;return o;}
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   half4 frag(V i):SV_Target{
    float r=length(i.uv)+(n2(i.w.xz*.9+i.w.y*.3)-.5)*.22+(n2(i.w.xz*3.1)-.5)*.08;
    half a=1-smoothstep(1-_Edge,1,r);a*=a;
    return half4(lerp(half3(1,1,1),i.c.rgb,a*i.c.a),1);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
