using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
public sealed class Level0Shell : MonoBehaviour {
    [Serializable] public class Face {
        public float[] o, u, v, n, chart;
        public int kind;
        public float power;
    }
    [Serializable] public class Wall { public float[] r; }
    [Serializable] public class Pose { public float[] p; }
    [Serializable] public class Layout {
        public float height;
        public Wall[] walls;
        public Face[] faces;
        public Pose[] poses;
    }
    public TextAsset layout;
    public Material finish;
    public Layout Data { get; private set; }
    Mesh surface;
    static Vector3 V(float[] a) => new Vector3(a[0],a[1],a[2]);

    void OnEnable(){
        if (!layout || !finish) return;
        Data=JsonUtility.FromJson<Layout>(layout.text);
        // The static atlas is retained as a lightweight edit-mode preview.
        if(Application.IsPlaying(gameObject))return;
        int count=Data.faces.Length;
        var points=new Vector3[4*count];
        var normals=new Vector3[points.Length];
        var uv=new Vector2[points.Length];
        var charts=new Vector2[points.Length];
        var props=new Vector2[points.Length];
        var indices=new int[count*6];
        for(int f=0; f<count; ++f){
            Face s=Data.faces[f];
            int b=f*4;
            for(int corner=0;corner<4;++corner) {
                float x=corner&1, y=corner>>1;
                points[b+corner]=V(s.o)+x*V(s.u)+y*V(s.v);
                normals[b+corner]=V(s.n);
                uv[b+corner]=new Vector2(x,y);
                charts[b+corner]=new Vector2(s.chart[0]+x*s.chart[2],s.chart[1]+y*s.chart[3]);
                props[b+corner]=new Vector2(s.kind,s.power);
            }
            int j=6*f;
            indices[j]=b; indices[j+1]=b+1; indices[j+2]=b+2;
            indices[j+3]=b+2; indices[j+4]=b+1; indices[j+5]=b+3;
        }
        surface=new Mesh { name="Level 0 / original gallery", hideFlags=HideFlags.HideAndDontSave };
        surface.vertices=points; surface.normals=normals;
        surface.uv=uv; surface.uv2=charts; surface.uv3=props;
        surface.triangles=indices; surface.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh=surface;
        var mr=GetComponent<MeshRenderer>();
        mr.sharedMaterial=finish;
        mr.shadowCastingMode=ShadowCastingMode.Off;
        mr.receiveShadows=false;
    }
    OpenFloor floor;
    public Vector3 RandomWindow(int seed,out float yaw){
        GetComponent<MeshRenderer>().enabled=false;
        OpenPlan.Begin(seed);
        OpenPlan.ChooseSpawn(seed,0,out float x,out float z,out yaw);
        if(floor==null)floor=new OpenFloor(transform,finish,Data.height);
        floor.Reset(OpenPlan.AxisX,OpenPlan.AxisZ);
        return new Vector3(x,.015f,z);
    }
    public Vector3 SafeAlternative(int seed,int i){
        OpenPlan.ChooseSpawn(seed,i+1,out float x,out float z,out _);
        return new Vector3(x,.015f,z);
    }
    public Vector3 ResetWindow(int view,out float yaw){
        GetComponent<MeshRenderer>().enabled=false;
        if(floor==null)floor=new OpenFloor(transform,finish,Data.height);
        OpenPlan.Landing(view,out int x,out int z,out float px,out float pz,out yaw);
        floor.Reset(x,z);
        return new Vector3(px,.015f,pz);
    }
    public void Follow(CharacterController body){floor.Follow(body);}
    public void Nearby(Vector3 eye,List<OpenPlan.Lamp> target){floor.Nearby(eye,target);}
#if UNITY_EDITOR
    // Exercise the same mesh writer used at runtime, without entering Play mode.
    public static void ValidateHalls(float height){
        var writer=new HallWriter();
        var mesh=new Mesh{name="Transient build guard",hideFlags=HideFlags.HideAndDontSave};
        var walls=new List<OpenPlan.Box>();
        var tubes=new List<OpenPlan.Lamp>();
        try {
            int peak=0;
            for(int view=0;view<3;view++){
                OpenPlan.Landing(view,out int x,out int z,out float px,out float pz,out _);
                writer.Write(mesh,x,z,height,walls,tubes);
                var bounds=mesh.bounds;
                if(mesh.vertexCount==0 || mesh.vertexCount>=65535 || mesh.GetIndexCount(0)==0 ||
                    bounds.size.x<28.79f || bounds.size.z<28.79f ||
                    !bounds.Contains(new Vector3(px,1.6f,pz)))
                    throw new InvalidOperationException("Bad hall mesh at landing "+view);
                foreach(var b in walls)if(b.Near(px,pz,.45f,.45f))
                    throw new InvalidOperationException("Blocked hall landing "+view);
                foreach(var light in mesh.uv2)
                    if(light.x>=0 || !(light.y>0 && light.y<10))
                        throw new InvalidOperationException("Invalid illumination data");
                peak=Math.Max(peak,mesh.vertexCount);
            }
            try {
                OpenPlan.Begin(19351);
                for(int i=0;i<2;i++){
                    writer.Write(mesh,OpenPlan.AxisX,OpenPlan.AxisZ+i,height,walls,tubes);
                    if(mesh.uv4.Length!=mesh.vertexCount || mesh.vertexCount>=65535 || mesh.GetIndexCount(0)==0)
                        throw new InvalidOperationException("Folded hall mesh validation failed.");
                    for(int k=-56;k<=56;k++){
                        if(!OpenPlan.Clear(walls,0,k*.25f,3.15f))
                            throw new InvalidOperationException("Folded lane blocked");
                    }
                }
                Debug.Log("L0FOLD two route meshes and light directions checked");
            } finally {OpenPlan.End();}
            Debug.Log($"L0HALL mesh guard: 3 landings, positions, light data and indices OK; peak vertices={peak}, slots={OpenPlan.Count}");
        } finally { DestroyImmediate(mesh); }
    }
#endif
    void OnDisable(){
        if(floor!=null){floor.Release();floor=null;OpenPlan.End();}
        if(!surface) return;
        var mf=GetComponent<MeshFilter>();
        if(mf && mf.sharedMesh==surface) mf.sharedMesh=null;
        if(Application.IsPlaying(gameObject)) Destroy(surface); else DestroyImmediate(surface);
    }
}

