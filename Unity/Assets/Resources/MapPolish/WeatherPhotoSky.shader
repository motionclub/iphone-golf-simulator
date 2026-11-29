// map-polish weather 11-24: the photographed sky with the weather's own photographed sky blended over it.
// Drop-in for Skybox/Panoramic (same _MainTex/_Rotation/_Exposure/_Tint and the same lat-long mapping), plus:
//   _WxTex/_WxRotation/_WxExposure/_WxTint  the weather sky (Poly Haven CC0 overcast / storm / snow / broken cloud), drifting with the wind
//   _WxBlend                                 how much of it shows (0 clear .. 1 the weather sky)
//   _Flash/_FlashColor/_FlashDir             lightning lighting the cloud from inside round the strike, and the whole deck a little
//   _Glow/_GlowColor                         a low glow on the cloud base toward the horizon (the volcano's lava light under an ash sky)
Shader "GolfArcade/WeatherPhotoSky"
{
    Properties
    {
        _MainTex ("Clear sky (lat-long)", 2D) = "grey" {}
        _Rotation ("Rotation", Range(0, 360)) = 0
        _Exposure ("Exposure", Range(0, 8)) = 1
        _Tint ("Tint", Color) = (.5, .5, .5, .5)
        _WxTex ("Weather sky (lat-long)", 2D) = "grey" {}
        _WxRotation ("Weather rotation", Float) = 0
        _WxExposure ("Weather exposure", Float) = 1
        _WxTint ("Weather tint", Color) = (1, 1, 1, 1)
        _WxBlend ("Weather blend", Range(0, 1)) = 0
        _WxTex2 ("Next weather sky", 2D) = "grey" {}
        _WxRotation2 ("Next rotation", Float) = 0
        _WxExposure2 ("Next exposure", Float) = 1
        _WxTint2 ("Next tint", Color) = (1, 1, 1, 1)
        _WxMix ("Crossfade to the next weather sky", Range(0, 1)) = 0
        _Flash ("Flash", Float) = 0
        _FlashColor ("Flash colour", Color) = (.85, .88, 1, 1)
        _FlashDir ("Flash direction", Vector) = (0, .3, 1, 0)
        _Glow ("Horizon glow", Float) = 0
        _GlowColor ("Horizon glow colour", Color) = (1, .4, .15, 1)
        _Mapping ("(Panoramic compat)", Float) = 1
        _ImageType ("(Panoramic compat)", Float) = 0
        _MirrorOnBack ("(Panoramic compat)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _WxTex, _WxTex2;
            half4 _Tint, _WxTint, _WxTint2, _FlashColor, _GlowColor;
            float _Rotation, _Exposure, _WxRotation, _WxExposure, _WxBlend, _Flash, _Glow, _WxRotation2, _WxExposure2, _WxMix;
            float4 _FlashDir;
            struct A { float4 vertex : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            V vert(A a) { V o; o.pos = UnityObjectToClipPos(a.vertex); o.dir = a.vertex.xyz; return o; }
            // Skybox/Panoramic's mapping: rotate the direction by `deg` about Y, then lat-long
            float2 Pano(float3 d, float deg)
            {
                float r = deg * UNITY_PI / 180, s = sin(r), c = cos(r);
                float2 xz = mul(float2x2(c, -s, s, c), d.xz);
                d = normalize(float3(xz.x, d.y, xz.y));
                return float2(.5 - atan2(d.z, d.x) * (.5 / UNITY_PI), 1 - acos(clamp(d.y, -1, 1)) / UNITY_PI);
            }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float2 uv = Pano(d, _Rotation);
                // (lat-long seam: no mip jump across u = 0/1)
                half3 clear = tex2Dgrad(_MainTex, uv, float2(0,0), float2(0,0)).rgb * _Tint.rgb * unity_ColorSpaceDouble.rgb * _Exposure;
                half3 sky = clear;
                if (_WxBlend > .001)
                {
                    float2 wuv = Pano(d, _WxRotation);
                    half3 wx = tex2Dgrad(_WxTex, wuv, float2(0,0), float2(0,0)).rgb * _WxTint.rgb * _WxExposure;
                    if (_WxMix > .001)   // one weather's sky dissolving into the next (rain into storm), never through the clear sky
                    {
                        float2 nuv = Pano(d, _WxRotation2);
                        half3 nx = tex2Dgrad(_WxTex2, nuv, float2(0,0), float2(0,0)).rgb * _WxTint2.rgb * _WxExposure2;
                        // the incoming deck builds from its own darker parts first (cloud thickening), not a flat cross-dissolve
                        half nl = dot(nx, half3(.2126, .7152, .0722));
                        float m = saturate((_WxMix * 1.6 - .3) + (.5 - nl) * .6 * (1 - abs(_WxMix * 2 - 1)));
                        wx = lerp(wx, nx, m);
                    }
                    // lightning inside the deck: the cloud round the strike lights up from within, the rest a little
                    float toward = saturate(dot(d, normalize(_FlashDir.xyz)));
                    half lum = dot(wx, half3(.2126, .7152, .0722));
                    half3 flash = _FlashColor.rgb * _Flash * (lum * 3.2 * pow(toward, 10) + lum * .9 * pow(toward, 2) + .06);
                    // lava light on the cloud base, strongest just over the horizon
                    half glow = _Glow * exp(-max(d.y + .02, 0) * 9) * saturate(d.y * 30 + 1);
                    wx += flash + _GlowColor.rgb * glow * (.35 + lum);
                    sky = lerp(clear, wx, _WxBlend);
                }
                return half4(sky, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
