// map-polish wildisles2 pass 2 (11-24): the strip where an island meets the sea. Mown turf ran straight into the water;
// now a beach lies along the shore: dry sand blown up into the grass in a ragged edge, darker wet sand toward the
// waterline with a glossy swash sheen, a thin line of washed-up foam. Draped over the ground and blended onto it.
// uv.x along the shore (yards), uv.y 0 at the inland edge .. 1 at the waterline; vertex colour a the strength.
Shader "GolfArcade/WildBeach"
{
 Properties {
  _SandMap("Sand",2D)="white"{}
  _SandTint("Sand tint (linear gain)",Color)=(1,1,1,1)
  _Tile("Sand tile yards",Float)=4
 }
 SubShader {
  Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+55" "IgnoreProjector"="True"}
  Pass {
   Name "Beach" Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off Offset -2,-2
   HLSLPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_SandMap);SAMPLER(sampler_SandMap);
   CBUFFER_START(UnityPerMaterial) half4 _SandTint;float _Tile; CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;float3 w:TEXCOORD1;};
   V vert(A a){V o;o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;o.c=a.c;return o;}
   float h21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float n2(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(h21(i),h21(i+float2(1,0)),f.x),lerp(h21(i+float2(0,1)),h21(i+1),f.x),f.y);}
   half4 frag(V i):SV_Target{
    float2 xz=i.w.xz;float t=_Time.y;
    half3 s1=SAMPLE_TEXTURE2D(_SandMap,sampler_SandMap,xz/_Tile).rgb;
    half3 s2=SAMPLE_TEXTURE2D(_SandMap,sampler_SandMap,float2(xz.x*.6-xz.y*.8,xz.x*.8+xz.y*.6)/(_Tile*2.7)+.31).rgb;
    half3 sand=lerp(s1,s2,smoothstep(.35,.65,n2(xz*.09)))*_SandTint.rgb;
    float y=i.uv.y;
    // the ragged inland edge: sand drifts into the grass
    float edge=y+(n2(xz*.35)-.5)*.35+(n2(xz*1.4)-.5)*.12;
    half a=smoothstep(.05,.38,edge)*i.c.a;
    // wet sand toward the waterline, the swash sheen moving with the waves
    float wet=smoothstep(.62,.88,y+(n2(xz*.5+t*.05)-.5)*.12);
    half3 albedo=lerp(sand,sand*half3(.55,.53,.50),wet);
    half foamLine=smoothstep(.02,0,abs(y-.86-.04*sin(t*.4+xz.x*.13)-(n2(xz*.8)-.5)*.05))*smoothstep(.45,.6,n2(xz*2.3+t*.1));
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
    half3 n=half3(0,1,0);
    half3 col=albedo*(SampleSH(n)*.9+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation);
    half3 v=SafeNormalize(GetWorldSpaceViewDir(i.w));half3 h=SafeNormalize(sun.direction+v);
    col+=sun.color*pow(saturate(dot(n,h)),180)*wet*.5*sun.shadowAttenuation;
    col=lerp(col,half3(.85,.88,.9)*(SampleSH(n)+sun.color*.6),foamLine*.8);
    return half4(col,a);
   }
   ENDHLSL
  }
 }
 Fallback Off
}
