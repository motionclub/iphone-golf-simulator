Shader "GolfArcade/LuminousCoastalPine" {
 Properties { _NaturalBloom("Natural blossom: hot pink to pale real cherry blossom (map-polish 11-23)",Range(0,1))=0 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline"}
  Cull Off ZWrite On
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#define MAJESTIC_WEATHER_LITE 1 // MAJESTIC_WEATHER_HOOK (no extra texture in these shaders)
#include "Assets/Resources/Majestic/MajesticWeather.hlsl" // MAJESTIC_WEATHER_HOOK
  float4 _GolfWind;
  CBUFFER_START(UnityPerMaterial) float _NaturalBloom; CBUFFER_END
  float3 Bloomed(float3 c){
   if(_NaturalBloom<.001) return c;
   float pink=saturate((c.r-c.g)*2.5)*saturate((c.b-c.g)*4.0);   // saturated pink/magenta only
   float l=dot(c,float3(.2126,.7152,.0722));
   c=lerp(c,float3(.93,.81,.85)*(.55+l*1.4),pink*_NaturalBloom);
   float trunk=saturate((c.r-c.g)*8.0)*saturate((c.g-c.b)*3.0)*saturate((c.r-c.b)*3.0);   // tan/orange wood only (leaves have g>r)
   return lerp(c,float3(.16,.125,.095)*(.7+l*1.6),trunk*_NaturalBloom);   // weathered grey-brown bark
  }
  struct A {float4 p:POSITION;float3 n:NORMAL;half4 c:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;half3 c:TEXCOORD2;half fog:TEXCOORD3;};
  V vert(A a) {UNITY_SETUP_INSTANCE_ID(a);V o;o.w=TransformObjectToWorld(a.p.xyz);o.w.xz+=_GolfWind.xz*a.c.a*.3*sin(_GolfWind.w*1.4+dot(o.w.xz,float2(.2,.17)));o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.c=a.c.rgb;o.fog=ComputeFogFactor(o.p.z);return o;}
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma multi_compile_instancing
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON // MAJESTIC_WEATHER_HOOK
   half4 frag(V i):SV_Target {
    half3 n=normalize(i.n);Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half wrap=saturate((dot(n,sun.direction)+.3)/1.3);
    half3 ambient=max(SampleSH(n),half3(.14,.19,.18))*(.65+.35*saturate(n.y*.5+.5));
    half3 color=Bloomed(SRGBToLinear(i.c))*(ambient+sun.color*wrap*lerp(.28,1,sun.shadowAttenuation));
    return half4(MajesticWeatherMixFog(color,i.fog,i.w),1); // MAJESTIC_WEATHER_HOOK
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ColorMask 0 ZTest LEqual
   HLSLPROGRAM
   #pragma multi_compile_instancing
   #pragma vertex shadow
   #pragma fragment frag
   float3 _LightDirection;
   V shadow(A a){V o=vert(a);o.p=TransformWorldToHClip(ApplyShadowBias(o.w,o.n,_LightDirection));
    #if UNITY_REVERSED_Z
    o.p.z=min(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #else
    o.p.z=max(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #endif
    return o;}
   half4 frag(V i):SV_Target{return 0;}
   ENDHLSL
  }
  Pass {Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ColorMask R
   HLSLPROGRAM
   #pragma multi_compile_instancing
   #pragma vertex vert
   #pragma fragment frag
   half4 frag(V i):SV_Target{return 0;}
   ENDHLSL
  }
 }
}
