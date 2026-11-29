// HERO GEAR (map-polish clothes 11-24, ClothesReal.cs): real materials for the held / carried hard goods, procedural in object space
// (the racket and club meshes carry no UVs). The material keeps its own _BaseColor, so roster / locker tints still land.
//   _GearMode 0 = tennis overgrip (spiral tape, overlap ridge, perforations, tacky polyurethane)
//             1 = painted graphite frame (clear coat over a faint carbon weave, metallic flake in the paint)
//             2 = strings (co-poly monofilament: glossy, slightly translucent tint, twisted fibre)
//             3 = metal (club head / hosel / ferrule: brushed stainless, satin face, polished edges)
//             4 = shaft (chrome-plated steel or graphite: long anisotropic highlight along the shaft)
//             5 = club grip (moulded rubber: pebble + rib pattern, matte)
//             6 = bowling ball (reactive resin: marbled swirl under a polished clear coat)
// _GearAxis/_GearCentre: object-space long axis and centre (set from the mesh bounds); _GearScale: metres per object unit.
Shader "GolfArcade/HeroGear"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        _GearMode ("Mode", Float) = 0
        _GearAxis ("Long axis (object)", Vector) = (0,1,0,0)
        _GearCentre ("Centre (object)", Vector) = (0,0,0,0)
        _GearScale ("Metres per object unit", Float) = 1
        _GearSecond ("Second colour (ball swirl / tape edge)", Color) = (0.1,0.1,0.12,1)
        _GearSmooth ("Smoothness", Range(0,1)) = 0.5
        _GearMetal ("Metallic", Range(0,1)) = 0
        _GearCoat ("Clear coat", Range(0,1)) = 0
        _GearDetail ("Detail strength", Range(0,2)) = 1
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor, _GearSecond, _GearAxis, _GearCentre;
        float _GearMode, _GearScale, _GearSmooth, _GearMetal, _GearCoat, _GearDetail;
    CBUFFER_END
    ENDHLSL
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Off   // procedural racket / string meshes: winding is not guaranteed; the forward pass flips the normal on back faces
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nws : TEXCOORD1; float3 os : TEXCOORD2; float3 nos : TEXCOORD3; half fog : TEXCOORD4; };
            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.nws = TransformObjectToWorldNormal(i.n);
                o.os = i.p.xyz; o.nos = i.n; o.fog = ComputeFogFactor(o.cs.z); return o;
            }
            float GHash(float2 p) { float3 h = frac(float3(p.xyx) * .1031); h += dot(h, h.yzx + 33.33); return frac((h.x + h.y) * h.z); }
            float GHash3(float3 p) { p = frac(p * .1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
            float GNoise(float2 p) { float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                return lerp(lerp(GHash(c), GHash(c + float2(1, 0)), u.x), lerp(GHash(c + float2(0, 1)), GHash(c + 1), u.x), u.y); }
            float GNoise3(float3 p) { float3 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                float a = lerp(lerp(GHash3(c), GHash3(c + float3(1,0,0)), u.x), lerp(GHash3(c + float3(0,1,0)), GHash3(c + float3(1,1,0)), u.x), u.y);
                float b = lerp(lerp(GHash3(c + float3(0,0,1)), GHash3(c + float3(1,0,1)), u.x), lerp(GHash3(c + float3(0,1,1)), GHash3(c + 1), u.x), u.y);
                return lerp(a, b, u.z); }
            half Fade(float x) { return 1 - smoothstep(.35, .9, fwidth(x)); }
            half3 GGX(half3 n, half3 v, half3 l, half rough, half3 f0, out half3 F)
            {
                half3 h = SafeNormalize(l + v); half nh = saturate(dot(n, h)), nl = saturate(dot(n, l)), nv = max(saturate(dot(n, v)), 1e-3h), vh = saturate(dot(v, h));
                half a = max(rough * rough, .002h), a2 = a * a, d = nh * nh * (a2 - 1) + 1;
                F = f0 + (1 - f0) * pow(1 - vh, 5);
                half k = a * .5h, g = (nl / (nl * (1 - k) + k)) * (nv / (nv * (1 - k) + k));
                return min(a2 / (PI * d * d + 1e-5h) * g / (4 * nv + 1e-3h), 40) * F * nl;
            }
            half4 frag(V i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 n = normalize(i.nws) * IS_FRONT_VFACE(facing, 1.0h, -1.0h); half3 v = normalize(GetWorldSpaceViewDir(i.ws));
                float3 ax = normalize(_GearAxis.xyz + 1e-6); float3 q = (i.os - _GearCentre.xyz) * _GearScale;   // metres, object frame
                float along = dot(q, ax); float3 radial = q - ax * along;
                float3 b1 = normalize(cross(ax, abs(ax.y) < .9 ? float3(0, 1, 0) : float3(1, 0, 0))), b2 = cross(ax, b1);
                float ang = atan2(dot(radial, b2), dot(radial, b1)); float rad = length(radial);
                half3 albedo = _BaseColor.rgb; half rough = 1 - _GearSmooth; half metal = _GearMetal; half coat = _GearCoat; half3 bump = 0; half ao = 1;
                half3 tangentWS = normalize(TransformObjectToWorldDir(ax)); half aniso = 0;
                int mode = (int)round(_GearMode);
                if (_GearDetail <= 0) {
                    // skinned gear (golf clubs): object space moves with the swing, so no position-based pattern, only the material response
                    if (mode == 3) { rough = 1 - _GearSmooth + .04h; metal = 1; }
                    else if (mode == 5) { rough = .72h; albedo *= .95h; }
                    else if (mode == 1) { rough = .38h; coat = 1; metal = .15h; }
                    else if (mode == 4) { rough = _GearSmooth > .5 ? .12h : .38h; metal = _GearSmooth > .5 ? 1 : 0; coat = .5h; }
                    mode = -1;
                }
                if (mode == 0) {
                    // overgrip: 27 mm tape wound with ~6 mm overlap -> a ridge every ~21 mm along the handle, leaning with the wind
                    float circ = max(rad, .004) * 6.2831853;
                    float ph = along / .021 + ang / 6.2831853;
                    float e = frac(ph);
                    half ridge = smoothstep(.0, .06, e) * (1 - smoothstep(.80, .97, e));   // tape top, falling into the overlap step
                    half step = 1 - smoothstep(.93, 1.0, e);
                    half fr = Fade(ph);
                    // perforations: small holes in rows on the tape
                    float2 cell = float2(frac(e * 7), frac((along * 3 + ang * rad * 2) / .0045));
                    half hole = (1 - smoothstep(.10, .22, length(cell - .5))) * Fade(along / .0045);
                    half tex = GNoise(float2(along, ang * rad) / .0007) * Fade(along / .0007);
                    albedo *= (1 - .32h * hole) * lerp(.72h, 1, ridge) * (.94h + .12h * tex);
                    ao = lerp(.62h, 1, step * fr + (1 - fr));
                    float slopeA = (e < .06 ? 1 : e > .8 ? -1 : 0) * fr;
                    bump = tangentWS * (half)slopeA * .55h * _GearDetail;
                    rough = lerp(.55h, .75h, tex);
                }
                else if (mode == 1) {
                    // painted graphite: deep clear coat, metallic flake in the paint, a hint of 3K weave where the paint is thin (edges)
                    float3 fp = q / .00035;
                    half flake = GNoise3(fp); half ff = Fade(fp.x);
                    float2 wv = float2(along, ang * max(rad, .005)) / .0021;
                    half weave = (sin(wv.x * 6.283) * sin(wv.y * 6.283)) * Fade(wv.x);
                    albedo *= 1 + .05h * weave * (1 - saturate(dot(n, v)));
                    rough = .42h; metal = .25h; coat = 1;
                    bump = normalize(half3(GHash3(floor(fp)) - .5h, GHash3(floor(fp) + 3) - .5h, GHash3(floor(fp) + 7) - .5h)) * .12h * ff * _GearDetail;
                    albedo *= .96h + .08h * flake * ff;
                }
                else if (mode == 2) {
                    // co-poly string: glossy round monofilament
                    rough = .28h; coat = .3h;
                    half tw = sin((along / .0011 + ang * 2) * 6.283) * Fade(along / .0011);
                    albedo *= .95h + .05h * tw;
                }
                else if (mode == 3) {
                    // brushed stainless with polished edges: anisotropic along the long axis, fine brush lines across
                    half br = GNoise(float2(ang * max(rad, .01) / .00008, along / .004)) * Fade(ang * max(rad, .01) / .00008);
                    rough = (1 - _GearSmooth) * lerp(.8h, 1.25h, br) + .04h; metal = 1; aniso = .7h * saturate((1 - _GearSmooth) * 3);
                    albedo = lerp(albedo, half3(.78h, .79h, .81h), .0h) * (.94h + .1h * br);
                }
                else if (mode == 4) {
                    rough = _GearSmooth > .5 ? .12h : .38h; aniso = .9h; coat = _GearSmooth > .5 ? 0 : .6h;
                }
                else if (mode == 5) {
                    // moulded rubber: pebble + ribs round the grip, matte with a soft sheen
                    float2 g = float2(along / .0019, ang * max(rad, .008) / .0019);
                    half peb = GNoise(g) * Fade(g.x);
                    half rib = (1 - smoothstep(.0, .25, abs(frac(along / .007) - .5))) * Fade(along / .007);
                    albedo *= .9h + .14h * peb - .06h * rib;
                    rough = .78h - .1h * peb;
                    bump = tangentWS * (half)((GNoise(g + .5) - .5) * .5) * Fade(g.x) * _GearDetail;
                }
                else if (mode == 6) {
                    // reactive resin: two-colour marble flowing round the ball, seen under a deep clear coat
                    float3 mp = q * 9.0;
                    float w = GNoise3(mp) * 2.0 + GNoise3(mp * 2.1 + 4) * .9 + GNoise3(mp * 4.7 + 9) * .35;
                    float s = sin(dot(q, float3(11, 7, 5)) * 3 + w * 3.4);
                    half m = smoothstep(-.35, .55, s);
                    albedo = lerp(_GearSecond.rgb, _BaseColor.rgb, m) * (.88h + .22h * GNoise3(mp * 9));
                    rough = .55h; coat = 1; metal = 0;
                }
                n = normalize(n + bump);
                Light main = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half nl = saturate(dot(n, main.direction));
                half3 f0 = lerp(half3(.04h, .04h, .04h), albedo, metal);
                half3 diff = albedo * (1 - metal);
                // anisotropic: stretch the lobe along the tangent by bending the normal toward the half vector across the tangent
                half3 nA = n;
                if (aniso > 0) { half3 h = SafeNormalize(main.direction + v); half3 hp = h - tangentWS * dot(h, tangentWS); nA = normalize(lerp(n, normalize(hp + n * .2h), aniso * .6h)); }
                half3 F; half3 spec = GGX(nA, v, main.direction, rough, f0, F);
                half3 Fc; half3 cspec = GGX(n, v, main.direction, .08h, half3(.04h, .04h, .04h), Fc) * coat;
                half sh = main.shadowAttenuation * main.distanceAttenuation;
                half3 col = (diff * nl * (1 - F * metal) + spec + cspec) * main.color * sh;
                #if defined(_ADDITIONAL_LIGHTS)
                uint cnt = GetAdditionalLightsCount();
                for (uint li = 0; li < cnt; li++) { Light e = GetAdditionalLight(li, i.ws); half el = saturate(dot(n, e.direction)); half3 F2;
                    col += (diff * el + GGX(nA, v, e.direction, rough, f0, F2)) * e.color * e.distanceAttenuation * e.shadowAttenuation; }
                #endif
                half nv = saturate(dot(n, v));
                half3 env = GlossyEnvironmentReflection(reflect(-v, nA), rough, ao);
                half3 fenv = f0 + (max(1 - rough, f0) - f0) * pow(1 - nv, 5);
                col += SampleSH(n) * diff * ao + env * fenv * ao;
                col += GlossyEnvironmentReflection(reflect(-v, n), .05h, ao) * (.04h + .96h * pow(1 - nv, 5)) * coat * .9h;
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 sv(float4 p : POSITION, float3 n : NORMAL) : SV_POSITION
            {
                float3 w = TransformObjectToWorld(p.xyz); float4 c = TransformWorldToHClip(ApplyShadowBias(w, TransformObjectToWorldNormal(n), _LightDirection));
                #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE * c.w);
                #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE * c.w);
                #endif
                return c;
            }
            half4 sf() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex dv
            #pragma fragment df
            float4 dv(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 df() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex nv
            #pragma fragment nf
            struct NA { float4 p : POSITION; float3 n : NORMAL; };
            struct NV { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            NV nv(NA i) { NV o; o.cs = TransformObjectToHClip(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 nf(NV i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
