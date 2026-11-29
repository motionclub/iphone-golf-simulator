// map-polish 11-24 (tennis): a photographed material mapped in world space (triplanar, or top-down for flat ground),
// with an anti-tiling second sample at an odd scale and rotation, broad tone variation, and real normals.
// Used for the resort lawn, paving, clubhouse stucco and roof tiles, and the rooftop deck.
Shader "GolfArcade/TennisRealSurface"
{
    Properties
    {
        _Albedo("Photo albedo", 2D) = "grey" {}
        [Normal] _Normal("Photo normal", 2D) = "bump" {}
        _Tint("Tint (x photo / its mean)", Color) = (1,1,1,1)
        _Mean("Photo mean (linear)", Color) = (.5,.5,.5,1)
        _Scale("Repeats per metre", Float) = .5
        _NormalStrength("Normal strength", Range(0,2)) = 1
        _Smoothness("Smoothness", Range(0,1)) = .2
        _Variation("Broad tone variation", Range(0,1)) = .15
        _TopOnly("Top-down mapping only", Float) = 0
        _Stripes("Mowing stripes (m wide, 0 off)", Float) = 0
        _StripeDir("Stripe direction (x,z)", Vector) = (0,1,0,0)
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Albedo); SAMPLER(sampler_Albedo); TEXTURE2D(_Normal); SAMPLER(sampler_Normal);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint, _Mean; float _Scale, _NormalStrength, _Smoothness, _Variation, _TopOnly, _Stripes; float4 _StripeDir;
            CBUFFER_END
            struct A { float4 p:POSITION; float3 n:NORMAL; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); o.fog = ComputeFogFactor(o.p.z); return o; }
            float H1(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H1(i), H1(i + float2(1, 0)), f.x), lerp(H1(i + float2(0, 1)), H1(i + 1), f.x), f.y); }

            // one planar sample, blended with a rotated, rescaled copy where a slow noise says so (hides the repeat)
            void Planar(float2 uv, float mix, out half3 c, out half3 nt)
            {
                float2 uv2 = float2(uv.x * .766 - uv.y * .643, uv.x * .643 + uv.y * .766) * .73 + .31;
                half3 c1 = SAMPLE_TEXTURE2D(_Albedo, sampler_Albedo, uv).rgb, c2 = SAMPLE_TEXTURE2D(_Albedo, sampler_Albedo, uv2).rgb;
                half3 n1 = UnpackNormal(SAMPLE_TEXTURE2D(_Normal, sampler_Normal, uv)), n2 = UnpackNormal(SAMPLE_TEXTURE2D(_Normal, sampler_Normal, uv2));
                c = lerp(c1, c2, mix); nt = normalize(lerp(n1, n2, mix));
            }

            half4 frag(V i) : SV_Target
            {
                float3 w = i.w; half3 n0 = normalize(i.n);
                float3 q = w * _Scale;
                half mix = smoothstep(.3, .7, VN(w.xz * .11 + 3.7));
                half3 c, nt, albedo, nrm;
                if (_TopOnly > .5 || abs(n0.y) > .985)
                {
                    Planar(q.xz, mix, c, nt);
                    albedo = c; nrm = normalize(half3(nt.x * _NormalStrength, 1, nt.y * _NormalStrength) * half3(1, sign(n0.y), 1));
                    if (n0.y < 0) nrm = n0;
                }
                else
                {
                    half3 b = pow(abs(n0), 4); b /= dot(b, 1);
                    half3 cx, cy, cz, nx, ny, nz;
                    Planar(q.zy, mix, cx, nx); Planar(q.xz, mix, cy, ny); Planar(q.xy, mix, cz, nz);
                    albedo = cx * b.x + cy * b.y + cz * b.z;
                    // whiteout-style triplanar normals
                    half3 tx = half3(0, nx.y, nx.x) * _NormalStrength, ty = half3(ny.x, 0, ny.y) * _NormalStrength, tz = half3(nz.x, nz.y, 0) * _NormalStrength;
                    nrm = normalize(n0 + tx * b.x + ty * b.y + tz * b.z);
                }
                albedo = albedo / max(_Mean.rgb, .01) * _Tint.rgb;
                half broad = (VN(w.xz * .07) - .5) + (VN(w.xz * .23 + 5) - .5) * .5;
                albedo *= 1 + broad * _Variation;
                if (_Stripes > 0)
                {
                    float2 sd = normalize(_StripeDir.xy);
                    float band = frac(dot(w.xz, float2(sd.y, -sd.x)) / _Stripes);
                    half3 V0 = SafeNormalize(GetWorldSpaceViewDir(w));
                    half lean = dot(V0.xz, sd) * (band < .5 ? 1 : -1);   // mowed grass leans: bands swap brightness with the view
                    albedo *= 1 + lean * .12;
                }
                InputData input = (InputData)0;
                input.positionWS = w; input.normalWS = nrm; input.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(w));
                input.shadowCoord = TransformWorldToShadowCoord(w); input.fogCoord = i.fog; input.bakedGI = SampleSH(nrm);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.p); input.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = saturate(albedo); s.alpha = 1; s.occlusion = 1; s.smoothness = _Smoothness; s.normalTS = half3(0, 0, 1);
                half4 col = UniversalFragmentPBR(input, s);
                col.rgb = MixFog(col.rgb, i.fog);
                return col;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    Fallback "Universal Render Pipeline/Lit"
}
