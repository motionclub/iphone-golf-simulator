// map-polish 11-24 (bowling crater): a real lava lake seen from the alley's slab, 45 m above it. Mostly a black, cooled
// skin broken into plates of two sizes (big rafts split by smaller fractures), the cracks thin and irregular, glowing only
// where the lake underneath is hot, a few torn-open patches of churning melt, all drifting slowly. World-space (metres).
Shader "GolfArcade/BowlingLavaCrust"
{
 Properties
 {
  _PlateSize("Big plate size (m)", Float) = 11
  _CrackSize("Small fracture size (m)", Float) = 3.2
  _Melt("Melt colour", Color) = (1, .32, .06, 1)
  _Hot("Hottest melt", Color) = (1.6, .7, .18, 1)
  _Crust("Crust colour", Color) = (.028, .024, .024, 1)
  _Glow("Glow (HDR)", Float) = 2.2
  _Drift("Drift (m/s)", Vector) = (.05, 0, -.03, 0)
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
  Pass
  {
   Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float _PlateSize, _CrackSize; half4 _Melt, _Hot, _Crust; half _Glow; float4 _Drift;
   CBUFFER_END
   struct A { float4 p:POSITION; float3 n:NORMAL; };
   struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; };
   V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); return o; }

   float2 H2(float2 p) { p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3))); return frac(sin(p) * 43758.5453); }
   float N(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    float a = H2(i).x, b = H2(i + float2(1, 0)).x, c = H2(i + float2(0, 1)).x, d = H2(i + 1).x; return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y); }
   float Fbm(float2 p) { return N(p) * .5 + N(p * 2.03 + 7) * .25 + N(p * 4.1 + 13) * .125 + N(p * 8.3 + 29) * .0625; }
   // distance to the nearest cell border (F2 - F1), and the cell's id
   float Edge(float2 q, out float2 id)
   {
    float2 c = floor(q), f = frac(q); float d1 = 8, d2 = 8; id = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
    { float2 g = float2(x, y), o = H2(c + g), r = g + o - f; float d = dot(r, r); if (d < d1) { d2 = d1; d1 = d; id = c + g; } else d2 = min(d2, d); }
    return sqrt(d2) - sqrt(d1);
   }

   half4 frag(V i) : SV_Target
   {
    float2 p = i.w.xz + _Drift.xz * _Time.y;
    float2 warp = float2(Fbm(p * .04), Fbm(p * .04 + 17)) * 6;
    float2 id1, id2;
    float e1 = Edge((p + warp) / _PlateSize, id1);                   // the rafts
    float e2 = Edge((p + warp * .6 + 31) / _CrackSize, id2);         // fractures inside them
    half heat = saturate(Fbm(p * .012 + 3) * 1.6 - .35);              // where the lake runs hot
    half churn = Fbm(p * .35 + float2(_Time.y * .06, -_Time.y * .04));
    // crack widths: the raft seams wider where hot, the fractures hairline and broken up by noise
    half w1 = (.03 + heat * .07) * (.6 + .8 * N(p * .3));
    half w2 = .025 * smoothstep(.35, .75, N(p * .5 + 5)) * (.4 + heat);
    half c1 = 1 - smoothstep(w1 * .35, w1, e1);
    half c2 = 1 - smoothstep(w2 * .3, w2 + 1e-4, e2);
    half crack = saturate(c1 + c2 * .7);
    half halo = exp(-e1 / max(w1 * 2.4, 1e-3)) * .25 * heat;           // the crust edge reddened by the heat below
    half open = smoothstep(.72, .86, heat + (Fbm(p * .05 + 9) - .5) * .5);   // torn-open melt
    half3 melt = lerp(_Melt.rgb, _Hot.rgb, saturate(churn * 1.2 - .1 + heat * .3));
    // the crust: dark basalt skin, rough, each raft its own tone, lit a little by the sky
    half3 n = normalize(i.n);
    half3 crust = _Crust.rgb * (.7 + .6 * Fbm(p * 1.7) + .25 * H2(id1).x) * (.6 + .4 * saturate(dot(n, _MainLightPosition.xyz)));
    crust += SampleSH(n) * .015;
    crust += _Melt.rgb * halo * .35;
    half3 col = lerp(crust, melt * _Glow * (.45 + .55 * heat), crack * (.35 + .65 * heat));
    col = lerp(col, melt * _Glow, open);
    return half4(col, 1);
   }
   ENDHLSL
  }
  Pass { Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask 0
   HLSLPROGRAM
   #pragma vertex v
   #pragma fragment f
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   float4 v(float4 p:POSITION):SV_POSITION { return TransformObjectToHClip(p.xyz); }
   half4 f():SV_Target { return 0; }
   ENDHLSL }
 }
}
