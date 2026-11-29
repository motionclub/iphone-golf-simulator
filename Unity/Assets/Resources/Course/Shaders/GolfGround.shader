Shader "GolfArcade/GolfGround" {
Properties {
 _GeologicalMacro("Broad geological weathering",Range(0,1))=0
 _WetFoot("Wet lower coastal cliff",Range(0,1))=0

 [MainTexture] _BaseMap("Albedo / band sheen",2D)="white"{}
 [MainColor] _BaseColor("Tint",Color)=(1,1,1,1)
 _BumpMap("Blade / ripple normal",2D)="bump"{}
 _EmissionMap("Rock fissures",2D)="black"{}
 _EmissionColor("Emission",Color)=(0,0,0,1)
 _Smoothness("Sheen",Float)=.12
 _BumpScale("Normal strength",Float)=.6
 _Surface("0 rough 1 fairway 2 green 3 tee 4 fringe 5 sand",Float)=0
 _Bands("Band amplitude",Float)=.05
 _StripeWidth("Band period (yards)",Float)=5
 _StripeDirection("Mowing direction",Vector)=(1,0,0,0)
 _SheenFromAlpha("Albedo alpha sheen",Float)=0
 _Wrap("Shared wrap",Float)=.5
 _Rock("Triplanar rock",Float)=0
 _Basalt("Column rhythm",Float)=0
 _Cap("Grass cap",Float)=0
 _NormalEnabled("Normal map present",Float)=0
 _EmissionEnabled("Emission map present",Float)=0
 _WorldUV("World mapped legacy surface",Float)=0
 _TileYards("Texture repeat in yards",Float)=10.936
 _FollowCourse("Follow the fairway centerline",Float)=0
 _MowingMap("Course coordinates",2D)="black"{}
 _MowingBounds("Course coordinate bounds",Vector)=(0,0,1,1)
 _RockScale("Rock repeats per yard",Float)=.09
 _StrataStrength("Rock strata strength",Float)=.075
 _TriplanarNormals("Triplanar normal detail",Float)=0
 _RockMipBias("Rock mip bias",Float)=1.5
 _PaletteMode("Quiet colour palette",Float)=0
 _LowColor("Low palette",Color)=(.25,.45,.19,1)
 _HighColor("High palette",Color)=(.46,.66,.29,1)
 _DetailContrast("Texture contrast",Float)=1
 _TurfManaged("Managed turf hierarchy",Float)=0
 _PaletteDetail("Calibrated dense turf map",Range(0,1))=0
 _TurfMidpoint("Measured turf atlas luminance",Float)=.103
 _RealTurf("Realistic turf: patches, mow direction, sheen (map-polish 11-23)",Range(0,1))=0

}
SubShader {
Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
HLSLINCLUDE
#include "GolfSurface.hlsl"
ENDHLSL
Pass { Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
HLSLPROGRAM
#pragma target 3.0
#pragma vertex GolfLitVertex
#pragma fragment GolfFragment
#pragma multi_compile_instancing
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile _ _ADDITIONAL_LIGHTS
#pragma multi_compile_fragment _ _SHADOWS_SOFT
#pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON // MAJESTIC_WEATHER_HOOK
#pragma multi_compile_local_fragment _ _GOLF_SAND
#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION   // map-polish 11-23: contact shadow from the renderer SSAO

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../../Environment/Shaders/EnvironmentSurface.hlsl"
#include "../../Tennis/Shaders/HeroLighting.hlsl"
#include "GolfTurfField.hlsl"
TEXTURE2D(_WildScreeMap);SAMPLER(sampler_WildScreeMap);half _WildScree;half4 _WildScreeTint;half _WildMacro;
float _TurfDusk; float4 _TurfDuskTint;   // magma2: Magma's dusk turf grade (globals, 0 elsewhere)
half GolfShadowAttenuation(float3 world)
            {
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                return MainLightRealtimeShadow(ComputeScreenPos(TransformWorldToHClip(world)));
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 sc = TransformWorldToShadowCoord(world);
                ShadowSamplingData data = GetMainLightShadowSamplingData();
                half attenuation = SampleShadowmapFilteredLowQuality(TEXTURE2D_SHADOW_ARGS(_MainLightShadowmapTexture,sampler_LinearClampCompare),sc,data);
                attenuation=LerpWhiteTo(attenuation,GetMainLightShadowParams().x);
                if (BEYOND_SHADOW_FAR(sc)) attenuation=1;
                return lerp(attenuation, 1, GetMainLightShadowFade(world));
                #else
                return 1;
                #endif
            }

half GolfBand(float phase) {
 // Integrate away bands smaller than one pixel. No frame-dependent inputs.
 half fade=saturate(1-fwidth(phase)*2);
 return (smoothstep(-.14h,.14h,sin(phase*6.2831853))*2-1)*fade;
}
V GolfLitVertex(A a) {
 V o=GolfVertex(a);
 Light main=GetMainLight();
 if(_EnvironmentWeatherEnabled<.5h)main=HeroMain(main);
 o.key=HeroWrapped(o.n,main.direction,_Wrap)*main.color;
 o.illumination=o.key+HeroAmbient(o.n);
 #if defined(_ADDITIONAL_LIGHTS)
 uint count=GetAdditionalLightsCount();
 for(uint li=0;li<count;li++) {
  Light l=GetAdditionalLight(li,o.w);
  o.illumination+=HeroWrapped(o.n,l.direction,_Wrap)*l.color*l.distanceAttenuation*l.shadowAttenuation;
 }
 #endif
 return o;
}
half4 _GolfAerial; half _GolfAerialMax;   // map-polish meadow 11-24: aerial perspective (rgb haze, w half distance; 0 = off)
half3 GolfAerial(half3 c,float3 w){ if(_GolfAerial.w<=0) return c; float d=distance(w,_WorldSpaceCameraPos); return lerp(c,_GolfAerial.rgb,_GolfAerialMax*(1-exp2(-d/_GolfAerial.w))); }
half4 GolfFragment(V i):SV_Target {
 UNITY_SETUP_INSTANCE_ID(i);
 float3 view=GetWorldSpaceViewDir(i.w);
 half3 n=normalize(i.n),v=SafeNormalize(view);
 half4 base;
 #if defined(GOLF_ROCK)
  // Metric world coordinates: cliff UV aspect never stretches a stratum.
  half3 weight=abs(n);weight*=weight;weight/=max(dot(weight,half3(1,1,1)),.001h);
  float3 p=i.w*.09;
  base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.zy)*weight.x;
  base+=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xz)*weight.y;
  base+=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xy)*weight.z;
  half strata=GolfBand(i.w.y*.22+sin(i.w.x*.025)*.10);
  base.rgb*=1+strata*.075h;
  half cap=smoothstep(.65h,.94h,n.y)*_Cap;
  base.rgb=lerp(base.rgb,base.rgb*half3(.70h,1.10h,.55h),cap);
  // Basalt is a broad static column rhythm, filtered before a phone can alias it.
  half columns=GolfBand(i.w.x*.16+i.w.z*.12);
  base.rgb*=1+columns*_Basalt*.07h;
 #else
  float2 groundUV=i.uv;
  half3 surfaceT=i.t.xyz,surfaceB=cross(n,surfaceT)*i.t.w;
  if(_WorldUV>.5h) {
   groundUV=i.w.xz/max(_TileYards,.5);
   surfaceT=SafeNormalize(half3(1,0,0)-n*n.x);surfaceB=cross(surfaceT,n);
  }
  base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,groundUV);
  // wildisles2 pass 2 (global _WildMacro, Wild Isles only): break the photo's repeat with a second, turned and rescaled
  // sample laid over it in drifting patches, then broad lusher/drier patches across the course
  if(_WildMacro>.001h && _WorldUV>.5h) {
   half wm=_WildMacro*(_Surface>1.5h&&_Surface<2.5h?.3h:1);
   half pa=GolfTurfNoise(i.w.xz*.031h)*.65h+GolfTurfNoise(i.w.xz*.11h+7.3h)*.35h;
   float2 ruv=float2(groundUV.x*.8-groundUV.y*.6,groundUV.x*.6+groundUV.y*.8)*.61+.37;
   half4 b2=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,ruv);
   base=lerp(base,b2,smoothstep(.38h,.62h,GolfTurfNoise(i.w.xz*.07h+3.1h))*wm);
   base.rgb*=lerp(1,lerp(half3(.86h,.90h,.80h),half3(1.07h,1.07h,1.0h),pa),wm);
  }
  if(_PaletteMode>.5h) {
   // Preserve authored blade detail with a controlled green hue and quiet contrast.
   half value=dot(base.rgb,half3(.2126h,.7152h,.0722h));
   // The cut-turf atlas has measured linear mean .1029, not the generic
   // .25 midpoint. Its local material enables calibration; other courses
   // retain their existing mapping with the default zero value.
   half midpoint=lerp(.25h,max(_TurfMidpoint,.001h),saturate(_PaletteDetail));
   half blend=saturate(.5h+(value-midpoint)*_DetailContrast);
   if(_TurfManaged>.5h&&_Surface<.5h) blend=lerp(blend,GolfTurfGrowth(i.w.xz),.65h);
   base.rgb=lerp(_LowColor.rgb,_HighColor.rgb,blend);
   half macro=sin(i.w.x*.047h+sin(i.w.z*.028h))*sin(i.w.z*.039h);
   if(_TurfManaged>.5h) {
    half amount=_Surface<.5h?1:_Surface<1.5h?.35h:_Surface<2.5h?.30h:_Surface<3.5h?.12h:.50h;
    base.rgb*=lerp(1,GolfTurfBroad(i.w.xz),amount);
   } else base.rgb*= _PaletteDetail>.5h ? GolfTurfBroad(i.w.xz) : 1+macro*.025h;
  }
  // Keep texel density on steep legacy fairway banks. Course coordinates drive
  // only broad mowing bands; microscopic blades must never collapse at a bend.
  if(_WorldUV>.5h && abs(n.y)<.75h) {
   half side=1-smoothstep(.35h,.75h,abs(n.y));
   float2 sideUV=(abs(n.x)>abs(n.z)?i.w.zy:i.w.xy)/max(_TileYards,.5);
   half4 sideBase=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,sideUV);
   if(_PaletteMode>.5h) sideBase.rgb=lerp(_LowColor.rgb,_HighColor.rgb,saturate(.5h+(dot(sideBase.rgb,half3(.2126h,.7152h,.0722h))-.25h)*_DetailContrast));
   base=lerp(base,sideBase,side);
   if(side>.5h) {
    groundUV=sideUV;
    half3 axis=abs(n.x)>abs(n.z)?half3(0,0,1):half3(1,0,0);
    surfaceT=SafeNormalize(axis-n*dot(n,axis));surfaceB=cross(n,surfaceT);
   }
  }
  if (_NormalEnabled>.5h) {
   half3 ts=UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,groundUV));
   half fade=saturate(1-dot(view,view)*.000025h);
   ts.xy*=_BumpScale*fade;
   n=SafeNormalize(surfaceT*ts.x+surfaceB*ts.y+n*ts.z);
  }
  half4 edges=SAMPLE_TEXTURE2D(_GolfEdgeMap,sampler_GolfEdgeMap,(i.w.xz-_GolfEdgeBounds.xy)*_GolfEdgeBounds.zw);
  #if defined(_GOLF_SAND)
   base.rgb*=edges.b*2;
   half ripple=GolfBand(dot(i.w.xz,float2(.8,.6))*1.4);
   n=SafeNormalize(n+half3(.025h*ripple,0,.018h*ripple));
  #else
   half phase=dot(i.w.xz,_StripeDirection.xz)/max(_StripeWidth,.5h);
   if(_WorldUV>.5h && _FollowCourse>.5h) {
    float4 course=SAMPLE_TEXTURE2D(_MowingMap,sampler_MowingMap,(i.w.xz-_MowingBounds.xy)*_MowingBounds.zw);
    phase=course.x/max(_StripeWidth,.5h);
   }
   half bands=GolfBand(phase)*_Bands;
   if (_Surface>1.5h&&_Surface<2.5h) bands+=GolfBand(dot(i.w.xz,_StripeDirection.zx*float2(-1,1))/max(_StripeWidth,.5h))*_Bands*.35h;
   base.rgb*=1+bands;
   base.rgb*=(_Surface>1.5h&&_Surface<3.5h)?edges.r:edges.g;
  #endif
 #endif
 half turfSheen=0;
 #if !defined(GOLF_ROCK) && !defined(_GOLF_SAND)
 if(_RealTurf>.001h && _Surface<4.5h) {
  // Realistic turf (map-polish 11-23). From the camera, real turf reads as colour at several scales,
  // stripes from the way the blades lean, and a soft skylit sheen at grazing angles.
  float2 xz=i.w.xz;                                    // yards
  half putting=(_Surface>1.5h&&_Surface<2.5h)?1.0h:0.0h;
  half rough=_Surface<.5h?1.0h:0.0h;
  float footprint=max(length(ddx(i.w)),length(ddy(i.w)));
  // 1. broad patches 8-40 yd: soil, irrigation, wear (drier and yellower / lusher and bluer)
  half broad=GolfTurfNoise(xz*.035+float2(3.1,8.7))*.6h+GolfTurfNoise(xz*.11+17.3)*.4h;
  // 2. clumps .3-1.5 yd, faded out before they alias
  half clump=GolfTurfNoise(xz*1.3+5.1)*.55h+GolfTurfNoise(xz*3.7+9.7)*.45h;
  half clumpFade=1-smoothstep(.12h,.8h,footprint*3.7h);
  half amp=_RealTurf;
  half value=1+(broad-.5h)*lerp(.38h,.14h,putting)*amp+(clump-.5h)*lerp(lerp(.14h,.26h,rough),.05h,putting)*clumpFade*amp;
  half3 dry=half3(1.12h,1.05h,.74h), lush=half3(.88h,1.0h,1.08h);
  half3 tint=lerp(lush,dry,saturate((broad-.38h)*1.7h));
  half3 c=base.rgb*lerp(half3(1,1,1),tint,lerp(.75h,.30h,putting)*amp)*value;
  // 3. mowing direction: neighbouring stripes are cut in opposite directions; blades leaning away from the
  //    viewer show their lit tops (light), leaning toward show the shaded blade sides (dark). Flips with view.
  if(rough<.5h) {
   float2 across=normalize(_StripeDirection.xz+float2(1e-4,0));
   float phase=dot(xz,across)/max(_StripeWidth,.5h);
   if(_WorldUV>.5h && _FollowCourse>.5h) phase=SAMPLE_TEXTURE2D(_MowingMap,sampler_MowingMap,(xz-_MowingBounds.xy)*_MowingBounds.zw).x/max(_StripeWidth,.5h);
   half side=GolfBand(phase);
   float2 along=float2(-across.y,across.x);
   half lean=dot(normalize(v.xz+float2(1e-4,0)),along)*saturate(1.6h-v.y*1.6h);   // strongest at low, along-the-cut views
   c*=1+side*lean*lerp(.11h,.17h,putting)*amp;   // 11-24: a green's stripes are its signature: stronger than the fairway's
   if(putting>.5h) c*=1+GolfBand(dot(xz,along)/max(_StripeWidth,.5h))*dot(normalize(v.xz+float2(1e-4,0)),across)*.06h*amp;   // cross cut
  }
  if(putting>.5h) {
   // 11-24 putting surface: bent grass cut to 3 mm is a fine, even, slightly blue-green velvet; its grain shows only
   // close up (faded out before it can shimmer)
   half grain=GolfTurfNoise(xz*16.0+3.3)*.6h+GolfTurfNoise(xz*41.0+7.1)*.4h;
   half grainFade=1-smoothstep(.02h,.12h,footprint);
   c*=1+(grain-.5h)*.16h*grainFade*amp;
   half cl=dot(c,half3(.2126h,.7152h,.0722h));
   c=lerp(c,c*half3(.94h,1.0h,1.04h),.6h*amp);   // a touch cooler than the fairway (a full desaturate went grey on Cliffside)
  }
  // wildisles2 11-24: turf can't hold on the steepest banks under the cliffs: there it breaks into rocky scree on the
  // course's rock scan, with a ragged, noisy edge (Wild Isles only: global _WildScree)
  if(_WildScree>.5h && putting<.5h) {
   half3 gn=normalize(i.n);
   half steep=smoothstep(.70h,.45h,gn.y);
   if(steep>.001h) {
    half3 bw=abs(gn);bw*=bw;bw/=max(dot(bw,half3(1,1,1)),.001h);
    float3 rp=i.w*.11;
    half3 rk=SAMPLE_TEXTURE2D(_WildScreeMap,sampler_WildScreeMap,rp.zy).rgb*bw.x+SAMPLE_TEXTURE2D(_WildScreeMap,sampler_WildScreeMap,rp.xz).rgb*bw.y+SAMPLE_TEXTURE2D(_WildScreeMap,sampler_WildScreeMap,rp.xy).rgb*bw.z;
    rk*=_WildScreeTint.rgb;
    half nz=GolfTurfNoise(xz*.21+i.w.y*.37)*.6h+GolfTurfNoise(xz*.9+i.w.y*1.3)*.4h;
    half m=saturate((steep-.45h)*3.2h+(nz-.5h)*1.4h);
    c=lerp(c,lerp(rk,rk*c*4.0h,.25h),m);   // a little moss and grass left in the scree
   }
  }
  base.rgb=c;
  // 4. grazing sheen: blade cuticles scatter skylight toward a low view
  half graze=1-saturate(dot(n,v)); graze*=graze*graze;
  turfSheen=graze*lerp(lerp(.05h,.03h,rough),.10h,putting)*amp;   // a green's dense short blades (and the dew) shine at a low view
 }
 #endif
 half3 albedo=base.rgb*_BaseColor.rgb;
 half gloss=_Smoothness*lerp(1,base.a,_SheenFromAlpha);
 Light main=GetMainLight();
 if(_EnvironmentWeatherEnabled<.5h)main=HeroMain(main);
 main.shadowAttenuation=GolfShadowAttenuation(i.w);
 half ssao=1;
 #if defined(_SCREEN_SPACE_OCCLUSION) && !defined(GOLF_ROCK)
  if(_RealTurf>.001h) ssao=lerp(1,SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(i.p)),_RealTurf);
 #endif
 half3 colour=albedo*((i.illumination-i.key)*ssao+HeroWrapped(n,main.direction,_Wrap)*main.color*main.shadowAttenuation*lerp(1,ssao,.35h));
 half3 h=SafeNormalize(main.direction+v);
 half spec=pow(saturate(dot(n,h)),lerp(24.0h,90.0h,saturate(gloss)));
 colour+=main.color*main.shadowAttenuation*spec*(.008h+gloss*.025h);
 half edge=1-saturate(dot(n,v));edge*=edge;edge*=edge;
 colour+=albedo*edge*gloss*.10h*main.color*main.shadowAttenuation;
 colour+=turfSheen*((i.illumination-i.key)+main.color*main.shadowAttenuation*.2h)*lerp(half3(.9h,.97h,1.04h),albedo*3.0h,.55h);
 #if defined(GOLF_ROCK)
 if(_EmissionEnabled>.5h)colour+=base.aaa*_EmissionColor.rgb;
 #endif
 // magma2: volcanic dusk (global, 0 off): turf a touch darker and less saturated under the violet sky and the ash
 if(_TurfDusk>.001 && _Surface<4.5h) colour=lerp(colour,dot(colour,half3(.3h,.59h,.11h))*_TurfDuskTint.rgb,_TurfDusk)*(1-.12h*_TurfDusk);
 colour=GolfAerial(colour,i.w);
 return half4(EnvironmentFog(EnvironmentTurfWeather(colour),i.fog,i.w),1);
}

ENDHLSL
}
Pass {Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
HLSLPROGRAM
#pragma target 3.0
#pragma vertex GolfShadow
#pragma fragment GolfZero
#pragma multi_compile_instancing
ENDHLSL
}
Pass {Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
HLSLPROGRAM
#pragma target 3.0
#pragma vertex GolfDepth
#pragma fragment GolfZero
#pragma multi_compile_instancing
ENDHLSL
}
Pass {Name "DepthNormals" Tags {"LightMode"="DepthNormals"} ZWrite On
HLSLPROGRAM
#pragma target 3.0
#pragma vertex GolfVertex
#pragma fragment GolfNormals
#pragma multi_compile_instancing
half4 GolfNormals(V i):SV_Target {return half4(normalize(i.n),0);}
ENDHLSL
}
}
FallBack Off
}
