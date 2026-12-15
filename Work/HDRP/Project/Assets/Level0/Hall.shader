Shader "Hallway/Fluorescence"
{
 Properties {
    _Wall("Paper / linen", 2D) = "white" {}
    _Carpet("Damp pile + wetness", 2D) = "white" {}
    _Tile("Mineral ceiling", 2D) = "white" {}
    _Irradiance("Baked diffuse field", 2D) = "white" {}
 }
 SubShader {
    Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
    Pass {
        Name "Gallery"
        Tags { "LightMode"="SRPDefaultUnlit" }
        Cull Off
        ZWrite On
        HLSLPROGRAM
        #pragma vertex Vert
        #pragma fragment Frag
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_Wall); SAMPLER(sampler_Wall);
        TEXTURE2D(_Carpet); SAMPLER(sampler_Carpet);
        TEXTURE2D(_Tile); SAMPLER(sampler_Tile);
        TEXTURE2D(_Irradiance); SAMPLER(sampler_Irradiance);
        TEXTURE2D(_PileColor); SAMPLER(sampler_PileColor);
        TEXTURE2D(_PileNormal); SAMPLER(sampler_PileNormal);
        TEXTURE2D(_PileRough); SAMPLER(sampler_PileRough);
        TEXTURE2D(_WallNormal); SAMPLER(sampler_WallNormal);
        TEXTURE2D(_WallRough); SAMPLER(sampler_WallRough);
        float _LabVHS, _LabFlicker, _LabBeam, _L0LampFilter, _L0Tubes;
        struct InputDataL0 {float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 atlas:TEXCOORD1; float2 info:TEXCOORD2; float3 sun:TEXCOORD3;};
        struct PixelL0 {float4 clip:SV_POSITION; float3 wp:TEXCOORD0; float3 n:TEXCOORD1; float2 uv:TEXCOORD2; float2 atlas:TEXCOORD3; float2 info:TEXCOORD4; float3 sun:TEXCOORD5;};
        PixelL0 Vert(InputDataL0 i){
            PixelL0 o;
            o.wp=TransformObjectToWorld(i.p.xyz);
            o.clip=TransformWorldToHClip(o.wp); o.n=TransformObjectToWorldNormal(i.n);
            o.uv=i.uv; o.atlas=i.atlas; o.info=i.info; o.sun=i.sun; return o;
        }
        float noise21(float2 p){
            float3 t=frac(p.xyx*float3(.1031,.103,.0973));
            t+=dot(t,t.yzx+33.33);return frac((t.x+t.y)*t.z);
        }
        float3 FragLight(float2 uv) {
            return SAMPLE_TEXTURE2D_LOD(_Irradiance,sampler_Irradiance,uv,0).rgb*2.6;
        }
        // A rough dielectric lobe and a broad fibre response. The lighting
        // vector comes from the actual unoccluded panels around each vertex.
        float sheen(float3 n,float3 v,float3 l,float rough){
            float3 h=normalize(v+l+float3(0,.0001,0));
            float nh=saturate(dot(n,h)),nl=saturate(dot(n,l));
            float nv=max(.09,saturate(dot(n,v)));
            float a=rough*rough;
            float d=nh*nh*(a*a-1.)+1.;
            float D=(a*a)/max(.0001,3.14159*d*d);
            float k=(rough+1.)*(rough+1.)*.125;
            float gv=nv/(nv*(1.-k)+k);
            float gl=nl/(nl*(1.-k)+k);
            float fres=.032+.968*pow(1.-saturate(dot(v,h)),5.);
            return min(.22,D*fres*gv*gl/(4.*nv));
        }
        float grainField(float2 p){
            float2 v=frac(p),g=floor(p);
            v=v*v*(3.-2.*v);
            return lerp(lerp(noise21(g),noise21(g+float2(1,0)),v.x),
                        lerp(noise21(g+float2(0,1)),noise21(g+1.),v.x),v.y);
        }
        half4 Frag(PixelL0 i):SV_Target {
            float3 delta=_WorldSpaceCameraPos-i.wp; float d=max(.001,length(delta)); float3 eye=delta/d;
            int k=(int)(i.info.x+.5); float3 pigment;
            bool hall=i.atlas.x<0.;
            float3 light=hall ? i.atlas.y*lerp(float3(1.,.891,.685),float3(1.,.974,.883),saturate(i.atlas.y*1.8)) : FragLight(i.atlas);
            float2 plane=abs(i.n.y)>.5 ? i.wp.xz : float2(abs(i.n.x)>.5 ? i.wp.z : i.wp.x,i.wp.y);
            float2 tiled=plane/2.4;
            float t=_Time.y;
            float flutter=_LabFlicker*(.013*sin(49*t)+.024*sin(19*t)+.14*smoothstep(.91,.995,sin(t*1.3))*step(.4,sin(43*t)));
            float lampBias=exp(-.38*dot(i.wp.xz-float2(.6,4.2),i.wp.xz-float2(.6,4.2)));
            if(hall){
                float2 cell=floor((i.wp.xz+1.8)/3.6);
                lampBias=step(.79,noise21(cell));
            }
            light*=1-flutter*lampBias;
            float3 N=normalize(i.n);
            float3 L=normalize(i.sun+float3(.0001,.001,.0001));
            float relief=1.-smoothstep(4.,16.,d);
            float3 albedoGlow=0;
            if(k==0){
                float dirt=exp(-max(0.,i.wp.y-.1)*3.6);
                float2 wallUV=plane/1.8;
                float3 base=SAMPLE_TEXTURE2D(_Wall,sampler_Wall,tiled).rgb;
                float2 bump=SAMPLE_TEXTURE2D(_WallNormal,sampler_WallNormal,wallUV).rg*2.-1.;
                float rough=SAMPLE_TEXTURE2D(_WallRough,sampler_WallRough,wallUV).r;
                float3 tangent=abs(i.n.x)>.5?float3(0,0,1):float3(1,0,0);
                float seam=abs(frac(plane.x/1.2+.5)-.5)*1.2;
                float joint=(1.-smoothstep(.0005,.0025+fwidth(plane.x),seam))*(1.-smoothstep(.005,.022,fwidth(plane.x)));
                float mottle=grainField(plane*float2(1.1,.52));
                N=normalize(i.n+(bump.x*tangent+float3(0,bump.y,0))*.51*relief);
                float bounce=1.-smoothstep(.1,1.42,i.wp.y);
                float paper=.98+.055*mottle-.092*joint;
                pigment=base*paper*(1.-dirt*(.17+.18*mottle));
                light*=clamp(1.+.84*dot(N-i.n,L),.68,1.28);
                light+=float3(.022,.014,.004)*bounce;
                albedoGlow=light*sheen(N,eye,L,clamp(.85*rough,.49,.91))*.58;
            }else if(k==1){
                float4 carpet=SAMPLE_TEXTURE2D(_Carpet,sampler_Carpet,tiled);
                float2 yarn=plane/.72;
                float3 pile=SAMPLE_TEXTURE2D(_PileColor,sampler_PileColor,yarn).rgb;
                float2 curl=SAMPLE_TEXTURE2D(_PileNormal,sampler_PileNormal,yarn).rg*2.-1.;
                float rough=SAMPLE_TEXTURE2D(_PileRough,sampler_PileRough,yarn).r;
                float micro=clamp(dot(pile,float3(.32,.57,.11))/.033,.45,1.83);
                float patch=grainField(plane*.25);
                float damp=saturate(.9*carpet.a+.6*smoothstep(.46,.87,patch));
                N=normalize(i.n+float3(curl.x,0,curl.y)*(.58-.25*damp)*relief);
                pigment=carpet.rgb*lerp(1.,micro,.31*relief+.05)*(.99-.18*damp);
                light*=clamp(1.+.8*dot(N-i.n,L),.67,1.27);
                float grazing=pow(1.-saturate(eye.y),3.);
                float r=clamp(rough-.37*damp,.39,.96);
                float spec=sheen(N,eye,L,r);
                albedoGlow=light*(spec*(.40+1.6*damp)+float3(.024,.019,.011)*grazing*(1.-damp));
            }else if(k==2){
                pigment=SAMPLE_TEXTURE2D(_Tile,sampler_Tile,tiled).rgb;
                float2 g=abs(frac(plane/.6+.5)-.5)*.6;
                float gap=min(g.x,g.y);
                float lip=1.-smoothstep(.003,.009+fwidth(gap),gap);
                pigment*=1.-.17*lip*(1.-smoothstep(.012,.06,fwidth(plane.x)+fwidth(plane.y)));
            }else if(k==3){
                pigment=float3(.205,.151,.067)*(.92+.06*sin(i.wp.y*390.));
            }else if(k==4){
                pigment=float3(.37,.347,.285);
                light=float3(.46,.45,.391);
            }else{
                float2 uv=i.uv;
                float tube=.68+.32*smoothstep(.08,.55,abs(sin(uv.y*6.283185)));
                float grid=lerp(.89,1.,smoothstep(.0,.08,abs(frac(uv.x*24.)-.5)));
                float endcap=smoothstep(0.,.078,min(uv.x,1.-uv.x));
                pigment=float3(1.,.991,.878)*grid*(.69+.31*endcap)*tube;
                light=(.17+2.28*i.info.y)*(1.-flutter*lampBias);
                // Dim the subpixel grille and roll off only the boundary to the frame paint.
                float footprint=fwidth(uv.x)*24.;
                float gridMean=lerp(grid,.991,smoothstep(.19,.83,footprint));
                float2 pixel=max(fwidth(uv),float2(.00001,.00001));
                float2 edge=min(uv,1.-uv)/pixel;
                float cover=smoothstep(-.48,1.15,min(edge.x,edge.y));
                float3 panel=pigment*(gridMean/max(.01,grid))*light;
                panel=lerp(float3(.17,.156,.112),min(panel,float3(1.22,1.208,1.12)),cover);
                pigment=lerp(pigment,panel/max(light,.001),_L0LampFilter);
                if(k==6){
                    float housing=_L0Tubes*(1.-smoothstep(9.,13.,d));
                    pigment=lerp(pigment,float3(.17,.156,.112)/max(light,.001),housing);
                }
            }
            float2 q=i.clip.xy/_ScaledScreenParams.xy-.5;
            float2 p=q*float2(_ScaledScreenParams.x/_ScaledScreenParams.y,1.);
            float beam=_LabBeam*exp(-dot(p,p)*12.)*5.*saturate(dot(N,eye))/(1.+.22*d*d);
            float3 c=pigment*(light+beam*float3(.94,.998,1.125))+albedoGlow;
            c=lerp(c,float3(.395,.33,.173),1.-exp(-.003*d));
            c*=1.-.33*dot(q,q);
            c=c/(1.+max(0.,c-.65)*.81);
            if(_LabVHS>.5) {
                float grain=noise21(floor(i.clip.xy*.68)+floor(t*24.))-.5;
                c=lerp(c,dot(c,float3(.2126,.7152,.0722)).xxx,.25)*float3(.98,1.01,.919);
                c=c*(.94+.045*sin(i.clip.y*2.84))+.019+grain*.048;
                float band=frac(i.clip.y/_ScaledScreenParams.y+t*.073);
                float scan=.976+.024*cos(i.clip.y*2.62);
                c*=scan*(1.-.39*dot(q,q))*(1.+.049*exp(-1300.*(band-.43)*(band-.43)));
            }
            // Mist reaches the camera clear colour before any recycled strip is visible.
            if(hall)c=lerp(c,float3(.245,.192,.098),smoothstep(21.,40.,d));
            return half4(max(0.,c),1.);
        }
        ENDHLSL
    }
 }
}

