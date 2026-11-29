// Chat 10 (work/majestic-all-maps): Magma Open's ash rough as cracked basalt plates with glowing lava seams
// (targets refs/holes/h21_offL.jpg, h10_tee.jpg: charcoal plates, thin orange-red cracks, hotter in patches).
// World-mapped (xz, yards), no textures: a Voronoi of plates, the seam = distance to the cell edge, anti-aliased
// with fwidth and averaged out with distance so it never shimmers. Glow is emission (bloom picks the cores up).
// Replaces the "Course N Ash" material on Magma holes only (MajesticLavaGround.Apply), reversibly.
Shader "GolfArcade/MajesticLavaGround"
{
    Properties
    {
        _Plate("Plate size (yd)", Float) = 2.4
        _Seam("Seam width (yd)", Float) = .06
        _GlowWidth("Glow falloff (yd)", Float) = .16
        _Basalt("Basalt", Color) = (.055,.05,.055,1)
        _BasaltHi("Basalt high", Color) = (.12,.105,.11,1)
        _Hot("Seam core", Color) = (1,.42,.08,1)
        _Ember("Seam glow", Color) = (.75,.12,.02,1)
        _Glow("Glow strength", Float) = 2.2
        _Patch("Hot patch scale (yd)", Float) = 26
        _Real("Real cooled basalt (map-polish 11-24)", Range(0,1)) = 0
        _RockMap("Rock scan", 2D) = "grey" {}
        [Normal] _RockNormal("Rock scan normal", 2D) = "bump" {}
        _RockTile("Rock scan tiles per yard", Float) = .32
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Plate, _Seam, _GlowWidth, _Glow, _Patch, _Real, _RockTile;
            half4 _Basalt, _BasaltHi, _Hot, _Ember;
        CBUFFER_END
        TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap); TEXTURE2D(_RockNormal); SAMPLER(sampler_RockNormal);
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct A { float4 p:POSITION; float3 n:NORMAL; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };

            float2 hash2(float2 c) { c = float2(dot(c, float2(127.1, 311.7)), dot(c, float2(269.5, 183.3))); return frac(sin(c) * 43758.5453); }
            float hash1(float2 c) { return frac(sin(dot(c, float2(41.3, 289.1))) * 15731.743); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash1(i), hash1(i + float2(1, 0)), f.x), lerp(hash1(i + float2(0, 1)), hash1(i + 1), f.x), f.y);
            }
            // distance to the nearest Voronoi edge (2-pass, Quilez) + the owning cell id
            float voronoiEdge(float2 x, out float2 cell)
            {
                float2 n = floor(x), f = frac(x), mg = 0, mr = 0; float md = 8;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                {
                    float2 g = float2(i, j), o = hash2(n + g) * .85 + .075, r = g + o - f; float d = dot(r, r);
                    if (d < md) { md = d; mr = r; mg = g; }
                }
                md = 8;
                for (int j2 = -1; j2 <= 1; j2++) for (int i2 = -1; i2 <= 1; i2++)   // 3x3, not 5x5: mobile cost
                {
                    float2 g = mg + float2(i2, j2), o = hash2(n + g) * .85 + .075, r = g + o - f;
                    if (dot(mr - r, mr - r) > .00001) md = min(md, dot(.5 * (mr + r), normalize(r - mr)));
                }
                cell = n + mg; return md;
            }

            V vert(A a)
            {
                V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w);
                o.n = TransformObjectToWorldNormal(a.n); o.fog = ComputeFogFactor(o.p.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 uv = i.w.xz / _Plate;
                // a little domain warp so the plates are not a regular honeycomb
                uv += (float2(vnoise(uv * .35), vnoise(uv * .35 + 19.7)) - .5) * lerp(.7, 2.2, _Real);   // real: strongly warped, no honeycomb
                uv += (float2(vnoise(uv * 1.3 + 4), vnoise(uv * 1.3 + 11)) - .5) * .35 * _Real;
                float2 cell; float edge = voronoiEdge(uv, cell) * _Plate;       // yards to the seam
                float px = max(fwidth(uv.x), fwidth(uv.y)) * _Plate;            // yards per pixel here
                float far = saturate((px - .05) / .25);                         // seams below a pixel: average them out
                float seamW = _Seam * lerp(1, .45, _Real), glowW = _GlowWidth * lerp(1, .5, _Real);   // magma2: thin live cracks
                float core = (1 - smoothstep(seamW - px, seamW + px, edge)) * (1 - far);
                float glow = exp(-edge / glowW) * (1 - far * .6);
                // hot patches: some seams run bright, most smoulder; each plate pulses a little on its own
                float patch = smoothstep(.35, .8, vnoise(i.w.xz / _Patch) * .7 + vnoise(i.w.xz / (_Patch * .37)) * .3);
                float pulse = .8 + .2 * sin(_Time.y * (.6 + hash1(cell) * .8) + hash1(cell + 7) * 6.283);
                float heat = (.12 + .88 * patch) * pulse;   // round 17: most seams smoulder, a few run hot (targets)
                // map-polish 11-24 real: cooled lava is mostly black rock; only the hot patches still show a thin red crack
                heat = lerp(heat, pow(patch, 2.2) * pulse, _Real);
                core *= lerp(1, smoothstep(.45, .8, patch), _Real);
                glow *= lerp(1, smoothstep(.35, .8, patch) * .6, _Real);
                far *= lerp(1, .3, _Real);
                // magma2 11-24: still an even orange grid round the tees: only the hottest part of a patch keeps open cracks,
                // and along any crack the glow comes and goes (most of its length has crusted over)
                float live = smoothstep(.45, .75, vnoise(i.w.xz * .45 + cell * .37) * .65 + vnoise(i.w.xz * 1.7 + 3) * .35);
                // magma2b: even inside a hot patch most of the web has crusted over: open cracks only at its core, the
                // halo of heat only along the live stretches
                core *= lerp(1, smoothstep(.72, .96, patch) * live * live, _Real);
                glow *= lerp(1, (.12 + .88 * live) * smoothstep(.58, .92, patch), _Real);
                // plates: charcoal, a little value per plate, darker toward the seam (the bevel)
                half3 albedo = lerp(_Basalt.rgb, _BasaltHi.rgb, hash1(cell) * .8 + vnoise(i.w.xz * .9) * .2);
                albedo *= lerp(.55, 1, saturate(edge / .5));
                half3 n = normalize(i.n);
                if (_Real > .001)
                {
                    // a photographed rock surface on every plate (world-mapped from above), darkened to cooled basalt
                    float2 ruv = i.w.xz * _RockTile;
                    half3 rock = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, ruv).rgb;
                    half rl = dot(rock, half3(.299, .587, .114));
                    half3 rockC = lerp(rl.xxx, rock, .35) * half3(.30, .29, .30) * (.75 + hash1(cell) * .4);
                    albedo = lerp(albedo, rockC * lerp(.6, 1, saturate(edge / .35)), _Real);
                    half2 rn = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, ruv)).xy;
                    n = normalize(lerp(n, normalize(n + half3(rn.x, 0, rn.y) * 1.2), _Real));
                    // magma2: pahoehoe. Each lobe's skin wrinkled into ropes as it flowed: curved ridges round a point
                    // upstream of the lobe, a hand's width apart, fading toward the lobe's edge
                    float camD = distance(_WorldSpaceCameraPos, i.w);
                    if (camD < 90) {   // magma2b: the ropes only near the camera (they cannot be seen further, and cost)
                    float2 o = float2(hash1(cell + 3.1), hash1(cell + 5.7)) * 2 - 1;
                    float2 rq = i.w.xz - (cell + .5 + o * 1.4) * _Plate;            // from the lobe's source
                    float rr = length(rq) + vnoise(i.w.xz * 1.7) * .35;
                    float ropePhase = rr * 7.5;
                    half rope = sin(ropePhase) * .5 + .5;
                    half ropeMask = smoothstep(.15, .5, edge) * (.5 + .5 * vnoise(i.w.xz * .6 + cell));
                    ropeMask *= 1 - smoothstep(60, 90, camD);
                    albedo *= lerp(1, lerp(.8, 1.18, rope), ropeMask * _Real);
                    half2 rg = normalize(rq + 1e-4) * cos(ropePhase) * .55 * ropeMask * _Real;
                    n = normalize(n - half3(rg.x, 0, rg.y) * (1 - smoothstep(60, 90, camD)));
                    }
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.w));
                half3 lit = albedo * (SampleSH(n) + sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation);
                // fresh basalt skin is glassy: a faint sky sheen at grazing angles (magma2)
                half3 vdir = SafeNormalize(GetWorldSpaceViewDir(i.w));
                lit += SampleSH(reflect(-vdir, n)) * pow(1 - saturate(dot(n, vdir)), 5) * .22 * _Real;
                half3 hotC = lerp(_Hot.rgb, _Ember.rgb * 1.6, .45 * _Real);   // real: deep orange-red, not yellow-orange
                half3 emit = (hotC * core * 1.6 + _Ember.rgb * glow * .3) * heat * _Glow
                           + _Ember.rgb * far * .06 * heat * _Glow;                  // far: the seams' average glow
                half3 col = MixFog(lit + emit, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 p:POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct A { float4 p:POSITION; float3 n:NORMAL; };
            float4 vert(A a) : SV_POSITION
            {
                float3 w = TransformObjectToWorld(a.p.xyz); float3 n = TransformObjectToWorldNormal(a.n);
                float4 p = TransformWorldToHClip(ApplyShadowBias(w, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    p.z = min(p.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    p.z = max(p.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return p;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