// Pure layout. Units in the recipes are paired 60 cm ceiling tiles.
// A cell owns its west and south partitions, never a duplicate east/north edge.
public static class OpenPlan {
    public const float Size=28.8f, Half=14.4f, Unit=1.2f;
    public const int Radius=2, Side=Radius*2+1, Count=Side*Side;
    public struct Box {
        public float l,b,r,t;
        public Box(float x,float z,float width,float depth){
            l=x-width*.5f; r=x+width*.5f; b=z-depth*.5f; t=z+depth*.5f;
        }
        public Box Shift(float x,float z){
            var q=this; q.l+=x; q.r+=x; q.b+=z; q.t+=z; return q;
        }
        public bool Near(float x,float z,float ex,float ez){
            return x+ex>l && x-ex<r && z+ez>b && z-ez<t;
        }
    }
    public struct Lamp {
        public float x,z,power;
        public bool tubes;
    }
    public static int Cell(float x){return (int)Math.Floor(((double)x+Half)/Size);}
    static int Mod(int x){int m=x%Side;return m<0?m+Side:m;}
    public static int Slot(int x,int z){return Mod(x)+Side*Mod(z);}
    public static bool Rebase(int x,int z){return Math.Abs(x)>=8 || Math.Abs(z)>=8;}
    static uint Roll(int x,int z,int channel){
        unchecked {
            uint a=0x70dc312bu+(uint)x*0xa511e9b3u;
            a=((a<<15)|(a>>17))+(uint)z*0x9e3779b9u;
            a=(a^(a>>13))*0xc2b2ae35u+(uint)channel*0x85ebca6bu;
            a=(a^(a>>16))*0x7feb352du;
            a=(a^(a>>15))*0x846ca68bu;
            return a^(a>>16);
        }
    }
    // A finite cylindrical strip is stitched into the otherwise open map.
    // Only the central carpet crosses the identification seam. Going around
    // either side keeps the player's ordinary unwrapped coordinates.
    public static int AxisX {get;private set;}
    public static int AxisZ {get;private set;}
    public static bool Folded {get;private set;}
    public static void Begin(int seed){
        var rng=new System.Random(seed);
        AxisX=rng.Next(40,30000)*(rng.Next(2)==0?1:-1);
        AxisZ=rng.Next(40,30000)*(rng.Next(2)==0?1:-1);
        Folded=true;
    }
    public static void End(){Folded=false;}
    public static int Address(int x,int z){
        if(!Folded || Math.Abs(x-AxisX)>2 || Math.Abs(z-AxisZ)>4)return z;
        return AxisZ+((z-AxisZ)&1);
    }
    public static int FoldDelta(float side,float last,float next){
        if(!Folded || Math.Abs(side)>3.15f)return 0;
        if(last<Size && next>=Size)return 2;
        if(last>=-Size && next< -Size)return -2;
        return 0;
    }
    public static bool Clear(List<Box> boxes,float x,float z,float clearance){
        foreach(var b in boxes)if(b.Near(x,z,clearance,clearance))return false;
        return true;
    }
    public static void ChooseSpawn(int seed,int attempt,out float x,out float z,out float yaw){
        var near=new List<Box>();Context(AxisX,AxisZ,near,new List<Box>());
        var rng=new System.Random(unchecked(seed*397+attempt*769));
        yaw=rng.Next(2)==0?0f:180f;
        for(int i=0;i<24;i++){
            x=(float)(rng.NextDouble()*4.6-2.3);
            z=(float)(rng.NextDouble()*24.8-12.4);
            if(Clear(near,x,z,1.05f) && Clear(near,x,z+(yaw==0?2:-2),.65f))return;
        }
        x=0;z=0;
        if(!Clear(near,0,0,1.05f))throw new InvalidOperationException("Blocked centre route");
    }
    // Transmission for ceiling panel -> surface. Full-height partitions
    // reduce to slab tests in the horizontal plane; skip the originating wall.
    static bool Crossing(Box q,float x,float z,float lx,float lz){
        if((x<q.l && lx<q.l)||(x>q.r && lx>q.r)||(z<q.b && lz<q.b)||(z>q.t && lz>q.t))return false;
        float dx=lx-x,dz=lz-z,from=.0001f,to=.9999f;
        if(Math.Abs(dx)>.00001f){
            float a=(q.l-x)/dx,b=(q.r-x)/dx;
            from=Math.Max(from,Math.Min(a,b));to=Math.Min(to,Math.Max(a,b));
        }else if(x<q.l || x>q.r)return false;
        if(Math.Abs(dz)>.00001f){
            float a=(q.b-z)/dz,b=(q.t-z)/dz;
            from=Math.Max(from,Math.Min(a,b));to=Math.Min(to,Math.Max(a,b));
        }else if(z<q.b || z>q.t)return false;
        return to>from;
    }
    public static float Transmission(List<Box> blockers,float x,float z,float lx,float lz){
        int mask=0;
        for(int j=0;j<blockers.Count;j++){
            Box q=blockers[j];
            if((x<q.l && lx+.45f<q.l)||(x>q.r && lx-.45f>q.r)||
               (z<q.b && lz+.2f<q.b)||(z>q.t && lz-.2f>q.t)) continue;
            if(Crossing(q,x,z,lx,lz))mask|=1;
            if(Crossing(q,x,z,lx-.43f,lz-.17f))mask|=2;
            if(Crossing(q,x,z,lx+.43f,lz+.17f))mask|=4;
            if(mask==7)return .055f;
        }
        return 1-((mask&1)>0?.385f:0)-((mask&2)>0?.28f:0)-((mask&4)>0?.28f:0);
    }
    public static void Landing(int view,out int cx,out int cz,out float x,out float z,out float yaw){
        cx=0;cz=0;x=-3.6f;z=-7.8f;yaw=13;
        if(view==1){cx=2;cz=-1;x=-1.8f;z=-10.2f;yaw=9;}
        if(view==2){cx=-2;cz=2;x=7.2f;z=-9.6f;yaw=-38;}
    }
    public static void Walls(int cx,int cz,List<Box> output){
        output.Clear();
        void Block(float x,float z,float w,float d){
            output.Add(new Box(x*Unit,z*Unit,w*Unit,d*Unit));
        }
        void H(float a,float b,float z){Block((a+b)*.5f,z,b-a,.235f);}
        void V(float x,float a,float b){Block(x,(a+b)*.5f,.235f,b-a);}
        void Post(float x,float z,float w=.74f){Block(x,z,w,w);}
        cz=Address(cx,cz);
        if(Folded && cx==AxisX && (cz==AxisZ || cz==AxisZ+1)){
            uint style=Roll(cx,cz,97);
            float s=(style&1)==0?1:-1;
            // A recognisable twin pier, then a broken crosswall. The full
            // 6.3 m central lane stays open; both side aisles lead away.
            if(cz==AxisZ){
                Block(s*3.85f,-5.2f,1.25f,2.8f);Post(s*3.85f,-1.25f,.93f);
                H(-10,-4,4.25f);H(4,9.5f,4.25f);V(-9,4.3675f,9.2f);
                Post(-5,9);Post(5,9);V(s*9,-10,-4);
                Post(-s*6,-8);Post(-s*6,-3);
                if((style&8)!=0)Post(s*9,8);
            }else{
                for(int i=-2;i<=2;i++){
                    if(i!=1)Post(4.2f,i*4.65f,.88f);
                    if(i!=-1)Post(-4.2f,i*4.65f,.88f);
                }
                V(9,-8.5f,-1);V(-9,1,8.5f);
                H(-10,-6,-6);H(6,10,6);
                if((style&16)!=0)Post(s*8,0);
            }
            return;
        }
        // Stagger long sight lines; both ends always open. No perimeter fence.
        for(int axis=0;axis<2;axis++){
            uint k=Roll(cx,cz,31+axis);
            float middle=(int)(k%7)-3, len=4+(k>>4)%6;
            float a=middle-len*.5f,b=middle+len*.5f;
            if(axis==0)V(-12,a,b);else H(a,b,-12);
            float pier=middle<=0?8:-8;
            if((k&1024)!=0){
                if(axis==0)Post(-12,pier);else Post(pier,-12);
            }
        }
        if(cx==0 && cz==0){
            // The first view: a broad empty carpet, a thick return on the right,
            // two slightly off-axis piers and a lit gap behind a distant screen.
            V(-6,-10,-.5f);H(-10,-6.1175f,-.62f);
            H(-5.9f,1,-9.5f); Block(2.25f,-4.25f,1.1f,6.5f);
            H(2.8f,9,-1.12f);V(7,-10,-5);
            Post(-.45f,2.8f,.84f);Post(-.45f,7.8f,.84f);
            H(-9,-3,5);V(-3,5.1175f,10);
            H(1.8f,8.7f,7);V(8.7f,2.2f,6.8825f);
            Post(5.5f,3);Post(-8.6f,-6.5f);Post(9.5f,-8);
            H(-1.7f,4.8f,10);Post(-8,8.5f);
            return;
        }
        if(cx==2 && cz==-1){
            // Stagger the far wall so the colonnade opens into another hall.
            for(int row=-1;row<=1;row++)
                for(int col=-2;col<=2;col++)
                    if(!(col==0 && row<1))Post(col*4.25f,row*4.5f,.79f);
            H(-10,-3,8);H(1,9,9);V(-10,-9,-2);H(4,10,-8);return;
        }
        if(cx==-2 && cz==2){
            H(-10,-2,-5); V(-2,-10,-5.1175f);
            Block(4.5f,-1,6.2f,.88f);Post(9,-5);Post(9,3);
            H(-6,1,5);V(-6,-1,4.8825f);
            H(4,10,8);V(4,4,7.8825f);Post(-8,9);Post(-1,9);
            Post(0,.5f,1.05f);V(-10,-1,5);
            return;
        }
        // Four hand-shaped bays, not a maze of random wall segments.
        // The 1.5-unit setback leaves circulation even after mirroring.
        int family=(int)(Roll(cx,cz,4)%7);
        for(int q=0;q<4;q++){
            uint k=Roll(cx,cz,8+q);
            int shape=(int)(k%10);
            if(family==0 && q<2)shape=8;
            if(family==1 && q%2==0)shape=3;
            if(family==2 && q>1)shape=6;
            int sx=(q&1)==0?-1:1,sz=(q&2)==0?-1:1;
            bool transpose=(k&256)!=0;
            void Rect(float x,float z,float w,float d){
                if(transpose)Block(z*sx,x*sz,d,w);
                else Block(x*sx,z*sz,w,d);
            }
            void P(float x,float z){Rect(x,z,.76f,.76f);}
            switch(shape){
                case 0: Rect(6,3,8,.24f);Rect(2.12f,6.12f,.24f,6);P(8,8);break;
                case 1: Rect(5.5f,8,8.5f,.26f);Rect(7,3,5,.26f);P(2,3);break;
                case 2: Rect(3,6,.8f,7);P(8,3);P(8,8);break;
                case 3: P(3,3);P(3,8);P(8,3);P(8,8);break;
                case 4: Rect(3.5f,5,4,.28f);Rect(9,5,2.2f,.28f);Rect(5.36f,7.4f,.28f,4.52f);break;
                case 5: Rect(6,8.5f,8,.24f);Rect(6,5.88f,.24f,5);P(2,2);break;
                case 6: Rect(6,3,7,.38f);Rect(8,8,4,.38f);break;
                case 7: Rect(8,6,.26f,8);Rect(4,8,3,.26f);P(3,3);break;
                case 8: P(8,8);Rect(2.5f,8,2.4f,.8f);break;
                default: Rect(4,4,4.8f,.85f);Rect(8,8,.35f,4);P(2.5f,9);break;
            }
        }
        if(family==4)Post(0,0,1.1f);
        if(family==5)V(0,-3.5f,3.5f);
        if(family==6)H(-3,3,0);
    }
    // Also gather seam neighbours for contact shadows and lamp clearance.
    public static void Context(int cx,int cz,List<Box> context,List<Box> scratch){
        context.Clear();
        for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){
            Walls(cx+i,cz+j,scratch);
            foreach(var w in scratch){
                var q=w.Shift(i*Size,j*Size);
                if(q.Near(0,0,Half+8,Half+8))context.Add(q);
            }
        }
    }
    public static Lamp Fixture(int cx,int cz,int i,int j,List<Box> context){
        var a=new Lamp{x=-13.2f+i*3.6f,z=-12.6f+j*3.6f};
        int gx=cx*8+i,gz=cz*8+j;
        gz=Address(gx>>3,gz>>3)*8+(gz&7);
        uint k=Roll(gx,gz,21);
        if(Folded && (gx>>3)==AxisX && (gz>>3)==AxisZ && (gz&7)==4 && (gx&7)>=2 && (gx&7)<=5)return a;
        bool first=gx==3 && gz==2;
        bool quiet=Roll(gx>>2,gz>>2,35)%9==0;
        if(gx>=-16 && gx< -8 && gz>=16 && gz<24)quiet=gx<=-12;
        if(!first && k%100<(quiet?47:18))return a;
        foreach(var w in context)if(w.Near(a.x,a.z,.68f,.375f))return a;
        a.power=(.79f+((k>>8)%24)*.01f)*(quiet && !first?.51f:1f);
        a.tubes=first || (!quiet && (k>>16)%13==0);
        return a;
    }
}
// End OpenPlan
// Single reusable mesh writer. UV2.x = -1 selects the streamed irradiance
// channel; positive UVs still address the baked atlas of the editor preview.
internal sealed class HallWriter {
    readonly List<Vector3> points=new List<Vector3>(21000), normals=new List<Vector3>(21000);
    readonly List<Vector2> uv=new List<Vector2>(21000), light=new List<Vector2>(21000), props=new List<Vector2>(21000);
    readonly List<int> indices=new List<int>(100000);
    readonly List<OpenPlan.Box> near=new List<OpenPlan.Box>(64), scratch=new List<OpenPlan.Box>(28);
    readonly OpenPlan.Lamp[] field=new OpenPlan.Lamp[144];
    const float H=OpenPlan.Half;
    readonly List<OpenPlan.Box>[] occluders=new List<OpenPlan.Box>[144];
    readonly List<Vector3> incident=new List<Vector3>(21000);
    Vector3 direction;
    float height;
    void Vertex(Vector3 p,Vector3 n,int kind,float illum,float u=0,float v=0,float power=1){
        incident.Add(kind==0 || kind==1?direction:Vector3.down);
        points.Add(p);normals.Add(n);uv.Add(new Vector2(u,v));
        light.Add(new Vector2(-1,illum));props.Add(new Vector2(kind,power));
    }
    void Stitch(int a,int stride){
        indices.Add(a);indices.Add(a+1);indices.Add(a+stride);
        indices.Add(a+stride);indices.Add(a+1);indices.Add(a+stride+1);
    }
    // Analytic diffuse falloff. The kernel reaches past the tile edge and
    // samples the same absolute fixtures from either side of a join.
    void Lux(float x,float z,float y,float nx,float nz,out float low,out float high){
        int ix=Mathf.FloorToInt((x+13.2f)/3.6f)+1;
        int iz=Mathf.FloorToInt((z+12.6f)/3.6f)+1;
        low=0;high=0;
        Vector3 flux=Vector3.up*.015f;
        bool side=y>=0;
        for(int j=iz;j<iz+4;j++)for(int i=ix;i<ix+4;i++){
            var a=field[i+j*12]; if(a.power==0)continue;
            float dx=a.x-x,dz=a.z-z,d2=dx*dx+dz*dz;
            float cutoff=1-d2/42.25f;
            if(cutoff<=0)continue;
            float w=a.power*cutoff*cutoff;
            if(side && nx*dx+nz*dz<0)continue;
            w*=OpenPlan.Transmission(occluders[i+j*12],x+nx*.022f,z+nz*.022f,a.x,a.z);
            float dy=side?height-y:height;
            flux+=new Vector3(dx,dy,dz)*(w/(1.4f+d2+dy*dy));
            if(side){
                float facing=nx*dx+nz*dz;
                if(facing<0)continue;
                float h=height-y;
                low+=w*(.28f+facing)*(.44f+h)/(1.2f+d2+h*h);
            }else{
                low+=w/(1+.20f*d2);
                high+=w*cutoff/(1+.56f*d2);
            }
        }
        direction=flux.normalized;
    }
    float Edge(float x,float z){
        float best=3;
        foreach(var q in near){
            float dx=Mathf.Max(0,Mathf.Max(q.l-x,x-q.r));
            if(dx*dx>=best)continue;
            float dz=Mathf.Max(0,Mathf.Max(q.b-z,z-q.t));
            best=Mathf.Min(best,dx*dx+dz*dz);
        }
        return Mathf.Sqrt(best);
    }
    void CarpetAndTiles(){
        const int N=72;
        for(int j=0;j<=N;j++)for(int i=0;i<=N;i++){
            float x=(i-N/2)*.4f,z=(j-N/2)*.4f;
            Lux(x,z,-1,0,0,out float floor,out float ceil);
            float edge=Edge(x,z);
            float ao=.37f+.63f*edge/(.23f+edge);
            int a=points.Count;
            Vertex(new Vector3(x,0,z),Vector3.up,1,ao*(.149f+.745f*floor));
            Vertex(new Vector3(x,height,z),Vector3.down,2,ao*(.147f+.445f*ceil));
            if(j==0 || i==0)continue;
            for(int t=0;t<2;t++){
                int v=a+t, other=v-2*(N+1);
                indices.Add(other-2);indices.Add(other);indices.Add(v-2);
                indices.Add(v-2);indices.Add(other);indices.Add(v);
            }
        }
    }
    void Quad(Vector3 origin,Vector3 u,Vector3 v,Vector3 n,int kind,float lux,float power=1){
        int first=points.Count;
        Vertex(origin,n,kind,lux,0,0,power);Vertex(origin+u,n,kind,lux,1,0,power);
        Vertex(origin+v,n,kind,lux,0,1,power);Vertex(origin+u+v,n,kind,lux,1,1,power);
        Stitch(first,2);
    }
    static readonly float[] levels={.102f,.28f,.8f,1.4f,2f,2.44f,2.7f};
    void Paper(Vector3 p,Vector3 u,Vector3 n){
        int nx=Mathf.Max(1,Mathf.CeilToInt(u.magnitude/.47f));
        int first=points.Count;
        for(int j=0;j<=levels.Length;j++){
            float y=j==levels.Length?height:levels[j];
            for(int i=0;i<=nx;i++){
                Vector3 pos=p+u*(i/(float)nx)+Vector3.up*y;
                Lux(pos.x,pos.z,y,n.x,n.z,out float lightLevel,out _);
                float value=(.129f+.724f*lightLevel)*(j==0?.62f:j==levels.Length?.59f:1f);
                Vertex(pos,n,0,value);
                if(i<nx && j<levels.Length)Stitch(first+j*(nx+1)+i,nx+1);
            }
        }
        // Join the paper to a dark skirting with a small horizontal lip.
        var lip=n*.009f;
        Quad(p+lip,u,Vector3.up*.109f,n,3,.21f);
        Quad(p+Vector3.up*.109f,u,lip,Vector3.up,3,.29f);
    }
    void Partition(OpenPlan.Box b){
        var p=new Vector3(b.l,0,b.b);
        var u=Vector3.right*(b.r-b.l);var v=Vector3.forward*(b.t-b.b);
        Paper(p,u,Vector3.back);Paper(p+v,u,Vector3.forward);
        Paper(p,v,Vector3.left);Paper(p+u,v,Vector3.right);
    }
    void Panel(OpenPlan.Lamp a){
        var p=new Vector3(a.x-.595f,height-.039f,a.z-.295f);
        var u=Vector3.right*1.19f; var v=Vector3.forward*.59f; var h=Vector3.up*.039f;
        Quad(p,u,h,Vector3.back,4,1);Quad(p+v,u,h,Vector3.forward,4,1);
        Quad(p,v,h,Vector3.left,4,1);Quad(p+u,v,h,Vector3.right,4,1);
        Quad(p,u,v,Vector3.down,4,1);
        Quad(p+new Vector3(.04f,-.003f,.04f),Vector3.right*1.11f,Vector3.forward*.51f,Vector3.down,a.tubes?6:5,1,a.power);
    }
    public void Write(Mesh mesh,int cx,int cz,float h,List<OpenPlan.Box> walls,List<OpenPlan.Lamp> fittings){
        incident.Clear();height=h; points.Clear();normals.Clear();uv.Clear();light.Clear();props.Clear();indices.Clear();
        OpenPlan.Walls(cx,cz,walls);OpenPlan.Context(cx,cz,near,scratch);
        fittings.Clear();
        for(int j=-2;j<=9;j++)for(int i=-2;i<=9;i++){
            var lamp=OpenPlan.Fixture(cx,cz,i,j,near);
            int index=(j+2)*12+i+2;
            field[index]=lamp;
            if(occluders[index]==null)occluders[index]=new List<OpenPlan.Box>(12);
            var casters=occluders[index];casters.Clear();
            if(lamp.power>0)foreach(var wall in near)if(wall.Near(lamp.x,lamp.z,7.05f,7.05f))casters.Add(wall);
            if(i<0 || j<0 || i>=8 || j>=8 || lamp.power<=0)continue;
            Panel(lamp);
            if(lamp.tubes)fittings.Add(lamp);
        }
        CarpetAndTiles();
        foreach(var w in walls)Partition(w);
        mesh.Clear();
        mesh.SetVertices(points);mesh.SetNormals(normals);
        mesh.SetUVs(0,uv);mesh.SetUVs(1,light);mesh.SetUVs(2,props);mesh.SetUVs(3,incident);
        mesh.SetTriangles(indices,0,true);
    }
}
// 25 fixed slots. Crossing a boundary recycles the opposite strip rather
// than growing a dictionary of every place the player has ever visited.
internal sealed class OpenFloor {
    sealed class Tile {
        public int x,z;
        public bool ready;
        public GameObject node;
        public Mesh mesh;
        public readonly List<BoxCollider> boxes=new List<BoxCollider>(24);
        public readonly List<OpenPlan.Lamp> fittings=new List<OpenPlan.Lamp>(12);
    }
    readonly Tile[] tiles=new Tile[OpenPlan.Count];
    readonly HallWriter writer=new HallWriter();
    readonly List<OpenPlan.Box> walls=new List<OpenPlan.Box>(32);
    readonly GameObject root;
    readonly Material finish;
    readonly float height;
    int originX,originZ,centerX,centerZ;
    bool pending;
    const float Size=OpenPlan.Size;
    public OpenFloor(Transform parent,Material mat,float h){
        height=h; finish=mat;
        root=new GameObject("Level 0 / open halls");
        root.transform.SetParent(parent,false);
        // One continuous support plane eliminates controller snags at joins.
        var floor=root.AddComponent<BoxCollider>();
        floor.center=Vector3.down*.1f;floor.size=new Vector3(640,.2f,640);
    }
    Vector3 Local(int x,int z){return new Vector3((x-originX)*Size,0,(z-originZ)*Size);}
    void Assign(int cx,int cz){
        int i=OpenPlan.Slot(cx,cz);
        Tile t=tiles[i];
        if(t==null){
            t=new Tile();tiles[i]=t;
            t.node=new GameObject("Hall slot "+i);
            t.node.transform.SetParent(root.transform,false);
            t.mesh=new Mesh{name="Recycled hall "+i};t.mesh.MarkDynamic();
            t.node.AddComponent<MeshFilter>().sharedMesh=t.mesh;
            var renderer=t.node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=finish;renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }
        t.node.transform.localPosition=Local(cx,cz);
        if(t.ready && cx==t.x && cz==t.z)return;
        writer.Write(t.mesh,cx,cz,height,walls,t.fittings);
        for(int k=0;k<walls.Count;k++){
            if(t.boxes.Count==k)t.boxes.Add(t.node.AddComponent<BoxCollider>());
            var hit=t.boxes[k];var w=walls[k];
            hit.center=new Vector3((w.l+w.r)*.5f,height*.5f,(w.b+w.t)*.5f);
            hit.size=new Vector3(w.r-w.l+.018f,height,w.t-w.b+.018f);
            hit.enabled=true;
        }
        for(int k=walls.Count;k<t.boxes.Count;k++)t.boxes[k].enabled=false;
        t.x=cx;t.z=cz;t.ready=true;
    }
    readonly Tile[] relabelled=new Tile[OpenPlan.Count];
    float lastRouteZ;
    void Relabel(int delta){
        // Preserve body transform, look direction, footstep phase and visible
        // geometry. Only the logical addresses wrap at this boundary.
        originZ-=delta;centerZ-=delta;
        foreach(var t in tiles){
            t.z-=delta;
            relabelled[OpenPlan.Slot(t.x,t.z)]=t;
        }
        Array.Copy(relabelled,tiles,tiles.Length);
    }
    public void Reset(int x,int z){
        lastRouteZ=0;
        originX=centerX=x; originZ=centerZ=z;
        for(int j=-OpenPlan.Radius;j<=OpenPlan.Radius;j++)
            for(int i=-OpenPlan.Radius;i<=OpenPlan.Radius;i++)Assign(x+i,z+j);
        pending=false; Physics.SyncTransforms();
    }
    public void Follow(CharacterController body){
        Vector3 pos=body.transform.position;
        if(OpenPlan.Folded){
            float routeZ=(originZ-OpenPlan.AxisZ)*Size+pos.z;
            int delta=OpenPlan.FoldDelta((originX-OpenPlan.AxisX)*Size+pos.x,lastRouteZ,routeZ);
            if(delta!=0)Relabel(delta);
            lastRouteZ=routeZ-delta*Size;
        }
        int x=OpenPlan.Cell(pos.x),z=OpenPlan.Cell(pos.z);
        int cx=originX+x,cz=originZ+z;
        if(cx!=centerX || cz!=centerZ){
            centerX=cx;centerZ=cz;pending=true;
        }
        if(OpenPlan.Rebase(x,z)){
            // Change local coordinates only after recording the distance walked.
            originX=cx;originZ=cz;
            body.enabled=false;
            body.transform.position=pos-new Vector3(x*Size,0,z*Size);
            foreach(var tile in tiles)tile.node.transform.localPosition=Local(tile.x,tile.z);
            Physics.SyncTransforms();
            body.enabled=true;
        }
        if(!pending)return;
        // At 4.15 m/s the nearest new strip starts over 43 m away.
        // Refresh at most one invisible tile per update, nearest ring first.
        for(int r=0;r<=OpenPlan.Radius;r++)
            for(int j=-r;j<=r;j++)for(int i=-r;i<=r;i++){
                if(Math.Abs(i)!=r && Math.Abs(j)!=r)continue;
                int a=cx+i,b=cz+j;
                var t=tiles[OpenPlan.Slot(a,b)];
                if(t.x!=a || t.z!=b){Assign(a,b);return;}
            }
        pending=false;
    }
    public void Nearby(Vector3 eye,List<OpenPlan.Lamp> output){
        output.Clear();
        foreach(var t in tiles){
            var p=t.node.transform.localPosition;
            if(Mathf.Abs(p.x-eye.x)>31 || Mathf.Abs(p.z-eye.z)>31)continue;
            foreach(var f in t.fittings){
                var a=f; a.x+=p.x; a.z+=p.z;
                float dx=a.x-eye.x,dz=a.z-eye.z;
                if(dx*dx+dz*dz<=225)output.Add(a);
            }
        }
    }
    public void Release(){
        if(root)root.SetActive(false);
        foreach(var t in tiles)if(t!=null)UnityEngine.Object.Destroy(t.mesh);
        if(root)UnityEngine.Object.Destroy(root);
    }
}
