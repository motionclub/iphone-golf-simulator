// Lacquered lane wood: URP PBR (albedo, normal, metallic/smoothness map like Lit) plus the planar mirror
// BowlingLaneMirror renders into _BowlingLaneReflection (a proper camera under the floor, so its image is the
// mirror flipped left-right: sampled at 1 - u). Fresnel-weighted, rippled a little by the board normals.
Shader "GolfArcade/BowlingLane"
{
 Properties
 {
  _BaseMap("Albedo", 2D) = "white" {}
  _BaseColor("Tint", Color) = (1,1,1,1)
  _BumpMap("Normal", 2D) = "bump" {}
  _BumpScale("Normal strength", Float) = .35
  _MetallicGlossMap("Metallic (R) Smoothness (A)", 2D) = "white" {}
  _Smoothness("Smoothness", Range(0,1)) = .95
  _Mirror("Mirror strength", Range(0,2)) = .6
  _MirrorDistort("Mirror ripple", Range(0,.05)) = .006
  _MirrorStreak("Mirror streak (screen v per tap)", Range(0,.02)) = .006
  // map-polish 11-24 (BowlingRealism): a real lane's surface, worked out in world space (foul line z = 0, lanes every _LanePitch in x)
  _Real("Real lane (0 = the old look)", Float) = 0
  _WoodTint("Wood tint", Color) = (1,1,1,1)
  _WoodSat("Wood saturation", Float) = 1
  _BoardVar("Board tone variation", Float) = .08
  _Seam("Board seam darkness", Float) = .3
  _BoardTilt("Board crown tilt", Float) = .03
  _OilLength("Oil pattern length (m)", Float) = 12.2
  _OilSmooth("Smoothness in the oil", Float) = .975
  _DrySmooth("Smoothness on the dry backend", Float) = .74
  _ApproachSmooth("Approach smoothness", Float) = .6
  _MirrorOil("Mirror in the oil", Float) = 1.25
  _MirrorDry("Mirror on the dry backend", Float) = .45
  _MirrorApproach("Mirror on the approach", Float) = .22
  _StreakOil("Mirror blur in the oil", Float) = .0022
  _StreakDry("Mirror blur on the backend", Float) = .011
  _Track("Ball track strength", Float) = 1
  _LanePitch("Lane pitch (m)", Float) = 1.65
  _DebugOil("Debug: paint the oil", Float) = 0
  _AO("Contact occlusion (ball returns, gutter lips, pit edge)", Float) = 0
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
  Pass
  {
   Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
   #pragma multi_compile_fog
   #pragma multi_compile_instancing
   #define _NORMALMAP 1
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   TEXTURE2D(_BumpMap); TEXTURE2D(_MetallicGlossMap);
   TEXTURE2D(_BowlingLaneReflection); SAMPLER(sampler_BowlingLaneReflection);
   CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST; half4 _BaseColor; half _BumpScale, _Smoothness, _Mirror, _MirrorDistort, _MirrorStreak;
    half _Real; half4 _WoodTint; half _WoodSat, _BoardVar, _Seam, _BoardTilt, _OilLength, _OilSmooth, _DrySmooth, _ApproachSmooth;
    half _MirrorOil, _MirrorDry, _MirrorApproach, _StreakOil, _StreakDry, _Track, _LanePitch, _DebugOil, _AO;
   CBUFFER_END

   float H11(float n) { return frac(sin(n * 12.9898) * 43758.5453); }
   float H21(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
   // smooth value noise along z, one track per board
   float BoardNoise(float board, float z, float scale)
   {
    float u = z / scale; float i0 = floor(u); float f = smoothstep(0, 1, u - i0);
    return lerp(H21(float2(board, i0)), H21(float2(board, i0 + 1)), f);
   }
   // a 2D value noise (scuffs)
   float VNoise(float2 p)
   {
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + 1), f.x), f.y);
   }

   struct A { float4 p:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct V { float4 p:SV_POSITION; float2 uv:TEXCOORD0; float3 w:TEXCOORD1; half3 n:TEXCOORD2; half4 t:TEXCOORD3; half fog:TEXCOORD4; };

   V vert(A a)
   {
    UNITY_SETUP_INSTANCE_ID(a); V o;
    o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w);
    VertexNormalInputs ni = GetVertexNormalInputs(a.n, a.t);
    o.n = ni.normalWS; o.t = half4(ni.tangentWS, a.t.w * GetOddNegativeScale());
    o.uv = TRANSFORM_TEX(a.uv, _BaseMap); o.fog = ComputeFogFactor(o.p.z);
    return o;
   }

   half4 frag(V i) : SV_Target
   {
    half4 alb = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
    half3 nts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv), _BumpScale);
    half4 mg = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_BaseMap, i.uv);
    half mirror = _Mirror, streak = _MirrorStreak, oil = 0, smul = _Smoothness;
    if (_Real > .5)
    {
     // where on the lane: boards counted across each lane (39 of them), z from the foul line
     const float HalfW = .52705, BoardW = 1.0541 / 39;
     float xl = i.w.x - round(i.w.x / _LanePitch) * _LanePitch;
     float bc = (xl + HalfW) / BoardW, board = floor(bc), bf = frac(bc);
     float z = i.w.z;
     float approach = 1 - step(0, z), deck = step(17.86, z), bed = (1 - approach) * (1 - deck);
     // boards come in staggered lengths (~3.3 m): each piece its own tone
     float piece = floor((z + H11(board + 3.1) * 3.3) / 3.3);
     float hb = H21(float2(board, piece));
     half l = dot(alb.rgb, half3(.3, .59, .11));
     alb.rgb = lerp(l.xxx, alb.rgb, _WoodSat) * _WoodTint.rgb * (1 + (hb - .5) * _BoardVar);
     // the glue lines between boards and at the butt joints: thin and dark, gone before they alias
     float fwb = fwidth(bc);
     float seam = saturate(1 - min(bf, 1 - bf) / max(.045, fwb)) * saturate(1.2 - fwb * 3);
     float pz = frac((z + H11(board + 3.1) * 3.3) / 3.3) * 3.3, fwz = fwidth(z);
     float butt = saturate(1 - min(pz, 3.3 - pz) / max(.0015, fwz)) * saturate(1 - fwz * 20) * (1 - approach * .5);
     alb.rgb *= 1 - _Seam * max(seam, butt);
     // each board crowned or cupped a little: the mirror breaks into board-wide strips
     nts.x += (H11(board * 1.71 + 7) - .5) * _BoardTilt;
     // the oil: a house shot to _OilLength, heavier through the middle boards, streaked along the boards
     float oz = smoothstep(-.02, .25, z) * (1 - smoothstep(_OilLength - 2.4, _OilLength + .6, z));
     float edge = abs(bc - 19.5) / 19.5;
     float crown = lerp(1, .5, smoothstep(.42, .92, edge));
     float streaks = BoardNoise(board, z, 1.3) * .6 + BoardNoise(board + 50, z, .37) * .4;
     oil = saturate(oz * crown * (.82 + .36 * (streaks - .5))) * bed;
     // the ball track (right-handers' boards 7-14): oil worn thin in the front, carried down past the pattern
     float track = smoothstep(5.5, 7.5, bc) * (1 - smoothstep(13.5, 16, bc)) * smoothstep(.8, 3.5, z) * bed * _Track;
     oil = lerp(oil, oil * .72 + .22 * (1 - oz) * smoothstep(_OilLength - 1, _OilLength + 3, z) * (1 - smoothstep(15, 17.5, z)), track);
     half sm = lerp(_DrySmooth, _OilSmooth, oil);
     // the approach: satin, the slide zone by the foul line scuffed paler and rougher (shoe leather)
     float2 sp = float2(xl * 9, z * 4);
     float scuff = approach * smoothstep(-1.9, -.5, z) * (1 - smoothstep(-.12, 0, z)) * (1 - smoothstep(.2, .55, abs(xl))) * (.5 + .7 * VNoise(sp) * VNoise(sp * 3.1));
     alb.rgb = lerp(alb.rgb, alb.rgb * 1.08 + .025, saturate(scuff));
     sm = lerp(sm, _ApproachSmooth * (1 - .35 * saturate(scuff)), approach);
     sm = lerp(sm, .8, deck);
     mg.a = sm; smul = 1;
     mirror = lerp(lerp(_MirrorDry, _MirrorOil, oil), _MirrorApproach, approach) * _Mirror;
     streak = lerp(_StreakDry, _StreakOil, oil) * (1 + approach * 2);
     // contact occlusion the screen-space AO misses on phones: under each ball return (every other lane gap, behind the
     // foul line), along the gutter lips, toward the pit edge and in the corners of the deck against the kickbacks
     if (_AO > 0)
     {
      float pairX = i.w.x - (round((i.w.x / _LanePitch - .5) / 2) * 2 + .5) * _LanePitch;
      float2 rd = float2(abs(pairX) - .3, max(z + 4.7, -6.35 - z));
      float under = 1 - saturate(length(max(rd, 0)) / .32);
      under *= approach;
      float lip = 1 - saturate(min(bc, 39 - bc) / 1.4);
      float pit = smoothstep(18.6, 19.15, z) * deck;
      float corner = deck * (1 - saturate(min(bc, 39 - bc) / 3.5));
      float occl = saturate(under * .55 + lip * .22 * (1 - approach) + pit * .45 + corner * .25);
      alb.rgb *= 1 - occl * _AO;
      mirror *= 1 - occl * .6 * _AO;
     }
     if (_DebugOil > .5) alb.rgb = lerp(half3(.9, .2, .1), half3(.1, .4, 1), oil) * (1 - .6 * approach);
    }
    half3 bit = i.t.w * cross(i.n, i.t.xyz);
    half3 nws = normalize(TransformTangentToWorld(nts, half3x3(i.t.xyz, bit, i.n)));

    InputData d = (InputData)0;
    d.positionWS = i.w; d.normalWS = nws; d.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(i.w));
    d.shadowCoord = TransformWorldToShadowCoord(i.w); d.fogCoord = i.fog; d.bakedGI = SampleSH(nws);
    d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.p); d.shadowMask = half4(1,1,1,1);

    SurfaceData s = (SurfaceData)0;
    s.albedo = alb.rgb; s.metallic = mg.r; s.smoothness = mg.a * smul; s.normalTS = nts; s.occlusion = 1; s.alpha = 1;
    half4 c = UniversalFragmentPBR(d, s);

    // the mirror: what stands on the lane, seen in the lacquer
    float2 suv = d.normalizedScreenSpaceUV; suv.x = 1 - suv.x;
    suv += nts.xy * _MirrorDistort;
    float st = streak;
    // lacquer smears what it mirrors along the lane: a short vertical blur on screen
    half3 refl = 0;
    [unroll] for (int k = -2; k <= 3; k++)
        refl += SAMPLE_TEXTURE2D(_BowlingLaneReflection, sampler_BowlingLaneReflection, suv + float2(0, k * st)).rgb;
    refl /= 6;
    half nv = saturate(dot(nws, d.viewDirectionWS));
    half fres = .08 + .92 * pow(1 - nv, 4);
    c.rgb += refl * mirror * fres * s.smoothness;
    c.rgb = MixFog(c.rgb, i.fog);
    return c;
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
 FallBack "Universal Render Pipeline/Lit"
}
