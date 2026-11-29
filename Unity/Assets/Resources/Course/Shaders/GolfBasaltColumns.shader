Shader "GolfArcade/GolfBasaltColumns" {
Properties { _BaseColor("Basalt",Color)=(.115,.13,.15,1) [HDR] _Heat("Fissure glow",Color)=(4.8,.55,.035,1)
 _Real("Real columns (magma2): rock photo, dark joints, no fissure glow",Range(0,1))=0 _RockMap("Rock photo",2D)="grey"{} [Normal]_RockNormal("Rock photo normal",2D)="bump"{} }
SubShader {
 Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
 Pass {
  Tags {"LightMode"="UniversalForward"}
  HLSLPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #pragma multi_compile_fog
  #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
  #pragma multi_compile_fragment _ _SHADOWS_SOFT
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  CBUFFER_START(UnityPerMaterial)
  half4 _BaseColor,_Heat; half _Real;
  CBUFFER_END
  TEXTURE2D(_RockMap);SAMPLER(sampler_RockMap);TEXTURE2D(_RockNormal);SAMPLER(sampler_RockNormal);
  float _MagmaLavaY,_MagmaLavaUp,_MagmaLavaFall;float4 _MagmaLavaColor;
  struct A {float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;};
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2;};
  V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(a.n);o.uv=a.uv;return o;}
  half4 frag(V i):SV_Target {
   half3 n=normalize(i.n);Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
   half noise=sin(i.w.y*4.1+sin(i.w.x*1.7)+i.w.z*.9)*.5+.5;
   float edge=min(i.uv.x,1-i.uv.x),aa=max(fwidth(edge),.002);
   half seam=1-smoothstep(.012-aa,.012+aa,edge);
   half3 albedo=_BaseColor.rgb*(.8+noise*.3);
   if(_Real>.5){
    // real columnar basalt: the rock photo world-mapped from the side, charcoal, with cooling cracks (cross joints)
    // across each column and dark weathered joints between them; near the lava, lit orange from below
    half3 b=pow(abs(n),4);b/=dot(b,1);float3 p=i.w*.16;
    half3 rk=SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,p.zy).rgb*b.x+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,p.xz).rgb*b.y+SAMPLE_TEXTURE2D(_RockMap,sampler_RockMap,p.xy).rgb*b.z;
    half lum=dot(rk,half3(.3,.59,.11));
    albedo=lerp(half3(.035,.034,.037),half3(.24,.23,.225),saturate(lum*1.6))*(.85+noise*.25);
    half2 rn=UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_RockNormal,p.xy*2.3)).xy;n=normalize(n+half3(rn.x,rn.y,0)*.5*b.z+half3(0,rn.y,rn.x)*.5*b.x);
    float cross_=frac(i.w.y*.55+sin(i.uv.x*31+floor(i.w.x*.7))*.3);half joint=1-smoothstep(0,.05,min(cross_,1-cross_));
    albedo*=1-joint*.45;albedo*=1-seam*.65;
   }
   half3 colour=albedo*(SampleSH(n)+sun.color*saturate(dot(n,sun.direction)) *sun.shadowAttenuation);
   if(_Real>.5){ if(_MagmaLavaUp>.001) colour+=albedo*_MagmaLavaColor.rgb*_MagmaLavaUp*exp(-max(0,i.w.y-_MagmaLavaY)/max(_MagmaLavaFall,.01))*saturate(.65-n.y*.5); }
   else {
   half hot=smoothstep(.10,.9,sin(i.w.x*.11+i.w.z*.08+i.w.y*.23)*.5+.5);
   colour+=_Heat.rgb*seam*hot*(1-smoothstep(.65,1,i.uv.y));
   }
   return half4(MixFog(colour,InitializeInputDataFog(float4(i.w,1),0)),1);
  }
  ENDHLSL
 }
}
}
