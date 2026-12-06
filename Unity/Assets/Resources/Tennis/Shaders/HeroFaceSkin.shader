// Registered hero head surface; preserves the existing body response below the jaw.
//
// Resort athlete surface: scene lighting describes the form; skin, eyes and equipment
// have distinct controlled highlights. The approved geometry and paint remain intact.
Shader "GolfArcade/HeroFaceSkin"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 1
        [HideInInspector] _HeadOrigin ("Skin head origin", Vector) = (0,0,0,0)
        [HideInInspector] _HeadRight ("Skin head right", Vector) = (1,0,0,0)
        [HideInInspector] _HeadUp ("Skin head up", Vector) = (0,1,0,0)
        [HideInInspector] _HeadForward ("Skin head forward", Vector) = (0,0,1,0)
        [HideInInspector] _HeadEye ("Skin eye registration", Vector) = (0,0,0,0)
        // Existing-face eye treatment: UV projection is material state only.
        [HideInInspector] _EyeMapEnabled ("Existing eye albedo projection", Float) = 0
        [HideInInspector] _EyeMapL ("Left eye map centre/width", Vector) = (0,0,0,1)
        [HideInInspector] _EyeMapR ("Right eye map centre/width", Vector) = (0,0,0,1)
        [HideInInspector] _EyeMapUpL ("Left eye map up/height", Vector) = (0,1,0,1)
        [HideInInspector] _EyeMapUpR ("Right eye map up/height", Vector) = (0,1,0,1)
        [HideInInspector] _EyeMapRightL ("Left eye map right", Vector) = (1,0,0,0)
        [HideInInspector] _EyeMapRightR ("Right eye map right", Vector) = (1,0,0,0)
        [HideInInspector] _CraftedPaint ("Authored brow coverage", Float) = 0
        [HideInInspector] _PaintLift ("Paint layer separation", Float) = 0
        [HideInInspector] _FaceRole ("Face: 1 eye, 2 iris, 3 lid, 4 brow", Float) = 0
        [HideInInspector] _Blink ("Blink", Range(0,1)) = 0
        [HideInInspector] _EyeNL ("Left closure normal and width", Vector) = (0,0,1,.03)
        [HideInInspector] _EyeNR ("Right closure normal and width", Vector) = (0,0,1,.03)
        [HideInInspector] _FaceSkin ("Fitted lid skin", Color) = (1,1,1,1)
        [HideInInspector] _Gaze ("Eye gaze", Vector) = (0,0,0,0)
        [HideInInspector] _EyeL ("Left eye centre", Vector) = (0,0,0,0)
        [HideInInspector] _EyeR ("Right eye centre", Vector) = (0,0,0,0)
        [HideInInspector] _FaceUp ("Face up", Vector) = (0,1,0,0)
        [HideInInspector] _FaceRight ("Face right", Vector) = (1,0,0,0)
        [HideInInspector] _BrowLift ("Brow lift", Float) = 0
        // The hero body has no UVs. With this on, _BumpMap is projected along the three axes from the BIND-POSE position carried in mesh channel 1
        // (MatchHeroLook writes it), so the soft break in the light stays on the skin as the body moves. _BumpTile = tiles per metre.
        _BumpTriplanar ("Bump from bind-pose position (meshes with no UVs)", Float) = 0
        _BumpTile ("Triplanar bump tiles per metre", Float) = 5
        _Saturation ("Saturation", Range(0,1.5)) = 0.96
        _Smoothness ("Smoothness", Range(0,1)) = 0.28
        _SpecularStrength ("Surface highlight strength", Range(0,2)) = 1
        _EnvironmentStrength ("Scene reflection strength", Range(0,1)) = 0.12
        _OcclusionStrength ("Character ambient occlusion strength", Range(0,1)) = 0.25
        // CLOTHING V2: soft contact shadow on the skin where a garment edge meets it (mesh UV3.x, written by MatchHeroLook.ApplyKitV2Cover). 0 = off.
        [HideInInspector] _KitContact ("Garment contact shadow", Range(0,1)) = 0
        [HideInInspector] _AthleteSkin ("Golf body surface finish", Range(0,1)) = 0
        [HideInInspector] _SkinResponse ("Regional skin response pilot", Float) = 0
        [HideInInspector] _SkinFinish ("Skin finish pilot: 1 male, 2 female", Float) = 0
        [HideInInspector] _MaleForm ("Male face pass: nostril, nasolabial, unused, ear strengths", Vector) = (.85,.75,.55,.6)
        [HideInInspector] _MaleBeard ("Male face pass: stubble edge lo/hi, strength, stipple", Vector) = (.12,.55,0,1)
        [HideInInspector] _MaleFormPass ("Male face pass 2026-10-18 (MaleFaceFinish): female light model + painted form", Float) = 0
        [HideInInspector] _SkinPigmentUV ("Original skin pigment mask coordinates", Float) = 0
        _Wrap ("Wrap", Range(0,1)) = 0.35
        _Subsurface ("Subsurface warmth", Color) = (0,0,0,0)
        _RimColor ("Rim colour", Color) = (1,0.96,0.88,1)
        _RimPower ("Rim power", Range(0.5,8)) = 3.5
        _RimStrength ("Rim strength", Range(0,1)) = 0.22
        // CHARACTER QUALITY 10-24: baked skin set in the SkinUnwrap layout (mesh channel 4). Pigment is relative to the picked tone (0.5 = unchanged);
        // mask R ambient occlusion, G curvature (0.5 flat), B thinness, A oil.
        [NoScaleOffset] _SkinPigmentMap ("Skin pigment (tone-relative, x2)", 2D) = "grey" {}
        [NoScaleOffset] _SkinMaskMap ("Skin mask (AO, curvature, thinness, oil)", 2D) = "white" {}
        [HideInInspector] _SkinTex ("Textured skin", Float) = 0
        // SIX HEROES 12-01: a per-hero tangent-space normal baked from the full-res sculpt (UV0) under the bind-pose pore normal, and scene-only lighting
        [Normal][NoScaleOffset] _MacroNormalMap ("Baked sculpt normal (UV0)", 2D) = "bump" {}
        [HideInInspector] _MacroScale ("Baked sculpt normal strength", Float) = 0
        [HideInInspector] _SceneLit ("Lit by the scene only", Float) = 0
        _SkinScatter ("Scatter", Range(0,2)) = 1
        _SkinTransmission ("Transmission", Range(0,2)) = .4
        _SkinLightChroma ("Light colour reaching skin (max HSV saturation)", Range(0,1)) = .45
        _SkinCoolFill ("Sky-coloured fill in the shade", Range(0,1)) = .5
        [HideInInspector] _ScatterNeutral ("Shadow edge keeps the skin hue (MALE FACES 12-01: 1 = no burgundy terminator)", Range(0,1)) = 0
        _SkinAO ("Baked occlusion", Range(0,1)) = 1
        _SkinSpecular ("Skin highlight", Range(0,4)) = 1.6
        // MALE FACES 12-01 (work/hero-faces-1201): a per-hero face map in a spherical projection around the head, addressed per pixel from the
        // bind-pose position (mesh channel 1): RGB albedo + A weight over UV0, detail = tangent normal (RG, x along +azimuth, y along +elevation),
        // B baked surface radius ((r-.06)/.10 m), A smoothness offset (.5 none). _FaceProj = (half azimuth rad, half elevation rad, max radius, normal strength).
        [HideInInspector] _FaceMapOn ("Face map", Float) = 0
        [NoScaleOffset] _FaceMap ("Face map (albedo + weight)", 2D) = "black" {}
        [NoScaleOffset] _FaceDetail ("Face detail (normal, AO, smoothness)", 2D) = "gray" {}
        [HideInInspector] _FaceCenter ("Face projection centre", Vector) = (0,0,0,0)
        [HideInInspector] _FaceAxisR ("Face projection right", Vector) = (1,0,0,0)
        [HideInInspector] _FaceAxisU ("Face projection up", Vector) = (0,1,0,0)
        [HideInInspector] _FaceAxisF ("Face projection forward", Vector) = (0,0,1,0)
        [HideInInspector] _FaceProj ("Face projection params", Vector) = (1.658,1.222,.16,1)
        [HideInInspector] _FaceDebug ("Face map debug: 1 = weight (green map, red UV0, blue radius-rejected)", Float) = 0
        // PORT 12-06 (work/char-quality-1205/port): the approved look-dev skin. _LookMap (UV0 = uvSkin): R hair weight (matte tinted lobe,
        // no scatter / rim), G specular cut (eye zone / throat facets), B roughness floor .62. _LookParams = (spec tint mix, rough mult,
        // hair spec scale, rim AO on). 0 = off (every other hero unchanged).
        [HideInInspector] _LookOn ("Look-dev skin port", Float) = 0
        [NoScaleOffset] _LookMap ("Look mask (hair, spec cut, rough floor)", 2D) = "black" {}
        [HideInInspector] _LookParams ("Look params", Vector) = (0,1,.26,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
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
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            // multi_compile, not shader_feature: the materials are made at runtime, so no
            // material asset would keep a shader_feature variant alive in the build.
            #pragma multi_compile_local _ _NORMALMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define HERO_PRESENTATION_SURFACE 1
            #include "HeroLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor; float4 _BaseMap_ST; half4 _Subsurface; half4 _RimColor;
                float4 _HeadOrigin, _HeadRight, _HeadUp, _HeadForward, _HeadEye;
                float4 _EyeMapL, _EyeMapR, _EyeMapUpL, _EyeMapUpR, _EyeMapRightL, _EyeMapRightR; half _EyeMapEnabled;
                float4 _EyeL, _EyeR, _FaceUp, _FaceRight, _Gaze, _FaceSkin, _EyeNL, _EyeNR; half _PaintLift, _FaceRole, _Blink, _BrowLift, _CraftedPaint;
                float4 _BumpMap_ST; half _Smoothness, _Wrap, _RimPower, _RimStrength, _BumpScale, _Saturation, _BumpTriplanar, _SpecularStrength, _EnvironmentStrength, _OcclusionStrength; float _BumpTile; half _AthleteSkin; half _SkinResponse, _SkinFinish, _SkinPigmentUV, _MaleFormPass; float4 _MaleForm, _MaleBeard;
                half _KitContact; half _SceneLit, _MacroScale;
                half _SkinTex, _SkinScatter, _SkinTransmission, _SkinAO, _SkinSpecular, _SkinLightChroma, _SkinCoolFill, _ScatterNeutral;
                half _LookOn; float4 _LookParams;
                half _FaceMapOn, _FaceDebug; float4 _FaceCenter, _FaceAxisR, _FaceAxisU, _FaceAxisF, _FaceProj;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_LookMap); TEXTURE2D(_SkinPigmentMap); SAMPLER(sampler_SkinPigmentMap); TEXTURE2D(_SkinMaskMap); TEXTURE2D(_MacroNormalMap); SAMPLER(sampler_MacroNormalMap);
            TEXTURE2D(_FaceMap); SAMPLER(sampler_FaceMap); TEXTURE2D(_FaceDetail);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float3 bindPos : TEXCOORD1; float2 lidDistance : TEXCOORD2; float2 kitContact : TEXCOORD3; float2 uvSkin : TEXCOORD4; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; float4 tangentWS : TEXCOORD4; float3 bindPos : TEXCOORD5; float3 normalOS : TEXCOORD6; float2 eyeCoord : TEXCOORD7; float2 lidDistance : TEXCOORD8; half kitContact : TEXCOORD9; float2 uvSkin : TEXCOORD10; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 facePos = i.positionOS.xyz;
                o.eyeCoord = 0; o.lidDistance = i.lidDistance; o.kitContact = i.kitContact.x * _KitContact;
                float3 faceNormal = i.normalOS;
                if (_FaceRole > .5h) {
                    float4 eye = dot(facePos - (_EyeL.xyz + _EyeR.xyz) * .5, _FaceRight.xyz) < 0 ? _EyeL : _EyeR;
                    if (_FaceRole < 3.5h || _FaceRole > 4.5h) {
                        float4 closeNormal = dot(facePos - (_EyeL.xyz + _EyeR.xyz) * .5, _FaceRight.xyz) < 0 ? _EyeNL : _EyeNR;
                        // The sclera is the fitted surface over a real eye cavity. Keep it
                        // intact: eyelid color sweeps over it rather than opening a hole.
                        if (_FaceRole > 1.5h && _FaceRole < 2.5h) facePos += (_FaceRight.xyz * _Gaze.x + _FaceUp.xyz * _Gaze.y) * (1 - _Blink);
                        float h = dot(facePos - eye.xyz, _FaceUp.xyz);
                        o.eyeCoord = float2(dot(facePos - eye.xyz, _FaceRight.xyz) / max(closeNormal.w,.0001), h / max(eye.w, .0001));
                        if(_FaceRole>7.5h&&_FaceRole<8.5h)facePos+=_FaceUp.xyz*_BrowLift;
                        if(_FaceRole>8.5h){float crease=(-.45+.22*o.eyeCoord.x*o.eyeCoord.x)*eye.w;facePos+=_FaceUp.xyz*(crease-h)*_Blink*(1-i.uv.x);}
                        // The closure shell already carries the adjacent body normals.
                    } else facePos += _FaceUp.xyz * _BrowLift;
                }
                facePos += i.normalOS * _PaintLift;
                VertexPositionInputs p = GetVertexPositionInputs(facePos);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                VertexNormalInputs nrm = GetVertexNormalInputs(faceNormal, i.tangentOS);
                o.normalWS = nrm.normalWS;
                o.tangentWS = float4(nrm.tangentWS, i.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                if (_EyeMapEnabled > .5h) {
                    // Sample in the unchanged feature's source coordinates, before
                    // gaze/closure. The material's albedo follows the existing eye.
                    bool left = dot(i.positionOS.xyz - (_EyeMapL.xyz + _EyeMapR.xyz) * .5, _FaceRight.xyz) < 0;
                    float4 centre = left ? _EyeMapL : _EyeMapR;
                    float4 mapUp = left ? _EyeMapUpL : _EyeMapUpR;
                    float3 mapRight = left ? _EyeMapRightL.xyz : _EyeMapRightR.xyz;
                    float3 d = i.positionOS.xyz - centre.xyz;
                    o.uv = .5 + .5 * float2(dot(d, mapRight) / max(centre.w, .0001), dot(d, mapUp.xyz) / max(mapUp.w, .0001));
                }
                o.bindPos = i.bindPos; o.normalOS = i.normalOS; o.uvSkin = i.uvSkin;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            

            half SkinRegion(float3 skinPoint,float3 centre,float3 radius) {
                float3 q=(skinPoint-centre)/radius;return exp(-2*dot(q,q));
            }
            // Skin pass (matte, warm form) 2026-10-12: smooth value noise in the bind pose for a faint skin grain (rides on the skin as it moves).
            float SkinHash(float3 p){p=frac(p*.1031);p+=dot(p,p.zyx+31.32);return frac((p.x+p.y)*p.z);}
            float SkinNoise(float3 p){
                float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(SkinHash(i),SkinHash(i+float3(1,0,0)),f.x),lerp(SkinHash(i+float3(0,1,0)),SkinHash(i+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(SkinHash(i+float3(0,0,1)),SkinHash(i+float3(1,0,1)),f.x),lerp(SkinHash(i+float3(0,1,1)),SkinHash(i+float3(1,1,1)),f.x),f.y),f.z);
            }
            half3 LegacyFaceSkinShade(Light light, half3 n, half3 v, half3 albedo, half wrap, half smoothness, half3 subsurface, half specularStrength, half faceAmount, out half3 reflection)
            {
                reflection=0;
                if (_SkinFinish > 1.5h || _MaleFormPass > .5h) return HeroFemaleSkinShade(light,n,v,albedo,smoothness,reflection);
                half3 previousReflection;
                half3 previous = HeroSkinShade(light,n,v,albedo,wrap,smoothness,subsurface,specularStrength,previousReflection);
                half ndl=dot(n,light.direction), nl=saturate(ndl);
                half wrapped=saturate((ndl+wrap)/(1+wrap));
                // Skin pass: only a little extra lift on the lit planes (was a full (ndl+.38)/1.38 blend, which flattened the face's form).
                wrapped=lerp(wrapped,saturate((ndl+.30h)/1.30h),smoothstep(.15h,.65h,ndl)*faceAmount*.35h);
                half nh=saturate(dot(n,SafeNormalize(light.direction+v)));
                // Skin pass: matte. A faint, wide soft sheen only (was a broad gloss up to .24 on the forehead, nose and lips: the waxy look).
                half sheen=pow(nh,8+smoothness*10)*.045h;
                half visibility=smoothstep(-.06h,.24h,ndl);
                half attenuation=light.distanceAttenuation*lerp(light.shadowAttenuation,1,.18h);
                half3 spec=sheen*specularStrength*visibility*light.color*attenuation;
                // Skin pass: a warm reddish-brown light bleed where the light rolls off (was a pale rosy .20/.12/.09).
                half3 scatter=albedo*half3(.24h,.10h,.04h)*saturate(wrapped-nl)*light.color*attenuation;
                half3 result=albedo*wrapped*.84h*light.color*attenuation+scatter+spec;
                reflection=lerp(previousReflection,spec,faceAmount);
                return lerp(previous,result,faceAmount);
            }
            half3 FaceSkinShade(Light light, half3 n, half3 v, half3 albedo, half wrap, half smoothness, half3 subsurface, half specularStrength, half faceAmount, out half3 reflection)
            {
                half3 result = LegacyFaceSkinShade(light,n,v,albedo,wrap,smoothness,subsurface,specularStrength,faceAmount,reflection);
                half bodyWeight = _AthleteSkin * (1-faceAmount);
                if (bodyWeight > .001h) {
                    // A broad satin body response gives arms/legs a rounded light transition.
                    // The registered face keeps its existing regional shading and paint.
                    half3 bodyReflection;
                    half3 body = HeroSkinShade(light,n,v,albedo,.22h,.38h,subsurface,.85h,bodyReflection);
                    result = lerp(result,body,bodyWeight);
                    reflection = lerp(reflection,bodyReflection,bodyWeight);
                }
                return result;
            }
            // CHARACTER QUALITY 10-24: textured stylised skin. Light wraps further in red than in blue where the skin is curved or thin
            // (cheap pre-integrated scattering, no LUT), the shadow edge bleeds warm, two GGX lobes (a broad sheen and a tighter oil
            // highlight) follow the baked oil map, and thin parts (ears, nose, fingers) glow when lit from behind.
            // r4: the light reaching textured skin keeps its brightness and direction but at most _SkinLightChroma of its colour (HSV
            // saturation), so a sunset or a lava glow tints the skin instead of turning the whole hero one orange (plaza r3)
            half3 SkinLight(half3 c)
            {
                half peak = max(max(c.r, c.g), c.b), trough = min(min(c.r, c.g), c.b);
                half sat = (peak - trough) / max(peak, .0001h);
                half3 grey = dot(c, half3(.2126h, .7152h, .0722h)).xxx;
                return sat > _SkinLightChroma ? lerp(grey, c, _SkinLightChroma / sat) : c;
            }
            static half gLookHair = 0; static half gLookSpec = 1; static half3 gLookTint = half3(1,1,1);
            half3 HeroSkinV2(Light light, half3 n, half3 v, half3 albedo, half4 m, half smoothness, half specularStrength, out half3 reflection)
            {
                light.color = SkinLight(light.color);
                half ndl = dot(n, light.direction);
                half thin = m.b, curved = saturate(abs(m.g - .5h) * 2.4h);
                half scatter = saturate(.30h + .45h * curved + .20h * thin) * _SkinScatter * (1 - gLookHair);
                // r2: light keeps its Lambert falloff (the form stays); only the band at the terminator is lifted, more in red than blue
                half lambert = saturate(ndl);
                // MALE FACES 12-01: red wrapped ~7x further than blue, so the band where light turns to shadow (jaw, under the chin, neck, a dark face in shade)
                // went burgundy; _ScatterNeutral keeps that band near the skin hue (still slightly warm)
                half3 w = scatter * lerp(half3(.36h, .12h, .05h), half3(.20h, .14h, .10h), _ScatterNeutral);
                half3 diffuse = lerp(lambert.xxx, saturate((ndl + w) / (1 + w)), saturate(1 - lambert * 2.2h));
                half sh = light.shadowAttenuation;
                half3 shadow = saturate(sh + (1 - sh) * scatter * lerp(half3(.18h, .05h, .02h), half3(.09h, .06h, .045h), _ScatterNeutral));  // warm penumbra
                half att = light.distanceAttenuation;
                half3 direct = albedo * diffuse * shadow * light.color * att * lerp(1, m.r, .35h * _SkinAO);
                half3 h = SafeNormalize(light.direction + v);
                half nh = saturate(dot(n, h)), lh = saturate(dot(light.direction, h)), nl = saturate(ndl);
                half r1 = max(1 - smoothness, .2h), r2 = min(1, r1 * 1.55h);
                half a1 = r1 * r1, a2 = r2 * r2;
                half d1 = nh * nh * (a1 * a1 - 1) + 1, d2 = nh * nh * (a2 * a2 - 1) + 1;
                half lobe = .70h * a1 * a1 / (d1 * d1 * max(.1h, lh * lh) * (r1 * 4 + 2)) + .30h * a2 * a2 / (d2 * d2 * max(.1h, lh * lh) * (r2 * 4 + 2));
                half fres = .028h + .972h * pow(1 - lh, 5);
                half3 spec = lobe * fres * nl * sh * _SkinSpecular * light.color * att * lerp(1, m.r, _SkinAO) * gLookSpec * gLookTint;
                half back = pow(saturate(dot(v, -SafeNormalize(light.direction + n * .35h))), 5);
                half3 trans = back * thin * _SkinTransmission * (1 - gLookHair) * half3(1, .45h, .32h) * albedo * light.color * att * lerp(.35h, 1, sh);
                reflection = spec;
                return direct + spec + trans;
            }
            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                #if defined(_NORMALMAP)
                if (_BumpTriplanar > 0.5)
                {
                    // Three axis projections of the soft normal map from the bind-pose position, blended by the skinned object-space normal
                    // and added to it (UDN blend), then back to world: a break in the light that rides on the skin.
                    float3 nO = normalize(i.normalOS);
                    if (_MacroScale > 0) {   // SIX HEROES: the sculpt detail first (UV0 tangent space), the pores ride on top of it
                        half3 tsM = UnpackNormalScale(SAMPLE_TEXTURE2D(_MacroNormalMap, sampler_MacroNormalMap, i.uv), _MacroScale);
                        half3 tM = normalize(i.tangentWS.xyz); half3 bM = cross(n, tM) * i.tangentWS.w;
                        nO = normalize(TransformWorldToObjectDir(TransformTangentToWorld(tsM, half3x3(tM, bM, n))));
                    }
                    float3 w = pow(abs(nO), 4); w /= (w.x + w.y + w.z + 1e-5);
                    half2 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.bindPos.zy * _BumpTile), _BumpScale).xy;
                    half2 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.bindPos.xz * _BumpTile), _BumpScale).xy;
                    half2 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.bindPos.xy * _BumpTile), _BumpScale).xy;
                    nO = normalize(nO + w.x * float3(0, tx.y, tx.x) + w.y * float3(ty.x, 0, ty.y) + w.z * float3(tz.x, tz.y, 0));
                    n = normalize(TransformObjectToWorldNormal(nO));
                }
                else
                {
                    half3 ts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    half3 t = normalize(i.tangentWS.xyz); half3 b = cross(n, t) * i.tangentWS.w;
                    n = normalize(TransformTangentToWorld(ts, half3x3(t, b, n)));
                }
                #endif
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                if (_SkinFinish > .5h && _SkinPigmentUV > .5h) {
                    // Continuous registered pigment below replaces the sparse
                    // imported vertex masks, preserving the selected base tint.
                    c.rgb = _BaseColor.rgb;
                }
                half faceAmount = 0, noseUnderside = 0;
                half lipMask = _SkinPigmentUV > .5h ? saturate((i.uv.x*64-.5h)/63) : 0;
                half lid = 0;
                if(_FaceRole>8.5h){clip(.90h-_Blink);c.rgb=_FaceSkin.rgb;}
                else if(_FaceRole>7.5h){if(i.eyeCoord.y<1.3h)clip(.2h-_Blink);}
                else if(_FaceRole>6.5h){clip(-1.0h);}
                else if(_FaceRole>5.5h) {clip(-1.0h);}
                else if (_FaceRole > .5h && (_FaceRole < 3.5h || _FaceRole > 4.5h)) {
                    if(_FaceRole>4.5h)clip(.985h-_Blink);
                    half closed = -.45h + .22h * i.eyeCoord.x * i.eyeCoord.x;
                    half progress = pow(max(_Blink,0),.8h);
                    half upper = lerp(1,closed,progress), lower=lerp(-1,closed,progress);
                    lid = max(smoothstep(upper - .025h, upper + .025h, i.eyeCoord.y), 1 - smoothstep(lower - .025h, lower + .025h, i.eyeCoord.y));
                    if (_Blink > .995h) lid = 1;
                    if (_Blink < .001h) lid = 0;
                    if (_FaceRole < 3.5h) clip(.5h - lid);
                    else {
                        clip(lid - .5h); c.rgb = _FaceSkin.rgb;
                        half creaseY = closed;
                        half crease = (1 - smoothstep(.018h,.045h,abs(i.eyeCoord.y - creaseY))) * (1 - smoothstep(.78h,.98h,abs(i.eyeCoord.x))) * smoothstep(.72h,1,_Blink);
                        c.rgb *= 1 - crease * .38h;
                    }
                }
                if(_CraftedPaint>.5h && _FaceRole>3.5h && _FaceRole<4.5h){half coverage=smoothstep(0,.16h,i.uv.y)*smoothstep(0,.16h,1-i.uv.y)*smoothstep(0,.045h,i.uv.x)*smoothstep(0,.045h,1-i.uv.x);c.rgb=lerp(_FaceSkin.rgb,c.rgb,coverage);}
                half surfaceSmoothness = lerp(_Smoothness, .28h, lid);
                half surfaceSpecular = lerp(_SpecularStrength, .8h, lid);
                half surfaceWrap = lerp(_Wrap, .32h, lid);
                // The generated textures are painted warm and the resort grade warms again;
                // pull saturation back so skin reads peach rather than orange.
                if(_HeadOrigin.w>.5h){
                    float3 delta=i.bindPos-_HeadOrigin.xyz;
                    float3 hp=float3(dot(delta,_HeadRight.xyz),dot(delta,_HeadUp.xyz),dot(delta,_HeadForward.xyz))-_HeadEye.xyz;
                    if(_SkinFinish>.5h&&_SkinFinish<1.5h){float orbitM=smoothstep(-.085,-.022,hp.y)*(1-smoothstep(.060,.110,hp.y))*smoothstep(-.075,-.045,hp.z);hp.y+=.010*(1-orbitM);}   // male 2026-10-17: eyes no longer lowered 10 mm by the face fit; below the orbit this frame keeps its old registration (mouth, beard, jaw paint stay on the same geometry)
                    faceAmount=smoothstep(-.19h,-.12h,hp.y)*(1-smoothstep(.14h,.19h,abs(hp.x)));
                    half cheeks=SkinRegion(hp,float3(-.044,-.052,-.005),float3(.032,.031,.080))+SkinRegion(hp,float3(.044,-.052,-.005),float3(.032,.031,.080));
                    half nose=SkinRegion(hp,float3(0,-.040,.018),float3(.022,.038,.070));
                    half forehead=SkinRegion(hp,float3(0,.062,-.027),float3(.054,.044,.075));
                    half ears=SkinRegion(hp,float3(-.092,-.025,-.055),float3(.020,.042,.055))+SkinRegion(hp,float3(.092,-.025,-.055),float3(.020,.042,.055));
                    if(_SkinFinish>.5h && _SkinFinish<1.5h)
                        ears=SkinRegion(hp,float3(-.102,-.015,-.095),float3(.018,.042,.030))+SkinRegion(hp,float3(.102,-.015,-.095),float3(.018,.042,.030));
                    half warmth=saturate(cheeks*.85h+nose*.40h+ears*.7h);
                    if (_SkinFinish > .5h) {
                        // Skin pass: the female face lift is golden, not cool (was 1.10/1.16/1.26, which paled it to pink).
                        c.rgb*=lerp(half3(1,1,1),_SkinFinish<1.5h?half3(1.0h,.99h,.97h):half3(1.0h,1.0h,1.0h),faceAmount);
                        float noseBase=_SkinFinish<1.5h?-.047:-.045;
                        noseUnderside=exp(-2*pow(hp.x/.025,2)-2*pow((hp.y-noseBase)/.007,2))*smoothstep(.015,.026,hp.z);
                        if(_MaleFormPass>.5h&&_SkinFinish<1.5h) noseUnderside=exp(-2*pow(hp.x/.023,4)-2*pow((hp.y+.0485)/.0030,2))*smoothstep(.012,.024,hp.z)*1.8;   // 10-18 anatomical nose: its whole underside (tip + wings)
                        // Small warm cavity pigment at the anatomical nostril
                        // bases; the broad nasal shading still comes from light.
                        if(_SkinFinish<1.5h){
                            half cavity=exp(-2*pow((abs(hp.x)-.016)/.005,2)-2*pow((hp.y+.042)/.0022,2))*smoothstep(.013,.025,hp.z);
                            c.rgb*=lerp(half3(1,1,1),half3(.58h,.44h,.38h),cavity*(_MaleFormPass>.5h?0:.40h));   // male pass: this sat on the old nose; now the wing top
                            if(_MaleFormPass>.5h){
                                // Male face pass 2026-10-18 (sheet 17), anatomical nose (HeroFaceReferenceFit.MaleNose): the tip, wings and alar
                                // creases are geometry; paint only the nostril openings over the mesh's own nostril cavities (paint rides the
                                // pre-warp coordinates), a light columella between them and the nasolabial fold.
                                // 10-19 nostrils like sheet 17: a tilted crescent each side just under the tip's lower edge (paint grid proof/z_q.jpg:
                                // front edge y -47, underside -48..-52), outer end lower, near-black, inside warm lit rims
                                // teardrop: round and deep at the outer end, tapering and rising toward the columella; darkest inside
                                float nx=abs(hp.x)-.0090; float u=saturate(.5+nx/.0110);          // 0 inner tip .. 1 outer end
                                float halfH=lerp(.0004,.0019,pow(u,.7));
                                float ny=hp.y+.0497+.0016*(1-u)+.16*nx;
                                float nd=pow(nx/.0055,2)+pow(ny/max(halfH,.0003),2);
                                half nostril=(1-smoothstep(.35,1.0,nd))*smoothstep(.018,.030,hp.z)*lerp(.75h,1.0h,u);
                                half rim=(smoothstep(2.6,4.5,nd)*(1-smoothstep(5.,9.,nd)))*smoothstep(.018,.030,hp.z)*smoothstep(-.0515,-.0498,hp.y);   // not onto the philtrum
                                c.rgb*=lerp(half3(1,1,1),half3(1.08h,1.04h,1.02h),rim*.6h);   // lit alar rim around it
                                half columella=exp(-2*pow(hp.x/.0030,2)-2*pow((hp.y+.0480)/.0025,2))*smoothstep(.020,.032,hp.z);
                                half tipLight=exp(-2*pow(hp.x/.0065,2)-2*pow((hp.y+.0405)/.0055,2))*smoothstep(.030,.045,hp.z);
                                c.rgb*=lerp(half3(1,1,1),half3(1.07h,1.05h,1.04h),tipLight);   // the reference's bright tip lobule
                                c.rgb*=lerp(half3(1,1,1),half3(1.06h,1.04h,1.03h),columella*.6h);
                                // nasolabial fold: wing (19,-50) to outside the mouth corner (31,-71), soft and fading toward the mouth
                                float2 fa=float2(.019,-.050), fb=float2(.031,-.071), fq=float2(abs(hp.x),hp.y)-fa;
                                float ft=saturate(dot(fq,fb-fa)/dot(fb-fa,fb-fa)); half fold=exp(-pow(length(fq-ft*(fb-fa))/.0026,2))*(1-ft*.6)*smoothstep(.0,.02,hp.z);
                                c.rgb*=lerp(half3(1,1,1),half3(.80h,.70h,.64h),fold*_MaleForm.y*.3h);   // 10-19: a hint only (read as a wrinkle)
                                c.rgb=lerp(c.rgb,c.rgb*half3(.20h,.12h,.09h),nostril*_MaleForm.x);
                                c.rgb*=lerp(half3(1,1,1),half3(.80h,.70h,.66h),(1-smoothstep(1.0,3.0,nd))*(1-nostril)*smoothstep(.018,.030,hp.z)*.5h);   // soft shading into the opening
                            }
                        }
                        // Bald-base pass 2: a smaller mouth with a softer curve (was .041 / .033 wide, corners up .004 / .0075).
                        float mouthWidth=_SkinFinish<1.5h?.035:.0265;
                        float mx=abs(hp.x)/mouthWidth;
                        float seam=(_SkinFinish<1.5h?-.0683:-.0701)+(_SkinFinish<1.5h?-.0010:.0015)*mx*mx;   // male 2026-10-17: corners a touch down like the reference (was +3.5 mm up, a smile)
                        float fullness=saturate(1-mx*mx);
                        float cupid=.0015*exp(-pow((abs(hp.x)-.008)/.005,2))*fullness;
                        float upper=seam+.0055*fullness+cupid,lower=seam-.0075*fullness;
                        if(_SkinFinish<1.5h){
                            // Male lips 2026-10-17 (male reference pack sheets 07/17): a thin bowed upper lip (5 mm centre, 6.8 mm at the bow
                            // peaks) over a fuller lower lip (10.5 mm), in mouth half-widths.
                            upper=seam+mouthWidth*(.17*pow(saturate(1-pow(mx,2.4)),1.3)+.040*exp(-pow((mx-.25)/.13,2))-.025*exp(-pow(mx/.09,2)));
                            lower=seam-mouthWidth*.30*pow(saturate(1-pow(mx,2.6)),1.6);
                        }
                        if(_SkinFinish>1.5h){
                            // Female jaw/lips pass 2026-10-17: reference sheet 07 lip outline (fuller, cupid's bow, near-flat seam) on the
                            // sculpted lip loops. In mouth half-widths: upper .33(1-u^2.8)^1.5 + bow, lower .47(1-u^3.4)^1.9 (reference fit +6%).
                            upper=seam+mouthWidth*(.33*pow(saturate(1-pow(mx,2.8)),1.5)+.025*exp(-pow((mx-.28)/.12,2))-.02*exp(-pow(mx/.1,2)));
                            lower=seam-mouthWidth*.47*pow(saturate(1-pow(mx,3.4)),1.9);
                        }
                        float mouthFront=smoothstep(-.006,.009,hp.z);
                        lipMask=smoothstep(lower-.0009,lower+.0009,hp.y)*(1-smoothstep(upper-.0009,upper+.0009,hp.y))*(1-smoothstep(.94,1.04,mx))*mouthFront;
                        half seamMask=exp(-pow((hp.y-seam)/.00085,2))*(1-smoothstep(.88,1.03,mx))*mouthFront;
                        half3 lipTint=_SkinFinish<1.5h?half3(1.0h,.80h,.74h):half3(.80h,.50h,.44h);   // male 2026-10-17: beige-rose like the reference (was 1.04/.70/.68, pink)
                        c.rgb*=lerp(half3(1,1,1),lipTint,lipMask);
                        if(_SkinFinish<1.5h){
                            // male 2026-10-17: the upper lip deeper and browner than the lower (reference: it turns down, away from the light),
                            // the lower lip lit across its upper middle and a soft shadow under it
                            half upperSideM=smoothstep(seam-.0004,seam+.0008,hp.y);
                            float tLm=saturate((seam-hp.y)/max(seam-lower,1e-4));
                            c.rgb*=lerp(half3(1,1,1),half3(.74h,.66h,.64h),lipMask*upperSideM);
                            if(_MaleFormPass>.5h){
                                // male face pass 2026-10-18 (sheet 17): lips a shade rosier and deeper than the skin (read peach on peach in the
                                // form light), small shadows in the mouth corners
                                c.rgb*=lerp(half3(1,1,1),half3(.95h,.86h,.85h),lipMask);
                                half corner=exp(-2*pow((abs(hp.x)-mouthWidth*1.02)/.0024,2)-2*pow((hp.y-(seam-.0003))/.0022,2))*mouthFront;
                                c.rgb*=lerp(half3(1,1,1),half3(.66h,.56h,.52h),corner*.85h);
                            } else
                            c.rgb*=lerp(half3(1,1,1),half3(1.05h,1.03h,1.02h),exp(-pow((tLm-.35)/.25,2))*exp(-pow(mx/.5,2))*lipMask*(1-upperSideM));
                            c.rgb*=lerp(half3(1,1,1),half3(.88h,.84h,.82h),(1-smoothstep(.70,1.0,mx))*lipMask);
                            half belowLipM=exp(-pow((hp.y-(lower-.0025))/.0025,2))*exp(-pow(mx/.8,2))*mouthFront;
                            c.rgb*=lerp(half3(1,1,1),half3(.90h,.86h,.84h),belowLipM*(1-lipMask));
                        }
                        if(_SkinFinish>1.5h){
                            // 2026-10-17 (reference sheet 07): the upper lip a shade deeper than the lower, and pigment form for the lip volume
                            // (a screen-space bump banded at 2 px on lip scale, so the pillow is painted, like the rest of this face's form).
                            half upperSide=smoothstep(seam-.0004,seam+.0008,hp.y);
                            c.rgb*=lerp(half3(1,1,1),half3(1.06h,1.03h,1.03h),lipMask*upperSide);   // the deeper base tint already darkens the upper lip
                            float lat=1-smoothstep(.70,1.0,mx);
                            float tL=saturate((seam-hp.y)/max(seam-lower,1e-4)), tU=saturate((hp.y-seam)/max(upper-seam,1e-4));
                            // lower lip: lit upper-middle, deeper toward its bottom edge and the corners (pillow read as pigment form)
                            half lit=exp(-pow((tL-.38)/.22,2))*exp(-pow(mx/.48,2));
                            half under=smoothstep(.55,1.0,tL);
                            c.rgb*=lerp(half3(1,1,1),half3(1.08h,1.05h,1.04h),lit*lipMask*(1-upperSide));
                            c.rgb*=lerp(half3(1,1,1),half3(.86h,.80h,.79h),under*lipMask*(1-upperSide));
                            // upper lip: deeper next to the seam (it turns down into the mouth), a little lighter along the bow
                            c.rgb*=lerp(half3(1,1,1),half3(.90h,.86h,.86h),(1-smoothstep(.15,.6,tU))*lipMask*upperSide);
                            c.rgb*=lerp(half3(1,1,1),half3(.85h,.80h,.80h),(1-lat)*lipMask);
                            // a soft shadow just under the lower lip (the mentolabial turn), relative to the selected tone
                            half belowLip=exp(-pow((hp.y-(lower-.0022))/.0022,2))*exp(-pow(mx/.75,2))*mouthFront;
                            c.rgb*=lerp(half3(1,1,1),half3(.92h,.88h,.86h),belowLip*(1-lipMask));
                        }
                        c.rgb*=lerp(half3(1,1,1),half3(.50h,.30h,.26h),seamMask*.78h);
                        half upperRim=_SkinFinish<1.5h?1-smoothstep(.0012h,.0030h,i.lidDistance.x):1-smoothstep(.0014h,.0028h,i.lidDistance.x);   // female 2026-10-17: a dark lash line on the lid edge (was a 4.8 mm soft smudge)
                        half lowerRim=1-smoothstep(0,.0012h,i.lidDistance.y);
                        c.rgb*=lerp(half3(1,1,1),_SkinFinish<1.5h?half3(.08h,.05h,.035h):half3(.05h,.03h,.022h),upperRim*.96h);   // female: near-black lash line like the reference; male 2026-10-17: darker, wider (was .12/.065/.04, 1.0-2.5 mm)
                        if(_SkinFinish<1.5h){
                            // male 2026-10-17: the reference's upper-lid crease, a soft shadow ~6 mm above the lash line (on the upper-lid side only)
                            half creaseM=exp(-pow((i.lidDistance.x-.0058)/(_MaleFormPass>.5h?.0014:.0020),2))*step(i.lidDistance.x,i.lidDistance.y)*faceAmount;
                            c.rgb*=lerp(half3(1,1,1),half3(.84h,.76h,.72h),creaseM*(_MaleFormPass>.5h?.85h:.55h));
                        }
                        c.rgb*=lerp(half3(1,1,1),half3(.74h,.60h,.55h),lowerRim*.30h);
                        // Regional pigment follows the existing registered form.
                        c.rgb *= lerp(half3(1,1,1),half3(1.03h,.965h,.89h),warmth);   // skin pass: golden warmth (was 1.035/.93/.91, pinkish)
                        // Bald-base pass: a light rose blush on the cheek apples, ~3 cm under the outer eye (pink-red, not orange), stronger on the female.
                        half apples=_SkinFinish<1.5h
                            ? SkinRegion(hp,float3(-.050,-.032,-.010),float3(.024,.020,.060))+SkinRegion(hp,float3(.050,-.032,-.010),float3(.024,.020,.060))
                            : SkinRegion(hp,float3(-.046,-.031,-.005),float3(.025,.021,.060))+SkinRegion(hp,float3(.046,-.031,-.005),float3(.025,.021,.060));
                        half blush=saturate(apples);
                        c.rgb*=lerp(half3(1,1,1),_SkinFinish<1.5h?half3(1.02h,.93h,.91h):half3(1.035h,.80h,.77h),blush);   // female: warm, quieter apples; male 2026-10-17: no pink apples (reference), a faint warmth only
                        // Skin pass: natural variation. The ears and the nose tip a touch warmer (both heroes).
                        bool maleFace=_SkinFinish<1.5h;
                        c.rgb*=lerp(half3(1,1,1),half3(1.04h,.93h,.86h),ears*.45h);
                        if(_MaleFormPass>.5h&&maleFace){
                            // male face pass 2026-10-18: ears as warm as the cheek and a darker bowl in front of the ear's centre
                            half concha=SkinRegion(float3(abs(hp.x),hp.y,hp.z),float3(.096,-.022,-.088),float3(.010,.016,.012));
                            c.rgb*=lerp(half3(1,1,1),half3(1.03h,.90h,.82h),ears*_MaleForm.w);
                            c.rgb*=lerp(half3(1,1,1),half3(.72h,.58h,.52h),concha*_MaleForm.w);
                        }
                        half noseTip=SkinRegion(hp,maleFace?float3(0,-.042,.056):float3(0,-.037,.032),maleFace?float3(.014,.012,.020):float3(.011,.010,.020));   // male: the 10-18 rounder, lower bulb
                        c.rgb*=lerp(half3(1,1,1),half3(1.05h,.93h,.86h),noseTip*.55h);
                        // Skin pass: soft warm form shading, darker and redder where the face turns away or hollows: under the brows, beside
                        // the nose, under the cheekbones, under the jaw and down the neck. Pigment, so it rides with the face in any light.
                        float3 hs=float3(abs(hp.x),hp.y,hp.z);
                        // centres measured on the bind-pose surface of each head (the female's eyes are taller and her face sits further back in this frame)
                        half browHollow=SkinRegion(hs,maleFace?float3(.034,.020,.017):float3(.036,.029,.006),float3(.021,.007,.035));
                        half innerCorner=SkinRegion(hs,maleFace?float3(.016,-.006,.025):float3(.016,-.006,.010),float3(.007,.011,.035));
                        half noseSide=SkinRegion(hs,maleFace?float3(.021,-.042,.044):float3(.020,-.042,.016),float3(.007,.011,.035));
                        half smileLine=SkinRegion(hs,maleFace?float3(.028,-.056,.039):float3(.026,-.056,.011),float3(.007,.013,.035));
                        half cheekHollow=SkinRegion(hs,maleFace?float3(.056,-.071,.014):float3(.053,-.071,-.004),float3(.020,.018,.040));
                        half jawSide=SkinRegion(hs,maleFace?float3(.064,-.106,-.020):float3(.060,-.100,-.040),float3(.022,.026,.050));
                        // under the jaw and down the neck, kept to the neck's width (the shoulders and chest stay as they are)
                        half neckWidth=1-smoothstep(maleFace?.055h:.048h,maleFace?.080h:.070h,abs(hp.x));
                        half neck=smoothstep(-.125h,-.160h,hp.y)*(1-smoothstep(-.270h,-.330h,hp.y))*neckWidth;
                        // male face pass 2026-10-18: the old neck term was a hard-edged rectangle down to the chest (seen at an open
                        // collar); keep only the soft turn under the jaw, the form ambient below darkens the underside
                        if(_MaleFormPass>.5h&&maleFace) neck=smoothstep(-.120h,-.145h,hp.y)*(1-smoothstep(-.165h,-.215h,hp.y))*(1-smoothstep(.040h,.090h,abs(hp.x)))*.55h;
                        half form=saturate(browHollow*.85h+innerCorner*.70h+noseSide*(_MaleFormPass>.5h&&maleFace?.20h:.65h)+smileLine*(_MaleFormPass>.5h&&maleFace?.12h:.35h)+cheekHollow*(_MaleFormPass>.5h&&maleFace?.25h:.60h)+jawSide*.55h+neck*.95h)*(1-lipMask);
                        // and a soft light-from-above: the forehead and crown a little lighter than the jaw
                        c.rgb*=1+(_SkinFinish>1.5h?half3(0,0,0):half3(.06h,.055h,.04h))*smoothstep(-.04h,.10h,hp.y)*faceAmount;   // female: softer (forehead read pale)
                        c.rgb*=lerp(half3(1,1,1),half3(.80h,.66h,.55h),form);
                        if (_SkinFinish < 1.5h) {
                            half jaw = SkinRegion(hp,float3(0,-.126h,-.010h),float3(.086h,.048h,.095h));
                            half upperLip = SkinRegion(hp,float3(0,-.058h,.040h),float3(.037h,.012h,.045h));
                            half lowerCheeks=SkinRegion(hp,float3(-.060h,-.077h,.002h),float3(.032h,.052h,.055h))+SkinRegion(hp,float3(.060h,-.077h,.002h),float3(.032h,.052h,.055h));
                            // male 2026-10-17: the reference's visible stubble: upper lip, chin, jaw and lower cheeks ~13 % darker, neutral
                            // grey-brown (was a faint blue-grey), with a fine speckle; the lip itself stays clear.
                            half beard = saturate(jaw*.90h+upperLip*.85h+lowerCheeks*(_MaleFormPass>.5h?.45h:.75h))*(1-lipMask);   // male pass: lighter on the upper cheeks (the stubble edge outlined the cheekbone)
                            beard*=smoothstep(-.150h,-.125h,hp.y)*smoothstep(-.055h,-.025h,hp.z);
                            if(_MaleFormPass>.5h){
                                // male face pass 2026-10-18 (sheet 17): warm brown-grey stubble with a readable edge along the cheek line
                                // (the soft sum read as grey dirt), densest on the upper lip and chin
                                // 10-19 (Adnan: "give the guy a stubble"): the full sheet-17 stubble: upper lip, chin, jaw, lower cheeks and back
                                // along the jaw to the sideburns; a darker grey-brown shadow with a 3 mm mottle and the fine grain on top
                                // 10-19 rebuild (Adnan: "looks horrible, look at the ref"): sheet 17 is an even grey-brown shadow with a dense fine
                                // grain, soft clean edges, starting a few mm under the nose; no blotches, no square cells
                                half cheeksOut=SkinRegion(float3(abs(hp.x),hp.y,hp.z),float3(.064h,-.090h,-.020h),float3(.028h,.040h,.050h));
                                half chinFront=SkinRegion(hp,float3(0,-.112h,.030h),float3(.042h,.032h,.045h));
                                half cover=saturate(jaw*1.0h+upperLip*1.0h+lowerCheeks*.60h+cheeksOut*.70h+chinFront*1.0h)*smoothstep(-.150h,-.125h,hp.y)*smoothstep(-.115h,-.050h,hp.z);
                                cover*=1-smoothstep(-.0545h,-.0515h,hp.y)*(1-smoothstep(.022h,.030h,abs(hp.x)));   // clean skin right under the nose
                                beard=smoothstep(_MaleBeard.x,_MaleBeard.y,cover)*(1-lipMask)*_MaleBeard.z;   // 10-19 Adnan: clean-shaven (strength 0)
                                c.rgb *= lerp(half3(1,1,1),half3(.70h,.67h,.64h),beard);
                                // hair grain: round dots ~0.35 mm from smooth noise; where a pixel covers several hairs it fades to their average
                                float foot=max(length(ddx(i.bindPos)),length(ddy(i.bindPos)));
                                half g=SkinNoise(i.bindPos*3600)*.6h+SkinNoise(i.bindPos*2100+17.3)*.4h;
                                half hair=smoothstep(.46h,.62h,g);
                                half resolvedHair=1-smoothstep(.00025,.0009,foot);
                                c.rgb *= 1-beard*_MaleBeard.w*lerp(.10h,hair*.26h,resolvedHair);
                            } else {
                            c.rgb *= lerp(half3(1,1,1),half3(.76h,.74h,.72h),beard);
                            c.rgb *= lerp(half3(1,1,1),half3(.86h,.85h,.84h),upperLip*(1-lipMask));   // the moustache stubble reads densest (reference)
                            }
                            float3 cell=floor(hp*1300);
                            half stipple=smoothstep(.45h,.85h,frac(sin(dot(cell,float3(12.9898,78.233,45.164)))*43758.5453));
                            half resolved=1-smoothstep(.0005,.0015,max(length(ddx(hp)),length(ddy(hp))));
                            if(_MaleFormPass<.5h) c.rgb*=1-stipple*beard*lerp(.12h,.36h,resolved);
                        }
                        // Skin pass: matte skin. Smoothness .26-.34 (was .32-.50) and a low highlight strength; a lower wrap (.20-.26, was .28-.50) brings the form back.
                        surfaceSmoothness = lerp(.26h,.30h,saturate(nose+forehead*.55h));
                        half facialSmoothness=lerp(.27h,.32h,saturate(nose+forehead*.75h));
                        facialSmoothness=lerp(facialSmoothness,.34h,lipMask);
                        surfaceSmoothness=lerp(surfaceSmoothness,facialSmoothness,faceAmount);
                        surfaceSpecular = .40h;
                        surfaceWrap = lerp(.20h,.24h,faceAmount);
                        surfaceWrap=lerp(surfaceWrap,.26h,lipMask);
                    }
                    else {
                        c.rgb*=half3(1+.025h*warmth,1-.060h*warmth,1-.025h*warmth)*(1+.012h*forehead);
                        surfaceSmoothness=saturate(surfaceSmoothness+.08h*nose+.06h*forehead-.025h*cheeks);
                    }
                    if(_SkinFinish<.5h && _SkinResponse>.5h){
                        // Colour variation follows the original head's registered bind frame.
                        // This survives animation and every selected skin tone.
                        half blush=saturate(cheeks*.85h+nose*.30h+ears*.65h);
                        c.rgb*=lerp(half3(1,1,1),half3(1.025h,.82h,.87h),blush);
                        half chin=SkinRegion(hp,float3(0,-.126h,-.010h),float3(.086h,.048h,.095h));
                        half upperLip=SkinRegion(hp,float3(0,-.077h,.016h),float3(.048h,.016h,.060h));
                        half beard=_SkinResponse<1.5h?saturate(chin*.45h+upperLip*.24h):0;
                        c.rgb*=lerp(half3(1,1,1),half3(.79h,.80h,.82h),beard);
                        surfaceSmoothness=lerp(.29h,.40h,saturate(nose+forehead*.60h));
                        surfaceSpecular*=.72h;
                        surfaceWrap=.28h;
                    }
                }
                half4 skinMask = half4(1, .5h, 0, .35h);
                if (_SkinTex > .5h && _FaceRole < .5h) {
                    c.rgb *= SAMPLE_TEXTURE2D(_SkinPigmentMap, sampler_SkinPigmentMap, i.uvSkin).rgb * 2;
                    skinMask = SAMPLE_TEXTURE2D(_SkinMaskMap, sampler_SkinPigmentMap, i.uvSkin);
                    surfaceSmoothness = lerp(.36h, .64h, saturate((skinMask.a - .2h) / .6h));
                }
                if (_FaceDebug > .5h && _FaceRole < .5h && _FaceMapOn < .5h) return half4(1, 0, 0, 1);
                if (_FaceMapOn > .5h && _FaceRole < .5h) {
                    // MALE FACES 12-01: face map. Projection per pixel (no seam on the face), explicit gradients (the branch below diverges).
                    float3 q = i.bindPos - _FaceCenter.xyz;
                    float qx = dot(q, _FaceAxisR.xyz), qy = dot(q, _FaceAxisU.xyz), qz = dot(q, _FaceAxisF.xyz);
                    float qr = sqrt(qx * qx + qy * qy + qz * qz);
                    float2 fuv = float2(.5 + atan2(qx, qz) / (2 * _FaceProj.x), .5 + asin(clamp(qy / max(qr, 1e-5), -1, 1)) / (2 * _FaceProj.y));
                    float2 fdx = ddx(fuv), fdy = ddy(fuv);
                    float3 dp1 = ddx(i.positionWS), dp2 = ddy(i.positionWS);
                    half inR = (abs(fuv.x - .5) < .5 && abs(fuv.y - .5) < .5 && abs(fdx.x) + abs(fdy.x) < .25) ? 1 - smoothstep(_FaceProj.z * .9, _FaceProj.z, qr) : 0;
                    if (inR > 0) {
                        half4 fm = SAMPLE_TEXTURE2D_GRAD(_FaceMap, sampler_FaceMap, fuv, fdx, fdy);
                        half4 fd = SAMPLE_TEXTURE2D_GRAD(_FaceDetail, sampler_FaceMap, fuv, fdx, fdy);
                        // only the surface the map was baked from (B = its radius): hair folds / inner surfaces that share a texel, or a
                        // low mip mixing face and hair at a grazing crease, keep the UV0 albedo
                        float unit = _FaceCenter.w > 0 ? _FaceCenter.w : _FaceProj.z / .16;   // mesh units per metre (installer), old maps: from maxR
                        float rBaked = (fd.b * .10 + .06) * unit;
                        half fw = fm.a * inR * (1 - smoothstep(.006 * unit, .012 * unit, abs(qr - rBaked)));
                        if (_FaceDebug > 1.5h) return half4(saturate(unit * .5), saturate(qr * 5), saturate(rBaked * 5), 1);
                        c.rgb = lerp(c.rgb, fm.rgb * _BaseColor.rgb, fw);
                        if (_FaceDebug > .5h) return half4(1 - fw, fw, fm.a * inR * (1 - fw), 1);
                        surfaceSmoothness = saturate(surfaceSmoothness + (fd.a - .5h) * fw);
                        // cotangent frame from screen derivatives (Schueler): +x along the face map's u, +y along its v
                        float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
                        float3 T = dp2perp * fdx.x + dp1perp * fdy.x, B = dp2perp * fdx.y + dp1perp * fdy.y;
                        float hand = dot(cross(dp1, dp2), n) < 0 ? -1 : 1;   // T,B come out as grad(u,v) x det[ddx P, ddy P, N]: screen y runs down on Metal/D3D -> undo the sign
                        T *= hand; B *= hand;
                        half2 nxy = (fd.rg * 2 - 1) * _FaceProj.w;
                        if (fw > .002h && dot(T, T) > 1e-24 && dot(B, B) > 1e-24)   // degenerate derivatives (creases, quad edges): no detail, never NaN
                            n = normalize(n + (normalize(T) * nxy.x + normalize(B) * nxy.y) * fw);
                    }
                }
                half lookRim = 1;
                if (_LookOn > .5h && _FaceRole < .5h) {
                    half3 lk = SAMPLE_TEXTURE2D(_LookMap, sampler_SkinPigmentMap, i.uvSkin).rgb;
                    gLookHair = lk.r;
                    surfaceSmoothness = 1 - (1 - surfaceSmoothness) * _LookParams.y;
                    surfaceSmoothness = min(surfaceSmoothness, lerp(1, .38h, lk.b));
                    surfaceSmoothness = lerp(surfaceSmoothness, min(surfaceSmoothness, .34h), lk.r);
                    half peak = max(max(c.r, c.g), max(c.b, .02h));
                    half3 htint = c.rgb / peak * .85h;
                    half3 stint = lerp(half3(1,1,1), lerp(htint, half3(1, .86h, .72h), .5h), _LookParams.x);
                    gLookTint = lerp(stint, htint, lk.r);
                    gLookSpec = (1 - lk.g) * lerp(1, _LookParams.z, lk.r);
                    lookRim = (1 - lk.r) * (_LookParams.w > .5h ? saturate((skinMask.r - .55h) / .40h) : 1);
                }
                // Female pigment remains relative to the selected tone; no overall tan grade.
                if (_SkinFinish > .5h && _SkinFinish < 1.5h && _FaceRole < .5h) {
                    // Skin pass (2026-10-12): golden tan, not pink or salmon. A relative grade, so every skin-tone pick keeps its own depth.
                    c.rgb *= lerp(half3(1.0h, 1.035h, .92h), half3(1,1,1), _AthleteSkin*(1-faceAmount));
                    // A very faint grain: ~3 mm and ~18 mm value noise in the bind pose, faded out before it can alias.
                    float footprint = max(length(ddx(i.bindPos)), length(ddy(i.bindPos)));
                    half fine = SkinNoise(i.bindPos * 330) - .5h, coarse = SkinNoise(i.bindPos * 55) - .5h;
                    c.rgb *= 1 + fine * .05h * (1 - smoothstep(.0008, .0025, footprint));
                    c.rgb *= lerp(half3(1,1,1), half3(1.03h, .975h, .95h), coarse * 1.2h * (1 - smoothstep(.004, .012, footprint)));
                    surfaceSpecular = min(surfaceSpecular, .40h);
                }
                // Female: the selected tone keeps its own richness (the shared .74 pull
                // toward grey read chalky); still relative to whichever tone was picked.
                c.rgb = lerp(dot(c.rgb, half3(0.2126, 0.7152, 0.0722)).xxx, c.rgb, _SkinFinish > 1.5h ? max(_Saturation, .95h) : _MaleFormPass > .5h ? max(_Saturation, .86h) : _Saturation);
                // Golf body skin: smoother satin falloff without changing the registered face paint.
                half athleteBody = _AthleteSkin * (1-faceAmount) * (1-saturate(_FaceRole));
                surfaceSmoothness = lerp(surfaceSmoothness, clamp(surfaceSmoothness,.32h,.46h), athleteBody);
                surfaceSpecular = lerp(surfaceSpecular, .55h, athleteBody);
                Light main = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                if (_SceneLit < .5h) main = HeroMain(main);
                half3 reflection;
                half3 colour;
                bool skinV2 = _SkinTex > .5h && _FaceRole < .5h;
                if (skinV2) colour = HeroSkinV2(main, n, v, c.rgb, skinMask, surfaceSmoothness, surfaceSpecular, reflection);
                else if (_SkinFinish > .5h) colour = FaceSkinShade(main, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, faceAmount, reflection);
                else colour = HeroCharacterShade(main, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, reflection);
                if (_HeroPresentationFill > 0 && _SceneLit < .5h) {
                    half3 fillReflection;
                    Light fill = HeroPresentationLight(v);
                    if (_SkinFinish > 1.5h) fill.color *= .30h;   // female: the camera-side fill must not erase the form
                    else if (_MaleFormPass > .5h) fill.color *= .40h;   // male face pass 2026-10-18: same reason
                    if (skinV2) colour += HeroSkinV2(fill, n, v, c.rgb, skinMask, surfaceSmoothness, surfaceSpecular, fillReflection);
                    else if (_SkinFinish > .5h) colour += FaceSkinShade(fill, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, faceAmount, fillReflection);
                    else colour += HeroCharacterShade(fill, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, fillReflection);
                    reflection += fillReflection;
                }
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                #if defined(_LIGHT_LAYERS)
                uint meshLayers = GetMeshRenderingLayer();
                #endif
                for (uint li = 0; li < count; li++)
                {
                    Light extra = GetAdditionalLight(li, i.positionWS); if (_SceneLit < .5h) extra = HeroAdditional(extra);
                    // A light on its own rendering layer (the hero rim) only reaches meshes that carry that layer.
                    #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(extra.layerMask, meshLayers)) continue;
                    #endif
                    half3 extraReflection;
                    if (skinV2) colour += HeroSkinV2(extra, n, v, c.rgb, skinMask, surfaceSmoothness, surfaceSpecular, extraReflection);
                    else if (_SkinFinish > .5h) colour += FaceSkinShade(extra, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, faceAmount, extraReflection);
                    else colour += HeroCharacterShade(extra, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, extraReflection);
                    reflection += extraReflection;
                }
                #endif
                // Real probe reflections are restrained on skin and clear on varnished eyes/frames.
                // One shared reflection sample, no screen-space reflections or new render pass.
                half roughness = max(1 - surfaceSmoothness, .08h);
                half fresnel = .04h + .10h * pow(1 - saturate(dot(n, v)), 5);
                half3 environment = GlossyEnvironmentReflection(reflect(-v, n), i.positionWS, roughness, 1) * fresnel * lerp(_EnvironmentStrength * (_SkinFinish > .5h ? .3h : 1), .12h, lid);   // matte skin
                if (skinV2) environment *= skinMask.r * gLookSpec;
                colour += environment; reflection += environment;
                half3 sceneAmbient = _SceneLit > .5h ? SampleSH(n) : HeroAmbient(n);
                half3 ambient = sceneAmbient * c.rgb;
                // Skin pass: the fill in the shade comes back warm (skin passes light back reddish-brown) instead of grey; .82 off the face as before.
                if (_SkinFinish > 1.5h || _MaleFormPass > .5h) {
                    // Female (and the male face pass 2026-10-18): skin returns indirect light in its own deeper hue, darker
                    // under the chin/jaw and brighter on upward planes (form, not grey fill).
                    half up = saturate(n.y*.5h+.5h);
                    ambient = HeroAmbient(n) * lerp(c.rgb, HeroFemaleSkinTone(c.rgb), .45h) * lerp(.60h,.88h,up*up) * lerp(1,1.04h,faceAmount);
                }
                else if (_SkinFinish > .5h) ambient *= lerp(.82h,.97h,faceAmount)*lerp(half3(1.0h,.86h,.72h),half3(1,.97h,.94h),_AthleteSkin*(1-faceAmount));
                if (skinV2) {
                    half3 ambientLight = SkinLight(ambient / max(c.rgb, .02h));   // the same colour cap on the ambient
                    // warm key / cool fill: the shade takes a sky hue at the same brightness, so the skin separates from a warm world
                    ambientLight = lerp(ambientLight, dot(ambientLight, half3(.2126h, .7152h, .0722h)) * half3(.80h, .95h, 1.22h), _SkinCoolFill);
                    ambient = ambientLight * c.rgb;
                    ambient *= lerp(1, skinMask.r, _SkinAO);
                    ambient += sceneAmbient * c.rgb * lerp(half3(.14h, .045h, .02h), half3(.07h, .045h, .03h), _ScatterNeutral) * skinMask.b * _SkinScatter;   // light passing through thin skin
                }
                ambient+=c.rgb*(_SkinFinish>1.5h?half3(.08h,.035h,.025h):_MaleFormPass>.5h?half3(.30h,.21h,.16h):half3(.17h,.13h,.11h))*noseUnderside;   // male pass: warm bounce off the upper lip lights the nose underside (sheet 17), not a dark band
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                half indirectAO = lerp(1,ao.indirectAmbientOcclusion,_OcclusionStrength);
                half directAO = lerp(1,ao.directAmbientOcclusion,_OcclusionStrength);
                ambient *= indirectAO; colour *= directAO; reflection *= directAO;
                #endif
                half rim = pow(1 - saturate(dot(v, n)), _RimPower) * _RimStrength * (_HeroProfile > .5h ? _HeroRim : 1);
                half3 rimLight = _RimColor.rgb * rim * (0.35 + 0.65 * c.rgb) * main.color;
                if (_SkinFinish > .5h) rimLight *= .30h;   // skin pass: a softer edge (was .45)
                if (_HeroLightingEnabled > .5h && _SceneLit < .5h) rimLight = HeroPresentationRim(n,v,c.rgb);
                if (_SkinFinish > 1.5h || _MaleFormPass > .5h) rimLight *= .65h;
                rimLight *= lookRim;
                colour += ambient + rimLight; reflection += rimLight;
                colour *= 1 - i.kitContact; reflection *= 1 - i.kitContact;   // CLOTHING V2 contact shadow (0 unless a V2 garment edge is near)
                return half4(MixFog(HeroSkinLightFinish(HeroCharacterFinish(colour, reflection),_SkinFinish), i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        Pass {
            Name "DepthOnly" Tags {"LightMode"="DepthOnly"}
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "HeroFaceDepth.hlsl"
            ENDHLSL
        }
        Pass {
            Name "DepthNormals" Tags {"LightMode"="DepthNormals"}
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepthNormals
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "HeroFaceDepth.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
