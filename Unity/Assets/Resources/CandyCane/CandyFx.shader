// PEPPERMINT PARTY (12-03): glossy hard candy for the candy cane gear's effects: the mesh particles (mini candy canes, peppermint
// discs, wrapped candies, confetti) and the exploding present. Texture x vertex colour (the particle's colour), lit by URP's main light
// (half-Lambert so nothing goes black), a hard-candy specular glint and a soft rim. Two-sided (confetti), opaque, depth-writing.
// In Resources so it ships without Always Included Shaders (CandyFxKit loads it with Resources.Load).
Shader "GolfArcade/CandyFx"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Gloss ("Gloss", Range(0, 1)) = .85
        _Emit ("Self light", Range(0, 1)) = .12
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Cull Off
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color; half _Gloss, _Emit;
            float4 _MainLightPosition; half4 _MainLightColor;   // URP globals
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 wp : TEXCOORD2; };
            v2f vert(appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color * _Color; o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.n = UnityObjectToWorldNormal(v.normal); o.wp = mul(unity_ObjectToWorld, v.vertex).xyz; return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float3 n = normalize(i.n); n = dot(n, v) < 0 ? -n : n;   // two-sided, whatever the winding
                float3 l = dot(_MainLightPosition.xyz, _MainLightPosition.xyz) > 1e-4 ? normalize(_MainLightPosition.xyz) : normalize(float3(.3, .8, -.4));
                half3 lc = dot(_MainLightColor.rgb, _MainLightColor.rgb) > 1e-4 ? min(_MainLightColor.rgb, 1.6) : half3(1, 1, 1);
                float hl = dot(n, l) * .5 + .5; hl *= hl;
                float3 h = normalize(l + v);
                float spec = pow(saturate(dot(n, h)), lerp(16, 96, _Gloss)) * _Gloss * 1.4;
                float rim = pow(1 - saturate(dot(n, v)), 3) * .35;
                fixed4 albedo = tex2D(_MainTex, i.uv) * i.color;
                half3 c = albedo.rgb * (.42 + .78 * hl * lc + _Emit) + (spec * lc + rim) * albedo.a;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
