// Character surface for the tennis players and crowd (URP).
//
// Resort athlete surface: scene lighting describes the form; skin, eyes and equipment
// have distinct controlled highlights. The approved geometry and paint remain intact.
Shader "GolfArcade/TennisCharacter"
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
        [HideInInspector] _FemaleSurface ("Female material finish", Float) = 0
        [HideInInspector] _FemaleEyeRole ("Female eye: 1 sclera, 2 iris, 3 pupil/limbal", Float) = 0
        [HideInInspector] _FemaleEyeL ("Female eye frame: left centre, half height (bind pose)", Vector) = (0,0,0,0)
        [HideInInspector] _FemaleEyeR ("Female eye frame: right centre, half height (bind pose)", Vector) = (0,0,0,0)
        [HideInInspector] _FemaleEyeRight ("Female eye frame: right axis, half width", Vector) = (1,0,0,1)
        [HideInInspector] _FemaleEyeUp ("Female eye frame: up axis, enabled", Vector) = (0,1,0,0)
        [HideInInspector] _MaleLash ("Male eye (_FemaleSurface 3): lash ramp y0,y1 and lower rim ramp", Vector) = (.50,.78,.30,.55)
        _Smoothness ("Smoothness", Range(0,1)) = 0.28
        _SpecularStrength ("Surface highlight strength", Range(0,2)) = 1
        _EnvironmentStrength ("Scene reflection strength", Range(0,1)) = 0.12
        _OcclusionStrength ("Character ambient occlusion strength", Range(0,1)) = 0.25
        // CLOTHING V2: soft contact shadow on the skin where a garment edge meets it (mesh UV3.x, written by MatchHeroLook.ApplyKitV2Cover). 0 = off.
        [HideInInspector] _KitContact ("Garment contact shadow", Range(0,1)) = 0
        [HideInInspector] _SkinResponse ("Regional skin response pilot", Float) = 0
        [HideInInspector] _SkinFinish ("Skin finish pilot: 1 male, 2 female", Float) = 0
        [HideInInspector] _SkinPigmentUV ("Original skin pigment mask coordinates", Float) = 0
        [HideInInspector] _SceneLit ("SIX HEROES 12-01: lit by the scene only (no presentation fill / bound light / camera rim)", Float) = 0
        _Wrap ("Wrap", Range(0,1)) = 0.35
        _Subsurface ("Subsurface warmth", Color) = (0,0,0,0)
        _RimColor ("Rim colour", Color) = (1,0.96,0.88,1)
        _RimPower ("Rim power", Range(0.5,8)) = 3.5
        _RimStrength ("Rim strength", Range(0,1)) = 0.22
        // CHARACTER QUALITY 10-25 (eyes): rounded eyeball / cornea shading on the original-seam eye layers (_FemaleSurface eyes, both sexes)
        [HideInInspector] _EyeV2 ("Eye V2", Float) = 0
        _EyeCaustic ("Iris light pooling", Range(0,2)) = 1
        _EyeGloss ("Cornea highlight", Range(0,3)) = 1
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
                float4 _BumpMap_ST; half _Smoothness, _Wrap, _RimPower, _RimStrength, _BumpScale, _Saturation, _BumpTriplanar, _SpecularStrength, _EnvironmentStrength, _OcclusionStrength; float _BumpTile; half _SkinResponse, _SkinFinish, _SkinPigmentUV;
                half _KitContact, _FemaleSurface, _FemaleEyeRole; half _SceneLit;
                float4 _FemaleEyeL, _FemaleEyeR, _FemaleEyeRight, _FemaleEyeUp, _MaleLash;
                half _EyeV2, _EyeCaustic, _EyeGloss;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float3 bindPos : TEXCOORD1; float2 kitContact : TEXCOORD3; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; float4 tangentWS : TEXCOORD4; float3 bindPos : TEXCOORD5; float3 normalOS : TEXCOORD6; float2 eyeCoord : TEXCOORD7; half kitContact : TEXCOORD8; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 facePos = i.positionOS.xyz;
                o.eyeCoord = 0; o.kitContact = i.kitContact.x * _KitContact;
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
                o.bindPos = i.bindPos; o.normalOS = i.normalOS;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            

            half SkinRegion(float3 skinPoint,float3 centre,float3 radius) {
                float3 q=(skinPoint-centre)/radius;return exp(-2*dot(q,q));
            }
            static half3 eyeDome;   // CHARACTER QUALITY 10-25: the rounded eyeball / cornea normal of this pixel (0 = none)
            half3 EyeSurfaceShade(Light light, half3 n, half3 v, half3 albedo, half wrap, half smoothness, half3 subsurface, half specular, out half3 reflection)
            {
                reflection=0;
                if (_EyeV2 > .5h && dot(eyeDome, eyeDome) > .5h && _FemaleEyeRole > .5h) {
                    // diffuse on the mesh normal (the authored eye), the highlight on the dome: a sharp wet glint that moves with the light
                    half ndl = dot(n, light.direction), wrapped = saturate((ndl + .10h) / 1.10h);
                    half3 h = SafeNormalize(light.direction + v);
                    half nh = saturate(dot(eyeDome, h)), vh = saturate(dot(v, h));
                    bool corneaRole = _FemaleEyeRole > 1.5h;
                    half glint = pow(nh, corneaRole ? 320 : 200) * (corneaRole ? 4.0h : 1.2h) + pow(nh, corneaRole ? 60 : 40) * (corneaRole ? .30h : .08h);
                    half fres = .04h + .96h * pow(1 - vh, 5);
                    half lit = saturate(dot(eyeDome, light.direction) * 4) * light.distanceAttenuation * light.shadowAttenuation;
                    reflection = glint * (.25h + fres) * _EyeGloss * lit * light.color;
                    return albedo * wrapped * .88h * light.color * light.distanceAttenuation * light.shadowAttenuation + reflection;
                }
                if (_FemaleSurface<.5h || _FemaleEyeRole<.5h || _FemaleEyeRole>2.5h)
                    return HeroCharacterShade(light,n,v,albedo,wrap,smoothness,subsurface,specular,reflection);
                half nl=saturate(dot(n,light.direction));
                half wrapped=saturate((dot(n,light.direction)+.10h)/1.10h);
                half3 h=SafeNormalize(light.direction+v);
                half nh=saturate(dot(n,h)), vh=saturate(dot(v,h));
                // Bounded corneal lobe: smaller than the authored catchlight,
                // directional, neutral and independent from the iris pigment.
                half cornea=pow(nh,_FemaleEyeRole>1.5h?110:72)*.32h;
                half fresnel=1+pow(1-vh,5)*3;
                reflection=cornea*specular*fresnel*nl*light.color*light.distanceAttenuation*light.shadowAttenuation;
                return albedo*wrapped*.88h*light.color*light.distanceAttenuation*light.shadowAttenuation+reflection;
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
                    // Preserve the source masks' continuous interpolation.
                    // Tight transfer amplified the existing stepped lip contour.
                    half2 masks = saturate((i.uv * 64 - .5h) / 63);
                    half lipPigment = masks.x;
                    half linePigment = masks.y;
                    half3 lipColour = _SkinFinish < 1.5h ? half3(.99h,.83h,.80h) : half3(.99h,.76h,.74h);
                    half3 lineColour = half3(.80h,.67h,.64h);
                    if (_SkinPigmentUV > 1.5h) {
                        // A continuous relative tint registered to the existing lips.
                        // Preserve skin-tone variation while giving the mouth a readable edge.
                        lipColour = _SkinFinish < 1.5h ? half3(.95h,.68h,.69h) : half3(.94h,.61h,.64h);
                        lineColour = half3(.62h,.44h,.42h);
                        linePigment = saturate(linePigment*lerp(1.0h,1.65h,saturate(lipPigment*4.0h)));
                    }
                    half3 pigment = lerp(half3(1,1,1), lipColour, lipPigment);
                    pigment *= lerp(half3(1,1,1), lineColour, linePigment);
                    c.rgb = _BaseColor.rgb * pigment;
                }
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
                    half cheeks=SkinRegion(hp,float3(-.044,-.052,-.005),float3(.032,.031,.080))+SkinRegion(hp,float3(.044,-.052,-.005),float3(.032,.031,.080));
                    half nose=SkinRegion(hp,float3(0,-.040,.018),float3(.022,.038,.070));
                    half forehead=SkinRegion(hp,float3(0,.062,-.027),float3(.054,.044,.075));
                    half ears=SkinRegion(hp,float3(-.092,-.025,-.055),float3(.020,.042,.055))+SkinRegion(hp,float3(.092,-.025,-.055),float3(.020,.042,.055));
                    half warmth=saturate(cheeks*.85h+nose*.40h+ears*.7h);
                    if (_SkinFinish > .5h) {
                        // Low-frequency, restrained pigment on the existing
                        // registered form. No grain, pore noise or new normals.
                        c.rgb *= lerp(half3(1,1,1),half3(1.012h,.965h,.955h),warmth);
                        if (_SkinFinish < 1.5h) {
                            half jaw = SkinRegion(hp,float3(0,-.126h,-.010h),float3(.086h,.048h,.095h));
                            half upperLip = SkinRegion(hp,float3(0,-.077h,.016h),float3(.048h,.016h,.060h));
                            half beard = saturate(jaw*.42h+upperLip*.20h);
                            c.rgb *= lerp(half3(1,1,1),half3(.88h,.91h,.94h),beard);
                        }
                        surfaceSmoothness = lerp(.32h,.40h,saturate(nose+forehead*.55h));
                        surfaceSpecular = .95h;
                        surfaceWrap = .28h;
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
                c.rgb = lerp(dot(c.rgb, half3(0.2126, 0.7152, 0.0722)).xxx, c.rgb, _Saturation);
                Light main = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                if (_SceneLit < .5h) main = HeroMain(main);   // SIX HEROES 12-01: _SceneLit = the scene sun as it is
                half eyeOcclusion = 1; eyeDome = 0;
                if (_FemaleSurface > .5h && _FemaleEyeRole > .5h) {
                    // Female eye depth from the existing lid frame (eyeCoord: visible
                    // opening is about y -.3 .. .75). The upper lid shades every eye
                    // layer, the corners turn into the socket and light focused by the
                    // cornea warms the lower iris. Geometry, gaze, catchlights and the
                    // authored colours stay; the sclera loses the energy that clipped it.
                    float2 eyeUV = i.eyeCoord.xy;
                    // The original-seam eye layers have no lid frame of their own:
                    // FemaleGarmentFinish measures one in the bind pose (stable in motion).
                    if (_FemaleEyeUp.w > .5 && dot(i.bindPos, i.bindPos) > 1e-6) {
                        float3 eyeMid = (_FemaleEyeL.xyz + _FemaleEyeR.xyz) * .5;
                        float4 eyeFrame = dot(i.bindPos - eyeMid, _FemaleEyeRight.xyz) < 0 ? _FemaleEyeL : _FemaleEyeR;
                        float3 eyeD = i.bindPos - eyeFrame.xyz;
                        eyeUV = float2(dot(eyeD, _FemaleEyeRight.xyz) / max(_FemaleEyeRight.w, 1e-4), dot(eyeD, _FemaleEyeUp.xyz) / max(eyeFrame.w, 1e-4));
                    }
                    half lidShade = smoothstep(-.05h, .72h, eyeUV.y);
                    half lidContact = smoothstep(.40h, .72h, eyeUV.y);
                    half corner = smoothstep(.50h, 1.0h, abs(eyeUV.x));
                    half lowerLid = smoothstep(-.62h, -.98h, eyeUV.y);
                    eyeOcclusion = lerp(1, .40h, lidShade) * lerp(1, .55h, lidContact);
                    if (_FemaleEyeRole < 1.5h) {
                        // 2026-10-17 (reference sheet 07): a clean white with a soft shadow under the upper lid only, not a grey band
                        c.rgb *= half3(.89h, .87h, .845h);
                        half scleraLid = smoothstep(.48h, .86h, eyeUV.y);
                        eyeOcclusion = lerp(1, .66h, scleraLid) * lerp(1, .78h, smoothstep(.62h, .82h, eyeUV.y)) * lerp(1, .82h, corner) * lerp(1, .90h, lowerLid);
                    } else if (_FemaleEyeRole < 2.5h) {
                        // deeper brown iris; the cornea still lifts the lower iris, but warm-dark, not orange
                        half caustic = smoothstep(.22h, -.32h, eyeUV.y);
                        c.rgb *= _FemaleSurface > 2.5h ? lerp(half3(.80h,.70h,.58h), half3(1.12h,.92h,.66h), caustic)   // male 2026-10-18: a warmer, lighter brown (sheet 17)
                                                       : lerp(half3(.52h,.47h,.42h), half3(1.05h,.88h,.66h), caustic);
                        eyeOcclusion *= lerp(1, .86h, lowerLid);
                    } else {
                        c.rgb *= .55h;   // pupil + limbal ring: near-black, like the reference (read blue-grey under the sky probe)
                    }
                    if (_FemaleSurface > 2.5h) {
                        // Male face pass 2026-10-18 (male reference pack sheet 17): the lash line sits on the eye itself (the skin's lash paint is
                        // hidden under the lid edge), a soft socket shadow at both corners, and less white either side of the iris.
                        half lash = smoothstep(_MaleLash.x, _MaleLash.y, eyeUV.y);
                        half lowerRim = smoothstep(_MaleLash.z, _MaleLash.w, -eyeUV.y);
                        if (_FemaleEyeRole < 1.5h) {
                            c.rgb *= lerp(half3(1,1,1), half3(.80h,.78h,.76h), smoothstep(.35h, 1.0h, abs(eyeUV.x)));   // socket corners
                            c.rgb = lerp(c.rgb, half3(.07h,.045h,.035h), lash * .92h);
                            c.rgb *= lerp(1, .72h, lowerRim);
                            // the pink inner corner (caruncle) of the reference
                            float3 eyeMidM = (_FemaleEyeL.xyz + _FemaleEyeR.xyz) * .5;
                            half inner = eyeUV.x * (dot(i.bindPos - eyeMidM, _FemaleEyeRight.xyz) < 0 ? 1 : -1);
                            c.rgb *= lerp(half3(1,1,1), half3(.92h,.62h,.58h), smoothstep(.50h, .85h, inner));
                        } else c.rgb = lerp(c.rgb, c.rgb * .35h, lash * .80h);
                    }
                    c.rgb *= lerp(_FemaleEyeRole < 1.5h ? .88h : .70h, 1, eyeOcclusion);   // sclera: the lid shadow is light, not pigment
                    main.shadowAttenuation *= eyeOcclusion;
                    if (_EyeV2 > .5h) {
                        // CHARACTER QUALITY 10-25 (eyes): the eye meshes are nearly flat, so a lobe on their own normal almost never shows.
                        // A rounded normal is built per pixel: the eyeball's for the white (eye-frame coordinates), the cornea's dome for the
                        // iris / pupil (their eye-local UV: 0.5 centre, iris edge at radius 1). Tangents come from screen derivatives
                        // (cotangent frame), so the dome turns with the head and follows the gaze.
                        bool corneaRole = _FemaleEyeRole > 1.5h;
                        float2 q = corneaRole ? (i.uv - .5) * 2 : float2(eyeUV.x, eyeUV.y - .2);
                        float3 dpx = ddx(i.positionWS), dpy = ddy(i.positionWS); float2 dqx = ddx(q), dqy = ddy(q);
                        float3 c1 = cross(dpy, n), c2 = cross(n, dpx);
                        float3 tq = c1 * dqx.x + c2 * dqy.x, bq = c1 * dqx.y + c2 * dqy.y;
                        tq *= rsqrt(max(dot(tq, tq), 1e-20)); bq *= rsqrt(max(dot(bq, bq), 1e-20));
                        eyeDome = normalize(n + (tq * q.x + bq * q.y) * (corneaRole ? .55h : .45h));
                        if (corneaRole) {
                            half r = length(q);
                            // light gathered by the cornea on the far side of the iris from the light (the "alive" glow), warm
                            float2 pool = -float2(dot(main.direction, tq), dot(main.direction, bq)) * .55;
                            half caustic = exp(-dot(q - pool, q - pool) / .22h) * saturate(dot(eyeDome, main.direction) + .2h) * main.shadowAttenuation;
                            if (_FemaleEyeRole < 2.5h) {
                                c.rgb *= 1 + caustic * half3(.85h, .62h, .30h) * _EyeCaustic;
                                c.rgb *= lerp(1, .55h, smoothstep(.72h, 1.0h, r));   // a darker limbal edge
                            }
                        } else {
                            // the white turns away at its edges like a ball
                            half ball = saturate(dot(eyeDome, v));
                            c.rgb *= lerp(half3(.80h, .80h, .84h), half3(1, 1, 1), smoothstep(.15h, .75h, ball));
                        }
                    }
                }
                half3 reflection;
                half3 colour;
                if (_SkinFinish > .5h) colour = HeroSkinShade(main, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, reflection);
                else colour = EyeSurfaceShade(main, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, reflection);
                if (_HeroPresentationFill > 0 && _SceneLit < .5h) {
                    half3 fillReflection;
                    Light fill = HeroPresentationLight(v);
                    if(_FemaleSurface>.5h&&_FemaleEyeRole>.5h)fill.color*=(_FemaleEyeRole<2.5h?.50h:1)*eyeOcclusion;
                    if (_SkinFinish > .5h) colour += HeroSkinShade(fill, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, fillReflection);
                    else colour += EyeSurfaceShade(fill, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, fillReflection);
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
                    extra.shadowAttenuation *= eyeOcclusion;
                    // A light on its own rendering layer (the hero rim) only reaches meshes that carry that layer.
                    #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(extra.layerMask, meshLayers)) continue;
                    #endif
                    half3 extraReflection;
                    if (_SkinFinish > .5h) colour += HeroSkinShade(extra, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, extraReflection);
                    else colour += EyeSurfaceShade(extra, n, v, c.rgb, surfaceWrap, surfaceSmoothness, _Subsurface.rgb, surfaceSpecular, extraReflection);
                    reflection += extraReflection;
                }
                #endif
                // Real probe reflections are restrained on skin and clear on varnished eyes/frames.
                // One shared reflection sample, no screen-space reflections or new render pass.
                half roughness = max(1 - surfaceSmoothness, .08h);
                half fresnel = .04h + .10h * pow(1 - saturate(dot(n, v)), 5);
                half3 environment = GlossyEnvironmentReflection(reflect(-v, n), i.positionWS, roughness, 1) * fresnel * lerp(_EnvironmentStrength, .12h, lid) * (_FemaleSurface > .5h && _FemaleEyeRole > 2.5h ? .35h : 1);
                if (_EyeV2 > .5h && dot(eyeDome, eyeDome) > .5h) {
                    half fresC = .03h + .97h * pow(1 - saturate(dot(eyeDome, v)), 5);
                    environment = GlossyEnvironmentReflection(reflect(-v, eyeDome), i.positionWS, _FemaleEyeRole > 1.5h ? .04h : .14h, 1)
                                * (fresC * .5h + (_FemaleEyeRole > 1.5h ? .03h : .012h)) * _EyeGloss * eyeOcclusion;
                    // r8: the reflection is light, not paint: neutral, so foliage or sky never tints the white or the iris (r7: grey-blue male iris,
                    // the green crescent under the female's iris)
                    environment = lerp(dot(environment, half3(.2126h, .7152h, .0722h)).xxx, environment, .25h);
                }
                colour += environment; reflection += environment;
                half3 ambient = (_SceneLit > .5h ? SampleSH(n) : HeroAmbient(n)) * c.rgb;   // _SceneLit: the scene's probes/ambient unbounded
                if(_FemaleSurface>.5h&&_FemaleEyeRole>.5h)ambient*=(_FemaleEyeRole<1.5h?.78h:_FemaleEyeRole<2.5h?.62h:1)*lerp(_FemaleEyeRole<1.5h?.62h:.40h,1,eyeOcclusion);
                // r9: ambient on the eye is neutral too (the plaza's green ground light read as a lime line along the lower white)
                if (_EyeV2 > .5h && dot(eyeDome, eyeDome) > .5h) ambient = lerp(dot(ambient, half3(.2126h, .7152h, .0722h)).xxx, ambient, .30h);
                if (_SkinFinish > .5h) ambient *= .82h;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                half indirectAO = lerp(1,ao.indirectAmbientOcclusion,_OcclusionStrength);
                half directAO = lerp(1,ao.directAmbientOcclusion,_OcclusionStrength);
                ambient *= indirectAO; colour *= directAO; reflection *= directAO;
                #endif
                half rim = pow(1 - saturate(dot(v, n)), _RimPower) * _RimStrength * (_HeroProfile > .5h ? _HeroRim : 1);
                half3 rimLight = _RimColor.rgb * rim * saturate(dot(n,main.direction)*.7h+.3h) * (0.35 + 0.65 * c.rgb) * main.color;
                if (_SkinFinish > .5h) rimLight *= .45h;
                if (_HeroLightingEnabled > .5h && _SceneLit < .5h) rimLight = HeroPresentationRim(n,v,c.rgb);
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
