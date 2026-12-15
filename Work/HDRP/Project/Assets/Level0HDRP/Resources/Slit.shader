Shader "Afterimage/Interference"
{
 Properties { _Bay("Second view",2D)="black"{} _Glass("Glass",Float)=0 _Open("Phase",Float)=0 _Beat("Clock",Float)=0 }
 SubShader
 {
  Tags { "RenderPipeline"="HDRenderPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass
  {
   Name "ForwardOnly"
   Tags { "LightMode"="ForwardOnly" }
   Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
   ZWrite Off
   Cull Back
   ZTest LEqual
   HLSLPROGRAM
   #pragma target 4.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
   #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
   TEXTURE2D(_Bay);
   SAMPLER(sampler_Bay);
   CBUFFER_START(UnityPerMaterial)
    float _Open, _Beat, _Glass;
    float4 _Bay_ST;
   CBUFFER_END
   struct App {float3 pos:POSITION;float2 uv:TEXCOORD0;float3 normal:NORMAL;};
   struct Inter {float4 clip:SV_POSITION;float2 uv:TEXCOORD0;float3 normal:TEXCOORD1;float3 rel:TEXCOORD2;};
   Inter vert(App a)
   {
      Inter i;i.rel=TransformObjectToWorld(a.pos);i.clip=TransformWorldToHClip(i.rel);
      i.normal=TransformObjectToWorldNormal(a.normal);i.uv=a.uv;return i;
   }
   float hashRift(float x){return frac(sin(x*73.327)*42853.933);}
   float4 frag(Inter i):SV_Target
   {
      if(_Glass>.5)
      {
          float3 n=normalize(i.normal),view=normalize(GetCameraRelativePositionWS(_WorldSpaceCameraPos)-i.rel);
          float fres=pow(1-saturate(dot(n,view)),3.7);
          float3 r=reflect(-view,n);
          float2 uv=i.clip.xy*_ScreenSize.zw;
          float fac=_Glass>1.5?.003:.012;
          float3 under=SampleCameraColor(clamp(uv+mul((float3x3)UNITY_MATRIX_V,n).xy*fac,.003,.997),0);
          float3 tint=lerp(float3(.64,.835,.713),float3(.22,.505,.402),fres);
          float strip=pow(saturate(1-abs(r.y-.75)*2.7),21)*.36+pow(saturate(1-abs(r.x-.78)*3.9),17)*.16;
          return float4(under*tint+float3(.016,.041,.036)*fres+strip*float3(.89,.99,1.05),.82);
      }
      float2 uv=i.uv;
      float t=_Beat;float row=floor(uv.y*391);
      float grain=hashRift(row+floor(t*19)*313);
      float wave=sin(uv.y*9.7+t*.65)*.033+.012*sin(uv.y*49+t*.36)+.007*sin(uv.y*85);
      float centre=.49+.61*wave+.003*(grain-.5);
      float radius=(.024+.405*_Open)*pow(saturate(sin(3.14159265*uv.y)),.37);
      float irregular=lerp(hashRift(floor(uv.y*18)),hashRift(floor(uv.y*18)+1),frac(uv.y*18));
      radius*=.94+.042*irregular+.01*sin(uv.y*89);
      float edge=radius-abs(uv.x-centre);
      clip(edge+.007);
      float2 q=clamp(uv*_Bay_ST.xy+_Bay_ST.zw,.001,.999);
      q.x+=.003*(grain-.5)+.006*sin(uv.y*29+t)*exp(-55*abs(edge));
      q.y+=.0017*sin(9*t+q.x*11);
      float3 rgb=SAMPLE_TEXTURE2D(_Bay,sampler_Bay,q).rgb;
      float scan=.92+.08*sin(uv.y*1150+t*.7);
      float rim=exp(-abs(edge)*109)*(.33+.64*grain);
      rgb=pow(max(.0001,rgb),.89)*2.38*scan;
      rgb*=.32+.68*smoothstep(-.006,.032,edge);
      rgb+=float3(.16,.29,.32)*rim;
      rgb+=float3(.29,.22,.14)*saturate(1-abs(edge+.003)*305)*(.54+.42*grain);
      return float4(rgb,smoothstep(-.007,-.001,edge)*(.8+.20*saturate(3.7*_Open)));
   }
   ENDHLSL
  }
 }
}