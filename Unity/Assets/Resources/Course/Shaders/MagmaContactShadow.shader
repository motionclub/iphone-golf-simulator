// magma2 11-24: contact shadow / ground occlusion under boulders, spires and plants (MagmaBackdrop.ContactShadows).
// A flat quad on the ground, multiplied over what is there: darkest at the centre, gone at the rim. UV0 = -1..1 across
// the quad; vertex colour a = strength. Cheap: one blend, no texture.
Shader "GolfArcade/MagmaContactShadow"
{
    Properties { _Strength("Darkening at the centre", Range(0,1)) = .62 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend DstColor Zero ZWrite Off Cull Off Offset -2, -2
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half _Strength; CBUFFER_END
            struct A { float4 p:POSITION; float2 uv:TEXCOORD0; half4 c:COLOR; };
            struct V { float4 p:SV_POSITION; float2 uv:TEXCOORD0; half a:TEXCOORD1; };
            V vert(A a) { V o; o.p = TransformObjectToHClip(a.p.xyz); o.uv = a.uv; o.a = a.c.a; return o; }
            half4 frag(V i) : SV_Target
            {
                half d = length(i.uv);
                half k = (1 - smoothstep(.25, 1, d)); k *= k;
                return half4((1 - k * _Strength * i.a).xxx, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
