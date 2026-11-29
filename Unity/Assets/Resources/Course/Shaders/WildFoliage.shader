// map-polish wildisles2 pass 2 (11-24): the Wild Isles' own foliage (palm fronds, spruce sprays, ferns, understory,
// kit-tree leaf cards on Wild Isles). GolfLeafCards' lighting (crown normal in the vertex normal, wrapped sun, light through
// the leaves) plus:
//  - real wind: every leaf/frond/branch flexes about its own attachment point (TEXCOORD1.xyz, world; .w its length), so
//    a crown bends and recovers as a whole while the trunk stays put; gusts roll across the course as travelling waves;
//    leaflets flutter on top (vertex colour a = flutter weight). There is always a breeze (_WildBreeze, yards per yard
//    of length at the tip), the hole's wind adds to it.
//  - depth: the vertex colour rgb carries the tint and the inner-crown shade (ambient occlusion baked per vertex), and
//    leaves deep inside a crown get less sky light and no sun-through rim.
Shader "GolfArcade/WildFoliage"
{
 Properties {
  _BaseMap("Leaf atlas",2D)="white"{}
  _Cutoff("Alpha cutoff",Range(0,1))=.45
  _Translucency("Light through leaves",Range(0,2))=.8
  _Flex("Flex (tip yards per yard of length)",Range(0,.2))=.035
  _Flutter("Flutter",Range(0,1))=.35
  _Stiff("Stiffness exponent",Range(1,3))=1.6
 }
 SubShader {
  Tags {"RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest"}
  Cull Off
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  CBUFFER_START(UnityPerMaterial)
   float4 _BaseMap_ST;half _Cutoff,_Translucency,_Flex,_Flutter,_Stiff;
  CBUFFER_END
  TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
  float4 _GolfWind;float _WildBreeze;
  struct A {float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;float4 root:TEXCOORD1;half4 c:COLOR;};
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;float2 uv:TEXCOORD2;half4 tint:COLOR;};
  float3 Wind(float3 w,float4 root,half flutter){
   float t=_Time.y;
   float2 hole=_GolfWind.xz;float hl=length(hole);
   float2 dir=hl>1e-4?hole/hl:float2(.6,.8);
   // the hole's wind in yards (GolfWindSway: .058 at 20 mph) -> a 0..1 strength, on top of the standing breeze
   float strength=_WildBreeze+saturate(hl/.058)*.9;
   float L=max(root.w,.05);
   float3 off=w-root.xyz;float d=length(off);float k=pow(saturate(d/L),_Stiff);
   // a gust front travelling downwind, plus a slow swell, plus the plant's own phase
   float along=dot(root.xz,dir);float ph=frac(sin(dot(root.xz,float2(12.9898,78.233)))*43758.5)*6.2831853;
   float gust=.55+.45*sin(along*.045-t*1.3)*sin(along*.011-t*.37+1.7);
   float sway=strength*(gust+.35*sin(t*(1.6+.4*frac(ph))+ph));
   float amp=_Flex*L*k;
   w.xz+=dir*amp*sway;
   w.xz+=float2(-dir.y,dir.x)*amp*.25*strength*sin(t*2.3+ph*1.7);
   w.y-=amp*abs(sway)*.35;                                     // bending a frond down as it streams
   // leaflet flutter
   float f=sin(t*9.1+ph*5.0+d*3.7)*sin(t*5.3+d*1.9);
   w+=float3(dir.x,1.2,dir.y)*f*flutter*_Flutter*.06*strength*saturate(d*.7);
   return w;
  }
  V vert(A a){V o;float3 w=TransformObjectToWorld(a.p.xyz);o.w=Wind(w,a.root,a.c.a);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.uv=a.uv;o.tint=a.c;return o;}
  ENDHLSL
  Pass {
   Name "ForwardLit" Tags {"LightMode"="UniversalForward"}
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   half4 frag(V i,bool front:SV_IsFrontFace):SV_Target {
    half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
    clip(t.a-_Cutoff);
    half3 n=normalize(i.n);
    half3 albedo=t.rgb*i.tint.rgb;
    half occ=saturate(max(max(i.tint.r,i.tint.g),i.tint.b)*1.6h);   // the baked depth shade darkens the tint: deep leaves see less sky
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));
    half wrapped=saturate((dot(n,sun.direction)+.45h)/1.45h);
    half3 ambient=SampleSH(n)*lerp(.55h,1.0h,occ);
    half3 c=albedo*(ambient+sun.color*wrapped*sun.shadowAttenuation*.85h);
    half through=pow(saturate(dot(-v,sun.direction)),4.0h)*saturate(.35h-dot(n,v)*.5h+.5h)*occ;
    c+=albedo*half3(1.0h,.95h,.6h)*sun.color*through*_Translucency*sun.shadowAttenuation;
    return half4(c,1);
   }
   ENDHLSL
  }
  Pass {
   Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ZTest LEqual ColorMask 0
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex shadow
   #pragma fragment cut
   float3 _LightDirection;
   struct S {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   S shadow(A a){
    S o;float3 w=Wind(TransformObjectToWorld(a.p.xyz),a.root,a.c.a);float3 n=TransformObjectToWorldNormal(a.n);
    o.p=TransformWorldToHClip(ApplyShadowBias(w,n,_LightDirection));
    #if UNITY_REVERSED_Z
    o.p.z=min(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #else
    o.p.z=max(o.p.z,UNITY_NEAR_CLIP_VALUE*o.p.w);
    #endif
    o.uv=a.uv;return o;
   }
   half4 cut(S i):SV_Target{clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a-_Cutoff);return 0;}
   ENDHLSL
  }
  Pass {
   Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex dvert
   #pragma fragment dcut
   struct S {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   S dvert(A a){S o;o.p=TransformWorldToHClip(Wind(TransformObjectToWorld(a.p.xyz),a.root,a.c.a));o.uv=a.uv;return o;}
   half dcut(S i):SV_Target{clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a-_Cutoff);return 0;}
   ENDHLSL
  }
 }
 Fallback Off
}
