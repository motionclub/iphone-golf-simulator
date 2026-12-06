// map-polish 11-24: photo leaf-cluster cards around the resort tree crowns (GolfLeafCards.cs builds them).
// Alpha-tested, two-sided. Lighting uses the crown normal baked into the card (a round, volumetric crown, not the card plane),
// wrapped diffuse + light through the leaves when looking toward the sun. The vertex colour carries the per-card tint and
// depth shade (rgb) and the wind weight (a), and the cards sway with GolfBotanical's sway so crown and leaves move together.
Shader "GolfArcade/GolfLeafCards"
{
 Properties {
  _BaseMap("Leaf cluster atlas",2D)="white"{}
  _Cutoff("Alpha cutoff",Range(0,1))=.45
  _Translucency("Light through leaves",Range(0,2))=.8
 }
 SubShader {
  Tags {"RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest"}
  Cull Off
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#define MAJESTIC_WEATHER_LITE 1
float _FoliageDusk; float4 _FoliageDuskTint;
#include "Assets/Resources/Majestic/MajesticWeather.hlsl"
  CBUFFER_START(UnityPerMaterial)
   float4 _BaseMap_ST;half _Cutoff,_Translucency;
  CBUFFER_END
  TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
  float4 _GolfWind;
  half4 _GolfAerial; half _GolfAerialMax;   // map-polish meadow 11-24: aerial perspective (rgb haze, w half distance; 0 = off)
  half3 GolfAerial(half3 c,float3 w){ if(_GolfAerial.w<=0) return c; float d=distance(w,_WorldSpaceCameraPos); return lerp(c,_GolfAerial.rgb,_GolfAerialMax*(1-exp2(-d/_GolfAerial.w))); }
  // 12-04: leaves right at the lens are cut away (dithered from y yards in to x), so a camera that ends up inside a bush
  // (Magma hole 21's tee island: the whole screen was dark leaves for the address and the first 1.5 s of the flight) sees out.
  // Set by GolfLeafCards.Build; y 0 = off.
  float4 _GolfLeafNear;
  void NearCut(float3 w,float4 pixel){ if(_GolfLeafNear.y>0){ float n=frac(52.9829189*frac(dot(pixel.xy,float2(.06711056,.00583715)))); clip((distance(w,_WorldSpaceCameraPos)-_GolfLeafNear.x)/(_GolfLeafNear.y-_GolfLeafNear.x)-n); } }
  struct A {float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;half4 c:COLOR;};
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;float2 uv:TEXCOORD2;half3 tint:COLOR;};
  float3 Sway(float3 world,half weight) {
   float phase=dot(world.xz,float2(.47,.31));
   world.xz+=_GolfWind.xz*weight*(.55+.45*sin(_GolfWind.w*2.81+phase));
   // leaves flutter a little on their own
   world.y+=sin(_GolfWind.w*7.3+phase*9.0)*.025*weight*length(_GolfWind.xz);
   return world;
  }
  V vert(A a){V o;o.w=Sway(TransformObjectToWorld(a.p.xyz),a.c.a);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.uv=a.uv;o.tint=a.c.rgb;return o;}
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON
   half4 frag(V i):SV_Target {
    half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
    clip(t.a-_Cutoff);NearCut(i.w,i.p);
    half3 n=normalize(i.n);
    half3 albedo=t.rgb*i.tint;
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    half wrapped=saturate((dot(n,sun.direction)+.45h)/1.45h);
    half3 ambient=SampleSH(n)*.95h;
    half3 c=albedo*(ambient+sun.color*wrapped*sun.shadowAttenuation*.85h);
    // sun shining through the leaves toward the camera (the bright rim of a backlit tree)
    half through=pow(saturate(dot(-v,sun.direction)),4.0h)*saturate(.35h-dot(n,v)*.5h+.5h);
    c+=albedo*half3(1.0h,.95h,.6h)*sun.color*through*_Translucency*sun.shadowAttenuation;
    // magma2: volcanic dusk (global, 0 off): leaves lose the saturated toy green, grey with ash, warmed by the lava
    c=lerp(c,dot(c,half3(.3h,.59h,.11h))*_FoliageDuskTint.rgb,_FoliageDusk);
    c=GolfAerial(c,i.w);
    return half4(MajesticWeatherMixFog(c,InitializeInputDataFog(float4(i.w,1),0),i.w),1);
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex shadow
   #pragma fragment cut
   float3 _LightDirection;
   struct S {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   S shadow(A a){
    S o;float3 w=Sway(TransformObjectToWorld(a.p.xyz),a.c.a);float3 n=TransformObjectToWorldNormal(a.n);
    o.p=TransformWorldToHClip(ApplyShadowBias(w,n,_LightDirection));
    #if UNITY_REVERSED_Z
    o.p.z=min(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #else
    o.p.z=max(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #endif
    o.uv=a.uv;return o;
   }
   half4 cut(S i):SV_Target{clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a-_Cutoff);return 0;}
   ENDHLSL
  }
  Pass {
   Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex dvert
   #pragma fragment dcut
   struct S {float4 p:SV_POSITION;float2 uv:TEXCOORD0;float3 w:TEXCOORD1;};
   S dvert(A a){S o;o.w=Sway(TransformObjectToWorld(a.p.xyz),a.c.a);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;return o;}
   half dcut(S i):SV_Target{clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a-_Cutoff);NearCut(i.w,i.p);return 0;}
   ENDHLSL
  }
 }
 Fallback Off
}
