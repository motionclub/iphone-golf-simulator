Shader "GolfArcade/GolfBotanical"
{
 Properties {
  [MainColor] _BaseColor("Botanical colour",Color)=(.25,.45,.18,1)
  _Gloss("Waxy sheen",Range(0,1))=.15
  _Leaf("Leaf translucency",Range(0,1))=1
  _VertexPalette("Use vertex botanical palette",Float)=0
  _RealLeaf("Real leaf clusters on canopies (map-polish 11-23)",Range(0,1))=0
  _LeafMap("Leaf scan",2D)="white"{}
  [Normal] _LeafNormal("Leaf scan normal",2D)="bump"{}
  _LeafScale("Leaf scan repeats per yard",Float)=1.1
  [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull",Float)=0
 }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
  Cull [_Cull]
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#define MAJESTIC_WEATHER_LITE 1 // MAJESTIC_WEATHER_HOOK (no extra texture in these shaders)
float _FoliageDusk; float4 _FoliageDuskTint;
#include "Assets/Resources/Majestic/MajesticWeather.hlsl" // MAJESTIC_WEATHER_HOOK
  CBUFFER_START(UnityPerMaterial)
   half4 _BaseColor;half _Gloss,_Leaf,_VertexPalette,_RealLeaf;float _LeafScale;
  CBUFFER_END
  TEXTURE2D(_LeafMap);SAMPLER(sampler_LeafMap);TEXTURE2D(_LeafNormal);SAMPLER(sampler_LeafNormal);
  float4 _GolfWind;
  half4 _GolfAerial; half _GolfAerialMax;   // map-polish meadow 11-24: aerial perspective (rgb haze, w half distance; 0 = off)
  half3 GolfAerial(half3 c,float3 w){ if(_GolfAerial.w<=0) return c; float d=distance(w,_WorldSpaceCameraPos); return lerp(c,_GolfAerial.rgb,_GolfAerialMax*(1-exp2(-d/_GolfAerial.w))); }
  half _GolfLeafCore;   // map-polish 11-24: 1 = photo leaf cards wrap the crowns, the blob is their shaded core
  // 12-04: foliage right at the lens is cut away (dithered from y yards in to x), so a camera that ends up inside a shrub
  // (Magma hole 21's tee island) sees out. Same global as GolfLeafCards.shader, set by GolfLeafCards.Build; y 0 = off.
  float4 _GolfLeafNear;
  void NearCut(float3 w,float4 pixel){ if(_GolfLeafNear.y>0){ float n=frac(52.9829189*frac(dot(pixel.xy,float2(.06711056,.00583715)))); clip((distance(w,_WorldSpaceCameraPos)-_GolfLeafNear.x)/(_GolfLeafNear.y-_GolfLeafNear.x)-n); } }
  struct A {float4 p:POSITION;float3 n:NORMAL;half4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;half weight:TEXCOORD2;half3 color:COLOR;};
  // map-polish 11-24: analytic world-space value noise (no texture, so no mip averages it flat at distance)
  float BotHash(float3 p){p=frac(p*.3183099+.1);p*=17.0;return frac(p.x*p.y*p.z*(p.x+p.y+p.z));}
  float BotNoise(float3 x){float3 i=floor(x),f=frac(x);f=f*f*(3.0-2.0*f);
   return lerp(lerp(lerp(BotHash(i),BotHash(i+float3(1,0,0)),f.x),lerp(BotHash(i+float3(0,1,0)),BotHash(i+float3(1,1,0)),f.x),f.y),
               lerp(lerp(BotHash(i+float3(0,0,1)),BotHash(i+float3(1,0,1)),f.x),lerp(BotHash(i+float3(0,1,1)),BotHash(i+float3(1,1,1)),f.x),f.y),f.z);}
  float3 Sway(float3 world,half weight) {
   float phase=dot(world.xz,float2(.47,.31));
   world.xz+=_GolfWind.xz*weight*(.55+.45*sin(_GolfWind.w*2.81+phase));return world;
  }
  V vert(A a) { UNITY_SETUP_INSTANCE_ID(a); V o;o.weight=lerp(a.c.r,a.c.a,_VertexPalette);o.w=Sway(TransformObjectToWorld(a.p.xyz),o.weight);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.color=lerp(half3(1,1,1),a.c.rgb,_VertexPalette);return o;}
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma multi_compile_instancing
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fog
   #pragma multi_compile_fragment _ MAJESTIC_WEATHER_ON // MAJESTIC_WEATHER_HOOK
   half4 frag(V i,FRONT_FACE_TYPE front:FRONT_FACE_SEMANTIC):SV_Target {
    half3 n=normalize(i.n)*IS_FRONT_VFACE(front,1,-1);
    half3 albedo=_BaseColor.rgb*i.color;
    if(albedo.g>max(albedo.r,albedo.b)) NearCut(i.w,i.p);   // leaves only (green dominant): a trunk at the lens stays solid
    if(_RealLeaf>.001h){
     // canopies only (green dominant): a world-mapped leaf scan breaks the flat facets into lit and shaded leaf clusters
     half leafy=saturate((albedo.g-max(albedo.r,albedo.b))*8.0h)*_RealLeaf;
     float3 wgt=pow(abs(n),4);wgt/=max(dot(wgt,float3(1,1,1)),.001);
     float3 p=i.w*_LeafScale;
     half3 L=SAMPLE_TEXTURE2D(_LeafMap,sampler_LeafMap,p.zy).rgb*wgt.x+SAMPLE_TEXTURE2D(_LeafMap,sampler_LeafMap,p.xz).rgb*wgt.y+SAMPLE_TEXTURE2D(_LeafMap,sampler_LeafMap,p.xy).rgb*wgt.z;
     half lum=dot(L,half3(.299h,.587h,.114h));
     albedo*=lerp(1.0h,clamp(lum/.24h,.30h,1.75h),leafy);
     half2 nx=UnpackNormal(SAMPLE_TEXTURE2D(_LeafNormal,sampler_LeafNormal,p.zy)).xy;
     half2 ny=UnpackNormal(SAMPLE_TEXTURE2D(_LeafNormal,sampler_LeafNormal,p.xz)).xy;
     half2 nz=UnpackNormal(SAMPLE_TEXTURE2D(_LeafNormal,sampler_LeafNormal,p.xy)).xy;
     half3 detail=half3(0,nx.y,nx.x)*wgt.x+half3(ny.x,0,ny.y)*wgt.y+half3(nz.x,nz.y,0)*wgt.z;
     n=normalize(n+detail*1.6h*leafy);
     // leaf masses: two octaves of clumps (~1.1 yd and ~0.45 yd), the fine one fading out where a pixel spans it
     float3 q=i.w;
     float fine=1.0-saturate(length(fwidth(q))*1.6);
     float clump=BotNoise(q*.9)*.62+lerp(.5,BotNoise(q*2.2+17.1),fine)*.38;
     // the gaps between masses fall into shade (real canopies are mostly self-shadow)
     albedo*=lerp(1.0h,(half)lerp(.60,1.10,smoothstep(.22,.82,clump)),leafy);
     // bump the facet by the clump height (surface gradient from screen derivatives), so each mass catches its own light
     float3 dpx=ddx(i.w),dpy=ddy(i.w);float hx=ddx(clump),hy=ddy(clump);
     float3 r1=cross(dpy,n),r2=cross(n,dpx);float det=dot(dpx,r1);
     float3 grad=(det<0?-1.0:1.0)*(hx*r1+hy*r2);
     n=normalize(lerp(n,normalize(abs(det)*n-grad*.85),leafy));
     // soften the low-poly facets toward the sky dome, like a full crown of leaves
     n=normalize(n+half3(0,.55h,0)*leafy);
     // slow hue drift from tree to tree (sun-yellowed to blue-green), less candy saturation, real foliage is dark
     half hv=(half)BotNoise(q*.07+3.7);
     albedo*=lerp(half3(1,1,1),lerp(half3(1.10h,1.02h,.78h),half3(.84h,.98h,1.06h),hv),leafy);
     half lumA=dot(albedo,half3(.299h,.587h,.114h));
     albedo=lerp(albedo,lerp(lumA.xxx,albedo,.84h)*.95h,leafy);
     albedo*=lerp(1.0h,.5h,_GolfLeafCore*leafy);
    }
    if(_RealLeaf>.001h){
     // bark and dry wood: brown-dominant parts lose the toy orange (grey-brown like real trunks)
     half barky=saturate((albedo.r-albedo.g)*14.0h)*(1.0h-saturate((albedo.g-max(albedo.r,albedo.b))*8.0h))*_RealLeaf;
     half lb=dot(albedo,half3(.299h,.587h,.114h));
     albedo=lerp(albedo,lerp(lb.xxx,albedo,.30h)*half3(1.0h,.95h,.88h)*.80h,barky);
    }
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half wrapped=saturate((dot(n,sun.direction)+.60h)/1.60h);
    half3 ambient=SampleSH(n)+half3(.06h,.07h,.055h)*_Leaf;
    half rootShade=lerp(.78h,1.0h,saturate(i.weight*3));
    half3 c=albedo*(ambient+sun.color*wrapped*sun.shadowAttenuation*.75h)*rootShade;
    half back=saturate(-dot(n,sun.direction));
    c+=albedo*sun.color*back*.22h*_Leaf*sun.shadowAttenuation;
    half3 h=SafeNormalize(sun.direction+SafeNormalize(GetWorldSpaceViewDir(i.w)));
    c+=sun.color*pow(saturate(dot(n,h)),36.0h)*_Gloss*.075h*sun.shadowAttenuation;
    // magma2: volcanic dusk (global, 0 off): leaves lose the saturated toy green, grey with ash, warmed by the lava
    c=lerp(c,dot(c,half3(.3h,.59h,.11h))*_FoliageDuskTint.rgb,_FoliageDusk);
    c=GolfAerial(c,i.w);
    return half4(MajesticWeatherMixFog(c,InitializeInputDataFog(float4(i.w,1),0),i.w),1); // MAJESTIC_WEATHER_HOOK
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
   HLSLPROGRAM
   #pragma target 3.0
   #pragma multi_compile_instancing
   #pragma vertex shadow
   #pragma fragment zero
   float3 _LightDirection;
   float4 shadow(A a):SV_POSITION {
    UNITY_SETUP_INSTANCE_ID(a);
    float3 w=Sway(TransformObjectToWorld(a.p.xyz),lerp(a.c.r,a.c.a,_VertexPalette)),n=TransformObjectToWorldNormal(a.n);
    float4 p=TransformWorldToHClip(ApplyShadowBias(w,n,_LightDirection));
    #if UNITY_REVERSED_Z
    p.z=min(p.z,UNITY_NEAR_CLIP_VALUE*p.w);
    #else
    p.z=max(p.z,UNITY_NEAR_CLIP_VALUE*p.w);
    #endif
    return p;
   }
   half4 zero():SV_Target{return 0;}
   ENDHLSL
  }
 }
 Fallback Off
}
