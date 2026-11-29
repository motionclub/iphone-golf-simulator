// map-polish 11-24: the eruption column (MagmaBackdrop.Plume). Each puff is a camera-facing quad built in the vertex
// shader from its centre (POSITION), corner (UV0, -1..1) and size/angle (UV1); colour.r = lava underglow, colour.a =
// opacity, colour.g = seed. The puff is a soft billow of value noise, lit as a rounded volume: sun on the top and
// sides, the orange of the lava from below, ash brown-grey in between. Sorted back to front on the CPU.
Shader "GolfArcade/VolcanoSmoke"
{
    Properties
    {
        _Ash("Ash colour", Color) = (.34,.31,.31,1)
        _Under("Lava underglow", Color) = (1,.34,.08,1)
        _UnderStrength("Underglow strength", Float) = 2.2
        _Flash("Lightning flash", Float) = 0
        _HazeColor("Aerial haze (away from the sun)", Color) = (.30,.27,.36,1)
        _HazeSun("Aerial haze (toward the sun)", Color) = (.55,.38,.36,1)
        _HazeDensity("Haze per yard", Float) = .00011
        _HazeMax("Haze at most", Range(0,1)) = .5
        _Noise("Value noise (64 x 64, tiling)", 2D) = "grey" {}
        _HasNoise("Use the noise texture", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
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
            CBUFFER_START(UnityPerMaterial) half4 _Ash, _Under, _HazeColor, _HazeSun; half _UnderStrength, _Flash, _HazeMax; float _HazeDensity, _HasNoise; CBUFFER_END
            struct A { float4 p:POSITION; float2 corner:TEXCOORD0; float2 sa:TEXCOORD1; half4 c:COLOR; };
            struct V { float4 p:SV_POSITION; float2 uv:TEXCOORD0; half4 c:COLOR; half fog:TEXCOORD1; float3 right:TEXCOORD2; float3 up:TEXCOORD3; float3 w:TEXCOORD4; };
            V vert(A a)
            {
                V o;
                float3 centre = TransformObjectToWorld(a.p.xyz);
                float3 toCam = normalize(_WorldSpaceCameraPos - centre);
                float3 right = normalize(cross(float3(0, 1, 0), toCam)); float3 up = cross(toCam, right);
                float s = sin(a.sa.y), c = cos(a.sa.y);
                float2 k = float2(a.corner.x * c - a.corner.y * s, a.corner.x * s + a.corner.y * c);
                // perf (magma2): a puff filling the screen costs a full-screen blend and reads as a flat grey veil anyway:
                // fade it as it nears half the screen height, and collapse it (no pixels) beyond
                float dist = distance(_WorldSpaceCameraPos, centre);
                float frac = a.sa.x * abs(UNITY_MATRIX_P[1][1]) / max(dist, .01);
                half near = 1 - smoothstep(.22, .45, frac);
                float3 w = centre + (right * k.x + up * k.y) * a.sa.x * step(.001, near);
                o.p = TransformWorldToHClip(w); o.uv = a.corner; o.c = a.c; o.c.a *= near; o.fog = ComputeFogFactor(o.p.z);
                o.right = right; o.up = up; o.w = w;
                return o;
            }
            // perf (magma2): value noise from a 64 x 64 tiling texture (MagmaBackdrop fills it), one fetch instead of four
            // sine hashes; with no texture bound it falls back to the hash
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            float H(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float N(float2 p)
            {
                if (_HasNoise > .5) return SAMPLE_TEXTURE2D_LOD(_Noise, sampler_Noise, (p + .5) / 64.0, 0).r;
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y);
            }
            half4 frag(V i) : SV_Target
            {
                float2 uv = i.uv; float seed = i.c.g * 37.0;
                float d = length(uv);
                float t = _Time.y * .025;
                float2 q = uv * 1.6 + seed;
                float fbm = N(q + t) * .5 + N(q * 2.1 - t * 1.3 + 5) * .3 + N(q * 4.7 + t * 2 + 11) * .2;
                float dens = saturate((1 - d) * 1.35 + (fbm - .5) * 1.1) ;
                dens = smoothstep(.08, .75, dens);
                if (dens <= .002) discard;
                // a rounded billow's normal, wobbled by the noise
                float2 g = uv + (float2(N(q * 2 + 3), N(q * 2 + 9)) - .5) * .6;
                float nz = sqrt(saturate(1 - dot(g, g) * .8));
                float3 toCam = cross(i.right, i.up);
                float3 n = normalize(i.right * g.x + i.up * g.y + toCam * nz);
                Light sun = GetMainLight();
                half lit = saturate(dot(n, sun.direction) * .6 + .45);
                half3 col = _Ash.rgb * (SampleSH(n) * .75 + sun.color * lit * .85);
                // lava light from below: on the low puffs and the undersides of every billow
                half under = saturate(-n.y * .7 + .35) * i.c.r;
                col += _Under.rgb * under * _UnderStrength * (.6 + .4 * fbm);
                col *= lerp(.7, 1.12, fbm);
                col += half3(.55, .6, 1.0) * _Flash * (.35 + .65 * fbm) * (1 - i.c.r * .5);   // volcanic lightning lights the ash from inside
                // aerial perspective, as RealVolcano (the scene fog may be off)
                float3 vd = i.w - _WorldSpaceCameraPos; float dist = length(vd);
                half k = (1 - exp(-dist * _HazeDensity)) * _HazeMax;
                half toSun = pow(saturate(dot(vd / dist, sun.direction) * .5 + .5), 6);
                col = lerp(col, lerp(_HazeColor.rgb, _HazeSun.rgb, toSun), k);
                return half4(MixFog(col, i.fog), dens * i.c.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
