// map-polish shared realtrees kit 11-24 (GolfRealTrees): soft contact shadow / ambient occlusion decals on the ground (multiply), under tree crowns,
// round trunk bases and boulders, along the foot of the walls. uv = (-1..1) across the decal (radial falloff, or u only for
// a strip when uv.y is constant 0); vertex colour a = depth of the darkening. Fades with distance so far ground keeps its air.
Shader "GolfArcade/GolfRealTreeShadow"
{
 Properties { _Fade("Fade distance (yd)",Float)=380 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+20" "IgnoreProjector"="True"}
  Blend DstColor Zero
  ZWrite Off
  Offset -2, -2
  Pass {
   Name "Decal" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial) float _Fade; CBUFFER_END
   struct A { float4 p:POSITION; float2 uv:TEXCOORD0; half4 c:COLOR; };
   struct V { float4 p:SV_POSITION; float2 uv:TEXCOORD0; half a:TEXCOORD1; };
   V vert(A a) { V o; float3 w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(w); o.uv = a.uv;
     o.a = a.c.a * saturate(1.3 - distance(w, _WorldSpaceCameraPos) / _Fade); return o; }
   half4 frag(V i) : SV_Target {
    half r = length(i.uv);
    half k = 1 - smoothstep(0, 1, r);
    k *= k;
    return half4((1 - i.a * k).xxx, 1);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
