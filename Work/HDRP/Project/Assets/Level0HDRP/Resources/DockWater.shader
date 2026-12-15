Shader "Crossdock/Sump"
{
 Properties {
  [HideInInspector] _MainTex ("Source", 2D) = "white" {}
  _Mode("Mode",Float)=0
  _Seed("Variation",Float)=0
  _Seconds("Time",Float)=0
  _Amount("Mix",Float)=0
  _Charge("Battery",Float)=1
  _Origin("Anchor",Vector)=(0,0,0,1)
  _Axis("Outward",Vector)=(0,0,1,0)
  _Wake1("Previous step",Vector)=(0,0,0,-100)
  _Wake2("Older step",Vector)=(0,0,0,-100)
  _Beam("Torch direction",Vector)=(0,0,1,0)
  _Impulse("Contact",Vector)=(0,0,0,-100)
 }
 SubShader{
  Tags {"RenderPipeline"="HDRenderPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
  Pass{
   Name "ForwardOnly"
   Tags {"LightMode"="ForwardOnly"}
   Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
   ZTest LEqual ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma target 4.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
   #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
   CBUFFER_START(UnityPerMaterial)
   float _Mode,_Seed,_Seconds,_Amount,_Charge;
   float4 _Origin,_Axis,_Impulse,_Wake1,_Wake2,_Beam;
   CBUFFER_END
   struct App{float3 p:POSITION;float2 uv:TEXCOORD0;float3 n:NORMAL;};
   struct Vary{float4 clip:SV_POSITION;float2 uv:TEXCOORD0;float3 rel:TEXCOORD1;float3 n:TEXCOORD2;float3 local:TEXCOORD3;};
   Vary vert(App a){
    Vary o;o.local=a.p;o.rel=TransformObjectToWorld(a.p);o.clip=TransformWorldToHClip(o.rel);
    o.uv=a.uv;o.n=TransformObjectToWorldNormal(a.n);return o;
   }
   float salt(float2 p){float3 s=frac(p.xyx*float3(.1031,.103,.0973));s+=dot(s,s.yzx+33.33);return frac((s.x+s.y)*s.z);}
   float noise2(float2 p){
    float2 i=floor(p),u=frac(p);u=u*u*(3-2*u);
    return lerp(lerp(salt(i),salt(i+float2(1,0)),u.x),lerp(salt(i+float2(0,1)),salt(i+1),u.x),u.y);
   }
   float edge(float2 p){return .55*noise2(p)+.25*noise2(p*3.2)+.14*noise2(p*10)+.06*noise2(p*31);}
   float box(float2 p,float2 r){return saturate(.5-min(450.,.8/max(fwidth(p.x),.0001))*max(abs(p.x)-r.x,abs(p.y)-r.y));}
   // xy is the radial slope, z is the narrow crest. Never distort the dry lip.
   float3 wake(float2 p,float age,float speed){
    float r=max(length(p),.0001);
    float delta=r-speed*age;
    float envelope=smoothstep(0.,.075,age)*(1.-smoothstep(.2,1.48,age))
                  *exp(-abs(delta+.082)*9.)*(1.-smoothstep(.028,.155,fwidth(r)));
    float s=sin(53.*delta)*envelope;
    return float3(p/r*s,max(0.,s));
   }
   float4 frag(Vary i):SV_Target{
    if(_Mode>3.5){
     // Capillary absorption, not standing water. Soft perimeter and sparse fibres.
     float2 q=i.uv*2.-1.;
     float2 st=i.uv+_Seed;
     float2 bend=float2(noise2(st*5.),noise2(st*4.4+19.2))-.5;
     float grain=noise2(st*float2(74,107));
     float2 d=q+.32*bend;
     float rim=length(d*float2(1.05,1.14))+.22*(noise2(st*13.)-.5)+.06*(grain-.5);
     float nap=1.-smoothstep(.46,.88,rim);
     float absorb=nap*(.24+.17*noise2(st*8.)+.04*grain);
     float tide=.09*exp(-abs(rim-.64)*23.);
     float graze=pow(saturate(1.-abs(normalize(i.rel).y)),3.);
     return float4(float3(.018,.011,.005)+float3(.085,.072,.046)*graze*grain,absorb+tide);
    }
    if(_Mode>2.5){
     float2 uv=i.uv*2.-1.;
     float intensity=pow(saturate(1.-dot(uv,uv)),2.);
     return float4(0.,0.,0.,intensity*.73);
    }
    if(_Mode>1.5){
     float2 a=i.uv;float s=_Seed*5.31;
     float rag=edge(a*float2(11.,5.)+s);
     float run=edge(float2(a.x*43.+s,a.y*1.74));
     float patch=smoothstep(.33,.68,rag*.58+run*.22+a.y*.28);
     float x=a.x+.134*noise2(float2(s,a.y*4.))+.029*noise2(float2(a.y*19.,s))+.009*rag;
     float split=abs(x-.55);
     float thin=1.-smoothstep(.0006,.0017+fwidth(x),min(split,abs(x-.55+max(0.,.59-a.y)*.23)));
     float feather=smoothstep(0.,.13,min(min(a.x,1.-a.x),min(a.y,1.-a.y)));
     float stain=saturate(.36*patch+.44*thin+.18*smoothstep(.55,.68,run)*patch);
     return float4(.009,.008,.006,stain*feather);
    }
    if(_Mode>.5){float2 a=abs(i.uv*2-1);float dist=length(max(a-.39,0.));return float4(.0001,.0003,.0004,.71*(1-smoothstep(.19,.65,dist)));}
    float3 w=GetAbsolutePositionWS(i.rel);
    float3 toEye=GetCameraRelativePositionWS(_WorldSpaceCameraPos)-i.rel;
    float3 view=normalize(toEye);
    float2 q=w.xz-_Axis.xz; // centred on the overhead grid, local z = 29
    float2 sides=float2(13.,9.)-abs(q+float2(0,1));
    float wall=min(sides.x,sides.y);
    float t=_Time.y;
    float d=.51;
    if(abs(q.x)<3.)d=min(d,(q.y+10.)*.1625-.27);
    if(abs(q.y-2.)<3.)d=min(d,(13.-q.x)*.1625-.27);
    float chop=noise2(q*float2(3.2,9.1)+float2(.14,-.29)*t);
    float bank=min(wall,d*6.15);
    float edgeMix=smoothstep(-.018,.105,bank+.034*(chop-.5));
    float optical=1-exp(-max(d,0.)*.95/max(.16,view.y));
    float3 rings=wake(w.xz-_Impulse.xz,t-_Impulse.w,1.54)
               +wake(w.xz-_Wake1.xz,t-_Wake1.w,1.54)
               +wake(w.xz-_Wake2.xz,t-_Wake2.w,1.54);
    rings+=.36*wake(q-float2(-1.31,-2.9),fmod(t,2.17),.86);
    rings+=.28*wake(q-float2(6.69,1.6),fmod(t+.8,2.61),.79);
    float2 n0=float2(noise2(q*float2(1.72,3.31)+t*float2(.22,-.23)),
                     noise2(q.yx*float2(4.3,1.41)+t*float2(.31,.06)))-.5;
    float2 wave=float2(cos(dot(q,float2(2.5,7.7))-t*1.54),sin(dot(q,float2(1.8,-11.))+t*2.02));
    float fine=(1.-smoothstep(.028,.29,max(fwidth(q.x),fwidth(q.y))));
    float2 slope=(.029*n0+.0041*wave+.009*fine*float2(chop-.5,noise2(q*11.2+.47*t)-.5)
                  +rings.xy*.137)*(.54+.46*edgeMix);
    float3 normal=normalize(float3(slope.x,1,slope.y));
    float3 ray=reflect(-view,normal);
    float fres=.035+.965*pow(1-saturate(dot(view,normal)),4.5);
    // Intersect the reflected ray with the room walls and ceiling. Tube locations
    // are the same 5 x 3 grid as the lights, not marks on the floor texture.
    float2 travel=(float2(22.,14.)-sign(ray.xz)*q)/max(.001,abs(ray.xz));
    float farSide=min(travel.x,travel.y);
    float reach=4.24/max(.03,ray.y);
    float2 roof=q+ray.xz*min(reach,farSide);
    float2 bulb=clamp(round(roof/float2(8.,10.)),float2(-2,-1),float2(2,1))*float2(8.,10.);
    float2 dist=abs(roof-bulb);
    float top=1.-smoothstep(-.4,.35,reach-farSide);
    float blur=clamp(.12+.22*fwidth(roof.y),.12,.44);
    float tube=(1.-smoothstep(.82,1.07,dist.x))*(1.-smoothstep(.04,blur,dist.y))*top;
    float halo=exp(-max(dist.x-.82,0.)*1.68-dist.y*1.97);
    float3 temp=lerp(float3(.58,.81,1),float3(1,.43,.135),step(12.,abs(bulb.x)));
    float height=ray.y*farSide-.27;
    float wallGlow=.22+.7*smoothstep(.4,3.7,height);
    float bars=1.-.63*exp(-abs(roof.x-bulb.x)*5.);
    float3 glass=temp*((.041*bars+.021*halo)*lerp(wallGlow,1.,top)
                     +top*(tube*.87+halo*.107));
    float beam=_Beam.w*smoothstep(.87,.984,dot(normalize(w-_Origin.xyz),_Beam.xyz));
    float focus=beam/(1.+.06*dot(toEye,toEye));
    float gleam=pow(saturate(dot(ray,view)),38.);
    float fringe=exp(-abs(bank-.042)*23.)*(.16+chop*.72);
    float3 base=lerp(float3(.015,.039,.046),float3(.003,.012,.018),optical);
    float3 light=base+glass*(.44+fres*1.51)+float3(.19,.28,.31)*(fringe+.48*rings.z);
    float lace=exp(-max(0.,bank)*4.6)*smoothstep(.48,.77,chop*.45+edge(q*12.+t*.16)*.55);
    light+=float3(.09,.15,.156)*(lace+.33*rings.z);
    float3 water=light*lerp(.018,1.,_Charge)+focus*(float3(.065,.104,.11)*(.64+.63*chop)+gleam*.46+fringe*.16+rings.z*.12);
    float alpha=saturate(.18+optical*.43+fres*.33+tube*.24+fringe*.12);
    return float4(water,alpha*lerp(.38,1.,edgeMix));
   }
   ENDHLSL
  }
  Pass {
   Name "TAPEOUT"
   Tags { "LightMode"="SignalLost" }
   ZTest Always Cull Off ZWrite Off Blend Off
   HLSLPROGRAM
   #pragma target 4.5
   #pragma vertex vert_img
   #pragma fragment replay
   #include "UnityCG.cginc"
   float _Seconds, _Amount;
   float hashTape(float2 p){
    float3 u=frac(p.xyx*float3(.1031,.103,.0973));
    u+=dot(u,u.yzx+33.33);
    return frac((u.x+u.y)*u.z);
   }
   float rectInk(float2 p,float2 halfSize){
    float2 d=abs(p)-halfSize;
    return 1.-smoothstep(-.75,.75,max(d.x,d.y));
   }
   float rimInk(float2 p,float2 sz){
    return rectInk(p,sz)-rectInk(p,sz-2.);
   }
   // Straight alpha, no colour plate. The eye camera stays on the backbuffer.
   float4 replay(v2f_img v):SV_Target {
    float2 uv=v.uv;
    float t=_Seconds,frame=floor(t*30.),row=floor(uv.y*540.);
    float hit=1.-smoothstep(.01,.32,t);
    float band=exp(-72.*abs(uv.y-frac(.08+t*.55)));
    float head=1.-smoothstep(.006,.076,uv.y);
    float slip=hashTape(float2(row,frame))-.5;
    float noise=hashTape(floor(uv*float2(906.,540.))+frame*21.);
    float tracking=.38*hit+band*.23+head*.47;
    float dust=(noise*noise+step(.46,slip))*(tracking+.034);
    float2 screenUV=2.*uv-1.;
    float edge=saturate(dot(screenUV,screenUV)*.62);
    float dim=.19+.40*edge*edge+.048*step(.5,frac(uv.y*540.));
    float alpha=saturate(dim+dust);
    float3 col=lerp(float3(.004,.002,.003),float3(.84,.86,.81),saturate(dust/alpha));
    float2 extent=float2(_Amount,1.)*1080.;
    float2 p=uv*extent;
    p.x+=slip*(1.5+tracking*67.);
    float2 corner=min(p,extent-p)-float2(45.,38.);
    float ink=max(rectInk(corner-float2(37,0),float2(39,1.8)),rectInk(corner-float2(0,37),float2(1.8,39)));
    float2 l=float2(p.x,extent.y-p.y)-float2(122,94);
    ink=max(ink,rimInk(l,float2(24,16)));
    float2 lens=l-float2(35,0);
    ink=max(ink,rectInk(lens,float2(8,8+.58*lens.x))-rectInk(lens,float2(6,5+.58*lens.x)));
    float led=(1.-smoothstep(9,12,length(l-float2(77,0))))*step(.31,frac(.48+t*1.45));
    float2 r=extent-p-float2(137,94);
    ink=max(ink,max(rimInk(r,float2(40,18)),rectInk(r+float2(44,0),float2(3,7))));
    led=max(led,rectInk(r-float2(31,0),float2(5,13)));
    float2 tape=p-float2(136,94);
    ink=max(ink,rimInk(tape,float2(38,18)));
    ink=max(ink,1.-smoothstep(.65,1.85,abs(length(float2(abs(tape.x)-20,tape.y))-9)));
    ink=max(ink,rectInk(tape-float2(0,-9),float2(20,1)));
    float2 b=tape-float2(56,-18);
    float n=floor(b.x/16.);
    if(n>=0&&n<6)ink=max(ink,rectInk(float2(b.x-n*16.-5.,b.y-4.-n*2.6),float2(4,4.+n*2.6))*(n<3?.91:.32));
    float white=saturate(ink)*(.95-.19*noise);
    col=lerp(col,float3(.94,.97,.86),white);
    col=lerp(col,float3(.98,.009,.004),led);
    return float4(col,max(alpha,max(white,led)));
   }
   ENDHLSL
  }
 }
}
