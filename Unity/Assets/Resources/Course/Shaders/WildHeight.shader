// map-polish wildisles2 pass 2 (11-24): one-off top-down height capture (WildHeightMap). Writes the world height of the
// highest surface and the surface's class (1 turf, .6 other ground, .3 rock) into a float target. Build-time only.
Shader "Hidden/GolfArcade/WildHeight"
{
 Properties { _Class("Class",Float)=1 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline"}
  Pass {
   ZWrite On ZTest LEqual Cull Off
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial) float _Class; CBUFFER_END
   struct A{float4 p:POSITION;};
   struct V{float4 p:SV_POSITION;float y:TEXCOORD0;};
   V vert(A a){V o;float3 w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(w);o.y=w.y;return o;}
   float4 frag(V i):SV_Target{return float4(i.y,_Class,0,1);}
   ENDHLSL
  }
 }
 Fallback Off
}
