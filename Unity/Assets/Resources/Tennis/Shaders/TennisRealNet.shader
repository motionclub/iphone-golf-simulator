// map-polish 11-24 (tennis): a real knotted net. uv = metres along the net (x) and up from the ground (y).
// Each square of cord is drawn analytically and anti-aliased: close up you see 3 mm twisted cord and knots; once a cord is
// thinner than a pixel it becomes the right average coverage, so the net reads as a fine dark veil, never a moire grid.
// A light breeze ripples the panel a centimetre or two.
Shader "GolfArcade/TennisRealNet"
{
    Properties
    {
        _Colour("Cord", Color) = (.025,.028,.03,1)
        _Mesh("Square (m)", Float) = .042
        _Cord("Cord width (m)", Float) = .0034
        _Sway("Breeze (m)", Float) = .012
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-60" }
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Colour; float _Mesh, _Cord, _Sway;
            CBUFFER_END
            struct A { float4 p:POSITION; float2 uv:TEXCOORD0; half4 c:COLOR; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; float2 uv:TEXCOORD1; half fog:TEXCOORD2; half edge:TEXCOORD3; };
            V vert(A a)
            {
                V o; float3 w = TransformObjectToWorld(a.p.xyz);
                float t = _Time.y;
                // pinned at posts, tape and ground (vertex colour r = free to move)
                w.z += a.c.r * _Sway * (sin(w.x * 1.3 + t * 1.7) * .6 + sin(w.x * 3.1 - t * 2.3 + w.y * 4) * .4);
                o.w = w; o.p = TransformWorldToHClip(w); o.uv = a.uv; o.fog = ComputeFogFactor(o.p.z); o.edge = a.c.g; return o;
            }
            half Line(float x, float fw, float width)
            {
                float d = abs(frac(x) - .5);                         // 0 at the cord (cords sit on half-integers of x)
                d = .5 - d;                                          // distance to nearest integer line, in squares
                half sharp = saturate((width * .5 - d) / max(fw, 1e-5) + .5);
                half avg = width;                                    // coverage once the cord is sub-pixel
                return lerp(sharp, avg, saturate(fw * 2.2 - .35));
            }
            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float2 g = i.uv / _Mesh;
                float2 fw = fwidth(g);
                float wq = _Cord / _Mesh;
                half cx = Line(g.x, fw.x, wq), cy = Line(g.y, fw.y, wq);
                half cov = 1 - (1 - cx) * (1 - cy);
                // knots: a touch more cord where lines cross
                float2 k = abs(frac(g) - .5); half knot = saturate(1 - length(.5 - k) / (wq * 1.4)) * (1 - saturate(max(fw.x, fw.y) * 3));
                cov = saturate(cov + knot * .6);
                // the denser binding along the bottom and the vertical lacing at each end
                cov = max(cov, i.edge * .55);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.w));
                half3 V = SafeNormalize(GetWorldSpaceViewDir(i.w));
                // cord is a round strand: lit from every side, a little sheen
                half lit = .55 + .45 * saturate(dot(sun.direction, V) * -.5 + .5);
                half3 col = _Colour.rgb * (SampleSH(half3(0, 1, 0)) * 1.1 + sun.color * sun.shadowAttenuation * lit * .9);
                col += sun.color * sun.shadowAttenuation * .012 * pow(saturate(dot(reflect(-sun.direction, half3(0, 0, front ? 1 : -1)), V)), 8);
                return half4(MixFog(col, i.fog), saturate(cov) * _Colour.a);
            }
            ENDHLSL
        }
    }
}
