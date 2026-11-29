// map-polish 11-24 (tennis): real towers for the rooftop venue. The facade grid is laid out in world space (metres) on
// every vertical face, so it reads true on any tower mesh:
//   glass   reflects the photographed sky (Fresnel, slightly wavy panes so the reflection breaks pane to pane)
//   rooms   behind each pane an interior-mapped office (back wall, side walls, floor, ceiling with light panels),
//           lit warm or cool or dark, some with blinds part-way down; at a distance they average into a lit facade
//   frame   aluminium mullions and transoms, opaque spandrel glass between floors, or masonry with punched windows
// Roofs (faces pointing up) get a dark membrane with plant. Emission is HDR so lit windows bloom at dusk.
Shader "GolfArcade/TennisRealTower"
{
    Properties
    {
        _SkyMap("Reflected sky", 2D) = "grey" {}
        _SkyRot("Sky rotation", Float) = 0
        _Module("Module width, floor height (m)", Vector) = (1.5,3.8,0,0)
        _Glass("Glass tint", Color) = (.10,.14,.18,1)
        _Frame("Mullion colour", Color) = (.45,.47,.50,1)
        _Spandrel("Spandrel colour", Color) = (.08,.09,.11,1)
        _SpandrelFrac("Spandrel height (of a floor)", Range(0,.6)) = .28
        _MullionW("Mullion width (of a module)", Range(0,.3)) = .06
        _Masonry("Masonry wall (0 curtain wall)", Range(0,1)) = 0
        _Wall("Masonry colour", Color) = (.55,.5,.45,1)
        _WindowW("Punched window width (of a module)", Range(.2,1)) = .55
        _LitShare("Share of lit rooms", Range(0,1)) = .45
        _Glow("Room light (HDR)", Float) = 2.2
        _Reflect("Reflection strength", Range(0,2)) = 1
        _Seed("Seed", Float) = 0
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
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_SkyMap); SAMPLER(sampler_SkyMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _Module; half4 _Glass, _Frame, _Spandrel, _Wall; half _SpandrelFrac, _MullionW, _Masonry, _WindowW, _LitShare, _Glow, _Reflect, _SkyRot, _Seed;
            CBUFFER_END
            struct A { float4 p:POSITION; float3 n:NORMAL; };
            struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); o.fog = ComputeFogFactor(o.p.z); return o; }
            float H1(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H1(i), H1(i + float2(1, 0)), f.x), lerp(H1(i + float2(0, 1)), H1(i + 1), f.x), f.y); }
            half3 Sky(float3 r, half lod)
            {
                float phi = atan2(r.z, r.x) - radians(_SkyRot);
                float2 uv = float2(frac(.5 - phi / 6.2831853), saturate(.5 + asin(clamp(r.y, -1, 1)) / 3.14159265));
                return SAMPLE_TEXTURE2D_LOD(_SkyMap, sampler_SkyMap, uv, lod).rgb;
            }

            half4 frag(V i) : SV_Target
            {
                float3 w = i.w; half3 n = normalize(i.n);
                half3 Vd = SafeNormalize(GetWorldSpaceViewDir(w));         // toward the camera
                float foot = max(length(ddx(w)), length(ddy(w)));
                Light sun = GetMainLight(TransformWorldToShadowCoord(w));
                half3 amb = SampleSH(n);
                if (n.y > .7 || n.y < -.7)
                {
                    // roofs and soffits: membrane, gravel, plant
                    half g = VN(w.xz * 1.7) * .5 + VN(w.xz * .21) * .5;
                    half3 roof = half3(.16, .16, .17) * (.8 + g * .4);
                    half3 c = roof * (amb + sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation);
                    return half4(MixFog(c, i.fog), 1);
                }
                // facade frame: t along the wall, up, and into the building
                float3 up = float3(0, 1, 0);
                float3 t = normalize(cross(up, n));
                float u = dot(w, t) / _Module.x, v = w.y / _Module.y;
                float2 cell = floor(float2(u, v)); float2 f = frac(float2(u, v));
                float rnd = H1(cell + _Seed * 13.1), rnd2 = H1(cell * 1.7 + 3.3 + _Seed), floorRnd = H1(float2(cell.y, _Seed + 9.9));
                // a lit room spans a few modules: rooms share lighting along the floor in runs
                float run = floor((cell.x + floor(H1(float2(cell.y, 1.3 + _Seed)) * 7)) / 3);
                float roomRnd = H1(float2(run, cell.y) + _Seed * 3.7);
                half lit = step(roomRnd, _LitShare * (.6 + .8 * floorRnd));
                half3 lightCol = lerp(half3(1, .78, .52), half3(.92, .96, 1), step(.6, H1(float2(run * 3.1, cell.y + 7))));

                // where is glass: curtain wall (all but mullions and spandrel) or punched windows in masonry
                float mw = _MullionW;
                float glassX = step(mw * .5, f.x) * step(f.x, 1 - mw * .5);
                float glassY = step(_SpandrelFrac, f.y) * step(f.y, .97);
                float holeW = _WindowW * .5, holeX = step(abs(f.x - .5), holeW), holeY = step(.22, f.y) * step(f.y, .86);
                float glass = lerp(glassX * glassY, holeX * holeY, _Masonry);
                // anti-alias the grid away at distance: blend toward the area average
                half far = smoothstep(.05, .25, foot / _Module.x);
                half glassAvg = lerp((1 - mw) * (.97 - _SpandrelFrac), (2 * holeW) * .64, _Masonry);

                // ---- the room behind the pane (interior mapping in module units, room 1.3 modules deep)
                float3 d = float3(dot(-Vd, t), dot(-Vd, up), dot(-Vd, -n));
                d.z = max(d.z, .05);
                float2 rf = float2(f.x, (f.y - _SpandrelFrac) / max(.97 - _SpandrelFrac, .1));
                float depth = 1.3 * _Module.y / _Module.x;   // depth in module widths, rooms scaled by the floor height
                float2 boxSize = float2(1, _Module.y / _Module.x);
                float3 p0 = float3(rf.x, rf.y * boxSize.y, 0);
                float tx = d.x > 0 ? (1 - p0.x) / d.x : -p0.x / min(d.x, -1e-4);
                float ty = d.y > 0 ? (boxSize.y - p0.y) / d.y : -p0.y / min(d.y, -1e-4);
                float tz = depth / d.z;
                float th = min(tx, min(ty, tz));
                float3 hp = p0 + d * th;
                half3 room;
                half wallTone = .55 + .25 * rnd2;
                if (th == tz) room = half3(.42, .40, .37) * wallTone;                       // back wall
                else if (th == tx) room = half3(.38, .37, .35) * wallTone * .85;             // side wall
                else if (d.y < 0) room = half3(.20, .19, .18) * (.8 + .4 * H1(floor(hp.xz * 4)));  // carpet
                else
                {
                    // ceiling: a light panel
                    half panel = step(abs(frac(hp.z * 1.4) - .5), .18) * step(abs(hp.x - .5), .3);
                    room = half3(.55, .55, .55) + panel * lit * 3;
                }
                // furniture silhouettes in the lower third
                half desk = step(hp.y, .32 * boxSize.y) * step(.15, hp.z) * step(hp.z, depth * .55) * step(.4, H1(floor(float2(run, cell.y * 3 + hp.z))));
                room *= 1 - desk * .5;
                half3 interior = room * (lit * lightCol * _Glow + (1 - lit) * .025);
                // blinds: some panes have them part-way down
                half blind = step(1 - rf.y, (H1(cell + 21.7) > .7 ? H1(cell + 5.5) : 0));
                interior = lerp(interior, lightCol * (lit * _Glow * .35 + .02) * half3(.9, .88, .82), blind);

                // ---- the glass: tinted, reflective, panes slightly bowed so the sky breaks up
                half3 pn = normalize(n + t * (rnd - .5) * .05 + up * (rnd2 - .5) * .03 + t * (f.x - .5) * .02);
                half NdotV = saturate(dot(pn, Vd));
                half fres = .06 + .94 * pow(1 - NdotV, 5);
                half3 R = reflect(-Vd, pn);
                half3 refl = Sky(R, 1 + far * 3) * _Reflect;
                half3 spec = sun.color * pow(saturate(dot(R, sun.direction)), 400) * 6 * sun.shadowAttenuation;
                half3 glassCol = interior * _Glass.rgb * 4 * (1 - fres) + (refl + spec) * fres * 1.4 + _Glass.rgb * amb * .3;

                // ---- frame and wall
                half3 frameCol = lerp(_Frame.rgb, _Wall.rgb * (.9 + .2 * VN(w.xy * .7 + w.zy)), _Masonry);
                half3 spandrel = lerp(_Spandrel.rgb, frameCol, _Masonry);
                half isSpandrel = (1 - glass) * (1 - step(_SpandrelFrac, f.y)) * (1 - _Masonry);
                half3 solid = lerp(frameCol, spandrel, isSpandrel);
                half NdotL = saturate(dot(n, sun.direction));
                half3 solidLit = solid * (amb + sun.color * NdotL * sun.shadowAttenuation);
                // spandrel glass still reflects a little
                solidLit += isSpandrel * Sky(R, 3) * fres * .6;
                // a recess shadow round punched windows
                half recess = _Masonry * (1 - glass) * saturate(1 - min(abs(abs(f.x - .5) - holeW), abs(f.y - .54) > .32 ? 1 : abs(abs(f.y - .54) - .32)) * 20);
                solidLit *= 1 - recess * .35;

                // distance: the average of glass and frame, so no grid shimmer
                half3 nearCol = lerp(solidLit, glassCol, glass);
                half3 avgInterior = lerp(.025, _Glow * .55, lit) * lightCol * _Glass.rgb * 4;
                half3 farGlass = avgInterior * (1 - fres) + Sky(R, 4) * _Reflect * fres * 1.4;
                half3 farCol = lerp(solidLit, farGlass, glassAvg);
                half3 col = lerp(nearCol, farCol, far);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
    Fallback "Universal Render Pipeline/Lit"
}
