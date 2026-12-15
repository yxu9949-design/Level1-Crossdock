Shader "Hallway/ImportedFluorescent"
{
    Properties { _MainTex("Poly Haven housing",2D)="white"{} _Power("Lamp output",Float)=1 }
    SubShader {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass {
            Tags {"LightMode"="SRPDefaultUnlit"}
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Power;
            CBUFFER_END
            float _LabVHS,_LabBeam,_LabFlicker,_L0LampFilter;
            struct App {float4 p:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float2 g:TEXCOORD1;};
            struct V {float4 p:SV_POSITION;float3 n:TEXCOORD0;float2 uv:TEXCOORD1;float glass:TEXCOORD2;float3 wp:TEXCOORD3;};
            V vert(App v) {
                V o;
                o.wp=TransformObjectToWorld(v.p.xyz);o.p=TransformWorldToHClip(o.wp);
                o.n=TransformObjectToWorldNormal(v.normal);o.uv=v.uv;o.glass=v.g.x;return o;
            }
            half4 frag(V i):SV_Target {
                float3 n=normalize(i.n);
                float3 toEye=_WorldSpaceCameraPos-i.wp;
                float dist=length(toEye);
                clip(13.-dist);
                float3 view=toEye/max(.001,dist);
                float3 paint=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb;
                float2 q=i.p.xy/_ScaledScreenParams.xy-.5;
                float beam=_LabBeam*exp(-14*dot(q,q));
                float f=abs(dot(n,view));
                float3 base=(paint+.032)*(.25+.28*abs(n.y)+.27*_Power+.5*beam)*float3(1,.95,.82);
                float t=_Time.y;
                float jitter=_LabFlicker*(.036*sin(t*19.)+.15*smoothstep(.91,.995,sin(t*1.3))*step(.4,sin(t*43)));
                float3 tube=float3(1,.996,.895)*(.092+_Power*(.78+.72*f)*(1.-jitter));
                // Suppress normals flickering across tiny projected cylinders, without softening the scene.
                float edgeFootprint=saturate(.65*fwidth(f));
                float facing=lerp(f,.66,edgeFootprint);
                float roll=smoothstep(.0,.6,facing);
                float energy=(.092+_Power*(.63+.54*roll)*(1.-jitter));
                float3 softTube=float3(1.,.992,.907)*(energy/(1.+max(0.,energy-.86)*.78));
                tube=lerp(tube,softTube,_L0LampFilter);
                float3 nMetal=faceforward(n,-view,n);
                float rim=pow(1.-saturate(dot(nMetal,view)),3.);
                float3 c=lerp(base+float3(.095,.083,.06)*rim,tube,i.glass)*(1.-.33*dot(q,q));
                if(_LabVHS>.5){
                    c=lerp(c,dot(c,float3(.2126,.7152,.0722)).xxx,.25)*float3(.98,1.01,.919);
                    c=(c*(.94+.045*sin(i.p.y*2.84))+.019)*(1.-.39*dot(q,q));
                    c*=.976+.024*cos(i.p.y*2.62);
                }
                // The shared panel underneath takes over as the mesh leaves the near pool.
                c=lerp(c,float3(.988,.977,.877)*(1.-.33*dot(q,q)),smoothstep(10.,13.,dist));
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
