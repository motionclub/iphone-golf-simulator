// RIP AUDIT 12-02 (work/sport-outfits-install-1202): flat id + linear eye depth, for Hero1130Audit (editor tests only).
// R = id (vertex colour red when _UseVCol = 1, else _AuditId), G = linear eye depth in metres.
Shader "Hidden/Hero1130Audit"
{
    Properties { _AuditId ("Id", Float) = 1 _UseVCol ("Use vertex colour", Float) = 0 _Lining ("Lining (never an outer face)", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            Name "Audit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) float _AuditId; float _UseVCol; float _Lining; CBUFFER_END
            struct A { float4 pos : POSITION; float4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float id : TEXCOORD0; float depth : TEXCOORD1; };
            V vert(A a)
            {
                V o; VertexPositionInputs p = GetVertexPositionInputs(a.pos.xyz);
                o.pos = p.positionCS; o.id = _UseVCol > .5 ? a.col.r : _AuditId; o.depth = -p.positionVS.z; return o;
            }
            // B = 1 where the outer (front) face of the mesh is seen: garments are wound outward, so skin in front of a garment's outer
            // face is skin through the cloth; in front of its inner face it is skin seen through an opening (neck, sleeve, hem)
            // _Lining = 1: the inner layer of a SOLIDIFIED garment (the plain kit's tee / shorts / socks / shoes): its faces point at the skin, so
            // seen through an opening they are front faces, but they are the inside of the cloth (B = 0), never its outside
            float4 frag(V i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target { return float4(i.id, i.depth, _Lining > .5 ? 0.0 : IS_FRONT_VFACE(facing, 1.0, 0.0), 1); }
            ENDHLSL
        }
    }
}
