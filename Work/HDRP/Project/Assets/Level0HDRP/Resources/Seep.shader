Shader "Undertow/Film"
{
 Properties {
  _Mode("Mode",Float)=0
  _Seed("Variation",Float)=0
  _Seconds("Time",Float)=0
  _Amount("Mix",Float)=0
  _Charge("Battery",Float)=1
  _Origin("Anchor",Vector)=(0,0,0,1)
  _Axis("Outward",Vector)=(0,0,1,0)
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
   float4 _Origin,_Axis,_Impulse;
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
   float digit(float2 uv,int num){
    const uint bits[10]={63u,6u,91u,79u,102u,109u,125u,7u,127u,111u};
    uint b=bits[clamp(num,0,9)];
    float2 h=float2(.018,.007),v=h.yx*float2(1,1.16);
    return max(max(max(box(uv-float2(0,.042),h)*(b&1u),box(uv-float2(.018,.021),v)*((b>>1)&1u)),
        max(box(uv-float2(.018,-.021),v)*((b>>2)&1u),box(uv+float2(0,.042),h)*((b>>3)&1u))),
        max(max(box(uv+float2(.018,.021),v)*((b>>4)&1u),box(uv+float2(.018,-.021),v)*((b>>5)&1u)),box(uv,h)*((b>>6)&1u)));
   }
   float4 frag(Vary i):SV_Target{
    float3 world=GetAbsolutePositionWS(i.rel);
    float2 uv=i.uv,p=uv*2-1;
    float3 view=normalize(GetCameraRelativePositionWS(_WorldSpaceCameraPos)-i.rel);
    if(_Mode<.5){
     // A single optical film above the paint. Underlying concrete and markings remain visible.
     float2 q=float2((world.x-_Origin.x)/1.52,world.z-_Origin.z);
     float a=atan2(q.y,q.x);
     float dist=.86+.104*sin(3*a+_Seed)+.083*cos(5*a-_Seed)+.051*sin(9*a+1.4*_Seed)-length(q);
     float f=edge(q*6+_Seed);
     float d=dist+(f-.5)*.5+.042*(noise2(q*74)-.5);
     clip(d+.135);
     float film=smoothstep(-.02,.047,d),wick=smoothstep(-.135,.005,d);
     float grazing=pow(1-saturate(view.y),3);
     float age=_Time.y-_Impulse.w,rad=length(world.xz-_Impulse.xz);
     float wave=exp(-abs(rad-age*.75)*23)*sin((rad-age*.75)*123)*saturate(1-age*1.5)*step(0,age);
     float2 grad=float2(noise2(q*27),noise2(q*29+44))-.5;
     float3 n=normalize(float3(grad.x*.014+wave*.05,1,grad.y*.016-wave*.04));
     float3 ray=reflect(-view,n);
     float2 hit=world.xz+ray.xz*3.5/max(ray.y,.07);
     float spec=0;
     float2 roof=world.xz+ray.xz*3.81/max(ray.y,.07)-_Axis.xz;
     float cell=clamp(round(roof.y/6),-2,2);
     float2 pole=abs(roof-float2(abs(cell)<.1?1.4:0,6*cell));
     float ridge=abs(pole.y-.092);
     spec+=exp(-max(pole.x-.89,0)*8-ridge*15);
     float ceiling=exp(-max(pole.x-1.05,0)*1.72-pole.y*1.1);
     float ring=exp(-abs(d-.009)*89);
     float streak=exp(-abs(d+.019)*69)*smoothstep(.34,.65,f);
     [unroll]for(int k=-1;k<=1;k+=2){
      float2 v=abs(hit-(_Axis.xz+float2(6.53,2.45)*k));
      spec+=exp(-max(v.x-.60,0)*9-v.y*10);
     }
     float3 c=float3(.003,.008,.011)+(ring*.022+streak*.017+film*(.003+.021*grazing+.003*f+.032*wave+spec*.43+.059*ceiling))*float3(.60,.8,1);
     return float4(c,saturate(wick*.25+film*(.36+.075*grazing+.081*f)+ring*.15));
    }
    if(_Mode<1.5){
     float fr=edge(p*float2(5,1.6)+_Seed);
     float d=1-length(float2(p.x*(1.08+.14*p.y),p.y))+(fr-.56)*.65;
     float alpha=smoothstep(.09,.72,_Amount)*smoothstep(-.11,.12,d-.67*(1-_Amount));
     float core=smoothstep(-.04,.28,d);
     return float4(float3(.002,.003,.005)*(.45+.85*fr),alpha*(.16+.84*core)*(1-.67*smoothstep(.61,.97,_Seconds)));
    }
    if(_Mode<2.5){
     float z=dot(world-_Origin.xyz,_Axis.xyz);
     float erosion=(edge(world.xy*6+world.zy*3)-.5)*.085;
     clip(z-.006+erosion);
     float rim=pow(saturate(1-abs(dot(normalize(i.n),view))),3);
     return float4((.001+rim*.018)*float3(.72,.83,.89),smoothstep(0,.085,z+erosion));
    }
    if(_Mode>3.5){
     // Glass and a gravity-relative liquid plane in bottle space. No opaque inner cylinder.
     float3 pos=i.local,normal=normalize(i.n);
     float facing=dot(normal,view);
     clip(facing-.001);
     float3 lo=normalize(TransformWorldToObjectDir(view));
     float r=length(pos.xz);
     if(pos.y>.01&&pos.y<.144)clip(r-.036);
     float3 up=normalize(_Origin.xyz);
     float wave=sin(pos.x*155+_Seconds*6)*.0007+sin(pos.z*139-_Seconds*4)*.00065;
     float height=dot(pos,up)-_Origin.w+wave;
     float width=max(.00055,fwidth(height));
     
     float2 s=i.clip.xy*_ScreenSize.zw;
     float2 refractBy=mul((float3x3)UNITY_MATRIX_V,normal).xy;
     float3 room=SampleCameraColor(clamp(s+refractBy*.012,.003,.997),0);
     float froth=1-smoothstep(0,.0013+width,abs(height));
     float liquid=1-smoothstep(-width,width,height);
     float farH=height-dot(up,lo)*max(.003,2*r*facing);
     float across=step(height*farH,0)*smoothstep(.001,.006,abs(farH-height));
     float rim=pow(1-saturate(facing),3.3);
     float3 ref=reflect(-view,normal);
     float glint=pow(saturate(1-abs(ref.y-.72)),54)+.52*pow(saturate(1-abs(ref.x+.78)),73);
     float3 tint=lerp(float3(.83,.95,.93),float3(.78,.88,.82),liquid);
     float3 c=room*tint+lerp(float3(.005,.008,.011),float3(.039,.063,.068),liquid);
     c+=rim*float3(.09,.16,.19)+glint*float3(.38,.45,.5);
     c+=across*float3(.045,.088,.097);
     c*=1-.51*exp(-abs(height+.0027)*680);
     c+=froth*float3(.15,.32,.37)+.22*exp(-abs(farH)*680);
     c+=.08*liquid*pow(saturate(dot(-normalize(float3(.3,-.46,.2)),normal)),5);
     return float4(c,saturate(.4+.39*liquid+rim+.52*froth+glint+across*.46));
    }
    // Sample the opaque HDRP image, not this transparent viewfinder (no self-feedback).
    float t=floor(_Seconds*20)*.05;
    float row=floor(uv.y*65);
    float interference=(_Amount*.023+.001)*(salt(float2(row,t))-.5);
    float2 sampleAt=.5+p*float2(.218,.228)+float2(interference,0);
    float3 raw=SampleCameraColor(clamp(sampleAt,.01,.99),0);
    float gray=dot(raw,float3(.25,.64,.11));
    float3 c=lerp(raw,float3(.42,.94,.76)*gray,.54)*1.31+float3(.004,.011,.011);
    c*=.86+.14*sin(uv.y*203);
    c+=_Amount*salt(float2(row,t))*.021;
    float2 corner=abs(p)-float2(.67,.52);
    float mark=max(box(corner+float2(.073,0),float2(.086,.016)),box(corner+float2(0,.079),float2(.012,.092)));
    float2 bat=uv-float2(.819,.872);
    mark=max(mark,saturate(box(bat,float2(.101,.052))-box(bat,float2(.087,.037)))+box(bat-float2(.111,0),float2(.012,.022)));
    mark=max(mark,box(bat,float2(.079,.028))*step(bat.x,.16*_Charge-.08)*step(.18,frac((bat.x+.08)*25)));
    uint s=(uint)max(0.0,_Seconds);
    [unroll]for(int k=0;k<3;k++){
        uint num=k==0?(s/3600u)%100u:k==1?(s/60u)%60u:s%60u;
        float2 g=uv-float2(.084+.148*k,.112);
        mark=max(mark,max(digit(g,(int)(num/10u)),digit(g-float2(.059,0),(int)(num%10u))));
        if(k<2)mark=max(mark,box(float2(g.x-.104,abs(g.y)-.021),float2(.008,.009)));
    }
    // A tracking echo is visible on the finder alone, never on the player's main view.
    float2 echo=uv-float2(.51+.03*sin(t),.51);
    float arc=1-smoothstep(.006,.018,abs(length(echo*float2(1,.61))-.044));
    mark=max(mark,arc*smoothstep(.26,.86,_Amount)*(.72+.28*sin(t*10)));
    c=lerp(c,float3(.31,.92,.69),saturate(mark));
    c=lerp(c,float3(2,.025,.01),box((uv-float2(.102,.877))*float2(1.5,1),float2(.035,.035))*(.73+.27*step(.25,frac(t))));
    return float4(c,1);
   }
   ENDHLSL
  }
 }
}