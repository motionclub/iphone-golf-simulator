// Resort lava: authored fine heat relief under broad moving cooling plates and luminous channels.
// Geometry, hazards and lava height remain authoritative gameplay data.
Shader "GolfArcade/GolfLava"
{
    Properties
    {
        _BaseMap ("Lava_C (albedo: where the flow is bright)", 2D) = "white" {}
        _EmissionMap ("Lava_E (glow: the hottest veins)", 2D) = "black" {}
        _BumpMap ("Lava_N (normal: relief in the heat)", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _HeatAlbedo ("Heat from the albedo luminance", Range(0,4)) = 1.5
        _HeatGlow ("Heat from the glow luminance", Range(0,4)) = 1.5
        _HeatBias ("Heat bias", Range(-1,1)) = -0.1
        _HeatGain ("Contrast of the heat around .5", Range(0.5,4)) = 1.5
        _Relief ("Heat added by the normal map's slope", Range(0,1)) = 0.15
        _Deep ("Coolest colour (heat 0, a few % of the texels)", Color) = (0.58,0.13,0.04,1)
        _Crust ("Crust colour (heat .2)", Color) = (0.73,0.17,0.05,1)
        _Flow ("Flow colour (heat .6)", Color) = (0.88,0.31,0.065,1)
        _Hot ("Hottest colour (heat 1)", Color) = (1,0.5,0.11,1)
        _WorldUV ("Project the maps from the world (1) or use the mesh UV (0)", Range(0,1)) = 1
        _WorldTile ("World projection: tiles per world unit (yard); .9144 / 24 = one tile per 24 m", Float) = 0.0381
        _FogShare ("Share of the distance fog the lava takes (1 = like the rest of the scene; lava glows through haze)", Range(0,1)) = 1
        _PlateScale ("Broad cooling plate size in yards",Float)=38
        _Cooling ("Cooling plate coverage",Range(0,1))=1
        _SlopeFlow ("Consistent vertical flow projection",Range(0,1))=0
        _Cascade ("Tapered cascade hot core",Range(0,1))=0
        _RealCrust ("Real crust (map-polish 11-24): cracked plates, hot seams, open pools",Range(0,1))=0
        _HotBoost ("HDR boost of the hottest lava",Float)=3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "GolfLava"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON // MAJESTIC_WEATHER_HOOK
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "../../Environment/Shaders/EnvironmentSurface.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _BumpScale, _HeatAlbedo, _HeatGlow, _HeatBias, _HeatGain, _Relief;
                half4 _Deep, _Crust, _Flow, _Hot;
                half _WorldUV, _FogShare;
                float _WorldTile,_PlateScale;half _Cooling,_SlopeFlow,_Cascade,_RealCrust,_HotBoost;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; };

            V vert (A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            float2 LavaHash(float2 p) { return frac(sin(float2(dot(p,float2(127.1,311.7)),dot(p,float2(269.5,183.3))))*43758.5453); }
            float LavaNoise(float2 p) {
                float2 cell=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(LavaHash(cell).x,LavaHash(cell+float2(1,0)).x,f.x),lerp(LavaHash(cell+float2(0,1)).x,LavaHash(cell+1).x,f.x),f.y);
            }
            float2 Plate(float2 p) {
                float2 cell=floor(p),f=frac(p);float first=8,second=8;
                for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
                    float2 offset=float2(x,y);float2 delta=offset+LavaHash(cell+offset)-f;float d=dot(delta,delta);
                    if(d<first){second=first;first=d;}else second=min(second,d);
                }
                return float2(sqrt(second)-sqrt(first),LavaHash(cell).x);
            }
            half4 frag (V i) : SV_Target
            {
                // world projection: from above on floors (|n.y| >= .5), from the side on walls; the same tile size whatever the mesh's UVs are
                float3 an = abs(normalize(i.normalWS));
                float2 pw=lerp(i.positionWS.xz,float2(i.positionWS.x+i.positionWS.z*.37,i.positionWS.y),_SlopeFlow);
                float2 uv = lerp(i.uv, pw * _WorldTile * _BaseMap_ST.xy + _BaseMap_ST.zw, _WorldUV);
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                half3 e = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb;
                half3 n = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                // the maps are sRGB colour textures, sampled LINEAR by the GPU: the heat is their GAMMA luminance (as painted), so it does not depend on the colour space
                c = pow(max(c, 0.0001h), 0.4545h); e = pow(max(e, 0.0001h), 0.4545h);   // linear -> gamma (the heat is defined on the painted values)
                half heat = dot(c, half3(0.2126h, 0.7152h, 0.0722h)) * _HeatAlbedo + dot(e, half3(0.2126h, 0.7152h, 0.0722h)) * _HeatGlow
                          + _HeatBias + (n.x + n.y) * 0.5h * _Relief;
                heat = saturate((heat - 0.5h) * _HeatGain + 0.5h);
                // the stops arrive linear (non-HDR Color properties are converted from sRGB by Material.SetColor); interpolated in linear
                half3 ramp = heat < 0.2h ? lerp(_Deep.rgb, _Crust.rgb, heat * 5.0h)
                           : heat < 0.6h ? lerp(_Crust.rgb, _Flow.rgb, (heat - 0.2h) * 2.5h)
                           : lerp(_Flow.rgb, _Hot.rgb, (heat - 0.6h) * 2.5h);
                // Warped iso-flow regions make asymmetrical warm channels and
                // cooling islands. No Voronoi joint lattice dominates the lake.
                float2 field=pw/max(_PlateScale,1);
                float2 warp=float2(LavaNoise(field*.24+13),LavaNoise(field*.24+47))*4.6;
                float2 flow=field+warp+float2(.009,-.006)*_Time.y;
                half broad=LavaNoise(flow*.48+float2(8,31));
                half meander=LavaNoise(flow*.69+float2(47,9));
                half temperature=LavaNoise(field*.17+float2(19,31));
                float width=.060+temperature*.065;
                half lane=1-smoothstep(width*.30,width,abs(meander-.49));
                half pool=smoothstep(.57,.76,broad);
                half flowing=saturate(lane*(.55+temperature*.45)+pool*.84);
                half warm=1-smoothstep(width,width+.10,abs(meander-.49));
                half crustGrain=LavaNoise(pw*.16+float2(17,29))*.55h+LavaNoise(pw*.047+float2(3,61))*.45h;
                half3 basalt=half3(.009h,.012h,.016h)*(.62h+crustGrain*.72h+heat*.16h);
                basalt+=half3(.024h,.004h,.001h)*warm*flowing;
                half3 channel=lerp(_Flow.rgb*.65h,_Hot.rgb,saturate(.22h+heat*.58h+temperature*.20h));
                half3 colour=lerp(basalt,channel,flowing);
                colour=lerp(ramp,colour,_Cooling);
                if(_Cascade>.5h){
                    // Mesh U is cross-stream: a white-hot interior grades through
                    // orange into cooling dark margins, flowing down the slope.
                    float crossFlow=abs(i.uv.x*2-1);
                    float streak=LavaNoise(float2(i.uv.x*8,i.uv.y*18-_Time.y*.16));
                    float core=1-smoothstep(.30,.93,crossFlow+streak*.085);
                    half3 edgeColour=half3(.019h,.023h,.029h)*(.85h+heat*.24h);
                    half3 coreColour=lerp(_Flow.rgb,_Hot.rgb,saturate(.52h+heat*.40h+streak*.12h));
                    colour=lerp(edgeColour,coreColour,core);
                }
                if(_RealCrust>.5h){
                    // magma2: heat shimmer. The air over the melt bends the view: the pattern under it wavers a few
                    // inches, fast and small (no screen copy needed, so no extra full-screen pass on the phone)
                    float2 pw0=pw;
                    pw+=(float2(LavaNoise(pw*1.3+float2(_Time.y*2.1,0)),LavaNoise(pw*1.3+float2(17,-_Time.y*1.7)))-.5)*.22;
                    // real lava lake: a skin of black crust broken into drifting plates; the seams between them glow,
                    // wider and brighter where the lake is hotter, and here and there the skin is torn open on the melt
                    float2 q=pw*(1.0/6.5)+float2(LavaNoise(pw*.05),LavaNoise(pw*.05+9))*1.6+float2(.004,-.003)*_Time.y;
                    float2 cell=floor(q),f=frac(q);float d1=8,d2=8;float2 id=0;
                    for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){float2 g=float2(x,y);float2 o=LavaHash(cell+g);float2 r=g+o-f;float d=dot(r,r);if(d<d1){d2=d1;d1=d;id=cell+g;}else d2=min(d2,d);}
                    float edge=sqrt(d2)-sqrt(d1);
                    half heatField=LavaNoise(pw*.012+3)*.6h+LavaNoise(pw*.035+11)*.4h;
                    half seamW=.012h+heatField*.035h;   // magma2: thin cracks (were up to .8 yd wide)
                    half seam=1-smoothstep(seamW*.4h,seamW,edge);
                    // not every crack is open: most have healed to a dull red line, only some still glow (breaks the even grid)
                    half live=smoothstep(.38h,.72h,LavaNoise(pw*.11+float2(5,23))*.7h+LavaNoise(pw*.37+9)*.3h);
                    seam*=lerp(.55h,1.0h,live);
                    half glowSeam=exp(-edge/(seamW*1.6h))*.35h;
                    half openPool=smoothstep(.70h,.82h,heatField+LavaNoise(pw*.09+_Time.y*.01)*.12h);
                    half grain=LavaNoise(pw*.9)*.5h+LavaNoise(pw*2.7+5)*.5h;
                    // crust: older plates near black, freshly chilled ones silvery grey (glassy skin), each plate tilted a
                    // little so it catches the sky differently; fine chill cracks inside the plates glow dull red where hot
                    float2 ph=LavaHash(id+3.7);
                    half3 crust=lerp(half3(.013h,.012h,.013h),half3(.045h,.044h,.048h),ph.x*ph.x*ph.x*ph.x)*(.55h+grain*.8h)*(.75h+.5h*LavaNoise(pw*.35+7));
                    float3 vdir=normalize(_WorldSpaceCameraPos-i.positionWS);
                    half3 pn=normalize(half3((ph-.5)*.35,1));
                    half fres=pow(1-saturate(dot(pn.xzy,vdir)),4);
                    crust+=half3(.05h,.044h,.056h)*fres*smoothstep(.55h,.95h,ph.y);   // only some plates catch the sky
                    float lakeD=distance(_WorldSpaceCameraPos,i.positionWS);
                    if(lakeD<80&&heatField>.4){   // magma2b: fine chill cracks only near the camera and where hot (iPhone cost)
                    float2 qf=q*2.7+11.3;float2 cf=floor(qf),ff=frac(qf);float f1=8,f2=8;
                    for(int yy2=-1;yy2<=1;yy2++)for(int xx2=-1;xx2<=1;xx2++){float2 g2=float2(xx2,yy2);float2 r2=g2+LavaHash(cf+g2)-ff;float d2=dot(r2,r2);if(d2<f1){f2=f1;f1=d2;}else f2=min(f2,d2);}
                    half chill=(1-smoothstep(.006h,.03h,sqrt(f2)-sqrt(f1)))*smoothstep(.45h,.8h,heatField)*(1-smoothstep(55,80,lakeD));
                    crust+=half3(.22h,.03h,.005h)*chill;
                    }
                    crust+=half3(.05h,.006h,.0h)*glowSeam;
                    half churn=LavaNoise(pw*.25+float2(_Time.y*.03,-_Time.y*.02))*.6h+LavaNoise(pw*.8-_Time.y*.05)*.4h;
                    half3 melt=lerp(_Flow.rgb,_Hot.rgb,saturate(churn*1.3h-.1h));
                    // a healed crack is a dull deep-red line under the HDR boost threshold; only live ones run orange
                    half3 seamCol=lerp(half3(.16h,.025h,.008h),melt*lerp(.55h,1.0h,heatField),live*live);
                    half3 real=lerp(crust,seamCol,saturate(seam*(.5h+heatField)));
                    // magma2 11-24: the big plates. Seen from the course the fine seams fall under a pixel and the lake read
                    // flat grey; real lakes break into plates tens of yards across whose rifts glow, with a warm halo of
                    // thin crust either side. The rift keeps at least ~1.5 px width (fwidth) so it holds at distance.
                    float2 Q=pw*(1.0/34.0)+float2(LavaNoise(pw*.011+4),LavaNoise(pw*.011+17))*1.3+float2(.0011,-.0008)*_Time.y;
                    float2 C=floor(Q),F=frac(Q);float e1=8,e2=8;
                    for(int yy=-1;yy<=1;yy++)for(int xx=-1;xx<=1;xx++){float2 g=float2(xx,yy);float2 o=LavaHash(C+g)*.85+.075;float2 r=g+o-F;float d=dot(r,r);if(d<e1){e2=e1;e1=d;}else e2=min(e2,d);}
                    float bigEdge=sqrt(e2)-sqrt(e1);
                    float px=max(fwidth(Q.x),fwidth(Q.y));
                    float riftW=.008+heatField*.022;   // magma2: thinner rifts
                    float riftWv=max(riftW,px*1.5);
                    float rift=saturate(riftW/riftWv*1.4)*(1-smoothstep(riftWv*.35,riftWv,bigEdge));
                    float halo=exp(-bigEdge/(riftWv*2.0+.012))*smoothstep(.3,.7,heatField);
                    float riftMix=saturate(rift*(.75+heatField*.5))*smoothstep(.35,.75,heatField+LavaNoise(pw*.02+5)*.3);   // magma2: rifts only where the lake runs hot
                    real+=melt*halo*.10;
                    real=lerp(real,melt*lerp(.8h,1.15h,churn),riftMix);
                    real=lerp(real,melt,openPool);
                    colour=_Cascade>.5h?colour:real;
                    if(_Cascade>.5h){
                        // falls: dark crust rafts streak down over the hot core
                        float raft=LavaNoise(float2(i.uv.x*14,i.uv.y*9-_Time.y*.5));
                        float raft2=LavaNoise(float2(i.uv.x*31,i.uv.y*22-_Time.y*.5+7));
                        colour=lerp(colour,half3(.03h,.025h,.025h),saturate(smoothstep(.55h,.75h,raft)*.85h+smoothstep(.6h,.8h,raft2)*.5h));
                        colour*=half3(1.0h,.78h,.62h);   // deeper orange: cartoon yellow is the giveaway
                    }
                }
                // Keep the cooling crust dark while hot channels cross the HDR bloom threshold.
                colour *= lerp(1.0h, _HotBoost, smoothstep(.06h,.55h,max(colour.r,max(colour.g,colour.b))));
                half fog = InitializeInputDataFog(float4(i.positionWS, 1), 0);
                return half4(lerp(colour, EnvironmentFog(colour,fog,i.positionWS), _FogShare), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
