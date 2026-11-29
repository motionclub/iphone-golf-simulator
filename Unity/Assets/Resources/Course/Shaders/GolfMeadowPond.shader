// map-polish meadow pass 3 (11-24): still farm-pond water. Reflects the photo sky texture itself (equirect, turned like
// Skybox/Panoramic's _Rotation), so the reflection matches the sky exactly; slow ripples, Fresnel, a sun glint, a peaty
// body colour that shows at steep views; vertex colour a = 1 in the middle .. 0 at the shore (shallower, browner).
Shader "GolfArcade/GolfMeadowPond"
{
 Properties {
  _SkyTex("Sky (equirect)",2D)="grey"{}
  _SkyRotation("Sky rotation (deg)",Float)=0
  _Deep("Deep water",Color)=(.012,.022,.018,1)
  _Shallow("Shallow water",Color)=(.05,.05,.03,1)
 }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5"}
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial) float4 _SkyTex_ST; float _SkyRotation; half4 _Deep, _Shallow; CBUFFER_END
   TEXTURE2D(_SkyTex); SAMPLER(sampler_SkyTex);
   half4 _GolfAerial; half _GolfAerialMax;
   struct A { float4 p:POSITION; half4 c:COLOR; };
   struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half depth:TEXCOORD1; };
   V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.depth = a.c.a; return o; }
   float H(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
   float N(float2 x) { float2 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + float2(1, 1)), f.x), f.y); }
   half3 Sky(float3 d) {
    float a = -_SkyRotation * PI / 180; float s = sin(a), c = cos(a);
    d = float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);
    float2 uv = float2(.5, 1) - float2(atan2(d.z, d.x) * .5 / PI, acos(clamp(d.y, -1, 1)) / PI);
    return SAMPLE_TEXTURE2D_LOD(_SkyTex, sampler_SkyTex, uv, 0).rgb;
   }
   half4 frag(V i) : SV_Target {
    float t = _Time.y;
    float2 q = i.w.xz;
    float nx = N(q * 1.7 + float2(t * .23, t * .11)) + N(q * 4.3 - float2(t * .31, -t * .17)) * .5 - .75;
    float nz = N(q * 1.9 + float2(-t * .19, t * .27) + 7.7) + N(q * 3.7 + float2(t * .13, t * .29) + 3.1) * .5 - .75;
    float3 n = normalize(float3(nx * .07, 1, nz * .07));
    float3 v = normalize(_WorldSpaceCameraPos - i.w);
    float3 r = reflect(-v, n); r.y = abs(r.y);
    half3 sky = Sky(r);
    half fres = .02 + .98 * pow(1 - saturate(dot(n, v)), 5);
    half3 body = lerp(_Shallow.rgb, _Deep.rgb, saturate(i.depth * 1.4));
    Light sun = GetMainLight(TransformWorldToShadowCoord(i.w));
    body *= SampleSH(float3(0, 1, 0)) + sun.color * .3;
    half3 c = lerp(body, sky, saturate(fres * 1.15));
    half3 h = normalize(sun.direction + v);
    c += sun.color * pow(saturate(dot(n, h)), 420) * 6 * sun.shadowAttenuation;
    if (_GolfAerial.w > 0) c = lerp(c, _GolfAerial.rgb, _GolfAerialMax * (1 - exp2(-distance(i.w, _WorldSpaceCameraPos) / _GolfAerial.w)));
    return half4(c, 1);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
