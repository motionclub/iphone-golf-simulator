Shader "GolfArcade/GolfMeadowLand"
{
 // map-polish meadow 11-24: the render-only countryside round Meadow Run (GolfMeadowWorld's hills).
 //  near the course (vertex alpha 0): the rough's photo grass, world mapped, with slow colour drift
 //  further out (alpha -> 1): a patchwork of fields (world-space Voronoi, ~120 yd) - pasture, hay, cut hay, young
 //  crop - each with its own mowing/row lines, bounded by dark hedgerows with a lit side and a shaded side
 //  every distance: aerial perspective toward the sky's horizon colour, computed here (no fog needed)
 Properties {
  _BaseMap("Grass photo",2D)="white"{}
  _GrassTint("Grass tint",Color)=(1,1,1,1)
  _TileYards("Photo tile yards",Float)=1.6
  _FieldSize("Field size yards",Float)=120
  _HazeColor("Horizon haze (linear)",Color)=(.52,.56,.66,1)
  _HazeYards("Haze half distance",Float)=1600
  _HazeMax("Haze max",Range(0,1))=.62
 }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  CBUFFER_START(UnityPerMaterial)
   float4 _BaseMap_ST; half4 _GrassTint, _HazeColor; float _TileYards, _FieldSize, _HazeYards; half _HazeMax;
  CBUFFER_END
  TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
  struct A { float4 p:POSITION; float3 n:NORMAL; half4 c:COLOR; };
  struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; half4 c:COLOR; };
  float H2(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
  float2 H22(float2 p) { float3 q = frac(float3(p.xyx) * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
  float VN(float2 x) { float2 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
   return lerp(lerp(H2(i), H2(i + float2(1, 0)), f.x), lerp(H2(i + float2(0, 1)), H2(i + float2(1, 1)), f.x), f.y); }
  V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); o.c = a.c; return o; }
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   half4 frag(V i) : SV_Target {
    float3 w = i.w; half3 n = normalize(i.n);
    float dist = distance(w, _WorldSpaceCameraPos);
    // ---- the near grass: photo detail at two scales, fading out before it can shimmer
    float2 uv = w.xz / _TileYards;
    half3 photo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
    half3 photo2 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv * .23 + .37).rgb;
    half pl = dot(photo, half3(.3, .59, .11)), pl2 = dot(photo2, half3(.3, .59, .11));
    half nearDetail = saturate(1 - dist / 140.0);
    half3 grass = i.c.rgb * _GrassTint.rgb;
    grass *= lerp(1, clamp(pl / .17, .55, 1.5), nearDetail * .8) * lerp(1, clamp(pl2 / .17, .75, 1.25), saturate(1 - dist / 400.0) * .6);
    grass *= lerp(.86, 1.12, VN(w.xz / 23.0)) * lerp(.92, 1.06, VN(w.xz / 7.0 + 11.0));
    // ---- the fields: nearest two Voronoi seeds (jittered grid), border distance for the hedges
    float2 g = w.xz / _FieldSize, gi = floor(g), gf = frac(g);
    float d1 = 9, d2 = 9; float2 id1 = 0, m1 = 0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
     float2 o = float2(x, y), s = o + .15 + .7 * H22(gi + o), r = s - gf; float d = dot(r, r);
     if (d < d1) { d2 = d1; d1 = d; id1 = gi + o; m1 = r; } else if (d < d2) d2 = d;
    }
    // border distance (second pass, the exact bisector distance)
    float edge = 9;
    for (int y2 = -2; y2 <= 2; y2++) for (int x2 = -2; x2 <= 2; x2++) {
     float2 o = float2(x2, y2), s = o + .15 + .7 * H22(gi + o), r = s - gf;
     float2 dd = r - m1; if (dot(dd, dd) > 1e-5) edge = min(edge, dot(.5 * (m1 + r), normalize(dd)));
    }
    float edgeYd = edge * _FieldSize;
    float kind = H2(id1 * 1.7 + 3.1);
    half3 pasture = half3(.105, .175, .045), hay = half3(.30, .26, .10), cut = half3(.42, .37, .19), crop = half3(.075, .14, .05), meadow = half3(.17, .20, .06);
    half3 field = kind < .42 ? pasture : kind < .62 ? meadow : kind < .78 ? hay : kind < .9 ? crop : cut;
    field *= lerp(.85, 1.12, H2(id1 + 9.3));
    // rows / mowing lines inside a field, at the field's own angle, softening with distance
    float ang = H2(id1 + 5.1) * 3.14159; float2 dir = float2(cos(ang), sin(ang));
    float rows = sin(dot(w.xz, dir) * (kind > .62 ? .9 : .35)) * .5 + .5;
    field *= lerp(1, lerp(.88, 1.08, rows), saturate(1 - dist / 900.0) * (kind < .42 ? .4 : .9));
    field *= lerp(.9, 1.08, VN(w.xz / 31.0 + id1 * 7.0));
    // hedgerow: dark, a little blue-green, ~5 yd wide, broken where gates and gaps are
    float gap = step(.18, VN(w.xz / 40.0 + 2.0));
    float fwE = fwidth(edgeYd);
    half hedge = (1 - smoothstep(1.2, 3.2 + fwE, edgeYd)) * gap * saturate(1.6 - fwE * .3);   // thin lines fade before they alias
    half3 hedgeC = half3(.035, .06, .025) * lerp(.8, 1.2, VN(w.xz / 3.0));
    field = lerp(field, hedgeC, hedge);
    // far away the patchwork averages out (no shimmer at 1-4 km), and woods appear where the real copses stop (~650 yd)
    half3 avgField = half3(.15, .19, .07);
    field = lerp(avgField, field, saturate(1 - (dist - 1100) / 1400));
    half woodN = VN(w.xz / 170.0 + 9.0) * .8 + VN(w.xz / 45.0 + 3.0) * .2;
    half wood = smoothstep(.62, .68, woodN) * saturate((dist - 650) / 300);
    half3 woodC = half3(.032, .058, .024) * lerp(.65, 1.35, VN(w.xz / 7.0)) * lerp(.8, 1.15, VN(w.xz / 23.0 + 5.0));
    field = lerp(field, woodC, wood);
    half fieldMask = smoothstep(.0, 1, i.c.a);
    half3 albedo = lerp(grass, field, fieldMask);
    // ---- light
    Light sun = GetMainLight(TransformWorldToShadowCoord(w));
    half ndl = saturate(dot(n, sun.direction));
    half3 c = albedo * (SampleSH(n) * .95 + sun.color * ndl * sun.shadowAttenuation);
    // hedges stand up: a faint lit top line on the sun side (reads as height from afar)
    c += albedo * hedge * .35 * sun.color * saturate(dot(normalize(float3(m1.x, 1.4, m1.y)), sun.direction));
    // ---- aerial perspective (independent of fog)
    half haze = _HazeMax * (1 - exp2(-dist / _HazeYards));
    c = lerp(c, _HazeColor.rgb, haze);
    return half4(c, 1);
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
   HLSLPROGRAM
   #pragma vertex shadow
   #pragma fragment zero
   float3 _LightDirection;
   float4 shadow(A a) : SV_POSITION {
    float3 w = TransformObjectToWorld(a.p.xyz), n = TransformObjectToWorldNormal(a.n);
    float4 p = TransformWorldToHClip(ApplyShadowBias(w, n, _LightDirection));
    #if UNITY_REVERSED_Z
    p.z = min(p.z, UNITY_NEAR_CLIP_VALUE * p.w);
    #else
    p.z = max(p.z, UNITY_NEAR_CLIP_VALUE * p.w);
    #endif
    return p;
   }
   half4 zero() : SV_Target { return 0; }
   ENDHLSL
  }
  Pass {
   Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
   HLSLPROGRAM
   #pragma vertex dvert
   #pragma fragment dfrag
   float4 dvert(A a) : SV_POSITION { return TransformObjectToHClip(a.p.xyz); }
   half4 dfrag() : SV_Target { return 0; }
   ENDHLSL
  }
 }
 Fallback Off
}
