// map-polish meadow 11-24: photo grass tufts and wildflowers on cards (GolfMeadowNature builds them).
// Each tuft is crossed quads; vertex colour rgb = per-tuft tint, a = height up the card (0 root .. 1 tip, the wind weight);
// uv2 = (per-tuft random, density class 0 rough .. 1 meadow, tuft height in yards). Cards thin out with distance (a stable random per tuft
// against a density curve) and widen a little to keep the coverage; tufts within _BallClear of the ball fold away.
Shader "GolfArcade/GolfMeadowGrass"
{
 Properties {
  _BaseMap("Grass atlas",2D)="white"{}
  _Cutoff("Alpha cutoff",Range(0,1))=.42
  _Sway("Wind sway",Float)=1
 }
 SubShader {
  Tags {"RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest"}
  Cull Off
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  CBUFFER_START(UnityPerMaterial)
   float4 _BaseMap_ST; half _Cutoff, _Sway;
  CBUFFER_END
  TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
  float4 _GolfWind; float4 _MeadowBall;   // ball xyz, w = clear radius
  half4 _GolfAerial; half _GolfAerialMax;
  struct A { float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float3 uv2:TEXCOORD1; float2 root:TEXCOORD2; half4 c:COLOR; };
  struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; float2 uv:TEXCOORD2; half4 tint:COLOR; };
  float3 Place(A a, out half keep)
  {
   float3 w = TransformObjectToWorld(a.p.xyz);
   // the tuft's root: the card's own position minus its height (vertex colour a is the height fraction)
   // decided once per tuft, from its root (uv3), so a card never half-folds into a streak
   float3 rootW = TransformObjectToWorld(float3(a.root.x, 0, a.root.y));
   float d = distance(rootW.xz, _WorldSpaceCameraPos.xz);
   half meadow = a.uv2.y;
   half density = meadow > .5 ? lerp(1, .22, saturate((d - 45) / 230)) : lerp(1, .0, saturate((d - 25) / 110));
   keep = step(a.uv2.x, density);
   // the ball: tufts near it fold to the ground (readable lie)
   half ball = _MeadowBall.w > 0 ? step(_MeadowBall.w, distance(rootW.xz, _MeadowBall.xz)) : 1;
   keep *= ball;
   // wind: the tips lean with the gust and flutter
   float phase = dot(w.xz, float2(.37, .23));
   float gust = .6 + .4 * sin(_GolfWind.w * 1.7 + phase * .35) + .25 * sin(_GolfWind.w * 4.3 + phase * 1.9);
   float tip = a.c.a * a.c.a;
   float lean = _Sway * gust * tip * a.uv2.z;   // a tip leans ~.5 of its height in a 10 mph gust
   w.xz += _GolfWind.xz * 16.0 * lean;   // _GolfWind.xz is GolfWindSway's amplitude: .0145 yd idle .. .058 at 20 mph
   w.y -= length(_GolfWind.xz) * 16.0 * lean * .25;
   return w;
  }
  V vert(A a) {
   V o; half keep; float3 w = Place(a, keep);
   if (keep < .5) w = TransformObjectToWorld(float3(0, -1000, 0));   // folded away
   o.w = w; o.p = TransformWorldToHClip(w); o.n = TransformObjectToWorldNormal(a.n); o.uv = a.uv; o.tint = a.c; return o;
  }
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   half4 frag(V i, FRONT_FACE_TYPE front:FRONT_FACE_SEMANTIC) : SV_Target {
    half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
    clip(t.a - _Cutoff);
    half3 n = normalize(i.n);
    half3 albedo = t.rgb * i.tint.rgb;
    Light sun = GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 v = SafeNormalize(GetWorldSpaceViewDir(i.w));
    half wrapped = saturate((dot(n, sun.direction) + .5h) / 1.5h);
    // the root of a tuft sits in its own shade; the tips catch the light
    half ao = lerp(.45h, 1.0h, saturate(i.tint.a * 1.4h));
    half3 c = albedo * (SampleSH(half3(0, 1, 0)) * ao + sun.color * wrapped * sun.shadowAttenuation * lerp(.55h, 1.0h, i.tint.a));
    half through = pow(saturate(dot(-v, sun.direction)), 3.0h) * i.tint.a;
    c += albedo * half3(1.0h, .95h, .55h) * sun.color * through * .7h * sun.shadowAttenuation;
    if (_GolfAerial.w > 0) c = lerp(c, _GolfAerial.rgb, _GolfAerialMax * (1 - exp2(-distance(i.w, _WorldSpaceCameraPos) / _GolfAerial.w)));
    return half4(c, 1);
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
   HLSLPROGRAM
   #pragma vertex shadow
   #pragma fragment cut
   float3 _LightDirection;
   struct S { float4 p:SV_POSITION; float2 uv:TEXCOORD0; };
   S shadow(A a) {
    S o; half keep; float3 w = Place(a, keep);
    if (keep < .5) w = TransformObjectToWorld(float3(0, -1000, 0));
    o.p = TransformWorldToHClip(ApplyShadowBias(w, TransformObjectToWorldNormal(a.n), _LightDirection));
    #if UNITY_REVERSED_Z
    o.p.z = min(o.p.z, UNITY_NEAR_CLIP_VALUE * o.p.w);
    #else
    o.p.z = max(o.p.z, UNITY_NEAR_CLIP_VALUE * o.p.w);
    #endif
    o.uv = a.uv; return o;
   }
   half4 cut(S i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); return 0; }
   ENDHLSL
  }
  Pass {
   Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
   HLSLPROGRAM
   #pragma vertex dvert
   #pragma fragment dcut
   struct S { float4 p:SV_POSITION; float2 uv:TEXCOORD0; };
   S dvert(A a) { S o; half keep; float3 w = Place(a, keep); if (keep < .5) w = TransformObjectToWorld(float3(0, -1000, 0)); o.p = TransformWorldToHClip(w); o.uv = a.uv; return o; }
   half4 dcut(S i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); return 0; }
   ENDHLSL
  }
 }
 Fallback Off
}
