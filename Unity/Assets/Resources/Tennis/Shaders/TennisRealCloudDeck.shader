// map-polish 11-24 (tennis): the cloud deck under the rooftop, seen from above at sunset. Domain-warped fbm in world
// space gives heaped cumulus tops with shadowed valleys; the tops catch the low sun (warm), valleys take the blue sky,
// the side toward the sun glows (forward scatter), and toward the horizon the deck melts into the photographed sky.
// It drifts slowly. Opaque, no texture besides the reflected sky.
Shader "GolfArcade/TennisRealCloudDeck"
{
    Properties
    {
        _SkyMap("Sky", 2D) = "grey" {}
        _SkyRot("Sky rotation", Float) = 0
        _Scale("Cloud cell (m)", Float) = 420
        _Lit("Sunlit tops", Color) = (1.0,.72,.52,1)
        _Shade("Shaded valleys", Color) = (.20,.25,.38,1)
        _Drift("Drift (m/s)", Vector) = (3,0,1.2,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_SkyMap); SAMPLER(sampler_SkyMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Lit, _Shade; float4 _Drift; float _Scale, _SkyRot;
            CBUFFER_END
            struct A { float4 p:POSITION; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); return o; }
            float H1(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H1(i), H1(i + float2(1, 0)), f.x), lerp(H1(i + float2(0, 1)), H1(i + 1), f.x), f.y); }
            float Fbm(float2 p, int oct) { float s = 0, a = .5; for (int k = 0; k < oct; k++) { s += a * VN(p); p = p * 2.03 + 17.1; a *= .5; } return s; }
            half3 Sky(float3 r, half lod)
            {
                float phi = atan2(r.z, r.x) - radians(_SkyRot);
                float2 uv = float2(frac(.5 - phi / 6.2831853), saturate(.5 + asin(clamp(r.y, -1, 1)) / 3.14159265));
                return SAMPLE_TEXTURE2D_LOD(_SkyMap, sampler_SkyMap, uv, lod).rgb;
            }
            float Height(float2 q)
            {
                float2 warp = float2(Fbm(q * .7 + 3.1, 3), Fbm(q * .7 + 8.7, 3)) - .5;
                float h = Fbm(q + warp * 1.2, 5);
                return smoothstep(.36, .72, h);
            }
            half4 frag(V i) : SV_Target
            {
                float3 w = i.w;
                float2 q = (w.xz + _Drift.xz * _Time.y) / _Scale;
                float dist = length(w - _WorldSpaceCameraPos);
                float e = 1.5 / _Scale;
                float h = Height(q), hx = Height(q + float2(e, 0)), hz = Height(q + float2(0, e));
                float3 n = normalize(float3((h - hx) * 4.0, 1, (h - hz) * 4.0));
                Light sun = GetMainLight();
                half3 Vd = normalize(_WorldSpaceCameraPos - w);
                half ndl = saturate(dot(n, sun.direction) * .8 + .25);
                // self-shadowing: valleys sit in the heaps' shade
                half occ = lerp(.35, 1, h);
                half3 col = lerp(_Shade.rgb, _Lit.rgb * sun.color, ndl * occ);
                col = lerp(col, _Shade.rgb * .7, (1 - h) * .35);
                // forward scatter: the edges toward the sun glow
                half fwd = pow(saturate(dot(-Vd, sun.direction)), 6);
                col += sun.color * _Lit.rgb * fwd * (1 - h) * .6;
                // into the horizon's air
                half3 toward = -Vd; toward.y = max(toward.y, .01);
                half3 air = Sky(normalize(float3(toward.x, .02, toward.z)), 3);
                half haze = 1 - exp(-dist / 4200);
                col = lerp(col, air, saturate(haze * 1.15));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
