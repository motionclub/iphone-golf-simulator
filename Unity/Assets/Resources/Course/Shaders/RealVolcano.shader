// map-polish 11-24: the Magma Open stratovolcano (MagmaBackdrop.cs builds the mesh).
// Rock: the Wild Isles rock photo (Poly Haven, CC0) world-mapped from three sides at two scales, graded by zone:
// dark basalt on the steep flanks, lighter ash on the gentle slopes, oxidised red-brown scoria round the summit.
// Vertex colour (written by the mesh builder): R = hot lava (a river's core), G = cooled lava (black glassy halo),
// B = oxidised scoria, A = crater glow. UV: x = around (0..1), y = down the slope (0 crater .. 1 foot).
// Hot lava is emission: a moving crust (noise flowing downslope) breaks over an orange-to-yellow core, so bloom picks
// the rivers out of the dusk. No shadows (it is 1-2 km away), fogged like the rest of the scene.
Shader "GolfArcade/RealVolcano"
{
    Properties
    {
        _RockMap("Rock photo", 2D) = "grey" {}
        [Normal] _RockNormal("Rock photo normal", 2D) = "bump" {}
        _Basalt("Basalt", Color) = (.085,.08,.082,1)
        _Ash("Ash", Color) = (.2,.19,.19,1)
        _Scoria("Oxidised scoria", Color) = (.24,.13,.09,1)
        _Cooled("Cooled lava", Color) = (.028,.026,.03,1)
        _LavaHot("Lava core", Color) = (1,.62,.20,1)
        _LavaWarm("Lava flow", Color) = (1,.24,.035,1)
        _Glow("Lava emission", Float) = 3.2
        _Scale("Rock photo repeats per yard (macro)", Float) = .012
        _FlowSpeed("Crust speed", Float) = .02
        _Strata("Layered beds (caldera walls)", Range(0,1)) = 0
        _StrataHeight("Bed thickness (yd)", Float) = 9
        _LavaDeep("Lava edge (cooling, deep red)", Color) = (.5,.05,.008,1)
        _NormalStrength("Rock photo relief (triplanar normal)", Range(0,1.5)) = .8
        _Streaks("Weathering streaks down steep faces", Range(0,1)) = .6
        _StreakFreq("Streaks round the mesh (UV.x)", Float) = 700
        _Tubes("Lava in tubes: crusted stretches along a river", Range(0,1)) = .8
        _HazeColor("Aerial haze (away from the sun)", Color) = (.30,.27,.36,1)
        _HazeSun("Aerial haze (toward the sun)", Color) = (.55,.38,.36,1)
        _HazeDensity("Haze per yard", Float) = .00011
        _HazeMax("Haze at most", Range(0,1)) = .6
        _HazeHeight("Haze thins with height (yd)", Float) = 600
        _LakeY("Lava lake level (world y)", Float) = -10000
        _LakeGlow("Lake light on the rock above it", Float) = 0
        _LakeFall("Lake light falloff (yd)", Float) = 30
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Resources/Majestic/MajesticWeather.hlsl" // map-polish weather 11-24: WxAerial (no fog; far aerial perspective)
            CBUFFER_START(UnityPerMaterial)
                half4 _Basalt, _Ash, _Scoria, _Cooled, _LavaHot, _LavaWarm; half _Glow, _Strata; float _Scale, _FlowSpeed, _StrataHeight;
                half4 _LavaDeep, _HazeColor, _HazeSun; half _NormalStrength, _Streaks, _Tubes, _HazeMax, _LakeGlow; float _StreakFreq, _HazeDensity, _HazeHeight, _LakeY, _LakeFall;
            CBUFFER_END
            TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap); TEXTURE2D(_RockNormal); SAMPLER(sampler_RockNormal);
            struct A { float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 uv1:TEXCOORD1; half4 c:COLOR; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; float2 uv:TEXCOORD2; half4 c:COLOR; half fog:TEXCOORD3; half ao:TEXCOORD4; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); o.uv = a.uv; o.c = a.c; o.fog = ComputeFogFactor(o.p.z); o.ao = a.uv1.x > 0 ? a.uv1.x : 1; return o; }
            float H(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float N(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y); }
            half3 Tri(float3 w, half3 n, float s)
            {
                half3 b = pow(abs(n), 4); b /= dot(b, 1);
                return SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, w.zy * s).rgb * b.x + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, w.xz * s).rgb * b.y + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, w.xy * s).rgb * b.z;
            }
            // the rock photo's normal map projected from three sides (whiteout blend): relief on the walls as well as the slopes
            half3 TriN(float3 w, half3 n, float s)
            {
                half3 b = pow(abs(n), 4); b /= dot(b, 1);
                half3 tx = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, w.zy * s));
                half3 ty = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, w.xz * s));
                half3 tz = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, w.xy * s));
                tx = half3(tx.xy + n.zy, abs(tx.z) * n.x); ty = half3(ty.xy + n.xz, abs(ty.z) * n.y); tz = half3(tz.xy + n.xy, abs(tz.z) * n.z);
                return normalize(tx.zyx * b.x + ty.xzy * b.y + tz.xyz * b.z);
            }
            half4 frag(V i) : SV_Target
            {
                half3 n = normalize(i.n);
                // rock detail: macro + fine photo, as luminance relief (the colour comes from the zones)
                half3 macro = Tri(i.w, n, _Scale), fine = Tri(i.w, n, _Scale * 7.3);
                half rel = dot(macro, half3(.3, .59, .11)) * .6 + dot(fine, half3(.3, .59, .11)) * .4;
                rel = saturate(rel / .24);
                half slope = 1 - saturate(n.y);                                   // 0 flat .. 1 vertical (of the form, before the relief)
                half3 ng = n;
                // relief from the photo's normal map, from three sides; a coarser pass on the macro scale for the big blocks
                n = normalize(lerp(n, TriN(i.w, n, _Scale * 7.3), _NormalStrength * .8));
                n = normalize(lerp(n, TriN(i.w, ng, _Scale * 1.3), _NormalStrength * .5));
                half3 zone = lerp(_Ash.rgb, _Basalt.rgb, smoothstep(.25, .6, slope));
                zone = lerp(zone, _Scoria.rgb, i.c.b);
                half3 albedo = zone * lerp(.55, 1.35, rel);
                // magma2b: close to (hole 16's green sits at the foot of the cone) a third, finer photo layer and its relief,
                // so the flank reads as rock rather than a smooth dark slope; fades out by 150 yd (no cost beyond)
                float camDist = distance(_WorldSpaceCameraPos, i.w);
                if (camDist < 150)
                {
                    half nearK = 1 - smoothstep(80, 150, camDist);
                    half3 fine2 = Tri(i.w, ng, _Scale * 38);
                    half rel2 = saturate(dot(fine2, half3(.3, .59, .11)) / .24);
                    albedo *= lerp(1, lerp(.6, 1.4, rel2), nearK * .8) * lerp(1, 1.6, nearK);   // up close the basalt is grey, not black
                    n = normalize(lerp(n, TriN(i.w, n, _Scale * 38), nearK * _NormalStrength * .7));
                }
                // weathering: dark streaks washed down the steep faces from every ledge, a few pale ash streaks
                if (_Streaks > .001)
                {
                    float sx = i.uv.x * _StreakFreq;
                    half st = N(float2(sx, i.w.y * .012)) * .65 + N(float2(sx * 2.7 + 9, i.w.y * .03)) * .35;
                    half dark = smoothstep(.52, .8, st), pale = smoothstep(.2, .06, st);
                    half steep = smoothstep(.45, .8, 1 - ng.y);
                    albedo *= 1 - dark * .42 * _Streaks * steep;
                    albedo = lerp(albedo, _Ash.rgb * 1.25, pale * .3 * _Streaks * steep);
                }
                if (_Strata > .001)
                {
                    // a caldera wall is a stack of old lava flows: beds of different tone, some oxidised red, dark seams
                    // beds of uneven thickness that thin and swell along the wall
                    float y0 = i.w.y / _StrataHeight + (N(i.w.xz * .02) - .5) * 1.4 + (N(i.w.xz * .11) - .5) * .25;
                    float bedY = y0 + .32 * sin(y0 * 1.9 + N(i.w.xz * .008) * 6) + .18 * sin(y0 * 4.3 + 1.7);
                    float bed = floor(bedY), fb = frac(bedY);
                    half tone = lerp(.8, 1.18, H(float2(bed, 7.1))) * lerp(.9, 1.1, N(float2(i.uv.x * 60, bed)));
                    half red = step(.8, H(float2(bed, 3.3))) * smoothstep(.3, .6, N(float2(i.uv.x * 25, bed + .5)));
                    half3 bedCol = albedo * tone;
                    bedCol = lerp(bedCol, bedCol * half3(1.32, .9, .76), red * .7);
                    half seam = 1 - smoothstep(.0, .04, fb) * smoothstep(1.0, .95, fb);
                    bedCol *= 1 - seam * .35;
                    albedo = lerp(albedo, bedCol, _Strata * (1 - saturate(i.c.g)));
                }
                albedo = lerp(albedo, _Cooled.rgb * lerp(.7, 1.3, rel), saturate(i.c.g));
                Light sun = GetMainLight();
                half wrap = saturate((dot(n, sun.direction) + .25) / 1.25);
                // baked occlusion (UV1.x from the mesh builder): recesses, chutes, gullies and the rock under overhangs
                half ao = i.ao;
                half3 col = albedo * (SampleSH(n) * lerp(.9, 1.3, 1 - wrap) * ao + sun.color * wrap * lerp(.45, 1, ao));   // magma2b: more sky in the shade so the rock still reads
                // the lava lake lights the walls above it from below, strongest just over the surface
                if (_LakeGlow > .001)
                {
                    half up = exp(-max(0, i.w.y - _LakeY) / _LakeFall) * saturate(.55 - n.y * .45);
                    col += albedo * lerp(_LavaWarm.rgb, _LavaHot.rgb, .25) * up * _LakeGlow;
                }
                // glassy cooled lava catches the sky
                half3 v = SafeNormalize(GetWorldSpaceViewDir(i.w));
                half fres = pow(1 - saturate(dot(n, v)), 4);
                col += SampleSH(reflect(-v, n)) * fres * .25 * i.c.g;
                // hot lava: a crust that moves downslope and cracks over the glowing core
                float2 fuv = float2(i.uv.x * 900, i.uv.y * 140 - _Time.y * _FlowSpeed * 140);
                half crust = N(fuv * .35) * .6 + N(fuv * 1.1 + 7) * .4;
                half open = smoothstep(.38, .62, crust);
                half hot = saturate(i.c.r);
                // a real flow runs roofed over in stretches (tubes): crusted, only skylights and a dull seam glow, then
                // breaks out again; the stretches drift slowly downstream
                half tube = smoothstep(.45, .62, N(float2(i.uv.x * 40, i.uv.y * 26 - _Time.y * _FlowSpeed * 3)) * .7 + N(float2(i.uv.x * 90 + 3, i.uv.y * 70)) * .3);
                half sky = smoothstep(.7, .85, N(fuv * .6 + 21));
                hot *= lerp(1, lerp(.12, .7, sky), tube * _Tubes * smoothstep(.04, .12, i.uv.y));
                // blackbody: deep red at the cooling edges, orange, a yellow core only where hottest
                half3 lava = hot < .5 ? lerp(_LavaDeep.rgb, _LavaWarm.rgb, hot * 2) : lerp(_LavaWarm.rgb, _LavaHot.rgb, saturate((hot - .5) * 2 * open));
                half3 crustCol = _Cooled.rgb * 1.5 + _LavaWarm.rgb * .06;
                half3 lavaCol = lerp(crustCol, lava * _Glow, open * smoothstep(.05, .5, hot));
                col = lerp(col, lavaCol, smoothstep(.02, .35, saturate(i.c.r)));
                // the rivers and the crater light the rock round them
                col += _LavaWarm.rgb * i.c.g * .08 * _Glow * .25;
                col += albedo * lerp(_LavaWarm.rgb, _LavaHot.rgb, .3) * i.c.a * _Glow * 1.4;   // the rock lit by the lava beside it
                col += lerp(_LavaWarm.rgb, _LavaHot.rgb, .4) * i.c.a * i.c.a * _Glow * .7;
                // aerial perspective (the scene's fog may be off): extinction toward a haze lit by the low sun
                float3 vd = i.w - _WorldSpaceCameraPos; float dist = length(vd);
                half hf = lerp(.35, 1, exp(-max(0, i.w.y) / _HazeHeight));
                half k = (1 - exp(-dist * _HazeDensity * hf)) * _HazeMax;
                half toSun = pow(saturate(dot(vd / dist, sun.direction) * .5 + .5), 6);
                col = lerp(col, lerp(_HazeColor.rgb, _HazeSun.rgb, toSun), k);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
