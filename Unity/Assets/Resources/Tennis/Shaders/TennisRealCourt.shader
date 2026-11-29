// map-polish 11-24 (tennis): a real acrylic hard court. Court, run-off and painted lines share it (_Kind 0/1/2).
// What a photo of a hard court shows at play distance, all in world space (the court is centred on the origin, net on z=0):
//   sand-filled acrylic grit (fine, fades with distance so it never shimmers), trowel/squeegee mottling, sun-faded edges,
//   polished pale wear where players stand, dark rubber shoe streaks, faint ball-fuzz marks, dust toward the fences,
//   a satin sheen that reflects the venue's photographed sky at grazing angles, and the net's own shadow (computed, so the
//   transparent net needs no shadow caster: the cord mesh dims the sun, the white tape blocks it).
Shader "GolfArcade/TennisRealCourt"
{
    Properties
    {
        _BaseColor("Colour", Color) = (.05,.3,.6,1)
        _Kind("0 court, 1 run-off, 2 line", Float) = 0
        _MicroMap("Aggregate", 2D) = "grey" {}
        _SkyMap("Reflected sky (equirect, mipmapped)", 2D) = "grey" {}
        _SkyRot("Sky rotation (deg, Panoramic convention)", Float) = 0
        _SkyGain("Sky reflection gain", Float) = 1
        _Gloss("Satin smoothness", Range(0,1)) = .42
        _Wear("Play wear", Range(0,1.5)) = 1
        _Marks("Ball + shoe marks", Range(0,1.5)) = 1
        _Dust("Dust", Range(0,1.5)) = 1
        _Extents("Run-off half extents x,z", Vector) = (10,19.5,0,0)
        _Net("Net: half width, post top, centre top, tape", Vector) = (6.4,1.07,.95,.06)
        _Lift("Night practical fill", Float) = 0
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
            TEXTURE2D(_MicroMap); SAMPLER(sampler_MicroMap);
            TEXTURE2D(_SkyMap); SAMPLER(sampler_SkyMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; float4 _MicroMap_ST, _Extents, _Net; half _Kind, _SkyRot, _SkyGain, _Gloss, _Wear, _Marks, _Dust, _Lift;
            CBUFFER_END
            struct A { float4 p:POSITION; float3 n:NORMAL; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); o.fog = ComputeFogFactor(o.p.z); return o; }

            float H1(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float2 H2(float2 p) { float n = H1(p); return float2(n, H1(p + n * 17.17)); }
            float VN(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H1(i), H1(i + float2(1, 0)), f.x), lerp(H1(i + float2(0, 1)), H1(i + 1), f.x), f.y); }
            float Fbm(float2 p) { return VN(p) * .5 + VN(p * 2.03 + 7.1) * .3 + VN(p * 4.1 + 3.3) * .2; }

            // distance from p to a segment centred c, direction d (unit), half length l
            float Seg(float2 p, float2 c, float2 d, float l) { float2 q = p - c; float t = clamp(dot(q, d), -l, l); return length(q - d * t); }

            // where players live: behind each baseline, across the middle, and a little at the service T
            half WearMap(float2 p)
            {
                float az = abs(p.y);
                float2 b = float2(p.x / 3.4, (az - 12.3) / 1.55);
                half base = saturate(1 - dot(b, b)); base *= base;
                float2 b2 = float2(p.x / 1.9, (az - 11.3) / .9);      // inside the baseline: the split-step area
                half inner = saturate(1 - dot(b2, b2)) * .55;
                float2 t = float2(p.x / 1.6, (az - 6.4) / 1.2);
                half tee = saturate(1 - dot(t, t)) * .35;
                return saturate(base + inner + tee);
            }

            // shoe streaks: one candidate per cell, wholly inside its cell, mostly lateral slides
            half Scuffs(float2 p, float cell, float seed, half density)
            {
                float2 c = floor(p / cell); float2 h = H2(c + seed);
                if (h.x > density) return 0;
                float2 centre = (c + .5 + (H2(c + seed + 3.1) - .5) * .35) * cell;
                float ang = (h.y - .5) * 1.1 + (H1(c + seed + 9.7) > .8 ? 1.57 : 0);
                float2 d = float2(cos(ang), sin(ang));
                float l = cell * (.12 + .26 * H1(c + seed + 5.3));
                float2 q = p - centre; float bend = dot(q, float2(-d.y, d.x)) - .18 * dot(q, d) * dot(q, d) / max(l, .01);   // a slight arc
                float along = dot(q, d);
                float w = .012 + .02 * H1(c + seed + 1.9);
                half m = saturate(1 - abs(bend) / w) * saturate(1 - abs(along) / l);
                m *= .45 + .55 * VN(p * 90);                                     // rubber goes on in flecks
                return m * (.35 + .65 * H1(c + seed + 7.7));
            }

            // ball marks: soft ovals longer down the court, fuzz-pale or rubber-dark
            half2 BallMarks(float2 p, float cell, float seed, half density)
            {
                float2 c = floor(p / cell); float2 h = H2(c + seed);
                if (h.x > density) return 0;
                float2 centre = (c + .5 + (H2(c + seed + 2.7) - .5) * .4) * cell;
                float2 q = (p - centre) / float2(.026, .05 + .03 * h.y);
                half m = saturate(1 - dot(q, q)); m = m * m;
                m *= .5 + .5 * VN(p * 140);
                return H1(c + seed + 4.4) > .78 ? half2(0, m) : half2(m, 0);      // x pale fuzz, y dark
            }

            half3 SkyRefl(float3 r, half lod)
            {
                float phi = atan2(r.z, r.x) - radians(_SkyRot);
                float2 uv = float2(frac(.5 - phi / 6.2831853), saturate(.5 + asin(clamp(r.y, -1, 1)) / 3.14159265));
                return SAMPLE_TEXTURE2D_LOD(_SkyMap, sampler_SkyMap, uv, lod).rgb;
            }

            // the net between the sun and this point: 0 open .. ~.25 cord mesh .. 1 behind the tape
            half NetShade(float3 w, float3 L)
            {
                if (abs(L.z) < .02 || _Net.x <= 0) return 0;
                float t = -w.z / L.z; if (t <= 0) return 0;
                float3 q = w + L * t;
                float ax = abs(q.x); if (ax > _Net.x) return 0;
                float top = lerp(_Net.z, _Net.y, pow(saturate(ax / _Net.x), 1.6));
                if (q.y < 0 || q.y > top) return 0;
                half tape = q.y > top - _Net.w ? 1 : 0;
                half strap = (ax < .03) ? 1 : 0;
                half post = ax > _Net.x - .06 ? 1 : 0;
                return max(max(tape, strap), max(post, .26));
            }

            half4 frag(V i) : SV_Target
            {
                float3 w = i.w; float2 p = w.xz;
                half3 n0 = normalize(i.n);
                float foot = max(length(ddx(w)), length(ddy(w)));               // metres per pixel
                half fineFade = 1 - smoothstep(.004, .02, foot);                 // grit visible only close
                half midFade = 1 - smoothstep(.02, .09, foot);

                // ---- acrylic grit and the hand-applied coats
                // the sand in the acrylic: the aggregate photo at three scales plus single grains, faded out before they alias
                half g1 = SAMPLE_TEXTURE2D(_MicroMap, sampler_MicroMap, p * 1.9).r;
                half g2 = SAMPLE_TEXTURE2D(_MicroMap, sampler_MicroMap, p * 7.3 + .37).r;
                half g3 = SAMPLE_TEXTURE2D(_MicroMap, sampler_MicroMap, p * 23.1 + .71).r;
                float2 gc = floor(p * 330); half grain = H1(gc) - .5; grain = sign(grain) * pow(abs(grain) * 2, 3) * .5;   // sparse bright and dark grains
                half grainFade = 1 - smoothstep(.0015, .006, foot);
                half grit = ((g1 - .5) * .5 + (g2 - .5) * .7 * midFade + (g3 - .5) * .8 * fineFade) + grain * grainFade * 1.4;
                float sweep = sin((p.x + .45 * sin(p.y * .7) + Fbm(p * .5) * .9) * 4.1);  // squeegee passes across the court
                half mottle = (Fbm(p * .55) - .5) * .9 + (Fbm(p * 2.3 + 11) - .5) * .5 * midFade + sweep * .18;
                half kind = _Kind;
                half3 base = _BaseColor.rgb;
                half3 albedo = base * (1 + mottle * (kind > 1.5 ? .03 : .07) + grit * (kind > 1.5 ? .07 : .16));

                // ---- wear: polished paler acrylic, the paint a little greyed
                half wearZone = WearMap(p) * _Wear;
                half wearBreak = saturate(wearZone * (.55 + Fbm(p * 1.7 + 5) * .9));
                half luma = dot(albedo, half3(.299, .587, .114));
                half3 faded = lerp(luma.xxx, albedo, .72) * 1.22 + .012;
                albedo = lerp(albedo, faded, wearBreak * (kind > 1.5 ? .45 : .8));

                // ---- marks
                half scuff = 0; half2 balls = 0;
                if (_Marks > .001)
                {
                    half sd = saturate(wearZone * 1.15 + .04) * _Marks;
                    scuff = Scuffs(p, .55, 0, sd * .8) + Scuffs(p + .27, .38, 13, sd * .6) * .8;
                    float az = abs(p.y);
                    half ballZone = saturate(.006 + saturate(1 - abs(az - 10.6) / 2.2) * .09 + saturate(1 - abs(az - 6.1) / 1.0) * .05) * _Marks;
                    if (kind > .5 && kind < 1.5) ballZone *= .25;
                    balls = BallMarks(p, .33, 7, ballZone) + BallMarks(p + .11, .47, 21, ballZone * .6);
                    half fadeMarks = 1 - smoothstep(.01, .05, foot) * .75;
                    albedo = lerp(albedo, half3(.05, .05, .055), saturate(scuff) * .55 * fadeMarks);
                    albedo = lerp(albedo, albedo * .8 + half3(.09, .10, .07), saturate(balls.x) * .16 * fadeMarks);
                    albedo = lerp(albedo, half3(.07, .07, .07), saturate(balls.y) * .25 * fadeMarks);
                }

                // ---- dust toward the outer edge of the run-off (and the corners collect most)
                if (kind > .5 && kind < 1.5 && _Dust > .001)
                {
                    float2 e = abs(p) - _Extents.xy;
                    half edge = saturate(1 + max(e.x, e.y) / 1.6);
                    half corner = saturate(1 - length(max(e + 3, 0)) / 3.5);
                    half dust = saturate(edge * edge * (.6 + Fbm(p * .9 + 2) * .8) + corner * .3) * _Dust;
                    albedo = lerp(albedo, albedo * .75 + half3(.10, .095, .085), dust * .45);
                }

                // ---- normal: the grit as relief (screen-space gradient where it is resolved), the slab's slight unevenness
                half3 n = n0;
                {
                    float3 dpx = ddx(w), dpy = ddy(w);
                    half hx = ddx(grit), hy = ddy(grit);
                    float3 r1 = cross(dpy, n0), r2 = cross(n0, dpx);
                    float det = dot(dpx, r1);
                    float3 grad = sign(det) * (hx * r1 + hy * r2) / max(abs(det), 1e-8);
                    n = normalize(n0 - grad * .0035 * fineFade + half3((VN(p * 3.1) - .5) * .02, 0, (VN(p * 3.1 + 9) - .5) * .02));
                }

                half gloss = _Gloss + wearBreak * .12 - saturate(scuff) * .1 + (kind > 1.5 ? .08 : 0);
                gloss = saturate(gloss - abs(grit) * .25);
                half rough = 1 - gloss; half a = max(rough * rough, .02); half a2 = a * a;

                // ---- light
                float4 sc = TransformWorldToShadowCoord(w);
                Light sun = GetMainLight(sc);
                half3 V = SafeNormalize(GetWorldSpaceViewDir(w));
                half3 L = sun.direction;
                half net = NetShade(w, L);
                half shadow = sun.shadowAttenuation * (1 - net);
                half NdotL = saturate(dot(n, L)), NdotV = saturate(dot(n, V)) + 1e-4;
                half3 Hh = SafeNormalize(L + V); half NdotH = saturate(dot(n, Hh)), LdotH = saturate(dot(L, Hh));
                half d = NdotH * NdotH * (a2 - 1) + 1.00001;
                half spec = a2 / (d * d * max(.1, LdotH * LdotH) * (4 * a + 2));      // URP's minimal GGX
                half3 F0 = .04;
                half3 diffuse = albedo * (SampleSH(n) + sun.color * NdotL * shadow * sun.distanceAttenuation);
                half3 specular = F0 * spec * sun.color * NdotL * shadow * sun.distanceAttenuation;
                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    for (uint li = 0; li < count; li++)
                    {
                        Light l = GetAdditionalLight(li, w);
                        half nl = saturate(dot(n, l.direction)); half3 hl = SafeNormalize(l.direction + V);
                        half nh = saturate(dot(n, hl)), lh = saturate(dot(l.direction, hl));
                        half dl = nh * nh * (a2 - 1) + 1.00001;
                        half sl = a2 / (dl * dl * max(.1, lh * lh) * (4 * a + 2));
                        half3 rad = l.color * l.distanceAttenuation * l.shadowAttenuation * nl;
                        diffuse += albedo * rad; specular += F0 * sl * rad;
                    }
                #endif
                // the sky in the satin finish: weak looking down, strong toward the far end of the court
                half3 R = reflect(-V, n);
                half fres = pow(1 - NdotV, 5);
                half3 Fr = min(F0 + (max(gloss.xxx, F0) - F0) * fres, .22);   // capped: low eye heights must not wash the colour out
                half lod = 2 + rough * 6;
                half3 sky = SkyRefl(R, lod) * _SkyGain;
                half3 col = diffuse * (1 - Fr * .5) + specular + sky * Fr * (.55 + .45 * gloss);
                col += albedo * _Lift;
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    Fallback "Universal Render Pipeline/Lit"
}
